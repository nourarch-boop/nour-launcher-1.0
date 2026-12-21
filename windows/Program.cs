using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

[assembly:System.Reflection.AssemblyTitle("Nour Launcher")]
[assembly:System.Reflection.AssemblyDescription("Full-screen application launcher for Windows")]
[assembly:System.Reflection.AssemblyProduct("Nour Launcher")]
[assembly:System.Reflection.AssemblyVersion("1.1.0.9")]

namespace NourLauncher {
    internal sealed class Host:IDisposable {
        private readonly Menu menu;
        private readonly StartIntegration integration;
        private readonly DockController dock;
        private readonly TaskbarController taskbar;
        private readonly Forms.NotifyIcon tray;
        private readonly Icon icon;
        private readonly Forms.ContextMenuStrip options;
        private readonly Forms.ToolStripMenuItem start,signIn;
        private readonly DispatcherTimer updates;
        private readonly AssemblyName currentBuild=Assembly.GetExecutingAssembly().GetName();
        private readonly string installPath=Assembly.GetExecutingAssembly().Location;
        private DateTime checkedWriteTime;
        private DateTime lastKeyOpen=DateTime.MinValue;
        internal Host() {
            menu=new Menu(Preferences.FilePath);
            taskbar=new TaskbarController();
            integration=new StartIntegration(menu.Window.Dispatcher,delegate{
                lastKeyOpen=DateTime.UtcNow;Toggle();
            },Open,delegate(IntPtr window){
                if((DateTime.UtcNow-lastKeyOpen).TotalMilliseconds<450 && menu.Window.IsVisible){
                    if(menu.IsOpen)Desktop.Focus(menu.Window);
                    return;
                }
                // Native Start dismisses itself when focus moves to our launcher.
                if(menu.Window.IsEnabled)menu.Show(false);
            },ToggleTaskbar,RestoreTaskbar);
            options=new Forms.ContextMenuStrip();
            options.Items.Add("Open Nour Launcher",null,delegate{Open();});
            options.Items.Add("Refresh applications",null,delegate{menu.Refresh(true);});
            options.Items.Add(new Forms.ToolStripSeparator());
            start=new Forms.ToolStripMenuItem("Use Nour for Windows Start"){Checked=menu.Prefs.UseStart,CheckOnClick=true};
            start.Click+=delegate{SetIntegration(start.Checked);};options.Items.Add(start);
            signIn=new Forms.ToolStripMenuItem("Start at sign-in"){CheckOnClick=true};
            signIn.Click+=delegate{SetStartup(signIn.Checked);};options.Items.Add(signIn);
            options.Opening+=delegate{signIn.Checked=Preferences.StartsAtSignIn;};
            options.Items.Add(new Forms.ToolStripSeparator());
            options.Items.Add("Restore Windows taskbar",null,delegate{RestoreTaskbar();});
            options.Items.Add("Exit Nour Launcher",null,delegate{Application.Current.Shutdown();});
            icon=Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location);
            tray=new Forms.NotifyIcon{Text="Nour Launcher "+currentBuild.Version.ToString(4),Icon=icon,ContextMenuStrip=options,Visible=true};
            tray.MouseClick+=delegate(object sender,Forms.MouseEventArgs e){if(e.Button==Forms.MouseButtons.Left) Open();};
            dock=new DockController(menu,Open);
            menu.DesktopSettingsChanged+=ApplyDesktopSettings;
            menu.RestoreTaskbarRequested+=RestoreTaskbar;
            taskbar.RecoveryFailed+=delegate{RestoreTaskbar();tray.ShowBalloonTip(4000,"Windows taskbar restored","The recovery helper stopped; taskbar hiding was disabled.",Forms.ToolTipIcon.Warning);};
            menu.StartupChanged+=SetStartup;
            ApplyDesktopSettings();
            updates=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(3)};
            updates.Tick+=delegate{CheckForUpdate();};updates.Start();
        }
        private void CheckForUpdate(){
            if(!menu.CanRestart)return;
            try {
                DateTime stamp=File.GetLastWriteTimeUtc(installPath);
                if(stamp==checkedWriteTime)return;
                var installed=AssemblyName.GetAssemblyName(installPath);
                if(installed.Name!=currentBuild.Name || installed.Version<=currentBuild.Version){
                    checkedWriteTime=stamp;return;
                }
                var launch=new ProcessStartInfo(installPath,menu.Window.IsVisible?"--handoff":"--handoff --background"){
                    UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(installPath)
                };
                using(var successor=Process.Start(launch)){
                    if(successor==null)return;
                }
                updates.Stop();
                Application.Current.Shutdown();
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(BadImageFormatException){}
             catch(System.ComponentModel.Win32Exception){}
        }
        private void SetStartup(bool value){
            try{Preferences.StartsAtSignIn=value;}catch(Exception ex){MessageBox.Show(ex.Message,"Start at sign-in");}
            signIn.Checked=Preferences.StartsAtSignIn;menu.SyncStartupSetting();
        }
        private void SetIntegration(bool enable){
            menu.Prefs.UseStart=enable;menu.Save();ApplyDesktopSettings();
        }
        private bool appliedHide;
        private void ApplyDesktopSettings(){
            bool hide=menu.Prefs.HideTaskbar;
            try{
                integration.Configure(menu.Prefs.UseStart,hide,menu.Prefs.DoubleWinInterval);
                if(hide!=appliedHide){taskbar.SetHidden(hide);appliedHide=hide;}
            }catch(Exception ex){
                taskbar.SetHidden(false);appliedHide=false;menu.Prefs.HideTaskbar=false;menu.SyncTaskbarSetting();
                try{integration.Configure(menu.Prefs.UseStart,false,menu.Prefs.DoubleWinInterval);}catch{menu.Prefs.UseStart=false;integration.Dispose();}
                tray.ShowBalloonTip(5000,"Windows integration unavailable",ex.Message,Forms.ToolTipIcon.Warning);
            }
            start.Checked=menu.Prefs.UseStart;
            menu.Save();dock.Apply();
        }
        private void ToggleTaskbar(){
            if(!menu.Prefs.HideTaskbar)return;
            try{taskbar.Toggle();dock.Apply();}
            catch(Exception ex){RestoreTaskbar();tray.ShowBalloonTip(5000,"Taskbar visibility unavailable",ex.Message,Forms.ToolTipIcon.Warning);}
        }
        private void RestoreTaskbar(){
            menu.Prefs.HideTaskbar=false;menu.SyncTaskbarSetting();taskbar.SetHidden(false);appliedHide=false;ApplyDesktopSettings();
        }
        private void Toggle(){if(menu.IsOpen) menu.Hide();else Open();}
        internal void Open(){if(menu.Window.IsEnabled)menu.Show(true);}
        public void Dispose(){updates.Stop();taskbar.Dispose();dock.Dispose();integration.Dispose();tray.Visible=false;tray.Dispose();options.Dispose();if(icon!=null)icon.Dispose();menu.Dispose();}
    }
    internal static class Program {
        [STAThread] internal static void Main(string[] args){
            if(TaskbarController.TryRunGuardian(args))return;
            bool background=args.Any(a=>String.Equals(a,"--background",StringComparison.OrdinalIgnoreCase));
            bool handoff=args.Any(a=>String.Equals(a,"--handoff",StringComparison.OrdinalIgnoreCase));
            using(var mutex=new Mutex(false,@"Local\NourLauncher.Windows.1"))
            using(var show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\NourLauncher.Windows.1.Show")){
                bool owner;
                try{owner=mutex.WaitOne(handoff?30000:0);}catch(AbandonedMutexException){owner=true;}
                if(!owner){if(!background)show.Set();return;}
                try {
                    var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                    using(var host=new Host()){
                        var registration=ThreadPool.RegisterWaitForSingleObject(show,delegate{app.Dispatcher.BeginInvoke(new Action(host.Open));},null,Timeout.Infinite,false);
                        string readyName=@"Local\NourLauncher.Windows.1.Ready."+Assembly.GetExecutingAssembly().GetName().Version;
                        using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,readyName)){
                            try {if(!background)host.Open();ready.Set();app.Run();}finally{ready.Reset();registration.Unregister(null);}
                        }
                    }
                }catch(Exception ex){MessageBox.Show(ex.Message,"Nour Launcher",MessageBoxButton.OK,MessageBoxImage.Error);}
                finally{mutex.ReleaseMutex();}
            }
        }
    }
}
