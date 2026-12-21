using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace NourLauncher {
    // Lines of the launcher that must meet, and apps that must stay away.
    internal static class LauncherLayoutTests {
        static int count;
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        static void Check(bool ok,string label){if(!ok)throw new Exception("FAIL: "+label);Console.WriteLine("PASS: "+label);count++;}
        static object Call(Menu menu,string name,params object[] with){return typeof(Menu).GetMethod(name,flags).Invoke(menu,with.Length==0?null:with);}
        static void Arrange(Menu menu,double w,double h){
            var frame=menu.Get<Grid>("Frame");
            // A list handles one waiting scroll request in each pass.
            for(int i=0;i<10;i++){frame.InvalidateMeasure();frame.Measure(new Size(w,h));frame.Arrange(new Rect(0,0,w,h));frame.UpdateLayout();}
        }
        static FrameworkElement Icon(UIElement tile){return (FrameworkElement)((StackPanel)((Button)tile).Content).Children[0];}
        static Rect Place(Menu menu,FrameworkElement part){return new Rect(part.TranslatePoint(new Point(),menu.Get<Grid>("Frame")),new Size(part.ActualWidth,part.ActualHeight));}
        static FrameworkElement Card(Menu menu,string label){return (FrameworkElement)((FrameworkElement)menu.Get<TextBlock>(label).Parent).Parent;}
        static bool Same(double a,double b){return Math.Abs(a-b)<=1.01;}
        static List<string> Names(Panel panel){return panel.Children.Cast<Button>().Select(AutomationProperties.GetName).ToList();}
        static void Lines(Menu m,string at){
            var apps=m.Get<WrapPanel>("Applications");var recent=m.Get<WrapPanel>("RecentApps");var pinned=m.Get<WrapPanel>("Favorites");var system=m.Get<WrapPanel>("SystemActions");
            Rect a=Place(m,Card(m,"SystemLabel")),b=Place(m,m.Get<Border>("RecentCard")),c=Place(m,Card(m,"LauncherLabel"));
            Check(Same(a.Top,b.Top) && Same(b.Top,c.Top) && Same(a.Bottom,b.Bottom) && Same(b.Bottom,c.Bottom),at+": the three bottom cards share their top and bottom");
            Check(Same(Place(m,m.Get<TextBlock>("SystemLabel")).Top,Place(m,m.Get<TextBlock>("RecentLabel")).Top) && Same(Place(m,m.Get<TextBlock>("RecentLabel")).Top,Place(m,m.Get<TextBlock>("LauncherLabel")).Top),at+": their headings are on one line");
            Check(Same(Place(m,Icon(recent.Children[0])).Top,Place(m,Icon(system.Children[0])).Top) || Icon(system.Children[0]).ActualWidth<Icon(recent.Children[0]).ActualWidth,at+": their icons are on one line");
            Check(Same(Place(m,Icon(apps.Children[0])).Left,Place(m,m.Get<TextBlock>("AppsTitle")).Left) && Same(Place(m,Icon(recent.Children[0])).Left,Place(m,m.Get<TextBlock>("RecentLabel")).Left) &&
                Same(Place(m,Icon(pinned.Children[0])).Left,Place(m,m.Get<TextBlock>("FavoritesLabel")).Left) && Same(Place(m,Icon(system.Children[0])).Left,Place(m,m.Get<TextBlock>("SystemLabel")).Left),at+": icons start where their heading starts");
            double line=Place(m,Icon(apps.Children[0])).Top;var row=apps.Children.Cast<UIElement>().TakeWhile(x=>Same(Place(m,Icon(x)).Top,line)).ToList();
            Check(row.Count>3 && Enumerable.Range(0,Math.Min(row.Count,recent.Children.Count)).All(i=>Same(Place(m,Icon(row[i])).Left,Place(m,Icon(recent.Children[i])).Left)),at+": recent apps stand under the columns above");
            Check(Same(Place(m,Icon(row.Last())).Right,Place(m,(FrameworkElement)m.Get<TextBlock>("AppsTitle").Parent).Right),at+": a full row ends at the other edge");
            Check(Same(Place(m,Icon(system.Children[4])).Right,Place(m,m.Get<Grid>("SystemArea")).Right),at+": so do the system buttons");
        }
        [STAThread] public static int Main(){
            new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            string path=Path.Combine(Path.GetTempPath(),"nour-hidden-"+Guid.NewGuid()+".xml");
            try{
                var first=new Preferences{IconSize=140,GridSpacingY=18,LeftWidth=559.2,RightWidth=254.4,RecentHeight=132};
                for(int i=1;i<=12;i++){first.Favorites.Add("item"+i);first.Recent.Add("item"+(i+3));}
                first.Save(path);
                using(var m=new Menu(path)){
                    var items=Enumerable.Range(1,60).Select(i=>new Entry{Id="item"+i,Name=(i%7==0?"An application with a long name ":"Example ")+i,Category=i==60?"Games":i%2==0?"Other":"System",NoticeKey="item"+i}).ToList();
                    typeof(Menu).GetField("all",flags).SetValue(m,items);typeof(Menu).GetField("loading",flags).SetValue(m,false);Call(m,"RenderCatalog");
                    // Positions are rounded to whole pixels, which come out differently at each display scale.
                    foreach(double scale in new[]{1,1.25,1.5,2}){
                        Visual root=m.Get<Grid>("Frame");while(VisualTreeHelper.GetParent(root)!=null)root=(Visual)VisualTreeHelper.GetParent(root);
                        VisualTreeHelper.SetRootDpi(root,new DpiScale(scale,scale));string at=" at "+scale*100+"%";
                        m.Get<Slider>("IconSize").Value=140;Arrange(m,3072,1728);Lines(m,"large screen"+at);
                        m.Get<Slider>("IconSize").Value=100;Arrange(m,1920,1080);Lines(m,"full HD"+at);
                        m.Get<Slider>("IconSize").Value=160;Arrange(m,2560,1440);Lines(m,"largest icons"+at);
                    }

                    Call(m,"Pin","item30",true);m.Prefs.Recent.Insert(0,"item31");Call(m,"RenderShelves");Arrange(m,2560,1440);
                    foreach(string shelf in new[]{"Favorites","RecentApps"}){
                        var tiles=m.Get<WrapPanel>(shelf).Children.Cast<Button>().ToList();
                        Check(tiles.Select(x=>((FrameworkElement)((StackPanel)x.Content).Children[1]).Width).Distinct().Count()==1 && tiles.Select(Icon).Select(x=>Math.Round(x.ActualWidth,2)).Distinct().Count()==1,shelf+": a new app gets the measures of the others");
                    }
                    Check(m.Get<WrapPanel>("RecentApps").Children.Cast<UIElement>().Select(x=>Math.Round(Place(m,Icon(x)).Top)).Distinct().Count()==1,"recent apps stay on one row");
                    var apps=m.Get<WrapPanel>("Applications");var categories=m.Get<StackPanel>("Categories");
                    Call(m,"HideApp",items[4]);Call(m,"HideApp",items[59]);
                    Check(!Names(apps).Contains("Example 5") && apps.Children.Count==58,"a hidden app leaves the grid");
                    Check(!Names(m.Get<WrapPanel>("Favorites")).Contains("Example 5") && !Names(m.Get<WrapPanel>("RecentApps")).Contains("Example 5"),"and the favourites and recent apps");
                    Check(m.Prefs.Favorites.Contains("item5") && m.FindEntry("item5")!=null,"it keeps its place there, and in the dock");
                    Check(!Names(categories).Contains("Games"),"a category without apps to show goes too");
                    m.Get<TextBox>("Search").Text="Example 5";Check(!Names(apps).Contains("Example 5") && Names(apps).Contains("Example 50"),"search leaves it out");m.Get<TextBox>("Search").Text="";
                    Check(m.Get<Border>("Notice").Visibility==Visibility.Visible,"a message says what happened");
                    m.Get<Button>("NoticeUndo").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Check(Names(categories).Contains("Games") && m.Get<Border>("Notice").Visibility!=Visibility.Visible,"Undo brings the last one back");
                    var list=(StackPanel)typeof(Menu).GetField("hiddenList",flags).GetValue(m);
                    var show=((DockPanel)list.Children[0]).Children.OfType<Button>().Single();
                    Check(list.Children.OfType<DockPanel>().Count()==1 && AutomationProperties.GetName(show)=="Show Example 5","settings list the hidden app");
                    m.Save();Check(Preferences.Read(path).Hidden.SequenceEqual(new[]{"item5"}),"it stays hidden after a restart");
                    show.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Check(Names(apps).Contains("Example 5") && m.Prefs.Hidden.Count==0 && Names(m.Get<WrapPanel>("Favorites"))[4]=="Example 5","and returns to its old places from settings");
                    var tile=(Button)apps.Children[0];tile.RaiseEvent((RoutedEventArgs)Activator.CreateInstance(typeof(ContextMenuEventArgs),BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{tile,true},null));
                    var hide=tile.ContextMenu.Items.OfType<MenuItem>().Single(x=>(string)x.Header=="Hide from launcher");string name=AutomationProperties.GetName(tile);
                    hide.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));Check(!Names(apps).Contains(name) && m.Prefs.Hidden.Count==1,"right-click hides an app");
                    m.Prefs.Save(path);
                }
                Console.WriteLine(count+" alignment and hiding checks passed");return 0;
            }catch(Exception e){Console.Error.WriteLine(e);return 1;}
            finally{if(File.Exists(path))File.Delete(path);}
        }
    }
}
