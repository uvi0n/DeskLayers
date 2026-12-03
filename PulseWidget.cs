using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

public sealed class PulseOptions {
    public bool ShowCpu=true,ShowGpu=true,ShowRam=true,ShowTemperature=true;
    public PulseOptions Copy(){return (PulseOptions)MemberwiseClone();}
    public bool Shows(int index){return index==0?ShowCpu:index==1?ShowGpu:index==2?ShowRam:ShowTemperature;}
    public void Set(int index,bool value){
        switch(index){case 0:ShowCpu=value;break;case 1:ShowGpu=value;break;case 2:ShowRam=value;break;case 3:ShowTemperature=value;break;}
    }
}

public partial class Desk {
    static readonly string[] PulseMetrics={"cpu","gpu","ram","gpu-temp"};
    readonly PulseReader pulseReader=new PulseReader();
    double?[] pulseSnapshot=new double?[4];
    ulong pulseMemoryUsed,pulseMemoryTotal;
    static readonly string[] PulseDefaultColors={"#FF72DBBD","#FF8BB9FD","#FFC4ADFA","#FFFFC985"};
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
    static string PulseShortLabel(int i){return i==0?"CPU":i==1?"GPU":i==2?L("ОЗУ","RAM"):L("Темп. GPU","GPU temp");}

