using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace NourLauncher {
    // Minimizes real apps from their own title bar and brings them back from the dock. Started
    // by hand, not by test.ps1: it opens its own windows of Explorer, Edge, Calculator and a
    // console, and closes only those.
    internal static class RealApps {
        [StructLayout(LayoutKind.Sequential)] struct Box{public int L,T,R,B;}
        [StructLayout(LayoutKind.Sequential)] struct Placement{public int Length,Flags,Show;public Point Min,Max;public Box Normal;}
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr h,ref Placement p);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int a,out Box b,int n);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h,int m,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int c);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a,uint b,bool on);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern void keybd_event(byte key,byte scan,uint flags,IntPtr extra);
        static int failures;static string pictures;
        static void Check(bool ok,string what){if(!ok)failures++;Console.WriteLine((ok?"PASS ":"FAIL ")+what);}
        static void Wait(int ms){
            var frame=new DispatcherFrame();var t=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(ms)};
            t.Tick+=delegate{t.Stop();frame.Continue=false;};t.Start();Dispatcher.PushFrame(frame);
        }
        static bool Until(int ms,Func<bool> done){var c=Stopwatch.StartNew();while(!done() && c.ElapsedMilliseconds<ms)Wait(8);return done();}
        static Rectangle Frame(IntPtr h){Box b;DwmGetWindowAttribute(h,9,out b,16);return Rectangle.FromLTRB(b.L,b.T,b.R,b.B);}
        static bool Front(IntPtr h){
            for(int i=0;i<15 && Desktop.GetForegroundWindow()!=h;i++){
                uint pid,f=Desktop.GetWindowThreadProcessId(Desktop.GetForegroundWindow(),out pid),me=GetCurrentThreadId();
                bool a=f!=0 && f!=me && AttachThreadInput(me,f,true);
                BringWindowToTop(h);SetForegroundWindow(h);
                if(a)AttachThreadInput(me,f,false);
                Wait(60);
            }
            Wait(450);return Desktop.GetForegroundWindow()==h;
        }
        static Bitmap Shot(Rectangle r){var b=new Bitmap(r.Width,r.Height,System.Drawing.Imaging.PixelFormat.Format32bppRgb);using(var g=Graphics.FromImage(b))g.CopyFromScreen(r.Location,Point.Empty,r.Size);return b;}
        // Share of sampled points that differ clearly between two pictures.
        static double Changed(Bitmap a,Bitmap b,int top,int bottom){
            int n=0,d=0;for(int y=top;y<Math.Min(bottom,a.Height);y+=4)for(int x=0;x<a.Width;x+=4){var p=a.GetPixel(x,y);var q=b.GetPixel(x,y);n++;if(Math.Abs(p.R-q.R)+Math.Abs(p.G-q.G)+Math.Abs(p.B-q.B)>60)d++;}
            return n==0?0:100.0*d/n;
        }
        static DockController dock;
        static bool Idle(){return Until(2500,delegate{return !dock.Motion.Playing;});}
        static void Report(string what,GenieJob job){
            var times=job.Intervals.Skip(1).OrderBy(x=>x).ToList();
            Console.WriteLine("     {0}: {1} frames, median {2:F2} ms, 95% {3:F2} ms, longest {4:F2} ms, error {5}",what,times.Count+1,times[times.Count/2],times[(int)(times.Count*.95)],times.Last(),job.Error??"none");
        }
        static void RoundTrip(string name,IntPtr h,bool button){
            var motion=dock.Motion;
            if(!Until(2500,delegate{return dock.FindTask(h)!=null;})){Check(false,name+" is in the dock");return;}
            var task=dock.FindTask(h);
            bool front=Front(h);var home=Frame(h);Rectangle tile;
            Check(dock.GetDestination(task,home,out tile),name+" has an icon in the dock");
            // The window and some space below it, but not the dock.
            var look=new Rectangle(home.X,home.Y,home.Width,home.Height+150);look.Intersect(new Rectangle(0,0,Forms.Screen.PrimaryScreen.Bounds.Width,Forms.Screen.PrimaryScreen.Bounds.Height-330));
            var before=Shot(look);var shots=new List<KeyValuePair<double,Bitmap>>();
            int prior=motion.Started;var clock=Stopwatch.StartNew();
            bool stop=false;
            var eye=new Thread(delegate(){while(!Volatile.Read(ref stop) && shots.Count<14){double t=clock.Elapsed.TotalMilliseconds;var b=Shot(look);lock(shots)shots.Add(new KeyValuePair<double,Bitmap>(clock.Elapsed.TotalMilliseconds,b));}}){IsBackground=true};
            if(button){eye.Start();PostMessage(h,0x112,new IntPtr(0xF020),IntPtr.Zero);}
            else motion.Execute(task,WindowCommand.Minimize);
            bool started=Until(700,delegate{return motion.Started>prior;});
            Check(started,String.Format("{0}: {1} minimize plays the genie (in front {2}; {3} {4})",name,button?"title bar":"dock",front,motion.Skipped,motion.LastError));
            if(!started){stop=true;Wait(500);ShowWindowAsync(h,9);Wait(500);return;}
            var job=motion.LastJob;double born=clock.Elapsed.TotalMilliseconds-job.Since.Elapsed.TotalMilliseconds;
            Idle();stop=true;if(button)eye.Join();
            double covered=born+job.CoveredAfter;
            if(button){
                // Windows takes a transparent window off the screen at once, before it announces it.
                var still=shots.Where(x=>x.Key<covered+12 && (name!="Soft" || x.Key>32))
                    // Losing the focus already recolours title bars: compare with that look too.
                    .Select(x=>Math.Min(Changed(before,x.Value,0,home.Height),Changed(shots[0].Value,x.Value,0,home.Height))).ToList();
                // Below the shadow, where only a second moving picture could show up.
                var below=shots.Where(x=>x.Key<covered+70).Select(x=>Changed(before,x.Value,home.Height+60,look.Height)).ToList();
                Console.WriteLine("     genie on screen after {0:F0} ms, copy {1:F1} ms, picture {2}x{3}; changed before that: {4}",covered,motion.LastCaptureMilliseconds,job.Image.Source.Width,job.Image.Source.Height,String.Join(" ",shots.Where(x=>x.Key<covered+70).Select((x,i)=>x.Key.ToString("F0")+":"+Changed(before,x.Value,0,home.Height).ToString("F0")+"%/"+below[i].ToString("F0")+"%").ToArray()));
                if(pictures!=null){
                    before.Save(Path.Combine(pictures,name+"-before.png"));int n=0;
                    foreach(var x in shots.Where(x=>x.Key<covered+12))x.Value.Save(Path.Combine(pictures,name+"-"+(n++).ToString("00")+"-"+x.Key.ToString("F0")+".png"));
                }
                // Cover and motion overlap for one refresh, which doubles soft shadows.
                Check(still.Count>0 && still.Max()<10 && still.Count(x=>x>=4)<=1,name+": window stays still until the genie takes it");
                if(name.StartsWith("Console"))Peek(name,h,home);
                else Check(below.Max()<8,name+": nothing slides out below it");
            }else Report("dock minimize",job);
            foreach(var x in shots)x.Value.Dispose();
            before.Dispose();
            Check(WindowMotion.IsIconic(h) && IsWindowVisible(h),name+" is minimized normally");
            // Explorer can keep the focus when it is minimized, without the genie just the same.
            if(DockNative.Snapshot(new List<DockTask>()).Any(x=>x.Handle==h && x.Executable!=null && x.Executable.EndsWith("explorer.exe",StringComparison.OrdinalIgnoreCase)))
                Console.WriteLine("     Explorer keeps the focus: "+(Desktop.GetForegroundWindow()==h));
            else Check(Desktop.GetForegroundWindow()!=h,name+": the keyboard goes to another window");
            Rectangle now;dock.GetDestination(task,home,out now);
            Check(now.Contains(new Point((int)(job.Tile.Left+job.Tile.Width/2),(int)(job.Tile.Top+job.Tile.Height/2))),name+": genie ends on its own icon");
            prior=motion.Started;motion.Execute(task,WindowCommand.Switch);
            bool back=Until(300,delegate{return motion.Started>prior;});
            Check(back,name+": icon plays the genie back ("+motion.LastError+")");
            Idle();Wait(350);
            var final=Frame(h);
            Check(!WindowMotion.IsIconic(h) && IsWindowVisible(h) && final==home,String.Format("{0} is back where it was ({1} -> {2})",name,home,final));
            if(back){Report("restore",motion.LastJob);Check(motion.LastJob.Correction<=2,String.Format("{0}: no jump at the end ({1:F2} px)",name,motion.LastJob.Correction));}
        }
        // One look per minimize: reading the screen all the time slows the copy down.
        static void Peek(string name,IntPtr h,Rectangle home){
            var strip=new Rectangle(home.X+home.Width/3,home.Bottom+8,home.Width/3,130);
            if(strip.Bottom>Forms.Screen.PrimaryScreen.Bounds.Height-330)return;
            // It is minimized now: this is what lies below it.
            var clean=Shot(strip);var found=new List<string>();double worst=0;
            foreach(int at in new[]{45,55,65,75,90}){
                ShowWindowAsync(h,9);Wait(600);Front(h);
                int prior=dock.Motion.Started;double seen=0;Bitmap look=null;var clock=Stopwatch.StartNew();
                var eye=new Thread(delegate(){while(clock.Elapsed.TotalMilliseconds<at)Thread.Sleep(0);look=Shot(strip);seen=clock.Elapsed.TotalMilliseconds;}){IsBackground=true};
                eye.Start();PostMessage(h,0x112,new IntPtr(0xF020),IntPtr.Zero);
                Until(700,delegate{return dock.Motion.Started>prior;});
                var job=dock.Motion.LastJob;double born=clock.Elapsed.TotalMilliseconds-job.Since.Elapsed.TotalMilliseconds;
                Idle();eye.Join();
                // Anything that slid out covers the strip from its top edge down.
                int deep=0;for(int y=0;y<strip.Height;y++){int d=0,n=0;for(int x=0;x<strip.Width;x+=5){var p=clean.GetPixel(x,y);var q=look.GetPixel(x,y);n++;if(Math.Abs(p.R-q.R)+Math.Abs(p.G-q.G)+Math.Abs(p.B-q.B)>330)d++;}if(d*2>n)deep=y+8;}
                worst=Math.Max(worst,deep);found.Add(String.Format("{0:F0} ms: {1} px (genie at {2:F0})",seen,deep,born+job.CoveredAfter));look.Dispose();
            }
            clean.Dispose();
            Console.WriteLine("     below the window at "+String.Join(", ",found.ToArray()));
            Check(worst<=24,name+": hardly anything slides out below it (at most "+worst+" px)");
        }
        static List<IntPtr> Known(){return DockNative.Snapshot(new List<DockTask>()).Select(x=>x.Handle).ToList();}
        static IntPtr Open(string name,string file,string args){
            var old=Known();
            Process.Start(new ProcessStartInfo(file,args){UseShellExecute=args!="host",CreateNoWindow=true});
            var h=IntPtr.Zero;
            Until(8000,delegate{h=Known().FirstOrDefault(x=>!old.Contains(x));return h!=IntPtr.Zero;});
            Wait(1200);
            if(h==IntPtr.Zero)Console.WriteLine("NOTE "+name+" opened no new window; skipped");
            return h;
        }
        static void Snapped(IntPtr h){
            if(!Front(h)){Console.WriteLine("NOTE snapped window skipped: the window is not in front");return;}
            var free=Frame(h);
            keybd_event(0x5B,0,0,IntPtr.Zero);keybd_event(0x25,0,1,IntPtr.Zero);keybd_event(0x25,0,3,IntPtr.Zero);keybd_event(0x5B,0,2,IntPtr.Zero);
            Wait(900);
            var p=new Placement{Length=Marshal.SizeOf(typeof(Placement))};GetWindowPlacement(h,ref p);
            Console.WriteLine("     snapped from {0} to {1}, Windows remembers {2}x{3}",free,Frame(h),p.Normal.R-p.Normal.L,p.Normal.B-p.Normal.T);
            if(Frame(h)==free){Console.WriteLine("NOTE the window did not snap; skipped");return;}
            RoundTrip("Snapped window",h,true);
        }
        static void Interrupted(IntPtr h){
            var motion=dock.Motion;
            foreach(int delay in new[]{35,70,150,300}){
                Front(h);var home=Frame(h);
                PostMessage(h,0x112,new IntPtr(0xF020),IntPtr.Zero);Wait(delay);
                ShowWindowAsync(h,9);Wait(900);
                Check(!motion.Playing && !WindowMotion.IsIconic(h) && IsWindowVisible(h) && Frame(h)==home,"brought back "+delay+" ms after minimizing: open, in place, nothing left over");
            }
            int prior=motion.Started,rounds=15;
            for(int i=0;i<rounds;i++){
                Front(h);PostMessage(h,0x112,new IntPtr(0xF020),IntPtr.Zero);Wait(620);
                GC.Collect();GC.WaitForPendingFinalizers();
                ShowWindowAsync(h,9);Wait(260);
            }
            Check(motion.Started==prior+rounds && !WindowMotion.IsIconic(h) && IsWindowVisible(h),rounds+" minimizes in a row: every one played ("+(motion.Started-prior)+", "+motion.LastError+")");
        }
        // A window with soft edges, drawn with transparency as many media apps are.
        static int Host(){
            var app=new System.Windows.Application();
            var shape=new System.Windows.Controls.Border{Margin=new System.Windows.Thickness(36),CornerRadius=new System.Windows.CornerRadius(26),Background=System.Windows.Media.Brushes.SeaGreen,
                Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=30,ShadowDepth=4,Opacity=.6}};
            var win=new System.Windows.Window{Title="Nour soft window",WindowStyle=System.Windows.WindowStyle.None,AllowsTransparency=true,Background=System.Windows.Media.Brushes.Transparent,Width=900,Height=560,Left=240,Top=160,Content=shape};
            var end=new DispatcherTimer{Interval=TimeSpan.FromSeconds(40)};end.Tick+=delegate{app.Shutdown();};end.Start();
            return app.Run(win);
        }
        [STAThread] public static int Main(string[] args){
            if(args[0]=="host")return Host();
            var app=new System.Windows.Application{ShutdownMode=System.Windows.ShutdownMode.OnExplicitShutdown};
            string work=args[0],file=Path.Combine(work,"realapps-settings.xml"),profile=Path.Combine(work,"edge-profile");
            var mine=new List<IntPtr>();
            try{
                using(var menu=new Menu(file))
                using(dock=new DockController(menu,delegate{})){
                    menu.Prefs.DockEnabled=true;menu.Prefs.DockHideFullscreen=false;menu.Prefs.DockPosition="Bottom";menu.Prefs.MagicMotion=true;
                    dock.Apply();Wait(900);
                    string edge=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),@"Microsoft\Edge\Application\msedge.exe");
                    var apps=new[]{
                        new[]{"Console","conhost.exe","cmd.exe /k title Nour check"},
                        new[]{"Soft",typeof(RealApps).Assembly.Location,"host"},
                        new[]{"Explorer","explorer.exe",@"/n,C:\Windows\Web"},
                        new[]{"Calculator","calc.exe",""},
                        new[]{"Edge",edge,"--user-data-dir=\""+profile+"\" --no-first-run --no-default-browser-check --window-size=1300,850 --window-position=300,200 about:blank"}
                    };
                    if(args.Contains("pictures"))pictures=work;
                    foreach(var a in apps){
                        if(args.Length>1 && !args.Skip(1).Contains(a[0]))continue;
                        var h=Open(a[0],a[1],a[2]);
                        if(h==IntPtr.Zero)continue;
                        mine.Add(h);if(a[0]=="Explorer")Wait(1500);
                        RoundTrip(a[0],h,true);RoundTrip(a[0],h,false);
                        if(a[0]=="Console" && pictures==null)Interrupted(h);
                        if(a[0]=="Console"){
                            ShowWindowAsync(h,3);Wait(700);RoundTrip(a[0]+" maximized",h,true);
                            Check(WindowMotion.IsZoomed(h),a[0]+" is maximized again");ShowWindowAsync(h,9);Wait(500);
                        }
                        if(a[0]=="Explorer" || a[0]=="Console")Snapped(h);
                        PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);Wait(400);
                    }
                }
            }catch(Exception ex){failures++;Console.WriteLine("FAIL "+ex);}
            finally{
                foreach(var h in mine)if(IsWindow(h))PostMessage(h,0x10,IntPtr.Zero,IntPtr.Zero);
                if(File.Exists(file))File.Delete(file);
            }
            Console.WriteLine(failures==0?"ALL REAL APP CHECKS PASSED":failures+" FAILED");
            return failures;
        }
    }
}
