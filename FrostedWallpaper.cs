using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

public partial class Desk {
    static BitmapSource glassDemo, glassWallpaper;
    static string glassPath;
    static DateTime glassStamp,nextGlassCheck;
    static BitmapSource engineAdaptiveStill,engineAdaptiveBlur;
    static readonly ConditionalWeakTable<Placement,BackdropPalette> backdropPalettes=new ConditionalWeakTable<Placement,BackdropPalette>();
    DispatcherTimer adaptiveWallpaperWatch;
    bool adaptiveWallpaperQuery;
    sealed class BackdropPalette {
        public BitmapSource Source;
        public Rect Crop;
        public double Opacity;
        public Color Top,Bottom,InkColor,AccentColor,EdgeColor;
        public SolidColorBrush Ink,Accent,Edge;
        public LinearGradientBrush Fill;
    }
    static bool UsesAdaptiveWallpaper(Placement pos){
        return pos!=null&&pos.Material=="Под обои";
    }
    static SolidColorBrush FrozenTone(Color value){var brush=new SolidColorBrush(value);brush.Freeze();return brush;}
    static Color ContrastingWallpaperTone(Color start,Color top,Color bottom,Color safe){
        for(int i=0;i<=16;i++){
            var mixed=WallpaperMix(start,safe,i/16.0);
            if(WidgetColorContrast(mixed,top)>=4.5&&WidgetColorContrast(mixed,bottom)>=4.5)return mixed;
        }
        return safe;
    }
    static BackdropPalette BuildBackdropPalette(Color source,Color nearby,double opacity){
        // Keep both ends of a light/dark gradient on the same side of the
        // text contrast boundary; use the local image's hue, not the app theme.
        bool light=WidgetColorLuma(source)>.37;
        Color top=WallpaperMix(source,light?Colors.White:Color.FromRgb(11,15,22),light?.71:.69);
        Color bottom=WallpaperMix(nearby,light?Color.FromRgb(233,239,247):Color.FromRgb(10,14,23),.77);
        double layer=opacity<=.001?0:.76+.24*Bound(opacity,0,1);
        Color visibleTop=WallpaperMix(source,top,layer),visibleBottom=WallpaperMix(nearby,bottom,layer);
        Color safe=Math.Min(WidgetColorContrast(Colors.White,visibleTop),WidgetColorContrast(Colors.White,visibleBottom))>Math.Min(WidgetColorContrast(Colors.Black,visibleTop),WidgetColorContrast(Colors.Black,visibleBottom))?Colors.White:Colors.Black;
        Color ink=ContrastingWallpaperTone(WallpaperMix(source,safe,.92),visibleTop,visibleBottom,safe);
        Color accent=ContrastingWallpaperTone(WallpaperMix(source,nearby,.30),visibleTop,visibleBottom,safe);
        Color edge=WallpaperMix(top,accent,light?.23:.38);
        var fill=new LinearGradientBrush(top,bottom,64){Opacity=layer};fill.Freeze();
        return new BackdropPalette{Top=top,Bottom=bottom,InkColor=ink,AccentColor=accent,EdgeColor=edge,
            Ink=FrozenTone(ink),Accent=FrozenTone(accent),Edge=FrozenTone(edge),Fill=fill};
    }
    static Rect AdaptiveWallpaperCrop(Placement pos,Window window,BitmapSource source){
        if(window==null)return new Rect(.20,.15,.60,.70);
        var bounds=RealLayoutBounds();
        double width=double.IsNaN(window.Width)?window.ActualWidth:Math.Max(window.Width,window.ActualWidth);
        double height=double.IsNaN(window.Height)?window.ActualHeight:Math.Max(window.Height,window.ActualHeight);
        double left=double.IsNaN(window.Left)?pos.X:window.Left,top=double.IsNaN(window.Top)?pos.Y:window.Top;
        var region=new Rect(left,top,Math.Max(window.MinWidth,Math.Max(width,1)),Math.Max(window.MinHeight,Math.Max(height,1)));
        return GlassCrop(bounds,region,new Size(source.PixelWidth,source.PixelHeight));
    }
    // Returns whether the rendered palette changed. Call on the UI dispatcher.
    static bool CaptureAdaptiveWallpaper(Placement pos,Window window){
        if(!UsesAdaptiveWallpaper(pos))return false;
        var source=engineAdaptiveBlur??SoftWallpaper(!IsDesignPreview&&!IsDesignSelfTest);
        var crop=AdaptiveWallpaperCrop(pos,window,source);
        BackdropPalette previous;
        backdropPalettes.TryGetValue(pos,out previous);
        if(previous!=null&&ReferenceEquals(previous.Source,source)&&previous.Crop==crop&&previous.Opacity==pos.MaterialOpacity)return false;
        var main=VisualTone(source,crop,Color.FromRgb(47,61,73));
        var edgeCrop=new Rect(crop.X+crop.Width*.33,crop.Y+crop.Height*.33,crop.Width*.67,crop.Height*.67);
        var nearby=VisualTone(source,edgeCrop,main);
        var palette=BuildBackdropPalette(main,nearby,pos.MaterialOpacity);
        palette.Source=source;palette.Crop=crop;palette.Opacity=pos.MaterialOpacity;
        if(previous!=null&&previous.Top==palette.Top&&previous.Bottom==palette.Bottom&&
           previous.InkColor==palette.InkColor&&previous.AccentColor==palette.AccentColor&&
           previous.EdgeColor==palette.EdgeColor&&previous.Opacity==palette.Opacity){
            previous.Source=source;previous.Crop=crop;return false;
        }
        backdropPalettes.Remove(pos);backdropPalettes.Add(pos,palette);return true;
    }
    static BackdropPalette AdaptiveWallpaperPalette(Placement pos){
        BackdropPalette colors;
        if(!backdropPalettes.TryGetValue(pos,out colors)||colors.Opacity!=pos.MaterialOpacity){
            CaptureAdaptiveWallpaper(pos,null);backdropPalettes.TryGetValue(pos,out colors);
        }
        return colors;
    }
    static Brush AdaptiveWallpaperFill(Placement pos,Window window){
        if(window!=null)CaptureAdaptiveWallpaper(pos,window);
        return AdaptiveWallpaperPalette(pos).Fill;
    }
    static Brush AdaptiveWallpaperOutline(Placement pos){return AdaptiveWallpaperPalette(pos).Edge;}
    void StartAdaptiveWallpaperWatch(){
        if(IsDesignPreview||adaptiveWallpaperWatch!=null)return;
        adaptiveWallpaperWatch=new DispatcherTimer{Interval=TimeSpan.FromSeconds(9)};
        adaptiveWallpaperWatch.Tick+=async (s,e)=>{
            if(adaptiveWallpaperQuery||quitting||WidgetsSuppressed||
                !tiles.Any(w=>w.Value.IsVisible&&UsesAdaptiveWallpaper(p.Layout[w.Key])))return;
            adaptiveWallpaperQuery=true;
            try{
                var backdrop=await DesktopWallpaperSource.TryGetBackdropAsync();
                if(quitting)return;
                var still=backdrop==null?null:backdrop.Preview;
                if(!ReferenceEquals(still,engineAdaptiveStill)){
                    engineAdaptiveStill=still;engineAdaptiveBlur=still==null?null:MakeSoftWallpaper(still);
                }
                bool changed=false;
                foreach(var tile in tiles.ToArray()){
                    Placement pos;
                    if(!tile.Value.IsVisible||!p.Layout.TryGetValue(tile.Key,out pos)||!CaptureAdaptiveWallpaper(pos,tile.Value))continue;
                    ApplyWidgetTheme(tile.Key,tile.Value);changed=true;
                }
                if(changed)RefreshWidgetThemeReadouts();
            }finally{adaptiveWallpaperQuery=false;}
        };
        adaptiveWallpaperWatch.Start();
    }
    void StopAdaptiveWallpaperWatch(){
        if(adaptiveWallpaperWatch==null)return;
        adaptiveWallpaperWatch.Stop();adaptiveWallpaperWatch=null;
    }
    static BitmapSource MakeSoftWallpaper(BitmapSource input){
        double scale=Math.Min(1,112.0/Math.Max(input.PixelWidth,input.PixelHeight));
        BitmapSource reduced=scale<1?(BitmapSource)new TransformedBitmap(input,new ScaleTransform(scale,scale)):input;
        var src=new FormatConvertedBitmap(reduced,PixelFormats.Bgra32,null,0);
        int width=src.PixelWidth,height=src.PixelHeight,stride=width*4;
        var a=new byte[stride*height];var b=new byte[a.Length];src.CopyPixels(a,stride,0);
        const int radius=4;
        for(int pass=0;pass<2;pass++){
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)for(int c=0;c<4;c++){
                int sum=0;for(int d=-radius;d<=radius;d++)sum+=a[y*stride+Math.Max(0,Math.Min(width-1,x+d))*4+c];
                b[y*stride+x*4+c]=(byte)(sum/(2*radius+1));
            }
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)for(int c=0;c<4;c++){
                int sum=0;for(int d=-radius;d<=radius;d++)sum+=b[Math.Max(0,Math.Min(height-1,y+d))*stride+x*4+c];
                a[y*stride+x*4+c]=(byte)(sum/(2*radius+1));
            }
        }
        var result=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,a,stride);result.Freeze();return result;
    }
    static BitmapSource SoftWallpaper(bool tryActual){
        if(tryActual&&DateTime.UtcNow<nextGlassCheck&&(glassWallpaper!=null||glassDemo!=null))return glassWallpaper??glassDemo;
        if(tryActual)try{
            nextGlassCheck=DateTime.UtcNow.AddSeconds(2);
            string path=LocalWallpaperFile();
            if(!String.IsNullOrEmpty(path)&&File.Exists(path)){
                DateTime stamp=File.GetLastWriteTimeUtc(path);
                if(glassWallpaper==null || !String.Equals(path,glassPath,StringComparison.OrdinalIgnoreCase)||stamp!=glassStamp){
                    glassWallpaper=MakeSoftWallpaper(Still(path,112));glassPath=path;glassStamp=stamp;
                }
                return glassWallpaper;
            }
        }catch(Exception){}
        if(tryActual){glassWallpaper=null;glassPath=null;}
        if(glassDemo==null)glassDemo=MakeSoftWallpaper(NeutralWallpaperImage());return glassDemo;
    }
    static Rect GlassCrop(Rect region,Rect window,Size source){
        double ratio=Math.Max(region.Width/source.Width,region.Height/source.Height);
        double scaledW=source.Width*ratio,scaledH=source.Height*ratio;
        double left=(scaledW-region.Width)/2,top=(scaledH-region.Height)/2;
        double x=Bound((window.X-region.X+left)/scaledW,0,.99),y=Bound((window.Y-region.Y+top)/scaledH,0,.99);
        double width=Bound(window.Width/scaledW,.01,1-x),height=Bound(window.Height/scaledH,.01,1-y);
        return new Rect(x,y,width,height);
    }
    static Brush FrostedWallpaper(Placement draft,Window window){
        var source=SoftWallpaper(window!=null&&!IsDesignSelfTest);
        Rect crop;
        if(window!=null){
            var bounds=RealLayoutBounds();
            double width=Math.Max(window.MinWidth,double.IsNaN(window.Width)?window.ActualWidth:Math.Max(window.Width,window.ActualWidth));
            double height=Math.Max(window.MinHeight,double.IsNaN(window.Height)?window.ActualHeight:Math.Max(window.Height,window.ActualHeight));
            crop=GlassCrop(bounds,new Rect(draft.X,draft.Y,Math.Max(width,1),Math.Max(height,1)),new Size(source.PixelWidth,source.PixelHeight));
        }else crop=new Rect(.22,.2,.56,.58);
        var image=new ImageBrush(source){Viewbox=crop,ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Stretch=Stretch.Fill,Opacity=.38};
        var gloss=new LinearGradientBrush(ColorBrush("#AD425364").Color,ColorBrush("#E4192430").Color,69);
        var drawing=new DrawingGroup();using(var dc=drawing.Open()){
            var rect=new Rect(0,0,1,1);dc.DrawRectangle(image,null,rect);dc.DrawRectangle(gloss,null,rect);
        }
        return new DrawingBrush(drawing){Stretch=Stretch.Fill,Opacity=.18+.82*Bound(draft.MaterialOpacity,0,1)};
    }
    void RefreshFrostOnMove(string id,Window tile,Border frame,Placement model){
        if(IsDesignSelfTest)return;
        var rest=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(85)};
        rest.Tick+=(s,e)=>{
            rest.Stop();
            if(!tile.IsVisible||WidgetsSuppressed)return;
            if(UsesAdaptiveWallpaper(model)){
                if(CaptureAdaptiveWallpaper(model,tile)){ApplyWidgetTheme(id,tile);RefreshWidgetThemeReadouts();}
            }else if(model.Material=="Стекло"){StudioMaterial(frame,model,tile);ApplyCustomFrame(frame,model);}
        };
        Action queue=()=>{if(model.Material=="Стекло"||UsesAdaptiveWallpaper(model)){rest.Stop();rest.Start();}};
        tile.LocationChanged+=(s,e)=>queue();tile.SizeChanged+=(s,e)=>queue();
        tile.IsVisibleChanged+=(s,e)=>{if(tile.IsVisible)queue();};tile.Closed+=(s,e)=>rest.Stop();
    }
}