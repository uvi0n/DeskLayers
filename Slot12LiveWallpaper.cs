using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    sealed class Slot12EngineCard {
        public string Title, Manifest, Engine, WorkshopId, Type;
        public override string ToString(){return Title+"  ·  "+(Type=="video"?"Video":"Scene");}
    }

    sealed class Slot12EngineIndex {
        public readonly List<Slot12EngineCard> Cards=new List<Slot12EngineCard>();
        public bool Installed, Running, Limited;
    }
    const int Slot12MaxLibraries=64,Slot12MaxEngineProjects=5000,Slot12VdfLimit=2*1024*1024;
    const string Slot12Workshop="https://steamcommunity.com/app/431960/workshop/";
    static readonly Regex Slot12VdfTokens=new Regex(
        "\\G(?:\\s+|//[^\\r\\n]*(?:\\r?\\n|$))*(?:\"(?<token>(?:[^\"\\\\]|\\\\.)*)\"|(?<brace>[{}])|(?<end>$))",
        RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1));
    static string Slot12LibraryRoot(string raw){
        var input=(raw??"").Trim().Replace('/','\\');
        if(input.Length>=3&&input[1]==':'&&input.Skip(2).All(c=>c=='\\')&&
            ((input[0]>='A'&&input[0]<='Z')||(input[0]>='a'&&input[0]<='z')))
            return Char.ToUpperInvariant(input[0])+":\\";
        return DesktopWallpaperSource.LocalAbsolute(input.TrimEnd('\\'));
    }
    static string Slot12DecodeToken(string value){return value.Replace("\\\"","\"").Replace("\\\\","\\");}
    static bool Slot12IndexKey(string key){return !String.IsNullOrEmpty(key)&&key.Length<=8&&key.All(c=>c>='0'&&c<='9');}
    static string[] Slot12SteamLibraryPaths(string input){
        var paths=new List<string>();
        if(String.IsNullOrWhiteSpace(input)||input.Length>Slot12VdfLimit)return paths.ToArray();
        int position=0;string key=null;
        var stack=new List<string>();
        try{
            while(position<input.Length){
                var match=Slot12VdfTokens.Match(input,position);
                if(!match.Success||match.Length==0||stack.Count>16)break;
                position+=match.Length;
                if(match.Groups["end"].Success)break;
                if(match.Groups["brace"].Success){
                    if(match.Groups["brace"].Value=="{"){
                        if(key==null)break;
                        stack.Add(key);key=null;
                    }else{
                        if(stack.Count==0||key!=null)break;
                        stack.RemoveAt(stack.Count-1);
                    }
                    continue;
                }
                var token=Slot12DecodeToken(match.Groups["token"].Value);
                if(key==null){key=token;continue;}
                bool libraries=stack.Count>=1&&String.Equals(stack[0],"libraryfolders",StringComparison.OrdinalIgnoreCase);
                bool legacy=libraries&&stack.Count==1&&Slot12IndexKey(key);
                bool modern=libraries&&stack.Count==2&&Slot12IndexKey(stack[1])&&String.Equals(key,"path",StringComparison.OrdinalIgnoreCase);
                if(legacy||modern){
                    var canonical=Slot12LibraryRoot(token);
                    if(canonical!=null&&!paths.Contains(canonical,StringComparer.OrdinalIgnoreCase))paths.Add(canonical);
                    if(paths.Count>=Slot12MaxLibraries)break;
                }
                key=null;
            }
        }catch(RegexMatchTimeoutException){}
        return paths.ToArray();
    }
    static string Slot12SteamBase(RegistryHive hive,RegistryView view,string keyName,string valueName){
        try{
            using(var baseKey=RegistryKey.OpenBaseKey(hive,view))
            using(var key=baseKey.OpenSubKey(keyName,false)){
                var value=key==null?null:key.GetValue(valueName) as string;
                return value==null?null:Slot12LibraryRoot(value);
            }
        }catch(System.Security.SecurityException){return null;}catch(UnauthorizedAccessException){return null;}catch(IOException){return null;}
    }
    static bool Slot12SafeFolder(string path){
        try{return path!=null&&Directory.Exists(path)&&DesktopWallpaperSource.IsFixedLocalPath(path)&&DesktopWallpaperSource.NoReparsePoints(path);}
        catch(ArgumentException){return false;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
    }
    static string Slot12WallpaperEngineExecutable(string steamRoot){
        foreach(var name in new[]{"wallpaper64.exe","wallpaper32.exe"}){
            string executable=Path.Combine(steamRoot,"steamapps","common","wallpaper_engine",name);
            if(!DesktopWallpaperSource.IsEngineExecutable(executable))continue;
            try{
                var version=System.Diagnostics.FileVersionInfo.GetVersionInfo(executable);
                if(((version.ProductName??"")+" "+(version.FileDescription??"")).IndexOf("Wallpaper Engine",StringComparison.OrdinalIgnoreCase)>=0)
                    return executable;
            }catch(System.ComponentModel.Win32Exception){}catch(IOException){}catch(UnauthorizedAccessException){}
        }
        return null;
    }
    static string Slot12WorkshopUrl(string id){
        ulong number;
        return id!=null&&id.Length<=20&&id.All(c=>c>='0'&&c<='9')&&
            UInt64.TryParse(id,NumberStyles.None,CultureInfo.InvariantCulture,out number)&&number!=0?
            "https://steamcommunity.com/sharedfiles/filedetails/?id="+number.ToString(CultureInfo.InvariantCulture):null;
    }
    static string Slot12EngineTitle(string raw){
        return new String((raw??"").Where(c=>!Char.IsControl(c)&&Char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(100).ToArray()).Trim();
    }
    static Slot12EngineIndex Slot12ScanEngine(CancellationToken cancel){
        var result=new Slot12EngineIndex();
        var seeds=new List<string>{
            Slot12SteamBase(RegistryHive.CurrentUser,RegistryView.Default,@"Software\Valve\Steam","SteamPath"),
            Slot12SteamBase(RegistryHive.LocalMachine,RegistryView.Registry32,@"Software\Valve\Steam","InstallPath"),
            Slot12SteamBase(RegistryHive.LocalMachine,RegistryView.Registry64,@"Software\Valve\Steam","InstallPath"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam")
        };
        string activeEngine=null;
        using(var engine=DesktopWallpaperSource.FindRunningEngine()){
            if(engine!=null){
                try{activeEngine=DesktopWallpaperSource.LocalAbsolute(engine.MainModule.FileName);}
                catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                result.Running=activeEngine!=null;
                if(activeEngine!=null)seeds.Insert(0,Path.GetFullPath(Path.Combine(Path.GetDirectoryName(activeEngine),@"..\..\..")));
            }
        }
        var roots=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var seed in seeds.Where(Slot12SafeFolder).Distinct(StringComparer.OrdinalIgnoreCase)){
            cancel.ThrowIfCancellationRequested();roots.Add(seed);
            foreach(var path in new[]{Path.Combine(seed,"steamapps","libraryfolders.vdf"),Path.Combine(seed,"config","libraryfolders.vdf")}){
                if(!DesktopWallpaperSource.SafeFile(path,seed))continue;
                try{
                    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                        if(stream.Length>Slot12VdfLimit)continue;
                        var bytes=DesktopWallpaperSource.ReadBounded(stream,Slot12VdfLimit);
                        if(bytes!=null)foreach(var entry in Slot12SteamLibraryPaths(DesktopWallpaperSource.DecodeReply(bytes))){
                            if(roots.Count>=Slot12MaxLibraries)break;
                            if(Slot12SafeFolder(entry))roots.Add(entry);
                        }
                    }
                }catch(IOException){}catch(UnauthorizedAccessException){}catch(DecoderFallbackException){}
            }
        }
        string[] installs=roots.Select(Slot12WallpaperEngineExecutable).Where(x=>x!=null).ToArray();
        if(activeEngine==null)activeEngine=installs.FirstOrDefault();
        result.Installed=activeEngine!=null;
        if(!result.Installed)return result;
        var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int checks=0;
        Action<string,string,bool> scan=(parent,engine,boolWorkshop)=>{
            if(result.Limited||!Slot12SafeFolder(parent))return;
            try{
                foreach(var directory in Directory.EnumerateDirectories(parent)){
                    cancel.ThrowIfCancellationRequested();
                    if(++checks>Slot12MaxEngineProjects){result.Limited=true;break;}
                    if(!Slot12SafeFolder(directory))continue;
                    var id=boolWorkshop?Path.GetFileName(directory):null;
                    if(boolWorkshop&&Slot12WorkshopUrl(id)==null)continue;
                    var manifest=Path.Combine(directory,"project.json");
                    if(!visited.Add(manifest))continue;
                    var project=DesktopWallpaperInstall.TryReadProject(engine,manifest);
                    if(project==null)continue;
                    var title=Slot12EngineTitle(project.Title);
                    if(title.Length==0)title=Slot12EngineTitle(Path.GetFileName(directory));
                    result.Cards.Add(new Slot12EngineCard{Title=title,Manifest=manifest,Engine=engine,WorkshopId=id,Type=project.Type});
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        };
        foreach(var root in roots)
            scan(Path.Combine(root,"steamapps","workshop","content","431960"),activeEngine,true);
        foreach(var executable in installs.Concat(new[]{activeEngine}).Distinct(StringComparer.OrdinalIgnoreCase)){
            var local=Path.Combine(Path.GetDirectoryName(executable),"projects");
            scan(local,executable,false);
            foreach(var folder in new[]{"defaultprojects","myprojects","backup"})
                scan(Path.Combine(local,folder),executable,false);
        }
        return result;
    }
    static Tuple<string,BitmapSource> Slot12LoadEnginePreview(Slot12EngineCard card){
        try{
            var path=DesktopWallpaperSource.ResolvePreview(card.Engine,card.Manifest,false);
            var frame=path==null?null:DesktopWallpaperSource.ReadPreviewImage(path,1000);
            return frame==null?null:Tuple.Create(path,frame);
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
        catch(ArgumentException){return null;}catch(NotSupportedException){return null;}
        catch(FileFormatException){return null;}catch(InvalidOperationException){return null;}
    }


    const string Slot12LivelyHelp="https://github.com/lively-community/lively/wiki/Command-Line-Controls#set-wallpaper";
    enum Slot12LivelyResult { Sent, NotRunning, BlockedByEngine, InvalidVideo, UnverifiedInstall, Rejected }
    // A native Lively command is only accepted for a validated install and an already-running matching process.
    // No PATH lookup, elevation, install, executable auto-selection from a file next to the MP4, or monitor inference.
    static string Slot12LivelyArguments(string selected){
        var file=DesktopWallpaperSource.LocalAbsolute(selected);
        return file!=null&&String.Equals(Path.GetExtension(file),".mp4",StringComparison.OrdinalIgnoreCase)?
            "setwp --file \""+file+"\"":null;
    }
    static bool Slot12LivelyIdentity(string product){
        return String.Equals(product,"Lively",StringComparison.OrdinalIgnoreCase)||
            String.Equals(product,"Lively Wallpaper",StringComparison.OrdinalIgnoreCase);
    }
    static bool Slot12LivelyPublisher(string publisher){
        return String.Equals(publisher,"rocksdanister",StringComparison.OrdinalIgnoreCase)||
            String.Equals(publisher,"Dani John",StringComparison.OrdinalIgnoreCase);
    }
    static bool Slot12ProgramFilesInstall(string folder){
        foreach(var root in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}){
            if(!String.IsNullOrEmpty(root)&&folder.StartsWith(root.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase))return true;
        }
        return false;
    }
    static string[] Slot12LivelyRegistryCandidates(){
        var paths=new List<string>();
        const string uninstall=@"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            try{
                using(var root=RegistryKey.OpenBaseKey(RegistryHive.LocalMachine,view))
                using(var key=root.OpenSubKey(uninstall,false)){
                    if(key==null)continue;
                    foreach(var name in key.GetSubKeyNames().Take(5000)){
                        using(var sub=key.OpenSubKey(name,false)){
                            if(sub==null||!Slot12LivelyIdentity(sub.GetValue("DisplayName") as string)||
                                !Slot12LivelyPublisher(sub.GetValue("Publisher") as string))continue;
                            var folder=Slot12LibraryRoot(sub.GetValue("InstallLocation") as string);
                            if(folder!=null&&Slot12ProgramFilesInstall(folder))paths.Add(Path.Combine(folder,"Lively.exe"));
                        }
                    }
                }
            }catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}catch(IOException){}
        }
        return paths.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential,CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    struct Slot12TrustFile {
        public uint Size;
        [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)]
        public string Name;
        public IntPtr Handle,KnownSubject;
    }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    struct Slot12TrustData {
        public uint Size;
        public IntPtr Policy,Sip;
        public uint Ui,Revocation,Choice;
        public IntPtr File;
        public uint Action;
        public IntPtr State,Url;
        public uint Flags,UiContext;
        public IntPtr SignatureSettings;
    }
    [System.Runtime.InteropServices.DllImport("wintrust.dll",ExactSpelling=true,PreserveSig=true)]
    static extern int WinVerifyTrust(IntPtr window,ref Guid action,ref Slot12TrustData data);
    static bool Slot12SignedLively(string file){
        var info=new Slot12TrustFile{Size=(uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Slot12TrustFile)),Name=file};
        IntPtr memory=System.Runtime.InteropServices.Marshal.AllocHGlobal((int)info.Size);
        try{
            System.Runtime.InteropServices.Marshal.StructureToPtr(info,memory,false);
            var data=new Slot12TrustData{Size=(uint)System.Runtime.InteropServices.Marshal.SizeOf(typeof(Slot12TrustData)),Ui=2,Choice=1,File=memory,Flags=0x1000};
            var policy=new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
            if(WinVerifyTrust(new IntPtr(-1),ref policy,ref data)!=0)return false;
            using(var certificate=new System.Security.Cryptography.X509Certificates.X509Certificate2(
                System.Security.Cryptography.X509Certificates.X509Certificate.CreateFromSignedFile(file)))
                return Slot12LivelyPublisher(certificate.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName,false));
        }catch(System.Security.Cryptography.CryptographicException){return false;}
        finally{
            System.Runtime.InteropServices.Marshal.DestroyStructure(memory,typeof(Slot12TrustFile));
            System.Runtime.InteropServices.Marshal.FreeHGlobal(memory);
        }
    }
    static bool Slot12VerifiedLively(string file,string[] registered){
        if(file==null||!String.Equals(Path.GetFileName(file),"Lively.exe",StringComparison.OrdinalIgnoreCase)||
            !DesktopWallpaperSource.SafeFile(file,Path.GetDirectoryName(file)))return false;
        var metadata=System.Diagnostics.FileVersionInfo.GetVersionInfo(file);
        if(!Slot12LivelyIdentity(metadata.ProductName)&&!Slot12LivelyIdentity(metadata.FileDescription))return false;
        return registered.Contains(file,StringComparer.OrdinalIgnoreCase)||Slot12SignedLively(file);
    }
    static bool Slot12LivelyRunning(string exe){
        int session;
        using(var current=System.Diagnostics.Process.GetCurrentProcess())session=current.SessionId;
        bool found=false;
        foreach(var process in System.Diagnostics.Process.GetProcessesByName("Lively")){
            using(process){
                if(found)continue;
                try{found=process.SessionId==session&&!process.HasExited&&
                    String.Equals(exe,DesktopWallpaperSource.LocalAbsolute(process.MainModule.FileName),StringComparison.OrdinalIgnoreCase);}
                catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
            }
        }
        return found;
    }
    static bool Slot12IsMp4(string path){
        if(!DesktopWallpaperSource.SafeFile(path,Path.GetDirectoryName(path)))return false;
        using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(input.Length<16||input.Length>8L*1024*1024*1024)return false;
            var header=new byte[12];
            if(input.Read(header,0,header.Length)!=header.Length)return false;
            return header[4]=='f'&&header[5]=='t'&&header[6]=='y'&&header[7]=='p';
        }
    }
    static Slot12LivelyResult Slot12SendLivelyMp4(string selected,string explicitExe){
        var args=Slot12LivelyArguments(selected);
        if(args==null||!Slot12IsMp4(DesktopWallpaperSource.LocalAbsolute(selected)))return Slot12LivelyResult.InvalidVideo;
        using(var engine=DesktopWallpaperSource.FindRunningEngine()){if(engine!=null)return Slot12LivelyResult.BlockedByEngine;}
        var registered=Slot12LivelyRegistryCandidates();
        var paths=explicitExe==null?registered:new[]{DesktopWallpaperSource.LocalAbsolute(explicitExe)};
        var valid=paths.Where(p=>Slot12VerifiedLively(p,registered)).ToArray();
        if(valid.Length==0)return Slot12LivelyResult.UnverifiedInstall;
        var exe=valid.FirstOrDefault(Slot12LivelyRunning);
        if(exe==null)return Slot12LivelyResult.NotRunning;
        using(var child=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe,args){
            WorkingDirectory=Path.GetDirectoryName(exe),UseShellExecute=false,CreateNoWindow=true,WindowStyle=System.Diagnostics.ProcessWindowStyle.Hidden
        })){
            if(child==null||!child.WaitForExit(3500)||child.ExitCode!=0)return Slot12LivelyResult.Rejected;
            return Slot12LivelyResult.Sent;
        }
    }

    FrameworkElement BuildSlot12LiveWallpaper(){
        var view=new StackPanel{Name="Slot12LiveWallpaper"};
        view.Children.Add(StudioTitle(L("Живые обои","Live wallpapers"),24));
        var intro=GuideText(L("Установленное в Steam читается с диска; Slot показывает постеры проектов, а не снимки рабочего стола.",
            "Steam downloads are indexed locally. Slot shows project posters, not desktop captures."),12,StudioMuted);
        view.Children.Add(intro);
        var actions=new WrapPanel{Margin=new Thickness(0,8,0,8)};view.Children.Add(actions);
        var status=GuideText("",12,StudioMuted);status.Name="Slot12EngineStatus";view.Children.Add(status);
        var search=new TextBox{Name="Slot12EngineSearch",ToolTip=L("Поиск по названию или ID Workshop","Search by title or Workshop ID"),Margin=new Thickness(0,6,0,6)};
        System.Windows.Automation.AutomationProperties.SetName(search,(string)search.ToolTip);view.Children.Add(search);
        var list=new ListBox{Name="Slot12EngineProjects",MaxHeight=255,MinHeight=95};view.Children.Add(list);
        var poster=new Image{Height=218,Stretch=Stretch.Uniform,Margin=new Thickness(0,8,0,8),Visibility=Visibility.Collapsed};
        view.Children.Add(poster);
        var monitor=new ComboBox{Name="Slot12EngineMonitor",MinWidth=185,Margin=new Thickness(0,0,8,0)};
        monitor.Items.Add(L("По умолчанию в Wallpaper Engine","Wallpaper Engine default"));
        if(!IsDesignSelfTest){
            int count=Math.Min(32,System.Windows.Forms.Screen.AllScreens.Length);
            for(int i=0;i<count;i++)monitor.Items.Add(L("Монитор Wallpaper Engine № ","Wallpaper Engine monitor # ")+i.ToString(CultureInfo.CurrentCulture));
        }
        System.Windows.Automation.AutomationProperties.SetName(monitor,L("Монитор по индексу Wallpaper Engine","Monitor by Wallpaper Engine index"));
        monitor.SelectedIndex=0;
        Func<int?> monitorIndex=()=>monitor.SelectedIndex<=0?(int?)null:monitor.SelectedIndex-1;
        var applyBar=new WrapPanel{Margin=new Thickness(0,8,0,8)};view.Children.Add(applyBar);applyBar.Children.Add(monitor);
        var index=new Slot12EngineIndex();
        CancellationTokenSource scanToken=null;
        int previewVersion=0;bool busy=false,didScan=false;
        var previewGate=new SemaphoreSlim(1,1);
        string selectedPosterPath=null;
        Func<Func<Task<DesktopWallpaperInstallResult>>,bool,Task> run=async (action,expectEngine)=>{
            if(IsDesignSelfTest||busy)return;
            busy=true;status.Foreground=StudioMuted;status.Text=L("Применяю…","Applying…");
            try{
                var result=await action();
                status.Foreground=result.Success?StudioGood:StudioError;
                status.Text=WallpaperInstallMessage(result,expectEngine);
            }catch(Exception){status.Foreground=StudioError;status.Text=L("Не удалось применить обои.","Couldn't apply the wallpaper.");}
            finally{busy=false;}
        };
        var apply=StudioButton(L("Установить на монитор","Apply to monitor"),async ()=>{
            var card=list.SelectedItem as Slot12EngineCard;
            if(card!=null)await run(()=>DesktopWallpaperInstall.ApplyWallpaperEngineProjectAsync(card.Manifest,monitorIndex()),true);
        },true);apply.IsEnabled=false;applyBar.Children.Add(apply);
        var still=StudioButton(L("Установить постер в Windows","Set poster in Windows"),async ()=>{
            var path=selectedPosterPath;if(path!=null)await run(()=>DesktopWallpaperInstall.ApplyLocalImageAsync(path),false);
        });still.IsEnabled=false;applyBar.Children.Add(still);
        var itemPage=StudioButton(L("Страница обоев в Steam","Wallpaper page on Steam"),()=>{
            var card=list.SelectedItem as Slot12EngineCard;
            var url=card==null?null:Slot12WorkshopUrl(card.WorkshopId);
            if(url!=null&&!IsDesignSelfTest)OpenDeskLink(url);
        });itemPage.IsEnabled=false;applyBar.Children.Add(itemPage);
        Action filter=()=>{
            var query=search.Text.Trim();
            list.ItemsSource=index.Cards.Where(x=>query.Length==0||x.Title.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0||
                (x.WorkshopId??"").IndexOf(query,StringComparison.Ordinal)>=0).OrderBy(x=>x.Title,StringComparer.CurrentCultureIgnoreCase).ToArray();
        };
        search.TextChanged+=(sender,args)=>filter();
        list.SelectionChanged+=async (sender,args)=>{
            int version=++previewVersion;
            selectedPosterPath=null;still.IsEnabled=false;poster.Source=null;poster.Visibility=Visibility.Collapsed;
            var card=list.SelectedItem as Slot12EngineCard;
            apply.IsEnabled=card!=null;itemPage.IsEnabled=card!=null&&Slot12WorkshopUrl(card.WorkshopId)!=null;
            if(card==null||IsDesignSelfTest)return;
            await previewGate.WaitAsync();
            try{
                if(version!=previewVersion||!view.IsLoaded)return;
                var loaded=await Task.Run(()=>Slot12LoadEnginePreview(card));
                if(version!=previewVersion||!view.IsLoaded||loaded==null)return;
                selectedPosterPath=loaded.Item1;poster.Source=loaded.Item2;poster.Visibility=Visibility.Visible;still.IsEnabled=true;
            }finally{previewGate.Release();}
        };
        Action scan=async ()=>{
            if(IsDesignSelfTest)return;
            if(scanToken!=null)scanToken.Cancel();
            var token=new CancellationTokenSource();scanToken=token;
            status.Foreground=StudioMuted;status.Text=L("Индексирую Steam…","Indexing Steam…");
            try{
                var found=await Task.Run(()=>Slot12ScanEngine(token.Token),token.Token);
                if(token.IsCancellationRequested||!view.IsLoaded)return;
                index=found;didScan=true;filter();
                status.Text=found.Cards.Count.ToString(CultureInfo.CurrentCulture)+L(" проектов"," projects")
                    +(found.Installed?(found.Running?"":L(" · Запусти Wallpaper Engine для применения"," · Start Wallpaper Engine to apply"))
                    :L(" · Wallpaper Engine не найден"," · Wallpaper Engine not found"))
                    +(found.Limited?L(" · Достигнут предел индекса"," · Index limit reached"):"");
            }catch(OperationCanceledException){}
            catch(Exception){if(!token.IsCancellationRequested){status.Foreground=StudioError;status.Text=L("Не удалось прочитать библиотеки Steam.","Couldn't read Steam libraries.");}}
            finally{if(scanToken==token)scanToken=null;token.Dispose();}
        };
        actions.Children.Add(StudioButton(L("Обновить список","Refresh installed projects"),()=>scan()));
        actions.Children.Add(StudioButton(L("Открыть Steam Workshop","Open Steam Workshop"),()=>{if(!IsDesignSelfTest)OpenDeskLink(Slot12Workshop);}));

        string explicitLively=null;
        var useLively=new CheckBox{Name="Slot12UseLively",Content=L("Использовать Lively для MP4","Use Lively for MP4"),Foreground=StudioText,
            VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,8,0)};
        actions.Children.Add(useLively);
        var chooseLively=StudioButton(L("Указать Lively.exe…","Locate Lively.exe…"),()=>{
            if(IsDesignSelfTest)return;
            var picker=new OpenFileDialog{Title=L("Установленный Lively Wallpaper","Installed Lively Wallpaper"),Filter="Lively.exe|Lively.exe",CheckFileExists=true};
            if(picker.ShowDialog(this)==true){explicitLively=picker.FileName;status.Text=L("Проверю эту установку при применении MP4.","This install will be checked when applying the MP4.");}
        });
        chooseLively.IsEnabled=false;actions.Children.Add(chooseLively);
        useLively.Checked+=(sender,args)=>chooseLively.IsEnabled=true;
        useLively.Unchecked+=(sender,args)=>chooseLively.IsEnabled=false;
        actions.Children.Add(StudioButton(L("Выбрать локальный MP4…","Choose local MP4…"),async ()=>{
            if(IsDesignSelfTest||busy)return;
            bool lively=useLively.IsChecked==true;
            var picker=new OpenFileDialog{Title=L("Локальные живые обои","Local live wallpaper"),Filter="MP4|*.mp4",CheckFileExists=true};
            if(picker.ShowDialog(this)!=true)return;
            if(!lively){await run(()=>DesktopWallpaperInstall.ApplySelectedMp4Async(picker.FileName,monitorIndex()),true);return;}
            busy=true;
            status.Foreground=StudioMuted;
            status.Text=L("Передаю MP4 в Lively…","Sending the MP4 to Lively…");
            try{
                var result=await Task.Run(()=>Slot12SendLivelyMp4(picker.FileName,explicitLively));
                status.Foreground=result==Slot12LivelyResult.Sent?StudioMuted:StudioError;
                if(result==Slot12LivelyResult.Sent)status.Text=L("Запрос передан в Lively для главного экрана. Результат проверь в Lively.",
                    "Request sent to Lively for its primary display. Check the result in Lively.");
                else if(result==Slot12LivelyResult.BlockedByEngine)status.Text=L("Сначала выйди из Wallpaper Engine, чтобы движки не пересекались.",
                    "Exit Wallpaper Engine first so the two engines do not overlap.");
                else if(result==Slot12LivelyResult.NotRunning)status.Text=L("Запусти проверенный Lively вручную или выбери статичный кадр.",
                    "Start the verified Lively install yourself or choose a still frame.");
                else if(result==Slot12LivelyResult.UnverifiedInstall)status.Text=L("Официальный Lively не найден или не подтверждён. Можно выбрать статичный кадр.",
                    "An official Lively install could not be verified. You can choose a still frame.");
                else status.Text=L("Lively не принял локальный MP4. Можно выбрать статичный кадр.",
                    "Lively did not accept the local MP4. You can choose a still frame.");
            }catch(Exception){status.Foreground=StudioError;status.Text=L("Не удалось передать MP4. Можно выбрать статичный кадр.",
                "Could not send the MP4. You can choose a still frame.");}
            finally{busy=false;}
        }));
        actions.Children.Add(StudioButton(L("Выбрать статичный кадр…","Choose a still frame…"),async ()=>{
            if(IsDesignSelfTest||busy)return;
            var picker=new OpenFileDialog{Title=L("Статичные обои Windows","Windows still wallpaper"),Filter="PNG, JPG, BMP|*.png;*.jpg;*.jpeg;*.bmp",CheckFileExists=true};
            if(picker.ShowDialog(this)==true)await run(()=>DesktopWallpaperInstall.ApplyLocalImageAsync(picker.FileName),false);
        }));
        actions.Children.Add(StudioButton(L("Справка Lively","Lively help"),()=>{if(!IsDesignSelfTest)OpenDeskLink(Slot12LivelyHelp);}));
        view.Children.Add(StudioTitle(L("Оригинальные анимации Slot","Slot original animated scenes"),17));
        var originals=new WrapPanel{Margin=new Thickness(0,6,0,8)};view.Children.Add(originals);
        foreach(var entry in WallpaperCards.Where(x=>x.Category=="animated")){
            var spec=entry;
            var block=new StackPanel{Width=215,Margin=new Thickness(0,0,7,7)};
            block.Children.Add(new Border{Height=80,Background=WallpaperCardBrush(spec),CornerRadius=new CornerRadius(8)});
            block.Children.Add(StudioTitle(spec.Title,13));
            block.Children.Add(StudioButton(L("Установить анимацию","Set live wallpaper"),async ()=>{
                if(!IsDesignSelfTest)await run(()=>DesktopWallpaperInstall.ApplyBuiltInAnimatedAsync(
                    DesktopWallpaperInstall.RenderStaticArt(WallpaperCardBrush(spec),1920,1080),spec.TintC,monitorIndex()),true);
            }));
            block.Children.Add(StudioButton(L("Установить статичный кадр","Set still frame"),async ()=>{
                if(!IsDesignSelfTest)await run(()=>DesktopWallpaperInstall.ApplyBitmapAsync(
                    DesktopWallpaperInstall.RenderStaticArt(WallpaperCardBrush(spec),3840,2160)),false);
            }));
            originals.Children.Add(StudioCard(block,7));
        }
        view.Loaded+=(sender,args)=>{if(!didScan&&scanToken==null)scan();};
        view.Unloaded+=(sender,args)=>{var token=scanToken;scanToken=null;if(token!=null)token.Cancel();previewVersion++;};
        return view;
    }
    void CheckSlot12LiveWallpaper(){
        string vdf="\"libraryfolders\" { \"0\" { \"path\" \"C:\\\\Steam\" \"apps\" { \"path\" \"E:\\\\Ignored\" } } "+
            "\"1\" \"D:\\\\Games\" \"2\" { \"path\" \"C:\\\\Steam\" } \"3\" { \"path\" \"\\\\server\\\\Share\" } }";
        var paths=Slot12SteamLibraryPaths(vdf);
        CheckStudio(Slot12LibraryRoot("F:/")==@"F:\","Workshop libraries may be installed directly at a drive root");
        CheckStudio(paths.SequenceEqual(new[]{@"C:\Steam",@"D:\Games"}),"Steam libraries parse modern and legacy entries without unrelated paths");
        CheckStudio(Slot12WorkshopUrl("123")=="https://steamcommunity.com/sharedfiles/filedetails/?id=123"&&
            Slot12WorkshopUrl("123&x=1")==null&&Slot12WorkshopUrl("0")==null,"Steam links use only canonical numeric public IDs");
        var project=new DesktopWallpaperInstall.EngineProject(@"C:\Steam\project.json",@"C:\Steam\movie.mp4");
        CheckStudio(DesktopWallpaperInstall.BuildOpenArguments(project,1)=="-control openWallpaper -file \"C:\\Steam\\project.json\" -monitor 1"&&
            DesktopWallpaperSource.MonitorArgument(-1)==""&&DesktopWallpaperSource.MonitorArgument(null)=="","Wallpaper CLI has typed monitor scoping for apply and verification");
        CheckStudio(Slot12LivelyArguments(@"D:\Movies\A loop.mp4")=="setwp --file \"D:\\Movies\\A loop.mp4\""&&
            Slot12LivelyArguments(@"\\host\media\clip.mp4")==null&&Slot12LivelyArguments(@"C:\clip.html")==null&&
            Slot12LivelyArguments("random")==null&&!Slot12LivelyPublisher("Unknown publisher"),"Lively accepts only explicit local media, never uses ambiguous monitor indices or arbitrary binaries");
        CheckStudio(((FrameworkElement)BuildSlot12LiveWallpaper()).Name=="Slot12LiveWallpaper","Live wallpaper page builds without starting Steam, browser, or wallpaper engine");
    }
}
