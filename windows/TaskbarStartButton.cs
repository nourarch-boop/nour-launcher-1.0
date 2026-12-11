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

        internal static IntPtr At(Point point) {
            // WindowFromPoint excludes obscured taskbars and windows on other monitors.
            IntPtr hit=WindowFromPoint(point);
            if(hit==IntPtr.Zero)return IntPtr.Zero;
            IntPtr tray=GetAncestor(hit,2); // GA_ROOT
            var name=new StringBuilder(64);
            GetClassName(tray,name,name.Capacity);
            string className=name.ToString();
            if(className!="Shell_TrayWnd" && className!="Shell_SecondaryTrayWnd")return IntPtr.Zero;
            // Explorer also maintains this anchor for the XAML Start button. Its rect tracks
            // taskbar alignment, DPI and auto-hide even when the anchor HWND itself is hidden.
            IntPtr button=FindWindowEx(tray,IntPtr.Zero,"Start",null);
            Bounds rect;
            if(button==IntPtr.Zero || !GetWindowRect(button,out rect))return IntPtr.Zero;
            var bounds=Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
            if(!bounds.Contains(point))return IntPtr.Zero;
            var screen=System.Windows.Forms.Screen.FromPoint(point).Bounds;
            var visible=Rectangle.Intersect(bounds,screen);
            // The auto-hide activation strip is not a visible Start button.
            return visible.Width>=bounds.Width/2 && visible.Height>=bounds.Height/2?button:IntPtr.Zero;
        }
    }
}
