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
        [PreserveSig] int SetBackgroundColor(uint color);
        [PreserveSig] int GetBackgroundColor(out uint color);
        [PreserveSig] int SetPosition(int position);
        [PreserveSig] int GetPosition(out int position);
    }
    [StructLayout(LayoutKind.Sequential)]
    struct DesktopRect {public int Left,Top,Right,Bottom;}
    internal sealed class StaticMonitor {
        public readonly string Id;
        public readonly int Left,Top,Width,Height;
        public StaticMonitor(string id,int left,int top,int width,int height){Id=id;Left=left;Top=top;Width=width;Height=height;}
    }


    internal sealed class AdaptiveDisplay {
        public readonly Rect Bounds;
        public readonly string File;
        public readonly int Position;
        public readonly Color Solid;
        public AdaptiveDisplay(Rect bounds,string file,int position,Color solid){
            Bounds=bounds;File=file;Position=position;Solid=solid;
        }
    }
    internal static Task<AdaptiveDisplay[]> ReadAdaptiveDisplaysAsync(){
        var completion=new TaskCompletionSource<AdaptiveDisplay[]>();
        var worker=new Thread(delegate(){
            var empty=new AdaptiveDisplay[0];
            try{
                completion.TrySetResult(WithDesktopWallpaper(desktop=>{
                    int position;uint solid;
                    if(desktop.GetPosition(out position)!=0)position=4;
                    if(desktop.GetBackgroundColor(out solid)!=0)solid=0x202020;
                    var color=Color.FromRgb((byte)solid,(byte)(solid>>8),(byte)(solid>>16));
                    var ids=ReadWindowsMonitorIds(desktop);
                    if(ids==null)return empty;
                    var result=new List<AdaptiveDisplay>();
                    foreach(var id in ids.Take(16)){
                        DesktopRect rect;IntPtr raw;
                        if(desktop.GetMonitorRECT(id,out rect)!=0||!ValidDesktopBounds(rect))continue;
                        int status=desktop.GetWallpaper(id,out raw);
                        var file=ReadDesktopText(raw);
                        if(status<0)continue;
                        result.Add(new AdaptiveDisplay(new Rect(rect.Left,rect.Top,rect.Right-rect.Left,rect.Bottom-rect.Top),
                            DesktopWallpaperSource.IsFixedLocalPath(file)?file:null,position,color));
                    }
                    return result.ToArray();
                },empty));
            }catch(Exception e){
                if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;
                completion.TrySetResult(empty);
            }
        });
        worker.IsBackground=true;worker.Name="Slot adaptive wallpaper displays";
        try{worker.SetApartmentState(ApartmentState.STA);worker.Start();}
        catch(InvalidOperationException){completion.TrySetResult(new AdaptiveDisplay[0]);}
        return completion.Task;
    }
    const string CatalogStore="Slot\\CatalogWallpapers";
    static string CatalogDirectory(){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),CatalogStore);}
    static string CatalogName(int pageId,string sha){
        if(pageId<=0||String.IsNullOrEmpty(sha)||(sha.Length!=31&&sha.Length!=40))return null;
        if(!sha.All(c=>c>='0'&&c<='9'||sha.Length==31&&c>='a'&&c<='z'||sha.Length==40&&Uri.IsHexDigit(c)))return null;
        return pageId.ToString(System.Globalization.CultureInfo.InvariantCulture)+"-"+sha.ToLowerInvariant()+".png";
    }
    static string CatalogPath(string store,int pageId,string sha){
        var name=CatalogName(pageId,sha);
        return name==null?null:Path.Combine(store,name);
    }
    internal static string CatalogWallpaperPath(int pageId,string sha){return CatalogPath(CatalogDirectory(),pageId,sha);}
    internal static bool CatalogWallpaperDownloaded(int pageId,string sha){
        return DesktopWallpaperSource.SafeFile(CatalogWallpaperPath(pageId,sha),CatalogDirectory());
    }
    internal static Task<DesktopWallpaperInstallResult> SaveCatalogWallpaperAsync(int pageId,string sha,BitmapSource image){
        var path=CatalogWallpaperPath(pageId,sha);
        if(path==null||!IsUsableBitmap(image))return Completed(DesktopWallpaperInstallStatus.InvalidImage);
        if(!image.IsFrozen){
            image=image.CloneCurrentValue();if(!image.CanFreeze)return Completed(DesktopWallpaperInstallStatus.InvalidImage);image.Freeze();
        }
        BitmapSource artwork=image;
        return InBackground(()=>{
            var store=EnsurePrivateDirectory(CatalogDirectory());
            if(store==null)return Result(DesktopWallpaperInstallStatus.LocalStorageError);
            if(!DesktopWallpaperSource.SafeFile(path,store)){
                var encoded=EncodePng(artwork);
                if(encoded.LongLength>128L*1024*1024)return Result(DesktopWallpaperInstallStatus.LocalStorageError);
                long total=0;int count=0;
                foreach(var f in new DirectoryInfo(store).EnumerateFiles("*.png")){
                    if(!DesktopWallpaperSource.SafeFile(f.FullName,store))continue;
                    total+=f.Length;count++;
                    if(count>=160||total>768L*1024*1024-encoded.LongLength)return Result(DesktopWallpaperInstallStatus.LocalStorageError);
                }
                WriteCatalogBytes(path,store,encoded,false);
            }
            return new DesktopWallpaperInstallResult(DesktopWallpaperInstallStatus.Applied,false,path);
        });
    }
    static void WriteCatalogBytes(string path,string store,byte[] bytes,bool replace){
        if(!String.Equals(Path.GetDirectoryName(path),store,StringComparison.OrdinalIgnoreCase)||!DesktopWallpaperSource.NoReparsePoints(store))
            throw new IOException("Unexpected wallpaper destination.");
        try{
            if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)
                throw new IOException("Wallpaper destination is not an ordinary file.");
        }catch(FileNotFoundException){}
        var temp=Path.Combine(store,Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(bytes,0,bytes.Length);}
            if(replace&&DesktopWallpaperSource.SafeFile(path,store))File.Replace(temp,path,null);
            else File.Move(temp,path);
        }finally{
            if(DesktopWallpaperSource.SafeFile(temp,store))File.Delete(temp);
        }
    }
    static T WithDesktopWallpaper<T>(Func<IDesktopWallpaper,T> operation,T fallback){
        object instance=null;
        try{
            instance=Activator.CreateInstance(Type.GetTypeFromCLSID(DesktopWallpaperClass,true));
            return operation((IDesktopWallpaper)instance);
        }catch(COMException){return fallback;}
        catch(InvalidCastException){return fallback;}
        finally{if(instance!=null&&Marshal.IsComObject(instance))Marshal.ReleaseComObject(instance);}
    }
    internal static Task<string[]> CatalogActiveWallpaperFilesAsync(){
        var completion=new TaskCompletionSource<string[]>();
        var worker=new Thread(delegate(){
            string[] result=null;
            try{result=WithDesktopWallpaper(ReadWindowsWallpapers,(string[])null);}
            catch(Exception e){if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;}
            completion.TrySetResult(result);
        });
        worker.IsBackground=true;worker.Name="Slot wallpaper state";
        try{worker.SetApartmentState(ApartmentState.STA);worker.Start();}
        catch(InvalidOperationException){completion.TrySetResult(null);}
        return completion.Task;
    }
    static bool CatalogSameFile(string a,string b){
        return String.Equals(DesktopWallpaperSource.LocalAbsolute(a),b,StringComparison.OrdinalIgnoreCase);
    }
    internal static async Task<bool> CatalogWallpaperActiveAsync(int pageId,string sha){
        var path=CatalogWallpaperPath(pageId,sha);
        if(path==null)return false;
        var active=await CatalogActiveWallpaperFilesAsync();
        return active!=null&&active.Any(x=>CatalogSameFile(x,path));
    }
    static string ReadCatalogMonitorWallpaper(IDesktopWallpaper desktop,string id){
        IntPtr raw;
        int result=desktop.GetWallpaper(id,out raw);
        var path=ReadDesktopText(raw);
        if(result!=0)throw new IOException("Cannot read the current display background.");
        return path;
    }
    internal sealed class BakedPanelDisplay {
        public readonly string Id;
        public readonly AdaptiveDisplay Display;
        public BakedPanelDisplay(string id,AdaptiveDisplay display){Id=id;Display=display;}
    }
    internal static BakedPanelDisplay GetBakedPanelDisplay(Rect panel){
        return WithDesktopWallpaper(desktop=>{
            int position;uint raw;
            if(desktop.GetPosition(out position)!=0||position!=4)return null; // static Fill only
            if(desktop.GetBackgroundColor(out raw)!=0)raw=0x202020;
            var ids=ReadWindowsMonitorIds(desktop);
            if(ids==null)return null;
            foreach(string id in ids){
                DesktopRect b;
                if(desktop.GetMonitorRECT(id,out b)!=0||!ValidDesktopBounds(b))continue;
                var screen=new Rect(b.Left,b.Top,b.Right-b.Left,b.Bottom-b.Top);
                if(!screen.Contains(panel)||screen.Width*screen.Height>18000000)continue;
                string file=ReadCatalogMonitorWallpaper(desktop,id);
                if(!DesktopWallpaperSource.IsFixedLocalPath(file)||!File.Exists(file)||
                    !DesktopWallpaperSource.NoReparsePoints(file))return null;
                return new BakedPanelDisplay(id,new AdaptiveDisplay(screen,file,position,Color.FromRgb((byte)raw,(byte)(raw>>8),(byte)(raw>>16))));
            }
            return null;
        },(BakedPanelDisplay)null);
    }
    internal static string ReadBakedPanelWallpaper(string id){
        return WithDesktopWallpaper(desktop=>CatalogMonitorAttached(desktop,id)?ReadCatalogMonitorWallpaper(desktop,id):null,(string)null);
    }
    internal static bool SetBakedPanelWallpaper(string id,string path){
        if(!DesktopWallpaperSource.IsFixedLocalPath(path)||!File.Exists(path)||!DesktopWallpaperSource.NoReparsePoints(path))return false;
        return WithDesktopWallpaper(desktop=>CatalogMonitorAttached(desktop,id)&&desktop.SetWallpaper(id,path)==0,false);
    }
    static bool CatalogMonitorAttached(IDesktopWallpaper desktop,string id){
        DesktopRect bounds;
        return desktop.GetMonitorRECT(id,out bounds)==0&&ValidDesktopBounds(bounds);
    }
    static Dictionary<string,string> ReadCatalogPrevious(string path,string store){
        string record=path+".previous.json";
        var empty=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        if(!DesktopWallpaperSource.SafeFile(record,store)||new FileInfo(record).Length>128*1024)return empty;
        try{
            var json=new JavaScriptSerializer{MaxJsonLength=128*1024,RecursionLimit=8};
            var data=json.Deserialize<Dictionary<string,string>>(File.ReadAllText(record));
            if(data!=null)foreach(var e in data.Take(128))if(!String.IsNullOrEmpty(e.Key)&&e.Key.Length<=1000)empty[e.Key]=e.Value;
        }catch(ArgumentException){}catch(InvalidOperationException){}
        return empty;
    }
    static string CatalogRestoreTarget(string previous,string path,string store){
        var before=DesktopWallpaperSource.LocalAbsolute(previous);
        if(before!=null&&!CatalogSameFile(before,path)&&DesktopWallpaperSource.IsFixedLocalPath(before)&&
            DesktopWallpaperSource.NoReparsePoints(before)&&File.Exists(before))return before;
        // An absent original is represented by a quiet neutral bitmap rather than disabling all monitors.
        var neutral=Path.Combine(store,"neutral.png");
        if(!DesktopWallpaperSource.SafeFile(neutral,store)){
            const int count=64;
            byte[] pixels=new byte[count*count*4];
            for(int i=0;i<pixels.Length;i+=4){pixels[i]=33;pixels[i+1]=27;pixels[i+2]=23;pixels[i+3]=255;}
            var image=BitmapSource.Create(count,count,96,96,PixelFormats.Bgra32,null,pixels,count*4);
            WriteCatalogBytes(neutral,store,EncodePng(image),false);
        }
        return DesktopWallpaperSource.SafeFile(neutral,store)?neutral:null;
    }
    internal static Task<DesktopWallpaperInstallResult> ApplyCatalogWallpaperAsync(int pageId,string sha,string monitorId=null){
        var path=CatalogWallpaperPath(pageId,sha);
        return InBackground(()=>WithDesktopWallpaper(desktop=>{
            var store=CatalogDirectory();
            if(!DesktopWallpaperSource.SafeFile(path,store))return Result(DesktopWallpaperInstallStatus.InvalidImage);
            var ids=ReadWindowsMonitorIds(desktop);
            if(ids==null)return Result(DesktopWallpaperInstallStatus.WindowsRejected);
            var targets=ids.Where(id=>(monitorId==null||String.Equals(id,monitorId,StringComparison.OrdinalIgnoreCase))&&CatalogMonitorAttached(desktop,id)).ToArray();
            if(targets.Length==0)return Result(DesktopWallpaperInstallStatus.MonitorUnavailable);
            var before=ReadCatalogPrevious(path,store);
            foreach(var id in targets){
                var current=ReadCatalogMonitorWallpaper(desktop,id);
                if(!CatalogSameFile(current,path))before[id]=current;
            }
            var bytes=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(before));
            if(bytes.Length>128*1024)return Result(DesktopWallpaperInstallStatus.LocalStorageError);
            WriteCatalogBytes(path+".previous.json",store,bytes,true);
            bool succeeded=true;
            foreach(var id in targets){
                if(!CatalogMonitorAttached(desktop,id)||desktop.SetWallpaper(id,path)!=0)succeeded=false;
            }
            if(!succeeded)return Result(DesktopWallpaperInstallStatus.WindowsRejected);
            bool engineRunning;
            using(var running=DesktopWallpaperSource.FindRunningEngine())engineRunning=running!=null;
            return new DesktopWallpaperInstallResult(DesktopWallpaperInstallStatus.Applied,engineRunning,path,monitorId);
        },Result(DesktopWallpaperInstallStatus.WindowsRejected)));
    }
    internal static Task<DesktopWallpaperInstallResult> TurnOffCatalogWallpaperAsync(int pageId,string sha){
        var path=CatalogWallpaperPath(pageId,sha);
        return InBackground(()=>WithDesktopWallpaper(desktop=>{
            var store=CatalogDirectory();
            if(!DesktopWallpaperSource.SafeFile(path,store))return Result(DesktopWallpaperInstallStatus.InvalidImage);
            var ids=ReadWindowsMonitorIds(desktop);
            if(ids==null||ids.Length==0)return Result(DesktopWallpaperInstallStatus.WindowsRejected);
            var previous=ReadCatalogPrevious(path,store);
            bool failed=false;
            foreach(var id in ids){
                if(!CatalogSameFile(ReadCatalogMonitorWallpaper(desktop,id),path))continue;
                if(!CatalogMonitorAttached(desktop,id)){failed=true;continue;}
                string remembered;previous.TryGetValue(id,out remembered);
                var restore=CatalogRestoreTarget(remembered,path,store);
                if(restore==null){failed=true;continue;}
                // Do not touch a desktop changed by Windows or another app in the meantime.
                if(CatalogSameFile(ReadCatalogMonitorWallpaper(desktop,id),path)&&desktop.SetWallpaper(id,restore)!=0)failed=true;
            }
            return Result(failed?DesktopWallpaperInstallStatus.WindowsRejected:DesktopWallpaperInstallStatus.Applied);
        },Result(DesktopWallpaperInstallStatus.WindowsRejected)));
    }
    internal static Task<DesktopWallpaperInstallResult> DeleteCatalogWallpaperAsync(int pageId,string sha){
        var path=CatalogWallpaperPath(pageId,sha);
        return InBackground(()=>WithDesktopWallpaper(desktop=>{
            var store=CatalogDirectory();
            if(!DesktopWallpaperSource.SafeFile(path,store))return Result(DesktopWallpaperInstallStatus.InvalidImage);
            var active=ReadWindowsWallpapers(desktop);
            if(active==null)return Result(DesktopWallpaperInstallStatus.WindowsRejected);
            if(active.Any(x=>CatalogSameFile(x,path)))return Result(DesktopWallpaperInstallStatus.Busy);
            File.Delete(path);
            if(DesktopWallpaperSource.SafeFile(path+".previous.json",store))File.Delete(path+".previous.json");
            return Result(DesktopWallpaperInstallStatus.Applied);
        },Result(DesktopWallpaperInstallStatus.WindowsRejected)));
    }

    internal static bool CheckCatalogWallpaperFiles(string temporaryRoot){
        var store=EnsurePrivateDirectory(Path.Combine(temporaryRoot,"catalog-wallpaper-check-"+Guid.NewGuid().ToString("N")));
        if(store==null)return false;
        var path=CatalogPath(store,42,new string('x',31));
        var unrelated=Path.Combine(temporaryRoot,"unrelated-"+Guid.NewGuid().ToString("N")+".png");
        File.WriteAllBytes(unrelated,new byte[]{1,2});
        try{
            if(CatalogName(-1,new string('a',40))!=null||CatalogName(42,new string('z',40))!=null||
                CatalogName(42,new string('a',30)+"/")!=null||CatalogName(42,new string('A',40))!="42-"+new string('a',40)+".png")return false;
            WriteCatalogBytes(path,store,new byte[]{1,2,3},false);
            WriteCatalogBytes(path+".previous.json",store,Encoding.UTF8.GetBytes("{\"monitor-A\":\"\"}"),true);
            WriteCatalogBytes(path+".previous.json",store,Encoding.UTF8.GetBytes("{\"monitor-B\":\"\"}"),true);
            var prior=ReadCatalogPrevious(path,store);
            var fallback=CatalogRestoreTarget(null,path,store);
            return DesktopWallpaperSource.SafeFile(path,store)&&DesktopWallpaperSource.SafeFile(fallback,store)&&
                !CatalogSameFile(fallback,path)&&prior.Count==1&&prior.ContainsKey("monitor-b")&&
                CatalogRestoreTarget(unrelated,path,store)==unrelated&&File.ReadAllBytes(unrelated).SequenceEqual(new byte[]{1,2});
        }finally{
            File.Delete(unrelated);
            foreach(var file in new[]{path,path+".previous.json",Path.Combine(store,"neutral.png")})
                if(DesktopWallpaperSource.SafeFile(file,store))File.Delete(file);
            Directory.Delete(store);
        }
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
        CheckStudio(DesktopWallpaperInstall.CheckCatalogWallpaperFiles(temporaryRoot),"Catalog cache keeps a private PNG and restorable state, and never modifies a previous background");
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
