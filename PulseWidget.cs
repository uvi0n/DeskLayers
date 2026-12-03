using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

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
    TextBlock pulseHeading;
    PulseRow[] pulseRows;
    Action repaintPulseInspector;
    long nextPulseSample;
    bool pulseSampling;
    sealed class PulseRow {
        public DockPanel Panel;
        public TextBlock Label,Value;
    }

    static PulseOptions PulseSettings(Placement pos){return pos.Pulse??(pos.Pulse=new PulseOptions());}
    static string PulseMetricLabel(int i){
        switch(i){case 0:return L("Процессор","CPU");case 1:return L("Видеокарта","GPU");case 2:return L("Оперативная память","Memory");default:return L("Температура GPU","GPU temperature");}
    }
    static string FormatPulseValue(int i,double? value){
        return value.HasValue?Math.Round(value.Value).ToString("0",UiCulture)+(i==3?" °C":"%"):"—";
    }
    string PulseBlockValue(string metric){
        int i=Array.IndexOf(PulseMetrics,metric);
        return i<0?"—":FormatPulseValue(i,pulseSnapshot[i]);
    }
    PulseRow NewPulseRow(StackPanel owner,int i){
        var row=new PulseRow{
            Panel=new DockPanel{Name="PulseMetric"+i,Margin=new Thickness(0,3,0,2)},
            Label=Label(PulseMetricLabel(i),12,StudioText),
            Value=Label("",13,StudioText)
        };
        row.Value.FontWeight=FontWeights.SemiBold;
        row.Value.Margin=new Thickness(8,0,0,0);
        DockPanel.SetDock(row.Value,Dock.Right);
        row.Panel.Children.Add(row.Value);row.Panel.Children.Add(row.Label);
        owner.Children.Add(row.Panel);
        return row;
    }
    void PaintPulseRows(Placement pos,TextBlock heading,PulseRow[] rows) {
        var settings=PulseSettings(pos);
        heading.Text=L("Пульс ПК","PC pulse");
        heading.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));
        int i=0;
        foreach(var row in rows){
            row.Panel.Visibility=settings.Shows(i)?Visibility.Visible:Visibility.Collapsed;
            row.Label.Text=PulseMetricLabel(i);row.Label.Foreground=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
            row.Value.Text=FormatPulseValue(i,pulseSnapshot[i]);
            row.Value.Foreground=WidgetBrush(pos,PulseMetrics[i],ThemeWidgetAccent(pos));
            row.Value.ToolTip=pulseSnapshot[i].HasValue?null:L("Нет данных от устройства","No reading from the device");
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
    FrameworkElement PulseWidgetPreview(Placement draft){
        var body=new StackPanel{Width=235};var heading=StudioTitle(L("Пульс ПК","PC pulse"),16);body.Children.Add(MarkDraftRole(heading,"heading text"));
        var rows=new PulseRow[4];for(int i=0;i<4;i++){
            rows[i]=NewPulseRow(body,i);
            MarkDraftRole(rows[i].Label,"text");
            MarkDraftRole(rows[i].Value,PulseMetrics[i]+" accent");
        }
        PaintPulseRows(draft,heading,rows);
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
        group.Loaded+=delegate{repaintPulseInspector=repaint;RefreshPulseReadings();};
        group.Unloaded+=delegate{if(repaintPulseInspector==repaint)repaintPulseInspector=null;};
    }
    void RefreshPulseReadings(){
        if(quitting||fullscreenPaused||IsDesignSelfTest||pulseSampling||System.Diagnostics.Stopwatch.GetTimestamp()<nextPulseSample)return;
        nextPulseSample=System.Diagnostics.Stopwatch.GetTimestamp()+2*System.Diagnostics.Stopwatch.Frequency;
        pulseSampling=true;
        ThreadPool.QueueUserWorkItem(delegate{
            double?[] next;
            try{next=pulseReader.Read();}catch(Exception){next=new double?[4];}
            if(Dispatcher.HasShutdownStarted||Dispatcher.HasShutdownFinished)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                pulseSampling=false;
                if(quitting||fullscreenPaused)return;
                bool changed=false;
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
        static double? ReadRam(){
            var m=new MemStat{Size=(uint)Marshal.SizeOf(typeof(MemStat))};
            if(!GlobalMemoryStatusEx(ref m)||m.TotalPhysical==0||m.AvailablePhysical>m.TotalPhysical)return null;
            return 100.0*(m.TotalPhysical-m.AvailablePhysical)/m.TotalPhysical;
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
        public double?[] Read(){
            long tick=System.Diagnostics.Stopwatch.GetTimestamp();
            if(lastRead!=0&&tick-lastRead>12*System.Diagnostics.Stopwatch.Frequency){
                cpuPrimed=false;
                if(query!=IntPtr.Zero){PdhCloseQuery(query);query=IntPtr.Zero;counter=IntPtr.Zero;}
            }
            lastRead=tick;
            var next=new double?[4];next[0]=ReadCpu();next[2]=ReadRam();next[1]=ReadGpu();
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
