using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;

namespace NourLauncher {
    internal static class TaskbarStartButton {
        [StructLayout(LayoutKind.Sequential)]
        private struct Bounds { public int Left,Top,Right,Bottom; }

        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window,uint kind);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetClassName(IntPtr window,StringBuilder name,int size);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string className,string title);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window,out Bounds bounds);

        private static IntPtr ButtonBounds(IntPtr tray,out Rectangle bounds) {
            // Explorer also maintains this anchor for the XAML Start button. Its rect tracks
            // taskbar alignment, DPI and auto-hide even when the anchor HWND itself is hidden.
            bounds=Rectangle.Empty;
            IntPtr button=FindWindowEx(tray,IntPtr.Zero,"Start",null);
            Bounds rect;
            if(button==IntPtr.Zero || !GetWindowRect(button,out rect))return IntPtr.Zero;
            bounds=Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
            return button;
        }

        internal static System.Windows.Point Origin(Rectangle screen,Rectangle button) {
            // Both rectangles use physical pixels. Fractions stay correct at any WPF
            // scale, including displays to the left of or above the primary monitor.
            double x=(button.Left-screen.Left+button.Width*.5)/screen.Width;
            double y=(button.Top-screen.Top+button.Height*.5)/screen.Height;
            return new System.Windows.Point(Math.Max(0,Math.Min(1,x)),Math.Max(0,Math.Min(1,y)));
        }

        internal static System.Windows.Point Origin(Rectangle screen) {
            foreach(string name in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
                IntPtr tray=IntPtr.Zero;
                while((tray=FindWindowEx(IntPtr.Zero,tray,name,null))!=IntPtr.Zero){
                    if(System.Windows.Forms.Screen.FromHandle(tray).Bounds!=screen)continue;
                    Rectangle bounds;
                    if(ButtonBounds(tray,out bounds)!=IntPtr.Zero && bounds.Width>0 && bounds.Height>0)
                        return Origin(screen,bounds);
                }
            }
            // Explorer may be restarting or configured to show only one taskbar.
            return new System.Windows.Point(.5,1);
        }

        internal static IntPtr At(Point point) {
            // WindowFromPoint excludes obscured taskbars and windows on other monitors.
            IntPtr hit=WindowFromPoint(point);
            if(hit==IntPtr.Zero)return IntPtr.Zero;
            IntPtr tray=GetAncestor(hit,2); // GA_ROOT
            var name=new StringBuilder(64);
            GetClassName(tray,name,name.Capacity);
            string className=name.ToString();
            if(className!="Shell_TrayWnd" && className!="Shell_SecondaryTrayWnd")return IntPtr.Zero;
            Rectangle bounds;
            IntPtr button=ButtonBounds(tray,out bounds);
            if(!bounds.Contains(point))return IntPtr.Zero;
            var screen=System.Windows.Forms.Screen.FromPoint(point).Bounds;
            var visible=Rectangle.Intersect(bounds,screen);
            // The auto-hide activation strip is not a visible Start button.
            return visible.Width>=bounds.Width/2 && visible.Height>=bounds.Height/2?button:IntPtr.Zero;
        }
    }
}
