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

    const string LiriQoEndpoint="https://api.liriqo-alfarrizi.my.id/v1/lyrics";
    static readonly HttpClient liriQoHttp=new HttpClient(new HttpClientHandler{
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate
    }){Timeout=TimeSpan.FromSeconds(9)};
    DateTime liriQoRetryAt;
    sealed class LiriQoResponse{
        public LiriQoMetadata metadata{get;set;}public double matchScore{get;set;}
        public LiriQoTrack primary{get;set;}public LiriQoTrack[] tracks{get;set;}
    }
    sealed class LiriQoMetadata{
        public string title{get;set;}public string artist{get;set;}public string album{get;set;}public double duration{get;set;}
    }
    sealed class LiriQoTrack{
        public string provider{get;set;}public LiriQoLine[] timed{get;set;}
    }
    sealed class LiriQoLine{
        public long? start{get;set;}public long? end{get;set;}public string text{get;set;}
        public bool isCue{get;set;}public bool isInstrumental{get;set;}
    }
    static string LiriQoUrl(string title,string artist,string album,int seconds){
        return LiriQoEndpoint+"?title="+Uri.EscapeDataString(title)+"&artist="+Uri.EscapeDataString(artist)+
            (String.IsNullOrWhiteSpace(album)?"":"&album="+Uri.EscapeDataString(album))+"&duration="+seconds.ToString(CultureInfo.InvariantCulture)+"&fast=1";
    }
    static string LiriQoStamp(long milliseconds){
        long hundredths=milliseconds/10;
        return String.Format(CultureInfo.InvariantCulture,"[{0:00}:{1:00}.{2:00}]",hundredths/6000,hundredths/100%60,hundredths%100);
    }
    static string LiriQoRejected(LiriQoResponse response,string title,string artist,string album,int seconds){
        var m=response==null?null:response.metadata;
        if(m==null)return "no-match";
        if(Double.IsNaN(response.matchScore)||response.matchScore<.96||response.matchScore>1)return "score";
        if(seconds<=0||seconds>3600||Double.IsNaN(m.duration)||Math.Abs(m.duration-seconds)>2)return "duration-match";
        if(!String.IsNullOrWhiteSpace(album)&&!String.IsNullOrWhiteSpace(m.album)&&CleanTrackString(album)!=CleanTrackString(m.album))return "album-match";
        var check=new LyricsRecord{trackName=m.title,artistName=m.artist,albumName=m.album,duration=m.duration};
        if(!LyricsMetadataMatches(check,title,artist,seconds))return "track-match";
        return null;
    }
    static string LiriQoReportMessage(string state,int status,LiriQoResponse response){
        string message;
        switch(state){
            case "ok":message=L("Найдены строки с таймкодами.","Timed lines found.");break;
            case "no-match":message=L("База не нашла эту запись.","The catalog found no matching recording.");break;
            case "score":message=L("База не уверена в совпадении. Slot не стал подставлять чужой текст.","The catalog match was uncertain; Slot did not substitute another song.");break;
            case "duration-match":message=L("Длительность записи в базе отличается","The catalog recording duration differs");
                if(response!=null&&response.metadata!=null)message+=" ("+response.metadata.duration.ToString("0.#",CultureInfo.InvariantCulture)+L(" с"," s")+")";break;
            case "album-match":message=L("Альбом в базе отличается от того, который передал плеер.","The catalog album differs from the one reported by the player.");break;
            case "track-match":message=L("Название или исполнители не совпали с данными плеера.","The title or artists did not match the player metadata.");break;
            case "source":message=L("Ответ есть, но нет таймкодов из поддерживаемого источника.","Response received, but it contains no timed lines from a supported source.");break;
            case "format":message=L("Ответ пришёл, но Slot не смог разобрать его как данные текста.","Response received, but Slot could not read it as lyrics data.");break;
            case "busy":message=L("Запрос уже идёт. Повторите проверку чуть позже.","A lookup is already running. Try again shortly.");break;
            case "cooldown":message=L("Сервис временно ограничил запросы или не ответил. Повторите чуть позже.","The service temporarily limited requests or did not respond. Try again shortly.");break;
            case "timeout":message=L("Сервер не ответил за 8 секунд.","The service did not respond within 8 seconds.");break;
            case "dns":message=L("Не удалось определить адрес сервиса (DNS).","Could not resolve the service address (DNS).");break;
            case "tls":message=L("Не удалось установить защищённое соединение (TLS).","Could not establish a secure connection (TLS).");break;
            case "stopped":message=L("Проверка отменена: трек сменился или фоновая работа приостановлена.","Check cancelled because the track changed or background work was paused.");break;
            case "http":message=status==429?L("Сервис просит подождать.","The service is rate limiting."):
                status==401||status==403||status==451?L("Сервис или сеть отклонили запрос.","The service or network rejected the request."):
                status>=500?L("Временная ошибка сервиса.","Temporary server error."):L("Сервис не выдал текст по этому запросу.","The service did not return lyrics for this request.");break;
            default:message=L("Не удалось подключиться к сервису из Slot.","Slot could not connect to the service.");break;
        }
        return "LiriQo: "+(status>0?"HTTP "+status.ToString(CultureInfo.InvariantCulture)+" · ":"")+message;
    }
    static string LiriQoDiagnosticField(string value){
        return String.IsNullOrWhiteSpace(value)?L("нет","missing"):new String(value.Where(ch=>!Char.IsControl(ch)).Take(100).ToArray());
    }
    void AddLiriQoDiagnostics(StackPanel panel,Placement saved){
        var content=new StackPanel();
        var note=Label(L("Проверит путь от плеера до LiriQo. При нажатии отправит название, исполнителя, альбом и длительность текущего трека. Отчёт не содержит текста песни, путей или паролей.",
            "Checks the route from the player to LiriQo. Clicking sends the current title, artist, album and duration. The report excludes lyrics, paths and passwords."),11,StudioMuted);
        note.TextWrapping=TextWrapping.Wrap;content.Children.Add(note);
        var report=Label("",12,StudioMuted);report.Name="LiriQoDiagnosticReport";report.TextWrapping=TextWrapping.Wrap;report.TextTrimming=TextTrimming.None;
        var buttons=new WrapPanel();
        Button run=null,copy=null;
        run=StudioButton(L("Проверить текущий трек","Check current track"),async ()=>{
            run.IsEnabled=false;copy.IsEnabled=false;
            try{
                string title=lyricTrackTitle,artist=lyricTrackArtist,album=studioTrackAlbum,key=CurrentOnlineLyricsKey();
                int seconds=LookupDuration();bool clock=HasLyricClock();
                string header="Slot "+InstalledVersion+Environment.NewLine+L("Плеер: ","Player: ")+LiriQoDiagnosticField(title)+" · "+LiriQoDiagnosticField(artist)+
                    " · "+LiriQoDiagnosticField(album)+" · "+(seconds>0?seconds.ToString(CultureInfo.InvariantCulture)+L(" с"," s"):L("длительность неизвестна","duration missing"));
                header+=Environment.NewLine+(saved.StudioLyrics&&saved.StudioAutoLyrics&&p.StudioLiriQo?L("Показ, автопоиск и LiriQo включены.","Lyrics, auto lookup and LiriQo are on."):
                    L("Проверьте, что показ текста, автопоиск и LiriQo включены и сохранены.","Check that lyrics, auto lookup and LiriQo are enabled and saved."));
                if(session==null){report.Text=header+Environment.NewLine+L("Windows не видит медиаплеер. Запустите трек.","Windows sees no media player. Play a track.");return;}
                if(String.IsNullOrWhiteSpace(title)||String.IsNullOrWhiteSpace(artist)){
                    report.Text=header+Environment.NewLine+L("Windows не передала название или исполнителя. Запрос не отправлен.","Windows did not report the title or artist. No request sent.");return;
                }
                if(seconds<=0){
                    report.Text=header+Environment.NewLine+L("Плеер не передаёт длительность. Без неё Slot не сверяет версию для караоке. Запрос не отправлен.","The player did not report the duration. Slot needs it to match the recording. No request sent.");return;
                }
                report.Text=header+Environment.NewLine+L("Проверяю LiriQo…","Checking LiriQo…");
                string result="";
                var timed=await FindLiriQoLyrics(title,artist,album,seconds,()=>key==CurrentOnlineLyricsKey()&&!quitting&&!fullscreenPaused,CancellationToken.None,
                    (state,status,payload)=>result=LiriQoReportMessage(state,status,payload));
                report.Text=header+Environment.NewLine+result;
                if(timed!=null)report.Text+=" · "+timed.Source+Environment.NewLine+(clock?
                    L("Плеер передаёт позицию для синхронизации.","The player reports position for synchronization."):
                    L("Текст доступен, но Windows не передаёт позицию для караоке.","Lyrics are available, but Windows does not report playback position for karaoke."));
            }finally{run.IsEnabled=true;copy.IsEnabled=!String.IsNullOrWhiteSpace(report.Text);}
        });
        run.Name="CheckLiriQoCurrentTrack";buttons.Children.Add(run);
        copy=StudioButton(L("Копировать отчёт","Copy report"),()=>{try{Clipboard.SetText(report.Text);}catch(System.Runtime.InteropServices.ExternalException){}});
        copy.Name="CopyLiriQoDiagnostic";copy.IsEnabled=false;buttons.Children.Add(copy);
        content.Children.Add(buttons);content.Children.Add(report);
        panel.Children.Add(new Expander{Header=L("Диагностика поиска текста","Lyrics lookup diagnostics"),Content=content,IsExpanded=false,Foreground=StudioMuted,Margin=new Thickness(0,4,0,8)});
    }
    static LyricsRecord MatchLiriQo(LiriQoResponse response,string title,string artist,string album,int seconds){
        var m=response==null?null:response.metadata;
        if(LiriQoRejected(response,title,artist,album,seconds)!=null)return null;
        var record=new LyricsRecord{trackName=m.title,artistName=m.artist,albumName=m.album,duration=m.duration};
        foreach(var track in new[]{response.primary}.Concat(response.tracks??new LiriQoTrack[0]).Take(16)){
            // Keep the published community sources; do not rely on private streaming adapters.
            if(track==null||(track.provider!="unison_community"&&track.provider!="lrclib")||
                track.timed==null||track.timed.Length==0||track.timed.Length>1000)continue;
            var lrc=new StringBuilder();long previous=-1,ending=-1,max=(seconds+2L)*1000;
            foreach(var line in track.timed){
                if(line==null||line.isCue||line.isInstrumental||String.IsNullOrWhiteSpace(line.text))continue;
                if(!line.start.HasValue||line.start.Value<previous||line.start.Value<0||line.start.Value>max||line.text.Length>2048){
                    lrc.Clear();break;
                }
                var lyric=line.text.Replace('\r',' ').Replace('\n',' ').Trim();
                if(lyric.Length==0)continue;
                previous=line.start.Value;
                ending=line.end.HasValue&&line.end.Value>previous&&line.end.Value<=max?line.end.Value:-1;
                lrc.Append(LiriQoStamp(previous)).AppendLine(lyric);
                if(lrc.Length>120000){lrc.Clear();break;}
            }
            if(lrc.Length==0)continue;
            if(ending>previous)lrc.AppendLine(LiriQoStamp(ending));
            record.syncedLyrics=lrc.ToString();
            record.Source=track.provider=="unison_community"?"Unison · LiriQo":"LRCLIB · LiriQo";
            if(ReadTimedLyrics(record.syncedLyrics).Any(line=>!String.IsNullOrWhiteSpace(line.Text)))return record;
        }
        return null;
    }
    bool liriQoRequestActive;
    async Task<LyricsRecord> FindLiriQoLyrics(string title,string artist,string album,int seconds,Func<bool> valid,CancellationToken cancel,
        Action<string,int,LiriQoResponse> report=null){
        Action<string,int,LiriQoResponse> update=report??((stage,code,body)=>{});
        if(report==null&&!p.StudioLiriQo)return null;
        if(IsDesignSelfTest||IsDesignPreview||!valid()){update("stopped",0,null);return null;}
        if(DateTime.UtcNow<liriQoRetryAt){update("cooldown",0,null);return null;}
        if(liriQoRequestActive){update("busy",0,null);return null;}
        if(seconds<=0||seconds>3600||String.IsNullOrWhiteSpace(title)||title.Length>240||
            String.IsNullOrWhiteSpace(artist)||artist.Length>240||album!=null&&album.Length>240){update("format",0,null);return null;}
        var work=BackgroundWorkToken;
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel,work))
        using(var req=new HttpRequestMessage(HttpMethod.Get,LiriQoUrl(title,artist,album,seconds))){
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            req.Headers.UserAgent.ParseAdd(BrandName+"/"+InstalledVersion+" (+https://github.com/uvi0n/Slot)");
            liriQoRequestActive=true;int status=0;
            try{
                using(var reply=await liriQoHttp.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,timeout.Token)){
                    status=(int)reply.StatusCode;
                    if(status==403||status==429||status>=500){
                        var after=reply.Headers.RetryAfter;var now=DateTime.UtcNow;
                        var until=after==null?now.AddMinutes(2):after.Date.HasValue?after.Date.Value.UtcDateTime:
                            after.Delta.HasValue?now.Add(after.Delta.Value):now.AddMinutes(2);
                        liriQoRetryAt=until>now?until:now.AddMinutes(2);
                    }
                    if(!valid()){update("stopped",status,null);return null;}
                    if(!reply.IsSuccessStatusCode){update("http",status,null);return null;}
                    var content=reply.Content.Headers.ContentType;
                    if(content==null||!String.Equals(content.MediaType,"application/json",StringComparison.OrdinalIgnoreCase)||
                        reply.Content.Headers.ContentLength>LyricsBodyLimit){update("format",status,null);return null;}
                    string raw;
                    using(var body=await reply.Content.ReadAsStreamAsync())
                    using(timeout.Token.Register(()=>body.Dispose()))
                        raw=await ReadLyricsPayload(body,LyricsBodyLimit,timeout.Token);
                    if(!valid()||(report==null&&!p.StudioLiriQo)){update("stopped",status,null);return null;}
                    if(String.IsNullOrEmpty(raw)){update("format",status,null);return null;}
                    var payload=json.Deserialize<LiriQoResponse>(raw);
                    var mismatch=LiriQoRejected(payload,title,artist,album,seconds);
                    if(mismatch!=null){update(mismatch,status,payload);return null;}
                    var match=MatchLiriQo(payload,title,artist,album,seconds);
                    update(match==null?"source":"ok",status,payload);
                    return match;
                }
            }catch(HttpRequestException error){liriQoRetryAt=DateTime.UtcNow.AddSeconds(45);update(LyricHealthError(error),status,null);return null;}
             catch(IOException){update(timeout.IsCancellationRequested?"timeout":"connect",status,null);return null;}
             catch(ObjectDisposedException){update(work.IsCancellationRequested||cancel.IsCancellationRequested?"stopped":"timeout",status,null);return null;}
             catch(OperationCanceledException){
                bool stopped=cancel.IsCancellationRequested||work.IsCancellationRequested;
                if(!stopped)liriQoRetryAt=DateTime.UtcNow.AddSeconds(45);
                update(stopped?"stopped":"timeout",status,null);return null;
             }
             catch(InvalidOperationException){update("format",status,null);return null;}
             catch(ArgumentException){update("format",status,null);return null;}
             finally{liriQoRequestActive=false;}
        }
    }
    async Task<LyricsRecord> FindOnlineLyricBackup(string title,string artist,string album,int seconds,Func<bool> valid,CancellationToken cancel){
        var alternate=await FindLiriQoLyrics(title,artist,album,seconds,valid,cancel);
        if(alternate!=null||!valid()||cancel.IsCancellationRequested)return alternate;
        return await FindKaralyrLyrics(title,artist,album,seconds,valid,cancel);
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
    void AddAlternateLyricsOptions(StackPanel panel,LyricsEditor edit,Placement saved){
        var useLiriQo=Option(panel,L("Запасной онлайн-поиск: LiriQo","Online fallback: LiriQo"),edit.LiriQo);
        useLiriQo.Name="LyricsLiriQoFallback";
        useLiriQo.Checked+=(s,e)=>edit.LiriQo=true;useLiriQo.Unchecked+=(s,e)=>edit.LiriQo=false;
        var liriQoNote=Label(L("Если LRCLIB недоступен или нет строк с таймкодами, Slot может отправить название, исполнителя, альбом и длительность в LiriQo. Сервис ведёт журнал запросов. Изменение вступает в силу после сохранения.",
            "If LRCLIB is unavailable or has no timed lyrics, Slot can send the title, artist, album and duration to LiriQo. The service keeps request logs. Save to apply."),11,StudioMuted);
        liriQoNote.TextWrapping=TextWrapping.Wrap;panel.Children.Add(liriQoNote);
        var useKaralyr=Option(panel,L("Karalyr как запасной источник","Karalyr as a fallback"),edit.Karalyr);
        useKaralyr.Name="LyricsKaralyrFallback";
        useKaralyr.Checked+=(s,e)=>edit.Karalyr=true;useKaralyr.Unchecked+=(s,e)=>edit.Karalyr=false;
        var privacy=Label(L("Если LRCLIB не ответит или не найдёт синхронный текст, Slot проверит небольшой каталог Karalyr. Передаются название, исполнитель, альбом и длительность.","If LRCLIB is unreachable or has no timed lyrics, Slot checks Karalyr’s small catalog. This sends the title, artist, album and duration."),11,StudioMuted);
        privacy.TextWrapping=TextWrapping.Wrap;panel.Children.Add(privacy);
        AddLiriQoDiagnostics(panel,saved);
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
    void CheckAlternateLyricsSources(){
        var diagnostics=new StackPanel();AddLiriQoDiagnostics(diagnostics,new Placement());
        var details=((Expander)diagnostics.Children[0]).Content as StackPanel;
        var diagnosticButtons=details.Children.OfType<WrapPanel>().Single();
        var runDiagnostic=diagnosticButtons.Children.OfType<Button>().Single(button=>button.Name=="CheckLiriQoCurrentTrack");
        var copyDiagnostic=diagnosticButtons.Children.OfType<Button>().Single(button=>button.Name=="CopyLiriQoDiagnostic");
        CheckStudio(runDiagnostic.IsEnabled&&!copyDiagnostic.IsEnabled,"LiriQo diagnostics waits for an explicit click and has no empty report to copy");
        if(session==null){
            runDiagnostic.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var text=details.Children.OfType<TextBlock>().Single(line=>line.Name=="LiriQoDiagnosticReport");
            CheckStudio(copyDiagnostic.IsEnabled&&text.Text.Contains("Windows")&&!text.Text.Contains("HTTP"),"No player produces a copyable local diagnostic without a web request");
        }
        const string sample="{\"metadata\":{\"title\":\"Точный трек\",\"artist\":\"Band, Guest\",\"album\":\"Album\",\"duration\":150},\"matchScore\":1,\"primary\":{\"provider\":\"unison_community\",\"timed\":[{\"start\":7000,\"end\":8200,\"text\":\"Первая тестовая строка\"},{\"start\":8500,\"end\":11000,\"text\":\"Вторая тестовая строка\"}]}}";
        var sampleResult=json.Deserialize<LiriQoResponse>(sample);
        CheckStudio(LiriQoRejected(sampleResult,"Точный трек","Guest, Band","Album",160)=="duration-match"&&
            LiriQoRejected(sampleResult,"Точный трек","Guest, Band","Other",150)=="album-match"&&
            LiriQoRejected(sampleResult,"Other","Guest, Band","Album",150)=="track-match"&&
            LiriQoRejected(null,"Test","Band","",150)=="no-match"&&LiriQoReportMessage("http",429,null).Contains("429"),
            "LiriQo diagnostics distinguish unmatched recordings, album, duration and HTTP failures");
        var accepted=MatchLiriQo(sampleResult,"Точный трек","Guest, Band","Album",150);
        var lyricLines=accepted==null?new TimedLine[0]:ReadTimedLyrics(accepted.syncedLyrics);
        CheckStudio(accepted!=null&&accepted.Source=="Unison · LiriQo"&&lyricLines.Length==3&&
            lyricLines[0].Seconds==7&&lyricLines[1].Seconds==8.5&&lyricLines[2].Seconds==11&&lyricLines[2].Text=="",
            "LiriQo maps milliseconds and preserves the last cue end");
        sampleResult.matchScore=.9;
        CheckStudio(MatchLiriQo(sampleResult,"Точный трек","Guest, Band","Album",150)==null,"A fuzzy LiriQo result never replaces a recording");
        sampleResult.matchScore=1;
        CheckStudio(MatchLiriQo(sampleResult,"Точный трек","Guest, Band","Other",150)==null&&
            MatchLiriQo(sampleResult,"Точный трек","Guest, Band","Album",158)==null&&
            MatchLiriQo(sampleResult,"Точный трек (Live)","Guest, Band","Album",150)==null,
            "LiriQo rejects album, duration and recording mismatches");
        sampleResult.primary.provider="private_streaming_fixture";
        CheckStudio(MatchLiriQo(sampleResult,"Точный трек","Guest, Band","Album",150)==null,
            "LiriQo does not use unknown or private streaming providers");
        CheckStudio(LiriQoUrl("A & B","Band","",150).StartsWith(LiriQoEndpoint+"?title=A%20%26%20B&",StringComparison.Ordinal)
            &&!new Profile().StudioLiriQo,"LiriQo endpoint is fixed and is opt-in");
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
