using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace NourLauncher {
    internal sealed partial class Menu : IDisposable {
        internal readonly Window Window;
        internal readonly Preferences Prefs;
        private readonly string settingsPath;
        private readonly Catalog catalog;
        private readonly DispatcherTimer saver, catalogRefresh;
        private readonly List<FileSystemWatcher> shortcutWatchers=new List<FileSystemWatcher>();
        private bool refreshPending,renderPending;
        private readonly BlurEffect blurEffect=new BlurEffect();
        private readonly TextBox search;
        private readonly WrapPanel applications,favorites,recents;
        private readonly StackPanel categories;
        private readonly ScrollViewer scroll;
        private static readonly Brush Accent=BrushFor("#A9E6DC"), Muted=BrushFor("#C4D1DB"), Selected=BrushFor("#2BFFFFFF");
        private List<Entry> all=new List<Entry>(),filtered=new List<Entry>();
        private string category=Catalog.NourCategory,loadError;
        private bool loading,dragging,opening,quitting,actionPending;
        private DateTime refreshed=DateTime.MinValue;
        internal event Action Hidden;
        internal bool CanRestart {get{return !dragging && !actionPending && transition==null && Window.IsEnabled;}}
        internal Menu(string settingsPath) {
            this.settingsPath=settingsPath; Prefs=Preferences.Read(settingsPath);
            if(Prefs.NewApps==null)Prefs.NewApps=new NewAppTracker();
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Launcher.xaml")) Window=(Window)XamlReader.Load(stream);
            search=Get<TextBox>("Search");applications=Get<WrapPanel>("Applications");favorites=Get<WrapPanel>("Favorites");
            recents=Get<WrapPanel>("RecentApps");categories=Get<StackPanel>("Categories");scroll=Get<ScrollViewer>("AppScroll");
            Window.FontFamily=NourLook.Sans;BindGrid();BindHidden();
            surface=Get<Grid>("Surface");surface.RenderTransform=zoom;
            glassLayer=Get<Grid>("GlassLayer");
            fadeTargets=new UIElement[]{scroll,Get<ScrollViewer>("FavoriteScroll"),Get<ScrollViewer>("RecentScroll"),Get<Border>("SearchCard")};
            catalog=new Catalog(Window.Dispatcher);
            saver=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
            saver.Tick+=delegate{saver.Stop();Save();};
            catalogRefresh=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(900)};
            catalogRefresh.Tick+=delegate{catalogRefresh.Stop();if(quitting)return;if(loading || dragging || actionPending){catalogRefresh.Start();return;}refreshPending=false;Refresh();};
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Launcher.png")){
                var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.StreamSource=stream;bmp.EndInit();bmp.Freeze();Get<Image>("Brand").Source=bmp;
            }
            Get<Image>("Backdrop").Effect=blurEffect;
            Get<Slider>("Transparency").Value=Prefs.Transparency;Get<Slider>("Blur").Value=Prefs.Blur;
            Get<Slider>("Transparency").ValueChanged+=delegate{Glass(true);};
            Get<Slider>("Blur").ValueChanged+=delegate{Glass(true);};Glass(false);
            Get<Slider>("IconSize").Value=Math.Max(60,Math.Min(160,Double.IsNaN(Prefs.IconSize)?100:Prefs.IconSize));
            Get<Slider>("IconSize").ValueChanged+=delegate{ResizeIcons(true);};ResizeIcons(false);
            BindSettings();BindLayoutSettings();
            Get<Button>("CloseMenu").Click+=delegate{Hide();};
            Get<Button>("ListView").Click+=delegate{View(true);};
            Get<Button>("GridView").Click+=delegate{View(false);};
            search.TextChanged+=delegate {Get<TextBlock>("SearchHint").Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Hidden;Filter();};
            // A wheel gesture over the clear half still scrolls the catalog below.
            Get<Grid>("ApplicationArea").MouseWheel+=delegate(object sender,MouseWheelEventArgs e){
                if(e.Handled || scroll.ScrollableHeight<=0)return;
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset-e.Delta*.65);e.Handled=true;
            };
            var recentScroll=Get<ScrollViewer>("RecentScroll");
            recentScroll.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e){
                if(recentScroll.ScrollableWidth<=0)return;
                recentScroll.ScrollToHorizontalOffset(recentScroll.HorizontalOffset-e.Delta*0.65);
                e.Handled=true;
            };
            Window.PreviewKeyDown+=OnKey;
            Window.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!quitting){e.Cancel=true;Window.Dispatcher.BeginInvoke(new Action(Hide));}};
            Window.Deactivated+=delegate{
                ResetPointerGesture();
                Window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate {
                    if(!opening && !dragging && !actionPending && Window.IsVisible && !Window.IsActive && !AnyContextMenuOpen()) Hide();
                }));
            };
            foreach(string name in new[]{"LeftGrip","RightGrip","RecentGrip"}) {
                Get<GridSplitter>(name).DragCompleted+=delegate{
                    if(Prefs.ShowFavorites)Prefs.LeftWidth=Get<ColumnDefinition>("LeftCol").ActualWidth;
                    if(Prefs.ShowCategories)Prefs.RightWidth=Get<ColumnDefinition>("RightCol").ActualWidth;
                    if(Prefs.ShowOverview)Prefs.RecentHeight=Get<RowDefinition>("RecentRow").ActualHeight;Changed();
                };
            }
            BindPointerGestures();
            RenderShelves();RenderCategories();View(Prefs.ListMode,false);
            WatchStartMenus();Refresh();
        }
        internal T Get<T>(string name) where T:class {return (T)Window.FindName(name);}
        private static Brush BrushFor(string color){var b=(SolidColorBrush)new BrushConverter().ConvertFromString(color);b.Freeze();return b;}
        private static void Label(DependencyObject element,string name){AutomationProperties.SetName(element,name);}
        private static void ShowIf(UIElement el,bool visible){el.Visibility=visible?Visibility.Visible:Visibility.Collapsed;}
        private void Changed(){saver.Stop();saver.Start();}
        internal void Save(){
            try{Prefs.Save(settingsPath);}catch(Exception ex){if(ex is IOException || ex is UnauthorizedAccessException){Get<TextBlock>("AppStatus").Text="Could not save preferences: "+ex.Message;ShowIf(Get<TextBlock>("AppStatus"),true);}else throw;}
        }
        private void Glass(bool changed){
            double transparency=Get<Slider>("Transparency").Value,blur=Get<Slider>("Blur").Value;
            Prefs.Transparency=transparency;Prefs.Blur=blur;
            Get<System.Windows.Shapes.Rectangle>("Shade").Opacity=1-transparency/100;
            blurEffect.Radius=blur*.55;
            Get<TextBlock>("TransparencyValue").Text=Math.Round(transparency)+"%";Get<TextBlock>("BlurValue").Text=Math.Round(blur)+"%";
            if(changed) Changed();
        }
        private void View(bool list,bool save=true){
            Prefs.ListMode=list;Get<Button>("GridView").Background=list?Brushes.Transparent:Selected;Get<Button>("ListView").Background=list?Selected:Brushes.Transparent;Filter();if(save) Changed();
        }
        private void WatchStartMenus(){
            foreach(string root in Catalog.StartMenuRoots()) {
                try{
                    if(!Directory.Exists(root))continue;
                    var watcher=new FileSystemWatcher(root,"*.lnk"){IncludeSubdirectories=true,
                        NotifyFilter=NotifyFilters.FileName|NotifyFilters.DirectoryName|NotifyFilters.LastWrite|NotifyFilters.CreationTime};
                    FileSystemEventHandler changed=delegate{QueueCatalogRefresh();};
                    watcher.Created+=changed;watcher.Deleted+=changed;watcher.Changed+=changed;
                    watcher.Renamed+=delegate{QueueCatalogRefresh();};watcher.Error+=delegate{QueueCatalogRefresh();};
                    watcher.EnableRaisingEvents=true;shortcutWatchers.Add(watcher);
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}
            }
        }
        private void QueueCatalogRefresh(){
            if(Window.Dispatcher.HasShutdownStarted)return;
            Window.Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                if(quitting)return;refreshPending=true;catalogRefresh.Stop();catalogRefresh.Start();
            }));
        }
        internal void Refresh(bool redraw=false){
            if(redraw)catalog.Redraw();
            if(loading) return;
            loading=true;loadError=null;if(all.Count==0)Filter();
            catalog.Load(delegate(List<Entry> entries,string error){
                loading=false;loadError=error;
                if(quitting)return;
                if(error==null){
                    all=entries;refreshed=DateTime.Now;
                    // A freshly created shortcut may get a different launch ID after AppsFolder indexes it.
                    // Migrate favorite/recent references while retaining the stable new-app notice identity.
                    var aliases=entries.Where(x=>x.NoticeKey!=x.Id && !String.IsNullOrEmpty(x.NoticeKey))
                        .GroupBy(x=>x.NoticeKey,StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(x=>x.Key,x=>x.First().Id,StringComparer.OrdinalIgnoreCase);
                    bool changed=NormalizeShelfIds(Prefs.Favorites,aliases)|NormalizeShelfIds(Prefs.Recent,aliases)|NormalizeShelfIds(Prefs.Hidden,aliases);
                    changed|=Prefs.NewApps.Observe(entries.Select(x=>x.NoticeKey),entries.Where(x=>x.RecentShortcut).Select(x=>x.NoticeKey));
                    if(changed)Save();
                }
                // Rebuilding a whole catalog can take several frames on a large display.
                if(transition!=null && applications.Children.Count!=0)renderPending=true;
                else RenderCatalog();
                if(refreshPending){catalogRefresh.Stop();catalogRefresh.Start();}
            });
        }
        private void RenderCatalog(){
            renderPending=false;
            RenderCategories();RenderShelves();Filter();RenderHidden();if(CatalogChanged!=null)CatalogChanged();
        }
        private void ResetForOpen(){
            // Selecting the opening category must not acknowledge new-app alerts.
            string initial=Prefs.ShowCategories?Catalog.NourCategory:"All applications";
            bool resetCategory=category!=initial || folderCategory!=null;folderCategory=null;
            if(resetCategory){category=initial;RenderCategories();}
            if(search.Text.Length!=0)search.Clear(); // TextChanged runs Filter.
            else if(resetCategory)Filter();
            else scroll.ScrollToHome();
        }
        internal void Show(bool capture){
            if(Window.IsVisible){
                if(!IsOpen){ResetForOpen();Animate(true);}
                Desktop.Focus(Window);if(!SettingsOpen)FocusSearch();return;
            }
            opening=true;
            try {
                var area=Forms.Screen.FromPoint(Forms.Cursor.Position).Bounds;
                // Resolve before showing the menu, while the dock's rendered icon is still available.
                var anchor=ResolveLauncherAnchor==null?null:ResolveLauncherAnchor(area);
                if(anchor.HasValue)area=anchor.Value.Screen;
                animationScreen=area;
                double dpi=Desktop.Scale(area),w=area.Width/dpi,h=area.Height/dpi;
                // Keep all three columns reachable on portrait and scaled displays.
                double scale=Math.Min(1,Math.Min(w/850,h/535));
                Get<Grid>("Frame").LayoutTransform=new ScaleTransform(scale,scale);
                double usable=w/scale-80;
                var left=Get<ColumnDefinition>("LeftCol");var right=Get<ColumnDefinition>("RightCol");
                left.MaxWidth=Math.Max(left.MinWidth,usable*.36);right.MaxWidth=Math.Max(right.MinWidth,usable*.32);
                left.Width=new GridLength(Prefs.ShowFavorites?Math.Max(left.MinWidth,Math.Min(Prefs.LeftWidth,left.MaxWidth)):0);
                right.Width=new GridLength(Prefs.ShowCategories?Math.Max(right.MinWidth,Math.Min(Prefs.RightWidth,right.MaxWidth)):0);
                var dock=Get<RowDefinition>("RecentRow");dock.MaxHeight=Math.Max(90,h/scale*.34);dock.Height=new GridLength(Prefs.ShowOverview?Math.Min(Prefs.RecentHeight,dock.MaxHeight):0);LevelCards();
                Get<Image>("Backdrop").Source=null;
                if(capture)try{Get<Image>("Backdrop").Source=Desktop.Backdrop(area);}catch(System.ComponentModel.Win32Exception){}catch(ArgumentException){}
                if(Get<Image>("Backdrop").Source==null)Get<Image>("Backdrop").Source=Desktop.Wallpaper();
                NourLook.Caps(Get<TextBlock>("DateText"),DateTime.Today.ToString("D",CultureInfo.CurrentCulture));
                ResetForOpen();
                surface.RenderTransformOrigin=anchor.HasValue?anchor.Value.Origin:TaskbarStartButton.Origin(area);
                // A subpixel footprint lets WPF prepare the cached layers before the
                // first visible frame. A singular transform would cull the whole tree.
                zoom.ScaleX=zoom.ScaleY=.5/Math.Max(area.Width,area.Height);
                Window.Left=area.Left/dpi;Window.Top=area.Top/dpi;Window.Width=w;Window.Height=h;
                var hwnd=new WindowInteropHelper(Window).EnsureHandle();
                Desktop.SetWindowPos(hwnd,new IntPtr(-1),area.Left,area.Top,area.Width,area.Height,0x10);
                Window.Show();
                Desktop.SetWindowPos(hwnd,new IntPtr(-1),area.Left,area.Top,area.Width,area.Height,0x40);
                Desktop.Focus(Window);FocusSearch();
                Animate(true);
                if((DateTime.Now-refreshed).TotalSeconds>=10) Refresh();
            } finally {opening=false;}
        }
        internal void Hide() {
            if(!IsOpen || actionPending) return;
            ResetPointerGesture();
            if(SettingsOpen)DismissSettings(false);
            Animate(false);
        }
        private void FinishHide(){
            Window.Hide();Get<Image>("Backdrop").Source=null;if(Hidden!=null) Hidden();
        }
        private bool AnyContextMenuOpen(){return applications.Children.Cast<Button>().Concat(favorites.Children.Cast<Button>()).Concat(recents.Children.Cast<Button>()).Any(b=>b.ContextMenu!=null && b.ContextMenu.IsOpen);}
        private void OnKey(object sender,KeyEventArgs e){
            if(!IsOpen){e.Handled=true;return;}
            if(SettingsOpen){
                if(e.Key==Key.Escape){DismissSettings(true);e.Handled=true;}
                else if(Prefs.ShowSearch && e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){
                    DismissSettings(true);search.SelectAll();e.Handled=true;
                }
                return;
            }
            if(e.Key==Key.Escape){if(dragging)ResetPointerGesture();else if(folderCategory!=null){folderCategory=null;Filter();}else Hide();e.Handled=true;}
            else if(Prefs.ShowSearch && e.Key==Key.F && Keyboard.Modifiers==ModifierKeys.Control){search.Focus();search.SelectAll();e.Handled=true;}
            else if(e.OriginalSource==search && e.Key==Key.Enter && search.Text.Trim().Length!=0 && filtered.Count!=0){Launch(filtered[0]);e.Handled=true;}
            else if(e.OriginalSource==search && e.Key==Key.Down && applications.Children.Count>0){applications.Children[0].Focus();e.Handled=true;}
        }
        private void Filter(){
            string q=search.Text.Trim();
            filtered=Listed.Where(x=>(q.Length!=0 || (folderCategory==null?(category=="All applications" || x.Category==category):x.Category==folderCategory)) && x.Name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0)
                .OrderByDescending(x=>q.Length!=0 && x.Name.StartsWith(q,StringComparison.CurrentCultureIgnoreCase)).ToList();
            Get<TextBlock>("AppsTitle").Text=q.Length!=0?"Search results":category;
            applications.Children.Clear();
            bool folders=Prefs.GroupFolders && q.Length==0 && category=="All applications" && folderCategory==null;
            if(folders){
                foreach(var group in filtered.GroupBy(x=>x.Category).OrderBy(x=>x.Key)){
                    applications.Children.Add(Folder(group.Key,group));
                }
            }else foreach(var entry in filtered) applications.Children.Add(Tile(entry,Prefs.ListMode?"list":"grid"));
            var back=Get<Button>("FolderBack");back.Content="‹  All apps / "+folderCategory;
            ShowIf(back,folderCategory!=null && q.Length==0);
            SizeTiles();scroll.ScrollToHome();
            var status=Get<TextBlock>("AppStatus");
            status.Text=loadError!=null?"Could not read Windows apps. Use Refresh applications in the tray menu.":loading?"Loading applications…":q.Length!=0?"No applications match “"+q+"”.":"No applications found.";
            ShowIf(status,filtered.Count==0 || loadError!=null);
        }
        private void RenderCategories(){
            categories.Children.Clear();
            var groups=Listed.GroupBy(x=>x.Category).OrderBy(x=>x.Key=="Other"?1:0).ThenBy(x=>x.Key).ToList();
            // The first asynchronous scan starts with an empty catalog.
            if(groups.Count!=0 && category!="All applications" && !groups.Any(x=>x.Key==category))category="All applications";
            Category("All applications",Listed.Count(),0);foreach(var group in groups)Category(group.Key,group.Count(),group.Count(x=>Prefs.NewApps.IsUnread(x.NoticeKey)));
        }
        private void Category(string name,int count,int newCount){
            var grid=new Grid();foreach(var width in new[]{GridLength.Auto,new GridLength(1,GridUnitType.Star),GridLength.Auto,GridLength.Auto})grid.ColumnDefinitions.Add(new ColumnDefinition{Width=width});
            var icon=Glyph(name,16);icon.Margin=new Thickness(0,0,12,0);icon.Opacity=category==name?1:.72;grid.Children.Add(icon);
            var title=new TextBlock{Text=name,FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis};Grid.SetColumn(title,1);grid.Children.Add(title);
            var number=new TextBlock{Text=count.ToString(),Foreground=category==name?Accent:Muted,FontSize=12,Margin=new Thickness(5,0,0,0)};
            Grid.SetColumn(number,3);grid.Children.Add(number);
            if(newCount>0){
                var dot=new System.Windows.Shapes.Ellipse{Width=8,Height=8,Fill=BrushFor("#58E694"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(7,0,5,0),IsHitTestVisible=false,
                    Effect=new DropShadowEffect{Color=Colors.LimeGreen,BlurRadius=9,ShadowDepth=0,Opacity=.7}};
                Grid.SetColumn(dot,2);grid.Children.Add(dot);
            }
            var btn=new Button{Content=grid,HorizontalContentAlignment=HorizontalAlignment.Stretch,Background=name==category?Selected:Brushes.Transparent,
                Padding=new Thickness(9,0,9,0),Height=36,Margin=new Thickness(0,1,0,1)};Label(btn,name);
            if(newCount>0){string hint=newCount==1?"1 newly installed app":newCount+" newly installed apps";btn.ToolTip=hint;AutomationProperties.SetHelpText(btn,hint);}
            btn.Click+=delegate{
                category=name;folderCategory=null;
                if(name!="All applications" && Prefs.NewApps.Acknowledge(all.Where(x=>x.Category==name).Select(x=>x.NoticeKey)))Save();
                search.Clear();RenderCategories();Filter();
            };categories.Children.Add(btn);
        }
        private static bool NormalizeShelfIds(List<string> shelf,Dictionary<string,string> aliases){
            var normalized=shelf.Select(id=>{string current;return aliases.TryGetValue(id,out current)?current:id;}).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if(shelf.SequenceEqual(normalized,StringComparer.OrdinalIgnoreCase))return false;
            shelf.Clear();shelf.AddRange(normalized);return true;
        }
        private void RenderShelves(){
            favorites.Children.Clear();recents.Children.Clear();
            var map=Listed.ToDictionary(x=>x.Id,StringComparer.OrdinalIgnoreCase);
            foreach(string id in Prefs.Favorites){Entry e;if(map.TryGetValue(id,out e)) favorites.Children.Add(Tile(e,"favorite"));}
            foreach(string id in Prefs.Recent){Entry e;if(map.TryGetValue(id,out e)) recents.Children.Add(Tile(e,"recent"));}
            ShowIf(Get<TextBlock>("FavEmpty"),favorites.Children.Count==0);ShowIf(Get<TextBlock>("RecentEmpty"),recents.Children.Count==0);
            SizeTiles();
            if(ShelvesChanged!=null)ShelvesChanged();
        }
        private void Pin(string id,bool pinned){
            if(pinned){PlaceFavorite(id,null,false);return;}
            Prefs.Favorites.RemoveAll(x=>String.Equals(x,id,StringComparison.OrdinalIgnoreCase));RenderShelves();Changed();
        }
        private void Launch(Entry entry){
            if(actionPending)return;
            Hide();actionPending=true;
            catalog.Launch(entry,delegate(string error){
                actionPending=false;
                if(error==null)NoteOpened(entry);
                else{Show(false);MessageBox.Show(Window,"Windows could not open "+entry.Name+".\n\n"+error,"Nour Launcher",MessageBoxButton.OK,MessageBoxImage.Information);}
            });
        }
        private void SystemAction(string name){
            actionPending=true;
            try {
                if(name!="Lock" && MessageBox.Show(Window,name+" this PC now?","Nour Launcher",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                actionPending=false;Hide();
                switch(name){
                    case "Lock": if(!Desktop.LockWorkStation())throw new InvalidOperationException("Windows could not lock the workstation.");break;
                    case "Sleep": if(!Forms.Application.SetSuspendState(Forms.PowerState.Suspend,false,false))throw new InvalidOperationException("Sleep is unavailable on this PC.");break;
                    default: Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"shutdown.exe"),name=="Sign out"?"/l":name=="Restart"?"/r /t 0":"/s /t 0"){UseShellExecute=false,CreateNoWindow=true});break;
                }
            } catch(Exception ex){MessageBox.Show(ex.Message,"Nour Launcher");}finally{actionPending=false;}
        }
        public void Dispose(){quitting=true;StopAnimation();saver.Stop();catalogRefresh.Stop();foreach(var watcher in shortcutWatchers)watcher.Dispose();shortcutWatchers.Clear();Save();catalog.Dispose();Window.Close();}
    }
}
