using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace NourLauncher {
    internal static class LayoutDockTests {
        private static int count;
        private static void Check(bool ok,string name){if(!ok)throw new Exception("FAIL: "+name);Console.WriteLine("PASS: "+name);count++;}
        private static void Call(Menu menu,string method){typeof(Menu).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(menu,null);}
        [STAThread] public static int Main(){
            string directory=Path.Combine(Path.GetTempPath(),"nour-layout-"+Guid.NewGuid());
            try{
                Directory.CreateDirectory(directory);string settings=Path.Combine(directory,"settings.xml");
                File.WriteAllText(settings,"<Preferences><IconSize>130</IconSize></Preferences>");
                var p=Preferences.Read(settings);
                Check(p.ShowOverview && p.ShowFavorites && p.ShowCategories && !p.DockEnabled && !p.HideTaskbar,"older settings preserve classic layout and safe defaults");
                var taps=new WinTapDetector();
                Check(!taps.Tap(1000,350) && taps.Tap(1300,350),"double tap detected");
                Check(!taps.Tap(1400,350) && !taps.Tap(2000,350),"no triple-tap or late double");
                taps.Reset();Check(!taps.Tap(2010,350),"a reset cancels a pending tap");
                string file=Path.Combine(directory,"example.txt");File.WriteAllText(file,"test");
                var item=DockItem.FromPath(file);Check(item!=null && item.Name=="example" && item.Key=="file:"+file,"file shortcut metadata");
                Check(DockItem.FromPath(Path.Combine(directory,"missing"))==null,"invalid shortcut rejected");
                p.DockItems.Add(item);p.DockEnabled=true;p.DockPosition="Left";p.DockTopmost=false;p.HideTaskbar=true;p.DoubleWinInterval=425;
                p.ShowCategories=false;p.ShowOverview=false;p.ShowFavorites=false;p.ShowSearch=true;p.ShowNames=true;
                p.GridSpacingX=12;p.GridSpacingY=16;p.Save(settings);
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                using(var menu=new Menu(settings)){
                    typeof(Menu).GetField("all",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(menu,new List<Entry>{
                        new Entry{Id="a",Name="Example",Category="Other",NoticeKey="a"},new Entry{Id="b",Name="Nour Sample",Category="Nour apps",NoticeKey="b"}});
                    Call(menu,"RenderCatalog");
                    var grid=menu.Get<WrapPanel>("Applications");
                    Check(grid.Children.Count==2,"clean grid still displays all applications");
                    Check(menu.Get<ColumnDefinition>("LeftCol").Width.Value==0 && menu.Get<ColumnDefinition>("RightCol").Width.Value==0,"side columns leave no blank slots");
                    Check(menu.Get<RowDefinition>("RecentRow").Height.Value==0 && menu.Get<StackPanel>("OverviewHeader").Visibility==Visibility.Collapsed,"middle overview collapses without hiding grid");
                    Check(menu.Get<ContentControl>("HeaderSearch").Content==menu.Get<Border>("SearchCard") && menu.Get<ContentControl>("HeaderSettings").Content==menu.Get<Border>("SettingsCard"),"search and settings remain in the clean header");
                    menu.Prefs.ShowFavorites=true;Call(menu,"LayoutChanged");
                    Check(menu.Get<ColumnDefinition>("LeftCol").Width.Value>0 && menu.Get<ColumnDefinition>("RightCol").Width.Value==0,"independent favorites toggle");
                    menu.Prefs.ShowSearch=false;Call(menu,"LayoutChanged");
                    Check(menu.Get<ContentControl>("HeaderSearch").Visibility==Visibility.Collapsed,"search can hide independently");
                    menu.Prefs.GroupFolders=true;Call(menu,"LayoutChanged");
                    Check(grid.Children.Count==2 && ((Button)grid.Children[0]).Tag==null,"category folders are optional");
                    ((Button)grid.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(grid.Children.Count==1 && ((Button)grid.Children[0]).Tag is Entry && menu.Get<Button>("FolderBack").Visibility==Visibility.Visible,"folder opens a real application grid");
                    menu.Get<Button>("FolderBack").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(grid.Children.Count==2,"folder back restores root grid");
                    menu.Prefs.ShowCategories=true;menu.Prefs.ShowOverview=true;Call(menu,"LayoutChanged");
                    Check(menu.Get<ColumnDefinition>("RightCol").Width.Value>0 && menu.Get<RowDefinition>("RecentRow").Height.Value>0,"classic panels can be restored");
                }
                p=Preferences.Read(settings);
                Check(p.DockEnabled && p.DockItems.Count==1 && p.DockItems[0].Path==file && p.DockPosition=="Left" && !p.DockTopmost,"dock configuration and item persist");
                Check(p.HideTaskbar && p.DoubleWinInterval==425 && p.IconSize==130,"integration settings persist without altering original appearance");
                using(var menu=new Menu(settings)){
                    Call(menu,"ResetAll");
                    Check(menu.Prefs.ShowOverview && menu.Prefs.ShowCategories && menu.Prefs.ShowFavorites && menu.Prefs.IconSize==100,"restore defaults restores the classic appearance");
                    Check(!menu.Prefs.HideTaskbar && !menu.Prefs.DockEnabled && menu.Prefs.DockItems.Count==1,"default reset disables optional desktop features but keeps pinned shortcuts");
                }
                Console.WriteLine(count+" layout and desktop checks passed");return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
            finally{try{Directory.Delete(directory,true);}catch(IOException){}}
        }
    }
}
