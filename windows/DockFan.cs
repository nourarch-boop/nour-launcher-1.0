using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Drawing=System.Drawing;

namespace NourLauncher {
    internal sealed partial class Menu {
        internal const string RecentApps="Recent apps",FavoriteApps="Favorites";
        internal event Action ShelvesChanged;
        // The apps of the dock's stack. Recent apps are filled up with favorites.
        internal List<Entry> StackApps(Func<Entry,bool> skip){
            IEnumerable<string> ids=Prefs.DockStackSource==FavoriteApps?Prefs.Favorites:Prefs.Recent.Concat(Prefs.Favorites);
            string self=Assembly.GetExecutingAssembly().Location;int wanted=Math.Max(1,Math.Min(10,Prefs.DockStackCount));
            var result=new List<Entry>();
            foreach(string id in ids.Distinct(StringComparer.OrdinalIgnoreCase)){
                var entry=FindEntry(id);
                if(entry==null || DockTask.Equal(entry.Executable,self) || skip(entry))continue;
                result.Add(entry);
                if(result.Count==wanted)break;
            }
            return result;
        }
        // The listed app a program belongs to, also when its window or a shortcut uses another
        // program of the same app. Only for telling apps apart, never for launching one.
        // One program can be listed several times, for example to start with a new document.
        internal List<Entry> AppsOf(string executable,string title){
            var found=all.Where(e=>DockTask.Equal(e.Executable,executable)).ToList();
            if(found.Count>0)return found;
            string folder=Folder(executable);
            if(folder==null || executable.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows),StringComparison.OrdinalIgnoreCase))return found;
            var near=all.Where(e=>DockTask.Equal(Folder(e.Executable),folder)).ToList();
            if(near.Select(e=>e.Executable).Distinct(StringComparer.OrdinalIgnoreCase).Count()==1)return near;
            var named=all.Where(e=>DockTask.Equal(e.Name,title) && Folder(e.Executable)!=null && executable.StartsWith(Folder(e.Executable)+"\\",StringComparison.OrdinalIgnoreCase)).ToList();
            return named.Count==1?named:found;
        }
        // The one to list as recently opened: of several, the one named like the program's folder.
        internal static Entry MainApp(List<Entry> apps){
            return apps.Count==1?apps[0]:apps.FirstOrDefault(e=>!String.IsNullOrEmpty(e.Name) && ("\\"+Folder(e.Executable)+"\\").IndexOf("\\"+e.Name+"\\",StringComparison.OrdinalIgnoreCase)>=0);
        }
        private static string Folder(string path){
            try{return String.IsNullOrEmpty(path)?null:System.IO.Path.GetDirectoryName(path);}
            catch(ArgumentException){return null;}catch(System.IO.PathTooLongException){return null;}
        }
        internal void NoteOpened(Entry entry){
            if(entry==null || (Prefs.Recent.Count>0 && DockTask.Equal(Prefs.Recent[0],entry.Id)))return;
            Prefs.Recent.RemoveAll(id=>DockTask.Equal(id,entry.Id));Prefs.Recent.Insert(0,entry.Id);
            if(Prefs.Recent.Count>16)Prefs.Recent.RemoveRange(16,Prefs.Recent.Count-16);
            RenderShelves();Changed();
        }
    }
    // Recent apps on glass discs that fan out of the dock along a gentle curve.
    internal sealed class AppFan:DockPopup {
        private readonly Canvas canvas=new Canvas();
        private readonly Border label;
        private readonly TextBlock caption;
        private readonly List<Disc> discs=new List<Disc>();
        private int generation;
        private sealed class Disc {
            internal Button Button;internal Vector Offset;
            internal TranslateTransform Move;internal ScaleTransform Grow;
        }
        internal int Count {get{return discs.Count;}}
        internal IEnumerable<Button> Buttons {get{return discs.Select(d=>d.Button);}}
        internal AppFan():base("Nour dock apps"){
            caption=new TextBlock{FontSize=13,Foreground=Brushes.White,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=LabelRoom-50};
            label=new Border{Child=caption,Background=DockGlass.Panel(),BorderBrush=DockGlass.Edge(100),BorderThickness=new Thickness(1),
                CornerRadius=new CornerRadius(15),Padding=new Thickness(13,5,13,6),Visibility=Visibility.Hidden,IsHitTestVisible=false};
            Panel.SetZIndex(label,20);
            Content=canvas;
        }
        private const double LabelRoom=250;
        internal static double DiscSize(double icon){return Math.Round(icon*1.46);}
        private const double Gap=8;
        internal static double Step(double icon){return DiscSize(icon)+Gap;}
        // Where the discs rest, measured from the centre of the dock's stack icon. They lie on a
        // circle that leaves the dock at a right angle, so they stay evenly spaced on the curve.
        // face is the distance to the outer side of the dock, which the first disc keeps clear of.
        // room is the free distance up to the far edge; before and after to each side of the icon.
        internal static List<Vector> Plan(int count,double icon,string edge,double face,double room,double before,double after){
            double step=Step(icon),half=DiscSize(icon)/2,radius=17*step,lead=Math.Max(0,face+half+Gap-step);
            var along=edge=="Top"?new Vector(0,1):edge=="Left"?new Vector(1,0):edge=="Right"?new Vector(-1,0):new Vector(0,-1);
            bool upright=along.X==0;
            var side=upright?new Vector(1,0):new Vector(0,-1);
            int fits=(int)Math.Floor((room-lead-half-Gap)/step);
            count=Math.Max(0,Math.Min(count,fits));
            double drift=radius*(1-Math.Cos(count*step/radius))+half+Gap;
            // Curve to the other side when this one has no space.
            if(drift>(upright?after:before) && (upright?before:after)>=drift)side=-side;
            var result=new List<Vector>();
            for(int n=1;n<=count;n++){
                double turn=n*step/radius;
                result.Add(along*(lead+radius*Math.Sin(turn))+side*(radius*(1-Math.Cos(turn))));
            }
            return result;
        }
        // centre is the middle of the stack icon and face the distance from it to the outer side of
        // the dock, in screen pixels.
        internal void Show(List<Entry> apps,Drawing.Point centre,double face,Drawing.Rectangle screen,double dpi,Preferences p,
            Func<Drawing.Point,bool> opener,Action<Entry> launch,Action<Entry> pin){
            bool upright=p.DockPosition!="Left" && p.DockPosition!="Right";
            double room=(p.DockPosition=="Top"?screen.Bottom-centre.Y:p.DockPosition=="Left"?screen.Right-centre.X:p.DockPosition=="Right"?centre.X-screen.Left:centre.Y-screen.Top)/dpi;
            double before=(upright?centre.X-screen.Left:centre.Y-screen.Top)/dpi,after=(upright?screen.Right-centre.X:screen.Bottom-centre.Y)/dpi;
            var plan=Plan(apps.Count,p.DockIconSize,p.DockPosition,face/dpi,room,before,after);
            if(plan.Count==0)return;
            generation++;settled=false;canvas.Children.Clear();discs.Clear();label.Visibility=Visibility.Hidden;canvas.Children.Add(label);
            double size=DiscSize(p.DockIconSize),reach=size*.62;
            var box=new Rect(-reach,-reach,reach*2,reach*2);
            foreach(var offset in plan)box.Union(new Rect(offset.X-reach,offset.Y-reach,reach*2,reach*2));
            bool labelRight=upright && plan[plan.Count-1].X<0;
            if(upright){if(!labelRight)box.X-=LabelRoom;box.Width+=LabelRoom;}
            else{box.X-=LabelRoom/2;box.Width+=LabelRoom;box.Y-=44;box.Height+=44;}
            for(int n=0;n<plan.Count;n++){
                var disc=MakeDisc(apps[n],plan[n],size,p,launch,pin,upright,labelRight,box);
                discs.Add(disc);canvas.Children.Add(disc.Button);
                Canvas.SetLeft(disc.Button,plan[n].X-size/2-box.X);Canvas.SetTop(disc.Button,plan[n].Y-size/2-box.Y);
                // The nearest disc lies on top while they leave the dock.
                Panel.SetZIndex(disc.Button,plan.Count-n);
            }
            Open(new Drawing.Rectangle(centre.X+(int)Math.Round(box.X*dpi),centre.Y+(int)Math.Round(box.Y*dpi),
                (int)Math.Ceiling(box.Width*dpi),(int)Math.Ceiling(box.Height*dpi)),dpi,opener);
            corner=box.TopLeft;reachOf=size/2*(p.DockMagnify?1.1:1);
            // The first frames build the pictures of the discs; the motion starts after them.
            WhenDrawn(Enter);
        }
        private Point corner;private double reachOf;
        // Clicks between the discs belong to the window behind.
        private void Trim(){
            var shapes=discs.Select(d=>new KeyValuePair<Rect,double>(new Rect(d.Offset.X-corner.X-reachOf,d.Offset.Y-corner.Y-reachOf,reachOf*2,reachOf*2),reachOf)).ToList();
            if(label.Visibility==Visibility.Visible)shapes.Add(new KeyValuePair<Rect,double>(new Rect(new Point(Canvas.GetLeft(label),Canvas.GetTop(label)),label.DesiredSize),15));
            Shape(shapes.ToArray());
        }
        private bool settled;
        private Disc MakeDisc(Entry entry,Vector offset,double size,Preferences p,Action<Entry> launch,Action<Entry> pin,bool upright,bool labelRight,Rect box){
            var glass=new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size/2),BorderThickness=new Thickness(1),
                Background=DockGlass.Fill(p.DockOpacity),BorderBrush=DockGlass.Edge(p.DockOpacity)};
            var shine=new Border{CornerRadius=new CornerRadius(size/2),Background=Brushes.Transparent,Child=Picture(entry,p.DockIconSize*.86)};
            glass.Child=shine;
            var hover=new ScaleTransform(1,1);glass.RenderTransform=hover;glass.RenderTransformOrigin=new Point(.5,.5);
            var grow=new ScaleTransform(.4,.4);var move=new TranslateTransform(-offset.X,-offset.Y);
            var both=new TransformGroup();both.Children.Add(grow);both.Children.Add(move);
            var button=new Button{Content=glass,Template=Bare,Focusable=false,Opacity=0,RenderTransform=both,RenderTransformOrigin=new Point(.5,.5),Cursor=Cursors.Arrow,
                CacheMode=new BitmapCache(1.2){SnapsToDevicePixels=false}};
            AutomationProperties.SetName(button,entry.Name);
            var time=TimeSpan.FromMilliseconds(p.DockAnimation);
            button.MouseEnter+=delegate{
                shine.Background=DockGlass.Solid(34,255,255,255);
                if(p.DockMagnify){hover.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(1.1,time));hover.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(1.1,time));}
                if(IsOpen)Tell(entry.Name,offset,size,upright,labelRight,box);
            };
            button.MouseLeave+=delegate{
                shine.Background=Brushes.Transparent;label.Visibility=Visibility.Hidden;if(settled && IsOpen)Trim();
                hover.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(1,time));hover.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(1,time));
            };
            button.Click+=delegate{if(!IsOpen)return;Dismiss();launch(entry);};
            var context=new ContextMenu();
            DockWindow.AddContext(context,"Open",delegate{Dismiss();launch(entry);});
            DockWindow.AddContext(context,"Pin to dock",delegate{Dismiss();pin(entry);});
            button.ContextMenu=context;
            return new Disc{Button=button,Offset=offset,Move=move,Grow=grow};
        }
        internal static FrameworkElement Picture(Entry entry,double size){
            if(entry.Icon==null)return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size*.2),Background=DockGlass.Solid(120,116,152,170),
                Child=new TextBlock{Text=String.IsNullOrEmpty(entry.Name)?"?":entry.Name.Substring(0,1),FontSize=size*.55,Foreground=Brushes.White,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
            var image=new Image{Source=entry.Icon,Width=size,Height=size,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            RenderOptions.SetBitmapScalingMode(image,BitmapScalingMode.HighQuality);return image;
        }
        private static readonly ControlTemplate Bare=new ControlTemplate(typeof(Button)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))};
        private void Tell(string name,Vector offset,double size,bool upright,bool right,Rect box){
            caption.Text=name;label.Visibility=Visibility.Visible;
            // The new text would otherwise only be measured with the next layout.
            label.InvalidateMeasure();label.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            var wide=label.DesiredSize;double x=offset.X-box.X,y=offset.Y-box.Y;
            if(upright){Canvas.SetLeft(label,right?x+size/2+12:x-size/2-12-wide.Width);Canvas.SetTop(label,y-wide.Height/2);}
            else{Canvas.SetLeft(label,x-wide.Width/2);Canvas.SetTop(label,y-size/2-8-wide.Height);}
            if(settled)Trim();
        }
        private static void Run(Animatable target,DependencyProperty property,double to,int length,int wait,IEasingFunction ease){
            target.BeginAnimation(property,new DoubleAnimation(to,TimeSpan.FromMilliseconds(length)){BeginTime=TimeSpan.FromMilliseconds(wait),EasingFunction=ease});
        }
        private void Enter(){
            var ease=new BackEase{Amplitude=.28,EasingMode=EasingMode.EaseOut};int now=generation;
            var rest=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(380+discs.Count*16)};
            rest.Tick+=delegate{rest.Stop();if(IsOpen && generation==now){settled=true;Trim();}};rest.Start();
            for(int n=0;n<discs.Count;n++){
                var disc=discs[n];int wait=n*16;
                Run(disc.Move,TranslateTransform.XProperty,0,360,wait,ease);Run(disc.Move,TranslateTransform.YProperty,0,360,wait,ease);
                Run(disc.Grow,ScaleTransform.ScaleXProperty,1,360,wait,ease);Run(disc.Grow,ScaleTransform.ScaleYProperty,1,360,wait,ease);
                disc.Button.BeginAnimation(OpacityProperty,new DoubleAnimation(1,TimeSpan.FromMilliseconds(120)){BeginTime=TimeSpan.FromMilliseconds(wait)});
            }
        }
        protected override void Leave(){
            label.Visibility=Visibility.Hidden;settled=false;Shape();
            int now=generation;var ease=new CubicEase{EasingMode=EasingMode.EaseIn};
            foreach(var disc in discs){
                Run(disc.Move,TranslateTransform.XProperty,-disc.Offset.X,200,0,ease);Run(disc.Move,TranslateTransform.YProperty,-disc.Offset.Y,200,0,ease);
                Run(disc.Grow,ScaleTransform.ScaleXProperty,.4,200,0,ease);Run(disc.Grow,ScaleTransform.ScaleYProperty,.4,200,0,ease);
                disc.Button.BeginAnimation(OpacityProperty,new DoubleAnimation(0,TimeSpan.FromMilliseconds(90)){BeginTime=TimeSpan.FromMilliseconds(110)});
            }
            var end=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(215)};
            end.Tick+=delegate{end.Stop();if(!IsOpen && generation==now)Vanish();};end.Start();
        }
        protected override bool MenuOpen(){return discs.Any(d=>d.Button.ContextMenu.IsOpen);}
        // The picture on the dock: the first four apps on a disc, or an arrow while the fan is open.
        internal static FrameworkElement Tile(List<Entry> apps,double size,string edge,bool open){
            var disc=new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size/2),BorderThickness=new Thickness(1),
                Background=DockGlass.Solid(38,255,255,255),BorderBrush=DockGlass.Solid(92,225,238,248)};
            if(open){
                var arrow=DockGlass.Icon(size*.5,DockGlass.Line(edge=="Top"?"m18 15-6-6-6 6":edge=="Left"?"m15 18-6-6 6-6":edge=="Right"?"m9 18 6-6-6-6":"m6 9 6 6 6-6",2.2));
                disc.Child=arrow;return disc;
            }
            var grid=new UniformGrid{Rows=2,Columns=2,Width=size*.68,Height=size*.68,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            foreach(var app in apps.Take(4))grid.Children.Add(Picture(app,size*.285));
            disc.Child=grid;return disc;
        }
    }
}
