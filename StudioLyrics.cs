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
    sealed class LyricsRecord {public string syncedLyrics{get;set;}public bool instrumental{get;set;}}
    static readonly Regex lrcTime=new Regex(@"\[(\d{1,3}):(\d{2})(?:[\.:](\d{1,3}))?\]",RegexOptions.CultureInvariant);
    static readonly Regex lrcOffset=new Regex(@"\[offset\s*:\s*([+-]?\d+)\]",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    readonly Dictionary<string,TimedLine[]> lyricsOnlineCache=new Dictionary<string,TimedLine[]>();
    TimedLine[] trackLyrics=new TimedLine[0];
    string studioTrackAlbum="",lyricsKey=null;
    int displayLyricsIndex=-2;
    StackPanel studioLyricsPanel;
    TextBlock currentLyric;
    bool findingLyrics;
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
    string CurrentLyricsTrack(){return session==null||String.IsNullOrWhiteSpace(status)?"":(status.Trim()+"\n"+(performer??"").Trim()).ToUpperInvariant();}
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
        studioLyricsPanel.Children.Add(currentLyric);parent.Children.Add(studioLyricsPanel);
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
        if(playing&&lyric.Length>0)AnimateStudio(currentLyric,5);
    }
    static string LyricsServiceUrl(string title,string artist,string album,int seconds){
        return "https://lrclib.net/api/get?track_name="+Uri.EscapeDataString(title??"")+"&artist_name="+Uri.EscapeDataString(artist??"")+
            "&album_name="+Uri.EscapeDataString(album??"")+"&duration="+seconds.ToString(CultureInfo.InvariantCulture);
    }
    void AttachLyricsOptions(StackPanel box,Placement draft,LyricsEditor edit){
        var panel=new StackPanel();
        var caption=Label("Синхронные строки из .lrc или поиск по текущему треку.",12,StudioMuted);caption.TextWrapping=TextWrapping.Wrap;panel.Children.Add(caption);
        var on=Option(panel,"Показывать текст трека",draft.StudioLyrics);on.Checked+=(s,e)=>draft.StudioLyrics=true;on.Unchecked+=(s,e)=>draft.StudioLyrics=false;
        var note=Label("",12,StudioMuted);note.TextWrapping=TextWrapping.Wrap;panel.Children.Add(note);
        if(String.IsNullOrEmpty(edit.Key))note.Text="Сначала запустите трек.";
        else if(!String.IsNullOrEmpty(edit.Path))note.Text="Файл: "+Path.GetFileName(edit.Path);
        var import=StudioButton("Выбрать файл .lrc…",()=>{
            var d=new OpenFileDialog{Filter="Текст с таймкодами|*.lrc"};if(d.ShowDialog(this)!=true)return;
            try{if(LocalTimedLyrics(d.FileName).Length==0){note.Text="В файле нет таймкодов.";return;}
                edit.Path=d.FileName;on.IsChecked=true;note.Text="Файл: "+Path.GetFileName(edit.Path);
            }catch(Exception){note.Text="Не удалось прочитать файл .lrc.";}
        });import.IsEnabled=!String.IsNullOrEmpty(edit.Key);panel.Children.Add(import);
        var remove=StudioButton("Отвязать файл",()=>{edit.Path="";note.Text="Файл отвязан. Нажмите «Сохранить».";});remove.IsEnabled=import.IsEnabled;panel.Children.Add(remove);
        var privacy=Label("Поиск отправляет LRCLIB только название, исполнителя, альбом и длительность.",11,StudioMuted);privacy.TextWrapping=TextWrapping.Wrap;panel.Children.Add(privacy);
        Button searchLyrics=null;
        searchLyrics=StudioButton("Найти в LRCLIB",async ()=>{
            if(findingLyrics)return;
            if(edit.Key!=CurrentLyricsTrack()||duration.TotalSeconds<1){note.Text="Трек изменился или нет длительности.";return;}
            findingLyrics=true;searchLyrics.IsEnabled=false;note.Text="Ищу синхронный текст…";
            try{
                string url=LyricsServiceUrl(status,performer,studioTrackAlbum,(int)Math.Round(duration.TotalSeconds));
                using(var request=new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get,url)){
                    request.Headers.UserAgent.ParseAdd("DeskLayers/0.10.2 (+https://github.com/uvi0n/DeskLayers)");
                    using(var reply=await http.SendAsync(request)){
                        if((int)reply.StatusCode==404){note.Text="Точных таймкодов для трека нет.";return;}
                        if((int)reply.StatusCode==429){note.Text="Сервис просит подождать. Попробуйте позже.";return;}
                        if(!reply.IsSuccessStatusCode){note.Text="LRCLIB сейчас недоступен.";return;}
                        string raw=await reply.Content.ReadAsStringAsync();
                        var payload=raw.Length<262144?json.Deserialize<LyricsRecord>(raw):null;
                        var rows=payload==null||payload.instrumental?new TimedLine[0]:ReadTimedLyrics(payload.syncedLyrics);
                        if(rows.Length==0){note.Text="Синхронный текст не найден.";return;}
                        if(lyricsOnlineCache.Count>=12)lyricsOnlineCache.Clear();
                        lyricsOnlineCache[edit.Key]=rows;on.IsChecked=true;note.Text="Текст найден. Нажмите «Сохранить».";
                    }
                }
            }catch(Exception){note.Text="Не удалось подключиться к LRCLIB.";}
            finally{findingLyrics=false;searchLyrics.IsEnabled=true;}
        });searchLyrics.IsEnabled=import.IsEnabled;panel.Children.Add(searchLyrics);
        box.Children.Add(new Expander{Header="Текст трека",Content=panel,Foreground=StudioMuted,Margin=new Thickness(0,10,0,8)});
    }
}