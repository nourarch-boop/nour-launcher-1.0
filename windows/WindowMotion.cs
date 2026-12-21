using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace NourLauncher {
    internal enum WindowCommand { Switch, Toggle, Minimize, Maximize, Restore }
    // Minimize and restore from the dock with a genie effect drawn on the GPU.
    // Windows animates its own windows whenever they change state, and it ignores requests
    // from other apps to skip that. Hiding a window first and then changing its state does
    // not animate, so the dock does that while its overlay covers the window. Only one
    // motion is ever on screen, and the overlay leaves only once the real window is in place.
    // A window minimized from its own title bar, by keyboard or by the app gets the same
    // motion: Windows announces a minimize about 40 ms before its own animation starts to move.
    // Within that time a still picture of the window covers it, and hiding the window under
    // the picture ends the native animation before it shows.
    // Maximize and size restore keep Windows' own animation; nothing is drawn over it.
    internal sealed class WindowMotion : IDisposable {
        private readonly DockController dock;
        private readonly Dispatcher ui;
        private readonly DispatcherTimer deadline;
        private GenieOverlay overlay;
        private WindowCapture capture;
        private GenieJob current;
        private bool disposed,enabled,unavailable;
        // A window hidden before it minimizes loses the image Windows keeps of it, so the
        // image from the minimize stays on the GPU until that window is restored.
        private sealed class Kept {internal string Key;internal WindowImage Image;internal Rectangle Normal;internal RectangleF Window;internal bool Maximized;internal long Order;}
        // Where recently used windows are. A minimized window no longer knows its position when
        // it was snapped to a side of the screen, and Windows reports a minimize only afterwards.
        private sealed class Seen {internal Rectangle Frame,Normal;internal Stopwatch Active;}
        private readonly System.Collections.Generic.Dictionary<IntPtr,Seen> seen=new System.Collections.Generic.Dictionary<IntPtr,Seen>();
        private readonly DispatcherTimer watch,idle;
        private readonly System.Collections.Generic.List<IntPtr> hooks=new System.Collections.Generic.List<IntPtr>();
        private readonly EventProc notice;
        private WindowCover cover;
        // The window whose minimize the dock has just started or taken over.
        private IntPtr commanded;private Stopwatch since=Stopwatch.StartNew();
        private delegate void EventProc(IntPtr hook,uint kind,IntPtr hwnd,int obj,int child,uint thread,uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first,uint last,IntPtr module,EventProc proc,uint process,uint thread,uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        private readonly System.Collections.Generic.Dictionary<IntPtr,Kept> kept=new System.Collections.Generic.Dictionary<IntPtr,Kept>();
        private long serial;
        private const int KeptLimit=8;
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        internal int Started {get;private set;}
        internal bool Playing {get{return current!=null;}}
        internal string LastError {get;private set;}
        internal GenieJob LastJob {get;private set;}
        internal double LastCaptureMilliseconds {get{return capture==null?0:capture.LastMilliseconds;}}
        internal string Renderer {get{return overlay==null?null:overlay.Renderer;}}
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsZoomed(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd,int mode);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int Style(IntPtr hwnd,int index);
        [StructLayout(LayoutKind.Sequential)] struct Box{internal int L,T,R,B;internal Rectangle Area{get{return Rectangle.FromLTRB(L,T,R,B);}}}
        [StructLayout(LayoutKind.Sequential)] struct Placement {
            public int Length,Flags,Show; public Point Min,Max; public Box Normal;
        }
        [DllImport("user32.dll")] static extern bool GetWindowPlacement(IntPtr hwnd,ref Placement value);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Box area);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int which,out Box area,int bytes);
        [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr hwnd,out uint key,out byte alpha,out uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr hwnd,out uint affinity);
        internal WindowMotion(DockController dock){
            this.dock=dock;ui=Dispatcher.CurrentDispatcher;
            deadline=new DispatcherTimer(DispatcherPriority.Normal);
            deadline.Tick+=delegate{Finish();};
            notice=Notice;
            watch=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(150)};
            watch.Tick+=delegate{Look(Desktop.GetForegroundWindow());};
            idle=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(12)};
            idle.Tick+=delegate{idle.Stop();if(current==null && capture!=null)capture.Trim();};
        }
        internal void Configure(){
            bool on=!disposed && !unavailable && dock.Prefs.DockEnabled && dock.Prefs.MagicMotion && System.Windows.SystemParameters.ClientAreaAnimation;
            if(on && overlay==null){
                overlay=new GenieOverlay(ui);
                if(overlay.Start()){
                    capture=new WindowCapture();capture.Prepare();
                    cover=new WindowCover();cover.Prepare();
                    // Foreground changes, finished moves, and minimize start and end. These are
                    // notifications only: no code is loaded into another app.
                    foreach(var kind in new uint[]{0x03,0x0B,0x16,0x17}){
                        var hook=SetWinEventHook(kind,kind,IntPtr.Zero,notice,0,0,2);
                        if(hook!=IntPtr.Zero)hooks.Add(hook);
                    }
                    watch.Start();
                }
                else{
                    // No transparent OpenGL surface: keep the native behaviour for this session.
                    LastError=overlay.Error;unavailable=true;overlay.Dispose();overlay=null;on=false;
                }
            }
            enabled=on;
            if(!on){Finish();Release();}
        }
        private void Release(){
            watch.Stop();idle.Stop();
            foreach(var hook in hooks)UnhookWinEvent(hook);
            hooks.Clear();seen.Clear();kept.Clear();
            if(cover!=null){cover.Dispose();cover=null;}
            if(capture!=null){capture.Dispose();capture=null;}
            if(overlay!=null){overlay.Dispose();overlay=null;}
        }
        private static bool Valid(DockTask task){return Owned(task) && IsWindowVisible(task.Handle);}
        // Still the same window, visible or not.
        private static bool Owned(DockTask task){
            uint pid;Desktop.GetWindowThreadProcessId(task.Handle,out pid);
            return pid!=0 && pid==task.OwnerPid;
        }
        internal static bool CanMinimize(IntPtr h){return (Style(h,-16)&0x20000)!=0 && IsWindowEnabled(h);}
        internal static bool CanMaximize(IntPtr h){return (Style(h,-16)&0x10000)!=0 && IsWindowEnabled(h);}
        private static Rectangle Normal(IntPtr hwnd,out bool maximized){
            var p=new Placement{Length=Marshal.SizeOf(typeof(Placement))};
            maximized=false;
            if(!GetWindowPlacement(hwnd,ref p))return Rectangle.Empty;
            maximized=(p.Flags&2)!=0;
            // Placement uses workspace coordinates: offset by the taskbar area.
            var a=p.Normal.Area;var screen=Forms.Screen.FromRectangle(a);
            a.Offset(screen.WorkingArea.Left-screen.Bounds.Left,screen.WorkingArea.Top-screen.Bounds.Top);
            return a;
        }
        private static RectangleF? Visible(IntPtr hwnd){
            if(IsIconic(hwnd) || !IsWindowVisible(hwnd))return null;
            Box b;
            if(DwmGetWindowAttribute(hwnd,9,out b,16)!=0)return null;
            var r=b.Area;
            return r.Width>0 && r.Height>0?(RectangleF?)new RectangleF(r.X,r.Y,r.Width,r.Height):null;
        }
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        // Windows does not animate a window that is hidden when its state changes. Hiding it
        // with SetWindowPos, unlike ShowWindow, sends no WM_SHOWWINDOW, which nothing would
        // ever balance: apps that track their visibility from it (WinForms, for one) would
        // go on believing they are hidden.
        // HIDEWINDOW | NOSIZE | NOMOVE | NOZORDER | NOACTIVATE | NOOWNERZORDER | ASYNCWINDOWPOS
        private static void Conceal(IntPtr h){SetWindowPos(h,IntPtr.Zero,0,0,0,0,0x80|0x1|0x2|0x4|0x10|0x200|0x4000);}

        // Minimizes a hidden window. If it is still the one in use, the next one takes over.
        private static void Shrink(IntPtr h){ShowWindowAsync(h,Desktop.GetForegroundWindow()==h?6:7);}

        internal void Execute(DockTask task,WindowCommand command){
            if(disposed || !Valid(task))return;
            var h=task.Handle;bool small=IsIconic(h);
            if(command==WindowCommand.Toggle)command=!small && Desktop.GetForegroundWindow()==h && CanMinimize(h)?WindowCommand.Minimize:WindowCommand.Switch;
            if((command==WindowCommand.Switch && !small) || !IsWindowEnabled(h)){Finish();DockNative.SwitchTo(task);return;}
            Finish();
            switch(command){
                case WindowCommand.Minimize:
                    if(small || !CanMinimize(h))return;
                    commanded=h;since.Restart();
                    if(!Minimize(task))ShowWindowAsync(h,6);
                    return;
                case WindowCommand.Switch:
                    commanded=IntPtr.Zero;
                    if(!Restore(task)){ShowWindowAsync(h,9);SetForegroundWindow(h);}
                    return;
                case WindowCommand.Maximize:
                    if(!CanMaximize(h))return;
                    ShowWindowAsync(h,3);SetForegroundWindow(h);
                    return;
                default:
                    ShowWindowAsync(h,9);SetForegroundWindow(h);
                    return;
            }
        }
        private bool Ready(DockTask task){
            uint affinity;
            // Windows that exclude themselves from capture keep the native behaviour.
            return enabled && overlay!=null && capture!=null && !dock.LauncherVisible &&
                !(GetWindowDisplayAffinity(task.Handle,out affinity) && affinity!=0) && Reachable(task.Handle);
        }
        // Windows refuses changes to a window that runs with more rights, as Task Manager
        // does. This asks for no change at all: NOSIZE | NOMOVE | NOZORDER | NOACTIVATE |
        // NOOWNERZORDER | NOSENDCHANGING | ASYNCWINDOWPOS
        private static bool Reachable(IntPtr h){return SetWindowPos(h,IntPtr.Zero,0,0,0,0,0x1|0x2|0x4|0x10|0x200|0x400|0x4000);}
        private bool Minimize(DockTask task){
            if(!Ready(task))return false;
            var h=task.Handle;Box frame;
            if(!GetWindowRect(h,out frame))return false;
            var image=capture.Capture(h);
            if(image==null){LastError=capture.LastError;return false;}
            var window=Place(image,Covering(h,frame.Area,image.Source));
            WindowCapture.RoundCorners(image,CornerRadius(h,IsZoomed(h),Rectangle.Round(window)));
            Rectangle tile;bool unused;
            if(!dock.GetDestination(task,Rectangle.Round(window),out tile))return false;
            return Pour(h,image,window,tile,IsZoomed(h),Normal(h,out unused),delegate{if(Valid(task)){Conceal(h);Shrink(h);}});
        }
        private bool Pour(IntPtr h,WindowImage image,RectangleF window,Rectangle tile,bool maximized,Rectangle normal,Action covered){
            var entry=new Kept{Key=h.ToInt64().ToString("X")+"#"+(++serial),Image=image,Normal=normal,Window=window,Maximized=maximized,Order=serial};
            var job=new GenieJob{Handle=h,Image=image,Window=window,Tile=Genie.Fit(window,tile),Minimize=true,Key=entry.Key,Keep=true,Covered=covered};
            if(!Play(job,tile))return false;
            Keep(h,entry);
            return true;
        }
        // Remember where the window in use is while it is still open.
        private void Look(IntPtr h){
            if(h==IntPtr.Zero || !enabled)return;
            var frame=Visible(h);
            if(!frame.HasValue)return;
            bool unused;Seen place;
            if(!seen.TryGetValue(h,out place)){
                if(seen.Count>=32){
                    var old=new System.Collections.Generic.List<IntPtr>();
                    foreach(var pair in seen)if(!IsWindow(pair.Key) || pair.Value.Active.ElapsedMilliseconds>600000)old.Add(pair.Key);
                    foreach(var key in old)seen.Remove(key);
                }
                seen[h]=place=new Seen();
            }
            place.Frame=Rectangle.Round(frame.Value);place.Normal=Normal(h,out unused);place.Active=Stopwatch.StartNew();
        }
        private void Notice(IntPtr hook,uint kind,IntPtr hwnd,int obj,int child,uint thread,uint time){
            if(disposed || !enabled || hwnd==IntPtr.Zero || obj!=0)return;
            try{
                if(kind==0x16)Outside(hwnd);
                else if(kind==0x17){
                    if(expected==hwnd){expected=IntPtr.Zero;return;}
                    if(commanded==hwnd && !IsIconic(hwnd))commanded=IntPtr.Zero;
                    // Brought back while it was still pouring into the dock.
                    if(current!=null && current.Handle==hwnd && current.Minimize && !IsIconic(hwnd))Finish();
                }else Look(hwnd);
            }catch(Exception ex){LastError=ex.Message;Unveil();}
        }
        // The window that is hidden under the cover. Hiding it ends Windows' animation before
        // the first visible step, while the cover and the copy keep its complete picture.
        private IntPtr veiled;
        private bool layered,wide;
        // The window whose reopening is still to be announced.
        private IntPtr expected;
        private void Unveil(){
            var h=veiled;veiled=IntPtr.Zero;
            if(cover!=null)cover.Hide();
            if(h==IntPtr.Zero || !IsWindow(h))return;
            if(!layered){
                // Shown again in the state it is in: that starts no animation, and an app that
                // brought its window back meanwhile gets it back open.
                ShowWindowAsync(h,IsIconic(h)?7:8);
            }else if(IsIconic(h)){
                // Windows animates a layered window from a picture of its own, which hiding the
                // window does not stop. Reopening it in place does; hidden again right away, it
                // is minimized like any window minimized from the dock. All of this happens
                // behind the motion, after the copy, because the window loses its picture.
                // Only a full restore brings a maximized window back maximized.
                expected=h;
                ShowWindowAsync(h,wide?9:4);Conceal(h);ShowWindowAsync(h,wide?6:7);
            }
        }
        // A window is minimizing without the dock having asked for it.
        private void Outside(IntPtr h){
            if(commanded==h && since.ElapsedMilliseconds<1000){Skipped="already handled";return;}
            if(current!=null && current.Handle==h)return;
            // Only the window in use: when many are minimized together, the rest just go.
            Seen place;
            if(!seen.TryGetValue(h,out place) || place.Active.ElapsedMilliseconds>1500){Skipped="not the window in use";return;}
            var task=dock.FindTask(h);
            if(task==null || !Owned(task)){Skipped="no icon in the dock";return;}
            Finish();
            if(!Ready(task)){Skipped="effect unavailable for this window";return;}
            var screen=Forms.Screen.FromRectangle(place.Frame).Bounds;
            // Games and full-screen video manage their own switching.
            if(place.Frame.Contains(screen) && (Style(h,-16)&0x00C00000)==0){Skipped="full screen";return;}
            bool maximized;var normal=Normal(h,out maximized);Rectangle frame,tile;
            var size=capture.Measure(h);
            if(!Located(h,size,normal,maximized,out frame)){Skipped="picture "+size+" does not fit "+place.Frame;return;}
            if(!dock.GetDestination(task,frame,out tile)){Skipped="icon not on screen";return;}
            double radius=CornerRadius(h,maximized,frame);
            commanded=h;since.Restart();expected=IntPtr.Zero;
            if(!cover.Show(h,frame,radius>0,dock.Behind(frame))){Skipped="no still picture";return;}
            // Hiding a layered window would not stop its animation: see Unveil.
            veiled=h;layered=(Style(h,-20)&0x80000)!=0;wide=maximized;
            if(!layered)Conceal(h);
            var image=capture.Capture(h,layered && Plain(h));
            bool playing=false;
            if(image==null)LastError=capture.LastError;
            else{
                var window=Place(image,frame);
                WindowCapture.RoundCorners(image,radius);
                playing=Pour(h,image,window,tile,maximized,normal,Unveil);
            }
            if(playing)Outsiders++;
            else{
                // Windows' own animation carries on.
                if(layered)veiled=IntPtr.Zero;
                Unveil();
            }
        }
        // Minimizes picked up from outside the dock.
        internal int Outsiders {get;private set;}
        // Why the last minimize from outside kept Windows' own animation.
        internal string Skipped {get;private set;}
        private void Keep(IntPtr h,Kept entry){
            Drop(h);kept[h]=entry;
            var gone=new System.Collections.Generic.List<IntPtr>();
            foreach(var pair in kept)if(!IsWindow(pair.Key))gone.Add(pair.Key);
            foreach(var g in gone)Drop(g);
            while(kept.Count>KeptLimit){
                Kept oldest=null;var at=IntPtr.Zero;
                foreach(var pair in kept)if(oldest==null || pair.Value.Order<oldest.Order){oldest=pair.Value;at=pair.Key;}
                Drop(at);
            }
        }
        private void Drop(IntPtr h){
            Kept old;
            if(!kept.TryGetValue(h,out old))return;
            kept.Remove(h);
            if(overlay!=null)overlay.Forget(old.Key);
        }
        private bool Restore(DockTask task){
            if(!Ready(task))return false;
            var h=task.Handle;bool maximized;
            var normal=Normal(h,out maximized);
            if(normal.Width<=0 || normal.Height<=0)return false;
            Kept entry;kept.TryGetValue(h,out entry);
            Rectangle frame;GenieJob job;
            var image=Located(h,capture.Measure(h),normal,maximized,out frame)?capture.Capture(h):null;
            if(image!=null){
                // Windows kept a full image, so the window was minimized some other way since.
                Drop(h);
                var window=Place(image,frame);
                WindowCapture.RoundCorners(image,CornerRadius(h,maximized,Rectangle.Round(window)));
                job=new GenieJob{Handle=h,Image=image,Window=window};
            }else if(entry!=null && entry.Maximized==maximized && Near(entry.Normal,normal,2)){
                kept.Remove(h);
                job=new GenieJob{Handle=h,Image=entry.Image,Window=entry.Window,Key=entry.Key,FromCache=true};
            }else{
                // Only a placeholder is available: an animation from it would look broken.
                LastError="No current image of the window.";
                Drop(h);return false;
            }
            Rectangle tile;
            if(!dock.GetDestination(task,Rectangle.Round(job.Window),out tile)){
                if(job.FromCache)overlay.Forget(job.Key);
                return false;
            }
            job.Tile=Genie.Fit(job.Window,tile);job.Minimize=false;
            // A restore animates unless the screen already showed the window hidden, so hide
            // the minimized window as the motion starts and restore it once the motion lands.
            job.Covered=delegate{if(Valid(task))Conceal(h);};
            job.Landed=delegate{if(Owned(task)){ShowWindowAsync(h,9);SetForegroundWindow(h);}};
            job.Settle=delegate{return Shown(h,job.Image);};
            if(Play(job,tile))return true;
            if(job.FromCache)overlay.Forget(job.Key);
            return false;
        }
        // Windows' image of a window covers either all of it or only its visible frame, without
        // the invisible resize borders. Pick the one whose size matches.
        private static Rectangle Covering(IntPtr h,Rectangle bounds,Size source){
            Box b;
            if(DwmGetWindowAttribute(h,9,out b,16)==0){
                var v=b.Area;
                if(Math.Abs(v.Width-source.Width)<=1 && Math.Abs(v.Height-source.Height)<=1)return v;
            }
            return bounds;
        }
        // Layered, but without any transparency.
        private static bool Plain(IntPtr h){
            uint key,flags;byte alpha;
            return GetLayeredWindowAttributes(h,out key,out alpha,out flags) && flags==2 && alpha==255;
        }
        // Where the picture belongs on the open window. It leaves out transparent margins.
        private static RectangleF? Shown(IntPtr h,WindowImage image){
            var frame=Visible(h);Box b;
            if(!frame.HasValue)return null;
            var area=Rectangle.Round(frame.Value);
            if(!Same(area.Size,image.Source) && GetWindowRect(h,out b) && Same(b.Area.Size,image.Source))area=b.Area;
            return Place(image,area);
        }
        private static bool Same(Size a,Size b){return Math.Abs(a.Width-b.Width)<=1 && Math.Abs(a.Height-b.Height)<=1;}
        // Where a minimized window was: where it was last seen if the size still fits, which
        // also covers snapped windows, or else where Windows says it will be restored.
        private bool Located(IntPtr h,Size source,Rectangle normal,bool maximized,out Rectangle frame){
            Seen place;
            if(seen.TryGetValue(h,out place) && place.Normal==normal && Math.Abs(place.Frame.Width-source.Width)<=1 && Math.Abs(place.Frame.Height-source.Height)<=1){
                frame=place.Frame;return true;
            }
            return Expected(source,normal,maximized,out frame);
        }
        // Where the window reappears, if the captured image has the size Windows restores it at.
        // Invisible resize borders sit left, right and below the visible frame, equally wide.
        // A maximized window overhangs its work area evenly by its invisible border, if at all.
        private static bool Expected(Size source,Rectangle normal,bool maximized,out Rectangle frame){
            if(!maximized){
                frame=normal;
                if(Math.Abs(source.Width-normal.Width)<=1 && Math.Abs(source.Height-normal.Height)<=1)return true;
                int side=(normal.Width-source.Width)/2,below=normal.Height-source.Height;
                frame=new Rectangle(normal.Left+side,normal.Top,source.Width,source.Height);
                return side>0 && side<=32 && Math.Abs(side-below)<=1 && Math.Abs(normal.Width-source.Width-2*side)<=1;
            }
            var work=Forms.Screen.FromRectangle(normal).WorkingArea;
            int ox=source.Width-work.Width,oy=source.Height-work.Height;
            frame=new Rectangle(work.Left-ox/2,work.Top-oy/2,source.Width,source.Height);
            return ox>=0 && oy>=0 && ox<=64 && oy<=64;
        }
        static bool Near(Rectangle a,Rectangle b,int tolerance){
            return Math.Abs(a.Left-b.Left)<=tolerance && Math.Abs(a.Top-b.Top)<=tolerance &&
                Math.Abs(a.Right-b.Right)<=tolerance && Math.Abs(a.Bottom-b.Bottom)<=tolerance;
        }
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd,int which,out int value,int bytes);
        // Windows 11 rounds framed windows that are not maximized, 8 px at 100% scaling.
        internal static double CornerRadius(IntPtr h,bool maximized,Rectangle area){
            if(maximized || (Style(h,-16)&0x00C40000)==0)return 0;
            // Windows that draw their own transparent edges are not rounded.
            uint key,flags;byte alpha;
            if((Style(h,-20)&0x80000)!=0 && !GetLayeredWindowAttributes(h,out key,out alpha,out flags))return 0;
            int preference;
            if(DwmGetWindowAttribute(h,33,out preference,4)==0){
                if(preference==1)return 0;
                if(preference==3)return 4*Desktop.Scale(area);
            }
            return 8*Desktop.Scale(area);
        }
        private static RectangleF Place(WindowImage image,Rectangle frame){
            double sx=(double)frame.Width/image.Source.Width,sy=(double)frame.Height/image.Source.Height;
            return new RectangleF((float)(frame.Left+image.Visible.Left*sx),(float)(frame.Top+image.Visible.Top*sy),
                (float)(image.Visible.Width*sx),(float)(image.Visible.Height*sy));
        }
        private bool Play(GenieJob job,Rectangle tile){
            var area=Rectangle.Union(Rectangle.Round(job.Window),tile);area.Inflate(6,6);
            area.Intersect(Forms.SystemInformation.VirtualScreen);
            if(area.Width<8 || area.Height<8)return false;
            job.Bounds=area;job.Edge=dock.Prefs.DockPosition;job.Below=dock.Behind(Rectangle.Round(job.Window));idle.Stop();
            job.Duration=(int)Math.Max(200,Math.Min(800,dock.Prefs.MotionDuration));
            job.Done=delegate{Completed(job);};
            current=job;LastJob=job;Started++;
            overlay.Play(job);
            deadline.Interval=TimeSpan.FromMilliseconds(job.Duration+1600);deadline.Start();
            return true;
        }
        private void Completed(GenieJob job){
            if(job.Error!=null)LastError=job.Error;
            // A failed or interrupted motion still leaves the window in its requested state.
            Settle(job);
            if(current!=job)return;
            current=null;deadline.Stop();
            if(overlay!=null)overlay.Hide();
            idle.Start();
        }
        // Ends any motion at once, keeping the window state it was heading for.
        internal void Finish(){
            var job=current;
            if(job==null)return;
            current=null;deadline.Stop();
            job.Cancelled=true;
            if(overlay!=null){overlay.Conceal();overlay.Hide();}
            Settle(job);
        }
        // A minimize still minimizes. A restore goes straight to the window: hiding it first
        // would only delay it, as Windows animates a restore right after a hide anyway.
        private void Settle(GenieJob job){
            if(job.Minimize)job.RunCovered();
            job.RunLanded();
            Release(job);
        }
        // A restore that never reached the render thread leaves its kept image behind.
        private void Release(GenieJob job){if(job.FromCache && overlay!=null)overlay.Forget(job.Key);}
        public void Dispose(){disposed=true;enabled=false;Finish();Release();}
    }
}
