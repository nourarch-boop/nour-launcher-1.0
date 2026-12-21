using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace NourLauncher {
    // Apps the user does not need to see. They stay installed, and keep their place in the dock if they
    // are pinned there, but the launcher leaves them out everywhere: the grid, folders, search, the
    // categories, favourites and recent apps.
    internal sealed partial class Menu {
        private readonly DispatcherTimer noticeTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(7)};
        private Entry lastHidden;
        private StackPanel hiddenList;
        private IEnumerable<Entry> Listed {get{return Prefs.Hidden.Count==0?all:all.Where(x=>!IsHidden(x));}}
        internal bool IsHidden(Entry entry){return Prefs.Hidden.Contains(entry.Id,StringComparer.OrdinalIgnoreCase);}
        private void BindHidden(){
            noticeTimer.Tick+=delegate{CloseNotice();};
            Get<Button>("NoticeUndo").Click+=delegate{if(lastHidden!=null)Unhide(lastHidden.Id);CloseNotice();};
        }
        private void CloseNotice(){noticeTimer.Stop();lastHidden=null;ShowIf(Get<Border>("Notice"),false);}
        private void HideApp(Entry entry){
            if(IsHidden(entry))return;
            Prefs.Hidden.Add(entry.Id);HiddenChanged();
            lastHidden=entry;Get<TextBlock>("NoticeText").Text=entry.Name+" is hidden. You can bring it back in Settings, under Layout.";
            // At the top nothing is covered: the header is empty there, unless the search has moved into it.
            var notice=Get<Border>("Notice");notice.Margin=new Thickness(0,Prefs.ShowCategories?0:58,0,0);ShowIf(notice,true);noticeTimer.Stop();noticeTimer.Start();
        }
        private void Unhide(string id){
            Prefs.Hidden.RemoveAll(x=>id==null || String.Equals(x,id,StringComparison.OrdinalIgnoreCase));HiddenChanged();
        }
        private void HiddenChanged(){
            // Stay where the user is in the list.
            double place=scroll.VerticalOffset;
            RenderCategories();RenderShelves();Filter();RenderHidden();Changed();
            scroll.UpdateLayout();scroll.ScrollToVerticalOffset(place);
        }
        private void RenderHidden(){
            if(hiddenList==null)return;
            hiddenList.Children.Clear();
            var known=all.Where(IsHidden).ToList();
            if(known.Count==0){Hint(hiddenList,"None. Right-click an app in the launcher and choose Hide from launcher.");return;}
            foreach(var entry in known){
                var app=entry;var row=new DockPanel{Margin=new Thickness(0,0,0,8)};
                var back=new Button{Content="Show",ToolTip="Bring "+app.Name+" back"};Label(back,"Show "+app.Name);back.Click+=delegate{Unhide(app.Id);};
                DockPanel.SetDock(back,Dock.Right);row.Children.Add(back);
                var icon=new IconView(IconView.Choose(app,Prefs.IconTiles),app.Name,Prefs.IconTiles,28);icon.Margin=new Thickness(0,0,12,0);
                row.Children.Add(icon);row.Children.Add(new TextBlock{Text=app.Name,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(0,0,10,0)});
                hiddenList.Children.Add(row);
            }
            if(known.Count>1)ActionButton(hiddenList,"Show all of them again",delegate{Unhide(null);});
        }
    }
}
