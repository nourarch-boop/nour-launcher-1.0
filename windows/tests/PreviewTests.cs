using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace NourLauncher {
    internal static class PreviewTests {
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int which,out Rect area,int bytes);
        [StructLayout(LayoutKind.Sequential)] struct Rect{internal int L,T,R,B;}
        static void Check(bool value,string message){
            if(!value)throw new Exception("FAIL "+message);
            Console.WriteLine("PASS "+message);
        }
        static void Pump(int milliseconds){
            var clock=Stopwatch.StartNew();
            do{Forms.Application.DoEvents();Thread.Sleep(2);}while(clock.ElapsedMilliseconds<milliseconds);
        }
        static Color Sample(int x,int y){
            using(var pixel=new Bitmap(1,1))using(var g=Graphics.FromImage(pixel)){
                g.CopyFromScreen(x,y,0,0,pixel.Size);return pixel.GetPixel(0,0);
            }
        }
        static RectangleF Extent(float[] position){
            float l=float.MaxValue,t=float.MaxValue,r=float.MinValue,b=float.MinValue;
            for(int i=0;i<position.Length;i+=2){l=Math.Min(l,position[i]);r=Math.Max(r,position[i]);t=Math.Min(t,position[i+1]);b=Math.Max(b,position[i+1]);}
            return RectangleF.FromLTRB(l,t,r,b);
        }
        static bool Near(RectangleF a,RectangleF b,double tolerance){
            return Math.Abs(a.Left-b.Left)<=tolerance && Math.Abs(a.Top-b.Top)<=tolerance && Math.Abs(a.Right-b.Right)<=tolerance && Math.Abs(a.Bottom-b.Bottom)<=tolerance;
        }
        static void CheckGeometry(){
            var pos=new float[Genie.VertexCount*2];var tex=new float[Genie.VertexCount*2];
            var window=new RectangleF(400,200,1400,900);
            var tiles=new Dictionary<string,RectangleF>{
                {"Bottom",new RectangleF(1500,2080,50,50)},{"Top",new RectangleF(900,20,50,50)},
                {"Left",new RectangleF(20,1000,50,50)},{"Right",new RectangleF(3760,600,50,50)}};
            foreach(var pair in tiles){
                var tile=Genie.Fit(window,pair.Value);
                var room=RectangleF.Inflate(pair.Value,.01f,.01f);
                Check(Math.Abs(tile.Width/tile.Height-window.Width/window.Height)<.01 && room.Contains(tile),pair.Key+": end shape keeps the window's proportions inside the tile");
                Genie.Build(window,tile,pair.Key,0,pos,tex);
                Check(Near(Extent(pos),window,.01),pair.Key+": first frame covers exactly the window");
                // The texel nearest the window's top-left corner must be the image's top-left.
                int best=0;double distance=double.MaxValue;
                for(int i=0;i<pos.Length;i+=2){double d=Math.Abs(pos[i]-window.Left)+Math.Abs(pos[i+1]-window.Top);if(d<distance){distance=d;best=i;}}
                Check(tex[best]<.01 && tex[best+1]<.01,pair.Key+": image is upright at the window");
                Genie.Build(window,tile,pair.Key,1,pos,tex);
                Check(Near(Extent(pos),tile,.01),pair.Key+": last frame lands exactly on the tile");
                // Every frame at 160 Hz for 440 ms: steady motion that eases in and out.
                int frames=(int)Math.Round(.44*160);double previous=0;var prior=new float[pos.Length];
                Genie.Build(window,tile,pair.Key,0,prior,tex);
                var steps=new List<double>();
                for(int f=1;f<=frames;f++){
                    Genie.Build(window,tile,pair.Key,(double)f/frames,pos,tex);
                    double move=0;for(int i=0;i<pos.Length;i++)move=Math.Max(move,Math.Abs(pos[i]-prior[i]));
                    steps.Add(move);Array.Copy(pos,prior,pos.Length);previous=move;
                }
                double peak=steps.Max();
                Check(steps.First()<peak*.12 && steps.Last()<peak*.12,pair.Key+string.Format(": starts and settles gently (first {0:F1}, last {1:F1}, peak {2:F1} px per frame)",steps.First(),steps.Last(),peak));
                int jumps=0;for(int i=1;i<steps.Count;i++)if(steps[i]>steps[i-1]*1.6+2)jumps++;
                Check(jumps==0,pair.Key+": no sudden jumps between consecutive frames");
            }
            Check(Genie.Opacity(0)==1 && Genie.Opacity(.7)==1 && Genie.Opacity(1)==0,"solid while travelling, transparent inside the tile");
        }
        static double RefreshPeriod(){
            var clock=Stopwatch.StartNew();int n=0;
            while(clock.ElapsedMilliseconds<300){DwmFlush();n++;}
            return clock.Elapsed.TotalMilliseconds/n;
        }
        [STAThread] public static int Main(){
            try{
                CheckGeometry();
                // GitHub's test machines have no graphics card, so no motion can be drawn there.
                // Anywhere else a missing overlay is a failure and is reported below.
                if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")=="true"){
                    using(var trial=new GenieOverlay(Dispatcher.CurrentDispatcher))if(!trial.Start()){
                        Console.WriteLine("NOTE on-screen checks skipped, no graphics card: "+trial.Error);
                        return 0;
                    }
                }
                double period=RefreshPeriod();
                Console.WriteLine("Display refresh: {0:F1} Hz",1000/period);
                var screen=Forms.Screen.PrimaryScreen.Bounds;
                using(var backdrop=new Forms.Form{StartPosition=Forms.FormStartPosition.Manual,ShowInTaskbar=false,FormBorderStyle=Forms.FormBorderStyle.None,BackColor=Color.Magenta,Bounds=new Rectangle(screen.Left+100,screen.Top+80,1300,1100),TopMost=true})
                // Without a taskbar button it has no dock icon, so an installed launcher leaves it alone.
                using(var source=new Forms.Form{Text="Genie source",ShowInTaskbar=false,StartPosition=Forms.FormStartPosition.Manual,Bounds=new Rectangle(screen.Left+260,screen.Top+160,820,560),BackColor=Color.Lime,TopMost=true})
                using(var capture=new WindowCapture()){
                    var right=new Forms.Panel{Dock=Forms.DockStyle.Right,Width=300,BackColor=Color.Navy};source.Controls.Add(right);
                    backdrop.Show();source.Show();Pump(400);
                    Rect frame;DwmGetWindowAttribute(source.Handle,9,out frame,16);
                    var visible=Rectangle.FromLTRB(frame.L,frame.T,frame.R,frame.B);
                    var image=capture.Capture(source.Handle);
                    Check(image!=null,"captured a live window ("+capture.LastError+")");
                    Console.WriteLine("Capture {0}x{1} in {2:F1} ms, visible {3} vs frame {4}",image.Source.Width,image.Source.Height,capture.LastMilliseconds,image.Visible.Size,visible.Size);
                    Check(Math.Abs(image.Visible.Width-visible.Width)<=2 && Math.Abs(image.Visible.Height-visible.Height)<=2,"invisible resize borders are removed");
                    Func<int,int,int> at=(x,y)=>image.Pixels[(y+1)*image.Width+x+1];
                    int mid=at(image.Visible.Width/4,image.Visible.Height/2),side=at(image.Visible.Width-40,image.Visible.Height/2);
                    Check(((mid>>8)&255)>200 && (mid&255)<60 && ((uint)mid>>24)==255,"client colour copied opaque");
                    Check((side&255)>90 && ((side>>8)&255)<40,"second panel copied in place");
                    var realCorner=Sample(visible.Left,visible.Top);
                    double radius=WindowMotion.CornerRadius(source.Handle,false,visible);
                    WindowCapture.RoundCorners(image,radius);
                    int corner=(int)((uint)at(0,0)>>24),inside=(int)((uint)at((int)radius+2,(int)radius+2)>>24);
                    Console.WriteLine("Corner radius {0:F1} px, corner alpha {1}, inside alpha {2}, real corner on screen {3}",radius,corner,inside,realCorner);
                    Check(corner<40 && inside==255,"corners are rounded like the real window");

                    source.WindowState=Forms.FormWindowState.Minimized;Pump(700);
                    var hidden=capture.Capture(source.Handle);
                    Check(hidden!=null && Math.Abs(hidden.Visible.Width-image.Visible.Width)<=2,"minimized window is captured at its restored size");
                    int again=hidden.Pixels[(hidden.Visible.Height/2+1)*hidden.Width+hidden.Visible.Width/4+1];
                    Check(((again>>8)&255)>200,"minimized window content is available");
                    source.WindowState=Forms.FormWindowState.Normal;Pump(500);

                    var overlay=new GenieOverlay(Dispatcher.CurrentDispatcher);
                    Check(overlay.Start(),"transparent OpenGL overlay ("+overlay.Error+")");
                    Console.WriteLine("Renderer "+overlay.Renderer);
                    var window=new RectangleF(visible.X,visible.Y,visible.Width,visible.Height);
                    var tile=new Rectangle(screen.Left+600,screen.Top+1100,60,60);
                    bool covered=false,done=false;
                    var job=new GenieJob{Image=image,Window=window,Tile=Genie.Fit(window,tile),Minimize=true,Duration=440,Edge="Bottom",
                        Bounds=Rectangle.Inflate(Rectangle.Union(visible,tile),6,6)};
                    job.Covered=delegate{covered=true;source.Hide();};
                    job.Done=delegate{done=true;};
                    var probe=new Point(visible.X+visible.Width/4,visible.Y+visible.Height/2);
                    overlay.Play(job);
                    var wait=Stopwatch.StartNew();
                    while(!covered && wait.ElapsedMilliseconds<1500)Pump(1);
                    Check(covered,"overlay covers the window before it is hidden");
                    var shown=Sample(probe.X,probe.Y);var shownCorner=Sample(visible.Left,visible.Top);
                    Console.WriteLine("Covered after {0} ms, colour at the window {1}, at its corner {2}",wait.ElapsedMilliseconds,shown,shownCorner);
                    Check(shown.G>200 && shown.R<80 && shown.B<80,"the real window is replaced by an identical image");
                    Check(Math.Abs(shownCorner.R-realCorner.R)<40 && Math.Abs(shownCorner.G-realCorner.G)<40 && Math.Abs(shownCorner.B-realCorner.B)<40,"corner pixel matches the real window");
                    while(!done && wait.ElapsedMilliseconds<3000)Pump(2);
                    Check(done && job.Error==null,"motion completes ("+job.Error+")");
                    Pump(60);
                    var after=Sample(probe.X,probe.Y);
                    Check(after.R>200 && after.B>200 && after.G<40,"nothing remains on screen afterwards");
                    var times=job.Intervals.Skip(1).OrderBy(x=>x).ToList();
                    double median=times[times.Count/2],p95=times[(int)(times.Count*.95)];
                    Console.WriteLine("Frames {0}, median {1:F2} ms, 95th percentile {2:F2} ms, longest {3:F2} ms",times.Count+1,median,p95,times.Last());
                    Check(Math.Abs(median-period)<period*.25,"one frame per display refresh");
                    Check(p95<period*1.6,"frame pacing stays even");
                    overlay.Dispose();
                }
                return 0;
            }catch(Exception ex){Console.WriteLine(ex.Message);Console.WriteLine(ex.StackTrace);return 1;}
        }
    }
}
