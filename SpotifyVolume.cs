using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public partial class Desk {
    const double CompactVolumeWidth=84;
    static readonly ControlTemplate SpotifySliderTemplate=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Slider'><Grid Name='rail' Background='Transparent'>"+
        "<Border Margin='5,0' Height='3' CornerRadius='2' Background='{TemplateBinding Foreground}' Opacity='.28' VerticalAlignment='Center'/>"+
        "<Track Name='PART_Track' VerticalAlignment='Center' Height='16'><Track.DecreaseRepeatButton><RepeatButton Focusable='False' Command='Slider.DecreaseLarge'>"+
        "<RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Margin='5,0,0,0' Height='3' CornerRadius='2' Background='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Slider}}'/></ControlTemplate></RepeatButton.Template>"+
        "</RepeatButton></Track.DecreaseRepeatButton><Track.IncreaseRepeatButton><RepeatButton Focusable='False' Command='Slider.IncreaseLarge'>"+
        "<RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>"+
        "<Track.Thumb><Thumb Width='10' Height='16'><Thumb.Template><ControlTemplate TargetType='Thumb'><Ellipse Width='10' Height='10' Fill='{Binding Foreground, RelativeSource={RelativeSource AncestorType=Slider}}'><Ellipse.Style><Style TargetType='Ellipse'><Setter Property='Opacity' Value='0'/><Style.Triggers>"+
        "<DataTrigger Binding='{Binding IsMouseOver, RelativeSource={RelativeSource AncestorType=Slider}}' Value='True'><Setter Property='Opacity' Value='1'/></DataTrigger>"+
        "<DataTrigger Binding='{Binding IsKeyboardFocusWithin, RelativeSource={RelativeSource AncestorType=Slider}}' Value='True'><Setter Property='Opacity' Value='1'/></DataTrigger>"+
        "<DataTrigger Binding='{Binding IsDragging, RelativeSource={RelativeSource AncestorType=Thumb}}' Value='True'><Setter Property='Opacity' Value='1'/></DataTrigger>"+
        "</Style.Triggers></Style></Ellipse.Style></Ellipse></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid>"+
        "<ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter TargetName='rail' Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    DockPanel volumeRow;
    Slider volumeSlider;
    Button volumeToggle;
    System.Windows.Shapes.Path volumeSpeaker;
    int? volumePaintedLevel;
    bool updatingVolume,draggingVolume;
    int lastAudibleVolume=55;
    string queuedVolumeSource,volumeReadSource,volumeDragSource;
    DateTime nextVolumeRead;
    readonly DispatcherTimer volumeCommit=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(125)};
    const string SpeakerOn="M1,6 L4,6 8,2 8,14 4,10 1,10 Z M11,5 L13,7 13,9 11,11 M14,3 L16,6 16,10 14,13";
    const string SpeakerOff="M1,6 L4,6 8,2 8,14 4,10 1,10 Z M11,6 L16,11 M16,6 L11,11";
    static readonly Geometry SpeakerOnGeometry=VolumeGeometry(SpeakerOn),SpeakerOffGeometry=VolumeGeometry(SpeakerOff);
    static Geometry VolumeGeometry(string data){
        var geometry=Geometry.Parse(data);geometry.Freeze();return geometry;
    }
    static double VolumeDelta(int current,double target){return (Bound(target,0,100)-Bound(current,0,100))/100;}
    static double VolumeWriteDelta(int current,double requested){
        // Native reads quantize the level. Make slider endpoints exact, not merely rounded to 0/100.
        return requested<=0?-1:requested>=100?1:VolumeDelta(current,requested);
    }
    static bool SameVolumeSource(string expected,string actual){
        return !String.IsNullOrEmpty(expected)&&String.Equals(expected,actual,StringComparison.OrdinalIgnoreCase);
    }
    string CurrentVolumeSource(){
        return session==null||WidgetsSuppressed||!(p.Layout["music"].Visible&&p.Layout["music"].Volume||ReplicaMusicUsesVolume())?null:session.SourceAppUserModelId;
    }
    static Slider VolumeControl(double value,Brush ink){
        var slider=new Slider{Minimum=0,Maximum=100,Value=value,Height=22,Width=CompactVolumeWidth,TickFrequency=1,SmallChange=2,LargeChange=10,
            IsMoveToPointEnabled=true,IsSnapToTickEnabled=true,AutoToolTipPlacement=System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft,
            Template=SpotifySliderTemplate,Foreground=ink,VerticalAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(slider,L("Громкость приложения, %","App volume, %"));
        return slider;
    }
    static string VolumeAlignmentKey(Placement pos){
        var value=pos==null||pos.Look==null?null:pos.Look.VolumeAlignment;
        return value=="left"||value=="center"||value=="inline-left"||value=="inline-right"?value:"right";
    }
    static HorizontalAlignment VolumeRowPlacement(Placement pos){
        switch(VolumeAlignmentKey(pos)){
            case "left":case "inline-left":return HorizontalAlignment.Left;
            case "center":return HorizontalAlignment.Center;
            default:return HorizontalAlignment.Right;
        }
    }
    static void AddVolumeAlignmentOptions(StackPanel box,Placement draft,Action redraw){
        var caption=Label(L("Положение громкости","Volume position"),13,StudioMuted);
        caption.Margin=new Thickness(0,7,0,3);box.Children.Add(caption);
        var chooser=new ComboBox{Name="VolumeAlignmentSelector",SelectedValuePath="Tag",Margin=new Thickness(0,0,0,5)};
        System.Windows.Automation.AutomationProperties.SetName(chooser,caption.Text);
        chooser.Items.Add(new ComboBoxItem{Tag="left",Content=L("Слева","Left")});
        chooser.Items.Add(new ComboBoxItem{Tag="center",Content=L("По центру","Center")});
        chooser.Items.Add(new ComboBoxItem{Tag="right",Content=L("Справа","Right")});
        chooser.Items.Add(new ComboBoxItem{Tag="inline-left",Content=L("Рядом с кнопками, слева","Beside controls, left")});
        chooser.Items.Add(new ComboBoxItem{Tag="inline-right",Content=L("Рядом с кнопками, справа","Beside controls, right")});
        chooser.SelectedValue=VolumeAlignmentKey(draft);
        chooser.SelectionChanged+=(sender,args)=>{
            var selected=chooser.SelectedItem as ComboBoxItem;
            if(selected==null)return;
            draft.Look.VolumeAlignment=(string)selected.Tag;redraw();
        };
        box.Children.Add(chooser);
    }
    static bool IsInlineMusicVolume(Placement pos){
        var key=VolumeAlignmentKey(pos);return key=="inline-left"||key=="inline-right";
    }
    static void SetMusicVolumeSize(Slider slider,Placement pos){
        bool inline=IsInlineMusicVolume(pos)&&pos.Controls;
        slider.Width=inline?52:CompactVolumeWidth;
        slider.HorizontalAlignment=inline?HorizontalAlignment.Left:HorizontalAlignment.Stretch;
    }
    static DockPanel CreateVolumeRow(Placement pos){
        return new DockPanel{HorizontalAlignment=VolumeRowPlacement(pos),Margin=new Thickness(2,2,2,0)};
    }
    void ApplyVolumeAppearance(Placement pos,Brush ink){
        if(volumeRow!=null)volumeRow.HorizontalAlignment=VolumeRowPlacement(pos);
        if(volumeSlider!=null){volumeSlider.Foreground=ink;SetMusicVolumeSize(volumeSlider,pos);}
        if(volumeSpeaker!=null)volumeSpeaker.Stroke=ink;
    }
    static FrameworkElement SpotifyVolumePreview(Brush ink,Placement pos=null){
        var row=CreateVolumeRow(pos);
        var glyph=new System.Windows.Shapes.Path{Data=SpeakerOnGeometry,Stroke=ink,StrokeThickness=1.6,Stretch=Stretch.Uniform,
            Width=14,Height=14,Margin=new Thickness(0,0,5,0),VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(glyph,Dock.Left);row.Children.Add(glyph);
        var slider=VolumeControl(32,ink);if(pos!=null)SetMusicVolumeSize(slider,pos);slider.IsHitTestVisible=false;slider.Focusable=false;row.Children.Add(slider);return row;
    }
    readonly DispatcherTimer volumePoll=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
    void UpdateVolumePolling(bool enabled){if(IsDesignSelfTest)return;if(enabled){if(!volumePoll.IsEnabled)volumePoll.Start();}else volumePoll.Stop();}
    void BuildSpotifyVolume(StackPanel parent){
        volume=new StackPanel{ToolTip=L("Громкость текущего приложения","Current player's volume")};parent.Children.Add(volume);
        var row=volumeRow=CreateVolumeRow(p.Layout["music"]);volume.Children.Add(row);
        volumeToggle=Flat("",L("Вернуть звук","Unmute"),MutePlayerVolume);volumeToggle.Background=Brushes.Transparent;
        volumeSpeaker=new System.Windows.Shapes.Path{Data=SpeakerOffGeometry,Stroke=Brushes.White,StrokeThickness=1.7,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Stretch=Stretch.Uniform,Width=15,Height=15};
        volumeToggle.Content=volumeSpeaker;volumeToggle.Width=25;volumeToggle.Height=23;volumeToggle.Padding=new Thickness(3);
        DockPanel.SetDock(volumeToggle,Dock.Left);row.Children.Add(volumeToggle);
        volumeSlider=VolumeControl(0,Brushes.White);SetMusicVolumeSize(volumeSlider,p.Layout["music"]);volumeSlider.Margin=new Thickness(0);volumeSlider.IsEnabled=false;volumeToggle.IsEnabled=false;
        volumeSlider.ToolTip=L("Нет аудиосессии","No audio session");
        row.Children.Add(volumeSlider);
        volumePoll.Tick+=(s,e)=>ReadVolumeControl();
        volumeCommit.Tick+=(s,e)=>{volumeCommit.Stop();if(!draggingVolume)StoreVolume(queuedVolumeSource,volumeSlider.Value);};
        // The widget behind this control is draggable; only the slider owns clicks on its track.
        volumeSlider.MouseLeftButtonDown+=(s,e)=>e.Handled=true;
        volumeSlider.ValueChanged+=(s,e)=>{
            if(updatingVolume)return;
            volumeSlider.ToolTip=Math.Round(volumeSlider.Value)+" %";
            if(draggingVolume)return;
            queuedVolumeSource=CurrentVolumeSource();
            if(!SameVolumeSource(queuedVolumeSource,volumeReadSource))return;
            volumeCommit.Stop();volumeCommit.Start();
        };
        volumeSlider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragStartedEvent,new System.Windows.Controls.Primitives.DragStartedEventHandler((s,e)=>{
            draggingVolume=true;volumeCommit.Stop();volumeDragSource=volumeReadSource;
        }));
        volumeSlider.AddHandler(System.Windows.Controls.Primitives.Thumb.DragCompletedEvent,new System.Windows.Controls.Primitives.DragCompletedEventHandler((s,e)=>{
            string source=volumeDragSource;draggingVolume=false;volumeDragSource=null;
            if(e.Canceled){nextVolumeRead=DateTime.MinValue;ReadVolumeControl();return;}
            StoreVolume(source,volumeSlider.Value);
        }));
    }
    void PaintVolume(int? value){
        if(volumeSlider==null||draggingVolume)return;
        bool audible=value.GetValueOrDefault()>0;
        if(audible)lastAudibleVolume=value.Value;
        bool sliderChanged=value.HasValue&&volumeSlider.Value!=value.Value;
        if(volumePaintedLevel==value&&!sliderChanged)return;
        updatingVolume=true;
        try{
            if(volumePaintedLevel.HasValue!=value.HasValue)volumeSlider.IsEnabled=volumeToggle.IsEnabled=value.HasValue;
            if(sliderChanged)volumeSlider.Value=value.Value;
            if((volumePaintedLevel.GetValueOrDefault()>0)!=audible){
                volumeSpeaker.Data=audible?SpeakerOnGeometry:SpeakerOffGeometry;
                string label=audible?L("Выключить звук","Mute"):L("Вернуть звук","Unmute");
                volumeToggle.ToolTip=label;System.Windows.Automation.AutomationProperties.SetName(volumeToggle,label);
            }
            volumeSlider.ToolTip=value.HasValue?value.Value+" %":L("Нет аудиосессии","No audio session");
            volumePaintedLevel=value;
        }finally{updatingVolume=false;}
    }
    void ReadVolumeControl(){
        if(volumeSlider==null||IsDesignSelfTest||draggingVolume||volumeCommit.IsEnabled||WidgetsSuppressed||!(p.Layout["music"].Visible&&p.Layout["music"].Volume||ReplicaMusicUsesVolume()))return;
        string source=CurrentVolumeSource();
        if(!String.Equals(source,volumeReadSource,StringComparison.OrdinalIgnoreCase)){volumeReadSource=source;nextVolumeRead=DateTime.MinValue;lastAudibleVolume=55;}
        if(DateTime.UtcNow<nextVolumeRead)return;
        nextVolumeRead=DateTime.UtcNow.AddSeconds(3);
        try{PaintVolume(source==null?null:PlayerAudio.Adjust(source,0));}catch(Exception){PaintVolume(null);}
    }
    void StoreVolume(string source,double requested){
        if(volumeSlider==null||IsDesignSelfTest)return;
        if(!SameVolumeSource(source,CurrentVolumeSource())){
            nextVolumeRead=DateTime.MinValue;ReadVolumeControl();return;
        }
        try{
            var value=PlayerAudio.Adjust(source,0);
            if(!value.HasValue){PaintVolume(null);return;}
            if(value.Value>0&&requested==0)lastAudibleVolume=value.Value;
            var changed=PlayerAudio.Adjust(source,(float)VolumeWriteDelta(value.Value,requested));
            PaintVolume(changed);
        }catch(Exception){PaintVolume(null);}
    }
    void MutePlayerVolume(){
        if(!volumeSlider.IsEnabled)return;
        StoreVolume(volumeReadSource,volumeSlider.Value>0?0:Math.Max(1,lastAudibleVolume));
    }
}