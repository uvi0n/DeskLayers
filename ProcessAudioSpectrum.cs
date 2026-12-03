using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

// No source other than one explicit render process tree is ever opened.
[ComImport,Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISlotAudioActivationOperation {
    [PreserveSig]int GetActivateResult(out int result,[MarshalAs(UnmanagedType.IUnknown)]out object device);
}
[ComVisible(true),Guid("41D949AB-9862-444A-80F6-C261334DA5EB"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISlotAudioActivationCompletion {
    [PreserveSig]int ActivateCompleted(ISlotAudioActivationOperation operation);
}
[ComVisible(true),Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISlotAgileAudioCallback {}

[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class SlotAudioActivation : ISlotAudioActivationCompletion, ISlotAgileAudioCallback {
    readonly object gate=new object();
    IntPtr blob,variant;
    object audio;
    bool complete,abandoned;

    [StructLayout(LayoutKind.Sequential)]struct Filter { public int Kind;public uint Process;public int Mode; }
    [StructLayout(LayoutKind.Sequential)]struct Blob { public uint Size;public IntPtr Bytes; }
    [StructLayout(LayoutKind.Explicit)]struct Variant {
        [FieldOffset(0)]public ushort Kind;
        [FieldOffset(8)]public Blob Blob;
    }
    internal SlotAudioActivation(uint pid){
        var filter=new Filter{Kind=1,Process=pid,Mode=0}; // Include the target tree; never exclude or include the system mix.
        try{
            int length=Marshal.SizeOf(typeof(Filter));blob=Marshal.AllocCoTaskMem(length);
            Marshal.StructureToPtr(filter,blob,false);
            variant=Marshal.AllocCoTaskMem(Marshal.SizeOf(typeof(Variant)));
            Marshal.StructureToPtr(new Variant{Kind=65,Blob=new Blob{Size=(uint)length,Bytes=blob}},variant,false); // VT_BLOB.
        }catch{FreeParameters();throw;}
    }
    internal IntPtr Parameters{get{return variant;}}
    internal void FreeParameters(){
        var v=Interlocked.Exchange(ref variant,IntPtr.Zero);if(v!=IntPtr.Zero)Marshal.FreeCoTaskMem(v);
        var b=Interlocked.Exchange(ref blob,IntPtr.Zero);if(b!=IntPtr.Zero)Marshal.FreeCoTaskMem(b);
    }
    public int ActivateCompleted(ISlotAudioActivationOperation operation){
        object result=null;
        try{
            int hr;
            if(operation.GetActivateResult(out hr,out result)<0||hr<0){ProcessAudioSpectrum.Release(result);result=null;}
            lock(gate){
                if(!abandoned){audio=result;result=null;}
                complete=true;Monitor.PulseAll(gate);
            }
        }catch(Exception){lock(gate){complete=true;Monitor.PulseAll(gate);}}
        finally{ProcessAudioSpectrum.Release(result);FreeParameters();}
        return 0;
    }
    internal object WaitForAudio(Func<bool> stopping){
        var time=Stopwatch.StartNew();
        lock(gate){
            while(!complete&&!stopping()&&time.ElapsedMilliseconds<2500)Monitor.Wait(gate,70);
            abandoned=true;var result=audio;audio=null;
            if(stopping()){ProcessAudioSpectrum.Release(result);return null;}
            return result;
        }
    }
}

sealed class ProcessAudioSpectrum {
    [ComImport,Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient {
        [PreserveSig]int Initialize(int shared,uint flags,long bufferDuration,long period,ref PcmFormat format,IntPtr session);
        void GetBufferSize();void GetStreamLatency();void GetCurrentPadding();void IsFormatSupported();void GetMixFormat();void GetDevicePeriod();
        [PreserveSig]int Start();
        [PreserveSig]int Stop();
        void Reset();
        [PreserveSig]int SetEventHandle(IntPtr signal);
        [PreserveSig]int GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)]out object service);
    }
    [ComImport,Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient {
        [PreserveSig]int GetBuffer(out IntPtr data,out uint frames,out uint flags,out ulong position,out ulong qpc);
        [PreserveSig]int ReleaseBuffer(uint frames);
        [PreserveSig]int GetNextPacketSize(out uint frames);
    }
    [StructLayout(LayoutKind.Sequential,Pack=2)]struct PcmFormat {
        public ushort Tag,Channels;
        public uint SampleRate,BytesPerSecond;
        public ushort BlockAlign,BitsPerSample,ExtraSize;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct OsVersion {
        public uint Size,Major,Minor,Build,Platform;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)]public string Description;
    }
    [DllImport("ntdll.dll",ExactSpelling=true)]static extern int RtlGetVersion(ref OsVersion result);
    [DllImport("Mmdevapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)]string path,ref Guid iid,IntPtr variant,
        [MarshalAs(UnmanagedType.Interface)]ISlotAudioActivationCompletion callback,[MarshalAs(UnmanagedType.Interface)]out ISlotAudioActivationOperation operation);
    static readonly Lazy<bool> supported=new Lazy<bool>(DetectSupport);
    static bool DetectSupport(){
        try{
            var version=new OsVersion{Size=(uint)Marshal.SizeOf(typeof(OsVersion))};
            return RtlGetVersion(ref version)==0&&version.Major>=10&&version.Build>=20348;
        }catch(Exception){return false;}
    }
    internal static bool Available{get{return supported.Value;}}
    internal static void Release(object obj){
        if(obj!=null&&Marshal.IsComObject(obj))try{Marshal.ReleaseComObject(obj);}catch(InvalidComObjectException){}
    }
    const uint LoopbackFlags=0x80060000; // AUTOCONVERTPCM, EVENTCALLBACK, LOOPBACK.
    internal const int SampleRate=44100;
    volatile bool stop;
    volatile double[] latest;
    volatile bool opened,finished;
    internal readonly uint ProcessId;
    internal double[] Latest{get{return latest;}}
    internal bool Opened{get{return opened;}}
    internal bool Finished{get{return finished;}}
    internal ProcessAudioSpectrum(uint pid){
        ProcessId=pid;
        var worker=new Thread(Read){IsBackground=true,Name="Slot application spectrum"};
        worker.SetApartmentState(ApartmentState.MTA);worker.Start();
    }
    internal void Stop(){stop=true;latest=null;}
    void Read(){
        object audio=null,capture=null;ISlotAudioActivationOperation operation=null;
        IAudioClient client=null;bool started=false;
        var bytes=new short[4096];
        var analyzer=new PlaybackSpectrumAnalyzer();
        try{
            if(!Available||ProcessId==0||stop)return;
            var callback=new SlotAudioActivation(ProcessId);var iid=typeof(IAudioClient).GUID;
            try{
                if(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback",ref iid,callback.Parameters,callback,out operation)<0){
                    callback.FreeParameters();return;
                }
            }catch{callback.FreeParameters();throw;}
            audio=callback.WaitForAudio(()=>stop);GC.KeepAlive(callback);
            if(stop||audio==null)return;
            client=(IAudioClient)audio;
            var format=new PcmFormat{Tag=1,Channels=2,SampleRate=SampleRate,BytesPerSecond=SampleRate*4,BlockAlign=4,BitsPerSample=16};
            if(client.Initialize(0,LoopbackFlags,0,0,ref format,IntPtr.Zero)<0)return;
            using(var signal=new AutoResetEvent(false)){
                if(client.SetEventHandle(signal.SafeWaitHandle.DangerousGetHandle())<0)return;
                iid=typeof(IAudioCaptureClient).GUID;
                if(client.GetService(ref iid,out capture)<0||capture==null||stop)return;
                var packets=(IAudioCaptureClient)capture;
                if(client.Start()<0)return;
                started=true;opened=true;
                try{
                    int quiet=0;
                    while(!stop){
                        if(!signal.WaitOne(110)){if(++quiet>=3){latest=null;analyzer.Reset();}continue;}quiet=0;
                        uint size;
                        for(int packet=0;packet<64&&!stop;packet++){
                            if(packets.GetNextPacketSize(out size)<0)return;
                            if(size==0)break;
                            IntPtr data;uint frames,flags;ulong position,qpc;
                            if(packets.GetBuffer(out data,out frames,out flags,out position,out qpc)<0)return;
                            try{
                                if((flags&1)!=0)analyzer.Reset(); // Data discontinuity.
                                int remaining=(int)Math.Min(frames,65536),offset=0;
                                bool silence=(flags&2)!=0||data==IntPtr.Zero;
                                while(remaining>0&&!stop){
                                    int take=Math.Min(remaining,bytes.Length/2);
                                    if(!silence)Marshal.Copy(IntPtr.Add(data,offset*4),bytes,0,take*2);
                                    var result=analyzer.Append(bytes,take,silence);
                                    if(result!=null&&!stop)latest=result;
                                    remaining-=take;offset+=take;
                                }
                            }finally{packets.ReleaseBuffer(frames);}
                        }
                    }
                }finally{client.Stop();started=false;}
            }
        }catch(Exception){}
        finally{
            if(started&&client!=null)try{client.Stop();}catch(COMException){}
            opened=false;latest=null;Array.Clear(bytes,0,bytes.Length);analyzer.Reset();
            Release(capture);Release(audio);Release(operation);finished=true;
        }
    }
}

sealed class PlaybackSpectrumAnalyzer {
    internal const int Size=2048, Bands=48;
    internal const double LowHz=40,HighHz=12500;
    static readonly double[] window=new double[Size], rootCos=new double[Size/2], rootSin=new double[Size/2];
    static readonly int[] reversal=new int[Size], lowerBin=new int[Bands],upperBin=new int[Bands];
    static PlaybackSpectrumAnalyzer(){
        for(int i=0;i<Size;i++){
            int n=i,b=0;for(int bit=0;bit<11;bit++){b=(b<<1)|(n&1);n>>=1;}reversal[i]=b;
            window[i]=.5-.5*Math.Cos(2*Math.PI*i/(Size-1));
        }
        for(int i=0;i<Size/2;i++){double angle=-2*Math.PI*i/Size;rootCos[i]=Math.Cos(angle);rootSin[i]=Math.Sin(angle);}
        for(int i=0;i<Bands;i++){
            double scale=Size/(double)ProcessAudioSpectrum.SampleRate;
            lowerBin[i]=Math.Max(1,(int)Math.Round(FrequencyEdge(i)*scale));
            upperBin[i]=Math.Min(Size/2-1,Math.Max(lowerBin[i],(int)Math.Round(FrequencyEdge(i+1)*scale)-1));
        }
    }
    internal static double FrequencyEdge(int band){return LowHz*Math.Pow(HighHz/LowHz,band/(double)Bands);}
    readonly double[] real=new double[Size],imaginary=new double[Size];
    int written;
    internal void Reset(){written=0;Array.Clear(real,0,Size);Array.Clear(imaginary,0,Size);}
    internal double[] Append(short[] frames,int count,bool silence){
        double[] latest=null;
        for(int i=0;i<count;i++){
            int index=reversal[written];double factor=window[written]/32768.0;
            real[index]=silence?0:frames[i*2]*factor;
            imaginary[index]=silence?0:frames[i*2+1]*factor;
            if(++written==Size){latest=Transform();written=0;}
        }
        return latest;
    }
    double[] Transform(){
        for(int step=2;step<=Size;step*=2){
            int half=step/2,pace=Size/step;
            for(int offset=0;offset<Size;offset+=step)for(int j=0;j<half;j++){
                int a=offset+j,b=a+half,k=j*pace;
                double xr=real[b]*rootCos[k]-imaginary[b]*rootSin[k];
                double xi=real[b]*rootSin[k]+imaginary[b]*rootCos[k];
                real[b]=real[a]-xr;imaginary[b]=imaginary[a]-xi;real[a]+=xr;imaginary[a]+=xi;
            }
        }
        var bands=new double[Bands];
        for(int i=0;i<Bands;i++){
            double max=0;
            for(int bin=lowerBin[i];bin<=upperBin[i];bin++){
                int negative=Size-bin;
                double power=real[bin]*real[bin]+imaginary[bin]*imaginary[bin]+real[negative]*real[negative]+imaginary[negative]*imaginary[negative];
                max=Math.Max(max,power); // left and right channel energy, even if they are opposite in phase
            }
            double magnitude=Math.Sqrt(max)*2/Size;
            bands[i]=magnitude<.0004?0:Math.Min(1,Math.Sqrt(magnitude)*1.6);
        }
        return bands;
    }
}
