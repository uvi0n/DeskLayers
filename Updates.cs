using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Threading;

[assembly: AssemblyTitle("Slot")]
[assembly: AssemblyProduct("Slot")]
[assembly: AssemblyDescription("Desktop widgets for Windows")]
[assembly: AssemblyVersion("0.10.29.0")]
[assembly: AssemblyFileVersion("0.10.29.0")]

public partial class Desk {
    const string repository="https://raw.githubusercontent.com/uvi0n/Slot/";
    class ReleaseInfo { public string version {get;set;} public string sha256 {get;set;} }
    readonly DispatcherTimer updateTimer=new DispatcherTimer {Interval=TimeSpan.FromHours(12)};
    bool checking,startedUpdates;
    static string InstalledVersion {get{return Assembly.GetExecutingAssembly().GetName().Version.ToString(3);}}
    static string OwnPath {get{return Assembly.GetExecutingAssembly().Location;}}
    static string Hash(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","");}
    void ConfigureUpdates(){
        if(IsDesignPreview)return;
        if(!startedUpdates){updateTimer.Tick+=delegate {CheckUpdate();};startedUpdates=true;}
        updateTimer.Stop();
        if(p.AutoUpdate){updateTimer.Start();CheckUpdate();}
    }
    async void CheckUpdate(){
        if(checking || !p.AutoUpdate)return;checking=true;
        try{
            var release=json.Deserialize<ReleaseInfo>(await http.GetStringAsync(repository+"main/update.json"));
            Version ver;
            if(!Version.TryParse(release.version,out ver) || ver<=Assembly.GetExecutingAssembly().GetName().Version || !p.AutoUpdate)return;
            var bytes=await http.GetByteArrayAsync(repository+"v"+ver.ToString(3)+"/Slot.exe");
            if(!p.AutoUpdate || !String.Equals(Hash(bytes),release.sha256,StringComparison.OrdinalIgnoreCase))return;
            string cache=Path.Combine(folder,"updates",ver.ToString());Directory.CreateDirectory(cache);
            string staged=Path.Combine(cache,"Slot.exe");File.WriteAllBytes(staged,bytes);
            if(AssemblyName.GetAssemblyName(staged).Version!=ver || !p.AutoUpdate || quitting)return;
            string arguments="--install "+Process.GetCurrentProcess().Id+" \""+OwnPath+"\" "+(IsVisible?"library":"background");
            Process.Start(new ProcessStartInfo(staged,arguments){UseShellExecute=false});Quit();
        }catch(Exception e){Trace.TraceWarning("Update: "+e.Message);}finally{checking=false;}
    }
    static bool IsSlotUpdateFile(string filename){
        return String.Equals(filename,"Slot.exe",StringComparison.OrdinalIgnoreCase)||
               String.Equals(filename,"DeskLayers.exe",StringComparison.OrdinalIgnoreCase);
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
