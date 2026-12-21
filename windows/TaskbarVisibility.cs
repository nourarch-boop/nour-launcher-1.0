using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace NourLauncher {
    internal static class TaskbarNative {
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string name,string title);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd,int command);
        internal static bool Hidden;
        internal static bool IsHidden(){return Hidden;}
        internal static IEnumerable<IntPtr> Windows(){
            foreach(string name in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
                IntPtr hwnd=IntPtr.Zero;
                while((hwnd=FindWindowEx(IntPtr.Zero,hwnd,name,null))!=IntPtr.Zero)yield return hwnd;
            }
        }
        internal static bool Visible(IntPtr hwnd){return IsWindowVisible(hwnd);}
        internal static void Hide(IntPtr hwnd){ShowWindowAsync(hwnd,0);}
        internal static void Restore(IntPtr hwnd){ShowWindowAsync(hwnd,4);}
        internal static string Identity(IntPtr hwnd){
            uint pid;Desktop.GetWindowThreadProcessId(hwnd,out pid);
            return hwnd.ToInt64().ToString(CultureInfo.InvariantCulture)+":"+pid.ToString(CultureInfo.InvariantCulture);
        }
        internal static void Recover(string journal){
            try{
                if(!File.Exists(journal))return;
                var identities=new HashSet<string>(File.ReadAllLines(journal),StringComparer.Ordinal);
                foreach(var hwnd in Windows())if(identities.Contains(Identity(hwnd)))Restore(hwnd);
                File.Delete(journal);
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    // Guardian uses a unique journal per process and restores only Explorer HWNDs
    // recorded as visible before this launcher hid them. No permanent shell changes.
    internal sealed class TaskbarController:IDisposable {
        private readonly DispatcherTimer timer;
        private readonly string journal;
        private readonly HashSet<string> hidden=new HashSet<string>(StringComparer.Ordinal);
        private Process guardian;
        private bool requested;
        internal event Action RecoveryFailed;
        internal bool IsRequested {get{return requested;}}
        internal TaskbarController(){
            journal=Path.Combine(Path.GetDirectoryName(Preferences.FilePath),"taskbar-"+Guid.NewGuid().ToString("N")+".restore");
            timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(750)};
            timer.Tick+=delegate{
                if(!requested)return;
                try{if(guardian==null || guardian.HasExited)throw new InvalidOperationException("Taskbar recovery stopped.");else Enforce();}
                catch(Exception){SetHidden(false);if(RecoveryFailed!=null)RecoveryFailed();}
            };
        }
        internal void SetHidden(bool hide){
            if(hide==requested)return;
            if(!hide){
                requested=false;timer.Stop();TaskbarNative.Hidden=false;
                foreach(var hwnd in TaskbarNative.Windows())if(hidden.Contains(TaskbarNative.Identity(hwnd)))TaskbarNative.Restore(hwnd);
                TaskbarNative.Recover(journal);hidden.Clear();return;
            }
            EnsureGuardian();requested=true;TaskbarNative.Hidden=true;
            try{Enforce();timer.Start();}catch{SetHidden(false);throw;}
        }
        internal void Toggle(){SetHidden(!requested);}
        private void EnsureGuardian(){
            if(guardian!=null && !guardian.HasExited)return;
            if(guardian!=null)guardian.Dispose();
            Directory.CreateDirectory(Path.GetDirectoryName(journal));
            string readyName=@"Local\NourLauncher.Taskbar."+Guid.NewGuid().ToString("N");
            using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,readyName))
            using(var self=Process.GetCurrentProcess()){
                string args="--taskbar-guardian "+self.Id+" "+self.StartTime.ToUniversalTime().Ticks+" \""+journal+"\" \""+readyName+"\"";
                guardian=Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location,args){UseShellExecute=false,CreateNoWindow=true});
                if(guardian==null || !ready.WaitOne(4000) || guardian.HasExited)
                    throw new InvalidOperationException("Taskbar recovery could not start; the Windows taskbar was not changed.");
            }
        }
        private void Enforce(){
            var visible=TaskbarNative.Windows().Where(TaskbarNative.Visible).ToArray();
            if(visible.Length==0)return;
            // Record original visibility to disk before hiding, so a crash at any point is recoverable.
            foreach(var hwnd in visible)hidden.Add(TaskbarNative.Identity(hwnd));
            string temp=journal+".tmp";File.WriteAllLines(temp,hidden.ToArray());
            if(File.Exists(journal))File.Replace(temp,journal,null);else File.Move(temp,journal);
            foreach(var hwnd in visible)TaskbarNative.Hide(hwnd);
        }
        internal static bool TryRunGuardian(string[] args){
            if(args.Length!=5 || args[0]!="--taskbar-guardian")return false;
            int pid;long ticks;
            if(!Int32.TryParse(args[1],out pid) || !Int64.TryParse(args[2],out ticks))return true;
            string journal=args[3];
            // Only accept a journal under Nour's own settings directory.
            try{
                string root=Path.GetDirectoryName(Preferences.FilePath);
                if(!String.Equals(Path.GetDirectoryName(Path.GetFullPath(journal)),root,StringComparison.OrdinalIgnoreCase) ||
                    !Path.GetFileName(journal).StartsWith("taskbar-",StringComparison.Ordinal) || Path.GetExtension(journal)!=".restore")return true;
                using(var parent=Process.GetProcessById(pid)){
                    if(parent.StartTime.ToUniversalTime().Ticks!=ticks)return true;
                    using(var ready=EventWaitHandle.OpenExisting(args[4]))ready.Set();
                    parent.WaitForExit();
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}catch(WaitHandleCannotBeOpenedException){}
            TaskbarNative.Recover(journal);return true;
        }
        public void Dispose(){
            SetHidden(false);
            if(guardian!=null){guardian.Dispose();guardian=null;}
        }
    }
    internal sealed class WinTapDetector {
        private long last=-1;
        internal bool Tap(long time,int interval){
            if(last>=0 && time>=last && time-last<=interval){last=-1;return true;}
            last=time;return false;
        }
        internal void Reset(){last=-1;}
    }
}
