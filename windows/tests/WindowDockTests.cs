using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Forms=System.Windows.Forms;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Reflection;
using System.Runtime.InteropServices;

namespace NourLauncher {
    internal static class WindowDockTests {
        [DllImport("dwmapi.dll")] static extern int DwmFlush();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        static void Check(bool value,string message){
            if(!value)throw new InvalidOperationException(message);
            Console.WriteLine("PASS "+message);
        }
        static List<DockTask> Scan(List<DockTask> before) {
            return DockNative.Snapshot(before);
        }
        static void WaitForRefresh(int millis){
            var frame=new DispatcherFrame();
            var timer=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(millis)};
            timer.Tick+=delegate{timer.Stop();frame.Continue=false;};
            timer.Start();Dispatcher.PushFrame(frame);
        }
        static void ClickMenu(Button button,string text){
            var args=(ContextMenuEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs),BindingFlags.NonPublic|BindingFlags.Instance,null,new object[]{button,true},null);
            button.RaiseEvent(args);
            var entry=button.ContextMenu.Items.OfType<MenuItem>().Single(x=>x.Header.ToString()==text);
            entry.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }
        static void CheckShape(Menu menu,DockController controller){
            var p=menu.Prefs;
            var ranges=(Dictionary<string,Slider>)typeof(Menu).GetField("ranges",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(menu);
            var transparency=ranges["Dock transparency (%)"];
            Check(p.DockRoundEnds && !ranges["Corner radius"].IsEnabled,"round ends enabled on migration");
            Check(transparency.Value==30 && transparency.Minimum==0 && transparency.Maximum==100,"transparency reflects old opacity and covers full range");
            p.DockPosition="Top";p.DockHideFullscreen=false;p.DockEnabled=true;
            controller.Apply();WaitForRefresh(950);
            var dock=Application.Current.Windows.OfType<DockWindow>().Single();
            var glass=(Border)dock.Content;
            var panel=(StackPanel)((ScrollViewer)glass.Child).Content;
            Check(dock.IsVisible && panel.Children.OfType<Button>().Count()==controller.Slots().Count+2,"visible dock has a button for every task, launcher, and add");
            Check(panel.Children.OfType<Button>().Count(b=>b.ContextMenu!=null)>=2,"live window buttons include context menus");
            var button=panel.Children.OfType<Button>().Single(b=>Object.Equals(b.ToolTip,"Dock test B"));
            ClickMenu(button,"Pin to dock");
            Check(p.DockItems.Count==1,"live window context menu pins its app");
            ClickMenu(panel.Children.OfType<Button>().Single(b=>b.Tag is DockItem),"Unpin from dock");
            Check(p.DockItems.Count==0 && panel.Children.OfType<Button>().Count(b=>b.ContextMenu!=null)>=2,"unpin menu keeps both open windows");
            double radius=glass.CornerRadius.TopLeft;
            Check(radius==Math.Min(glass.ActualWidth,glass.ActualHeight)/2 && ((RectangleGeometry)glass.Clip).RadiusX==radius,"WPF content is clipped to a capsule");
            Check(DockNative.Rounded(new WindowInteropHelper(dock).Handle),"all four native acrylic corners are clipped");
            transparency.Value=100;controller.Apply();WaitForRefresh(120);
            Check(p.DockOpacity==0 && ((LinearGradientBrush)glass.Background).GradientStops.All(g=>g.Color.A==0) && ((SolidColorBrush)glass.BorderBrush).Color.A==0 && panel.Opacity==1,"100 percent transparency hides tint and border without fading icons");
            transparency.Value=0;controller.Apply();
            Check(p.DockOpacity==100 && ((LinearGradientBrush)glass.Background).GradientStops.All(g=>g.Color.A==255),"0 percent transparency gives a solid background");
            transparency.Value=30;
            p.DockPosition="Right";controller.Apply();WaitForRefresh(250);
            Check(glass.ActualHeight>glass.ActualWidth && DockNative.Rounded(new WindowInteropHelper(dock).Handle),"vertical dock retains rounded ends after resizing");
            p.DockEnabled=false;controller.Apply();
        }
        static void CheckPixels(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var file=Path.Combine(Path.GetTempPath(),"nour-corner-"+Guid.NewGuid().ToString("N")+".xml");
            var back=new Window{Width=1100,Height=158,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,ShowActivated=false,Topmost=true,Top=0,Left=(SystemParameters.PrimaryScreenWidth-1100)/2,Background=Brushes.Magenta};
            try{
                back.Show();WaitForRefresh(180);
                using(var menu=new Menu(file))
                using(var dock=new DockController(menu,delegate{})){
                    var p=menu.Prefs;
                    p.DockPosition="Top";p.DockHideFullscreen=false;p.DockEnabled=true;
                    dock.Apply();WaitForRefresh(1200);
                    var window=app.Windows.OfType<DockWindow>().Single();
                    var glass=(Border)window.Content;
                    var origin=glass.PointToScreen(new Point(0,0));
                    var end=glass.PointToScreen(new Point(glass.ActualWidth,glass.ActualHeight));
                    int x=(int)origin.X,y=(int)origin.Y,w=(int)(end.X-origin.X),h=(int)(end.Y-origin.Y);
                    var scale=PresentationSource.FromVisual(window).CompositionTarget.TransformToDevice.M11;
                    Console.WriteLine("Test dock at {0},{1} size {2}x{3}, DPI factor {4}",x,y,w,h,scale);
                    int failures=0;
                    using(var pixel=new System.Drawing.Bitmap(1,1))
                    using(var graphics=System.Drawing.Graphics.FromImage(pixel)){
                        foreach(int bx in new[]{4,w-5})foreach(int by in new[]{4,h-5}){
                            graphics.CopyFromScreen(x+bx,y+by,0,0,pixel.Size);var sample=pixel.GetPixel(0,0);
                            Console.WriteLine("Corner {0},{1}: {2}",bx,by,sample);
                            if(sample.R<244 || sample.B<244 || sample.G>11)failures++;
                        }
                        graphics.CopyFromScreen(x+6,y+h/2,0,0,pixel.Size);var cap=pixel.GetPixel(0,0);
                        Console.WriteLine("Inside capsule: "+cap);
                        Check(cap.G>15 || cap.R<210,"rendered end is visible at its center");
                        Check(failures==0,"all four rendered corner pixels match the contrasting background");
                    }
                }
            }finally{back.Close();if(File.Exists(file))File.Delete(file);}
        }
        static void RunMotionTest(Menu menu,DockController dock,string name) {
            menu.Prefs.DockEnabled=true;menu.Prefs.DockHideFullscreen=false;
            menu.Prefs.DockPosition="Bottom";menu.Prefs.MagicMotion=true;
            dock.Apply();WaitForRefresh(1100);
            var task=dock.Slots().Select(x=>x.Task).Single(x=>x!=null && x.Title=="Dock test B");
            var effect=dock.Motion;
            Console.WriteLine("Animation allowed by Windows: "+SystemParameters.ClientAreaAnimation);
            var window=Application.Current.Windows.OfType<DockWindow>().Single();
            var panel=(StackPanel)((ScrollViewer)((Border)window.Content).Child).Content;
            var tile=panel.Children.OfType<Button>().Single(b=>Object.Equals(b.ToolTip,task.Title));
            double period;{var clock=Stopwatch.StartNew();int n=0;while(clock.ElapsedMilliseconds<300){DwmFlush();n++;}period=clock.Elapsed.TotalMilliseconds/n;}
            Console.WriteLine("Display refresh {0:F1} Hz, renderer {1}",1000/period,effect.Renderer);
            Func<int,bool> idle=delegate(int limit){var c=Stopwatch.StartNew();while(effect.Playing && c.ElapsedMilliseconds<limit)WaitForRefresh(10);return !effect.Playing;};
            Action<string> pacing=delegate(string what){
                var job=effect.LastJob;
                Check(job.Error==null,what+" ran without errors ("+job.Error+")");
                var times=job.Intervals.Skip(1).OrderBy(x=>x).ToList();
                double median=times[times.Count/2],p95=times[(int)(times.Count*.95)];
                Console.WriteLine("{0}: covered after {5:F1} ms (capture {6:F1} ms), {1} frames, median {2:F2} ms, 95th percentile {3:F2} ms, longest {4:F2} ms",
                    what,times.Count+1,median,p95,times.Last(),job.CoveredAfter,effect.LastCaptureMilliseconds);
                // Launchers before 1.1.0.6 replay every minimize with their own overlay and
                // compete for the compositor, so strict timing needs none of them running.
                bool alone=!Process.GetProcessesByName("Nour Launcher").Any(x=>{
                    try{Version v;return !Version.TryParse(x.MainModule.FileVersionInfo.FileVersion,out v) || v<new Version(1,1,0,6);}
                    catch{return true;}
                });
                if(alone)Check(Math.Abs(median-period)<period*.25 && p95<period*1.6,what+" renders one even frame per display refresh");
                else Console.WriteLine("NOTE strict frame timing skipped: an older Nour Launcher is running");
            };
            int prior=effect.Started;
            ClickMenu(tile,"Minimize");
            Check(effect.Started==prior+1 && effect.Playing,"dock minimize starts the genie ("+effect.LastError+")");
            WaitForRefresh(120);
            Check(WindowMotion.IsIconic(task.Handle),"window is minimized under the overlay");
            Check(idle(2000) && WindowMotion.IsIconic(task.Handle),"minimize completes and releases the overlay");
            Console.WriteLine("Capture took {0:F1} ms",effect.LastCaptureMilliseconds);
            pacing("Minimize");
            tile=panel.Children.OfType<Button>().Single(b=>Object.Equals(b.ToolTip,task.Title));
            prior=effect.Started;
            tile.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(effect.Started==prior+1 && effect.Playing && WindowMotion.IsIconic(task.Handle),"restore starts from the tile while the window stays minimized");
            Check(idle(2500) && !WindowMotion.IsIconic(task.Handle),"restore finishes with the real window visible");
            pacing("Restore");
            Console.WriteLine("Landing correction {0:F2} px: predicted {1}, actual {2}, source {3}, visible part {4}",effect.LastJob.Correction,effect.LastJob.Window,effect.LastJob.Final,effect.LastJob.Image.Source,effect.LastJob.Image.Visible);
            Check(effect.LastJob.Correction<=2,"genie lands on the real window's position");
            prior=effect.Started;
            ClickMenu(tile,"Maximize");WaitForRefresh(700);
            Check(WindowMotion.IsZoomed(task.Handle) && effect.Started==prior && !effect.Playing,"maximize uses only Windows' own animation");
            ClickMenu(tile,"Restore size");WaitForRefresh(700);
            Check(!WindowMotion.IsZoomed(task.Handle) && effect.Started==prior && !effect.Playing,"restore size uses only Windows' own animation");
            CheckTitleBar(dock,task,panel,idle,pacing,"Title bar minimize",true);
            CheckTitleBar(dock,task,panel,idle,pacing,"Title bar minimize",false);
            using(var next=EventWaitHandle.OpenExisting(name+"next")){
                prior=effect.Started;ToFront(task.Handle);WaitForRefresh(400);
                next.Set();WaitForRefresh(1000);
                Check(effect.Started==prior+1 && !effect.Playing && WindowMotion.IsIconic(task.Handle),"a window that minimizes itself goes to its icon too ("+effect.LastError+")");
                next.Set();WaitForRefresh(820);
                Check(effect.Started==prior+1 && !WindowMotion.IsIconic(task.Handle),"external restore is not replayed");
                next.Set();WaitForRefresh(820);
                Check(effect.Started==prior+1 && WindowMotion.IsZoomed(task.Handle),"external maximize is not replayed");
            }
            CheckTitleBar(dock,task,panel,idle,pacing,"Maximized title bar minimize",true);
            CheckTitleBar(dock,task,panel,idle,pacing,"Maximized title bar minimize",false);
            Check(WindowMotion.IsZoomed(task.Handle),"maximized window returns maximized");
            menu.Prefs.MagicMotion=false;dock.Apply();
            prior=effect.Started;dock.Motion.Execute(task,WindowCommand.Restore);WaitForRefresh(360);
            Check(!effect.Playing && effect.Started==prior && !WindowMotion.IsZoomed(task.Handle),"disabled effect keeps native controls");
        }
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint from,uint to,bool attach);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        // A real click on a title bar brings its window to the front first.
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr hwnd);
        static void ToFront(IntPtr h){
            // Windows may refuse the first request while another app is being used.
            for(int i=0;i<15 && Desktop.GetForegroundWindow()!=h;i++){
                uint pid,front=Desktop.GetWindowThreadProcessId(Desktop.GetForegroundWindow(),out pid),own=Desktop.GetWindowThreadProcessId(h,out pid),self=GetCurrentThreadId();
                bool a=front!=0 && front!=self && AttachThreadInput(self,front,true),b=own!=front && AttachThreadInput(self,own,true);
                BringWindowToTop(h);SetForegroundWindow(h);
                if(b)AttachThreadInput(self,own,false);
                if(a)AttachThreadInput(self,front,false);
                WaitForRefresh(60);
            }
        }
        [StructLayout(LayoutKind.Sequential)] struct TestBox{public int L,T,R,B;}
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out TestBox box);
        // Press the window's own minimize button and watch the real screen: the window must
        // stay put until the genie takes it, then end inside its own dock icon.
        static void CheckTitleBar(DockController dock,DockTask task,StackPanel panel,Func<int,bool> idle,Action<string> pacing,string what,bool sample){
            // Reading the screen all the time disturbs the pacing, so that has its own run.
            var effect=dock.Motion;var h=task.Handle;
            ToFront(h);WaitForRefresh(500);
            Console.WriteLine("{0}: in front {1}",what,Desktop.GetForegroundWindow()==h);
            var box=System.Windows.Forms.Screen.PrimaryScreen.Bounds;TestBox r;GetWindowRect(h,out r);
            int x=(r.L+r.R)/2;
            var track=new List<double[]>();var clock=Stopwatch.StartNew();bool stop=false;
            var watch=new Thread(delegate(){
                using(var bmp=new System.Drawing.Bitmap(2,box.Height))using(var g=System.Drawing.Graphics.FromImage(bmp))while(!Volatile.Read(ref stop)){
                    double t=clock.Elapsed.TotalMilliseconds;g.CopyFromScreen(x,box.Top,0,0,bmp.Size);
                    // Without the dock area, where an installed dock may lie below this one.
                    int top=-1,bottom=-1;
                    for(int y=0;y<box.Height-340;y+=3){var c=bmp.GetPixel(0,y);if(Math.Abs(c.R-70)<14 && Math.Abs(c.G-130)<14 && Math.Abs(c.B-180)<14){if(top<0)top=y;bottom=y;}}
                    lock(track)track.Add(new double[]{t,top,bottom});
                }
            }){IsBackground=true};
            if(sample)watch.Start();
            WaitForRefresh(120);
            int prior=effect.Started;double pressed=clock.Elapsed.TotalMilliseconds;
            PostMessage(h,0x112,new IntPtr(0xF020),IntPtr.Zero);
            while(effect.Started==prior && clock.Elapsed.TotalMilliseconds<pressed+600)WaitForRefresh(1);
            Check(effect.Started==prior+1,what+" is taken over by the genie ("+effect.LastError+" "+effect.Skipped+")");
            var job=effect.LastJob;double born=clock.Elapsed.TotalMilliseconds-job.Since.Elapsed.TotalMilliseconds;
            Check(idle(2000) && WindowMotion.IsIconic(h) && IsWindowVisible(h),what+" ends minimized with nothing left over");
            Volatile.Write(ref stop,true);
            double covered=born+job.CoveredAfter;
            if(!sample){
                Console.WriteLine("{0}: genie on screen {1:F0} ms after the click, copy {2:F1} ms",what,covered-pressed,effect.LastCaptureMilliseconds);
                pacing(what);
            }else{
            watch.Join();
            var before=track.Where(s=>s[0]<pressed).Last();
            var held=track.Where(s=>s[0]>=pressed && s[0]<covered+85).ToList();
            // Still until the genie is on screen, and from then on only ever onward: a second
            // moving picture would stick out below the first and then vanish again. Later on the
            // neck of the genie bends out of this column by itself.
            double drift=held.Where(s=>s[0]<covered+15).Max(s=>s[1]<0?9999:Math.Max(Math.Abs(s[1]-before[1]),Math.Abs(s[2]-before[2])));
            double back=0;for(int i=1;i<held.Count;i++)back=Math.Max(back,Math.Max(held[i-1][1]-held[i][1],held[i-1][2]-held[i][2]));
            Console.WriteLine("{0}: genie on screen {1:F0} ms after the click (copy {2:F1} ms), window moved at most {3} px before that and {4} px backwards after, {5} samples",what,covered-pressed,effect.LastCaptureMilliseconds,drift,back,held.Count);
            if(drift>6 || back>6)Console.WriteLine("   "+String.Join(" ",held.Select(s=>String.Format("{0:F0}:{1}-{2}",s[0]-pressed,s[1],s[2])).ToArray()));
            Check(drift<=6 && back<=6,what+" never shows Windows' own animation");
            }
            var button=panel.Children.OfType<Button>().Single(b=>Object.Equals(b.ToolTip,task.Title));
            var a=button.PointToScreen(new Point(0,0));var z=button.PointToScreen(new Point(button.ActualWidth,button.ActualHeight));
            Check(job.Tile.Left>=a.X && job.Tile.Right<=z.X && job.Tile.Top>=a.Y && job.Tile.Bottom<=z.Y,what+" ends inside the window's own dock icon");
            var home=job.Window;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(idle(2500) && !WindowMotion.IsIconic(h) && effect.LastJob!=job,what+": the icon brings the window back");
            Console.WriteLine("{0}: comes back with a correction of {1:F2} px, from {2} to {3}",what,effect.LastJob.Correction,home,effect.LastJob.Final);
            Check(effect.LastJob.Correction<=2,what+": lands exactly where it was");
            WaitForRefresh(300);
        }
        static void VerifyInstalledCorners(){
            var box=DockNative.InstalledBox();
            Check(box.Width>100 && box.Height>40,"installed dock available");
            var backdrop=box;backdrop.Inflate(74,54);
            using(var bg=new Forms.Form{BackColor=System.Drawing.Color.Magenta,FormBorderStyle=Forms.FormBorderStyle.None,StartPosition=Forms.FormStartPosition.Manual,ShowInTaskbar=false,Bounds=backdrop}){
                bg.Show();bg.Bounds=backdrop;
                var time=Stopwatch.StartNew();
                while(time.ElapsedMilliseconds<450){Forms.Application.DoEvents();Thread.Sleep(10);}
                using(var pixel=new System.Drawing.Bitmap(1,1))
                using(var graphics=System.Drawing.Graphics.FromImage(pixel)){
                    var current=DockNative.InstalledBox();
                    Console.WriteLine("Backdrop {0} expected {1} dock {2}",bg.Bounds,backdrop,box);
                    Check(current==box,"dock test background is aligned");
                    int clear=0;
                    foreach(int x in new[]{box.Left+4,box.Right-5})foreach(int y in new[]{box.Top+4,box.Bottom-5}){
                        graphics.CopyFromScreen(x,y,0,0,pixel.Size);var c=pixel.GetPixel(0,0);
                        // Sample a control on the same scanline, outside the window, so desktop shadows cancel.
                            graphics.CopyFromScreen(x<box.Left+10?box.Left-6:box.Right+5,y,0,0,pixel.Size);
                            var control=pixel.GetPixel(0,0);
                            Console.WriteLine("Corner {0},{1}: {2}, adjacent background {3}",x,y,c,control);
                            if(control.R>170 && control.B>170 && control.G<=11 && Math.Abs(c.R-control.R)<=3 && Math.Abs(c.G-control.G)<=3 && Math.Abs(c.B-control.B)<=3)clear++;
                    }
                    graphics.CopyFromScreen(box.Left+6,box.Top+box.Height/2,0,0,pixel.Size);
                    var fill=pixel.GetPixel(0,0);
                    Console.WriteLine("Center of the left cap: {0}",fill);
                    Console.WriteLine("Background visible through {0} of four corners",clear);
                    Check(clear==4 && (fill.R<240 || fill.B<240 || fill.G>15),"installed dock is transparent outside its curved edge and tinted inside");
                }
            }
        }
        static int Fixture(string name) {
            using(var a=new Forms.Form{Text="Dock test A",Width=200,Height=80})
            using(var b=new Forms.Form{Text="Dock test B",Width=200,Height=80,WindowState=Forms.FormWindowState.Minimized})
            using(var tool=new Forms.Form{Text="Dock tool",FormBorderStyle=Forms.FormBorderStyle.FixedToolWindow,ShowInTaskbar=false})
            using(var ready=EventWaitHandle.OpenExisting(name))
            using(var next=new EventWaitHandle(false,EventResetMode.AutoReset,name+"next"))
            using(var done=EventWaitHandle.OpenExisting(name+"end")) {
                b.Width=720;b.Height=430;b.BackColor=System.Drawing.Color.SteelBlue;a.Show();b.Show();tool.Show(a);Forms.Application.DoEvents();ready.Set();
                var clock=Stopwatch.StartNew();
                int state=0;
                while(clock.ElapsedMilliseconds<45000 && !done.WaitOne(0)){
                    // Idle in Sleep, then pump at once: a timed wait on this kind of thread runs
                    // a COM loop that discards title bar commands.
                    Thread.Sleep(8);
                    Forms.Application.DoEvents();
                    if(next.WaitOne(0)){
                        if(state==0)b.WindowState=Forms.FormWindowState.Minimized;
                        else if(state==1){b.WindowState=Forms.FormWindowState.Normal;b.Activate();}
                        else {b.WindowState=Forms.FormWindowState.Maximized;b.Activate();}
                        state++;
                    }
                }
            }
            return 0;
        }
        [STAThread] public static int Main(string[] args){
            if(args.Length==2 && args[0]=="fixture")return Fixture(args[1]);
            try {
                if(args.Length>0 && args[0]=="installedcorners"){VerifyInstalledCorners();return 0;}
                if(args.Length>0 && args[0]=="corners"){CheckPixels();return 0;}
                var found=Scan(new List<DockTask>());
                if(args.Length>0 && args[0]=="list")DockNative.Stats();
                foreach(var item in found) Console.WriteLine("Open {0} {1} label={2} icon={3} package={4} pinnable={5}",item.Handle,item.AppName,!String.IsNullOrEmpty(item.Title),item.Icon!=null,item.AppId!=null,item.MakePin(null)!=null);
                if(args.Length>0 && args[0]=="list")return 0;
                bool live=args.Length>0 && args[0]=="live";
                int first=live?DockNative.InstalledWidth():0;
                var pinTest=new DockTask{Handle=new IntPtr(1),OwnerPid=50,Executable=@"C:\Apps\Writer.exe",Title="Private document"};
                var another=new DockTask{Handle=new IntPtr(2),OwnerPid=50,Executable=pinTest.Executable};
                var pin=pinTest.MakePin(null);
                var slots=DockSlot.Arrange(new[]{pin},new[]{pinTest,another},i=>i.Executable);
                Check(slots.Count==2 && slots[0].Pin==pin && slots[0].Task==pinTest && slots[1].Task==another,"one tile per window, including two with the same executable");
                Check(pin.Name=="Writer" && pin.Path==pinTest.Executable,"pin stores app without document title");
                var store=new DockTask{Handle=new IntPtr(3),AppId="Sample_xyz!App"};
                Check(store.MakePin(null).AppId==store.AppId,"Store pin retains app identity");
                var name=@"Local\NourDockTest."+Guid.NewGuid().ToString("N");
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,name))
                using(var done=new EventWaitHandle(false,EventResetMode.ManualReset,name+"end"))
                using(var proc=Process.Start(new ProcessStartInfo(typeof(WindowDockTests).Assembly.Location,"fixture "+name){UseShellExecute=false,CreateNoWindow=true})){
                    try{
                        Check(ready.WaitOne(5000),"test windows ready");
                        var running=Scan(found);
                        var mine=running.Where(x=>x.OwnerPid==proc.Id).ToList();
                        Check(mine.Count==2 && mine.Any(x=>x.Title=="Dock test B") && mine.Any(x=>x.Title=="Dock test A"),"real open and minimized windows detected, tool window excluded");
                        if(args.Length>0 && args[0]=="installed"){
                            Thread.Sleep(1300);
                            DockNative.SwitchTo(mine.Single(x=>x.Title=="Dock test B"));Thread.Sleep(900);
                            using(var stepSignal=EventWaitHandle.OpenExisting(name+"next")){
                                for(int index=0;index<3;index++){
                                    stepSignal.Set();
                                    var timer=Stopwatch.StartNew();bool visible=false;
                                    while(timer.ElapsedMilliseconds<750){
                                        bool frame=DockNative.LiveMotionVisible();
                                        if(frame)visible=true;
                                        Thread.Sleep(24);
                                    }
                                    Console.WriteLine("Installed overlay during title bar change "+index+": "+visible);
                                    Check(visible==(index==0),index==0?"title bar minimize pours into the dock":"title bar restore and maximize keep Windows' own animation");
                                    Thread.Sleep(200);
                                    Check(!DockNative.LiveMotionVisible(),"completed without lingering overlays");
                                }
                            }
                            return 0;
                        }
                        if(live){
                            Thread.Sleep(1200);
                            int wider=DockNative.InstalledWidth();
                            Check(first>0 && wider>first && running.Count==found.Count+2,"installed dock expands with two new windows including minimized");
                            done.Set();Check(proc.WaitForExit(3500),"fixture exited");
                            Thread.Sleep(1200);
                            Check(first==DockNative.InstalledWidth() && Scan(running).Count==found.Count,"installed dock returns to original width and count");
                            return 0;
                        }
                        var next=Scan(running);
                        Check(next.Where(x=>x.OwnerPid==proc.Id).Select(x=>x.Handle).SequenceEqual(mine.Select(x=>x.Handle)),"stable window ordering");
                        var active=mine.Single(x=>x.Title=="Dock test B");
                        DockNative.SwitchTo(active);Thread.Sleep(250);
                        Check(!DockNative.Minimized(active.Handle),"switching restores the chosen minimized window");
                        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                        var file=Path.Combine(Path.GetTempPath(),"nour-dock-test-"+Guid.NewGuid().ToString("N")+".xml");
                        try{
                            using(var menu=new Menu(file))
                            using(var dock=new DockController(menu,delegate{})){
                                if(args.Length>0 && args[0]=="motion"){RunMotionTest(menu,dock,name);return 0;}
                                CheckShape(menu,dock);
                                dock.PinTask(active);dock.PinTask(mine[0]);dock.PinTask(active);
                                Check(menu.Prefs.DockItems.Count==1 && Preferences.Read(file).DockItems.Count==1,"pin survives saved settings, no duplicate pins");
                                var pinned=menu.Prefs.DockItems[0];
                                var combined=DockSlot.Arrange(menu.Prefs.DockItems,mine,x=>x.Executable);
                                Check(combined.Count==2,"same-app second window remains independently selectable");
                                done.Set();Check(proc.WaitForExit(3500),"fixture exited");
                                var after=Scan(next);
                                Check(after.All(x=>x.OwnerPid!=proc.Id),"closed windows disappear");
                                var left=DockSlot.Arrange(menu.Prefs.DockItems,after,x=>x.Executable);
                                Check(left.First().Pin==pinned && left.First().Task==null,"closed app remains pinned");
                                dock.Unpin(pinned);Check(Preferences.Read(file).DockItems.Count==0,"unpin persists");
                            }
                        }finally{if(File.Exists(file))File.Delete(file);}
                    }finally{done.Set();}
                }
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
    internal static partial class DockNative {
        [DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr hwnd,IntPtr region);
        [DllImport("gdi32.dll")] static extern bool PtInRegion(IntPtr region,int x,int y);
        [DllImport("gdi32.dll")] static extern int GetRgnBox(IntPtr region,out Rect rect);
        internal static bool Rounded(IntPtr h){
            var reg=CreateRoundRectRgn(0,0,5,5,2,2);
            try{
                if(GetWindowRgn(h,reg)<2)return false;
                Rect box;GetRgnBox(reg,out box);int w=box.R-1,hgt=box.B-1;
                Console.WriteLine("Dock region {0}x{1}",box.R,box.B);
                return PtInRegion(reg,w/2,hgt/2) && PtInRegion(reg,2,hgt/2) && PtInRegion(reg,w-2,hgt/2) &&
                    !PtInRegion(reg,1,1) && !PtInRegion(reg,w-1,1) && !PtInRegion(reg,1,hgt-1) && !PtInRegion(reg,w-1,hgt-1);
            }finally{DeleteObject(reg);}
        }
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr hwnd,out uint key,out byte alpha,out uint flags);
        // The motion overlay is on screen only while it is shown with a non-zero alpha.
        internal static bool LiveMotionVisible(){
            bool visible=false;
            EnumWindows(delegate(IntPtr h,IntPtr unused){
                if(!IsWindowVisible(h))return true;
                var title=new System.Text.StringBuilder(64);GetWindowText(h,title,title.Capacity);
                if(title.ToString()!="Nour window motion")return true;
                uint key,flags;byte alpha;
                if(!GetLayeredWindowAttributes(h,out key,out alpha,out flags) || alpha==0)return true;
                visible=true;return false;
            },IntPtr.Zero);
            return visible;
        }
        internal static int InstalledWidth(){
            var box=InstalledBox();return Math.Max(box.Width,box.Height);
        }
        internal static System.Drawing.Rectangle InstalledBox(){
            var size=System.Drawing.Rectangle.Empty;
            EnumWindows(delegate(IntPtr h,IntPtr unused){
                if(!IsWindowVisible(h))return true;
                var title=new System.Text.StringBuilder(180);GetWindowText(h,title,title.Capacity);
                if(title.ToString()!="Nour desktop dock" || !Rounded(h))return true;
                Rect rect; GetWindowRect(h,out rect);
                size=System.Drawing.Rectangle.FromLTRB(rect.L,rect.T,rect.R,rect.B);
                return false;
            },IntPtr.Zero);
            return size;
        }
        internal static void Stats(){
            EnumWindows(delegate(IntPtr h,IntPtr unused){
                if(!IsWindowVisible(h))return true;
                uint pid; Desktop.GetWindowThreadProcessId(h,out pid);
                var job=new DockTask();ReadApp(pid,job);
                if(job.AppName!="Nour Launcher")return true;
                var cls=new System.Text.StringBuilder(180); GetClassName(h,cls,cls.Capacity);
                var title=new System.Text.StringBuilder(180);GetWindowText(h,title,title.Capacity);
                if(title.ToString()=="Nour desktop dock")Console.WriteLine("Installed dock clipped: {0}",Rounded(h));
                int cloak; DwmGetWindowAttribute(h,14,out cloak,sizeof(int));
                Rect rect;GetWindowRect(h,out rect);
                Console.WriteLine("{0} {1} {2} titleLength={3} styles={4:X8}/{5:X8} owner={6} cloak={7} size={8}x{9}",h,job.AppName,cls.ToString().Split(';')[0],title.Length,GetWindowLong(h,-16),GetWindowLong(h,-20),GetWindow(h,4),cloak,rect.R-rect.L,rect.B-rect.T);
                return true;
            },IntPtr.Zero);
        }
        internal static bool Minimized(IntPtr handle){return IsIconic(handle);}
    }
}