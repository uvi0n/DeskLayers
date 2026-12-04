using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

public sealed class PulseOptions {
    public bool ShowCpu=true,ShowGpu=true,ShowRam=true,ShowTemperature=true;
    public bool ShowCpuTemperature,ShowBoardTemperature,ShowVram,ShowSystemDisk,ShowUptime;
    public PulseOptions Copy(){return (PulseOptions)MemberwiseClone();}
    public bool Shows(int index){
        switch(index){
            case 0:return ShowCpu;case 1:return ShowGpu;case 2:return ShowRam;case 3:return ShowTemperature;
            case 4:return ShowCpuTemperature;case 5:return ShowBoardTemperature;case 6:return ShowVram;case 7:return ShowSystemDisk;
            case 8:return ShowUptime;default:return false;
        }
    }
    public void Set(int index,bool value){
        switch(index){
            case 0:ShowCpu=value;break;case 1:ShowGpu=value;break;case 2:ShowRam=value;break;case 3:ShowTemperature=value;break;
            case 4:ShowCpuTemperature=value;break;case 5:ShowBoardTemperature=value;break;case 6:ShowVram=value;break;
            case 7:ShowSystemDisk=value;break;case 8:ShowUptime=value;break;
        }
    }
}

public partial class Desk {
    const int PulseMetricCount=9;
    static readonly string[] PulseMetrics={"cpu","gpu","ram","gpu-temp","cpu-temp","board-temp","vram","disk-free","uptime"};
    readonly PulseReader pulseReader=new PulseReader();
    double?[] pulseSnapshot=new double?[PulseMetricCount];
    ulong pulseMemoryUsed,pulseMemoryTotal,pulseVramUsed,pulseVramTotal;
    double? pulseCpuTemperature,pulseBoardTemperature;
    PulseOptions pulseInspectorOptions;
    bool pulseThermalBusy;
    DateTime pulseThermalNext;
    readonly Dictionary<Window,double> pulseMinimumHeights=new Dictionary<Window,double>();
    static readonly string[] PulseDefaultColors={"#FF72DBBD","#FF8BB9FD","#FFC4ADFA","#FFFFC985","#FFFFC985","#FFFFC985","#FF8BB9FD","#FFC4ADFA","#FF72DBBD"};
    TextBlock pulseHeading;
    PulseRow[] pulseRows;
    Action repaintPulseInspector;
    long nextPulseSample;
    bool pulseSampling;
    sealed class PulseRow {
        public DockPanel Panel;
        public TextBlock Label,Value;
        public PulseGauge Gauge;
    }
    sealed class PulseGauge : FrameworkElement {
        Brush fill,rail;
        double? ratio;
        public double? Ratio{get{return ratio;}}
        public void Set(double? value,Brush accent,Brush track){
            var next=PulseFraction(value);
            if(ratio==next&&ReferenceEquals(fill,accent)&&ReferenceEquals(rail,track))return;
            ratio=next;fill=accent;rail=track;InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc){
            var width=ActualWidth;var height=ActualHeight;
            if(width<1||height<1)return;
            double radius=height/2;
            dc.DrawRoundedRectangle(rail,null,new Rect(0,0,width,height),radius,radius);
            if(ratio.HasValue&&ratio.Value>0){
                double length=width*ratio.Value;
                dc.DrawRoundedRectangle(fill,null,new Rect(0,0,length,height),Math.Min(radius,length/2),radius);
            }
        }
    }
    static double? PulseFraction(double? value){
        return value.HasValue&&!Double.IsNaN(value.Value)&&!Double.IsInfinity(value.Value)?
            (double?)Math.Max(0,Math.Min(1,value.Value/100.0)):null;
    }
    static string PulseRamDetail(ulong used,ulong total){
        const double gib=1024.0*1024*1024;
        if(total==0||used>total)return null;
        return String.Format(UiCulture,L("Используется {0:0.#} из {1:0.#} ГиБ","{0:0.#} of {1:0.#} GiB used"),used/gib,total/gib);
    }
    static string PulseShortLabel(int i){
        switch(i){
            case 0:return "CPU";case 1:return "GPU";case 2:return L("ОЗУ","RAM");case 3:return L("Темп. GPU","GPU temp");
            case 4:return L("Темп. CPU","CPU temp");case 5:return L("Плата","Board");case 6:return "VRAM";
            case 7:return L("Диск","Disk");default:return L("Аптайм","Uptime");
        }
    }

