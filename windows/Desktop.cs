using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml.Serialization;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace NourLauncher {
    public sealed class Preferences {
        public List<string> Favorites = new List<string>();
        public List<string> Recent = new List<string>();
        public List<string> Hidden = new List<string>();
        public NewAppTracker NewApps = new NewAppTracker();
        internal const string DefaultColor="#0E1722";
        public string BackgroundColor=DefaultColor;
        public double Transparency=30, Blur=25, IconSize=100, LeftWidth=262, RightWidth=254, RecentHeight=132;
        public bool ListMode=false, UseStart=true;
        public bool ShowCategories=true, ShowOverview=true, ShowFavorites=true, ShowNames=true, ShowSearch=true, GroupFolders=false;
        public double GridSpacingX=0, GridSpacingY=0;
        public bool DockEnabled=false, DockTopmost=true, DockAutoHide=false, DockMagnify=true, DockRunning=true, DockHideFullscreen=true, DockShowLauncher=true;
        public string DockPosition="Bottom", DockMonitor="Primary";
        public double DockIconSize=46, DockSpacing=8, DockPadding=10, DockRadius=22, DockOpacity=70, DockBlur=100, DockAnimation=120;
        public List<DockItem> DockItems=new List<DockItem>();
        public bool DockRoundEnds=true;
        public bool MagicMotion=true;
        public double MotionDuration=440;
        public bool DockStack=true, DockStatus=true;
        public bool IconTiles=true;
        public string DockStackSource="Recent apps";
        public int DockStackCount=6;
        public bool HideTaskbar=false;
        public int DoubleWinInterval=350;
        internal static string FilePath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Nour Launcher","settings.xml"); } }
        internal static Preferences Read(string path) {
            try { using(var file=File.OpenRead(path)) return (Preferences)new XmlSerializer(typeof(Preferences)).Deserialize(file); }
            catch (FileNotFoundException) { return new Preferences(); }
            catch (DirectoryNotFoundException) { return new Preferences(); }
            catch (InvalidOperationException) { return new Preferences(); }
            catch (IOException) { return new Preferences(); }
            catch (UnauthorizedAccessException) { return new Preferences(); }
        }
        internal void Save(string path) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp=path+".tmp";
            using(var file=File.Create(temp)) new XmlSerializer(typeof(Preferences)).Serialize(file,this);
            if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
        }
        internal const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        internal static bool StartsAtSignIn {
            get { using(var key=Registry.CurrentUser.OpenSubKey(RunKey)) return key!=null && String.Equals(key.GetValue("Nour Launcher") as string,StartupCommand,StringComparison.OrdinalIgnoreCase); }
            set { using(var key=Registry.CurrentUser.CreateSubKey(RunKey)) { if(value) key.SetValue("Nour Launcher",StartupCommand); else key.DeleteValue("Nour Launcher",false); } }
        }
        private static string StartupCommand {get{return "\""+System.Reflection.Assembly.GetExecutingAssembly().Location+"\" --background";}}
    }

    internal static class Desktop {
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a,uint b,bool attach);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] internal static extern bool LockWorkStation();
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor,int type,out uint x,out uint y);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Drawing.Point point,uint flags);
        internal static void Focus(Window window) {
            var handle=new WindowInteropHelper(window).Handle;
            uint pid; uint foreground=GetWindowThreadProcessId(GetForegroundWindow(),out pid), current=GetCurrentThreadId();
            bool attached=foreground!=0 && foreground!=current && AttachThreadInput(current,foreground,true);
            try { SetForegroundWindow(handle); window.Activate(); } finally { if(attached) AttachThreadInput(current,foreground,false); }
        }
        internal static double Scale(Drawing.Rectangle rect) {
            uint x,y;
            return GetDpiForMonitor(MonitorFromPoint(new Drawing.Point(rect.Left+1,rect.Top+1),2),0,out x,out y)==0 ? x/96.0 : 1;
        }
        internal static BitmapSource Backdrop(Drawing.Rectangle area) {
            using(var bmp=new Drawing.Bitmap(area.Width,area.Height,System.Drawing.Imaging.PixelFormat.Format24bppRgb)) {
                using(var g=Drawing.Graphics.FromImage(bmp)) g.CopyFromScreen(area.Location,Drawing.Point.Empty,area.Size);
                // A half-resolution image gives smooth glass with less GPU memory on large monitors.
                int width=Math.Min(1600,area.Width);
                using(var small=new Drawing.Bitmap(bmp,new Drawing.Size(width,Math.Max(1,width*area.Height/area.Width)))) {
                    var data=small.LockBits(new Drawing.Rectangle(0,0,small.Width,small.Height),Drawing.Imaging.ImageLockMode.ReadOnly,Drawing.Imaging.PixelFormat.Format24bppRgb);
                    try {
                        var source=BitmapSource.Create(small.Width,small.Height,96,96,System.Windows.Media.PixelFormats.Bgr24,null,data.Scan0,data.Stride*small.Height,data.Stride);
                        source.Freeze();return source;
                    } finally {small.UnlockBits(data);}
                }
            }
        }
        internal static BitmapSource Wallpaper() {
            try {
                string path=Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop","WallPaper",null) as string;
                if(String.IsNullOrEmpty(path) || !File.Exists(path))return null;
                using(var stream=File.OpenRead(path)){
                    var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
                    image.DecodePixelWidth=1200;image.StreamSource=stream;image.EndInit();image.Freeze();return image;
                }
            }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}catch(NotSupportedException){return null;}
        }
    }

    // Tap Win to toggle. Win combinations go to Windows intact. No key text is collected.
    // A foreground notification also handles taskbar and accessibility invocations of native Start.
    internal sealed class StartIntegration : IDisposable {
        private readonly Action toggle;
        private readonly Action taskbarToggle,taskbarRestore;
        private readonly DispatcherTimer singleTap;
        private readonly WinTapDetector tapDetector=new WinTapDetector();
        private readonly Stopwatch clock=Stopwatch.StartNew();
        private volatile bool replaceStart=true,doubleWin;
        private volatile int doubleInterval=350;
        private readonly Action openFromTaskbar;
        private readonly Action<IntPtr> nativeStart;
        private readonly Dispatcher dispatcher;
        private readonly KeyProc keyCallback;
        private readonly KeyProc mouseCallback;
        private readonly EventProc eventCallback;
        private static readonly UIntPtr OwnInput=new UIntPtr(0x4E4F5552u);
        private IntPtr keyHook,eventHook,mouseHook,pressedStart;
        private Thread inputThread;
        private Dispatcher inputQueue;
        private int generation;
        private int held;
        private bool chord;
        private delegate IntPtr KeyProc(int code,IntPtr message,IntPtr data);
        private delegate void EventProc(IntPtr hook,uint type,IntPtr window,int obj,int child,uint thread,uint time);
        [StructLayout(LayoutKind.Sequential)] private struct KeyData {public uint key,scan,flags,time;public UIntPtr extra;}
        [StructLayout(LayoutKind.Sequential)] private struct Input {public uint type; public InputUnion data;}
        [StructLayout(LayoutKind.Explicit)] private struct InputUnion {
            [FieldOffset(0)]public KeyboardInput key;
            [FieldOffset(0)]public MouseInput mouse;
        }
        [StructLayout(LayoutKind.Sequential)] private struct KeyboardInput {public ushort key,scan;public uint flags,time;public UIntPtr extra;}
        [StructLayout(LayoutKind.Sequential)] private struct MouseInput {public int x,y;public uint data,flags,time;public UIntPtr extra;}
        [DllImport("user32.dll",SetLastError=true)] private static extern IntPtr SetWindowsHookEx(int id,KeyProc callback,IntPtr module,uint thread);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook,int code,IntPtr msg,IntPtr data);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern uint SendInput(uint count,Input[] input,int size);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,EventProc cb,uint pid,uint tid,uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint rights,bool inherit,uint pid);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder path,ref int length);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        internal StartIntegration(Dispatcher dispatcher,Action toggle,Action openFromTaskbar,Action<IntPtr> nativeStart,Action taskbarToggle,Action taskbarRestore) {
            this.dispatcher=dispatcher;this.toggle=toggle;this.openFromTaskbar=openFromTaskbar;this.nativeStart=nativeStart;this.taskbarToggle=taskbarToggle;this.taskbarRestore=taskbarRestore;
            singleTap=new DispatcherTimer(DispatcherPriority.Input,dispatcher);
            singleTap.Tick+=delegate{singleTap.Stop();if(replaceStart)toggle();};
            keyCallback=OnKey;mouseCallback=OnMouse;eventCallback=OnForeground;
        }
        internal void Configure(bool replace,bool useDouble,int interval){
            replaceStart=replace;doubleWin=useDouble;doubleInterval=Math.Max(200,Math.Min(650,interval));
            if(!replace || !useDouble)singleTap.Stop();
            if(inputThread!=null)inputQueue.BeginInvoke(new Action(tapDetector.Reset));
            if(replace || useDouble)Enable();else Dispose();
        }
        internal void Enable() {
            if(inputThread!=null)return;
            Exception failure=null;
            using(var ready=new ManualResetEvent(false)){
                inputThread=new Thread(delegate(){
                    try {
                        try {
                            inputQueue=Dispatcher.CurrentDispatcher;
                            IntPtr module=GetModuleHandle(null);
                            keyHook=SetWindowsHookEx(13,keyCallback,module,0);
                            if(keyHook==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                            mouseHook=SetWindowsHookEx(14,mouseCallback,module,0);
                            if(mouseHook==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                            eventHook=SetWinEventHook(3,3,IntPtr.Zero,eventCallback,0,0,2);
                            if(eventHook==IntPtr.Zero)throw new InvalidOperationException("Windows could not register Start menu activation.");
                        }catch(Exception ex){failure=ex;}finally{ready.Set();}
                        // Input hooks must keep pumping while the UI is opening or rendering.
                        if(failure==null)Dispatcher.Run();
                    }finally{
                        if(mouseHook!=IntPtr.Zero)UnhookWindowsHookEx(mouseHook);
                        if(keyHook!=IntPtr.Zero)UnhookWindowsHookEx(keyHook);
                        if(eventHook!=IntPtr.Zero)UnhookWinEvent(eventHook);
                        keyHook=mouseHook=eventHook=pressedStart=IntPtr.Zero;held=0;chord=false;
                    }
                }){IsBackground=true,Name="Nour Start input"};
                inputThread.Start();ready.WaitOne();
            }
            if(failure!=null){inputThread.Join();inputThread=null;inputQueue=null;throw failure;}
        }
        private void Post(Action action){
            int active=Volatile.Read(ref generation);
            dispatcher.BeginInvoke(new Action(delegate{if(inputThread!=null && generation==active)action();}));
        }
        private IntPtr OnMouse(int code,IntPtr message,IntPtr data){
            const int leftDown=0x0201,leftUp=0x0202;
            int msg=message.ToInt32();
            if(replaceStart && code>=0 && (msg==leftDown || (msg==leftUp && pressedStart!=IntPtr.Zero))){
                // MSLLHOOKSTRUCT starts with a screen-coordinate POINT.
                var point=new Drawing.Point(Marshal.ReadInt32(data),Marshal.ReadInt32(data,4));
                IntPtr button=TaskbarStartButton.At(point);
                if(msg==leftDown){
                    pressedStart=button;
                    if(button!=IntPtr.Zero)return new IntPtr(1);
                }else{
                    bool clicked=button==pressedStart;pressedStart=IntPtr.Zero;
                    if(clicked)Post(openFromTaskbar);
                    // The matching down was consumed, including for a drag off the button.
                    return new IntPtr(1);
                }
            }
            return CallNextHookEx(IntPtr.Zero,code,message,data);
        }
        internal static bool IsNativeStart(IntPtr hwnd) {
            if(hwnd==IntPtr.Zero) return false;
            uint pid;Desktop.GetWindowThreadProcessId(hwnd,out pid);
            var handle=OpenProcess(0x1000,false,pid);
            if(handle==IntPtr.Zero)return false;
            try {
                int length=1024;var path=new StringBuilder(length);
                return QueryFullProcessImageName(handle,0,path,ref length) &&
                    String.Equals(Path.GetFileName(path.ToString()),"StartMenuExperienceHost.exe",StringComparison.OrdinalIgnoreCase);
            } finally {CloseHandle(handle);}
        }
        private void OnForeground(IntPtr hook,uint type,IntPtr window,int obj,int child,uint thread,uint time) {
            if(!replaceStart || window==IntPtr.Zero || eventHook==IntPtr.Zero) return;
            Post(delegate {
                if(replaceStart && eventHook!=IntPtr.Zero && window==Desktop.GetForegroundWindow() && IsNativeStart(window)) nativeStart(window);
            });
        }
        private static Input Key(int code,uint flags) {
            var input=new Input {type=1}; input.data.key=new KeyboardInput{key=(ushort)code,flags=flags,extra=OwnInput}; return input;
        }
        private IntPtr OnKey(int code,IntPtr msg,IntPtr ptr) {
            if(code>=0) {
                var data=(KeyData)Marshal.PtrToStructure(ptr,typeof(KeyData));
                int vk=(int)data.key; bool win=vk==0x5b || vk==0x5c;
                bool down=msg.ToInt64()==0x100 || msg.ToInt64()==0x104;
                if(data.extra==OwnInput || (data.flags&0x10)!=0)return CallNextHookEx(IntPtr.Zero,code,msg,ptr);
                if(doubleWin && down && vk==0x54 && GetAsyncKeyState(16)<0 && GetAsyncKeyState(17)<0 && GetAsyncKeyState(18)<0)Post(taskbarRestore);
                if(win) {
                    if(down && held==0) {
                        held=vk;
                        chord=GetAsyncKeyState(16)<0 || GetAsyncKeyState(17)<0 || GetAsyncKeyState(18)<0;
                    } else if(down && held!=vk) chord=true;
                    else if(!down && held==vk) {
                        held=0;
                        if(!chord) {
                            bool consumed=false;
                            if(replaceStart){
                                // Preserve Win chords; only mask the modifier-alone Start action.
                                var inputs=new[]{Key(0xE8,0),Key(0xE8,2),Key(vk,3)};
                                consumed=SendInput(3,inputs,Marshal.SizeOf(typeof(Input)))==3;
                            }
                            if(doubleWin){
                                bool second=tapDetector.Tap(clock.ElapsedMilliseconds,doubleInterval);
                                if(second)Post(delegate{singleTap.Stop();taskbarToggle();});
                                else if(consumed)Post(delegate{singleTap.Stop();singleTap.Interval=TimeSpan.FromMilliseconds(doubleInterval);singleTap.Start();});
                            }else if(consumed)Post(toggle);
                            if(consumed)return new IntPtr(1);
                        }
                    }
                } else if(!win && down){
                    if(held!=0)chord=true;
                    if(doubleWin){tapDetector.Reset();if(held!=0)Post(delegate{singleTap.Stop();});}
                }
            }
            return CallNextHookEx(IntPtr.Zero,code,msg,ptr);
        }
        public void Dispose() {
            singleTap.Stop();
            if(inputThread==null)return;
            Interlocked.Increment(ref generation);
            inputQueue.BeginInvokeShutdown(DispatcherPriority.Send);
            inputThread.Join();inputThread=null;inputQueue=null;
        }
    }
}
