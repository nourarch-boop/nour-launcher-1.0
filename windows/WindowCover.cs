using System;
using System.Drawing;
using System.Runtime.InteropServices;
using Forms=System.Windows.Forms;

namespace NourLauncher {
    // Holds a window's picture still, exactly where the window was, while the dock prepares its
    // motion. When a window is minimized from its own title bar, Windows starts its animation
    // toward the taskbar some 40 ms after telling anyone; this hides those first frames.
    // The picture is a live DWM preview, so showing it needs no copying.
    internal sealed class WindowCover : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Box {internal int L,T,R,B;}
        [StructLayout(LayoutKind.Sequential)] struct ThumbProps {internal uint Flags;internal Box Dest,Source;internal byte Opacity;internal int Visible,ClientOnly;}
        [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr target,IntPtr source,out IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr id);
        [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr id,ref ThumbProps props);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
        [StructLayout(LayoutKind.Sequential)] struct Blur {internal uint Flags;internal int Enable;internal IntPtr Region;internal int Maximized;}
        [DllImport("dwmapi.dll")] static extern int DwmEnableBlurBehindWindow(IntPtr hwnd,ref Blur blur);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);

        private sealed class Still : Forms.Form {
            internal Still(){
                FormBorderStyle=Forms.FormBorderStyle.None;ShowInTaskbar=false;StartPosition=Forms.FormStartPosition.Manual;
                AutoScaleMode=Forms.AutoScaleMode.None;BackColor=Color.Black;TopMost=true;Text="Nour window still";
                var screen=Forms.SystemInformation.VirtualScreen;Bounds=new Rectangle(screen.Left,screen.Top,64,64);
            }
            protected override bool ShowWithoutActivation{get{return true;}}
            // No activation, no taskbar entry.
            protected override Forms.CreateParams CreateParams{get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80;return p;}}
            protected override void OnHandleCreated(EventArgs e){
                base.OnHandleCreated(e);
                // Always shown but cloaked, so it appears in a single frame and never animates.
                Set(Handle,3,1);Set(Handle,13,1);
                // Black counts as clear, so soft edges and shadows of the picture stay soft.
                var none=CreateRectRgn(0,0,-1,-1);var blur=new Blur{Flags=3,Enable=1,Region=none};
                DwmEnableBlurBehindWindow(Handle,ref blur);DeleteObject(none);
            }
        }
        private Still still;
        private IntPtr preview;
        internal bool Showing{get{return preview!=IntPtr.Zero;}}
        static void Set(IntPtr hwnd,int attribute,int value){DwmSetWindowAttribute(hwnd,attribute,ref value,4);}

        internal void Prepare(){if(still==null){still=new Still();still.Show();}}
        internal bool Show(IntPtr source,Rectangle area,bool rounded,IntPtr below){
            Hide();Prepare();
            if(DwmRegisterThumbnail(still.Handle,source,out preview)!=0){preview=IntPtr.Zero;return false;}
            SetWindowPos(still.Handle,below,area.Left,area.Top,area.Width,area.Height,0x0010);
            var props=new ThumbProps{Flags=1|4|8|0x10,Dest=new Box{R=area.Width,B=area.Height},Opacity=255,Visible=1};
            if(DwmUpdateThumbnailProperties(preview,ref props)!=0){Hide();return false;}
            Set(still.Handle,33,rounded?2:1);
            Set(still.Handle,13,0);
            return true;
        }
        internal void Hide(){
            if(preview==IntPtr.Zero)return;
            Set(still.Handle,13,1);
            DwmUnregisterThumbnail(preview);preview=IntPtr.Zero;
        }
        public void Dispose(){Hide();if(still!=null){still.Close();still.Dispose();still=null;}}
    }
}
