using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

public partial class Desk {
    static readonly string[] MusicLayoutKeys={"classic","compact","cover","mini","wide","triptych"};
    static readonly string[] MusicSourcePositions={"default","beside-title","beside-artist","under-details","under-wave"};
    StackPanel liveMusicBody,liveMusicHeader,liveMusicMetadata,liveMusicLyrics;
    string appliedMusicLayout,appliedWaveSlot,appliedVolumeDock,appliedSourcePosition;
    static string MusicLayoutKey(Placement pos){
        var key=pos==null||pos.Look==null?null:pos.Look.PlayerLayout;
        return Array.IndexOf(MusicLayoutKeys,key)>=0?key:"classic";
    }
    static string MusicLayoutCaption(string key){
        return key=="triptych"?L("Музыкальный триптих","Music triptych"):key=="mini"?L("Мини-плеер","Mini player"):key=="wide"?L("Широкая панель","Wide toolbar"):
               key=="compact"?L("Компактный","Compact"):key=="cover"?L("Большая обложка","Big cover"):L("Классический","Classic");
    }
    static string MusicLayoutHint(string key){
        if(key=="triptych")return L("Прозрачный плеер с обложкой, датой и часами.","Transparent player with cover art, date and clock.");
        return key=="mini"?L("Наведите на название или выберите кнопку клавишей Tab. Кнопки появятся, не двигая виджет.","Hover over the title or tab to a playback button. Controls appear without moving the widget."):
               key=="wide"?L("Обложка и название слева, кнопки справа. Для широкого виджета.","Cover and title on the left, playback controls on the right. Best for wider widgets."):
               key=="compact"?L("Маленькая обложка, кнопки рядом с названием, шкала внизу.","Small cover, controls beside the title, progress at the bottom."):
               key=="cover"?L("Крупная обложка сверху, трек и кнопки по центру.","Large cover on top, track details and controls centered below."):
               L("Обложка рядом с названием, шкала перед кнопками.","Cover beside the title, progress before the controls.");
    }
    static double MusicCoverSize(string key){return key=="mini"?42:key=="wide"?46:key=="compact"?42:key=="cover"?138:key=="triptych"?76:60;}
    static string MusicSourcePosition(Placement pos){
        var value=pos==null||pos.Look==null?null:pos.Look.MusicSourcePosition;
        return Array.IndexOf(MusicSourcePositions,value)>=0?value:"default";
    }
    static string EffectiveMusicSourcePosition(Placement pos,string waveSlot){
        string key=MusicSourcePosition(pos);
        return (key=="beside-title"&&!pos.Title||key=="beside-artist"&&!pos.Artist||key=="under-wave"&&waveSlot=="off")?"default":key;
    }
    static string MusicSourceCaption(string key){
        return key=="beside-title"?L("Справа от названия трека","Right of the track title"):
            key=="beside-artist"?L("Справа от исполнителя","Right of the artist"):
            key=="under-details"?L("Под данными трека","Below track details"):
            key=="under-wave"?L("Под волной","Below the visualizer"):L("По умолчанию для макета","Layout default");
    }
    static void AddMusicSourceOptions(StackPanel panel,Placement draft,Action redraw){
        string caption=L("Название приложения-плеера","Player app name");
        panel.Children.Add(Label(caption,12,StudioText));
        var choice=new ComboBox{Name="MusicSourcePositionSelector",SelectedValuePath="Tag",Margin=new Thickness(0,4,0,3)};
        System.Windows.Automation.AutomationProperties.SetName(choice,caption);
        foreach(var key in MusicSourcePositions)choice.Items.Add(new ComboBoxItem{Tag=key,Content=MusicSourceCaption(key)});
        choice.SelectedValue=MusicSourcePosition(draft);panel.Children.Add(choice);
        choice.SelectionChanged+=(sender,args)=>{
            var selected=choice.SelectedItem as ComboBoxItem;var key=selected==null?null:selected.Tag as string;if(key==null)return;
            draft.Look.MusicSourcePosition=key;redraw();
        };
    }
    static CheckBox AddMusicLayoutOptions(StackPanel box,Placement draft,Action redraw){
        var panel=new StackPanel{Margin=new Thickness(0,8,0,9)};
        panel.Children.Add(StudioTitle(L("Расположение плеера","Player layout"),15));
        var chooser=new ComboBox{Name="MusicLayoutSelector",SelectedValuePath="Tag",Margin=new Thickness(0,6,0,4)};
        System.Windows.Automation.AutomationProperties.SetName(chooser,L("Расположение плеера","Player layout"));
        foreach(var key in MusicLayoutKeys)chooser.Items.Add(new ComboBoxItem{Tag=key,Content=MusicLayoutCaption(key)});
        chooser.SelectedValue=MusicLayoutKey(draft);panel.Children.Add(chooser);
        var hint=Label(MusicLayoutHint(MusicLayoutKey(draft)),12,StudioMuted);hint.TextWrapping=TextWrapping.Wrap;panel.Children.Add(hint);
        var fit=Option(panel,L("Подогнать окно под мини-плеер при сохранении","Fit the window to Mini player when saving"),false);
        fit.Name="MusicFitMiniWindow";
        fit.Visibility=ShowIf(MusicLayoutKey(draft)=="mini");
        chooser.SelectionChanged+=(sender,args)=>{
            var picked=chooser.SelectedItem as ComboBoxItem;if(picked==null)return;
            draft.Look.PlayerLayout=(string)picked.Tag;hint.Text=MusicLayoutHint(MusicLayoutKey(draft));
            fit.Visibility=ShowIf(MusicLayoutKey(draft)=="mini");if(fit.Visibility!=Visibility.Visible)fit.IsChecked=false;
            redraw();
        };
        AddMusicSourceOptions(panel,draft,redraw);box.Children.Add(panel);return fit;
    }
    static Size MusicMiniWindowSize(Placement pos){
        double height=72;
        if(pos.Time||pos.TrackBar)height+=25;
        if(pos.Volume&&!(pos.Controls&&IsInlineMusicVolume(pos)))height+=21;
        if(pos.StudioLyrics)height+=48;
        return new Size(268,height);
    }
    void FitMusicMiniWindow(string widgetId,Placement pos){
        if(MusicLayoutKey(pos)!="mini")return;
        var size=MusicMiniWindowSize(pos);Window window;
        if(tiles.TryGetValue(widgetId,out window)){
            size.Width=Math.Max(size.Width,window.MinWidth);
            size.Height=Math.Max(size.Height,window.MinHeight);
            window.SizeToContent=SizeToContent.Manual;window.Width=size.Width;window.Height=size.Height;
        }
        pos.Width=size.Width;pos.Height=size.Height;
        var origin=LimitTilePosition(RealLayoutBounds(),size,new Point(pos.X,pos.Y));pos.X=origin.X;pos.Y=origin.Y;
        if(window!=null){window.Left=origin.X;window.Top=origin.Y;}
    }
    static void CopyMusicAppearance(Placement source,Placement target){
        var current=target.Look??new WidgetLook();
        var copy=(source.Look??new WidgetLook()).Copy();
        copy.LyricOffsetMs=current.LyricOffsetMs;
        copy.WaveAudioReactive=current.WaveAudioReactive;
        target.Look=copy;
        target.Theme=source.Theme;
        target.Material=source.Material;target.FollowsLibrarySurface=source.FollowsLibrarySurface;
        target.MaterialOpacity=source.MaterialOpacity;target.MaterialRadius=source.MaterialRadius;
        target.StudioMusicArt=source.StudioMusicArt;
        target.StudioMusicGlow=source.StudioMusicGlow;target.StudioMusicLight=source.StudioMusicLight;
    }
    void AddMusicAppearanceCopy(StackPanel box,string from,Placement draft){
        var targets=WidgetInstances("music").Where(id=>id!=from&&p.Layout.ContainsKey(id)).ToArray();
        if(targets.Length==0){
            var noTarget=Label(L("Чтобы скопировать стиль, добавьте ещё один виджет музыки в библиотеке.","Add another music widget in the library to copy a style to it."),11,StudioMuted);
            noTarget.TextWrapping=TextWrapping.Wrap;box.Children.Add(noTarget);return;
        }
        var target=new ComboBox{Name="MusicStyleTarget",SelectedValuePath="Tag",Margin=new Thickness(0,7,0,4)};
        System.Windows.Automation.AutomationProperties.SetName(target,L("Музыкальный виджет для копирования","Music widget to copy to"));
        foreach(var id in targets)target.Items.Add(new ComboBoxItem{Tag=id,Content=DisplayName(id)});
        target.SelectedIndex=0;box.Children.Add(target);
        var note=Label("",11,StudioMuted);note.TextWrapping=TextWrapping.Wrap;
        var copy=StudioButton(L("Копировать стиль в этот виджет","Copy style to this widget"),()=>{
            string id=target.SelectedValue as string;Placement to;
            if(id==null||id==from||!p.Layout.TryGetValue(id,out to))return;
            CopyMusicAppearance(draft,to);ApplyTheme();ShowTrack(true);Save();
            note.Text=L("Стиль скопирован. Положение и синхронизация текста не изменились.","Style copied. Position and lyric timing are unchanged.");
        });
        copy.Name="CopyMusicWidgetStyle";box.Children.Add(copy);box.Children.Add(note);
    }
    static void DetachMusicPart(FrameworkElement element){
        if(element==null)return;
        var panel=element.Parent as Panel;if(panel!=null)panel.Children.Remove(element);
    }
    static bool HasInteractiveMusicButtons(FrameworkElement buttons){
        var group=buttons as Panel;
        if(buttons is InlineMusicControls){var inline=(InlineMusicControls)buttons;return HasInteractiveMusicButtons(inline.Buttons)||HasInteractiveMusicButtons(inline.Volume);}
        return group==null?buttons!=null&&buttons.Focusable:group.Children.OfType<FrameworkElement>()
            .Any(b=>b.Visibility==Visibility.Visible&&(b is Button&&b.Focusable||b is Slider&&b.Focusable||b is Panel&&HasInteractiveMusicButtons(b)));
    }
    static void SetMiniControls(FrameworkElement details,FrameworkElement buttons,bool reveal){
        if(buttons==null)return;
        details.Opacity=reveal?0:1;buttons.Opacity=reveal?1:0;
        details.IsHitTestVisible=!reveal;buttons.IsHitTestVisible=reveal&&HasInteractiveMusicButtons(buttons);
    }
    static void RefreshMiniPlayerState(FrameworkElement buttons){
        var inline=buttons==null?null:buttons.Parent as InlineMusicControls;
        if(inline!=null)buttons=inline;
        var panel=buttons==null?null:buttons.Parent as Grid;
        if(panel==null||panel.Name!="MiniMusicDetails"||panel.Children.Count==0)return;
        var header=panel.Parent as DockPanel;
        bool hovering=panel.IsMouseOver||(header!=null&&header.IsMouseOver);
        SetMiniControls((FrameworkElement)panel.Children[0],buttons,buttons.Visibility==Visibility.Visible&&(hovering||panel.IsKeyboardFocusWithin));
    }
    static Grid MiniMusicDetails(StackPanel info,FrameworkElement buttons){
        var panel=new Grid{Name="MiniMusicDetails",MinHeight=42,Background=Brushes.Transparent};
        panel.Children.Add(info);
        if(buttons!=null){
            buttons.HorizontalAlignment=buttons is InlineMusicControls?HorizontalAlignment.Stretch:HorizontalAlignment.Center;buttons.VerticalAlignment=VerticalAlignment.Center;
            panel.Children.Add(buttons);
            Action update=()=>RefreshMiniPlayerState(buttons);
            panel.MouseEnter+=(s,e)=>update();panel.MouseLeave+=(s,e)=>update();
            panel.IsKeyboardFocusWithinChanged+=(s,e)=>update();

            update();
        }
        return panel;
    }
    sealed class InlineMusicControls : Panel {
        public readonly FrameworkElement Buttons,Volume;
        readonly bool left;
        bool wrapped;
        const double Gap=6,VolumeWidth=82,MinInlineWidth=63;
        public InlineMusicControls(FrameworkElement buttons,FrameworkElement volume,bool onLeft){
            Name="MusicInlineControls";Buttons=buttons;Volume=volume;left=onLeft;ClipToBounds=true;
            buttons.HorizontalAlignment=HorizontalAlignment.Center;volume.HorizontalAlignment=HorizontalAlignment.Stretch;
            Children.Add(buttons);Children.Add(volume);
        }
        protected override Size MeasureOverride(Size area){
            Buttons.Measure(area);
            double remaining=area.Width-Buttons.DesiredSize.Width-Gap;
            // Keep a useful slider when a narrow layout also contains cover art or waves.
            wrapped=Volume.Visibility!=Visibility.Collapsed&&remaining<MinInlineWidth;
            if(wrapped){
                Volume.Measure(new Size(Math.Min(VolumeWidth,area.Width),area.Height));
                return new Size(Math.Max(Buttons.DesiredSize.Width,Volume.DesiredSize.Width),Buttons.DesiredSize.Height+Volume.DesiredSize.Height);
            }
            double available=Math.Max(0,Math.Min(VolumeWidth,remaining));
            Volume.Measure(new Size(available,area.Height));
            double width=Buttons.DesiredSize.Width+Volume.DesiredSize.Width+(Volume.DesiredSize.Width>0?Gap:0);
            return new Size(width,Math.Max(Buttons.DesiredSize.Height,Volume.DesiredSize.Height));
        }
        protected override Size ArrangeOverride(Size area){
            double buttonWidth=Math.Min(area.Width,Buttons.DesiredSize.Width);
            if(wrapped){
                var height=Math.Min(area.Height,Buttons.DesiredSize.Height);
                var width=Math.Min(area.Width,Volume.DesiredSize.Width);
                Buttons.Arrange(new Rect((area.Width-buttonWidth)/2,0,buttonWidth,height));
                Volume.Arrange(new Rect(left?0:area.Width-width,height,width,area.Height-height));
                return area;
            }
            double volumeWidth=Math.Min(Math.Max(0,area.Width-buttonWidth-Gap),Volume.DesiredSize.Width);
            double gap=volumeWidth>0?Gap:0;
            double buttonX=(area.Width-buttonWidth)/2;
            if(left)buttonX=Math.Max(buttonX,volumeWidth+gap);
            else buttonX=Math.Min(buttonX,area.Width-buttonWidth-volumeWidth-gap);
            // Center the actual controls, not two stretched boxes whose content hugs the top.
            double controlsHeight=Math.Min(area.Height,Buttons.DesiredSize.Height);
            double sliderHeight=Math.Min(area.Height,Volume.DesiredSize.Height);
            Buttons.Arrange(new Rect(buttonX,(area.Height-controlsHeight)/2,buttonWidth,controlsHeight));
            double volumeX=left?buttonX-volumeWidth-gap:buttonX+buttonWidth+gap;
            Volume.Arrange(new Rect(volumeX,(area.Height-sliderHeight)/2,volumeWidth,sliderHeight));
            return area;
        }
    }
    static void RestoreMusicSourceAnchor(StackPanel info){
        var lane=info.Children.OfType<DockPanel>().FirstOrDefault(x=>x.Name=="MusicSourceBeside");
        if(lane==null)return;
        var anchor=lane.Children.OfType<TextBlock>().LastOrDefault();
        int at=info.Children.IndexOf(lane);
        if(anchor!=null)lane.Children.Remove(anchor);
        info.Children.Remove(lane);
        if(anchor!=null)info.Children.Insert(at,anchor);
    }
    static bool PlaceMusicSourceBeside(StackPanel info,FrameworkElement source,int index){
        if(index<0||index>=info.Children.Count||!(info.Children[index] is TextBlock))return false;
        var anchor=(TextBlock)info.Children[index];info.Children.RemoveAt(index);
        var lane=new DockPanel{Name="MusicSourceBeside"};
        source.Margin=new Thickness(6,0,0,0);source.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(source,Dock.Right);lane.Children.Add(source);
        anchor.TextAlignment=TextAlignment.Left;
        lane.Children.Add(anchor);info.Children.Insert(index,lane);return true;
    }
    static FrameworkElement MusicWaveAndSource(FrameworkElement wave,FrameworkElement source){
        var pair=new StackPanel{Name="MusicSourceUnderWave"};
        pair.Children.Add(wave);
        source.Margin=new Thickness(0,2,0,2);source.HorizontalAlignment=HorizontalAlignment.Center;source.VerticalAlignment=VerticalAlignment.Center;pair.Children.Add(source);
        return pair;
    }
    static void PlaceMusicParts(StackPanel body,string key,FrameworkElement artwork,StackPanel info,
        FrameworkElement player,FrameworkElement timeline,FrameworkElement buttons,FrameworkElement volume,FrameworkElement lyrics,FrameworkElement wave=null,string slot=null,string inlineVolume=null,string sourcePosition="default",Desk hudDesk=null,Placement hudPos=null,bool hudPreview=false){
        foreach(var part in new FrameworkElement[]{artwork,info,player,timeline,buttons,volume,lyrics,wave})DetachMusicPart(part);
        RestoreMusicSourceAnchor(info);
        foreach(var oldInline in info.Children.OfType<InlineMusicControls>().ToArray())info.Children.Remove(oldInline);
        body.Children.Clear();
        if(buttons!=null&&volume!=null&&(inlineVolume=="inline-left"||inlineVolume=="inline-right")){
            buttons=new InlineMusicControls(buttons,volume,inlineVolume=="inline-left");volume=null;
        }
        bool compact=key=="compact",coverFirst=key=="cover",mini=key=="mini",wide=key=="wide";
        info.HorizontalAlignment=HorizontalAlignment.Stretch;info.VerticalAlignment=VerticalAlignment.Center;
        info.Opacity=1;info.IsHitTestVisible=true;
        if(buttons!=null){buttons.Opacity=1;buttons.IsHitTestVisible=HasInteractiveMusicButtons(buttons);buttons.VerticalAlignment=VerticalAlignment.Center;}
        foreach(var item in info.Children){
            var label=item as TextBlock;
            if(label!=null){
                label.TextAlignment=coverFirst?TextAlignment.Center:TextAlignment.Left;
            }
        }
        if(info.Children.Count>0 && info.Children[0] is TextBlock)((TextBlock)info.Children[0]).FontSize=mini?15:compact||wide?17:coverFirst?22:20;
        var sourceText=player as TextBlock;
        if(sourceText!=null){
            sourceText.TextAlignment=coverFirst?TextAlignment.Center:TextAlignment.Left;
            sourceText.Margin=new Thickness(0,2,0,2);
            sourceText.HorizontalAlignment=HorizontalAlignment.Stretch;sourceText.VerticalAlignment=VerticalAlignment.Stretch;
        }
        if(player!=null){
            if(sourcePosition=="under-wave"&&wave!=null){wave=MusicWaveAndSource(wave,player);player=null;}
            else if(sourcePosition=="under-details"){info.Children.Add(player);player=null;}
            else if(sourcePosition=="beside-title"&&PlaceMusicSourceBeside(info,player,0)||sourcePosition=="beside-artist"&&PlaceMusicSourceBeside(info,player,1))player=null;
        }
        if(buttons!=null)buttons.HorizontalAlignment=buttons is InlineMusicControls&&!wide?HorizontalAlignment.Stretch:compact?HorizontalAlignment.Left:HorizontalAlignment.Center;
        if(artwork!=null){
            artwork.Width=artwork.Height=MusicCoverSize(key);
            artwork.HorizontalAlignment=coverFirst?HorizontalAlignment.Center:HorizontalAlignment.Left;
            artwork.VerticalAlignment=coverFirst?VerticalAlignment.Top:VerticalAlignment.Center;
            artwork.Margin=coverFirst?new Thickness(0,0,0,8):new Thickness(0,0,compact||mini||wide?9:12,0);
        }
        if(key=="triptych"&&hudDesk!=null&&hudPos!=null){
            body.Children.Add(new TriptychHud(hudDesk,hudPos,hudPreview,artwork,info,player,timeline,buttons,volume,lyrics,wave,slot));
            return;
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
            if(wide&&buttons!=null&&!(buttons is InlineMusicControls)){DockPanel.SetDock(buttons,Dock.Right);header.Children.Add(buttons);}
            if(mini){
                if(player!=null)info.Children.Add(player);
                header.Background=Brushes.Transparent;header.Children.Add(MiniMusicDetails(info,buttons));
                header.MouseEnter+=(s,e)=>RefreshMiniPlayerState(buttons);header.MouseLeave+=(s,e)=>RefreshMiniPlayerState(buttons);
            }else header.Children.Add(info);
            body.Children.Add(header);
            if(compact){
                if(player!=null)info.Children.Add(player);
                if(buttons!=null)info.Children.Add(buttons);
                if(volume!=null)body.Children.Add(volume);
                if(timeline!=null)body.Children.Add(timeline);
            }else{
                if(player!=null&&!mini)body.Children.Add(player);
                if(timeline!=null)body.Children.Add(timeline);
                if(buttons!=null&&!mini&&(!wide||buttons is InlineMusicControls))body.Children.Add(buttons);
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
        string key=MusicLayoutKey(pos),slot=MusicWaveSlot(pos);
        string dock=IsInlineMusicVolume(pos)&&pos.Controls&&pos.Volume?VolumeAlignmentKey(pos):null;
        string sourcePosition=EffectiveMusicSourcePosition(pos,slot);
        if(appliedMusicLayout==key&&appliedWaveSlot==slot&&appliedVolumeDock==dock&&appliedSourcePosition==sourcePosition)return;
        DetachMusicPart(liveWave);DetachMusicPart(playerName);liveMusicBody.Children.Clear();
        var headerWave=slot!="off"&&slot!="bottom"&&slot!="controls"?liveWave:null;
        bool sourceOutside=sourcePosition=="under-wave"&&(slot=="controls"||slot=="bottom");
        PlaceMusicParts(liveMusicHeader,key,cover,liveMusicMetadata,sourceOutside?null:playerName,timeline,transport,volume,null,headerWave,slot,dock,sourcePosition,this,pos);
        liveMusicBody.Children.Add(liveMusicHeader);
        if(slot=="controls")liveMusicBody.Children.Add(sourceOutside?MusicWaveAndSource(liveWave,playerName):liveWave);
        liveMusicBody.Children.Add(liveMusicLyrics);
        if(slot=="bottom")liveMusicBody.Children.Add(sourceOutside?MusicWaveAndSource(liveWave,playerName):liveWave);
        appliedMusicLayout=key;appliedWaveSlot=slot;appliedVolumeDock=dock;appliedSourcePosition=sourcePosition;ApplyMusicControlGap(pos);
    }
    static bool HasMusicControlGap(Placement pos){return pos.Controls&&(pos.Time||pos.TrackBar);}
    const double MaxMusicControlGap=48;
    static double MusicControlGap(Placement pos){
        return LyricSetting(pos.Look==null?6:pos.Look.MusicControlGap,6,0,MaxMusicControlGap);
    }
    static void SetMusicControlMargins(Placement pos,FrameworkElement progress,FrameworkElement buttons){
        string key=MusicLayoutKey(pos);bool both=HasMusicControlGap(pos)&&progress!=null&&buttons!=null;
        double gap=both?MusicControlGap(pos):0;
        var barMargin=new Thickness(0,both&&key=="cover"?0:both&&(key=="compact"||key=="mini"||key=="wide")?gap:5,0,both&&key=="classic"?0:6);
        var buttonMargin=new Thickness(0,both&&key=="classic"?gap:0,0,both&&key=="cover"?gap:0);
        if(progress!=null&&progress.Margin!=barMargin)progress.Margin=barMargin;
        var inline=buttons==null?null:buttons.Parent as InlineMusicControls;
        if(inline!=null){
            if(inline.Margin!=buttonMargin)inline.Margin=buttonMargin;
            buttonMargin=new Thickness();
        }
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
        if(pos.Controls)height+=46;if(pos.Time||pos.TrackBar)height+=34;if(pos.Volume&&!(pos.Controls&&IsInlineMusicVolume(pos)))height+=25;
        height=24+height+(HasMusicControlGap(pos)?Math.Max(0,MusicControlGap(pos)-6):0);
        if(liveMusicLyrics!=null)height+=Math.Max(liveMusicLyrics.DesiredSize.Height,lyricHeight==0?0:Math.Max(36,lyricHeight)+(ShowMusicLyricsDivider(pos)?23:3));
        return Math.Max(48,height*(pos.Scale>0?pos.Scale:p.Scale));
    }
    // Keep progress appearance independent of slider chrome and shared by live widgets and previews.
    const string MusicTimelineBackground="#68717D";
    const string MusicTimelineXamlNs="http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    const string MusicTimelineProgressMarkup="<ControlTemplate TargetType='ProgressBar'><Grid Name='PART_Track' ClipToBounds='True'>"+
        "<Border Name='MusicTimelineRemainder' Background='{TemplateBinding Background}' CornerRadius='3'/>"+
        "<Border Name='PART_Indicator' HorizontalAlignment='Left' Background='{TemplateBinding Foreground}' CornerRadius='3'/></Grid></ControlTemplate>";
    static readonly Lazy<ControlTemplate> musicProgressTemplate=new Lazy<ControlTemplate>(()=>
        (ControlTemplate)XamlReader.Parse(MusicTimelineProgressMarkup.Replace("<ControlTemplate ","<ControlTemplate xmlns='"+MusicTimelineXamlNs+"' ")));
    static readonly Lazy<ControlTemplate> musicSeekTemplate=new Lazy<ControlTemplate>(()=>
        (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='"+MusicTimelineXamlNs+"' TargetType='Slider'><Grid Background='Transparent'>"+
            "<ProgressBar IsHitTestVisible='False' Height='5' VerticalAlignment='Center' Background='{TemplateBinding Background}' Foreground='{TemplateBinding Foreground}' "+
            "Minimum='{TemplateBinding Minimum}' Maximum='{TemplateBinding Maximum}' Value='{TemplateBinding Value}'><ProgressBar.Template>"+
            MusicTimelineProgressMarkup+"</ProgressBar.Template></ProgressBar>"+
            "<Border Name='KeyboardCue' Visibility='Collapsed' CornerRadius='4' BorderThickness='1' BorderBrush='{TemplateBinding Foreground}' Opacity='.6' IsHitTestVisible='False'/>"+
            "</Grid><ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='KeyboardCue' Property='Visibility' Value='Visible'/></Trigger>"+
            "</ControlTemplate.Triggers></ControlTemplate>"));
    sealed class MusicSeekBar : Slider {
        public Func<Action<double>> PositionCommit;
        Action<double> dragCommit;
        public bool Scrubbing {get{return dragCommit!=null&&IsMouseCaptured;}}
        public MusicSeekBar(){
            Minimum=0;Maximum=1;SmallChange=.025;LargeChange=.1;Height=22;
            VerticalAlignment=VerticalAlignment.Center;Background=ColorBrush(MusicTimelineBackground);
            Template=musicSeekTemplate.Value;
            System.Windows.Automation.AutomationProperties.SetName(this,L("Позиция в треке","Track position"));
        }
        void SeekToPointer(MouseEventArgs e){Value=Bound(e.GetPosition(this).X/Math.Max(1,ActualWidth),0,1);}
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e){
            var action=PositionCommit==null?null:PositionCommit();
            if(IsEnabled&&action!=null&&CaptureMouse()){dragCommit=action;Focus();SeekToPointer(e);}
            e.Handled=true;
        }
        protected override void OnPreviewMouseMove(MouseEventArgs e){
            if(!Scrubbing)return;
            SeekToPointer(e);e.Handled=true;
        }
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e){
            if(!Scrubbing)return;
            SeekToPointer(e);
            var action=dragCommit;double value=Value;
            ReleaseMouseCapture();e.Handled=true;
            action(value);
        }
        protected override void OnLostMouseCapture(MouseEventArgs e){dragCommit=null;base.OnLostMouseCapture(e);}
        public bool SeekByKey(Key key){
            double value;
            switch(key){
                case Key.Left:case Key.Down:value=Value-SmallChange;break;
                case Key.Right:case Key.Up:value=Value+SmallChange;break;
                case Key.PageDown:value=Value-LargeChange;break;
                case Key.PageUp:value=Value+LargeChange;break;
                case Key.Home:value=Minimum;break;
                case Key.End:value=Maximum;break;
                default:return false;
            }
            var action=PositionCommit==null?null:PositionCommit();
            if(IsEnabled&&action!=null){Value=Bound(value,Minimum,Maximum);action(Value);}
            return true;
        }
        protected override void OnPreviewKeyDown(KeyEventArgs e){
            if(SeekByKey(e.Key))e.Handled=true;else base.OnPreviewKeyDown(e);
        }
    }
    const double MusicTimestampGap=5;
    static void ApplyMusicTimelineMetrics(Grid row,TextBlock elapsed,FrameworkElement bar,TextBlock end,bool showTime,bool showBar){
        row.Visibility=ShowIf(showTime||showBar);
        // The labels hug the inside edges of reserved columns so the bar stays steady as digits change.
        row.ColumnDefinitions[0].MinWidth=row.ColumnDefinitions[2].MinWidth=showTime&&showBar?32:0;
        var left=showBar?HorizontalAlignment.Right:HorizontalAlignment.Left;
        var right=showBar?HorizontalAlignment.Left:HorizontalAlignment.Right;
        if(elapsed!=null){elapsed.HorizontalAlignment=left;elapsed.VerticalAlignment=VerticalAlignment.Center;elapsed.Visibility=ShowIf(showTime);}
        if(end!=null){end.HorizontalAlignment=right;end.VerticalAlignment=VerticalAlignment.Center;end.Visibility=ShowIf(showTime);}
        if(bar!=null){bar.Margin=new Thickness(showTime?MusicTimestampGap:0,0,showTime?MusicTimestampGap:0,0);bar.VerticalAlignment=VerticalAlignment.Center;bar.Visibility=ShowIf(showBar);}
    }
    static FrameworkElement MusicTimelinePreview(Placement draft,Brush ink){
        if(!draft.Time&&!draft.TrackBar)return null;
        var row=new Grid{Margin=new Thickness(0,5,0,6)};
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var elapsed=Label("0:57",11,ink);row.Children.Add(MarkDraftRole(elapsed,"timestamps timeline accent"));
        var end=Label("2:30",11,ink);Grid.SetColumn(end,2);row.Children.Add(MarkDraftRole(end,"timestamps timeline accent"));
        var progress=new ProgressBar{Minimum=0,Maximum=150,Value=57,Height=5,Foreground=ink,Background=ColorBrush(MusicTimelineBackground),Template=musicProgressTemplate.Value};
        Grid.SetColumn(progress,1);row.MinHeight=draft.TrackBar?22:0;row.Children.Add(progress);
        ApplyMusicTimelineMetrics(row,elapsed,progress,end,draft.Time,draft.TrackBar);return row;
    }
    void CheckMusicInlineVolume(Placement pos,Placement draft){
        string original=pos.Look.VolumeAlignment,layout=pos.Look.PlayerLayout;
        bool originalVolume=pos.Volume,originalControls=pos.Controls;
        try{
            pos.Volume=pos.Controls=draft.Volume=draft.Controls=true;
            pos.Look.PlayerLayout=draft.Look.PlayerLayout="classic";draft.StudioLyrics=true;
            foreach(string side in new[]{"inline-left","inline-right"}){
                draft.Look.VolumeAlignment=pos.Look.VolumeAlignment=side;
                draft.Look.Parts["lyrics-divider"]=false;
                var visual=DraftPreview("music",draft,true,true,true);
                var cluster=StudioTestChildren(visual).OfType<InlineMusicControls>().Single();
                cluster.Measure(new Size(330,80));cluster.Arrange(new Rect(0,0,330,cluster.DesiredSize.Height));
                var buttonOffset=System.Windows.Media.VisualTreeHelper.GetOffset(cluster.Buttons);
                var volumeOffset=System.Windows.Media.VisualTreeHelper.GetOffset(cluster.Volume);
                CheckStudio(side=="inline-left"?volumeOffset.X<buttonOffset.X:volumeOffset.X>buttonOffset.X,"Compact preview volume is placed on the selected side of transport: "+side);
                var previewVolume=StudioTestChildren(cluster.Volume).OfType<Slider>().Single();
                CheckStudio(previewVolume.Width<CompactVolumeWidth,"Inline volume preview remains compact");
                double controlsCenter=buttonOffset.Y+cluster.Buttons.ActualHeight*.5;
                double volumeCenter=volumeOffset.Y+cluster.Volume.ActualHeight*.5;
                CheckStudio(Math.Abs(controlsCenter-volumeCenter)<=1.1,"Compact volume shares the transport centerline: "+side);
                cluster.Measure(new Size(135,130));cluster.Arrange(new Rect(0,0,135,cluster.DesiredSize.Height));
                CheckStudio(System.Windows.Media.VisualTreeHelper.GetOffset(cluster.Volume).Y>System.Windows.Media.VisualTreeHelper.GetOffset(cluster.Buttons).Y,
                    "Compact volume remains accessible on narrow widgets");
                CheckStudio(StudioTestChildren(visual).OfType<Border>().Single(x=>x.Name=="MusicLyricsDividerLine").Visibility==Visibility.Collapsed,
                    "Preview honors the hidden music divider");
                ApplyMusicLayout(pos);ApplyVolumeAppearance(pos,Brushes.White);UpdatePlayer();
                CheckStudio(transport.Parent is InlineMusicControls&&ReferenceEquals(volume.Parent,transport.Parent)&&volumeSlider.Width<CompactVolumeWidth,
                    "Live volume uses the existing controls inside the same row: "+side);
                var restored=json.Deserialize<Placement>(json.Serialize(draft.Draft()));
                CheckStudio(VolumeAlignmentKey(restored)==side&&!ShowMusicLyricsDivider(restored),"Inline volume and divider preference are saved independently");
            }
            pos.Look.Parts["lyrics-divider"]=false;RefreshMusicResizeGrips(pos);
            CheckStudio(musicHeaderSizer.Visibility==Visibility.Collapsed&&studioLyricsPanel.Margin.Top==0,
                "Hiding the divider removes its row and puts lyrics closer to transport");
            pos.Controls=false;ApplyMusicLayout(pos);ApplyVolumeAppearance(pos,Brushes.White);UpdatePlayer();
            CheckStudio(!(volume.Parent is InlineMusicControls)&&volumeSlider.Width==CompactVolumeWidth,
                "Volume remains accessible when playback buttons are hidden");
        }finally{
            pos.Volume=originalVolume;pos.Controls=originalControls;
            pos.Look.VolumeAlignment=original;pos.Look.PlayerLayout=layout;
            ApplyMusicLayout(pos);ApplyVolumeAppearance(pos,Brushes.White);UpdatePlayer();
        }
    }
    void CheckTransportHitTargets(){
        foreach(string style in transportStyles){
            var row=new StackPanel{Orientation=Orientation.Horizontal};
            foreach(string glyph in new[]{prevGeometry,playGeometry,nextGeometry}){
                bool primary=glyph==playGeometry;
                var button=new Button();
                Symbol(button,"Test",glyph,primary,style,Brushes.White,new Placement());
                row.Children.Add(button);
                button.ApplyTemplate();
            }
            row.Measure(new Size(160,48));row.Arrange(new Rect(0,0,160,48));row.UpdateLayout();
            foreach(Button button in row.Children){
                var disc=button.Template.FindName("clickDisc",button) as System.Windows.Shapes.Ellipse;
                var brush=disc==null?null:disc.Fill as SolidColorBrush;
                CheckStudio(disc!=null&&brush!=null&&brush.Color.A==1&&disc.ActualWidth==button.Width&&disc.ActualHeight==button.Height,
                    "Each transport style has a full nearly invisible circular hit target: "+style);
                var edge=new Point(disc.ActualWidth*.5,3);
                CheckStudio(VisualTreeHelper.HitTest(disc,edge)!=null&&VisualTreeHelper.HitTest(disc,new Point(1,1))==null,
                    "The circle accepts clicks away from the icon but not outside its shape: "+style);
                var rowPoint=button.TranslatePoint(edge,row);
                // This fixture is arranged off-screen and not attached to an HWND.
                // Use its rendered visual tree (InputHitTest requires effective IsVisible).
                var visualHit=VisualTreeHelper.HitTest(row,rowPoint);
                var hit=visualHit==null?null:visualHit.VisualHit;
                while(hit!=null&&!ReferenceEquals(hit,button))hit=VisualTreeHelper.GetParent(hit);
                CheckStudio(ReferenceEquals(hit,button),"The point outside the glyph routes to the correct playback button: "+style);
            }
        }
    }
    static void CheckMusicTimestampGeometry(Grid row,TextBlock left,FrameworkElement bar,TextBlock right,string name){
        row.Measure(new Size(450,90));row.Arrange(new Rect(0,0,450,row.DesiredSize.Height));
        var leftEdge=left.TranslatePoint(new Point(left.ActualWidth,left.ActualHeight*.5),row);
        var barStart=bar.TranslatePoint(new Point(0,bar.ActualHeight*.5),row);
        var barEnd=bar.TranslatePoint(new Point(bar.ActualWidth,bar.ActualHeight*.5),row);
        var rightEdge=right.TranslatePoint(new Point(0,right.ActualHeight*.5),row);
        CheckStudio(Math.Abs(barStart.X-leftEdge.X-MusicTimestampGap)<1&&Math.Abs(rightEdge.X-barEnd.X-MusicTimestampGap)<1&&
            Math.Abs(leftEdge.Y-barStart.Y)<1&&Math.Abs(rightEdge.Y-barEnd.Y)<1,"Times sit tight and align with the seekbar: "+name);
    }
    void CheckMusicSourceOptions(Placement pos){
        var original=pos.Look.Copy();bool titleWas=pos.Title,artistWas=pos.Artist,playerWas=pos.Player,timeWas=pos.Time,barWas=pos.TrackBar;
        var copyWindow=new Window();var copyBody=new StackPanel();var copyFrame=new Border{Child=copyBody};
        copyWindow.Content=copyFrame;
        try{
            var legacy=json.Deserialize<Placement>("{}");
            CheckStudio(MusicSourcePosition(legacy)=="default","An old profile keeps the player source placement");
            var draft=pos.Draft();
            var options=new StackPanel();int updates=0;
            AddMusicLayoutOptions(options,draft,()=>updates++);
            var choice=StudioTestChildren(options).OfType<ComboBox>().Single(x=>x.Name=="MusicSourcePositionSelector");
            choice.SelectedValue="under-wave";
            CheckStudio(updates==1&&MusicSourcePosition(draft)=="under-wave"&&MusicSourcePosition(pos)==MusicSourcePosition(new Placement{Look=original})&&
                MusicSourcePosition(json.Deserialize<Placement>(json.Serialize(draft.Draft())))=="under-wave","Choosing the source position changes the draft and round trips");
            pos.Title=pos.Artist=pos.Player=pos.Time=pos.TrackBar=true;
            pos.Look.WaveOn=true;pos.Look.PlayerLayout="classic";pos.Look.WaveSlot="bottom";
            var copyPos=pos.Draft();var copy=new ReplicaMusic(this,copyWindow,copyBody,copyFrame,copyPos);
            foreach(string key in new[]{"beside-title","beside-artist","under-wave","under-details","default"}){
                pos.Look.MusicSourcePosition=copyPos.Look.MusicSourcePosition=draft.Look.MusicSourcePosition=key;
                ApplyMusicLayout(pos);copy.Apply();
                draft.Title=draft.Artist=draft.Player=draft.Time=draft.TrackBar=true;draft.Look.WaveOn=true;draft.Look.WaveSlot="bottom";
                var preview=DraftPreview("music",draft,true,true,true);
                string wrapper=key=="under-wave"?"MusicSourceUnderWave":key.StartsWith("beside-",StringComparison.Ordinal)?"MusicSourceBeside":null;
                if(wrapper!=null){
                    var host=(FrameworkElement)playerName.Parent;
                    CheckStudio(host.Name==wrapper&&StudioTestChildren(copyBody).OfType<FrameworkElement>().Count(x=>x.Name==wrapper)==1&&
                        StudioTestChildren(preview).OfType<FrameworkElement>().Count(x=>x.Name==wrapper)==1,"Source placement works in live, copies and preview: "+key);
                    if(key.StartsWith("beside-",StringComparison.Ordinal))
                        CheckStudio(((DockPanel)host).Children.Contains(key=="beside-title"?title:artist),"Correct source-label neighbor: "+key);
                    else CheckStudio(((StackPanel)host).Children[0] is MusicWave,"Source label is below the visualizer");
                }else if(key=="under-details")CheckStudio(ReferenceEquals(playerName.Parent,liveMusicMetadata),"Source label can live below track details");
                else CheckStudio(ReferenceEquals(playerName.Parent,liveMusicHeader)&&ReferenceEquals(title.Parent,liveMusicMetadata)&&ReferenceEquals(artist.Parent,liveMusicMetadata),
                    "Switching back restores the legacy row and stable title/artist");
            }
            pos.Look.MusicSourcePosition="beside-title";pos.Title=false;ApplyMusicLayout(pos);
            CheckStudio(ReferenceEquals(playerName.Parent,liveMusicHeader),"Hidden title falls back to the existing name placement");
            pos.Look.MusicSourcePosition="under-wave";pos.Look.WaveOn=false;ApplyMusicLayout(pos);
            CheckStudio(ReferenceEquals(playerName.Parent,liveMusicHeader),"Disabled wave falls back to the existing name placement");
            elapsed.Text="0:57";endTime.Text="2:30";
            var seekHost=track;
            ApplyMusicTimelineMetrics(timeline,elapsed,seekHost,endTime,true,true);
            CheckMusicTimestampGeometry(timeline,elapsed,seekHost,endTime,"live");
            var copyTimeline=StudioTestChildren(copyBody).OfType<Grid>().Single(g=>g.Children.OfType<Slider>().Any());
            var copyTimes=copyTimeline.Children.OfType<TextBlock>().ToArray();
            copyTimes[0].Text="0:57";copyTimes[1].Text="2:30";
            CheckMusicTimestampGeometry(copyTimeline,copyTimes[0],copyTimeline.Children.OfType<Slider>().Single(),copyTimes[1],"copy");
            var previewTimeline=(Grid)MusicTimelinePreview(draft,Brushes.White);
            var previewTimes=previewTimeline.Children.OfType<TextBlock>().ToArray();
            CheckMusicTimestampGeometry(previewTimeline,previewTimes[0],previewTimeline.Children.OfType<ProgressBar>().Single(),previewTimes[1],"preview");
            var copySeek=copyTimeline.Children.OfType<MusicSeekBar>().Single();
            var previewSeek=previewTimeline.Children.OfType<ProgressBar>().Single();
            foreach(var bar in new[]{track,copySeek}){
                double before=bar.Value;
                bar.Value=.42;bar.ApplyTemplate();
                var root=(FrameworkElement)VisualTreeHelper.GetChild(bar,0);
                var progress=((Grid)root).Children.OfType<ProgressBar>().Single();
                progress.ApplyTemplate();
                CheckStudio(bar.Focusable&&bar.Height>=22&&progress.Height==5&&
                    Math.Abs(progress.Value-.42)<.00001&&progress.Template.FindName("PART_Indicator",progress) is Border&&
                    bar.Template.FindName("PART_Track",bar)==null,"Live and copied track widgets use a full hit target with a fill and no square knob");
                bar.Value=before;
            }
            double committed=-1;var keyboardFixture=new MusicSeekBar{Value=.5,PositionCommit=()=>value=>committed=value};
            CheckStudio(keyboardFixture.SeekByKey(Key.Right)&&Math.Abs(committed-.525)<.00001&&
                keyboardFixture.SeekByKey(Key.PageDown)&&Math.Abs(committed-.425)<.00001&&
                keyboardFixture.SeekByKey(Key.End)&&committed==1&&keyboardFixture.SeekByKey(Key.Home)&&committed==0&&
                !keyboardFixture.SeekByKey(Key.Tab),"Knobless seek supports stepping, endpoints, and standard Tab traversal");
            keyboardFixture.IsEnabled=false;
            CheckStudio(keyboardFixture.SeekByKey(Key.End)&&committed==0,"Unavailable seek cannot send playback changes");
            previewSeek.ApplyTemplate();
            CheckStudio(previewSeek.Height==5&&previewSeek.Template.FindName("PART_Indicator",previewSeek) is Border,
                "Preview timeline uses the same rounded fill");
            ApplyMusicTimelineMetrics(timeline,elapsed,seekHost,endTime,false,true);
            CheckStudio(elapsed.Visibility==Visibility.Collapsed&&endTime.Visibility==Visibility.Collapsed&&timeline.ColumnDefinitions[0].MinWidth==0&&
                timeline.ColumnDefinitions[2].MinWidth==0&&seekHost.Margin.Left==0&&seekHost.Margin.Right==0,"Hiding times gives the seekbar the complete row");
        }finally{
            pos.Look=original;pos.Title=titleWas;pos.Artist=artistWas;pos.Player=playerWas;pos.Time=timeWas;pos.TrackBar=barWas;
            copyWindow.Close();ApplyMusicLayout(pos);UpdatePlayer();
        }
    }
    void CheckMusicLayoutPresets(){
        CheckTransportHitTargets();
        var pos=p.Layout["music"];var original=pos.Look.Copy();var volumeWas=pos.Volume;
        try{
            var legacy=json.Deserialize<Placement>("{}");
            CheckStudio(MusicLayoutKey(legacy)=="classic","Legacy player layout remains classic");
            var editor=new StackPanel();var draft=pos.Draft();int updates=0;
            var fit=AddMusicLayoutOptions(editor,draft,()=>updates++);
            var choice=StudioTestChildren(editor).OfType<ComboBox>().Single(x=>x.Name=="MusicLayoutSelector");
            choice.SelectedValue="compact";
            CheckStudio(fit.Visibility==Visibility.Collapsed,"The opt-in compact size is only offered for Mini player");
            CheckStudio(updates==1&&MusicLayoutKey(draft)=="compact"&&MusicLayoutKey(pos)==MusicLayoutKey(new Placement{Look=original}),"Layout selection updates only draft");
            choice.SelectedValue="mini";
            CheckStudio(fit.Visibility==Visibility.Visible&&fit.IsChecked==false&&MusicMiniWindowSize(new Placement{StudioLyrics=false}).Width<300,
                "Mini offers a small size without automatically replacing existing geometry");
            foreach(string key in MusicLayoutKeys){
                draft.Look.PlayerLayout=key;draft.Art=true;draft.Controls=true;draft.TrackBar=true;draft.Volume=true;
                var visual=(Border)DraftPreview("music",draft,true,true,true);
                var body=(StackPanel)visual.Child;
                CheckStudio(key=="triptych"?body.Children[0] is TriptychHud:key=="cover"?body.Children[0] is Image||body.Children[0] is Border:body.Children[0] is DockPanel,"Pinned preview layout top "+key);
                CheckStudio(StudioTestChildren(body).OfType<Slider>().Any(),"Pinned preview preserves volume "+key);
                draft.Volume=false;
                CheckStudio(!StudioTestChildren(DraftPreview("music",draft,true,true,true)).OfType<Slider>().Any(),"Pinned preview hides volume "+key);
                pos.Look.PlayerLayout=key;pos.Volume=false;ApplyMusicLayout(pos);UpdatePlayer();
                CheckStudio(volume.Visibility==Visibility.Collapsed&&ReferenceEquals(volumeRow.Parent,volume),"Live volume toggle keeps its owning row "+key);
                pos.Volume=true;UpdatePlayer();
                CheckStudio(volume.Visibility==Visibility.Visible&&ReferenceEquals(volumeRow.Parent,volume),"Live volume reappears "+key);
                var transportHost=transport.Parent as FrameworkElement;
                CheckStudio(key=="mini"?transportHost!=null&&transportHost.Name=="MiniMusicDetails":
                    key=="wide"?transportHost is DockPanel:key=="triptych"?DraftPreviewNodes(liveMusicHeader).OfType<TriptychHud>().Count()==1&&transportHost is StackPanel:
                    ReferenceEquals(transportHost,key=="compact"?liveMusicMetadata:liveMusicHeader),"Transport layout "+key);
                if(key=="mini"){
                    var overlay=(Grid)transportHost;
                    overlay.Measure(new Size(182,100));var resting=overlay.DesiredSize;
                    CheckStudio(transport.Opacity==0&&!transport.IsHitTestVisible&&toggle.Focusable&&liveMusicMetadata.Opacity==1,"Mini sits idle with track details and keyboard-reachable controls");
                    SetMiniControls(liveMusicMetadata,transport,true);overlay.Measure(new Size(182,100));
                    CheckStudio(transport.Opacity==1&&transport.IsHitTestVisible&&liveMusicMetadata.Opacity==0&&overlay.DesiredSize==resting,"Mini control reveal stays within the resting footprint");
                    SetMiniControls(liveMusicMetadata,transport,false);
                }
                CheckStudio(key=="triptych"?DraftPreviewNodes(liveMusicHeader).Any(node=>ReferenceEquals(node,cover)):key=="cover"?ReferenceEquals(liveMusicHeader.Children[0],cover):ReferenceEquals(((DockPanel)liveMusicHeader.Children[0]).Children[0],cover),"Live cover location "+key);
            }
            CheckStudio(MusicLayoutKey(json.Deserialize<Placement>(json.Serialize(pos.Draft())))=="triptych","Player layout survives serialization");
            CheckMusicInlineVolume(pos,draft);
            CheckMusicSourceOptions(pos);
            var other=new Placement{X=45,Y=73,Width=300,Height=88,Locked=true,StudioLyrics=false,StudioAutoLyrics=false};
            other.Look.LyricOffsetMs=700;other.Look.WaveAudioReactive=false;
            draft.Look.PlayerLayout="mini";draft.Look.LyricOffsetMs=-800;draft.Look.WaveAudioReactive=true;
            draft.Look.Colors["wave-accent"]="#ABCDEF";draft.Material="Стекло";
            CopyMusicAppearance(draft,other);
            draft.Look.Colors["wave-accent"]="#112233";
            CheckStudio(MusicLayoutKey(other)=="mini"&&WidgetColor(other,"wave-accent")=="#ABCDEF"&&other.Material=="Стекло"&&
                other.X==45&&other.Y==73&&other.Width==300&&other.Height==88&&other.Locked&&!other.StudioLyrics&&!other.StudioAutoLyrics&&
                other.Look.LyricOffsetMs==700&&!other.Look.WaveAudioReactive,"Style copy preserves target settings and owns a separate palette");
        }finally{pos.Look=original;pos.Volume=volumeWas;ApplyMusicLayout(pos);UpdatePlayer();}
    }
}
