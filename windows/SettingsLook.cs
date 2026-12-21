using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace NourLauncher {
    // Nour's design language for the settings: Inter for the interface, small spaced capitals as
    // labels, and values written the way people say them. Colours and shapes are in Launcher.xaml.
    internal static partial class NourLook {
        private static FontFamily sans;
        internal static FontFamily Sans {get{
            if(sans==null){
                const string installed="Segoe UI Variable Text, Segoe UI";
                try{sans=new FontFamily(new Uri(System.IO.Packaging.PackUriHelper.UriSchemePack+"://application:,,,/"),"./fonts/#Inter, "+installed);}
                catch(UriFormatException){sans=new FontFamily(installed);}
            }
            return sans;
        }}
        internal static void Caps(TextBlock block,string text){
            block.Text=ClockText.Spaced(text.ToUpper(CultureInfo.CurrentCulture));
            System.Windows.Automation.AutomationProperties.SetName(block,text);
        }
        // The stored choices are plain words. Only what is shown differs.
        private sealed class Words:IValueConverter {
            private static readonly Dictionary<string,string> Shown=new Dictionary<string,string>{
                {Menu.RecentApps,"Recent apps"},{Menu.FavoriteApps,"Favourites"},{"Clean Grid","Clean grid"},
                {"Primary","Main display"},{"Pointer","The display with the pointer"},{"All","Every display"}};
            public object Convert(object value,Type type,object parameter,CultureInfo culture){
                string text=value as string,shown;if(text==null)return value;
                return Shown.TryGetValue(text,out shown)?shown:text.StartsWith(@"\\.\DISPLAY",StringComparison.Ordinal)?"Display "+text.Substring(11):text;
            }
            public object ConvertBack(object value,Type type,object parameter,CultureInfo culture){throw new NotSupportedException();}
        }
        private static DataTemplate words;
        internal static DataTemplate Item {get{
            if(words==null){
                var text=new FrameworkElementFactory(typeof(TextBlock));text.SetBinding(TextBlock.TextProperty,new Binding{Converter=new Words()});
                words=new DataTemplate{VisualTree=text};
            }
            return words;
        }}
        internal static string Say(string value){return (string)new Words().Convert(value,typeof(string),null,CultureInfo.CurrentCulture);}
    }
    internal sealed partial class Menu {
        private int page;
        private static readonly string[][] Pages={
            new[]{"AppearancePage","Appearance","Choose the colour behind your apps, and how much of the desktop shows through."},
            new[]{"LayoutPage","Layout","Choose what the launcher shows, and how far apart the icons are."},
            new[]{"DockPage","Desktop Dock","Your pinned and open apps, always at hand on the desktop."},
            new[]{"WindowsPage","Windows","What happens with the taskbar, and when you sign in."}};
        private void BindSettingsLook(){
            settingsPanel.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty,NourLook.Sans);
            NourLook.Caps(Get<TextBlock>("SettingsEyebrow"),"Nour Launcher · Settings");
            NourLook.Caps(Get<TextBlock>("ColorCaption"),"Background colour");
            NourLook.Caps(Get<TextBlock>("GlassCaption"),"Glass");
            NourLook.Caps(Get<TextBlock>("IconCaption"),"Icons");
            Get<Button>("SettingsDone").Click+=delegate{DismissSettings(true);};
            Get<Button>("SettingsRestore").Click+=delegate{if(page==1)RestoreClassic();else if(page==2)ResetDock();};
            var pages=Get<ListBox>("SettingsPages");KeepOne(pages);
            pages.SelectionChanged+=delegate{if(pages.SelectedIndex>=0)ShowPage(pages.SelectedIndex);};
            ShowPage(0);
        }
        private void ShowPage(int next){
            page=next;
            for(int n=0;n<Pages.Length;n++)ShowIf(Get<Grid>(Pages[n][0]),n==page);
            Get<TextBlock>("SettingsTitle").Text=Pages[page][1];Get<TextBlock>("SettingsSentence").Text=Pages[page][2];
            var restore=Get<Button>("SettingsRestore");
            restore.Content=page==1?"Restore classic layout":"Restore dock defaults";
            ShowIf(restore,page==1 || page==2);ShowIf(Get<TextBlock>("SettingsHint"),page==0 || page==3);
            Get<ScrollViewer>("SettingsScroll").ScrollToTop();
        }
        // One segment is always chosen, also after Ctrl+click on it.
        private static void KeepOne(Selector list){
            list.SelectionChanged+=delegate(object sender,SelectionChangedEventArgs e){
                if(e.OriginalSource==list && list.SelectedItem==null && e.RemovedItems.Count>0)list.SelectedItem=e.RemovedItems[0];
            };
        }
        // Two columns of settings.
        private static Panel[] Columns(Grid page){
            page.ColumnDefinitions.Add(new ColumnDefinition());page.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(36)});page.ColumnDefinitions.Add(new ColumnDefinition());
            var left=new StackPanel();var right=new StackPanel();Grid.SetColumn(right,2);page.Children.Add(left);page.Children.Add(right);
            return new Panel[]{left,right};
        }
        private Brush Look(string name){return (Brush)settingsPanel.FindResource("Nour"+name);}
        private void Section(Panel panel,string title){
            var caps=new TextBlock{FontSize=11,Foreground=Look("Muted"),Margin=new Thickness(0,panel.Children.Count==0?0:22,0,11)};
            NourLook.Caps(caps,title);panel.Children.Add(caps);
        }
        private void Hint(Panel panel,string text){
            panel.Children.Add(new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,Foreground=Look("Muted"),FontSize=12,LineHeight=17,Margin=new Thickness(0,3,0,8)});
        }
        private CheckBox ToggleSetting(Panel panel,string title,bool value,Action<bool> change){
            var box=new CheckBox{Content=new TextBlock{Text=title,TextWrapping=TextWrapping.Wrap},IsChecked=value,Margin=new Thickness(0,4,0,6)};Label(box,title);
            box.Checked+=delegate{if(!syncingLayout)change(true);};
            box.Unchecked+=delegate{if(!syncingLayout)change(false);};panel.Children.Add(box);return box;
        }
        // A few fixed choices are segments. A list of unknown length opens as a menu.
        private Selector Choice(Panel panel,string title,string[] options,string value,Action<string> change,bool menu=false){
            Selector list=menu?(Selector)new ComboBox{Margin=new Thickness(0,8,0,8)}:new ListBox{Style=(Style)settingsPanel.FindResource("NourSegmented"),Margin=new Thickness(0,2,0,8)};
            list.ItemTemplate=NourLook.Item;list.ItemsSource=options;list.SelectedItem=value;Label(list,title);
            if(list.SelectedIndex<0)list.SelectedIndex=0;
            KeepOne(list);
            list.SelectionChanged+=delegate{if(!syncingLayout && list.SelectedItem!=null)change((string)list.SelectedItem);};
            panel.Children.Add(list);choices[title]=list;return list;
        }
        private Slider Range(Panel panel,string key,string title,string unit,double min,double max,double value,Action<double> change){
            var row=new DockPanel{Margin=new Thickness(0,4,0,0)};
            var label=new TextBlock{Foreground=Look("Muted")};
            DockPanel.SetDock(label,Dock.Right);row.Children.Add(label);row.Children.Add(new TextBlock{Text=title});panel.Children.Add(row);
            var slider=new Slider{Minimum=min,Maximum=max,Value=Double.IsNaN(value)?min:value,TickFrequency=1,IsSnapToTickEnabled=true};
            label.Text=Math.Round(slider.Value)+unit;
            slider.ValueChanged+=delegate{label.Text=Math.Round(slider.Value)+unit;if(!syncingLayout)change(slider.Value);};
            slider.IsEnabledChanged+=delegate{row.Opacity=slider.IsEnabled?1:.45;};
            Label(slider,title);panel.Children.Add(slider);ranges[key]=slider;return slider;
        }
        private void ActionButton(Panel panel,string title,Action click){
            var button=new Button{Content=title,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,6,0,4)};
            button.Click+=delegate{click();};panel.Children.Add(button);
        }
    }
}
