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
    internal static string DesktopAudioAlias(string source){
        if(String.IsNullOrEmpty(source))return null;
        // The Store media transport can report the package AUMID while its actual stream
        // belongs to the desktop Spotify.exe process. Never guess an alias for other apps.
        const string spotifyPackage="SpotifyAB.SpotifyMusic_zpdnekdrzrea0";
        if(source.Equals(spotifyPackage,StringComparison.OrdinalIgnoreCase)||
           source.StartsWith(spotifyPackage+"!",StringComparison.OrdinalIgnoreCase))
            return "Spotify.exe";
        // Yandex Music desktop declares an explicit media ID rather than the localized
        // process name that owns its Core Audio sessions. Do not match browser windows.
        if(source.Equals("ru.yandex.desktop.music",StringComparison.OrdinalIgnoreCase))
            return "Яндекс Музыка.exe";
        return null;
    }
    public static int? Adjust(string source,float delta){
        if(String.IsNullOrEmpty(source))return null;
        var playerVolume=native.Value;
        int level=playerVolume(source,(uint)source.Length,delta);
        if(level>=0)return level;
        string alias=DesktopAudioAlias(source);
        if(alias==null)return null;
        level=playerVolume(alias,(uint)alias.Length,delta);
        return level<0?(int?)null:level;
    }
}
