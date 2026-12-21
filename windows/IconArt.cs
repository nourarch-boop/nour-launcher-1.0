using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NourLauncher {
    // An icon as Windows supplies it: straight (not premultiplied) BGRA, top row first.
    internal sealed class IconPixels {
        internal readonly int Width,Height;
        internal readonly byte[] Data;
        internal IconPixels(int width,int height,byte[] data){Width=width;Height=height;Data=data;}
        // The Shell hands out both kinds of alpha. A colour brighter than its alpha can only be straight.
        internal static IconPixels FromShell(int width,int height,byte[] data){
            bool any=false,straight=false;
            for(int i=0;i<data.Length;i+=4){
                byte a=data[i+3];any|=a!=0;
                if(data[i]>a || data[i+1]>a || data[i+2]>a)straight=true;
            }
            if(!any)for(int i=3;i<data.Length;i+=4)data[i]=255;
            else if(!straight)for(int i=0;i<data.Length;i+=4){
                int a=data[i+3];if(a==0 || a==255)continue;
                for(int c=0;c<3;c++)data[i+c]=(byte)Math.Min(255,(data[i+c]*255+a/2)/a);
            }
            return new IconPixels(width,height,data);
        }
        internal static IconPixels FromSource(BitmapSource source){
            if(source==null || source.PixelWidth<1 || source.PixelHeight<1)return null;
            var plain=source.Format==PixelFormats.Bgra32?source:new FormatConvertedBitmap(source,PixelFormats.Bgra32,null,0);
            var data=new byte[source.PixelWidth*source.PixelHeight*4];plain.CopyPixels(data,source.PixelWidth*4,0);
            return new IconPixels(source.PixelWidth,source.PixelHeight,data);
        }
        internal BitmapSource ToBitmap(){
            var image=BitmapSource.Create(Width,Height,96,96,PixelFormats.Bgra32,null,Data,Width*4);image.Freeze();return image;
        }
        internal int Alpha(int x,int y){return Data[(y*Width+x)*4+3];}
        // Tells whether two programs show the very same picture.
        internal ulong Print(){
            ulong print=14695981039346656037;foreach(byte part in Data)print=unchecked((print^part)*1099511628211);return print;
        }
    }
    // One icon on screen, exactly as wide as its tile. The shadow falls outside, where it takes no room.
    internal sealed class IconView:FrameworkElement {
        private readonly BitmapSource picture;
        private readonly BitmapSource[] inside;
        private readonly string name;
        private readonly bool tiled;
        internal IconView(BitmapSource picture,string name,bool tiled,double size){
            this.picture=picture;this.name=name;this.tiled=tiled;Dress(size);
        }
        // A folder, with up to nine of its apps.
        internal IconView(IEnumerable<BitmapSource> inside,double size){this.inside=inside.Take(9).ToArray();Dress(size);}
        private void Dress(double size){
            Width=Height=size;HorizontalAlignment=HorizontalAlignment.Center;VerticalAlignment=VerticalAlignment.Center;
            RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
        }
        internal static BitmapSource Choose(Entry entry,bool tiled){return entry==null?null:tiled?entry.Tile??entry.Icon:entry.Icon;}
        private static void Tile(DrawingContext d,BitmapSource picture,Rect at){
            double k=at.Width/IconArt.Tile.Width;
            d.DrawImage(picture,new Rect(at.X-IconArt.Tile.X*k,at.Y-IconArt.Tile.Y*k,IconArt.Canvas*k,IconArt.Canvas*k));
        }
        private static Brush Glass(byte top,byte bottom){return IconArt.Down(Color.FromArgb(top,255,255,255),Color.FromArgb(bottom,255,255,255));}
        private static readonly Brush glass=Glass(66,34),edge=DockGlass.Solid(70,255,255,255),plate=IconArt.Down(Color.FromRgb(127,143,166),Color.FromRgb(85,100,123));
        protected override void OnRender(DrawingContext d){
            double size=Math.Min(ActualWidth,ActualHeight);if(size<=0)return;
            var all=new Rect(0,0,size,size);
            d.DrawRectangle(Brushes.Transparent,null,all);
            if(inside!=null){
                d.DrawGeometry(glass,new Pen(edge,1),IconArt.Outline(new Rect(.5,.5,size-1,size-1)));
                double pad=size*.145,cell=(size-pad*2)/3.44,step=cell*1.22;
                for(int n=0;n<inside.Length;n++)if(inside[n]!=null){
                    var at=new Rect(pad+n%3*step,pad+n/3*step,cell,cell);
                    if(inside[n].PixelWidth==IconArt.Canvas)Tile(d,inside[n],at);else d.DrawImage(inside[n],at);
                }
            }else if(picture!=null){
                if(tiled && picture.PixelWidth==IconArt.Canvas)Tile(d,picture,all);
                else{double k=size/Math.Max(picture.PixelWidth,picture.PixelHeight),w=picture.PixelWidth*k,h=picture.PixelHeight*k;d.DrawImage(picture,new Rect((size-w)/2,(size-h)/2,w,h));}
            }else{
                d.DrawGeometry(plate,null,IconArt.Outline(all));
                var letter=new FormattedText(String.IsNullOrEmpty(name)?"?":name.Substring(0,1).ToUpper(CultureInfo.CurrentCulture),CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                    new Typeface("Georgia"),size*.56,Brushes.White,VisualTreeHelper.GetDpi(this).PixelsPerDip);
                d.DrawText(letter,new Point((size-letter.Width)/2,(size-letter.Height)/2));
            }
        }
    }
    // Every app on the same rounded tile, the way a Mac shows them. Artwork that is already a square
    // fills its tile, a round logo is continued to the corners, and a loose shape gets a plain tile.
    internal static class IconArt {
        internal const int Canvas=176;
        // The tile inside its picture. The rest is room for the shadow.
        internal static readonly Rect Tile=new Rect(10,7,156,156);
        internal enum Kind { Square, Round, Loose, Terminal, Page, Link }
        internal sealed class Shape {
            internal Int32Rect Solid,Loose;
            internal double Cover,LightEdge;
            internal bool Framed,BlankPage;
            internal Kind Kind;
        }
        private static double Light(byte[] d,int i){return (.0722*d[i]+.7152*d[i+1]+.2126*d[i+2])/255;}
        internal static Shape Read(IconPixels p){
            int w=p.Width,h=p.Height,l=w,t=h,r=-1,b=-1,ll=w,lt=h,lr=-1,lb=-1;long solid=0,white=0;
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                int i=(y*w+x)*4,a=p.Data[i+3];
                if(a>12){ll=Math.Min(ll,x);lr=Math.Max(lr,x);lt=Math.Min(lt,y);lb=Math.Max(lb,y);}
                if(a<128)continue;
                solid++;l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);b=Math.Max(b,y);
                if(p.Data[i]>236 && p.Data[i+1]>236 && p.Data[i+2]>236)white++;
            }
            var shape=new Shape{Kind=Kind.Loose};
            if(lr<0)return shape;
            shape.Loose=new Int32Rect(ll,lt,lr-ll+1,lb-lt+1);
            // Only thin lines or a faint glow: work with everything that shows.
            if(r<0){shape.Solid=shape.Loose;return shape;}
            shape.Solid=new Int32Rect(l,t,r-l+1,b-t+1);
            double bw=shape.Solid.Width,bh=shape.Solid.Height,aspect=bw/bh;
            shape.Cover=solid/(bw*bh);
            // Windows draws a thin frame around an icon that is much smaller than asked for.
            shape.Framed=w>=64 && shape.Loose.Width>w*.95 && shape.Loose.Height>h*.95 && Hollow(p);
            shape.BlankPage=aspect>.68 && aspect<.84 && shape.Cover>.94 && white>solid*.9;
            // The colour along the outline decides which tile lets the shape stand out.
            long edge=0,light=0;
            for(int y=t;y<=b;y++)for(int x=l;x<=r;x++){
                if(p.Alpha(x,y)<128)continue;
                if(x>l && x<r && y>t && y<b && p.Alpha(x-1,y)>=128 && p.Alpha(x+1,y)>=128 && p.Alpha(x,y-1)>=128 && p.Alpha(x,y+1)>=128)continue;
                edge++;if(Light(p.Data,(y*w+x)*4)>.7)light++;
            }
            shape.LightEdge=edge==0?0:light/(double)edge;
            if(aspect>.93 && aspect<1.075 && shape.Cover>.9 && Sides(p,shape.Solid,.3,.7))shape.Kind=Kind.Square;
            else if(aspect>.93 && aspect<1.075 && shape.Cover>.765 && shape.Cover<.82 && Disc(p,shape.Solid))shape.Kind=Kind.Round;
            else if(aspect>.8 && aspect<1.25 && shape.Cover>.985 && Plain(p,shape.Solid))shape.Kind=Kind.Square;
            return shape;
        }
        private static bool Hollow(IconPixels p){
            // Nothing between the frame and the small icon in the middle.
            int w=p.Width,h=p.Height,seen=0;
            for(int y=(int)(h*.06);y<h*.94;y++)for(int x=(int)(w*.06);x<w*.94;x++){
                bool middle=x>w*.33 && x<w*.67 && y>h*.33 && y<h*.67;
                if(!middle && p.Alpha(x,y)>12)seen++;
            }
            return seen==0;
        }
        private static bool Sides(IconPixels p,Int32Rect box,double from,double to){
            int inset=Math.Max(1,(int)(Math.Min(box.Width,box.Height)*.03));
            for(double k=from;k<=to;k+=.02){
                int x=box.X+(int)(k*(box.Width-1)),y=box.Y+(int)(k*(box.Height-1));
                if(p.Alpha(x,box.Y+inset)<128 || p.Alpha(x,box.Y+box.Height-1-inset)<128 || p.Alpha(box.X+inset,y)<128 || p.Alpha(box.X+box.Width-1-inset,y)<128)return false;
            }
            return true;
        }
        private static bool Disc(IconPixels p,Int32Rect box){
            double cx=box.X+box.Width/2.0,cy=box.Y+box.Height/2.0;int gaps=0,all=0;
            for(int angle=0;angle<360;angle+=3)for(double k=.1;k<.95;k+=.07){
                double a=angle*Math.PI/180;all++;
                if(p.Alpha((int)(cx+Math.Cos(a)*k*box.Width/2),(int)(cy+Math.Sin(a)*k*box.Height/2))<200)gaps++;
            }
            return gaps<all*.02;
        }
        // One colour along nearly the whole border, so the tile can carry on with it.
        private static bool Plain(IconPixels p,Int32Rect box){
            int first=((box.Y+2)*p.Width+box.X+2)*4,seen=0,other=0;
            for(double k=0;k<=1;k+=.05){
                int x=box.X+2+(int)(k*(box.Width-5)),y=box.Y+2+(int)(k*(box.Height-5));
                foreach(int i in new[]{((box.Y+2)*p.Width+x)*4,((box.Y+box.Height-3)*p.Width+x)*4,(y*p.Width+box.X+2)*4,(y*p.Width+box.X+box.Width-3)*4}){
                    seen++;bool same=true;
                    for(int c=0;c<3;c++)if(Math.Abs(p.Data[i+c]-p.Data[first+c])>14)same=false;
                    if(!same)other++;
                }
            }
            return other<=seen*.12;
        }
        private static Color Mix(Color a,Color b,double k){return Color.FromRgb((byte)(a.R+(b.R-a.R)*k),(byte)(a.G+(b.G-a.G)*k),(byte)(a.B+(b.B-a.B)*k));}
        private static Color Hex(uint rgb){return Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);}
        internal static Brush Down(Color top,Color bottom){var brush=new LinearGradientBrush(top,bottom,90);brush.Freeze();return brush;}
        // The corner that keeps bending into the side, as on a Mac, instead of a plain quarter circle.
        internal static Geometry Outline(Rect box,double corner=.225){
            double r=Math.Min(box.Width,box.Height)*corner,l=box.Left,t=box.Top,w=box.Right,h=box.Bottom;
            const double a=1.52866,b=1.08849,c=.86841,d=.63149,e=.37282,f=.16906,g=.07491;
            var path=new StreamGeometry();
            using(var s=path.Open()){
                s.BeginFigure(new Point(l+a*r,t),true,true);
                s.LineTo(new Point(w-a*r,t),true,true);
                s.BezierTo(new Point(w-b*r,t),new Point(w-c*r,t),new Point(w-d*r,t+g*r),true,true);
                s.BezierTo(new Point(w-e*r,t+f*r),new Point(w-f*r,t+e*r),new Point(w-g*r,t+d*r),true,true);
                s.BezierTo(new Point(w,t+c*r),new Point(w,t+b*r),new Point(w,t+a*r),true,true);
                s.LineTo(new Point(w,h-a*r),true,true);
                s.BezierTo(new Point(w,h-b*r),new Point(w,h-c*r),new Point(w-g*r,h-d*r),true,true);
                s.BezierTo(new Point(w-f*r,h-e*r),new Point(w-e*r,h-f*r),new Point(w-d*r,h-g*r),true,true);
                s.BezierTo(new Point(w-c*r,h),new Point(w-b*r,h),new Point(w-a*r,h),true,true);
                s.LineTo(new Point(l+a*r,h),true,true);
                s.BezierTo(new Point(l+b*r,h),new Point(l+c*r,h),new Point(l+d*r,h-g*r),true,true);
                s.BezierTo(new Point(l+e*r,h-f*r),new Point(l+f*r,h-e*r),new Point(l+g*r,h-d*r),true,true);
                s.BezierTo(new Point(l,h-c*r),new Point(l,h-b*r),new Point(l,h-a*r),true,true);
                s.LineTo(new Point(l,t+a*r),true,true);
                s.BezierTo(new Point(l,t+b*r),new Point(l,t+c*r),new Point(l+g*r,t+d*r),true,true);
                s.BezierTo(new Point(l+f*r,t+e*r),new Point(l+e*r,t+f*r),new Point(l+d*r,t+g*r),true,true);
                s.BezierTo(new Point(l+c*r,t),new Point(l+b*r,t),new Point(l+a*r,t),true,true);
            }
            path.Freeze();return path;
        }
        [ThreadStatic] private static BitmapSource shadow;
        private static BitmapSource Shadow(){
            if(shadow==null){
                var visual=new DrawingVisual{Effect=new System.Windows.Media.Effects.BlurEffect{Radius=9,KernelType=System.Windows.Media.Effects.KernelType.Gaussian}};
                using(var d=visual.RenderOpen())d.DrawGeometry(new SolidColorBrush(Color.FromArgb(92,8,12,20)),null,Outline(new Rect(Tile.X+2,Tile.Y+5,Tile.Width-4,Tile.Height-2)));
                shadow=Snap(visual);
            }
            return shadow;
        }
        private static BitmapSource Snap(Visual visual,int size=Canvas){
            var image=new RenderTargetBitmap(size,size,96,96,PixelFormats.Pbgra32);image.Render(visual);image.Freeze();return image;
        }
        // The icon alone, without the empty border that some of them come with.
        internal static BitmapSource Plain(IconPixels p){
            const int size=128;var box=Read(p).Loose;if(box.Width<1)return null;
            var visual=new DrawingVisual();RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
            double k=(double)size/Math.Max(box.Width,box.Height),w=box.Width*k,h=box.Height*k;
            using(var d=visual.RenderOpen())Place(d,p.ToBitmap(),p,box,new Rect((size-w)/2,(size-h)/2,w,h),1);
            return Snap(visual,size);
        }
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource,BitmapSource> windows=new System.Runtime.CompilerServices.ConditionalWeakTable<BitmapSource,BitmapSource>();
        // For a picture that does not come from the catalogue, such as a window's own icon.
        internal static BitmapSource Of(BitmapSource picture){
            if(picture==null)return null;
            return windows.GetValue(picture,x=>Make(IconPixels.FromSource(x))??x);
        }
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern uint PrivateExtractIcons(string file,int index,int width,int height,IntPtr[] icons,uint[] ids,uint count,uint flags);
        [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
        // The largest picture a program carries for itself.
        internal static BitmapSource FromFile(string path){
            if(String.IsNullOrEmpty(path) || path.Length>=260)return null;
            var icons=new IntPtr[1];
            try{
                if(PrivateExtractIcons(path,0,256,256,icons,new uint[1],1,0)!=1 || icons[0]==IntPtr.Zero)return null;
                var image=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icons[0],Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());image.Freeze();return image;
            }catch(Exception ex){if(ex is ArgumentException || ex is InvalidOperationException || ex is COMException)return null;throw;}
            finally{if(icons[0]!=IntPtr.Zero)DestroyIcon(icons[0]);}
        }
        internal static BitmapSource Make(IconPixels p,Kind? forced=null){
            var shape=p==null?new Shape{Kind=Kind.Page}:Read(p);
            var kind=forced??(shape.BlankPage?Kind.Page:shape.Kind);
            var visual=new DrawingVisual();RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.HighQuality);
            var outline=Outline(Tile);
            using(var d=visual.RenderOpen()){
                d.DrawImage(Shadow(),new Rect(0,0,Canvas,Canvas));
                d.PushClip(outline);
                bool dark=false;
                if(kind==Kind.Terminal){dark=true;d.DrawRectangle(Down(Hex(0x474B52),Hex(0x1E2126)),null,Tile);Glyph(d,"m6.5 16.5 5-5-5-5M13 17h5",Hex(0xF4F6F8),.78,1.9);}
                else if(kind==Kind.Page || kind==Kind.Link){
                    dark=true;d.DrawRectangle(Down(Hex(0x7F8FA6),Hex(0x55647B)),null,Tile);
                    Glyph(d,kind==Kind.Link?"M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20M2 12h20M12 2a14.5 14.5 0 0 0 0 20 14.5 14.5 0 0 0 0-20"
                        :"M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7ZM14 2v4a2 2 0 0 0 2 2h4M10 9H8M16 13H8M16 17H8",Hex(0xFFFFFF),.52,1.8);
                }
                else if(kind==Kind.Square){
                    var image=p.ToBitmap();var tone=Average(p,shape.Solid);dark=Brightness(tone)<.5;
                    d.DrawRectangle(new SolidColorBrush(tone),null,Tile);
                    // A little larger underneath, to colour corners the artwork rounds off more than the tile.
                    double bw=shape.Solid.Width,bh=shape.Solid.Height;
                    if(Math.Abs(bw/bh-1)<.075){Place(d,image,p,shape.Solid,Tile,1.09);Place(d,image,p,shape.Solid,Tile,1.012);}
                    else{d.DrawRectangle(new SolidColorBrush(At(p,shape.Solid.X+2,shape.Solid.Y+2)),null,Tile);Place(d,image,p,shape.Solid,Fit(bw,bh,1),1);}
                }
                else if(kind==Kind.Round){
                    var filled=Extend(p,shape.Solid);dark=Brightness(Average(p,shape.Solid))<.5;
                    d.DrawImage(filled.ToBitmap(),new Rect(Tile.X-.6,Tile.Y-.6,Tile.Width+1.2,Tile.Height+1.2));
                }
                else{
                    dark=shape.LightEdge>.5;
                    d.DrawRectangle(dark?Down(Hex(0x53585F),Hex(0x2C2F35)):Down(Hex(0xFFFFFF),Hex(0xE6E9EE)),null,Tile);
                    var box=shape.Solid.Width>0?shape.Solid:shape.Loose;
                    if(box.Width>0)Place(d,p.ToBitmap(),p,box,Fit(box.Width,box.Height,Math.Max(.62,.81-.17*shape.Cover)),1);
                }
                d.Pop();
                // Light catches the top edge; a hairline keeps a pale tile off a pale background.
                var edge=new LinearGradientBrush(Color.FromArgb((byte)(dark?96:0),255,255,255),Color.FromArgb((byte)(dark?20:0),255,255,255),90);
                var inner=Outline(new Rect(Tile.X+.75,Tile.Y+.75,Tile.Width-1.5,Tile.Height-1.5));
                d.DrawGeometry(null,new Pen(edge,1.5),inner);
                if(!dark)d.DrawGeometry(null,new Pen(new SolidColorBrush(Color.FromArgb(26,20,28,40)),1.2),inner);
            }
            return Snap(visual);
        }
        private static Rect Fit(double w,double h,double share){
            double k=Tile.Width*share/Math.Max(w,h),x=Tile.X+Tile.Width/2,y=Tile.Y+Tile.Height/2;
            return new Rect(x-w*k/2,y-h*k/2,w*k,h*k);
        }
        // The part of the picture inside box lands on target, scaled around its middle.
        private static void Place(DrawingContext d,BitmapSource image,IconPixels p,Int32Rect box,Rect target,double grow){
            double kx=target.Width/box.Width*grow,ky=target.Height/box.Height*grow,mx=box.X+box.Width/2.0,my=box.Y+box.Height/2.0;
            d.DrawImage(image,new Rect(target.X+target.Width/2-mx*kx,target.Y+target.Height/2-my*ky,p.Width*kx,p.Height*ky));
        }
        private static void Glyph(DrawingContext d,string path,Color colour,double share,double stroke){
            double k=Tile.Width*share/24;
            var shape=Geometry.Parse(path).Clone();shape.Transform=new MatrixTransform(k,0,0,k,Tile.X+Tile.Width/2-12*k,Tile.Y+Tile.Height/2-12*k);
            d.DrawGeometry(null,new Pen(new SolidColorBrush(colour),stroke*k){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round},shape);
        }
        private static Color At(IconPixels p,int x,int y){int i=(y*p.Width+x)*4;return Color.FromRgb(p.Data[i+2],p.Data[i+1],p.Data[i]);}
        private static double Brightness(Color c){return (.2126*c.R+.7152*c.G+.0722*c.B)/255;}
        private static Color Average(IconPixels p,Int32Rect box){
            double r=0,g=0,b=0,n=0;
            for(int y=box.Y;y<box.Y+box.Height;y+=2)for(int x=box.X;x<box.X+box.Width;x+=2){
                int i=(y*p.Width+x)*4;double a=p.Data[i+3];b+=p.Data[i]*a;g+=p.Data[i+1]*a;r+=p.Data[i+2]*a;n+=a;
            }
            return n==0?Colors.Gray:Color.FromRgb((byte)(r/n),(byte)(g/n),(byte)(b/n));
        }
        // Continue the colour of a round logo's rim to the corners of the tile.
        private static IconPixels Extend(IconPixels p,Int32Rect box){
            const int turn=360,size=256;var rim=new double[turn,3];
            double cx=box.X+(box.Width-1)/2.0,cy=box.Y+(box.Height-1)/2.0,rx=box.Width/2.0,ry=box.Height/2.0;
            for(int n=0;n<turn;n++){
                double a=n*Math.PI/180,count=0;
                for(double k=.90;k<=.965;k+=.02){var c=At(p,(int)Math.Round(cx+Math.Cos(a)*rx*k),(int)Math.Round(cy+Math.Sin(a)*ry*k));rim[n,0]+=c.B;rim[n,1]+=c.G;rim[n,2]+=c.R;count++;}
                for(int c=0;c<3;c++)rim[n,c]/=count;
            }
            var soft=new double[turn,3];
            for(int n=0;n<turn;n++)for(int c=0;c<3;c++){
                var near=new List<double>();for(int k=-24;k<=24;k+=2)near.Add(rim[(n+k+turn)%turn,c]);near.Sort();
                double sum=0;for(int k=6;k<near.Count-6;k++)sum+=near[k];soft[n,c]=sum/(near.Count-12);
            }
            var data=new byte[size*size*4];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++){
                double u=(x+.5)/size*2-1,v=(y+.5)/size*2-1,far=Math.Sqrt(u*u+v*v),angle=Math.Atan2(v,u)*180/Math.PI;if(angle<0)angle+=360;
                int n=(int)angle%turn,m=(n+1)%turn;double part=angle-Math.Floor(angle);int i=(y*size+x)*4;
                double sx=cx+u*rx,sy=cy+v*ry,inside=Math.Max(0,Math.Min(1,(.985-far)*rx/2));
                double[] art={0,0,0};double alpha=0;
                if(inside>0){
                    int x0=(int)Math.Floor(sx),y0=(int)Math.Floor(sy);double fx=sx-x0,fy=sy-y0;
                    for(int q=0;q<4;q++){
                        int px=Math.Max(0,Math.Min(p.Width-1,x0+(q&1))),py=Math.Max(0,Math.Min(p.Height-1,y0+(q>>1))),j=(py*p.Width+px)*4;
                        double k=((q&1)==0?1-fx:fx)*((q>>1)==0?1-fy:fy)*p.Data[j+3]/255.0;alpha+=k;for(int c=0;c<3;c++)art[c]+=p.Data[j+c]*k;
                    }
                }
                for(int c=0;c<3;c++){
                    double ground=soft[n,c]*(1-part)+soft[m,c]*part;
                    data[i+c]=(byte)Math.Max(0,Math.Min(255,art[c]*inside+ground*(1-alpha*inside)));
                }
                data[i+3]=255;
            }
            return new IconPixels(size,size,data);
        }
    }
}
