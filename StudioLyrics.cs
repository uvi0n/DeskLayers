using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

public partial class Desk {
    sealed class TimedLine { public double Seconds; public string Text; }
    sealed class LyricsEditor { public string Key, Path; }
    sealed class LyricsRecord {public string syncedLyrics{get;set;}public bool instrumental{get;set;}public string trackName{get;set;}public string artistName{get;set;}public double duration{get;set;}}
    static readonly Regex lrcTime=new Regex(@"\[(\d{1,3}):(\d{2})(?:[\.:](\d{1,3}))?\]",RegexOptions.CultureInvariant);
    static readonly Regex lrcOffset=new Regex(@"\[offset\s*:\s*([+-]?\d+)\]",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    readonly Dictionary<string,TimedLine[]> lyricsOnlineCache=new Dictionary<string,TimedLine[]>();
    TimedLine[] trackLyrics=new TimedLine[0];
    string studioTrackAlbum="",lyricsKey=null;
    int displayLyricsIndex=-2;
    StackPanel studioLyricsPanel;
    TextBlock currentLyric,nextLyric;
    readonly Dictionary<string,DateTime> lyricsRetry=new Dictionary<string,DateTime>();
    DateTime lyricsRateUntil;
    bool findingLyrics, studioTrackHasMetadata;
    static TimedLine[] ReadTimedLyrics(string source){
        if(String.IsNullOrWhiteSpace(source)||source.Length>131072)return new TimedLine[0];
        var output=new List<TimedLine>();double adjustment=0;
        var tag=lrcOffset.Match(source);int off;
        if(tag.Success&&Int32.TryParse(tag.Groups[1].Value,out off))adjustment=Bound(off,-30000,30000)/1000;
        foreach(var line in source.Replace("\r","").Split('\n')){
            var marks=lrcTime.Matches(line);if(marks.Count==0)continue;
            var last=marks[marks.Count-1];string text=line.Substring(last.Index+last.Length).Trim();
            if(text.Length>220)text=text.Substring(0,220);
            foreach(Match m in marks){
                int minute=Int32.Parse(m.Groups[1].Value,CultureInfo.InvariantCulture),seconds=Int32.Parse(m.Groups[2].Value,CultureInfo.InvariantCulture);
                if(seconds>=60)continue;
                double frac=m.Groups[3].Success?Double.Parse("0."+m.Groups[3].Value,CultureInfo.InvariantCulture):0;
                output.Add(new TimedLine{Seconds=Math.Max(0,minute*60+seconds+frac-adjustment),Text=text});
                if(output.Count>=2500)return output.OrderBy(row=>row.Seconds).ToArray();
            }
        }
        return output.OrderBy(row=>row.Seconds).ToArray();
    }
    static int TimedIndex(TimedLine[] rows,double second){
        int lo=0,hi=rows.Length-1,best=-1;
        while(lo<=hi){int m=lo+(hi-lo)/2;if(rows[m].Seconds<=second){best=m;lo=m+1;}else hi=m-1;}
        return best;
    }
    string CurrentLyricsTrack(){return session==null||!studioTrackHasMetadata||String.IsNullOrWhiteSpace(status)?"":(status.Trim()+"\n"+(performer??"").Trim()).ToUpperInvariant();}
    static bool IsLocalLrc(string filename){
        Uri uri;return !String.IsNullOrWhiteSpace(filename)&&Uri.TryCreate(filename,UriKind.Absolute,out uri)&&uri.IsFile&&!uri.IsUnc&&Path.GetExtension(filename).Equals(".lrc",StringComparison.OrdinalIgnoreCase);
    }
    static TimedLine[] LocalTimedLyrics(string filename){
        if(!IsLocalLrc(filename)||!File.Exists(filename)||new FileInfo(filename).Length>256000)return new TimedLine[0];
        return ReadTimedLyrics(File.ReadAllText(filename));
    }
    void BuildStudioLyrics(StackPanel parent){
        studioLyricsPanel=new StackPanel{Margin=new Thickness(0,8,0,0),Visibility=Visibility.Collapsed};
        studioLyricsPanel.Children.Add(new Border{Height=1,Background=ColorBrush("#546879"),Margin=new Thickness(0,0,0,6)});
        currentLyric=Label("",13,Brushes.White);currentLyric.TextWrapping=TextWrapping.Wrap;currentLyric.MaxHeight=40;currentLyric.FontWeight=FontWeights.SemiBold;
        studioLyricsPanel.Children.Add(currentLyric);
        nextLyric=Label("",11,StudioMuted);nextLyric.TextWrapping=TextWrapping.Wrap;nextLyric.MaxHeight=28;nextLyric.Opacity=.65;studioLyricsPanel.Children.Add(nextLyric);
        parent.Children.Add(studioLyricsPanel);
    }
    void InvalidateLyrics(){lyricsKey=null;displayLyricsIndex=-2;}
    void RenderStudioLyrics(double seconds){
        if(studioLyricsPanel==null)return;
        var placement=p.Layout["music"];string key=CurrentLyricsTrack();
        if(!placement.StudioLyrics||studioFocus||String.IsNullOrEmpty(key)){
            studioLyricsPanel.Visibility=Visibility.Collapsed;return;
        }
        if(lyricsKey!=key){
            lyricsKey=key;displayLyricsIndex=-2;
            trackLyrics=new TimedLine[0];string path;
            if(p.StudioLyricsFiles.TryGetValue(key,out path))try{trackLyrics=LocalTimedLyrics(path);}catch(Exception){}
            TimedLine[] online;if(trackLyrics.Length==0&&lyricsOnlineCache.TryGetValue(key,out online))trackLyrics=online;
        }
        if(trackLyrics.Length==0){studioLyricsPanel.Visibility=Visibility.Collapsed;return;}
        int index=TimedIndex(trackLyrics,seconds);
        if(index==displayLyricsIndex)return;
        displayLyricsIndex=index;
        string lyric=index<0?"":trackLyrics[index].Text;
        studioLyricsPanel.Visibility=ShowIf(!String.IsNullOrWhiteSpace(lyric));currentLyric.Text=lyric;
        nextLyric.Text=index+1<trackLyrics.Length?trackLyrics[index+1].Text:"";
        if(playing&&lyric.Length>0&&p.StudioMotion&&SystemParameters.ClientAreaAnimation){
            var t=new TranslateTransform(0,5);currentLyric.RenderTransform=t;
            var move=new System.Windows.Media.Animation.DoubleAnimation(5,0,TimeSpan.FromMilliseconds(170));
            t.BeginAnimation(TranslateTransform.YProperty,move);
            currentLyric.BeginAnimation(UIElement.OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(.35,1,TimeSpan.FromMilliseconds(170)));
        }
    }
    static string LyricsServiceUrl(string title,string artist,string album,int seconds){
        return "https://lrclib.net/api/get?track_name="+Uri.EscapeDataString(title??"")+"&artist_name="+Uri.EscapeDataString(artist??"")+
            "&album_name="+Uri.EscapeDataString(album??"")+"&duration="+seconds.ToString(CultureInfo.InvariantCulture);
    }
    static string CleanTrackString(string value){
        return Regex.Replace((value??"").Trim().ToUpperInvariant(),@"\s+"," ");
    }
    static bool ExactLyricsHit(LyricsRecord row,string title,string artist,double seconds){
        return row!=null&&!row.instrumental&&!String.IsNullOrWhiteSpace(row.syncedLyrics)&&
            CleanTrackString(row.trackName)==CleanTrackString(title)&&CleanTrackString(row.artistName)==CleanTrackString(artist)&&Math.Abs(row.duration-seconds)<=3;
    }
    async Task<LyricsRecord[]> LyricsResponse(string url,bool multiple){
        using(var request=new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get,url)){
            request.Headers.UserAgent.ParseAdd("DeskLayers/"+InstalledVersion+" (+https://github.com/uvi0n/DeskLayers)");
            using(var reply=await http.SendAsync(request)){
                if((int)reply.StatusCode==429){
                    var delay=reply.Headers.RetryAfter;DateTime until=DateTime.UtcNow.AddMinutes(2);
                    if(delay!=null&&delay.Delta.HasValue)until=DateTime.UtcNow+delay.Delta.Value;
                    else if(delay!=null&&delay.Date.HasValue)until=delay.Date.Value.UtcDateTime;
                    lyricsRateUntil=until>DateTime.UtcNow?until:DateTime.UtcNow.AddMinutes(2);
                }
                if(!reply.IsSuccessStatusCode)return new LyricsRecord[0];
                var raw=await reply.Content.ReadAsStringAsync();
                if(raw.Length>262144)return new LyricsRecord[0];
                return multiple?json.Deserialize<LyricsRecord[]>(raw):new[]{json.Deserialize<LyricsRecord>(raw)};
            }
        }
    }
    async void CheckAutoLyrics(){
        if(IsDesignSelfTest||studioFocus||findingLyrics||DateTime.UtcNow<lyricsRateUntil||!playing||session==null)return;
        var music=p.Layout["music"];string key=CurrentLyricsTrack();
        if(!music.StudioLyrics||!music.StudioAutoLyrics||!music.Visible||duration.TotalSeconds<1||
            String.IsNullOrWhiteSpace(key)||String.IsNullOrWhiteSpace(performer)||lyricsOnlineCache.ContainsKey(key))return;
        if(p.StudioLyricsFiles.ContainsKey(key))return;
        DateTime reset;if(lyricsRetry.TryGetValue(key,out reset)&&DateTime.UtcNow<reset)return;
        if(lyricsRetry.Count>=80)lyricsRetry.Clear();lyricsRetry[key]=DateTime.UtcNow.AddMinutes(7);
        string name=status,artistName=performer,album=studioTrackAlbum;
        int span=(int)Math.Round(duration.TotalSeconds);
        findingLyrics=true;
        try{
            var at=await LyricsResponse(LyricsServiceUrl(name,artistName,album,span),false)??new LyricsRecord[0];
            var match=at.FirstOrDefault(x=>ExactLyricsHit(x,name,artistName,span));
            if(match==null&&DateTime.UtcNow>=lyricsRateUntil&&key==CurrentLyricsTrack()){
                await Task.Delay(350);
                if(key!=CurrentLyricsTrack()||!p.Layout["music"].StudioAutoLyrics)return;
                string url="https://lrclib.net/api/search?track_name="+Uri.EscapeDataString(name)+"&artist_name="+Uri.EscapeDataString(artistName);
                var result=await LyricsResponse(url,true)??new LyricsRecord[0];
                match=result.FirstOrDefault(x=>ExactLyricsHit(x,name,artistName,span));
            }
            if(match==null)return;
            var lines=ReadTimedLyrics(match.syncedLyrics);if(lines.Length==0)return;
            if(lyricsOnlineCache.Count>=12)lyricsOnlineCache.Clear();
            lyricsOnlineCache[key]=lines;
            if(key==CurrentLyricsTrack()&&p.Layout["music"].StudioAutoLyrics){InvalidateLyrics();PaintTime();}
        }catch(Exception){}
        finally{findingLyrics=false;}
    }
    void AttachLyricsOptions(StackPanel box,Placement draft,LyricsEditor edit,Action redraw){
        var panel=new StackPanel();
        var caption=Label(L("Синхронные строки из .lrc или поиск по текущему треку.","Show synced lines from an .lrc file or find lyrics for the current track."),12,StudioMuted);caption.TextWrapping=TextWrapping.Wrap;panel.Children.Add(caption);
        var on=Option(panel,L("Показывать текст трека","Show lyrics"),draft.StudioLyrics);on.Checked+=(s,e)=>{draft.StudioLyrics=true;redraw();};on.Unchecked+=(s,e)=>{draft.StudioLyrics=false;redraw();};
        var automatic=Option(panel,L("Искать текст автоматически в LRCLIB","Find lyrics automatically in LRCLIB"),draft.StudioAutoLyrics);
        automatic.Checked+=(s,e)=>{draft.StudioAutoLyrics=true;on.IsChecked=true;};
        automatic.Unchecked+=(s,e)=>draft.StudioAutoLyrics=false;
        var note=Label("",12,StudioMuted);note.TextWrapping=TextWrapping.Wrap;panel.Children.Add(note);
        if(String.IsNullOrEmpty(edit.Key))note.Text=L("Сначала запустите трек.","Play a track first.");
        else if(!String.IsNullOrEmpty(edit.Path))note.Text=L("Файл: ","File: ")+Path.GetFileName(edit.Path);
        var import=StudioButton(L("Выбрать файл .lrc…","Choose .lrc file…"),()=>{
            var d=new OpenFileDialog{Filter=L("Текст с таймкодами|*.lrc","Timed lyrics|*.lrc")};if(d.ShowDialog(this)!=true)return;
            try{if(LocalTimedLyrics(d.FileName).Length==0){note.Text=L("В файле нет таймкодов.","This file has no timestamps.");return;}
                edit.Path=d.FileName;on.IsChecked=true;note.Text=L("Файл: ","File: ")+Path.GetFileName(edit.Path);
            }catch(Exception){note.Text=L("Не удалось прочитать файл .lrc.","Could not read the .lrc file.");}
        });import.IsEnabled=!String.IsNullOrEmpty(edit.Key);panel.Children.Add(import);
        var remove=StudioButton(L("Отвязать файл","Unlink file"),()=>{edit.Path="";note.Text=L("Файл отвязан. Нажмите «Сохранить».","File unlinked. Click Save.");});remove.IsEnabled=import.IsEnabled;panel.Children.Add(remove);
        var privacy=Label(L("При поиске в LRCLIB передаются название, исполнитель, альбом и длительность. Автопоиск срабатывает на новом треке.","DeskLayers sends the title, artist, album and duration to LRCLIB. If enabled, it searches each time the track changes."),11,StudioMuted);privacy.TextWrapping=TextWrapping.Wrap;panel.Children.Add(privacy);
        Button searchLyrics=null;
        searchLyrics=StudioButton(L("Найти в LRCLIB","Find in LRCLIB"),async ()=>{
            if(findingLyrics)return;if(DateTime.UtcNow<lyricsRateUntil){note.Text=L("Сервис просит подождать. Попробуйте позже.","LRCLIB is limiting requests. Try again later.");return;}
            if(edit.Key!=CurrentLyricsTrack()||duration.TotalSeconds<1){note.Text=L("Трек изменился или нет длительности.","The track changed or its duration is unavailable.");return;}
            findingLyrics=true;searchLyrics.IsEnabled=false;note.Text=L("Ищу синхронный текст…","Looking for synced lyrics…");
            try{
                string url=LyricsServiceUrl(status,performer,studioTrackAlbum,(int)Math.Round(duration.TotalSeconds));
                using(var request=new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get,url)){
                    request.Headers.UserAgent.ParseAdd("DeskLayers/"+InstalledVersion+" (+https://github.com/uvi0n/DeskLayers)");
                    using(var reply=await http.SendAsync(request)){
                        if((int)reply.StatusCode==404){note.Text=L("Точных таймкодов для трека нет.","No matching timed lyrics for this track.");return;}
                        if((int)reply.StatusCode==429){note.Text=L("Сервис просит подождать. Попробуйте позже.","LRCLIB is limiting requests. Try again later.");return;}
                        if(!reply.IsSuccessStatusCode){note.Text=L("LRCLIB сейчас недоступен.","LRCLIB is unavailable right now.");return;}
                        string raw=await reply.Content.ReadAsStringAsync();
                        var payload=raw.Length<262144?json.Deserialize<LyricsRecord>(raw):null;
                        var rows=payload==null||payload.instrumental?new TimedLine[0]:ReadTimedLyrics(payload.syncedLyrics);
                        if(rows.Length==0){note.Text=L("Синхронный текст не найден.","No synced lyrics found.");return;}
                        if(lyricsOnlineCache.Count>=12)lyricsOnlineCache.Clear();
                        lyricsOnlineCache[edit.Key]=rows;on.IsChecked=true;note.Text=L("Текст найден. Нажмите «Сохранить».","Lyrics found. Click Save.");
                    }
                }
            }catch(Exception){note.Text=L("Не удалось подключиться к LRCLIB.","Could not connect to LRCLIB.");}
            finally{findingLyrics=false;searchLyrics.IsEnabled=true;}
        });searchLyrics.IsEnabled=import.IsEnabled;panel.Children.Add(searchLyrics);
        box.Children.Add(new Expander{Header=L("Текст трека","Lyrics"),Content=panel,Foreground=StudioMuted,Margin=new Thickness(0,10,0,8)});
    }
}