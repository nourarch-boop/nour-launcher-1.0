using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Reflection;
using Forms=System.Windows.Forms;
using Area=System.Drawing.Rectangle;

namespace NourLauncher{
    internal static class LauncherOriginTests {
        static int count;
        static void Check(bool pass,string label){
            if(!pass)throw new InvalidOperationException("FAIL "+label);
            count++;Console.WriteLine("PASS "+label);
        }
        static void Wait(int ms){
            var frame=new DispatcherFrame();
            var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
            t.Tick+=delegate{t.Stop();frame.Continue=false;};
            t.Start();Dispatcher.PushFrame(frame);
        }
        static void Settle(Menu menu){
            var field=typeof(Menu).GetField("transition",BindingFlags.Instance|BindingFlags.NonPublic);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            while(field.GetValue(menu)!=null){
                if(clock.ElapsedMilliseconds>4000)throw new TimeoutException("launcher did not finish transition");
                Wait(15);
            }
        }
        static DockWindow Dock {get{return Application.Current.Windows.OfType<DockWindow>().Single();}}
        static Button Tile(){
            var stack=(StackPanel)((ScrollViewer)((Border)Dock.Content).Child).Content;
            return stack.Children.OfType<Button>().First(b=>Object.Equals(b.ToolTip,"Nour Launcher"));
        }
        static Point Center(){
            var image=(FrameworkElement)((StackPanel)Tile().Content).Children[0];
            return image.PointToScreen(new Point(image.ActualWidth/2,image.ActualHeight/2));
        }
        static void Verify(Point norm, Point actual,Area area,string label){
            double dx=Math.Abs(area.Left+norm.X*area.Width-actual.X),dy=Math.Abs(area.Top+norm.Y*area.Height-actual.Y);
            Console.WriteLine("{0} icon ({1:F1},{2:F1}) delta ({3:F2},{4:F2}) pixels",label,actual.X,actual.Y,dx,dy);
            Check(dx<=1.1 && dy<=1.1,label);
        }
        [STAThread] public static int Main(){
            var path=Path.Combine(Path.GetTempPath(),"nour-origin-"+Guid.NewGuid().ToString("N")+".xml");
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var fake=new Area(-2560,-1440,2560,1440);
                var point=new Point(-2034,-136);
                Verify(new LauncherAnchor(fake,point).Origin,point,fake,"negative monitor coordinates");
                using(var menu=new Menu(path)){
                    var p=menu.Prefs;var area=Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
                    menu.Window.Opacity=0;p.DockEnabled=true;p.DockMonitor="Pointer";p.DockHideFullscreen=false;p.MagicMotion=false;
                    var surface=menu.Get<Grid>("Surface");
                    using(var dock=new DockController(menu,delegate{menu.Show(false);})){
                        Wait(850);
                        foreach(string side in new[]{"Bottom","Left","Top","Right"}){
                            p.DockPosition=side;dock.Apply();Wait(90);
                            var expected=Center();
                            Verify(menu.ResolveLauncherAnchor(area).Value.Origin,expected,area,side+" rendered center");
                        }
                        p.DockPosition="Bottom";dock.Apply();Wait(80);
                        var first=Center();
                        dock.AddPath(typeof(LauncherOriginTests).Assembly.Location);Wait(80);
                        var next=Center();
                        Check(next.X<first.X-5,"launcher moves as dock content grows");
                        Verify(menu.ResolveLauncherAnchor(area).Value.Origin,next,area,"expanded dock");
                        p.DockIconSize=65;p.DockSpacing=19;p.DockPadding=16;dock.Apply();Wait(100);
                        var clicked=Center();
                        Tile().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Check(menu.IsOpen && !Dock.IsVisible,"dock icon opens launcher and hides dock immediately");
                        Verify(surface.RenderTransformOrigin,clicked,area,"opening scale pivot after size and spacing change");
                        Wait(100);menu.Hide();menu.Show(false);
                        Verify(surface.RenderTransformOrigin,clicked,area,"rapid reversal keeps pivot");
                        Settle(menu);menu.Hide();
                        Verify(surface.RenderTransformOrigin,clicked,area,"return to the same icon");
                        Settle(menu);Check(Dock.IsVisible && !menu.Window.IsVisible,"dock is back when closing completes");
                        p.DockPosition="Left";dock.Apply();Wait(100);
                        var fromLeft=Center();
                        menu.Show(false);
                        Verify(surface.RenderTransformOrigin,fromLeft,area,"keyboard or tray entry follows current icon");
                        Settle(menu);
                        Check(menu.IsOpen && menu.Window.IsVisible,"launcher fully open before moving dock");
                        p.DockPosition="Top";p.DockIconSize=40;dock.Apply();Wait(80);
                        menu.Hide();var retarget=surface.RenderTransformOrigin;
                        Settle(menu);
                        Verify(retarget,Center(),area,"changing dock edge while launcher open retargets closing");
                        p.DockAutoHide=true;dock.Apply();Wait(1250);
                        var auto=menu.ResolveLauncherAnchor(area);
                        Check(auto.HasValue,"auto-hide retains launch location");
                        p.DockAutoHide=false;dock.Apply();Wait(100);
                        Verify(auto.Value.Origin,Center(),area,"auto-hidden icon center");
                        p.DockShowLauncher=false;p.DockItems.Clear();dock.Apply();Wait(100);
                        Check(!menu.ResolveLauncherAnchor(area).HasValue,"no launcher icon uses original fallback");
                        p.DockEnabled=false;dock.Apply();
                        Check(!menu.ResolveLauncherAnchor(area).HasValue,"disabled dock fallback");
                    }
                    Check(menu.ResolveLauncherAnchor==null,"dock disposal detaches origin provider");
                }
                Console.WriteLine(count+" launcher origin checks passed");return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
            finally{if(File.Exists(path))File.Delete(path);}
        }
    }
}