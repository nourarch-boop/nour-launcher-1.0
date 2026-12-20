using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NourLauncher {
    internal static class IconSizeTests {
        static int count;
        static void Check(bool ok,string label){if(!ok)throw new Exception("FAIL: "+label);Console.WriteLine("PASS: "+label);count++;}
        static void Call(Menu menu,string name){typeof(Menu).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(menu,null);}
        static double Size(Panel panel){return ((FrameworkElement)((StackPanel)((Button)panel.Children[0]).Content).Children[0]).Width;}
        [STAThread] public static int Main(string[] args){
            var application=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            string path=Path.Combine(Path.GetTempPath(),"nour-icon-size-"+Guid.NewGuid(),"settings.xml");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,"<Preferences><Transparency>40</Transparency></Preferences>");
            Check(Preferences.Read(path).IconSize==100,"older preferences default to 100%");
            using(var menu=new Menu(path)){
                var entry=new Entry{Id="a",Name="Sample application",Category="Other",NoticeKey="a"};
                typeof(Menu).GetField("all",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(menu,new List<Entry>{entry});
                menu.Prefs.Favorites.Add("a");menu.Prefs.Recent.Add("a");Call(menu,"RenderCatalog");
                Check(menu.Get<TextBlock>("AppsTitle").Text=="All applications","an installation without Nour apps still shows its catalog");
                var grid=menu.Get<WrapPanel>("Applications");var fav=menu.Get<WrapPanel>("Favorites");var recent=menu.Get<StackPanel>("RecentApps");var slider=menu.Get<Slider>("IconSize");
                Check(Size(grid)==40 && Size(fav)==40 && Size(recent)==32,"default icon sizes preserved");
                var original=grid.Children[0];slider.Value=160;
                Check(Size(grid)==64 && Size(fav)==64 && Math.Abs(Size(recent)-51.2)<0.01,"all shelves resize live to 160%");
                Check(Object.ReferenceEquals(original,grid.Children[0]),"live resize retains tile controls");
                Check(menu.Get<TextBlock>("IconSizeValue").Text=="160%","percentage label updates");
                slider.Value=60;
                Check(Size(grid)==24 && Size(fav)==24 && Math.Abs(Size(recent)-19.2)<0.01,"all shelves resize live to 60%");
                menu.Get<Button>("ListView").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Math.Abs(Size(grid)-15.6)<0.01,"list mode honors size");
                slider.Value=135;menu.Save();
                Check(Preferences.Read(path).IconSize==135 && Preferences.Read(path).Transparency==40,"size persists without changing transparency");
                if(args.Length>0){var panel=(FrameworkElement)slider.Parent;panel.Measure(new Size(220,400));panel.Arrange(new Rect(0,0,220,panel.DesiredSize.Height));panel.UpdateLayout();var bitmap=new RenderTargetBitmap(220,(int)Math.Ceiling(panel.ActualHeight),96,96,PixelFormats.Pbgra32);bitmap.Render(panel);var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bitmap));using(var stream=File.Create(args[0]))encoder.Save(stream);}
            }
            using(var menu=new Menu(path))Check(menu.Get<Slider>("IconSize").Value==135,"saved slider value restored on restart");
            Console.WriteLine(count+" icon size checks passed");return 0;
        }
    }
}
