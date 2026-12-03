using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    readonly HashSet<string> layoutAddedDraft=new HashSet<string>(StringComparer.Ordinal);
    string layoutWallpaperDraft;
    BitmapSource currentDesktopArt;
    string currentDesktopArtSource="",currentDesktopEnginePath;
    DateTime desktopArtReadAt;
    Task<DesktopArtwork> pendingDesktopArt;
    sealed class DesktopArtwork{
        public BitmapSource Bitmap;
        public string Source,EngineProject;
    }
    const string NeutralLayoutKey="neutral";
    static string WallpaperSnapshotPath(string targetFolder,string key){
        if(String.IsNullOrEmpty(key)||!key.StartsWith("snapshot:",StringComparison.Ordinal))return null;
        Guid identifier;string value=key.Substring(9);
        if(!Guid.TryParseExact(value,"N",out identifier))return null;
        return Path.Combine(targetFolder,"layout-wallpapers",identifier.ToString("N")+".png");
    }
    static BitmapSource ReadSavedBackdrop(string root,string key){
        var path=WallpaperSnapshotPath(root,key);
        try{
            if(path==null||!File.Exists(path))return null;
            var file=new FileInfo(path);
            if(file.Length>8*1024*1024||(file.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            var parent=file.Directory;
            if(parent==null||(parent.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                var header=new byte[24];
                if(stream.Read(header,0,header.Length)!=header.Length||
                    header[0]!=137||header[1]!=80||header[2]!=78||header[3]!=71||header[4]!=13||header[5]!=10||header[6]!=26||header[7]!=10||
                    header[12]!=73||header[13]!=72||header[14]!=68||header[15]!=82)return null;
                long width=((long)header[16]<<24)|((long)header[17]<<16)|((long)header[18]<<8)|header[19];
                long height=((long)header[20]<<24)|((long)header[21]<<16)|((long)header[22]<<8)|header[23];
                if(width<1||width>1280||height<1||height>1280)return null;
                stream.Position=0;
                var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                var result=decoder.Frames[0];result.Freeze();return result;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}catch(ArgumentException){}
        return null;
    }
    static string SaveWallpaperSnapshot(string root,BitmapSource input){
        if(input==null||input.PixelWidth<1||input.PixelHeight<1)return null;
        string key="snapshot:"+Guid.NewGuid().ToString("N");
        string path=WallpaperSnapshotPath(root,key);
        try{
            var parent=Directory.CreateDirectory(Path.GetDirectoryName(path));
            if((parent.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            double scale=Math.Min(1,1280.0/Math.Max(input.PixelWidth,input.PixelHeight));
            BitmapSource smaller=scale<.999?new TransformedBitmap(input,new ScaleTransform(scale,scale)):input;
            var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(smaller));
            using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))encoder.Save(output);
            return key;
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}catch(InvalidOperationException){}
        return null;
    }
    string CurrentLayoutBackdrop {
        get{
            if(layoutWallpaperDraft!=null)return layoutWallpaperDraft;
            if(!String.IsNullOrWhiteSpace(p.StudioSelectedWallpaper))return p.StudioSelectedWallpaper;
            return p.StudioNeutralLayout?NeutralLayoutKey:"";
        }
    }
    Dictionary<string,string> WallpaperPresetKeys {
        get{
            if(p.LayoutPresetBackdrops==null)p.LayoutPresetBackdrops=new Dictionary<string,string>();
            return p.LayoutPresetBackdrops;
        }
    }
    void SetMapBackdrop(string key){
        p.StudioSelectedWallpaper=key??"";
        p.StudioNeutralLayout=p.StudioSelectedWallpaper==NeutralLayoutKey;
    }
    void RemoveUnreferencedWallpaper(string key){
        if(key==null||CurrentLayoutBackdrop==key||p.StudioSelectedWallpaper==key||WallpaperPresetKeys.Values.Contains(key)||slotHistory.HasBackdrop(key)||IsDesignSelfTest)return;
        var path=WallpaperSnapshotPath(folder,key);if(path==null)return;
        try{
            var file=new FileInfo(path);
            if(file.Exists&&file.Directory!=null&&(file.Directory.Attributes&FileAttributes.ReparsePoint)==0&&(file.Attributes&FileAttributes.ReparsePoint)==0)file.Delete();
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    Dictionary<string,string> WallpaperPresetEnginePaths {
        get{
            if(p.LayoutPresetEnginePaths==null)p.LayoutPresetEnginePaths=new Dictionary<string,string>();
            return p.LayoutPresetEnginePaths;
        }
    }
    bool CanApplySlot12PresetWallpaper(string name){
        string key;
        return !String.IsNullOrEmpty(name)&&WallpaperPresetKeys.TryGetValue(name,out key)&&
            !String.IsNullOrEmpty(key)&&key!=NeutralLayoutKey;
    }
    async Task<DesktopWallpaperInstallResult> ApplySlot12PresetWallpaper(string name){
        if(!CanApplySlot12PresetWallpaper(name)||IsDesignPreview)return new DesktopWallpaperInstallResult(DesktopWallpaperInstallStatus.InvalidImage);
        string project;
        if(WallpaperPresetEnginePaths.TryGetValue(name,out project)&&!String.IsNullOrEmpty(project))
            return await DesktopWallpaperInstall.ApplyWallpaperEngineProjectAsync(project);
        var key=WallpaperPresetKeys[name];var card=FindWallpaperCard(key);
        if(card!=null&&card.Category=="animated")
            return await DesktopWallpaperInstall.ApplyBuiltInAnimatedAsync(
                DesktopWallpaperInstall.RenderStaticArt(WallpaperCardBrush(card),1920,1080),card.TintC);
        var image=card!=null&&card.Category=="static"?DesktopWallpaperInstall.RenderStaticArt(WallpaperCardBrush(card),3840,2160):ReadSavedBackdrop(folder,key);
        return image==null?new DesktopWallpaperInstallResult(DesktopWallpaperInstallStatus.InvalidImage):await DesktopWallpaperInstall.ApplyBitmapAsync(image);
    }
    bool Slot12PresetUsesEngine(string name){
        string key;
        if(!WallpaperPresetKeys.TryGetValue(name,out key))return false;
        var card=FindWallpaperCard(key);return WallpaperPresetEnginePaths.ContainsKey(name)||card!=null&&card.Category=="animated";
    }
    string CaptureMapBackdrop(){
        var key=CurrentLayoutBackdrop;
        if(!String.IsNullOrEmpty(key)){
            var card=FindWallpaperCard(key);
            if(key==NeutralLayoutKey||card!=null&&card.Category!="preset"||ReadSavedBackdrop(folder,key)!=null)return key;
            return null;
        }
        if(IsDesignSelfTest)return null;
        return SaveWallpaperSnapshot(folder,currentDesktopArt);
    }
    bool DesktopMapVisible(string id){return p.Layout[id].Visible||layoutAddedDraft.Contains(id);}
    bool StageWidgetOnMap(string id){
        Placement pos;
        if(!p.Layout.TryGetValue(id,out pos)||!tiles.ContainsKey(id)||pos.Locked)return false;
        if(!pos.Visible)layoutAddedDraft.Add(id);
        return true;
    }
    void RevealReadyLayoutWidgets(string[] additions){
        // Apply in one batch. Staging and rendering templates never show a desktop window.
        foreach(string id in additions){
            Placement pos;if(!p.Layout.TryGetValue(id,out pos)||pos.Visible||pos.Locked||!tiles.ContainsKey(id))continue;
            pos.Visible=true;if(!IsDesignSelfTest&&!WidgetsSuppressed)tiles[id].Show();Sync(id);
        }
        if(additions.Length>0){Filter();Tick();UpdatePlayer();}
    }
    void SetLibraryWallpaper(WallpaperCardSpec entry){
        if(entry==null||entry.Category=="preset")return;
        layoutWallpaperDraft=entry.Key;layoutSidebarSection=2;
        ShowStudioPlacements();
    }
    void OpenWallpaperPreset(string key){
        var entry=FindWallpaperCard(key);
        if(entry==null||entry.Category!="preset")return;
        Rect bounds=RealLayoutBounds();
        Rect work=SystemParameters.WorkArea;
        work.Intersect(bounds);
        if(work.IsEmpty||work.Width<360||work.Height<280)work=bounds;
        StageReadyWallpaperPreset(key,entry.BackdropKey,work,bounds);layoutSidebarSection=1;
        ShowStudioPlacements();
    }
    void StageReadyWallpaperPreset(string key,string backdrop,Rect work,Rect bounds){
        ClearDesktopDraft();
        var art=FindWallpaperCard(backdrop);
        if(art!=null&&art.Category!="preset")layoutWallpaperDraft=art.Key;
        string[] ids;double[][] slots;
        if(key=="music"){
            ids=new[]{"music","clock"};
            slots=new[]{new[]{.05,.08,.29,.45},new[]{.74,.07,.20,.14}};
        }else if(key=="night"){
            ids=new[]{"music","textnote","weather"};
            slots=new[]{new[]{.05,.10,.27,.39},new[]{.70,.11,.24,.31},new[]{.05,.55,.23,.17}};
        }else if(key=="work"){
            ids=new[]{"tasks","calendar","clock"};
            slots=new[]{new[]{.05,.08,.26,.35},new[]{.66,.28,.29,.36},new[]{.74,.07,.20,.14}};
        }else{
            ids=new[]{"clock","weather"};
            slots=new[]{new[]{.05,.07,.21,.14},new[]{.05,.25,.21,.20}};
        }
        for(int i=0;i<ids.Length;i++){
            string id=ids[i];if(!StageWidgetOnMap(id))continue;
            var f=slots[i];
            SetDesktopSizeDraft(id,new Size(Bound(work.Width*f[2],200,440),Bound(work.Height*f[3],108,430)));
            var target=new Point(work.Left+work.Width*f[0],work.Top+work.Height*f[1]);
            SetLayoutDraft(id,DesktopWidgetMapPoint(id,bounds,target,layoutSnapGrid));
        }
    }
    async Task<DesktopArtwork> ReadMapDesktopArtwork(){
        var engine=await DesktopWallpaperSource.TryGetBackdropAsync().ConfigureAwait(false);
        if(engine!=null&&engine.Preview!=null)return new DesktopArtwork{Bitmap=engine.Preview,Source=engine.IsAnimated==false?"engine-static":"engine",EngineProject=engine.ProjectPath};
        return await Task.Run(delegate{
            try{
                var path=LocalWallpaperFile();
                if(path!=null){
                    var photo=Still(path,1280);
                    if(photo!=null)return new DesktopArtwork{Bitmap=photo,Source="windows"};
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}catch(ArgumentException){}
            return new DesktopArtwork();
        }).ConfigureAwait(false);
    }
    async Task LoadMapDesktopArtwork(bool refresh,Action repaint){
        if(IsDesignSelfTest||IsDesignPreview||fullscreenPaused)return;
        if(pendingDesktopArt==null){
            if(!refresh&&(DateTime.UtcNow-desktopArtReadAt).TotalSeconds<15)return;
            pendingDesktopArt=ReadMapDesktopArtwork();
        }
        var task=pendingDesktopArt;
        try{
            var artwork=await task;
            if(!ReferenceEquals(task,pendingDesktopArt)&&pendingDesktopArt!=null)return;
            currentDesktopArt=artwork.Bitmap;currentDesktopArtSource=artwork.Source;currentDesktopEnginePath=artwork.EngineProject;
        }catch(Exception){currentDesktopArt=null;currentDesktopArtSource="";currentDesktopEnginePath=null;}
        finally{
            if(ReferenceEquals(task,pendingDesktopArt)){pendingDesktopArt=null;desktopArtReadAt=DateTime.UtcNow;}
        }
        if(repaint!=null)repaint();
    }
    void PaintWallpaperMap(Border layer,TextBlock source){
        layer.Child=null;layer.Background=StudioNeutral;
        string key=CurrentLayoutBackdrop;var card=FindWallpaperCard(key);
        if(key==NeutralLayoutKey){source.Text=L("Нейтральный фон","Neutral background");return;}
        if(card!=null&&card.Category!="preset"){
            layer.Child=WallpaperCardArt(card,p.StudioMotion&&SystemParameters.ClientAreaAnimation&&!IsDesignSelfTest);
            source.Text=L(card.TitleRu,card.TitleEn);
            return;
        }
        var image=String.IsNullOrEmpty(key)?currentDesktopArt:ReadSavedBackdrop(folder,key);
        if(image!=null){layer.Background=new ImageBrush(image){Stretch=Stretch.UniformToFill};}
        source.Text=!String.IsNullOrEmpty(key)?
            image==null?L("Сохранённые обои недоступны","Saved wallpaper unavailable"):L("Сохранённый фон","Saved wallpaper"):
            currentDesktopArtSource=="engine"?L("Wallpaper Engine · статичное превью","Wallpaper Engine · static preview"):
            currentDesktopArtSource=="engine-static"?L("Wallpaper Engine · изображение","Wallpaper Engine · image"):
            currentDesktopArtSource=="windows"?L("Обои Windows","Windows wallpaper"):L("Обои не найдены · нейтральный фон","No wallpaper found · neutral background");
    }
    void CheckWallpaperLayoutRoute(){
        var savedWallpaper=p.StudioSelectedWallpaper;bool neutral=p.StudioNeutralLayout;
        var hidden=p.Layout["music"];bool visible=hidden.Visible,locked=hidden.Locked;
        hidden.Visible=false;hidden.Locked=false;
        try{
            SetMapBackdrop("graphite");
            var work=new Rect(-1000,-140,1200,820);
            StageReadyWallpaperPreset("music","aurora",work,work);
            CheckStudio(CurrentLayoutBackdrop=="aurora"&&layoutAddedDraft.Contains("music")&&!hidden.Visible&&LayoutTilePoint("music").X<0,
                "Ready wallpapers stage matching widgets without opening them");
            ClearDesktopDraft();
            CheckStudio(CurrentLayoutBackdrop=="graphite"&&!hidden.Visible,"Discards restore the previous wallpaper and never show staged widgets");
            layoutWallpaperDraft=NeutralLayoutKey;
            CommitLayoutDraft();
            CheckStudio(p.StudioNeutralLayout&&CurrentLayoutBackdrop==NeutralLayoutKey,"Backdrop-only drafts apply without requiring widget changes");
            SetMapBackdrop("shore");
            string with="Волна",without="Чисто";
            CheckStudio(RememberLayout(with,true)==null&&RememberLayout(without,false)==null&&WallpaperPresetKeys[with]=="shore"&&!WallpaperPresetKeys.ContainsKey(without),
                "Presets can save their own wallpaper or leave it unchanged");
            SetMapBackdrop("graphite");
            CheckStudio(PreviewLayout(with,work)&&CurrentLayoutBackdrop=="shore","Attached preset stages its saved wallpaper");
            CheckStudio(PreviewLayout(without,work)&&CurrentLayoutBackdrop=="graphite","A layout without wallpaper preserves the current background");
            p.LayoutPresets.Remove(with);p.LayoutPresets.Remove(without);WallpaperPresetKeys.Remove(with);
        }finally{
            ClearDesktopDraft();hidden.Visible=visible;hidden.Locked=locked;
            p.StudioSelectedWallpaper=savedWallpaper;p.StudioNeutralLayout=neutral;
        }
    }
    void CheckWallpaperLayoutStorage(string root){
        string special=WallpaperSnapshotPath(root,"snapshot:../../would-traverse");
        CheckStudio(special==null&&WallpaperSnapshotPath(root,"https://outside.test/wallpaper.png")==null,"Only generated local wallpaper IDs can form a path");
        var testBitmap=BitmapSource.Create(2,2,96,96,PixelFormats.Bgra32,null,new byte[]{
            18,9,4,255,41,21,5,255,52,22,6,255,33,23,7,255
        },8);
        var key=SaveWallpaperSnapshot(root,testBitmap);
        CheckStudio(key!=null&&ReadSavedBackdrop(root,key).PixelWidth==2,"An attached layout stores a bounded local wallpaper image");
        CheckStudio(ReadSavedBackdrop(root,"snapshot:"+Guid.NewGuid().ToString("N"))==null,"An old layout or missing snapshot never needs an external file");
        var folderPath=WallpaperSnapshotPath(root,key);if(folderPath!=null)File.Delete(folderPath);
    }
}
