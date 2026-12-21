using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Path=System.IO.Path;

namespace NourLauncher {
    internal static class SettingsTests {
        private static int count;
        private static void Check(bool ok,string name){
            if(!ok)throw new Exception("FAIL: "+name);
            Console.WriteLine("PASS: "+name);count++;
        }
        private static void Click(Button button){button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
        private static void Render(FrameworkElement panel,string path){
            panel.UpdateLayout();
            var bmp=new RenderTargetBitmap((int)Math.Ceiling(panel.ActualWidth*1.5),(int)Math.Ceiling(panel.ActualHeight*1.5),144,144,PixelFormats.Pbgra32);
            bmp.Render(panel);
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using(var stream=File.Create(path))encoder.Save(stream);
        }
        [STAThread] public static int Main(string[] args){
            try{
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                string path=Path.Combine(Path.GetTempPath(),"nour-appearance-"+Guid.NewGuid(),"settings.xml");
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllText(path,"<Preferences><Transparency>15</Transparency><Blur>25</Blur><IconSize>140</IconSize></Preferences>");
                using(var menu=new Menu(path)){
                    var layer=menu.Get<Grid>("SettingsLayer");
                    var panel=menu.Get<Border>("SettingsPanel");
                    var frame=menu.Get<Grid>("Frame");
                    var button=menu.Get<Button>("SettingsButton");
                    var shade=menu.Get<Rectangle>("Shade");
                    var text=menu.Get<TextBox>("ColorHex");
                    var hue=menu.Get<Slider>("Hue");
                    var picker=menu.Get<Grid>("ColorField");
                    Check(menu.Prefs.BackgroundColor=="#0E1722" && text.Text=="#0E1722","old settings retain the original tint");
                    Check(layer.Visibility==Visibility.Collapsed,"settings start closed");
                    Click(button);
                    Check(layer.Visibility==Visibility.Visible,"gear opens settings");
                    frame.Measure(new Size(1280,800));frame.Arrange(new Rect(0,0,1280,800));frame.UpdateLayout();
                    foreach(string name in new[]{"Transparency","Blur","IconSize"}){
                        Check(panel.IsAncestorOf(menu.Get<Slider>(name)),name+" is inside the popup");
                    }
                    Check(picker.ActualWidth>260 && panel.ActualHeight>380 && panel.ActualHeight<700,"popup fits a normal desktop");
                    var middle=panel.TranslatePoint(new Point(panel.ActualWidth/2,panel.ActualHeight/2),frame);
                    Check(Math.Abs(middle.X-frame.ActualWidth/2)<1 && Math.Abs(middle.Y-frame.ActualHeight/2)<1,"floating settings centered on launcher");
                    var list=menu.Get<ScrollViewer>("SettingsScroll");
                    var pages=menu.Get<ListBox>("SettingsPages");
                    pages.SelectedIndex=2;frame.UpdateLayout();
                    Check(menu.Get<Grid>("DockPage").IsVisible==menu.Window.IsVisible && menu.Get<Grid>("DockPage").Visibility==Visibility.Visible && menu.Get<Grid>("AppearancePage").Visibility==Visibility.Collapsed && menu.Get<TextBlock>("SettingsTitle").Text=="Desktop Dock","the Dock segment shows the dock's page");
                    list.ScrollToVerticalOffset(60);frame.UpdateLayout();
                    pages.SelectedIndex=1;frame.UpdateLayout();
                    Check(menu.Get<Button>("SettingsRestore").Visibility==Visibility.Visible && list.VerticalOffset==0,"every page starts at its top and offers its own defaults");
                    pages.SelectedIndex=0;frame.UpdateLayout();
                    Check(menu.Get<Grid>("AppearancePage").Visibility==Visibility.Visible && menu.Get<Button>("SettingsRestore").Visibility==Visibility.Collapsed,"the Appearance segment returns to the colours");
                    GlyphTypeface face;
                    Check(new Typeface((FontFamily)panel.GetValue(System.Windows.Documents.TextElement.FontFamilyProperty),FontStyles.Normal,FontWeights.Normal,FontStretches.Normal).TryGetGlyphTypeface(out face) && face.FamilyNames.Values.Contains("Inter"),"the settings use the Inter font inside the program");
                    if(args.Length>0)Render(layer,args[0]);
                    text.Text="#00FF00";
                    Check(((SolidColorBrush)shade.Fill).Color==Colors.Lime && Math.Abs(hue.Value-120)<.01,"hex updates the live background and hue");
                    hue.Value=240;
                    Check(text.Text=="#0000FF" && ((SolidColorBrush)shade.Fill).Color==Colors.Blue,"hue drag updates RGB and preview");
                    typeof(Menu).GetMethod("PickColor",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(menu,new object[]{new Point(picker.ActualWidth*.5,picker.ActualHeight*.5)});
                    Check(text.Text=="#404080","color field controls saturation and brightness");
                    text.Text="#INVALID";
                    Check(menu.Prefs.BackgroundColor=="#404080","invalid input never overwrites the saved color");
                    Click((Button)menu.Get<Panel>("ColorPresets").Children[3]);
                    Check(text.Text=="#0D5859" && Math.Abs(shade.Opacity-.85)<.001,"preset changes only the tint");
                    menu.Get<Slider>("Transparency").Value=40;
                    menu.Get<Slider>("Blur").Value=37;
                    menu.Get<Slider>("IconSize").Value=125;
                    Click(menu.Get<Button>("CloseSettings"));
                    Check(layer.Visibility==Visibility.Collapsed && Math.Abs(shade.Opacity-.6)<.001,"close leaves the preview applied");
                    Click(button);
                    frame.Measure(new Size(850,535));frame.Arrange(new Rect(0,0,850,535));frame.UpdateLayout();
                    var scroll=menu.Get<ScrollViewer>("SettingsScroll");
                    Check(panel.ActualHeight+panel.Margin.Bottom<=layer.ActualHeight+1 && scroll.ScrollableHeight>0,"short screens scroll settings within the popup");
                    if(args.Length>1)Render(layer,args[1]);
                }
                using(var menu=new Menu(path)){
                    var prefs=menu.Prefs;
                    Check(prefs.BackgroundColor=="#0D5859" && menu.Get<TextBox>("ColorHex").Text==prefs.BackgroundColor,"color survives restart");
                    Check(prefs.Blur==37 && prefs.Transparency==40 && prefs.IconSize==125,"all sliders persist");
                    Click(menu.Get<Button>("ResetColor"));
                    Check(prefs.BackgroundColor=="#0E1722" && prefs.Blur==37 && prefs.Transparency==40 && prefs.IconSize==125,"reset restores just the color");
                }
                var invalid=Preferences.Read(path);invalid.BackgroundColor="not-a-color";invalid.Save(path);
                using(var menu=new Menu(path))Check(menu.Prefs.BackgroundColor==Preferences.DefaultColor && menu.Prefs.Blur==37,"corrupt color falls back without losing other preferences");
                Console.WriteLine(count+" settings checks passed");
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
        }
    }
}
