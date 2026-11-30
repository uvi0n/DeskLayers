using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.IO;

// Core Audio interfaces retain their native vtable order.
static class PlayerAudio {
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Devices {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Enumerator {void EnumAudioEndpoints(int flow,int state,out Collection collection);}
    [ComImport,Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Collection {void GetCount(out uint count);void Item(uint i,out Device device);}
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device {void Activate(ref Guid iid,int ctx,IntPtr args,[MarshalAs(UnmanagedType.IUnknown)]out object service);}
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Manager {void Reserved0();void Reserved1();void GetSessionEnumerator(out Sessions sessions);}
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Sessions {void GetCount(out int count);void GetSession(int i,[MarshalAs(UnmanagedType.IUnknown)]out object session);}
    [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Session {void GetState(out int state);void R1();void R2();void R3();void R4();void R5();void R6();void R7();void R8();void R9();void R10();void GetProcessId(out uint pid);}
    [ComImport,Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Volume {void SetMasterVolume(float level,ref Guid context);void GetMasterVolume(out float level);}
    [DllImport("kernel32",CharSet=CharSet.Unicode)]static extern int GetApplicationUserModelId(IntPtr process,ref uint length,StringBuilder id);
    static bool Matches(uint pid,string source){
        if(pid==0 || String.IsNullOrEmpty(source))return false;
        using(var proc=Process.GetProcessById((int)pid)){
            string name=proc.ProcessName;
            if(String.Equals(name,source,StringComparison.OrdinalIgnoreCase) || String.Equals(name+".exe",Path.GetFileName(source),StringComparison.OrdinalIgnoreCase))return true;
            uint length=512;var id=new StringBuilder((int)length);
            return GetApplicationUserModelId(proc.Handle,ref length,id)==0 && String.Equals(id.ToString(),source,StringComparison.OrdinalIgnoreCase);
        }
    }
    public static int? Adjust(string source,float delta){
        var owned=new List<object>();var matches=new List<Volume>();
        try{
            var devices=(Enumerator)new Devices();owned.Add(devices);Collection collection;devices.EnumAudioEndpoints(0,1,out collection);owned.Add(collection);
            uint count;collection.GetCount(out count);
            for(uint i=0;i<count;i++){
                try{
                    Device device;collection.Item(i,out device);owned.Add(device);object manager;var iid=typeof(Manager).GUID;device.Activate(ref iid,23,IntPtr.Zero,out manager);owned.Add(manager);
                    Sessions sessions;((Manager)manager).GetSessionEnumerator(out sessions);owned.Add(sessions);int n;sessions.GetCount(out n);
                    for(int j=0;j<n;j++){try{
                        object item;sessions.GetSession(j,out item);owned.Add(item);var session=(Session)item;int state;session.GetState(out state);uint pid;session.GetProcessId(out pid);
                        if(state!=2 && Matches(pid,source)) matches.Add((Volume)item);
                    }catch(Exception){}}
                }catch(COMException){}
            }
            if(matches.Count==0)return null;
            int result=0;Guid context=Guid.Empty;
            foreach(var v in matches){float level;v.GetMasterVolume(out level);level=Math.Max(0,Math.Min(1,level+delta));if(delta!=0)v.SetMasterVolume(level,ref context);result=(int)Math.Round(level*100);}
            return result;
        }finally{for(int i=owned.Count-1;i>=0;i--)Marshal.ReleaseComObject(owned[i]);}
    }
}
