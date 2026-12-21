using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace NourLauncher {
    internal sealed partial class Menu {
        internal Entry DockEntry(DockTask job){
            if(!String.IsNullOrEmpty(job.AppId))return FindEntry(job.AppId);
            if(String.IsNullOrEmpty(job.Executable))return null;
            // Avoid guessing a launch command when several shortcuts share a host.
            var matches=all.Where(e=>DockTask.Equal(e.Executable,job.Executable)).Take(2).ToList();
            return matches.Count==1?matches[0]:null;
        }
    }
    // Window titles and HWNDs are transient. Only the app launch target can become a pin.
    internal sealed class DockTask {
        internal IntPtr Handle;
        internal uint OwnerPid;
        internal string Title, Executable, AppId;
        internal BitmapSource Icon;
        internal bool SameWindow(DockTask other) {
            return other!=null && Handle==other.Handle && OwnerPid==other.OwnerPid;
        }
        internal string AppName {
            get {
                if(!String.IsNullOrEmpty(Executable)) return Path.GetFileNameWithoutExtension(Executable);
                if(!String.IsNullOrEmpty(AppId)) return AppId.Split('!')[0].Split('_')[0];
                return "Application";
            }
        }
        internal static bool Equal(string a,string b) {
            return !String.IsNullOrEmpty(a) && String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
        }
        internal bool Matches(DockItem item,string target) {
            if(Equal(AppId,item.AppId))return true;
            if(!String.IsNullOrEmpty(AppId) && !String.IsNullOrEmpty(item.AppId) &&
                AppId.Contains("!") && item.AppId.Contains("!"))return false;
            return Equal(Executable,target);
        }
        internal DockItem MakePin(Entry entry) {
            if(entry!=null)return DockItem.FromEntry(entry);
            if(!String.IsNullOrEmpty(AppId))
                return new DockItem{AppId=AppId,Executable=Executable,Name=AppName};
            if(String.IsNullOrEmpty(Executable))return null;
            return new DockItem{Path=Executable,Executable=Executable,Name=AppName};
        }
    }

    internal sealed class DockSlot {
        internal DockItem Pin;
        internal DockTask Task;
        internal static List<DockSlot> Arrange(IEnumerable<DockItem> pins,IEnumerable<DockTask> tasks,Func<DockItem,string> path) {
            var slots=new List<DockSlot>();
            var remaining=tasks.ToList();
            foreach(var pin in pins) {
                string exe=path(pin);
                var job=remaining.FirstOrDefault(t=>t.Matches(pin,exe));
                if(job!=null)remaining.Remove(job);
                slots.Add(new DockSlot{Pin=pin,Task=job});
            }
            // A pin represents at most one window. Do not merge other windows of that app.
            foreach(var job in remaining)slots.Add(new DockSlot{Task=job});
            return slots;
        }
    }

    internal static partial class DockNative {
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd,int cmd);
        [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd,StringBuilder value,int capacity);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd,StringBuilder value,int capacity);
        [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent,EnumProc callback,IntPtr data);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd,int attribute,out int value,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr hwnd,uint msg,IntPtr wp,IntPtr lp,uint flags,uint timeout,out IntPtr result);
        [DllImport("user32.dll",EntryPoint="GetClassLongPtrW")] private static extern IntPtr ClassLong64(IntPtr hwnd,int index);
        [DllImport("user32.dll",EntryPoint="GetClassLongW")] private static extern IntPtr ClassLong32(IntPtr hwnd,int index);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access,bool inherit,uint processId);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder path,ref int size);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] private static extern int GetApplicationUserModelId(IntPtr process,ref uint size,StringBuilder name);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        internal static bool IsTask(IntPtr h,uint self,out uint pid,out string kind) {
            kind=null;
            Desktop.GetWindowThreadProcessId(h,out pid);
            if(pid==0 || pid==self || !IsWindowVisible(h) || h==GetShellWindow())return false;
            const int ToolWindow=0x80, AppWindow=0x40000, NoActivateFlag=0x8000000;
            int style=GetWindowLong(h,-20);
            if((style & AppWindow)==0) {
                if((style & (ToolWindow|NoActivateFlag))!=0)return false;
                var owner=GetWindow(h,4);
                // Hidden WPF owners mark floating widgets and other non-taskbar tools.
                if(owner!=IntPtr.Zero)return false;
            }
            int cloak;
            if(DwmGetWindowAttribute(h,14,out cloak,sizeof(int))==0 && cloak!=0)return false;
            var cls=new StringBuilder(256);GetClassName(h,cls,cls.Capacity);kind=cls.ToString();
            switch(kind) {
                case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":case "Progman":case "WorkerW":
                    return false;
                case "XamlExplorerHostIslandWindow":case "Windows.UI.Composition.DesktopWindowContentBridge":
                case "TaskListThumbnailWnd":case "MultitaskingViewFrame":case "NotifyIconOverflowWindow":
                case "Shell_InputSwitchTopLevelWindow":case "tooltips_class32":case "SysShadow":case "#32768":
                    return false;
            }
            return true;
        }
        private static void ReadApp(uint pid,DockTask job) {
            var process=OpenProcess(0x1000,false,pid);
            if(process==IntPtr.Zero)return;
            try {
                var buf=new StringBuilder(2048);int n=buf.Capacity;
                if(QueryFullProcessImageName(process,0,buf,ref n))job.Executable=buf.ToString();
                var id=new StringBuilder(512);uint length=(uint)id.Capacity;
                if(GetApplicationUserModelId(process,ref length,id)==0 && id.Length>0 && id.ToString().Contains("!"))
                    job.AppId=id.ToString();
            }finally{CloseHandle(process);}
        }
        private static void ReadIdentity(DockTask job,string kind) {
            ReadApp(job.OwnerPid,job);
            if(kind=="ApplicationFrameWindow" || DockTask.Equal(Path.GetFileName(job.Executable),"ApplicationFrameHost.exe")){
                // Frame host itself cannot be used to reopen a particular Store app.
                var childApp=new DockTask();
                EnumChildWindows(job.Handle,delegate(IntPtr child,IntPtr unused){
                    uint pid;Desktop.GetWindowThreadProcessId(child,out pid);
                    if(pid==0 || pid==job.OwnerPid)return true;
                    ReadApp(pid,childApp);return String.IsNullOrEmpty(childApp.AppId);
                },IntPtr.Zero);
                job.Executable=childApp.Executable;
                if(childApp.AppId!=null)job.AppId=childApp.AppId;
            }
        }
        private static BitmapSource ReadIcon(IntPtr h) {
            try {
                IntPtr icon;
                // WM_GETICON is bounded and is never sent on the launcher's UI thread.
                if(SendMessageTimeout(h,0x7f,new IntPtr(1),IntPtr.Zero,0x23,60,out icon)==IntPtr.Zero)
                    icon=IntPtr.Zero;
                if(icon==IntPtr.Zero)icon=IntPtr.Size==8?ClassLong64(h,-14):ClassLong32(h,-14);
                if(icon==IntPtr.Zero)SendMessageTimeout(h,0x7f,new IntPtr(2),IntPtr.Zero,0x23,40,out icon);
                if(icon!=IntPtr.Zero) {
                    var image=Imaging.CreateBitmapSourceFromHIcon(icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                    image.Freeze();return image;
                }
            }catch(ArgumentException){}catch(COMException){}catch(InvalidOperationException){}
            return null;
        }
        internal static List<DockTask> Snapshot(List<DockTask> previous) {
            uint self;using(var p=Process.GetCurrentProcess())self=(uint)p.Id;
            var byHandle=new Dictionary<IntPtr,DockTask>();
            var discovered=new List<DockTask>();
            // Keep the enumeration callback short. Read foreign icons after enumeration.
            EnumWindows(delegate(IntPtr h,IntPtr ignored) {
                uint pid;string kind;
                if(!IsTask(h,self,out pid,out kind))return true;
                var name=new StringBuilder(1024);GetWindowText(h,name,name.Capacity);
                if(name.Length==0 && (GetWindowLong(h,-20)&0x40000)==0 && (GetWindowLong(h,-16)&0xC00000)==0)return true;
                var current=new DockTask{Handle=h,OwnerPid=pid,Title=name.ToString()};
                var old=previous.FirstOrDefault(t=>t.SameWindow(current));
                if(old!=null && (old.AppId!=null || old.Executable!=null) && (kind!="ApplicationFrameWindow" || old.Title==current.Title)){
                    current.Executable=old.Executable;current.AppId=old.AppId;current.Icon=old.Icon;
                }else ReadIdentity(current,kind);
                if(String.IsNullOrWhiteSpace(current.Title))current.Title=current.AppName;
                if(!byHandle.ContainsKey(h)){byHandle.Add(h,current);discovered.Add(current);}
                return true;
            },IntPtr.Zero);
            // Changes in foreground order must not move icons under the pointer.
            var ordered=new List<DockTask>();
            foreach(var old in previous) {
                DockTask current;
                if(byHandle.TryGetValue(old.Handle,out current) && old.SameWindow(current)) {
                    ordered.Add(current);byHandle.Remove(old.Handle);
                }
            }
            foreach(var current in discovered)if(byHandle.ContainsKey(current.Handle)){
                current.Icon=ReadIcon(current.Handle);ordered.Add(current);
            }
            return ordered;
        }
        internal static void SwitchTo(DockTask job) {
            uint pid;Desktop.GetWindowThreadProcessId(job.Handle,out pid);
            if(pid!=job.OwnerPid || !IsWindowVisible(job.Handle))return;
            var h=job.Handle;
            if(!IsWindowEnabled(h)){
                var popup=GetLastActivePopup(h);
                if(popup!=IntPtr.Zero && IsWindowVisible(popup))h=popup;
            }
            Activate(h);
        }
    }
}
