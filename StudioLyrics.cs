using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

public partial class Desk {
    sealed class TimedLine { public double Seconds; public string Text; }
    sealed class LyricsEditor { public string Key, Path; }
    sealed class LyricsRecord {public string syncedLyrics{get;set;}public bool instrumental{get;set;}public string trackName{get;set;}public string artistName{get;set;}public string albumName{get;set;}public double duration{get;set;}}
    static readonly Regex creditSplit=new Regex(@"\s*(?:[,;]|\bfeat\.?\s+|\bft\.?\s+)\s*",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex lrcTime=new Regex(@"\[(\d{1,3}):(\d{2})(?:[\.:](\d{1,3}))?\]",RegexOptions.CultureInvariant);
    static readonly Regex lrcOffset=new Regex(@"\[offset\s*:\s*([+-]?\d+)\]",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    readonly Dictionary<string,TimedLine[]> lyricsOnlineCache=new Dictionary<string,TimedLine[]>();
    TimedLine[] trackLyrics=new TimedLine[0];
    string studioTrackAlbum="",lyricsKey=null;
    int displayLyricsIndex=-2;
    LyricView studioLyricsPanel;
    static readonly string[] LyricStyles={"classic","fade","karaoke"};
    static string LyricStyle(Placement pos){
        var style=pos.Look==null?null:pos.Look.LyricsStyle;
        return Array.IndexOf(LyricStyles,style)>=0?style:"fade";
    }
    static string LyricStyleName(string mode){
        return mode=="karaoke"?L("Караоке","Karaoke"):mode=="classic"?L("Без анимации","Classic"):L("Плавное появление","Soft fade");
    }
    sealed class LyricHighlight : TextBlock {
        protected override System.Windows.Automation.Peers.AutomationPeer OnCreateAutomationPeer(){return null;}
    }
    sealed class LyricView : StackPanel {
        readonly Grid row;
        readonly TextBlock current,highlight,next;
        readonly TranslateTransform rise=new TranslateTransform();
        readonly RectangleGeometry clip=new RectangleGeometry();
        double filled;
        string mode;
        public LyricView(){
            Margin=new Thickness(0,8,0,0);
            Children.Add(new Border{Height=1,Background=ColorBrush("#546879"),Margin=new Thickness(0,0,0,6)});
            current=Label("",13,Brushes.White);current.MaxHeight=40;current.FontWeight=FontWeights.SemiBold;
            highlight=new LyricHighlight{FontSize=13,TextTrimming=TextTrimming.CharacterEllipsis,Margin=current.Margin,MaxHeight=40,FontWeight=FontWeights.SemiBold};
            highlight.IsHitTestVisible=false;highlight.Clip=clip;
            row=new Grid{HorizontalAlignment=HorizontalAlignment.Left,ClipToBounds=true,RenderTransform=rise};
            row.Children.Add(current);row.Children.Add(highlight);Children.Add(row);
            highlight.SizeChanged+=(s,e)=>UpdateClip();
            next=Label("",11,StudioMuted);next.TextWrapping=TextWrapping.Wrap;next.MaxHeight=28;Children.Add(next);
        }
        public void SetLook(Placement pos,Brush ink,Brush accent){
            string choice=LyricStyle(pos);
            if(mode!=choice){StopTransition();mode=choice;}
            bool karaoke=mode=="karaoke";
            var active=WidgetBrush(pos,"lyrics",ink);
            var secondary=WidgetBrush(pos,"lyrics-next",accent);
            current.Foreground=karaoke?secondary:active;highlight.Foreground=active;next.Foreground=secondary;
            next.Opacity=WidgetColor(pos,"lyrics-next")==null?.72:1;
            current.TextWrapping=karaoke?TextWrapping.NoWrap:TextWrapping.Wrap;
            highlight.Visibility=ShowIf(karaoke);
            if(karaoke)highlight.Text=current.Text;
        }
        public void SetLines(string first,string following,bool motion){
            current.Text=first;highlight.Text=mode=="karaoke"?first:"";next.Text=following;
            next.Visibility=ShowIf(!String.IsNullOrWhiteSpace(following));
            StopTransition();
            if(mode=="fade"&&motion&&!String.IsNullOrWhiteSpace(first))AnimateFade();
        }
        public void AnimateFade(){
            var time=TimeSpan.FromMilliseconds(225);
            row.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.25,1,time){FillBehavior=FillBehavior.Stop});
            rise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(3,0,time){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
        void StopTransition(){row.BeginAnimation(UIElement.OpacityProperty,null);rise.BeginAnimation(TranslateTransform.YProperty,null);}
        public void SetProgress(double fraction){if(mode!="karaoke")return;filled=fraction;UpdateClip();}
        void UpdateClip(){clip.Rect=new Rect(0,0,highlight.ActualWidth*filled,highlight.ActualHeight);}
    }
    static double LyricProgress(TimedLine[] lines,int index,double seconds,double trackEnd){
        if(index<0||index>=lines.Length)return 0;
        double start=lines[index].Seconds;
        double end=index+1<lines.Length?lines[index+1].Seconds:trackEnd;
        return end>start?Bound((seconds-start)/(end-start),0,1):1;
    }
    readonly Dictionary<string,DateTime> lyricsRetry=new Dictionary<string,DateTime>();
    DateTime lyricsRateUntil;
    bool findingLyrics, studioTrackHasMetadata;
    static TimedLine[] ReadTimedLyrics(string source){
        if(String.IsNullOrWhiteSpace(source)||source.Length>131072)return new TimedLine[0];
        var output=new List<TimedLine>();double adjustment=0;
        var tag=lrcOffset.Match(source);int off;
        if(tag.Success&&Int32.TryParse(tag.Groups[1].Value,out off))adjustment=Bound(off,-30000,30000)/1000;
        foreach(var line in source.Replace("\r\n","\n").Replace('\r','\n').Split('\n')){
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
        return ReadTimedLyrics(DecodeLrc(File.ReadAllBytes(filename)));
    }
    static string DecodeLrc(byte[] bytes){
        if(bytes.Length>=4&&((bytes[0]==255&&bytes[1]==254&&bytes[2]==0&&bytes[3]==0)||(bytes[0]==0&&bytes[1]==0&&bytes[2]==254&&bytes[3]==255)))
            return new UTF32Encoding(bytes[0]==0,true,true).GetString(bytes,4,bytes.Length-4);
        if(bytes.Length>=2){
            if(bytes[0]==255&&bytes[1]==254)return Encoding.Unicode.GetString(bytes,2,bytes.Length-2);
            if(bytes[0]==254&&bytes[1]==255)return Encoding.BigEndianUnicode.GetString(bytes,2,bytes.Length-2);
        }
        // A BOM-less UTF-16 LRC still has ASCII timestamps with alternating NULs.
        for(int i=0;i+7<bytes.Length&&i<1024;i+=2){
            if(bytes[i]==91&&bytes[i+1]==0&&bytes[i+2]>=48&&bytes[i+2]<=57&&bytes[i+3]==0)
                return Encoding.Unicode.GetString(bytes);
            if(bytes[i]==0&&bytes[i+1]==91&&bytes[i+2]==0&&bytes[i+3]>=48&&bytes[i+3]<=57)
                return Encoding.BigEndianUnicode.GetString(bytes);
        }
        int start=bytes.Length>=3&&bytes[0]==239&&bytes[1]==187&&bytes[2]==191?3:0;
        try{return new UTF8Encoding(false,true).GetString(bytes,start,bytes.Length-start);}
        catch(DecoderFallbackException){return Encoding.Default.GetString(bytes);}
    }
    void BuildStudioLyrics(StackPanel parent){
        studioLyricsPanel=new LyricView{Visibility=Visibility.Collapsed};
        parent.Children.Add(studioLyricsPanel);
    }
    FrameworkElement LyricPreview(Placement draft,Brush ink,Brush accent){
        var view=new LyricView();
        view.SetLook(draft,ink,accent);
        view.SetLines(L("Эта строка звучит сейчас","This is the line playing now"),L("Следующая строка текста","Here comes the next lyric line"),false);
        if(LyricStyle(draft)=="fade"&&p.StudioMotion&&SystemParameters.ClientAreaAnimation){
            RoutedEventHandler animate=null;
            animate=(sender,args)=>{view.Loaded-=animate;view.AnimateFade();};
            view.Loaded+=animate;
        }
        view.SetProgress(.58);
        return view;
    }
    void InvalidateLyrics(){lyricsKey=null;displayLyricsIndex=-2;}
    double CurrentMediaSeconds(){
        double seconds=position.TotalSeconds;
        if(playing&&sampled!=default(DateTimeOffset))
            seconds+=Math.Max(0,(DateTimeOffset.UtcNow-sampled).TotalSeconds)*speed;
        return duration.TotalSeconds>0?Bound(seconds,0,duration.TotalSeconds):Math.Max(0,seconds);
    }
    void RenderStudioLyrics(double seconds){
        if(studioLyricsPanel==null)return;
        var placement=p.Layout["music"];string key=CurrentLyricsTrack();
        if(!placement.StudioLyrics||studioFocus||String.IsNullOrEmpty(key)){
            studioLyricsPanel.Visibility=Visibility.Collapsed;displayLyricsIndex=-2;return;
        }
        if(lyricsKey!=key){
            lyricsKey=key;displayLyricsIndex=-2;
            trackLyrics=new TimedLine[0];string path;
            if(p.StudioLyricsFiles.TryGetValue(key,out path))try{trackLyrics=LocalTimedLyrics(path);}catch(Exception){}
            TimedLine[] online;if(trackLyrics.Length==0&&lyricsOnlineCache.TryGetValue(key,out online))trackLyrics=online;
        }
        if(trackLyrics.Length==0){studioLyricsPanel.Visibility=Visibility.Collapsed;return;}
        int index=TimedIndex(trackLyrics,seconds);
        if(index!=displayLyricsIndex){
            displayLyricsIndex=index;
            string lyric=index<0?"":trackLyrics[index].Text;
            studioLyricsPanel.Visibility=ShowIf(!String.IsNullOrWhiteSpace(lyric));
            studioLyricsPanel.SetLines(lyric,index+1<trackLyrics.Length?trackLyrics[index+1].Text:"",playing&&p.StudioMotion&&SystemParameters.ClientAreaAnimation);
        }
        studioLyricsPanel.SetProgress(LyricProgress(trackLyrics,index,seconds,duration.TotalSeconds));
    }
    void CheckLyricPresentation(){
        var draft=p.Layout["music"].Draft();draft.StudioLyrics=true;draft.Look.LyricsStyle="karaoke";
        draft.Look.Colors["lyrics"]="#E89040";draft.Look.Colors["lyrics-next"]="#80CAD2";
        var parsed=json.Deserialize<Placement>(json.Serialize(draft));
        CheckStudio(LyricStyle(parsed)=="karaoke"&&WidgetColor(parsed,"lyrics")=="#E89040"&&WidgetColor(parsed,"lyrics-next")=="#80CAD2","Lyric style and both colors persist");
        var preview=(LyricView)LyricPreview(parsed,Brushes.White,Brushes.Gray);
        preview.Measure(new Size(230,110));preview.Arrange(new Rect(0,0,230,110));preview.UpdateLayout();
        var lyricGrid=preview.Children.OfType<Grid>().Single();
        var words=lyricGrid.Children.OfType<TextBlock>().ToArray();
        var mask=(RectangleGeometry)words[1].Clip;
        CheckStudio(words[0].Text==words[1].Text&&words[1].ActualWidth>0&&Math.Abs(mask.Rect.Width/words[1].ActualWidth-.58)<.01,"Karaoke preview clips the active text");
        CheckStudio(((SolidColorBrush)words[0].Foreground).Color==ColorBrush("#80CAD2").Color&&((SolidColorBrush)words[1].Foreground).Color==ColorBrush("#E89040").Color,"Karaoke colors are visible in preview");
        parsed.Look.LyricsStyle="classic";preview.SetLook(parsed,Brushes.White,Brushes.Gray);
        CheckStudio(words[1].Visibility==Visibility.Collapsed&&((SolidColorBrush)words[0].Foreground).Color==ColorBrush("#E89040").Color,"Classic preview uses a single active line");
        parsed.Look.LyricsStyle="unknown";CheckStudio(LyricStyle(parsed)=="fade","Legacy and unknown lyrics settings use fade");
        var timed=ReadTimedLyrics("[00:02]One\n[00:04]Two");
        const string multilingual="[00:01]Ça va déjà?\r[00:02]日本語の例";
        foreach(Encoding encoding in new Encoding[]{Encoding.UTF8,Encoding.Unicode,Encoding.BigEndianUnicode,Encoding.UTF32,new UTF32Encoding(true,true)}){
            var bytes=encoding.GetPreamble().Concat(encoding.GetBytes(multilingual)).ToArray();
            var decoded=ReadTimedLyrics(DecodeLrc(bytes));
            CheckStudio(decoded.Length==2&&decoded[0].Text=="Ça va déjà?"&&decoded[1].Text=="日本語の例","Multilingual LRC with "+encoding.WebName);
        }
        CheckStudio(ReadTimedLyrics(DecodeLrc(Encoding.BigEndianUnicode.GetBytes(multilingual)))[1].Text=="日本語の例","BOM-less UTF-16 LRC");
        var accented=new LyricsRecord{trackName="L’amour – Live",artistName="Beyoncé feat. JAY-Z",duration=120,syncedLyrics="[00:02]Example"};
        CheckStudio(ExactLyricsHit(accented,"L'amour-Live","Beyonce\u0301, JAY-Z",120)&&!ExactLyricsHit(accented,"L'amour","Beyonce\u0301, JAY-Z",120)&&
            !ExactLyricsHit(accented,"L'amour-Live","Beyonce\u0301, Another Artist",120),"Unicode artist/title normalization preserves exact version and artist checks");
        CheckStudio(LyricProgress(timed,-1,1,6)==0&&LyricProgress(timed,0,3,6)==.5&&LyricProgress(timed,1,4,6)==0&&LyricProgress(timed,1,8,6)==1,"Karaoke progress on seek and final line");
    }
    static string LyricsServiceUrl(string title,string artist,string album,int seconds){
        return "https://lrclib.net/api/get?track_name="+Uri.EscapeDataString(title??"")+"&artist_name="+Uri.EscapeDataString(artist??"")+
            "&album_name="+Uri.EscapeDataString(album??"")+"&duration="+seconds.ToString(CultureInfo.InvariantCulture);
    }
    static string CleanTrackString(string value){
        string clean=(value??"").Normalize(NormalizationForm.FormKC).Replace("’","'").Replace("‘","'").Replace("“","\"").Replace("”","\"")
            .Replace("‐","-").Replace("‑","-").Replace("–","-").Replace("—","-").Replace("\u200B","").Replace("\uFEFF","");
        clean=Regex.Replace(clean,@"\s*-\s*","-");
        return Regex.Replace(clean.Trim().ToUpperInvariant(),@"\s+"," ");
    }
    static string[] Credits(string value){
        return creditSplit.Split(CleanTrackString(value)).Where(part=>part.Trim().Length>0).Select(part=>part.Trim()).ToArray();
    }
    static bool ExactLyricsHit(LyricsRecord row,string title,string artist,double seconds){
        if(row==null||row.instrumental||String.IsNullOrWhiteSpace(row.syncedLyrics)||Math.Abs(row.duration-seconds)>3||
            CleanTrackString(row.trackName)!=CleanTrackString(title))return false;
        string left=CleanTrackString(row.artistName),right=CleanTrackString(artist);
        if(left.Length==0||right.Length==0)return false;
        return left==right||Credits(left).SequenceEqual(Credits(right));
    }
    static LyricsRecord BestLyricsHit(LyricsRecord[] rows,string title,string artist,string album,int seconds){
        var requestedAlbum=CleanTrackString(album);
        var eligible=(rows??new LyricsRecord[0]).Where(row=>ExactLyricsHit(row,title,artist,seconds)).OrderByDescending(
            row=>requestedAlbum.Length>0&&CleanTrackString(row.albumName)==requestedAlbum).ThenBy(row=>Math.Abs(row.duration-seconds));
        return eligible.FirstOrDefault();
    }
    async Task<LyricsRecord> FindTimedLyrics(string title,string artist,string album,int seconds,Func<bool> valid){
        if(String.IsNullOrWhiteSpace(title)||String.IsNullOrWhiteSpace(artist)||seconds<1||seconds>3600)return null;
        var found=BestLyricsHit(await LyricsResponse(LyricsServiceUrl(title,artist,album,seconds),false),title,artist,album,seconds);
        if(found!=null||DateTime.UtcNow<lyricsRateUntil||!valid())return found;
        await Task.Delay(350);
        if(!valid()||DateTime.UtcNow<lyricsRateUntil)return null;
        // Search by the title and first credit for reach, but require all credits when selecting the result.
        string primary=creditSplit.Split(artist).FirstOrDefault()??artist;
        string url="https://lrclib.net/api/search?track_name="+Uri.EscapeDataString(title)+"&artist_name="+Uri.EscapeDataString(primary);
        var rows=await LyricsResponse(url,true);
        return BestLyricsHit(rows,title,artist,album,seconds);
    }
    async Task<LyricsRecord[]> LyricsResponse(string url,bool multiple){
        using(var request=new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get,url)){
            request.Headers.UserAgent.ParseAdd(BrandName+"/"+InstalledVersion+" (+https://github.com/uvi0n/Slot)");
            using(var reply=await http.SendAsync(request)){
                if((int)reply.StatusCode==429){
                    var delay=reply.Headers.RetryAfter;DateTime until=DateTime.UtcNow.AddMinutes(2);
                    if(delay!=null&&delay.Delta.HasValue)until=DateTime.UtcNow+delay.Delta.Value;
                    else if(delay!=null&&delay.Date.HasValue)until=delay.Date.Value.UtcDateTime;
                    lyricsRateUntil=until>DateTime.UtcNow?until:DateTime.UtcNow.AddMinutes(2);
                }
                if((int)reply.StatusCode>=500)reply.EnsureSuccessStatusCode();
                if(!reply.IsSuccessStatusCode)return new LyricsRecord[0];
                var raw=await reply.Content.ReadAsStringAsync();
                if(raw.Length>2097152)return new LyricsRecord[0];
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
            var match=await FindTimedLyrics(name,artistName,album,span,()=>key==CurrentLyricsTrack()&&p.Layout["music"].StudioAutoLyrics);
            if(match==null)return;
            var lines=ReadTimedLyrics(match.syncedLyrics);if(lines.Length==0)return;
            if(lyricsOnlineCache.Count>=12)lyricsOnlineCache.Clear();
            lyricsOnlineCache[key]=lines;
            if(key==CurrentLyricsTrack()&&p.Layout["music"].StudioAutoLyrics){InvalidateLyrics();PaintTime();}
        }catch(Exception){}
        finally{findingLyrics=false;}
    }
    void AddLyricsStyleSettings(StackPanel box,Placement draft,Action redraw){
        box.Children.Add(Label(L("Появление строк","Line animation"),13,StudioMuted));
        var mode=new ComboBox{Name="LyricAppearanceMode",ItemsSource=LyricStyles.Select(LyricStyleName).ToArray(),SelectedIndex=Array.IndexOf(LyricStyles,LyricStyle(draft)),Margin=new Thickness(0,3,0,4)};
        box.Children.Add(mode);
        var hint=Label("",11,StudioMuted);hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);
        Action explain=()=>{hint.Text=LyricStyle(draft)=="karaoke"?
            L("Подсветка идёт от начала строки к концу, не по отдельным словам. ","Highlight sweeps across the line, not word by word. "):"";
            hint.Text+=L("Цвет текущей и следующей строк меняется в разделе «Шрифт и цвета».","Set colors for the current and next lines under Font and colors.");};
        explain();
        mode.SelectionChanged+=(sender,args)=>{
            if(mode.SelectedIndex<0)return;
            draft.Look.LyricsStyle=LyricStyles[mode.SelectedIndex];explain();redraw();
        };
    }
    void AttachLyricsOptions(StackPanel box,Placement draft,LyricsEditor edit,Action redraw){
        var panel=new StackPanel();
        var caption=Label(L("Синхронные строки из .lrc или поиск по текущему треку.","Show synced lines from an .lrc file or find lyrics for the current track."),12,StudioMuted);caption.TextWrapping=TextWrapping.Wrap;panel.Children.Add(caption);
        var on=Option(panel,L("Показывать текст трека","Show lyrics"),draft.StudioLyrics);on.Checked+=(s,e)=>{draft.StudioLyrics=true;redraw();};on.Unchecked+=(s,e)=>{draft.StudioLyrics=false;redraw();};
        AddLyricsStyleSettings(panel,draft,redraw);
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
        var privacy=Label(L("При поиске в LRCLIB передаются название, исполнитель, альбом и длительность. Автопоиск срабатывает на новом треке.","Slot sends the title, artist, album and duration to LRCLIB. If enabled, it searches each time the track changes."),11,StudioMuted);privacy.TextWrapping=TextWrapping.Wrap;panel.Children.Add(privacy);
        Button searchLyrics=null;
        searchLyrics=StudioButton(L("Найти в LRCLIB","Find in LRCLIB"),async ()=>{
            if(findingLyrics)return;if(DateTime.UtcNow<lyricsRateUntil){note.Text=L("Сервис просит подождать. Попробуйте позже.","LRCLIB is limiting requests. Try again later.");return;}
            if(edit.Key!=CurrentLyricsTrack()||duration.TotalSeconds<1){note.Text=L("Трек изменился или нет длительности.","The track changed or its duration is unavailable.");return;}
            findingLyrics=true;searchLyrics.IsEnabled=false;note.Text=L("Ищу синхронный текст…","Looking for synced lyrics…");
            try{
                var payload=await FindTimedLyrics(status,performer,studioTrackAlbum,(int)Math.Round(duration.TotalSeconds),()=>edit.Key==CurrentLyricsTrack());
                if(edit.Key!=CurrentLyricsTrack()){note.Text=L("Для другого трека откройте настройки заново.","Reopen settings to look up another track.");return;}
                if(DateTime.UtcNow<lyricsRateUntil){note.Text=L("Сервис просит подождать. Попробуйте позже.","LRCLIB is limiting requests. Try again later.");return;}
                var rows=payload==null?new TimedLine[0]:ReadTimedLyrics(payload.syncedLyrics);
                if(rows.Length==0){note.Text=L("В LRCLIB нет синхронного текста для этой версии. Можно добавить .lrc вручную.","LRCLIB has no timed lyrics for this version. You can import an .lrc file.");return;}
                if(lyricsOnlineCache.Count>=12)lyricsOnlineCache.Clear();
                lyricsOnlineCache[edit.Key]=rows;on.IsChecked=true;note.Text=L("Текст найден. Нажмите «Сохранить».","Lyrics found. Click Save.");
            }catch(Exception){note.Text=L("Не удалось подключиться к LRCLIB.","Could not connect to LRCLIB.");}
            finally{findingLyrics=false;searchLyrics.IsEnabled=true;}
        });searchLyrics.IsEnabled=import.IsEnabled;panel.Children.Add(searchLyrics);
        box.Children.Add(new Expander{Header=L("Текст трека","Lyrics"),Content=panel,Foreground=StudioMuted,Margin=new Thickness(0,10,0,8)});
    }
}