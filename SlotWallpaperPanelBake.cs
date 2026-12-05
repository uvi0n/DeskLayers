using System;
using System.IO;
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
        DesktopWallpaperInstall.AdaptiveDisplay display,Rect panel,Placement placement,double dpi){
        Rect screen=display.Bounds;int position=display.Position;
        dc.DrawRectangle(FrozenTone(display.Solid),null,screen);
        if(position==1){
            var fill=new ImageBrush(image){TileMode=TileMode.Tile,Stretch=Stretch.Fill,
              ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,image.PixelWidth,image.PixelHeight)};
            dc.DrawRectangle(fill,null,screen);
        }else dc.DrawImage(image,BakedPanelImageTarget(screen,new Size(image.PixelWidth,image.PixelHeight),position));
        if(placement==null)return;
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
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            dc.PushTransform(new TranslateTransform(-display.Bounds.Left,-display.Bounds.Top));
            DrawBakedPanelWallpaper(dc,image,display,panel,placement,dpi);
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
        return p!=null&&p.Visible&&!p.AlwaysOnTop&&PanelBelowIcons(p)&&p.Material=="Стекло"&&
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
    bool BakedPanelCurrent(string id){return bakedPanelState!=null&&String.Equals(bakedPanelState.Widget,id,StringComparison.Ordinal);}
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
            var expected=CanBakePanelSelection(active.Widget)&&BakedPanelStamp(p.Layout[active.Widget])==active.Stamp;
            if(!same||!expected||studioFocus)EndBakedPanel(false);
        }catch(Exception){}
    }
    bool EndBakedPanel(bool fromExit){
        var old=bakedPanelState;
        if(!BakedPanelLease().Restore())return false;
        bakedPanelState=null;bakedPanelTimer.Stop();
        if(!fromExit&&old!=null){
            Window w;Placement pos;
            if(tiles.TryGetValue(old.Widget??"",out w)&&p.Layout.TryGetValue(old.Widget,out pos)&&!WidgetsSuppressed&&pos.Visible)w.Show();
            QueueDesktopSync();
        }
        return true;
    }
    void RestoreBakedPanelOnQuit(){
        bakedPanelTimer.Stop();
        if(bakedPanelState==null)return;
        try{EndBakedPanel(true);}catch(Exception){}
    }
    async System.Threading.Tasks.Task<string> BakeSelectedPanel(string id,bool useSavedPosition=false){
        if(IsDesignSelfTest||IsDesignPreview||!CanBakePanelSelection(id)||bakedPanelBusy||bakedPanelState!=null||(!useSavedPosition&&DesktopDraftCount()!=0))
            return L("Сохрани раскладку и выбери одну стеклянную панель под значками.","Save the layout and select one glass panel behind the icons.");
        if(!BakedPanelStaticDesktop())return L("Нужны статичные обои Windows. Слайд-шоу и Wallpaper Engine не меняю.","Use a static Windows wallpaper. Slideshows and Wallpaper Engine are not changed.");
        Window win;
        if(!tiles.TryGetValue(id,out win))
            return L("Сначала добавь панель на рабочий стол.","Add the panel to the desktop first.");
        var model=p.Layout[id].Draft();
        var stamp=BakedPanelStamp(p.Layout[id]);
        var handle=new System.Windows.Interop.WindowInteropHelper(win).Handle;
        ZoneRect raw;
        if(handle==IntPtr.Zero||!ZoneWindowRect(handle,out raw)||raw.Right<=raw.Left||raw.Bottom<=raw.Top)
            return L("Не удалось прочитать положение панели.","Could not read the panel position.");
        var rect=new Rect(raw.Left,raw.Top,raw.Right-raw.Left,raw.Bottom-raw.Top);
        double dpi=Math.Max(1,Math.Min(3,GetDpiForWindow(handle)/96.0));
        var target=DesktopWallpaperInstall.GetBakedPanelDisplay(rect);
        if(target==null)return L("Нужна панель на одном экране и статичные обои Windows в режиме «Заполнение».",
            "The panel must fit on one monitor with a static Windows wallpaper set to Fill.");
        string dir=BakedPanelStore();string generated=Path.Combine(dir,"panel-"+Guid.NewGuid().ToString("N")+".png");
        bakedPanelBusy=true;
        try{
            if(BakedPanelLease().Load()!=null)return L("Сначала верни исходные обои.","Restore the original wallpaper first.");
            Directory.CreateDirectory(dir);
            if(!DesktopWallpaperSource.NoReparsePoints(dir))throw new IOException("Unsafe panel wallpaper directory.");
            var completed=new System.Threading.Tasks.TaskCompletionSource<bool>();
            var worker=new System.Threading.Thread(()=>{
                try{
                    var image=BakedPanelLoad(target.Display.File);
                    WriteBakedPanelPng(RenderBakedPanelWallpaper(image,target.Display,rect,model,dpi),generated);
                    completed.TrySetResult(true);
                }catch(Exception e){completed.TrySetException(e);}
            }){IsBackground=true,Name="Slot panel wallpaper renderer"};
            worker.SetApartmentState(System.Threading.ApartmentState.STA);worker.Start();
            await completed.Task;
            if(quitting||!CanBakePanelSelection(id)||BakedPanelStamp(p.Layout[id])!=stamp||!BakedPanelStaticDesktop())
                return L("Панель или обои изменились. Копия не применена.","The panel or wallpaper changed. The copy was not applied.");
            var lease=BakedPanelLease();
            if(!lease.Apply(target.Id,target.Display.File,generated,id,stamp))
                return L("Windows не приняла копию обоев. Исходный фон сохранён.","Windows did not apply the copy. The original is retained.");
            bakedPanelState=lease.Load();
            RemoveZoneSurface(win);RemoveCanvasOverhang(win);win.Hide();
            bakedPanelTimer.Start();
            return L("Панель на обоях. Чтобы переместить её, сначала верни обычную панель.",
                "Panel is part of the wallpaper. Restore the normal panel before moving it.");
        }catch(Exception){return L("Не удалось встроить панель. Исходные обои можно вернуть кнопкой ниже.",
            "Could not bake the panel. You can try restoring the original wallpaper below.");}
        finally{bakedPanelBusy=false;}
    }
    static void CheckBakedWallpaperPanel(){
        var original=NeutralWallpaperImage();
        var box=new Rect(96,65,136,82);
        var display=new DesktopWallpaperInstall.AdaptiveDisplay(new Rect(0,0,320,180),null,4,Colors.Black);
        var p=new Placement{Visible=true,Material="Стекло",Height=82,Width=136,MaterialOpacity=.8,MaterialRadius=15};
        p.Extra.Flags[CanvasIconsFlag]=true;
        p.Extra.Values["canvas-heading"]="Folders";
        CheckStudio(CanBakePanelAppearance(p),"Baked wallpaper mode requires a visible, under-icons glass panel");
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
        p.AlwaysOnTop=true;CheckStudio(!CanBakePanelAppearance(p),"Pinned panels are ineligible");
    }
    void AddBakedPanelActions(StackPanel host,Func<string> selection,bool widgetSettings=false){
        var controls=new StackPanel{Margin=new Thickness(0,8,0,4)};
        if(widgetSettings)controls.Children.Add(StudioTitle(L("Стекло под значками","Glass behind icons"),15));
        var caption=GuideText(widgetSettings? L("Работает со статичными обоями Windows. Использует сохранённое положение панели. Если менял оформление, сначала нажми «Сохранить».",
            "Works with static Windows wallpaper and uses the saved panel position. Save any appearance changes first."):
            L("Стекло без вырезов: доступно для статичных обоев Windows. Исходник можно вернуть.",
            "Cutout-free glass for static Windows wallpaper. The original can be restored."),11,StudioMuted);
        caption.TextWrapping=TextWrapping.Wrap;
        var feedback=GuideText("",11,StudioMuted);feedback.TextWrapping=TextWrapping.Wrap;
        Button apply=null,restore=null;
        Action refresh=()=>{
            if(!widgetSettings)return;
            bool active=BakedPanelCurrent(selection());
            bool other=bakedPanelState!=null&&!active;
            apply.Visibility=ShowIf(!active);restore.Visibility=ShowIf(active);
            apply.IsEnabled=!other&&!bakedPanelBusy;restore.IsEnabled=!bakedPanelBusy;
            apply.ToolTip=other?L("Сначала выключи стекло на другой панели.","Turn off glass on the other panel first."):null;
        };
        apply=StudioButton(widgetSettings?L("Включить стекло под значками","Enable glass behind icons"):
            L("Встроить панель в обои","Bake panel into wallpaper"),async ()=>{
            if(bakedPanelBusy)return;
            feedback.Text=L("Готовлю копию обоев…","Rendering the wallpaper copy…");
            try{
                var task=BakeSelectedPanel(selection(),widgetSettings);refresh();
                feedback.Text=await task;
            }catch(Exception){feedback.Text=L("Не удалось включить стекло. Исходные обои не удалены.","Could not enable glass. The original wallpaper was not deleted.");}
            finally{refresh();}
        });apply.Name="BakeDesktopGlassPanel";
        restore=StudioButton(L("Вернуть обычную панель","Restore normal panel"),()=>{
            if(bakedPanelBusy)return;
            if(widgetSettings&&!BakedPanelCurrent(selection())){refresh();return;}
            try{feedback.Text=EndBakedPanel(false)?L("Обычная панель восстановлена.","Normal panel restored."):
                L("Экран недоступен. Исходник сохранён.","The display is unavailable. The original is retained.");}
            catch(Exception){feedback.Text=L("Не удалось вернуть обои.","Unable to restore the wallpaper.");}
            finally{refresh();}
        });restore.Name="RestoreDesktopGlassPanel";
        controls.Children.Add(caption);controls.Children.Add(apply);controls.Children.Add(restore);controls.Children.Add(feedback);
        controls.Visibility=ShowIf(widgetSettings||bakedPanelState!=null||p.Layout.Keys.Any(CanBakePanelSelection));
        if(widgetSettings){
            refresh();
            controls.IsVisibleChanged+=(s,e)=>refresh();
        }
        host.Children.Add(controls);
    }
}