using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes; using Path=System.IO.Path;
using System.Windows.Threading;

public partial class Desk {
    const string Slot12DiskId="s12-disks", Slot12MixerId="s12-mixer", Slot12MicId="s12-mic";
    void RegisterSlot12System(Dictionary<string,Slot12Card> cards){
        cards[Slot12DiskId]=new Slot12Card{Id=Slot12DiskId,Ru="Место на диске",En="Disk space",Icon="▤",
            DescriptionRu="Свободно сейчас, изменения и график",DescriptionEn="Free space, changes and history",Width=310,Height=176,
            Build=(host,p)=>BuildSlot12Disk(host,p,false),Preview=p=>Slot12SystemPreview(p,BuildSlot12Disk),
            Options=Slot12DiskOptions};
        cards[Slot12MixerId]=new Slot12Card{Id=Slot12MixerId,Ru="Микшер звука",En="Audio mixer",Icon="≋",
            DescriptionRu="Громкость отдельных приложений",DescriptionEn="Volume for individual apps",Width=370,Height=298,
            Build=(host,p)=>BuildSlot12Mixer(host,p,false),Preview=p=>Slot12SystemPreview(p,BuildSlot12Mixer),
            Options=Slot12MixerOptions};
        cards[Slot12MicId]=new Slot12Card{Id=Slot12MicId,Ru="Микрофон",En="Microphone",Icon="◉",
            DescriptionRu="Статус, отключение и уровень без записи",DescriptionEn="Status, mute, and level without recording",Width=292,Height=154,
            Build=(host,p)=>BuildSlot12Mic(host,p,false),Preview=p=>Slot12SystemPreview(p,BuildSlot12Mic),
            Options=Slot12MicOptions};
    }
    static string Slot12SystemValue(Placement placement,string key){
        string value;
        return placement.Extra!=null&&placement.Extra.Values!=null&&placement.Extra.Values.TryGetValue(key,out value)?value:null;
    }
    static bool Slot12SystemFlag(Placement placement,string key,bool fallback=false){
        bool value;
        return placement.Extra!=null&&placement.Extra.Flags!=null&&placement.Extra.Flags.TryGetValue(key,out value)?value:fallback;
    }
    static double Slot12SystemNumber(Placement placement,string key,double fallback){
        double value;
        return placement.Extra!=null&&placement.Extra.Numbers!=null&&placement.Extra.Numbers.TryGetValue(key,out value)&&
            !Double.IsNaN(value)&&!Double.IsInfinity(value)?value:fallback;
    }
    FrameworkElement Slot12SystemPreview(Placement placement,Action<StackPanel,Placement,bool> build){
        var host=new StackPanel{Margin=new Thickness(1)};
        build(host,placement,true);return host;
    }
    TextBlock Slot12SystemText(Placement pos,string text,int size,string role,bool preview=false){
        var color=role=="accent"?ThemeWidgetAccent(pos):ThemeWidgetInk(pos);
        var label=Label(text,size,WidgetBrush(pos,role,color));
        label.TextTrimming=TextTrimming.CharacterEllipsis;
        if(preview)MarkDraftRole(label,role+(role=="text"?"":" text"));
        return label;
    }
    static CheckBox Slot12SystemToggle(StackPanel host,Placement draft,string key,string title,bool fallback,Action repaint){
        var option=Option(host,title,Slot12SystemFlag(draft,key,fallback));
        option.Click+=(sender,args)=>{draft.Extra.Flags[key]=option.IsChecked==true;if(repaint!=null)repaint();};
        return option;
    }
    bool Slot12SystemCanWork(){
        return !IsDesignPreview&&!IsDesignSelfTest&&!quitting&&!fullscreenPaused&&!studioFocus;
    }
    class Slot12SystemObservation {
        public Panel Host;
        public Placement Placement;
        public Action<object> Paint;
        public string Kind;
    }
    readonly List<Slot12SystemObservation> slot12SystemObservers=new List<Slot12SystemObservation>();
    readonly DispatcherTimer slot12SystemPoll=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(150)};
    static readonly TimeSpan Slot12SlowSystemPoll=TimeSpan.FromMilliseconds(850),Slot12MeterSystemPoll=TimeSpan.FromMilliseconds(150);
    bool slot12SystemWired,slot12DiskBusy,slot12MicBusy,slot12MixerBusy;
    DateTime slot12NextDisk,slot12NextMixer,slot12NextMic,slot12NextMicDetails;
    Slot12Audio.MicSnapshot slot12LastMic;
    Slot12Audio.MixerSnapshot slot12LastMixer;
    readonly Dictionary<string,Slot12DriveSnapshot> slot12Disks=new Dictionary<string,Slot12DriveSnapshot>(StringComparer.OrdinalIgnoreCase);
    Slot12DiskArchive slot12Archive;
    Slot12SystemObservation[] Slot12SystemActive(){
        if(!Slot12SystemCanWork())return new Slot12SystemObservation[0];
        return slot12SystemObservers.Where(o=>o.Host.IsVisible&&o.Placement.Visible).ToArray();
    }
    static TimeSpan Slot12SystemInterval(IEnumerable<Slot12SystemObservation> observers){
        return observers.Any(x=>x.Kind==Slot12MicId&&Slot12SystemFlag(x.Placement,"mic.meter"))?
            Slot12MeterSystemPoll:Slot12SlowSystemPoll;
    }
    void Slot12SystemDemand(){
        var active=Slot12SystemActive();
        if(active.Length==0){slot12SystemPoll.Stop();return;}
        var interval=Slot12SystemInterval(active);
        if(slot12SystemPoll.Interval!=interval)slot12SystemPoll.Interval=interval;
        if(!slot12SystemPoll.IsEnabled){
            slot12NextDisk=slot12NextMixer=slot12NextMic=slot12NextMicDetails=DateTime.MinValue;
            Slot12SystemTick();
            slot12SystemPoll.Start();
        }
    }
    void Slot12SystemObserve(Panel host,Placement pos,string kind,Action<object> paint){
        if(IsDesignPreview||IsDesignSelfTest)return;
        var observer=new Slot12SystemObservation{Host=host,Placement=pos,Paint=paint,Kind=kind};
        if(!slot12SystemWired){
            slot12SystemWired=true;
            slot12SystemPoll.Tick+=(sender,args)=>Slot12SystemTick();
            FullscreenActivityChanged+=Slot12SystemDemand;
        }
        host.Loaded+=(sender,args)=>{
            if(!slot12SystemObservers.Contains(observer))slot12SystemObservers.Add(observer);
            Slot12SystemDemand();
        };
        host.Unloaded+=(sender,args)=>{slot12SystemObservers.Remove(observer);Slot12SystemDemand();};
        host.IsVisibleChanged+=(sender,args)=>{
            if(host.IsVisible){
                if(kind==Slot12MicId)slot12NextMic=DateTime.MinValue;
                else if(kind==Slot12MixerId)slot12NextMixer=DateTime.MinValue;
                else slot12NextDisk=DateTime.MinValue;
            }
            Slot12SystemDemand();
        };
    }
    void Slot12SystemTick(){
        var active=Slot12SystemActive();
        if(active.Length==0){slot12SystemPoll.Stop();return;}
        var now=DateTime.UtcNow;
        var interval=Slot12SystemInterval(active);
        bool wantMeter=interval==Slot12MeterSystemPoll;
        if(slot12SystemPoll.Interval!=interval)slot12SystemPoll.Interval=interval;
        if(!slot12MixerBusy&&now>=slot12NextMixer&&active.Any(x=>x.Kind==Slot12MixerId))Slot12PollMixer();
        if(!slot12MicBusy&&now>=slot12NextMic&&active.Any(x=>x.Kind==Slot12MicId))
            Slot12PollMic(wantMeter);
        if(!slot12DiskBusy&&now>=slot12NextDisk){
            var disks=active.Where(x=>x.Kind==Slot12DiskId).Select(x=>Slot12DiskRoot(x.Placement)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if(disks.Length>0)Slot12PollDisks(disks);
        }
    }
    void Slot12SystemPublish(string kind,object result){
        foreach(var observer in Slot12SystemActive().Where(x=>x.Kind==kind))observer.Paint(result);
    }

    async void Slot12PollMixer(){
        slot12MixerBusy=true;slot12NextMixer=DateTime.UtcNow.AddSeconds(3);
        var gate=BackgroundWorkToken;
        try{
            var data=await Task.Run(()=>Slot12Audio.ReadMixer(gate));
            if(gate.IsCancellationRequested||!Slot12SystemCanWork())return;
            slot12LastMixer=data;Slot12SystemPublish(Slot12MixerId,data);
        }catch(Exception e){if(!Slot12NormalReadFailure(e))throw;}
        finally{slot12MixerBusy=false;}
    }
    async void Slot12PollMic(bool meter){
        slot12MicBusy=true;
        var now=DateTime.UtcNow;
        bool detailed=now>=slot12NextMicDetails;
        if(detailed)slot12NextMicDetails=now.AddSeconds(3);
        slot12NextMic=now.AddMilliseconds(meter?150:1400);
        var gate=BackgroundWorkToken;
        try{
            var data=await Task.Run(()=>gate.IsCancellationRequested?null:Slot12Audio.ReadMic(meter,detailed));
            if(gate.IsCancellationRequested||!Slot12SystemCanWork())return;
            if(data!=null&&!detailed){
                if(slot12LastMic!=null&&slot12LastMic.Id==data.Id)data.Name=slot12LastMic.Name;
                else slot12NextMicDetails=DateTime.MinValue;
            }
            slot12LastMic=data;Slot12SystemPublish(Slot12MicId,data);
        }catch(Exception e){if(!Slot12NormalReadFailure(e))throw;}
        finally{slot12MicBusy=false;}
    }
    static bool Slot12NormalReadFailure(Exception e){
        return e is IOException||e is UnauthorizedAccessException||e is InvalidOperationException||
            e is NotSupportedException||e is System.Runtime.InteropServices.COMException||e is ArgumentException;
    }
    void Slot12OpenSoundSettings(){
        if(!Slot12SystemCanWork())return;
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:sound"){UseShellExecute=true});}
        catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
    }
    static int Slot12Percent(double fraction){return (int)Math.Round(Slot12Audio.Unit(fraction)*100);}
    bool slot12AudioWriting;
    async void Slot12WriteAudio(bool microphone,string endpoint,Slot12Audio.AudioRow row,double? volume,bool? mute,Panel source,Action<bool> done){
        if(!source.IsVisible||!Slot12SystemCanWork()||slot12AudioWriting){done(false);return;}
        slot12AudioWriting=true;
        var gate=BackgroundWorkToken;
        bool written=false;
        try{
            written=await Task.Run(()=>microphone?Slot12Audio.WriteMic(endpoint,mute.GetValueOrDefault(),gate):Slot12Audio.WriteMixer(endpoint,row,volume,mute,gate));
        }catch(Exception e){if(!Slot12NormalReadFailure(e))throw;}
        finally{slot12AudioWriting=false;if(microphone)slot12NextMic=DateTime.MinValue;else slot12NextMixer=DateTime.MinValue;}
        if(!gate.IsCancellationRequested&&Slot12SystemCanWork()&&source.IsVisible)done(written);
    }

    void Slot12MicOptions(StackPanel host,Placement draft,Action repaint){
        Slot12SystemToggle(host,draft,"mic.meter",L("Показывать уровень сигнала","Show live input level"),false,repaint);
        host.Children.Add(GuideText(L("Уровень берётся из индикатора Windows. Slot не включает запись, не хранит звук и не отправляет его.",
            "The Windows endpoint supplies the level. Slot does not start recording, save audio, or send it anywhere."),12,StudioMuted));
    }
    // The meter normally changes far more often than device text or button state.
    static bool Slot12MicDetailsChanged(Slot12Audio.MicSnapshot previous,Slot12Audio.MicSnapshot next){
        if(previous==null||next==null)return previous!=next;
        return previous.Id!=next.Id||previous.Name!=next.Name||previous.Muted!=next.Muted||
            previous.Peak.HasValue!=next.Peak.HasValue;
    }
    void BuildSlot12Mic(StackPanel host,Placement pos,bool preview){
        var heading=Slot12SystemText(pos,L("Микрофон","Microphone"),16,"heading",preview);
        heading.FontWeight=FontWeights.SemiBold;host.Children.Add(MarkWidgetMoveRole(heading,"widget-heading"));
        var detail=Slot12SystemText(pos,"",11,"text",preview);host.Children.Add(MarkWidgetMoveRole(detail,"widget-caption"));
        var state=Slot12SystemText(pos,"",16,"accent",preview);host.Children.Add(MarkWidgetMoveRole(state,"widget-metric"));
        var rail=new ProgressBar{Minimum=0,Maximum=100,Height=5,Foreground=ThemeWidgetAccent(pos),Margin=new Thickness(0,5,0,6)};
        AutomationProperties.SetName(rail,L("Уровень сигнала","Signal level"));host.Children.Add(MarkWidgetMoveRole(rail,"widget-meter"));
        var controls=new WrapPanel();host.Children.Add(controls);
        Slot12Audio.MicSnapshot current=null;
        var status=Slot12SystemText(pos,"",10,"text");host.Children.Add(MarkWidgetMoveRole(status,"widget-status"));
        var toggle=StudioButton(L("Отключить","Mute"),()=>{
            if(preview||current==null)return;
            Slot12WriteAudio(true,current.Id,null,null,!current.Muted,host,success=>status.Text=success?"":L("Устройство сменилось или недоступно.","Device changed or is unavailable."));
        });
        toggle.Name="Slot12MicrophoneToggle";controls.Children.Add(MarkWidgetMoveRole(toggle,"widget-action"));
        if(!preview)controls.Children.Add(StudioButton(L("Звук Windows","Sound settings"),Slot12OpenSoundSettings));
        bool initialized=false,meterShown=false;
        Action<Slot12Audio.MicSnapshot> render=data=>{
            bool available=data!=null;
            bool muted=available&&data.Muted;
            bool showMeter=Slot12SystemFlag(pos,"mic.meter");
            int level=showMeter&&available&&!muted?Slot12Percent(data.Peak.GetValueOrDefault()):0;
            if(rail.Value!=level)rail.Value=level;
            bool repaint=!initialized||meterShown!=showMeter||Slot12MicDetailsChanged(current,data);
            current=data;
            if(!repaint)return;
            initialized=true;meterShown=showMeter;
            heading.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));
            detail.Foreground=WidgetBrush(pos,"text",ThemeWidgetInk(pos));state.Foreground=muted?StudioError:WidgetBrush(pos,"accent",ThemeWidgetAccent(pos));
            detail.Text=available&&!String.IsNullOrEmpty(data.Name)?data.Name:L("Устройство связи Windows","Windows communications input");
            state.Text=!available?L("Устройство недоступно","Input unavailable"):muted?L("Выключен","Muted"):L("Не заглушён","Unmuted");
            rail.Foreground=WidgetBrush(pos,"accent",ThemeWidgetAccent(pos));
            rail.Visibility=ShowIf(showMeter);
            rail.ToolTip=available&&!data.Peak.HasValue?L("Уровень ещё недоступен","Meter reading unavailable"):null;
            toggle.Content=muted?L("Включить","Unmute"):L("Отключить","Mute");
            toggle.IsEnabled=!preview&&available;
        };
        render(preview?new Slot12Audio.MicSnapshot{Name=L("Микрофон USB · пример","USB Microphone · example"),Peak=.56}:slot12LastMic);
        if(!preview)Slot12SystemObserve(host,pos,Slot12MicId,value=>render((Slot12Audio.MicSnapshot)value));
    }

    void Slot12MixerOptions(StackPanel host,Placement draft,Action repaint){
        Slot12SystemToggle(host,draft,"mixer.active",L("Только активные звуковые сессии","Only active audio sessions"),false,repaint);
        var max=Label(L("Максимум строк","Maximum rows"),12,StudioMuted);host.Children.Add(max);
        var select=new ComboBox{ItemsSource=new[]{2,3,4,5,6,8},SelectedItem=Slot12MixerRows(draft)};
        AutomationProperties.SetName(select,max.Text);host.Children.Add(select);
        select.SelectionChanged+=(sender,args)=>{if(select.SelectedItem is int){draft.Extra.Numbers["mixer.rows"]=(int)select.SelectedItem;if(repaint!=null)repaint();}};
        host.Children.Add(GuideText(L("Микшер управляет программами на текущем выходе Windows. Другой выход выбирается в системных настройках.",
            "The mixer controls apps on the current Windows output. Choose a different output in Windows Sound settings."),12,StudioMuted));
    }
    static int Slot12MixerRows(Placement pos){
        var requested=Slot12SystemNumber(pos,"mixer.rows",4);
        return new[]{2,3,4,5,6,8}.OrderBy(x=>Math.Abs(x-requested)).First();
    }
    class Slot12MixerControl {
        public Slot12Audio.AudioRow Data;
        public string Endpoint;
        public TextBlock Name;
        public Slot12SliderBox Volume;
        public Button Mute;
    }
    class Slot12SliderBox {
        public Slider Slider;
        public bool Painting,Dragging;
        public DispatcherTimer Commit;
    }
    Slot12MixerControl Slot12MixerRow(StackPanel list,Panel owner,Placement pos,bool preview,Action<bool> showResult){
        int slot=list.Children.Count;
        var view=new Slot12MixerControl();
        var group=new StackPanel{Margin=new Thickness(0,1,0,4)};
        view.Name=Slot12SystemText(pos,"",12,"text",preview);group.Children.Add(MarkWidgetMoveRole(view.Name,IndexedMoveRole("widget-label-",slot)));
        var row=new DockPanel();group.Children.Add(row);
        var slider=VolumeControl(0,ThemeWidgetAccent(pos));
        slider.Width=Double.NaN;slider.Margin=new Thickness(0,0,7,0);slider.IsEnabled=!preview;row.LastChildFill=true;
        var box=view.Volume=new Slot12SliderBox{Slider=slider,Commit=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(210)}};
        var mute=view.Mute=StudioButton(L("Отключить","Mute"),()=>{
            if(preview||view.Data==null)return;
            Slot12WriteAudio(false,view.Endpoint,view.Data,null,!view.Data.Muted,owner,showResult);
        });
        mute.MinHeight=25;mute.Padding=new Thickness(6,1,6,1);mute.Margin=new Thickness(0);mute.IsEnabled=!preview;
        DockPanel.SetDock(mute,Dock.Right);row.Children.Add(MarkWidgetMoveRole(mute,IndexedMoveRole("widget-action-",slot)));row.Children.Add(MarkWidgetMoveRole(slider,IndexedMoveRole("widget-value-",slot)));
        Action commit=()=>{
            box.Commit.Stop();
            if(!preview&&!box.Painting&&!box.Dragging&&view.Data!=null)
                Slot12WriteAudio(false,view.Endpoint,view.Data,slider.Value/100,null,owner,showResult);
        };
        box.Commit.Tick+=(sender,args)=>commit();
        group.Unloaded+=(sender,args)=>box.Commit.Stop();
        slider.AddHandler(Thumb.DragStartedEvent,new DragStartedEventHandler((sender,args)=>{box.Dragging=true;box.Commit.Stop();}));
        slider.AddHandler(Thumb.DragCompletedEvent,new DragCompletedEventHandler((sender,args)=>{box.Dragging=false;if(!args.Canceled)commit();}));
        slider.ValueChanged+=(sender,args)=>{
            if(preview||box.Painting||box.Dragging)return;
            box.Commit.Stop();box.Commit.Start();
        };
        slider.MouseLeftButtonDown+=(sender,args)=>args.Handled=true;
        list.Children.Add(group);return view;
    }
    void BuildSlot12Mixer(StackPanel host,Placement pos,bool preview){
        var headline=Slot12SystemText(pos,L("Микшер звука","Audio mixer"),16,"heading",preview);
        headline.FontWeight=FontWeights.SemiBold;host.Children.Add(MarkWidgetMoveRole(headline,"widget-heading"));
        var output=Slot12SystemText(pos,"",11,"text",preview);host.Children.Add(MarkWidgetMoveRole(output,"widget-caption"));
        var list=new StackPanel();
        var scroll=new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=185};
        host.Children.Add(scroll);
        var status=Slot12SystemText(pos,"",11,"text",preview);host.Children.Add(MarkWidgetMoveRole(status,"widget-status"));
        if(!preview)host.Children.Add(StudioButton(L("Выход звука · Windows","Audio output · Windows"),Slot12OpenSoundSettings));
        var visible=new List<Slot12MixerControl>();
        Action<bool> showResult=success=>status.Text=success?"":L("Эта сессия или устройство уже недоступны.","That session or device is no longer available.");
        Action<Slot12Audio.MixerSnapshot> render=data=>{
            var rows=data==null?new Slot12Audio.AudioRow[0]:data.Rows.Where(r=>!Slot12SystemFlag(pos,"mixer.active")||r.Active).Take(Slot12MixerRows(pos)).ToArray();
            headline.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));
            output.Foreground=status.Foreground=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
            output.Text=data==null?L("Выход недоступен","Output unavailable"):String.IsNullOrEmpty(data.Name)?L("Выход Windows","Windows output"):data.Name;
            if(visible.Any(x=>x.Volume.Dragging||x.Volume.Commit.IsEnabled))return;
            if(visible.Count!=rows.Length||visible.Where((v,i)=>v.Data==null||v.Data.Pid!=rows[i].Pid||v.Endpoint!=data.Id).Any()){
                list.Children.Clear();visible.Clear();
                foreach(var item in rows)visible.Add(Slot12MixerRow(list,host,pos,preview,showResult));
            }
            for(int i=0;i<rows.Length;i++){
                var item=rows[i];var view=visible[i];
                view.Data=item;view.Endpoint=data.Id;
                view.Name.Text=item.Name+(item.Mixed?L(" · разные уровни"," · mixed levels"):"");
                view.Name.Foreground=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
                view.Volume.Painting=true;
                try{
                    view.Volume.Slider.Foreground=WidgetBrush(pos,"accent",ThemeWidgetAccent(pos));
                    view.Volume.Slider.Value=Slot12Percent(item.Volume);
                    view.Volume.Slider.ToolTip=item.Name+" · "+Slot12Percent(item.Volume)+"%";
                    AutomationProperties.SetName(view.Volume.Slider,item.Name+" · "+L("громкость","volume"));
                }finally{view.Volume.Painting=false;}
                view.Mute.Content=item.Muted?L("Включить","Unmute"):L("Отключить","Mute");
                AutomationProperties.SetName(view.Mute,item.Name+" · "+(string)view.Mute.Content);
            }
            if(rows.Length==0)status.Text=data==null?L("Проверь устройство воспроизведения.","Check your playback device."):
                L("Запусти звук в нужном приложении.","Play audio in the app you want to control.");
            else if(status.Text.StartsWith(L("Запусти","Play"),StringComparison.Ordinal)||
                status.Text.StartsWith(L("Проверь","Check"),StringComparison.Ordinal))status.Text="";
        };
        render(preview?new Slot12Audio.MixerSnapshot{Id="fixture",Name=L("Наушники · пример","Headphones · example"),
            Rows=new[]{new Slot12Audio.AudioRow{Pid=11,Name="Discord",Active=true,Volume=.62},new Slot12Audio.AudioRow{Pid=22,Name="Spotify",Active=true,Volume=.38},
                new Slot12Audio.AudioRow{Pid=33,Name=L("Браузер","Browser"),Volume=.2,Muted=true}}}:slot12LastMixer);
        if(!preview)Slot12SystemObserve(host,pos,Slot12MixerId,value=>render((Slot12Audio.MixerSnapshot)value));
    }

    static string Slot12DiskLetter(string value){
        value=(value??"").Trim().ToUpperInvariant();
        if(value.Length==3&&value[2]=='\\')value=value.Substring(0,2);
        if(value.Length==1)value+=":";
        return value.Length==2&&value[0]>='A'&&value[0]<='Z'&&value[1]==':'?value:"";
    }
    static string Slot12DiskRoot(Placement pos){
        var raw=Slot12SystemValue(pos,"disk.root");
        string key=Slot12DiskLetter(raw);
        if(key.Length>0)return key;
        if(!String.IsNullOrWhiteSpace(raw))return "";
        return Slot12DiskLetter(Path.GetPathRoot(Environment.SystemDirectory));
    }
    class Slot12DriveSnapshot {
        public string Key;
        public long Free,Total;
        public bool Ready;
    }
    class Slot12DiskPoint {
        public long Time {get;set;}
        public long Free {get;set;}
        public long Total {get;set;}
    }
    class Slot12DiskArchive {
        readonly Dictionary<string,List<Slot12DiskPoint>> trace;
        bool dirty;
        static readonly TimeSpan Horizon=TimeSpan.FromDays(7);
        const int Capacity=672;
        const long NoticeableChange=32L*1024*1024;
        public Slot12DiskArchive(Dictionary<string,List<Slot12DiskPoint>> initial=null){
            trace=initial??new Dictionary<string,List<Slot12DiskPoint>>(StringComparer.OrdinalIgnoreCase);
        }
        public List<Slot12DiskPoint> Points(string root,long now){
            List<Slot12DiskPoint> entries;
            return !trace.TryGetValue(root,out entries)||entries==null?new List<Slot12DiskPoint>():entries
                .Where(x=>x!=null&&x.Time>=now-Horizon.Ticks&&x.Time<=now&&x.Total>0&&x.Free>=0&&x.Free<=x.Total)
                .OrderBy(x=>x.Time).Take(Capacity).ToList();
        }
        public static long? Delta(long free,List<Slot12DiskPoint> points){
            return points.Count<2?(long?)null:free-points[points.Count-2].Free;
        }
        public void Add(string root,long now,long free,long total){
            if(String.IsNullOrEmpty(root)||total<=0||free<0||free>total)return;
            var entries=Points(root,now);
            var prior=entries.LastOrDefault();
            if(prior!=null&&prior.Total!=total)entries.Clear(); // a replaced drive letter is a new series
            else if(prior!=null){
                long gap=now-prior.Time;
                if(gap<TimeSpan.FromSeconds(20).Ticks ||
                    (prior.Free==free&&gap<TimeSpan.FromMinutes(15).Ticks) ||
                    (Math.Abs(prior.Free-free)<NoticeableChange&&gap<TimeSpan.FromMinutes(3).Ticks))return;
            }
            entries.Add(new Slot12DiskPoint{Time=now,Free=free,Total=total});
            if(entries.Count>Capacity)entries.RemoveAt(0);
            trace[root]=entries;
            dirty=true;
        }
        public static Slot12DiskArchive Read(string path){
            try{
                var info=new FileInfo(path);
                if(info.Exists&&info.Length<=384*1024)
                    return new Slot12DiskArchive(new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string,List<Slot12DiskPoint>>>(File.ReadAllText(path)));
            }catch(Exception e){if(!Slot12NormalReadFailure(e))throw;}
            return new Slot12DiskArchive();
        }
        public void Save(string path){
            if(!dirty)return;
            string temp=null;
            try{
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
                var data=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(trace);
                if(data.Length>384*1024)return;
                File.WriteAllText(temp,data);
                if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
                dirty=false;
            }catch(Exception e){if(!Slot12NormalReadFailure(e))throw;}
            finally{if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
        }
    }
    static Slot12DriveSnapshot Slot12ReadDrive(string key){
        var info=new Slot12DriveSnapshot{Key=key};
        try {
            var drive=new DriveInfo(key+"\\");
            if(drive.DriveType!=DriveType.Fixed||!drive.IsReady)return info;
            info.Free=Math.Max(0,drive.TotalFreeSpace);
            info.Total=drive.TotalSize;
            info.Ready=info.Total>0&&info.Free<=info.Total;
        }catch(Exception e){if(!Slot12NormalReadFailure(e))throw;}
        return info;
    }
    DateTime slot12NextArchiveSave;
    async void Slot12PollDisks(string[] roots){
        slot12DiskBusy=true;slot12NextDisk=DateTime.UtcNow.AddSeconds(24);
        var gate=BackgroundWorkToken;
        var path=Path.Combine(folder,"disk-history-v1.json");
        var before=slot12Archive;
        try {
            var result=await Task.Run(()=>{
                var archive=before??Slot12DiskArchive.Read(path);
                var readings=roots.Where(root=>root.Length>0&&!gate.IsCancellationRequested).Select(Slot12ReadDrive).ToArray();
                return Tuple.Create(archive,readings);
            });
            if(gate.IsCancellationRequested||!Slot12SystemCanWork())return;
            slot12Archive=result.Item1;
            var now=DateTime.UtcNow;
            foreach(var reading in result.Item2){
                slot12Disks[reading.Key]=reading;
                if(reading.Ready)slot12Archive.Add(reading.Key,now.Ticks,reading.Free,reading.Total);
            }
            Slot12SystemPublish(Slot12DiskId,null);
            if(now>=slot12NextArchiveSave){
                slot12NextArchiveSave=now.AddMinutes(2);
                var archive=slot12Archive;
                await Task.Run(()=>{if(!gate.IsCancellationRequested)archive.Save(path);});
            }
        }catch(Exception e){if(!Slot12NormalReadFailure(e))throw;}
        finally{slot12DiskBusy=false;}
    }
    static string Slot12DiskSize(long bytes){
        return (bytes/(1024d*1024*1024)).ToString("0.#",UiCulture)+L(" ГиБ"," GiB");
    }
    static Point[] Slot12DiskCurve(List<Slot12DiskPoint> trace){
        if(trace.Count<2)return new Point[0];
        var first=trace[0].Time;var range=Math.Max(1L,trace[trace.Count-1].Time-first);
        double min=trace.Min(x=>x.Free),max=trace.Max(x=>x.Free);
        double height=Math.Max(1024d*1024*256,max-min);
        return trace.Select(x=>new Point(5+250d*(x.Time-first)/range,28-23*(x.Free-min)/height)).ToArray();
    }
    void Slot12DiskOptions(StackPanel host,Placement draft,Action repaint){
        var title=Label(L("Буква локального диска","Local drive letter"),12,StudioMuted);
        host.Children.Add(title);
        var field=new TextBox{Text=Slot12DiskRoot(draft),MaxLength=3,Margin=new Thickness(0,3,0,3),MinHeight=27};
        AutomationProperties.SetName(field,title.Text);host.Children.Add(field);
        var error=Label("",11,StudioError);host.Children.Add(error);
        field.TextChanged+=(sender,args)=>{
            var raw=field.Text.Trim();
            var normalized=Slot12DiskLetter(raw);
            error.Text=raw.Length!=0&&normalized.Length==0?L("Введите букву, например C:","Enter a letter such as C:"):"";
            draft.Extra.Values["disk.root"]=normalized.Length>0?normalized:raw;
            if(repaint!=null)repaint();
        };
        host.Children.Add(GuideText(L("Только локальные диски. Slot не читает содержимое файлов. Последние замеры хранятся на этом ПК.",
            "Local fixed drives only. Slot does not read files. Recent space readings stay on this PC."),12,StudioMuted));
    }
    void BuildSlot12Disk(StackPanel host,Placement pos,bool preview){
        var headline=Slot12SystemText(pos,L("Место на диске","Disk space"),16,"heading",preview);
        headline.FontWeight=FontWeights.SemiBold;host.Children.Add(MarkWidgetMoveRole(headline,"widget-heading"));
        var size=Slot12SystemText(pos,"",23,"accent",preview);host.Children.Add(MarkWidgetMoveRole(size,"widget-metric"));
        var delta=Slot12SystemText(pos,"",11,"text",preview);host.Children.Add(MarkWidgetMoveRole(delta,"widget-caption"));
        var graph=new Polyline{Stroke=ThemeWidgetAccent(pos),StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round};
        var area=new Canvas{Width=260,Height=33,ClipToBounds=true};
        area.Children.Add(graph);
        host.Children.Add(MarkWidgetMoveRole(new Viewbox{Child=area,Stretch=Stretch.Uniform,MaxHeight=37,Margin=new Thickness(0,2,0,0)},"widget-graphic"));
        Action render=()=>{
            var key=Slot12DiskRoot(pos);
            const long GiB=1024L*1024*1024;
            var drive=preview?new Slot12DriveSnapshot{Ready=true,Key=key,Free=148*GiB,Total=512*GiB}:null;
            if(!preview&&!slot12Disks.TryGetValue(key,out drive))drive=null;
            headline.Text=L("Место на диске","Disk space")+(key.Length>0?" · "+key:"");
            headline.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));
            size.Foreground=graph.Stroke=WidgetBrush(pos,"accent",ThemeWidgetAccent(pos));
            delta.Foreground=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
            size.Text=drive!=null&&drive.Ready?Slot12DiskSize(drive.Free)+" / "+Slot12DiskSize(drive.Total):"—";
            var now=DateTime.UtcNow.Ticks;
            var points=preview?new List<Slot12DiskPoint>{new Slot12DiskPoint{Time=now-30000,Free=124*GiB,Total=512*GiB},
                new Slot12DiskPoint{Time=now-20000,Free=130*GiB,Total=512*GiB},new Slot12DiskPoint{Time=now-10000,Free=123*GiB,Total=512*GiB},
                new Slot12DiskPoint{Time=now,Free=148*GiB,Total=512*GiB}}:
                slot12Archive==null?new List<Slot12DiskPoint>():slot12Archive.Points(key,now);
            var change=drive!=null&&drive.Ready?Slot12DiskArchive.Delta(drive.Free,points):null;
            delta.Text=drive==null?key.Length==0?L("Укажи букву диска","Choose a drive letter"):L("Ожидание замера","Waiting for a reading"):
                !drive.Ready?L("Локальный диск недоступен","Local drive unavailable"):
                !change.HasValue?L("История ещё собирается","Building space history"):
                change.Value==0?L("Без изменений с прошлого замера","No change since the prior reading"):
                (change.Value>0?"+":"−")+Slot12DiskSize(Math.Abs(change.Value))+" · "+L("с прошлого замера","since the prior reading");
            graph.Points=new PointCollection(drive!=null&&drive.Ready?Slot12DiskCurve(points):new Point[0]);
        };
        render();
        if(!preview)Slot12SystemObserve(host,pos,Slot12DiskId,value=>render());
    }
    void CheckSlot12System(){
        CheckStudio(Slot12DiskLetter(" c:\\ ")=="C:"&&Slot12DiskLetter("\\\\host\\share")==""&&Slot12DiskLetter("D:folder")=="",
            "Disk widget accepts a local drive letter, not remote paths");
        var history=new Slot12DiskArchive();long now=DateTime.UtcNow.Ticks;long stride=TimeSpan.FromMinutes(1).Ticks;
        history.Add("C:",now-stride*5,40,90);history.Add("C:",now-stride,65,90);history.Add("C:",now-stride+2,43,90);
        var points=history.Points("C:",now);
        CheckStudio(points.Count==2&&Slot12DiskArchive.Delta(65,points)==25&&Slot12DiskCurve(points).Length==2,
            "Space histories show positive freed-space changes and pace samples");
        history.Add("C:",now,120,200);
        CheckStudio(history.Points("C:",now).Count==1&&Slot12Audio.Unit(Double.PositiveInfinity)==0&&Slot12Percent(.854)==85,
            "Changed volume capacity resets history and audio levels are clamped");
        var quiet=new Slot12Audio.MicSnapshot{Id="test",Name="USB",Peak=.20};
        var loud=new Slot12Audio.MicSnapshot{Id="test",Name="USB",Peak=.80};
        var muted=new Slot12Audio.MicSnapshot{Id="test",Name="USB",Muted=true};
        CheckStudio(!Slot12MicDetailsChanged(quiet,loud)&&Slot12MicDetailsChanged(loud,muted)&&
            Slot12MicDetailsChanged(muted,null)&&Slot12MicDetailsChanged(loud,new Slot12Audio.MicSnapshot{Id="test",Name="USB"}),
            "Mic peak-only changes leave labels alone; mute, availability and meter loss repaint");
        var disk=new Slot12SystemObservation{Kind=Slot12DiskId,Placement=new Placement()};
        var mic=new Slot12SystemObservation{Kind=Slot12MicId,Placement=new Placement()};
        mic.Placement.Extra.Flags["mic.meter"]=true;
        CheckStudio(Slot12SystemInterval(new[]{disk})==Slot12SlowSystemPoll&&
            Slot12SystemInterval(new[]{disk,mic})==Slot12MeterSystemPoll,
            "Fast system polling is reserved for an enabled input-level meter");
        var registered=new Dictionary<string,Slot12Card>();RegisterSlot12System(registered);
        foreach(var id in new[]{Slot12DiskId,Slot12MixerId,Slot12MicId}){
            var draft=new Placement();var card=registered[id];var preview=card.Preview(draft);
            CheckStudio(preview!=null&&StudioTestChildren(preview).OfType<TextBlock>().Any(),"Fixture preview without real sampling: "+id);
        }
    }
}
