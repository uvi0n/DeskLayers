using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// The scalar meter is always available as the fallback; samples are read only for an unambiguous supported desktop music process.
sealed class SessionPeaks {
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceEnum { [PreserveSig]int EnumAudioEndpoints(int flow,int state,out IDevices devices); }
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices { [PreserveSig]int GetCount(out uint count);[PreserveSig]int Item(uint index,out IDevice device); }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig]int Activate(ref Guid iid,int clsCtx,IntPtr activation,[MarshalAs(UnmanagedType.IUnknown)]out object obj); }
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager {
        void GetAudioSessionControl();void GetSimpleAudioVolume(); // Inherited IAudioSessionManager slots.
        [PreserveSig]int GetSessionEnumerator(out ISessions sessions);
    }
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions {
        [PreserveSig]int GetCount(out int count);[PreserveSig]int GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)]out object session);
    }
    [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IControl {
        [PreserveSig]int GetState(out int state);
        void GetDisplayName();void SetDisplayName();void GetIconPath();void SetIconPath();void GetGroupingParam();void SetGroupingParam();
        void RegisterAudioSessionNotification();void UnregisterAudioSessionNotification();
        void GetSessionIdentifier();void GetSessionInstanceIdentifier();
        [PreserveSig]int GetProcessId(out uint pid);
    }
    [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMeter { [PreserveSig]int GetPeakValue(out float peak); }

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetApplicationUserModelId(IntPtr process,ref uint length,StringBuilder id);

    static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
    static readonly Guid enumeratorId=new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
    public readonly string Source;
    volatile bool stop;
    volatile int level;
    volatile ProcessAudioSpectrum spectrum;
    public double[] Spectrum{get{var source=spectrum;return source==null?null:source.Latest;}}
    const int MeterScale=1000000;
    public double Level { get {return level/(double)MeterScale;} }
    public SessionPeaks(string source){Source=source;var worker=new Thread(Read){IsBackground=true,Name="Slot playback meter"};worker.SetApartmentState(ApartmentState.MTA);worker.Start();}
    public void Stop(){stop=true;var source=spectrum;if(source!=null)source.Stop();}
    internal static bool MatchesName(string name,string source){
        if(String.IsNullOrEmpty(name)||String.IsNullOrEmpty(source))return false;
        string stem=source.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)?source.Substring(0,source.Length-4):source;
        return name.Equals(stem,StringComparison.OrdinalIgnoreCase);
    }
    internal static bool AllowsSpectrum(string source){
        string alias=PlayerAudio.DesktopAudioAlias(source);
        return MatchesName("Spotify",source)||MatchesName("Spotify",alias)||
            MatchesName("Яндекс Музыка",source)||MatchesName("Яндекс Музыка",alias);
    }
    static bool MatchProcess(uint pid,string source,string alias){
        if(pid==0)return false; // System sounds do not identify a player.
        try{
            using(var process=Process.GetProcessById((int)pid)){
                if(MatchesName(process.ProcessName,source)||MatchesName(process.ProcessName,alias))return true;
                if(source.IndexOf('!')<0)return false;
                uint length=256;var id=new StringBuilder((int)length);
                return GetApplicationUserModelId(process.Handle,ref length,id)==0&&String.Equals(id.ToString(),source,StringComparison.OrdinalIgnoreCase);
            }
        }catch(ArgumentException){return false;}catch(InvalidOperationException){return false;}catch(System.ComponentModel.Win32Exception){return false;}catch(NotSupportedException){return false;}
    }
    static void FindMeters(IDeviceEnum factory,string source,List<IMeter> meters,HashSet<uint> matches){
        IDevices devices;
        if(factory.EnumAudioEndpoints(0,1,out devices)<0||devices==null)return; // active render endpoints only
        try{
            uint count;if(devices.GetCount(out count)<0)return;
            var iid=typeof(IManager).GUID;string alias=PlayerAudio.DesktopAudioAlias(source);
            var matching=new Dictionary<uint,bool>();
            for(uint i=0;i<count;i++){
                IDevice device;if(devices.Item(i,out device)<0||device==null)continue;
                object manager=null;ISessions sessions=null;
                try{
                    int size;
                    if(device.Activate(ref iid,23,IntPtr.Zero,out manager)<0||manager==null||
                        ((IManager)manager).GetSessionEnumerator(out sessions)<0||sessions==null||sessions.GetCount(out size)<0)continue;
                    for(int j=0;j<size;j++){
                        object session;if(sessions.GetSession(j,out session)<0||session==null)continue;
                        try{
                            var control=session as IControl;uint pid;int state;
                            if(control==null||control.GetState(out state)<0||state!=1)continue;
                            int owner=control.GetProcessId(out pid);if(owner<0)continue;
                            bool match;if(!matching.TryGetValue(pid,out match)){match=MatchProcess(pid,source,alias);matching[pid]=match;}
                            if(!match)continue;
                            var meter=session as IMeter;if(meter==null)continue;
                            meters.Add(meter);session=null;
                            // Positive AUDCLNT_S_NO_SINGLE_PROCESS still gives a meter but not a safe process association.
                            if(owner==0)matches.Add(pid);else matches.Add(0);
                        }finally{Release(session);}
                    }
                }finally{Release(sessions);Release(manager);Release(device);}
            }
        }finally{Release(devices);}
    }
    void Read(){
        IDeviceEnum factory=null;var meters=new List<IMeter>();var matches=new HashSet<uint>();
        bool frequencies=AllowsSpectrum(Source)&&ProcessAudioSpectrum.Available;
        try{
            factory=(IDeviceEnum)Activator.CreateInstance(Type.GetTypeFromCLSID(enumeratorId));
            var clock=Stopwatch.StartNew();long refresh=0,lastActivation=0;
            while(!stop){
                if(clock.ElapsedMilliseconds>=refresh){
                    foreach(var meter in meters)Release(meter);meters.Clear();
                    matches.Clear();
                    try{FindMeters(factory,Source,meters,matches);}catch(COMException){matches.Clear();}
                    uint pid=0;if(frequencies&&matches.Count==1)foreach(uint only in matches)pid=only;
                    var previous=spectrum;
                    if(previous!=null&&(previous.ProcessId!=pid||previous.Finished&&clock.ElapsedMilliseconds-lastActivation>=7000)){
                        previous.Stop();spectrum=null;
                    }
                    if(!stop&&pid!=0&&spectrum==null){lastActivation=clock.ElapsedMilliseconds;spectrum=new ProcessAudioSpectrum(pid);}
                    refresh=clock.ElapsedMilliseconds+(meters.Count==0?1000:2200);
                }
                float peak=0,f;
                foreach(var meter in meters)if(meter.GetPeakValue(out f)>=0&&f>peak&&f<=1)peak=f;
                level=(int)(peak*MeterScale);Thread.Sleep(meters.Count==0?130:26);
            }
        }catch(COMException){}catch(InvalidCastException){}
        finally{var source=spectrum;spectrum=null;if(source!=null)source.Stop();foreach(var meter in meters)Release(meter);Release(factory);level=0;}
    }
}
