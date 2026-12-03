using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class Desk {
    static readonly string[] MusicLayoutKeys={"classic","compact","cover"};
    StackPanel liveMusicBody,liveMusicHeader,liveMusicMetadata,liveMusicLyrics;
    string appliedMusicLayout,appliedWaveSlot;
    static string MusicLayoutKey(Placement pos){
        var key=pos==null||pos.Look==null?null:pos.Look.PlayerLayout;
        return Array.IndexOf(MusicLayoutKeys,key)>=0?key:"classic";
    }
    static string MusicLayoutCaption(string key){
        return key=="compact"?L("Компактный","Compact"):key=="cover"?L("Большая обложка","Big cover"):L("Классический","Classic");
    }
    static string MusicLayoutHint(string key){
        return key=="compact"?L("Маленькая обложка, кнопки рядом с названием, шкала внизу.","Small cover, controls beside the title, progress at the bottom."):
               key=="cover"?L("Крупная обложка сверху, трек и кнопки по центру.","Large cover on top, track details and controls centered below."):
               L("Обложка рядом с названием, шкала перед кнопками.","Cover beside the title, progress before the controls.");
    }
    static double MusicCoverSize(string key){return key=="compact"?42:key=="cover"?138:60;}
    static void AddMusicLayoutOptions(StackPanel box,Placement draft,Action redraw){
        var panel=new StackPanel{Margin=new Thickness(0,8,0,9)};
        panel.Children.Add(StudioTitle(L("Расположение плеера","Player layout"),15));
        var chooser=new ComboBox{Name="MusicLayoutSelector",SelectedValuePath="Tag",Margin=new Thickness(0,6,0,4)};
        System.Windows.Automation.AutomationProperties.SetName(chooser,L("Расположение плеера","Player layout"));
        foreach(var key in MusicLayoutKeys)chooser.Items.Add(new ComboBoxItem{Tag=key,Content=MusicLayoutCaption(key)});
        chooser.SelectedValue=MusicLayoutKey(draft);panel.Children.Add(chooser);
        var hint=Label(MusicLayoutHint(MusicLayoutKey(draft)),12,StudioMuted);hint.TextWrapping=TextWrapping.Wrap;panel.Children.Add(hint);
        chooser.SelectionChanged+=(sender,args)=>{
            var picked=chooser.SelectedItem as ComboBoxItem;if(picked==null)return;
            draft.Look.PlayerLayout=(string)picked.Tag;hint.Text=MusicLayoutHint(MusicLayoutKey(draft));redraw();
        };
        box.Children.Add(panel);
    }
    static void DetachMusicPart(FrameworkElement element){
        if(element==null)return;
        var panel=element.Parent as Panel;if(panel!=null)panel.Children.Remove(element);
    }
    static void PlaceMusicParts(StackPanel body,string key,FrameworkElement artwork,StackPanel info,
        FrameworkElement player,FrameworkElement timeline,FrameworkElement buttons,FrameworkElement volume,FrameworkElement lyrics,FrameworkElement wave=null,string slot=null){
        foreach(var part in new FrameworkElement[]{artwork,info,player,timeline,buttons,volume,lyrics,wave})DetachMusicPart(part);
        body.Children.Clear();
        bool compact=key=="compact",coverFirst=key=="cover";
        info.HorizontalAlignment=HorizontalAlignment.Stretch;info.VerticalAlignment=VerticalAlignment.Center;
        foreach(var item in info.Children){
            var label=item as TextBlock;
            if(label!=null)label.TextAlignment=coverFirst?TextAlignment.Center:TextAlignment.Left;
        }
        if(info.Children.Count>0 && info.Children[0] is TextBlock)((TextBlock)info.Children[0]).FontSize=compact?17:coverFirst?22:20;
        var sourceText=player as TextBlock;
        if(sourceText!=null)sourceText.TextAlignment=coverFirst?TextAlignment.Center:TextAlignment.Left;
        if(buttons!=null)buttons.HorizontalAlignment=compact?HorizontalAlignment.Left:HorizontalAlignment.Center;
        if(artwork!=null){
            artwork.Width=artwork.Height=MusicCoverSize(key);
            artwork.HorizontalAlignment=coverFirst?HorizontalAlignment.Center:HorizontalAlignment.Left;
            artwork.VerticalAlignment=coverFirst?VerticalAlignment.Top:VerticalAlignment.Center;
            artwork.Margin=coverFirst?new Thickness(0,0,0,8):new Thickness(0,0,compact?9:12,0);
        }
        if(coverFirst){
            if(artwork!=null)body.Children.Add(artwork);
            if(wave!=null&&(slot=="left"||slot=="right")){
                var row=new DockPanel{Name="CoverTrackDetails"};DockPanel.SetDock(wave,slot=="left"?Dock.Left:Dock.Right);row.Children.Add(wave);row.Children.Add(info);body.Children.Add(row);
            }else body.Children.Add(info);
            if(player!=null)body.Children.Add(player);
            if(buttons!=null)body.Children.Add(buttons);
            if(timeline!=null)body.Children.Add(timeline);
            if(volume!=null)body.Children.Add(volume);
        }else{
            var header=new DockPanel{Name="PlayerHeaderRow"};
            if(artwork!=null){DockPanel.SetDock(artwork,Dock.Left);header.Children.Add(artwork);}
            if(wave!=null&&(slot=="left"||slot=="right")){DockPanel.SetDock(wave,slot=="left"?Dock.Left:Dock.Right);header.Children.Add(wave);}
            header.Children.Add(info);body.Children.Add(header);
            if(compact){
                if(player!=null)info.Children.Add(player);
                if(buttons!=null)info.Children.Add(buttons);
                if(volume!=null)body.Children.Add(volume);
                if(timeline!=null)body.Children.Add(timeline);
            }else{
                if(player!=null)body.Children.Add(player);
                if(timeline!=null)body.Children.Add(timeline);
                if(buttons!=null)body.Children.Add(buttons);
                if(volume!=null)body.Children.Add(volume);
            }
        }
        if(wave!=null){
            if(slot=="top")body.Children.Insert(0,wave);
            else if(slot=="track"){int index=timeline==null?-1:body.Children.IndexOf(timeline);body.Children.Insert(index<0?body.Children.Count:index,wave);}
            else if(slot=="controls")body.Children.Add(wave);
        }
        if(lyrics!=null)body.Children.Add(lyrics);
        if(wave!=null&&slot=="bottom")body.Children.Add(wave);
    }
    void ApplyMusicLayout(Placement pos){
        if(liveMusicBody==null)return;
        string key=MusicLayoutKey(pos),slot=MusicWaveSlot(pos);if(appliedMusicLayout==key&&appliedWaveSlot==slot)return;
        DetachMusicPart(liveWave);liveMusicBody.Children.Clear();
        var headerWave=slot!="off"&&slot!="bottom"&&slot!="controls"?liveWave:null;
        PlaceMusicParts(liveMusicHeader,key,cover,liveMusicMetadata,playerName,timeline,transport,volume,null,headerWave,slot);
        liveMusicBody.Children.Add(liveMusicHeader);
        if(slot=="controls")liveMusicBody.Children.Add(liveWave);
        liveMusicBody.Children.Add(liveMusicLyrics);
        if(slot=="bottom")liveMusicBody.Children.Add(liveWave);
        appliedMusicLayout=key;appliedWaveSlot=slot;ApplyMusicControlGap(pos);
    }
    static bool HasMusicControlGap(Placement pos){return pos.Controls&&(pos.Time||pos.TrackBar);}
    const double MaxMusicControlGap=48;
    static double MusicControlGap(Placement pos){
        return LyricSetting(pos.Look==null?6:pos.Look.MusicControlGap,6,0,MaxMusicControlGap);
    }
    static void SetMusicControlMargins(Placement pos,FrameworkElement progress,FrameworkElement buttons){
        string key=MusicLayoutKey(pos);bool both=HasMusicControlGap(pos)&&progress!=null&&buttons!=null;
        double gap=both?MusicControlGap(pos):0;
        var barMargin=new Thickness(0,both&&key=="cover"?0:both&&key=="compact"?gap:5,0,both&&key=="classic"?0:6);
        var buttonMargin=new Thickness(0,both&&key=="classic"?gap:0,0,both&&key=="cover"?gap:0);
        if(progress!=null&&progress.Margin!=barMargin)progress.Margin=barMargin;
        if(buttons!=null&&buttons.Margin!=buttonMargin)buttons.Margin=buttonMargin;
    }
    void ApplyMusicControlGap(Placement pos){SetMusicControlMargins(pos,timeline,transport);}
    double CoverLayoutMinimum(Placement pos){
        bool coverLayout=MusicLayoutKey(pos)=="cover";
        double lyricHeight=lyricRegion!=null&&lyricRegion.Visibility==Visibility.Visible?LyricRegionHeight(pos):0;
        if(!coverLayout&&lyricHeight==0)return 48;
        double height=0;
        double details=(pos.Title?28:0)+(pos.Artist?20:0),artHeight=pos.Art&&cover!=null&&cover.Visibility==Visibility.Visible?MusicCoverSize(MusicLayoutKey(pos)):0;
        height+=coverLayout?details+(artHeight>0?artHeight+8:0):Math.Max(details,artHeight);
        if(pos.Player)height+=18;
        if(pos.Controls)height+=46;if(pos.Time||pos.TrackBar)height+=34;if(pos.Volume)height+=25;
        height=24+height+(HasMusicControlGap(pos)?Math.Max(0,MusicControlGap(pos)-6):0);
        if(liveMusicLyrics!=null)height+=Math.Max(liveMusicLyrics.DesiredSize.Height,lyricHeight==0?0:Math.Max(36,lyricHeight)+23);
        return Math.Max(48,height*(pos.Scale>0?pos.Scale:p.Scale));
    }
    static FrameworkElement MusicTimelinePreview(Placement draft,Brush ink){
        if(!draft.Time&&!draft.TrackBar)return null;
        var row=new Grid{Margin=new Thickness(0,5,0,6)};
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        if(draft.Time){
            var elapsed=Label("0:57",11,ink);elapsed.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(MarkDraftRole(elapsed,"timestamps timeline accent"));
            var end=Label("2:30",11,ink);end.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(end,2);row.Children.Add(MarkDraftRole(end,"timestamps timeline accent"));
        }
        if(draft.TrackBar){
            var progress=new ProgressBar{Minimum=0,Maximum=150,Value=57,Height=5,Foreground=ink,Margin=new Thickness(7,0,7,0),VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(progress,1);row.MinHeight=22;row.Children.Add(progress);
        }
        return row;
    }
    void CheckMusicLayoutPresets(){
        var pos=p.Layout["music"];var original=pos.Look.Copy();var volumeWas=pos.Volume;
        try{
            var legacy=json.Deserialize<Placement>("{}");
            CheckStudio(MusicLayoutKey(legacy)=="classic","Legacy player layout remains classic");
            var editor=new StackPanel();var draft=pos.Draft();int updates=0;
            AddMusicLayoutOptions(editor,draft,()=>updates++);
            var choice=StudioTestChildren(editor).OfType<ComboBox>().Single(x=>x.Name=="MusicLayoutSelector");
            choice.SelectedValue="compact";
            CheckStudio(updates==1&&MusicLayoutKey(draft)=="compact"&&MusicLayoutKey(pos)==MusicLayoutKey(new Placement{Look=original}),"Layout selection updates only draft");
            foreach(string key in MusicLayoutKeys){
                draft.Look.PlayerLayout=key;draft.Art=true;draft.Controls=true;draft.TrackBar=true;draft.Volume=true;
                var visual=(Border)DraftPreview("music",draft,true,true,true);
                var body=(StackPanel)visual.Child;
                CheckStudio(key=="cover"?body.Children[0] is Image||body.Children[0] is Border:body.Children[0] is DockPanel,"Pinned preview layout top "+key);
                CheckStudio(StudioTestChildren(body).OfType<Slider>().Any(),"Pinned preview preserves volume "+key);
                draft.Volume=false;
                CheckStudio(!StudioTestChildren(DraftPreview("music",draft,true,true,true)).OfType<Slider>().Any(),"Pinned preview hides volume "+key);
                pos.Look.PlayerLayout=key;pos.Volume=false;ApplyMusicLayout(pos);UpdatePlayer();
                CheckStudio(volume.Visibility==Visibility.Collapsed&&ReferenceEquals(volumeRow.Parent,volume),"Live volume toggle keeps its owning row "+key);
                pos.Volume=true;UpdatePlayer();
                CheckStudio(volume.Visibility==Visibility.Visible&&ReferenceEquals(volumeRow.Parent,volume),"Live volume reappears "+key);
                CheckStudio(ReferenceEquals(transport.Parent,key=="compact"?liveMusicMetadata:liveMusicHeader),"Transport layout "+key);
                CheckStudio(key=="cover"?ReferenceEquals(liveMusicHeader.Children[0],cover):ReferenceEquals(((DockPanel)liveMusicHeader.Children[0]).Children[0],cover),"Live cover location "+key);
            }
            CheckStudio(MusicLayoutKey(json.Deserialize<Placement>(json.Serialize(pos.Draft())))=="cover","Player layout survives serialization");
        }finally{pos.Look=original;pos.Volume=volumeWas;ApplyMusicLayout(pos);UpdatePlayer();}
    }
}
