using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace NourLauncher {
    internal sealed class Entry {
        public string Name { get; set; }
        public string Id { get; set; }
        public string Category { get; set; }
        public string NoticeKey { get; set; }
        public bool RecentShortcut { get; set; }
        // The app's own icon, and the same on its tile.
        public BitmapSource Icon { get; set; }
        public BitmapSource Tile { get; set; }
        public string Executable { get; set; }
    }

    // Keep Shell automation objects on one apartment. Only frozen bitmaps and metadata cross threads.
    internal sealed class Catalog : IDisposable {
        internal const string NourCategory="Nour apps";
        private Dispatcher worker;
        private readonly Dispatcher ui;
        private readonly Dictionary<string,object> items = new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
        private dynamic shell;
        internal Catalog(Dispatcher ui) {
            this.ui = ui;
            using (var ready = new ManualResetEvent(false)) {
                var thread = new Thread(delegate() { worker = Dispatcher.CurrentDispatcher; ready.Set(); Dispatcher.Run(); });
                thread.IsBackground = true;
                thread.SetApartmentState(ApartmentState.STA);
                thread.Start();
                ready.WaitOne();
            }
        }
        internal void Load(Action<List<Entry>,string> done) {
            worker.BeginInvoke(new Action(delegate {
                var result = new List<Entry>();
                var next = new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
                string error = null;
                try {
                    if (shell == null) shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", true));
                    dynamic folder = shell.NameSpace("shell:AppsFolder");
                    if (folder == null) throw new InvalidOperationException("Windows could not open the Applications folder.");
                    var shortcuts=ReadStartMenuShortcuts();
                    dynamic listing = folder.Items();
                    foreach (dynamic item in listing) {
                        try {
                            string id = item.Path, name = item.Name;
                            if (String.IsNullOrWhiteSpace(id) || String.IsNullOrWhiteSpace(name) || next.ContainsKey(id)) continue;
                            next.Add(id,(object)item);
                            Shortcut shortcut;
                            shortcuts.TryGetValue(name,out shortcut);
                            var entry=new Entry { Id=id, Name=name, Category=Classify(name),
                                Executable=ExecutablePath((object)item,shortcut), NoticeKey=shortcut==null?"app:"+id:shortcut.Key, RecentShortcut=shortcut!=null && shortcut.Recent };
                            // A package folder carries its version, so an update is noticed.
                            string package=id.Contains("!")?(string)item.ExtendedProperty("System.AppUserModel.PackageInstallPath"):null;
                            Draw(entry,(object)item,shortcut,package);result.Add(entry);
                        } catch (COMException) { /* An application can disappear during enumeration. */ }
                    }
                    // Start Menu links may take time to appear in AppsFolder. Surface valid executable
                    // shortcuts immediately, using the same notice identity when the shell indexes them.
                    var names=new HashSet<string>(result.Select(e=>e.Name),StringComparer.OrdinalIgnoreCase);
                    foreach(var shortcut in shortcuts.Values) {
                        if(names.Contains(shortcut.Name))continue;
                        try {
                            dynamic parent=shell.NameSpace(Path.GetDirectoryName(shortcut.Path));
                            if(parent==null)continue;
                            dynamic item=parent.ParseName(Path.GetFileName(shortcut.Path));
                            if(item==null || !(bool)item.IsLink)continue;
                            string target=(string)item.GetLink.Path;
                            if(String.IsNullOrWhiteSpace(target) || !File.Exists(target) || !String.Equals(Path.GetExtension(target),".exe",StringComparison.OrdinalIgnoreCase))continue;
                            string executable=Path.GetFileNameWithoutExtension(target);
                            if(shortcut.Name.StartsWith("Uninstall",StringComparison.OrdinalIgnoreCase) ||
                                executable.StartsWith("unins",StringComparison.OrdinalIgnoreCase) || executable.StartsWith("uninstall",StringComparison.OrdinalIgnoreCase))continue;
                            string id=shortcut.Key;
                            if(!next.ContainsKey(id))next.Add(id,(object)item);
                            var entry=new Entry { Id=id, Name=shortcut.Name, Category=Classify(shortcut.Name),
                                Executable=target, NoticeKey=shortcut.Key, RecentShortcut=shortcut.Recent };
                            Draw(entry,(object)item,shortcut,null);result.Add(entry);
                            names.Add(shortcut.Name);
                        } catch (COMException) { /* A shortcut may disappear mid-scan. */ }
                          catch (IOException) { } catch (UnauthorizedAccessException) { }
                          catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
                    }
                    DrawWaiting();
                    items.Clear();
                    foreach (var pair in next) items.Add(pair.Key,pair.Value);
                    result = result.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
                } catch (Exception ex) { error = ex.Message; }
                finally { foreach(var picture in waiting)Marshal.FreeCoTaskMem(picture.Item);waiting.Clear(); }
                ui.BeginInvoke(new Action(delegate { done(result,error); }));
            }));
        }
        internal void Launch(Entry app, Action<string> done) {
            worker.BeginInvoke(new Action(delegate {
                string error=null;
                try {
                    object obj;
                    if (!items.TryGetValue(app.Id,out obj)) throw new InvalidOperationException("Refresh the application list and try again.");
                    ((dynamic)obj).InvokeVerb();
                } catch (Exception ex) { error=ex.Message; }
                ui.BeginInvoke(new Action(delegate { done(error); }));
            }));
        }
        private static string ExecutablePath(dynamic item,Shortcut shortcut){
            try {
                if((bool)item.IsLink){string target=(string)item.GetLink.Path;if(File.Exists(target))return target;}
                string path=(string)item.Path;
                if(File.Exists(path) && String.Equals(Path.GetExtension(path),".exe",StringComparison.OrdinalIgnoreCase))return path;
                if(shortcut!=null)return DockItem.ResolveExecutable(shortcut.Path);
            }catch(Exception){}
            return null;
        }
        public void Dispose() { worker.BeginInvokeShutdown(DispatcherPriority.Background); }

        private sealed class Shortcut {
            internal string Name,Path;
            internal bool Recent;
            internal string Key {get{return "shortcut:"+Path;}}
        }
        internal static IEnumerable<string> StartMenuRoots() {
            return new[]{Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)}
                .Where(x=>!String.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase);
        }
        private static Dictionary<string,Shortcut> ReadStartMenuShortcuts() {
            var links=new Dictionary<string,Shortcut>(StringComparer.OrdinalIgnoreCase);
            var since=DateTime.UtcNow.AddDays(-1);
            foreach(string root in StartMenuRoots()) {
                if(!Directory.Exists(root))continue;
                try {
                    foreach(string path in Directory.EnumerateFiles(root,"*.lnk",SearchOption.AllDirectories)) {
                        try {
                            string name=Path.GetFileNameWithoutExtension(path);
                            if(!links.ContainsKey(name))links.Add(name,new Shortcut{Name=name,Path=path,Recent=File.GetCreationTimeUtc(path)>=since});
                        }catch(IOException){}catch(UnauthorizedAccessException){}
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return links;
        }
        private static readonly string[][] groups = {
            new[]{NourCategory,"nour ","aural player"},
            new[]{"Internet","browser","edge","firefox","chrome","brave","opera","vivaldi"},
            new[]{"Communication","outlook","teams","mail","whatsapp","discord","zoom","telegram","skype","slack","phone link"},
            new[]{"Creative","photos","camera","paint","illustrator","photoshop","sketch","figma","blender","lightroom","designer","artcraft","clipchamp","inkscape","gimp"},
            new[]{"Media","music","sound","video","media","spotify","vlc","netflix","recorder","itunes"},
            new[]{"Productivity","word","excel","powerpoint","office","onenote","notepad","calendar","calculator","acrobat","to do","sticky notes","journal","libreoffice","obsidian","microsoft 365"},
            new[]{"Development","visual studio","codex","powershell","terminal","command prompt","python","git ","docker","dev home","wsl","ubuntu"},
            new[]{"Games","game","xbox","steam","solitaire","minecraft","epic games"},
            new[]{"System","settings","control panel","security","task manager","file explorer","windows tools","snipping","magnifier","narrator","cleanup","recovery","registry","remote desktop","device manager","character map","services","windows backup","microsoft store"}
        };
        internal static string Classify(string name) {
            string text=name.ToLowerInvariant();
            foreach(var group in groups) if(group.Skip(1).Any(text.Contains)) return group[0];
            return "Other";
        }
        // Drawing the pictures is most of the work of a scan, and between two scans hardly any change.
        private sealed class Drawn {internal string Stamp;internal BitmapSource Icon,Tile;}
        private readonly Dictionary<string,Drawn> drawn=new Dictionary<string,Drawn>(StringComparer.OrdinalIgnoreCase);
        private ulong prompt;
        internal void Redraw(){worker.BeginInvoke(new Action(delegate{drawn.Clear();prompt=0;}));}
        private static string Stamp(string path){
            try{return String.IsNullOrEmpty(path)?"":File.GetLastWriteTimeUtc(path).Ticks.ToString();}
            catch(IOException){return "";}catch(UnauthorizedAccessException){return "";}catch(ArgumentException){return "";}catch(NotSupportedException){return "";}
        }
        private sealed class Picture {internal Entry Entry;internal string Stamp;internal IntPtr Item;internal IconPixels Pixels;}
        private readonly List<Picture> waiting=new List<Picture>();
        private void Draw(Entry entry,object item,Shortcut shortcut,string package){
            string stamp=package+"|"+Stamp(entry.Executable)+"|"+(shortcut==null?"":shortcut.Path+Stamp(shortcut.Path));Drawn known;IntPtr pidl;
            if(drawn.TryGetValue(entry.Id,out known) && known.Stamp==stamp){entry.Icon=known.Icon;entry.Tile=known.Tile;}
            else if(SHGetIDListFromObject(item,out pidl)>=0)waiting.Add(new Picture{Entry=entry,Stamp=stamp,Item=pidl});
        }
        // The Shell takes its time over a picture, so a few threads ask side by side and this one draws.
        private void DrawWaiting(){
            if(waiting.Count==0)return;
            int next=-1,threads=Math.Min(4,(waiting.Count+7)/8),left=threads;var read=new BlockingCollection<Picture>();
            for(int i=0;i<threads;i++){
                var thread=new Thread(delegate(){
                    try{
                        int at;
                        while((at=Interlocked.Increment(ref next))<waiting.Count){waiting[at].Pixels=ShellIcon(waiting[at].Item,256);read.Add(waiting[at]);}
                    }finally{if(Interlocked.Decrement(ref left)==0)read.CompleteAdding();}
                }){IsBackground=true};
                thread.SetApartmentState(ApartmentState.STA);thread.Start();
            }
            foreach(var picture in read.GetConsumingEnumerable()){Finish(picture);picture.Pixels=null;}
        }
        private void Finish(Picture picture){
            var entry=picture.Entry;var pixels=picture.Pixels;if(pixels==null)return;
            var shape=IconArt.Read(pixels);
            // Windows had nothing larger than a small icon in a frame. The program itself often has.
            if(shape.Framed){pixels=IconPixels.FromSource(IconArt.FromFile(entry.Executable))??ShellIcon(picture.Item,48);if(pixels==null)return;shape=IconArt.Read(pixels);}
            IconArt.Kind? kind=null;
            if(shape.BlankPage)kind=entry.Id.StartsWith("http",StringComparison.OrdinalIgnoreCase) || entry.Id.EndsWith(".url",StringComparison.OrdinalIgnoreCase)?IconArt.Kind.Link:IconArt.Kind.Page;
            else if(pixels.Print()==Prompt())kind=IconArt.Kind.Terminal;
            entry.Icon=IconArt.Plain(pixels);entry.Tile=IconArt.Make(pixels,kind);
            drawn[entry.Id]=new Drawn{Stamp=picture.Stamp,Icon=entry.Icon,Tile=entry.Tile};
        }
        // Every console shortcut has the icon of the Command Prompt.
        private ulong Prompt(){
            if(prompt==0){
                IconPixels pixels=null;IntPtr pidl=IntPtr.Zero;
                try{
                    dynamic system=shell.NameSpace(Environment.SystemDirectory);
                    if(SHGetIDListFromObject((object)system.ParseName("cmd.exe"),out pidl)>=0)pixels=ShellIcon(pidl,256);
                }
                catch(COMException){}catch(Microsoft.CSharp.RuntimeBinder.RuntimeBinderException){}finally{Marshal.FreeCoTaskMem(pidl);}
                prompt=pixels==null?1:pixels.Print();
            }
            return prompt;
        }
        [StructLayout(LayoutKind.Sequential)] private struct Size { public int Width,Height; }
        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IImageFactory { [PreserveSig] int GetImage(Size size, uint flags, out IntPtr bitmap); }
        [DllImport("shell32.dll")] private static extern int SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)]object item,out IntPtr pidl);
        [DllImport("shell32.dll")] private static extern int SHCreateItemFromIDList(IntPtr pidl,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IImageFactory factory);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
        [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo {
            public uint headerSize;public int width,height;public ushort planes,bits;public uint compression,bytes;
            public int xResolution,yResolution;public uint colors,important;
        }
        [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc,IntPtr bmp,uint first,uint lines,[Out]byte[] buffer,ref BitmapInfo info,uint usage);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd,IntPtr dc);
        private static IconPixels ShellIcon(IntPtr pidl,int edge) {
            IntPtr hbm=IntPtr.Zero; IImageFactory image=null;
            try {
                Guid iid=typeof(IImageFactory).GUID;
                if(SHCreateItemFromIDList(pidl,ref iid,out image)<0) return null;
                if(image.GetImage(new Size {Width=edge,Height=edge},4,out hbm)<0 || hbm==IntPtr.Zero) return null;
                // GDI+ FromHbitmap strips alpha. Read the original Shell DIB for the pixel data.
                using(var bitmap=System.Drawing.Image.FromHbitmap(hbm)) {
                    int w=bitmap.Width,h=bitmap.Height;
                    var info=new BitmapInfo {headerSize=(uint)Marshal.SizeOf(typeof(BitmapInfo)),width=w,height=-h,planes=1,bits=32};
                    var pixels=new byte[w*h*4];IntPtr dc=GetDC(IntPtr.Zero);
                    try {
                        if(GetDIBits(dc,hbm,0,(uint)h,pixels,ref info,0)!=h)return null;
                        return IconPixels.FromShell(w,h,pixels);
                    } finally { ReleaseDC(IntPtr.Zero,dc); }
                }
            } catch { return null; }
            finally {
                if(hbm!=IntPtr.Zero) DeleteObject(hbm);
                if(image!=null) Marshal.ReleaseComObject(image);
            }
        }
    }
}
