using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using Drawing=System.Drawing;
using Forms=System.Windows.Forms;

namespace NourLauncher {
    // The stack of recent apps at the end of the dock, and the bar with the time and connections.
    internal static class DockExtrasTests {
        private const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        static int count;
        static void Check(bool value,string message){
            if(!value)throw new InvalidOperationException(message);
            count++;Console.WriteLine("PASS "+message);
        }
        static void Pump(int millis){
            var frame=new DispatcherFrame();var timer=new DispatcherTimer(DispatcherPriority.Normal){Interval=TimeSpan.FromMilliseconds(millis)};
            timer.Tick+=delegate{timer.Stop();frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);
        }
        static bool Until(Func<bool> done,int limit){
            var clock=Stopwatch.StartNew();while(!done()){if(clock.ElapsedMilliseconds>limit)return false;Pump(15);}return true;
        }
        static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));}
        static Entry App(string id,string executable=null){return new Entry{Id=id,Name="App "+id,Category="Other",NoticeKey=id,Executable=executable};}
        static string Ids(IEnumerable<Entry> entries){return String.Join(",",entries.Select(e=>e.Id).ToArray());}

        static void CheckPlan(){
            const double icon=46;double step=AppFan.Step(icon),half=AppFan.DiscSize(icon)/2;
            foreach(string edge in new[]{"Bottom","Top","Left","Right"}){
                var away=edge=="Bottom"?new Vector(0,-1):edge=="Top"?new Vector(0,1):edge=="Left"?new Vector(1,0):new Vector(-1,0);
                var plan=AppFan.Plan(6,icon,edge,44,1500,900,900);
                bool even=Enumerable.Range(1,5).All(n=>Math.Abs((plan[n]-plan[n-1]).Length-step)<.5);
                Check(plan.Count==6 && even,edge+": six discs at an even distance along the curve");
                Check(plan[0]*away-half>=44+7.5,edge+": the first disc keeps clear of the dock");
                Check(Enumerable.Range(1,5).All(n=>plan[n]*away>plan[n-1]*away),edge+": every disc is farther from the dock than the one before");
            }
            Check(AppFan.Plan(6,icon,"Bottom",37,1500,900,900).Last().X>0 && AppFan.Plan(6,icon,"Bottom",37,1500,900,20).Last().X<0,"the curve turns away from a screen edge");
            var tight=AppFan.Plan(10,icon,"Bottom",37,330,900,900);
            Check(tight.Count==3 && -tight.Last().Y+half<=330,"only as many discs as the screen has room for");
            Check(AppFan.Plan(4,icon,"Bottom",37,40,900,900).Count==0,"no discs without room");
        }
        static void CheckText(){
            var english=CultureInfo.GetCultureInfo("en-US");var german=CultureInfo.GetCultureInfo("de-DE");var day=new DateTime(2026,12,21,10,57,0);
            Check(ClockText.Time(day,english).Replace('\u202F',' ')=="10:57 AM" && ClockText.Time(day,german)=="10:57","the time follows the region's clock");
            Check(ClockText.Date(day,english)=="Mon, Dec 21" && ClockText.Date(day,german).StartsWith("Mo 21."),"the date follows the region's order");
            Check(ClockText.Start(day,DayOfWeek.Sunday)==new DateTime(2026,11,29) && ClockText.Start(day,DayOfWeek.Monday)==new DateTime(2026,11,30),"the month starts on the region's first weekday");
            Check(ClockText.Start(new DateTime(2026,2,10),DayOfWeek.Sunday)==new DateTime(2026,2,1),"a month that starts on the first weekday has no days before it");
            Check(new LinkState{Wireless=true,Network="Home"}.WifiText=="Wi-Fi: Home" && new LinkState{Wired=true}.WifiText=="Connected by cable" && new LinkState{HasWifi=true}.WifiText=="Wi-Fi is off" && new LinkState{HasWifi=true,WifiOn=true}.WifiText=="Wi-Fi: not connected","the connection is described in words");
            Check(new LinkState{Bars=2}.Same(new LinkState{Bars=2}) && !new LinkState{Bars=2}.Same(new LinkState{Bars=3}) && !new LinkState().Same(null),"only a changed connection redraws the bar");
            Check(new LinkReader().Read()!=null,"the connections can be read without an error");
        }
        static Drawing.Rectangle Place(FrameworkElement element){
            var a=element.PointToScreen(new Point(0,0));var b=element.PointToScreen(new Point(element.ActualWidth,element.ActualHeight));
            return Drawing.Rectangle.FromLTRB((int)Math.Round(a.X),(int)Math.Round(a.Y),(int)Math.Round(b.X),(int)Math.Round(b.Y));
        }
        static StackPanel Row(DockWindow dock){return (StackPanel)((ScrollViewer)((Border)dock.Content).Child).Content;}
        static void Fill(Menu menu,List<Entry> entries){typeof(Menu).GetField("all",Hidden).SetValue(menu,entries);}

        static void CheckApps(Menu menu,DockController dock){
            var p=menu.Prefs;string root=Path.Combine(Path.GetTempPath(),"nour-none");
            var apps=new[]{"a","b","c","d","e","f","g","h"}.Select(id=>App(id)).ToList();
            apps.Add(App("office",root+@"\Office\Editors\Office.exe"));apps[8].Name="Office";
            apps.Add(App("new",root+@"\Office\Editors\Office.exe"));
            apps.Add(App("self",Assembly.GetExecutingAssembly().Location));
            Fill(menu,apps);p.DockItems.Clear();
            p.Recent.Clear();p.Recent.AddRange(new[]{"self","c","gone","a","b"});p.Favorites.Clear();p.Favorites.AddRange(new[]{"b","d","e","f","g","h"});
            Check(Ids(dock.StackApps())=="c,a,b,d,e,f","recent apps come first and favorites fill the stack");
            p.DockItems.Add(DockItem.FromEntry(apps[0]));
            Check(Ids(dock.StackApps())=="c,b,d,e,f,g","an app that is pinned to the dock is left out");
            p.DockStackSource=Menu.FavoriteApps;Check(Ids(dock.StackApps())=="b,d,e,f,g,h","the stack can show favorites only");
            p.DockStackSource=Menu.RecentApps;p.DockStackCount=3;Check(Ids(dock.StackApps())=="c,b,d","the number of apps is adjustable");
            p.DockStackCount=6;p.DockStack=false;Check(dock.StackApps().Count==0,"the stack can be turned off");p.DockStack=true;
            p.DockItems.Clear();p.Recent.Insert(0,"new");p.Recent.Insert(0,"office");
            p.DockItems.Add(new DockItem{Path=root+@"\Office\Editors\editors.exe",Name="editors",Executable=root+@"\Office\Editors\editors.exe"});
            Check(!Ids(dock.StackApps()).Contains("office") && !Ids(dock.StackApps()).Contains("new"),"a pinned file counts for every entry of its program");
            Check(Menu.MainApp(menu.AppsOf(root+@"\Office\Editors\editors.exe","x")).Id=="office" && Menu.MainApp(new List<Entry>())==null,"a window counts for the main entry of its program");
            Check(menu.AppsOf(null,"x").Count==0 && menu.AppsOf(root+@"\Other\app.exe","x").Count==0,"an unknown program counts for none");
            p.DockItems.Clear();
            menu.NoteOpened(apps[1]);menu.NoteOpened(apps[1]);
            Check(p.Recent[0]=="b" && p.Recent.Count(id=>id=="b")==1,"an opened app moves to the front once");
            p.Recent.AddRange(Enumerable.Range(1,20).Select(n=>"x"+n));menu.NoteOpened(apps[3]);
            Check(p.Recent.Count==16 && p.Recent[0]=="d","the list of recent apps stays short");
            p.Recent.Clear();p.Recent.AddRange(new[]{"a","b","c","d","e","f"});
        }
        static void CheckStack(Menu menu,DockController dock){
            var p=menu.Prefs;var window=Application.Current.Windows.OfType<DockWindow>().Single();
            var last=Row(window).Children.OfType<Button>().Last();
            Check(System.Windows.Automation.AutomationProperties.GetName(last)=="Open recent apps","the stack takes the place of the + button");
            p.DockStack=false;dock.Refresh();
            Check(Object.Equals(Row(window).Children.OfType<Button>().Last().Content,"+"),"without the stack the + button is back");
            p.DockStack=true;dock.Refresh();last=Row(window).Children.OfType<Button>().Last();
            var before=Desktop.GetForegroundWindow();
            Click(last);
            Check(window.Fan.IsOpen && window.Fan.Count==6 && System.Windows.Automation.AutomationProperties.GetName(last)=="Close recent apps","a click fans the apps out");
            Check(Until(()=>window.Fan.Buttons.All(b=>b.Opacity>.99),4000),"every disc appears");
            Pump(500);
            Check(Desktop.GetForegroundWindow()==before,"the fan does not take the focus");
            var screen=Forms.Screen.PrimaryScreen.Bounds;var dockPlace=Place((FrameworkElement)window.Content);
            var places=window.Fan.Buttons.Select(b=>Place((FrameworkElement)b.Content)).ToList();
            Check(places.All(r=>screen.Contains(r) && !r.IntersectsWith(dockPlace)),"the discs lie on the screen and beside the dock");
            Check(!places.Where((r,n)=>places.Skip(n+1).Any(o=>o.IntersectsWith(r))).Any(),"the discs do not touch each other");
            Click(last);Check(!window.Fan.IsOpen && Until(()=>!window.Fan.IsVisible,4000),"a second click folds the apps up");
            Click(last);Click(last);Click(last);Pump(700);
            Check(window.Fan.IsOpen && window.Fan.IsVisible && window.Fan.Buttons.All(b=>b.Opacity>.99),"quick clicks end in the last state");
            window.Fan.DismissNow();Check(!window.Fan.IsVisible,"the fan can close at once");
            Entry launched=null,pinned=null;var fan=new AppFan();
            Action open=delegate{fan.Show(dock.StackApps(),new Drawing.Point(screen.Left+screen.Width/2,screen.Bottom-60),50,screen,Desktop.Scale(screen),p,x=>false,e=>launched=e,e=>pinned=e);};
            open();Click(fan.Buttons.ElementAt(2));
            Check(launched!=null && launched.Id=="c" && !fan.IsOpen,"a disc opens its app and closes the fan");
            open();((MenuItem)fan.Buttons.ElementAt(1).ContextMenu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(pinned!=null && pinned.Id=="b" && !fan.IsOpen,"a disc's menu pins its app");
            fan.Close();
        }
        static void CheckBar(Menu menu,DockController dock){
            var p=menu.Prefs;var window=Application.Current.Windows.OfType<DockWindow>().Single();var bar=window.Status;var screen=Forms.Screen.PrimaryScreen.Bounds;
            var culture=CultureInfo.CurrentCulture;var now=DateTime.Now;
            Check(bar.IsVisible && bar.Shown && (bar.TimeText==ClockText.Time(now,culture) || bar.TimeText==ClockText.Time(now.AddMinutes(-1),culture)) && bar.DateText.Length>0,"the bar shows the time and the date");
            Check(Until(()=>dock.Links!=null,8000),"the bar receives the state of the connections");
            foreach(string edge in new[]{"Bottom","Top","Left","Right"}){
                p.DockPosition=edge;dock.Apply();Pump(700);
                window=Application.Current.Windows.OfType<DockWindow>().Single();bar=window.Status;
                Check(bar.Shown && screen.Contains(bar.Bounds) && bar.Bounds.Right>screen.Right-40 && (edge=="Top"?bar.Bounds.Top<screen.Top+60:bar.Bounds.Bottom>screen.Bottom-120),edge+": the bar is in its corner");
                for(int n=0;n<60;n++)p.DockItems.Add(new DockItem{Path=@"C:\none"+n,Name="Item "+n});
                dock.Refresh();Pump(300);
                Check(!Place((FrameworkElement)window.Content).IntersectsWith(bar.Bounds) && screen.Contains(Place((FrameworkElement)window.Content)),edge+": a crowded dock leaves the bar free");
                p.DockItems.Clear();
            }
            p.DockPosition="Bottom";dock.Apply();Pump(700);window=Application.Current.Windows.OfType<DockWindow>().Single();bar=window.Status;var calendar=bar.Calendar;
            Click(bar.Clock);Pump(500);
            var today=DateTime.Today;var month=new DateTime(today.Year,today.Month,1);
            Check(calendar.IsOpen && calendar.IsVisible && calendar.Month==month && calendar.Days.Children.Count==42,"the time opens the calendar on this month");
            var days=calendar.Days.Children.OfType<Border>().ToList();
            Check(days.Where(d=>d.Background!=System.Windows.Media.Brushes.Transparent).Select(d=>(DateTime)d.Tag).SequenceEqual(new[]{today}),"only today is marked");
            Click(calendar.Later);Check(calendar.Month==month.AddMonths(1) && calendar.Today.Visibility==Visibility.Visible,"the arrows change the month");
            Click(calendar.Earlier);Click(calendar.Earlier);Check(calendar.Month==month.AddMonths(-1),"earlier months can be seen");
            Click(calendar.Today);Check(calendar.Month==month && calendar.Today.Visibility!=Visibility.Visible,"Today returns to this month");
            Click(bar.Clock);Check(!calendar.IsOpen && Until(()=>!calendar.IsVisible,4000),"a second click closes the calendar");
            dock.HideStatus();Pump(100);
            Check(!p.DockStatus && !window.Status.Shown && ((CheckBox)typeof(Menu).GetField("dockStatus",Hidden).GetValue(menu)).IsChecked==false,"the bar can be hidden from its own menu");
            p.DockStatus=true;dock.Apply();Pump(700);
            Check(Application.Current.Windows.OfType<DockWindow>().Single().Status.Shown,"the bar comes back");
        }
        static void CheckSettings(string file){
            var p=new Preferences();
            Check(p.DockStack && p.DockStatus && p.DockStackSource==Menu.RecentApps && p.DockStackCount==6,"both parts are on by default");
            p.DockStack=false;p.DockStatus=false;p.DockStackSource=Menu.FavoriteApps;p.DockStackCount=9;p.Save(file);
            var q=Preferences.Read(file);
            Check(!q.DockStack && !q.DockStatus && q.DockStackSource==Menu.FavoriteApps && q.DockStackCount==9,"the settings persist");
            string xml=File.ReadAllText(file);
            foreach(string name in new[]{"DockStackSource","DockStackCount","DockStack","DockStatus"})xml=System.Text.RegularExpressions.Regex.Replace(xml,"\\s*<"+name+">[^<]*</"+name+">","");
            File.WriteAllText(file,xml);q=Preferences.Read(file);
            Check(!xml.Contains("DockSta") && q.DockStack && q.DockStatus && q.DockStackCount==6,"settings of an older version get the defaults");
            File.Delete(file);
        }
        [STAThread] public static int Main(){
            var file=Path.Combine(Path.GetTempPath(),"nour-extras-"+Guid.NewGuid().ToString("N")+".xml");
            try{
                CheckPlan();CheckText();CheckSettings(file);
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                using(var menu=new Menu(file)){
                    var p=menu.Prefs;p.MagicMotion=false;p.DockHideFullscreen=false;p.DockEnabled=true;
                    // The real list of apps arrives in the background. Replace it once it is there.
                    var all=typeof(Menu).GetField("all",Hidden);Until(()=>((List<Entry>)all.GetValue(menu)).Count>0,15000);
                    using(var dock=new DockController(menu,delegate{})){
                        Pump(900);CheckApps(menu,dock);dock.Refresh();Pump(100);
                        CheckStack(menu,dock);CheckBar(menu,dock);
                        ((Dictionary<string,Selector>)typeof(Menu).GetField("choices",Hidden).GetValue(menu))["App stack shows"].SelectedItem=Menu.FavoriteApps;
                        Check(p.DockStackSource==Menu.FavoriteApps,"the settings choose what the stack shows");
                        p.DockStack=false;p.DockStackCount=9;typeof(Menu).GetMethod("ResetDock",Hidden).Invoke(menu,null);
                        Check(p.DockStack && p.DockStackCount==6 && p.DockStackSource==Menu.RecentApps,"restoring the dock's defaults includes both parts");
                    }
                }
                Console.WriteLine(count+" dock stack and bar checks passed");return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
            finally{if(File.Exists(file))File.Delete(file);}
        }
    }
}