    static PulseOptions PulseSettings(Placement pos){return pos.Pulse??(pos.Pulse=new PulseOptions());}
    static string PulseMetricLabel(int i){
        switch(i){case 0:return L("Процессор","CPU");case 1:return L("Видеокарта","GPU");case 2:return L("Оперативная память","Memory");default:return L("Температура GPU","GPU temperature");}
    }
    static string FormatPulseValue(int i,double? value){
        return value.HasValue&&!Double.IsNaN(value.Value)&&!Double.IsInfinity(value.Value)?
            Math.Round(value.Value).ToString("0",UiCulture)+(i==3?" °C":"%"):"—";
    }
    string PulseBlockValue(string metric){
        int i=Array.IndexOf(PulseMetrics,metric);
        return i<0?"—":FormatPulseValue(i,pulseSnapshot[i]);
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
        row.Panel.Children.Add(row.Label);row.Panel.Children.Add(row.Value);row.Panel.Children.Add(row.Gauge);
        owner.Children.Add(row.Panel);
        return row;
    }
    void PaintPulseRows(Placement pos,TextBlock heading,PulseRow[] rows,double?[] sample=null) {
        var readings=sample??pulseSnapshot;
        var settings=PulseSettings(pos);
        heading.Text=L("Пульс ПК","PC pulse");
        heading.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));
        int i=0;
        foreach(var row in rows){
            row.Panel.Visibility=settings.Shows(i)?Visibility.Visible:Visibility.Collapsed;
            row.Label.Text=PulseShortLabel(i);row.Label.Foreground=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
            row.Value.Text=FormatPulseValue(i,readings[i]);
            var accent=WidgetBrush(pos,PulseMetrics[i],ColorBrush(PulseDefaultColors[i]));
            row.Value.Foreground=accent;
            row.Gauge.Visibility=ShowIf(i<3);
            row.Gauge.Set(i==3?null:readings[i],accent,ColorBrush("#36737F90"));
            var help=!readings[i].HasValue?L("Нет данных от устройства","No reading from the device"):
                i==2&&sample==null?PulseRamDetail(pulseMemoryUsed,pulseMemoryTotal):
                i==1?L("Загрузка самого занятого графического движка","Utilization of the busiest graphics engine"):
                i==3?L("Температура самого горячего доступного датчика NVIDIA","Temperature of the hottest available NVIDIA sensor"):null;
            row.Panel.ToolTip=help??PulseMetricLabel(i);
            System.Windows.Automation.AutomationProperties.SetName(row.Panel,PulseMetricLabel(i)+": "+row.Value.Text);
            i++;
        }
    }
    void BuildPulseWidget(StackPanel host,Placement pos){
        pulseHeading=StudioTitle(L("Пульс ПК","PC pulse"),16);host.Children.Add(pulseHeading);
        pulseRows=new PulseRow[4];
        for(int i=0;i<4;i++)pulseRows[i]=NewPulseRow(host,i);
        PaintPulseWidget(pos);
    }
    void PaintPulseWidget(Placement pos){if(pulseRows!=null)PaintPulseRows(pos,pulseHeading,pulseRows);}
    FrameworkElement PulseWidgetPreview(Placement draft,double?[] sample=null){
        var body=new StackPanel{Width=235};var heading=StudioTitle(L("Пульс ПК","PC pulse"),16);body.Children.Add(MarkDraftRole(heading,"heading text"));
        var rows=new PulseRow[4];for(int i=0;i<4;i++){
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
        for(int i=0;i<4;i++){
            int index=i;
            var input=new CheckBox{Name="PulseShowMetric"+index,Content=PulseMetricLabel(index),IsChecked=options.Shows(index),Foreground=StudioText,Margin=new Thickness(0,4,0,4)};
            input.Checked+=delegate{options.Set(index,true);redraw();};
            input.Unchecked+=delegate{options.Set(index,false);redraw();};
            group.Children.Add(input);
        }
        Action repaint=()=>redraw();
        var refresh=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(2)};
        refresh.Tick+=delegate{if(IsVisible)RefreshPulseReadings();};
        group.Loaded+=delegate{
            repaintPulseInspector=repaint;
            if(!IsDesignSelfTest){RefreshPulseReadings();refresh.Start();}
        };
        group.Unloaded+=delegate{refresh.Stop();if(repaintPulseInspector==repaint)repaintPulseInspector=null;};
    }
    void RefreshPulseReadings(){
        if(quitting||fullscreenPaused||IsDesignSelfTest||pulseSampling||System.Diagnostics.Stopwatch.GetTimestamp()<nextPulseSample)return;
        nextPulseSample=System.Diagnostics.Stopwatch.GetTimestamp()+2*System.Diagnostics.Stopwatch.Frequency;
        pulseSampling=true;
        ThreadPool.QueueUserWorkItem(delegate{
            double?[] next;
            ulong memoryUsed=0,memoryTotal=0;
            try{next=pulseReader.Read(out memoryUsed,out memoryTotal);}catch(Exception){next=new double?[4];}
            if(Dispatcher.HasShutdownStarted||Dispatcher.HasShutdownFinished)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                pulseSampling=false;
                if(quitting||fullscreenPaused)return;
                bool changed=pulseMemoryUsed!=memoryUsed||pulseMemoryTotal!=memoryTotal;
                pulseMemoryUsed=memoryUsed;pulseMemoryTotal=memoryTotal;
                for(int i=0;i<4;i++)if(next[i].HasValue!=pulseSnapshot[i].HasValue||
                    (next[i].HasValue&&Math.Round(next[i].Value)!=Math.Round(pulseSnapshot[i].Value))){changed=true;break;}
                if(!changed)return;
                pulseSnapshot=next;PaintReplicaReadouts("pulse");
                Placement live;if(p.Layout.TryGetValue("pulse",out live)&&live.Visible&&!studioFocus)PaintPulseWidget(live);
                if(repaintPulseInspector!=null)repaintPulseInspector();
                RefreshCustomWidgetReadouts();
            }),System.Windows.Threading.DispatcherPriority.Background);
        });
    }
    void CheckPulseWidget(){
        CheckStudio(PulseReader.CpuPercent(20,30,40)==(100.0*50/70)&&!PulseReader.CpuPercent(1,0,0).HasValue&&
            !PulseReader.CpuPercent(50,10,5).HasValue,"PC pulse reports CPU deltas only when valid");
        var p0=new Placement();var cfg=PulseSettings(p0);var box=new StackPanel();AddPulseOptions(box,p0,()=>{});
        ((CheckBox)((StackPanel)box.Children[0]).Children[1]).IsChecked=false;
        var copy=json.Deserialize<PulseOptions>(json.Serialize(cfg.Copy()));
        var preview=(StackPanel)PulseWidgetPreview(p0);
        CheckStudio(StudioTestChildren(preview).OfType<TextBlock>().Any(x=>DraftRole(x)=="cpu accent")&&
            StudioTestChildren(preview).OfType<TextBlock>().Any(x=>DraftRole(x)=="heading text"),"Pulse preview selects individual metric and heading colors");
        CheckStudio(!copy.ShowGpu&&copy.ShowCpu&&((DockPanel)preview.Children[2]).Visibility==Visibility.Collapsed&&
            FormatPulseValue(3,null)=="—","PC pulse preserves individual metric toggles and missing-data state");
        var demo=(StackPanel)PulseWidgetPreview(new Placement(),new double?[]{62,41,0,null});
        var gauges=StudioTestChildren(demo).OfType<PulseGauge>().ToArray();
        CheckStudio(gauges.Length==4&&gauges[0].Ratio==.62&&gauges[1].Ratio==.41&&gauges[2].Ratio==0&&
            gauges[3].Ratio==null&&gauges[3].Visibility==Visibility.Collapsed&&PulseFraction(null)==null&&PulseFraction(Double.NaN)==null&&
            PulseFraction(1000)==1&&PulseRamDetail(8UL<<30,16UL<<30).Contains("8")&&PulseRamDetail(3,2)==null,
            "Pulse load gauges reflect measured percentages, preserve zero, and do not invent missing or temperature percentages");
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

        ulong idleBefore,kernelBefore,userBefore;
        bool cpuPrimed;
        IntPtr query,counter;
        DateTime retryGpu;
        long lastRead;
        bool triedNv;
        readonly List<IntPtr> nvDevices=new List<IntPtr>();
        NvTemp temperature;
        NvUsage utilization;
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
                if(nvDevices.Count>0&&(temperature!=null||utilization!=null))return; // Keep module loaded for its delegates.
                nvDevices.Clear();temperature=null;utilization=null;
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
        public double?[] Read(out ulong memoryUsed,out ulong memoryTotal){
            long tick=System.Diagnostics.Stopwatch.GetTimestamp();
            if(lastRead!=0&&tick-lastRead>12*System.Diagnostics.Stopwatch.Frequency){
                cpuPrimed=false;
                if(query!=IntPtr.Zero){PdhCloseQuery(query);query=IntPtr.Zero;counter=IntPtr.Zero;}
            }
            lastRead=tick;
            var next=new double?[4];next[0]=ReadCpu();next[2]=ReadRam(out memoryUsed,out memoryTotal);next[1]=ReadGpu();
            FindNv();
            foreach(IntPtr device in nvDevices){
                uint value;
                if(temperature!=null&&temperature(device,0,out value)==0&&value<=150&&(!next[3].HasValue||value>next[3].Value))next[3]=value;
            }
            if(!next[1].HasValue&&utilization!=null)foreach(IntPtr device in nvDevices){
                Utilization use;
                if(utilization(device,out use)==0&&use.Gpu<=100&&(!next[1].HasValue||use.Gpu>next[1].Value))next[1]=use.Gpu;
            }
            return next;
        }
    }
}
