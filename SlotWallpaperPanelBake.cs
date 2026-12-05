using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    [DllImport("user32.dll", EntryPoint="GetDpiForSystem")] static extern uint BakedPanelSystemDpi();
    static Rect BakedPanelImageTarget(Rect screen,Size image,int position){
        if(position==2)return screen;
        double scale=position==0?1:position==3?Math.Min(screen.Width/image.Width,screen.Height/image.Height):
            Math.Max(screen.Width/image.Width,screen.Height/image.Height);
        double width=image.Width*scale,height=image.Height*scale;
        return new Rect(screen.Left+(screen.Width-width)/2,screen.Top+(screen.Height-height)/2,width,height);
    }
    static void WriteBakedPanelPng(BitmapSource bitmap,string path){
        var encoder=new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))encoder.Save(stream);
    }
    static void DrawBakedPanelWallpaper(DrawingContext dc,BitmapSource image,
        DesktopWallpaperInstall.AdaptiveDisplay display){
        Rect screen=display.Bounds;int position=display.Position;
        dc.DrawRectangle(FrozenTone(display.Solid),null,screen);
        if(position==1){
            var fill=new ImageBrush(image){TileMode=TileMode.Tile,Stretch=Stretch.Fill,
              ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,image.PixelWidth,image.PixelHeight)};
            dc.DrawRectangle(fill,null,screen);
        }else dc.DrawImage(image,BakedPanelImageTarget(screen,new Size(image.PixelWidth,image.PixelHeight),position));
    }
    static void DrawBakedPanel(DrawingContext dc,BitmapSource image,
        DesktopWallpaperInstall.AdaptiveDisplay display,Rect panel,Placement placement,double dpi){
        Rect screen=display.Bounds;int position=display.Position;
        var source=new AdaptiveImage(image,image.PixelWidth,image.PixelHeight);
        Brush back=CreatePanelGlassBackdrop(source,screen,panel,position,display.Solid,PanelGlassBlurPercent(placement)/10).Item1;
        double radius=Math.Min(panel.Height/2,Math.Min(64,Math.Max(0,placement.MaterialRadius))*dpi);
        bool clean=CanvasFlag(placement,PanelCleanGlassFlag);
        dc.DrawRoundedRectangle(DesktopPanelGlassFill(back,placement,clean),
            clean?null:new Pen(FrozenTone(Color.FromArgb(86,206,226,245)),Math.Max(1,dpi)),panel,radius,radius);
        var heading=CanvasPlainText(DailyValue(placement,"canvas-heading"),100,false);
        var caption=CanvasPlainText(DailyValue(placement,"canvas-caption"),300,true);
        double height=DrawBakedPanelText(dc,placement,panel,dpi,"canvas-heading",heading,0);
        DrawBakedPanelText(dc,placement,panel,dpi,"canvas-caption",caption,height);
    }
    static double DrawBakedPanelText(DrawingContext dc,Placement model,Rect panel,double dpi,string role,string value,double offset){
        if(String.IsNullOrEmpty(value))return 0;
        bool title=role=="canvas-heading";
        double defaultSize=CanvasTextSize(model,true);
        if(!title)defaultSize=Math.Max(10,defaultSize*.62);
        var size=CanvasLabelNumber(model,role+"-size",defaultSize,8,96)*dpi;
        var font=new Typeface(WidgetElementFont(model,role,"Segoe UI"),FontStyles.Normal,CanvasPanelWeight(model,role),FontStretches.Normal);
        var custom=WidgetColor(model,role)??WidgetColor(model,title?"text":"accent");
        var ink=custom==null?Colors.White:ColorBrush(custom).Color;
        var opacity=CanvasLabelNumber(model,role+"-opacity",100,0,100);
        var brush=FrozenTone(Color.FromArgb((byte)(ink.A*opacity/100),ink.R,ink.G,ink.B));
        var text=new FormattedText(value,System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,font,size,brush,1);
        text.MaxTextWidth=panel.Width;text.MaxLineCount=title?1:3;text.TextAlignment=CanvasTextAlignment(model,true);
        WidgetPartPosition anchor=null;
        if(model.Look!=null&&model.Look.ElementPositions!=null)model.Look.ElementPositions.TryGetValue(role,out anchor);
        var vertical=CanvasVerticalAlignment(model,true);
        double resting=vertical==VerticalAlignment.Center?.5:vertical==VerticalAlignment.Bottom?1:0;
        double x=anchor==null?0:(Bound(anchor.X,0,1)-.5)*panel.Width+anchor.OutsideX*dpi;
        double y=(anchor==null?resting:Bound(anchor.Y,0,1))*Math.Max(0,panel.Height-text.Height)+
            (anchor==null?offset:anchor.OutsideY*dpi);
        dc.DrawText(text,new Point(panel.Left+x,panel.Top+2*dpi+y));
        return text.Height;
    }
    static RenderTargetBitmap RenderBakedPanelWallpaper(BitmapSource image,DesktopWallpaperInstall.AdaptiveDisplay display,
        Rect panel,Placement placement,double dpi){
        return RenderBakedPanelsWallpaper(image,display,placement==null?new BakedPanelPart[0]:
            new[]{new BakedPanelPart{Bounds=panel,Appearance=placement,Dpi=dpi}});
    }
    sealed class BakedPanelPart {
        internal string Id,Stamp;
        internal Rect Bounds;
        internal Placement Appearance;
        internal double Dpi;
    }
    static RenderTargetBitmap RenderBakedPanelsWallpaper(BitmapSource image,DesktopWallpaperInstall.AdaptiveDisplay display,BakedPanelPart[] parts){
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.PushTransform(new TranslateTransform(-display.Bounds.Left,-display.Bounds.Top));
            DrawBakedPanelWallpaper(dc,image,display);
            foreach(var part in parts)DrawBakedPanel(dc,image,display,part.Bounds,part.Appearance,part.Dpi);
            dc.Pop();
        }
        var result=new RenderTargetBitmap((int)display.Bounds.Width,(int)display.Bounds.Height,96,96,PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }
    WallpaperPanelLease.Record bakedPanelState;
    bool bakedPanelBusy;
    readonly System.Windows.Threading.DispatcherTimer bakedPanelTimer=new System.Windows.Threading.DispatcherTimer{
        Interval=TimeSpan.FromSeconds(4)
    };
    static string BakedPanelStore(){
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Slot","PanelWallpaper");
    }
    static WallpaperPanelLease BakedPanelLease(){
        return new WallpaperPanelLease(BakedPanelStore(),DesktopWallpaperInstall.ReadBakedPanelWallpaper,DesktopWallpaperInstall.SetBakedPanelWallpaper);
    }
    static bool BakedPanelStaticDesktop(){
        using(var engine=DesktopWallpaperSource.FindRunningEngine())if(engine!=null)return false;
        using(var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers")){
            var value=key==null?null:key.GetValue("BackgroundType");
            return value==null||(value is int&&(int)value==0);
        }
    }
    static BitmapSource BakedPanelLoad(string path){
        if(!DesktopWallpaperSource.IsFixedLocalPath(path)||!DesktopWallpaperSource.NoReparsePoints(path))
            throw new IOException("Wallpaper is not a regular local file.");
        using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            if(input.Length<8||input.Length>32L*1024*1024)throw new IOException("Wallpaper file exceeds the render limit.");
            var decoder=BitmapDecoder.Create(input,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
            if(!(decoder is JpegBitmapDecoder||decoder is PngBitmapDecoder||decoder is BmpBitmapDecoder)||decoder.Frames.Count!=1)
                throw new IOException("Wallpaper is not a static JPEG, PNG or BMP.");
            var frame=decoder.Frames[0];
            if(frame.PixelWidth<=0||frame.PixelHeight<=0||frame.PixelWidth>16384||frame.PixelHeight>16384||
                (long)frame.PixelWidth*frame.PixelHeight>32L*1024*1024)
                throw new IOException("Wallpaper dimensions exceed the render limit.");
            var bitmap=new CachedBitmap(frame,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            bitmap.Freeze();return bitmap;
        }
    }
    static bool CanBakePanelAppearance(Placement p){
        return p!=null&&p.Visible&&!p.AlwaysOnTop&&p.Material=="Стекло"&&
            !FullyClearBackground(p)&&!CanvasFlag(p,CanvasOutlineFlag)&&
            p.Width>=48&&p.Height>=36&&p.Width<=3000&&p.Height<=2000;
    }
    bool CanBakePanelSelection(string id){
        Placement pos;
        return !String.IsNullOrEmpty(id)&&WidgetKind(id)==CanvasPanelId&&p.Layout.TryGetValue(id,out pos)&&CanBakePanelAppearance(pos);
    }
    static string BakedPanelStamp(Placement placement){
        return Hash(System.Text.Encoding.UTF8.GetBytes(json.Serialize(placement)));
    }
    static Dictionary<string,string> WallpaperPanelMembers(WallpaperPanelLease.Record record){
        if(record!=null&&record.Members!=null&&record.Members.Count>0)return record.Members;
        var items=new Dictionary<string,string>(StringComparer.Ordinal);
        if(record!=null&&!String.IsNullOrEmpty(record.Widget))items[record.Widget]=record.Stamp;
        return items;
    }
    bool BakedPanelCurrent(string id){
        return id!=null&&bakedPanelState!=null&&(bakedPanelState.Members!=null&&bakedPanelState.Members.Count>0?
            bakedPanelState.Members.ContainsKey(id):String.Equals(bakedPanelState.Widget,id,StringComparison.Ordinal));
    }
    string[] VisibleGlassPanels(){return tiles.Keys.Where(CanBakePanelSelection).OrderBy(id=>p.Layout[id].Y).ThenBy(id=>p.Layout[id].X).ToArray();}
    BakedPanelPart ReadBakedPanelPart(string id){
        Window win;
        if(!CanBakePanelSelection(id)||!tiles.TryGetValue(id,out win))return null;
        var handle=new System.Windows.Interop.WindowInteropHelper(win).Handle;
        ZoneRect raw;
        if(handle==IntPtr.Zero||!ZoneWindowRect(handle,out raw)||raw.Right<=raw.Left||raw.Bottom<=raw.Top)return null;
        return new BakedPanelPart{Id=id,Stamp=BakedPanelStamp(p.Layout[id]),Appearance=p.Layout[id].Draft(),
            Bounds=new Rect(raw.Left,raw.Top,raw.Right-raw.Left,raw.Bottom-raw.Top),
            Dpi=Math.Max(1,Math.Min(3,GetDpiForWindow(handle)/96.0))};
    }
    void StartBakedPanelWatch(){
        if(IsDesignSelfTest||IsDesignPreview)return;
        bakedPanelTimer.Tick+=(s,e)=>CheckBakedPanel();
        try{
            bakedPanelState=BakedPanelLease().Load();
            if(bakedPanelState!=null){CheckBakedPanel();if(bakedPanelState!=null)bakedPanelTimer.Start();}
        }catch(Exception){}
    }
    void CheckBakedPanel(){
        if(bakedPanelState==null||bakedPanelBusy||quitting)return;
        try{
            var active=bakedPanelState;
            var current=DesktopWallpaperInstall.ReadBakedPanelWallpaper(active.Monitor);
            if(String.IsNullOrEmpty(current))return;
            bool same=String.Equals(current,active.Generated,StringComparison.OrdinalIgnoreCase);
            var members=WallpaperPanelMembers(active);
            var expected=members.Count>0&&members.All(member=>CanBakePanelSelection(member.Key)&&BakedPanelStamp(p.Layout[member.Key])==member.Value);
            if(!same||!expected||studioFocus)EndBakedPanel(false);
        }catch(Exception){}
    }
    bool EndBakedPanel(bool fromExit){
        var old=bakedPanelState;
        if(!BakedPanelLease().Restore())return false;
        bakedPanelState=null;bakedPanelTimer.Stop();
        if(!fromExit&&old!=null){
            foreach(var id in WallpaperPanelMembers(old).Keys){
                Window w;Placement pos;
                if(tiles.TryGetValue(id,out w)&&p.Layout.TryGetValue(id,out pos)&&!WidgetsSuppressed&&pos.Visible)w.Show();
            }
            QueueDesktopSync();
            if(refreshPlacementPage!=null)refreshPlacementPage();
        }
        return true;
    }
    void RestoreBakedPanelOnQuit(){
        bakedPanelTimer.Stop();
        if(bakedPanelState==null)return;
        try{EndBakedPanel(true);}catch(Exception){}
    }
    System.Threading.Tasks.Task<string> BakeSelectedPanel(string id){return BakeWallpaperPanels(new[]{id},false);}
    async System.Threading.Tasks.Task<string> BakeWallpaperPanels(string[] ids,bool group){
        if(IsDesignSelfTest||IsDesignPreview||bakedPanelBusy||(!group&&bakedPanelState!=null)||ids.Length<1||ids.Length>MaxWidgetCopies+1)
            return L("Сохрани панель со стеклянным фоном, без режима «Поверх всех окон».","Save the panel with a glass background and Always on top turned off.");
        if(!BakedPanelStaticDesktop())return L("Нужны статичные обои Windows. Слайд-шоу и Wallpaper Engine не меняю.","Use a static Windows wallpaper. Slideshows and Wallpaper Engine are not changed.");
        var parts=ids.Select(ReadBakedPanelPart).ToArray();
        if(parts.Any(part=>part==null))return L("Не удалось прочитать положение панели.","Could not read the panel position.");
        var area=parts[0].Bounds;
        foreach(var part in parts)area.Union(part.Bounds);
        var target=DesktopWallpaperInstall.GetBakedPanelDisplay(area);
        var previous=bakedPanelState;
        if(target==null||(previous!=null&&(!String.Equals(target.Id,previous.Monitor,StringComparison.OrdinalIgnoreCase)||
            !String.Equals(target.Display.File,previous.Generated,StringComparison.OrdinalIgnoreCase))))
            return L("Панели должны целиком быть на одном экране. Нужны статичные обои Windows в режиме «Заполнение».",
                "The panels must fit on one monitor with static Windows wallpaper set to Fill.");
        string original=previous==null?target.Display.File:previous.Original;
        string dir=BakedPanelStore();string generated=Path.Combine(dir,"panel-"+Guid.NewGuid().ToString("N")+".png");
        bakedPanelBusy=true;
        try{
            var lease=BakedPanelLease();
            var state=lease.Load();
            if(state!=null&&(previous==null||!String.Equals(state.Generated,previous.Generated,StringComparison.OrdinalIgnoreCase)))
                return L("Сначала верни исходные обои.","Restore the original wallpaper first.");
            Directory.CreateDirectory(dir);
            if(!DesktopWallpaperSource.NoReparsePoints(dir))throw new IOException("Unsafe panel wallpaper directory.");
            var completed=new System.Threading.Tasks.TaskCompletionSource<bool>();
            var worker=new System.Threading.Thread(()=>{
                try{
                    var image=BakedPanelLoad(original);
                    WriteBakedPanelPng(RenderBakedPanelsWallpaper(image,target.Display,parts),generated);
                    completed.TrySetResult(true);
                }catch(Exception e){completed.TrySetException(e);}
            }){IsBackground=true,Name="Slot panel wallpaper renderer"};
            worker.SetApartmentState(System.Threading.ApartmentState.STA);worker.Start();
            await completed.Task;
            if(quitting||!BakedPanelStaticDesktop()||parts.Any(part=>{
                var now=ReadBakedPanelPart(part.Id);
                return now==null||now.Stamp!=part.Stamp||now.Bounds!=part.Bounds||now.Dpi!=part.Dpi;
            }))return L("Панель или обои изменились. Копия не применена.","The panel or wallpaper changed. The copy was not applied.");
            var confirmedTarget=DesktopWallpaperInstall.GetBakedPanelDisplay(area);
            if(confirmedTarget==null||confirmedTarget.Id!=target.Id||confirmedTarget.Display.Bounds!=target.Display.Bounds||
                !String.Equals(confirmedTarget.Display.File,target.Display.File,StringComparison.OrdinalIgnoreCase))
                return L("Обои изменились. Копия не применена.","The wallpaper changed. The copy was not applied.");
            if(previous!=null&&!EndBakedPanel(false))
                return L("Не удалось вернуть исходные обои. Панели не заменены.","Could not restore the original wallpaper. The panels were not replaced.");
            var members=parts.ToDictionary(part=>part.Id,part=>part.Stamp,StringComparer.Ordinal);
            if(!lease.Apply(target.Id,original,generated,parts[0].Id,parts[0].Stamp,members))
                return L("Windows не приняла копию обоев. Исходный фон сохранён.","Windows did not apply the copy. The original is retained.");
            bakedPanelState=lease.Load();
            foreach(var part in parts){
                var win=tiles[part.Id];
                RemoveZoneSurface(win);RemoveCanvasOverhang(win);win.Hide();
            }
            bakedPanelTimer.Start();
            return L("Панели встроены в обои. Ярлыки Windows остались на своих местах.",
                "The panels are embedded. Windows shortcuts stay in place.");
        }catch(Exception){return L("Не удалось встроить панель. Исходные обои можно вернуть кнопкой ниже.",
            "Could not bake the panel. You can try restoring the original wallpaper below.");}
        finally{
            bakedPanelBusy=false;
            if(refreshPlacementPage!=null&&!quitting)Dispatcher.BeginInvoke(new Action(()=>{
                if(refreshPlacementPage!=null&&!quitting)refreshPlacementPage();
            }));
        }
    }
    static void CheckBakedWallpaperPanel(){
        var original=NeutralWallpaperImage();
        var box=new Rect(96,65,136,82);
        var display=new DesktopWallpaperInstall.AdaptiveDisplay(new Rect(0,0,320,180),null,4,Colors.Black);
        var p=new Placement{Visible=true,Material="Стекло",Height=82,Width=136,MaterialOpacity=.8,MaterialRadius=15};
        p.Extra.Flags[CanvasIconsFlag]=false; // The legacy layer is not required for baked wallpaper.
        p.Extra.Values["canvas-heading"]="Folders";
        CheckStudio(CanBakePanelAppearance(p),"Baked wallpaper accepts a visible glass panel with the legacy icon layer off");
        var before=RenderBakedPanelWallpaper(original,display,box,null,1);
        var after=RenderBakedPanelWallpaper(original,display,box,p,1);
        int stride=320*4;
        var a=new byte[stride*180];var b=new byte[stride*180];
        before.CopyPixels(a,stride,0);after.CopyPixels(b,stride,0);
        int touched=0;var allowed=box;allowed.Inflate(2,2);
        for(int y=0;y<180;y++)for(int x=0;x<320;x++){
            int i=y*stride+x*4;
            if(a[i]==b[i]&&a[i+1]==b[i+1]&&a[i+2]==b[i+2]&&a[i+3]==b[i+3])continue;
            CheckStudio(allowed.Contains(x+.5,y+.5),"Wallpaper outside the rounded panel must stay unchanged.");
            touched++;
        }
        CheckStudio(touched>200,"Wallpaper compositor draws a real frosted panel");
        var panels=new[]{new Rect(16,12,112,38),new Rect(16,68,112,38),new Rect(16,126,112,38)};
        var group=RenderBakedPanelsWallpaper(original,display,panels.Select(rect=>new BakedPanelPart{Bounds=rect,Appearance=p,Dpi=1}).ToArray());
        var bytes=new byte[a.Length];group.CopyPixels(bytes,stride,0);
        foreach(var area in panels){
            int index=(int)area.Top*stride+((int)area.Left+40)*4;
            int center=index+18*stride;
            CheckStudio(Enumerable.Range(0,4).Any(c=>bytes[center+c]!=a[center+c]),"Every panel in the group contributes pixels");
        }
        CheckStudio(bytes.Skip(200*4).Take(4).SequenceEqual(a.Skip(200*4).Take(4)),"Group preserves wallpaper away from panels");
        p.AlwaysOnTop=true;CheckStudio(!CanBakePanelAppearance(p),"Pinned panels are ineligible");
    }
    string RemovePanelFromWallpaper(){
        if(bakedPanelBusy||bakedPanelState==null)return null;
        try{
            return EndBakedPanel(false)?null:
                L("Не удалось вернуть обои. Проверь, что монитор подключён, а исходный файл доступен.",
                  "Could not restore the wallpaper. Check that the display is connected and the original file is available.");
        }catch(Exception){
            return L("Не удалось вернуть обои. Slot сохранил данные для восстановления.",
                     "Could not restore the wallpaper. Slot kept the recovery information.");
        }
    }
    StackPanel BuildDesktopMapWallpaperReturn(out Action refresh){
        var box=new StackPanel{Name="DesktopMapWallpaperPanelStatus",Margin=new Thickness(0,0,0,6)};
        var row=new DockPanel();
        var button=StudioButton(L("Убрать из обоев","Remove from wallpaper"),()=>{});
        button.Name="DesktopMapRemoveFromWallpaper";
        button.ToolTip=L("Вернуть исходные обои и снова редактировать панель.","Restore the original wallpaper and make the panel editable again.");
        var actions=new WrapPanel();
        var embedAll=StudioButton(L("Встроить все панели","Embed all panels"),()=>{});
        embedAll.Name="DesktopMapEmbedAllPanels";
        actions.Children.Add(embedAll);actions.Children.Add(button);
        DockPanel.SetDock(actions,Dock.Right);row.Children.Add(actions);
        var title=GuideText(L("Панель встроена в обои","Panel is embedded in the wallpaper"),12,StudioText);
        title.VerticalAlignment=VerticalAlignment.Center;title.TextWrapping=TextWrapping.Wrap;row.Children.Add(title);
        box.Children.Add(row);
        var feedback=GuideText("",11,StudioMuted);feedback.TextWrapping=TextWrapping.Wrap;box.Children.Add(feedback);
        Action sync=()=>{
            var ids=VisibleGlassPanels();bool active=bakedPanelState!=null;
            bool canGroup=ids.Length>1&&!ids.All(BakedPanelCurrent);
            box.Visibility=ShowIf(active||canGroup||!String.IsNullOrEmpty(feedback.Text));
            title.Text=active?L("Панели в обоях: ","Panels in wallpaper: ")+WallpaperPanelMembers(bakedPanelState).Count:
                L("Стеклянные панели на рабочем столе","Desktop glass panels");
            button.Visibility=ShowIf(active);
            button.IsEnabled=!bakedPanelBusy;
            embedAll.Visibility=ShowIf(canGroup);
            embedAll.IsEnabled=!bakedPanelBusy;
        };
        refresh=sync;sync();
        button.Click+=(s,e)=>{feedback.Text=RemovePanelFromWallpaper()??"";sync();};
        embedAll.Click+=async(s,e)=>{
            if(bakedPanelBusy)return;
            feedback.Text=L("Подготавливаю стекло…","Rendering glass…");
            try{var work=BakeWallpaperPanels(VisibleGlassPanels(),true);sync();feedback.Text=await work;}
            catch(Exception){feedback.Text=L("Не удалось встроить панели.","Could not embed panels.");}
            finally{sync();}
        };
        return box;
    }
    void AddBakedPanelActions(StackPanel host,string id){
        var controls=new StackPanel{Margin=new Thickness(0,8,0,4)};
        controls.Children.Add(StudioTitle(L("Панель в обоях","Panel in wallpaper"),15));
        var caption=GuideText(L("Значки Windows остаются кликабельными. Работает со статичными обоями. Сначала сохрани настройки стеклянной панели.",
            "Windows icons stay clickable. Works with static wallpaper. Save the glass panel settings first."),11,StudioMuted);
        caption.TextWrapping=TextWrapping.Wrap;
        var feedback=GuideText("",11,StudioMuted);feedback.TextWrapping=TextWrapping.Wrap;
        Button apply=null,restore=null;
        Action refresh=()=>{
            bool active=BakedPanelCurrent(id);
            bool other=bakedPanelState!=null&&!active;
            apply.Visibility=ShowIf(!active);restore.Visibility=ShowIf(active);
            restore.Content=WallpaperPanelMembers(bakedPanelState).Count>1?L("Убрать все панели из обоев","Remove all panels from wallpaper"):
                L("Убрать из обоев","Remove from wallpaper");
            apply.IsEnabled=!other&&!bakedPanelBusy;restore.IsEnabled=!bakedPanelBusy;
            apply.ToolTip=other?L("Сначала выключи стекло на другой панели.","Turn off glass on the other panel first."):null;
        };
        apply=StudioButton(L("Встроить в обои","Embed in wallpaper"),async ()=>{
            if(bakedPanelBusy)return;
            feedback.Text=L("Готовлю копию обоев…","Rendering the wallpaper copy…");
            try{
                var task=BakeSelectedPanel(id);refresh();
                feedback.Text=await task;
            }catch(Exception){feedback.Text=L("Не удалось включить стекло. Исходные обои не удалены.","Could not enable glass. The original wallpaper was not deleted.");}
            finally{refresh();}
        });apply.Name="BakeDesktopGlassPanel";
        restore=StudioButton(L("Убрать из обоев","Remove from wallpaper"),()=>{
            if(bakedPanelBusy)return;
            if(!BakedPanelCurrent(id)){refresh();return;}
            feedback.Text=RemovePanelFromWallpaper()??L("Панель снова можно двигать и редактировать.",
                "The panel can be moved and edited again.");
            refresh();
        });restore.Name="RestoreDesktopGlassPanel";
        controls.Children.Add(caption);controls.Children.Add(apply);controls.Children.Add(restore);controls.Children.Add(feedback);
        refresh();
        controls.IsVisibleChanged+=(s,e)=>refresh();
        host.Children.Add(controls);
    }
}