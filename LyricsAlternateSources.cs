using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

public partial class Desk {
    const string KaralyrBase="https://www.karalyr.com/api/get?";
    static readonly HttpClient karalyrHttp=new HttpClient(new HttpClientHandler{
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
    }){Timeout=TimeSpan.FromSeconds(5)};
    DateTime karalyrRateUntil;
    static string KaralyrLyricsUrl(string title,string artist,string album,int seconds){
        return KaralyrBase+"track_name="+Uri.EscapeDataString(title)+"&artist_name="+Uri.EscapeDataString(artist)+
            (String.IsNullOrEmpty(album)?"":"&album_name="+Uri.EscapeDataString(album))+"&duration="+seconds.ToString(CultureInfo.InvariantCulture);
    }
    static bool KaralyrLyricsMatch(LyricsRecord row,string title,string artist,string album,int seconds){
        return seconds>0&&row!=null&&row.duration>0&&Math.Abs(row.duration-seconds)<=2&&ExactLyricsHit(row,title,artist,seconds)&&
            (String.IsNullOrWhiteSpace(album)||String.IsNullOrWhiteSpace(row.albumName)||CleanTrackString(row.albumName)==CleanTrackString(album));
    }
    async Task<LyricsRecord> FindKaralyrLyrics(string title,string artist,string album,int seconds,Func<bool> valid,CancellationToken cancel){
        if(!p.StudioKaralyr||IsDesignSelfTest||IsDesignPreview||!valid()||DateTime.UtcNow<karalyrRateUntil||
            seconds<=0||seconds>3600||String.IsNullOrWhiteSpace(title)||title.Length>240||
            String.IsNullOrWhiteSpace(artist)||artist.Length>240||album!=null&&album.Length>240)return null;
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel,BackgroundWorkToken))
        using(var req=new HttpRequestMessage(HttpMethod.Get,KaralyrLyricsUrl(title,artist,album,seconds))){
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            req.Headers.UserAgent.ParseAdd(BrandName+"/"+InstalledVersion+" (+https://github.com/uvi0n/Slot)");
            req.Headers.TryAddWithoutValidation("X-Karalyr-Client",BrandName+"/"+InstalledVersion);
            try{
                using(var reply=await karalyrHttp.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,timeout.Token)){
                    if((int)reply.StatusCode==429){
                        var after=reply.Headers.RetryAfter;DateTime now=DateTime.UtcNow;
                        var until=after==null?now.AddMinutes(2):after.Date.HasValue?after.Date.Value.UtcDateTime:
                            after.Delta.HasValue?now.Add(after.Delta.Value):now.AddMinutes(2);
                        karalyrRateUntil=until>now?until:now.AddMinutes(2);
                    }
                    if(!reply.IsSuccessStatusCode||reply.Content.Headers.ContentLength>LyricsBodyLimit||!valid())return null;
                    string raw;
                    using(var body=await reply.Content.ReadAsStreamAsync())
                    using(timeout.Token.Register(()=>body.Dispose()))
                        raw=await ReadLyricsPayload(body,LyricsBodyLimit,timeout.Token);
                    if(String.IsNullOrEmpty(raw)||!p.StudioKaralyr||!valid())return null;
                    var record=json.Deserialize<LyricsRecord>(raw);
                    if(!KaralyrLyricsMatch(record,title,artist,album,seconds))return null;
                    record.Source="Karalyr";return record;
                }
            }catch(HttpRequestException){cancel.ThrowIfCancellationRequested();return null;}
             catch(IOException){cancel.ThrowIfCancellationRequested();return null;}
             catch(ObjectDisposedException){cancel.ThrowIfCancellationRequested();return null;}
             catch(OperationCanceledException){cancel.ThrowIfCancellationRequested();return null;}
             catch(InvalidOperationException){return null;}
             catch(ArgumentException){return null;}
        }
    }

    static readonly string[] LyricsFolderExtensions={".lrc",".srt",".vtt",".txt"};
    const int LyricsFolderByteLimit=256000;
    static string SafeLyricsFolder(string input){
        if(String.IsNullOrWhiteSpace(input)||input.Length>=248||input.Length<3||input[1]!=':'||input[2]!='\\')return null;
        try{
            var path=Path.GetFullPath(input);
            if(!Directory.Exists(path)||new DriveInfo(Path.GetPathRoot(path)).DriveType!=DriveType.Fixed)return null;
            var dir=new DirectoryInfo(path);
            for(var parent=dir;parent!=null;parent=parent.Parent)
                if((parent.Attributes&(FileAttributes.ReparsePoint|FileAttributes.Offline))!=0)return null;
            return dir.FullName;
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
         catch(ArgumentException){return null;}catch(NotSupportedException){return null;}
    }
    static string LyricsFolderStem(string title,string artist){
        if(String.IsNullOrWhiteSpace(title)||String.IsNullOrWhiteSpace(artist))return null;
        var name=artist.Trim()+" - "+title.Trim();
        if(name.Length>220||name.EndsWith(".",StringComparison.Ordinal)||name.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return null;
        return name;
    }
    static TimedLine[] FindLyricsInFolder(string folderHint,string title,string artist,out string flat){
        flat=null;var empty=new TimedLine[0];
        var folder=SafeLyricsFolder(folderHint);var name=LyricsFolderStem(title,artist);
        if(folder==null||name==null)return empty;
        foreach(var ext in LyricsFolderExtensions){
            var path=Path.Combine(folder,name+ext);
            try{
                if(!File.Exists(path)||(File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Offline|FileAttributes.Directory))!=0)continue;
                string raw;
                using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    if(stream.Length==0||stream.Length>LyricsFolderByteLimit)continue;
                    var bytes=new byte[(int)stream.Length];int offset=0;
                    while(offset<bytes.Length){
                        int read=stream.Read(bytes,offset,bytes.Length-offset);if(read==0)break;offset+=read;
                    }
                    if(offset!=bytes.Length||stream.ReadByte()!=-1)continue;
                    raw=DecodeLrc(bytes);
                }
                if(ext==".txt"){
                    if(raw.Length<=32768)flat=raw.Trim();
                    return empty;
                }
                var rows=ext==".lrc"?ReadTimedLyrics(raw):ReadCaptionLyrics(raw);
                if(rows.Any(line=>!String.IsNullOrEmpty(line.Text)))return rows;
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(NotSupportedException){}
        }
        return empty;
    }
    void AddAlternateLyricsOptions(StackPanel panel,LyricsEditor edit){
        var useKaralyr=Option(panel,L("Karalyr как запасной источник","Karalyr as a fallback"),edit.Karalyr);
        useKaralyr.Name="LyricsKaralyrFallback";
        useKaralyr.Checked+=(s,e)=>edit.Karalyr=true;useKaralyr.Unchecked+=(s,e)=>edit.Karalyr=false;
        var privacy=Label(L("Если LRCLIB не ответит или не найдёт синхронный текст, Slot проверит небольшой каталог Karalyr. Передаются название, исполнитель, альбом и длительность.","If LRCLIB is unreachable or has no timed lyrics, Slot checks Karalyr’s small catalog. This sends the title, artist, album and duration."),11,StudioMuted);
        privacy.TextWrapping=TextWrapping.Wrap;panel.Children.Add(privacy);
        panel.Children.Add(StudioTitle(L("Папка с текстами","Local lyrics folder"),13));
        var info=Label("",11,StudioMuted);info.TextWrapping=TextWrapping.Wrap;panel.Children.Add(info);
        Action refresh=()=>info.Text=(String.IsNullOrEmpty(edit.Folder)?
            L("Папка не выбрана. ","No folder selected. "):edit.Folder+Environment.NewLine)+
            L("Имена файлов: Исполнитель - Трек.lrc. Поддерживаются также .srt, .vtt и .txt. Папка работает без интернета.","Name files Artist - Track.lrc. Also supports .srt, .vtt and .txt. The folder works offline.");
        var picks=new WrapPanel();
        var choose=StudioButton(L("Выбрать папку","Choose folder"),()=>{
            using(var picker=new System.Windows.Forms.FolderBrowserDialog{ShowNewFolderButton=false,Description=L("Локальная папка с текстами песен","Local song lyrics folder")}){
                if(!String.IsNullOrEmpty(edit.Folder))picker.SelectedPath=edit.Folder;
                if(picker.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                string path=SafeLyricsFolder(picker.SelectedPath);
                if(path==null){info.Text=L("Нужна обычная папка на локальном диске.","Choose a regular folder on a local disk.");return;}
                edit.Folder=path;refresh();
            }
        });
        choose.Name="LyricsLibraryPickFolder";picks.Children.Add(choose);
        var remove=StudioButton(L("Отключить папку","Disconnect folder"),()=>{edit.Folder="";refresh();});
        remove.Name="LyricsLibraryDisconnectFolder";picks.Children.Add(remove);
        panel.Children.Add(picks);refresh();
    }
    static void CheckAlternateLyricsSources(){
        var track=new LyricsRecord{trackName="Test & Track",artistName="Band, Guest",albumName="Album",duration=198.18,
            syncedLyrics="[00:02.30]<00:02.30>Practice <00:02.60>line"};
        CheckStudio(KaralyrLyricsUrl(track.trackName,"Band, Guest",track.albumName,198).StartsWith(KaralyrBase,StringComparison.Ordinal)&&
            KaralyrLyricsUrl(track.trackName,"Band, Guest",track.albumName,198).Contains("Test%20%26%20Track"),
            "Karalyr requests the canonical host with encoded metadata");
        CheckStudio(KaralyrLyricsMatch(track,"Test & Track","Guest, Band","Album",198)&&
            !KaralyrLyricsMatch(track,"Test & Track","Band, Guest","Album",0)&&
            !KaralyrLyricsMatch(track,"Test & Track","Band, Guest","Album",201)&&
            !KaralyrLyricsMatch(track,"Test & Track","Band, Guest","Other",198)&&
            !KaralyrLyricsMatch(track,"Test & Track (Live)","Band, Guest","Album",198),
            "Karalyr only accepts timed, conservatively matched recordings");
        var profile=new Profile();
        CheckStudio(!profile.StudioKaralyr&&String.IsNullOrEmpty(profile.StudioLyricsFolder),"Alternate providers are opt-in");
        CheckStudio(LyricsFolderStem("Demo","Artist")=="Artist - Demo"&&LyricsFolderStem("..\\Demo","Artist")==null&&
            LyricsFolderStem("Demo:live","Artist")==null&&SafeLyricsFolder(@"\\server\share")==null,
            "Folder matching never accepts traversal, alternate streams or network paths");
        string path=Path.Combine(Path.GetTempPath(),"slot-lyrics-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        string timed=Path.Combine(path,"Певец - Тест.lrc"),plain=Path.Combine(path,"Певец - Тест.txt");
        try{
            File.WriteAllText(timed,"[00:02.30]Точный тест",Encoding.UTF8);
            File.WriteAllText(plain,"Обычный текст",Encoding.UTF8);
            string flat;
            var rows=FindLyricsInFolder(path,"Тест","Певец",out flat);
            CheckStudio(rows.Length==1&&rows[0].Seconds==2.3&&flat==null,"Local timed lyrics take precedence over a plain file");
            CheckStudio(FindLyricsInFolder(path,"Тест (Live)","Певец",out flat).Length==0&&flat==null,"Avoid importing another recording by fuzzy filename");
            File.WriteAllText(timed,"[00:02.30]",Encoding.UTF8);
            CheckStudio(FindLyricsInFolder(path,"Тест","Певец",out flat).Length==0&&flat=="Обычный текст","Plain local text never fabricates timings");
        }finally{File.Delete(timed);File.Delete(plain);Directory.Delete(path);}
    }
}
