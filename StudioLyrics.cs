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
    sealed class LyricsRecord {public string syncedLyrics{get;set;}public string plainLyrics{get;set;}public bool instrumental{get;set;}public string trackName{get;set;}public string artistName{get;set;}public string albumName{get;set;}public double duration{get;set;}}
    static readonly Regex creditSplit=new Regex(@"(?:\s*[,;•·]\s*|\s+(?:&|×|и)\s+|\s+\b(?:feat|ft)\.?\s+)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex lrcTime=new Regex(@"\[(\d{1,3}):(\d{2})(?:[\.:](\d{1,3}))?\]",RegexOptions.CultureInvariant);
    static readonly Regex lrcOffset=new Regex(@"\[offset\s*:\s*([+-]?\d+)\]",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex wordTime=new Regex(@"<\d{1,3}:[0-5]\d(?:[.,:]\d{1,3})?>",RegexOptions.CultureInvariant);
    static readonly Regex captionTime=new Regex(@"^\s*(?<start>(?:\d{1,3}:)?[0-5]\d:[0-5]\d[.,]\d{3})\s+-->\s+(?<end>(?:\d{1,3}:)?[0-5]\d:[0-5]\d[.,]\d{3})(?:\s+.*)?$",RegexOptions.CultureInvariant);
    readonly Dictionary<string,TimedLine[]> lyricsOnlineCache=new Dictionary<string,TimedLine[]>();
    readonly Dictionary<string,string> plainLyricsCache=new Dictionary<string,string>();
    string currentPlainLyrics,currentReadableLyrics;
    ScrollViewer plainLyricPane;
    TextBlock plainLyricText;
    static readonly Regex displayTitleTag=new Regex(@"\s*[\(\[]\s*(?:explicit|цензура|18\+)\s*[\)\]]\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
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
    readonly System.Windows.Threading.DispatcherTimer lyricsPoll=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
    Action<string> lyricInspectorStatus;
    string lyricLookupKey,lyricLookupState;
    void SetLyricStatus(string key,string state){
        lyricLookupKey=key;lyricLookupState=state;
        if(lyricInspectorStatus!=null)lyricInspectorStatus(key);
    }
    static bool ShouldLookupLyrics(Placement pos,bool inspector,bool focused){
        return pos.StudioLyrics&&pos.StudioAutoLyrics&&(inspector||(pos.Visible&&!focused));
    }
    bool findingLyrics, studioTrackHasMetadata;
    static TimedLine[] ReadTimedLyrics(string source){
        if(String.IsNullOrWhiteSpace(source)||source.Length>131072)return new TimedLine[0];
        var output=new List<TimedLine>();double adjustment=0;
        var tag=lrcOffset.Match(source);int off;
        if(tag.Success&&Int32.TryParse(tag.Groups[1].Value,out off))adjustment=Bound(off,-30000,30000)/1000;
        foreach(var line in source.Replace("\r\n","\n").Replace('\r','\n').Split('\n')){
            var marks=lrcTime.Matches(line);if(marks.Count==0)continue;
            var last=marks[marks.Count-1];string text=wordTime.Replace(line.Substring(last.Index+last.Length),"").Trim();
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
    static bool ResolveLyricNames(string reportedTitle,string reportedArtist,string albumArtist,out string title,out string artist){
        title=(reportedTitle??"").Trim();artist=(reportedArtist??"").Trim();
        if(title.Length==0)return false;
        // Some players publish “Artist — Title” as one field and leave the artist field blank.
        string[] pair=Regex.Split(title,@"\s+(?:—|–|-)\s+",RegexOptions.CultureInvariant);
        if(artist.Length==0&&pair.Length==2&&pair.All(item=>!String.IsNullOrWhiteSpace(item))){
            var availableArtist=CleanTrackString(albumArtist);
            if(availableArtist.Length==0||availableArtist==CleanTrackString(pair[0])){
                artist=pair[0].Trim();title=pair[1].Trim();
            }
        }
        if(artist.Length==0)artist=(albumArtist??"").Trim();
        string check=CleanTrackString(artist);
        return check.Length>0&&check!="VARIOUS ARTISTS"&&check!="РАЗНЫЕ ИСПОЛНИТЕЛИ"&&check!="ЯНДЕКС МУЗЫКА";
    }
    string CurrentLyricsTrack(){return session==null||!studioTrackHasMetadata?"":(lyricTrackTitle+"\n"+lyricTrackArtist).ToUpperInvariant();}
    static bool IsLocalLyricsFile(string filename){
        Uri uri;return !String.IsNullOrWhiteSpace(filename)&&Uri.TryCreate(filename,UriKind.Absolute,out uri)&&uri.IsFile&&!uri.IsUnc&&
            new[]{".lrc",".srt",".vtt",".txt"}.Contains(Path.GetExtension(filename),StringComparer.OrdinalIgnoreCase);
    }
    static double CaptionSeconds(string time){
        var parts=time.Replace(',','.').Split(':');
        double sum=0;foreach(string part in parts)sum=sum*60+Double.Parse(part,CultureInfo.InvariantCulture);
        return sum;
    }
    sealed class CaptionCue{public double Start,End;public string Text;}
    static TimedLine[] ReadCaptionLyrics(string raw){
        if(String.IsNullOrWhiteSpace(raw)||raw.Length>131072)return new TimedLine[0];
        var cues=new List<CaptionCue>();
        string[] blocks=Regex.Split(raw.Replace("\r\n","\n").Replace('\r','\n'),@"\n[ \t]*\n");
        foreach(string block in blocks){
            string[] lines=block.Split('\n');int first=Array.FindIndex(lines,line=>!String.IsNullOrWhiteSpace(line));
            if(first<0||lines[first].StartsWith("WEBVTT")||lines[first].StartsWith("NOTE")||lines[first]=="STYLE"||lines[first]=="REGION")continue;
            int at=first;Match cue=captionTime.Match(lines[at]);
            if(!cue.Success&&at+1<lines.Length)cue=captionTime.Match(lines[++at]);
            if(!cue.Success)continue;
            double start=CaptionSeconds(cue.Groups["start"].Value),end=CaptionSeconds(cue.Groups["end"].Value);
            if(end<=start)continue;
            string words=System.Net.WebUtility.HtmlDecode(Regex.Replace(String.Join(" ",lines.Skip(at+1)),@"<[^>\n]{1,120}>","")).Trim();
            if(words.Length>220)words=words.Substring(0,220);
            if(words.Length==0)continue;
            cues.Add(new CaptionCue{Start=start,End=end,Text=words});if(cues.Count>=1250)break;
        }
        var sorted=cues.OrderBy(c=>c.Start).ToArray();var rows=new List<TimedLine>();
        for(int i=0;i<sorted.Length;i++){
            var cue=sorted[i];rows.Add(new TimedLine{Seconds=cue.Start,Text=cue.Text});
            if(i+1==sorted.Length||cue.End<sorted[i+1].Start)rows.Add(new TimedLine{Seconds=cue.End,Text=""});
        }
        return rows.ToArray();
    }
    static TimedLine[] LocalLyrics(string filename,out string flat){
        flat=null;
        if(!IsLocalLyricsFile(filename)||!File.Exists(filename)||new FileInfo(filename).Length>256000)return new TimedLine[0];
        string source=DecodeLrc(File.ReadAllBytes(filename));string ext=Path.GetExtension(filename).ToLowerInvariant();
        if(ext==".lrc")return ReadTimedLyrics(source);
        if(ext==".srt"||ext==".vtt")return ReadCaptionLyrics(source);
        if(source.Length<=32768)flat=source.Trim();
        return new TimedLine[0];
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
        plainLyricText=Label("",13,Brushes.White);plainLyricText.TextWrapping=TextWrapping.Wrap;plainLyricText.TextTrimming=TextTrimming.None;
        plainLyricPane=new ScrollViewer{Content=plainLyricText,MaxHeight=91,Margin=new Thickness(0,7,0,0),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Visibility=Visibility.Collapsed};
        parent.Children.Add(plainLyricPane);
        lyricsPoll.Tick+=(sender,args)=>CheckAutoLyrics();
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
    static bool ReliableLyricClock(double positionSeconds,double totalSeconds,DateTimeOffset stamp,double rate,bool running,DateTimeOffset now){
        if(positionSeconds<0||positionSeconds>36000||(totalSeconds>0&&positionSeconds>totalSeconds+1))return false;
        if(totalSeconds<=0&&positionSeconds<=0)return false;
        if(!running)return true;
        if(stamp==default(DateTimeOffset)||Double.IsNaN(rate)||Double.IsInfinity(rate)||rate<=0||rate>8)return false;
        double age=(now-stamp).TotalSeconds;
        return age>=-2&&(totalSeconds>0?positionSeconds+Math.Max(0,age)*rate<=totalSeconds+6:age<=30);
    }
    bool HasLyricClock(){
        return ReliableLyricClock(position.TotalSeconds,duration.TotalSeconds,sampled,speed,playing,DateTimeOffset.UtcNow);
    }
    double CurrentMediaSeconds(){
        double seconds=position.TotalSeconds;
        if(playing&&HasLyricClock())seconds+=Math.Max(0,(DateTimeOffset.UtcNow-sampled).TotalSeconds)*speed;
        return duration.TotalSeconds>0?Bound(seconds,0,duration.TotalSeconds):Math.Max(0,seconds);
    }
    static string ReadableLyrics(TimedLine[] timed,string plain){
        if(!String.IsNullOrWhiteSpace(plain))return plain;
        return String.Join("\n",timed.Where(line=>!String.IsNullOrWhiteSpace(line.Text)).Select(line=>line.Text));
    }
    void PaintLoadedLyrics(bool clockAvailable,double seconds){
        int index=clockAvailable?TimedIndex(trackLyrics,seconds):-1;
        if(index<0){
            studioLyricsPanel.Visibility=Visibility.Collapsed;displayLyricsIndex=-2;
            var readable=currentReadableLyrics??"";
            if(plainLyricText.Text!=readable){plainLyricText.Text=readable;plainLyricPane.ScrollToTop();}
            plainLyricPane.Visibility=ShowIf(readable.Length>0);return;
        }
        plainLyricPane.Visibility=Visibility.Collapsed;
        if(index!=displayLyricsIndex){
            displayLyricsIndex=index;
            string lyric=trackLyrics[index].Text;
            studioLyricsPanel.Visibility=ShowIf(!String.IsNullOrWhiteSpace(lyric));
            studioLyricsPanel.SetLines(lyric,index+1<trackLyrics.Length?trackLyrics[index+1].Text:"",playing&&p.StudioMotion&&SystemParameters.ClientAreaAnimation);
        }
        studioLyricsPanel.SetProgress(LyricProgress(trackLyrics,index,seconds,duration.TotalSeconds));
    }
    void RenderStudioLyrics(double seconds){
        if(studioLyricsPanel==null)return;
        var placement=p.Layout["music"];string key=CurrentLyricsTrack();
        if(!placement.StudioLyrics||studioFocus||String.IsNullOrEmpty(key)){
            studioLyricsPanel.Visibility=plainLyricPane.Visibility=Visibility.Collapsed;displayLyricsIndex=-2;return;
        }
        if(lyricsKey!=key){
            lyricsKey=key;displayLyricsIndex=-2;
            trackLyrics=new TimedLine[0];currentPlainLyrics=null;string path;
            if(p.StudioLyricsFiles.TryGetValue(key,out path))try{trackLyrics=LocalLyrics(path,out currentPlainLyrics);}catch(Exception){}
            TimedLine[] online;
            if(trackLyrics.Length==0&&String.IsNullOrEmpty(currentPlainLyrics)&&lyricsOnlineCache.TryGetValue(key,out online))trackLyrics=online;
            if(String.IsNullOrEmpty(currentPlainLyrics))plainLyricsCache.TryGetValue(key,out currentPlainLyrics);
            currentReadableLyrics=ReadableLyrics(trackLyrics,currentPlainLyrics);plainLyricPane.ScrollToTop();
        }
        PaintLoadedLyrics(HasLyricClock(),seconds);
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
        var duet=new LyricsRecord{trackName="ДИНАСТИЯ",artistName="VILLIAN,madk1d",albumName="Красивое Зло",duration=150,syncedLyrics="[00:02]Synthetic test"};
        foreach(var credit in new[]{"VILLIAN & madk1d","VILLIAN • madk1d","madk1d × VILLIAN","VILLIAN и madk1d"})
            CheckStudio(ExactLyricsHit(duet,"Династия",credit,150),"Recorded duo credits match platform display separators");
        CheckStudio(!ExactLyricsHit(duet,"Династия","VILLIAN & Another",150)&&!ExactLyricsHit(duet,"Династия (Live)","VILLIAN & madk1d",150)&&
            !ExactLyricsHit(duet,"Династия","VILLIAN & madk1d",160),"Separator normalization does not guess the artist or edition");
        string browserTitle,browserArtist;
        CheckStudio(ResolveLyricNames("VILLIAN & madk1d — ДИНАСТИЯ","","",out browserTitle,out browserArtist)&&browserTitle=="ДИНАСТИЯ"&&
            ExactLyricsHit(duet,browserTitle,browserArtist,150),"Combined Windows media metadata can find the exact duet");
        CheckStudio(ResolveLyricNames("Династия","","VILLIAN, madk1d",out browserTitle,out browserArtist)&&ExactLyricsHit(duet,browserTitle,browserArtist,150)&&
            !ResolveLyricNames("Династия","","Various Artists",out browserTitle,out browserArtist),"Use the album artist only when the track artist is missing");
        var caption=ReadCaptionLyrics("WEBVTT\r\n\r\none\r\n00:02.500 --> 00:04.000 align:start\r\n<v singer>A &amp; B\r\n\r\nNOTE ignore\r\n00:05.000 --> 00:06.000\r\nIgnore\r\n\r\n7\r\n00:00:07,100 --> 00:00:08,300\r\nSecond");
        CheckStudio(caption.Length==4&&caption[0].Seconds==2.5&&caption[0].Text=="A & B"&&caption[1].Text==""&&caption[2].Seconds==7.1,"WebVTT and SRT cues, markup and instrumental gaps");
        CheckStudio(ReadTimedLyrics("[00:02]<00:02.30>Word").Single().Text=="Word","Enhanced LRC word markers do not leak into display");
        var now=DateTimeOffset.UtcNow;
        CheckStudio(!ReliableLyricClock(0,0,default(DateTimeOffset),1,true,now)&&!ReliableLyricClock(0,150,default(DateTimeOffset),1,true,now)&&
            ReliableLyricClock(4,0,now,1,true,now)&&ReliableLyricClock(0,150,now,1,true,now),"Only animate when player has a credible clock");
        var priorLines=trackLyrics;var priorReadable=currentReadableLyrics;
        trackLyrics=ReadTimedLyrics("[00:03]Fixture line\n[00:04]Next test");currentReadableLyrics=ReadableLyrics(trackLyrics,null);
        PaintLoadedLyrics(false,0);
        CheckStudio(plainLyricPane.Visibility==Visibility.Visible&&plainLyricText.Text.Contains("Fixture line")&&studioLyricsPanel.Visibility==Visibility.Collapsed,"Known song still displays while Windows position is unavailable");
        PaintLoadedLyrics(true,3.2);
        CheckStudio(plainLyricPane.Visibility==Visibility.Collapsed&&studioLyricsPanel.Visibility==Visibility.Visible,"Karaoke resumes after timeline recovers");
        trackLyrics=priorLines;currentReadableLyrics=priorReadable;InvalidateLyrics();RenderStudioLyrics(0);
        var plain=new LyricsRecord{trackName="Ёлка",artistName="Band, Guest",albumName="Album",duration=180,plainLyrics="Test plain lyrics."};
        CheckStudio(BestLyricsHit(new[]{plain},"Елка [18+]","Guest, Band","Album",180)==null&&
            BestLyricsHit(new[]{plain},"Елка [18+]","Guest, Band","Album",180,false)==plain&&
            BestLyricsHit(new[]{plain},"Елка (Live)","Band, Guest","Album",180,false)==null,"Plain fallback handles display tags and Cyrillic without matching other versions");
        CheckStudio(CacheLyrics("fixture",plain)&&plainLyricsCache.ContainsKey("fixture")&&!lyricsOnlineCache.ContainsKey("fixture"),"Plain fallback does not fabricate timestamps");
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
        return Regex.Replace(clean.Trim().ToUpperInvariant().Replace("Ё","Е"),@"\s+"," ");
    }
    static string[] Credits(string value){
        return creditSplit.Split(CleanTrackString(value)).Where(part=>part.Trim().Length>0).Select(part=>part.Trim()).Distinct().OrderBy(part=>part,StringComparer.Ordinal).ToArray();
    }
    static string ComparableLyricTitle(string title){return CleanTrackString(displayTitleTag.Replace(title??"",""));}
    static bool ExactLyricsHit(LyricsRecord row,string title,string artist,double seconds){
        return row!=null&&!String.IsNullOrWhiteSpace(row.syncedLyrics)&&LyricsMetadataMatches(row,title,artist,seconds);
    }
    static bool LyricsMetadataMatches(LyricsRecord row,string title,string artist,double seconds){
        if(row==null||row.instrumental||(seconds>0&&Math.Abs(row.duration-seconds)>3)||
            ComparableLyricTitle(row.trackName)!=ComparableLyricTitle(title))return false;
        string left=CleanTrackString(row.artistName),right=CleanTrackString(artist);
        if(left.Length==0||right.Length==0)return false;
        return left==right||Credits(left).SequenceEqual(Credits(right));
    }
    static LyricsRecord BestLyricsHit(LyricsRecord[] rows,string title,string artist,string album,int seconds,bool timed=true){
        var requestedAlbum=CleanTrackString(album);
        var eligible=(rows??new LyricsRecord[0]).Where(row=>timed?ExactLyricsHit(row,title,artist,seconds):
            LyricsMetadataMatches(row,title,artist,seconds)&&!String.IsNullOrWhiteSpace(row.plainLyrics)).ToArray();
        if(seconds<=0){
            if(requestedAlbum.Length==0){
                // Without both the Windows duration and album, allow reading only when
                // exact title/credits point to one duration cluster. Do not guess timing.
                return !timed&&eligible.Length>0&&eligible.Max(row=>row.duration)-eligible.Min(row=>row.duration)<=3?eligible[0]:null;
            }
            var albumMatches=eligible.Where(row=>CleanTrackString(row.albumName)==requestedAlbum).ToArray();
            if(albumMatches.Length==0||albumMatches.Max(row=>row.duration)-albumMatches.Min(row=>row.duration)>3)return null;
            return albumMatches[0];
        }
        return eligible.OrderByDescending(row=>requestedAlbum.Length>0&&CleanTrackString(row.albumName)==requestedAlbum)
            .ThenBy(row=>Math.Abs(row.duration-seconds)).FirstOrDefault();
    }
    async Task<LyricsRecord> FindLyrics(string title,string artist,string album,int seconds,Func<bool> valid){
        if(String.IsNullOrWhiteSpace(title)||String.IsNullOrWhiteSpace(artist)||seconds>3600)return null;
        var matches=new List<LyricsRecord>();
        var term=displayTitleTag.Replace(title,"").Trim();
        var artists=creditSplit.Split(artist).Select(name=>name.Trim()).Where(name=>name.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
        string search="https://lrclib.net/api/search?";
        var urls=new List<string>();
        if(seconds>0)urls.Add(LyricsServiceUrl(title,artist,album,seconds));
        foreach(var credit in artists)urls.Add(search+"track_name="+Uri.EscapeDataString(term)+"&artist_name="+Uri.EscapeDataString(credit));
        urls.Add(search+"q="+Uri.EscapeDataString(term));
        for(int i=0;i<urls.Count;i++){
            if(!valid()||DateTime.UtcNow<lyricsRateUntil)break;
            if(i!=0)await Task.Delay(350);
            if(!valid()||DateTime.UtcNow<lyricsRateUntil)break;
            var rows=await LyricsResponse(urls[i],!urls[i].Contains("/api/get?"));
            var synced=BestLyricsHit(rows,title,artist,album,seconds);
            if(synced!=null&&ReadTimedLyrics(synced.syncedLyrics).Any(line=>line.Text.Length>0))return synced;
            matches.AddRange(rows);
        }
        return valid()?BestLyricsHit(matches.ToArray(),title,artist,album,seconds,false):null;
    }
    bool CacheLyrics(string key,LyricsRecord record){
        if(record==null)return false;
        var lines=ReadTimedLyrics(record.syncedLyrics);
        if(lines.Any(line=>line.Text.Length>0)){
            if(lyricsOnlineCache.Count>=12)lyricsOnlineCache.Clear();
            lyricsOnlineCache[key]=lines;plainLyricsCache.Remove(key);return true;
        }
        var words=(record.plainLyrics??"").Trim();
        if(words.Length==0||words.Length>32768)return false;
        if(plainLyricsCache.Count>=12)plainLyricsCache.Clear();
        plainLyricsCache[key]=words;return true;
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
                if((int)reply.StatusCode!=404&&(int)reply.StatusCode!=429)reply.EnsureSuccessStatusCode();
                if(!reply.IsSuccessStatusCode)return new LyricsRecord[0];
                var raw=await reply.Content.ReadAsStringAsync();
                if(raw.Length>2097152)return new LyricsRecord[0];
                return multiple?json.Deserialize<LyricsRecord[]>(raw):new[]{json.Deserialize<LyricsRecord>(raw)};
            }
        }
    }
    int LookupDuration(){return duration.TotalSeconds>0&&duration.TotalSeconds<=3600?(int)Math.Round(duration.TotalSeconds):0;}
    async void CheckAutoLyrics(){
        if(IsDesignSelfTest)return;
        var music=p.Layout["music"];string key=CurrentLyricsTrack();
        bool active=!quitting&&ShouldLookupLyrics(music,lyricInspectorStatus!=null,studioFocus);
        if(!active||session==null||String.IsNullOrWhiteSpace(key)){
            lyricsPoll.Stop();if(!findingLyrics)SetLyricStatus(key,"");return;
        }
        if(!lyricsPoll.IsEnabled)lyricsPoll.Start();
        if(lyricsKey==key&&(trackLyrics.Length>0||!String.IsNullOrEmpty(currentPlainLyrics))){SetLyricStatus(key,trackLyrics.Length>0?(HasLyricClock()?"ready":"position"):"plain");return;}
        if(findingLyrics)return;
        if(DateTime.UtcNow<lyricsRateUntil){SetLyricStatus(key,"rate");return;}
        int span=LookupDuration();
        DateTime reset;if(lyricsRetry.TryGetValue(key,out reset)&&DateTime.UtcNow<reset)return;
        if(lyricsRetry.Count>=80)lyricsRetry.Clear();
        lyricsRetry[key]=DateTime.UtcNow.AddSeconds(35);
        string name=lyricTrackTitle,artistName=lyricTrackArtist,album=studioTrackAlbum;
        findingLyrics=true;SetLyricStatus(key,"search");
        try{
            var match=await FindLyrics(name,artistName,album,span,()=>key==CurrentLyricsTrack()&&ShouldLookupLyrics(music,lyricInspectorStatus!=null,studioFocus));
            bool current=key==CurrentLyricsTrack()&&ShouldLookupLyrics(music,lyricInspectorStatus!=null,studioFocus);
            if(!current){lyricsRetry.Remove(key);return;}
            if(!CacheLyrics(key,match)){
                bool rate=DateTime.UtcNow<lyricsRateUntil;
                lyricsRetry[key]=rate?lyricsRateUntil:DateTime.UtcNow.AddMinutes(7);
                SetLyricStatus(key,rate?"rate":"missing");return;
            }
            InvalidateLyrics();PaintTime();SetLyricStatus(key,lyricsOnlineCache.ContainsKey(key)?(HasLyricClock()?"ready":"position"):"plain");
        }catch(Exception){if(key==CurrentLyricsTrack())SetLyricStatus(key,"offline");}
        finally{findingLyrics=false;}
    }
    string AutomaticLyricStatus(){
        if(!p.Layout["music"].StudioAutoLyrics)return L("Включите автопоиск и сохраните один раз.","Turn on auto lookup and save once.");
        if(session==null)return L("Windows не видит плеер. Запустите музыку и проверьте, есть ли трек в панели громкости Windows.","Windows cannot see a player. Start playback and check the Windows media panel.");
        if(String.IsNullOrEmpty(CurrentLyricsTrack()))return L("Плеер не передал название или исполнителя трека.","The player did not supply the track title or artist.");
        if(lyricLookupKey!=CurrentLyricsTrack())return L("Ожидаю данные трека…","Waiting for track information…");
        switch(lyricLookupState){
            case "ready":return L("Синхронный текст найден.","Synced lyrics found.");
            case "position":return L("Текст найден. Плеер не передаёт позицию: показываю текст без караоке.","Lyrics found. The player supplies no position: showing reading mode.");
            case "plain":return L("Текст найден без таймкодов. Можно читать без караоке.","Lyrics found without timestamps. Reading mode only.");
            case "search":return L("Ищу синхронный текст…","Looking for synced lyrics…");
            case "missing":return L("Для этой версии трека в LRCLIB нет текста. Можно добавить файл с текстом.","LRCLIB has no lyrics for this version. You can import a lyrics file.");
            case "offline":return L("LRCLIB недоступен. Повторю автоматически.","LRCLIB is unavailable. Slot will retry automatically.");
            case "rate":return L("LRCLIB просит подождать. Повторю автоматически.","LRCLIB is rate limiting. Slot will retry automatically.");
            default:return L("Ожидаю данные трека…","Waiting for track information…");
        }
    }
    void AddLyricsStyleSettings(StackPanel box,Placement draft,Action redraw){
        box.Children.Add(Label(L("Появление строк","Line animation"),13,StudioMuted));
        var mode=new ComboBox{Name="LyricAppearanceMode",ItemsSource=LyricStyles.Select(LyricStyleName).ToArray(),SelectedIndex=Array.IndexOf(LyricStyles,LyricStyle(draft)),Margin=new Thickness(0,3,0,4)};
        box.Children.Add(mode);
        var hint=Label("",11,StudioMuted);hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);
        Action explain=()=>{hint.Text=LyricStyle(draft)=="karaoke"?
            L("Подсветка идёт от начала строки к концу, не по отдельным словам. ","Highlight sweeps across the line, not word by word. "):"";
            hint.Text+=L("Цвет строк меняется во вкладке «Текст».","Set line colors in the Text tab.");};
        explain();
        mode.SelectionChanged+=(sender,args)=>{
            if(mode.SelectedIndex<0)return;
            draft.Look.LyricsStyle=LyricStyles[mode.SelectedIndex];explain();redraw();
        };
    }
    void AttachLyricsOptions(StackPanel box,Placement draft,LyricsEditor edit,Action redraw){
        var panel=new StackPanel();
        var caption=Label(L("Поиск по текущему треку или свой файл: .lrc, .srt, .vtt, .txt.","Find lyrics for the current track or use your own .lrc, .srt, .vtt, or .txt file."),12,StudioMuted);caption.TextWrapping=TextWrapping.Wrap;panel.Children.Add(caption);
        var on=Option(panel,L("Показывать текст трека","Show lyrics"),draft.StudioLyrics);on.Checked+=(s,e)=>{draft.StudioLyrics=true;redraw();};on.Unchecked+=(s,e)=>{draft.StudioLyrics=false;redraw();};
        AddLyricsStyleSettings(panel,draft,redraw);
        var automatic=Option(panel,L("Искать текст автоматически в LRCLIB","Find lyrics automatically in LRCLIB"),draft.StudioAutoLyrics);
        automatic.Checked+=(s,e)=>{draft.StudioAutoLyrics=true;on.IsChecked=true;};
        automatic.Unchecked+=(s,e)=>draft.StudioAutoLyrics=false;
        var state=Label("",12,StudioMuted);state.Name="LyricAutomaticStatus";state.TextWrapping=TextWrapping.Wrap;panel.Children.Add(state);
        Action<string> showState=key=>{var message=AutomaticLyricStatus();if(state.Text!=message)state.Text=message;};
        panel.IsVisibleChanged+=(sender,args)=>{
            if(panel.IsVisible){lyricInspectorStatus=showState;showState(CurrentLyricsTrack());CheckAutoLyrics();}
            else if(lyricInspectorStatus==showState)lyricInspectorStatus=null;
        };
        var privacy=Label(L("Для поиска Slot отправляет в LRCLIB название, исполнителя, альбом и длительность.","Slot sends the title, artist, album and duration to LRCLIB to find lyrics."),11,StudioMuted);
        privacy.TextWrapping=TextWrapping.Wrap;panel.Children.Add(privacy);
        Button activate=null;
        activate=StudioButton(L("Включить автопоиск","Enable auto lookup"),()=>{
            on.IsChecked=automatic.IsChecked=true;
            var saved=p.Layout["music"];saved.StudioLyrics=saved.StudioAutoLyrics=true;
            Save();activate.Visibility=Visibility.Collapsed;showState(CurrentLyricsTrack());CheckAutoLyrics();
        });
        activate.Visibility=ShowIf(!p.Layout["music"].StudioAutoLyrics);panel.Children.Add(activate);
        var note=Label("",12,StudioMuted);note.TextWrapping=TextWrapping.Wrap;panel.Children.Add(note);
        if(String.IsNullOrEmpty(edit.Key))note.Text=L("Сначала запустите трек.","Play a track first.");
        else if(!String.IsNullOrEmpty(edit.Path))note.Text=L("Файл: ","File: ")+Path.GetFileName(edit.Path);
        var import=StudioButton(L("Выбрать файл с текстом…","Choose a lyrics file…"),()=>{
            var d=new OpenFileDialog{Filter=L("Текст песни и субтитры|*.lrc;*.srt;*.vtt;*.txt","Song lyrics and subtitles|*.lrc;*.srt;*.vtt;*.txt")};if(d.ShowDialog(this)!=true)return;
            try{string plain;if(!LocalLyrics(d.FileName,out plain).Any(line=>line.Text.Length>0)&&String.IsNullOrWhiteSpace(plain)){note.Text=L("В файле нет читаемого текста или таймкодов.","No readable lyrics or timestamps in the file.");return;}
                edit.Path=d.FileName;on.IsChecked=true;note.Text=L("Файл: ","File: ")+Path.GetFileName(edit.Path);
            }catch(Exception){note.Text=L("Не удалось прочитать файл.","Could not read the file.");}
        });import.IsEnabled=!String.IsNullOrEmpty(edit.Key);panel.Children.Add(import);
        var remove=StudioButton(L("Отвязать файл","Unlink file"),()=>{edit.Path="";note.Text=L("Файл отвязан. Нажмите «Сохранить».","File unlinked. Click Save.");});remove.IsEnabled=import.IsEnabled;panel.Children.Add(remove);
        Button searchLyrics=null;
        searchLyrics=StudioButton(L("Найти в LRCLIB","Find in LRCLIB"),async ()=>{
            if(findingLyrics)return;if(DateTime.UtcNow<lyricsRateUntil){note.Text=L("Сервис просит подождать. Попробуйте позже.","LRCLIB is limiting requests. Try again later.");return;}
            if(edit.Key!=CurrentLyricsTrack()){note.Text=L("Трек изменился. Откройте настройки снова.","The track changed. Reopen settings.");return;}
            findingLyrics=true;searchLyrics.IsEnabled=false;note.Text=L("Ищу синхронный текст…","Looking for synced lyrics…");
            try{
                var payload=await FindLyrics(lyricTrackTitle,lyricTrackArtist,studioTrackAlbum,LookupDuration(),()=>edit.Key==CurrentLyricsTrack());
                if(edit.Key!=CurrentLyricsTrack()){note.Text=L("Для другого трека откройте настройки заново.","Reopen settings to look up another track.");return;}
                if(!CacheLyrics(edit.Key,payload)){
                    note.Text=DateTime.UtcNow<lyricsRateUntil?L("Сервис просит подождать. Попробуйте позже.","LRCLIB is limiting requests. Try again later."):
                        L("Текст не найден. Можно добавить .lrc вручную.","No lyrics found. You can import a lyrics file.");return;
                }
                on.IsChecked=true;note.Text=L("Текст найден. Нажмите «Сохранить».","Lyrics found. Click Save.");
            }catch(Exception){note.Text=L("Не удалось подключиться к LRCLIB.","Could not connect to LRCLIB.");}
            finally{findingLyrics=false;searchLyrics.IsEnabled=true;}
        });searchLyrics.IsEnabled=import.IsEnabled;panel.Children.Add(searchLyrics);
        box.Children.Add(new Expander{Header=L("Текст песни","Lyrics"),Content=panel,IsExpanded=true,Foreground=StudioMuted,Margin=new Thickness(0,10,0,8)});
    }
}