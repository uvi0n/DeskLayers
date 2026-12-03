using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

// Supported Core Audio endpoint/session APIs. Never starts an IAudioClient or receives microphone samples.
internal static class Slot12Audio {
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceEnum {
        void EnumAudioEndpoints();
        [PreserveSig]int GetDefaultAudioEndpoint(int flow,int role,out IDevice device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice {
        [PreserveSig]int Activate(ref Guid iid,int clsCtx,IntPtr activation,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
        [PreserveSig]int OpenPropertyStore(int mode,out IPropertyStore store);
        [PreserveSig]int GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
    }
    [StructLayout(LayoutKind.Sequential)] struct PropertyKey {
        public Guid Format;
        public uint Id;
    }
    [StructLayout(LayoutKind.Explicit,Size=24)] struct PropertyValue {
        [FieldOffset(0)]public ushort Type;
        [FieldOffset(8)]public IntPtr Pointer;
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore {
        void GetCount();void GetAt();
        [PreserveSig]int GetValue(ref PropertyKey key,out PropertyValue value);
    }
    [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropertyValue value);

    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager {
        void GetAudioSessionControl();void GetSimpleAudioVolume();
        [PreserveSig]int GetSessionEnumerator(out ISessions sessions);
    }
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions {
        [PreserveSig]int GetCount(out int count);
        [PreserveSig]int GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)]out object session);
    }
    [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IControl {
        [PreserveSig]int GetState(out int state);
        void GetDisplayName();void SetDisplayName();void GetIconPath();void SetIconPath();void GetGroupingParam();void SetGroupingParam();
        void RegisterAudioSessionNotification();void UnregisterAudioSessionNotification();
        void GetSessionIdentifier();
        [PreserveSig]int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)]out string id);
        [PreserveSig]int GetProcessId(out uint pid);
    }
    [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume {
        [PreserveSig]int SetMasterVolume(float level,ref Guid context);
        [PreserveSig]int GetMasterVolume(out float level);
        [PreserveSig]int SetMute([MarshalAs(UnmanagedType.Bool)]bool muted,ref Guid context);
        [PreserveSig]int GetMute([MarshalAs(UnmanagedType.Bool)]out bool muted);
    }
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEndpointVolume {
        void RegisterControlChangeNotify();void UnregisterControlChangeNotify();void GetChannelCount();
        void SetMasterVolumeLevel();void SetMasterVolumeLevelScalar();
        void GetMasterVolumeLevel();void GetMasterVolumeLevelScalar();
        void SetChannelVolumeLevel();void SetChannelVolumeLevelScalar();
        void GetChannelVolumeLevel();void GetChannelVolumeLevelScalar();
        [PreserveSig]int SetMute([MarshalAs(UnmanagedType.Bool)]bool muted,ref Guid context);
        [PreserveSig]int GetMute([MarshalAs(UnmanagedType.Bool)]out bool muted);
    }
    [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMeter { [PreserveSig]int GetPeakValue(out float peak); }

    static readonly Guid DeviceEnumerator=new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
    static readonly Guid FriendlyNameFormat=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0");
    static readonly Guid EventContext=new Guid("1A40235B-35FA-4F53-B85D-44DF7BD6BB47");
    static void Release(object obj){if(obj!=null&&Marshal.IsComObject(obj))Marshal.ReleaseComObject(obj);}
    static bool Expected(Exception e){
        return e is COMException||e is InvalidCastException||e is UnauthorizedAccessException||e is NotSupportedException;
    }
    public static double Unit(double value){return (Double.IsNaN(value)||Double.IsInfinity(value))?0:Math.Min(1,Math.Max(0,value));}
    static string SafeCaption(string text,int max){
        if(String.IsNullOrEmpty(text))return "";
        return new String(text.Where(c=>!Char.IsControl(c)).Take(max).ToArray()).Trim();
    }
    static string Name(IDevice device){
        IPropertyStore store;
        if(device.OpenPropertyStore(0,out store)<0||store==null)return "";
        try {
            var key=new PropertyKey{Format=FriendlyNameFormat,Id=14};
            PropertyValue value;
            int rc=store.GetValue(ref key,out value);
            try{return rc>=0&&value.Type==31&&value.Pointer!=IntPtr.Zero?SafeCaption(Marshal.PtrToStringUni(value.Pointer),80):"";}
            finally {PropVariantClear(ref value);}
        }finally {Release(store);}
    }
    static string ProcessName(uint pid) {
        try{using(var process=Process.GetProcessById((int)pid))return SafeCaption(process.ProcessName,46);}
        catch(ArgumentException){return "";}catch(InvalidOperationException){return "";}catch(System.ComponentModel.Win32Exception){return "";}
    }

    delegate T UseDevice<T>(IDevice device,string id);
    static T Endpoint<T>(int flow,int role,UseDevice<T> apply) {
        object factory=null;IDevice device=null;
        try{
            factory=Activator.CreateInstance(Type.GetTypeFromCLSID(DeviceEnumerator,true));
            var enumerator=(IDeviceEnum)factory;
            string id;
            if(enumerator.GetDefaultAudioEndpoint(flow,role,out device)<0||device==null||device.GetId(out id)<0||String.IsNullOrEmpty(id))return default(T);
            return apply(device,id);
        }catch(Exception e){if(!Expected(e))throw;return default(T);}
        finally{Release(device);Release(factory);}
    }
    static object Activate(IDevice device,Type wanted){
        Guid iid=wanted.GUID;object instance;
        return device.Activate(ref iid,23,IntPtr.Zero,out instance)<0?null:instance;
    }
    public sealed class AudioRow {
        public uint Pid;
        public string Name;
        public string[] Sessions;
        public bool Active,Muted,Mixed;
        public double Volume;
    }
    public sealed class MixerSnapshot {
        public string Id,Name;
        public AudioRow[] Rows;
    }
    public sealed class MicSnapshot {
        public string Id,Name;
        public bool Muted;
        public double? Peak;
    }
    sealed class Sample {
        public uint Pid;
        public string Session;
        public bool Active,Muted;
        public double Volume;
    }

    static void Visit(IDevice device,Action<IControl,IVolume> handle,CancellationToken cancel){
        object manager=null;ISessions sessions=null;
        try {
            manager=Activate(device,typeof(IManager));
            int total;
            if(manager==null||((IManager)manager).GetSessionEnumerator(out sessions)<0||sessions==null||sessions.GetCount(out total)<0)return;
            for(int i=0;i<Math.Min(total,256)&&!cancel.IsCancellationRequested;i++){
                object session=null;
                try{
                    if(sessions.GetSession(i,out session)<0||session==null)continue;
                    var control=session as IControl;
                    var volume=session as IVolume;
                    if(control!=null&&volume!=null)handle(control,volume);
                }catch(Exception e){if(!Expected(e))throw;}
                finally{Release(session);}
            }
        }finally{Release(sessions);Release(manager);}
    }
    public static MixerSnapshot ReadMixer(CancellationToken cancel){
        return Endpoint<MixerSnapshot>(0,1,(device,id)=>{
            var samples=new List<Sample>();
            Visit(device,(control,volume)=>{
                int state;uint pid;string key;bool muted;float level;
                // Cross-process/shared-owner sessions return a nonzero success code. Do not write to ambiguous rows.
                if(control.GetProcessId(out pid)!=0||pid==0||control.GetState(out state)<0||state==2||
                    control.GetSessionInstanceIdentifier(out key)<0||String.IsNullOrEmpty(key)||
                    volume.GetMute(out muted)<0||volume.GetMasterVolume(out level)<0)return;
                samples.Add(new Sample{Pid=pid,Session=key,Active=state==1,Muted=muted,Volume=Unit(level)});
            },cancel);
            var rows=samples.GroupBy(x=>x.Pid).Select(g=>{
                string name=ProcessName(g.Key);
                var ordered=g.OrderByDescending(x=>x.Active).ThenBy(x=>x.Session,StringComparer.Ordinal).ToArray();
                var first=ordered[0];
                return new AudioRow{Pid=g.Key,Name=name,Sessions=ordered.Select(x=>x.Session).Distinct().ToArray(),
                    Active=first.Active,Muted=ordered.All(x=>x.Muted),Volume=first.Volume,
                    Mixed=ordered.Any(x=>x.Muted!=first.Muted||Math.Abs(x.Volume-first.Volume)>.02)};
            }).Where(x=>x.Name.Length>0).OrderByDescending(x=>x.Active).ThenBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(x=>x.Pid).ToArray();
            return new MixerSnapshot{Id=id,Name=Name(device),Rows=rows};
        });
    }
    public static bool WriteMixer(string endpoint,AudioRow row,double? volume,bool? mute,CancellationToken cancel){
        if(row==null||row.Pid==0||row.Sessions==null||String.IsNullOrEmpty(endpoint)||cancel.IsCancellationRequested)return false;
        var targets=new HashSet<string>(row.Sessions,StringComparer.Ordinal);
        return Endpoint<bool>(0,1,(device,id)=>{
            if(id!=endpoint)return false;
            bool matched=false;
            Visit(device,(control,level)=>{
                string key;uint pid;int state;
                if(control.GetProcessId(out pid)!=0||pid!=row.Pid||control.GetState(out state)<0||state==2||
                    control.GetSessionInstanceIdentifier(out key)<0||!targets.Contains(key)||cancel.IsCancellationRequested)return;
                Guid context=EventContext;
                if(volume.HasValue)matched|=level.SetMasterVolume((float)Unit(volume.Value),ref context)>=0;
                if(mute.HasValue)matched|=level.SetMute(mute.Value,ref context)>=0;
            },cancel);
            return matched;
        });
    }
    public static MicSnapshot ReadMic(bool meter,bool details) {
        return Endpoint<MicSnapshot>(1,2,(device,id)=>{
            object control=null,peak=null;
            try {
                control=Activate(device,typeof(IEndpointVolume));
                bool muted;
                if(control==null||((IEndpointVolume)control).GetMute(out muted)<0)return null;
                double? sample=null;float value;
                if(meter&&!muted){
                    peak=Activate(device,typeof(IMeter));
                    if(peak!=null&&((IMeter)peak).GetPeakValue(out value)>=0)sample=Unit(value);
                }
                return new MicSnapshot{Id=id,Name=details?Name(device):null,Muted=muted,Peak=sample};
            }finally{Release(peak);Release(control);}
        });
    }
    public static bool WriteMic(string endpoint,bool mute,CancellationToken stop) {
        if(String.IsNullOrEmpty(endpoint)||stop.IsCancellationRequested)return false;
        return Endpoint<bool>(1,2,(device,id)=>{
            if(id!=endpoint||stop.IsCancellationRequested)return false;
            object control=Activate(device,typeof(IEndpointVolume));
            try{Guid context=EventContext;return control!=null&&!stop.IsCancellationRequested&&((IEndpointVolume)control).SetMute(mute,ref context)>=0;}
            finally{Release(control);}
        });
    }
}
