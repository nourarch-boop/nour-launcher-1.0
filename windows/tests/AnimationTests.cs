using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Rectangle=System.Drawing.Rectangle;

namespace NourLauncher {
    internal static class AnimationTests {
        private static int count;
        private static void Check(bool ok,string label){
            if(!ok)throw new Exception("FAIL: "+label);
            Console.WriteLine("PASS: "+label);count++;
        }
        private static ClockGroup Motion(Menu menu){
            return (ClockGroup)typeof(Menu).GetField("transition",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(menu);
        }
        private static void PumpUntil(Func<bool> ready){
            var timeout=Stopwatch.StartNew();
            while(!ready()){
                if(timeout.ElapsedMilliseconds>3000)throw new TimeoutException("Animation did not settle");
                var frame=new DispatcherFrame();
                var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(5)};
                timer.Tick+=delegate{timer.Stop();frame.Continue=false;};timer.Start();
                Dispatcher.PushFrame(frame);
            }
        }
        // Returns in the tick that starts the clock. Without a graphics card one frame can outlast
        // the whole 350 ms, and a timed poll would find the motion already over.
        private static void WaitForStart(ClockGroup motion){
            var frame=new DispatcherFrame();
            var limit=new DispatcherTimer{Interval=TimeSpan.FromSeconds(15)};
            limit.Tick+=delegate{frame.Continue=false;};
            EventHandler changed=delegate{if(motion.CurrentState==ClockState.Active)frame.Continue=false;};
            motion.CurrentStateInvalidated+=changed;limit.Start();
            if(motion.CurrentState!=ClockState.Active)Dispatcher.PushFrame(frame);
            limit.Stop();motion.CurrentStateInvalidated-=changed;
            if(motion.CurrentState!=ClockState.Active)throw new TimeoutException("Opening animation did not start");
        }
        private static void Escape(Menu menu){
            var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(menu.Window),
                Environment.TickCount,Key.Escape){RoutedEvent=Keyboard.PreviewKeyDownEvent};
            menu.Window.RaiseEvent(key);
        }
        private static void CheckReversals(Menu menu,ScaleTransform zoom,int hz){
            double previous=0,worst=0;
            // Seek the real clocks to each sample. These are geometry tests, not FPS measurements.
            for(int n=1;n<.35*hz;n++){
                var time=TimeSpan.FromTicks((long)n*TimeSpan.TicksPerSecond/hz);
                Motion(menu).Controller.SeekAlignedToLastTick(time,TimeSeekOrigin.BeginTime);
                double before=zoom.ScaleX;
                if(before<previous || before>1)throw new Exception("Non-monotonic opening");
                previous=before;
                menu.Hide();
                worst=Math.Max(worst,Math.Abs(before-zoom.ScaleX));
                menu.Show(true);
                worst=Math.Max(worst,Math.Abs(before-zoom.ScaleX));
            }
            Check(worst*3840<.05,"subpixel reversal at "+hz+" Hz sample times on a 4K display");
        }
        [STAThread] public static int Main(){
            try{Run();Console.WriteLine(count+" animation checks passed");return 0;}
            catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
        private static void Run(){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var screen=new Rectangle(-2560,-1440,2560,1440);
            var origin=TaskbarStartButton.Origin(screen,new Rectangle(-1310,-60,60,60));
            Check(origin.X==.5 && origin.Y==1410.0/1440,"centered Start on a negative-coordinate screen");
            var scaled=TaskbarStartButton.Origin(new Rectangle(0,0,3840,2160),new Rectangle(1875,2070,90,90));
            Check(scaled==origin,"same normalized origin at 150% scale");
            var edge=TaskbarStartButton.Origin(screen,new Rectangle(-2560,-2,60,60));
            Check(edge.X==30.0/2560 && edge.Y==1,"left-aligned auto-hidden Start stays on the display");

            string path=Path.Combine(Path.GetTempPath(),"nour-animation-"+Guid.NewGuid()+".xml");
            try{
                using(var menu=new Menu(path)){
                    var surface=menu.Get<Grid>("Surface");
                    var zoom=(ScaleTransform)surface.RenderTransform;
                    var search=menu.Get<Border>("SearchCard");
                    var grid=menu.Get<ScrollViewer>("AppScroll");
                    var backdrop=menu.Get<Image>("Backdrop");
                    int hidden=0;
                    menu.Hidden+=delegate{hidden++;};
                    menu.Show(true);
                    Check(zoom.ScaleX<.001 && zoom.ScaleY==zoom.ScaleX,"no full-size frame before rendering");
                    menu.Hide();
                    Check(!menu.Window.IsVisible && hidden==1,"close before the first frame cancels the pending start");
                    menu.Show(true);
                    var image=backdrop.Source;
                    var anchor=surface.RenderTransformOrigin;
                    var motion=Motion(menu);
                    Check(motion.Timeline.Duration.TimeSpan.TotalMilliseconds==350,"350 ms open");
                    WaitForStart(motion);
                    foreach(int hz in new[]{60,120,144})CheckReversals(menu,zoom,hz);
                    Motion(menu).Controller.SeekAlignedToLastTick(TimeSpan.FromMilliseconds(70),TimeSeekOrigin.BeginTime);
                    double size=zoom.ScaleX,alpha=grid.Opacity;
                    Check(Math.Abs(size-.674)<.005 && zoom.ScaleY==size,"uniform cubic-bezier growth at 20% elapsed");
                    Check(alpha>0 && alpha<1 && search.Opacity==alpha &&
                        menu.Get<ScrollViewer>("FavoriteScroll").Opacity==alpha &&
                        menu.Get<ScrollViewer>("RecentScroll").Opacity==alpha,"synchronized icon and search fades");
                    Escape(menu);
                    Check(!menu.IsOpen && menu.Window.IsVisible && !surface.IsHitTestVisible,"Escape starts closing without hiding early");
                    Check(Motion(menu).Timeline.Duration.TimeSpan.TotalMilliseconds==250,"250 ms close");
                    Check(Math.Abs(zoom.ScaleX-size)<.001 && Math.Abs(grid.Opacity-alpha)<.001,"reversing preserves scale and fade");
                    var closing=Motion(menu);
                    menu.Hide();
                    Check(Motion(menu)==closing,"duplicate close is ignored");
                    menu.Show(true);
                    for(int n=0;n<10;n++){menu.Hide();menu.Show(true);}
                    Check(surface.RenderTransformOrigin==anchor && image!=null && image==backdrop.Source,"rapid toggles keep the same Start point and backdrop");
                    PumpUntil(delegate{return Motion(menu)==null;});
                    Check(menu.IsOpen && menu.Window.IsVisible && hidden==1 && surface.IsHitTestVisible,"no stale completion hides a reopened menu");
                    Check(zoom.ScaleX==1 && zoom.ScaleY==1 && !zoom.HasAnimatedProperties &&
                        search.Opacity==1 && grid.Opacity==1 && grid.CacheMode==null,"full-size layout with no retained clocks or temporary caches");
                    Check(menu.Get<TextBox>("Search").IsKeyboardFocused,"search retains keyboard focus");
                    menu.Get<Button>("SettingsButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(menu.Get<Grid>("SettingsLayer").IsVisible && menu.Get<Border>("SettingsPanel").IsKeyboardFocusWithin,"settings receive keyboard focus");
                    Escape(menu);
                    Check(!menu.Get<Grid>("SettingsLayer").IsVisible && menu.IsOpen && menu.Get<TextBox>("Search").IsKeyboardFocused,"Escape closes settings and returns to search");
                    menu.Get<Button>("CloseMenu").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    PumpUntil(delegate{return !menu.Window.IsVisible;});
                    Check(!menu.IsOpen && hidden==2 && zoom.ScaleX==0 && backdrop.Source==null,"close button finishes once and releases the backdrop");
                }
            }finally{if(File.Exists(path))File.Delete(path);}
        }
    }
}
