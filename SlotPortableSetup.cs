using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

public partial class Desk {
    const int PortableSetupLimit=6*1024*1024,PortableImageLimit=4*1024*1024,PortableSetupWidgets=48;
    static readonly string[] portableFonts={"","Segoe UI","Segoe UI Variable","Arial","Bahnschrift","Cascadia Mono","Consolas","Georgia","Verdana"};
    static readonly string[] portableExtraColors={"background","unified-ink","wave-ink","wave-accent","wave-third"};
    public sealed class PortableSetupFile {
        public int Version{get;set;}
        public PortableSetupWidget[] Widgets{get;set;}
        public string WallpaperPng{get;set;}
    }
    public sealed class PortableSetupWidget {
        public string Kind{get;set;}
        public int Copy{get;set;}
        public double X{get;set;}
        public double Y{get;set;}
        public double Width{get;set;}
        public double Height{get;set;}
        public string Theme{get;set;}
        public string Material{get;set;}
        public double? Opacity{get;set;}
        public double? Radius{get;set;}
        public string Font{get;set;}
        public Dictionary<string,string> Colors{get;set;}
        public Dictionary<string,bool> Parts{get;set;}
    }
    static JavaScriptSerializer PortableSetupJson(){return new JavaScriptSerializer{MaxJsonLength=PortableSetupLimit,RecursionLimit=10};}
    static bool PortableKind(string kind){
        return kind!=null&&(replicableWidgets.Contains(kind)||Slot12ValidId(kind));
    }
    static bool PortableRange(double value,double min,double max){return value>=min&&value<=max;}
    static string PortableTheme(string value){
        return value==null||appPalettes.Any(item=>item.Id==value)?value:null;
    }
    static string PortableMaterial(string value){
        return value!=null&&Array.IndexOf(MaterialValues,value)>=0?value:null;
    }
    static Dictionary<string,string> PortableColors(string kind,Dictionary<string,string> values){
        var allowed=new HashSet<string>(VisualColors(kind).Select(item=>item[0]).Concat(portableExtraColors),StringComparer.Ordinal);
        return (values??new Dictionary<string,string>()).Where(pair=>allowed.Contains(pair.Key)&&PortableHex(pair.Value))
            .ToDictionary(pair=>pair.Key,pair=>pair.Value.ToUpperInvariant());
    }
    static bool PortableHex(string value){
        return value!=null&&(value.Length==7||value.Length==9)&&value[0]=='#'&&value.Skip(1).All(Uri.IsHexDigit);
    }
    static Dictionary<string,bool> PortableParts(string kind,Dictionary<string,bool> values){
        var allowed=new HashSet<string>(VisualParts(kind).Select(item=>item[0]),StringComparer.Ordinal);
        if(kind=="music")allowed.Add(CoverPaletteFlag);
        return (values??new Dictionary<string,bool>()).Where(pair=>allowed.Contains(pair.Key)).ToDictionary(pair=>pair.Key,pair=>pair.Value);
    }
    static PortableSetupFile ReadPortableSetup(string input){
        if(String.IsNullOrEmpty(input)||input.Length>PortableSetupLimit)return null;
        try{
            var setup=PortableSetupJson().Deserialize<PortableSetupFile>(input);
            if(setup==null||setup.Version!=1||setup.Widgets==null||setup.Widgets.Length>PortableSetupWidgets||
                (setup.Widgets.Length==0&&String.IsNullOrEmpty(setup.WallpaperPng)))return null;
            var unique=new HashSet<string>(StringComparer.Ordinal);
            foreach(var item in setup.Widgets){
                if(item==null||!PortableKind(item.Kind)||item.Copy<1||item.Copy>MaxWidgetCopies+1||
                    !PortableRange(item.Width,24,4096)||!PortableRange(item.Height,24,4096)||
                    !PortableRange(item.X,0,1)||!PortableRange(item.Y,0,1)||
                    !unique.Add(item.Kind+":"+item.Copy.ToString(CultureInfo.InvariantCulture))||
                    (item.Colors!=null&&item.Colors.Count>64)||(item.Parts!=null&&item.Parts.Count>32))return null;
                item.Theme=PortableTheme(item.Theme);item.Material=PortableMaterial(item.Material);
                if(item.Font==null||!portableFonts.Contains(item.Font,StringComparer.Ordinal))item.Font=null;
                if(item.Opacity.HasValue&&!PortableRange(item.Opacity.Value,0,1))item.Opacity=null;
                if(item.Radius.HasValue&&!PortableRange(item.Radius.Value,0,64))item.Radius=null;
                item.Colors=PortableColors(item.Kind,item.Colors);item.Parts=PortableParts(item.Kind,item.Parts);
            }
            return setup;
        }catch(ArgumentException){}catch(InvalidOperationException){}catch(OverflowException){}
        return null;
    }
    static BitmapSource DecodePortableWallpaper(string value){
        if(String.IsNullOrEmpty(value)||value.Length>((PortableImageLimit+2)/3)*4)return null;
        try{
            byte[] data=Convert.FromBase64String(value);
            byte[] png={137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82};
            if(data.Length<24||data.Length>PortableImageLimit||!png.SequenceEqual(data.Take(png.Length)))return null;
            long width=((long)data[16]<<24)|((long)data[17]<<16)|((long)data[18]<<8)|data[19];
            long height=((long)data[20]<<24)|((long)data[21]<<16)|((long)data[22]<<8)|data[23];
            if(width<1||height<1||width>960||height>960)return null;
            using(var stream=new MemoryStream(data,false)){
                var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
                if(decoder.Frames.Count!=1)return null;
                var frame=decoder.Frames[0];frame.Freeze();return frame;
            }
        }catch(FormatException){}catch(IOException){}catch(NotSupportedException){}catch(ArgumentException){}catch(InvalidOperationException){}
        return null;
    }
    static string EncodePortableWallpaper(BitmapSource image){
        if(image==null||image.PixelWidth<1||image.PixelHeight<1)return null;
        double scale=Math.Min(1,960.0/Math.Max(image.PixelWidth,image.PixelHeight));
        BitmapSource reduced=scale<1?new TransformedBitmap(image,new ScaleTransform(scale,scale)):image;
        var normalized=new FormatConvertedBitmap(reduced,PixelFormats.Bgr32,null,0);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(normalized));
        using(var stream=new MemoryStream()){
            encoder.Save(stream);
            return stream.Length<=PortableImageLimit?Convert.ToBase64String(stream.ToArray()):null;
        }
    }
    async Task<BitmapSource> CurrentPortableStaticBackdrop(){
        var key=CurrentLayoutBackdrop;
        var card=FindWallpaperCard(key);
        if(card!=null)return card.Category=="static"?DesktopWallpaperInstall.RenderStaticArt(WallpaperCardBrush(card),960,540):null;
        if(!String.IsNullOrEmpty(key)){
            if(WallpaperPresetEnginePaths.Any(pair=>WallpaperPresetKeys.ContainsKey(pair.Key)&&WallpaperPresetKeys[pair.Key]==key))return null;
            return ReadSavedBackdrop(folder,key);
        }
        var artwork=await ReadMapDesktopArtwork(true);
        return artwork!=null&&artwork.Source=="windows"?artwork.Bitmap:null;
    }
    PortableSetupFile MakePortableSetup(){
        var area=RealLayoutBounds();
        var widgets=tiles.Keys.Where(id=>PortableKind(WidgetKind(id))&&DesktopMapVisible(id)).OrderBy(id=>id,StringComparer.Ordinal).Take(PortableSetupWidgets);
        return new PortableSetupFile{Version=1,Widgets=widgets.Select(id=>{
            string kind=WidgetKind(id);var pos=p.Layout[id];var look=pos.Look??new WidgetLook();
            var point=LayoutTilePoint(id);var size=LayoutTileSize(id);
            return new PortableSetupWidget{Kind=kind,Copy=WidgetCopyNumber(id),
                X=Bound((point.X-area.Left)/area.Width,0,1),Y=Bound((point.Y-area.Top)/area.Height,0,1),
                Width=Bound(size.Width,24,4096),Height=Bound(size.Height,24,4096),Theme=PortableTheme(WidgetTheme(pos)),
                Material=PortableMaterial(pos.Material),Opacity=Bound(pos.MaterialOpacity,0,1),Radius=Bound(pos.MaterialRadius,0,64),
                Font=portableFonts.Contains(look.Font,StringComparer.Ordinal)?look.Font:null,
                Colors=PortableColors(kind,look.Colors),Parts=PortableParts(kind,look.Parts)};
        }).ToArray()};
    }
    static string ReadPortableSetupFile(string path){
        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(stream.Length<1||stream.Length>PortableSetupLimit)return null;
            var data=new byte[(int)stream.Length];int used=0;
            while(used<data.Length){
                int n=stream.Read(data,used,data.Length-used);if(n==0)return null;used+=n;
            }
            if(stream.ReadByte()!=-1)return null;
            return new UTF8Encoding(false,true).GetString(data);
        }
    }
    static void WritePortableSetupFile(string path,string content){
        var bytes=new UTF8Encoding(false,true).GetBytes(content);
        if(bytes.Length>PortableSetupLimit)throw new IOException("Setup exceeds the file size limit.");
        var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))stream.Write(bytes,0,bytes.Length);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
        }finally{if(File.Exists(temp))try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    string PortableExistingWidget(PortableSetupWidget item){
        if(!p.Layout.ContainsKey(item.Kind)||!tiles.ContainsKey(item.Kind))return null;
        return WidgetInstances(item.Kind).FirstOrDefault(id=>WidgetCopyNumber(id)==item.Copy);
    }
    bool PortableWidgetAvailable(PortableSetupWidget item){
        if(!p.Layout.ContainsKey(item.Kind)||!tiles.ContainsKey(item.Kind))return false;
        var id=PortableExistingWidget(item);
        return id!=null?!p.Layout[id].Locked:item.Copy>1&&CanAddWidgetCopy(item.Kind);
    }
    int ApplyPortableWidgets(PortableSetupFile setup){
        var area=RealLayoutBounds();int count=0;
        var changes=new List<Tuple<string,PortableSetupWidget>>();
        foreach(var item in setup.Widgets.Where(PortableWidgetAvailable)){
            var id=PortableExistingWidget(item);
            if(id==null){
                if(!CanAddWidgetCopy(item.Kind))continue;
                id=item.Kind+"~"+Guid.NewGuid().ToString("N");
                var newPos=InitialPlacement(p,item.Kind,0,false);
                newPos.CopyOrdinal=item.Copy;newPos.Visible=false;newPos.StudioAutoLyrics=false;
                p.Layout[id]=newPos;
            }
            changes.Add(Tuple.Create(id,item));
        }
        ReconcileWidgetInstances();
        foreach(var change in changes){
            var id=change.Item1;var item=change.Item2;
            if(!tiles.ContainsKey(id)||!StageWidgetOnMap(id))continue;
            var pos=p.Layout[id];if(pos.Look==null)pos.Look=new WidgetLook();
            if(pos.Look.Colors==null)pos.Look.Colors=new Dictionary<string,string>();
            if(pos.Look.Parts==null)pos.Look.Parts=new Dictionary<string,bool>();
            if(item.Theme!=null)pos.Theme=item.Theme;
            if(item.Material!=null){pos.Material=item.Material;pos.FollowsLibrarySurface=false;}
            if(item.Opacity.HasValue)pos.MaterialOpacity=item.Opacity.Value;
            if(item.Radius.HasValue)pos.MaterialRadius=item.Radius.Value;
            if(item.Font!=null)pos.Look.Font=item.Font;
            foreach(var color in item.Colors)pos.Look.Colors[color.Key]=color.Value;
            foreach(var part in item.Parts)pos.Look.Parts[part.Key]=part.Value;
            SetDesktopSizeDraft(id,new Size(item.Width,item.Height));
            SetLayoutDraft(id,LimitTilePosition(area,LayoutTileSize(id),new Point(area.Left+item.X*area.Width,area.Top+item.Y*area.Height)));
            count++;
        }
        if(count>0){CommitLayoutDraft();ApplyTheme();Save();Tick();Filter();UpdatePlayer();}
        return count;
    }
    bool ConfirmPortableSetup(PortableSetupFile setup,BitmapSource backdrop,out bool useWallpaper){
        var dialog=new Window{Owner=this,WindowStartupLocation=WindowStartupLocation.CenterOwner,Width=570,SizeToContent=SizeToContent.Height,MaxHeight=650,
            Title=L("Предпросмотр сетапа","Preview setup"),Background=StudioBase,Foreground=StudioText,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false};
        var stack=new StackPanel{Margin=new Thickness(18)};dialog.Content=stack;
        stack.Children.Add(StudioTitle(dialog.Title,23));
        var details=Label(L("Установленные виджеты обновятся, недостающие копии будут добавлены. Другие виджеты останутся на месте.","Matching widgets are updated and missing copies are added. Other widgets stay in place."),12,StudioMuted);
        details.TextWrapping=TextWrapping.Wrap;details.Margin=new Thickness(0,5,0,8);stack.Children.Add(details);
        var canvas=new Canvas{Width=526,Height=245,ClipToBounds=true,Background=backdrop==null?(Brush)StudioRail:new ImageBrush(backdrop){Stretch=Stretch.UniformToFill}};
        stack.Children.Add(canvas);
        var area=RealLayoutBounds();
        foreach(var item in setup.Widgets){
            var caption=PortableKind(item.Kind)&&p.Layout.ContainsKey(item.Kind)?DisplayName(item.Kind):item.Kind;
            var available=PortableWidgetAvailable(item);
            var label=Label(caption+(item.Copy==1?"":" "+item.Copy),10,StudioText);label.TextTrimming=TextTrimming.CharacterEllipsis;
            var box=new Border{Child=label,Background=StudioPanel,Opacity=available?.93:.4,CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(1),BorderBrush=StudioEdge,
                Padding=new Thickness(3,1,3,1),Width=Bound(item.Width/area.Width*canvas.Width,44,canvas.Width),Height=Bound(item.Height/area.Height*canvas.Height,18,canvas.Height)};
            Canvas.SetLeft(box,Math.Min(item.X*canvas.Width,canvas.Width-box.Width));Canvas.SetTop(box,Math.Min(item.Y*canvas.Height,canvas.Height-box.Height));canvas.Children.Add(box);
        }
        int skipped=setup.Widgets.Count(item=>!PortableWidgetAvailable(item));
        if(skipped>0)stack.Children.Add(Label(String.Format(L("Недоступные или заблокированные виджеты будут пропущены: {0}.","Unavailable or locked widgets to skip: {0}."),skipped),12,StudioMuted));
        var applyWallpaper=Option(stack,L("Установить обои из файла","Apply wallpaper from file"),false);
        applyWallpaper.Visibility=ShowIf(backdrop!=null);
        var actions=new WrapPanel();stack.Children.Add(actions);
        var apply=StudioButton(L("Применить сетап","Apply setup"),()=>dialog.DialogResult=true,true);
        apply.IsEnabled=skipped<setup.Widgets.Length;
        applyWallpaper.Checked+=(sender,args)=>apply.IsEnabled=true;
        applyWallpaper.Unchecked+=(sender,args)=>apply.IsEnabled=skipped<setup.Widgets.Length;
        actions.Children.Add(apply);
        var cancel=StudioButton(L("Отмена","Cancel"),()=>dialog.DialogResult=false);cancel.IsCancel=true;actions.Children.Add(cancel);
        var accepted=dialog.ShowDialog()==true;
        useWallpaper=accepted&&backdrop!=null&&applyWallpaper.IsChecked==true;
        return accepted;
    }
    FrameworkElement BuildPortableSetupPanel(Action redraw){
        var panel=new StackPanel{Name="PortableSetupPanel",Margin=new Thickness(0,10,0,0)};
        panel.Children.Add(StudioTitle(L("Перенос сетапа","Share setup"),14));
        var help=Label(L("Только раскладка, оформление и по желанию обои. Без заметок, ярлыков и личных данных.","Layout, style and optional wallpaper only. No notes, shortcuts or personal data."),11,StudioMuted);
        help.TextWrapping=TextWrapping.Wrap;panel.Children.Add(help);
        var attach=Option(panel,L("Вложить статичные обои","Embed static wallpaper"),false);
        var status=Label("",11,StudioMuted);status.TextWrapping=TextWrapping.Wrap;
        var actions=new WrapPanel();panel.Children.Add(actions);
        var export=StudioButton(L("Экспорт","Export"),async ()=>{
            if(IsDesignSelfTest||IsDesignPreview)return;
            var setup=MakePortableSetup();
            bool include=attach.IsChecked==true;
            if(include&&fullscreenPaused){status.Text=L("Выйди из полноэкранного режима, чтобы прочитать обои.","Leave full screen to read the wallpaper.");return;}
            if(setup.Widgets.Length==0&&!include){status.Text=L("Нечего экспортировать.","Nothing to export.");return;}
            var picker=new SaveFileDialog{Title=L("Экспорт сетапа Slot","Export Slot setup"),Filter="Slot setup (*.slotsetup)|*.slotsetup",DefaultExt=".slotsetup",AddExtension=true,OverwritePrompt=true,FileName="Slot setup"};
            if(picker.ShowDialog(this)!=true)return;
            var path=picker.FileName;actions.IsEnabled=false;
            try{
                var bitmap=include?await CurrentPortableStaticBackdrop():null;
                if(include&&bitmap==null){
                    status.Text=L("Выбери статичные обои на схеме или отключи вложение.","Select static wallpaper on the map or turn embedding off.");return;
                }
                await Task.Run(()=>{
                    setup.WallpaperPng=EncodePortableWallpaper(bitmap);
                    if(bitmap!=null&&setup.WallpaperPng==null)throw new IOException("Embedded wallpaper is too large.");
                    WritePortableSetupFile(path,PortableSetupJson().Serialize(setup));
                });
                status.Text=L("Файл сетапа сохранён.","Setup file saved.");
            }catch(Exception e){
                if(e is OutOfMemoryException||e is StackOverflowException||e is System.Threading.ThreadAbortException)throw;
                status.Text=L("Не удалось сохранить файл сетапа.","Could not save the setup file.");
            }finally{actions.IsEnabled=true;}
        });export.Name="ExportPortableSetup";actions.Children.Add(export);
        var import=StudioButton(L("Импорт","Import"),async ()=>{
            if(IsDesignSelfTest||IsDesignPreview)return;
            if(DesktopDraftCount()>0){status.Text=L("Сначала примени или сбрось изменения на схеме.","Apply or discard your pending layout changes first.");return;}
            var picker=new OpenFileDialog{Title=L("Импорт сетапа Slot","Import Slot setup"),Filter="Slot setup (*.slotsetup)|*.slotsetup",CheckFileExists=true,Multiselect=false};
            if(picker.ShowDialog(this)!=true)return;
            var path=picker.FileName;actions.IsEnabled=false;
            try{
                var parsed=await Task.Run(()=>{
                    var setup=ReadPortableSetup(ReadPortableSetupFile(path));
                    return setup==null?null:Tuple.Create(setup,DecodePortableWallpaper(setup.WallpaperPng));
                });
                if(parsed==null||(!String.IsNullOrEmpty(parsed.Item1.WallpaperPng)&&parsed.Item2==null)){
                    status.Text=L("Этот файл не похож на корректный сетап Slot.","This is not a valid Slot setup file.");return;
                }
                if(DesktopDraftCount()>0){status.Text=L("Сначала примени или сбрось изменения на схеме.","Apply or discard your pending layout changes first.");return;}
                bool useWallpaper;
                if(!ConfirmPortableSetup(parsed.Item1,parsed.Item2,out useWallpaper))return;
                if(fullscreenPaused){status.Text=L("Выйди из полноэкранного режима, чтобы применить сетап.","Leave full screen to apply the setup.");return;}
                int count=ApplyPortableWidgets(parsed.Item1);
                bool wallpaperFailed=false;
                if(useWallpaper){
                    var applied=await DesktopWallpaperInstall.ApplyBitmapAsync(parsed.Item2);
                    wallpaperFailed=!applied.Success;
                    if(applied.Success){SetMapBackdrop("");desktopArtReadAt=DateTime.MinValue;await LoadMapDesktopArtwork(true,redraw);}
                }
                if(useWallpaper&&!wallpaperFailed)Save();
                if(redraw!=null)redraw();
                status.Text=wallpaperFailed?L("Раскладка обработана, но Windows не приняла обои.","Layout processed, but Windows did not accept the wallpaper."):
                    L("Сетап применён. Виджетов: ","Setup applied. Widgets: ")+count.ToString(CultureInfo.InvariantCulture);
            }catch(Exception e){
                if(e is OutOfMemoryException||e is StackOverflowException||e is System.Threading.ThreadAbortException)throw;
                status.Text=L("Не удалось импортировать сетап.","Could not import the setup.");
            }finally{actions.IsEnabled=true;}
        });import.Name="ImportPortableSetup";actions.Children.Add(import);
        panel.Children.Add(status);return panel;
    }
    void CheckPortableSetup(){
        var leaked=new PortableSetupWidget{Kind="clock",Copy=1,X=.1,Y=.2,Width=320,Height=150,Theme="Orchid",Material="Стекло",
            Font=@"file:///C:/private/fonts",Colors=new Dictionary<string,string>{{"text","#123ABC"},{"exfil","C:\\private"}},Parts=new Dictionary<string,bool>{{"date",false},{"launch",true}}};
        var setup=new PortableSetupFile{Version=1,Widgets=new[]{leaked}};
        var cleaned=ReadPortableSetup(PortableSetupJson().Serialize(setup));
        CheckStudio(cleaned!=null&&cleaned.Widgets[0].Font==null&&cleaned.Widgets[0].Colors.Count==1&&cleaned.Widgets[0].Parts.Count==1&&
            cleaned.Widgets[0].Theme=="Orchid"&&cleaned.Widgets[0].Parts["date"]==false,"Portable setups whitelist styling and ignore paths and launch data");
        setup.Widgets=new[]{leaked,leaked};
        CheckStudio(ReadPortableSetup(PortableSetupJson().Serialize(setup))==null&&ReadPortableSetup("{\"Version\":99,\"Widgets\":[] }")==null,
            "Portable setups reject duplicate widget slots and unsupported schema versions");
        var art=BitmapSource.Create(2,2,96,96,PixelFormats.Bgr32,null,new byte[16],8);
        var encoded=EncodePortableWallpaper(art);
        var restored=DecodePortableWallpaper(encoded);
        CheckStudio(restored!=null&&restored.IsFrozen&&restored.PixelWidth==2&&DecodePortableWallpaper("AAAA")==null,
            "Portable setup wallpaper round-trips as a bounded static PNG");
        var panel=BuildPortableSetupPanel(null);
        CheckStudio(StudioTestChildren(panel).OfType<Button>().Count(button=>button.Name=="ExportPortableSetup"||button.Name=="ImportPortableSetup")==2,
            "Portable setup panel exposes explicit import and export buttons without opening dialogs");
    }
}
