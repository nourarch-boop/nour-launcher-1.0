using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace NourLauncher {
    internal sealed partial class Menu {
        internal event Action DesktopSettingsChanged;
        internal event Action<Entry> DockPinRequested;
        internal event Action RestoreTaskbarRequested;
        internal event Action<bool> StartupChanged;
        internal event Action CatalogChanged;
        private bool syncingLayout;
        private string folderCategory;
        private ComboBox layoutPreset;
        private CheckBox showCategories,showOverview,showFavorites,showNames,showSearch,groupFolders;
        private CheckBox dockEnabled,dockTopmost,dockAutoHide,dockMagnify,dockRunning,dockFullscreen,dockLauncher,roundEnds,magicMotion,hideTaskbar,startup;
        private Slider spacingX,spacingY;
        private readonly Dictionary<string,ComboBox> choices=new Dictionary<string,ComboBox>();
        private readonly Dictionary<string,Slider> ranges=new Dictionary<string,Slider>();
        private bool CleanGrid {get{return !Prefs.ShowOverview;}}
        internal Entry FindEntry(string id){return all.FirstOrDefault(x=>String.Equals(x.Id,id,StringComparison.OrdinalIgnoreCase));}
        internal void LaunchDockEntry(Entry entry){catalog.Launch(entry,delegate(string error){if(error!=null)MessageBox.Show(error,"Nour Launcher");});}
        private void Section(Panel panel,string title){
            panel.Children.Add(new Border{Height=1,Background=BrushFor("#334B6172"),Margin=new Thickness(0,17,0,12)});
            var header=new TextBlock{Text=title,FontWeight=FontWeights.SemiBold,FontSize=16,Margin=new Thickness(0,0,0,8)};
            panel.Children.Add(header);
            var jump=Get<Button>(title=="Desktop dock"?"JumpDock":title=="Windows integration"?"JumpWindows":"JumpLayout");
            jump.Click+=delegate{
                var scroll=Get<ScrollViewer>("SettingsScroll");
                scroll.ScrollToVerticalOffset(Math.Max(0,header.TranslatePoint(new Point(0,0),panel).Y-4));
            };
        }
        private CheckBox ToggleSetting(Panel panel,string title,bool value,Action<bool> change){
            var box=new CheckBox{Content=title,IsChecked=value,Foreground=Brushes.White,Margin=new Thickness(0,4,0,6)};
            box.Checked+=delegate{if(!syncingLayout)change(true);};
            box.Unchecked+=delegate{if(!syncingLayout)change(false);};panel.Children.Add(box);return box;
        }
        private ComboBox Choice(Panel panel,string title,string[] choices,string value,Action<string> change){
            panel.Children.Add(new TextBlock{Text=title,Margin=new Thickness(0,8,0,3)});
            var combo=new ComboBox{ItemsSource=choices,SelectedItem=value,Margin=new Thickness(0,0,0,4)};
            if(combo.SelectedIndex<0)combo.SelectedIndex=0;
            combo.SelectionChanged+=delegate{if(!syncingLayout && combo.SelectedItem!=null)change((string)combo.SelectedItem);};
            panel.Children.Add(combo);this.choices[title]=combo;return combo;
        }
        private Slider Range(Panel panel,string title,double min,double max,double value,Action<double> change){
            var row=new DockPanel{Margin=new Thickness(0,6,0,0)};
            var label=new TextBlock{Text=Math.Round(value).ToString(),Foreground=Accent,HorizontalAlignment=HorizontalAlignment.Right};
            DockPanel.SetDock(label,Dock.Right);row.Children.Add(label);row.Children.Add(new TextBlock{Text=title});panel.Children.Add(row);
            var slider=new Slider{Minimum=min,Maximum=max,Value=Double.IsNaN(value)?min:value,TickFrequency=1,IsSnapToTickEnabled=true,Style=(Style)Window.FindResource("SettingsSlider")};
            label.Text=Math.Round(slider.Value).ToString();
            slider.ValueChanged+=delegate{label.Text=Math.Round(slider.Value).ToString();if(!syncingLayout)change(slider.Value);};
            Label(slider,title);panel.Children.Add(slider);ranges[title]=slider;return slider;
        }
        private void ActionButton(Panel panel,string title,Action click){
            var button=new Button{Content=title,Background=BrushFor("#263E50"),HorizontalContentAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,5,0,2)};
            button.Click+=delegate{click();};panel.Children.Add(button);
        }
        private void BindLayoutSettings(){
            var panel=Get<StackPanel>("SettingsItems");
            Get<Button>("JumpColor").Click+=delegate{Get<ScrollViewer>("SettingsScroll").ScrollToTop();};
            Section(panel,"Layout & appearance");
            layoutPreset=Choice(panel,"Layout preset",new[]{"Classic","Clean Grid","Custom"},CurrentPreset(),delegate(string value){
                if(value=="Custom")return;
                Prefs.ShowCategories=Prefs.ShowOverview=Prefs.ShowFavorites=value=="Classic";
                Prefs.ShowSearch=Prefs.ShowNames=true;Prefs.GroupFolders=false;Prefs.ListMode=false;
                Prefs.GridSpacingX=value=="Classic"?0:12;Prefs.GridSpacingY=value=="Classic"?0:16;
                SyncLayoutControls();LayoutChanged();
            });
            showCategories=ToggleSetting(panel,"Show categories",Prefs.ShowCategories,v=>{Prefs.ShowCategories=v;LayoutChanged();});
            showOverview=ToggleSetting(panel,"Show middle overview and recent apps",Prefs.ShowOverview,v=>{Prefs.ShowOverview=v;LayoutChanged();});
            showFavorites=ToggleSetting(panel,"Show favorites and system actions",Prefs.ShowFavorites,v=>{Prefs.ShowFavorites=v;LayoutChanged();});
            showNames=ToggleSetting(panel,"Show application names",Prefs.ShowNames,v=>{Prefs.ShowNames=v;LayoutChanged();});
            showSearch=ToggleSetting(panel,"Show search bar",Prefs.ShowSearch,v=>{Prefs.ShowSearch=v;LayoutChanged();});
            groupFolders=ToggleSetting(panel,"Group apps into category folders",Prefs.GroupFolders,v=>{Prefs.GroupFolders=v;LayoutChanged();});
            spacingX=Range(panel,"Horizontal grid spacing",0,40,Prefs.GridSpacingX,v=>{Prefs.GridSpacingX=v;LayoutChanged();});
            spacingY=Range(panel,"Vertical grid spacing",0,40,Prefs.GridSpacingY,v=>{Prefs.GridSpacingY=v;LayoutChanged();});
            ActionButton(panel,"Restore classic layout",delegate{Prefs.ShowCategories=Prefs.ShowOverview=Prefs.ShowFavorites=Prefs.ShowNames=Prefs.ShowSearch=true;Prefs.GroupFolders=Prefs.ListMode=false;Prefs.GridSpacingX=Prefs.GridSpacingY=0;LayoutChanged();});
            Section(panel,"Desktop dock");
            dockEnabled=ToggleSetting(panel,"Enable glass desktop dock",Prefs.DockEnabled,v=>{Prefs.DockEnabled=v;DesktopChanged();});
            panel.Children.Add(new TextBlock{Text="Open windows appear automatically. Right-click a window to pin its app. Pinned apps stay when their windows close.",TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12,Margin=new Thickness(0,2,0,8)});
            magicMotion=ToggleSetting(panel,"Magic window effect",Prefs.MagicMotion,v=>{
                Prefs.MagicMotion=v;ranges["Window animation (ms)"].IsEnabled=v;DesktopChanged();
            });
            Range(panel,"Window animation (ms)",200,800,Prefs.MotionDuration,v=>{Prefs.MotionDuration=v;DesktopChanged();}).IsEnabled=Prefs.MagicMotion;
            panel.Children.Add(new TextBlock{Text="Click the active window’s icon to minimize it. Click again to restore. Right-click for more window controls.",TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12,Margin=new Thickness(0,1,0,9)});
            dockTopmost=ToggleSetting(panel,"Always on top",Prefs.DockTopmost,v=>{Prefs.DockTopmost=v;DesktopChanged();});
            dockAutoHide=ToggleSetting(panel,"Auto-hide at screen edge",Prefs.DockAutoHide,v=>{Prefs.DockAutoHide=v;DesktopChanged();});
            dockMagnify=ToggleSetting(panel,"Magnify icons on hover",Prefs.DockMagnify,v=>{Prefs.DockMagnify=v;DesktopChanged();});
            dockRunning=ToggleSetting(panel,"Show running app indicators",Prefs.DockRunning,v=>{Prefs.DockRunning=v;DesktopChanged();});
            dockFullscreen=ToggleSetting(panel,"Hide during fullscreen apps",Prefs.DockHideFullscreen,v=>{Prefs.DockHideFullscreen=v;DesktopChanged();});
            dockLauncher=ToggleSetting(panel,"Include Nour Launcher shortcut",Prefs.DockShowLauncher,v=>{Prefs.DockShowLauncher=v;DesktopChanged();});
            Choice(panel,"Position",new[]{"Bottom","Left","Right","Top"},Prefs.DockPosition,v=>{Prefs.DockPosition=v;DesktopChanged();});
            Choice(panel,"Monitor",new[]{"Primary","Pointer","All"}.Concat(System.Windows.Forms.Screen.AllScreens.Select(x=>x.DeviceName)).Distinct().ToArray(),Prefs.DockMonitor,v=>{Prefs.DockMonitor=v;DesktopChanged();});
            Range(panel,"Icon size (px)",28,80,Prefs.DockIconSize,v=>{Prefs.DockIconSize=v;DesktopChanged();});
            Range(panel,"Icon spacing",2,24,Prefs.DockSpacing,v=>{Prefs.DockSpacing=v;DesktopChanged();});
            Range(panel,"Padding",4,24,Prefs.DockPadding,v=>{Prefs.DockPadding=v;DesktopChanged();});
            roundEnds=ToggleSetting(panel,"Fully rounded ends",Prefs.DockRoundEnds,v=>{
                Prefs.DockRoundEnds=v;ranges["Corner radius"].IsEnabled=!v;DesktopChanged();
            });
            Range(panel,"Corner radius",6,64,Prefs.DockRadius,v=>{Prefs.DockRadius=v;DesktopChanged();}).IsEnabled=!Prefs.DockRoundEnds;
            Range(panel,"Dock transparency (%)",0,100,100-Prefs.DockOpacity,v=>{Prefs.DockOpacity=100-v;DesktopChanged();});
            panel.Children.Add(new TextBlock{Text="At 100%, only the icons and indicators remain visible.",TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12,Margin=new Thickness(0,1,0,6)});
            Range(panel,"Hover animation (ms)",0,350,Prefs.DockAnimation,v=>{Prefs.DockAnimation=v;DesktopChanged();});
            ActionButton(panel,"Restore default dock settings",ResetDock);
            Section(panel,"Windows integration");
            hideTaskbar=ToggleSetting(panel,"Hide Windows taskbar",Prefs.HideTaskbar,v=>{Prefs.HideTaskbar=v;DesktopChanged();});
            panel.Children.Add(new TextBlock{Text="Double-tap Win to temporarily recall or hide the taskbar. Restore restores Windows taskbar visibility and disables hiding.",TextWrapping=TextWrapping.Wrap,Foreground=Muted,FontSize=12,Margin=new Thickness(0,2,0,8)});
            Range(panel,"Double Win interval (ms)",200,650,Prefs.DoubleWinInterval,v=>{Prefs.DoubleWinInterval=(int)v;DesktopChanged();});
            ActionButton(panel,"Restore Windows taskbar",delegate{Prefs.HideTaskbar=false;hideTaskbar.IsChecked=false;if(RestoreTaskbarRequested!=null)RestoreTaskbarRequested();DesktopChanged();});
            startup=ToggleSetting(panel,"Start Nour Launcher with Windows",Preferences.StartsAtSignIn,v=>{if(StartupChanged!=null)StartupChanged(v);});
            ActionButton(panel,"Restore default appearance and integration",ResetAll);
            Get<Button>("FolderBack").Click+=delegate{folderCategory=null;Filter();};
            ApplyLayout();
        }
        private void ResetDock(){
            var d=new Preferences();
            Prefs.DockEnabled=d.DockEnabled;Prefs.DockTopmost=d.DockTopmost;Prefs.DockAutoHide=d.DockAutoHide;
            Prefs.DockMagnify=d.DockMagnify;Prefs.DockRunning=d.DockRunning;Prefs.DockHideFullscreen=d.DockHideFullscreen;Prefs.DockShowLauncher=d.DockShowLauncher;
            Prefs.DockPosition=d.DockPosition;Prefs.DockMonitor=d.DockMonitor;Prefs.DockIconSize=d.DockIconSize;
            Prefs.DockSpacing=d.DockSpacing;Prefs.DockPadding=d.DockPadding;Prefs.DockRadius=d.DockRadius;Prefs.DockRoundEnds=d.DockRoundEnds;
            Prefs.DockOpacity=d.DockOpacity;Prefs.DockBlur=d.DockBlur;Prefs.DockAnimation=d.DockAnimation;Prefs.MagicMotion=d.MagicMotion;Prefs.MotionDuration=d.MotionDuration;
            syncingLayout=true;
            dockEnabled.IsChecked=Prefs.DockEnabled;dockTopmost.IsChecked=Prefs.DockTopmost;dockAutoHide.IsChecked=Prefs.DockAutoHide;
            dockMagnify.IsChecked=Prefs.DockMagnify;dockRunning.IsChecked=Prefs.DockRunning;dockFullscreen.IsChecked=Prefs.DockHideFullscreen;dockLauncher.IsChecked=Prefs.DockShowLauncher;
            choices["Position"].SelectedItem=Prefs.DockPosition;choices["Monitor"].SelectedItem=Prefs.DockMonitor;
            ranges["Icon size (px)"].Value=Prefs.DockIconSize;ranges["Icon spacing"].Value=Prefs.DockSpacing;
            ranges["Padding"].Value=Prefs.DockPadding;ranges["Corner radius"].Value=Prefs.DockRadius;
            roundEnds.IsChecked=Prefs.DockRoundEnds;ranges["Corner radius"].IsEnabled=!Prefs.DockRoundEnds;
            ranges["Dock transparency (%)"].Value=100-Prefs.DockOpacity;
            magicMotion.IsChecked=Prefs.MagicMotion;ranges["Window animation (ms)"].Value=Prefs.MotionDuration;
            ranges["Window animation (ms)"].IsEnabled=Prefs.MagicMotion;
            ranges["Hover animation (ms)"].Value=Prefs.DockAnimation;syncingLayout=false;
            DesktopChanged();
        }
        private void ResetAll(){
            var d=new Preferences();
            Prefs.ShowCategories=d.ShowCategories;Prefs.ShowOverview=d.ShowOverview;Prefs.ShowFavorites=d.ShowFavorites;
            Prefs.ShowSearch=d.ShowSearch;Prefs.ShowNames=d.ShowNames;Prefs.GroupFolders=d.GroupFolders;
            Prefs.GridSpacingX=d.GridSpacingX;Prefs.GridSpacingY=d.GridSpacingY;Prefs.ListMode=d.ListMode;
            Prefs.LeftWidth=d.LeftWidth;Prefs.RightWidth=d.RightWidth;Prefs.RecentHeight=d.RecentHeight;
            Prefs.HideTaskbar=false;Prefs.DoubleWinInterval=d.DoubleWinInterval;Prefs.UseStart=d.UseStart;
            syncingLayout=true;hideTaskbar.IsChecked=false;ranges["Double Win interval (ms)"].Value=Prefs.DoubleWinInterval;syncingLayout=false;
            SelectColor(d.BackgroundColor,true);Get<Slider>("Transparency").Value=d.Transparency;
            Get<Slider>("Blur").Value=d.Blur;Get<Slider>("IconSize").Value=d.IconSize;
            LayoutChanged();ResetDock();if(RestoreTaskbarRequested!=null)RestoreTaskbarRequested();DesktopChanged();
        }
        internal void SyncDockSetting(){syncingLayout=true;dockEnabled.IsChecked=Prefs.DockEnabled;syncingLayout=false;}
        internal void SyncTaskbarSetting(){
            syncingLayout=true;hideTaskbar.IsChecked=Prefs.HideTaskbar;syncingLayout=false;
        }
        internal void SyncStartupSetting(){
            syncingLayout=true;startup.IsChecked=Preferences.StartsAtSignIn;syncingLayout=false;
        }
        private string CurrentPreset(){
            if(Prefs.ShowCategories && Prefs.ShowOverview && Prefs.ShowFavorites && Prefs.ShowNames && Prefs.ShowSearch && !Prefs.GroupFolders && Prefs.GridSpacingX==0 && Prefs.GridSpacingY==0)return "Classic";
            if(!Prefs.ShowCategories && !Prefs.ShowOverview && !Prefs.ShowFavorites && Prefs.ShowNames && Prefs.ShowSearch && !Prefs.GroupFolders && Prefs.GridSpacingX==12 && Prefs.GridSpacingY==16)return "Clean Grid";
            return "Custom";
        }
        private void SyncLayoutControls(){
            syncingLayout=true;
            showCategories.IsChecked=Prefs.ShowCategories;showOverview.IsChecked=Prefs.ShowOverview;showFavorites.IsChecked=Prefs.ShowFavorites;
            showNames.IsChecked=Prefs.ShowNames;showSearch.IsChecked=Prefs.ShowSearch;groupFolders.IsChecked=Prefs.GroupFolders;
            spacingX.Value=Prefs.GridSpacingX;spacingY.Value=Prefs.GridSpacingY;layoutPreset.SelectedItem=CurrentPreset();
            syncingLayout=false;
        }
        private void LayoutChanged(){
            folderCategory=null;SyncLayoutControls();ApplyLayout();RenderCategories();RenderShelves();Filter();Changed();
        }
        private void DesktopChanged(){Changed();if(DesktopSettingsChanged!=null)DesktopSettingsChanged();}
        private void MoveCard(string card,string side,string header,bool useHeader,bool visible){
            var old=Get<ContentControl>(useHeader?side:header);var next=Get<ContentControl>(useHeader?header:side);
            var element=Get<Border>(card);
            if(old.Content==element)old.Content=null;
            if(next.Content!=element)next.Content=element;
            ShowIf(old,false);ShowIf(next,visible);
        }
        private void ApplyLayout(){
            bool categoriesShown=Prefs.ShowCategories, favoritesShown=Prefs.ShowFavorites, overview=Prefs.ShowOverview;
            var left=Get<ColumnDefinition>("LeftCol");var right=Get<ColumnDefinition>("RightCol");
            left.MinWidth=favoritesShown?130:0;right.MinWidth=categoriesShown?150:0;
            left.Width=new GridLength(favoritesShown?Math.Max(130,Math.Min(left.MaxWidth,Prefs.LeftWidth)):0);
            right.Width=new GridLength(categoriesShown?Math.Max(150,Math.Min(right.MaxWidth,Prefs.RightWidth)):0);
            Get<ColumnDefinition>("LeftGap").Width=new GridLength(favoritesShown?14:0);
            Get<ColumnDefinition>("RightGap").Width=new GridLength(categoriesShown?14:0);
            ShowIf(Get<Grid>("LeftPanel"),favoritesShown);ShowIf(Get<GridSplitter>("LeftGrip"),favoritesShown);
            ShowIf(Get<Grid>("RightPanel"),categoriesShown);ShowIf(Get<GridSplitter>("RightGrip"),categoriesShown);
            MoveCard("SearchCard","SideSearch","HeaderSearch",!categoriesShown || !overview,Prefs.ShowSearch);
            MoveCard("SettingsCard","SideSettings","HeaderSettings",!categoriesShown,true);
            ShowIf(Get<StackPanel>("BrandGroup"),overview || categoriesShown);
            ShowIf(Get<StackPanel>("OverviewHeader"),overview);ShowIf(Get<Border>("RecentCard"),overview);ShowIf(Get<GridSplitter>("RecentGrip"),overview);
            var recent=Get<RowDefinition>("RecentRow");
            recent.MinHeight=overview?Math.Min(recent.MaxHeight,78):0;recent.Height=new GridLength(overview?Math.Max(recent.MinHeight,Math.Min(recent.MaxHeight,Prefs.RecentHeight)):0);
            Get<RowDefinition>("RecentGap").Height=new GridLength(overview?12:0);
            var card=Get<Border>("AppsCard");
            if(overview){card.ClearValue(Border.BackgroundProperty);card.ClearValue(Border.BorderBrushProperty);card.ClearValue(Border.BorderThicknessProperty);card.ClearValue(Border.PaddingProperty);}
            else{card.Background=Brushes.Transparent;card.BorderThickness=new Thickness(0);card.Padding=new Thickness(6,8,6,0);}
            if(!categoriesShown)category="All applications";
            if(!Prefs.ShowSearch && search.Text.Length!=0)search.Clear();
            if(!overview)Prefs.ListMode=false;
            Get<Button>("GridView").Background=Prefs.ListMode?Brushes.Transparent:Selected;
            Get<Button>("ListView").Background=Prefs.ListMode?Selected:Brushes.Transparent;
        }
        private void FocusSearch(){
            if(Prefs.ShowSearch)search.Focus();
            else if(applications.Children.Count>0)applications.Children[0].Focus();
            else Get<Button>("SettingsButton").Focus();
        }
    }
}
