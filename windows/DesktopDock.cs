using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace NourLauncher {
    public sealed class DockItem {
        public string AppId, Path, Name, Executable;
        internal string Key {get{return !String.IsNullOrEmpty(AppId)?"app:"+AppId:"file:"+Path;}}
        internal static DockItem FromEntry(Entry entry){return new DockItem{AppId=entry.Id,Name=entry.Name,Executable=entry.Executable};}
        internal static DockItem FromPath(string path){
            if(!File.Exists(path) && !Directory.Exists(path))return null;
            string name=System.IO.Path.GetFileNameWithoutExtension(path.TrimEnd('\\'));
            if(String.IsNullOrWhiteSpace(name))name=path;
            return new DockItem{Path=path,Name=name,Executable=ResolveExecutable(path)};
        }
        internal static string ResolveExecutable(string path){
            try{
                if(String.Equals(System.IO.Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase))return path;
                if(String.Equals(System.IO.Path.GetExtension(path),".lnk",StringComparison.OrdinalIgnoreCase)){
                    dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                    dynamic link=null;
                    try{link=shell.CreateShortcut(path);string target=link.TargetPath;return String.Equals(System.IO.Path.GetExtension(target),".exe",StringComparison.OrdinalIgnoreCase)?target:null;}
                    finally{if(link!=null)Marshal.ReleaseComObject(link);Marshal.ReleaseComObject(shell);}
                }
            }catch(Exception){}
            return null;
        }
    }
    internal sealed class DockController:IDisposable {
        private readonly Menu menu;
        private readonly Preferences prefs;
        private readonly Action open;
        private readonly List<DockWindow> windows=new List<DockWindow>();
        private readonly DispatcherTimer timer;
        private string monitorSignature;
        private bool disposed;
        internal readonly WindowMotion Motion;
        internal bool GetDestination(DockTask task,Drawing.Rectangle source,out Drawing.Rectangle target){
            foreach(var window in windows.OrderByDescending(w=>w.OnScreen(source)))
                if(window.Destination(task,out target))return true;
            target=Drawing.Rectangle.Empty;return false;
        }
        internal DockTask FindTask(IntPtr hwnd){return tasks.FirstOrDefault(t=>t.Handle==hwnd);}
        // A moving window passes behind the dock and into its icon, unless the dock itself
        // sits among ordinary windows.
        internal IntPtr Behind(Drawing.Rectangle source){
            var window=prefs.DockTopmost?windows.OrderByDescending(w=>w.OnScreen(source)).FirstOrDefault(w=>w.Handle!=IntPtr.Zero):null;
            return window==null?new IntPtr(-1):window.Handle;
        }
        internal DockController(Menu menu,Action open){
            this.menu=menu;this.open=open;prefs=menu.Prefs;Motion=new WindowMotion(this);
            if(prefs.DockItems==null)prefs.DockItems=new List<DockItem>();
            timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(500)};
            timer.Tick+=delegate{Tick();};
            menu.DockPinRequested+=PinEntry;menu.CatalogChanged+=Refresh;menu.ShelvesChanged+=StackChanged;
            menu.ResolveLauncherAnchor=FindLauncher;
            menu.Window.IsVisibleChanged+=MenuVisibilityChanged;
            Apply();
        }
        private void MenuVisibilityChanged(object sender,DependencyPropertyChangedEventArgs e){
            // Do not leave the dock over the opening menu or wait for a polling interval on close.
            if(!disposed && LauncherVisible)Motion.Finish();
            if(!disposed)foreach(var window in windows)window.Tick();
        }
        private LauncherAnchor? FindLauncher(Drawing.Rectangle preferred){
            if(disposed || !prefs.DockEnabled)return null;
            foreach(var window in windows.OrderByDescending(w=>w.OnScreen(preferred))){
                var anchor=window.LauncherPosition();
                if(anchor.HasValue)return anchor;
            }
            return null;
        }
        private List<DockTask> tasks=new List<DockTask>();
        private bool scanning,scanned;
        // Recent apps that the dock does not show already, neither pinned nor open.
        internal List<Entry> StackApps(){
            if(!prefs.DockStack)return new List<Entry>();
            var shown=new HashSet<Entry>(tasks.SelectMany(AppsOf).Concat(prefs.DockItems.SelectMany(PinnedApps)));
            return menu.StackApps(entry=>shown.Contains(entry) || prefs.DockItems.Any(pin=>DockTask.Equal(pin.AppId,entry.Id)));
        }
        private List<Entry> AppsOf(DockTask task){
            var known=menu.DockEntry(task);
            return known!=null?new List<Entry>{known}:menu.AppsOf(task.Executable,task.Title);
        }
        private List<Entry> PinnedApps(DockItem pin){
            // A pin made from the launcher names its app. A pinned file only has its program.
            if(!String.IsNullOrEmpty(pin.AppId)){var known=Find(pin);return known==null?new List<Entry>():new List<Entry>{known};}
            return String.IsNullOrEmpty(pin.Executable)?new List<Entry>():menu.AppsOf(pin.Executable,pin.Name);
        }
        internal Entry PinnedApp(DockItem pin){return pin==null?null:Menu.MainApp(PinnedApps(pin));}
        private bool noting;
        private void StackChanged(){if(!noting && !disposed && prefs.DockEnabled)foreach(var window in windows)window.RenderStack();}
        internal void ChooseStack(string source){prefs.DockStackSource=source;menu.Save();menu.SyncDockSetting();Refresh();}
        internal void HideStatus(){prefs.DockStatus=false;menu.Save();menu.SyncDockSetting();Refresh();Tick();}
        // The connections shown by the bar. They are read in the background, about every two
        // seconds, and only while a bar is on screen.
        private readonly LinkReader links=new LinkReader();
        private readonly Stopwatch linkClock=Stopwatch.StartNew();
        private bool reading;
        internal LinkState Links {get;private set;}
        private void ReadLinks(){
            if(reading || disposed || !windows.Any(w=>w.StatusShown) || (Links!=null && linkClock.ElapsedMilliseconds<1900))return;
            reading=true;linkClock.Restart();var ui=menu.Window.Dispatcher;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate{
                LinkState next=null;
                try{next=links.Read();}catch(Exception ex){Debug.WriteLine(ex);}
                if(ui.HasShutdownStarted)return;
                ui.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                    reading=false;
                    if(next==null || disposed || next.Same(Links))return;
                    Links=next;foreach(var window in windows)window.UpdateStatus();
                }));
            });
        }
        private void ScanTasks(){
            if(scanning || disposed || !prefs.DockEnabled)return;
            scanning=true;var snapshot=tasks;
            var ui=menu.Window.Dispatcher;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                List<DockTask> next=null;
                try{next=DockNative.Snapshot(snapshot);}
                catch(Exception ex){Debug.WriteLine(ex);}
                if(ui.HasShutdownStarted)return;
                ui.BeginInvoke(DispatcherPriority.Background,new Action(delegate{
                    scanning=false;
                    // A window is briefly hidden while the dock changes its state; keep its tile.
                    if(next==null || disposed || !prefs.DockEnabled || windows.Any(w=>w.Busy) || Motion.Playing)return;
                    bool changed=next.Count!=tasks.Count;
                    if(!changed)for(int i=0;i<next.Count;i++){
                        var a=tasks[i];var b=next[i];
                        if(!a.SameWindow(b) || a.AppId!=b.AppId || a.Executable!=b.Executable){changed=true;break;}
                    }
                    // The windows found first were there before the dock: nothing was opened.
                    bool first=!scanned;scanned=true;
                    if(changed){
                        var before=tasks;tasks=next;
                        noting=true;
                        try{if(!first)foreach(var task in next)if(!before.Any(x=>x.SameWindow(task)))menu.NoteOpened(Menu.MainApp(AppsOf(task)));}
                        finally{noting=false;}
                        Refresh();
                    }
                    else {
                        for(int i=0;i<next.Count;i++){
                            if(tasks[i].Title==next[i].Title)continue;
                            tasks[i].Title=next[i].Title;
                            foreach(var dock in windows)dock.UpdateTitle(tasks[i]);
                        }
                    }
                }));
            });
        }
        internal List<DockSlot> Slots(){return DockSlot.Arrange(prefs.DockItems,tasks,Executable);}
        internal Entry FindApp(DockTask job){return menu.DockEntry(job);}
        internal DockItem Pinned(DockTask job){
            return prefs.DockItems.FirstOrDefault(x=>job.Matches(x,Executable(x)));
        }
        internal void PinTask(DockTask job){
            if(Pinned(job)!=null)return;
            var item=job.MakePin(FindApp(job));
            if(item!=null)Add(item);
        }
        private Forms.Screen[] Screens(){
            var all=Forms.Screen.AllScreens;
            if(prefs.DockMonitor=="All")return all;
            if(prefs.DockMonitor=="Pointer")return new[]{Forms.Screen.FromPoint(Forms.Cursor.Position)};
            return new[]{all.FirstOrDefault(x=>x.DeviceName==prefs.DockMonitor)??Forms.Screen.PrimaryScreen};
        }
        private string Signature(Forms.Screen[] screens){return String.Join(";",screens.Select(x=>x.DeviceName+x.Bounds+x.WorkingArea+Desktop.Scale(x.Bounds)).ToArray());}
        internal void Apply(){
            if(disposed)return;
            Motion.Configure();
            if(!prefs.DockEnabled){timer.Stop();CloseWindows();tasks=new List<DockTask>();scanned=false;return;}
            var screens=Screens();var signature=Signature(screens);
            if(signature!=monitorSignature || windows.Count==0){
                CloseWindows();monitorSignature=signature;
                foreach(var screen in screens)windows.Add(new DockWindow(this,screen));
            }
            Refresh();timer.Start();Tick();
        }
        private void CloseWindows(){foreach(var window in windows)window.Close();windows.Clear();monitorSignature=null;}
        private void Tick(){
            if(!prefs.DockEnabled)return;
            var screens=Screens();
            // A pointer-selected dock follows the chosen monitor only after settings are applied;
            // do not recreate windows as the pointer crosses between monitors.
            if(prefs.DockMonitor!="Pointer" && Signature(screens)!=monitorSignature){Apply();return;}
            ScanTasks();
            foreach(var window in windows)window.Tick();
            ReadLinks();
        }
        internal void Refresh(){foreach(var window in windows)window.Render();}
        internal Preferences Prefs{get{return prefs;}}
        internal Entry Find(DockItem item){return String.IsNullOrEmpty(item.AppId)?null:menu.FindEntry(item.AppId);}
        internal void OpenLauncher(){open();}
        internal bool LauncherVisible {get{return menu.Window.IsVisible;}}
        internal void PinEntry(Entry entry){
            Add(DockItem.FromEntry(entry));
            if(!prefs.DockEnabled){prefs.DockEnabled=true;menu.SyncDockSetting();Apply();}
        }
        internal void AddPath(string path){var item=DockItem.FromPath(path);if(item!=null)Add(item);}
        private void Add(DockItem item){
            if(prefs.DockItems.Any(x=>String.Equals(x.Key,item.Key,StringComparison.OrdinalIgnoreCase)))return;
            prefs.DockItems.Add(item);menu.Save();Refresh();
        }
        internal void Unpin(DockItem item){prefs.DockItems.Remove(item);menu.Save();Refresh();}
        internal void DropMove(string key,int index){
            var item=prefs.DockItems.FirstOrDefault(x=>String.Equals(x.Key,key,StringComparison.OrdinalIgnoreCase));
            if(item==null)return;
            if(prefs.DockItems.IndexOf(item)<index)index--;
            Move(item,index);
        }
        internal void Move(DockItem item,int index){
            if(!prefs.DockItems.Remove(item))return;
            prefs.DockItems.Insert(Math.Max(0,Math.Min(prefs.DockItems.Count,index)),item);menu.Save();Refresh();
        }
        internal void Activate(DockItem item){
            var live=tasks.FirstOrDefault(t=>t.Matches(item,Executable(item)));
            if(live!=null){Motion.Execute(live,WindowCommand.Switch);return;}
            var entry=Find(item);
            if(entry!=null){menu.LaunchDockEntry(entry);return;}
            try{
                if(!String.IsNullOrEmpty(item.Path))Process.Start(new ProcessStartInfo(item.Path){UseShellExecute=true});
                else if(!String.IsNullOrEmpty(item.AppId) && item.AppId.StartsWith("shortcut:",StringComparison.OrdinalIgnoreCase))
                    Process.Start(new ProcessStartInfo(item.AppId.Substring(9)){UseShellExecute=true});
                else if(!String.IsNullOrEmpty(item.AppId))
                    Process.Start(new ProcessStartInfo("explorer.exe","shell:AppsFolder\\"+item.AppId){UseShellExecute=true});
            }catch(Exception ex){MessageBox.Show(ex.Message,"Nour Launcher dock");}
        }
        internal string Executable(DockItem item){var entry=Find(item);return entry!=null && !String.IsNullOrEmpty(entry.Executable)?entry.Executable:item.Executable;}
        public void Dispose(){disposed=true;menu.ResolveLauncherAnchor=null;menu.Window.IsVisibleChanged-=MenuVisibilityChanged;Motion.Dispose();timer.Stop();menu.DockPinRequested-=PinEntry;menu.CatalogChanged-=Refresh;menu.ShelvesChanged-=StackChanged;CloseWindows();}
    }
    internal sealed class DockWindow:Window {
        private readonly DockController controller;
        private readonly Forms.Screen screen;
        private readonly Border glass;
        private readonly StackPanel stack;
        private readonly ScrollViewer scroll;
        private readonly Dictionary<DockTask,Button> liveButtons=new Dictionary<DockTask,Button>();
        private readonly AppFan fan=new AppFan();
        private readonly DockStatusBar status;
        private Button stackButton;
        private List<Entry> stackApps=new List<Entry>();
        internal AppFan Fan {get{return fan;}}
        internal DockStatusBar Status {get{return status;}}
        internal bool StatusShown {get{return status.Shown;}}
        internal void UpdateStatus(){status.Update(controller.Links);if(controller.Prefs.DockStatus)Limit();}
        internal bool Busy{get{return pressed!=null && Mouse.LeftButton==MouseButtonState.Pressed || stack.Children.OfType<Button>().Any(b=>b.IsPressed || (b.ContextMenu!=null && b.ContextMenu.IsOpen)) || glass.ContextMenu.IsOpen;}}
        internal bool OnScreen(Drawing.Rectangle r){return screen.Bounds.IntersectsWith(r);}
        internal IntPtr Handle{get{return shown?hwnd:IntPtr.Zero;}}
        internal bool Destination(DockTask task,out Drawing.Rectangle target){
            target=Drawing.Rectangle.Empty;Button button;
            if(!liveButtons.TryGetValue(task,out button) || button.ActualWidth<1)return false;
            if(!shown && controller.Prefs.DockAutoHide){
                // Aim at the place the icon has when the dock slides back into view.
                if(!glass.IsAncestorOf(button))return false;
                double dpi=Desktop.Scale(screen.Bounds);var home=Placement(glass.ActualWidth,glass.ActualHeight);
                var at=button.TranslatePoint(new Point(button.ActualWidth/2,button.ActualHeight/2-4),glass);
                int size=(int)Math.Max(16,controller.Prefs.DockIconSize*dpi*.54);
                int cx=home.Left+(int)Math.Max(0,Math.Min(home.Width,at.X*dpi)),cy=home.Top+(int)Math.Max(0,Math.Min(home.Height,at.Y*dpi));
                target=new Drawing.Rectangle(cx-size/2,cy-size/2,size,size);return true;
            }
            if(!shown || !IsVisible || !button.IsLoaded)return false;
            var p=button.PointToScreen(new Point(button.ActualWidth/2,button.ActualHeight/2-4));
            var start=scroll.PointToScreen(new Point(0,0));
            var end=scroll.PointToScreen(new Point(scroll.ActualWidth,scroll.ActualHeight));
            int side=(int)Math.Max(16,controller.Prefs.DockIconSize*Desktop.Scale(screen.Bounds)*.54);
            int x=(int)Math.Max(start.X,Math.Min(end.X,p.X)),y=(int)Math.Max(start.Y,Math.Min(end.Y,p.Y));
            target=new Drawing.Rectangle(x-side/2,y-side/2,side,side);return true;
        }
        private void Actions(ContextMenu context,DockTask task){
            bool small=WindowMotion.IsIconic(task.Handle),zoom=WindowMotion.IsZoomed(task.Handle);
            AddContext(context,small?"Restore window":"Switch to window",delegate{controller.Motion.Execute(task,WindowCommand.Switch);});
            if(!small && WindowMotion.CanMinimize(task.Handle))
                AddContext(context,"Minimize",delegate{controller.Motion.Execute(task,WindowCommand.Minimize);});
            if(WindowMotion.CanMaximize(task.Handle))
                AddContext(context,zoom?"Restore size":"Maximize",delegate{controller.Motion.Execute(task,zoom?WindowCommand.Restore:WindowCommand.Maximize);});
            context.Items.Add(new Separator());
        }
        internal void UpdateTitle(DockTask task){
            Button button;
            if(liveButtons.TryGetValue(task,out button)){
                button.ToolTip=task.Title;
                System.Windows.Automation.AutomationProperties.SetName(button,task.Title);
            }
        }
        private FrameworkElement launcherImage;
        // Measure the image, excluding tile padding and the running indicator. PointToScreen
        // includes per-monitor scaling, dock scrolling and the current hover transform.
        internal LauncherAnchor? LauncherPosition(){
            if(launcherImage==null)return null;
            try{
                bool visible=shown && IsVisible && PresentationSource.FromVisual(this)!=null;
                if(visible){UpdateLayout();Position();}
                else{
                    // WPF can skip layout while hidden. A new task, monitor or settings
                    // change can move the launcher before its next appearance.
                    glass.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
                    glass.Arrange(new Rect(glass.DesiredSize));
                    glass.UpdateLayout();
                }
                var image=launcherImage;
                if(image.ActualWidth<=0 || image.ActualHeight<=0 || !glass.IsAncestorOf(image))return null;
                var center=new Point(image.ActualWidth/2,image.ActualHeight/2);
                Point pos;
                if(visible)pos=image.PointToScreen(center);
                else{
                    var offset=image.TranslatePoint(center,glass);
                    double dpi=Desktop.Scale(screen.Bounds);
                    var location=Placement(glass.ActualWidth,glass.ActualHeight);
                    pos=new Point(location.Left+Math.Round(offset.X*dpi,MidpointRounding.AwayFromZero),
                                  location.Top+Math.Round(offset.Y*dpi,MidpointRounding.AwayFromZero));
                }
                if(Double.IsNaN(pos.X) || Double.IsNaN(pos.Y))return null;
                return new LauncherAnchor(screen.Bounds,pos);
            }catch(InvalidOperationException){return null;}
        }
        private IntPtr hwnd;
        private Drawing.Rectangle bounds;
        private Point dragStart;
        private DockItem pressed;
        private bool shown;
        private DateTime lastNear=DateTime.UtcNow;
        private bool Horizontal {get{return controller.Prefs.DockPosition!="Left" && controller.Prefs.DockPosition!="Right";}}
        internal DockWindow(DockController controller,Forms.Screen screen){
            this.controller=controller;this.screen=screen;Title="Nour desktop dock";
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
            ShowInTaskbar=false;ShowActivated=false;WindowStartupLocation=WindowStartupLocation.Manual;SizeToContent=SizeToContent.WidthAndHeight;
            stack=new StackPanel();
            scroll=new ScrollViewer{Content=stack,Focusable=false,HorizontalScrollBarVisibility=ScrollBarVisibility.Hidden,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden};
            glass=new Border{Child=scroll,BorderThickness=new Thickness(1),BorderBrush=new SolidColorBrush(Color.FromArgb(100,225,238,248)),AllowDrop=true};
            Content=glass;
            SourceInitialized+=delegate{
                hwnd=new WindowInteropHelper(this).Handle;DockNative.NoActivate(hwnd);
                HwndSource.FromHwnd(hwnd).AddHook(delegate(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
                    if(msg==0x21){handled=true;return new IntPtr(3);}return IntPtr.Zero;
                });
            };
            SizeChanged+=delegate{Position();ApplyCorners();};
            glass.DragOver+=delegate(object sender,DragEventArgs e){e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:e.Data.GetDataPresent("Nour.DockItem")?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;};
            glass.Drop+=delegate(object sender,DragEventArgs e){
                if(e.Data.GetDataPresent(DataFormats.FileDrop)){
                    foreach(var path in (string[])e.Data.GetData(DataFormats.FileDrop))controller.AddPath(path);e.Handled=true;
                }else if(e.Data.GetDataPresent("Nour.DockItem")){
                    var key=e.Data.GetData("Nour.DockItem") as string;
                    if(key!=null){controller.DropMove(key,DropIndex(e.GetPosition(stack)));e.Handled=true;}
                }
            };
            scroll.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e){
                if(Horizontal)scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset-e.Delta);else scroll.ScrollToVerticalOffset(scroll.VerticalOffset-e.Delta);e.Handled=true;
            };
            status=new DockStatusBar(controller,screen.Bounds,StatusPlacement);
            fan.OpenChanged+=delegate{RenderStack();};
            glass.ContextMenu=NourLook.RightClick();
            glass.ContextMenuOpening+=delegate{glass.ContextMenu.Items.Clear();AddContext(glass.ContextMenu,"Add shortcut…",Browse);AddContext(glass.ContextMenu,"Open Nour Launcher",controller.OpenLauncher);};
            Render();
        }
        internal static void AddContext(ContextMenu menu,string name,Action action){
            var entry=new MenuItem{Header=name};entry.Click+=delegate{action();};menu.Items.Add(entry);
        }
        private void Browse(){
            var dialog=new Microsoft.Win32.OpenFileDialog{Title="Add a shortcut to Nour dock",Multiselect=true,Filter="All files|*.*",CheckFileExists=true};
            if(dialog.ShowDialog()==true)foreach(string file in dialog.FileNames)controller.AddPath(file);
        }
        private int DropIndex(Point p){
            int index=0;
            foreach(FrameworkElement child in stack.Children){
                if(!(child.Tag is DockItem))continue;
                Point pos=child.TranslatePoint(new Point(child.ActualWidth/2,child.ActualHeight/2),stack);
                if((Horizontal?p.X:p.Y)<(Horizontal?pos.X:pos.Y))break;
                index++;
            }
            return index;
        }
        internal void Render(){
            var p=controller.Prefs;
            Topmost=p.DockTopmost;stack.Orientation=Horizontal?Orientation.Horizontal:Orientation.Vertical;
            status.Dress(p);
            double pad=p.DockPadding,end=pad+(p.DockRoundEnds?Math.Max(4,p.DockIconSize*.13):0);
            glass.Padding=Horizontal?new Thickness(end,pad,end,pad):new Thickness(pad,end,pad,end);Limit();
            byte alpha=(byte)Math.Round(255*Math.Max(0,Math.Min(100,p.DockOpacity))/100.0);
            glass.BorderBrush=new SolidColorBrush(Color.FromArgb((byte)(alpha*.52),225,238,248));
            glass.Background=new LinearGradientBrush(Color.FromArgb(alpha,75,96,113),Color.FromArgb(alpha,21,31,43),90);
            stack.Children.Clear();liveButtons.Clear();launcherImage=null;stackButton=null;
            if(p.DockShowLauncher)stack.Children.Add(MakeTile(null,"Nour Launcher",p.IconTiles?IconArt.Of(LauncherIcon()):LauncherIcon(),controller.OpenLauncher,null));
            bool inTasks=false;
            foreach(var slot in controller.Slots()){
                var pin=slot.Pin;
                var task=slot.Task;
                if(pin==null && !inTasks){
                    inTasks=true;
                    if(stack.Children.Count>0){
                        var divider=new Border{Background=new SolidColorBrush(Color.FromArgb(94,225,238,248)),Margin=new Thickness(5)};
                        if(Horizontal){divider.Width=1;divider.Height=p.DockIconSize*.76;}
                        else{divider.Height=1;divider.Width=p.DockIconSize*.76;}
                        stack.Children.Add(divider);
                    }
                }
                var entry=pin==null?controller.FindApp(task):controller.Find(pin);
                string name=task!=null?task.Title:(entry==null?pin.Name:entry.Name);
                var icon=Face(entry??controller.PinnedApp(pin),pin,task);
                Action action=delegate{if(task!=null)controller.Motion.Execute(task,WindowCommand.Toggle);else controller.Activate(pin);};
                stack.Children.Add(MakeTile(pin,name,icon,action,task));
            }
            stackApps=controller.StackApps();
            if(stackApps.Count>0){
                stackButton=MakeStack();stack.Children.Add(stackButton);
                UpdateLayout();Position();ApplyCorners();return;
            }
            var add=new Button{Template=tiles,Content="+",ToolTip="Add shortcut",FontSize=23,Foreground=Brushes.White,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Width=p.DockIconSize*.65,Height=p.DockIconSize*.65,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(5)};
            System.Windows.Automation.AutomationProperties.SetName(add,"Add shortcut");add.Click+=delegate{Browse();};stack.Children.Add(add);
            UpdateLayout();Position();ApplyCorners();
        }
        // The dock is centred, so what the bar takes in its corner is kept free on both sides.
        private void Limit(){
            var p=controller.Prefs;double dpi=Desktop.Scale(screen.Bounds),edge=20+(Horizontal?glass.Padding.Left:glass.Padding.Top)*2;
            var area=Area();double length=(Horizontal?area.Width:area.Height)/dpi,taken=0;
            if(p.DockStatus && p.DockPosition!="Left")taken=2*((Horizontal?status.DesiredWidth:DockStatusBar.BarHeight(p.DockIconSize))+22);
            double most=Math.Max(100,length-edge-Math.Max(12,taken));
            scroll.MaxWidth=Horizontal?most:Double.PositiveInfinity;scroll.MaxHeight=Horizontal?Double.PositiveInfinity:most;
        }
        // In the corner at the end of the dock's own edge, or at the bottom for a dock at the side.
        private Drawing.Rectangle StatusPlacement(double width,double height){
            var area=Area();double dpi=Desktop.Scale(screen.Bounds);
            int w=(int)Math.Ceiling(width*dpi),h=(int)Math.Ceiling(height*dpi),margin=(int)(10*dpi);
            return new Drawing.Rectangle(area.Right-w-margin,controller.Prefs.DockPosition=="Top"?area.Top+margin:area.Bottom-h-margin,w,h);
        }
        private static bool Same(List<Entry> a,List<Entry> b){return a.Count==b.Count && !a.Where((x,n)=>!ReferenceEquals(x,b[n])).Any();}
        private bool stackOpen;
        // Redraws only the stack, and the whole dock only when the stack comes or goes.
        internal void RenderStack(){
            var next=controller.StackApps();
            if((next.Count>0)!=(stackButton!=null)){Render();return;}
            if(stackButton==null || (Same(next,stackApps) && stackOpen==fan.IsOpen))return;
            stackApps=next;
            // Keep the button itself while it is being pressed, so that its click arrives.
            FillStack(stackButton);
        }
        private void FillStack(Button button){
            var p=controller.Prefs;stackOpen=fan.IsOpen;
            var image=AppFan.Tile(stackApps,p.DockIconSize,p.DockPosition,stackOpen,p.IconTiles);
            var scale=new ScaleTransform(1,1);image.RenderTransform=scale;image.RenderTransformOrigin=new Point(.5,.5);
            if(button.IsMouseOver && p.DockMagnify)scale.ScaleX=scale.ScaleY=1.16;
            var content=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};content.Children.Add(image);
            // The same room as the running mark of the other icons.
            content.Children.Add(new Border{Width=5,Height=5,Margin=new Thickness(0,4,0,0)});
            button.Content=content;button.ToolTip=stackOpen?null:NourLook.Say(p.DockStackSource);
            System.Windows.Automation.AutomationProperties.SetName(button,(stackOpen?"Close ":"Open ")+(p.DockStackSource==Menu.FavoriteApps?"favourite apps":"recent apps"));
        }
        private FrameworkElement StackImage {get{return (FrameworkElement)((StackPanel)stackButton.Content).Children[0];}}
        private Button MakeStack(){
            var p=controller.Prefs;
            var button=new Button{Template=tiles,Foreground=Brushes.White,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(3),Margin=new Thickness(p.DockSpacing/2,2,p.DockSpacing/2,2),Focusable=false};
            ToolTipService.SetInitialShowDelay(button,260);
            FillStack(button);
            button.Click+=delegate{ToggleFan();};
            button.MouseEnter+=delegate{if(p.DockMagnify)Animate((ScaleTransform)StackImage.RenderTransform,1.16);};
            button.MouseLeave+=delegate{Animate((ScaleTransform)StackImage.RenderTransform,1);};
            button.ContextMenu=NourLook.RightClick();
            button.ContextMenuOpening+=delegate{
                fan.Dismiss();
                var context=button.ContextMenu;context.Items.Clear();
                foreach(string source in new[]{Menu.RecentApps,Menu.FavoriteApps}){
                    string chosen=source;
                    AddContext(context,"Show "+(source==Menu.RecentApps?"recent apps":"favourites"),delegate{controller.ChooseStack(chosen);});
                    ((MenuItem)context.Items[context.Items.Count-1]).IsChecked=p.DockStackSource==source;
                }
                context.Items.Add(new Separator());
                AddContext(context,"Add shortcut…",Browse);
            };
            return button;
        }
        internal void ToggleFan(){
            if(fan.IsOpen){fan.Dismiss();return;}
            if(stackButton==null || !shown || stackApps.Count==0)return;
            status.Calendar.Dismiss();
            // The picture was just replaced when the fan closed in this same moment.
            UpdateLayout();var image=StackImage;var middle=image.PointToScreen(new Point(image.ActualWidth/2,image.ActualHeight/2));
            string side=controller.Prefs.DockPosition;
            double face=side=="Top"?bounds.Bottom-middle.Y:side=="Left"?bounds.Right-middle.X:side=="Right"?middle.X-bounds.Left:middle.Y-bounds.Top;
            fan.Show(stackApps,new Drawing.Point((int)Math.Round(middle.X),(int)Math.Round(middle.Y)),face,screen.Bounds,Desktop.Scale(screen.Bounds),controller.Prefs,
                OnStack,entry=>controller.Activate(DockItem.FromEntry(entry)),controller.PinEntry);
        }
        private bool OnStack(Drawing.Point point){
            if(stackButton==null || !shown || !stackButton.IsVisible)return false;
            var at=stackButton.PointFromScreen(new Point(point.X,point.Y));
            return at.X>=0 && at.Y>=0 && at.X<=stackButton.ActualWidth && at.Y<=stackButton.ActualHeight;
        }
        // The same picture as in the launcher. A window's own icon is often only 32 pixels wide.
        private BitmapSource Face(Entry entry,DockItem pin,DockTask task){
            bool tiled=controller.Prefs.IconTiles;var known=IconView.Choose(entry,tiled);if(known!=null)return known;
            var icon=pin==null?null:IconArt.FromFile(pin.Executable);
            if(icon==null && task!=null)icon=task.Icon;
            if(icon==null)icon=FileIcon(pin!=null?(pin.Path??pin.Executable):task.Executable);
            return tiled?IconArt.Of(icon):icon;
        }
        private static BitmapSource launcherIcon;
        private static BitmapSource LauncherIcon(){
            if(launcherIcon!=null)return launcherIcon;
            var bmp=new BitmapImage();
            using(var source=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Launcher.png")){
                bmp.BeginInit();bmp.StreamSource=source;bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.EndInit();bmp.Freeze();return launcherIcon=bmp;
            }
        }
        private static BitmapSource FileIcon(string path){
            try{
                if(String.IsNullOrEmpty(path) || !File.Exists(path))return null;
                using(var icon=Drawing.Icon.ExtractAssociatedIcon(path)){
                    if(icon==null)return null;
                    var image=Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());image.Freeze();return image;
                }
            }catch(Exception){return null;}
        }
        private static ControlTemplate TileTemplate(){
            var rounded=new FrameworkElementFactory(typeof(Border));
            rounded.Name="Tile";
            rounded.SetValue(Border.BackgroundProperty,Brushes.Transparent);
            rounded.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));
            rounded.SetValue(Border.PaddingProperty,new Thickness(3));
            var presenter=new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            rounded.AppendChild(presenter);
            var template=new ControlTemplate(typeof(Button)){VisualTree=rounded};
            var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
            hover.Setters.Add(new Setter(Border.BackgroundProperty,new SolidColorBrush(Color.FromArgb(26,255,255,255)),"Tile"));
            template.Triggers.Add(hover);
            return template;
        }
        private readonly ControlTemplate tiles=TileTemplate();
        private Button MakeTile(DockItem item,string name,BitmapSource icon,Action launch,DockTask task){
            var p=controller.Prefs;double size=p.DockIconSize;
            var content=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
            FrameworkElement image=new IconView(icon,name,p.IconTiles,size);
            var scale=new ScaleTransform(1,1);image.RenderTransform=scale;image.RenderTransformOrigin=new Point(.5,.5);
            if(task==null && (item==null || (launcherImage==null &&
                String.Equals(controller.Executable(item),System.Reflection.Assembly.GetExecutingAssembly().Location,StringComparison.OrdinalIgnoreCase))))
                launcherImage=image;
            content.Children.Add(image);
            var dot=new Border{Width=5,Height=5,CornerRadius=new CornerRadius(3),Background=new SolidColorBrush(Color.FromRgb(158,237,221)),HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,4,0,0),Opacity=task!=null && p.DockRunning?1:0};
            content.Children.Add(dot);
            var button=new Button{Template=tiles,Tag=item,Content=content,ToolTip=name,Foreground=Brushes.White,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(3),Margin=new Thickness(p.DockSpacing/2,2,p.DockSpacing/2,2),Focusable=false};
            System.Windows.Automation.AutomationProperties.SetName(button,name??"Application");
            ToolTipService.SetInitialShowDelay(button,260);
            if(task!=null)liveButtons[task]=button;
            button.Click+=delegate{launch();};
            button.MouseEnter+=delegate{if(p.DockMagnify)Animate(scale,1.16);};
            button.MouseLeave+=delegate{Animate(scale,1);};
            if(item!=null){
                button.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){dragStart=e.GetPosition(this);pressed=item;};
                button.PreviewMouseLeftButtonUp+=delegate{pressed=null;};
                button.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
                    if(pressed!=item || e.LeftButton!=MouseButtonState.Pressed)return;
                    var point=e.GetPosition(this);
                    if(Math.Abs(point.X-dragStart.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(point.Y-dragStart.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                    pressed=null;e.Handled=true;button.ReleaseMouseCapture();
                    DragDrop.DoDragDrop(button,new DataObject("Nour.DockItem",item.Key),DragDropEffects.Move);
                };
                button.ContextMenu=NourLook.RightClick();
                button.ContextMenuOpening+=delegate{
                    var context=button.ContextMenu;context.Items.Clear();
                    if(task==null)AddContext(context,"Open",launch);else Actions(context,task);
                    AddContext(context,"Unpin from dock",delegate{controller.Unpin(item);});
                    int index=p.DockItems.IndexOf(item);
                    if(index>0)AddContext(context,"Move earlier",delegate{controller.Move(item,index-1);});
                    if(index<p.DockItems.Count-1)AddContext(context,"Move later",delegate{controller.Move(item,index+1);});
                };
            }else if(task!=null){
                button.ContextMenu=NourLook.RightClick();
                button.ContextMenuOpening+=delegate{
                    var context=button.ContextMenu;context.Items.Clear();
                    Actions(context,task);
                    var existing=controller.Pinned(task);
                    if(existing!=null)AddContext(context,"Unpin from dock",delegate{controller.Unpin(existing);});
                    else if(task.MakePin(controller.FindApp(task))!=null)
                        AddContext(context,"Pin to dock",delegate{controller.PinTask(task);});
                    else AddContext(context,"Choose shortcut to pin…",Browse);
                };
            }
            return button;
        }
        private void Animate(ScaleTransform scale,double value){
            var duration=TimeSpan.FromMilliseconds(controller.Prefs.DockAnimation);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(value,duration));scale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(value,duration));
        }
        private void ApplyCorners(){
            if(hwnd==IntPtr.Zero || glass.ActualWidth<=0 || glass.ActualHeight<=0)return;
            double cap=Math.Min(glass.ActualWidth,glass.ActualHeight)/2;
            double radius=controller.Prefs.DockRoundEnds?cap:Math.Min(controller.Prefs.DockRadius,cap);
            glass.CornerRadius=new CornerRadius(radius);
            glass.Clip=new RectangleGeometry(new Rect(0,0,glass.ActualWidth,glass.ActualHeight),radius,radius);
            // Acrylic otherwise paints the rectangle behind transparent WPF corners.
            DockNative.RoundGlass(hwnd,radius*Desktop.Scale(screen.Bounds));
        }
        private Drawing.Rectangle Area(){
            // A hidden native taskbar can still reserve its old work area; use screen edge in that case.
            if(controller.Prefs.HideTaskbar && TaskbarNative.IsHidden())return screen.Bounds;
            return (Forms.Screen.AllScreens.FirstOrDefault(display=>display.DeviceName==screen.DeviceName)??screen).WorkingArea;
        }
        private Drawing.Rectangle Placement(double width,double height){
            var p=controller.Prefs;var area=Area();
            double dpi=Desktop.Scale(screen.Bounds);
            int w=(int)Math.Ceiling(width*dpi),h=(int)Math.Ceiling(height*dpi),margin=(int)(10*dpi);
            int x=area.Left+(area.Width-w)/2,y=area.Top+(area.Height-h)/2;
            switch(p.DockPosition){case "Left":x=area.Left+margin;break;case "Right":x=area.Right-w-margin;break;case "Top":y=area.Top+margin;break;default:y=area.Bottom-h-margin;break;}
            return new Drawing.Rectangle(x,y,w,h);
        }
        private void Position(){
            if(hwnd==IntPtr.Zero || ActualWidth<=0 || ActualHeight<=0)return;
            var next=Placement(ActualWidth,ActualHeight);
            if(next==bounds)return;
            bounds=next;
            Desktop.SetWindowPos(hwnd,IntPtr.Zero,next.X,next.Y,next.Width,next.Height,0x14);
        }
        internal void Tick(){
            var p=controller.Prefs;
            // The usable area changes when the taskbar comes or goes.
            if(shown){Limit();Position();}
            var mouse=Forms.Cursor.Position;var area=screen.Bounds;
            bool edge=area.Contains(mouse) && (p.DockPosition=="Left"?mouse.X-area.Left<=4:p.DockPosition=="Right"?area.Right-mouse.X<=5:p.DockPosition=="Top"?mouse.Y-area.Top<=4:area.Bottom-mouse.Y<=5);
            bool near=bounds.Contains(mouse) || edge || (status.Shown && status.Bounds.Contains(mouse)) || fan.IsOpen || status.Busy;
            if(near)lastNear=DateTime.UtcNow;
            bool allowed=!controller.LauncherVisible && !(p.DockHideFullscreen && DockNative.Fullscreen(screen.Bounds));
            bool visible=allowed && (!p.DockAutoHide || near || (DateTime.UtcNow-lastNear).TotalMilliseconds<900 || glass.IsMouseOver || stack.Children.OfType<Button>().Any(b=>b.ContextMenu!=null && b.ContextMenu.IsOpen) || (glass.ContextMenu!=null && glass.ContextMenu.IsOpen));
            if(visible && !shown){
                Show();shown=true;bounds=Drawing.Rectangle.Empty;Position();ApplyCorners();
                Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(delegate{if(shown){fan.Prepare();status.Calendar.Prepare();}}));
            }
            else if(!visible && shown){fan.DismissNow();Hide();shown=false;}
            status.Update(null);status.Present(visible && p.DockStatus);
        }
        protected override void OnClosed(EventArgs e){fan.Close();status.Close();base.OnClosed(e);}
    }
    internal static partial class DockNative {
        [StructLayout(LayoutKind.Sequential)] private struct Rect {public int L,T,R,B;}
        private delegate bool EnumProc(IntPtr h,IntPtr data);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback,IntPtr data);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd,out Rect rect);
        [DllImport("user32.dll")] private static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd,int command);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll",EntryPoint="GetWindowLong")] private static extern int GetWindowLong(IntPtr hwnd,int index);
        [DllImport("user32.dll",EntryPoint="SetWindowLong")] private static extern int SetWindowLong(IntPtr hwnd,int index,int value);
        internal static void NoActivate(IntPtr hwnd){SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x08000000|0x80);}
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left,int top,int right,int bottom,int width,int height);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr region);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd,IntPtr region,bool redraw);
        internal static void RoundGlass(IntPtr hwnd,double radiusPixels){
            Rect rect;
            if(!GetWindowRect(hwnd,out rect))return;
            int width=rect.R-rect.L,height=rect.B-rect.T;
            if(width<1 || height<1)return;
            int d=Math.Min(Math.Min(width,height),(int)Math.Round(radiusPixels*2));
            if(d<2){SetWindowRgn(hwnd,IntPtr.Zero,true);return;}
            var region=CreateRoundRectRgn(0,0,width+1,height+1,d,d);
            // A successful call transfers ownership to Windows.
            if(region!=IntPtr.Zero && SetWindowRgn(hwnd,region,true)==0)DeleteObject(region);
        }
        internal static bool Fullscreen(Drawing.Rectangle area){
            IntPtr h=Desktop.GetForegroundWindow();if(h==IntPtr.Zero || h==GetShellWindow())return false;
            uint pid;Desktop.GetWindowThreadProcessId(h,out pid);using(var self=Process.GetCurrentProcess())if(pid==(uint)self.Id)return false;
            Rect r;if(!GetWindowRect(h,out r))return false;
            // Maximized windows with visible chrome should not count as fullscreen.
            return r.L<=area.Left && r.T<=area.Top && r.R>=area.Right && r.B>=area.Bottom && (GetWindowLong(h,-16)&0x00C00000)==0;
        }
        private static string Executable(IntPtr h){
            uint pid;Desktop.GetWindowThreadProcessId(h,out pid);
            try{using(var p=Process.GetProcessById((int)pid))return p.MainModule.FileName;}catch(Exception){return null;}
        }
        internal static HashSet<string> RunningExecutables(){
            var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            EnumWindows(delegate(IntPtr h,IntPtr data){if(IsWindowVisible(h)){string exe=Executable(h);if(exe!=null)result.Add(exe);}return true;},IntPtr.Zero);return result;
        }
        internal static IntPtr RunningWindow(string path){
            if(String.IsNullOrEmpty(path))return IntPtr.Zero;
            IntPtr result=IntPtr.Zero;
            EnumWindows(delegate(IntPtr h,IntPtr data){
                if(IsWindowVisible(h) && String.Equals(path,Executable(h),StringComparison.OrdinalIgnoreCase)){result=h;return false;}return true;
            },IntPtr.Zero);return result;
        }
        internal static bool Activate(IntPtr window){if(IsIconic(window))ShowWindowAsync(window,9);SetForegroundWindow(window);return true;}
    }
}
