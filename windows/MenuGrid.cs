using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace NourLauncher {
    // One grid for the whole launcher. Every card has icons of the same size, starts them at the edge
    // its heading starts at, and ends a full row at the other edge. The applications and the recent
    // apps below them share their columns, and the three cards at the bottom share their height.
    internal sealed partial class Menu {
        // How far the lists reach past the outer icons, for their names. The cards leave a little more.
        private const double Bleed=30;
        private static readonly Brush Face=BrushFor("#24FFFFFF"),FaceOver=BrushFor("#40FFFFFF");
        private WrapPanel system;
        private double IconScale {get{return Prefs.IconSize/100.0;}}
        private double IconEdge {get{return (CleanGrid?54:40)*IconScale;}}
        private double RowHeight {get{return IconEdge+(Prefs.ShowNames?58:28)+Prefs.GridSpacingY;}}
        private double BottomHeight {get{return IconEdge+(Prefs.ShowNames?90:74);}}
        private double SizeOf(string kind){return kind=="list"?26*IconScale:IconEdge;}
        private static FrameworkElement Icon(Button tile){return (FrameworkElement)((StackPanel)tile.Content).Children[0];}
        private static TextBlock Caption(Button tile){return (TextBlock)((StackPanel)tile.Content).Children[1];}

        private Button Tile(Entry entry,string kind){
            var button=Tile(new IconView(IconView.Choose(entry,Prefs.IconTiles),entry.Name,Prefs.IconTiles,SizeOf(kind)),entry.Name,kind);
            button.Tag=entry;button.Click+=delegate{Launch(entry);};
            button.ContextMenuOpening+=delegate{
                var menu=button.ContextMenu;menu.Items.Clear();
                bool pinned=Prefs.Favorites.Contains(entry.Id);
                AddCommand(menu,pinned?"Unpin from favourites":"Pin to favourites",delegate{Pin(entry.Id,!pinned);});
                AddCommand(menu,"Pin to desktop dock",delegate{if(DockPinRequested!=null)DockPinRequested(entry);}).IsEnabled=DockPinRequested!=null;
                menu.Items.Add(new Separator());
                AddCommand(menu,"Hide from launcher",delegate{HideApp(entry);});
            };
            button.ContextMenu=NourLook.RightClick();
            return button;
        }
        private static MenuItem AddCommand(ContextMenu menu,string title,Action click){
            var item=new MenuItem{Header=title};item.Click+=delegate{click();};menu.Items.Add(item);return item;
        }
        private Button Folder(string name,IEnumerable<Entry> apps){
            var button=Tile(new IconView(apps.Select(app=>IconView.Choose(app,Prefs.IconTiles)),IconEdge),name,"grid");
            Label(button,name+" folder");button.Click+=delegate{folderCategory=name;Filter();};
            return button;
        }
        private Button Tile(IconView icon,string name,string kind){
            bool row=kind=="list",single=row || kind=="recent";
            // The grid needs room above its icons for the one that comes closer. The other lists have it already.
            var content=new StackPanel{Orientation=row?Orientation.Horizontal:Orientation.Vertical,Margin=new Thickness(0,kind=="grid"?8:0,0,0)};
            icon.Margin=row?new Thickness(0,0,14,0):new Thickness(0,0,0,8);content.Children.Add(icon);
            content.Children.Add(new TextBlock{Text=name,FontSize=row?13:12,LineHeight=16,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                TextAlignment=row?TextAlignment.Left:TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,
                TextWrapping=single?TextWrapping.NoWrap:TextWrapping.Wrap,MaxHeight=single?16:32,
                Visibility=Prefs.ShowNames?Visibility.Visible:Visibility.Collapsed});
            var button=new Button{Content=content,ToolTip=name,HorizontalContentAlignment=row?HorizontalAlignment.Left:HorizontalAlignment.Center,FocusVisualStyle=null};
            if(row)button.Padding=new Thickness(10,3,10,3);
            else{button.Style=(Style)Window.FindResource("Tile");Lift(button,icon);}
            Label(button,name);SizeTile(button,kind);return button;
        }
        // The icon comes a little closer under the pointer and gives way when it is pressed.
        private static void Lift(Button button,FrameworkElement face){
            var scale=new ScaleTransform(1,1);face.RenderTransform=scale;face.RenderTransformOrigin=new Point(.5,.5);
            Action<double,int> to=(value,time)=>{
                var motion=new DoubleAnimation(value,TimeSpan.FromMilliseconds(time)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}};
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,motion);scale.BeginAnimation(ScaleTransform.ScaleYProperty,motion);
            };
            button.MouseEnter+=delegate{to(1.08,180);};
            button.MouseLeave+=delegate{to(1,220);};
            button.PreviewMouseLeftButtonDown+=delegate{to(.95,90);};
            button.PreviewMouseLeftButtonUp+=delegate{to(button.IsMouseOver?1.08:1,180);};
        }
        private void SizeTile(Button button,string kind){
            bool row=kind=="list";double size=SizeOf(kind);
            var icon=Icon(button);icon.Width=icon.Height=size;
            button.Height=row?size+14:kind=="recent"?size+(Prefs.ShowNames?26:4):RowHeight;
            if(row)Caption(button).SetBinding(FrameworkElement.MaxWidthProperty,new Binding("ActualWidth"){Source=scroll,Converter=new CaptionWidthConverter(),ConverterParameter=size});
        }
        private sealed class CaptionWidthConverter:IValueConverter {
            public object Convert(object value,Type t,object p,CultureInfo c){return Math.Max(20,(double)value-2*Bleed-26-(double)p);}
            public object ConvertBack(object value,Type t,object p,CultureInfo c){throw new NotSupportedException();}
        }
        private void ResizeIcons(bool save){
            Prefs.IconSize=Get<Slider>("IconSize").Value;
            Get<TextBlock>("IconSizeValue").Text=Math.Round(Prefs.IconSize)+"%";
            foreach(Button b in applications.Children)SizeTile(b,Prefs.ListMode?"list":"grid");
            foreach(Button b in favorites.Children)SizeTile(b,"favorite");
            foreach(Button b in recents.Children)SizeTile(b,"recent");
            LevelCards();SizeTiles();
            if(save)Changed();
        }
        // The cards for system, recent apps and settings are one row.
        private void LevelCards(){
            var recent=Get<RowDefinition>("RecentRow");double level=Math.Ceiling(BottomHeight);
            if(Prefs.ShowOverview){
                recent.MinHeight=Math.Min(recent.MaxHeight,level);
                level=Math.Max(recent.MinHeight,Math.Min(recent.MaxHeight,recent.Height.Value));
            }else recent.MinHeight=0;
            foreach(string name in new[]{"SystemRow","LauncherRow"}){
                var row=Get<RowDefinition>(name);if(row.Height.Value!=level)row.Height=new GridLength(level);
            }
            Get<ContentControl>("SideSettings").Margin=new Thickness(0,Math.Max(0,(IconEdge-40)/2),0,0);
        }
        private void FitApplicationRows(){
            // Reserve half the panel outside the scroller. Place whole rows along the
            // bottom when there is room, without clipping a row on compact screens.
            double space=Get<Grid>("ApplicationViewport").ActualHeight;
            double row=applications.Children.Count==0?0:((FrameworkElement)applications.Children[0]).Height;
            double gap=0;
            if(row>0 && space>=row){
                double rows=Math.Floor((space+.01)/row);
                gap=Math.Max(0,space-rows*row);
            }
            if(Math.Abs(scroll.Margin.Top-gap)>.01)scroll.Margin=new Thickness(0,gap,0,0);
        }
        // The distance between two icons when the first one starts at the left edge and the last one
        // of a full row ends at the right edge.
        private static double Spread(double width,double icon,double least){
            int columns=Math.Max(1,(int)Math.Floor((width-icon)/least+.0001)+1);
            return columns==1?least:(width-icon)/(columns-1);
        }
        // Cells are centred on their icons, so the outer cells begin and end outside the edges. The two
        // spare pixels keep a full row from wrapping when widths are rounded.
        private static Thickness Edges(double icon,double pitch,double bleed){
            double side=bleed+(icon-pitch)/2;return new Thickness(side,0,side-2,0);
        }
        // Every name is as wide as the next, however short, and reaches equally far on both sides.
        // Otherwise its length would decide to which pixel the icon above it is rounded.
        private static double NameWidth(double icon,double reach){return icon+2*Math.Max(0,Math.Floor(reach));}
        private void SizeCaptions(Panel panel,double pitch){
            double most=NameWidth(IconEdge,Math.Min(Bleed-6,(pitch-8-IconEdge)/2));
            foreach(Button tile in panel.Children)Caption(tile).Width=most;
        }
        private void SizeTiles(){
            FitApplicationRows();
            double icon=IconEdge;var favoriteScroll=Get<ScrollViewer>("FavoriteScroll");
            if(scroll.ActualWidth>1){
                double width=scroll.ActualWidth-2*Bleed,pitch=Spread(width,icon,(CleanGrid?82:64)+icon+Prefs.GridSpacingX);
                if(Prefs.ListMode){applications.ItemWidth=Math.Max(42,width+20);applications.Margin=new Thickness(Bleed-10,0,Bleed-10,0);}
                else{applications.Margin=Edges(icon,pitch,Bleed);applications.ItemWidth=pitch;SizeCaptions(applications,pitch);}
                // The recent apps stand under these columns, also while the applications are a list.
                recents.Margin=Edges(icon,pitch,Bleed);recents.ItemWidth=pitch;SizeCaptions(recents,pitch);
                // They are one row. A width rounded down must not push the last one to a second.
                recents.MinWidth=recents.Children.Count*pitch+2;
            }
            if(favoriteScroll.ActualWidth>1){
                double pitch=Spread(favoriteScroll.ActualWidth-2*Bleed,icon,43+icon);
                favorites.Margin=Edges(icon,pitch,Bleed);favorites.ItemWidth=pitch;SizeCaptions(favorites,pitch);
            }
            double room=Get<Grid>("SystemArea").ActualWidth;
            if(room>1 && system.Children.Count>1){
                double face=Math.Min(icon,(room+8)/system.Children.Count-8),pitch=(room-face)/(system.Children.Count-1);
                system.Margin=Edges(face,pitch,0);system.ItemWidth=pitch;
                foreach(Button button in system.Children){
                    var round=(Border)Icon(button);round.Width=round.Height=face;round.CornerRadius=new CornerRadius(face/2);
                    round.Margin=new Thickness(0,(icon-face)/2,0,8+(icon-face)/2);
                    var sign=(FrameworkElement)round.Child;sign.Width=sign.Height=Math.Round(face*.42);
                    Caption(button).Width=NameWidth(face,(pitch-2-face)/2);
                }
            }
        }
        private void BindGrid(){
            system=Get<WrapPanel>("SystemActions");
            // These lists show no scroll bars. Their own width is current sooner than that of their viewport.
            foreach(string name in new[]{"AppScroll","FavoriteScroll"})
                Get<ScrollViewer>(name).SizeChanged+=delegate(object sender,SizeChangedEventArgs e){if(e.WidthChanged)SizeTiles();};
            Get<Grid>("SystemArea").SizeChanged+=delegate{SizeTiles();};
            Get<Grid>("ApplicationViewport").SizeChanged+=delegate{FitApplicationRows();};
            // While its upper edge is dragged, the cards beside it follow.
            Get<Border>("RecentCard").SizeChanged+=delegate{LevelCards();};
            foreach(string label in new[]{"FavoritesLabel:Favourites","SystemLabel:System","RecentLabel:Recent apps","CategoriesLabel:Categories","LauncherLabel:Launcher"}){
                var parts=label.Split(':');NourLook.Caps(Get<TextBlock>(parts[0]),parts[1]);
            }
            Put("SearchIcon","Search",16);Put("SettingsIcon","Settings",17);Put("CloseIcon","Close",16);Put("GridIcon","All applications",16);Put("ListIcon","List",16);
            foreach(string name in new[]{"Lock","Sleep","Sign out","Restart","Shut down"})AddSystem(name);
        }
        private void Put(string place,string glyph,double size){Get<ContentControl>(place).Content=Glyph(glyph,size);}
        private static FrameworkElement Glyph(string name,double size){string line;return DockGlass.Icon(size,DockGlass.Line(Glyphs.TryGetValue(name,out line)?line:Glyphs["Other"],1.8));}
        private void AddSystem(string name){
            var round=new Border{Background=Face,Child=Glyph(name,17)};var content=new StackPanel();content.Children.Add(round);
            content.Children.Add(new TextBlock{Text=name,FontSize=12,LineHeight=16,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,TextAlignment=TextAlignment.Center,TextWrapping=TextWrapping.Wrap,MaxHeight=32});
            var button=new Button{Content=content,Style=(Style)Window.FindResource("Tile"),HorizontalContentAlignment=HorizontalAlignment.Center,FocusVisualStyle=null};
            button.MouseEnter+=delegate{round.Background=FaceOver;};button.MouseLeave+=delegate{round.Background=Face;};Lift(button,round);
            Label(button,name);button.Click+=delegate{SystemAction(name);};system.Children.Add(button);
        }
        // Lucide line icons, by the name of the category or command they stand for.
        private static readonly Dictionary<string,string> Glyphs=new Dictionary<string,string>{
            {"All applications","M4 3h5a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1zM15 3h5a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1h-5a1 1 0 0 1-1-1V4a1 1 0 0 1 1-1zM15 14h5a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1h-5a1 1 0 0 1-1-1v-5a1 1 0 0 1 1-1zM4 14h5a1 1 0 0 1 1 1v5a1 1 0 0 1-1 1H4a1 1 0 0 1-1-1v-5a1 1 0 0 1 1-1z"},
            // Nour means light.
            {Catalog.NourCategory,"M16 12a4 4 0 1 1-8 0 4 4 0 0 1 8 0zM12 2v2M12 20v2M4.93 4.93l1.41 1.41M17.66 17.66l1.41 1.41M2 12h2M20 12h2M6.34 17.66l-1.41 1.41M19.07 4.93l-1.41 1.41"},
            {"Internet","M12 2a10 10 0 1 0 0 20 10 10 0 0 0 0-20M2 12h20M12 2a14.5 14.5 0 0 0 0 20 14.5 14.5 0 0 0 0-20"},
            {"Communication","M7.9 20A9 9 0 1 0 4 16.1L2 22Z"},
            {"Creative","M12 2C6.5 2 2 6.5 2 12s4.5 10 10 10c.926 0 1.648-.746 1.648-1.688 0-.437-.18-.835-.437-1.125-.29-.289-.438-.652-.438-1.125a1.64 1.64 0 0 1 1.668-1.668h1.996c3.051 0 5.555-2.503 5.555-5.554C21.965 6.012 17.461 2 12 2zM13.5 6.5h.01M17.5 10.5h.01M8.5 7.5h.01M6.5 12.5h.01"},
            {"Media","M9 18V5l12-2v13M9 18a3 3 0 1 1-6 0 3 3 0 0 1 6 0zM21 16a3 3 0 1 1-6 0 3 3 0 0 1 6 0z"},
            {"Productivity","M16 20V4a2 2 0 0 0-2-2h-4a2 2 0 0 0-2 2v16M4 6h16a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2z"},
            {"Development","m18 16 4-4-4-4M6 8l-4 4 4 4M14.5 4l-5 16"},
            {"Games","M6 11h4M8 9v4M15 12h.01M18 10h.01M17.32 5H6.68a4 4 0 0 0-3.978 3.59c-.006.052-.01.101-.017.152C2.604 9.416 2 14.456 2 16a3 3 0 0 0 3 3c1 0 1.5-.5 2-1l1.414-1.414A2 2 0 0 1 9.828 16h4.344a2 2 0 0 1 1.414.586L17 18c.5.5 1 1 2 1a3 3 0 0 0 3-3c0-1.545-.604-6.584-.685-7.258-.007-.05-.011-.1-.017-.151A4 4 0 0 0 17.32 5z"},
            {"System","M4 3h16a2 2 0 0 1 2 2v10a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2zM8 21h8M12 17v4"},
            {"Other","M21 8a2 2 0 0 0-1-1.73l-7-4a2 2 0 0 0-2 0l-7 4A2 2 0 0 0 3 8v8a2 2 0 0 0 1 1.73l7 4a2 2 0 0 0 2 0l7-4A2 2 0 0 0 21 16ZM3.3 7l8.7 5 8.7-5M12 22V12"},
            {"Lock","M5 11h14a2 2 0 0 1 2 2v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-7a2 2 0 0 1 2-2zM7 11V7a5 5 0 0 1 10 0v4"},
            {"Sleep","M12 3a6 6 0 0 0 9 9 9 9 0 1 1-9-9Z"},
            {"Sign out","M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4M16 17l5-5-5-5M21 12H9"},
            {"Restart","M21 12a9 9 0 1 1-9-9c2.52 0 4.93 1 6.74 2.74L21 8M21 3v5h-5"},
            {"Shut down","M12 2v10M18.4 6.6a9 9 0 1 1-12.77.04"},
            {"Search","M19 11a8 8 0 1 1-16 0 8 8 0 0 1 16 0zM21 21l-4.3-4.3"},
            {"Settings","M21 4h-7M10 4H3M21 12h-9M8 12H3M21 20h-5M12 20H3M14 2v4M8 10v4M16 18v4"},
            {"Close","M18 6 6 18M6 6l12 12"},
            {"List","M8 6h13M8 12h13M8 18h13M3 6h.01M3 12h.01M3 18h.01"}};
    }
}
