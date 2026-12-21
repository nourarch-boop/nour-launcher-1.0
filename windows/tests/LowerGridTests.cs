using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
namespace NourLauncher {
    internal static class LowerGridTests {
        static int count;
        const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
        static void Check(bool ok,string detail){
            if(!ok)throw new InvalidOperationException(detail);
            Console.WriteLine("PASS "+detail);count++;
        }
        static void Call(Menu menu,string name){typeof(Menu).GetMethod(name,flags).Invoke(menu,null);}
        static void Arrange(Menu menu,double w,double h){
            var frame=menu.Get<Grid>("Frame");
            // A list handles one waiting scroll request in each pass.
            for(int i=0;i<10;i++){
                frame.Measure(new Size(w,h));frame.Arrange(new Rect(0,0,w,h));frame.UpdateLayout();
            }
        }
        static void Clear(Menu menu,string name){
            var area=menu.Get<Grid>("ApplicationArea");
            var lower=menu.Get<DockPanel>("LowerApplications");
            var viewer=menu.Get<ScrollViewer>("AppScroll");
            double top=viewer.TranslatePoint(new Point(),area).Y;
            Check(lower.ClipToBounds && top>=area.ActualHeight*.5-1 && viewer.ActualHeight>0 &&
                top+viewer.ActualHeight<=area.ActualHeight+1,name+" stays in lower half");
        }
        static void Render(Menu menu,string dest){
            var card=menu.Get<Border>("AppsCard");var rect=new Rect(0,0,card.ActualWidth,card.ActualHeight);
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()){
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(41,29,52)),null,rect);
                dc.DrawRectangle(new VisualBrush(card),null,rect);
            }
            const double k=.6;
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(k*rect.Width),(int)Math.Ceiling(k*rect.Height),96*k,96*k,PixelFormats.Pbgra32);
            bitmap.Render(visual);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bitmap));
            using(var output=File.Create(dest))enc.Save(output);
        }
        [STAThread] public static int Main(string[] args){
            string path=Path.Combine(Path.GetTempPath(),"nour-lower-"+Guid.NewGuid()+".xml");
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var prefs=new Preferences{ShowCategories=false,ShowFavorites=true,ShowOverview=true,IconSize=140,GridSpacingX=40,GridSpacingY=40,LeftWidth=559.2,RecentHeight=132};
                prefs.Save(path);
                using(var m=new Menu(path)){
                    var all=typeof(Menu).GetField("all",flags);
                    if(args.Length>0){
                        var timeout=System.Diagnostics.Stopwatch.StartNew();
                        while((bool)typeof(Menu).GetField("loading",flags).GetValue(m) && timeout.ElapsedMilliseconds<10000){
                            var frame=new DispatcherFrame();var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(40)};
                            timer.Tick+=delegate{timer.Stop();frame.Continue=false;};timer.Start();Dispatcher.PushFrame(frame);
                        }
                    }else{
                        var items=Enumerable.Range(1,142).Select(i=>new Entry{Id="item"+i,Name="Example "+i,Category=i%2==0?"Other":"System",NoticeKey="item"+i}).ToList();
                        all.SetValue(m,items);typeof(Menu).GetField("loading",flags).SetValue(m,false);
                    }
                    Call(m,"RenderCatalog");Arrange(m,3072,1728);
                    var area=m.Get<Grid>("ApplicationArea");var view=m.Get<ScrollViewer>("AppScroll");
                    var grid=m.Get<WrapPanel>("Applications");
                    var recent=m.Get<Border>("RecentCard");var header=m.Get<StackPanel>("OverviewHeader");
                    Console.WriteLine("area={0} top={1} height={2} extent={3} icons={4}",area.ActualHeight,view.TranslatePoint(new Point(),area).Y,view.ViewportHeight,view.ExtentHeight,grid.Children.Count);
                    Clear(m,"applications grid");
                    Check(view.ScrollableHeight>0 && grid.Children.Count==((List<Entry>)all.GetValue(m)).Count,"full catalog available through scrolling");
                    Check(header.Visibility==Visibility.Visible && recent.Visibility==Visibility.Visible,"overview and recents visible");
                    if(args.Length>0)Render(m,args[0]);
                    view.ScrollToBottom();Arrange(m,3072,1728);Clear(m,"scrolling to the end");
                    Check(view.VerticalOffset>0 && Math.Abs(view.VerticalOffset-view.ScrollableHeight)<1,"last application row reachable");
                    var last=(Button)grid.Children[grid.Children.Count-1];double y=last.TranslatePoint(new Point(),view).Y;
                    Check(y>=-1 && y+last.ActualHeight<=view.ActualHeight+1,"last icon and caption fully visible");
                    if(args.Length>0)return 0;
                    m.Get<TextBox>("Search").Text="Example 11";Arrange(m,3072,1728);Clear(m,"search results");
                    Check(grid.Children.Count>0 && grid.Children.Count<142 && view.VerticalOffset<1,"search restarts at first result");
                    m.Get<TextBox>("Search").Text="";m.Get<Button>("ListView").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Arrange(m,1280,800);Clear(m,"list view");
                    m.Prefs.ListMode=false;m.Prefs.ShowOverview=false;m.Prefs.ShowFavorites=false;m.Prefs.GroupFolders=true;
                    Call(m,"LayoutChanged");Arrange(m,1280,800);Clear(m,"category folders");
                    ((Button)grid.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Arrange(m,1280,800);Clear(m,"folder contents");
                    Check(m.Get<Button>("FolderBack").Visibility==Visibility.Visible,"back button available");
                    m.Prefs.GroupFolders=false;m.Prefs.ShowOverview=true;Call(m,"LayoutChanged");Arrange(m,850,535);Clear(m,"compact layout");
                    Check(view.ScrollableHeight>0,"compact view remains scrollable");
                }
                Console.WriteLine(count+" lower-grid checks passed");return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{if(File.Exists(path))File.Delete(path);}
        }
    }
}