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
        private Selector layoutPreset;
        private CheckBox iconTiles,showCategories,showOverview,showFavorites,showNames,showSearch,groupFolders;
        private CheckBox dockEnabled,dockTopmost,dockAutoHide,dockMagnify,dockRunning,dockFullscreen,dockLauncher,dockStack,dockStatus,roundEnds,magicMotion,hideTaskbar,startup;
        private Slider spacingX,spacingY;
        private readonly Dictionary<string,Selector> choices=new Dictionary<string,Selector>();
        private readonly Dictionary<string,Slider> ranges=new Dictionary<string,Slider>();
        private bool CleanGrid {get{return !Prefs.ShowOverview;}}
        internal Entry FindEntry(string id){return all.FirstOrDefault(x=>String.Equals(x.Id,id,StringComparison.OrdinalIgnoreCase));}
        internal void LaunchDockEntry(Entry entry){catalog.Launch(entry,delegate(string error){if(error!=null)MessageBox.Show(error,"Nour Launcher");else NoteOpened(entry);});}
        private void RestoreClassic(){
            Prefs.ShowCategories=Prefs.ShowOverview=Prefs.ShowFavorites=Prefs.ShowNames=Prefs.ShowSearch=true;
            Prefs.GroupFolders=Prefs.ListMode=false;Prefs.GridSpacingX=Prefs.GridSpacingY=0;LayoutChanged();
        }
        private void BindLayoutSettings(){
            BindSettingsLook();
            var layout=Columns(Get<Grid>("LayoutPage"));var panel=layout[0];
            Section(panel,"Layout");
            layoutPreset=Choice(panel,"Layout preset",new[]{"Classic","Clean Grid","Custom"},CurrentPreset(),delegate(string value){
                if(value=="Custom")return;
                Prefs.ShowCategories=Prefs.ShowOverview=Prefs.ShowFavorites=value=="Classic";
                Prefs.ShowSearch=Prefs.ShowNames=true;Prefs.GroupFolders=false;Prefs.ListMode=false;
                Prefs.GridSpacingX=value=="Classic"?0:12;Prefs.GridSpacingY=value=="Classic"?0:16;
                SyncLayoutControls();LayoutChanged();
            });
            Hint(panel,"Classic has three columns. Clean grid leaves only your apps and the search.");
            Section(panel,"Show");
            showCategories=ToggleSetting(panel,"Categories",Prefs.ShowCategories,v=>{Prefs.ShowCategories=v;LayoutChanged();});
            showOverview=ToggleSetting(panel,"Date, view buttons and recent apps",Prefs.ShowOverview,v=>{Prefs.ShowOverview=v;LayoutChanged();});
            showFavorites=ToggleSetting(panel,"Favourites and system actions",Prefs.ShowFavorites,v=>{Prefs.ShowFavorites=v;LayoutChanged();});
            showNames=ToggleSetting(panel,"Names under the icons",Prefs.ShowNames,v=>{Prefs.ShowNames=v;LayoutChanged();});
            showSearch=ToggleSetting(panel,"Search",Prefs.ShowSearch,v=>{Prefs.ShowSearch=v;LayoutChanged();});
            panel=layout[1];
            Section(panel,"App grid");
            groupFolders=ToggleSetting(panel,"Group apps into a folder for each category",Prefs.GroupFolders,v=>{Prefs.GroupFolders=v;LayoutChanged();});
            Section(panel,"Space between icons");
            spacingX=Range(panel,"Horizontal grid spacing","Side to side"," px",0,40,Prefs.GridSpacingX,v=>{Prefs.GridSpacingX=v;LayoutChanged();});
            spacingY=Range(panel,"Vertical grid spacing","Up and down"," px",0,40,Prefs.GridSpacingY,v=>{Prefs.GridSpacingY=v;LayoutChanged();});

            Section(panel,"Hidden apps");
            hiddenList=new StackPanel();panel.Children.Add(hiddenList);RenderHidden();
            iconTiles=ToggleSetting(Get<StackPanel>("IconOptions"),"Same rounded tile behind every icon",Prefs.IconTiles,v=>{Prefs.IconTiles=v;TilesChanged();});

            var dock=Columns(Get<Grid>("DockPage"));panel=dock[0];
            Section(panel,"Dock");
            dockEnabled=ToggleSetting(panel,"Show the dock on the desktop",Prefs.DockEnabled,v=>{Prefs.DockEnabled=v;DesktopChanged();});
            dockTopmost=ToggleSetting(panel,"Keep it above other windows",Prefs.DockTopmost,v=>{Prefs.DockTopmost=v;DesktopChanged();});
            dockAutoHide=ToggleSetting(panel,"Hide it until the pointer reaches the edge",Prefs.DockAutoHide,v=>{Prefs.DockAutoHide=v;DesktopChanged();});
            dockFullscreen=ToggleSetting(panel,"Hide it while an app is full screen",Prefs.DockHideFullscreen,v=>{Prefs.DockHideFullscreen=v;DesktopChanged();});
            dockLauncher=ToggleSetting(panel,"Start with the Nour Launcher icon",Prefs.DockShowLauncher,v=>{Prefs.DockShowLauncher=v;DesktopChanged();});
            dockRunning=ToggleSetting(panel,"Mark the apps that are open",Prefs.DockRunning,v=>{Prefs.DockRunning=v;DesktopChanged();});
            dockMagnify=ToggleSetting(panel,"Enlarge the icon under the pointer",Prefs.DockMagnify,v=>{Prefs.DockMagnify=v;DesktopChanged();});
            Hint(panel,"Open windows appear by themselves. Right-click one to keep its app in the dock.");
            Section(panel,"App stack");
            dockStack=ToggleSetting(panel,"Stack of apps at the end of the dock",Prefs.DockStack,v=>{
                Prefs.DockStack=v;choices["App stack shows"].IsEnabled=ranges["Apps in the stack"].IsEnabled=v;DesktopChanged();
            });
            Choice(panel,"App stack shows",new[]{RecentApps,FavoriteApps},Prefs.DockStackSource,v=>{Prefs.DockStackSource=v;DesktopChanged();});
            Range(panel,"Apps in the stack","Number of apps","",3,10,Prefs.DockStackCount,v=>{Prefs.DockStackCount=(int)v;DesktopChanged();});
            Hint(panel,"Click the stack to fan the apps out. Apps that are already in the dock are left out. Right-click the dock to add a shortcut.");
            Section(panel,"Time and connections");
            dockStatus=ToggleSetting(panel,"Bar with the time, calendar, Wi-Fi and Bluetooth",Prefs.DockStatus,v=>{Prefs.DockStatus=v;DesktopChanged();});
            panel=dock[1];
            Section(panel,"Place");
            Choice(panel,"Position",new[]{"Bottom","Left","Right","Top"},Prefs.DockPosition,v=>{Prefs.DockPosition=v;DesktopChanged();});
            Choice(panel,"Monitor",new[]{"Primary","Pointer","All"}.Concat(System.Windows.Forms.Screen.AllScreens.Select(x=>x.DeviceName)).Distinct().ToArray(),Prefs.DockMonitor,v=>{Prefs.DockMonitor=v;DesktopChanged();},true);
            Section(panel,"Size and shape");
            Range(panel,"Icon size (px)","Icon size"," px",28,80,Prefs.DockIconSize,v=>{Prefs.DockIconSize=v;DesktopChanged();});
            Range(panel,"Icon spacing","Space between icons"," px",2,24,Prefs.DockSpacing,v=>{Prefs.DockSpacing=v;DesktopChanged();});
            Range(panel,"Padding","Space around icons"," px",4,24,Prefs.DockPadding,v=>{Prefs.DockPadding=v;DesktopChanged();});
            roundEnds=ToggleSetting(panel,"Fully round ends",Prefs.DockRoundEnds,v=>{
                Prefs.DockRoundEnds=v;ranges["Corner radius"].IsEnabled=!v;DesktopChanged();
            });
            Range(panel,"Corner radius","Corner radius"," px",6,64,Prefs.DockRadius,v=>{Prefs.DockRadius=v;DesktopChanged();}).IsEnabled=!Prefs.DockRoundEnds;
            Section(panel,"Glass");
            Range(panel,"Dock transparency (%)","Transparency","%",0,100,100-Prefs.DockOpacity,v=>{Prefs.DockOpacity=100-v;DesktopChanged();});
            Hint(panel,"At 100% only the icons and their marks remain.");
            Section(panel,"Motion");
            magicMotion=ToggleSetting(panel,"Pour windows into their dock icon",Prefs.MagicMotion,v=>{
                Prefs.MagicMotion=v;ranges["Window animation (ms)"].IsEnabled=v;DesktopChanged();
            });
            Range(panel,"Window animation (ms)","Window motion"," ms",200,800,Prefs.MotionDuration,v=>{Prefs.MotionDuration=v;DesktopChanged();}).IsEnabled=Prefs.MagicMotion;
            Range(panel,"Hover animation (ms)","Icon motion"," ms",0,350,Prefs.DockAnimation,v=>{Prefs.DockAnimation=v;DesktopChanged();});
            SyncDockExtras();

            var windows=Columns(Get<Grid>("WindowsPage"));panel=windows[0];
            Section(panel,"Taskbar");
            hideTaskbar=ToggleSetting(panel,"Hide the Windows taskbar",Prefs.HideTaskbar,v=>{Prefs.HideTaskbar=v;DesktopChanged();});
            Hint(panel,"Press the Windows key twice to bring the taskbar back for a moment, and twice again to hide it.");
            Range(panel,"Double Win interval (ms)","Time between the two presses"," ms",200,650,Prefs.DoubleWinInterval,v=>{Prefs.DoubleWinInterval=(int)v;DesktopChanged();});
            ActionButton(panel,"Show the taskbar again",delegate{Prefs.HideTaskbar=false;hideTaskbar.IsChecked=false;if(RestoreTaskbarRequested!=null)RestoreTaskbarRequested();DesktopChanged();});
            panel=windows[1];
            Section(panel,"Signing in");
            startup=ToggleSetting(panel,"Start Nour Launcher when you sign in",Preferences.StartsAtSignIn,v=>{if(StartupChanged!=null)StartupChanged(v);});
            Section(panel,"All settings");
            Hint(panel,"Puts the look, the layout, the dock and the taskbar back to how they came. Your pinned apps, favourites, recent apps and hidden apps stay.");
            ActionButton(panel,"Restore all defaults",ResetAll);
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
            Prefs.DockStack=d.DockStack;Prefs.DockStackSource=d.DockStackSource;Prefs.DockStackCount=d.DockStackCount;Prefs.DockStatus=d.DockStatus;
            syncingLayout=true;
            dockEnabled.IsChecked=Prefs.DockEnabled;dockTopmost.IsChecked=Prefs.DockTopmost;dockAutoHide.IsChecked=Prefs.DockAutoHide;
            dockMagnify.IsChecked=Prefs.DockMagnify;dockRunning.IsChecked=Prefs.DockRunning;dockFullscreen.IsChecked=Prefs.DockHideFullscreen;dockLauncher.IsChecked=Prefs.DockShowLauncher;
            SyncDockExtras();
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
            Prefs.GridSpacingX=d.GridSpacingX;Prefs.GridSpacingY=d.GridSpacingY;Prefs.ListMode=d.ListMode;Prefs.IconTiles=d.IconTiles;
            Prefs.LeftWidth=d.LeftWidth;Prefs.RightWidth=d.RightWidth;Prefs.RecentHeight=d.RecentHeight;
            Prefs.HideTaskbar=false;Prefs.DoubleWinInterval=d.DoubleWinInterval;Prefs.UseStart=d.UseStart;
            syncingLayout=true;iconTiles.IsChecked=Prefs.IconTiles;hideTaskbar.IsChecked=false;ranges["Double Win interval (ms)"].Value=Prefs.DoubleWinInterval;syncingLayout=false;
            SelectColor(d.BackgroundColor,true);Get<Slider>("Transparency").Value=d.Transparency;
            Get<Slider>("Blur").Value=d.Blur;Get<Slider>("IconSize").Value=d.IconSize;
            LayoutChanged();ResetDock();if(RestoreTaskbarRequested!=null)RestoreTaskbarRequested();DesktopChanged();
        }
        private void SyncDockExtras(){
            dockStack.IsChecked=Prefs.DockStack;dockStatus.IsChecked=Prefs.DockStatus;
            choices["App stack shows"].SelectedItem=Prefs.DockStackSource;ranges["Apps in the stack"].Value=Prefs.DockStackCount;
            choices["App stack shows"].IsEnabled=ranges["Apps in the stack"].IsEnabled=Prefs.DockStack;
        }
        internal void SyncDockSetting(){syncingLayout=true;dockEnabled.IsChecked=Prefs.DockEnabled;SyncDockExtras();syncingLayout=false;}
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
        private void TilesChanged(){RenderShelves();Filter();RenderHidden();DesktopChanged();}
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
            recent.Height=new GridLength(overview?Math.Min(recent.MaxHeight,Prefs.RecentHeight):0);
            Get<RowDefinition>("RecentGap").Height=new GridLength(overview?12:0);LevelCards();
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
