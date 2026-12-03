using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

enum DesktopWallpaperInstallStatus {
    Applied, InvalidImage, InvalidProject, WallpaperEngineNotRunning, WallpaperEngineUnverified,
    WallpaperEngineRejected, WindowsRejected, LocalStorageError, Busy, MonitorUnavailable
}

sealed class DesktopWallpaperInstallResult {
    public readonly DesktopWallpaperInstallStatus Status;
    public readonly bool WallpaperEngineRunning;
    public readonly string InstalledFile,MonitorId;
    public bool Success {get{return Status==DesktopWallpaperInstallStatus.Applied;}}
    public DesktopWallpaperInstallResult(DesktopWallpaperInstallStatus status,bool engineRunning=false,string installedFile=null,string monitorId=null){
        Status=status;WallpaperEngineRunning=engineRunning;InstalledFile=installedFile;MonitorId=monitorId;
    }
}

static class DesktopWallpaperInstall {
    const int MaxProjectJson=1024*1024;
    static int busy;
    static readonly Guid DesktopWallpaperClass=new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD");
    const string StaticStore="Slot\\Wallpapers";

    // The following prefix is in SDK shobjidl_core.h vtable order.
    // https://learn.microsoft.com/windows/win32/api/shobjidl_core/nn-shobjidl_core-idesktopwallpaper
    [ComImport,Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper {
        [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorId,
            [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorId,out IntPtr wallpaper);
        [PreserveSig] int GetMonitorDevicePathAt(uint monitorIndex,out IntPtr monitorId);
        [PreserveSig] int GetMonitorDevicePathCount(out uint count);
        [PreserveSig] int GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorId,out DesktopRect bounds);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct DesktopRect {public int Left,Top,Right,Bottom;}
    internal sealed class StaticMonitor {
        public readonly string Id;
        public readonly int Left,Top,Width,Height;
        public StaticMonitor(string id,int left,int top,int width,int height){Id=id;Left=left;Top=top;Width=width;Height=height;}
    }

    // Wallpaper Entry points: call only from explicit Apply actions (no live gallery binding).
    internal static Task<DesktopWallpaperInstallResult> ApplyBitmapAsync(BitmapSource bitmap,string monitorId=null){
        if(!IsUsableBitmap(bitmap))return Completed(DesktopWallpaperInstallStatus.InvalidImage);
        if(!bitmap.IsFrozen){
            bitmap=bitmap.CloneCurrentValue();
            if(!bitmap.CanFreeze)return Completed(DesktopWallpaperInstallStatus.InvalidImage);
            bitmap.Freeze();
        }
        BitmapSource artwork=bitmap;
        return InBackground(()=>ApplyWindowsImage(artwork,monitorId));
    }

    internal static Task<DesktopWallpaperInstallResult> ApplyStaticArtworkAsync(Brush artwork,string monitorId=null){
        // The gallery supplies a frozen brush. Render the 4K bitmap on the STA
        // wallpaper worker, not while the desktop or catalog is handling input.
        if(artwork==null||!artwork.IsFrozen)return Completed(DesktopWallpaperInstallStatus.InvalidImage);
        return InBackground(()=>ApplyWindowsImage(RenderStaticArt(artwork,3840,2160),monitorId));
    }

    internal static Task<DesktopWallpaperInstallResult> ApplyLocalImageAsync(string explicitlySelectedPath,string monitorId=null,Func<bool> mayApply=null){
        var file=DesktopWallpaperSource.LocalAbsolute(explicitlySelectedPath);
        if(file==null)return Completed(DesktopWallpaperInstallStatus.InvalidImage);
        return InBackground(()=>{
            BitmapSource artwork;
            try{artwork=DesktopWallpaperSource.ReadPreviewImage(file,3840);}
            catch(IOException){return Result(DesktopWallpaperInstallStatus.InvalidImage);}
            catch(UnauthorizedAccessException){return Result(DesktopWallpaperInstallStatus.InvalidImage);}
            catch(NotSupportedException){return Result(DesktopWallpaperInstallStatus.InvalidImage);}
            catch(ArgumentException){return Result(DesktopWallpaperInstallStatus.InvalidImage);}
            catch(FileFormatException){return Result(DesktopWallpaperInstallStatus.InvalidImage);}
            catch(InvalidOperationException){return Result(DesktopWallpaperInstallStatus.InvalidImage);}
            return ApplyWindowsImage(artwork,monitorId,mayApply);
        });
    }

    internal static Task<DesktopWallpaperInstallResult> ApplyWallpaperEngineProjectAsync(string explicitlySelectedPath,int? monitor=null){
        var selected=DesktopWallpaperSource.LocalAbsolute(explicitlySelectedPath);
        if(selected==null)return Completed(DesktopWallpaperInstallStatus.InvalidProject);
        return InBackground(()=>{
            try{
                using(var running=DesktopWallpaperSource.FindRunningEngine()){
                    if(running==null||running.HasExited)return Result(DesktopWallpaperInstallStatus.WallpaperEngineNotRunning);
                    var executable=DesktopWallpaperSource.LocalAbsolute(running.MainModule.FileName);
                    if(!DesktopWallpaperSource.IsEngineExecutable(executable))return Result(DesktopWallpaperInstallStatus.WallpaperEngineNotRunning);
                    var project=TryReadProject(executable,selected);
                    if(project==null)return Result(DesktopWallpaperInstallStatus.InvalidProject,true);
                    return ApplyVerifiedProject(running,executable,project,monitor);
                }
            }catch(System.ComponentModel.Win32Exception){return Result(DesktopWallpaperInstallStatus.WallpaperEngineRejected);}
            catch(InvalidOperationException){return Result(DesktopWallpaperInstallStatus.WallpaperEngineRejected);}
            catch(IOException){return Result(DesktopWallpaperInstallStatus.InvalidProject);}
            catch(UnauthorizedAccessException){return Result(DesktopWallpaperInstallStatus.InvalidProject);}
        });
    }


    internal static Task<DesktopWallpaperInstallResult> ApplySelectedMp4Async(string selected,int? monitor){
        var file=DesktopWallpaperSource.LocalAbsolute(selected);
        if(file==null||!String.Equals(Path.GetExtension(file),".mp4",StringComparison.OrdinalIgnoreCase))
            return Completed(DesktopWallpaperInstallStatus.InvalidProject);
        return InBackground(()=>{
            if(!DesktopWallpaperSource.SafeFile(file,Path.GetDirectoryName(file))||!IsLocalMp4(file))
                return Result(DesktopWallpaperInstallStatus.InvalidProject);
            using(var running=DesktopWallpaperSource.FindRunningEngine()){
                if(running==null||running.HasExited)return Result(DesktopWallpaperInstallStatus.WallpaperEngineNotRunning);
                var executable=DesktopWallpaperSource.LocalAbsolute(running.MainModule.FileName);
                if(!DesktopWallpaperSource.IsEngineExecutable(executable))return Result(DesktopWallpaperInstallStatus.WallpaperEngineNotRunning);
                string args="-control openWallpaper -file \""+file+"\""+DesktopWallpaperSource.MonitorArgument(monitor);
                if(!InvokeOpen(executable,args))return Result(DesktopWallpaperInstallStatus.WallpaperEngineRejected,true);
                for(int i=0;i<3;i++){
                    Thread.Sleep(400);
                    if(String.Equals(file,DesktopWallpaperSource.LocalAbsolute(DesktopWallpaperSource.QueryPath(executable,running,monitor)),StringComparison.OrdinalIgnoreCase)){
                        DesktopWallpaperSource.InvalidatePreview();
                        return Result(DesktopWallpaperInstallStatus.Applied,true);
                    }
                }
                return Result(DesktopWallpaperInstallStatus.WallpaperEngineUnverified,true);
            }
        });
    }
    static bool IsLocalMp4(string path){
        using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(input.Length<16||input.Length>8L*1024*1024*1024)return false;
            var header=new byte[12];
            if(input.Read(header,0,header.Length)!=header.Length)return false;
            return header[4]=='f'&&header[5]=='t'&&header[6]=='y'&&header[7]=='p';
        }
    }

    internal static Task<DesktopWallpaperInstallResult> ApplyBuiltInAnimatedAsync(BitmapSource bitmap,string tintHex,int? monitor=null){
        if(!IsUsableBitmap(bitmap))return Completed(DesktopWallpaperInstallStatus.InvalidImage);
        if(!bitmap.IsFrozen){
            bitmap=bitmap.CloneCurrentValue();
            if(!bitmap.CanFreeze)return Completed(DesktopWallpaperInstallStatus.InvalidImage);
            bitmap.Freeze();
        }
        BitmapSource artwork=bitmap;
        return InBackground(()=>{
            using(var running=DesktopWallpaperSource.FindRunningEngine()){
                if(running==null||running.HasExited)return Result(DesktopWallpaperInstallStatus.WallpaperEngineNotRunning);
                var executable=DesktopWallpaperSource.LocalAbsolute(running.MainModule.FileName);
                if(!DesktopWallpaperSource.IsEngineExecutable(executable))return Result(DesktopWallpaperInstallStatus.WallpaperEngineNotRunning);
                var project=CreateAnimatedProject(artwork,Path.Combine(DefaultStore(),"Animated"),tintHex);
                if(project==null)return Result(DesktopWallpaperInstallStatus.LocalStorageError,true);
                return ApplyVerifiedProject(running,executable,project,monitor);
            }
        });
    }

    static DesktopWallpaperInstallResult ApplyVerifiedProject(Process running,string executable,EngineProject project,int? monitor=null){
        if(running.HasExited)return Result(DesktopWallpaperInstallStatus.WallpaperEngineNotRunning);
        try{
            var verified=ApplyEngineProject(project,()=>InvokeOpen(executable,BuildOpenArguments(project,monitor)),()=>{
                try{return DesktopWallpaperSource.QueryPath(executable,running,monitor);}
                catch(InvalidOperationException){return null;}catch(System.ComponentModel.Win32Exception){return null;}
                catch(IOException){return null;}catch(AggregateException){return null;}catch(ArgumentException){return null;}
            },()=>Thread.Sleep(400));
            if(verified.Success)DesktopWallpaperSource.InvalidatePreview();
            return verified;
        }catch(InvalidOperationException){return Result(DesktopWallpaperInstallStatus.WallpaperEngineRejected,true);}
        catch(System.ComponentModel.Win32Exception){return Result(DesktopWallpaperInstallStatus.WallpaperEngineRejected,true);}
    }

    internal static EngineProject CreateAnimatedProject(BitmapSource art,string store,string tintHex){
        if(!IsUsableBitmap(art))return null;
        var safeStore=EnsurePrivateDirectory(store);
        if(safeStore==null)return null;
        string folder=Path.Combine(safeStore,Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        if(!DesktopWallpaperSource.NoReparsePoints(folder))return null;
        var manifest=Path.Combine(folder,"project.json");
        var html=Path.Combine(folder,"index.html");
        string tint=NormalizeTint(tintHex);
        // Bundled original animation only: no scripts, remote URLs, user input, or executable dependencies.
        const string page=@"<!doctype html><html lang='en'><meta charset='utf-8'>
<meta name='viewport' content='width=device-width, initial-scale=1'>
<meta http-equiv='Content-Security-Policy' content=""default-src 'none'; script-src 'none'; style-src 'unsafe-inline'; img-src 'self' file:; object-src 'none'; connect-src 'none'; frame-src 'none'; base-uri 'none'"">
<title>Slot</title><style>
html,body{width:100%;height:100%;margin:0;overflow:hidden;background:#101b2c}
.scene,.glow{position:absolute;inset:-9%;pointer-events:none}
.scene{background:url('wallpaper.png') center / cover no-repeat; animation:drift 38s ease-in-out infinite alternate}
.glow{background:radial-gradient(ellipse at 30% 30%,TINT 0%,transparent 55%);
 opacity:.22; animation:glow 16s ease-in-out infinite alternate}
@keyframes drift{from{transform:translate3d(-1.6%,.8%,0) scale(1.02)}to{transform:translate3d(1.6%,-.8%,0) scale(1.10)}}
@keyframes glow{from{opacity:.12;transform:translate3d(-11%,-5%,0)}to{opacity:.33;transform:translate3d(10%,7%,0)}}
@media (prefers-reduced-motion: reduce){.scene,.glow{animation:none}}
</style><body><div class='scene'></div><div class='glow'></div></body></html>";
        WriteNew(Path.Combine(folder,"wallpaper.png"),EncodePng(art));
        WriteNew(html,Encoding.UTF8.GetBytes(page.Replace("TINT",tint)));
        WriteNew(manifest,Encoding.UTF8.GetBytes("{\"file\":\"index.html\",\"general\":{\"properties\":{}},\"title\":\"Slot Motion\",\"type\":\"web\",\"preview\":\"wallpaper.png\",\"visibility\":\"private\"}"));
        return new EngineProject(manifest,html);
    }
    static string NormalizeTint(string tint){
        if(tint!=null&&(tint.Length==7||tint.Length==9)&&tint[0]=='#'&&tint.Skip(1).All(Uri.IsHexDigit))
            return "#"+tint.Substring(tint.Length-6);
        return "#3ca5db";
    }
    static void WriteNew(string path,byte[] content){
        using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(content,0,content.Length);
    }

    internal static BitmapSource RenderStaticArt(Brush art,int width=1920,int height=1080){
        if(art==null||width<1||height<1||width>3840||height>3840||(long)width*height>16L*1024L*1024L)return null;
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen()){
            var rect=new Rect(0,0,width,height);
            dc.DrawRectangle(Brushes.Black,null,rect);
            dc.DrawRectangle(art,null,rect);
        }
        var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        bitmap.Render(drawing);bitmap.Freeze();
        return bitmap;
    }

    static DesktopWallpaperInstallResult Result(DesktopWallpaperInstallStatus status,bool engineRunning=false){
        return new DesktopWallpaperInstallResult(status,engineRunning);
    }
    static Task<DesktopWallpaperInstallResult> Completed(DesktopWallpaperInstallStatus status){
        return Task.FromResult(Result(status));
    }
    static Task<DesktopWallpaperInstallResult> InBackground(Func<DesktopWallpaperInstallResult> action){
        if(Interlocked.CompareExchange(ref busy,1,0)!=0)return Completed(DesktopWallpaperInstallStatus.Busy);
        var completion=new TaskCompletionSource<DesktopWallpaperInstallResult>();
        var worker=new Thread(delegate(){
            DesktopWallpaperInstallResult result;
            try{result=action();}
            catch(Exception e){
                if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;
                result=Result(DesktopWallpaperInstallStatus.LocalStorageError);
            }finally{Interlocked.Exchange(ref busy,0);}
            completion.TrySetResult(result);
        });
        worker.IsBackground=true;
        worker.Name="Slot desktop wallpaper apply";
        try{worker.SetApartmentState(ApartmentState.STA);worker.Start();}
        catch(InvalidOperationException){Interlocked.Exchange(ref busy,0);return Completed(DesktopWallpaperInstallStatus.LocalStorageError);}
        return completion.Task;
    }
    static string DefaultStore(){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),StaticStore);}
    static bool IsUsableBitmap(BitmapSource image){
        return image!=null&&image.PixelWidth>=1&&image.PixelHeight>=1&&image.PixelWidth<=7680&&image.PixelHeight<=7680&&
            (long)image.PixelWidth*image.PixelHeight<=32L*1024L*1024L;
    }
    // Same renderer/persistence path as production, explicit injected OS writer for safe regression tests.
    internal static DesktopWallpaperInstallResult ApplyImage(BitmapSource art,string store,Func<string,int> setWallpaper){
        return ApplyManagedImage(art,store,file=>setWallpaper(file)==0?DesktopWallpaperInstallStatus.Applied:DesktopWallpaperInstallStatus.WindowsRejected,
            ()=>new string[0]);
    }
    static DesktopWallpaperInstallResult ApplyManagedImage(BitmapSource art,string store,Func<string,DesktopWallpaperInstallStatus> setWallpaper,
        Func<string[]> activeWindowsWallpapers){
        if(!IsUsableBitmap(art))return Result(DesktopWallpaperInstallStatus.InvalidImage);
        string file;
        try{file=SaveManagedImage(art,store);}
        catch(IOException){return Result(DesktopWallpaperInstallStatus.LocalStorageError);}
        catch(UnauthorizedAccessException){return Result(DesktopWallpaperInstallStatus.LocalStorageError);}
        if(file==null)return Result(DesktopWallpaperInstallStatus.LocalStorageError);
        bool engineRunning;
        using(var active=DesktopWallpaperSource.FindRunningEngine())engineRunning=active!=null;
        try{
            var status=setWallpaper(file);
            if(status!=DesktopWallpaperInstallStatus.Applied)return Result(status,engineRunning);
            var active=activeWindowsWallpapers();
            // Enumeration is intentionally fail-closed: other displays may still use cache files.
            if(active!=null)TrimManagedWallpapers(Path.GetDirectoryName(file),file,96L*1024*1024,8,active);
            return new DesktopWallpaperInstallResult(DesktopWallpaperInstallStatus.Applied,engineRunning,file);
        }catch(COMException){return Result(DesktopWallpaperInstallStatus.WindowsRejected,engineRunning);}
        catch(InvalidCastException){return Result(DesktopWallpaperInstallStatus.WindowsRejected,engineRunning);}
    }
    static bool IsManagedWallpaperName(string name){
        if(!name.EndsWith(".png",StringComparison.OrdinalIgnoreCase))return false;
        int length=name.Length-4;
        if(length!=32&&length!=64)return false;
        for(int i=0;i<length;i++)if(!Uri.IsHexDigit(name[i]))return false;
        return true;
    }
    // Only the disposable applied-image cache, never downloads outside it, the
    // personal layout store, or a Wallpaper Engine project. Preserve images used
    // by any monitor, including disconnected monitors with a remembered image.
    internal static void TrimManagedWallpapers(string folder,string active,long maxBytes,int maxFiles,IEnumerable<string> retained=null){
        if(String.IsNullOrEmpty(folder)||String.IsNullOrEmpty(active)||
            !DesktopWallpaperSource.NoReparsePoints(folder)||!DesktopWallpaperSource.SafeFile(active,folder))return;
        try{
            var keep=new HashSet<string>(StringComparer.OrdinalIgnoreCase){active};
            if(retained!=null)foreach(var raw in retained){
                var path=DesktopWallpaperSource.LocalAbsolute(raw);
                if(path!=null&&String.Equals(Path.GetDirectoryName(path),folder,StringComparison.OrdinalIgnoreCase)&&DesktopWallpaperSource.SafeFile(path,folder))
                    keep.Add(path);
            }
            long remaining=maxBytes;int slots=maxFiles-keep.Count;
            foreach(var path in keep)remaining-=new FileInfo(path).Length;
            foreach(var entry in new DirectoryInfo(folder).EnumerateFiles("*.png",SearchOption.TopDirectoryOnly)
                .Where(x=>IsManagedWallpaperName(x.Name)&&!keep.Contains(x.FullName))
                .OrderByDescending(x=>x.LastWriteTimeUtc)){
                try{
                    if(!DesktopWallpaperSource.SafeFile(entry.FullName,folder))continue;
                    long size=entry.Length;
                    if(slots>0&&size<=remaining){remaining-=size;slots--;continue;}
                    entry.Delete();
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static string EnsurePrivateDirectory(string store){
        string safeStore=DesktopWallpaperSource.LocalAbsolute(store);
        if(!DesktopWallpaperSource.IsFixedLocalPath(safeStore))return null;
        string root=Path.GetPathRoot(safeStore),current=root;
        foreach(var part in safeStore.Substring(root.Length).Split(Path.DirectorySeparatorChar)){
            current=Path.Combine(current,part);
            FileAttributes attrs;
            try{attrs=File.GetAttributes(current);}
            catch(FileNotFoundException){Directory.CreateDirectory(current);attrs=File.GetAttributes(current);}
            catch(DirectoryNotFoundException){Directory.CreateDirectory(current);attrs=File.GetAttributes(current);}
            if((attrs&FileAttributes.ReparsePoint)!=0||(attrs&FileAttributes.Directory)==0)return null;
        }
        return safeStore;
    }
    static byte[] EncodePng(BitmapSource art){
        using(var stream=new MemoryStream()){
            var encoder=new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(art,null,null,null));
            encoder.Save(stream);return stream.ToArray();
        }
    }
    static string SaveManagedImage(BitmapSource art,string store){
        var safeStore=EnsurePrivateDirectory(store);
        if(safeStore==null)return null;
        var bytes=EncodePng(art);
        string hash;
        using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        string file=Path.Combine(safeStore,hash+".png");
        if(DesktopWallpaperSource.NoReparsePoints(file)&&File.Exists(file)){
            using(var sha=SHA256.Create())
            using(var existing=File.OpenRead(file))
                if(existing.Length==bytes.Length&&String.Equals(BitConverter.ToString(sha.ComputeHash(existing)).Replace("-",""),hash,StringComparison.OrdinalIgnoreCase))return file;
            // Do not overwrite another file even if somebody tampered with the private cache.
        }
        try{WriteNew(file,bytes);}
        catch(IOException){
            file=Path.Combine(safeStore,Guid.NewGuid().ToString("N")+".png");
            WriteNew(file,bytes);
        }
        return DesktopWallpaperSource.NoReparsePoints(file)?file:null;
    }

    // The COM interface returns CoTaskMem-allocated LPWSTR values.
    static string ReadDesktopText(IntPtr value){
        try{return value==IntPtr.Zero?"":Marshal.PtrToStringUni(value);}
        finally{if(value!=IntPtr.Zero)Marshal.FreeCoTaskMem(value);}
    }
    static bool ValidDesktopBounds(DesktopRect bounds){return bounds.Right>bounds.Left&&bounds.Bottom>bounds.Top;}
    static string[] ReadWindowsMonitorIds(IDesktopWallpaper desktop){
        uint count;
        if(desktop.GetMonitorDevicePathCount(out count)!=0||count>128)return null;
        var ids=new List<string>();
        for(uint i=0;i<count;i++){
            IntPtr raw;
            int result=desktop.GetMonitorDevicePathAt(i,out raw);
            var id=ReadDesktopText(raw);
            if(result!=0||String.IsNullOrEmpty(id))return null;
            ids.Add(id);
        }
        return ids.ToArray();
    }
    static string[] ReadWindowsWallpapers(IDesktopWallpaper desktop){
        try{
            var ids=ReadWindowsMonitorIds(desktop);
            if(ids==null||ids.Length==0)return null;
            var files=new List<string>();
            foreach(var id in ids){
                IntPtr raw;
                int result=desktop.GetWallpaper(id,out raw);
                var path=ReadDesktopText(raw);
                if(result!=0)return null;
                if(!String.IsNullOrEmpty(path))files.Add(path);
            }
            return files.ToArray();
        }catch(COMException){return null;}catch(InvalidCastException){return null;}
    }
    internal static Task<StaticMonitor[]> ListStaticMonitorsAsync(){
        var completion=new TaskCompletionSource<StaticMonitor[]>();
        var worker=new Thread(delegate(){
            object instance=null;
            try{
                instance=Activator.CreateInstance(Type.GetTypeFromCLSID(DesktopWallpaperClass,true));
                var desktop=(IDesktopWallpaper)instance;
                var monitors=new List<StaticMonitor>();
                var ids=ReadWindowsMonitorIds(desktop);
                if(ids!=null)foreach(var id in ids){
                    DesktopRect r;
                    // S_FALSE means a remembered monitor is not attached. Do not offer it.
                    if(desktop.GetMonitorRECT(id,out r)==0&&ValidDesktopBounds(r))
                        monitors.Add(new StaticMonitor(id,r.Left,r.Top,r.Right-r.Left,r.Bottom-r.Top));
                }
                completion.TrySetResult(monitors.OrderBy(x=>x.Left).ThenBy(x=>x.Top).ToArray());
            }catch(COMException){completion.TrySetResult(new StaticMonitor[0]);}
            catch(InvalidCastException){completion.TrySetResult(new StaticMonitor[0]);}
            finally{if(instance!=null&&Marshal.IsComObject(instance))Marshal.ReleaseComObject(instance);}
        });
        worker.IsBackground=true;worker.Name="Slot desktop monitors";
        try{worker.SetApartmentState(ApartmentState.STA);worker.Start();}
        catch(InvalidOperationException){completion.TrySetResult(new StaticMonitor[0]);}
        return completion.Task;
    }
    // A user-selected monitor must still be attached at apply time; only an
    // explicitly all-screen operation may call SetWallpaper with a null ID.
    // https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-idesktopwallpaper-getmonitorrect
    // https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-idesktopwallpaper-setwallpaper
    internal static DesktopWallpaperInstallStatus SetStaticWallpaperTarget(string monitorId,string file,Func<string,bool> attached,
        Func<string,string,int> setter){
        if(monitorId!=null&&(String.IsNullOrWhiteSpace(monitorId)||!attached(monitorId)))return DesktopWallpaperInstallStatus.MonitorUnavailable;
        return setter(monitorId,file)==0?DesktopWallpaperInstallStatus.Applied:DesktopWallpaperInstallStatus.WindowsRejected;
    }
    static DesktopWallpaperInstallResult ApplyWindowsImage(BitmapSource art,string monitorId,Func<bool> mayApply=null){
        if(!IsUsableBitmap(art))return Result(DesktopWallpaperInstallStatus.InvalidImage);
        object instance=null;
        try{
            instance=Activator.CreateInstance(Type.GetTypeFromCLSID(DesktopWallpaperClass,true));
            var desktop=(IDesktopWallpaper)instance;
            Func<string,bool> attached=id=>{DesktopRect rect;return desktop.GetMonitorRECT(id,out rect)==0&&ValidDesktopBounds(rect);};
            // Recheck immediately before calling SetWallpaper in case the display was detached during image encoding.
            if(monitorId!=null&&(String.IsNullOrWhiteSpace(monitorId)||!attached(monitorId)))return Result(DesktopWallpaperInstallStatus.MonitorUnavailable);
            var result=ApplyManagedImage(art,DefaultStore(),file=>mayApply!=null&&!mayApply()?DesktopWallpaperInstallStatus.Busy:
                SetStaticWallpaperTarget(monitorId,file,attached,desktop.SetWallpaper),()=>ReadWindowsWallpapers(desktop));
            return result.Success?new DesktopWallpaperInstallResult(result.Status,result.WallpaperEngineRunning,result.InstalledFile,monitorId):result;
        }catch(COMException){return Result(DesktopWallpaperInstallStatus.WindowsRejected);}
        catch(InvalidCastException){return Result(DesktopWallpaperInstallStatus.WindowsRejected);}
        finally{if(instance!=null&&Marshal.IsComObject(instance))Marshal.ReleaseComObject(instance);}
    }

    internal sealed class EngineProject {
        public readonly string Manifest,Payload,Title,Type;
        public EngineProject(string manifest,string payload,string title=null,string type=null){Manifest=manifest;Payload=payload;Title=title;Type=type;}
    }
    // Only installed projects with safe in-project Scene/Video assets. Explicitly excludes native app and web projects.
    internal static EngineProject TryReadProject(string executable,string selected){
        var file=DesktopWallpaperSource.LocalAbsolute(selected);
        if(file==null||executable==null)return null;
        var root=DesktopWallpaperSource.ProjectRoot(executable,file);
        if(root==null||DesktopWallpaperSource.IsGeneratedProject(file)||!DesktopWallpaperSource.SafeFile(file,root))return null;
        var folder=Path.GetDirectoryName(file);
        var manifest=Path.Combine(folder,"project.json");
        if(!DesktopWallpaperSource.SafeFile(manifest,root))return null;
        try{
            byte[] bytes;
            using(var input=new FileStream(manifest,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                if(input.Length>MaxProjectJson)return null;
                bytes=DesktopWallpaperSource.ReadBounded(input,MaxProjectJson);
            }
            if(bytes==null)return null;
            var fields=new JavaScriptSerializer{MaxJsonLength=MaxProjectJson,RecursionLimit=30}.DeserializeObject(DesktopWallpaperSource.DecodeReply(bytes)) as Dictionary<string,object>;
            object projectType,projectFile;
            if(fields==null||!fields.TryGetValue("type",out projectType)||!fields.TryGetValue("file",out projectFile))return null;
            string type=(projectType as string??"").ToLowerInvariant(),relative=projectFile as string;
            if((type!="scene"&&type!="video")||String.IsNullOrWhiteSpace(relative)||relative.Length>220||Path.IsPathRooted(relative)||relative.Contains(":"))return null;
            var payload=DesktopWallpaperSource.LocalAbsolute(Path.Combine(folder,relative));
            // CLI can report the payload rather than the manifest; both must be in the same project.
            if(payload==null||!DesktopWallpaperSource.SafeFile(payload,folder))return null;
            var suffix=Path.GetExtension(payload).ToLowerInvariant();
            if(type=="scene"&&suffix!=".pkg"&&suffix!=".json"||type=="video"&&!new[]{".mp4",".webm",".avi",".m4v",".mov",".wmv",".mkv"}.Contains(suffix))return null;
            if(!String.Equals(file,manifest,StringComparison.OrdinalIgnoreCase)&&!String.Equals(file,payload,StringComparison.OrdinalIgnoreCase))return null;
            object title;fields.TryGetValue("title",out title);return new EngineProject(manifest,payload,title as string,type);
        }catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}
        catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    internal static string BuildOpenArguments(EngineProject project,int? monitor=null){
        var manifest=project==null?null:DesktopWallpaperSource.LocalAbsolute(project.Manifest);
        if(manifest==null||!String.Equals(Path.GetFileName(manifest),"project.json",StringComparison.OrdinalIgnoreCase))return null;
        return "-control openWallpaper -file \""+manifest+"\""+DesktopWallpaperSource.MonitorArgument(monitor);
    }
    static bool InvokeOpen(string executable,string args){

        if(args==null)return false;
        using(var command=Process.Start(new ProcessStartInfo(executable,args){
            WorkingDirectory=Path.GetDirectoryName(executable),UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
        })){
            if(command==null)return false;
            if(!command.WaitForExit(3500)){
                try{command.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                return false;
            }
            return command.ExitCode==0;
        }
    }

    // Isolate CLI orchestration for regression tests. An exit code alone is not a verified wallpaper change.
    internal static DesktopWallpaperInstallResult ApplyEngineProject(EngineProject project,Func<bool> command,Func<string> activePath,Action wait){
        if(project==null||BuildOpenArguments(project)==null)return Result(DesktopWallpaperInstallStatus.InvalidProject,true);
        if(!command())return Result(DesktopWallpaperInstallStatus.WallpaperEngineRejected,true);
        for(int i=0;i<3;i++){
            wait();
            string active=DesktopWallpaperSource.LocalAbsolute(activePath());
            if(String.Equals(active,project.Manifest,StringComparison.OrdinalIgnoreCase)||String.Equals(active,project.Payload,StringComparison.OrdinalIgnoreCase))
                return Result(DesktopWallpaperInstallStatus.Applied,true);
        }
        return Result(DesktopWallpaperInstallStatus.WallpaperEngineUnverified,true);
    }
}

public partial class Desk {
    sealed class StaticWallpaperChoice {
        public readonly string Id;
        public string Caption{get;private set;}
        public StaticWallpaperChoice(string id,string caption){Id=id;Caption=caption;}
    }
    static string SelectedStaticWallpaperMonitor(System.Windows.Controls.ComboBox picker){
        var selected=picker==null?null:picker.SelectedItem as StaticWallpaperChoice;
        // An uninitialized or invalid picker must not silently affect all monitors.
        return selected==null?"":selected.Id;
    }
    static StaticWallpaperChoice[] StaticWallpaperChoices(DesktopWallpaperInstall.StaticMonitor[] monitors,string selected){
        var result=new List<StaticWallpaperChoice>{new StaticWallpaperChoice(null,L("Все экраны","All displays"))};
        for(int i=0;i<monitors.Length;i++){
            var monitor=monitors[i];
            string id=(i+1).ToString(System.Globalization.CultureInfo.CurrentCulture);
            var caption=L("Экран ","Display ")+id+" · "+monitor.Width+" × "+monitor.Height+
                " ("+monitor.Left+", "+monitor.Top+")";
            result.Add(new StaticWallpaperChoice(monitor.Id,caption));
        }
        if(!String.IsNullOrEmpty(selected)&&!result.Any(x=>String.Equals(x.Id,selected,StringComparison.OrdinalIgnoreCase)))
            result.Add(new StaticWallpaperChoice(selected,L("Выбранный экран отключён","Selected display is disconnected")));
        return result.ToArray();
    }
    System.Windows.Controls.ComboBox StaticWallpaperMonitorPicker(string name="SlotStaticWallpaperMonitor"){
        var picker=new System.Windows.Controls.ComboBox{Name=name,MinWidth=158,DisplayMemberPath="Caption",Margin=new Thickness(2,2,6,2)};
        picker.ItemsSource=StaticWallpaperChoices(new DesktopWallpaperInstall.StaticMonitor[0],null);
        picker.SelectedIndex=0;
        System.Windows.Automation.AutomationProperties.SetName(picker,L("Экран для статичных обоев","Display for static wallpapers"));
        picker.ToolTip=L("Для статичных обоев. Открой список, чтобы обновить экраны.","For static wallpapers. Open the list to refresh displays.");
        bool fetching=false;
        Action populate=async ()=>{
            if(fetching||IsDesignPreview||IsDesignSelfTest)return;
            fetching=true;
            try{
                var monitors=await DesktopWallpaperInstall.ListStaticMonitorsAsync();
                var selected=SelectedStaticWallpaperMonitor(picker);
                var choices=StaticWallpaperChoices(monitors,selected);
                picker.ItemsSource=choices;
                picker.SelectedItem=choices.FirstOrDefault(x=>String.Equals(x.Id,selected,StringComparison.OrdinalIgnoreCase))??choices[0];
            }finally{fetching=false;}
        };
        picker.Loaded+=(s,e)=>populate();
        picker.DropDownOpened+=(s,e)=>populate();
        return picker;
    }
    void CheckStaticWallpaperMonitors(string temporaryRoot){
        var sent=new List<string>();
        Func<string,string,int> assign=(id,path)=>{sent.Add(id??"all");return 0;};
        Func<string,bool> attached=id=>id=="monitor-A";
        CheckStudio(DesktopWallpaperInstall.SetStaticWallpaperTarget("monitor-B","fixture.png",attached,assign)==DesktopWallpaperInstallStatus.MonitorUnavailable&&
            DesktopWallpaperInstall.SetStaticWallpaperTarget("","fixture.png",attached,assign)==DesktopWallpaperInstallStatus.MonitorUnavailable&&sent.Count==0&&
            DesktopWallpaperInstall.SetStaticWallpaperTarget("monitor-A","fixture.png",attached,assign)==DesktopWallpaperInstallStatus.Applied&&
            DesktopWallpaperInstall.SetStaticWallpaperTarget(null,"fixture.png",attached,assign)==DesktopWallpaperInstallStatus.Applied&&sent.SequenceEqual(new[]{"monitor-A","all"}),
            "Selected detached displays cannot fall back to all monitors; explicit all and exact device IDs work");
        var choices=StaticWallpaperChoices(new[]{new DesktopWallpaperInstall.StaticMonitor("monitor-A",-1920,0,1920,1080)},"monitor-B");
        CheckStudio(choices.Length==3&&choices[0].Id==null&&choices[1].Id=="monitor-A"&&choices[2].Id=="monitor-B"&&choices[1].Caption.Contains("-1920"),
            "The chooser keeps exact identity for a detached display and shows signed screen coordinates");
        string cache=Path.Combine(temporaryRoot,"monitor-wallpaper-check-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cache);
        string current=Path.Combine(cache,new string('a',64)+".png"),other=Path.Combine(cache,new string('b',64)+".png");
        string old=Path.Combine(cache,new string('c',64)+".png"),outside=Path.Combine(cache,"not-managed.png");
        foreach(var file in new[]{current,other,old,outside})File.WriteAllBytes(file,new byte[60]);
        DesktopWallpaperInstall.TrimManagedWallpapers(cache,current,60,1,new[]{other});
        CheckStudio(File.Exists(current)&&File.Exists(other)&&File.Exists(outside)&&!File.Exists(old),
            "Applied-image cleanup keeps other monitors' managed wallpapers even over budget");
    }
}
