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
    WallpaperEngineRejected, WindowsRejected, LocalStorageError, Busy
}

sealed class DesktopWallpaperInstallResult {
    public readonly DesktopWallpaperInstallStatus Status;
    public readonly bool WallpaperEngineRunning;
    public bool Success {get{return Status==DesktopWallpaperInstallStatus.Applied;}}
    public DesktopWallpaperInstallResult(DesktopWallpaperInstallStatus status,bool engineRunning=false){
        Status=status;WallpaperEngineRunning=engineRunning;
    }
}

static class DesktopWallpaperInstall {
    const int MaxProjectJson=1024*1024;
    static int busy;
    static readonly Guid DesktopWallpaperClass=new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD");
    const string StaticStore="Slot\\Wallpapers";

    [ComImport,Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper {
        [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitorId,
            [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
    }

    // Wallpaper Entry points: call only from explicit Apply actions (no live gallery binding).
    internal static Task<DesktopWallpaperInstallResult> ApplyBitmapAsync(BitmapSource bitmap){
        if(!IsUsableBitmap(bitmap))return Completed(DesktopWallpaperInstallStatus.InvalidImage);
        if(!bitmap.IsFrozen){
            bitmap=bitmap.CloneCurrentValue();
            if(!bitmap.CanFreeze)return Completed(DesktopWallpaperInstallStatus.InvalidImage);
            bitmap.Freeze();
        }
        BitmapSource artwork=bitmap;
        return InBackground(()=>ApplyImage(artwork,DefaultStore(),SetWindowsWallpaper));
    }

    internal static Task<DesktopWallpaperInstallResult> ApplyStaticArtworkAsync(Brush artwork){
        // The gallery supplies a frozen brush. Render the 4K bitmap on the STA
        // wallpaper worker, not while the desktop or catalog is handling input.
        if(artwork==null||!artwork.IsFrozen)return Completed(DesktopWallpaperInstallStatus.InvalidImage);
        return InBackground(()=>ApplyImage(RenderStaticArt(artwork,3840,2160),DefaultStore(),SetWindowsWallpaper));
    }

    internal static Task<DesktopWallpaperInstallResult> ApplyLocalImageAsync(string explicitlySelectedPath){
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
            return ApplyImage(artwork,DefaultStore(),SetWindowsWallpaper);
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
        if(!IsUsableBitmap(art))return Result(DesktopWallpaperInstallStatus.InvalidImage);
        string file;
        try{file=SaveManagedImage(art,store);}
        catch(IOException){return Result(DesktopWallpaperInstallStatus.LocalStorageError);}
        catch(UnauthorizedAccessException){return Result(DesktopWallpaperInstallStatus.LocalStorageError);}
        if(file==null)return Result(DesktopWallpaperInstallStatus.LocalStorageError);
        bool engineRunning;
        using(var active=DesktopWallpaperSource.FindRunningEngine())engineRunning=active!=null;
        try{
            if(setWallpaper(file)!=0)return Result(DesktopWallpaperInstallStatus.WindowsRejected,engineRunning);
            TrimManagedWallpapers(Path.GetDirectoryName(file),file,96L*1024*1024,8);
            return Result(DesktopWallpaperInstallStatus.Applied,engineRunning);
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
    // personal layout store, or a Wallpaper Engine project. Run after Windows
    // confirms the replacement for every monitor and always keep that new file.
    internal static void TrimManagedWallpapers(string folder,string active,long maxBytes,int maxFiles){
        if(String.IsNullOrEmpty(folder)||String.IsNullOrEmpty(active)||
            !DesktopWallpaperSource.NoReparsePoints(folder)||!DesktopWallpaperSource.SafeFile(active,folder))return;
        try{
            var keep=new FileInfo(active);
            long remaining=Math.Max(0,maxBytes-keep.Length);int slots=Math.Max(0,maxFiles-1);
            foreach(var entry in new DirectoryInfo(folder).EnumerateFiles("*.png",SearchOption.TopDirectoryOnly)
                .Where(x=>IsManagedWallpaperName(x.Name)&&!String.Equals(x.FullName,active,StringComparison.OrdinalIgnoreCase))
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

    // IDesktopWallpaper null monitor sets all monitors. Do not pause or replace Wallpaper Engine's independent overlay.
    // https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-idesktopwallpaper-setwallpaper
    static int SetWindowsWallpaper(string file){
        object instance=Activator.CreateInstance(Type.GetTypeFromCLSID(DesktopWallpaperClass,true));
        try{return ((IDesktopWallpaper)instance).SetWallpaper(null,file);}
        finally{if(Marshal.IsComObject(instance))Marshal.ReleaseComObject(instance);}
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
