using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Media.Imaging;

// Vendor CLI: https://help.wallpaperengine.io/en/functionality/cli.html#get-current-wallpaper
// Read-only project preview; never discovers/captures any window or reads pixels from the desktop.
sealed class DesktopWallpaperBackdrop {
    public readonly BitmapSource Preview;
    public readonly bool? IsAnimated;
    // Canonical project.json, only for a locally validated Scene/Video project Slot can reapply.
    public readonly string ProjectPath;
    public string Provider {get{return "Wallpaper Engine";}}
    public DesktopWallpaperBackdrop(BitmapSource preview,bool? isAnimated,string projectPath=null){Preview=preview;IsAnimated=isAnimated;ProjectPath=projectPath;}
}

static class DesktopWallpaperSource {
    const int MaxReply=32768, MaxManifest=1024*1024, MaxImage=24*1024*1024;
    static readonly object gate=new object();
    static Task<DesktopWallpaperBackdrop> request;
    static DateTime nextQuery;
    static string cachedPath;
    static DateTime cachedStamp;
    static BitmapSource cachedImage;

    // Returns a frozen snapshot of the provider's static preview, or null for caller's own fallback.
    internal static async Task<BitmapSource> TryGetPreviewAsync(){
        var backdrop=await TryGetBackdropAsync().ConfigureAwait(false);
        return backdrop==null?null:backdrop.Preview;
    }
    internal static Task<DesktopWallpaperBackdrop> TryGetBackdropAsync(bool fresh=false){
        lock(gate){
            var now=DateTime.UtcNow;
            if(!fresh&&request!=null&&(!request.IsCompleted||now<nextQuery))return request;
            nextQuery=now.AddSeconds(12);
            // An explicit preset save must not reuse a wallpaper path queried before
            // the click. Serialize provider access if a passive preview is in flight.
            request=request!=null&&!request.IsCompleted?
                request.ContinueWith(previous=>TryGetPreview(),CancellationToken.None,TaskContinuationOptions.None,TaskScheduler.Default):
                Task.Factory.StartNew<DesktopWallpaperBackdrop>(TryGetPreview,CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
            return request;
        }
    }

    static DesktopWallpaperBackdrop TryGetPreview(){
        try{
            using(var running=FindRunningEngine()){
                if(running==null){ForgetPreview();return null;}
                string executable=LocalAbsolute(running.MainModule.FileName);
                if(!IsEngineExecutable(executable)||running.HasExited){ForgetPreview();return null;}
                var output=QueryPath(executable,running);
                var preview=ResolvePreview(executable,output,true);
                if(preview==null){ForgetPreview();return null;}
                var project=DesktopWallpaperInstall.TryReadProject(executable,output);
                var projectPath=project==null?null:project.Manifest;
                var stamp=File.GetLastWriteTimeUtc(preview);
                if(cachedImage!=null&&String.Equals(preview,cachedPath,StringComparison.OrdinalIgnoreCase)&&stamp==cachedStamp)return new DesktopWallpaperBackdrop(cachedImage,AnimationHint(output),projectPath);
                ForgetPreview();
                cachedImage=ReadPreviewImage(preview);
                if(cachedImage!=null){cachedStamp=stamp;cachedPath=preview;}
                return cachedImage==null?null:new DesktopWallpaperBackdrop(cachedImage,AnimationHint(output),projectPath);
            }
        }catch(Exception e){
            if(e is OutOfMemoryException||e is StackOverflowException||e is ThreadAbortException)throw;
            ForgetPreview();
            return null;
        }
    }
    static bool? AnimationHint(string source){
        var ext=(Path.GetExtension(source)??"").ToLowerInvariant();
        if((ext==".html"||ext==".json")&&IsGeneratedProject(source))return true;
        if(new[]{".mp4",".webm",".avi",".m4v",".mov",".wmv",".mkv"}.Contains(ext))return true;
        if(ImageExtension(source)&&ext!=".gif")return false;
        return null;
    }
    internal static void InvalidatePreview(){lock(gate){nextQuery=DateTime.MinValue;}}
    static void ForgetPreview(){cachedPath=null;cachedImage=null;cachedStamp=DateTime.MinValue;}

    internal static Process FindRunningEngine(){
        int session;
        using(var current=Process.GetCurrentProcess())session=current.SessionId;
        foreach(var name in new[]{"wallpaper64","wallpaper32"}){
            var matches=Process.GetProcessesByName(name);
            Process selected=null;
            foreach(var proc in matches){
                try{
                    if(selected==null&&proc.SessionId==session&&!proc.HasExited&&IsEngineExecutable(LocalAbsolute(proc.MainModule.FileName))){
                        var metadata=proc.MainModule.FileVersionInfo;
                        var identity=(metadata.ProductName??"")+" "+(metadata.FileDescription??"");
                        if(identity.IndexOf("Wallpaper Engine",StringComparison.OrdinalIgnoreCase)>=0){selected=proc;continue;}
                    }
                }catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}catch(NotSupportedException){}catch(IOException){}catch(UnauthorizedAccessException){}
                proc.Dispose();
            }
            if(selected!=null)return selected;
        }
        return null;
    }
    internal static bool IsEngineExecutable(string file){
        if(file==null)return false;
        string stem=Path.GetFileName(file).ToLowerInvariant();
        if(stem!="wallpaper32.exe"&&stem!="wallpaper64.exe")return false;
        string engine=Path.GetDirectoryName(file),common=Path.GetDirectoryName(engine);
        return common!=null&&String.Equals(Path.GetFileName(engine),"wallpaper_engine",StringComparison.OrdinalIgnoreCase)&&
            String.Equals(Path.GetFileName(common),"common",StringComparison.OrdinalIgnoreCase)&&
            String.Equals(Path.GetFileName(Path.GetDirectoryName(common)),"steamapps",StringComparison.OrdinalIgnoreCase)&&
            IsFixedLocalPath(file)&&NoReparsePoints(file);
    }

