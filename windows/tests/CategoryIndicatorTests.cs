using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Ellipse=System.Windows.Shapes.Ellipse;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NourLauncher {
    internal static class CategoryIndicatorTests {
        private static int count;
        private static void Check(bool value,string name){
            if(!value)throw new Exception("FAIL: "+name);
            Console.WriteLine("PASS: "+name);count++;
        }
        private static Button Find(StackPanel panel,string name){
            return panel.Children.Cast<Button>().Single(b=>AutomationProperties.GetName(b)==name);
        }
        private static bool Dot(Button b){
            return ((Grid)b.Content).Children.OfType<Ellipse>().Any(e=>e.Fill is SolidColorBrush && ((SolidColorBrush)e.Fill).Color.G>((SolidColorBrush)e.Fill).Color.R);
        }
        [STAThread] public static int Main(string[] args){
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            string path=Path.Combine(Path.GetTempPath(),"nour-launcher-test-"+Guid.NewGuid(),"settings.xml");
            using(var menu=new Menu(path)){
                var entries=new List<Entry>{
                    new Entry{Id="old",Name="Old app",Category="Games",NoticeKey="old"},
                    new Entry{Id="aural",Name="Aural Player",Category="Nour apps",NoticeKey="aural"},
                    new Entry{Id="edge",Name="Browser",Category="Internet",NoticeKey="edge"}
                };
                menu.Prefs.NewApps.Observe(new[]{"old"},new string[0]);
                menu.Prefs.NewApps.Observe(entries.Select(e=>e.NoticeKey),new string[0]);
                typeof(Menu).GetField("all",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(menu,entries);
                typeof(Menu).GetMethod("RenderCatalog",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(menu,null);
                var panel=menu.Get<StackPanel>("Categories");
                var title=menu.Get<TextBlock>("AppsTitle");
                var tiles=menu.Get<WrapPanel>("Applications");
                var search=menu.Get<TextBox>("Search");
                Check(title.Text=="Nour apps" && tiles.Children.Count==1 && ((Button)tiles.Children[0]).Tag==entries[1],"first scan opens directly to Nour apps");
                search.Text="Browser";
                Check(tiles.Children.Count==1 && ((Button)tiles.Children[0]).Tag==entries[2],"search still finds apps outside Nour apps");
                Find(panel,"All applications").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(tiles.Children.Count==3,"All applications remains selectable");
                search.Text="Old";
                typeof(Menu).GetMethod("ResetForOpen",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(menu,null);
                Check(title.Text=="Nour apps" && search.Text=="" && tiles.Children.Count==1 && ((Button)tiles.Children[0]).Tag==entries[1],"reopen resets category and search");
                Check(Dot(Find(panel,"Nour apps")),"green dot beside the Nour apps category");
                Check(Dot(Find(panel,"Internet")) && !Dot(Find(panel,"Games")),"only categories with unseen apps have dots");
                Check(!Dot(Find(panel,"All applications")),"aggregate row does not clear or duplicate category alerts");
                Check(AutomationProperties.GetHelpText(Find(panel,"Nour apps"))=="1 newly installed app","screen-reader notification is descriptive");
                if(args.Length>0) {
                    panel.Measure(new Size(270,500));panel.Arrange(new Rect(0,0,270,panel.DesiredSize.Height));panel.UpdateLayout();
                    var bitmap=new RenderTargetBitmap(270,Math.Max(1,(int)Math.Ceiling(panel.ActualHeight)),96,96,PixelFormats.Pbgra32);
                    bitmap.Render(panel);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));
                    using(var stream=File.Create(args[0]))encoder.Save(stream);
                }
                Find(panel,"Nour apps").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!Dot(Find(panel,"Nour apps")) && Dot(Find(panel,"Internet")),"clicking the category clears its dot only");
                Check(!Preferences.Read(path).NewApps.IsUnread("aural") && Preferences.Read(path).NewApps.IsUnread("edge"),"category acknowledgement saved immediately");
                var oldShelf=new List<string>{"shortcut:new","old","app:new"};
                var aliases=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){{"shortcut:new","app:new"}};
                typeof(Menu).GetMethod("NormalizeShelfIds",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new object[]{oldShelf,aliases});
                Check(oldShelf.SequenceEqual(new[]{"app:new","old"}),"indexed shortcuts retain favorites and recents without duplicates");
            }
            Console.WriteLine(count+" category UI checks passed");return 0;
        }
    }
}
