using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace NourLauncher {
    // The dock's surface, shared by everything that belongs to the dock.
    internal static class DockGlass {
        internal static readonly Color Mint=Color.FromRgb(158,237,221);
        internal static byte Alpha(double opacity){return (byte)Math.Round(255*Math.Max(0,Math.Min(100,opacity))/100.0);}
        internal static Brush Fill(double opacity){
            byte a=Alpha(opacity);
            var brush=new LinearGradientBrush(Color.FromArgb(a,75,96,113),Color.FromArgb(a,21,31,43),90);
            brush.Freeze();return brush;
        }
        internal static Brush Edge(double opacity){return Solid((byte)(Alpha(opacity)*.52),225,238,248);}
        // Panels that hold text to read stay nearly solid, whatever the dock's transparency.
        internal static Brush Panel(){
            var brush=new LinearGradientBrush(Color.FromArgb(247,50,65,78),Color.FromArgb(247,23,33,45),90);
            brush.Freeze();return brush;
        }
        internal static Brush Solid(byte a,byte r,byte g,byte b){var brush=new SolidColorBrush(Color.FromArgb(a,r,g,b));brush.Freeze();return brush;}
        // Lucide line icons, drawn on a 24 x 24 grid.
        internal static System.Windows.Shapes.Path Line(string data,double thickness=2){
            var shape=Geometry.Parse(data);shape.Freeze();
            return new System.Windows.Shapes.Path{Data=shape,Stroke=Brushes.White,StrokeThickness=thickness,
                StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
        }
        internal static FrameworkElement Icon(double size,params UIElement[] lines){
            var canvas=new Canvas{Width=24,Height=24};
            foreach(var line in lines)canvas.Children.Add(line);
            return new Viewbox{Width=size,Height=size,Child=canvas,IsHitTestVisible=false};
        }
        internal static ControlTemplate ButtonTemplate(double radius,byte hover){
            var border=new FrameworkElementFactory(typeof(Border));border.Name="Back";
            border.SetValue(Border.CornerRadiusProperty,new CornerRadius(radius));
            border.SetValue(Border.BackgroundProperty,new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.PaddingProperty,new TemplateBindingExtension(Control.PaddingProperty));
            var inner=new FrameworkElementFactory(typeof(ContentPresenter));
            inner.SetValue(FrameworkElement.HorizontalAlignmentProperty,HorizontalAlignment.Center);
            inner.SetValue(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center);
            border.AppendChild(inner);
            var template=new ControlTemplate(typeof(Button)){VisualTree=border};
            var over=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};
            over.Setters.Add(new Setter(Border.BackgroundProperty,Solid(hover,255,255,255),"Back"));
            template.Triggers.Add(over);
            return template;
        }
    }
    // A small window that opens from the dock. It never takes the focus from the app in use, so
    // it watches for the clicks and window changes that should close it.
    internal abstract class DockPopup:Window {
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
        [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hwnd,int id);
        [StructLayout(LayoutKind.Sequential)] private struct Blur {internal uint Flags;internal int Enable;internal IntPtr Region;internal int Maximized;}
        [DllImport("dwmapi.dll")] private static extern int DwmEnableBlurBehindWindow(IntPtr hwnd,ref Blur blur);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attribute,ref int value,int size);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRectRgn(int l,int t,int r,int b);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int l,int t,int r,int b,int w,int h);
        [DllImport("gdi32.dll")] private static extern int CombineRgn(IntPtr to,IntPtr a,IntPtr b,int mode);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr region);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr hwnd,IntPtr region,bool redraw);
        // WPF copies every picture of a layered window through main memory, which halves the
        // frame rate on a fast display. The graphics card can blend an ordinary window with the
        // desktop directly, so popups use that wherever there is one.
        private readonly bool direct=RenderCapability.Tier>=0x10000;
        private double dpi=1;
        private const int EscapeId=1;
        private readonly DispatcherTimer watch;
        private readonly uint self;
        private IntPtr hwnd;
        private Func<Drawing.Point,bool> opener;
        private bool escape;
        internal bool IsOpen {get;private set;}
        internal event Action OpenChanged;
        protected DockPopup(string title){
            Title=title;WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=!direct;Background=Brushes.Transparent;
            ShowInTaskbar=false;ShowActivated=false;Topmost=true;WindowStartupLocation=WindowStartupLocation.Manual;UseLayoutRounding=true;
            FontFamily=new FontFamily("Segoe UI");Foreground=Brushes.White;
            using(var process=Process.GetCurrentProcess())self=(uint)process.Id;
            SourceInitialized+=delegate{
                hwnd=new WindowInteropHelper(this).Handle;DockNative.NoActivate(hwnd);
                if(direct){
                    HwndSource.FromHwnd(hwnd).CompositionTarget.BackgroundColor=Colors.Transparent;
                    var none=CreateRectRgn(0,0,-1,-1);var blur=new Blur{Flags=3,Enable=1,Region=none};
                    DwmEnableBlurBehindWindow(hwnd,ref blur);DeleteObject(none);
                    // No shadow, no window animation, no rounded frame and no border of its own.
                    Set(2,1);Set(3,1);Set(33,1);Set(34,unchecked((int)0xFFFFFFFE));
                }
                HwndSource.FromHwnd(hwnd).AddHook(delegate(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
                    if(msg==0x21){handled=true;return new IntPtr(3);}
                    if(msg==0x312 && wp.ToInt32()==EscapeId){handled=true;Dismiss();}
                    return IntPtr.Zero;
                });
            };
            watch=new DispatcherTimer(DispatcherPriority.Input){Interval=TimeSpan.FromMilliseconds(15)};
            watch.Tick+=delegate{Watch();};
        }
        private void Set(int attribute,int value){DwmSetWindowAttribute(hwnd,attribute,ref value,4);}
        // Limits the window to the given shapes, so that clicks beside them reach what is behind.
        // Without shapes it is whole again. A layered window lets such clicks through by itself.
        protected void Shape(params KeyValuePair<Rect,double>[] shapes){
            if(!direct || hwnd==IntPtr.Zero)return;
            var all=IntPtr.Zero;
            foreach(var shape in shapes){
                var r=shape.Key;int round=(int)Math.Ceiling(shape.Value*2*dpi)+2;
                // One pixel more on every side, for the soft edge.
                var part=CreateRoundRectRgn((int)Math.Floor(r.Left*dpi)-1,(int)Math.Floor(r.Top*dpi)-1,(int)Math.Ceiling(r.Right*dpi)+2,(int)Math.Ceiling(r.Bottom*dpi)+2,round,round);
                if(all==IntPtr.Zero)all=part;else{CombineRgn(all,all,part,2);DeleteObject(part);}
            }
            // Windows owns the region from here on.
            if(SetWindowRgn(hwnd,all,true)==0 && all!=IntPtr.Zero)DeleteObject(all);
        }
        // Runs start once the new picture is on screen: until then the window stays unseen.
        private int frames;private Action start;private bool waiting;
        protected void WhenDrawn(Action action){
            start=action;frames=0;
            if(!waiting){waiting=true;CompositionTarget.Rendering+=Drawn;}
        }
        private void Drawn(object sender,EventArgs e){
            if(++frames<3)return;
            CompositionTarget.Rendering-=Drawn;waiting=false;
            var action=start;start=null;
            if(!IsOpen || action==null)return;
            if(direct)Set(13,0);
            action();
        }
        protected void Vanish(){if(direct && hwnd!=IntPtr.Zero)Set(13,1);Hide();}
        // Creates the window ahead, so that the first opening is as quick as the next ones.
        internal void Prepare(){new WindowInteropHelper(this).EnsureHandle();}
        // place is in screen pixels. opener tells whether a point belongs to the button that
        // opened this popup: that button closes it by itself.
        protected void Open(Drawing.Rectangle place,double dpi,Func<Drawing.Point,bool> opener){
            this.opener=opener;this.dpi=dpi;
            Width=place.Width/dpi;Height=place.Height/dpi;
            var handle=new WindowInteropHelper(this).EnsureHandle();
            Desktop.SetWindowPos(handle,new IntPtr(-1),place.X,place.Y,place.Width,place.Height,0x10);
            Shape();if(direct && !IsVisible)Set(13,1);
            Show();
            Desktop.SetWindowPos(handle,new IntPtr(-1),place.X,place.Y,place.Width,place.Height,0x10);
            Pressed();
            if(!escape)escape=RegisterHotKey(hwnd,EscapeId,0x4000,0x1B);
            watch.Start();
            bool changed=!IsOpen;IsOpen=true;
            if(changed && OpenChanged!=null)OpenChanged();
        }
        private static bool Pressed(){
            // Read every button, so that an old click is not reported later.
            int state=0;foreach(int key in new[]{1,2,4})state|=(ushort)GetAsyncKeyState(key);
            return (state&0x8001)!=0;
        }
        private void Watch(){
            if(!IsOpen)return;
            bool press=Pressed();
            if(MenuOpen())return;
            uint pid;var front=Desktop.GetForegroundWindow();Desktop.GetWindowThreadProcessId(front,out pid);
            if(front!=IntPtr.Zero && pid!=self && front!=before){
                if(before==IntPtr.Zero)before=front;
                else{Dismiss();return;}
            }
            var point=Forms.Cursor.Position;
            if(press && !Holds(point) && !(opener!=null && opener(point)))Dismiss();
        }
        private IntPtr before;
        protected virtual bool MenuOpen(){return false;}
        // Whether the point, in screen pixels, is on something inside this popup.
        protected virtual bool Holds(Drawing.Point point){
            // Asks the content: the window's own clear background would count as something.
            try{var content=(UIElement)Content;return content.InputHitTest(content.PointFromScreen(new Point(point.X,point.Y)))!=null;}
            catch(InvalidOperationException){return false;}
        }
        private void Stop(){
            watch.Stop();before=IntPtr.Zero;
            if(escape){UnregisterHotKey(hwnd,EscapeId);escape=false;}
            if(!IsOpen)return;
            IsOpen=false;if(OpenChanged!=null)OpenChanged();
        }
        internal void Dismiss(){if(!IsOpen)return;Stop();Leave();}
        internal void DismissNow(){bool was=IsOpen;Stop();if(was || IsVisible)Vanish();}
        // Plays the closing motion and then hides the window, unless it was opened again.
        protected abstract void Leave();
        protected override void OnClosed(EventArgs e){Stop();base.OnClosed(e);}
    }
}