    internal static string QueryPath(string file,Process running,int? monitor=null){
        if(running.HasExited)return null;
        var start=new ProcessStartInfo(file,"-control getWallpaper"+MonitorArgument(monitor)){
            UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
            RedirectStandardOutput=true,WorkingDirectory=Path.GetDirectoryName(file)
        };
        using(var child=Process.Start(start)){
            if(child==null)return null;
            // Keep memory bounded; timeout limits legacy/pending CLI calls. Only ever cancel this newly started PID.
            var output=child.StandardOutput.BaseStream;
            var reply=Task.Factory.StartNew(()=>ReadBounded(output,MaxReply),CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default);
            if(!child.WaitForExit(2500)){
                try{child.Kill();}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                return null;
            }
            if(child.ExitCode!=0||!reply.Wait(250)||reply.Result==null)return null;
            return DecodeReply(reply.Result);
        }
    }
    internal static string MonitorArgument(int? monitor){
        return monitor.HasValue&&monitor.Value>=0&&monitor.Value<32?
            " -monitor "+monitor.Value.ToString(System.Globalization.CultureInfo.InvariantCulture):"";
    }
    internal static byte[] ReadBounded(Stream source,int limit){
        using(var result=new MemoryStream()){
            var buffer=new byte[4096];int amount;
            while((amount=source.Read(buffer,0,buffer.Length))>0){
                if(result.Length+amount>limit)return null;
                result.Write(buffer,0,amount);
            }
            return result.ToArray();
        }
    }
    internal static string DecodeReply(byte[] input){
        bool wide=input.Length>=2&&(input[0]==255&&input[1]==254||input[1]==0);
        string text=wide?Encoding.Unicode.GetString(input):new UTF8Encoding(false,true).GetString(input);
        return text.TrimStart('\ufeff').Trim();
    }

