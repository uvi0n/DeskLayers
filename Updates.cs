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
[assembly: AssemblyVersion("1.0.5.0")]
[assembly: AssemblyFileVersion("1.0.5.0")]

public partial class Desk {
    const string repository="https://raw.githubusercontent.com/uvi0n/Slot/";
    class ReleaseInfo { public string version {get;set;} public string sha256 {get;set;} }
    const int UpdateManifestLimit=16*1024, UpdatePayloadLimit=16*1024*1024;
    const int UpdateChunkBytes=4096, UpdateBytesPerSecond=24*1024;
    static readonly TimeSpan FirstUpdateDelay=TimeSpan.FromSeconds(60), RegularUpdateInterval=TimeSpan.FromHours(12);
    readonly DispatcherTimer updateTimer=new DispatcherTimer(DispatcherPriority.Background);
    CancellationTokenSource updateAttempt;
    bool startedUpdates,updatesEnabled;
    static string InstalledVersion {get{return Assembly.GetExecutingAssembly().GetName().Version.ToString(3);}}
    static string OwnPath {get{return Assembly.GetExecutingAssembly().Location;}}
    static string Hash(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");}
    void ConfigureUpdates(){
        if(IsDesignPreview)return;
        if(!startedUpdates){
            updateTimer.Tick+=delegate {
                if(updateTimer.Interval!=RegularUpdateInterval)updateTimer.Interval=RegularUpdateInterval;
                CheckUpdate();
            };
            startedUpdates=true;
        }
        // Unrelated Settings saves must not reset the timer or start another HTTP request.
        if(updatesEnabled==p.AutoUpdate)return;
        updatesEnabled=p.AutoUpdate;
        updateTimer.Stop();
        if(updatesEnabled){updateTimer.Interval=FirstUpdateDelay;updateTimer.Start();}
        else if(updateAttempt!=null)updateAttempt.Cancel();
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
    async void CheckUpdate(){
        if(fullscreenPaused){if(p.AutoUpdate)updateBlockedByFullscreen=true;return;}
        if(updateAttempt!=null||!p.AutoUpdate||quitting)return;
        var attempt=new CancellationTokenSource(TimeSpan.FromMinutes(15));updateAttempt=attempt;
        string temporary=null;
        try{
            ReleaseInfo release;
            using(var manifest=new MemoryStream()){
                await ReadUpdateResponseAsync(repository+"main/update.json",manifest,UpdateManifestLimit,0,attempt.Token);
                release=json.Deserialize<ReleaseInfo>(Encoding.UTF8.GetString(manifest.ToArray()).TrimStart('\uFEFF'));
            }
            Version ver;
            if(release==null||!UsableUpdateDigest(release.sha256)||!Version.TryParse(release.version,out ver)||
                ver.Build<0||ver<=Assembly.GetExecutingAssembly().GetName().Version||!p.AutoUpdate||quitting)return;
            attempt.Token.ThrowIfCancellationRequested();
            string cache=Path.Combine(folder,"updates",ver.ToString());Directory.CreateDirectory(cache);
            string staged=Path.Combine(cache,"Slot.exe");
            temporary=Path.Combine(cache,Guid.NewGuid().ToString("N")+".download");
            string digest;
            using(var payload=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,UpdateChunkBytes,true)){
                digest=await ReadUpdateResponseAsync(repository+"v"+ver.ToString(3)+"/Slot.exe",payload,UpdatePayloadLimit,UpdateBytesPerSecond,attempt.Token);
            }
            if(!String.Equals(digest,release.sha256,StringComparison.OrdinalIgnoreCase)||!p.AutoUpdate||quitting||fullscreenPaused)return;
            attempt.Token.ThrowIfCancellationRequested();
            var assembly=AssemblyName.GetAssemblyName(temporary);
            if(assembly.Name!="Slot"||assembly.Version!=ver)return;
            if(File.Exists(staged))File.Replace(temporary,staged,null);else File.Move(temporary,staged);
            temporary=null;
            string arguments="--install "+Process.GetCurrentProcess().Id+" \""+OwnPath+"\" "+(IsVisible?"library":"background");
            if(Process.Start(new ProcessStartInfo(staged,arguments){UseShellExecute=false})!=null)Quit();
        }catch(Exception e){if(!attempt.IsCancellationRequested)Trace.TraceWarning("Update: "+e.Message);}
        finally{
            if(temporary!=null)try{File.Delete(temporary);}catch(IOException){}catch(UnauthorizedAccessException){}
            updateAttempt=null;attempt.Dispose();
        }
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
    }
    static bool IsSlotUpdateFile(string filename){
        return filename!=null&&System.Text.RegularExpressions.Regex.IsMatch(filename,
            @"\A(?:Slot|DeskLayers)(?: \([1-9][0-9]{0,2}\))?\.exe\z",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }
    static bool CanReplaceSlotAssembly(AssemblyName before,AssemblyName after){
        return (before.Name=="DeskLayers"||before.Name=="Slot")&&after.Name=="Slot"&&before.Version<after.Version;
    }
    static bool InstallUpdate(string[] args){
        if(args.Length==0 || args[0]!="--install")return false;
        if(args.Length!=4)return true;
        try{
            string target=Path.GetFullPath(args[2]);
            if(!IsSlotUpdateFile(Path.GetFileName(target)))return true;
            var old=AssemblyName.GetAssemblyName(target);
            if(!CanReplaceSlotAssembly(old,Assembly.GetExecutingAssembly().GetName()))return true;
            int pid;if(!int.TryParse(args[1],out pid))return true;
            try{using(var process=Process.GetProcessById(pid)){
                if(!String.Equals(process.MainModule.FileName,target,StringComparison.OrdinalIgnoreCase) || !process.WaitForExit(30000))return true;
            }}catch(ArgumentException){}
            string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.Copy(OwnPath,temp);File.Replace(temp,target,null);}finally{if(File.Exists(temp))File.Delete(temp);}
            Process.Start(target,args[3]=="background"?"--background":"");
        }catch(Exception e){System.Windows.MessageBox.Show(L("Не удалось установить обновление: ","Could not install the update: ")+e.Message,BrandName);}
        return true;
    }
}
