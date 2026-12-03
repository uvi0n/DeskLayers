using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

public partial class Desk {
    sealed class TimedLine { public double Seconds; public string Text; }
    sealed class LyricsEditor { public string Key,Path,Folder; public bool Karalyr,LiriQo; }
    sealed class LyricsRecord {public string syncedLyrics{get;set;}public string plainLyrics{get;set;}public bool instrumental{get;set;}public string trackName{get;set;}public string artistName{get;set;}public string albumName{get;set;}public double duration{get;set;}public string Source{get;set;}}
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
    ScrollViewer syncedLyricScroll;
    static readonly Regex displayTitleTag=new Regex(@"\s*[\(\[]\s*(?:explicit|цензура|18\+)\s*[\)\]]\s*$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    TimedLine[] trackLyrics=new TimedLine[0];
    string studioTrackAlbum="",lyricsKey=null,loadedOnlineLyricsKey=null,lyricVariantsKey=null;
    LyricsRecord[] lyricVariants=new LyricsRecord[0];
    int displayLyricsIndex=-2;
    bool displayLyricIntro,displayLyricEnd,holdLyricFootprint;
    TextBlock lyricTeaser;
    LyricView studioLyricsPanel;
    Grid lyricViewport;
    DockPanel lyricRegion;
    System.Windows.Controls.Primitives.Thumb lyricSizer,musicHeaderSizer;
    const int LyricMaxLines=8;
    static double LyricSetting(double raw,double fallback,double low,double high){
        return Double.IsNaN(raw)||Double.IsInfinity(raw)?fallback:Bound(raw,low,high);
    }
    const double MaxLyricOffsetMs=10000;
    static double MusicLyricOffset(Placement pos){
        return LyricSetting(pos==null||pos.Look==null?0:pos.Look.LyricOffsetMs,0,-MaxLyricOffsetMs,MaxLyricOffsetMs);
    }
    static double AdjustedLyricSeconds(Placement pos,double seconds){
        // Negative moves a late lyric earlier; positive delays an early lyric. Preserve negative intro time.
        return seconds-MusicLyricOffset(pos)/1000d;
    }
    static int VisibleLyricLines(Placement pos){return (int)LyricSetting(pos.Look==null?2:pos.Look.LyricLines,2,1,LyricMaxLines);}
    static double LyricTextSize(Placement pos){return LyricSetting(pos.Look==null?13:pos.Look.LyricFontSize,13,10,42);}
    static double LyricMotionLength(Placement pos){return LyricSetting(pos.Look==null?225:pos.Look.LyricFadeMs,225,0,800);}
    static double LyricRegionHeight(Placement pos){return LyricSetting(pos.Look==null?0:pos.Look.LyricHeight,0,0,420);}
    static string[] FollowingLyrics(TimedLine[] rows,int index,int visible){
        var result=new List<string>();
        for(int i=index+1;i<rows.Length&&result.Count<visible-1;i++){
            if(!String.IsNullOrWhiteSpace(rows[i].Text))result.Add(rows[i].Text);
        }
        return result.ToArray();
    }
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
        readonly TextBlock current,highlight,departing;
        int transitionEpoch;
        readonly StackPanel upcoming=new StackPanel();
        readonly TextBlock[] following=new TextBlock[LyricMaxLines-1];
        int visibleLines=2;
        double fadeMs=225,preferredSize=13,fitWidth,fitHeight;
        bool fitAll=true;
        string[] wanted=new string[0];
        readonly TextBlock measureLyric=new TextBlock{TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.None,
            LineStackingStrategy=LineStackingStrategy.BlockLineHeight};
        readonly TranslateTransform rise=new TranslateTransform(),departingRise=new TranslateTransform();
        readonly TranslateTransform[] followingRise=new TranslateTransform[LyricMaxLines-1];
        readonly RectangleGeometry clip=new RectangleGeometry(),completedClip=new RectangleGeometry();
        double filled;
        string mode;
        readonly Border dividerLine;
        public void SetDivider(bool visible){
            Margin=new Thickness(0,visible?8:0,0,0);
            if(dividerLine!=null)dividerLine.Visibility=ShowIf(visible);
        }
        public LyricView(bool divider=true){
            Margin=new Thickness(0,8,0,0);ClipToBounds=true;
            if(divider){dividerLine=new Border{Name="MusicLyricsDividerLine",Height=1,Background=ColorBrush("#546879"),Margin=new Thickness(0,0,0,6)};Children.Add(dividerLine);}
            current=Label("",13,Brushes.White);current.FontWeight=FontWeights.SemiBold;current.TextTrimming=TextTrimming.None;
            current.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;
            highlight=new LyricHighlight{FontSize=13,TextTrimming=TextTrimming.None,Margin=current.Margin,FontWeight=FontWeights.SemiBold,
                LineStackingStrategy=LineStackingStrategy.BlockLineHeight,TextWrapping=TextWrapping.Wrap};
            highlight.IsHitTestVisible=false;
            var masks=new GeometryGroup{FillRule=FillRule.Nonzero};masks.Children.Add(clip);masks.Children.Add(completedClip);highlight.Clip=masks;
            row=new Grid{Name="CurrentLyricRow",HorizontalAlignment=HorizontalAlignment.Left};
            // Incoming text and paint share motion, but the outgoing overlay is anchored
            // to the stationary row. Moving the row would also move the retiring text.
            current.RenderTransform=highlight.RenderTransform=rise;
            departing=new LyricHighlight{Name="DepartingLyricLine",TextWrapping=TextWrapping.Wrap,TextTrimming=TextTrimming.None,
                VerticalAlignment=VerticalAlignment.Top,FontWeight=FontWeights.SemiBold,IsHitTestVisible=false,
                LineStackingStrategy=LineStackingStrategy.BlockLineHeight,Visibility=Visibility.Collapsed,Margin=current.Margin};
            // Canvas overlays the retiring line without contributing to the row's measured height.
            departing.RenderTransform=departingRise;
            var outgoingLayer=new Canvas{IsHitTestVisible=false};
            outgoingLayer.Children.Add(departing);
            row.Children.Add(current);row.Children.Add(highlight);row.Children.Add(outgoingLayer);Children.Add(row);
            highlight.SizeChanged+=(s,e)=>UpdateClip();
            upcoming.Name="UpcomingLyricLines";Children.Add(upcoming);
            for(int i=0;i<following.Length;i++){
                var text=Label("",13,StudioMuted);text.FontWeight=current.FontWeight;text.TextWrapping=TextWrapping.Wrap;
                text.TextTrimming=TextTrimming.None;text.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;text.Visibility=Visibility.Collapsed;
                followingRise[i]=new TranslateTransform();text.RenderTransform=followingRise[i];
                following[i]=text;upcoming.Children.Add(text);
            }
        }
        public void SetLook(Placement pos,Brush ink,Brush accent){
            string choice=LyricStyle(pos);
            if(mode!=choice){StopTransition();mode=choice;}
            bool karaoke=mode=="karaoke";
            var active=WidgetBrush(pos,"lyrics",ink);
            var secondary=WidgetBrush(pos,"lyrics-next",accent);
            current.Foreground=karaoke?secondary:active;highlight.Foreground=active;
            visibleLines=VisibleLyricLines(pos);fadeMs=LyricMotionLength(pos);
            preferredSize=LyricTextSize(pos);fitAll=pos.Look==null||pos.Look.LyricKeepAll;
            departing.Foreground=active;
            foreach(var text in following){text.TextTrimming=TextTrimming.None;text.Foreground=secondary;}
            upcoming.Opacity=WidgetColor(pos,"lyrics-next")==null?.72:1;
            current.TextWrapping=TextWrapping.Wrap;
            highlight.Visibility=ShowIf(karaoke);
            if(karaoke)highlight.Text=current.Text;
            ApplyLineFit();
        }
        static double LineDemand(TextBlock probe,TextBlock style,string text,double size,double width){
            if(String.IsNullOrWhiteSpace(text))return 0;
            probe.FontFamily=style.FontFamily;probe.FontStyle=style.FontStyle;probe.FontWeight=style.FontWeight;probe.FontStretch=style.FontStretch;
            probe.Language=style.Language;probe.FlowDirection=style.FlowDirection;
            probe.FontSize=size;probe.LineHeight=size*1.35;probe.Text=text;
            probe.Measure(new Size(Math.Max(1,width-style.Margin.Left-style.Margin.Right),Double.PositiveInfinity));
            return probe.DesiredSize.Height+style.Margin.Top+style.Margin.Bottom;
        }
        int CountFitting(double size,int requested,double height){
            double used=0;
            for(int index=0;index<requested;index++){
                bool main=index==0;var style=main?current:following[index-1];
                var text=main?current.Text:wanted[index-1];
                used+=LineDemand(measureLyric,style,text,size,fitWidth);
                if(used>height)return index;
            }
            return requested;
        }
        public void FitWithin(double width,double height){
            if(width<=0||height<=0)return;
            if(Math.Abs(width-fitWidth)<.2&&Math.Abs(height-fitHeight)<.2)return;
            fitWidth=width;fitHeight=height;ApplyLineFit();
        }
        void ApplyLineFit(){
            int requested=String.IsNullOrWhiteSpace(current.Text)?0:Math.Min(visibleLines,wanted.Length+1);
            double size=preferredSize;
            int count=requested;
            if(fitWidth>0&&fitHeight>0&&requested>0){
                // The ruler and top margin occupy 15 DIPs before the first row.
                double height=Math.Max(0,fitHeight-Margin.Top-(dividerLine!=null&&dividerLine.Visibility==Visibility.Visible?7:0));
                count=CountFitting(size,requested,height);
                if(fitAll&&count<requested){
                    double low=.55,high=size;
                    if(CountFitting(low,requested,height)>=requested){
                        for(int i=0;i<10;i++){
                            double middle=(low+high)*.5;
                            if(CountFitting(middle,requested,height)>=requested)low=middle;else high=middle;
                        }
                        size=low;count=requested;
                    }else{size=low;count=CountFitting(size,requested,height);}
                }
            }
            current.FontSize=highlight.FontSize=departing.FontSize=size;
            current.LineHeight=highlight.LineHeight=departing.LineHeight=size*1.35;
            row.Visibility=ShowIf(count>0);
            for(int i=0;i<following.Length;i++){
                var text=following[i];text.FontSize=size;text.LineHeight=size*1.35;
                bool selected=i<count-1;text.Text=selected?wanted[i]:"";text.Visibility=ShowIf(selected);
            }
        }
        public bool FitTeaser(TextBlock teaser,Placement pos,double width,double height){
            double size=LyricTextSize(pos),budget=Math.Max(0,height-5);
            if(width>0&&height>0&&LineDemand(measureLyric,teaser,teaser.Text,size,width)>budget){
                if(pos.Look!=null&&!pos.Look.LyricKeepAll)return false;
                double low=.55,high=size;
                if(LineDemand(measureLyric,teaser,teaser.Text,low,width)>budget)return false;
                for(int i=0;i<10;i++){
                    double middle=(low+high)*.5;
                    if(LineDemand(measureLyric,teaser,teaser.Text,middle,width)<=budget)low=middle;else high=middle;
                }
                size=low;
            }
            teaser.FontSize=size;teaser.LineHeight=size*1.35;
            return true;
        }
        double LayoutWidth(){
            return fitWidth>0?fitWidth:ActualWidth>0?ActualWidth:Double.PositiveInfinity;
        }
        // Capture baselines once per cue. Upcoming and active lyrics share real font metrics;
        // the next cue starts at its own previous position, even across a wrapped line.
        double[] CueOffsets(double width,bool animated){
            var tops=new List<double>();
            if(row.Visibility!=Visibility.Visible||String.IsNullOrWhiteSpace(current.Text))return tops.ToArray();
            tops.Add(animated?rise.Y:0);
            double y=LineDemand(measureLyric,current,current.Text,current.FontSize,width);
            for(int i=0;i<following.Length&&following[i].Visibility==Visibility.Visible;i++){
                var text=following[i];
                tops.Add(y+(animated?followingRise[i].Y:0));
                y+=LineDemand(measureLyric,text,text.Text,text.FontSize,width);
            }
            return tops.ToArray();
        }
        public void SetLines(string first,string[] next,bool motion,bool sequential=false,double untilNextMs=Double.PositiveInfinity){
            string oldText=current.Text;
            double width=LayoutWidth(),oldSize=current.FontSize;
            bool advance=motion&&mode!="classic"&&sequential&&fadeMs>0&&!String.IsNullOrWhiteSpace(oldText)&&
                following.Length>0&&following[0].Visibility==Visibility.Visible&&following[0].Text==first;
            var oldTops=advance?CueOffsets(width,true):null;
            StopTransition();
            current.Text=first;highlight.Text=mode=="karaoke"?first:"";
            wanted=next;ApplyLineFit();
            if(mode=="classic"||!motion||row.Visibility!=Visibility.Visible||String.IsNullOrWhiteSpace(first))return;
            if(oldTops!=null&&oldTops.Length>1)AnimateAdvance(oldText,oldSize,width,oldTops,untilNextMs);
            else AnimateFade();
        }
        public void AnimateFade(){
            if(fadeMs<=0||mode=="classic")return;
            var time=TimeSpan.FromMilliseconds(fadeMs);
            row.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.25,1,time){FillBehavior=FillBehavior.Stop});
            rise.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(3,0,time){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
        static DoubleAnimation CueMotion(double from,double to,TimeSpan time){
            return new DoubleAnimation(from,to,time){
                EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.HoldEnd};
        }
        static void BeginCueMotion(TranslateTransform offset,double from,double to,TimeSpan time){
            // Establish the exact first frame even before the dispatcher clocks begin.
            offset.Y=from;
            offset.BeginAnimation(TranslateTransform.YProperty,CueMotion(from,to,time));
        }
        static void ResetCueMotion(TranslateTransform offset){
            offset.BeginAnimation(TranslateTransform.YProperty,null);offset.Y=0;
        }
        void AnimateAdvance(string oldText,double oldSize,double width,double[] oldTops,double untilNextMs){
            double milliseconds=Math.Min(fadeMs,untilNextMs*.8);
            if(milliseconds<=0)return;
            int request=transitionEpoch;
            var time=TimeSpan.FromMilliseconds(milliseconds);
            var newTops=CueOffsets(width,false);
            var outgoingWidth=width-departing.Margin.Left-departing.Margin.Right;
            departing.Width=Double.IsInfinity(outgoingWidth)?Double.NaN:Math.Max(1,outgoingWidth);
            departing.Text=oldText;departing.FontSize=oldSize;departing.LineHeight=oldSize*1.35;
            departing.Visibility=Visibility.Visible;
            double travel=Math.Max(1,oldTops[1]-oldTops[0]);
            BeginCueMotion(departingRise,oldTops[0],oldTops[0]-travel,time);
            BeginCueMotion(rise,oldTops[1],0,time);
            double lastOffset=oldTops[1];
            for(int i=1;i<newTops.Length;i++){
                double from=i+1<oldTops.Length?oldTops[i+1]-newTops[i]:Math.Max(lastOffset,Math.Min(12,current.LineHeight*.65));
                lastOffset=from;
                BeginCueMotion(followingRise[i-1],from,0,time);
                if(i+1>=oldTops.Length)following[i-1].BeginAnimation(UIElement.OpacityProperty,
                    new DoubleAnimation(0,1,time){FillBehavior=FillBehavior.Stop});
            }
            var fade=new DoubleAnimation(1,0,time){FillBehavior=FillBehavior.HoldEnd};
            fade.Completed+=(sender,args)=>{if(request==transitionEpoch)StopTransition();};
            departing.BeginAnimation(UIElement.OpacityProperty,fade);
        }
        void StopTransition(){
            transitionEpoch++;
            row.BeginAnimation(UIElement.OpacityProperty,null);
            ResetCueMotion(rise);ResetCueMotion(departingRise);
            for(int i=0;i<following.Length;i++){
                ResetCueMotion(followingRise[i]);
                following[i].BeginAnimation(UIElement.OpacityProperty,null);
            }
            departing.BeginAnimation(UIElement.OpacityProperty,null);departing.Visibility=Visibility.Collapsed;
        }
        public void SetProgress(double fraction){if(mode!="karaoke")return;filled=fraction;UpdateClip();}
        void UpdateClip(){
            double width=highlight.ActualWidth,height=highlight.ActualHeight,line=Math.Max(1,highlight.LineHeight);
            double lines=Math.Max(1,Math.Round(height/line));
            double progress=Bound(filled,0,1)*lines;
            double complete=Math.Min(height,Math.Floor(progress)*line);
            completedClip.Rect=new Rect(0,0,width,complete);
            clip.Rect=new Rect(0,complete,width*(progress-Math.Floor(progress)),Math.Max(0,Math.Min(line,height-complete)));
        }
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
    Action<string> lyricInspectorStatus;Placement lyricInspectorPlacement;
    string lyricLookupKey,lyricLookupState;
    void SetLyricStatus(string key,string state){
        lyricLookupKey=key;lyricLookupState=state;
        if(lyricInspectorStatus!=null)lyricInspectorStatus(key);
    }
    static bool ShouldLookupLyrics(Placement pos,bool inspector,bool focused){
        return pos.StudioLyrics&&pos.StudioAutoLyrics&&(inspector||(pos.Visible&&!focused));
    }
    bool findingLyrics, studioTrackHasMetadata;
    CancellationTokenSource pendingAutoLyrics;
    string pendingAutoLyricsKey;
    static TimedLine[] ReadTimedLyrics(string source){
        if(String.IsNullOrWhiteSpace(source)||source.Length>131072)return new TimedLine[0];
        var output=new List<TimedLine>();double adjustment=0;
        var tag=lrcOffset.Match(source);int off;
        if(tag.Success&&Int32.TryParse(tag.Groups[1].Value,out off))adjustment=Bound(off,-30000,30000)/1000;
        foreach(var line in source.Replace("\r\n","\n").Replace('\r','\n').Split('\n')){
            var marks=lrcTime.Matches(line);if(marks.Count==0)continue;
            var last=marks[marks.Count-1];string text=wordTime.Replace(line.Substring(last.Index+last.Length),"").Trim();
            if(text.Length>2048)text=text.Substring(0,2048);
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
            if(words.Length>2048)words=words.Substring(0,2048);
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
        lyricRegion=new DockPanel{Name="SongLyricsRegion",Visibility=Visibility.Collapsed};
        lyricViewport=new Grid{Name="SongLyricsViewport",ClipToBounds=true};
        studioLyricsPanel=new LyricView(false){Visibility=Visibility.Collapsed};
        syncedLyricScroll=new ScrollViewer{Name="SyncedLyricsScroll",Content=studioLyricsPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled,
            HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Visibility=Visibility.Collapsed};
        lyricViewport.Children.Add(syncedLyricScroll);
        plainLyricText=Label("",13,Brushes.White);plainLyricText.TextWrapping=TextWrapping.Wrap;plainLyricText.TextTrimming=TextTrimming.None;
        plainLyricPane=new ScrollViewer{Content=plainLyricText,Margin=new Thickness(0,7,0,0),VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Visibility=Visibility.Collapsed};
        lyricViewport.Children.Add(plainLyricPane);
        lyricTeaser=Label("",13,Brushes.White);lyricTeaser.Name="PendingLyricLine";lyricTeaser.Opacity=.5;
        lyricTeaser.VerticalAlignment=VerticalAlignment.Bottom;lyricTeaser.Margin=new Thickness(0,0,0,4);
        lyricTeaser.TextWrapping=TextWrapping.Wrap;lyricTeaser.TextTrimming=TextTrimming.None;lyricTeaser.LineStackingStrategy=LineStackingStrategy.BlockLineHeight;lyricTeaser.Visibility=Visibility.Collapsed;
        lyricViewport.Children.Add(lyricTeaser);
        lyricViewport.SizeChanged+=(sender,args)=>{
            studioLyricsPanel.FitWithin(args.NewSize.Width,args.NewSize.Height);
            if(lyricTeaser.Visibility!=Visibility.Collapsed){
                var pos=p.Layout["music"];lyricTeaser.Visibility=studioLyricsPanel.FitTeaser(lyricTeaser,pos,args.NewSize.Width,args.NewSize.Height)?Visibility.Visible:Visibility.Hidden;
            }
        };
        lyricSizer=new System.Windows.Controls.Primitives.Thumb{Name="SongLyricsResizeGrip",Width=42,Height=11,HorizontalAlignment=HorizontalAlignment.Center,
            Cursor=System.Windows.Input.Cursors.SizeNS,ToolTip=L("Потяни, чтобы изменить высоту только текста песни","Drag to resize only the lyrics")};
        lyricSizer.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Thumb'><Grid Background='Transparent'><Border Name='grip' Width='26' Height='3' CornerRadius='2' Background='#8CA7B7' Opacity='.45' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='grip' Property='Opacity' Value='.9'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        System.Windows.Automation.AutomationProperties.SetName(lyricSizer,L("Изменить высоту текста песни","Resize lyrics block"));
        double dragHeight=0,previousHeight=0,dragTotal=0;
        lyricSizer.DragStarted+=(sender,args)=>{
            var pos=p.Layout["music"];previousHeight=LyricRegionHeight(pos);
            dragHeight=Math.Max(36,lyricViewport.ActualHeight);dragTotal=0;
        };
        lyricSizer.DragDelta+=(sender,args)=>{
            var pos=p.Layout["music"];if(pos.Locked)return;
            dragTotal+=args.VerticalChange;
            pos.Look.LyricHeight=Math.Round(Bound(dragHeight+dragTotal,36,420));
            ApplyLyricArea(pos);
        };
        lyricSizer.DragCompleted+=(sender,args)=>{
            var pos=p.Layout["music"];if(args.Canceled){pos.Look.LyricHeight=previousHeight;ApplyLyricArea(pos);}
            else if(LyricRegionHeight(pos)!=previousHeight)Save();
        };
        musicHeaderSizer=BuildMusicHeaderSizer();
        parent.Children.Add(musicHeaderSizer);
        DockPanel.SetDock(lyricSizer,Dock.Bottom);lyricRegion.Children.Add(lyricSizer);lyricRegion.Children.Add(lyricViewport);parent.Children.Add(lyricRegion);
        lyricsPoll.Tick+=(sender,args)=>CheckAutoLyrics();
    }
    System.Windows.Controls.Primitives.Thumb BuildMusicHeaderSizer(){
        var grip=new System.Windows.Controls.Primitives.Thumb{Name="MusicControlGapGrip",Height=12,Visibility=Visibility.Collapsed,
            Cursor=System.Windows.Input.Cursors.SizeNS,ToolTip=L("Потяни вверх, чтобы приблизить кнопки к шкале, или вниз, чтобы отодвинуть","Drag up to move buttons closer to progress, or down to add space")};
        grip.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Thumb'><Grid Background='Transparent'><Border Height='1' Background='#546879' VerticalAlignment='Center' IsHitTestVisible='False'/><Border Name='handle' Width='32' Height='3' CornerRadius='2' Background='#9CB7C7' Opacity='.6' HorizontalAlignment='Center' VerticalAlignment='Center' IsHitTestVisible='False'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='handle' Property='Opacity' Value='1'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='handle' Property='Visibility' Value='Collapsed'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        System.Windows.Automation.AutomationProperties.SetName(grip,L("Изменить зазор между кнопками и шкалой","Adjust the gap between buttons and progress"));
        double previous=6,initial=6,startY=0,pixelsPerUnit=1,syntheticDelta=0;bool active=false,screenDrag=false;
        grip.DragStarted+=(sender,args)=>{
            var pos=p.Layout["music"];active=ShowMusicLyricsDivider(pos)&&!pos.Locked&&HasMusicControlGap(pos);if(!active)return;
            previous=pos.Look.MusicControlGap;initial=MusicControlGap(pos);syntheticDelta=0;
            screenDrag=grip.IsDragging&&PresentationSource.FromVisual(liveMusicBody)!=null;
            if(screenDrag){
                startY=liveMusicBody.PointToScreen(System.Windows.Input.Mouse.GetPosition(liveMusicBody)).Y;
                pixelsPerUnit=Math.Max(.1,(liveMusicBody.PointToScreen(new Point(0,100)).Y-liveMusicBody.PointToScreen(new Point()).Y)/100);
            }
        };
        grip.DragDelta+=(sender,args)=>{
            var pos=p.Layout["music"];if(!active||pos.Locked||!HasMusicControlGap(pos))return;
            syntheticDelta+=args.VerticalChange;
            double offset=screenDrag?liveMusicBody.PointToScreen(System.Windows.Input.Mouse.GetPosition(liveMusicBody)).Y-startY:syntheticDelta;
            pos.Look.MusicControlGap=Math.Round(Bound(initial+offset/(screenDrag?pixelsPerUnit:1),0,MaxMusicControlGap));
            ApplyMusicControlGap(pos);
        };
        grip.DragCompleted+=(sender,args)=>{
            if(!active)return;active=false;
            var pos=p.Layout["music"];
            if(args.Canceled){pos.Look.MusicControlGap=previous;ApplyMusicControlGap(pos);}
            else if(pos.Look.MusicControlGap!=previous)Save();
        };
        return grip;
    }
    static bool ShowMusicLyricsDivider(Placement pos){return WidgetPart(pos,"lyrics-divider");}
    void RefreshMusicResizeGrips(Placement pos){
        if(musicHeaderSizer!=null){
            bool divider=ShowMusicLyricsDivider(pos);
            bool adjust=divider&&!pos.Locked&&HasMusicControlGap(pos);
            musicHeaderSizer.IsEnabled=adjust;
            musicHeaderSizer.Visibility=!divider?Visibility.Collapsed:adjust?Visibility.Visible:lyricRegion.Visibility;
            studioLyricsPanel.SetDivider(divider);
            plainLyricPane.Margin=new Thickness(0,divider?7:0,0,0);
        }
        if(lyricSizer!=null)lyricSizer.Visibility=ShowIf(!pos.Locked);
    }
    void ApplyLyricArea(Placement pos){
        if(lyricViewport==null)return;
        double size=LyricTextSize(pos),height=LyricRegionHeight(pos);
        lyricViewport.Height=height>0?Math.Max(36,height):Math.Max(33,(size*1.35+4)*VisibleLyricLines(pos)+16);
        plainLyricPane.MaxHeight=syncedLyricScroll.MaxHeight=Double.PositiveInfinity;
        plainLyricText.FontSize=lyricTeaser.FontSize=size;
        lyricTeaser.Foreground=WidgetBrush(pos,"lyrics-next",ThemeWidgetAccent(pos));
        RefreshMusicResizeGrips(pos);ApplyMusicControlGap(pos);
        studioLyricsPanel.FitWithin(lyricViewport.ActualWidth,lyricViewport.Height);
    }
    void UpdateLyricRegion(){
        if(lyricRegion!=null){
            syncedLyricScroll.Visibility=studioLyricsPanel.Visibility;
            bool showing=studioLyricsPanel.Visibility==Visibility.Visible||plainLyricPane.Visibility==Visibility.Visible||lyricTeaser.Visibility==Visibility.Visible;
            if(showing)holdLyricFootprint=true;
            lyricRegion.Visibility=showing?Visibility.Visible:holdLyricFootprint?Visibility.Hidden:Visibility.Collapsed;
            RefreshMusicResizeGrips(p.Layout["music"]);
        }
    }
    FrameworkElement LyricPreview(Placement draft,Brush ink,Brush accent,bool fitPreview=false){
        var view=new LyricView{ClipToBounds=true};
        view.SetDivider(ShowMusicLyricsDivider(draft));view.SetLook(draft,ink,accent);
        var sample=new[]{L("Следующая строка текста","Here comes the next lyric line"),L("Мелодия ведёт дальше","The melody keeps moving"),
            L("Строки сменяются в такт","The lines follow the music"),L("Всё звучит своим чередом","Everything falls into place"),
            L("И ещё одна строчка","And one more line"),L("Перед новым куплетом","Before the next verse"),L("Последняя строка примера","The final preview line")};
        view.SetLines(L("Эта строка звучит сейчас","This is the line playing now"),sample,false);
        double height=LyricRegionHeight(draft);
        if(fitPreview){
            double viewport=height>0?Math.Max(36,height):Math.Max(33,(LyricTextSize(draft)*1.35+4)*VisibleLyricLines(draft)+16);
            view.Height=viewport;view.FitWithin(255,viewport);
            view.SizeChanged+=(sender,args)=>view.FitWithin(args.NewSize.Width,viewport);
        }else if(height>0)view.Height=Math.Max(36,height);
        if(LyricStyle(draft)!="classic"&&p.StudioMotion&&SystemParameters.ClientAreaAnimation){
            RoutedEventHandler animate=null;
            animate=(sender,args)=>{view.Loaded-=animate;view.AnimateFade();};
            view.Loaded+=animate;
        }
        view.SetProgress(.58);
        return view;
    }
    void InvalidateLyrics(){lyricsKey=loadedOnlineLyricsKey=null;displayLyricsIndex=-2;}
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
    static int VisibleLyricIndex(TimedLine[] rows,double seconds,out bool intro){
        int first=Array.FindIndex(rows,line=>!String.IsNullOrWhiteSpace(line.Text));
        for(int i=TimedIndex(rows,seconds);i>=first&&i>=0;i--){
            if(String.IsNullOrWhiteSpace(rows[i].Text))continue;
            intro=i==first;return i;
        }
        intro=first>=0;return first;
    }
    static int NextLyricIndex(TimedLine[] rows,int index){
        for(int i=Math.Max(0,index+1);i<rows.Length;i++)if(!String.IsNullOrWhiteSpace(rows[i].Text))return i;
        return -1;
    }
    static double LastLyricStop(TimedLine[] rows,int last,double totalSeconds){
        double start=rows[last].Seconds;
        for(int i=last+1;i<rows.Length;i++){
            // Caption files and some LRC tracks give an explicit empty end cue.
            if(rows[i].Seconds>start&&String.IsNullOrWhiteSpace(rows[i].Text))
                return totalSeconds>start?Math.Min(totalSeconds,rows[i].Seconds):rows[i].Seconds;
        }
        double hold=Bound(2.1+rows[last].Text.Length*.09,3,9);
        return totalSeconds>start?Math.Min(totalSeconds,start+hold):start+hold;
    }
    void HideLyricBodies(){
        studioLyricsPanel.Visibility=plainLyricPane.Visibility=lyricTeaser.Visibility=Visibility.Collapsed;
        UpdateLyricRegion();
    }
    void PaintLoadedLyrics(bool clockAvailable,double mediaSeconds){
        var placement=p.Layout["music"];
        double seconds=AdjustedLyricSeconds(placement,mediaSeconds);
        double total=duration.TotalSeconds>0?AdjustedLyricSeconds(placement,duration.TotalSeconds):0;
        bool intro=false;
        int index=clockAvailable?VisibleLyricIndex(trackLyrics,seconds,out intro):-1;
        if(!clockAvailable&&displayLyricEnd){HideLyricBodies();return;}
        if(index<0){
            studioLyricsPanel.Visibility=lyricTeaser.Visibility=Visibility.Collapsed;displayLyricsIndex=-2;displayLyricIntro=false;
            var readable=currentReadableLyrics??"";
            if(plainLyricText.Text!=readable){plainLyricText.Text=readable;plainLyricPane.ScrollToTop();}
            plainLyricPane.Visibility=ShowIf(readable.Length>0);UpdateLyricRegion();return;
        }
        int nextIndex=NextLyricIndex(trackLyrics,index);
        if(nextIndex<0&&seconds>=LastLyricStop(trackLyrics,index,total)){
            displayLyricEnd=true;displayLyricsIndex=-2;displayLyricIntro=false;HideLyricBodies();return;
        }
        displayLyricEnd=false;
        if(seconds<trackLyrics[index].Seconds){
            if(lyricTeaser.Text!=trackLyrics[index].Text||lyricTeaser.Visibility==Visibility.Collapsed){
                lyricTeaser.Text=trackLyrics[index].Text;holdLyricFootprint=true;
                var pos=p.Layout["music"];
                lyricTeaser.Visibility=studioLyricsPanel.FitTeaser(lyricTeaser,pos,lyricViewport.ActualWidth,lyricViewport.Height)?Visibility.Visible:Visibility.Hidden;
            }
            studioLyricsPanel.Visibility=plainLyricPane.Visibility=Visibility.Collapsed;
            displayLyricsIndex=-2;displayLyricIntro=false;UpdateLyricRegion();return;
        }
        lyricTeaser.Visibility=plainLyricPane.Visibility=Visibility.Collapsed;
        if(index!=displayLyricsIndex||intro!=displayLyricIntro){
            bool sequential=displayLyricsIndex>=0&&NextLyricIndex(trackLyrics,displayLyricsIndex)==index&&!intro;
            displayLyricsIndex=index;displayLyricIntro=intro;syncedLyricScroll.ScrollToTop();
            string lyric=trackLyrics[index].Text;
            studioLyricsPanel.Visibility=Visibility.Visible;
            var next=intro?new string[0]:FollowingLyrics(trackLyrics,index,VisibleLyricLines(p.Layout["music"]));
            double intervalMs=nextIndex<0?Double.PositiveInfinity:Math.Max(0,trackLyrics[nextIndex].Seconds-seconds)*1000;
            studioLyricsPanel.SetLines(lyric,next,playing&&p.StudioMotion&&SystemParameters.ClientAreaAnimation,sequential,intervalMs);
        }
        studioLyricsPanel.SetProgress(LyricProgress(trackLyrics,index,seconds,total));
        UpdateLyricRegion();
    }
    void RenderStudioLyrics(double seconds){
        if(studioLyricsPanel==null)return;
        var placement=p.Layout["music"];string key=CurrentLyricsTrack();
        if((!placement.StudioLyrics&&!AnyReplicaLyrics(false)&&!Slot12KaraokeDemand(false))||WidgetsSuppressed||String.IsNullOrEmpty(key)){
            if(!placement.StudioLyrics||session==null||WidgetsSuppressed)holdLyricFootprint=false;
            HideLyricBodies();displayLyricsIndex=-2;displayLyricIntro=displayLyricEnd=false;return;
        }
        string onlineKey=CurrentOnlineLyricsKey();
        if(lyricsKey!=key||loadedOnlineLyricsKey!=onlineKey){
            lyricsKey=key;loadedOnlineLyricsKey=onlineKey;displayLyricsIndex=-2;displayLyricIntro=displayLyricEnd=false;
            trackLyrics=new TimedLine[0];currentPlainLyrics=null;string path;
            if(p.StudioLyricsFiles.TryGetValue(key,out path))try{trackLyrics=LocalLyrics(path,out currentPlainLyrics);}catch(Exception){}
            if(!trackLyrics.Any(line=>!String.IsNullOrEmpty(line.Text))&&String.IsNullOrWhiteSpace(currentPlainLyrics)&&!String.IsNullOrEmpty(p.StudioLyricsFolder))
                trackLyrics=FindLyricsInFolder(p.StudioLyricsFolder,lyricTrackTitle,lyricTrackArtist,out currentPlainLyrics);
            TimedLine[] online;
            if(trackLyrics.Length==0&&String.IsNullOrEmpty(currentPlainLyrics)&&lyricsOnlineCache.TryGetValue(onlineKey,out online))trackLyrics=online;
            if(trackLyrics.Length==0&&String.IsNullOrEmpty(currentPlainLyrics))plainLyricsCache.TryGetValue(onlineKey,out currentPlainLyrics);
            currentReadableLyrics=ReadableLyrics(trackLyrics,currentPlainLyrics);plainLyricPane.ScrollToTop();
        }
        if(placement.StudioLyrics)PaintLoadedLyrics(HasLyricClock(),seconds);
        else{holdLyricFootprint=false;HideLyricBodies();displayLyricsIndex=-2;displayLyricIntro=displayLyricEnd=false;}
    }
    void CheckLyricPresentation(){
        CheckAlternateLyricsSources();
        var draft=p.Layout["music"].Draft();draft.StudioLyrics=true;draft.Look.LyricsStyle="karaoke";
        draft.Look.Colors["lyrics"]="#E89040";draft.Look.Colors["lyrics-next"]="#80CAD2";
        var parsed=json.Deserialize<Placement>(json.Serialize(draft));
        CheckStudio(LyricStyle(parsed)=="karaoke"&&WidgetColor(parsed,"lyrics")=="#E89040"&&WidgetColor(parsed,"lyrics-next")=="#80CAD2","Lyric style and both colors persist");
        var timingPanel=new StackPanel();int timingEdits=0;
        var timing=AddLyricsTimingSettings(timingPanel,parsed,()=>timingEdits++);
        timing.Value=-600;
        var timingCopy=json.Deserialize<Placement>(json.Serialize(parsed.Draft()));
        bool introHint;
        var timingLines=ReadTimedLyrics("[00:02]First\n[00:04]Second");
        CheckStudio(timingCopy.Look.LyricOffsetMs==-600&&
            VisibleLyricIndex(timingLines,AdjustedLyricSeconds(timingCopy,3.5),out introHint)==1,
            "Negative manual timing advances the lyric and survives copy and serialization");
        timing.Value=700;
        CheckStudio(Math.Abs(AdjustedLyricSeconds(parsed,2)-1.3)<.001&&timingEdits==2,"Positive manual timing delays the lyric");
        timingPanel.Children.OfType<Button>().Single(b=>b.Name=="ResetLyricTimingOffset").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(parsed.Look.LyricOffsetMs==0&&timingEdits==3,"Reset clears only the manual lyric offset");
        timingCopy.Look.LyricOffsetMs=Double.NaN;
        CheckStudio(MusicLyricOffset(timingCopy)==0&&MusicLyricOffset(new Placement())==0,"Invalid and legacy lyric offsets stay at zero");
        var preview=(LyricView)LyricPreview(parsed,Brushes.White,Brushes.Gray);
        preview.Measure(new Size(230,110));preview.Arrange(new Rect(0,0,230,110));preview.UpdateLayout();
        var lyricGrid=preview.Children.OfType<Grid>().Single();
        var words=lyricGrid.Children.OfType<TextBlock>().ToArray();
        var geometry=(GeometryGroup)words[1].Clip;
        double covered=geometry.Children.OfType<RectangleGeometry>().Sum(part=>part.Rect.Width*part.Rect.Height);
        CheckStudio(words[0].Text==words[1].Text&&covered>0&&covered<words[1].ActualWidth*words[1].ActualHeight,"Karaoke preview clips the active text");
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
        var longLine=String.Join(" ",Enumerable.Repeat("Long complete lyric line",12));
        var wrapped=new LyricView();wrapped.SetLook(draft,Brushes.White,Brushes.Gray);
        wrapped.SetLines(longLine,new[]{"Next"},false);
        wrapped.Measure(new Size(135,500));wrapped.Arrange(new Rect(0,0,135,500));wrapped.UpdateLayout();wrapped.SetProgress(.75);
        var wrappedText=wrapped.Children.OfType<Grid>().Single().Children.OfType<TextBlock>().First(t=>t.Clip is GeometryGroup);
        var wrappedMask=(GeometryGroup)wrappedText.Clip;
        CheckStudio(wrappedText.Text==longLine&&wrappedText.TextWrapping==TextWrapping.Wrap&&wrappedText.ActualHeight>wrappedText.LineHeight*2&&
            ((RectangleGeometry)wrappedMask.Children[1]).Rect.Height>0,"Long karaoke lines wrap and keep the full text");
        CheckStudio(ReadTimedLyrics("[00:02]"+longLine).Single().Text==longLine,"Parser does not trim long lyric lines at 220 characters");
        var fitDraft=draft.Draft();fitDraft.Look.LyricLines=4;fitDraft.Look.LyricFontSize=30;fitDraft.Look.LyricKeepAll=true;
        var fitted=new LyricView();fitted.SetLook(fitDraft,Brushes.White,Brushes.Gray);
        fitted.SetLines("A whole lyric",new[]{"Second", "Third", "Fourth"},false);fitted.FitWithin(142,78);
        var fitActive=fitted.Children.OfType<Grid>().Single();
        var fitRows=fitted.Children.OfType<StackPanel>().Single();
        var fitFirst=fitActive.Children.OfType<TextBlock>().First();
        CheckStudio(fitFirst.FontSize<30&&fitActive.Visibility==Visibility.Visible&&fitRows.Children.OfType<TextBlock>().Count(row=>row.Visibility==Visibility.Visible)==3,
            "Fit mode keeps all four complete rows with smaller type");
        fitDraft.Look.LyricKeepAll=false;fitted.SetLook(fitDraft,Brushes.White,Brushes.Gray);
        CheckStudio(fitFirst.FontSize==30&&fitRows.Children.OfType<TextBlock>().Count(row=>row.Visibility==Visibility.Visible)<3,
            "Fixed-size mode omits whole rows that do not fit and keeps requested type size");
        fitted.FitWithin(90,36);CheckStudio(fitActive.Visibility==Visibility.Collapsed,"A first row that cannot fit is hidden whole");
        CheckStudio(syncedLyricScroll.VerticalScrollBarVisibility==ScrollBarVisibility.Disabled&&plainLyricPane.VerticalScrollBarVisibility==ScrollBarVisibility.Hidden,
            "Neither lyrics mode shows a scrollbar");
        var priorLines=trackLyrics;var priorReadable=currentReadableLyrics;
        trackLyrics=ReadTimedLyrics("[00:03]Fixture line\n[00:04]Next test");currentReadableLyrics=ReadableLyrics(trackLyrics,null);
        PaintLoadedLyrics(false,0);
        CheckStudio(plainLyricPane.Visibility==Visibility.Visible&&plainLyricText.Text.Contains("Fixture line")&&studioLyricsPanel.Visibility==Visibility.Collapsed,"Known song still displays while Windows position is unavailable");
        PaintLoadedLyrics(true,3.2);
        CheckStudio(plainLyricPane.Visibility==Visibility.Collapsed&&studioLyricsPanel.Visibility==Visibility.Visible,"Karaoke resumes after timeline recovers");
        trackLyrics=ReadTimedLyrics("[00:02]First fixture\n[00:04]Second fixture\n[00:06]Last fixture\n[00:08]");
        currentReadableLyrics=ReadableLyrics(trackLyrics,null);displayLyricsIndex=-2;
        var activeRow=studioLyricsPanel.Children.OfType<Grid>().Single().Children.OfType<TextBlock>().First();
        var nextLines=studioLyricsPanel.Children.OfType<StackPanel>().Single();
        PaintLoadedLyrics(true,0);
        var steadyHeight=lyricViewport.Height;
        lyricRegion.Measure(new Size(235,300));double steadyMeasuredHeight=lyricRegion.DesiredSize.Height;
        CheckStudio(lyricTeaser.Text=="First fixture"&&lyricTeaser.Visibility==Visibility.Visible&&lyricTeaser.Opacity==.5&&
            lyricTeaser.VerticalAlignment==VerticalAlignment.Bottom&&studioLyricsPanel.Visibility==Visibility.Collapsed&&
            plainLyricPane.Visibility==Visibility.Collapsed,"First lyric is a dim hint at the bottom before its timestamp");
        PaintLoadedLyrics(true,2.1);
        CheckStudio(activeRow.Text=="First fixture"&&nextLines.Children.OfType<TextBlock>().All(line=>line.Visibility==Visibility.Collapsed),"The opening cue remains alone even after its timestamp");
        PaintLoadedLyrics(true,4.1);CheckStudio(activeRow.Text=="Second fixture"&&nextLines.Children.OfType<TextBlock>().Any(line=>line.Visibility==Visibility.Visible),"On advance the next sung line takes the first position and later cues appear");
        PaintLoadedLyrics(true,6.1);
        CheckStudio(activeRow.Text=="Last fixture"&&studioLyricsPanel.Visibility==Visibility.Visible,"Last sung line is displayed");
        PaintLoadedLyrics(true,8.5);PaintLoadedLyrics(false,0);
        lyricRegion.Measure(new Size(235,300));
        CheckStudio(studioLyricsPanel.Visibility==Visibility.Collapsed&&plainLyricPane.Visibility==Visibility.Collapsed&&
            lyricTeaser.Visibility==Visibility.Collapsed&&lyricRegion.Visibility==Visibility.Hidden&&lyricViewport.Height==steadyHeight&&Math.Abs(lyricRegion.DesiredSize.Height-steadyMeasuredHeight)<.1,
            "Lyrics disappear at the end without opening the whole text or moving the player");
        PaintLoadedLyrics(true,0);
        CheckStudio(lyricTeaser.Visibility==Visibility.Visible,"Seeking to the beginning restores the cue preview");
        var untimedEnd=ReadTimedLyrics("[00:02]Ending fixture");
        CheckStudio(LastLyricStop(untimedEnd,0,4)==4&&LastLyricStop(untimedEnd,0,90)<12,"Last line without explicit end does not stay through the whole instrumental outro");
        var motionDraft=draft.Draft();motionDraft.Look.LyricFadeMs=800;var motion=new LyricView();
        motion.SetDivider(false);motion.SetLook(motionDraft,Brushes.White,Brushes.Gray);motion.SetLines(longLine,new[]{"New line"},false);
        motion.Measure(new Size(135,500));motion.Arrange(new Rect(0,0,135,500));motion.UpdateLayout();
        var animatedRow=motion.Children.OfType<Grid>().Single();
        var previousSecond=motion.Children.OfType<StackPanel>().Single().Children.OfType<TextBlock>().First();
        var activePaint=animatedRow.Children.OfType<TextBlock>().ToArray();
        var lastPosition=activePaint[0].TransformToAncestor(motion).Transform(new Point(0,0));
        var upcomingPosition=previousSecond.TransformToAncestor(motion).Transform(new Point(0,0));
        var firstHeight=animatedRow.DesiredSize.Height;
        CheckStudio(previousSecond.FontSize==animatedRow.Children.OfType<TextBlock>().First().FontSize&&firstHeight>previousSecond.DesiredSize.Height*2,
            "Upcoming and sung text use the same baseline metrics, including after a wrapped line");
        motion.SetLines("New line",new[]{"Further line"},true,true,900);
        var outgoing=animatedRow.Children.OfType<Canvas>().Single().Children.OfType<TextBlock>().Single();
        var incomingMotion=(TranslateTransform)activePaint[0].RenderTransform;
        var outgoingMotion=(TranslateTransform)outgoing.RenderTransform;
        CheckStudio(outgoing.Visibility==Visibility.Visible&&outgoing.Text==longLine&&incomingMotion.HasAnimatedProperties&&
            outgoingMotion.HasAnimatedProperties&&ReferenceEquals(incomingMotion,activePaint[1].RenderTransform)&&
            animatedRow.RenderTransform.Value.IsIdentity&&outgoing.HasAnimatedProperties,
            "Wrapped outgoing lyrics fade and rise without inheriting incoming motion");
        // Compare first-frame offsets as primed on the transforms, independent of WPF clock scheduling.
        CheckStudio(Math.Abs((double)outgoingMotion.GetAnimationBaseValue(TranslateTransform.YProperty))<.1&&
            Math.Abs((double)incomingMotion.GetAnimationBaseValue(TranslateTransform.YProperty)-(upcomingPosition.Y-lastPosition.Y))<.1,
            "With the divider hidden, the first frame keeps the old first and second lines on their previous baselines");
        // Force a new measure in this detached visual; no dispatcher layout tick is running.
        animatedRow.InvalidateMeasure();motion.InvalidateMeasure();motion.Measure(new Size(135,500));
        CheckStudio(animatedRow.DesiredSize.Height<firstHeight/2,
            "Wrapped outgoing layer cannot participate in the new row size: "+firstHeight+" -> "+animatedRow.DesiredSize.Height);
        motion.SetLines("Jumped on seek",new string[0],false);
        CheckStudio(outgoing.Visibility==Visibility.Collapsed&&incomingMotion.Y==0&&outgoingMotion.Y==0,
            "Seeking clears the previous slide, fade and primed offsets");
        trackLyrics=priorLines;currentReadableLyrics=priorReadable;InvalidateLyrics();RenderStudioLyrics(0);
        var alternate=new LyricsRecord{trackName="ДИНАСТИЯ",artistName="VILLIAN,madk1d",albumName="Красивое Зло",duration=164,syncedLyrics="[00:02]Other synthetic version"};
        var variants=RecordingChoices(new[]{duet,alternate},"Династия","VILLIAN & madk1d","Красивое Зло");
        CheckStudio(BestLyricsHit(new[]{duet,alternate},"Династия","VILLIAN & madk1d","Красивое Зло",0)==null&&
            variants.Length==2&&variants[0].duration==150&&variants[1].duration==164&&BestLyricsHit(variants,"Династия","VILLIAN & madk1d","Красивое Зло",150)==duet,"Real catalog durations remain separate when Windows omits duration");
        CheckStudio(OnlineLyricsKey("DUO","Album",0)!=OnlineLyricsKey("DUO","Album",150),"Late duration bypasses earlier cache and retry delay");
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
        return row!=null&&!String.IsNullOrWhiteSpace(row.syncedLyrics)&&LyricsMetadataMatches(row,title,artist,seconds)&&ReadTimedLyrics(row.syncedLyrics).Any(line=>line.Text.Length>0);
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
    static LyricsRecord[] RecordingChoices(IEnumerable<LyricsRecord> rows,string title,string artist,string album){
        string expectedAlbum=CleanTrackString(album);
        var candidates=rows.Where(row=>row!=null&&row.duration>0&&row.duration<=3600&&
            (expectedAlbum.Length==0||CleanTrackString(row.albumName)==expectedAlbum)&&ExactLyricsHit(row,title,artist,0))
            .OrderBy(row=>row.duration).ToArray();
        var versions=new List<LyricsRecord>();
        foreach(var row in candidates){
            if(versions.Count==0||row.duration-versions[versions.Count-1].duration>3)versions.Add(row);
            if(versions.Count>=6)break;
        }
        return versions.Count>=2?versions.ToArray():new LyricsRecord[0];
    }
    static string OnlineLyricsKey(string track,string album,int seconds){
        return String.IsNullOrEmpty(track)?"":track+"\n"+CleanTrackString(album)+"\n"+seconds.ToString(CultureInfo.InvariantCulture);
    }
    string CurrentOnlineLyricsKey(){return OnlineLyricsKey(CurrentLyricsTrack(),studioTrackAlbum,LookupDuration());}
    void SetLyricVariants(string key,LyricsRecord[] rows){lyricVariantsKey=key;lyricVariants=rows;}
    DateTime lrclibOfflineUntil;
    readonly Dictionary<string,string> lyricAlternateNames=new Dictionary<string,string>(StringComparer.Ordinal);
    static async Task<LyricsRecord> ResolveLyricProviders(Func<Task<LyricsRecord>> primary,Func<Task<LyricsRecord>> alternate,
        Func<bool> valid,Action<LyricsRecord[]> ambiguous,CancellationToken cancel){
        if(!valid()||cancel.IsCancellationRequested)return null;
        LyricsRecord first=null;Exception firstError=null;
        try{first=await primary();}
        catch(Exception failure){
            if(cancel.IsCancellationRequested||!valid())return null;
            firstError=failure;
        }
        if(!valid()||cancel.IsCancellationRequested)return null;
        if(first!=null){
            first.Source=null; // Provider labels are local, not supplied by an online payload.
            if(!String.IsNullOrEmpty(first.syncedLyrics))return first;
        }
        if(alternate!=null){
            var other=await alternate();
            if(!valid()||cancel.IsCancellationRequested)return null;
            if(other!=null){
                if(ambiguous!=null)ambiguous(new LyricsRecord[0]);
                return other;
            }
        }
        if(firstError!=null)throw firstError;
        return first;
    }
    Task<LyricsRecord> FindLyrics(string title,string artist,string album,int seconds,Func<bool> valid,Action<LyricsRecord[]> ambiguous=null,CancellationToken cancel=default(CancellationToken)){
        Func<Task<LyricsRecord>> primary=async ()=>{
            if(DateTime.UtcNow<lrclibOfflineUntil)throw new InvalidOperationException("LRCLIB temporarily unreachable");
            try{return await FindLrclibLyrics(title,artist,album,seconds,valid,ambiguous,cancel);}
            catch(Exception){
                if(!cancel.IsCancellationRequested&&valid())lrclibOfflineUntil=DateTime.UtcNow.AddSeconds(45);
                throw;
            }
        };
        Func<Task<LyricsRecord>> alternate=(p.StudioKaralyr||p.StudioLiriQo)?(Func<Task<LyricsRecord>>)(()=>FindOnlineLyricBackup(title,artist,album,seconds,valid,cancel)):null;
        return ResolveLyricProviders(primary,alternate,valid,ambiguous,cancel);
    }
    string LyricSourceSuffix(){
        string source;
        return lyricAlternateNames.TryGetValue(CurrentOnlineLyricsKey(),out source)?" · "+source:"";
    }
    async Task<LyricsRecord> FindLrclibLyrics(string title,string artist,string album,int seconds,Func<bool> valid,Action<LyricsRecord[]> ambiguous=null,CancellationToken cancel=default(CancellationToken)){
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
            if(i!=0)await Task.Delay(420,cancel);
            if(!valid()||DateTime.UtcNow<lyricsRateUntil)break;
            var rows=await LyricsResponse(urls[i],!urls[i].Contains("/api/get?"),cancel);
            var synced=BestLyricsHit(rows,title,artist,album,seconds);
            if(seconds>0&&synced!=null)return synced;
            matches.AddRange(rows);
        }
        if(!valid())return null;
        var all=matches.ToArray();
        if(seconds<=0){var timed=BestLyricsHit(all,title,artist,album,seconds);if(timed!=null)return timed;}
        var plain=BestLyricsHit(all,title,artist,album,seconds,false);
        if(plain==null&&seconds==0&&ambiguous!=null)ambiguous(RecordingChoices(matches,title,artist,album));
        return plain;
    }
    bool CacheLyrics(string key,LyricsRecord record){
        if(record==null)return false;
        var lines=ReadTimedLyrics(record.syncedLyrics);
        if(lines.Any(line=>line.Text.Length>0)){
            if(lyricsOnlineCache.Count>=12){lyricsOnlineCache.Clear();lyricAlternateNames.Clear();}
            if(record.Source=="Karalyr"||record.Source=="Unison · LiriQo"||record.Source=="LRCLIB · LiriQo")lyricAlternateNames[key]=record.Source;
            else lyricAlternateNames.Remove(key);
            lyricsOnlineCache[key]=lines;plainLyricsCache.Remove(key);return true;
        }
        var words=(record.plainLyrics??"").Trim();
        if(words.Length==0||words.Length>32768)return false;
        if(plainLyricsCache.Count>=12)plainLyricsCache.Clear();
        plainLyricsCache[key]=words;return true;
    }
    const int LyricsBodyLimit=512*1024;
    static async Task<string> ReadLyricsPayload(Stream source,int limit,CancellationToken cancel){
        using(var bytes=new MemoryStream()){
            var buffer=new byte[8192];
            while(bytes.Length<=limit){
                cancel.ThrowIfCancellationRequested();
                int size=await source.ReadAsync(buffer,0,Math.Min(buffer.Length,limit+1-(int)bytes.Length),cancel).ConfigureAwait(false);
                if(size==0){
                    bytes.Position=0;
                    using(var text=new StreamReader(bytes,Encoding.UTF8,true))return text.ReadToEnd();
                }
                bytes.Write(buffer,0,size);
            }
            return null;
        }
    }
    static void CheckLyricsTrafficCaps(){
        CheckStudio(LyricHealthHttp(403)=="denied"&&LyricHealthHttp(407)=="proxy"&&LyricHealthHttp(429)=="limited"&&LyricHealthHttp(503)=="server"&&
            LyricHealthError(new System.Net.WebException("fixture",System.Net.WebExceptionStatus.NameResolutionFailure))=="dns"&&
            LyricHealthError(new System.Net.WebException("fixture",System.Net.WebExceptionStatus.TrustFailure))=="tls"&&
            LyricHealthError(new System.Net.WebException("fixture",System.Net.WebExceptionStatus.Timeout))=="timeout",
            "Lyrics connection probe separates denied, proxy, rate limit, DNS, TLS and timeouts");
        var backup=new LyricsRecord{syncedLyrics="[00:02]Synthetic backup",Source="Karalyr"};
        var original=new LyricsRecord{syncedLyrics="[00:02]Synthetic original",Source="untrusted label"};
        int calls=0;
        Func<Task<LyricsRecord>> other=()=>{calls++;return Task.FromResult(backup);};
        CheckStudio(ResolveLyricProviders(()=>{throw new TimeoutException();},other,()=>true,null,CancellationToken.None).GetAwaiter().GetResult()==backup&&calls==1,
            "An unreachable primary source switches to the configured independent provider");
        CheckStudio(ResolveLyricProviders(()=>Task.FromResult(original),other,()=>true,null,CancellationToken.None).GetAwaiter().GetResult()==original&&calls==1&&original.Source==null,
            "A timed primary result wins without sending metadata to another provider");
        CheckStudio(ResolveLyricProviders(()=>Task.FromResult<LyricsRecord>(null),other,()=>false,null,CancellationToken.None).GetAwaiter().GetResult()==null&&calls==1,
            "A stale track does not start alternate lyric requests");
        using(var stream=new MemoryStream(Encoding.UTF8.GetBytes("песня"))){
            CheckStudio(ReadLyricsPayload(stream,20,CancellationToken.None).GetAwaiter().GetResult()=="песня","Valid UTF-8 lyric responses are preserved");
        }
        using(var stream=new MemoryStream(new byte[64])){
            CheckStudio(ReadLyricsPayload(stream,32,CancellationToken.None).GetAwaiter().GetResult()==null&&stream.Position==33,"Oversized lyric response stops at the byte cap");
        }
        using(var stream=new MemoryStream(new byte[64]))
        using(var cancel=new CancellationTokenSource()){
            cancel.Cancel();bool cancelled=false;
            try{ReadLyricsPayload(stream,32,cancel.Token).GetAwaiter().GetResult();}catch(OperationCanceledException){cancelled=true;}
            CheckStudio(cancelled&&stream.Position==0,"A cancelled lyric request does not read the body");
        }
    }
    async Task<LyricsRecord[]> LyricsResponse(string url,bool multiple,CancellationToken cancel){
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel,BackgroundWorkToken))
        using(var request=new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get,url)){
            timeout.CancelAfter(TimeSpan.FromSeconds(9));
            request.Headers.UserAgent.ParseAdd(BrandName+"/"+InstalledVersion+" (+https://github.com/uvi0n/Slot)");
            using(var reply=await http.SendAsync(request,System.Net.Http.HttpCompletionOption.ResponseHeadersRead,timeout.Token)){
                if((int)reply.StatusCode==429){
                    var delay=reply.Headers.RetryAfter;DateTime until=DateTime.UtcNow.AddMinutes(2);
                    if(delay!=null&&delay.Delta.HasValue)until=DateTime.UtcNow+delay.Delta.Value;
                    else if(delay!=null&&delay.Date.HasValue)until=delay.Date.Value.UtcDateTime;
                    lyricsRateUntil=until>DateTime.UtcNow?until:DateTime.UtcNow.AddMinutes(2);
                }
                if((int)reply.StatusCode!=404&&(int)reply.StatusCode!=429)reply.EnsureSuccessStatusCode();
                if(!reply.IsSuccessStatusCode)return new LyricsRecord[0];
                if(reply.Content.Headers.ContentLength>LyricsBodyLimit)return new LyricsRecord[0];
                string raw;
                using(var stream=await reply.Content.ReadAsStreamAsync())
                using(timeout.Token.Register(()=>stream.Dispose()))
                    raw=await ReadLyricsPayload(stream,LyricsBodyLimit,timeout.Token);
                if(raw==null)return new LyricsRecord[0];
                return multiple?json.Deserialize<LyricsRecord[]>(raw):new[]{json.Deserialize<LyricsRecord>(raw)};
            }
        }
    }
    int LookupDuration(){return duration.TotalSeconds>0&&duration.TotalSeconds<=3600?(int)Math.Round(duration.TotalSeconds):0;}
    bool AnyVisibleLyricLookup(){
        return ShouldLookupLyrics(p.Layout["music"],false,studioFocus)||
            (lyricInspectorPlacement!=null&&ShouldLookupLyrics(lyricInspectorPlacement,true,studioFocus))||
            (!studioFocus&&(AnyReplicaLyrics(true)||Slot12KaraokeDemand(true)));
    }
    async void CheckAutoLyrics(){
        if(IsDesignSelfTest)return;
        string key=CurrentLyricsTrack(),onlineKey=CurrentOnlineLyricsKey();
        bool active=!quitting&&!fullscreenPaused&&AnyVisibleLyricLookup();
        if(pendingAutoLyrics!=null&&(!active||session==null||onlineKey!=pendingAutoLyricsKey))pendingAutoLyrics.Cancel();
        if(!active||session==null||String.IsNullOrWhiteSpace(key)){
            lyricsPoll.Stop();if(!findingLyrics)SetLyricStatus(key,"");return;
        }
        if(!lyricsPoll.IsEnabled)lyricsPoll.Start();
        if(lyricsKey==key&&loadedOnlineLyricsKey==onlineKey&&(trackLyrics.Length>0||!String.IsNullOrEmpty(currentPlainLyrics))){SetLyricStatus(key,trackLyrics.Length>0?(HasLyricClock()?"ready":"position"):"plain");return;}
        if(findingLyrics)return;
        if(DateTime.UtcNow<lyricsRateUntil&&!p.StudioKaralyr&&!p.StudioLiriQo){SetLyricStatus(key,"rate");return;}
        int span=LookupDuration();
        DateTime reset;if(lyricsRetry.TryGetValue(onlineKey,out reset)&&DateTime.UtcNow<reset)return;
        if(lyricsRetry.Count>=80)lyricsRetry.Clear();
        lyricsRetry[onlineKey]=DateTime.UtcNow.AddSeconds(35);
        string name=lyricTrackTitle,artistName=lyricTrackArtist,album=studioTrackAlbum;
        findingLyrics=true;SetLyricStatus(key,"search");
        var cancel=new CancellationTokenSource();pendingAutoLyrics=cancel;pendingAutoLyricsKey=onlineKey;
        try{
            Func<bool> current=()=>!cancel.IsCancellationRequested&&!quitting&&!fullscreenPaused&&onlineKey==CurrentOnlineLyricsKey()&&AnyVisibleLyricLookup();
            await Task.Delay(420,cancel.Token);
            if(!current()){lyricsRetry.Remove(onlineKey);return;}
            SetLyricVariants(onlineKey,new LyricsRecord[0]);
            var match=await FindLyrics(name,artistName,album,span,current,rows=>SetLyricVariants(onlineKey,rows),cancel.Token);
            if(!current()){lyricsRetry.Remove(onlineKey);return;}
            if(!CacheLyrics(onlineKey,match)){
                bool rate=DateTime.UtcNow<lyricsRateUntil;
                lyricsRetry[onlineKey]=rate?lyricsRateUntil:DateTime.UtcNow.AddMinutes(7);
                SetLyricStatus(key,rate?"rate":lyricVariants.Length>0?"variants":"missing");return;
            }
            InvalidateLyrics();PaintTime();SetLyricStatus(key,lyricsOnlineCache.ContainsKey(onlineKey)?(HasLyricClock()?"ready":"position"):"plain");
        }catch(Exception){
            if(cancel.IsCancellationRequested)lyricsRetry.Remove(onlineKey);
            else if(key==CurrentLyricsTrack())SetLyricStatus(key,"offline");
        }
        finally{pendingAutoLyrics=null;pendingAutoLyricsKey=null;findingLyrics=false;cancel.Dispose();}
    }
    string AutomaticLyricStatus(Placement saved){
        if(!saved.StudioAutoLyrics)return L("Включите автопоиск и сохраните один раз.","Turn on auto lookup and save once.");
        if(session==null)return L("Windows не видит плеер. Запустите музыку и проверьте, есть ли трек в панели громкости Windows.","Windows cannot see a player. Start playback and check the Windows media panel.");
        if(String.IsNullOrEmpty(CurrentLyricsTrack()))return L("Плеер не передал название или исполнителя трека.","The player did not supply the track title or artist.");
        if(lyricLookupKey!=CurrentLyricsTrack())return L("Ожидаю данные трека…","Waiting for track information…");
        switch(lyricLookupState){
            case "ready":return L("Синхронный текст найден.","Synced lyrics found.")+LyricSourceSuffix();
            case "position":return L("Текст найден. Плеер не передаёт позицию: показываю текст без караоке.","Lyrics found. The player supplies no position: showing reading mode.")+LyricSourceSuffix();
            case "plain":return L("Текст найден без таймкодов. Можно читать без караоке.","Lyrics found without timestamps. Reading mode only.");
            case "search":return L("Ищу синхронный текст…","Looking for synced lyrics…");
            case "variants":return L("Найдено несколько версий. Выберите длительность записи ниже.","Several recordings match. Choose the track length below.");
            case "missing":return L("Для этой версии трека в LRCLIB нет текста. Можно добавить файл с текстом.","LRCLIB has no lyrics for this version. You can import a lyrics file.");
            case "offline":return L("LRCLIB недоступен. Повторю автоматически.","LRCLIB is unavailable. Slot will retry automatically.");
            case "rate":return L("LRCLIB просит подождать. Повторю автоматически.","LRCLIB is rate limiting. Slot will retry automatically.");
            default:return L("Ожидаю данные трека…","Waiting for track information…");
        }
    }
    static Slider AddLyricRange(Panel box,string name,string title,double min,double max,double tick,double value,Action<double> change,Func<double,string> format,Action redraw){
        var caption=Label(title+" · "+format(value),12,StudioMuted);box.Children.Add(caption);
        var slider=new Slider{Name=name,Minimum=min,Maximum=max,TickFrequency=tick,IsSnapToTickEnabled=true,Value=value};
        System.Windows.Automation.AutomationProperties.SetName(slider,title);box.Children.Add(slider);
        slider.ValueChanged+=(sender,args)=>{change(slider.Value);caption.Text=title+" · "+format(slider.Value);redraw();};
        return slider;
    }
    static Slider AddLyricsTimingSettings(Panel box,Placement draft,Action redraw){
        var timing=AddLyricRange(box,"LyricTimingOffset",L("Сдвиг текста","Lyric timing offset"),-MaxLyricOffsetMs,MaxLyricOffsetMs,100,
            MusicLyricOffset(draft),x=>draft.Look.LyricOffsetMs=x,x=>x.ToString("+0;-0;0",CultureInfo.InvariantCulture)+L(" мс"," ms"),redraw);
        timing.SmallChange=100;timing.LargeChange=1000;
        var hint=Label(L("Текст опаздывает: сдвиньте в минус. Текст спешит: в плюс. Только для текста с таймкодами.",
            "Lyrics late? Move left (negative). Lyrics early? Move right (positive). Applies only to timed lyrics."),11,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);
        var reset=StudioButton(L("Сбросить сдвиг","Reset timing offset"),()=>timing.Value=0);
        reset.Name="ResetLyricTimingOffset";box.Children.Add(reset);
        return timing;
    }
    void AddLyricsStyleSettings(StackPanel box,Placement draft,Action redraw){
        AddLyricRange(box,"LyricLineCount",L("Строк на экране","Lines visible"),1,LyricMaxLines,1,VisibleLyricLines(draft),x=>draft.Look.LyricLines=(int)x,x=>x.ToString("0"),redraw);
        var fit=Option(box,L("Всегда показывать выбранное число строк","Always show the selected number of lines"),draft.Look.LyricKeepAll);
        fit.Name="LyricKeepAll";
        var fitHint=Label(L("Включено: шрифт уменьшается по месту. Выключено: не влезшие строки скрываются целиком.",
            "On: the font shrinks to fit. Off: rows that do not fit are hidden whole."),11,StudioMuted);
        fitHint.TextWrapping=TextWrapping.Wrap;box.Children.Add(fitHint);
        fit.Checked+=(sender,args)=>{draft.Look.LyricKeepAll=true;redraw();};
        fit.Unchecked+=(sender,args)=>{draft.Look.LyricKeepAll=false;redraw();};
        AddLyricRange(box,"LyricFontSize",L("Размер шрифта","Font size"),10,42,1,LyricTextSize(draft),x=>draft.Look.LyricFontSize=x,x=>x.ToString("0"),redraw);
        AddLyricRange(box,"LyricBlockHeight",L("Высота блока","Lyrics block height"),0,420,10,LyricRegionHeight(draft),x=>draft.Look.LyricHeight=x,
            x=>x==0?L("Авто","Auto"):Math.Max(36,x).ToString("0"),redraw);
        var resizeHint=Label(L("Пока виджет не закреплён, полоска над текстом меняет зазор между кнопками и шкалой, а под текстом — высоту строк.","When unlocked, drag above the lyrics to adjust button spacing, or below to resize the lyrics."),11,StudioMuted);
        resizeHint.TextWrapping=TextWrapping.Wrap;box.Children.Add(resizeHint);
        box.Children.Add(Label(L("Появление строк","Line animation"),13,StudioMuted));
        var mode=new ComboBox{Name="LyricAppearanceMode",ItemsSource=LyricStyles.Select(LyricStyleName).ToArray(),SelectedIndex=Array.IndexOf(LyricStyles,LyricStyle(draft)),Margin=new Thickness(0,3,0,4)};
        box.Children.Add(mode);
        var fade=AddLyricRange(box,"LyricFadeDuration",L("Плавность появления","Fade duration"),0,800,25,LyricMotionLength(draft),x=>draft.Look.LyricFadeMs=x,
            x=>x==0?L("Без эффекта","Off"):x.ToString("0")+L(" мс"," ms"),redraw);
        fade.IsEnabled=LyricStyle(draft)!="classic";
        var hint=Label("",11,StudioMuted);hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);
        Action explain=()=>{hint.Text=LyricStyle(draft)=="karaoke"?
            L("Подсветка идёт от начала строки к концу, не по отдельным словам. ","Highlight sweeps across the line, not word by word. "):"";
            hint.Text+=L("Цвет строк меняется во вкладке «Текст».","Set line colors in the Text tab.");};
        explain();
        mode.SelectionChanged+=(sender,args)=>{
            if(mode.SelectedIndex<0)return;
            draft.Look.LyricsStyle=LyricStyles[mode.SelectedIndex];fade.IsEnabled=LyricStyle(draft)!="classic";explain();redraw();
        };
    }
    static string LyricHealthHttp(int status){
        if(status==407)return "proxy";
        if(status==401||status==403||status==451)return "denied";
        if(status==429)return "limited";
        if(status>=500)return "server";
        return "http";
    }
    static string LyricHealthError(Exception error){
        for(Exception cause=error;cause!=null;cause=cause.InnerException){
            var web=cause as System.Net.WebException;
            if(web!=null){
                switch(web.Status){
                    case System.Net.WebExceptionStatus.NameResolutionFailure:
                    case System.Net.WebExceptionStatus.ProxyNameResolutionFailure:return "dns";
                    case System.Net.WebExceptionStatus.TrustFailure:
                    case System.Net.WebExceptionStatus.SecureChannelFailure:return "tls";
                    case System.Net.WebExceptionStatus.Timeout:return "timeout";
                    case System.Net.WebExceptionStatus.ConnectFailure:return "connect";
                }
            }
            if(cause is System.Security.Authentication.AuthenticationException)return "tls";
            var socket=cause as System.Net.Sockets.SocketException;
            if(socket!=null){
                if(socket.SocketErrorCode==System.Net.Sockets.SocketError.HostNotFound||socket.SocketErrorCode==System.Net.Sockets.SocketError.NoData)return "dns";
                if(socket.SocketErrorCode==System.Net.Sockets.SocketError.TimedOut)return "timeout";
                return "connect";
            }
        }
        return "connect";
    }
    static string LyricHealthMessage(string state,int status){
        string tip;
        switch(state){
            case "ok":tip=L("LRCLIB отвечает с этого ПК.","LRCLIB responds from this PC.");break;
            case "proxy":tip=L("Прокси требует входа. Проверьте настройки прокси Windows.","The proxy requires sign-in. Check Windows proxy settings.");break;
            case "denied":tip=L("Сервер отклонил запрос из этой сети.","The request was rejected from this network.");break;
            case "limited":tip=L("LRCLIB ограничил число запросов. Попробуйте позже.","LRCLIB is limiting requests. Try again later.");break;
            case "server":tip=L("Ошибка на стороне сервиса или его шлюза. Попробуйте позже.","The service or its gateway returned an error. Try again later.");break;
            case "dns":tip=L("Windows не удалось найти адрес lrclib.net.","Windows could not resolve lrclib.net.");break;
            case "tls":tip=L("Не удалось установить безопасное соединение с LRCLIB. Проверьте дату Windows и прокси.","Could not establish a secure connection to LRCLIB. Check Windows date and proxy.");break;
            case "timeout":tip=L("LRCLIB не ответил за 9 секунд. Проверьте подключение или попробуйте другую сеть.","LRCLIB did not respond within 9 seconds. Check your connection or try another network.");break;
            case "response":tip=L("Сайт ответил, но это не ответ API LRCLIB. Проверьте прокси или страницу входа в Wi-Fi.","The site responded, but not with the LRCLIB API format. Check your proxy or Wi-Fi sign-in page.");break;
            case "stopped":tip=L("Проверка отменена.","Connection check cancelled.");break;
            case "http":tip=L("LRCLIB ответил неожиданным кодом.","LRCLIB returned an unexpected status.");break;
            default:tip=L("Не удалось подключиться к LRCLIB. Проверьте обычное подключение и прокси Windows.","Could not connect to LRCLIB. Check your connection and Windows proxy.");break;
        }
        return status>0?tip+" · HTTP "+status.ToString(CultureInfo.InvariantCulture):tip;
    }
    bool lyricHealthInFlight;
    async Task<string> ProbeLyricsConnection(){
        var work=BackgroundWorkToken;
        if(IsDesignSelfTest||fullscreenPaused||quitting)return LyricHealthMessage("stopped",0);
        using(var stop=CancellationTokenSource.CreateLinkedTokenSource(work))
        using(var request=new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get,"https://lrclib.net/api/search?q=slot-connection-check")){
            stop.CancelAfter(TimeSpan.FromSeconds(9));
            request.Headers.UserAgent.ParseAdd(BrandName+"/"+InstalledVersion+" (+https://github.com/uvi0n/Slot)");
            try{
                using(var reply=await http.SendAsync(request,System.Net.Http.HttpCompletionOption.ResponseHeadersRead,stop.Token)){
                    int status=(int)reply.StatusCode;
                    if(!reply.IsSuccessStatusCode)return LyricHealthMessage(LyricHealthHttp(status),status);
                    var content=reply.Content.Headers.ContentType;
                    if(content==null||!String.Equals(content.MediaType,"application/json",StringComparison.OrdinalIgnoreCase))
                        return LyricHealthMessage("response",status);
                    string raw;
                    using(var body=await reply.Content.ReadAsStreamAsync())
                    using(stop.Token.Register(()=>body.Dispose()))
                        raw=await ReadLyricsPayload(body,LyricsBodyLimit,stop.Token);
                    if(raw==null||!raw.TrimStart().StartsWith("[",StringComparison.Ordinal))return LyricHealthMessage("response",status);
                    try{
                        bool parsed=json.Deserialize<LyricsRecord[]>(raw)!=null;
                        if(parsed)lrclibOfflineUntil=DateTime.MinValue;
                        return LyricHealthMessage(parsed?"ok":"response",status);
                    }
                    catch(ArgumentException){return LyricHealthMessage("response",status);}
                    catch(InvalidOperationException){return LyricHealthMessage("response",status);}
                }
            }catch(Exception error){return LyricHealthMessage(work.IsCancellationRequested?"stopped":stop.IsCancellationRequested?"timeout":LyricHealthError(error),0);}
        }
    }
    void AddLyricsConnectionOptions(StackPanel panel){
        var result=Label("",12,StudioMuted);result.Name="LyricsConnectionStatus";result.TextWrapping=TextWrapping.Wrap;
        var buttons=new WrapPanel();
        Button check=null,copy=null;
        check=StudioButton(L("Проверить соединение с LRCLIB","Check LRCLIB connection"),async ()=>{
            if(lyricHealthInFlight)return;
            lyricHealthInFlight=true;check.IsEnabled=false;copy.IsEnabled=false;result.Text=L("Проверяю LRCLIB…","Checking LRCLIB…");
            try{result.Text=await ProbeLyricsConnection();}
            finally{lyricHealthInFlight=false;check.IsEnabled=true;copy.IsEnabled=true;}
        });
        check.Name="CheckLyricsConnection";buttons.Children.Add(check);
        copy=StudioButton(L("Копировать результат","Copy result"),()=>{
            if(String.IsNullOrWhiteSpace(result.Text)||lyricHealthInFlight)return;
            try{Clipboard.SetText(result.Text);}catch(System.Runtime.InteropServices.ExternalException){}
        });
        copy.Name="CopyLyricsConnection";copy.IsEnabled=false;
        buttons.Children.Add(copy);panel.Children.Add(buttons);panel.Children.Add(result);
    }
    void AttachLyricsOptions(StackPanel box,Placement saved,Placement draft,LyricsEditor edit,Action redraw,bool appearanceOnly=false){
        var panel=new StackPanel();
        var caption=Label(L("Поиск по текущему треку или свой файл: .lrc, .srt, .vtt, .txt.","Find lyrics for the current track or use your own .lrc, .srt, .vtt, or .txt file."),12,StudioMuted);caption.TextWrapping=TextWrapping.Wrap;if(!appearanceOnly)panel.Children.Add(caption);
        var on=Option(panel,L("Показывать текст трека","Show lyrics"),draft.StudioLyrics);on.Checked+=(s,e)=>{draft.StudioLyrics=true;redraw();};on.Unchecked+=(s,e)=>{draft.StudioLyrics=false;redraw();};
        var divider=Option(panel,L("Полоса над текстом","Divider above lyrics"),ShowMusicLyricsDivider(draft));
        divider.Name="MusicLyricsDivider";divider.Checked+=(s,e)=>{draft.Look.Parts["lyrics-divider"]=true;redraw();};
        divider.Unchecked+=(s,e)=>{draft.Look.Parts["lyrics-divider"]=false;redraw();};
        AddLyricsTimingSettings(panel,draft,redraw);AddLyricsStyleSettings(panel,draft,redraw);
        if(appearanceOnly){box.Children.Add(new Expander{Header=L("Текст песни","Lyrics"),Content=panel,IsExpanded=true});return;}
        var automatic=Option(panel,L("Искать текст автоматически в LRCLIB","Find lyrics automatically in LRCLIB"),draft.StudioAutoLyrics);
        automatic.Checked+=(s,e)=>{draft.StudioAutoLyrics=true;on.IsChecked=true;};
        automatic.Unchecked+=(s,e)=>draft.StudioAutoLyrics=false;
        AddAlternateLyricsOptions(panel,edit,saved);
        var state=Label("",12,StudioMuted);state.Name="LyricAutomaticStatus";state.TextWrapping=TextWrapping.Wrap;panel.Children.Add(state);
        var variants=new ComboBox{Name="LyricRecordingVariants",Margin=new Thickness(0,5,0,3),Visibility=Visibility.Collapsed};panel.Children.Add(variants);
        LyricsRecord[] shown=null;
        var chooseVersion=StudioButton(L("Показать текст этой версии","Show lyrics for this recording"),()=>{
            string query=CurrentOnlineLyricsKey();int index=variants.SelectedIndex;
            if(lyricVariantsKey!=query||shown!=lyricVariants||index<0||index>=shown.Length)return;
            if(CacheLyrics(query,shown[index])){on.IsChecked=true;InvalidateLyrics();PaintTime();SetLyricVariants(query,new LyricsRecord[0]);SetLyricStatus(CurrentLyricsTrack(),HasLyricClock()?"ready":"position");redraw();}
        });
        chooseVersion.Visibility=Visibility.Collapsed;panel.Children.Add(chooseVersion);
        Action<string> showState=key=>{
            var message=AutomaticLyricStatus(saved);if(state.Text!=message)state.Text=message;
            bool available=lyricVariantsKey==CurrentOnlineLyricsKey()&&lyricVariants.Length>0;
            variants.Visibility=chooseVersion.Visibility=ShowIf(available);
            if(available&&shown!=lyricVariants){
                shown=lyricVariants;variants.ItemsSource=shown.Select(row=>TimeSpan.FromSeconds(Math.Round(row.duration)).ToString(@"m\:ss")+" · "+row.albumName).ToArray();
                variants.SelectedIndex=-1;
            }
        };
        panel.IsVisibleChanged+=(sender,args)=>{
            if(panel.IsVisible){lyricInspectorPlacement=saved;lyricInspectorStatus=showState;showState(CurrentLyricsTrack());CheckAutoLyrics();}
            else if(lyricInspectorStatus==showState){lyricInspectorStatus=null;lyricInspectorPlacement=null;CheckAutoLyrics();}
        };
        var privacy=Label(L("Для поиска Slot отправляет в LRCLIB название, исполнителя, альбом и длительность.","Slot sends the title, artist, album and duration to LRCLIB to find lyrics."),11,StudioMuted);
        privacy.TextWrapping=TextWrapping.Wrap;panel.Children.Add(privacy);
        AddLyricsConnectionOptions(panel);
        Button activate=null;
        activate=StudioButton(L("Включить автопоиск","Enable auto lookup"),()=>{
            on.IsChecked=automatic.IsChecked=true;
            saved.StudioLyrics=saved.StudioAutoLyrics=true;
            Save();activate.Visibility=Visibility.Collapsed;showState(CurrentLyricsTrack());CheckAutoLyrics();
        });
        activate.Visibility=ShowIf(!saved.StudioAutoLyrics);panel.Children.Add(activate);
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
        searchLyrics=StudioButton(L("Найти текст онлайн","Find lyrics online"),async ()=>{
            if(findingLyrics)return;if(DateTime.UtcNow<lyricsRateUntil&&!p.StudioKaralyr&&!p.StudioLiriQo){note.Text=L("Сервис просит подождать. Попробуйте позже.","LRCLIB is limiting requests. Try again later.");return;}
            if(edit.Key!=CurrentLyricsTrack()){note.Text=L("Трек изменился. Откройте настройки снова.","The track changed. Reopen settings.");return;}
            findingLyrics=true;searchLyrics.IsEnabled=false;note.Text=L("Ищу синхронный текст…","Looking for synced lyrics…");
            try{
                string query=CurrentOnlineLyricsKey();
                SetLyricVariants(query,new LyricsRecord[0]);
                var payload=await FindLyrics(lyricTrackTitle,lyricTrackArtist,studioTrackAlbum,LookupDuration(),()=>query==CurrentOnlineLyricsKey(),rows=>SetLyricVariants(query,rows));
                if(query!=CurrentOnlineLyricsKey()){note.Text=L("Для другого трека откройте настройки заново.","Reopen settings to look up another track.");return;}
                if(!CacheLyrics(query,payload)){
                    if(lyricVariants.Length>0){note.Text=L("Выберите версию по длительности.","Choose the recording by length.");SetLyricStatus(edit.Key,"variants");return;}
                    note.Text=DateTime.UtcNow<lyricsRateUntil?L("Сервис просит подождать. Попробуйте позже.","LRCLIB is limiting requests. Try again later."):
                        L("Текст не найден. Можно добавить .lrc вручную.","No lyrics found. You can import a lyrics file.");return;
                }
                on.IsChecked=true;note.Text=L("Текст найден. Нажмите «Сохранить».","Lyrics found. Click Save.")+LyricSourceSuffix();
            }catch(Exception){note.Text=L("LRCLIB недоступен. Запустите проверку соединения или выберите локальный файл.","LRCLIB is unavailable. Check the connection or choose a local file.");}
            finally{findingLyrics=false;searchLyrics.IsEnabled=true;}
        });searchLyrics.IsEnabled=import.IsEnabled;panel.Children.Add(searchLyrics);
        box.Children.Add(new Expander{Header=L("Текст песни","Lyrics"),Content=panel,IsExpanded=true,Foreground=StudioMuted,Margin=new Thickness(0,10,0,8)});
    }
}