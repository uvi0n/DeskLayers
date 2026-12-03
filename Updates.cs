using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

[assembly: AssemblyTitle("Slot")]
[assembly: AssemblyProduct("Slot")]
[assembly: AssemblyDescription("Desktop widgets for Windows")]
[assembly: AssemblyVersion("1.0.9.0")]
[assembly: AssemblyFileVersion("1.0.9.0")]

public partial class Desk {
    const string repository="https://raw.githubusercontent.com/uvi0n/Slot/";
    const string legacyRepository="https://raw.githubusercontent.com/uvi0n/DeskLayers/";
    const string releaseAssets="https://github.com/uvi0n/Slot/releases/download/";
    class ReleaseInfo { public string version {get;set;} public string sha256 {get;set;} }
    class PendingSlotUpdate {
        public string Path,Digest;
        public Version Version;
    }
    const int UpdateManifestLimit=16*1024, UpdatePayloadLimit=16*1024*1024;
    const int UpdateChunkBytes=4096, UpdateBytesPerSecond=24*1024;
    static readonly TimeSpan FirstUpdateDelay=TimeSpan.FromSeconds(15), RegularUpdateInterval=TimeSpan.FromHours(4);
    readonly DispatcherTimer updateTimer=new DispatcherTimer(DispatcherPriority.Background);
    CancellationTokenSource updateAttempt;
    PendingSlotUpdate pendingSlotUpdate;
    int updateFailures;
    bool startedUpdates,updatesEnabled;
    static string InstalledVersion {get{return Assembly.GetExecutingAssembly().GetName().Version.ToString(3);}}
    static string OwnPath {get{return Assembly.GetExecutingAssembly().Location;}}
    static string Hash(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");}
    static string UpdateFileHash(string path){
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=SHA256.Create()){
            if(file.Length<=0||file.Length>UpdatePayloadLimit)throw new InvalidDataException("Invalid update file size.");
            return BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
        }
    }
    static void WriteUpdateStatus(string state){
        try{
            var cache=Path.Combine(folder,"updates");
            Directory.CreateDirectory(cache);
            File.WriteAllText(Path.Combine(cache,"status.txt"),DateTime.UtcNow.ToString("o")+" "+state+Environment.NewLine);
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static TimeSpan UpdateRetryDelay(int failures){
        return TimeSpan.FromMinutes(failures<=1?2:failures==2?5:failures==3?15:30);
    }
    void ScheduleUpdate(TimeSpan delay){
        updateTimer.Stop();
        if(updatesEnabled&&!quitting&&!fullscreenPaused){updateTimer.Interval=delay;updateTimer.Start();}
    }
    void ConfigureUpdates(){
        if(IsDesignPreview)return;
        if(!startedUpdates){
            updateTimer.Tick+=delegate {updateTimer.Stop();CheckUpdate();};
            startedUpdates=true;
        }
        // Unrelated Settings saves must not reset the timer or start another HTTP request.
        if(updatesEnabled==p.AutoUpdate)return;
        updatesEnabled=p.AutoUpdate;
        updateFailures=0;
        ScheduleUpdate(FirstUpdateDelay);
        if(!updatesEnabled){
            pendingSlotUpdate=null;
            updateBlockedByFullscreen=false;
            if(updateAttempt!=null)updateAttempt.Cancel();
            WriteUpdateStatus("disabled");
        }else if(fullscreenPaused){updateBlockedByFullscreen=true;}
    }
    static string[] UpdateManifestUrls(string stamp){
        return new[]{repository+"main/update.json?check="+stamp,legacyRepository+"main/update.json?check="+stamp};
    }
    static string[] UpdatePayloadUrls(Version version){
        string tag="v"+version.ToString(3);
        return new[]{repository+tag+"/Slot.exe",releaseAssets+tag+"/Slot.exe"};
    }
    static bool TryParseUpdateManifest(string text,out ReleaseInfo release,out Version version){
        version=null;
        release=json.Deserialize<ReleaseInfo>(text.TrimStart('\uFEFF'));
        return release!=null&&UsableUpdateDigest(release.sha256)&&Version.TryParse(release.version,out version)&&
            version.Build>=0&&version.Revision>=0;
    }
    static async Task<T> TryUpdateSources<T>(string[] urls,Func<string,Task<T>> load,CancellationToken stop){
        Exception problem=null;
        foreach(string url in urls){
            stop.ThrowIfCancellationRequested();
            try{return await load(url);}
            catch(Exception e){
                if(!(e is IOException||e is InvalidDataException||e is HttpRequestException||e is InvalidOperationException||
                     e is ArgumentException||e is OperationCanceledException||e is BadImageFormatException))throw;
                stop.ThrowIfCancellationRequested();problem=e;
            }
        }
        throw new IOException("No update source returned a valid response.",problem);
    }
    static bool UsableUpdateDigest(string expected){
        if(expected==null||expected.Length!=64)return false;
        foreach(char digit in expected)if(!Uri.IsHexDigit(digit))return false;
        return true;
    }
    static async Task<string> CopyUpdateAsync(Stream source,Stream target,int byteLimit,int rate,
        CancellationToken stop,Func<int,CancellationToken,Task> pause){
        var buffer=new byte[UpdateChunkBytes];int total=0;
        using(var sha=SHA256.Create()){
            while(true){
                stop.ThrowIfCancellationRequested();
                int count=await source.ReadAsync(buffer,0,Math.Min(buffer.Length,byteLimit-total+1),stop).ConfigureAwait(false);
                if(count==0)break;
                if(count>byteLimit-total)throw new InvalidDataException("Update exceeds its size limit.");
                total+=count;
                sha.TransformBlock(buffer,0,count,buffer,0);
                await target.WriteAsync(buffer,0,count,stop).ConfigureAwait(false);
                // Back-pressure before the next socket read. Fixed per-chunk pacing
                // deliberately does not accumulate burst credit after a slow read.
                if(rate>0)await pause((int)Math.Ceiling(count*1000.0/rate),stop).ConfigureAwait(false);
            }
            if(total==0)throw new InvalidDataException("Empty update response.");
            sha.TransformFinalBlock(buffer,0,0);
            return BitConverter.ToString(sha.Hash).Replace("-","");
        }
    }
    static async Task<string> ReadUpdateResponseAsync(string url,Stream target,int byteLimit,int rate,CancellationToken stop){
        using(var request=new HttpRequestMessage(HttpMethod.Get,url))
        {
            if(rate==0)request.Headers.CacheControl=new System.Net.Http.Headers.CacheControlHeaderValue{NoCache=true};
            using(var reply=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,stop).ConfigureAwait(false)){
                reply.EnsureSuccessStatusCode();
                var size=reply.Content.Headers.ContentLength;
                if(size.HasValue&&(size.Value<=0||size.Value>byteLimit))throw new InvalidDataException("Invalid update content length.");
                // Disposing the response also interrupts framework HTTP streams whose ReadAsync
                // may otherwise wait for data even after their cancellation token is signalled.
                using(stop.Register(reply.Dispose))
                using(var stream=await reply.Content.ReadAsStreamAsync().ConfigureAwait(false)){
                    return await CopyUpdateAsync(stream,target,byteLimit,rate,stop,Task.Delay).ConfigureAwait(false);
                }
            }
        }
    }

    async void CheckUpdate(){
        if(fullscreenPaused){if(p.AutoUpdate)updateBlockedByFullscreen=true;return;}
        if(!p.AutoUpdate||quitting)return;
        if(updateAttempt!=null){ScheduleUpdate(FirstUpdateDelay);return;}
        var attempt=new CancellationTokenSource(TimeSpan.FromMinutes(15));updateAttempt=attempt;
        string temporary=null;
        TimeSpan next=RegularUpdateInterval;
        string step="manifest";
        try{
            var manifest=await TryUpdateSources(UpdateManifestUrls(Guid.NewGuid().ToString("N")),async url=>{
                using(var data=new MemoryStream()){
                    await ReadUpdateResponseAsync(url,data,UpdateManifestLimit,0,attempt.Token);
                    ReleaseInfo release;Version version;
                    if(!TryParseUpdateManifest(Encoding.UTF8.GetString(data.ToArray()),out release,out version))
                        throw new InvalidDataException("Invalid update manifest.");
                    return Tuple.Create(release,version);
                }
            },attempt.Token);
            var expected=manifest.Item1.sha256;var ver=manifest.Item2;
            if(!p.AutoUpdate||quitting||fullscreenPaused)return;
            attempt.Token.ThrowIfCancellationRequested();
            // A fresh manifest can withdraw or replace an earlier staged release.
            if(pendingSlotUpdate!=null&&(pendingSlotUpdate.Version!=ver||
                !String.Equals(pendingSlotUpdate.Digest,expected,StringComparison.OrdinalIgnoreCase)))pendingSlotUpdate=null;
            if(ver<=Assembly.GetExecutingAssembly().GetName().Version){
                updateFailures=0;
                WriteUpdateStatus("up-to-date "+InstalledVersion);
                return;
            }
            step="download";
            string cache=Path.Combine(folder,"updates",ver.ToString());Directory.CreateDirectory(cache);
            string staged=Path.Combine(cache,"Slot.exe");
            if(!ValidStagedUpdate(staged,ver,expected)){
                temporary=Path.Combine(cache,Guid.NewGuid().ToString("N")+".download");
                await TryUpdateSources(UpdatePayloadUrls(ver),async url=>{
                    string digest;
                    using(var payload=new FileStream(temporary,FileMode.Create,FileAccess.Write,FileShare.None,UpdateChunkBytes,true)){
                        digest=await ReadUpdateResponseAsync(url,payload,UpdatePayloadLimit,UpdateBytesPerSecond,attempt.Token);
                    }
                    if(!String.Equals(digest,expected,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Update integrity check failed.");
                    var assembly=AssemblyName.GetAssemblyName(temporary);
                    if(assembly.Name!="Slot"||assembly.Version!=ver)
                        throw new InvalidDataException("Unexpected update assembly.");
                    return true;
                },attempt.Token);
                if(!p.AutoUpdate||quitting||fullscreenPaused)return;
                attempt.Token.ThrowIfCancellationRequested();
                if(File.Exists(staged))File.Replace(temporary,staged,null);else File.Move(temporary,staged);
                temporary=null;
            }
            pendingSlotUpdate=new PendingSlotUpdate{Path=staged,Digest=expected,Version=ver};
            updateFailures=0;
            WriteUpdateStatus("ready-on-exit "+ver.ToString(3));
        }catch(Exception e){
            if(p.AutoUpdate&&!quitting&&!fullscreenPaused){
                next=UpdateRetryDelay(++updateFailures);
                WriteUpdateStatus(step+"-"+(attempt.IsCancellationRequested?"timeout":e.GetType().Name));
                Trace.TraceWarning("Update: "+e.Message);
            }
        }finally{
            if(temporary!=null)try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}
            updateAttempt=null;attempt.Dispose();
            ScheduleUpdate(next);
        }
    }
    static bool ValidStagedUpdate(string path,Version version,string digest){
        try{
            if(!File.Exists(path)||!String.Equals(UpdateFileHash(path),digest,StringComparison.OrdinalIgnoreCase))return false;
            var assembly=AssemblyName.GetAssemblyName(path);
            return assembly.Name=="Slot"&&assembly.Version==version;
        }catch(IOException){return false;}catch(InvalidDataException){return false;}catch(UnauthorizedAccessException){return false;}catch(BadImageFormatException){return false;}
    }
    void ApplyPendingUpdateOnExit(){
        if(updateAttempt!=null)updateAttempt.Cancel();
        var pending=pendingSlotUpdate;
        if(!p.AutoUpdate||pending==null)return;
        // Only a payload already authenticated against an official manifest may be passed to the helper.
        try{
            if(!ValidStagedUpdate(pending.Path,pending.Version,pending.Digest)){
                WriteUpdateStatus("staged-payload-unavailable");
                return;
            }
            string arguments="--install "+Process.GetCurrentProcess().Id+" \""+OwnPath+"\" exit "+pending.Digest;
            using(var helper=Process.Start(new ProcessStartInfo(pending.Path,arguments){UseShellExecute=false,CreateNoWindow=true})){
                if(helper==null)WriteUpdateStatus("installer-start-failed");
            }
        }catch(Exception e){WriteUpdateStatus("installer-start-"+e.GetType().Name);}
    }
    static async Task CheckUpdateTransfer(){
        var bytes=new byte[UpdateChunkBytes*2+37];
        for(int i=0;i<bytes.Length;i++)bytes[i]=(byte)(i%251);
        using(var output=new MemoryStream()){
            var waits=new System.Collections.Generic.List<int>();
            var digest=await CopyUpdateAsync(new MemoryStream(bytes),output,bytes.Length,UpdateChunkBytes*2,CancellationToken.None,
                (milliseconds,stop)=>{waits.Add(milliseconds);return Task.FromResult(0);}).ConfigureAwait(false);
            CheckStudio(waits.Count==3&&waits[0]==500&&waits[1]==500&&waits[2]==5&&
                Hash(output.ToArray())==digest&&digest==Hash(bytes)&&UsableUpdateDigest(digest)&&!UsableUpdateDigest(new String('z',64)),"Paced transfer and full SHA-256 integrity");
        }
        bool capped=false;
        using(var output=new MemoryStream()){
            try{await CopyUpdateAsync(new MemoryStream(bytes),output,UpdateChunkBytes,0,CancellationToken.None,Task.Delay).ConfigureAwait(false);}
            catch(InvalidDataException){capped=true;}
            CheckStudio(capped&&output.Length<=UpdateChunkBytes,"Oversized payload is stopped before writing past the bound");
        }
        using(var stop=new CancellationTokenSource())
        using(var output=new MemoryStream()){
            bool canceled=false;
            try{await CopyUpdateAsync(new MemoryStream(bytes),output,bytes.Length,UpdateChunkBytes*2,stop.Token,(ms,token)=>{
                stop.Cancel();return Task.Delay(ms,token);
            }).ConfigureAwait(false);}catch(OperationCanceledException){canceled=true;}
            CheckStudio(canceled&&output.Length==UpdateChunkBytes,"Cancel after the first chunk stops background transfer");
        }
        var feed=UpdateManifestUrls("fixture");
        CheckStudio(feed[0].StartsWith(repository)&&feed[1].StartsWith(legacyRepository)&&
            feed[0].EndsWith("update.json?check=fixture")&&UpdateRetryDelay(1)==TimeSpan.FromMinutes(2)&&
            UpdateRetryDelay(2)<UpdateRetryDelay(3)&&UpdateRetryDelay(99)==TimeSpan.FromMinutes(30),
            "Updater uses fresh trusted manifests and bounded retry intervals");
        ReleaseInfo release;Version version;
        CheckStudio(TryParseUpdateManifest("{\"version\":\"1.0.9.0\",\"sha256\":\""+Hash(bytes)+"\"}",out release,out version)&&
            version==new Version(1,0,9,0)&&UpdatePayloadUrls(version)[1]=="https://github.com/uvi0n/Slot/releases/download/v1.0.9/Slot.exe"&&
            !TryParseUpdateManifest("{\"version\":\"1.0.9\",\"sha256\":\""+Hash(bytes)+"\"}",out release,out version),
            "Updater pins both official payload locations to a validated four-part release version and digest");
        var called=new System.Collections.Generic.List<string>();
        var loaded=await TryUpdateSources(new[]{"first","second"},source=>{
            called.Add(source);
            if(source=="first")throw new InvalidDataException("fixture");
            return Task.FromResult("verified");
        },CancellationToken.None).ConfigureAwait(false);
        CheckStudio(loaded=="verified"&&called.Count==2&&called[1]=="second","Updater retries on the trusted fallback after an invalid response");
        using(var stop=new CancellationTokenSource()){
            called.Clear();bool aborted=false;
            try{await TryUpdateSources(new[]{"first","second"},source=>{
                called.Add(source);stop.Cancel();throw new OperationCanceledException();
            },stop.Token).ConfigureAwait(false);}catch(OperationCanceledException){aborted=true;}
            CheckStudio(aborted&&called.Count==1,"Fullscreen cancellation never starts another update source");
        }
    }
    static bool IsSlotUpdateFile(string filename){
        return filename!=null&&System.Text.RegularExpressions.Regex.IsMatch(filename,
            @"\A(?:Slot|DeskLayers)(?: \([1-9][0-9]{0,2}\))?\.exe\z",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }
    static bool CanReplaceSlotAssembly(AssemblyName before,AssemblyName after){
        return (before.Name=="DeskLayers"||before.Name=="Slot")&&after.Name=="Slot"&&before.Version<after.Version;
    }
    static void WriteInstallerStatus(string state){
        // Write only for the app's own updater cache, not when run from a portable/test folder.
        string expected=Path.Combine(folder,"updates",Assembly.GetExecutingAssembly().GetName().Version.ToString(),"Slot.exe");
        if(String.Equals(OwnPath,expected,StringComparison.OrdinalIgnoreCase))WriteUpdateStatus(state);
    }
    static bool InstallUpdate(string[] args){
        if(args.Length==0 || args[0]!="--install")return false;
        bool onExit=args.Length==5&&args[3]=="exit"&&UsableUpdateDigest(args[4]);
        if(!onExit&&!(args.Length==4&&(args[3]=="background"||args[3]=="library")))return true;
        try{
            string target=Path.GetFullPath(args[2]);
            if(!IsSlotUpdateFile(Path.GetFileName(target)))return true;
            var old=AssemblyName.GetAssemblyName(target);
            if(!CanReplaceSlotAssembly(old,Assembly.GetExecutingAssembly().GetName()))return true;
            int pid;if(!int.TryParse(args[1],out pid)||pid<=0)return true;
            try{
                using(var process=Process.GetProcessById(pid)){
                    try{
                        if(!String.Equals(process.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase)){
                            WriteInstallerStatus("installer-target-process-mismatch");return true;
                        }
                    }catch(System.ComponentModel.Win32Exception){if(!process.HasExited)throw;}
                    if(!process.WaitForExit(30000)){WriteInstallerStatus("installer-exit-timeout");return true;}
                }
            }catch(ArgumentException){}
            string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                File.Copy(OwnPath,temp);
                if(onExit&&!String.Equals(UpdateFileHash(temp),args[4],StringComparison.OrdinalIgnoreCase)){
                    WriteInstallerStatus("installer-integrity-failed");return true;
                }
                // Retry a briefly locked EXE, e.g. while Windows is releasing the last handle.
                for(int retries=0;;retries++){
                    try{File.Replace(temp,target,null);break;}
                    catch(IOException e){
                        int code=e.HResult&0xFFFF;
                        if(retries>=5||!(code==32||code==33))throw;
                        Thread.Sleep(150*(retries+1));
                    }
                }
            }finally{if(File.Exists(temp))File.Delete(temp);}
            WriteInstallerStatus("installed "+InstalledVersion);
            if(!onExit)Process.Start(target,args[3]=="background"?"--background":"");
        }catch(Exception e){WriteInstallerStatus("installer-"+e.GetType().Name);}
        return true;
    }
}
