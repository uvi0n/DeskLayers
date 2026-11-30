using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

static class PlayerAudio {
    [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet=CharSet.Unicode)]
    delegate int VolumeFunction([MarshalAs(UnmanagedType.LPWStr)]string source,uint length,float delta);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr LoadLibraryExW(string path,IntPtr file,uint flags);
    [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true,SetLastError=true)]
    static extern IntPtr GetProcAddress(IntPtr module,string name);

    static readonly Lazy<VolumeFunction> native=new Lazy<VolumeFunction>(Load);
    static VolumeFunction Load(){
        byte[] bytes;
        using(var resource=Assembly.GetExecutingAssembly().GetManifestResourceStream("DeskLayers.Audio.dll"))
        using(var buffer=new MemoryStream()){resource.CopyTo(buffer);bytes=buffer.ToArray();}
        using(var hash=SHA256.Create()){
            string digest=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","");
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DeskLayers","native",digest);
            Directory.CreateDirectory(folder);
            string path=Path.Combine(folder,"DeskLayers.Audio.dll");
            if(!File.Exists(path) || BitConverter.ToString(hash.ComputeHash(File.ReadAllBytes(path))).Replace("-","")!=digest){
                string temp=Path.Combine(folder,Guid.NewGuid().ToString("N")+".tmp");
                try{File.WriteAllBytes(temp,bytes);if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}
                finally{if(File.Exists(temp))File.Delete(temp);}
            }
            IntPtr module=LoadLibraryExW(path,IntPtr.Zero,0x800); // Dependencies from System32 only.
            if(module==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
            IntPtr address=GetProcAddress(module,"player_volume");
            if(address==IntPtr.Zero)throw new Win32Exception(Marshal.GetLastWin32Error());
            return (VolumeFunction)Marshal.GetDelegateForFunctionPointer(address,typeof(VolumeFunction));
        }
    }
    public static int? Adjust(string source,float delta){
        if(String.IsNullOrEmpty(source))return null;
        int level=native.Value(source,(uint)source.Length,delta);
        return level<0?(int?)null:level;
    }
}
