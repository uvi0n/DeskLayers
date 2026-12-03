using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

public partial class Desk {
    const string SlotPersonalKeyPrefix="personal:";
    const int SlotPersonalCountLimit=120, SlotPersonalBatchLimit=24, SlotPersonalMaxIndex=128*1024;
    const long SlotPersonalMaxImage=16L*1024*1024, SlotPersonalMaxTotal=320L*1024*1024;
    static readonly object SlotPersonalLock=new object();
    sealed class SlotPersonalEntry {
        public string Key{get;set;} public string Title{get;set;}
        public int Width{get;set;} public int Height{get;set;}
        public DateTime Added{get;set;}
    }
    sealed class SlotPersonalImport {
        public int Added,AlreadySaved,Skipped;
    }

    static string SlotPersonalDirectory(string root){
        string full=DesktopWallpaperSource.LocalAbsolute(root==null?null:root.TrimEnd('\\','/'));
        return full!=null&&DesktopWallpaperSource.IsFixedLocalPath(full)?Path.Combine(full,"personal-wallpapers"):null;
    }
    static string SlotPersonalPath(string root,string key){
        if(key==null||key.Length!=SlotPersonalKeyPrefix.Length+64||!key.StartsWith(SlotPersonalKeyPrefix,StringComparison.Ordinal))return null;
        string hash=key.Substring(SlotPersonalKeyPrefix.Length);
        if(hash.Any(c=>!(c>='0'&&c<='9'||c>='a'&&c<='f')))return null;
        string dir=SlotPersonalDirectory(root);
        return dir==null?null:Path.Combine(dir,hash+".jpg");
    }
    static bool SlotPersonalFile(string path,long max){
        if(path==null||!File.Exists(path)||!DesktopWallpaperSource.NoReparsePoints(path))return false;
        long bytes=new FileInfo(path).Length;
        return bytes>0&&bytes<=max;
    }
    static bool SlotPersonalFailure(Exception error){
        return error is IOException||error is UnauthorizedAccessException||error is ArgumentException||error is InvalidOperationException||
            error is NotSupportedException||error is FileFormatException||error is System.Security.SecurityException||
            error is System.Runtime.InteropServices.COMException;
    }
    static BitmapSource ReadSlotPersonalWallpaper(string root,string key,int longestEdge=3840){
        string path=SlotPersonalPath(root,key);
        try{return SlotPersonalFile(path,SlotPersonalMaxImage)?DesktopWallpaperSource.ReadPreviewImage(path,longestEdge):null;}
        catch(Exception error){if(!SlotPersonalFailure(error))throw;return null;}
    }
    static string SlotPersonalTitle(string value){
        return new String((value??"").Where(c=>!Char.IsControl(c)&&Char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(100).ToArray()).Trim();
    }
    static SlotPersonalEntry[] SlotPersonalVisible(IEnumerable<SlotPersonalEntry> entries,string query,CultureInfo culture){
        var terms=SlotPersonalTitle(query).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
        if(terms.Length==0)return entries.ToArray();
        var comparer=culture.CompareInfo;
        return entries.Where(entry=>terms.All(term=>comparer.IndexOf(entry.Title??"",term,
            CompareOptions.IgnoreCase|CompareOptions.IgnoreNonSpace)>=0)).ToArray();
    }
    static List<SlotPersonalEntry> SlotPersonalReadIndex(string root){
        var dir=SlotPersonalDirectory(root);
        if(dir==null)throw new IOException("Invalid local wallpaper directory.");
        if(!Directory.Exists(dir))return new List<SlotPersonalEntry>();
        if(!DesktopWallpaperSource.NoReparsePoints(dir))throw new IOException("Invalid local wallpaper directory.");
        var index=Path.Combine(dir,"library.json");
        if(!File.Exists(index))return new List<SlotPersonalEntry>();
        if(!SlotPersonalFile(index,SlotPersonalMaxIndex))throw new IOException("Invalid wallpaper index.");
        var entries=new JavaScriptSerializer{MaxJsonLength=SlotPersonalMaxIndex,RecursionLimit=10}
            .Deserialize<SlotPersonalEntry[]>(File.ReadAllText(index,Encoding.UTF8));
        if(entries==null)throw new IOException("Invalid wallpaper index.");
        return entries.Take(SlotPersonalCountLimit).Where(x=>x!=null&&x.Width>=1&&x.Width<=3840&&x.Height>=1&&x.Height<=3840&&
            SlotPersonalFile(SlotPersonalPath(root,x.Key),SlotPersonalMaxImage))
            .GroupBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.First()).OrderByDescending(x=>x.Added).ToList();
    }
    static string SlotPersonalEnsureDirectory(string root){
        string dir=SlotPersonalDirectory(root);
        if(dir==null)throw new IOException("Invalid local wallpaper directory.");
        string profile=Path.GetDirectoryName(dir);
        if(!Directory.Exists(profile)||!DesktopWallpaperSource.NoReparsePoints(profile))throw new IOException("Invalid local profile.");
        Directory.CreateDirectory(dir);
        if(!DesktopWallpaperSource.NoReparsePoints(dir))throw new IOException("Invalid local wallpaper directory.");
        return dir;
    }
    static void SlotPersonalWriteIndex(string dir,List<SlotPersonalEntry> entries){
        var encoding=new UTF8Encoding(false);
        var index=Path.Combine(dir,"library.json");
        var text=new JavaScriptSerializer{MaxJsonLength=SlotPersonalMaxIndex,RecursionLimit=10}.Serialize(entries);
        var bytes=encoding.GetBytes(text);
        if(bytes.Length>SlotPersonalMaxIndex)throw new IOException("Wallpaper index size limit.");
        var temp=Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){output.Write(bytes,0,bytes.Length);}
            if(File.Exists(index)){
                if(!DesktopWallpaperSource.NoReparsePoints(index))throw new IOException("Invalid wallpaper index.");
                File.Replace(temp,index,null);
            }else File.Move(temp,index);
        }finally{
            if(File.Exists(temp)&&DesktopWallpaperSource.NoReparsePoints(temp))File.Delete(temp);
        }
    }
    static bool SlotPersonalDeleteCopy(string path){
        if(path==null||!File.Exists(path)||!DesktopWallpaperSource.NoReparsePoints(path))return false;
        try{File.Delete(path);return true;}
        catch(Exception error){if(!SlotPersonalFailure(error))throw;return false;}
    }
    static bool SlotPersonalContainsCopy(string expected,string path){
        if(!SlotPersonalFile(path,SlotPersonalMaxImage))return false;
        using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=SHA256.Create()){
            return String.Equals(expected,SlotPersonalKeyPrefix+BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant(),StringComparison.Ordinal);
        }
    }
    static SlotPersonalImport SlotPersonalImportBatch(string root,IEnumerable<string> chosen,CancellationToken cancel){
        lock(SlotPersonalLock){
            var paths=chosen.ToArray();
            var result=new SlotPersonalImport{Skipped=Math.Max(0,paths.Length-SlotPersonalBatchLimit)};
            var entries=SlotPersonalReadIndex(root);
            string dir=SlotPersonalEnsureDirectory(root);
            long total=0;
            foreach(var file in Directory.EnumerateFiles(dir,"*.jpg",SearchOption.TopDirectoryOnly).Take(SlotPersonalCountLimit*2+1)){
                var canonical=SlotPersonalPath(root,SlotPersonalKeyPrefix+Path.GetFileNameWithoutExtension(file));
                if(canonical!=null&&SlotPersonalFile(canonical,SlotPersonalMaxImage))total+=new FileInfo(canonical).Length;
            }
            foreach(var raw in paths.Take(SlotPersonalBatchLimit)){
                if(cancel.IsCancellationRequested)break;
                if(entries.Count>=SlotPersonalCountLimit||total>=SlotPersonalMaxTotal){result.Skipped++;continue;}
                string saved=null;
                try{
                    var selected=DesktopWallpaperSource.LocalAbsolute(raw);
                    if(selected==null){result.Skipped++;continue;}
                    var ext=Path.GetExtension(selected);
                    if(!new[]{".jpg",".jpeg",".png",".bmp"}.Contains(ext,StringComparer.OrdinalIgnoreCase)){result.Skipped++;continue;}
                    var image=DesktopWallpaperSource.ReadPreviewImage(selected,3840);
                    if(image==null||Math.Max(image.PixelWidth,image.PixelHeight)>3840||cancel.IsCancellationRequested){result.Skipped++;continue;}
                    var jpeg=new JpegBitmapEncoder{QualityLevel=93};
                    jpeg.Frames.Add(BitmapFrame.Create(image,null,null,null));
                    byte[] data;
                    using(var output=new MemoryStream()){jpeg.Save(output);if(output.Length>SlotPersonalMaxImage){result.Skipped++;continue;}data=output.ToArray();}
                    if(cancel.IsCancellationRequested)break;
                    string key;
                    using(var sha=SHA256.Create())key=SlotPersonalKeyPrefix+BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
                    if(entries.Any(x=>x.Key==key)){result.AlreadySaved++;continue;}
                    var target=SlotPersonalPath(root,key);
                    if(File.Exists(target)){
                        if(!SlotPersonalContainsCopy(key,target)){result.Skipped++;continue;}
                    }else{
                        if(total+data.Length>SlotPersonalMaxTotal){result.Skipped++;continue;}
                        using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                            saved=target;output.Write(data,0,data.Length);
                        }
                    }
                    var entry=new SlotPersonalEntry{Key=key,Title=SlotPersonalTitle(Path.GetFileNameWithoutExtension(selected)),Width=image.PixelWidth,
                        Height=image.PixelHeight,Added=DateTime.UtcNow};
                    var updated=new List<SlotPersonalEntry>(entries);updated.Insert(0,entry);
                    SlotPersonalWriteIndex(dir,updated);
                    entries=updated;result.Added++;
                    if(saved!=null)total+=data.Length;
                }catch(Exception error){
                    if(!SlotPersonalFailure(error))throw;
                    SlotPersonalDeleteCopy(saved);result.Skipped++;
                }
            }
            return result;
        }
    }
    static bool SlotPersonalRemove(string root,string key){
        lock(SlotPersonalLock){
            var entries=SlotPersonalReadIndex(root);
            if(entries.RemoveAll(x=>x.Key==key)==0)return false;
            SlotPersonalWriteIndex(SlotPersonalEnsureDirectory(root),entries);
            SlotPersonalDeleteCopy(SlotPersonalPath(root,key));
            return true;
        }
    }

    FrameworkElement BuildSlotPersonalWallpapers(){
        var page=new DockPanel{Name="SlotPersonalWallpaperLibrary",Margin=new Thickness(10),AllowDrop=true};
        var header=new StackPanel{Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(header,Dock.Top);page.Children.Add(header);
        header.Children.Add(StudioTitle(L("Мои обои","My wallpapers"),24));
        header.Children.Add(GuideText(L("Выбери или перетащи несколько изображений. Slot хранит локальные копии до 4K. Оригиналы остаются на месте.",
            "Pick or drag several images here. Slot keeps local copies up to 4K and leaves your originals untouched."),13,StudioMuted));
        var actions=new WrapPanel{Margin=new Thickness(0,8,0,0)};header.Children.Add(actions);
        var status=GuideText("",12,StudioMuted);status.Name="SlotPersonalStatus";header.Children.Add(status);
        var layout=new Grid();layout.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(250)});layout.ColumnDefinitions.Add(new ColumnDefinition());page.Children.Add(layout);
        var library=new ListBox{Name="SlotPersonalList",Margin=new Thickness(0,0,8,0),DisplayMemberPath="Title",Background=StudioPanel,Foreground=StudioText,
            BorderThickness=new Thickness(0)};
        var collection=new DockPanel{Margin=new Thickness(0,0,8,0)};
        var filters=new StackPanel{Margin=new Thickness(0,0,0,7)};
        DockPanel.SetDock(filters,Dock.Top);collection.Children.Add(filters);
        var searchCaption=L("Поиск по названию","Search by name");
        filters.Children.Add(GuideText(searchCaption,12,StudioMuted));
        var searchRow=new DockPanel{Margin=new Thickness(0,4,0,3)};
        var filterInput=new TextBox{Name="SlotPersonalSearch",MinHeight=27,MaxLength=100};
        System.Windows.Automation.AutomationProperties.SetName(filterInput,searchCaption);
        var clearFilter=StudioButton(L("Сбросить","Clear"),()=>{filterInput.Clear();filterInput.Focus();});
        clearFilter.Name="SlotPersonalClearSearch";DockPanel.SetDock(clearFilter,Dock.Right);
        searchRow.Children.Add(clearFilter);searchRow.Children.Add(filterInput);filters.Children.Add(searchRow);
        var count=GuideText("",11,StudioMuted);count.Name="SlotPersonalSearchCount";filters.Children.Add(count);
        library.Margin=new Thickness(0);ScrollViewer.SetHorizontalScrollBarVisibility(library,ScrollBarVisibility.Disabled);collection.Children.Add(library);
        layout.Children.Add(collection);
        var body=new StackPanel{Margin=new Thickness(12)};
        var card=StudioCard(body,0);Grid.SetColumn(card,1);layout.Children.Add(card);
        var title=StudioTitle(L("Предпросмотр","Preview"),19);body.Children.Add(title);
        var dimensions=GuideText("",12,StudioMuted);body.Children.Add(dimensions);
        var art=new Image{Name="SlotPersonalImage",Stretch=Stretch.Uniform,Height=252,Margin=new Thickness(0,8,0,8)};
        body.Children.Add(new Border{Background=StudioRail,CornerRadius=new CornerRadius(8),Child=art});
        var tools=new WrapPanel{Margin=new Thickness(0,7,0,0)};body.Children.Add(tools);
        var targetMonitor=StaticWallpaperMonitorPicker("SlotPersonalWallpaperMonitor");tools.Children.Add(targetMonitor);
        bool changing=false, closed=false;int revision=0;
        var stop=new CancellationTokenSource();
        CancellationToken token=stop.Token;
        Func<SlotPersonalEntry> selected=()=>library.SelectedItem as SlotPersonalEntry;
        Action reload=null, sync=null;
        var entries=new List<SlotPersonalEntry>();
        SlotPersonalEntry[] currentRows=null;
        Action filter=()=>{
            var old=selected();
            var shown=SlotPersonalVisible(entries,filterInput.Text,UiCulture);
            count.Text=shown.Length==0&&entries.Count>0?L("Ничего не найдено","No matches"):
                String.Format(L("Показано: {0} из {1}","Showing {0} of {1}"),shown.Length,entries.Count);
            clearFilter.IsEnabled=filterInput.Text.Length>0;
            if(currentRows!=null&&currentRows.SequenceEqual(shown))return;
            currentRows=shown;library.ItemsSource=shown;
            if(shown.Length>0)library.SelectedItem=shown.FirstOrDefault(x=>old!=null&&x.Key==old.Key)??shown[0];
        };
        filterInput.TextChanged+=(sender,args)=>filter();
        filterInput.PreviewKeyDown+=(sender,args)=>{
            if(args.Key!=System.Windows.Input.Key.Escape||filterInput.Text.Length==0)return;
            filterInput.Clear();args.Handled=true;
        };
        Button add=null,apply=null,map=null,remove=null;
        sync=()=>{
            var possible=selected()!=null&&art.Source!=null;
            add.IsEnabled=!changing&&!IsDesignSelfTest&&!IsDesignPreview;
            apply.IsEnabled=map.IsEnabled=possible&&!changing&&!IsDesignSelfTest&&!IsDesignPreview;
            remove.IsEnabled=selected()!=null&&!changing&&!IsDesignSelfTest&&!IsDesignPreview;
        };
        Action<string,bool> report=(message,error)=>{if(!closed){status.Text=message;status.Foreground=error?StudioError:StudioMuted;}};
        reload=()=>{
            try{
                entries=IsDesignSelfTest||IsDesignPreview?new List<SlotPersonalEntry>():SlotPersonalReadIndex(folder);
                foreach(var entry in entries){entry.Title=SlotPersonalTitle(entry.Title);if(entry.Title.Length==0)entry.Title=L("Обои","Wallpaper");}
                filter();
                if(entries.Count==0)report(L("Здесь будут добавленные изображения.","Images you add will appear here."),false);
            }catch(Exception error){
                if(!SlotPersonalFailure(error))throw;
                report(L("Не удалось открыть локальную коллекцию.","Couldn't open the local collection."),true);
            }
            sync();
        };
        Action<string[]> importFiles=async filenames=>{
            if(changing||closed||IsDesignSelfTest||IsDesignPreview||filenames==null||filenames.Length==0)return;
            changing=true;sync();report(L("Создаю локальные копии…","Making local copies…"),false);
            try{
                var data=await Task.Run(()=>SlotPersonalImportBatch(folder,filenames,token),token);
                if(closed)return;
                reload();
                report(String.Format(L("Добавлено: {0} · уже в коллекции: {1} · не добавлено: {2}","Added: {0} · already saved: {1} · not added: {2}"),
                    data.Added,data.AlreadySaved,data.Skipped),data.Skipped>0);
            }catch(OperationCanceledException){}
            catch(Exception error){if(!SlotPersonalFailure(error))throw;report(L("Не удалось добавить обои в локальную коллекцию.","Couldn't add wallpapers to the local collection."),true);}
            finally{changing=false;if(!closed)sync();}
        };
        add=StudioButton(L("Добавить свои обои…","Add my wallpapers…"),()=>{
            if(changing||closed||IsDesignSelfTest||IsDesignPreview)return;
            var input=new OpenFileDialog{Title=L("Добавить изображения","Add images"),Multiselect=true,CheckFileExists=true,CheckPathExists=true,
                Filter=L("Изображения|*.png;*.jpg;*.jpeg;*.bmp","Images|*.png;*.jpg;*.jpeg;*.bmp")};
            if(input.ShowDialog(this)==true)importFiles(input.FileNames);
        },true);add.Name="SlotPersonalAdd";actions.Children.Add(add);
        page.PreviewDragOver+=(s,e)=>{
            e.Effects=!changing&&!IsDesignSelfTest&&!IsDesignPreview&&e.Data.GetDataPresent(DataFormats.FileDrop,false)?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;
        };
        page.PreviewDrop+=(s,e)=>{
            e.Handled=true;
            if(!changing&&!IsDesignSelfTest&&!IsDesignPreview&&e.Data.GetDataPresent(DataFormats.FileDrop,false))
                importFiles(e.Data.GetData(DataFormats.FileDrop,false) as string[]);
        };
        apply=StudioButton(L("На рабочий стол","Set wallpaper"),async ()=>{
            var entry=selected();if(changing||closed||entry==null||IsDesignSelfTest||IsDesignPreview)return;
            changing=true;sync();report(L("Устанавливаю обои…","Applying wallpaper…"),false);
            try{
                var result=await DesktopWallpaperInstall.ApplyLocalImageAsync(SlotPersonalPath(folder,entry.Key),SelectedStaticWallpaperMonitor(targetMonitor));
                RememberSlotWallpaperResult(result,SlotPersonalPath(folder,entry.Key),entry.Title);
                report(WallpaperInstallMessage(result,false),!result.Success);
            }catch(Exception error){if(!SlotPersonalFailure(error))throw;report(L("Не удалось установить обои.","Couldn't apply wallpaper."),true);}
            finally{changing=false;if(!closed)sync();}
        },true);apply.Name="SlotPersonalApply";tools.Children.Add(apply);
        map=StudioButton(L("Только на схему","Map only"),async ()=>{
            var entry=selected();var preview=art.Source as BitmapSource;
            if(changing||closed||entry==null||preview==null||IsDesignSelfTest||IsDesignPreview)return;
            changing=true;sync();
            try{
                if(!await StagePersonalWallpaperBackdropAsync(entry.Key))
                    report(L("Не удалось добавить обои на схему.","Couldn't set the map backdrop."),true);
            }
            catch(Exception error){if(!SlotPersonalFailure(error))throw;report(L("Не удалось добавить обои на схему.","Couldn't set the map backdrop."),true);}
            finally{changing=false;if(!closed)sync();}
        });map.Name="SlotPersonalMap";tools.Children.Add(map);
        remove=StudioButton(L("Убрать из коллекции","Remove from collection"),async ()=>{
            var entry=selected();if(entry==null||changing||closed||IsDesignSelfTest||IsDesignPreview)return;
            if(MessageBox.Show(this,L("Удалится только копия в Slot. Исходный файл и уже сохранённые раскладки останутся.",
                "Only the Slot copy will be removed. The original file and saved layouts will remain."),
                L("Убрать обои из коллекции?","Remove wallpaper from collection?"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
            changing=true;sync();
            try{
                bool removed=await Task.Run(()=>SlotPersonalRemove(folder,entry.Key));
                if(!closed){reload();report(removed?L("Копия убрана из коллекции.","Copy removed from the collection."):
                    L("Не удалось убрать копию.","Couldn't remove the copy."),!removed);}
            }catch(Exception error){if(!SlotPersonalFailure(error))throw;report(L("Не удалось убрать копию.","Couldn't remove the copy."),true);}
            finally{changing=false;if(!closed)sync();}
        });remove.Name="SlotPersonalRemove";tools.Children.Add(remove);
        library.SelectionChanged+=async (sender,args)=>{
            int request=++revision;var item=selected();art.Source=null;
            title.Text=item==null?L("Предпросмотр","Preview"):item.Title;
            dimensions.Text=item==null?"":item.Width+" × "+item.Height;sync();
            if(item==null)return;
            try{
                var image=await Task.Run(()=>ReadSlotPersonalWallpaper(folder,item.Key,1280),token);
                if(!closed&&request==revision){
                    art.Source=image;sync();
                    if(image==null)report(L("Не удалось загрузить копию для просмотра.","Couldn't load the saved copy for preview."),true);
                }
            }catch(OperationCanceledException){}
        };
        page.Unloaded+=(s,e)=>{if(!closed){closed=true;stop.Cancel();stop.Dispose();}};
        reload();return page;
    }

    void CheckSlotPersonalWallpapers(string temporaryRoot){
        var root=Path.Combine(temporaryRoot,"personal-wallpaper-check-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var source=Path.Combine(root,"my picture.png");var invalid=Path.Combine(root,"not a picture.jpg");
        var image=BitmapSource.Create(2,2,96,96,PixelFormats.Bgra32,null,new byte[]{
            18,77,244,255,52,84,184,255,80,124,212,255,180,90,30,255
        },8);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
        using(var file=File.Create(source))encoder.Save(file);
        File.WriteAllText(invalid,"not an image");
        var import=SlotPersonalImportBatch(root,new[]{source,source,invalid},CancellationToken.None);
        var entry=SlotPersonalReadIndex(root).Single();var installed=ReadSlotPersonalWallpaper(root,entry.Key);
        CheckStudio(import.Added==1&&import.AlreadySaved==1&&import.Skipped==1&&entry.Title=="my picture"&&installed!=null&&installed.PixelWidth==2&&
            installed.IsFrozen&&File.Exists(source),"Personal wallpapers persist offline with deduplication and a frozen preview");
        var russian=CultureInfo.GetCultureInfo("ru-RU");
        var crop=new SlotPersonalEntry{Title="Café северное сияние"};
        var other=new SlotPersonalEntry{Title="Город ночью"};
        var photos=new[]{entry,crop,other};
        CheckStudio(SlotPersonalVisible(photos," СИЯНИЕ   cafe ",russian).SequenceEqual(new[]{crop})&&
            SlotPersonalVisible(photos,"город",russian).SequenceEqual(new[]{other})&&
            SlotPersonalVisible(photos,"no match",russian).Length==0&&SlotPersonalVisible(photos,"  ",russian).SequenceEqual(photos),
            "Personal wallpaper search supports Cyrillic, accents, case, multi-word queries and clear");
        var snapshot=CreatePersonalWallpaperSnapshot(root,entry.Key);
        CheckStudio(SlotPersonalPath(root,"personal:../library.json")==null&&ReadSlotPersonalWallpaper(root,"snapshot:123")==null&&
            SlotPersonalRemove(root,entry.Key)&&File.Exists(source)&&ReadSlotPersonalWallpaper(root,entry.Key)==null&&SlotPersonalReadIndex(root).Count==0,
            "Removing a wallpaper touches only the managed application copy and rejects unsafe keys");
        CheckStudio(snapshot!=null&&ReadSavedBackdrop(root,snapshot)!=null,
            "An independently saved layout backdrop survives deletion from My wallpapers");
        OpenWallpaper12Tab(3);
        CheckStudio(StudioTestChildren(studioContent).OfType<FrameworkElement>().Any(x=>x.Name=="SlotPersonalWallpaperLibrary")&&
            StudioTestChildren(studioContent).OfType<Button>().Any(x=>x.Name=="SlotPersonalAdd"),"Personal wallpapers have a dedicated local library");
        var input=StudioTestChildren(studioContent).OfType<TextBox>().Single(x=>x.Name=="SlotPersonalSearch");
        var clear=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="SlotPersonalClearSearch");
        input.Text="ночь";CheckStudio(clear.IsEnabled,"Personal wallpaper search clear button is enabled while typing");
        clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(input.Text.Length==0&&!clear.IsEnabled,"Clearing the personal wallpaper search restores the full collection");
    }
}
