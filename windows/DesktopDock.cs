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
        internal DockController(Menu menu,Action open){
            this.menu=menu;this.open=open;prefs=menu.Prefs;
            if(prefs.DockItems==null)prefs.DockItems=new List<DockItem>();
            timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(500)};
            timer.Tick+=delegate{Tick();};
            menu.DockPinRequested+=PinEntry;menu.CatalogChanged+=Refresh;
            Apply();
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
            if(!prefs.DockEnabled){timer.Stop();CloseWindows();return;}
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
            foreach(var window in windows)window.Tick();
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
            var running=DockNative.RunningWindow(Executable(item));
            if(running!=IntPtr.Zero && DockNative.Activate(running))return;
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
        public void Dispose(){disposed=true;timer.Stop();menu.DockPinRequested-=PinEntry;menu.CatalogChanged-=Refresh;CloseWindows();}
    }
    internal sealed class DockWindow:Window {
        private readonly DockController controller;
        private readonly Forms.Screen screen;
        private readonly Border glass;
        private readonly StackPanel stack;
        private readonly ScrollViewer scroll;
        private readonly Dictionary<DockItem,FrameworkElement> indicators=new Dictionary<DockItem,FrameworkElement>();
        private IntPtr hwnd;
        private Drawing.Rectangle bounds;
        private Point dragStart;
        private DockItem pressed;
        private bool shown;
        private DateTime lastNear=DateTime.UtcNow,lastRunningCheck=DateTime.MinValue;
        private bool Horizontal {get{return controller.Prefs.DockPosition!="Left" && controller.Prefs.DockPosition!="Right";}}
        internal DockWindow(DockController controller,Forms.Screen screen){
            this.controller=controller;this.screen=screen;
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
            SizeChanged+=delegate{Position();};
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
            glass.ContextMenu=new ContextMenu();
            glass.ContextMenuOpening+=delegate{glass.ContextMenu.Items.Clear();AddContext(glass.ContextMenu,"Add shortcut…",Browse);AddContext(glass.ContextMenu,"Open Nour Launcher",controller.OpenLauncher);};
            Render();
        }
        private static void AddContext(ContextMenu menu,string name,Action action){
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
            double dpi=Desktop.Scale(screen.Bounds);
            scroll.MaxWidth=Horizontal?Math.Max(100,screen.Bounds.Width/dpi-32-p.DockPadding*2):Double.PositiveInfinity;
            scroll.MaxHeight=Horizontal?Double.PositiveInfinity:Math.Max(100,screen.Bounds.Height/dpi-32-p.DockPadding*2);
            glass.Padding=new Thickness(p.DockPadding);
            glass.CornerRadius=new CornerRadius(p.DockRadius);
            byte alpha=(byte)Math.Max(1,Math.Min(255,p.DockOpacity*2.55));
            glass.Background=new LinearGradientBrush(Color.FromArgb(alpha,75,96,113),Color.FromArgb(alpha,21,31,43),90);
            stack.Children.Clear();indicators.Clear();lastRunningCheck=DateTime.MinValue;
            if(p.DockShowLauncher)stack.Children.Add(MakeTile(null,"Nour Launcher",LauncherIcon(),controller.OpenLauncher));
            foreach(var item in p.DockItems.ToArray()){
                var entry=controller.Find(item);
                stack.Children.Add(MakeTile(item,entry==null?item.Name:entry.Name,entry==null?FileIcon(item.Path??item.Executable):entry.Icon,delegate{controller.Activate(item);}));
            }
            var add=new Button{Content="+",ToolTip="Add shortcut",FontSize=23,Foreground=Brushes.White,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Width=p.DockIconSize*.65,Height=p.DockIconSize*.65,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(5)};
            add.Click+=delegate{Browse();};stack.Children.Add(add);
            UpdateLayout();Position();if(hwnd!=IntPtr.Zero)DockNative.Glass(hwnd,p.DockBlur,p.DockOpacity);
        }
        private static BitmapSource LauncherIcon(){
            var bmp=new BitmapImage();
            using(var source=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Launcher.png")){
                bmp.BeginInit();bmp.StreamSource=source;bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.EndInit();bmp.Freeze();return bmp;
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
        private Button MakeTile(DockItem item,string name,BitmapSource icon,Action launch){
            var p=controller.Prefs;double size=p.DockIconSize;
            var content=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center};
            FrameworkElement image=icon!=null?(FrameworkElement)new Image{Source=icon,Width=size,Height=size,Stretch=Stretch.Uniform}:
                new Border{Width=size,Height=size,CornerRadius=new CornerRadius(9),Background=new SolidColorBrush(Color.FromArgb(120,116,152,170)),Child=new TextBlock{Text=String.IsNullOrEmpty(name)?"?":name.Substring(0,1),FontSize=size*.55,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center}};
            var scale=new ScaleTransform(1,1);image.RenderTransform=scale;image.RenderTransformOrigin=new Point(.5,.5);
            content.Children.Add(image);
            var dot=new Border{Width=5,Height=5,CornerRadius=new CornerRadius(3),Background=new SolidColorBrush(Color.FromRgb(158,237,221)),HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,4,0,0),Opacity=0};
            content.Children.Add(dot);
            var button=new Button{Tag=item,Content=content,ToolTip=name,Foreground=Brushes.White,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(3),Margin=new Thickness(p.DockSpacing/2,2,p.DockSpacing/2,2),Focusable=false};
            button.Click+=delegate{launch();};
            button.MouseEnter+=delegate{if(p.DockMagnify)Animate(scale,1.16);};
            button.MouseLeave+=delegate{Animate(scale,1);};
            if(item!=null){
                indicators[item]=dot;
                button.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){dragStart=e.GetPosition(this);pressed=item;};
                button.PreviewMouseLeftButtonUp+=delegate{pressed=null;};
                button.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
                    if(pressed!=item || e.LeftButton!=MouseButtonState.Pressed)return;
                    var point=e.GetPosition(this);
                    if(Math.Abs(point.X-dragStart.X)<SystemParameters.MinimumHorizontalDragDistance && Math.Abs(point.Y-dragStart.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                    pressed=null;e.Handled=true;button.ReleaseMouseCapture();
                    DragDrop.DoDragDrop(button,new DataObject("Nour.DockItem",item.Key),DragDropEffects.Move);
                };
                button.ContextMenu=new ContextMenu();
                button.ContextMenuOpening+=delegate{
                    var context=button.ContextMenu;context.Items.Clear();
                    AddContext(context,"Open",launch);AddContext(context,"Unpin",delegate{controller.Unpin(item);});
                    int index=p.DockItems.IndexOf(item);
                    if(index>0)AddContext(context,"Move earlier",delegate{controller.Move(item,index-1);});
                    if(index<p.DockItems.Count-1)AddContext(context,"Move later",delegate{controller.Move(item,index+1);});
                };
            }
            return button;
        }
        private void Animate(ScaleTransform scale,double value){
            var duration=TimeSpan.FromMilliseconds(controller.Prefs.DockAnimation);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(value,duration));scale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(value,duration));
        }
        private void Position(){
            if(hwnd==IntPtr.Zero || ActualWidth<=0 || ActualHeight<=0)return;
            var p=controller.Prefs;
            var area=(Forms.Screen.AllScreens.FirstOrDefault(display=>display.DeviceName==screen.DeviceName)??screen).WorkingArea;
            // A hidden native taskbar can still reserve its old work area; use screen edge in that case.
            if(p.HideTaskbar && TaskbarNative.IsHidden())area=screen.Bounds;
            double dpi=Desktop.Scale(screen.Bounds);
            int w=(int)Math.Ceiling(ActualWidth*dpi),h=(int)Math.Ceiling(ActualHeight*dpi),margin=(int)(10*dpi);
            int x=area.Left+(area.Width-w)/2,y=area.Top+(area.Height-h)/2;
            switch(p.DockPosition){case "Left":x=area.Left+margin;break;case "Right":x=area.Right-w-margin;break;case "Top":y=area.Top+margin;break;default:y=area.Bottom-h-margin;break;}
            var next=new Drawing.Rectangle(x,y,w,h);
            if(next==bounds)return;
            bounds=next;
            Desktop.SetWindowPos(hwnd,IntPtr.Zero,x,y,w,h,0x14);
        }
        internal void Tick(){
            var p=controller.Prefs;
            if(shown)Position();
            var mouse=Forms.Cursor.Position;var area=screen.Bounds;
            bool edge=area.Contains(mouse) && (p.DockPosition=="Left"?mouse.X-area.Left<=4:p.DockPosition=="Right"?area.Right-mouse.X<=5:p.DockPosition=="Top"?mouse.Y-area.Top<=4:area.Bottom-mouse.Y<=5);
            bool near=bounds.Contains(mouse) || edge;
            if(near)lastNear=DateTime.UtcNow;
            bool allowed=!controller.LauncherVisible && !(p.DockHideFullscreen && DockNative.Fullscreen(screen.Bounds));
            bool visible=allowed && (!p.DockAutoHide || near || (DateTime.UtcNow-lastNear).TotalMilliseconds<900 || glass.IsMouseOver || stack.Children.OfType<Button>().Any(b=>b.ContextMenu!=null && b.ContextMenu.IsOpen) || (glass.ContextMenu!=null && glass.ContextMenu.IsOpen));
            if(visible && !shown){Show();shown=true;bounds=Drawing.Rectangle.Empty;Position();DockNative.Glass(hwnd,p.DockBlur,p.DockOpacity);}
            else if(!visible && shown){Hide();shown=false;}
            if(shown && p.DockRunning && (DateTime.UtcNow-lastRunningCheck).TotalMilliseconds>=1800){
                lastRunningCheck=DateTime.UtcNow;
                var running=DockNative.RunningExecutables();
                foreach(var pair in indicators){string exe=controller.Executable(pair.Key);pair.Value.Opacity=!String.IsNullOrEmpty(exe) && running.Contains(exe)?1:0;}
            }else if(!shown || !p.DockRunning)foreach(var pair in indicators)pair.Value.Opacity=0;
        }
    }
    internal static class DockNative {
        [StructLayout(LayoutKind.Sequential)] private struct Rect {public int L,T,R,B;}
        [StructLayout(LayoutKind.Sequential)] private struct AccentPolicy {public int State,Flags,Color,Animation;}
        [StructLayout(LayoutKind.Sequential)] private struct Composition {public int Attribute;public IntPtr Data;public int Size;}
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
        [DllImport("user32.dll")] private static extern bool SetWindowCompositionAttribute(IntPtr hwnd,ref Composition value);
        internal static void NoActivate(IntPtr hwnd){SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x08000000|0x80);}
        internal static void Glass(IntPtr hwnd,double blur,double opacity){
            // Windows compositor acrylic is best effort for layered windows; the gradient remains a readable fallback.
            try{
                int alpha=(int)Math.Max(1,Math.Min(255,255*opacity/100));
                var policy=new AccentPolicy{State=blur>1?4:0,Color=unchecked((int)((uint)alpha<<24 | 0x002A2018u))};
                IntPtr mem=Marshal.AllocHGlobal(Marshal.SizeOf(typeof(AccentPolicy)));
                try{Marshal.StructureToPtr(policy,mem,false);var data=new Composition{Attribute=19,Data=mem,Size=Marshal.SizeOf(typeof(AccentPolicy))};SetWindowCompositionAttribute(hwnd,ref data);}
                finally{Marshal.FreeHGlobal(mem);}
            }catch(EntryPointNotFoundException){}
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
