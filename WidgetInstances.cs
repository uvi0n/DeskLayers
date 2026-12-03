using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public partial class Desk {
    static readonly HashSet<string> replicableWidgets=new HashSet<string>(
        new[]{"music","media","clock","textnote","weather","calendar","custom","sketchnote","pulse","launcher","network","tasks","battery","markets"},StringComparer.Ordinal);
    const int MaxWidgetCopies=10;
    static string WidgetKind(string id){
        if(String.IsNullOrEmpty(id))return id??"";
        var separator=id.IndexOf('~');Guid key;
        return separator>0&&Guid.TryParseExact(id.Substring(separator+1),"N",out key)&&
            replicableWidgets.Contains(id.Substring(0,separator))?id.Substring(0,separator):id;
    }
    static bool IsWidgetCopy(string id){return !String.Equals(id,WidgetKind(id),StringComparison.Ordinal);}
    IEnumerable<string> WidgetInstances(string kind){
        var use=WidgetKind(kind);
        return p.Layout.Keys.Where(id=>WidgetKind(id)==use&&p.Layout[id]!=null);
    }
    bool WidgetKindOnDesktop(string kind){return WidgetInstances(kind).Any(id=>tiles.ContainsKey(id)&&p.Layout[id].Visible);}
    bool CanAddWidgetCopy(string id){return replicableWidgets.Contains(id)&&WidgetInstances(id).Count()<=MaxWidgetCopies;}
    static bool IsDynamicWidget(string id){
        if(IsWidgetCopy(id)||id=="media-legacy")return true;
        int split=id.IndexOf('-');Guid key;
        return split>0&&Guid.TryParseExact(id.Substring(split+1),"N",out key)&&
            (id.StartsWith("note-",StringComparison.Ordinal)||id.StartsWith("block-",StringComparison.Ordinal)||id.StartsWith("media-",StringComparison.Ordinal));
    }
    int WidgetCopyNumber(string id){
        if(!IsWidgetCopy(id))return 1;
        Placement pos;
        if(p.Layout.TryGetValue(id,out pos)&&pos!=null&&pos.CopyOrdinal>=2&&pos.CopyOrdinal<=MaxWidgetCopies+1)return pos.CopyOrdinal;
        return 2+Array.IndexOf(WidgetInstances(WidgetKind(id)).Where(IsWidgetCopy).OrderBy(x=>x,StringComparer.Ordinal).ToArray(),id);
    }
    string CopyWidget(string baseId){
        var kind=WidgetKind(baseId);
        if(!CanAddWidgetCopy(kind))return null;
        Placement original;if(!p.Layout.TryGetValue(baseId,out original)||original==null)return null;
        string id=kind+"~"+Guid.NewGuid().ToString("N");
        int copyNumber=Enumerable.Range(2,MaxWidgetCopies).First(x=>!WidgetInstances(kind).Any(key=>WidgetCopyNumber(key)==x));
        var copy=original.Draft();copy.Visible=true;copy.Locked=false;copy.AlwaysOnTop=false;
        var size=StudioStartingSize(kind);
        if(copy.Width>0)size.Width=copy.Width;if(copy.Height>0)size.Height=copy.Height;
        var bounds=RealLayoutBounds();
        var point=LimitTilePosition(bounds,size,new Point(copy.X+24,copy.Y+24));
        if(Math.Abs(point.X-copy.X)<8&&Math.Abs(point.Y-copy.Y)<8)
            point=LimitTilePosition(bounds,size,new Point(copy.X-24,copy.Y-24));
        copy.X=point.X;copy.Y=point.Y;
        copy.CopyOrdinal=copyNumber;p.Layout[id]=copy;
        if(kind=="calendar"){
            copy.CopyCalendarGrid=WidgetCalendarGrid(baseId,original);
            copy.CopyCalendarMonday=WidgetCalendarMonday(baseId,original);
            copy.CopyCalendarWeekends=WidgetCalendarWeekends(baseId,original);
        }
        string[] old;StudioBlock[] blocks;
        if(p.Blocks.TryGetValue(baseId,out old)&&old!=null)p.Blocks[id]=old.ToArray();
        if(p.StudioBlocks.TryGetValue(baseId,out blocks)&&blocks!=null)p.StudioBlocks[id]=blocks.Where(b=>b!=null).Select(b=>b.Copy()).ToArray();
        ReconcileWidgetInstances();ApplyTheme();
        if(!IsDesignSelfTest&&!WidgetsSuppressed)tiles[id].Show();
        Save();Tick();Filter();UpdatePlayer();if(refreshPlacementPage!=null)refreshPlacementPage();
        return id;
    }
    void RemoveWidgetCopy(string id){
        if(!IsWidgetCopy(id)||!p.Layout.ContainsKey(id))return;
        if(IsNote(id)&&notes.ContainsKey(id))notes[id].Flush();
        p.Layout.Remove(id);p.Titles.Remove(id);p.Blocks.Remove(id);p.StudioBlocks.Remove(id);
        foreach(var preset in p.LayoutPresets.Values)if(preset!=null)preset.Remove(id);
        ReconcileWidgetInstances();Save();Tick();Filter();UpdatePlayer();if(refreshPlacementPage!=null)refreshPlacementPage();
    }
    // Called after profile history restoration too. Do not write to storage or remove note files here.
    void ReconcileWidgetInstances(){
        foreach(var id in tiles.Keys.Where(IsDynamicWidget).ToArray()){
            Placement pos;
            if(p.Layout.TryGetValue(id,out pos)&&pos!=null)continue;
            var old=tiles[id];
            if(IsNote(id)&&notes.ContainsKey(id)){notes[id].Flush();notes.Remove(id);}
            old.Close();tiles.Remove(id);replicaReadouts.Remove(id);replicaMusic.Remove(id);
            if(covers.ContainsKey(id)){cards.Children.Remove(covers[id]);covers.Remove(id);}
            blockPanels.Remove(id);desktopCardActions.Remove(id);desktopCardBadges.Remove(id);
            ForgetDesktopWidgetDraft(id);layoutSelection.Remove(id);
        }
        foreach(var id in p.Layout.Keys.Where(IsDynamicWidget).OrderBy(WidgetCopyNumber).ToArray()){
            var pos=p.Layout[id];
            if(pos==null||tiles.ContainsKey(id))continue;
            CreateTile(id,pos);Card(id,DisplayName(id),IconFor(id));
        }
        foreach(var pair in widgetCopyButtons.ToArray()){
            pair.Value.IsEnabled=CanAddWidgetCopy(pair.Key);
            pair.Value.ToolTip=pair.Value.IsEnabled?L("Добавить отдельный экземпляр со своими настройками","Add a separate instance with its own settings"):
                L("Достигнут лимит копий этого виджета","This widget has reached its copy limit");
        }
    }
    bool WidgetCalendarGrid(string id,Placement pos){return IsWidgetCopy(id)?pos.CopyCalendarGrid??p.MonthGrid:p.MonthGrid;}
    bool WidgetCalendarMonday(string id,Placement pos){return IsWidgetCopy(id)?pos.CopyCalendarMonday??p.Monday:p.Monday;}
    bool WidgetCalendarWeekends(string id,Placement pos){return IsWidgetCopy(id)?pos.CopyCalendarWeekends??p.Weekends:p.Weekends;}
    void SaveCalendarGridOptions(string id,Placement pos,bool grid,bool monday,bool weekends){
        if(IsWidgetCopy(id)){
            pos.CopyCalendarGrid=grid;pos.CopyCalendarMonday=monday;pos.CopyCalendarWeekends=weekends;
            Action draw;if(replicaReadouts.TryGetValue(id,out draw))draw();
        }else{p.MonthGrid=grid;p.Monday=monday;p.Weekends=weekends;monthKey="";RenderMonth();}
    }
    readonly Dictionary<string,Button> widgetCopyButtons=new Dictionary<string,Button>();
    readonly Dictionary<string,Action> replicaReadouts=new Dictionary<string,Action>();
    readonly Dictionary<string,ReplicaMusic> replicaMusic=new Dictionary<string,ReplicaMusic>();

    bool BuildReplicaReadout(string id,Window window,StackPanel body,Border frame,Placement pos){
        if(!IsWidgetCopy(id))return false;
        string kind=WidgetKind(id);
        if(kind=="music"){
            var view=new ReplicaMusic(this,window,body,frame,pos);replicaMusic[id]=view;
            view.Apply();return true;
        }
        if(kind=="network"){BuildNetworkHealthWidget(body,pos);return true;}
        if(kind=="pulse"){
            var heading=StudioTitle(L("Пульс ПК","PC pulse"),16);body.Children.Add(heading);
            var rows=new PulseRow[4];for(int i=0;i<rows.Length;i++)rows[i]=NewPulseRow(body,i);
            replicaReadouts[id]=()=>PaintPulseRows(pos,heading,rows);return true;
        }
        if(kind=="launcher"){
            var flexible=new StackPanel();body.Children.Add(flexible);
            replicaReadouts[id]=()=>FillLauncherWidget(flexible,pos,true);return true;
        }
        if(kind=="tasks"){
            var list=new TaskReplica(this,body,pos);replicaReadouts[id]=list.Paint;return true;
        }
        if(kind=="battery"){
            var content=new StackPanel{Name="BatteryLivePanel"};body.Children.Add(content);
            replicaReadouts[id]=()=>PaintBatteryPanel(content,pos,BatteryReplicaData(pos),false);return true;
        }
        if(kind=="markets"){
            var view=new MarketReplica(this,id,window,body,pos);replicaReadouts[id]=view.Paint;return true;
        }
        if(kind=="clock"){
            body.MinWidth=0;body.ClipToBounds=true;frame.ClipToBounds=true;
            var digits=Metric(body,42);digits.FontWeight=FontWeights.SemiBold;digits.TextAlignment=TextAlignment.Center;
            digits.TextTrimming=TextTrimming.None;digits.Margin=new Thickness(0,1,0,1);
            var side=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,ClipToBounds=true};body.Children.Add(side);
            var day=Metric(side,13);var calendarDate=Metric(side,13);
            Action redraw=()=>{
                var now=DateTime.Now;
                digits.Text=now.ToString("HH:mm");day.Text=now.ToString("dddd",widgetRussian);calendarDate.Text=now.ToString("d MMMM",widgetRussian);
                ClockLooks(window,pos,digits,day,calendarDate);
            };
            window.SizeChanged+=(sender,args)=>redraw();replicaReadouts[id]=redraw;return true;
        }
        if(kind=="weather"){
            var city=Metric(body,13);var conditions=new DockPanel();body.Children.Add(conditions);
            var glyph=NewWeatherGlyph();DockPanel.SetDock(glyph,Dock.Left);conditions.Children.Add(glyph);
            var temperature=Label("",27,white);temperature.FontWeight=FontWeights.SemiBold;temperature.VerticalAlignment=VerticalAlignment.Center;conditions.Children.Add(temperature);
            var details=new WrapPanel();body.Children.Add(details);
            var updated=Label("",11,white);updated.Margin=new Thickness(0,0,9,0);details.Children.Add(updated);
            var zone=Label("",11,white);details.Children.Add(zone);
            replicaReadouts[id]=()=>{
                var ink=WidgetBrush(pos,"text",ThemeWidgetInk(pos));var accent=ThemeWidgetAccent(pos);
                PaintWeatherGlyph(glyph,pos);
                city.Text=String.IsNullOrEmpty(p.City)?L("Выберите город","Choose a city"):p.City;
                temperature.Text=String.IsNullOrEmpty(p.Forecast)?"— °C":p.Forecast;
                updated.Text=p.Updated==DateTime.MinValue?"":p.Updated.ToLocalTime().ToString(L("dd.MM HH:mm","dd MMM HH:mm"),UiCulture);
                zone.Text=p.Zone??"";
                city.Visibility=ShowIf(WidgetPart(pos,"city"));city.Foreground=WidgetBrush(pos,"city",ink);
                temperature.Visibility=ShowIf(WidgetPart(pos,"temperature"));temperature.Foreground=WidgetBrush(pos,"temperature",ink);
                updated.Visibility=ShowIf(WidgetPart(pos,"updated")&&updated.Text.Length>0);updated.Foreground=WidgetBrush(pos,"updated",accent);
                zone.Visibility=ShowIf(WidgetPart(pos,"zone")&&zone.Text.Length>0);zone.Foreground=WidgetBrush(pos,"zone",accent);
            };return true;
        }
        if(kind=="calendar"){
            var heading=Metric(body,24);var month=new StackPanel();body.Children.Add(month);
            int offset=0;Action redraw=null;
            redraw=()=>{
                DateTime today=DateTime.Today;
                heading.Text=today.ToString("dd MMMM",widgetRussian);heading.Visibility=ShowIf(WidgetPart(pos,"heading"));
                heading.Foreground=WidgetBrush(pos,"heading",WidgetBrush(pos,"text",ThemeWidgetInk(pos)));
                month.Children.Clear();
                if(CalendarShowsAgenda(pos))month.Children.Add(BuildCalendarAgenda(pos,today,false));
                else if(WidgetCalendarGrid(id,pos))month.Children.Add(CalendarMonth(pos,today,offset,WidgetCalendarMonday(id,pos),WidgetCalendarWeekends(id,pos),
                    delta=>{offset=Math.Max(-1200,Math.Min(1200,offset+delta));redraw();}));
            };replicaReadouts[id]=redraw;return true;
        }
        return false;
    }
    void PaintReplicaReadouts(string kind){foreach(var pair in replicaReadouts.Where(x=>WidgetKind(x.Key)==kind).ToArray())pair.Value();}
    void PaintReplicaInstance(string id){Action draw;if(replicaReadouts.TryGetValue(id,out draw))draw();}
    void PaintReplicaMusic(double seconds){
        if(fullscreenPaused||quitting)return;
        foreach(var view in replicaMusic.Values.ToArray())view.Paint(seconds);
    }
    bool ReplicaMusicNeedsProgress(){return replicaMusic.Values.Any(view=>view.Pos.Visible&&(view.Pos.Time||view.Pos.TrackBar||view.Pos.StudioLyrics));}
    bool ReplicaFastLyrics(){return replicaMusic.Values.Any(view=>view.Pos.Visible&&view.Pos.StudioLyrics&&LyricStyle(view.Pos)=="karaoke");}
    bool ReplicaMusicUsesVolume(){return replicaMusic.Values.Any(view=>view.Pos.Visible&&view.Pos.Volume);}
    bool AnyReplicaLyrics(bool auto){return replicaMusic.Values.Any(view=>view.Pos.Visible&&view.Pos.StudioLyrics&&(!auto||view.Pos.StudioAutoLyrics));}

    sealed class ReplicaMusic {
        readonly Desk desk;readonly Window window;readonly StackPanel outer;readonly Border frame;
        readonly StackPanel columns=new StackPanel(),metadata=new StackPanel(),buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        readonly Image cover=new Image{Stretch=Stretch.UniformToFill};
        MusicWave wave;
        readonly TextBlock title=Label("",19,white),artist=Label("",13,white),source=Label("",11,white);
        readonly TextBlock elapsed=Label("",11,white),total=Label("",11,white),teaser=Label("",12,white);
        readonly Button previous,toggle,next,mute;
        readonly Grid timeline=new Grid();
        readonly Slider seek=new Slider{Minimum=0,Maximum=1,SmallChange=.025,LargeChange=.1,IsMoveToPointEnabled=true,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(6,0,6,0)};
        readonly DockPanel volume;
        readonly Slider volumeSlider;
        readonly StackPanel lyricArea=new StackPanel();
        readonly LyricView lyrics=new LyricView();
        readonly System.Windows.Shapes.Path speaker;
        Brush ink,accent,transportInk,baseFill;
        BitmapSource lastArt;string layout,slot,lastLine;
        int previousLyric=-1;
        int? lastVolume;
        internal Placement Pos {get;private set;}
        internal ReplicaMusic(Desk owner,Window w,StackPanel host,Border shell,Placement pos){
            desk=owner;window=w;outer=host;frame=shell;Pos=pos;
            outer.Children.Add(columns);outer.VerticalAlignment=VerticalAlignment.Top;
            title.FontWeight=FontWeights.SemiBold;metadata.Children.Add(title);metadata.Children.Add(artist);
            previous=ActionButton("",()=>desk.Command(0));toggle=ActionButton("",()=>desk.Command(1));next=ActionButton("",()=>desk.Command(3));
            foreach(var button in new[]{previous,toggle,next})buttons.Children.Add(button);
            timeline.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            timeline.ColumnDefinitions.Add(new ColumnDefinition());
            timeline.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            timeline.Children.Add(elapsed);Grid.SetColumn(seek,1);timeline.Children.Add(seek);Grid.SetColumn(total,2);timeline.Children.Add(total);
            System.Windows.Automation.AutomationProperties.SetName(seek,L("Позиция в треке","Track position"));
            seek.PreviewMouseLeftButtonUp+=(sender,args)=>Seek();seek.KeyUp+=(sender,args)=>{if(args.Key==Key.Left||args.Key==Key.Right||args.Key==Key.Home||args.Key==Key.End)Seek();};
            teaser.Opacity=.5;teaser.TextWrapping=TextWrapping.Wrap;lyricArea.Children.Add(teaser);lyricArea.Children.Add(lyrics);
            lyricArea.SizeChanged+=(sender,args)=>lyrics.FitWithin(Math.Max(1,lyricArea.ActualWidth),Pos.Look!=null&&LyricRegionHeight(Pos)>0?LyricRegionHeight(Pos):320);
            speaker=new System.Windows.Shapes.Path{Data=SpeakerOffGeometry,StrokeThickness=1.6,Stretch=Stretch.Uniform,Width=14,Height=14};
            mute=ActionButton("",()=>{if(lastVolume.HasValue)desk.StoreVolume(desk.CurrentVolumeSource(),lastVolume.Value==0?Math.Max(1,desk.lastAudibleVolume):0);});
            mute.Content=speaker;volume=CreateVolumeRow(pos);
            volumeSlider=VolumeControl(0,white);DockPanel.SetDock(mute,Dock.Left);volume.Children.Add(mute);volume.Children.Add(volumeSlider);
            volumeSlider.PreviewMouseLeftButtonUp+=(sender,args)=>WriteVolume();
            volumeSlider.KeyUp+=(sender,args)=>{if(args.Key==Key.Left||args.Key==Key.Right||args.Key==Key.Home||args.Key==Key.End)WriteVolume();};
            cover.SizeChanged+=(sender,args)=>ClipMusicCover(cover,MusicCoverRoundPercent(Pos));
        }
        void WriteVolume(){if(volumeSlider.IsEnabled)desk.StoreVolume(desk.CurrentVolumeSource(),volumeSlider.Value);}
        async void Seek(){
            var item=desk.session;if(item==null||!desk.canSeek)return;
            var fraction=Bound(seek.Value,0,1);
            try{var times=item.GetTimelineProperties();await item.TryChangePlaybackPositionAsync(times.StartTime.Ticks+(long)((times.EndTime-times.StartTime).Ticks*fraction));}
            catch(Exception){}desk.UpdatePlayer();
        }
        internal void Apply(){
            var pos=Pos;
            ink=WidgetBrush(pos,"text",desk.ThemeWidgetInk(pos));accent=desk.ThemeWidgetAccent(pos);transportInk=WidgetBrush(pos,"transport",ink);
            title.Foreground=WidgetBrush(pos,"title",ink);artist.Foreground=WidgetBrush(pos,"artist",accent);
            source.Foreground=WidgetBrush(pos,"player-name",accent);
            seek.Foreground=elapsed.Foreground=total.Foreground=WidgetBrush(pos,"timeline",accent);speaker.Stroke=volumeSlider.Foreground=transportInk;
            volume.HorizontalAlignment=VolumeRowPlacement(pos);
            var key=MusicLayoutKey(pos);var waveSlot=MusicWaveSlot(pos);
            if(layout!=key||slot!=waveSlot){
                layout=key;slot=waveSlot;cover.Width=cover.Height=MusicCoverSize(layout);
                cover.Margin=layout=="cover"?new Thickness(0,0,0,8):new Thickness(0,0,9,0);
                if(slot=="off"){DetachMusicPart(wave);wave=null;}
                else if(wave==null)wave=desk.ExtraMusicWave(pos) as MusicWave;
                PlaceMusicParts(columns,layout,cover,metadata,source,timeline,buttons,volume,lyricArea,slot=="off"?null:wave,slot);
            }
            ClipMusicCover(cover,MusicCoverRoundPercent(pos));
            SetMusicControlMargins(pos,timeline,buttons);
            if(wave!=null)wave.SetLook(pos,ink,accent);
            lyrics.SetLook(pos,ink,accent);teaser.Foreground=WidgetBrush(pos,"lyrics-next",accent);previousLyric=-1;
            baseFill=frame.Background;lastArt=null;
            Paint(desk.CurrentMediaSeconds());desk.SyncCurrentWaves();
        }
        internal void Paint(double seconds){
            var pos=Pos;
            if(!pos.Visible&&!IsDesignSelfTest)return;
            title.Text=desk.status;artist.Text=desk.performer;
            source.Text=desk.playerName==null?"":desk.playerName.Text;
            title.Visibility=ShowIf(pos.Title);artist.Visibility=ShowIf(pos.Artist);source.Visibility=ShowIf(pos.Player);
            cover.Visibility=ShowIf(pos.Art);cover.Source=(ImageSource)desk.art??neutralMusicCover.Value;
            if(!ReferenceEquals(lastArt,desk.art)||!ReferenceEquals(frame.Background,baseFill)&&!AllowMusicGlow(pos)){
                lastArt=desk.art;
                frame.Background=AllowMusicGlow(pos)&&lastArt!=null?FrostMusicCopy(baseFill,lastArt,pos):baseFill;
            }
            var controlStyle=TransportStyle(pos);
            Symbol(previous,L("Предыдущий трек","Previous track"),prevGeometry,false,controlStyle,transportInk,pos);
            Symbol(toggle,desk.playing?L("Пауза","Pause"):L("Воспроизвести","Play"),desk.playing?pauseGeometry:playGeometry,true,controlStyle,transportInk,pos);
            Symbol(next,L("Следующий трек","Next track"),nextGeometry,false,controlStyle,transportInk,pos);
            previous.IsEnabled=desk.previous!=null&&desk.previous.IsEnabled;
            toggle.IsEnabled=desk.toggle!=null&&desk.toggle.IsEnabled;
            next.IsEnabled=desk.next!=null&&desk.next.IsEnabled;
            buttons.Visibility=ShowIf(pos.Controls);RefreshMiniPlayerState(buttons);
            timeline.Visibility=ShowIf(pos.Time||pos.TrackBar);
            seek.Visibility=ShowIf(pos.TrackBar);seek.IsEnabled=desk.canSeek;
            elapsed.Visibility=total.Visibility=ShowIf(pos.Time);
            double duration=desk.duration.TotalSeconds;
            string timeFormat=duration>=3600?@"h\:mm\:ss":@"m\:ss";
            elapsed.Text=duration>0?TimeSpan.FromSeconds(Bound(seconds,0,duration)).ToString(timeFormat):"";
            total.Text=duration>0?desk.duration.ToString(timeFormat):"";
            if(!seek.IsMouseCaptureWithin)seek.Value=duration>0?Bound(seconds/duration,0,1):0;
            volume.Visibility=ShowIf(pos.Volume);
            lastVolume=desk.session!=null?desk.volumePaintedLevel:null;if(lastVolume.HasValue&&!volumeSlider.IsMouseCaptureWithin)volumeSlider.Value=lastVolume.Value;
            mute.IsEnabled=volumeSlider.IsEnabled=lastVolume.HasValue;
            speaker.Data=lastVolume.GetValueOrDefault()>0?SpeakerOnGeometry:SpeakerOffGeometry;
            string muteText=lastVolume.GetValueOrDefault()>0?L("Выключить звук","Mute"):L("Вернуть звук","Unmute");
            mute.ToolTip=muteText;System.Windows.Automation.AutomationProperties.SetName(mute,muteText);
            PaintLyrics(seconds);
        }
        static Brush FrostMusicCopy(Brush background,BitmapSource picture,Placement pos){
            var tint=VisualTone(picture,new Rect(0,0,1,1),Color.FromRgb(64,124,111));
            var light=new RadialGradientBrush(Color.FromArgb(141,tint.R,tint.G,tint.B),Colors.Transparent){
                Center=new Point(.22,.22),GradientOrigin=new Point(.18,.20),RadiusX=.90,RadiusY=1.18,Opacity=.18+.55*Bound(pos.StudioMusicLight,.15,1)};
            return FullCardGlow(background,light);
        }
        void PaintLyrics(double seconds){
            var pos=Pos;var lines=desk.trackLyrics;
            if(!pos.StudioLyrics||!desk.HasLyricClock()||lines==null||lines.Length==0){
                string text=pos.StudioLyrics&&desk.session!=null?desk.currentReadableLyrics:"";
                if(String.IsNullOrEmpty(text)){lastLine=null;previousLyric=-1;lyricArea.Visibility=Visibility.Collapsed;return;}
                // Unsynced sources still get an honest readable excerpt.
                teaser.Text=text.Split('\n').FirstOrDefault(row=>!String.IsNullOrWhiteSpace(row))??"";
                teaser.Visibility=Visibility.Visible;lyrics.Visibility=Visibility.Collapsed;lyricArea.Visibility=Visibility.Visible;return;
            }
            seconds=AdjustedLyricSeconds(pos,seconds);
            double adjustedDuration=desk.duration.TotalSeconds>0?AdjustedLyricSeconds(pos,desk.duration.TotalSeconds):0;
            bool intro;int index=VisibleLyricIndex(lines,seconds,out intro);
            if(index<0){lastLine=null;previousLyric=-1;lyricArea.Visibility=Visibility.Collapsed;return;}
            var line=lines[index];
            if(NextLyricIndex(lines,index)<0&&seconds>=LastLyricStop(lines,index,adjustedDuration)){
                lastLine=null;previousLyric=-1;lyricArea.Visibility=Visibility.Collapsed;return;
            }
            lyricArea.Visibility=Visibility.Visible;
            bool waiting=seconds<line.Seconds;
            teaser.Visibility=ShowIf(waiting);lyrics.Visibility=ShowIf(!waiting);
            if(waiting){teaser.Text=line.Text;lastLine=null;previousLyric=-1;return;}
            if(previousLyric!=index||lastLine!=line.Text){
                int nextIndex=NextLyricIndex(lines,index);
                double hold=nextIndex<0?Double.PositiveInfinity:Math.Max(0,lines[nextIndex].Seconds-seconds)*1000;
                bool moving=previousLyric>=0&&NextLyricIndex(lines,previousLyric)==index&&!intro;
                lyrics.SetLines(line.Text,intro?new string[0]:FollowingLyrics(lines,index,VisibleLyricLines(pos)),desk.playing&&desk.p.StudioMotion&&SystemParameters.ClientAreaAnimation,moving,hold);
                lastLine=line.Text;previousLyric=index;
            }
            lyrics.SetProgress(LyricProgress(lines,index,seconds,adjustedDuration));
        }
    }
    void CheckDuplicateWidgets(){
        var original=p.Layout["clock"];bool originalVisible=original.Visible;
        var key=CopyWidget("clock");
        CheckStudio(key!=null&&IsWidgetCopy(key)&&WidgetKind(key)=="clock"&&tiles[key]!=tiles["clock"]&&p.Layout[key]!=original,"Second clock is a real widget with independent state");
        p.Layout[key].Look.Colors["time"]="#FF3344";
        var roundTrip=json.Deserialize<Profile>(json.Serialize(p));
        CheckStudio(roundTrip.Layout[key].Look.Colors["time"]=="#FF3344"&&WidgetColor(original,"time")!="#FF3344","Copy look persists without modifying the original");
        var copy=p.Layout[key];
        RemoveWidgetCopy(key);
        CheckStudio(!tiles.ContainsKey(key)&&!p.Layout.ContainsKey(key)&&p.Layout["clock"].Visible==originalVisible,"Removing a copy keeps the original");
        p.Layout[key]=copy;ReconcileWidgetInstances();
        CheckStudio(tiles.ContainsKey(key)&&replicaReadouts.ContainsKey(key),"Restoring profile state recreates the copy");
        RemoveWidgetCopy(key);
        var music=CopyWidget("music");
        CheckStudio(music!=null&&replicaMusic.ContainsKey(music)&&!ReferenceEquals(tiles[music].Content,tiles["music"].Content),"Duplicate music owns the actual live player view");
        RemoveWidgetCopy(music);
    }
}
