using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

public partial class Desk {
    sealed class SlotWallpaperRoutineState {
        public bool Enabled{get;set;}
        public bool UsePersonal{get;set;}
        public string Folder{get;set;}
        public string LastPath{get;set;}
        public long LastPeriod{get;set;}
        public List<SlotWallpaperRecent> Recent{get;set;}
    }
    sealed class SlotWallpaperRecent {
        public string Path{get;set;}
        public string Name{get;set;}
        public DateTime Applied{get;set;}
    }
    const int SlotWallpaperRecentCount=8;
    const int SlotWallpaperCandidateLimit=160;
    const long SlotWallpaperMaxInput=25L*1024*1024;
    readonly DispatcherTimer slotWallpaperTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMinutes(1)};
    SlotWallpaperRoutineState slotWallpaperRoutine;
    bool slotWallpaperRoutinesStarted,slotWallpaperRoutineBusy;
    int slotWallpaperRoutineEpoch;
    DateTime slotWallpaperNextTry=DateTime.MinValue;
    Action slotWallpaperRoutinesChanged;
    string slotWallpaperRoutineStatus;
    static string WallRoutineConfig(string root){return Path.Combine(root,"wallpaper-routines.json");}
    static bool WallRoutineFailure(Exception e){return e is IOException||e is UnauthorizedAccessException||e is ArgumentException||
        e is InvalidOperationException||e is NotSupportedException||e is System.Security.SecurityException;}
    static string WallRoutineFolder(string raw){
        try{
            var path=DesktopWallpaperSource.LocalAbsolute(raw);
            return path!=null&&DesktopWallpaperSource.IsFixedLocalPath(path)&&Directory.Exists(path)&&DesktopWallpaperSource.NoReparsePoints(path)?path:null;
        }catch(Exception e){if(!WallRoutineFailure(e))throw;return null;}
    }
    static string WallRoutineFile(string raw){
        try{
            var path=DesktopWallpaperSource.LocalAbsolute(raw);
            if(path==null||!DesktopWallpaperSource.IsFixedLocalPath(path)||!File.Exists(path)||!DesktopWallpaperSource.NoReparsePoints(path))return null;
            string suffix=Path.GetExtension(path).ToLowerInvariant();
            if(suffix!=".jpg"&&suffix!=".jpeg"&&suffix!=".png"&&suffix!=".bmp")return null;
            long bytes=new FileInfo(path).Length;
            return bytes>0&&bytes<=SlotWallpaperMaxInput?path:null;
        }catch(Exception e){if(!WallRoutineFailure(e))throw;return null;}
    }
    static SlotWallpaperRoutineState ReadSlotWallpaperRoutine(string root){
        var empty=new SlotWallpaperRoutineState{Recent=new List<SlotWallpaperRecent>()};
        try{
            var path=WallRoutineConfig(root);
            if(!File.Exists(path)||!DesktopWallpaperSource.NoReparsePoints(path)||new FileInfo(path).Length>128*1024)return empty;
            var saved=json.Deserialize<SlotWallpaperRoutineState>(File.ReadAllText(path));
            if(saved==null)return empty;
            saved.Recent=(saved.Recent??new List<SlotWallpaperRecent>()).Where(x=>x!=null&&x.Path!=null).Take(SlotWallpaperRecentCount).ToList();
            return saved;
        }catch(Exception e){if(!WallRoutineFailure(e))throw;return empty;}
    }
    static bool WriteSlotWallpaperRoutine(string root,SlotWallpaperRoutineState value){
        string stage=null;
        try{
            Directory.CreateDirectory(root);
            if(WallRoutineFolder(root)==null)return false;
            var path=WallRoutineConfig(root);
            stage=Path.Combine(root,"wall-routine-"+Guid.NewGuid().ToString("N")+".tmp");
            File.WriteAllText(stage,json.Serialize(value),new System.Text.UTF8Encoding(false));
            if(File.Exists(path)){
                if(!DesktopWallpaperSource.NoReparsePoints(path))return false;
                File.Replace(stage,path,null);
            }else File.Move(stage,path);
            return true;
        }catch(Exception e){if(!WallRoutineFailure(e))throw;return false;}
        finally{
            try{if(stage!=null&&File.Exists(stage)&&DesktopWallpaperSource.NoReparsePoints(stage))File.Delete(stage);}
            catch(Exception e){if(!WallRoutineFailure(e))throw;}
        }
    }
    SlotWallpaperRoutineState GetWallRoutine(){
        return slotWallpaperRoutine??(slotWallpaperRoutine=IsDesignSelfTest?new SlotWallpaperRoutineState{Recent=new List<SlotWallpaperRecent>()}:ReadSlotWallpaperRoutine(folder));
    }
    bool SaveSlotWallpaperRoutine(){return IsDesignSelfTest||WriteSlotWallpaperRoutine(folder,GetWallRoutine());}
    static long SlotWallpaperPeriod(DateTime now){
        var day=now.Date;
        if(now.Hour<8)return day.AddDays(-1).AddHours(20).Ticks;
        return day.AddHours(now.Hour<20?8:20).Ticks;
    }
    static string[] SlotWallpaperCandidates(string chosenFolder,bool personal,string root){
        try{
            if(personal)return SlotPersonalReadIndex(root)
                .Select(x=>WallRoutineFile(SlotPersonalPath(root,x.Key))).Where(x=>x!=null).Take(SlotWallpaperCandidateLimit).ToArray();
            var directory=WallRoutineFolder(chosenFolder);
            if(directory==null)return new string[0];
            return Directory.EnumerateFiles(directory,"*",SearchOption.TopDirectoryOnly).Take(1200)
                .Select(WallRoutineFile).Where(x=>x!=null).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).Take(SlotWallpaperCandidateLimit).ToArray();
        }catch(Exception e){if(!WallRoutineFailure(e))throw;return new string[0];}
    }
    static string[] OrderedSlotWallpaperCandidates(string[] candidates,string last){
        int i=Array.FindIndex(candidates,path=>String.Equals(path,last,StringComparison.OrdinalIgnoreCase));
        return candidates.Skip(i+1).Concat(candidates.Take(Math.Max(0,i))).ToArray();
    }
    bool WallRoutineBlocked(){return quitting||fullscreenPaused||IsDesignPreview||IsDesignSelfTest||ForegroundBlocksSlot();}
    void StartSlotWallpaperRoutines(){
        if(slotWallpaperRoutinesStarted||IsDesignPreview||IsDesignSelfTest)return;
        slotWallpaperRoutinesStarted=true;
        slotWallpaperTimer.Tick+=(sender,args)=>CheckSlotWallpaperRoutine();
        FullscreenActivityChanged+=ResumeSlotWallpaperRoutine;
        UpdateSlotWallpaperTimer();
    }
    void StopSlotWallpaperRoutines(){
        slotWallpaperRoutineEpoch++;
        slotWallpaperTimer.Stop();
        FullscreenActivityChanged-=ResumeSlotWallpaperRoutine;
    }
    void ResumeSlotWallpaperRoutine(){if(!fullscreenPaused)CheckSlotWallpaperRoutine();}
    void UpdateSlotWallpaperTimer(){
        if(!slotWallpaperRoutinesStarted||!GetWallRoutine().Enabled){slotWallpaperTimer.Stop();return;}
        if(!slotWallpaperTimer.IsEnabled)slotWallpaperTimer.Start();
        CheckSlotWallpaperRoutine();
    }
    void RaiseSlotWallpaperRoutinesChanged(){var changed=slotWallpaperRoutinesChanged;if(changed!=null)changed();}
    async void CheckSlotWallpaperRoutine(){
        if(!slotWallpaperRoutinesStarted||slotWallpaperRoutineBusy||WallRoutineBlocked()||DateTime.UtcNow<slotWallpaperNextTry)return;
        var settings=GetWallRoutine();
        long period=SlotWallpaperPeriod(DateTime.Now);
        if(!settings.Enabled||settings.LastPeriod>=period)return;
        string folderChoice=settings.Folder,last=settings.LastPath;
        bool personal=settings.UsePersonal;
        int epoch=slotWallpaperRoutineEpoch;
        slotWallpaperRoutineBusy=true;
        try{
            var candidates=await Task.Run(()=>SlotWallpaperCandidates(folderChoice,personal,folder));
            if(WallRoutineBlocked()||epoch!=slotWallpaperRoutineEpoch||!settings.Enabled)return;
            var next=OrderedSlotWallpaperCandidates(candidates,last);
            if(next.Length==0){
                slotWallpaperRoutineStatus=candidates.Length==0?L("В источнике нет подходящих картинок.","No supported images in the selected source."):null;
                slotWallpaperNextTry=DateTime.UtcNow.AddMinutes(5);return;
            }
            foreach(var item in next.Take(4)){
                if(WallRoutineBlocked()||epoch!=slotWallpaperRoutineEpoch||!settings.Enabled)return;
                var result=await DesktopWallpaperInstall.ApplyLocalImageAsync(item);
                if(result.Success){
                    settings.LastPeriod=period;settings.LastPath=item;slotWallpaperRoutineStatus=null;
                    RememberSlotWallpaperResult(result,item,null);
                    return;
                }
                if(result.Status!=DesktopWallpaperInstallStatus.InvalidImage)break;
            }
            slotWallpaperRoutineStatus=L("Не удалось сменить обои. Slot повторит позже.","Could not set a wallpaper. Slot will retry later.");
            slotWallpaperNextTry=DateTime.UtcNow.AddMinutes(5);
        }catch(Exception e){if(!WallRoutineFailure(e))throw;slotWallpaperNextTry=DateTime.UtcNow.AddMinutes(5);}
        finally{slotWallpaperRoutineBusy=false;RaiseSlotWallpaperRoutinesChanged();}
    }
    static void PushSlotWallpaperRecent(SlotWallpaperRoutineState settings,string path,string label,DateTime applied){
        settings.Recent.RemoveAll(x=>String.Equals(x.Path,path,StringComparison.OrdinalIgnoreCase));
        string name=SlotPersonalTitle(String.IsNullOrWhiteSpace(label)?Path.GetFileNameWithoutExtension(path):label);
        settings.Recent.Insert(0,new SlotWallpaperRecent{Path=path,Name=name,Applied=applied});
        if(settings.Recent.Count>SlotWallpaperRecentCount)settings.Recent.RemoveRange(SlotWallpaperRecentCount,settings.Recent.Count-SlotWallpaperRecentCount);
    }
    void RememberSlotWallpaperResult(DesktopWallpaperInstallResult result,string path,string label){
        if(result==null||!result.Success||IsDesignPreview||IsDesignSelfTest)return;
        path=WallRoutineFile(path);
        if(path==null)return;
        PushSlotWallpaperRecent(GetWallRoutine(),path,label,DateTime.Now);
        SaveSlotWallpaperRoutine();RaiseSlotWallpaperRoutinesChanged();
    }
    FrameworkElement BuildSlotWallpaperRoutines(){
        var settings=GetWallRoutine();
        var body=new StackPanel{Name="SlotWallpaperRoutinePanel",Margin=new Thickness(0,0,12,10)};
        body.Children.Add(StudioTitle(L("Смена обоев по расписанию","Wallpaper schedule"),22));
        var details=Label(L("Slot меняет обои в 08:00 и 20:00 по местному времени. В игре или на полном экране ждёт, пока освободится рабочий стол.",
            "Slot changes wallpapers at 08:00 and 20:00 local time. It waits during games and fullscreen use."),13,StudioMuted);
        details.TextWrapping=TextWrapping.Wrap;body.Children.Add(details);
        var source=Label("",13,StudioMuted);source.TextWrapping=TextWrapping.Wrap;body.Children.Add(source);
        var status=Label("",13,StudioMuted);status.TextWrapping=TextWrapping.Wrap;body.Children.Add(status);
        var actions=new WrapPanel();body.Children.Add(actions);
        var toggle=(Button)null;
        Action configure=()=>{
            slotWallpaperRoutineEpoch++;
            slotWallpaperNextTry=DateTime.MinValue;
            slotWallpaperRoutineStatus=null;
            settings.LastPeriod=SlotWallpaperPeriod(DateTime.Now);
            if(!SaveSlotWallpaperRoutine()){
                settings.Enabled=false;
                slotWallpaperRoutineStatus=L("Не удалось сохранить расписание.","Could not save the schedule.");
            }
            RaiseSlotWallpaperRoutinesChanged();UpdateSlotWallpaperTimer();
        };
        toggle=StudioButton("",()=>{
            if(!settings.Enabled&&!settings.UsePersonal&&WallRoutineFolder(settings.Folder)==null)return;
            settings.Enabled=!settings.Enabled;configure();
        },true);toggle.Name="SlotWallpaperRoutineToggle";actions.Children.Add(toggle);
        var choose=StudioButton(L("Выбрать папку…","Choose folder…"),()=>{
            if(IsDesignSelfTest||IsDesignPreview)return;
            using(var dialog=new Forms.FolderBrowserDialog{ShowNewFolderButton=false,Description=L("Локальная папка с обоями","Local wallpaper folder")}){
                if(dialog.ShowDialog()!=Forms.DialogResult.OK)return;
                var dir=WallRoutineFolder(dialog.SelectedPath);
                if(dir==null){slotWallpaperRoutineStatus=L("Выбери папку на локальном диске без ссылок.","Choose a real folder on a local disk.");RaiseSlotWallpaperRoutinesChanged();return;}
                settings.Folder=dir;settings.UsePersonal=false;configure();
            }
        });
        choose.Name="SlotWallpaperRoutineFolder";actions.Children.Add(choose);
        var usePersonal=StudioButton(L("Использовать «Мои обои»","Use My wallpapers"),()=>{
            settings.UsePersonal=true;configure();
        });
        usePersonal.Name="SlotWallpaperRoutinePersonal";actions.Children.Add(usePersonal);
        var recentHeader=StudioTitle(L("Недавние обои","Recent wallpapers"),20);
        recentHeader.Margin=new Thickness(0,20,0,5);body.Children.Add(recentHeader);
        var recents=new StackPanel{Name="SlotWallpaperRoutineHistory"};body.Children.Add(recents);
        Action draw=()=>{
            source.Text=settings.UsePersonal?L("Источник: Мои обои","Source: My wallpapers"):String.IsNullOrEmpty(settings.Folder)?
                L("Источник пока не выбран.","No source selected."):L("Папка: ","Folder: ")+settings.Folder;
            status.Text=slotWallpaperRoutineStatus??(settings.Enabled?L("Расписание включено.","Schedule on."):L("Расписание выключено.","Schedule off."));
            toggle.Content=settings.Enabled?L("Выключить расписание","Turn schedule off"):L("Включить расписание","Turn schedule on");
            toggle.IsEnabled=settings.Enabled||settings.UsePersonal||!String.IsNullOrEmpty(settings.Folder);
            recents.Children.Clear();
            if(settings.Recent.Count==0)recents.Children.Add(Label(L("Здесь появятся успешно установленные локальные обои.","Successfully applied local wallpapers will appear here."),13,StudioMuted));
            foreach(var recent in settings.Recent.ToArray()){
                var row=new DockPanel{Margin=new Thickness(0,0,0,4)};
                var restore=StudioButton(L("Восстановить","Restore"),async ()=>{
                    if(IsDesignSelfTest||IsDesignPreview)return;
                    var safe=WallRoutineFile(recent.Path);
                    if(safe==null){slotWallpaperRoutineStatus=L("Исходный файл больше недоступен.","The original file is no longer available.");RaiseSlotWallpaperRoutinesChanged();return;}
                    if(ForegroundBlocksSlot()){slotWallpaperRoutineStatus=L("Закрой полноэкранный режим перед восстановлением.","Exit fullscreen before restoring.");RaiseSlotWallpaperRoutinesChanged();return;}
                    var result=await DesktopWallpaperInstall.ApplyLocalImageAsync(safe);
                    slotWallpaperRoutineStatus=result.Success?L("Обои восстановлены.","Wallpaper restored."):L("Не удалось восстановить обои.","Could not restore the wallpaper.");
                    if(result.Success)RememberSlotWallpaperResult(result,safe,recent.Name);else RaiseSlotWallpaperRoutinesChanged();
                });
                DockPanel.SetDock(restore,Dock.Right);row.Children.Add(restore);
                row.Children.Add(Label(recent.Name+"  ·  "+recent.Applied.ToLocalTime().ToString("g",UiCulture),13,StudioText));
                recents.Children.Add(row);
            }
        };
        body.Loaded+=(sender,args)=>{slotWallpaperRoutinesChanged+=draw;draw();};
        body.Unloaded+=(sender,args)=>slotWallpaperRoutinesChanged-=draw;
        draw();return new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
    }
    void CheckSlotWallpaperRoutines(string temporaryRoot){
        var settings=new SlotWallpaperRoutineState{Recent=new List<SlotWallpaperRecent>()};
        CheckStudio(!settings.Enabled,"Wallpaper schedule requires explicit opt-in");
        var day=new DateTime(2026,12,3);
        CheckStudio(SlotWallpaperPeriod(day.AddHours(7))==day.AddHours(-4).Ticks&&SlotWallpaperPeriod(day.AddHours(8))==day.AddHours(8).Ticks&&
            SlotWallpaperPeriod(day.AddHours(19))==day.AddHours(8).Ticks&&SlotWallpaperPeriod(day.AddHours(20))==day.AddHours(20).Ticks,
            "Morning and evening periods roll over across midnight");
        CheckStudio(OrderedSlotWallpaperCandidates(new[]{"a","b","c"},"b").SequenceEqual(new[]{"c","a"}),"Schedule wraps without repeating the current wallpaper");
        var directory=Path.Combine(temporaryRoot,"wall-routine-test");Directory.CreateDirectory(directory);
        for(int i=0;i<12;i++)PushSlotWallpaperRecent(settings,Path.Combine(directory,i+".png"),null,day.AddMinutes(i));
        PushSlotWallpaperRecent(settings,Path.Combine(directory,"10.png"),"Reused",day);
        CheckStudio(settings.Recent.Count==8&&settings.Recent[0].Name=="Reused"&&settings.Recent.Count(x=>x.Name=="Reused")==1,"Recent history is bounded and unique");
        settings.Enabled=true;settings.UsePersonal=true;settings.LastPeriod=day.AddHours(8).Ticks;
        CheckStudio(WriteSlotWallpaperRoutine(directory,settings),"Routine configuration saved");
        var cloned=ReadSlotWallpaperRoutine(directory);
        CheckStudio(cloned.Enabled&&cloned.UsePersonal&&cloned.LastPeriod==settings.LastPeriod&&cloned.Recent.Count==8,
            "Schedule and recent history survive restart");
        CheckStudio(WallRoutineFile(@"\\server\share\x.png")==null&&WallRoutineFolder(@"\\server\share")==null,"Only local wallpaper sources allowed");
    }
}