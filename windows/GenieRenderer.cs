using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace NourLauncher {
    // Shape of the effect. Progress 0 is the window, 1 is the dock tile. Everything here is
    // pure arithmetic in screen pixels so it can be tested without a GPU.
    internal static class Genie {
        internal const int Rows=160,Columns=8;
        internal static double Smooth(double x){
            if(x<=0)return 0;if(x>=1)return 1;
            return x*x*x*(x*(6*x-15)+10);
        }
        static double Mix(double a,double b,double t){return a+(b-a)*t;}
        // The window fades only while it enters the tile, so the shape stays solid while it travels.
        internal static float Opacity(double progress){return progress>=1?0f:(float)(1-Smooth((progress-.80)/.20));}
        // The minimized shape keeps the window's proportions inside the tile.
        internal static RectangleF Fit(RectangleF window,RectangleF tile){
            if(window.Width<=0 || window.Height<=0)return tile;
            double scale=Math.Min(tile.Width/window.Width,tile.Height/window.Height);
            float w=(float)(window.Width*scale),h=(float)(window.Height*scale);
            return new RectangleF(tile.Left+(tile.Width-w)/2,tile.Top+(tile.Height-h)/2,w,h);
        }
        // Coordinates are rotated so that the dock always lies toward +y.
        static void ToCanon(string edge,double x,double y,out double cx,out double cy){
            switch(edge){
                case "Top":cx=x;cy=-y;break;
                case "Left":cx=y;cy=-x;break;
                case "Right":cx=y;cy=x;break;
                default:cx=x;cy=y;break;
            }
        }
        static void FromCanon(string edge,double cx,double cy,out double x,out double y){
            switch(edge){
                case "Top":x=cx;y=-cy;break;
                case "Left":x=-cy;y=cx;break;
                case "Right":x=cy;y=cx;break;
                default:x=cx;y=cy;break;
            }
        }
        static void TextureFromCanon(string edge,double cu,double cv,out double u,out double v){
            switch(edge){
                case "Top":u=cu;v=1-cv;break;
                case "Left":u=1-cv;v=cu;break;
                case "Right":u=cv;v=cu;break;
                default:u=cu;v=cv;break;
            }
        }
        struct Span{internal double L,T,R,B;}
        static Span Canon(string edge,RectangleF r){
            double x1,y1,x2,y2;ToCanon(edge,r.Left,r.Top,out x1,out y1);ToCanon(edge,r.Right,r.Bottom,out x2,out y2);
            return new Span{L=Math.Min(x1,x2),R=Math.Max(x1,x2),T=Math.Min(y1,y2),B=Math.Max(y1,y2)};
        }
        internal static int VertexCount{get{return Rows*Columns*6;}}
        // Fills positions and texture coordinates (pairs of floats) for a triangle list.
        // The rows run toward the dock; both sides follow an S-curve into the tile.
        internal static void Build(RectangleF window,RectangleF tile,string edge,double progress,float[] position,float[] texture){
            var w=Canon(edge,window);var i=Canon(edge,tile);
            double p=Math.Max(0,Math.Min(1,progress));
            double bend=Smooth(p/.42);
            double top=Mix(w.T,i.T,Smooth((p-.30)/.70));
            double bottom=Mix(w.B,i.B,Smooth((p-.06)/.60));
            double travel=i.T-w.T;
            // A tile beside or above the window has no room for a funnel: shrink directly instead.
            bool funnel=travel>.25*(w.B-w.T);
            var xl=new double[Rows+1];var xr=new double[Rows+1];var ys=new double[Rows+1];
            for(int r=0;r<=Rows;r++){
                double v=(double)r/Rows;
                double y,f;
                if(funnel){
                    y=Mix(top,bottom,v);
                    f=Smooth((y-w.T)/travel)*bend;
                }else{
                    double s=Smooth(p);
                    y=Mix(Mix(w.T,i.T,s),Mix(w.B,i.B,s),v);
                    f=s;
                }
                ys[r]=y;xl[r]=Mix(w.L,i.L,f);xr[r]=Mix(w.R,i.R,f);
            }
            int n=0;
            for(int r=0;r<Rows;r++){
                for(int c=0;c<Columns;c++){
                    double c0=(double)c/Columns,c1=(double)(c+1)/Columns;
                    double v0=(double)r/Rows,v1=(double)(r+1)/Rows;
                    Put(edge,position,texture,ref n,Mix(xl[r],xr[r],c0),ys[r],c0,v0);
                    Put(edge,position,texture,ref n,Mix(xl[r],xr[r],c1),ys[r],c1,v0);
                    Put(edge,position,texture,ref n,Mix(xl[r+1],xr[r+1],c1),ys[r+1],c1,v1);
                    Put(edge,position,texture,ref n,Mix(xl[r],xr[r],c0),ys[r],c0,v0);
                    Put(edge,position,texture,ref n,Mix(xl[r+1],xr[r+1],c1),ys[r+1],c1,v1);
                    Put(edge,position,texture,ref n,Mix(xl[r+1],xr[r+1],c0),ys[r+1],c0,v1);
                }
            }
        }
        static void Put(string edge,float[] position,float[] texture,ref int n,double cx,double cy,double cu,double cv){
            double x,y,u,v;FromCanon(edge,cx,cy,out x,out y);TextureFromCanon(edge,cu,cv,out u,out v);
            position[n]=(float)x;position[n+1]=(float)y;texture[n]=(float)u;texture[n+1]=(float)v;n+=2;
        }
        internal static RectangleF Lerp(RectangleF a,RectangleF b,double t){
            return RectangleF.FromLTRB((float)Mix(a.Left,b.Left,t),(float)Mix(a.Top,b.Top,t),(float)Mix(a.Right,b.Right,t),(float)Mix(a.Bottom,b.Bottom,t));
        }
    }

    internal sealed class GenieJob {
        internal WindowImage Image;
        internal IntPtr Handle;
        // The window the motion is drawn directly behind, or -1 to draw it above everything.
        internal IntPtr Below=new IntPtr(-1);
        // Visible window content at the window end of the motion, in screen pixels.
        internal RectangleF Window;
        internal RectangleF Tile;
        internal string Edge="Bottom";
        internal bool Minimize;
        internal int Duration=440;
        internal Rectangle Bounds;
        // Run once on the UI thread: Covered when the overlay hides the real window,
        // Landed when a restore reaches the window, Done when the overlay is clear again.
        internal Action Covered,Landed,Done;
        // Read on the render thread after Landed: the real window's visible bounds, or null.
        internal Func<RectangleF?> Settle;
        // Keep: hold the uploaded image on the GPU under Key for the later restore.
        // FromCache: draw the image kept under Key instead of uploading Image.
        internal string Key;
        internal bool Keep,FromCache;
        internal volatile bool Cancelled;
        internal volatile bool LandedApplied;
        internal readonly List<double> Intervals=new List<double>();
        internal RectangleF Final;
        internal double Correction;
        internal string Error;
        // Time from the request to the overlay covering the window.
        internal readonly Stopwatch Since=Stopwatch.StartNew();
        internal double CoveredAfter;
        private int coveredRun,landedRun;
        internal void RunCovered(){
            // Once the motion has landed (or was cut short), covering it would undo the landing.
            if(Thread.VolatileRead(ref landedRun)!=0)return;
            if(Interlocked.Exchange(ref coveredRun,1)!=0)return;
            CoveredAfter=Since.Elapsed.TotalMilliseconds;
            if(Covered!=null)Covered();
        }
        internal void RunLanded(){
            if(Interlocked.Exchange(ref landedRun,1)!=0)return;
            try{if(Landed!=null)Landed();}finally{LandedApplied=true;}
        }
        internal RectangleF Mesh{get{var r=Window;r.Inflate(1,1);return r;}}
    }

    // A transparent, click-through OpenGL surface. A dedicated thread renders each motion
    // in step with the display, so it runs at the monitor's full refresh rate.
    internal sealed class GenieOverlay : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct PixelFormat {
            internal ushort Size,Version;internal uint Flags;internal byte Type,ColorBits,RedBits,RedShift,GreenBits,GreenShift,BlueBits,BlueShift,
                AlphaBits,AlphaShift,AccumBits,AccumRed,AccumGreen,AccumBlue,AccumAlpha,DepthBits,StencilBits,AuxBuffers,LayerType,Reserved;
            internal uint LayerMask,VisibleMask,DamageMask;
        }
        [StructLayout(LayoutKind.Sequential)] struct BlurBehind {internal uint Flags;internal int Enable;internal IntPtr Region;internal int TransitionOnMaximized;}
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr hwnd,uint key,byte alpha,uint flags);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int command);
        [DllImport("gdi32.dll")] static extern int ChoosePixelFormat(IntPtr dc,ref PixelFormat format);
        [DllImport("gdi32.dll")] static extern bool SetPixelFormat(IntPtr dc,int index,ref PixelFormat format);
        [DllImport("gdi32.dll")] static extern bool SwapBuffers(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("dwmapi.dll")] static extern int DwmEnableBlurBehindWindow(IntPtr hwnd,ref BlurBehind blur);
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("opengl32.dll")] static extern IntPtr wglCreateContext(IntPtr dc);
        [DllImport("opengl32.dll")] static extern bool wglMakeCurrent(IntPtr dc,IntPtr context);
        [DllImport("opengl32.dll")] static extern bool wglDeleteContext(IntPtr context);
        [DllImport("opengl32.dll")] static extern IntPtr wglGetProcAddress(string name);
        [DllImport("opengl32.dll")] static extern IntPtr glGetString(uint name);
        [DllImport("opengl32.dll")] static extern void glGetIntegerv(uint name,out int value);
        [DllImport("opengl32.dll")] static extern uint glGetError();
        [DllImport("opengl32.dll")] static extern void glViewport(int x,int y,int w,int h);
        [DllImport("opengl32.dll")] static extern void glClearColor(float r,float g,float b,float a);
        [DllImport("opengl32.dll")] static extern void glClear(uint mask);
        [DllImport("opengl32.dll")] static extern void glEnable(uint cap);
        [DllImport("opengl32.dll")] static extern void glBlendFunc(uint source,uint destination);
        [DllImport("opengl32.dll")] static extern void glGenTextures(int n,out uint texture);
        [DllImport("opengl32.dll")] static extern void glDeleteTextures(int n,ref uint texture);
        [DllImport("opengl32.dll")] static extern void glBindTexture(uint target,uint texture);
        [DllImport("opengl32.dll")] static extern void glTexParameteri(uint target,uint name,int value);
        [DllImport("opengl32.dll")] static extern void glTexParameterf(uint target,uint name,float value);
        [DllImport("opengl32.dll")] static extern void glTexImage2D(uint target,int level,int internalFormat,int w,int h,int border,uint format,uint type,IntPtr data);
        [DllImport("opengl32.dll")] static extern void glMatrixMode(uint mode);
        [DllImport("opengl32.dll")] static extern void glLoadIdentity();
        [DllImport("opengl32.dll")] static extern void glOrtho(double l,double r,double b,double t,double n,double f);
        [DllImport("opengl32.dll")] static extern void glColor4f(float r,float g,float b,float a);
        [DllImport("opengl32.dll")] static extern void glEnableClientState(uint array);
        [DllImport("opengl32.dll")] static extern void glVertexPointer(int size,uint type,int stride,IntPtr data);
        [DllImport("opengl32.dll")] static extern void glTexCoordPointer(int size,uint type,int stride,IntPtr data);
        [DllImport("opengl32.dll")] static extern void glDrawArrays(uint mode,int first,int count);
        [DllImport("opengl32.dll")] static extern void glFinish();
        delegate int SwapIntervalProc(int interval);
        const uint Texture2D=0x0DE1;

        private sealed class Surface : Forms.Form {
            internal Surface(){
                FormBorderStyle=Forms.FormBorderStyle.None;ShowInTaskbar=false;StartPosition=Forms.FormStartPosition.Manual;
                AutoScaleMode=Forms.AutoScaleMode.None;TopMost=true;Text="Nour window motion";
                var screen=Forms.SystemInformation.VirtualScreen;Bounds=new Rectangle(screen.Left,screen.Top,64,64);
            }
            protected override bool ShowWithoutActivation{get{return true;}}
            protected override Forms.CreateParams CreateParams{
                get{
                    var p=base.CreateParams;p.ClassStyle|=0x20;
                    // Layered + transparent: invisible to the mouse. No activation, no taskbar entry.
                    p.ExStyle|=0x80000|0x20|0x08000000|0x80;return p;
                }
            }
            protected override void OnPaintBackground(Forms.PaintEventArgs e){}
            protected override void OnPaint(Forms.PaintEventArgs e){}
        }

        private readonly Dispatcher ui;
        private Surface surface;
        private IntPtr hwnd,dc,context;
        private Thread thread;
        private readonly AutoResetEvent wake=new AutoResetEvent(false);
        private readonly ManualResetEvent started=new ManualResetEvent(false);
        private volatile GenieJob pending;
        private volatile bool exiting;
        private int maxTexture;
        private readonly float[] positions=new float[Genie.VertexCount*2],coords=new float[Genie.VertexCount*2];
        // Images of windows minimized from the dock, owned by the render thread.
        private readonly Dictionary<string,uint> kept=new Dictionary<string,uint>();
        private readonly System.Collections.Concurrent.ConcurrentQueue<string> discard=new System.Collections.Concurrent.ConcurrentQueue<string>();
        internal void Forget(string key){if(key!=null){discard.Enqueue(key);}}
        internal string Error{get;private set;}
        internal string Renderer{get;private set;}
        internal bool Available{get;private set;}

        internal GenieOverlay(Dispatcher ui){this.ui=ui;}
        internal bool Start(){
            try{
                surface=new Surface();hwnd=surface.Handle;
                SetLayeredWindowAttributes(hwnd,0,0,2);
                var region=CreateRectRgn(0,0,-1,-1);
                var blur=new BlurBehind{Flags=1|2,Enable=1,Region=region};
                int hr=DwmEnableBlurBehindWindow(hwnd,ref blur);DeleteObject(region);
                if(hr!=0)throw new InvalidOperationException("Transparent window composition is unavailable.");
                thread=new Thread(Loop){IsBackground=true,Name="Nour window motion",Priority=ThreadPriority.AboveNormal};
                thread.Start();
                if(!started.WaitOne(4000))throw new InvalidOperationException("The graphics device did not respond.");
                if(!Available)throw new InvalidOperationException(Error??"OpenGL is unavailable.");
                return true;
            }catch(Exception ex){Error=ex.Message;Available=false;return false;}
        }
        private void Loop(){
            try{
                dc=GetDC(hwnd);
                var format=new PixelFormat{Size=(ushort)Marshal.SizeOf(typeof(PixelFormat)),Version=1,Flags=0x4|0x20|0x1|0x8000,ColorBits=32,AlphaBits=8};
                int index=ChoosePixelFormat(dc,ref format);
                if(index==0 || !SetPixelFormat(dc,index,ref format))throw new InvalidOperationException("No transparent OpenGL pixel format.");
                context=wglCreateContext(dc);
                if(context==IntPtr.Zero || !wglMakeCurrent(dc,context))throw new InvalidOperationException("OpenGL context unavailable.");
                Renderer=Marshal.PtrToStringAnsi(glGetString(0x1F01))+" / "+Marshal.PtrToStringAnsi(glGetString(0x1F02));
                var swap=wglGetProcAddress("wglSwapIntervalEXT");
                if(swap!=IntPtr.Zero)((SwapIntervalProc)Marshal.GetDelegateForFunctionPointer(swap,typeof(SwapIntervalProc)))(1);
                glGetIntegerv(0x0D33,out maxTexture);
                glEnable(Texture2D);glEnable(0x0BE2);glBlendFunc(1,0x0303);
                glEnableClientState(0x8074);glEnableClientState(0x8078);
                Warm();
                Available=true;
            }catch(Exception ex){Error=ex.Message;Available=false;}
            started.Set();
            if(!Available)return;
            while(true){
                wake.WaitOne();
                if(exiting)break;
                Discard();
                var job=pending;pending=null;
                if(job!=null)Run(job);
            }
            foreach(var texture in kept.Values){uint t=texture;glDeleteTextures(1,ref t);}
            kept.Clear();
            wglMakeCurrent(IntPtr.Zero,IntPtr.Zero);
            if(context!=IntPtr.Zero)wglDeleteContext(context);
        }
        // UI thread: place the transparent surface over the motion and hand the job over.
        internal void Play(GenieJob job){
            SetLayeredWindowAttributes(hwnd,0,0,2);
            var b=job.Bounds;
            SetWindowPos(hwnd,job.Below,b.Left,b.Top,b.Width,b.Height,0x0010|0x0040);
            pending=job;wake.Set();
        }
        // UI thread: hide at once, without waiting for the render thread.
        internal void Conceal(){SetLayeredWindowAttributes(hwnd,0,0,2);}
        internal void Hide(){if(pending==null)ShowWindow(hwnd,0);}

        // Compile the drawing path and let the driver prepare its pipeline while nothing is
        // visible, so the first real motion starts as quickly as later ones.
        private void Warm(){
            var image=new WindowImage{Width=66,Height=66,Pixels=new int[66*66],Visible=new Rectangle(0,0,64,64),Source=new Size(64,64)};
            var job=new GenieJob{Image=image,Window=new RectangleF(0,0,64,64),Tile=new RectangleF(16,200,16,16),Bounds=new Rectangle(0,0,64,256)};
            glViewport(0,0,64,64);
            uint texture=Upload(image);
            for(int i=0;i<3;i++){Draw(job,job.Mesh,i/2.0,1);SwapBuffers(dc);}
            glFinish();
            glDeleteTextures(1,ref texture);
            glClearColor(0,0,0,0);glClear(0x4000);SwapBuffers(dc);
        }
        private void Present(){SwapBuffers(dc);DwmFlush();}
        private void Post(Action action){
            if(action==null || ui.HasShutdownStarted)return;
            ui.BeginInvoke(DispatcherPriority.Send,action);
        }
        private unsafe void Draw(GenieJob job,RectangleF window,double progress,float alpha){
            glClearColor(0,0,0,0);glClear(0x4000);
            if(alpha<=0)return;
            Genie.Build(window,job.Tile,job.Edge,progress,positions,coords);
            glColor4f(alpha,alpha,alpha,alpha);
            fixed(float* p=positions) fixed(float* t=coords){
                glVertexPointer(2,0x1406,0,(IntPtr)p);
                glTexCoordPointer(2,0x1406,0,(IntPtr)t);
                glDrawArrays(0x0004,0,Genie.VertexCount);
            }
        }
        private uint Upload(WindowImage image){
            if(image.Width>maxTexture || image.Height>maxTexture)throw new InvalidOperationException("Window too large for the graphics device.");
            uint texture;glGenTextures(1,out texture);glBindTexture(Texture2D,texture);
            glTexParameteri(Texture2D,0x8191,1);                 // generate mipmaps for smooth shrinking
            glTexParameteri(Texture2D,0x2801,0x2703);            // trilinear minification
            glTexParameteri(Texture2D,0x2800,0x2601);            // linear magnification
            glTexParameteri(Texture2D,0x2802,0x812F);glTexParameteri(Texture2D,0x2803,0x812F);
            glTexParameterf(Texture2D,0x84FE,8f);                // anisotropic filtering where supported
            var handle=GCHandle.Alloc(image.Pixels,GCHandleType.Pinned);
            try{glTexImage2D(Texture2D,0,0x8058,image.Width,image.Height,0,0x80E1,0x1401,handle.AddrOfPinnedObject());}
            finally{handle.Free();}
            glGetError();
            return texture;
        }
        private void Discard(){
            string key;
            while(discard.TryDequeue(out key)){
                uint texture;
                if(kept.TryGetValue(key,out texture)){glDeleteTextures(1,ref texture);kept.Remove(key);}
            }
        }
        private void Run(GenieJob job){
            uint texture=0;
            try{
                var b=job.Bounds;
                glViewport(0,0,b.Width,b.Height);
                glMatrixMode(0x1701);glLoadIdentity();glOrtho(b.Left,b.Right,b.Bottom,b.Top,-1,1);
                glMatrixMode(0x1700);glLoadIdentity();
                if(job.FromCache){
                    if(!kept.TryGetValue(job.Key,out texture))throw new InvalidOperationException("The kept window image is gone.");
                    kept.Remove(job.Key);glBindTexture(Texture2D,texture);
                }else{
                    texture=Upload(job.Image);
                    // Only the GPU copy is needed from here on.
                    job.Image.Recycle();
                }
                double first=job.Minimize?0:1;
                // Prime while still invisible so the surface already has its size and first frame.
                for(int i=0;i<2 && !job.Cancelled;i++){Draw(job,job.Mesh,first,Genie.Opacity(first));Present();}
                if(job.Cancelled)return;
                SetLayeredWindowAttributes(hwnd,0,255,2);
                Draw(job,job.Mesh,first,Genie.Opacity(first));Present();
                Post(job.RunCovered);
                var clock=Stopwatch.StartNew();double last=0;
                while(!job.Cancelled){
                    double now=clock.Elapsed.TotalMilliseconds;
                    double t=Math.Min(1,now/job.Duration);
                    double p=job.Minimize?t:1-t;
                    Draw(job,job.Mesh,p,Genie.Opacity(p));Present();
                    double after=clock.Elapsed.TotalMilliseconds;job.Intervals.Add(after-last);last=after;
                    if(t>=1)break;
                }
                if(!job.Minimize && !job.Cancelled)Land(job);
            }catch(Exception ex){job.Error=ex.Message;}
            finally{
                try{glClearColor(0,0,0,0);glClear(0x4000);Present();}catch{}
                SetLayeredWindowAttributes(hwnd,0,0,2);
                if(texture!=0){
                    // Even an interrupted minimize leaves the window minimized, so keep its image.
                    if(job.Keep && job.Key!=null){
                        uint old;
                        if(kept.TryGetValue(job.Key,out old) && old!=texture)glDeleteTextures(1,ref old);
                        kept[job.Key]=texture;
                    }else glDeleteTextures(1,ref texture);
                }
                Post(job.Done);
            }
        }
        // Hold the final frame until the real window is in place, glide to its exact bounds
        // if they differ, then dissolve into it. The real window never moves on its own.
        private void Land(GenieJob job){
            Post(job.RunLanded);
            var target=job.Window;RectangleF? previous=null;int steady=0;
            var wait=Stopwatch.StartNew();
            while(!job.Cancelled && wait.ElapsedMilliseconds<450){
                Draw(job,job.Mesh,0,1);Present();
                if(!job.LandedApplied || job.Settle==null)continue;
                var actual=job.Settle();
                // Three equal readings, a few frames, also give the app time to paint.
                steady=actual.HasValue && previous.HasValue && Near(actual.Value,previous.Value,.5)?steady+1:0;
                previous=actual;
                if(steady>=2){target=actual.Value;break;}
            }
            job.Final=target;
            job.Correction=Math.Max(Math.Max(Math.Abs(target.Left-job.Window.Left),Math.Abs(target.Top-job.Window.Top)),
                Math.Max(Math.Abs(target.Right-job.Window.Right),Math.Abs(target.Bottom-job.Window.Bottom)));
            if(job.Correction>.75)Glide(job,job.Window,target,Math.Min(140,60+job.Correction*2),false);
            Glide(job,target,target,110,true);
        }
        private void Glide(GenieJob job,RectangleF from,RectangleF to,double milliseconds,bool fade){
            var clock=Stopwatch.StartNew();
            while(!job.Cancelled){
                double t=Math.Min(1,clock.Elapsed.TotalMilliseconds/milliseconds),s=Genie.Smooth(t);
                var r=Genie.Lerp(from,to,s);r.Inflate(1,1);
                Draw(job,r,0,fade?(float)(1-s):1);Present();
                if(t>=1)break;
            }
        }
        static bool Near(RectangleF a,RectangleF b,double tolerance){
            return Math.Abs(a.Left-b.Left)<=tolerance && Math.Abs(a.Top-b.Top)<=tolerance && Math.Abs(a.Right-b.Right)<=tolerance && Math.Abs(a.Bottom-b.Bottom)<=tolerance;
        }
        public void Dispose(){
            exiting=true;wake.Set();
            if(thread!=null && !thread.Join(2000))Debug.WriteLine("Window motion thread did not stop.");
            if(surface!=null){surface.Close();surface.Dispose();surface=null;}
        }
    }
}
