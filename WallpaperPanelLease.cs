using System;
using System.IO;
using System.Collections.Generic;
using System.Web.Script.Serialization;

// Records ownership of one generated image before touching Windows. Tests can
// drive this class with a fake display instead of changing the actual wallpaper.
internal sealed class WallpaperPanelLease {
    internal sealed class Record {
        public string Monitor,Original,Generated,Widget,Stamp;
        public Dictionary<string,string> Members;
    }
    readonly string folder,journal;
    readonly Func<string,string> read;
    readonly Func<string,string,bool> set;
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=16384,RecursionLimit=6};
    internal WallpaperPanelLease(string store,Func<string,string> readWallpaper,Func<string,string,bool> setWallpaper){
        folder=Path.GetFullPath(store).TrimEnd(Path.DirectorySeparatorChar);
        journal=Path.Combine(folder,"restore.json");
        read=readWallpaper;set=setWallpaper;
    }
    static bool Same(string a,string b){return !String.IsNullOrEmpty(a)&&String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    bool Owns(string path){
        if(!Path.IsPathRooted(path??""))return false;
        string full=Path.GetFullPath(path);
        string name=Path.GetFileName(full);
        return Same(Path.GetDirectoryName(full),folder)&&name.StartsWith("panel-",StringComparison.Ordinal)
            &&name.EndsWith(".png",StringComparison.OrdinalIgnoreCase);
    }
    internal Record Load(){
        if(!File.Exists(journal))return null;
        if(new FileInfo(journal).Length>16384)throw new IOException("Wallpaper recovery file is oversized.");
        var state=json.Deserialize<Record>(File.ReadAllText(journal));
        if(state==null||String.IsNullOrWhiteSpace(state.Monitor)||state.Monitor.Length>1000||
           !Owns(state.Generated)||!Path.IsPathRooted(state.Original??"")||Same(state.Original,state.Generated))
            throw new IOException("Wallpaper recovery state is invalid.");
        return state;
    }
    void Save(Record state){
        Directory.CreateDirectory(folder);
        string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
        try{
            var bytes=System.Text.Encoding.UTF8.GetBytes(json.Serialize(state));
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(bytes,0,bytes.Length);output.Flush(true);}
            if(File.Exists(journal))File.Replace(temp,journal,null);
            else File.Move(temp,journal);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    internal bool Restore(){
        var state=Load();
        if(state==null)return true;
        string current=read(state.Monitor);
        if(String.IsNullOrEmpty(current))return false;
        if(Same(current,state.Generated)){
            if(!File.Exists(state.Original)||!set(state.Monitor,state.Original)||
               !Same(read(state.Monitor),state.Original))return false;
        }
        // A system or user change wins: never overwrite it with an older wallpaper.
        File.Delete(journal);
        return true;
    }
    internal bool Apply(string monitor,string expectedOriginal,string generated,string widget=null,string stamp=null,Dictionary<string,string> members=null){
        if(Load()!=null||String.IsNullOrWhiteSpace(monitor)||!Owns(generated)||!File.Exists(generated)||
            !Path.IsPathRooted(expectedOriginal??"")||!File.Exists(expectedOriginal)
            ||Same(expectedOriginal,generated)||!Same(read(monitor),expectedOriginal))return false;
        var state=new Record{Monitor=monitor,Original=expectedOriginal,Generated=generated,Widget=widget,Stamp=stamp,Members=members};
        Save(state);
        try{
            if(!Same(read(monitor),expectedOriginal))return false;
            if(set(monitor,generated)&&Same(read(monitor),generated))return true;
        }catch(Exception){Restore();throw;}
        finally{
            string now=read(monitor);
            if(!String.IsNullOrEmpty(now)&&!Same(now,generated))File.Delete(journal);
        }
        if(Same(read(monitor),generated))Restore();
        return false;
    }
}