    internal static string LocalAbsolute(string raw){
        if(String.IsNullOrWhiteSpace(raw)||raw.Length>2048)return null;
        string value=raw.Trim().Replace('/','\\');
        if(value.Length<4||!(value[0]>='A'&&value[0]<='Z'||value[0]>='a'&&value[0]<='z')||value[1]!=':'||value[2]!='\\'||value.IndexOf(':',2)>=0)return null;
        if(value.Skip(3).Any(c=>Char.IsControl(c)||c=='"'||c=='<'||c=='>'||c=='|'||c=='?'||c=='*'))return null;
        if(value.Substring(3).Split('\\').Any(x=>x.Length==0||x=="."||x==".."||x.EndsWith(".")||x.EndsWith(" ")))return null;
        try{return Path.GetFullPath(value);}catch(ArgumentException){return null;}catch(NotSupportedException){return null;}catch(PathTooLongException){return null;}
    }
    internal static bool IsFixedLocalPath(string file){
        return file!=null&&new DriveInfo(Path.GetPathRoot(file)).DriveType==DriveType.Fixed;
    }
    internal static bool NoReparsePoints(string path){
        string root=Path.GetPathRoot(path);
        string current=root;
        try{foreach(var part in path.Substring(root.Length).Split(Path.DirectorySeparatorChar)){
            if(part.Length==0)continue;
            current=Path.Combine(current,part);
            if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return false;
        }}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        return true;
    }
    static bool Under(string file,string directory){
        return file.StartsWith(directory.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
    }
    internal static bool IsGeneratedProject(string active){return GeneratedProjectRoot(active)!=null;}
    static string GeneratedProjectRoot(string active){
        string basePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Slot", "Wallpapers", "Animated");
        if(active==null||!Under(active,basePath))return null;
        string folder=Path.GetDirectoryName(active);Guid id;
        if(!String.Equals(Path.GetDirectoryName(folder),basePath,StringComparison.OrdinalIgnoreCase)||
            !Guid.TryParseExact(Path.GetFileName(folder),"N",out id))return null;
        string file=Path.GetFileName(active).ToLowerInvariant();
        return file=="project.json"||file=="index.html"||file=="wallpaper.png"?folder:null;
    }
    internal static string ProjectRoot(string executable,string active){
        var generated=GeneratedProjectRoot(active);
        if(generated!=null)return generated;
        var engine=Path.GetDirectoryName(executable);
        var projects=Path.Combine(engine,"projects");
        if(Under(active,projects))return projects;
        // Workshop titles from another local Steam library are also valid, but only under this app's game ID.
        string marker="\\steamapps\\workshop\\content\\431960\\";
        int i=active.IndexOf(marker,StringComparison.OrdinalIgnoreCase);
        if(i<3)return null;
        int end=active.IndexOf('\\',i+marker.Length);
        if(end<=i+marker.Length)return null;
        string id=active.Substring(i+marker.Length,end-i-marker.Length);
        return id.Length<=20&&id.All(c=>c>='0'&&c<='9')?active.Substring(0,end):null;
    }
    static bool ImageExtension(string path){
        string suffix=(Path.GetExtension(path)??"").ToLowerInvariant();
        return suffix==".jpg"||suffix==".jpeg"||suffix==".png"||suffix==".gif"||suffix==".bmp";
    }
    internal static bool SafeFile(string path,string root){
        return path!=null&&Under(path,root)&&IsFixedLocalPath(path)&&NoReparsePoints(path)&&File.Exists(path);
    }
    static string ManifestImage(string manifest,string root){
        if(!SafeFile(manifest,root))return null;
        byte[] bytes;
        using(var input=new FileStream(manifest,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(input.Length>MaxManifest)return null;
            bytes=ReadBounded(input,MaxManifest);
        }
        if(bytes==null)return null;
        try{
            var fields=new JavaScriptSerializer{MaxJsonLength=MaxManifest,RecursionLimit=30}.DeserializeObject(DecodeReply(bytes)) as Dictionary<string,object>;
            object value;
            var relative=fields!=null&&fields.TryGetValue("preview",out value)?value as string:null;
            if(String.IsNullOrWhiteSpace(relative)||relative.Length>220||Path.IsPathRooted(relative)||relative.Contains(":"))return null;
            string directory=Path.GetDirectoryName(manifest);
            var candidate=LocalAbsolute(Path.Combine(directory,relative));
            return SafeFile(candidate,directory)&&ImageExtension(candidate)?candidate:null;
        }catch(ArgumentException){return null;}catch(InvalidOperationException){return null;}
    }
    // With no manifest image, conventional poster filenames and actual supported image wallpapers are safe fallbacks.
    internal static string ResolvePreview(string executable,string active,bool requireExistingEngine){
        if(executable==null)return null;
        if(requireExistingEngine&&!IsEngineExecutable(executable))return null;
        var path=LocalAbsolute(active);
        if(path==null||!IsFixedLocalPath(path))return null;
        var project=ProjectRoot(executable,path);
        if(project==null||!SafeFile(path,project))return null;
        string folder=Path.GetDirectoryName(path);
        var preview=ManifestImage(Path.Combine(folder,"project.json"),project);
        if(preview!=null)return preview;
        if(ImageExtension(path))return path;
        foreach(var conventional in new[]{"preview.jpg","preview.png","preview.jpeg","preview.gif"}){
            var candidate=Path.Combine(folder,conventional);
            if(SafeFile(candidate,project))return candidate;
        }
        return null;
    }

    internal static BitmapSource ReadPreviewImage(string path,int longestEdge=1440){
        int width,height;
        return ReadPreviewImage(path,longestEdge,out width,out height);
    }
    internal static BitmapSource ReadPreviewImage(string path,int longestEdge,out int originalWidth,out int originalHeight){
        originalWidth=originalHeight=0;
        if(!IsFixedLocalPath(path)||!ImageExtension(path)||!NoReparsePoints(path))return null;
        byte[] image;
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            if(file.Length<8||file.Length>MaxImage)return null;
            image=ReadBounded(file,MaxImage);
        }
        if(image==null||image.Length<8)return null;
        using(var input=new MemoryStream(image,false)){
            const BitmapCreateOptions metadata=BitmapCreateOptions.DelayCreation;
            const BitmapCacheOption cache=BitmapCacheOption.None;
            BitmapDecoder decoder;
            if(image[0]==0xff&&image[1]==0xd8&&image[2]==0xff)decoder=new JpegBitmapDecoder(input,metadata,cache);
            else if(image[0]==0x89&&image[1]==0x50&&image[2]==0x4e&&image[3]==0x47&&image[4]==0x0d&&image[5]==0x0a&&image[6]==0x1a&&image[7]==0x0a)decoder=new PngBitmapDecoder(input,metadata,cache);
            else if(image[0]=='G'&&image[1]=='I'&&image[2]=='F'&&image[3]=='8'&&(image[4]=='7'||image[4]=='9')&&image[5]=='a')decoder=new GifBitmapDecoder(input,metadata,cache);
            else if(image[0]=='B'&&image[1]=='M')decoder=new BmpBitmapDecoder(input,metadata,cache);
            else return null;
            if(decoder.Frames.Count==0)return null;
            var frame=decoder.Frames[0];
            int width=frame.PixelWidth,height=frame.PixelHeight;
            originalWidth=width;originalHeight=height;
            if(width<1||height<1||width>8192||height>8192||(long)width*height>32L*1024L*1024L)return null;
            if(decoder is GifBitmapDecoder){
                if((long)width*height>4L*1024L*1024L)return null;
                var still=new CachedBitmap(frame,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
                still.Freeze();return still;
            }
            input.Position=0;
            var bitmap=new BitmapImage();
            bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=input;
            longestEdge=Math.Max(1,Math.Min(3840,longestEdge));
            if(width>=height&&width>longestEdge)bitmap.DecodePixelWidth=longestEdge;
            else if(height>longestEdge)bitmap.DecodePixelHeight=longestEdge;
            bitmap.EndInit();bitmap.Freeze();
            return bitmap;
        }
    }
}
