using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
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
        public BitmapSource Icon { get; set; }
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
                            BitmapSource icon=null;
                            if(id.Contains("!")) icon=PackageIcon((string)item.ExtendedProperty("System.AppUserModel.PackageInstallPath"),id);
                            Shortcut shortcut;
                            shortcuts.TryGetValue(name,out shortcut);
                            result.Add(new Entry { Id=id, Name=name, Category=Classify(name), Icon=icon??ShellIcon((object)item),
                                Executable=ExecutablePath((object)item,shortcut), NoticeKey=shortcut==null?"app:"+id:shortcut.Key, RecentShortcut=shortcut!=null && shortcut.Recent });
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
                            result.Add(new Entry { Id=id, Name=shortcut.Name, Category=Classify(shortcut.Name), Icon=ShellIcon((object)item),
                                Executable=target, NoticeKey=shortcut.Key, RecentShortcut=shortcut.Recent });
                            names.Add(shortcut.Name);
                        } catch (COMException) { /* A shortcut may disappear mid-scan. */ }
                          catch (IOException) { } catch (UnauthorizedAccessException) { }
                          catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
                    }
                    items.Clear();
                    foreach (var pair in next) items.Add(pair.Key,pair.Value);
                    result = result.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
                } catch (Exception ex) { error = ex.Message; }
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
        private static BitmapSource PackageIcon(string directory,string id) {
            if(String.IsNullOrEmpty(directory)) return null;
            try {
                var manifest=new XmlDocument {XmlResolver=null};
                manifest.Load(Path.Combine(directory,"AppxManifest.xml"));
                string appId=id.Substring(id.IndexOf('!')+1);
                var node=manifest.SelectNodes("//*[local-name()='Application']").Cast<XmlElement>()
                    .FirstOrDefault(e=>String.Equals(e.GetAttribute("Id"),appId,StringComparison.OrdinalIgnoreCase));
                var visual=node==null?null:node.SelectSingleNode("*[local-name()='VisualElements']") as XmlElement;
                if(visual==null)return null;
                string logo=visual.GetAttribute("Square44x44Logo");
                if(String.IsNullOrEmpty(logo))logo=visual.GetAttribute("Logo");
                if(String.IsNullOrEmpty(logo))return null;
                string path=Path.Combine(directory,logo);
                string stem=Path.GetFileNameWithoutExtension(path);
                var candidates=Directory.EnumerateFiles(Path.GetDirectoryName(path),stem+"*.png")
                    .Where(x=>Path.GetFileName(x).StartsWith(stem+".",StringComparison.OrdinalIgnoreCase) && x.IndexOf("contrast-",StringComparison.OrdinalIgnoreCase)<0);
                path=candidates.OrderBy(x=>LogoScore(Path.GetFileName(x))).FirstOrDefault();
                if(path==null)return null;
                using(var stream=File.OpenRead(path)){
                    var icon=new BitmapImage();icon.BeginInit();icon.CacheOption=BitmapCacheOption.OnLoad;icon.DecodePixelWidth=64;
                    icon.StreamSource=stream;icon.EndInit();icon.Freeze();return icon;
                }
            }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}catch(XmlException){return null;}
            catch(NotSupportedException){return null;}catch(ArgumentException){return null;}
        }
        private static double LogoScore(string file){
            var match=Regex.Match(file,@"targetsize-(\d+)");
            if(!match.Success)return file.IndexOf("scale-200",StringComparison.OrdinalIgnoreCase)>=0?4:6;
            double size=Int32.Parse(match.Groups[1].Value);
            return Math.Abs(Math.Log(Math.Max(size,1)/64,2))+(file.Contains("altform-unplated")?0:file.Contains("lightunplated")?2:1);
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
        private static BitmapSource ShellIcon(object obj) {
            IntPtr pidl=IntPtr.Zero,hbm=IntPtr.Zero; IImageFactory image=null;
            try {
                if(SHGetIDListFromObject(obj,out pidl)<0) return null;
                Guid iid=typeof(IImageFactory).GUID;
                if(SHCreateItemFromIDList(pidl,ref iid,out image)<0) return null;
                if(image.GetImage(new Size {Width=64,Height=64},4,out hbm)<0 || hbm==IntPtr.Zero) return null;
                // GDI+ FromHbitmap strips alpha. Read the original Shell DIB for the pixel data.
                using(var bitmap=System.Drawing.Image.FromHbitmap(hbm)) {
                    int w=bitmap.Width,h=bitmap.Height;
                    var info=new BitmapInfo {headerSize=(uint)Marshal.SizeOf(typeof(BitmapInfo)),width=w,height=-h,planes=1,bits=32};
                    var pixels=new byte[w*h*4];IntPtr dc=GetDC(IntPtr.Zero);
                    try {
                        if(GetDIBits(dc,hbm,0,(uint)h,pixels,ref info,0)!=h)return null;
                        bool alpha=false;
                        for(int i=3;i<pixels.Length;i+=4)if(pixels[i]!=0){alpha=true;break;}
                        if(!alpha) for(int i=3;i<pixels.Length;i+=4)pixels[i]=255;
                        var source=BitmapSource.Create(w,h,96,96,System.Windows.Media.PixelFormats.Pbgra32,null,pixels,w*4);
                        source.Freeze(); return source;
                    } finally { ReleaseDC(IntPtr.Zero,dc); }
                }
            } catch { return null; }
            finally {
                if(hbm!=IntPtr.Zero) DeleteObject(hbm);
                if(image!=null) Marshal.ReleaseComObject(image);
                if(pidl!=IntPtr.Zero) Marshal.FreeCoTaskMem(pidl);
            }
        }
    }
}
