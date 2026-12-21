using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Drawing=System.Drawing;

namespace NourLauncher {
    // What the bar shows about the connections. Read from Windows' own network and radio
    // services, off the UI thread. No network is scanned and nothing is changed.
    internal sealed class LinkState {
        internal bool HasWifi,WifiOn,Wireless,Wired,HasBluetooth,BluetoothOn;
        internal int Bars;internal string Network;
        internal bool Same(LinkState o){
            return o!=null && HasWifi==o.HasWifi && WifiOn==o.WifiOn && Wireless==o.Wireless && Wired==o.Wired &&
                HasBluetooth==o.HasBluetooth && BluetoothOn==o.BluetoothOn && Bars==o.Bars && Network==o.Network;
        }
        internal string WifiText {get{
            if(Wireless)return "Wi-Fi: "+(String.IsNullOrEmpty(Network)?"connected":Network);
            if(Wired)return "Connected by cable";
            return !HasWifi?"Not connected":WifiOn?"Wi-Fi: not connected":"Wi-Fi is off";
        }}
        internal string BluetoothText {get{return BluetoothOn?"Bluetooth is on":"Bluetooth is off";}}
    }
    internal sealed class LinkReader {
        private static Type Find(string name){return Type.GetType(name+", "+name.Substring(0,name.LastIndexOf('.'))+", ContentType=WindowsRuntime",false);}
        private static object Get(object target,string property){return target==null?null:target.GetType().GetProperty(property).GetValue(target,null);}
        private List<object> radios;private long looked;
        private readonly Stopwatch clock=Stopwatch.StartNew();
        private static List<object> Radios(){
            var result=new List<object>();
            var type=Find("Windows.Devices.Radios.Radio");
            if(type==null)return result;
            var method=type.GetMethod("GetRadiosAsync");var job=method.Invoke(null,null);
            var info=Find("Windows.Foundation.IAsyncInfo");
            for(int n=0;n<200 && Convert.ToInt32(info.GetProperty("Status").GetValue(job,null))==0;n++)Thread.Sleep(10);
            if(Convert.ToInt32(info.GetProperty("Status").GetValue(job,null))!=1)return result;
            foreach(var radio in (IEnumerable)method.ReturnType.GetMethod("GetResults").Invoke(job,null))result.Add(radio);
            return result;
        }
        internal LinkState Read(){
            var state=new LinkState();
            try{
                // Adapters rarely come and go. Asking a known one for its state costs next to nothing.
                if(radios==null || clock.ElapsedMilliseconds-looked>60000){radios=Radios();looked=clock.ElapsedMilliseconds;}
                foreach(var radio in radios){
                    string kind=Get(radio,"Kind").ToString();bool on=Get(radio,"State").ToString()=="On";
                    if(kind=="WiFi"){state.HasWifi=true;state.WifiOn|=on;}
                    else if(kind=="Bluetooth"){state.HasBluetooth=true;state.BluetoothOn|=on;}
                }
            }catch(Exception ex){radios=null;Debug.WriteLine(ex);}
            try{
                var type=Find("Windows.Networking.Connectivity.NetworkInformation");
                if(type!=null){
                    var internet=type.GetMethod("GetInternetConnectionProfile").Invoke(null,null);
                    var wireless=Wlan(internet)?internet:null;
                    if(wireless==null)foreach(var profile in (IEnumerable)type.GetMethod("GetConnectionProfiles").Invoke(null,null))
                        if(Wlan(profile) && profile.GetType().GetMethod("GetNetworkConnectivityLevel").Invoke(profile,null).ToString()!="None"){wireless=profile;break;}
                    if(wireless!=null){
                        state.Wireless=true;state.Network=Get(wireless,"ProfileName") as string;
                        var bars=wireless.GetType().GetMethod("GetSignalBars").Invoke(wireless,null);
                        state.Bars=bars==null?4:Convert.ToInt32(bars);
                    }
                    state.Wired=wireless==null && internet!=null;
                }
            }catch(Exception ex){Debug.WriteLine(ex);}
            return state;
        }
        private static bool Wlan(object profile){return profile!=null && (bool)Get(profile,"IsWlanConnectionProfile");}
    }
    internal static class ClockText {
        internal static string Time(DateTime now,CultureInfo culture){return now.ToString("t",culture);}
        // The weekday and the date, in the order the user's region writes them, with short names.
        internal static string Date(DateTime now,CultureInfo culture){
            string pattern=culture.DateTimeFormat.MonthDayPattern.Replace("MMMM","MMM");
            return now.ToString("ddd",culture)+(culture.TwoLetterISOLanguageName=="en"?", ":" ")+now.ToString(pattern,culture);
        }
        // The first day drawn in the month's grid of six weeks.
        internal static DateTime Start(DateTime month,DayOfWeek first){
            var day=new DateTime(month.Year,month.Month,1);
            return day.AddDays(-(((int)day.DayOfWeek-(int)first+7)%7));
        }
        // WPF has no letter spacing. Hair spaces give small capitals the same open look.
        internal static string Spaced(string text){return String.Join("\u200A\u200A",text.Select(c=>c.ToString()).ToArray());}
    }
    // Time, date, Wi-Fi and Bluetooth in the corner next to the dock, on the dock's own glass.
    internal sealed class DockStatusBar:Window {
        private readonly DockController controller;
        private readonly Border glass;
        private readonly TextBlock time,date;
        private readonly Button clock,wifi,bluetooth;
        private readonly Border divider;
        private readonly StackPanel row;
        private readonly System.Windows.Shapes.Path[] arcs;
        private readonly FrameworkElement waves,cable,rune;
        private readonly System.Windows.Shapes.Path wifiSlash,runeSlash;
        private readonly CalendarPopup calendar=new CalendarPopup();
        private readonly DropShadowEffect halo=new DropShadowEffect{ShadowDepth=0,BlurRadius=4,Color=Color.FromRgb(4,9,14)};
        private readonly Func<double,double,Drawing.Rectangle> place;
        private readonly Drawing.Rectangle screen;
        private IntPtr hwnd;
        private Drawing.Rectangle bounds;
        private bool shown;
        private DateTime minute;
        internal bool Shown {get{return shown;}}
        internal Drawing.Rectangle Bounds {get{return bounds;}}
        internal CalendarPopup Calendar {get{return calendar;}}
        internal Button Clock {get{return clock;}}
        internal Button Wifi {get{return wifi;}}
        internal Button Bluetooth {get{return bluetooth;}}
        internal bool Busy {get{return calendar.IsOpen || (glass.ContextMenu!=null && glass.ContextMenu.IsOpen);}}
        internal string TimeText {get{return time.Text;}}
        internal string DateText {get{return date.Text;}}
        internal static double BarHeight(double icon){return Math.Max(32,Math.Min(48,Math.Round(icon*.83)));}
        // place turns a size in device-independent units into screen pixels.
        internal DockStatusBar(DockController controller,Drawing.Rectangle screen,Func<double,double,Drawing.Rectangle> place){
            this.controller=controller;this.place=place;this.screen=screen;Title="Nour dock status";
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;Background=Brushes.Transparent;
            ShowInTaskbar=false;ShowActivated=false;WindowStartupLocation=WindowStartupLocation.Manual;SizeToContent=SizeToContent.WidthAndHeight;
            FontFamily=new FontFamily("Segoe UI");Foreground=Brushes.White;UseLayoutRounding=true;
            time=new TextBlock{FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.White};
            date=new TextBlock{VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.White,Margin=new Thickness(10,0,0,0)};
            var words=new StackPanel{Orientation=Orientation.Horizontal};words.Children.Add(time);words.Children.Add(date);
            arcs=new[]{DockGlass.Line("M12 20h.01",2.6),DockGlass.Line("M8.5 16.429a5 5 0 0 1 7 0"),DockGlass.Line("M5 12.859a10 10 0 0 1 14 0"),DockGlass.Line("M2 8.82a15 15 0 0 1 20 0")};
            wifiSlash=DockGlass.Line("m3 3 18 18");runeSlash=DockGlass.Line("m3 3 18 18");
            waves=DockGlass.Icon(18,arcs[0],arcs[1],arcs[2],arcs[3],wifiSlash);
            cable=DockGlass.Icon(18,DockGlass.Line("m15 20 3-3h2a2 2 0 0 0 2-2V6a2 2 0 0 0-2-2H4a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h2l3 3z"),DockGlass.Line("M6 8v1M10 8v1M14 8v1M18 8v1"));
            rune=DockGlass.Icon(17,DockGlass.Line("m7 7 10 10-5 5V2l5 5L7 17"),runeSlash);
            var links=new Grid();links.Children.Add(waves);links.Children.Add(cable);
            clock=Part(words,"Calendar",delegate{ToggleCalendar();});
            wifi=Part(links,"Wi-Fi",delegate{Launch("ms-actioncenter:controlcenter/wifi","ms-settings:network-wifi");});
            bluetooth=Part(rune,"Bluetooth",delegate{Launch("ms-actioncenter:controlcenter/bluetooth","ms-settings:bluetooth");});
            divider=new Border{Width=1,Background=DockGlass.Solid(94,225,238,248),Margin=new Thickness(3,0,3,0),VerticalAlignment=VerticalAlignment.Center};
            row=new StackPanel{Orientation=Orientation.Horizontal,Effect=halo};
            row.Children.Add(clock);row.Children.Add(divider);row.Children.Add(wifi);row.Children.Add(bluetooth);
            glass=new Border{Child=row,BorderThickness=new Thickness(1)};Content=glass;
            glass.ContextMenu=new ContextMenu();
            DockWindow.AddContext(glass.ContextMenu,"Date and time settings…",delegate{Launch("ms-settings:dateandtime",null);});
            DockWindow.AddContext(glass.ContextMenu,"Wi-Fi settings…",delegate{Launch("ms-settings:network-wifi",null);});
            DockWindow.AddContext(glass.ContextMenu,"Bluetooth settings…",delegate{Launch("ms-settings:bluetooth",null);});
            glass.ContextMenu.Items.Add(new Separator());
            DockWindow.AddContext(glass.ContextMenu,"Hide this bar",controller.HideStatus);
            SourceInitialized+=delegate{
                hwnd=new WindowInteropHelper(this).Handle;DockNative.NoActivate(hwnd);
                HwndSource.FromHwnd(hwnd).AddHook(delegate(IntPtr h,int msg,IntPtr wp,IntPtr lp,ref bool handled){
                    if(msg==0x21){handled=true;return new IntPtr(3);}return IntPtr.Zero;
                });
            };
            SizeChanged+=delegate{Position();};
            Update(null);
        }
        private static readonly ControlTemplate Parts=DockGlass.ButtonTemplate(9,30);
        private static Button Part(object content,string name,Action click){
            var button=new Button{Content=content,Template=Parts,Background=Brushes.Transparent,Foreground=Brushes.White,Focusable=false,Padding=new Thickness(9,0,9,0)};
            AutomationProperties.SetName(button,name);ToolTipService.SetInitialShowDelay(button,350);
            button.Click+=delegate{click();};return button;
        }
        private static void Launch(string address,string otherwise){
            try{using(Process.Start(new ProcessStartInfo(address){UseShellExecute=true})){}}
            catch(Exception ex){
                if(otherwise!=null)Launch(otherwise,null);
                else MessageBox.Show(ex.Message,"Nour Launcher dock");
            }
        }
        private void ToggleCalendar(){
            if(calendar.IsOpen){calendar.Dismiss();return;}
            calendar.Show(bounds,screen,Desktop.Scale(screen),controller.Prefs.DockPosition=="Top",p=>bounds.Contains(p));
        }
        // Applies the dock's look. The size is needed at once: the dock keeps clear of the bar.
        internal void Dress(Preferences p){
            Topmost=p.DockTopmost;
            double height=BarHeight(p.DockIconSize),inner=height-2;
            glass.Height=height;glass.CornerRadius=new CornerRadius(p.DockRoundEnds?height/2:Math.Min(p.DockRadius,height/2));
            glass.Padding=new Thickness(Math.Round(height*.16),4,Math.Round(height*.16),4);
            glass.Background=DockGlass.Fill(p.DockOpacity);glass.BorderBrush=DockGlass.Edge(p.DockOpacity);
            // Keeps the white text readable where nearly clear glass lies on something light.
            halo.Opacity=1-.7*p.DockOpacity/100;
            time.FontSize=Math.Round(inner*.39);date.FontSize=Math.Round(inner*.36);
            divider.Height=Math.Round(inner*.5);
            glass.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
        }
        internal double DesiredWidth {get{return glass.DesiredSize.Width;}}
        internal void Update(LinkState state){
            var now=DateTime.Now;
            if(now.Minute!=minute.Minute || (now-minute).Duration().TotalMinutes>=1){
                // Pick up a changed clock format or time zone without a restart.
                CultureInfo.CurrentCulture.ClearCachedData();TimeZoneInfo.ClearCachedData();
                now=DateTime.Now;minute=now;var culture=CultureInfo.CurrentCulture;
                time.Text=ClockText.Time(now,culture);date.Text=ClockText.Date(now,culture);
                clock.ToolTip=now.ToString("D",culture);
                AutomationProperties.SetName(clock,time.Text+", "+now.ToString("D",culture)+". Open calendar");
                calendar.DayChanged();
            }
            if(state==null)return;
            bool cabled=state.Wired && !state.Wireless;
            Visible(cable,cabled);Visible(waves,!cabled);Visible(bluetooth,state.HasBluetooth);
            // One arc for each step of signal strength.
            int lit=state.Wireless?Math.Max(1,Math.Min(4,state.Bars)):0;
            for(int n=0;n<arcs.Length;n++)arcs[n].Opacity=state.Wireless && n<lit?1:.34;
            wifiSlash.Visibility=state.Wireless || (state.HasWifi && state.WifiOn)?Visibility.Collapsed:Visibility.Visible;
            ((Canvas)((Viewbox)rune).Child).Children[0].Opacity=state.BluetoothOn?1:.4;
            runeSlash.Visibility=state.BluetoothOn?Visibility.Collapsed:Visibility.Visible;
            wifi.ToolTip=state.WifiText;AutomationProperties.SetName(wifi,state.WifiText);
            bluetooth.ToolTip=state.BluetoothText;AutomationProperties.SetName(bluetooth,state.BluetoothText);
        }
        private static void Visible(UIElement element,bool on){element.Visibility=on?Visibility.Visible:Visibility.Collapsed;}
        internal void Position(){
            if(hwnd==IntPtr.Zero || ActualWidth<=0 || ActualHeight<=0)return;
            var next=place(ActualWidth,ActualHeight);
            if(next==bounds)return;
            bounds=next;Desktop.SetWindowPos(hwnd,IntPtr.Zero,next.X,next.Y,next.Width,next.Height,0x14);
        }
        internal void Present(bool on){
            if(on && !shown){Show();shown=true;bounds=Drawing.Rectangle.Empty;Position();}
            else if(!on && shown){calendar.DismissNow();Hide();shown=false;bounds=Drawing.Rectangle.Empty;}
            else if(on)Position();
        }
        protected override void OnClosed(EventArgs e){calendar.Close();base.OnClosed(e);}
    }
    // One month at a time, above the bar.
    internal sealed class CalendarPopup:DockPopup {
        private const double Row=38;
        private readonly TextBlock eyebrow,title;
        private readonly Button today;
        private readonly UniformGrid names,days;
        private readonly Border card;
        private readonly TranslateTransform slide=new TranslateTransform();
        private DateTime month;private int generation;private bool down;
        internal DateTime Month {get{return month;}}
        internal UniformGrid Days {get{return days;}}
        internal Button Earlier {get;private set;}
        internal Button Later {get;private set;}
        internal Button Today {get{return today;}}
        internal CalendarPopup():base("Nour dock calendar"){
            eyebrow=new TextBlock{FontSize=10.5,Foreground=DockGlass.Solid(255,168,184,196),Margin=new Thickness(14,0,0,0)};
            title=new TextBlock{FontFamily=new FontFamily("Georgia"),FontSize=23,Foreground=DockGlass.Solid(255,244,247,250),Margin=new Thickness(14,0,0,0),VerticalAlignment=VerticalAlignment.Center};
            var round=DockGlass.ButtonTemplate(16,46);var pill=DockGlass.ButtonTemplate(15,46);
            Earlier=Quiet(round,DockGlass.Icon(16,DockGlass.Line("m15 18-6-6 6-6",2.2)),"Earlier month",-1);
            Later=Quiet(round,DockGlass.Icon(16,DockGlass.Line("m9 18 6-6-6-6",2.2)),"Later month",1);
            today=new Button{Template=pill,Content=new TextBlock{Text="Today",FontSize=12.5},Foreground=Brushes.White,Background=DockGlass.Solid(26,255,255,255),Height=30,Padding=new Thickness(13,0,13,1),Focusable=false,Margin=new Thickness(0,0,6,0),VerticalAlignment=VerticalAlignment.Center};
            AutomationProperties.SetName(today,"Go to today");today.Click+=delegate{Turn(DateTime.Today);};
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(0,0,5,0)};
            buttons.Children.Add(today);buttons.Children.Add(Earlier);buttons.Children.Add(Later);
            var header=new DockPanel{Margin=new Thickness(0,0,0,14)};DockPanel.SetDock(buttons,Dock.Right);
            header.Children.Add(buttons);header.Children.Add(title);
            names=new UniformGrid{Columns=7,Rows=1,Margin=new Thickness(0,0,0,4)};
            days=new UniformGrid{Columns=7,Rows=6,Height=Row*6};
            var stack=new StackPanel{Width=322};stack.Children.Add(eyebrow);stack.Children.Add(header);stack.Children.Add(names);stack.Children.Add(days);
            card=new Border{Child=stack,Padding=new Thickness(15,18,15,12),CornerRadius=new CornerRadius(22),BorderThickness=new Thickness(1),
                Background=DockGlass.Panel(),BorderBrush=DockGlass.Edge(100),RenderTransform=slide,Opacity=0,CacheMode=new BitmapCache(1.25){SnapsToDevicePixels=true}};
            // Room for the motion below and above the card.
            Content=new Grid{Children={card}};card.Margin=new Thickness(0,Travel,0,Travel);
            card.MouseWheel+=delegate(object sender,MouseWheelEventArgs e){Turn(month.AddMonths(e.Delta>0?-1:1));e.Handled=true;};
            Fill(DateTime.Today);
        }
        private const double Travel=12;
        private Button Quiet(ControlTemplate template,FrameworkElement icon,string name,int step){
            var button=new Button{Template=template,Content=icon,Width=32,Height=32,Focusable=false,Background=DockGlass.Solid(26,255,255,255),Margin=new Thickness(2,0,2,0)};
            AutomationProperties.SetName(button,name);button.Click+=delegate{Turn(month.AddMonths(step));};return button;
        }
        internal void DayChanged(){if(IsOpen)Fill(month);}
        private void Turn(DateTime to){if(to.Year<1901 || to.Year>2199)return;Fill(to);}
        private void Fill(DateTime to){
            month=new DateTime(to.Year,to.Month,1);var culture=CultureInfo.CurrentCulture;var now=DateTime.Today;
            eyebrow.Text=ClockText.Spaced(now.ToString("dddd",culture).ToUpper(culture)+" · "+now.ToString(culture.DateTimeFormat.MonthDayPattern,culture).ToUpper(culture));
            title.Text=month.ToString("MMMM yyyy",culture);
            today.Visibility=month.Year==now.Year && month.Month==now.Month?Visibility.Hidden:Visibility.Visible;
            var first=culture.DateTimeFormat.FirstDayOfWeek;names.Children.Clear();days.Children.Clear();
            for(int n=0;n<7;n++)names.Children.Add(new TextBlock{Text=culture.DateTimeFormat.ShortestDayNames[((int)first+n)%7].ToUpper(culture),FontSize=10.5,TextAlignment=TextAlignment.Center,Foreground=DockGlass.Solid(255,168,184,196)});
            var start=ClockText.Start(month,first);
            for(int n=0;n<42;n++){
                var day=start.AddDays(n);bool inside=day.Month==month.Month,current=day==now;
                var text=new TextBlock{Text=day.Day.ToString(culture),FontSize=13.5,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                    FontWeight=current?FontWeights.SemiBold:FontWeights.Normal,
                    Foreground=current?DockGlass.Solid(255,18,32,40):inside?DockGlass.Solid(255,236,241,245):DockGlass.Solid(105,200,214,224)};
                var mark=new Border{Width=32,Height=32,CornerRadius=new CornerRadius(16),Child=text,Tag=day,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                    Background=current?DockGlass.Solid(255,DockGlass.Mint.R,DockGlass.Mint.G,DockGlass.Mint.B):Brushes.Transparent};
                AutomationProperties.SetName(mark,day.ToString("D",culture));days.Children.Add(mark);
            }
        }
        // Right-aligned with the bar, above it, or below it when the bar is at the top.
        internal void Show(Drawing.Rectangle bar,Drawing.Rectangle screen,double dpi,bool below,Func<Drawing.Point,bool> opener){
            Fill(DateTime.Today);generation++;down=below;
            var content=(UIElement)Content;content.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            int w=(int)Math.Ceiling(content.DesiredSize.Width*dpi),h=(int)Math.Ceiling(content.DesiredSize.Height*dpi),gap=(int)Math.Round((10-Travel)*dpi);
            int x=Math.Max(screen.Left,Math.Min(bar.Right-w,screen.Right-w)),y=below?bar.Bottom+gap:bar.Top-h-gap;
            slide.BeginAnimation(TranslateTransform.YProperty,null);card.BeginAnimation(OpacityProperty,null);
            slide.Y=down?-Travel:Travel;card.Opacity=0;
            Open(new Drawing.Rectangle(x,y,w,h),dpi,opener);
            WhenDrawn(delegate{
                Move(0,1,220,EasingMode.EaseOut);int now=generation;
                var rest=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(240)};
                rest.Tick+=delegate{rest.Stop();if(IsOpen && generation==now)Shape(new KeyValuePair<Rect,double>(new Rect(0,Travel,card.ActualWidth,card.ActualHeight),card.CornerRadius.TopLeft));};rest.Start();
            });
        }
        private void Move(double y,double opacity,int length,EasingMode mode){
            var time=TimeSpan.FromMilliseconds(length);
            slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(y,time){EasingFunction=new CubicEase{EasingMode=mode}});
            card.BeginAnimation(OpacityProperty,new DoubleAnimation(opacity,time));
        }
        protected override void Leave(){
            Shape();int now=generation;Move(down?-Travel:Travel,0,140,EasingMode.EaseIn);
            var end=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(155)};
            end.Tick+=delegate{end.Stop();if(!IsOpen && generation==now)Vanish();};end.Start();
        }
    }
}
