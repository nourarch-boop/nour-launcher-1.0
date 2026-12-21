using System;
using System.Drawing;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace NourLauncher {
    // A premultiplied BGRA copy of a window, top-down, with a one pixel transparent
    // margin on every side so the GPU can soften the edges of the moving shape.
    internal sealed class WindowImage {
        internal int Width,Height;
        internal int[] Pixels;
        // Opaque content inside the thumbnail, in thumbnail pixels (margin excluded).
        internal Rectangle Visible;
        internal Size Source;
        // One pixel buffer is reused between motions: a maximized 4K window needs 32 MB, and
        // touching fresh memory of that size costs more time than copying the pixels.
        private static int[] spare;
        internal static int[] Rent(int length){
            var buffer=System.Threading.Interlocked.Exchange(ref spare,null);
            return buffer!=null && buffer.Length>=length?buffer:new int[length];
        }
        // The pixels are on the GPU now.
        internal void Recycle(){var buffer=Pixels;Pixels=null;if(buffer!=null)System.Threading.Interlocked.Exchange(ref spare,buffer);}
        internal static void Trim(){System.Threading.Interlocked.Exchange(ref spare,null);}
        internal void ClearMargin(){
            Array.Clear(Pixels,0,Width);Array.Clear(Pixels,(Height-1)*Width,Width);
            for(int y=1;y<Height-1;y++){Pixels[y*Width]=0;Pixels[y*Width+Width-1]=0;}
        }
    }
    // Copies a window through its DWM thumbnail, so it works for minimized windows and for
    // GPU-rendered apps. The thumbnail is drawn twice, over black and over white, into hidden
    // cloaked windows of this process; the difference gives the exact alpha, which removes any
    // invisible borders. Large windows are checked at a small size first and copied once. Nothing is read from the
    // other process and no code is loaded into it.
    internal sealed class WindowCapture : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Box {internal int L,T,R,B;internal Box(int l,int t,int r,int b){L=l;T=t;R=r;B=b;}}
        [StructLayout(LayoutKind.Sequential)] struct ThumbProps {internal uint Flags;internal Box Dest,Source;internal byte Opacity;internal int Visible,ClientOnly;}
        [StructLayout(LayoutKind.Sequential)] struct BitmapHeader {
            internal int Size,Width,Height;internal short Planes,BitCount;internal int Compression,SizeImage,XPels,YPels,ClrUsed,ClrImportant;
        }
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr target,IntPtr source,out IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr id,ref ThumbProps props);
        [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr id,out Size size);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr hwnd,IntPtr dc,uint flags);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc,ref BitmapHeader header,uint usage,out IntPtr bits,IntPtr section,uint offset);

        private sealed class Backdrop : Forms.Form {
            private readonly bool split;
            internal Backdrop(Color color,bool split=false){
                this.split=split;
                FormBorderStyle=Forms.FormBorderStyle.None;ShowInTaskbar=false;StartPosition=Forms.FormStartPosition.Manual;
                AutoScaleMode=Forms.AutoScaleMode.None;BackColor=color;
                var screen=Forms.SystemInformation.VirtualScreen;
                Bounds=new Rectangle(screen.Left-200,screen.Top-200,64,64);
            }
            protected override bool ShowWithoutActivation{get{return true;}}
            protected override Forms.CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}}
            protected override void OnHandleCreated(EventArgs e){
                base.OnHandleCreated(e);
                // Cloak before the first show: DWM still renders it for PrintWindow, but never on screen.
                int on=1;DwmSetWindowAttribute(Handle,13,ref on,4);
            }
            protected override void OnPaintBackground(Forms.PaintEventArgs e){
                base.OnPaintBackground(e);
                if(split)e.Graphics.FillRectangle(Brushes.White,ClientSize.Width/2,0,ClientSize.Width-ClientSize.Width/2,ClientSize.Height);
            }
        }
        // A bitmap that stays allocated between captures of the same size.
        private sealed class Canvas : IDisposable {
            private IntPtr dc,bitmap,old;private Size size;
            internal IntPtr Bits;
            internal void Print(Backdrop window,Size wanted){
                if(size!=wanted){
                    Dispose();
                    var header=new BitmapHeader{Size=Marshal.SizeOf(typeof(BitmapHeader)),Width=wanted.Width,Height=-wanted.Height,Planes=1,BitCount=32};
                    dc=CreateCompatibleDC(IntPtr.Zero);
                    bitmap=CreateDIBSection(dc,ref header,0,out Bits,IntPtr.Zero,0);
                    if(bitmap==IntPtr.Zero){Dispose();throw new InvalidOperationException("Not enough memory for the preview.");}
                    old=SelectObject(dc,bitmap);size=wanted;
                }
                // PW_RENDERFULLCONTENT asks DWM for the composed window, thumbnail included.
                if(!PrintWindow(window.Handle,dc,2))throw new InvalidOperationException("Preview could not be copied.");
            }
            public void Dispose(){
                if(old!=IntPtr.Zero)SelectObject(dc,old);
                if(bitmap!=IntPtr.Zero)DeleteObject(bitmap);
                if(dc!=IntPtr.Zero)DeleteDC(dc);
                dc=bitmap=old=Bits=IntPtr.Zero;size=Size.Empty;
            }
        }
        // Above this many pixels a second full copy costs more than checking a small one first.
        private const long LargeArea=1200000;
        private Backdrop dark,light,sample;
        private readonly Canvas onDark=new Canvas(),onLight=new Canvas(),onSample=new Canvas();
        internal string LastError{get;private set;}
        internal double LastMilliseconds{get;private set;}

        private void Ensure(){
            if(dark!=null)return;
            dark=new Backdrop(Color.Black);light=new Backdrop(Color.White);sample=new Backdrop(Color.Black,true);
            dark.Show();light.Show();sample.Show();
        }
        // Create the hidden backdrops ahead of the first motion.
        internal unsafe void Prepare(){
            Ensure();
            var none=new int[64];
            fixed(int* p=none){Combine(p,p,new Size(8,8));Solid(p,new Size(8,8));}
        }
        // Give the memory of the last capture back while no window is moving.
        internal void Trim(){
            onDark.Dispose();onLight.Dispose();onSample.Dispose();WindowImage.Trim();
            if(dark==null)return;
            var small=new Size(64,64);Fit(dark,small);Fit(light,small);Fit(sample,small);
        }
        private static void Fit(Backdrop window,Size size){
            if(window.ClientSize==size)return;
            var screen=Forms.SystemInformation.VirtualScreen;
            SetWindowPos(window.Handle,IntPtr.Zero,screen.Left-size.Width-200,screen.Top-size.Height-200,size.Width,size.Height,0x14);
            window.Invalidate();window.Update();
        }
        // Size of the image Windows holds for a window, without copying it.
        internal Size Measure(IntPtr source){
            Ensure();IntPtr id=IntPtr.Zero;Size size;
            try{return DwmRegisterThumbnail(sample.Handle,source,out id)==0 && DwmQueryThumbnailSourceSize(id,out size)==0?size:Size.Empty;}
            finally{if(id!=IntPtr.Zero)DwmUnregisterThumbnail(id);}
        }
        private static IntPtr Preview(Backdrop target,IntPtr source,Box place){
            IntPtr id;
            if(DwmRegisterThumbnail(target.Handle,source,out id)!=0)throw new InvalidOperationException("No live preview for this window.");
            var props=new ThumbProps{Flags=1|4|8|0x10,Dest=place,Opacity=255,Visible=1,ClientOnly=0};
            if(DwmUpdateThumbnailProperties(id,ref props)!=0){DwmUnregisterThumbnail(id);throw new InvalidOperationException("Preview expired.");}
            return id;
        }
        // Pass opaque for a window that is known to have no see-through part.
        internal unsafe WindowImage Capture(IntPtr source,bool opaque=false){
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var previews=new System.Collections.Generic.List<IntPtr>(4);
            try{
                var size=Measure(source);
                if(size.Width<32 || size.Height<32 || size.Width>16000 || size.Height>16000)
                    throw new InvalidOperationException("Preview size unavailable.");
                var all=new Box(0,0,size.Width,size.Height);
                bool large=!opaque && (long)size.Width*size.Height>LargeArea,exact=!large && !opaque;
                Fit(dark,size);previews.Add(Preview(dark,source,all));
                if(large){
                    // A small copy over black and over white side by side shows whether any part
                    // of the window is see-through. Nearly always none is, and one copy is enough.
                    int w=size.Width/8,h=size.Height/8;
                    Fit(sample,new Size(w*2,h));
                    previews.Add(Preview(sample,source,new Box(0,0,w,h)));previews.Add(Preview(sample,source,new Box(w,0,w*2,h)));
                    DwmFlush();
                    onSample.Print(sample,new Size(w*2,h));
                    exact=!Opaque((int*)onSample.Bits,w,h);
                }
                if(exact){Fit(light,size);previews.Add(Preview(light,source,all));}
                if(exact || opaque)DwmFlush();
                onDark.Print(dark,size);
                if(exact)onLight.Print(light,size);
                var image=exact?Combine((int*)onDark.Bits,(int*)onLight.Bits,size):Solid((int*)onDark.Bits,size);
                LastMilliseconds=clock.Elapsed.TotalMilliseconds;
                return image;
            }catch(Exception ex){LastError=ex.Message;return null;}
            finally{foreach(var id in previews)DwmUnregisterThumbnail(id);}
        }
        private static unsafe bool Opaque(int* pixels,int w,int h){
            for(int y=0;y<h;y++){
                int* k=pixels+(long)y*w*2;int* q=k+w;
                for(int x=0;x<w;x++)
                    if(((q[x]>>8)&255)-((k[x]>>8)&255)>5 || (q[x]&255)-(k[x]&255)>5)return false;
            }
            return true;
        }
        private static unsafe WindowImage Solid(int* pixels,Size size){
            int w=size.Width,h=size.Height,tw=w+2;
            var image=new WindowImage{Width=tw,Height=h+2,Pixels=WindowImage.Rent(tw*(h+2)),Visible=new Rectangle(0,0,w,h),Source=size};
            image.ClearMargin();
            fixed(int* output=image.Pixels){
                int* to=output;
                System.Threading.Tasks.Parallel.For(0,h,y=>{
                    int* s=pixels+(long)y*w;int* d=to+(long)(y+1)*tw+1;
                    for(int x=0;x<w;x++)d[x]=s[x]|unchecked((int)0xFF000000);
                });
            }
            return image;
        }        // Over black the pixel is the premultiplied colour; over white it is colour + (1-alpha).
        internal static unsafe WindowImage Combine(int* pb,int* pw,Size size){
            int w=size.Width,h=size.Height;
            int left=w,top=h,right=-1,bottom=-1;
            var alpha=new byte[w*h];
            fixed(byte* pa=alpha){
                for(int y=0;y<h;y++){
                    int row=y*w;
                    for(int x=0;x<w;x++){
                        int i=row+x;int k=pb[i],q=pw[i];
                        int spread=(((q>>16)&255)-((k>>16)&255))+(((q>>8)&255)-((k>>8)&255))+((q&255)-(k&255));
                        int a=255-(spread+1)/3;
                        if(a<0)a=0;else if(a>255)a=255;
                        pa[i]=(byte)a;
                        if(a>6){
                            if(x<left)left=x;if(x>right)right=x;
                            if(y<top)top=y;if(y>bottom)bottom=y;
                        }
                    }
                }
            }
            if(right<left || bottom<top)throw new InvalidOperationException("The window has no visible content.");
            var visible=Rectangle.FromLTRB(left,top,right+1,bottom+1);
            int tw=visible.Width+2,th=visible.Height+2;
            var image=new WindowImage{Width=tw,Height=th,Pixels=WindowImage.Rent(tw*th),Visible=visible,Source=size};
            image.ClearMargin();
            fixed(byte* pa=alpha) fixed(int* po=image.Pixels){
                for(int y=0;y<visible.Height;y++){
                    int src=(visible.Top+y)*w+visible.Left,dst=(y+1)*tw+1;
                    for(int x=0;x<visible.Width;x++){
                        int a=pa[src+x],c=pb[src+x];
                        int r=(c>>16)&255,g=(c>>8)&255,bl=c&255;
                        if(r>a)r=a;if(g>a)g=a;if(bl>a)bl=a;
                        po[dst+x]=(a<<24)|(r<<16)|(g<<8)|bl;
                    }
                }
            }
            return image;
        }
        // DWM thumbnails have square corners; Windows 11 draws the window itself rounded.
        // Apply the same anti-aliased radius so the copy matches the real window exactly.
        internal static unsafe void RoundCorners(WindowImage image,double radius){
            int w=image.Visible.Width,h=image.Visible.Height;
            if(radius<1 || w<radius*2 || h<radius*2)return;
            int reach=(int)Math.Ceiling(radius);
            fixed(int* p=image.Pixels){
                for(int y=0;y<reach;y++)for(int x=0;x<reach;x++){
                    double dx=radius-(x+.5),dy=radius-(y+.5);
                    if(dx<=0 || dy<=0)continue;
                    double cover=radius-Math.Sqrt(dx*dx+dy*dy)+.5;
                    if(cover>=1)continue;
                    if(cover<0)cover=0;
                    Scale(p,image.Width,1+x,1+y,cover);
                    Scale(p,image.Width,w-x,1+y,cover);
                    Scale(p,image.Width,1+x,h-y,cover);
                    Scale(p,image.Width,w-x,h-y,cover);
                }
            }
        }
        static unsafe void Scale(int* p,int stride,int x,int y,double cover){
            int i=y*stride+x;uint c=(uint)p[i];
            uint a=(uint)((c>>24)*cover+.5),r=(uint)(((c>>16)&255)*cover+.5),g=(uint)(((c>>8)&255)*cover+.5),b=(uint)((c&255)*cover+.5);
            p[i]=(int)((a<<24)|(r<<16)|(g<<8)|b);
        }
        public void Dispose(){
            if(dark!=null){dark.Close();dark.Dispose();dark=null;}
            if(light!=null){light.Close();light.Dispose();light=null;}
            if(sample!=null){sample.Close();sample.Dispose();sample=null;}
            onDark.Dispose();onLight.Dispose();onSample.Dispose();WindowImage.Trim();
        }
    }
}
