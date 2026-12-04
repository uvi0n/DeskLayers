using System;
using System.IO;
using System.Collections.Generic;
using System.Threading.Tasks;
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
    static BitmapSource engineAdaptiveStill;
    static AdaptiveImage engineAdaptiveImage;
    static AdaptiveDisplayImage[] adaptiveDisplays=new AdaptiveDisplayImage[0];
    static readonly Color NeutralAdaptive=Color.FromRgb(40,40,40);
    static readonly ConditionalWeakTable<Placement,BackdropPalette> backdropPalettes=new ConditionalWeakTable<Placement,BackdropPalette>();
    DispatcherTimer adaptiveWallpaperWatch;
    bool adaptiveWallpaperQuery;
    sealed class BackdropPalette {
        public AdaptiveImage Source;
        public Rect Crop,Screen;
        public int Position;
        public Color Solid;
        public double Opacity;
        public Color Top,Bottom,InkColor,AccentColor,EdgeColor;
        public SolidColorBrush Ink,Accent,Edge;
        public LinearGradientBrush Fill;
    }
    static bool UsesAdaptiveWallpaper(Placement pos){
        return pos!=null&&pos.Material=="Под обои";
    }
    static SolidColorBrush FrozenTone(Color value){var brush=new SolidColorBrush(value);brush.Freeze();return brush;}

    sealed class AdaptiveImage {
        readonly byte[] pixels;
        readonly int width,height;
        BitmapSource original;
        readonly Dictionary<int,AdaptiveImage> panelByRadius=new Dictionary<int,AdaptiveImage>();
        public AdaptiveImage PanelSource(int radius){
            AdaptiveImage softened;
            if(!panelByRadius.TryGetValue(radius,out softened)){
                softened=new AdaptiveImage(MakeSoftWallpaper(original,144,radius),OriginalWidth,OriginalHeight);
                panelByRadius.Add(radius,softened);
            }
            return softened;
        }
        public readonly int OriginalWidth,OriginalHeight;
        public AdaptiveImage(BitmapSource bitmap,int originalWidth,int originalHeight){
            double factor=Math.Min(1,144.0/Math.Max(bitmap.PixelWidth,bitmap.PixelHeight));
            if(factor<1)bitmap=new TransformedBitmap(bitmap,new ScaleTransform(factor,factor));
            original=bitmap; if(original.CanFreeze&&!original.IsFrozen)original.Freeze();
            var converted=new FormatConvertedBitmap(original,PixelFormats.Bgra32,null,0);
            width=converted.PixelWidth;height=converted.PixelHeight;
            OriginalWidth=originalWidth>0?originalWidth:width;OriginalHeight=originalHeight>0?originalHeight:height;
            pixels=new byte[width*height*4];converted.CopyPixels(pixels,width*4,0);
        }
        public Color At(double x,double y,Color solid){
            int ix=(int)Bound(x*width,0,width-1),iy=(int)Bound(y*height,0,height-1);
            int i=(iy*width+ix)*4;
            return WallpaperMix(solid,Color.FromRgb(pixels[i+2],pixels[i+1],pixels[i]),pixels[i+3]/255.0);
        }
    }
    sealed class AdaptiveDisplayImage {
        public DesktopWallpaperInstall.AdaptiveDisplay Display;
        public AdaptiveImage Image;
        public DateTime Stamp;
    }
    static AdaptiveDisplayImage[] AdaptiveDisplayImages(DesktopWallpaperInstall.AdaptiveDisplay[] displays,AdaptiveDisplayImage[] previous){
        var result=new List<AdaptiveDisplayImage>();
        var loaded=new Dictionary<string,AdaptiveDisplayImage>(StringComparer.OrdinalIgnoreCase);
        foreach(var display in displays){
            var entry=new AdaptiveDisplayImage{Display=display};
            string file=display.File;
            if(file!=null)try{
                if(DesktopWallpaperSource.NoReparsePoints(file)&&File.Exists(file)){
                    entry.Stamp=File.GetLastWriteTimeUtc(file);
                    AdaptiveDisplayImage old;
                    if(!loaded.TryGetValue(file,out old))old=previous.FirstOrDefault(e=>e.Image!=null&&e.Stamp==entry.Stamp&&
                        String.Equals(e.Display.File,file,StringComparison.OrdinalIgnoreCase));
                    if(old!=null)entry.Image=old.Image;
                    else{
                        int w,h;
                        var bitmap=DesktopWallpaperSource.ReadPreviewImage(file,144,out w,out h);
                        if(bitmap!=null)entry.Image=new AdaptiveImage(bitmap,w,h);
                    }
                    loaded[file]=entry;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}catch(NotSupportedException){}
            catch(ArgumentException){}catch(InvalidOperationException){}catch(System.Runtime.InteropServices.COMException){}
            result.Add(entry);
        }
        return result.ToArray();
    }
    static Rect AdaptiveWidgetPixels(Placement pos,Window window){
        if(window==null)return Rect.Empty;
        double width=double.IsNaN(window.Width)?window.ActualWidth:Math.Max(window.Width,window.ActualWidth);
        double height=double.IsNaN(window.Height)?window.ActualHeight:Math.Max(window.Height,window.ActualHeight);
        width=Math.Max(window.MinWidth,Math.Max(width,1));height=Math.Max(window.MinHeight,Math.Max(height,1));
        try{
            if(PresentationSource.FromVisual(window)!=null){
                var origin=window.PointToScreen(new Point(0,0));var corner=window.PointToScreen(new Point(width,height));
                return new Rect(origin,corner);
            }
        }catch(InvalidOperationException){}
        return new Rect(double.IsNaN(window.Left)?pos.X:window.Left,double.IsNaN(window.Top)?pos.Y:window.Top,width,height);
    }
    static AdaptiveDisplayImage AdaptiveDisplayFor(Rect bounds,AdaptiveDisplayImage[] displays){
        if(displays.Length==0)return null;
        if(bounds.IsEmpty)return displays.FirstOrDefault(d=>d.Display.Bounds.Contains(new Point(0,0)))??displays[0];
        AdaptiveDisplayImage best=null;
        double bestArea=-1,bestDist=Double.PositiveInfinity;
        double cx=bounds.X+bounds.Width/2,cy=bounds.Y+bounds.Height/2;
        foreach(var display in displays){
            var r=display.Display.Bounds;
            var overlap=Rect.Intersect(bounds,r);
            double area=overlap.IsEmpty?0:overlap.Width*overlap.Height;
            if(area<bestArea)continue;
            double x=cx-Bound(cx,r.Left,r.Right),y=cy-Bound(cy,r.Top,r.Bottom);
            double distance=x*x+y*y;
            if(area>bestArea||distance<bestDist){best=display;bestArea=area;bestDist=distance;}
        }
        return best;
    }
    static Color AdaptiveWallpaperPixel(AdaptiveImage image,Rect screen,Point pixel,int position,Color solid){
        if(image==null)return solid;
        double width=image.OriginalWidth,height=image.OriginalHeight;
        if(position==2)return image.At((pixel.X-screen.Left)/screen.Width,(pixel.Y-screen.Top)/screen.Height,solid); // stretch
        if(position==1){ // tile
            double x=(pixel.X-screen.Left)/width,y=(pixel.Y-screen.Top)/height;
            return image.At(x-Math.Floor(x),y-Math.Floor(y),solid);
        }
        double scale=position==0?1:position==3?Math.Min(screen.Width/width,screen.Height/height):
            Math.Max(screen.Width/width,screen.Height/height);
        double w=width*scale,h=height*scale;
        double nx=(pixel.X-screen.Left-(screen.Width-w)/2)/w,ny=(pixel.Y-screen.Top-(screen.Height-h)/2)/h;
        return nx<0||nx>1||ny<0||ny>1?solid:image.At(nx,ny,solid);
    }
    static Color AdaptiveAverage(IEnumerable<Color> samples,Color fallback){
        double r=0,g=0,b=0,total=0;
        foreach(var c in samples){
            double chroma=Math.Max(c.R,Math.Max(c.G,c.B))-Math.Min(c.R,Math.Min(c.G,c.B));
            double weight=1+chroma/170;
            r+=c.R*weight;g+=c.G*weight;b+=c.B*weight;total+=weight;
        }
        return total==0?fallback:Color.FromRgb((byte)(r/total),(byte)(g/total),(byte)(b/total));
    }
    sealed class PanelGlassScene {
        public AdaptiveImage Source;
        public Rect Screen,Area;
        public int Position,Blur;
        public Color Solid,Tone;
        public Brush Fill;
    }
    static readonly ConditionalWeakTable<Placement,PanelGlassScene> panelGlassScenes=new ConditionalWeakTable<Placement,PanelGlassScene>();
    static AdaptiveImage panelGlassPreviewImage;
    static readonly Brush[] panelGlassPreviewFills=new Brush[11];
    static Brush DesktopPanelGlassPreview(int blur){
        var cached=panelGlassPreviewFills[blur];
        if(cached!=null)return cached;
        if(panelGlassPreviewImage==null){
            var bitmap=NeutralWallpaperImage();
            panelGlassPreviewImage=new AdaptiveImage(bitmap,bitmap.PixelWidth,bitmap.PixelHeight);
        }
        var canvas=new Rect(0,0,800,450);
        return panelGlassPreviewFills[blur]=CreatePanelGlassBackdrop(panelGlassPreviewImage,canvas,new Rect(175,89,450,260),4,NeutralAdaptive,blur).Item1;
    }
    static Tuple<Brush,Color> CreatePanelGlassBackdrop(AdaptiveImage input,Rect screen,Rect area,int position,Color solid,int blur=2){
        if(blur==0)return Tuple.Create((Brush)Brushes.Transparent,solid);
        if(input==null||screen.IsEmpty||area.IsEmpty||screen.Width<=0||screen.Height<=0)
            return Tuple.Create((Brush)FrozenTone(solid),solid);
        var source=input.PanelSource(blur);
        // Sample a small, pre-blurred wallpaper texture, in physical desktop pixels.
        int w=(int)Bound(Math.Round(area.Width/8),8,112),h=(int)Bound(Math.Round(area.Height/8),8,72);
        var pixels=new byte[w*h*4];int r=0,g=0,b=0;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            var at=new Point(area.Left+area.Width*(x+.5)/w,area.Top+area.Height*(y+.5)/h);
            var col=AdaptiveWallpaperPixel(source,screen,at,position,solid);
            int i=(y*w+x)*4;pixels[i]=col.B;pixels[i+1]=col.G;pixels[i+2]=col.R;pixels[i+3]=255;
            r+=col.R;g+=col.G;b+=col.B;
        }
        var bitmap=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);bitmap.Freeze();
        var brush=new ImageBrush(bitmap){Stretch=Stretch.Fill};brush.Freeze();
        return Tuple.Create((Brush)brush,Color.FromRgb((byte)(r/(w*h)),(byte)(g/(w*h)),(byte)(b/(w*h))));
    }
    static PanelGlassScene DesktopPanelBackdrop(Placement pos,Window window){
        var area=AdaptiveWidgetPixels(pos,window);
        var selected=AdaptiveDisplayFor(area,adaptiveDisplays);
        var screen=selected==null?RealLayoutBounds():selected.Display.Bounds;
        int position=engineAdaptiveImage!=null||selected==null?4:selected.Display.Position;
        if(position==5&&selected!=null)foreach(var display in adaptiveDisplays)screen.Union(display.Display.Bounds);
        var solid=selected==null?NeutralAdaptive:selected.Display.Solid;
        var source=IsDesignSelfTest||IsDesignPreview?null:engineAdaptiveImage??(selected==null?null:selected.Image);
        int blur=PanelGlassBlurPercent(pos)/10;
        PanelGlassScene existing;
        if(panelGlassScenes.TryGetValue(pos,out existing)&&ReferenceEquals(existing.Source,source)&&
            existing.Screen==screen&&existing.Area==area&&existing.Position==position&&existing.Blur==blur&&existing.Solid==solid)return existing;
        var sample=CreatePanelGlassBackdrop(source,screen,area,position,solid,blur);
        var next=new PanelGlassScene{Source=source,Screen=screen,Area=area,Position=position,Blur=blur,Solid=solid,Tone=sample.Item2,Fill=sample.Item1};
        panelGlassScenes.Remove(pos);panelGlassScenes.Add(pos,next);return next;
    }
    static Color[] AdaptiveSamples(AdaptiveImage image,Rect screen,Rect area,int position,Color solid){
        const int steps=8;
        var samples=new Color[steps*steps];
        for(int y=0;y<steps;y++)for(int x=0;x<steps;x++){
            var point=new Point(area.Left+area.Width*(x+.5)/steps,area.Top+area.Height*(y+.5)/steps);
            samples[y*steps+x]=AdaptiveWallpaperPixel(image,screen,point,position,solid);
        }
        return samples;
    }
    static double WorstWallpaperContrast(Color ink,Color[] background){
        return background.Min(color=>WidgetColorContrast(ink,color));
    }
    static Color ContrastingWallpaperTone(Color start,Color[] background,Color safe){
        for(int i=0;i<16;i++){
            var mixed=WallpaperMix(start,safe,i/16.0);
            if(WorstWallpaperContrast(mixed,background)>=4.5)return mixed;
        }
        return safe;
    }
    static Color[] WallpaperContrastSurfaces(Color[] scene,Color top,Color bottom,double layer){
        var colors=new Color[scene.Length*2+2];
        colors[0]=layer==0?scene[0]:top;colors[1]=layer==0?scene[scene.Length-1]:bottom;
        for(int i=0;i<scene.Length;i++){
            colors[2+i*2]=WallpaperMix(scene[i],top,layer);
            colors[3+i*2]=WallpaperMix(scene[i],bottom,layer);
        }
        return colors;
    }
    static BackdropPalette BuildBackdropPalette(Color source,Color nearby,double opacity){
        return BuildBackdropPalette(source,nearby,opacity,new[]{source,nearby});
    }
    static BackdropPalette BuildBackdropPalette(Color source,Color nearby,double opacity,Color[] scene){
        // Evaluate both gradient ends over every local sample, not merely two
        // averages. This avoids assigning a pleasant but unreadable accent.
        bool light=WidgetColorLuma(source)>.37;
        Color top=WallpaperMix(source,light?Colors.White:Color.FromRgb(11,15,22),light?.71:.69);
        Color bottom=WallpaperMix(nearby,light?Color.FromRgb(233,239,247):Color.FromRgb(10,14,23),.77);
        double layer=opacity<=.001?0:.76+.24*Bound(opacity,0,1);
        Color[] surfaces=WallpaperContrastSurfaces(scene,top,bottom,layer);
        Color safe=WorstWallpaperContrast(Colors.White,surfaces)>WorstWallpaperContrast(Colors.Black,surfaces)?Colors.White:Colors.Black;
        if(layer>0&&WorstWallpaperContrast(safe,surfaces)<4.5){
            // Preserve explicit zero, but bring up an enabled material just
            // enough to be legible on exceptionally uneven wallpaper.
            layer=Math.Min(1,layer+.14);
            surfaces=WallpaperContrastSurfaces(scene,top,bottom,layer);
            safe=WorstWallpaperContrast(Colors.White,surfaces)>WorstWallpaperContrast(Colors.Black,surfaces)?Colors.White:Colors.Black;
        }
        Color ink=ContrastingWallpaperTone(WallpaperMix(source,safe,.92),surfaces,safe);
        Color accent=ContrastingWallpaperTone(WallpaperMix(source,nearby,.30),surfaces,safe);
        Color edge=WallpaperMix(top,accent,light?.23:.38);
        var fill=new LinearGradientBrush(top,bottom,64){Opacity=layer};fill.Freeze();
        return new BackdropPalette{Top=top,Bottom=bottom,InkColor=ink,AccentColor=accent,EdgeColor=edge,
            Ink=FrozenTone(ink),Accent=FrozenTone(accent),Edge=FrozenTone(edge),Fill=fill};
    }
    // Returns whether the rendered palette changed. Call on the UI dispatcher.
    static bool CaptureAdaptiveWallpaper(Placement pos,Window window){
        if(!UsesAdaptiveWallpaper(pos))return false;
        Rect widget=AdaptiveWidgetPixels(pos,window);
        var selected=AdaptiveDisplayFor(widget,adaptiveDisplays);
        bool artificial=IsDesignSelfTest||IsDesignPreview;
        var image=artificial?null:engineAdaptiveImage??(selected==null?null:selected.Image);
        var screen=selected==null?RealLayoutBounds():selected.Display.Bounds;
        int position=engineAdaptiveImage!=null||selected==null?4:selected.Display.Position;
        var solid=selected==null||artificial?NeutralAdaptive:selected.Display.Solid;
        if(position==5&&adaptiveDisplays.Length>0){
            screen=adaptiveDisplays[0].Display.Bounds;
            foreach(var d in adaptiveDisplays)screen.Union(d.Display.Bounds);
        }
        var crop=widget.IsEmpty?new Rect(screen.Left+screen.Width*.2,screen.Top+screen.Height*.15,screen.Width*.6,screen.Height*.7):
            Rect.Intersect(screen,widget);
        if(crop.IsEmpty||crop.Width<1||crop.Height<1)crop=new Rect(screen.Left+screen.Width*.45,screen.Top+screen.Height*.45,
            screen.Width*.10,screen.Height*.10);
        BackdropPalette previous;
        backdropPalettes.TryGetValue(pos,out previous);
        if(previous!=null&&ReferenceEquals(previous.Source,image)&&previous.Crop==crop&&previous.Screen==screen&&
           previous.Position==position&&previous.Solid==solid&&previous.Opacity==pos.MaterialOpacity)return false;
        var scene=AdaptiveSamples(image,screen,crop,position,solid);
        Color main=AdaptiveAverage(scene,solid), nearby=AdaptiveAverage(scene.Skip(scene.Length/2),main);
        var palette=BuildBackdropPalette(main,nearby,pos.MaterialOpacity,scene);
        palette.Source=image;palette.Crop=crop;palette.Screen=screen;palette.Position=position;palette.Solid=solid;
        palette.Opacity=pos.MaterialOpacity;
        bool changed=previous==null||previous.Top!=palette.Top||previous.Bottom!=palette.Bottom||
            previous.InkColor!=palette.InkColor||previous.AccentColor!=palette.AccentColor||
            previous.EdgeColor!=palette.EdgeColor||previous.Fill.Opacity!=palette.Fill.Opacity;
        backdropPalettes.Remove(pos);backdropPalettes.Add(pos,palette);return changed;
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

    void CheckAdaptiveWallpaperGeometry(){
        byte[] pixels={0,0,255,255, 255,0,0,255, 0,0,255,255, 255,0,0,255};
        var swatch=new AdaptiveImage(BitmapSource.Create(2,2,96,96,PixelFormats.Bgra32,null,pixels,8),200,200);
        var left=new Rect(-450,105,400,220);var right=new Rect(-50,105,800,400);
        var displays=new[]{
            new AdaptiveDisplayImage{Display=new DesktopWallpaperInstall.AdaptiveDisplay(left,null,4,NeutralAdaptive),Image=swatch},
            new AdaptiveDisplayImage{Display=new DesktopWallpaperInstall.AdaptiveDisplay(right,null,4,NeutralAdaptive)}
        };
        var chosen=AdaptiveDisplayFor(new Rect(-90,155,140,75),displays);
        CheckStudio(chosen.Display.Bounds==right,"Adaptive wallpaper follows the monitor occupying most of a widget");
        var warm=AdaptiveSamples(swatch,left,new Rect(-420,170,75,60),4,NeutralAdaptive);
        var cool=AdaptiveSamples(swatch,left,new Rect(-164,170,75,60),4,NeutralAdaptive);
        var bar=AdaptiveWallpaperPixel(swatch,right,new Point(-48,180),3,NeutralAdaptive);
        CheckStudio(warm.All(c=>c==Colors.Red)&&cool.All(c=>c==Colors.Blue)&&bar==NeutralAdaptive,
            "Adaptive crop uses local wallpaper pixels and real desktop color in fit letterboxing");
        var mixed=new[]{Colors.Black,Colors.White,Colors.Orange,Colors.Navy};
        var average=AdaptiveAverage(mixed,NeutralAdaptive);
        var palette=BuildBackdropPalette(average,average,.35,mixed);
        var visible=WallpaperContrastSurfaces(mixed,palette.Top,palette.Bottom,palette.Fill.Opacity);
        CheckStudio(WorstWallpaperContrast(palette.InkColor,visible)>=4.5&&WorstWallpaperContrast(palette.AccentColor,visible)>=4.5,
            "Adaptive text contrasts with mixed bright and dark sampled areas");
        CheckStudio(BuildBackdropPalette(average,average,0,mixed).Fill.Opacity==0&&
            AdaptiveSamples(null,right,right,4,NeutralAdaptive).All(c=>c.R==c.G&&c.G==c.B),
            "Adaptive wallpaper keeps explicit transparency and has an achromatic no-image fallback");
    }

    void SaveAdaptiveWallpaperFixture(string path){
        const int width=1080,height=560;
        var wallpaper=new DrawingVisual();
        using(var dc=wallpaper.RenderOpen()){
            dc.DrawRectangle(new LinearGradientBrush(new GradientStopCollection{
                new GradientStop(Color.FromRgb(255,230,191),0),new GradientStop(Color.FromRgb(200,143,147),.43),
                new GradientStop(Color.FromRgb(52,65,112),.67),new GradientStop(Color.FromRgb(22,35,60),1)
            },new Point(0,.27),new Point(1,.70)),null,new Rect(0,0,width,height));
            dc.DrawEllipse(FrozenTone(Color.FromRgb(255,214,158)),null,new Point(240,265),56,56);
            dc.DrawGeometry(FrozenTone(Color.FromRgb(116,109,141)),null,Geometry.Parse("M0,420 L120,356 248,395 378,301 512,397 685,297 788,375 941,256 1080,379 V560 H0 Z"));
            dc.DrawGeometry(FrozenTone(Color.FromRgb(37,53,79)),null,Geometry.Parse("M0,461 L123,437 292,462 436,393 614,448 726,400 861,435 991,340 1080,389 V560 H0 Z"));
            dc.DrawGeometry(FrozenTone(Color.FromRgb(21,37,59)),null,Geometry.Parse("M0,502 L182,470 308,503 497,457 656,486 818,456 943,485 1080,422 V560 H0 Z"));
        }
        var scene=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        scene.Render(wallpaper);scene.Freeze();
        var image=new AdaptiveImage(scene,width,height);
        var screen=new Rect(0,0,width,height);
        var comps=new[]{new Rect(110,98,265,118),new Rect(715,152,265,118)};
        var final=new DrawingVisual();
        using(var dc=final.RenderOpen()){
            dc.DrawImage(scene,screen);
            for(int i=0;i<comps.Length;i++){
                var area=comps[i];var samples=AdaptiveSamples(image,screen,area,4,NeutralAdaptive);
                Color main=AdaptiveAverage(samples,NeutralAdaptive),nearby=AdaptiveAverage(samples.Skip(samples.Length/2),main);
                var palette=BuildBackdropPalette(main,nearby,.46,samples);
                var draft=new Placement{Material="Под обои",MaterialOpacity=.46};
                palette.Opacity=draft.MaterialOpacity;backdropPalettes.Add(draft,palette);
                var ink=ThemeWidgetInk(draft);var accent=ThemeWidgetAccent(draft);
                dc.DrawRoundedRectangle(AdaptiveWallpaperFill(draft,null),new Pen(AdaptiveWallpaperOutline(draft),1),area,18,18);
                var culture=System.Globalization.CultureInfo.InvariantCulture;
                dc.DrawText(new FormattedText("19:45",culture,FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal),46,ink,1),
                    new Point(area.X+20,area.Y+12));
                dc.DrawText(new FormattedText(i==0?"СВЕТЛЫЙ УЧАСТОК":"ТЁМНЫЙ УЧАСТОК",culture,FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"),12,accent,1),new Point(area.X+22,area.Y+84));
                dc.DrawEllipse(accent,null,new Point(area.Right-24,area.Top+25),4,4);
            }
            dc.DrawText(new FormattedText("SLOT   /   ПОД ОБОИ",System.Globalization.CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                new Typeface("Segoe UI"),15,Brushes.White,1),new Point(30,515));
        }
        var output=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
        output.Render(final);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(output));
        using(var stream=File.Create(path))encoder.Save(stream);
    }
    void StartAdaptiveWallpaperWatch(){
        if(IsDesignPreview||IsDesignSelfTest||adaptiveWallpaperWatch!=null)return;
        adaptiveWallpaperWatch=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
        adaptiveWallpaperWatch.Tick+=async (s,e)=>{
            adaptiveWallpaperWatch.Interval=TimeSpan.FromSeconds(7);
            if(adaptiveWallpaperQuery||quitting||WidgetsSuppressed||
                !tiles.Any(w=>w.Value.IsVisible&&(UsesAdaptiveWallpaper(p.Layout[w.Key])||UsesDesktopPanelGlass(w.Key,p.Layout[w.Key]))))return;
            adaptiveWallpaperQuery=true;
            try{
                var engine=DesktopWallpaperSource.TryGetBackdropAsync();
                var displays=await DesktopWallpaperInstall.ReadAdaptiveDisplaysAsync();
                if(quitting||WidgetsSuppressed)return;
                var backdrop=await engine;
                if(quitting||WidgetsSuppressed)return;
                var still=backdrop==null?null:backdrop.Preview;
                var previous=adaptiveDisplays;
                var changedStill=!ReferenceEquals(still,engineAdaptiveStill);
                var loaded=await Task.Run(()=>AdaptiveDisplayImages(displays,previous));
                if(quitting||WidgetsSuppressed)return;
                adaptiveDisplays=loaded;
                if(changedStill){
                    engineAdaptiveStill=still;engineAdaptiveImage=still==null?null:new AdaptiveImage(still,0,0);
                }
                bool changed=false;
                foreach(var tile in tiles.ToArray()){
                    Placement pos;
                    if(!tile.Value.IsVisible||!p.Layout.TryGetValue(tile.Key,out pos))continue;
                    if(UsesDesktopPanelGlass(tile.Key,pos)){
                        PanelGlassScene old;
                        panelGlassScenes.TryGetValue(pos,out old);
                        if(!ReferenceEquals(old,DesktopPanelBackdrop(pos,tile.Value)))ApplyWidgetTheme(tile.Key,tile.Value);
                        continue;
                    }
                    if(!CaptureAdaptiveWallpaper(pos,tile.Value))continue;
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
    static BitmapSource MakeSoftWallpaper(BitmapSource input,int maxPixels=112,int radius=4){
        double scale=Math.Min(1,(double)maxPixels/Math.Max(input.PixelWidth,input.PixelHeight));
        BitmapSource reduced=scale<1?(BitmapSource)new TransformedBitmap(input,new ScaleTransform(scale,scale)):input;
        var src=new FormatConvertedBitmap(reduced,PixelFormats.Bgra32,null,0);
        int width=src.PixelWidth,height=src.PixelHeight,stride=width*4;
        var a=new byte[stride*height];src.CopyPixels(a,stride,0);
        BlurWallpaperPixels(a,width,height,radius);
        var result=BitmapSource.Create(width,height,96,96,PixelFormats.Bgra32,null,a,stride);result.Freeze();return result;
    }
    static void BlurWallpaperPixels(byte[] a,int width,int height,int radius){
        if(radius<=0)return;
        int stride=width*4,divisor=radius*2+1;
        var b=new byte[a.Length];var columnSums=new int[stride];
        // Sliding sums preserve edge clamping and the exact truncation after every
        // axis. The work no longer scales with radius for each output pixel.
        for(int pass=0;pass<2;pass++){
            for(int y=0;y<height;y++){
                int row=y*stride;
                int s0=(radius+1)*a[row],s1=(radius+1)*a[row+1],s2=(radius+1)*a[row+2],s3=(radius+1)*a[row+3];
                for(int d=1;d<=radius;d++){
                    int i=row+Math.Min(width-1,d)*4;
                    s0+=a[i];s1+=a[i+1];s2+=a[i+2];s3+=a[i+3];
                }
                for(int x=0;x<width;x++){
                    int i=row+x*4;
                    b[i]=(byte)(s0/divisor);b[i+1]=(byte)(s1/divisor);b[i+2]=(byte)(s2/divisor);b[i+3]=(byte)(s3/divisor);
                    int exit=row+Math.Max(0,x-radius)*4,enter=row+Math.Min(width-1,x+radius+1)*4;
                    s0+=a[enter]-a[exit];s1+=a[enter+1]-a[exit+1];s2+=a[enter+2]-a[exit+2];s3+=a[enter+3]-a[exit+3];
                }
            }
            for(int i=0;i<stride;i++)columnSums[i]=(radius+1)*b[i];
            for(int d=1;d<=radius;d++){
                int row=Math.Min(height-1,d)*stride;
                for(int i=0;i<stride;i++)columnSums[i]+=b[row+i];
            }
            for(int y=0;y<height;y++){
                int row=y*stride,exit=Math.Max(0,y-radius)*stride,enter=Math.Min(height-1,y+radius+1)*stride;
                for(int i=0;i<stride;i++){
                    int sum=columnSums[i];a[row+i]=(byte)(sum/divisor);
                    columnSums[i]=sum+b[enter+i]-b[exit+i];
                }
            }
        }
    }
    static void ReferenceWallpaperBlur(byte[] a,int width,int height,int radius){
        int stride=width*4;var b=new byte[a.Length];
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
    }
    static string CheckWallpaperBlurPerformance(){
        var rng=new Random(3107);
        foreach(var shape in new[]{new Size(1,1),new Size(1,37),new Size(56,1),new Size(19,5),new Size(144,81),new Size(82,144)}){
            int w=(int)shape.Width,h=(int)shape.Height;
            for(int radius=0;radius<=10;radius++){
                var pixels=new byte[w*h*4];rng.NextBytes(pixels);var expected=(byte[])pixels.Clone();
                ReferenceWallpaperBlur(expected,w,h,radius);BlurWallpaperPixels(pixels,w,h,radius);
                CheckStudio(expected.SequenceEqual(pixels),"Blur is bit-for-bit unchanged at every radius and in one-pixel and narrow images");
            }
        }
        var warm=new byte[144*81*4];rng.NextBytes(warm);
        Func<Action<byte[],int,int,int>,double> bench=work=>{
            var buffer=new byte[warm.Length];
            work(buffer,144,81,4);
            var results=new double[3];
            for(int trial=0;trial<results.Length;trial++){
                var watch=System.Diagnostics.Stopwatch.StartNew();
                for(int run=0;run<16;run++){
                    Buffer.BlockCopy(warm,0,buffer,0,warm.Length);
                    work(buffer,144,81,run%2==0?4:10);
                }
                results[trial]=watch.Elapsed.TotalMilliseconds/16;
            }
            Array.Sort(results);return results[1];
        };
        double old=bench(ReferenceWallpaperBlur), optimized=bench(BlurWallpaperPixels);
        var staticBrush=DesktopPanelGlassPreview(4);
        CheckStudio(staticBrush.IsFrozen&&ReferenceEquals(staticBrush,DesktopPanelGlassPreview(4))&&
            !ReferenceEquals(staticBrush,DesktopPanelGlassPreview(10)),"Glass editor caches immutable previews independently for each radius");
        return String.Format(System.Globalization.CultureInfo.InvariantCulture,
            "PASS glass blur pixel equivalence, preview cache; 144x81 mix radius 4/10: {0:0.000} ms -> {1:0.000} ms per image",old,optimized);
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
    static Brush GlassWallpaperBrush(Placement draft,Window window,double opacity){
        var source=SoftWallpaper(window!=null&&!IsDesignSelfTest);
        Rect crop;
        if(window!=null){
            var bounds=RealLayoutBounds();
            double width=Math.Max(window.MinWidth,double.IsNaN(window.Width)?window.ActualWidth:Math.Max(window.Width,window.ActualWidth));
            double height=Math.Max(window.MinHeight,double.IsNaN(window.Height)?window.ActualHeight:Math.Max(window.Height,window.ActualHeight));
            crop=GlassCrop(bounds,new Rect(draft.X,draft.Y,Math.Max(width,1),Math.Max(height,1)),new Size(source.PixelWidth,source.PixelHeight));
        }else crop=new Rect(.22,.2,.56,.58);
        return new ImageBrush(source){Viewbox=crop,ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Stretch=Stretch.Fill,Opacity=opacity};
    }
    static Brush FrostedWallpaper(Placement draft,Window window){
        var image=GlassWallpaperBrush(draft,window,.38);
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
            }else if(model.Material=="Стекло"){
                if(!UsesDesktopPanelGlass(id,model))StudioMaterial(frame,model,tile);
                ApplyCustomFrame(frame,model);ApplyCanvasDecorationFrame(WidgetKind(id),frame,model,tile);
                if(WidgetKind(id)==CanvasPanelId)InvalidateZonePanel(tile);
            }
        };
        Action queue=()=>{if(model.Material=="Стекло"||UsesAdaptiveWallpaper(model)){rest.Stop();rest.Start();}};
        tile.LocationChanged+=(s,e)=>queue();tile.SizeChanged+=(s,e)=>queue();
        tile.IsVisibleChanged+=(s,e)=>{if(tile.IsVisible)queue();};tile.Closed+=(s,e)=>rest.Stop();
    }
}