    static PulseOptions PulseSettings(Placement pos){return pos.Pulse??(pos.Pulse=new PulseOptions());}
    static string PulseMetricLabel(int i){
        switch(i){
            case 0:return L("Процессор","CPU");case 1:return L("Видеокарта","GPU");case 2:return L("Оперативная память","Memory");
            case 3:return L("Температура GPU","GPU temperature");case 4:return L("Температура CPU","CPU temperature");
            case 5:return L("Температура материнской платы","Motherboard temperature");case 6:return L("Видеопамять NVIDIA","NVIDIA video memory");
            case 7:return L("Свободно на системном диске","Free on system drive");default:return L("С последнего запуска Windows","Windows uptime");
        }
    }
    static string FormatPulseValue(int i,double? value){
        if(!value.HasValue||Double.IsNaN(value.Value)||Double.IsInfinity(value.Value))return "—";
        if(i==8){
            var minutes=(int)Math.Max(0,Math.Min(52560000,value.Value));
            if(minutes>=1440)return String.Format(UiCulture,L("{0} д {1} ч","{0} d {1} h"),minutes/1440,minutes/60%24);
            return String.Format(UiCulture,L("{0} ч {1:00} м","{0} h {1:00} m"),minutes/60,minutes%60);
        }
        if(i==7)return Math.Round(value.Value).ToString("0",UiCulture)+L(" ГиБ"," GiB");
        return Math.Round(value.Value).ToString("0",UiCulture)+(i>=3&&i<=5?" °C":"%");
    }
    string PulseBlockValue(string metric){
        int i=Array.IndexOf(PulseMetrics,metric);
        return i<0?"—":FormatPulseValue(i,PulseReading(i,null));
    }
    double? PulseReading(int i,double?[] sample){
        if(sample!=null)return i<sample.Length?sample[i]:null;
        return i==4?pulseCpuTemperature:i==5?pulseBoardTemperature:pulseSnapshot[i];
    }
    void PulseFitEnabledRows(Placement pos,TextBlock heading){
        var host=Window.GetWindow(heading);
        if(host==null||!tiles.ContainsValue(host))return;
        double original;
        if(!pulseMinimumHeights.TryGetValue(host,out original)){
            original=host.MinHeight;pulseMinimumHeights[host]=original;
            host.Closed+=(sender,args)=>pulseMinimumHeights.Remove(host);
        }
        int count=Enumerable.Range(0,PulseMetricCount).Count(PulseSettings(pos).Shows);
        double minimum=count<=4?original:Math.Max(original,74+28*count);
        if(Math.Abs(host.MinHeight-minimum)>.5)host.MinHeight=minimum;
    }
    PulseRow NewPulseRow(StackPanel owner,int i){
        var row=new PulseRow{
            Panel=new DockPanel{Name="PulseMetric"+i,Margin=new Thickness(0,3,0,2),MinHeight=18},
            Label=Label(PulseShortLabel(i),11,StudioText),
            Value=Label("",14,StudioText),
            Gauge=new PulseGauge{Name="PulseGauge"+i,Height=6,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,8,0)}
        };
        row.Label.Margin=new Thickness(0);row.Value.Margin=new Thickness(0);row.Label.MinWidth=59;row.Label.VerticalAlignment=VerticalAlignment.Center;
        row.Value.FontWeight=FontWeights.SemiBold;row.Value.MinWidth=53;row.Value.TextAlignment=TextAlignment.Right;
        row.Value.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(row.Label,Dock.Left);DockPanel.SetDock(row.Value,Dock.Right);
        row.Panel.Children.Add(MarkWidgetMoveRole(row.Label,IndexedMoveRole("widget-label-",i)));row.Panel.Children.Add(MarkWidgetMoveRole(row.Value,IndexedMoveRole("widget-value-",i)));row.Panel.Children.Add(MarkWidgetMoveRole(row.Gauge,IndexedMoveRole("widget-detail-",i)));
        owner.Children.Add(row.Panel);
        return row;
    }
    void PaintPulseRows(Placement pos,TextBlock heading,PulseRow[] rows,double?[] sample=null) {
        var settings=PulseSettings(pos);
        if(sample==null)PulseFitEnabledRows(pos,heading);
        heading.Text=L("Пульс ПК","PC pulse");
        heading.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));
        int i=0;
        foreach(var row in rows){
            row.Panel.Visibility=settings.Shows(i)?Visibility.Visible:Visibility.Collapsed;
            row.Label.Text=PulseShortLabel(i);row.Label.Foreground=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
            var reading=PulseReading(i,sample);
            row.Value.Text=i==6&&sample==null&&pulseVramTotal>0?String.Format(UiCulture,L("{0:0.#} / {1:0.#} ГиБ","{0:0.#} / {1:0.#} GiB"),
                pulseVramUsed/1073741824.0,pulseVramTotal/1073741824.0):FormatPulseValue(i,reading);
            var accent=WidgetBrush(pos,PulseMetrics[i],ColorBrush(PulseDefaultColors[i]));
            row.Value.Foreground=accent;
            row.Gauge.Visibility=ShowIf(i<3||i==6);
            row.Gauge.Set(i<3||i==6?reading:null,accent,ColorBrush("#36737F90"));
            var help=!reading.HasValue?(i==4||i==5?L("Нет показаний. Нужен запущенный Libre Hardware Monitor или Open Hardware Monitor с подходящим датчиком.",
                "No reading. Run Libre Hardware Monitor or Open Hardware Monitor with a supported sensor."):
                L("Нет данных от устройства","No reading from the device")):
                i==2&&sample==null?PulseRamDetail(pulseMemoryUsed,pulseMemoryTotal):
                i==1?L("Загрузка самого занятого графического движка","Utilization of the busiest graphics engine"):
                i==3?L("Температура самого горячего доступного датчика NVIDIA","Temperature of the hottest available NVIDIA sensor"):
                i==6?L("Выделенная видеопамять наиболее заполненной NVIDIA-карты","Dedicated video memory of the busiest NVIDIA card by memory usage"):null;
            row.Panel.ToolTip=help??PulseMetricLabel(i);
            System.Windows.Automation.AutomationProperties.SetName(row.Panel,PulseMetricLabel(i)+": "+row.Value.Text);
            i++;
        }
    }
    void BuildPulseWidget(StackPanel host,Placement pos){
        pulseHeading=StudioTitle(L("Пульс ПК","PC pulse"),16);host.Children.Add(MarkWidgetMoveRole(pulseHeading,"widget-heading"));
        pulseRows=new PulseRow[PulseMetricCount];
        for(int i=0;i<PulseMetricCount;i++)pulseRows[i]=NewPulseRow(host,i);
        PaintPulseWidget(pos);
    }
    void PaintPulseWidget(Placement pos){if(pulseRows!=null)PaintPulseRows(pos,pulseHeading,pulseRows);}
    FrameworkElement PulseWidgetPreview(Placement draft,double?[] sample=null){
        var body=new StackPanel{Width=235};var heading=StudioTitle(L("Пульс ПК","PC pulse"),16);body.Children.Add(MarkWidgetMoveRole(MarkDraftRole(heading,"heading text"),"widget-heading"));
        var rows=new PulseRow[PulseMetricCount];for(int i=0;i<PulseMetricCount;i++){
            rows[i]=NewPulseRow(body,i);
            MarkDraftRole(rows[i].Label,"text");
            MarkDraftRole(rows[i].Value,PulseMetrics[i]+" accent");
        }
        PaintPulseRows(draft,heading,rows,sample);
        return body;
    }
    void AddPulseOptions(StackPanel box,Placement draft,Action redraw){
        var options=PulseSettings(draft);
        var group=new StackPanel();
        box.Children.Add(group);
        var extras=new StackPanel();
        for(int i=0;i<PulseMetricCount;i++){
            int index=i;
            var input=new CheckBox{Name="PulseShowMetric"+index,Content=PulseMetricLabel(index),IsChecked=options.Shows(index),Foreground=StudioText,Margin=new Thickness(0,4,0,4)};
            input.Checked+=delegate{options.Set(index,true);redraw();if(index>=4)RefreshPulseReadings();};
            input.Unchecked+=delegate{options.Set(index,false);redraw();};
            (i<4?group:extras).Children.Add(input);
        }
        extras.Children.Add(GuideText(L("CPU и плата: нужен запущенный монитор датчиков. Без показаний будет «—».",
            "CPU and board: a running hardware monitor is required. Missing readings show —."),11,StudioMuted));
        const string releasePage="https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/latest";
        var download=StudioButton(L("Скачать Libre Hardware Monitor ↗","Download Libre Hardware Monitor ↗"),()=>{
            if(!IsDesignSelfTest&&!IsDesignPreview)OpenDeskLink(releasePage);
        });
        download.Name="PulseSensorProviderDownload";
        download.ToolTip=L("Откроется официальный релиз на GitHub. Slot ничего не устанавливает.",
            "Opens the official GitHub release. Slot does not install anything.");
        extras.Children.Add(download);
        group.Children.Add(new Expander{Header=L("Дополнительные датчики","More sensors"),Content=extras,Foreground=StudioText,Margin=new Thickness(0,6,0,0),
            IsExpanded=Enumerable.Range(4,PulseMetricCount-4).Any(options.Shows)});
        Action repaint=()=>redraw();
        var refresh=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(2)};
        refresh.Tick+=delegate{if(IsVisible)RefreshPulseReadings();};
        group.Loaded+=delegate{
            repaintPulseInspector=repaint;pulseInspectorOptions=options;
            if(!IsDesignSelfTest){RefreshPulseReadings();refresh.Start();}
        };
        group.Unloaded+=delegate{refresh.Stop();if(repaintPulseInspector==repaint){repaintPulseInspector=null;pulseInspectorOptions=null;}};
    }
    bool PulseExtraRequested(int index){
        return pulseInspectorOptions!=null&&IsVisible&&pulseInspectorOptions.Shows(index)||
            !studioFocus&&WidgetInstances("pulse").Any(id=>p.Layout[id].Visible&&PulseSettings(p.Layout[id]).Shows(index));
    }
    void RepaintPulseReadings(){
        PaintReplicaReadouts("pulse");
        Placement live;if(p.Layout.TryGetValue("pulse",out live)&&live.Visible&&!studioFocus)PaintPulseWidget(live);
        if(repaintPulseInspector!=null)repaintPulseInspector();
        RefreshCustomWidgetReadouts();
    }
    void RefreshPulseThermals(){
        if(pulseThermalBusy||DateTime.UtcNow<pulseThermalNext||!(PulseExtraRequested(4)||PulseExtraRequested(5)))return;
        pulseThermalBusy=true;
        ThreadPool.QueueUserWorkItem(delegate{
            Tuple<double?,double?> result;
            try{result=ReadPulseThermals();}
            catch(Exception){result=Tuple.Create<double?,double?>(null,null);}
            if(Dispatcher.HasShutdownStarted||Dispatcher.HasShutdownFinished)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                pulseThermalBusy=false;
                pulseThermalNext=DateTime.UtcNow.AddSeconds(result.Item1.HasValue||result.Item2.HasValue?10:60);
                if(quitting||fullscreenPaused)return;
                if(pulseCpuTemperature==result.Item1&&pulseBoardTemperature==result.Item2)return;
                pulseCpuTemperature=result.Item1;pulseBoardTemperature=result.Item2;RepaintPulseReadings();
            }),DispatcherPriority.Background);
        });
    }
    void RefreshPulseReadings(){
        if(quitting||fullscreenPaused||IsDesignSelfTest||IsDesignPreview)return;
        RefreshPulseThermals();
        if(pulseSampling||System.Diagnostics.Stopwatch.GetTimestamp()<nextPulseSample)return;
        bool vram=PulseExtraRequested(6),disk=PulseExtraRequested(7),uptime=PulseExtraRequested(8);
        nextPulseSample=System.Diagnostics.Stopwatch.GetTimestamp()+2*System.Diagnostics.Stopwatch.Frequency;
        pulseSampling=true;
        ThreadPool.QueueUserWorkItem(delegate{
            double?[] next;
            ulong memoryUsed=0,memoryTotal=0,vramUsed=0,vramTotal=0;
            try{next=pulseReader.Read(vram,disk,uptime,out memoryUsed,out memoryTotal,out vramUsed,out vramTotal);}
            catch(Exception){next=new double?[PulseMetricCount];}
            if(Dispatcher.HasShutdownStarted||Dispatcher.HasShutdownFinished)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                pulseSampling=false;
                if(quitting||fullscreenPaused)return;
                bool changed=pulseMemoryUsed!=memoryUsed||pulseMemoryTotal!=memoryTotal||pulseVramUsed!=vramUsed||pulseVramTotal!=vramTotal;
                pulseMemoryUsed=memoryUsed;pulseMemoryTotal=memoryTotal;pulseVramUsed=vramUsed;pulseVramTotal=vramTotal;
                for(int i=0;i<PulseMetricCount;i++)if(next[i].HasValue!=pulseSnapshot[i].HasValue||
                    (next[i].HasValue&&Math.Round(next[i].Value)!=Math.Round(pulseSnapshot[i].Value))){changed=true;break;}
                if(!changed)return;
                pulseSnapshot=next;RepaintPulseReadings();
            }),System.Windows.Threading.DispatcherPriority.Background);
        });
    }
    void CheckPulseWidget(){
        var values=PickPulseThermals(new[]{
            new PulseTemperatureInput("/intelcpu/0/temperature/1","CPU Core #1",73),
            new PulseTemperatureInput("/intelcpu/0/temperature/5","CPU Package",64),
            new PulseTemperatureInput("/lpc/chip/temperature/2","Motherboard",41),
            new PulseTemperatureInput("/lpc/chip/temperature/3","AUX",96),
            new PulseTemperatureInput("/lpc/chip/temperature/4","CPU",91),
            new PulseTemperatureInput("/gpu-nvidia/0/temperature/0","CPU Package",99),
            new PulseTemperatureInput("/intelcpu/0/temperature/9","CPU Package",Double.NaN)
        });
        var amd=PickPulseThermals(new[]{new PulseTemperatureInput("/amd17cpu/0/temperature/0","Core (Tctl/Tdie)",59)});
        CheckStudio(values.Item1==64&&values.Item2==41&&amd.Item1==59&&!amd.Item2.HasValue&&
            !PickPulseThermals(new[]{new PulseTemperatureInput("/lpc/chip/temperature/0","CPU",61)}).Item1.HasValue,
            "CPU package and named motherboard readings never use GPU or ambiguous auxiliary temperatures");
        var extra=new PulseOptions();
        CheckStudio(!extra.ShowCpuTemperature&&!extra.ShowSystemDisk,"Existing compact Pulse layouts keep their original four rows");
        extra.Set(4,true);extra.Set(6,true);extra.Set(8,true);
        var saved=json.Deserialize<PulseOptions>(json.Serialize(extra.Copy()));
        CheckStudio(saved.Shows(4)&&saved.Shows(6)&&saved.Shows(8)&&!saved.Shows(5)&&FormatPulseValue(4,64)=="64 °C"&&
            FormatPulseValue(7,222).StartsWith("222 ")&&FormatPulseValue(8,78).Contains("18"),
            "Extra Pulse sensors are independent, persistent and use meaningful units");
        CheckStudio(PulseReader.CpuPercent(20,30,40)==(100.0*50/70)&&!PulseReader.CpuPercent(1,0,0).HasValue&&
            !PulseReader.CpuPercent(50,10,5).HasValue,"PC pulse reports CPU deltas only when valid");
        var p0=new Placement();var cfg=PulseSettings(p0);var box=new StackPanel();AddPulseOptions(box,p0,()=>{});
        ((CheckBox)((StackPanel)box.Children[0]).Children[1]).IsChecked=false;
        CheckStudio(StudioTestChildren(box).OfType<Button>().Any(button=>button.Name=="PulseSensorProviderDownload"&&button.ToolTip!=null),
            "Additional Pulse sensors give a clear link to the hardware monitor release without auto-installation");
        var copy=json.Deserialize<PulseOptions>(json.Serialize(cfg.Copy()));
        var preview=(StackPanel)PulseWidgetPreview(p0);
        CheckStudio(StudioTestChildren(preview).OfType<TextBlock>().Any(x=>DraftRole(x)=="cpu accent")&&
            StudioTestChildren(preview).OfType<TextBlock>().Any(x=>DraftRole(x)=="heading text"),"Pulse preview selects individual metric and heading colors");
        CheckStudio(!copy.ShowGpu&&copy.ShowCpu&&((DockPanel)preview.Children[2]).Visibility==Visibility.Collapsed&&
            FormatPulseValue(3,null)=="—","PC pulse preserves individual metric toggles and missing-data state");
        var demo=(StackPanel)PulseWidgetPreview(new Placement(),new double?[]{62,41,0,null});
        var gauges=StudioTestChildren(demo).OfType<PulseGauge>().ToArray();
        CheckStudio(gauges.Length==PulseMetricCount&&gauges[0].Ratio==.62&&gauges[1].Ratio==.41&&gauges[2].Ratio==0&&
            gauges[3].Ratio==null&&gauges[3].Visibility==Visibility.Collapsed&&PulseFraction(null)==null&&PulseFraction(Double.NaN)==null&&
            PulseFraction(1000)==1&&PulseRamDetail(8UL<<30,16UL<<30).Contains("8")&&PulseRamDetail(3,2)==null,
            "Pulse load gauges reflect measured percentages, preserve zero, and do not invent missing or temperature percentages");
    }

    sealed class PulseTemperatureInput {
        public readonly string Id,Name;
        public readonly double Value;
        public PulseTemperatureInput(string id,string name,double value){Id=(id??"").Trim().ToLowerInvariant();Name=(name??"").Trim().ToLowerInvariant();Value=value;}
    }
    static Tuple<double?,double?> PickPulseThermals(IEnumerable<PulseTemperatureInput> sensors){
        double? cpu=null,board=null;int priority=0;
        foreach(var sensor in sensors){
            if(Double.IsNaN(sensor.Value)||Double.IsInfinity(sensor.Value)||sensor.Value<=0||sensor.Value>150||
                sensor.Id.IndexOf("/temperature/",StringComparison.Ordinal)<0)continue;
            if(sensor.Id.StartsWith("/intelcpu/",StringComparison.Ordinal)||sensor.Id.StartsWith("/amdcpu/",StringComparison.Ordinal)||
                sensor.Id.StartsWith("/amd17cpu/",StringComparison.Ordinal)||sensor.Id.StartsWith("/amd10cpu/",StringComparison.Ordinal)||
                sensor.Id.StartsWith("/amd0fcpu/",StringComparison.Ordinal)||sensor.Id.StartsWith("/amd19cpu/",StringComparison.Ordinal)){
                int rank=sensor.Name=="cpu package"?3:sensor.Name=="core (tctl/tdie)"||sensor.Name=="cpu (tctl/tdie)"||
                    sensor.Name=="core (tdie)"||sensor.Name=="cpu (tdie)"?2:
                    sensor.Name.StartsWith("cpu core #",StringComparison.Ordinal)||sensor.Name.StartsWith("core #",StringComparison.Ordinal)?1:0;
                if(rank>0&&(rank>priority||rank==priority&&(!cpu.HasValue||sensor.Value>cpu.Value))){
                    cpu=sensor.Value;priority=rank;
                }
            }else if(sensor.Id.StartsWith("/lpc/",StringComparison.Ordinal)&&
                (sensor.Name=="motherboard"||sensor.Name=="mainboard"||sensor.Name=="system"||sensor.Name=="system temperature")){
                if(!board.HasValue||sensor.Value>board.Value)board=sensor.Value;
            }
        }
        return Tuple.Create(cpu,board);
    }
    static Tuple<double?,double?> ReadPulseThermals(){
        double? cpu=null,board=null;
        foreach(var scope in new[]{@"root\LibreHardwareMonitor",@"root\OpenHardwareMonitor"}){
            var sensors=new List<PulseTemperatureInput>();
            try{
                var options=new EnumerationOptions{ReturnImmediately=true,Rewindable=false,Timeout=TimeSpan.FromMilliseconds(850)};
                using(var query=new ManagementObjectSearcher(scope,"SELECT Name, Identifier, Value FROM Sensor WHERE SensorType='Temperature'",options))
                using(var result=query.Get()){
                    foreach(ManagementObject row in result)using(row){
                        if(sensors.Count>=160)break;
                        var value=row["Value"];
                        if(value is float||value is double)
                            sensors.Add(new PulseTemperatureInput(row["Identifier"] as string,row["Name"] as string,Convert.ToDouble(value,CultureInfo.InvariantCulture)));
                    }
                }
            }catch(ManagementException){}catch(System.Runtime.InteropServices.COMException){}catch(UnauthorizedAccessException){}
            var got=PickPulseThermals(sensors);
            if(!cpu.HasValue)cpu=got.Item1;
            if(!board.HasValue)board=got.Item2;
            if(cpu.HasValue&&board.HasValue)break;
        }
        return Tuple.Create(cpu,board);
    }

    sealed class PulseReader {
        [StructLayout(LayoutKind.Sequential)] struct FileTime {
            public uint Low,High;
            public ulong Value {get{return ((ulong)High<<32)|Low;}}
        }
        [StructLayout(LayoutKind.Sequential)] struct MemStat {
            public uint Size,Load;
            public ulong TotalPhysical,AvailablePhysical,TotalPage,AvailablePage,TotalVirtual,AvailableVirtual,ExtendedVirtual;
        }
        [StructLayout(LayoutKind.Sequential)] struct CounterItem {
            public IntPtr Name;
            public uint Status;
            public double Value;
        }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FileTime idle,out FileTime kernel,out FileTime user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStat data);
        [DllImport("kernel32.dll")] static extern ulong GetTickCount64();
        [DllImport("pdh.dll")] static extern uint PdhOpenQuery(IntPtr data,IntPtr user,out IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint PdhAddEnglishCounterW(IntPtr query,string path,IntPtr user,out IntPtr counter);
        [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern uint PdhGetFormattedCounterArrayW(IntPtr counter,uint format,ref uint bytes,out uint count,IntPtr buffer);
        [DllImport("pdh.dll")] static extern uint PdhCloseQuery(IntPtr query);

        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)] static extern IntPtr LoadLibraryExW(string path,IntPtr file,uint flags);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)] static extern IntPtr GetProcAddress(IntPtr library,string function);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr library);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvInit();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvCount(out uint count);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvHandle(uint index,out IntPtr handle);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvTemp(IntPtr handle,uint sensor,out uint degrees);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvUsage(IntPtr handle,out Utilization usage);
        [StructLayout(LayoutKind.Sequential)] struct Utilization {public uint Gpu,Memory;}
        [StructLayout(LayoutKind.Sequential)] struct NvMem {public ulong Total,Free,Used;}
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NvMemory(IntPtr handle,out NvMem data);

        ulong idleBefore,kernelBefore,userBefore;
        bool cpuPrimed;
        IntPtr query,counter;
        DateTime retryGpu;
        long lastRead;
        bool triedNv;
        readonly List<IntPtr> nvDevices=new List<IntPtr>();
        NvTemp temperature;
        NvUsage utilization;
        NvMemory videoMemory;
        static T NvSymbol<T>(IntPtr lib,string symbol) where T:class {
            IntPtr ptr=GetProcAddress(lib,symbol);return ptr==IntPtr.Zero?null:Marshal.GetDelegateForFunctionPointer(ptr,typeof(T)) as T;
        }
        void FindNv(){
            if(triedNv)return;
            triedNv=true;
            foreach(string path in new[]{Path.Combine(Environment.SystemDirectory,"nvml.dll"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"NVIDIA Corporation","NVSMI","nvml.dll")}){
                if(!Path.IsPathRooted(path)||!File.Exists(path))continue;
                IntPtr lib=LoadLibraryExW(path,IntPtr.Zero,0x00000100U|0x00000800U);
                if(lib==IntPtr.Zero)continue;
                var init=NvSymbol<NvInit>(lib,"nvmlInit_v2");var shutdown=NvSymbol<NvInit>(lib,"nvmlShutdown");
                var count=NvSymbol<NvCount>(lib,"nvmlDeviceGetCount_v2");var handle=NvSymbol<NvHandle>(lib,"nvmlDeviceGetHandleByIndex_v2");
                if(init==null||shutdown==null||count==null||handle==null||init()!=0){FreeLibrary(lib);continue;}
                uint n;
                if(count(out n)==0)for(uint i=0;i<Math.Min(n,16U);i++){
                    IntPtr device;if(handle(i,out device)==0&&device!=IntPtr.Zero)nvDevices.Add(device);
                }
                temperature=NvSymbol<NvTemp>(lib,"nvmlDeviceGetTemperature");utilization=NvSymbol<NvUsage>(lib,"nvmlDeviceGetUtilizationRates");
                videoMemory=NvSymbol<NvMemory>(lib,"nvmlDeviceGetMemoryInfo");
                if(nvDevices.Count>0&&(temperature!=null||utilization!=null||videoMemory!=null))return; // Keep module loaded for its delegates.
                nvDevices.Clear();temperature=null;utilization=null;videoMemory=null;
                shutdown();FreeLibrary(lib);
            }
        }
        public static double? CpuPercent(ulong idle,ulong kernel,ulong user){
            double total=(double)kernel+user;
            return total<=0||idle>total?(double?)null:100.0*(total-idle)/total;
        }
        double? ReadCpu(){
            FileTime idle,kernel,user;
            if(!GetSystemTimes(out idle,out kernel,out user)){cpuPrimed=false;return null;}
            ulong a=idle.Value,b=kernel.Value,c=user.Value;
            double? result=cpuPrimed&&a>=idleBefore&&b>=kernelBefore&&c>=userBefore?CpuPercent(a-idleBefore,b-kernelBefore,c-userBefore):null;
            idleBefore=a;kernelBefore=b;userBefore=c;cpuPrimed=true;
            return result;
        }
        static double? ReadRam(out ulong used,out ulong total){
            used=total=0;
            var m=new MemStat{Size=(uint)Marshal.SizeOf(typeof(MemStat))};
            if(!GlobalMemoryStatusEx(ref m)||m.TotalPhysical==0||m.AvailablePhysical>m.TotalPhysical)return null;
            total=m.TotalPhysical;used=total-m.AvailablePhysical;
            return 100.0*used/total;
        }
        void ResetGpuQuery(){
            if(query!=IntPtr.Zero)PdhCloseQuery(query);
            query=IntPtr.Zero;counter=IntPtr.Zero;retryGpu=DateTime.UtcNow.AddSeconds(45);
        }
        double? ReadGpu(){
            if(query==IntPtr.Zero){
                if(DateTime.UtcNow<retryGpu)return null;
                if(PdhOpenQuery(IntPtr.Zero,IntPtr.Zero,out query)!=0||
                    PdhAddEnglishCounterW(query,@"\GPU Engine(*)\Utilization Percentage",IntPtr.Zero,out counter)!=0){ResetGpuQuery();return null;}
                if(PdhCollectQueryData(query)!=0)ResetGpuQuery();
                return null;
            }
            if(PdhCollectQueryData(query)!=0){ResetGpuQuery();return null;}
            uint bytes=0,count;
            if(PdhGetFormattedCounterArrayW(counter,0x200,ref bytes,out count,IntPtr.Zero)!=0x800007D2U||bytes==0||bytes>512*1024)return null;
            IntPtr buffer=Marshal.AllocHGlobal((int)bytes);
            try{
                if(PdhGetFormattedCounterArrayW(counter,0x200,ref bytes,out count,buffer)!=0)return null;
                int stride=Marshal.SizeOf(typeof(CounterItem));var engines=new Dictionary<string,double>(StringComparer.OrdinalIgnoreCase);
                for(int i=0;i<count&&i<bytes/stride;i++){
                    var row=(CounterItem)Marshal.PtrToStructure(IntPtr.Add(buffer,i*stride),typeof(CounterItem));
                    if(row.Status>1||Double.IsNaN(row.Value)||Double.IsInfinity(row.Value)||row.Name==IntPtr.Zero)continue;
                    string name=Marshal.PtrToStringUni(row.Name);int keyStart=name.IndexOf("luid_",StringComparison.OrdinalIgnoreCase);
                    if(keyStart<0)continue;
                    string engine=name.Substring(keyStart);double total;
                    engines.TryGetValue(engine,out total);
                    engines[engine]=Math.Min(100,total+Math.Max(0,row.Value));
                }
                double? busiest=null;foreach(double value in engines.Values)if(!busiest.HasValue||value>busiest.Value)busiest=value;
                return busiest;
            }finally{Marshal.FreeHGlobal(buffer);}
        }
        public double?[] Read(bool vram,bool disk,bool uptime,out ulong memoryUsed,out ulong memoryTotal,out ulong vramUsed,out ulong vramTotal){
            vramUsed=vramTotal=0;
            long tick=System.Diagnostics.Stopwatch.GetTimestamp();
            if(lastRead!=0&&tick-lastRead>12*System.Diagnostics.Stopwatch.Frequency){
                cpuPrimed=false;
                if(query!=IntPtr.Zero){PdhCloseQuery(query);query=IntPtr.Zero;counter=IntPtr.Zero;}
            }
            lastRead=tick;
            var next=new double?[PulseMetricCount];next[0]=ReadCpu();next[2]=ReadRam(out memoryUsed,out memoryTotal);next[1]=ReadGpu();
            FindNv();
            foreach(IntPtr device in nvDevices){
                uint value;
                if(temperature!=null&&temperature(device,0,out value)==0&&value<=150&&(!next[3].HasValue||value>next[3].Value))next[3]=value;
            }
            if(!next[1].HasValue&&utilization!=null)foreach(IntPtr device in nvDevices){
                Utilization use;
                if(utilization(device,out use)==0&&use.Gpu<=100&&(!next[1].HasValue||use.Gpu>next[1].Value))next[1]=use.Gpu;
            }
            if(vram&&videoMemory!=null){
                foreach(var device in nvDevices){
                    NvMem state;
                    if(videoMemory(device,out state)!=0||state.Total==0||state.Used>state.Total)continue;
                    var percent=100.0*state.Used/state.Total;
                    if(!next[6].HasValue||percent>next[6].Value){next[6]=percent;vramUsed=state.Used;vramTotal=state.Total;}
                }
            }
            if(disk)try{
                var root=Path.GetPathRoot(Environment.SystemDirectory);
                if(!String.IsNullOrEmpty(root)){
                    var drive=new DriveInfo(root);
                    if(drive.DriveType==DriveType.Fixed&&drive.IsReady)next[7]=drive.AvailableFreeSpace/1073741824.0;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
            if(uptime)next[8]=Math.Floor(GetTickCount64()/60000.0);
            return next;
        }
    }
}
