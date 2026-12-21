using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace NourLauncher {
    internal sealed partial class Menu {
        private Entry pressedApp;
        private Point pressPoint;
        private bool pressedEmpty;
        private Border favoritesCard,searchCard,dragBadge,dropMarker;
        private Canvas dragLayer;

        private void BindPointerGestures() {
            favoritesCard=Get<Border>("FavCard");searchCard=Get<Border>("SearchCard");
            dragBadge=Get<Border>("DragBadge");dropMarker=Get<Border>("DropMarker");dragLayer=Get<Canvas>("DragLayer");
            Window.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(SettingsOpen || e.Handled)return;
                BeginPointer(e.GetPosition(Window));
            };
            Window.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
                if(pressedApp==null && !pressedEmpty)return;
                if(e.LeftButton!=MouseButtonState.Pressed)return;
                if(MovePointer(e.GetPosition(Window)))e.Handled=true;
            };
            Window.PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){
                if(EndPointer(e.GetPosition(Window)))e.Handled=true;
            };
            Window.LostMouseCapture+=delegate(object sender,MouseEventArgs e){
                if(dragging && e.OriginalSource==Window && Mouse.Captured!=Window)ResetPointerGesture();
            };
        }

        private static DependencyObject ParentOf(DependencyObject item) {
            if(item is Visual || item is Visual3D)return VisualTreeHelper.GetParent(item);
            return LogicalTreeHelper.GetParent(item);
        }

        // ScrollViewer content and card backgrounds count as empty; their scrollbars and controls do not.
        private DependencyObject ControlAt(Point point) {
            for(var node=Window.InputHitTest(point) as DependencyObject;node!=null;node=ParentOf(node)){
                if(node is ButtonBase || node is TextBoxBase || node is RangeBase || node is Thumb || node==searchCard)return node;
            }
            return null;
        }
        private void BeginPointer(Point point) {
            ResetPointerGesture();
            pressPoint=point;
            var control=ControlAt(point);
            var button=control as Button;
            pressedApp=button==null?null:button.Tag as Entry;
            pressedEmpty=control==null;
            if(control==searchCard)search.Focus();
        }
        private bool HasMoved(Point point) {
            return Math.Abs(point.X-pressPoint.X)>=SystemParameters.MinimumHorizontalDragDistance ||
                Math.Abs(point.Y-pressPoint.Y)>=SystemParameters.MinimumVerticalDragDistance;
        }
        private bool MovePointer(Point point) {
            if(!dragging && HasMoved(point)){
                pressedEmpty=false;
                if(pressedApp==null)return false;
                // Take capture away from the button once this is a drag, before its click-on-release logic.
                dragging=true;
                Get<TextBlock>("DragName").Text=pressedApp.Name;
                Get<Image>("DragIcon").Source=IconView.Choose(pressedApp,Prefs.IconTiles);
                ShowIf(Get<Border>("DragFallback"),pressedApp.Icon==null);
                if(pressedApp.Icon==null)Get<TextBlock>("DragInitial").Text=pressedApp.Name.Substring(0,1);
                if(!Mouse.Capture(Window) || !dragging){ResetPointerGesture();return false;}
                ShowIf(dragBadge,true);
            }
            if(!dragging)return false;
            Point local=Window.TranslatePoint(point,dragLayer);
            Canvas.SetLeft(dragBadge,Math.Max(0,Math.Min(local.X+12,dragLayer.ActualWidth-dragBadge.ActualWidth)));
            Canvas.SetTop(dragBadge,Math.Max(0,Math.Min(local.Y+14,dragLayer.ActualHeight-dragBadge.ActualHeight)));
            Button target;bool after;
            bool inside=DropAt(point,out target,out after);
            if(inside)favoritesCard.BorderBrush=Accent;else favoritesCard.ClearValue(Border.BorderBrushProperty);
            ShowIf(dropMarker,target!=null);
            if(target!=null){
                double edge=after?target.ActualWidth:0;
                Point top=target.TranslatePoint(new Point(edge,4),dragLayer);
                Point bottom=target.TranslatePoint(new Point(edge,target.ActualHeight-4),dragLayer);
                Canvas.SetLeft(dropMarker,top.X-1);Canvas.SetTop(dropMarker,top.Y);
                dropMarker.Height=Math.Max(1,bottom.Y-top.Y);
            }
            return true;
        }
        private bool DropAt(Point point,out Button target,out bool after) {
            target=null;after=false;
            if(!Prefs.ShowFavorites)return false;
            Point local=Window.TranslatePoint(point,favoritesCard);
            if(!new Rect(favoritesCard.RenderSize).Contains(local))return false;
            var control=ControlAt(point);
            if(control is ScrollBar || control is Thumb || control is RepeatButton)return false;
            var button=control as Button;
            if(button!=null && favorites.Children.Contains(button)){
                target=button;after=Window.TranslatePoint(point,button).X>=button.ActualWidth/2;
            }
            return true;
        }
        private bool EndPointer(Point point) {
            if(dragging){
                var id=pressedApp.Id;Button target;bool after;
                bool accept=DropAt(point,out target,out after);
                var anchor=target==null?null:((Entry)target.Tag).Id;
                ResetPointerGesture();
                if(accept)PlaceFavorite(id,anchor,after);
                return true;
            }
            bool dismiss=pressedEmpty && !HasMoved(point) && ControlAt(point)==null;
            ResetPointerGesture();
            if(dismiss)Hide();
            return dismiss;
        }
        private void ResetPointerGesture() {
            pressedApp=null;pressedEmpty=false;
            if(!dragging)return;
            dragging=false;
            if(Mouse.Captured==Window)Mouse.Capture(null);
            ShowIf(dragBadge,false);ShowIf(dropMarker,false);
            favoritesCard.ClearValue(Border.BorderBrushProperty);
        }
        private void PlaceFavorite(string id,string anchor,bool after) {
            if(String.Equals(id,anchor,StringComparison.OrdinalIgnoreCase))return;
            var pins=Prefs.Favorites;
            pins.RemoveAll(x=>String.Equals(x,id,StringComparison.OrdinalIgnoreCase));
            int index=pins.FindIndex(x=>String.Equals(x,anchor,StringComparison.OrdinalIgnoreCase));
            pins.Insert(index<0?pins.Count:index+(after?1:0),id);
            RenderShelves();Changed();
        }
    }
}
