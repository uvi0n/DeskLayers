using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

public partial class Desk {
    Border musicLight;
    Brush musicBase, musicCombined;
    static readonly Color DefaultHaloColor=Color.FromRgb(64,124,111);
    static readonly Color DefaultHaloEdge=Color.FromRgb(54,85,125);
    struct HaloPalette {
        public readonly Color Main,Edge;
        public HaloPalette(Color main,Color edge){Main=main;Edge=edge;}
    }
    sealed class LiveHalo {
        public readonly RadialGradientBrush Main=MakeHaloBrush(new Point(.20,.24),.83,.98);
        public readonly RadialGradientBrush Edge=MakeHaloBrush(new Point(.83,.78),.72,.84);
    }
    LiveHalo musicHalo;
    bool visualAnimated,hasAmbientColor,missingHaloSourceExpired,brightHaloAnimated,displayedBrightHalo;
    double previousLightStrength;
    HaloPalette displayedHalo,sampledHalo=new HaloPalette(DefaultHaloColor,DefaultHaloEdge);
    BitmapSource seenCover;
    DispatcherTimer deferMissingHalo;

    const string CoverPaletteFlag="music-cover-palette";
    BitmapSource currentPaletteArt;
    Color? currentPaletteColor;
    DispatcherTimer coverPaletteSettle;
    readonly CoverCardTint primaryCoverCardTint=new CoverCardTint();
    Brush primaryAlbumFill;
    bool mainHadCoverPalette;
    static bool UsesCoverPalette(Placement pos){
        bool enabled;
        return pos!=null&&pos.Look!=null&&pos.Look.Parts!=null&&pos.Look.Parts.TryGetValue(CoverPaletteFlag,out enabled)&&enabled;
    }
    static bool CoverPaletteMayTint(Placement pos,string theme){
        return UsesCoverPalette(pos)&&WidgetThemeBackgroundActive(pos)&&theme!="Pixel Arcade"&&WidgetColor(pos,"background")==null;
    }
    static Color CoverBaseColor(Color original,Color cover){
        return HaloMix(original,cover,.25);
    }
    static Color CoverAccentColor(Color cover,Color original,Color contrastAgainst){
        return ReadableWidgetTone(HaloMix(cover,original,.22),contrastAgainst);
    }
    Brush ResolveCoverInk(Placement pos,string theme,Brush fallback,bool accent){
        var ink=fallback as SolidColorBrush;
        if(!UsesCoverPalette(pos)||ink==null)return fallback;
        var selected=currentPaletteColor??(art==null?(Color?)null:PreviewAlbumColor(art));
        if(!selected.HasValue)return fallback;
        var source=selected.Value;
        Color bg;
        if(CoverPaletteMayTint(pos,theme))bg=CoverBaseColor(ColorBrush(Palette(theme).WidgetTop).Color,source);
        else if(pos.Material=="Сплошной цвет")bg=ColorBrush(WidgetColor(pos,"background")??"#222931").Color;
        else if(pos.Material=="Стекло"||pos.Material=="Пиксель")bg=ColorBrush("#253345").Color;
        else if(WidgetThemeBackgroundActive(pos))bg=ColorBrush(WidgetColor(pos,"background")??Palette(theme).WidgetTop).Color;
        else return accent?new SolidColorBrush(HaloMix(ink.Color,source,.28)):fallback; // Keep main ink and transparency intact.
        var color=accent?CoverAccentColor(source,ink.Color,bg):ReadableWidgetTone(ink.Color,bg);
        return new SolidColorBrush(color);
    }
    sealed class CoverCardTint {
        readonly SolidColorBrush brush=new SolidColorBrush();
        Color? target;
        internal Brush Resolve(Placement pos,string theme,Brush background,Color? cover,bool animate){
            if(!cover.HasValue||!CoverPaletteMayTint(pos,theme)){Reset();return background;}
            var fill=background as SolidColorBrush;
            if(fill==null){Reset();return background;}
            var next=CoverBaseColor(fill.Color,cover.Value);
            brush.Opacity=fill.Opacity;
            if(target==next)return brush;
            var old=brush.Color;bool had=target.HasValue;target=next;
            brush.BeginAnimation(SolidColorBrush.ColorProperty,null);brush.Color=next;
            if(had&&animate&&old!=next)brush.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(old,next,TimeSpan.FromMilliseconds(240)){FillBehavior=FillBehavior.Stop},HandoffBehavior.SnapshotAndReplace);
            return brush;
        }
        void Reset(){
            if(!target.HasValue)return;
            brush.BeginAnimation(SolidColorBrush.ColorProperty,null);target=null;
        }
    }
    bool CoverLookCanAnimate(Window window){
        return !IsDesignSelfTest&&p.StudioMotion&&SystemParameters.ClientAreaAnimation&&!WidgetsSuppressed&&window!=null&&window.IsVisible;
    }
    void StopCoverPaletteSettle(){if(coverPaletteSettle!=null)coverPaletteSettle.Stop();}
    void WaitForCoverPalette(){
        if(IsDesignSelfTest)return;
        if(coverPaletteSettle==null){
            coverPaletteSettle=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(900)};
            coverPaletteSettle.Tick+=(s,e)=>{coverPaletteSettle.Stop();RefreshMusicScenery(true);};
        }
        if(!coverPaletteSettle.IsEnabled)coverPaletteSettle.Start();
    }
    bool RefreshCoverPaletteSource(bool missingExpired){
        if(!UsesCoverPalette(p.Layout["music"])&&!replicaMusic.Values.Any(view=>UsesCoverPalette(view.Pos))){
            StopCoverPaletteSettle();currentPaletteArt=null;currentPaletteColor=null;return false;
        }
        if(art==null&&currentPaletteArt!=null&&presentedMedia!=null&&!missingExpired&&!IsDesignSelfTest&&!WidgetsSuppressed){
            WaitForCoverPalette();return false;
        }
        StopCoverPaletteSettle();
        if(Object.ReferenceEquals(art,currentPaletteArt))return false;
        currentPaletteArt=art;
        currentPaletteColor=art==null?(Color?)null:VisualTone(art,new Rect(0,0,1,1),Colors.SlateGray);
        return true;
    }
    void RefreshMainCoverAppearance(Placement pos,Window window,bool themeChanged){
        bool wanted=UsesCoverPalette(pos);
        bool applied=wanted&&currentPaletteColor.HasValue;
        var next=primaryCoverCardTint.Resolve(pos,WidgetTheme(pos),musicBase,wanted?currentPaletteColor:null,CoverLookCanAnimate(window));
        if(!ReferenceEquals(next,primaryAlbumFill)){primaryAlbumFill=next;musicCombined=null;}
        if(window!=null&&title!=null&&(applied||mainHadCoverPalette)&&
            (themeChanged||applied!=mainHadCoverPalette)){
            // Repaint roles, not the widget tree. Explicit role/unified colors still win.
            var ink=WidgetBrush(pos,"text",ThemeWidgetInk(pos));var accent=ThemeWidgetAccent(pos);
            ApplySpecificLook("music",window,musicLight,pos,ink,accent);
            if(liveWave!=null)liveWave.SetLook(pos,ink,accent);
            foreach(var hud in DraftPreviewNodes(musicLight).OfType<TriptychHud>())hud.UpdateInk(ink,accent);
        }
        mainHadCoverPalette=applied;
    }
    void CheckCoverPaletteMode(){
        var fixture=new Placement();
        CheckStudio(!UsesCoverPalette(fixture),"Cover styling is opt-in");
        fixture.Look.Parts[CoverPaletteFlag]=true;
        var restored=json.Deserialize<Placement>(json.Serialize(fixture.Draft()));
        CheckStudio(UsesCoverPalette(restored)&&CoverPaletteMayTint(restored,"Sage"),"Music cover mode survives saving and duplication");
        var a=Color.FromRgb(204,45,33);var b=Color.FromRgb(23,87,222);
        var baseColor=Color.FromRgb(26,35,47);var tint=new CoverCardTint();
        var original=new SolidColorBrush(baseColor);
        var red=(SolidColorBrush)tint.Resolve(fixture,"Sage",original,a,false);
        var old=red.Color;
        var blue=(SolidColorBrush)tint.Resolve(fixture,"Sage",original,b,true);
        CheckStudio(ReferenceEquals(red,blue)&&old!=CoverBaseColor(baseColor,b)&&blue.HasAnimatedProperties&&
            WidgetColorContrast(CoverAccentColor(b,Colors.White,CoverBaseColor(baseColor,b)),CoverBaseColor(baseColor,b))>=4.5,
            "Track colors transition without replacing the brush, and accent contrast stays readable");
        fixture.Look.Colors["background"]="#123456";
        CheckStudio(ReferenceEquals(tint.Resolve(fixture,"Sage",original,b,false),original),"Manual background keeps priority");
        fixture.Look.Colors.Remove("background");fixture.Material="Прозрачно";
        CheckStudio(ReferenceEquals(tint.Resolve(fixture,"Sage",Brushes.Transparent,b,false),Brushes.Transparent),"Cover mode preserves transparent material");
        fixture.Material=null;fixture.Look.Colors["unified-ink"]="#ABCDEF";
        var saved=currentPaletteColor;currentPaletteColor=b;
        try{
            CheckStudio(((SolidColorBrush)ThemeWidgetAccent(fixture)).Color==ColorBrush("#ABCDEF").Color,"Custom text and accent overrides keep priority");
        }finally{currentPaletteColor=saved;}
    }
    BitmapSource previewPaletteArt;
    Color cachedPreviewPalette;
    Color PreviewAlbumColor(BitmapSource image){
        if(ReferenceEquals(image,currentPaletteArt)&&currentPaletteColor.HasValue)return currentPaletteColor.Value;
        if(!ReferenceEquals(image,previewPaletteArt)){previewPaletteArt=image;cachedPreviewPalette=VisualTone(image,new Rect(0,0,1,1),Colors.SlateGray);}
        return cachedPreviewPalette;
    }

    static BitmapSource AlbumPaletteProofArtwork(bool warm){
        var visual=new DrawingVisual();
        Color start=warm?Color.FromRgb(251,119,82):Color.FromRgb(47,113,225);
        Color end=warm?Color.FromRgb(125,40,82):Color.FromRgb(32,42,106);
        using(var dc=visual.RenderOpen()){
            dc.DrawRectangle(new LinearGradientBrush(start,end,53),null,new Rect(0,0,96,96));
            var shape=new SolidColorBrush(Color.FromArgb(190,245,242,219));
            dc.DrawEllipse(shape,null,new Point(63,28),12,12);
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(155,20,19,37)),null,Geometry.Parse("M0,70 L27,39 54,65 73,47 96,69 96,96 0,96 Z"));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(180,21,24,46)),null,Geometry.Parse("M0,83 L32,65 52,80 72,69 96,81 96,96 0,96 Z"));
        }
        var bitmap=new RenderTargetBitmap(96,96,96,96,PixelFormats.Pbgra32);bitmap.Render(visual);bitmap.Freeze();return bitmap;
    }
    void SaveAlbumPaletteProof(string path){
        var oldArt=art;var oldTitle=status;var oldArtist=performer;var oldTone=currentPaletteColor;
        try{
            currentPaletteColor=null;status="Night Drive";performer="Slot Sessions";
            var root=new StackPanel{Background=ColorBrush("#11161F"),Width=1032,Height=348};
            var title=Caption("Цвет по обложке",26,ColorBrush("#F1F5F9"),true);title.Margin=new Thickness(25,21,0,4);root.Children.Add(title);
            var subtitle=Caption("Предпросмотр плеера Slot",13,ColorBrush("#AAB9C9"),false);subtitle.Margin=new Thickness(25,0,0,19);root.Children.Add(subtitle);
            var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(18,0,12,0)};root.Children.Add(row);
            var settings=new Placement{Theme="Midnight",StudioMusicArt=false,StudioMusicGlow=false,StudioLyrics=false,Art=true,Title=true,Artist=true,TrackBar=true,Volume=false,Controls=true,Player=false};
            Brush first=null,second=null,third=null;
            for(int i=0;i<3;i++){
                art=AlbumPaletteProofArtwork(i!=2);
                settings.Look.Parts[CoverPaletteFlag]=i!=0;
                var render=(Border)DraftPreview("music",settings.Draft(),true,true,true);
                render.Width=315;
                var text=i==0?"Выкл.":i==1?"Вкл. · тёплая обложка":"Вкл. · холодная обложка";
                var stack=new StackPanel{Margin=new Thickness(7,0,7,0)};
                var caption=Caption(text,14,ColorBrush("#D0DCE7"),true);
                caption.Margin=new Thickness(2,0,0,9);stack.Children.Add(caption);stack.Children.Add(render);row.Children.Add(stack);
                if(i==0)first=render.Background;else if(i==1)second=render.Background;else third=render.Background;
            }
            CheckStudio(new[]{first,second,third}.OfType<SolidColorBrush>().Select(b=>b.Color).Distinct().Count()==3,
                "Production music preview changes frame color only when opted in and distinguishes two covers");
            root.Measure(new Size(1032,348));root.Arrange(new Rect(0,0,1032,348));root.UpdateLayout();
            var img=new RenderTargetBitmap(1032,348,96,96,PixelFormats.Pbgra32);img.Render(root);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(img));
            using(var output=File.Create(path))png.Save(output);
            GC.KeepAlive(root);
        }finally{art=oldArt;status=oldTitle;performer=oldArtist;currentPaletteColor=oldTone;}
    }
    static Color VisualTone(BitmapSource image,Rect crop,Color fallback){
        if(image==null)return fallback;
        try{
            double factor=Math.Min(1,32.0/Math.Max(image.PixelWidth,image.PixelHeight));
            BitmapSource sample=factor<1?(BitmapSource)new TransformedBitmap(image,new ScaleTransform(factor,factor)):image;
            var bitmap=new FormatConvertedBitmap(sample,PixelFormats.Bgra32,null,0);
            int w=bitmap.PixelWidth,h=bitmap.PixelHeight;
            int x0=Math.Min(w-1,Math.Max(0,(int)(crop.X*w))),x1=Math.Min(w,Math.Max(x0+1,(int)Math.Ceiling(crop.Right*w)));
            int y0=Math.Min(h-1,Math.Max(0,(int)(crop.Y*h))),y1=Math.Min(h,Math.Max(y0+1,(int)Math.Ceiling(crop.Bottom*h)));
            var pixels=new byte[w*h*4];bitmap.CopyPixels(pixels,w*4,0);
            double sum=0,r=0,g=0,b=0;
            for(int y=y0;y<y1;y++)for(int x=x0;x<x1;x++){
                int k=(y*w+x)*4;int red=pixels[k+2],green=pixels[k+1],blue=pixels[k],alpha=pixels[k+3];
                if(alpha<30)continue;
                double chroma=Math.Max(red,Math.Max(green,blue))-Math.Min(red,Math.Min(green,blue));
                double weight=(1+chroma/75)*alpha/255;
                sum+=weight;r+=red*weight;g+=green*weight;b+=blue*weight;
            }
            return sum>0?Color.FromRgb((byte)(r/sum),(byte)(g/sum),(byte)(b/sum)):fallback;
        }catch(Exception){return fallback;}
    }
    static Color TintedDark(Color c){return Color.FromRgb((byte)(15+c.R*.32),(byte)(18+c.G*.32),(byte)(23+c.B*.32));}
    static Brush WallpaperAdaptive(Placement draft,Window window){
        var source=SoftWallpaper(window!=null&&!IsDesignSelfTest);
        Rect crop;
        if(window!=null){
            double w=Math.Max(1,Math.Max(window.MinWidth,window.ActualWidth)),h=Math.Max(1,Math.Max(window.MinHeight,window.ActualHeight));
            crop=GlassCrop(RealLayoutBounds(),new Rect(draft.X,draft.Y,w,h),new Size(source.PixelWidth,source.PixelHeight));
        }else crop=new Rect(.2,.13,.6,.7);
        var tone=TintedDark(VisualTone(source,crop,Color.FromRgb(55,109,108)));
        return new LinearGradientBrush(tone,Color.FromRgb((byte)(tone.R*.47),(byte)(tone.G*.48),(byte)(tone.B*.54)),46){Opacity=.48+.52*Bound(draft.MaterialOpacity,0,1)};
    }
    void BuildMusicScenery(Border shell,StackPanel content,Window tile){
        musicLight=shell;
        tile.IsVisibleChanged+=(s,e)=>RefreshMusicScenery();
        if(!IsDesignSelfTest){
            System.ComponentModel.PropertyChangedEventHandler motionChanged=(s,e)=>{
                if(e.PropertyName=="ClientAreaAnimation"||String.IsNullOrEmpty(e.PropertyName))Dispatcher.BeginInvoke(new Action(RefreshMusicScenery));
            };
            SystemParameters.StaticPropertyChanged+=motionChanged;
            tile.Closed+=(s,e)=>SystemParameters.StaticPropertyChanged-=motionChanged;
        }
    }
    void ResetMusicBase(Brush background){
        musicBase=background;primaryAlbumFill=null;musicCombined=null;
    }
    static Brush FullCardGlow(Brush background,params Brush[] glows){
        var group=new DrawingGroup();using(var dc=group.Open()){
            var rect=new Rect(0,0,1,1);dc.DrawRectangle(background??StudioNeutral,null,rect);
            foreach(var glow in glows)dc.DrawRectangle(glow,null,rect);
        }
        return new DrawingBrush(group){Stretch=Stretch.Fill};
    }
    static bool AllowMusicGlow(Placement pos){return !FullyClearBackground(pos)&&pos.Material!="Сплошной цвет"&&(pos.StudioMusicArt||pos.StudioMusicGlow);}
    static Color HaloMix(Color a,Color b,double weight){
        return Color.FromRgb((byte)(a.R+(b.R-a.R)*weight),(byte)(a.G+(b.G-a.G)*weight),(byte)(a.B+(b.B-a.B)*weight));
    }
    static Color LiftHaloTone(Color sample,Color fallback){
        double light=.2126*sample.R+.7152*sample.G+.0722*sample.B;
        return light<55?HaloMix(sample,fallback,.44):light>202?HaloMix(sample,fallback,.26):sample;
    }
    static HaloPalette SampleHaloPalette(BitmapSource image){
        if(image==null)return new HaloPalette(DefaultHaloColor,DefaultHaloEdge);
        var overall=LiftHaloTone(VisualTone(image,new Rect(0,0,1,1),DefaultHaloColor),DefaultHaloColor);
        var accent=LiftHaloTone(VisualTone(image,new Rect(.48,.35,.52,.65),overall),overall);
        return new HaloPalette(overall,HaloMix(accent,DefaultHaloEdge,.20));
    }
    static RadialGradientBrush MakeHaloBrush(Point at,double radiusX,double radiusY){
        var brush=new RadialGradientBrush{Center=at,GradientOrigin=at,RadiusX=radiusX,RadiusY=radiusY};
        brush.GradientStops.Add(new GradientStop(Colors.Transparent,0));brush.GradientStops.Add(new GradientStop(Colors.Transparent,1));
        return brush;
    }
    static void SetHaloColor(RadialGradientBrush brush,Color tint,byte alpha,bool smooth){
        var stop=brush.GradientStops[0];var previous=stop.Color;
        var target=Color.FromArgb(alpha,tint.R,tint.G,tint.B);
        stop.BeginAnimation(GradientStop.ColorProperty,null);stop.Color=target;
        brush.GradientStops[1].Color=Color.FromArgb(0,tint.R,tint.G,tint.B);
        if(smooth&&previous!=target)stop.BeginAnimation(GradientStop.ColorProperty,new ColorAnimation(previous,target,TimeSpan.FromMilliseconds(560)){
            FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}});
    }
    // The original brightness values (0.15–1.0) retain precisely their old meaning.
    // The opt-in mode uses the extended range, so copies, presets and old profiles keep their original wiring.
    const double BrightHaloHalfPeriod=1.8;
    static bool IsBrightCoverGlow(Placement pos){
        var value=pos.StudioMusicLight;
        return !Double.IsNaN(value)&&!Double.IsInfinity(value)&&value>=1.15;
    }
    static double MusicCoverGlowAmount(Placement pos){
        var value=pos.StudioMusicLight;
        if(Double.IsNaN(value)||Double.IsInfinity(value))return .72;
        return Bound(IsBrightCoverGlow(pos)?value-1:value,.15,1);
    }
    static bool BrightCoverGlowMoves(bool bright,bool playback,bool appMotion,bool systemMotion,bool shown){
        return bright&&playback&&appMotion&&systemMotion&&shown;
    }
    static DoubleAnimation MakeBrightHaloPulse(double minimum){
        return new DoubleAnimation(Bound(minimum,.55,.80),1,TimeSpan.FromSeconds(BrightHaloHalfPeriod)){
            AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
    }
    static void SetBrightHaloPulse(LiveHalo halo,bool moving){
        if(!moving){
            // Pause (or reduced motion) keeps a steady, readable color, with no background animation clock.
            foreach(var brush in new[]{halo.Main,halo.Edge}){brush.BeginAnimation(Brush.OpacityProperty,null);brush.Opacity=1;}
        }else{
            halo.Main.BeginAnimation(Brush.OpacityProperty,MakeBrightHaloPulse(.58));
            halo.Edge.BeginAnimation(Brush.OpacityProperty,MakeBrightHaloPulse(.72));
        }
    }
    static void FreezeHaloBrush(RadialGradientBrush brush){
        Point center=brush.Center,origin=brush.GradientOrigin;
        Color tint=brush.GradientStops[0].Color;
        brush.BeginAnimation(RadialGradientBrush.CenterProperty,null);
        brush.BeginAnimation(RadialGradientBrush.GradientOriginProperty,null);
        brush.Center=center;brush.GradientOrigin=origin;
        var stop=brush.GradientStops[0];stop.BeginAnimation(GradientStop.ColorProperty,null);stop.Color=tint;
    }
    static void AnimateHaloBrush(RadialGradientBrush brush,Point destination,double seconds){
        var drift=new PointAnimation(brush.Center,destination,TimeSpan.FromSeconds(seconds)){AutoReverse=true,
            RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
        brush.BeginAnimation(RadialGradientBrush.CenterProperty,drift);
        var origin=new PointAnimation(brush.GradientOrigin,destination,TimeSpan.FromSeconds(seconds)){AutoReverse=true,
            RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
        brush.BeginAnimation(RadialGradientBrush.GradientOriginProperty,origin);
    }
    static void SetHaloPalette(LiveHalo halo,HaloPalette palette,double amount,bool smooth,bool bright=false){
        amount=Bound(amount,.15,1);
        var main=bright?HaloMix(palette.Main,Colors.White,.13):palette.Main;
        var edge=bright?HaloMix(palette.Edge,Colors.White,.08):palette.Edge;
        SetHaloColor(halo.Main,main,(byte)(bright?58+160*amount:36+138*amount),smooth);
        SetHaloColor(halo.Edge,edge,(byte)(bright?27+97*amount:18+62*amount),smooth);
    }
    void StopMissingHaloWait(){
        if(deferMissingHalo!=null)deferMissingHalo.Stop();
    }
    void WaitForIncomingHalo(){
        if(deferMissingHalo==null){
            deferMissingHalo=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromMilliseconds(880)};
            deferMissingHalo.Tick+=delegate {deferMissingHalo.Stop();missingHaloSourceExpired=true;RefreshMusicScenery();};
        }
        if(!deferMissingHalo.IsEnabled)deferMissingHalo.Start();
    }
    void ReleaseMusicHalo(){
        StopMissingHaloWait();
        if(musicHalo!=null){
            FreezeHaloBrush(musicHalo.Main);FreezeHaloBrush(musicHalo.Edge);
        }
        if(musicHalo!=null&&brightHaloAnimated)SetBrightHaloPulse(musicHalo,false);
        musicHalo=null;musicCombined=null;hasAmbientColor=false;visualAnimated=false;brightHaloAnimated=false;
        var fill=primaryAlbumFill??musicBase;
        if(!Object.ReferenceEquals(musicLight.Background,fill))musicLight.Background=fill??StudioNeutral;
    }
    void RefreshMusicScenery(){RefreshMusicScenery(false);}
    void RefreshMusicScenery(bool missingCoverExpired){
        if(quitting)return;
        bool changed=RefreshCoverPaletteSource(missingCoverExpired);
        foreach(var copy in replicaMusic.Values){if(changed)copy.RefreshCoverAppearance(true);copy.SyncCoverPulse();}
        if(musicLight==null)return;
        var pos=p.Layout["music"];Window tile;
        tiles.TryGetValue("music",out tile);
        RefreshMainCoverAppearance(pos,tile,changed);
        bool shown=!WidgetsSuppressed&&pos.Visible&&tile!=null&&tile.IsVisible;
        if(!shown||!AllowMusicGlow(pos)){ReleaseMusicHalo();return;}
        if(art!=null||!pos.StudioMusicArt){StopMissingHaloWait();missingHaloSourceExpired=false;}
        if(pos.StudioMusicArt&&!Object.ReferenceEquals(art,seenCover)){
            // Windows can deliver the new labels before delivering the decoded cover.
            // Keep the last track color through that handoff, not a flash of fallback teal.
            if(art==null&&seenCover!=null&&presentedMedia!=null&&!missingHaloSourceExpired)WaitForIncomingHalo();
            else{
                StopMissingHaloWait();seenCover=art;
                sampledHalo=SampleHaloPalette(art);
            }
        }
        var palette=pos.StudioMusicArt?sampledHalo:new HaloPalette(DefaultHaloColor,DefaultHaloEdge);
        bool animate=playing&&pos.StudioMusicGlow&&p.StudioMotion&&SystemParameters.ClientAreaAnimation&&!IsDesignSelfTest;
        bool previousMotion=visualAnimated;
        bool bright=IsBrightCoverGlow(pos)&&pos.StudioMusicArt;
        bool pulse=BrightCoverGlowMoves(bright,animate,p.StudioMotion,SystemParameters.ClientAreaAnimation,shown)&&seenCover!=null;
        double amount=MusicCoverGlowAmount(pos);
        if(musicHalo==null)musicHalo=new LiveHalo();
        if(previousMotion&&!animate){
            FreezeHaloBrush(musicHalo.Main);FreezeHaloBrush(musicHalo.Edge);
        }else if(!previousMotion&&animate){
            AnimateHaloBrush(musicHalo.Main,new Point(.40,.37),5.2);
            AnimateHaloBrush(musicHalo.Edge,new Point(.69,.61),6.4);
        }
        if(!hasAmbientColor||displayedHalo.Main!=palette.Main||displayedHalo.Edge!=palette.Edge||previousLightStrength!=amount||
            displayedBrightHalo!=bright||(!previousMotion&&animate)){
            SetHaloPalette(musicHalo,palette,amount,animate&&hasAmbientColor,bright);
            displayedHalo=palette;previousLightStrength=amount;displayedBrightHalo=bright;hasAmbientColor=true;
        }
        if(pulse!=brightHaloAnimated){SetBrightHaloPulse(musicHalo,pulse);brightHaloAnimated=pulse;}
        visualAnimated=animate;
        if(musicCombined==null)musicCombined=FullCardGlow(primaryAlbumFill??musicBase,musicHalo.Main,musicHalo.Edge);
        if(!Object.ReferenceEquals(musicLight.Background,musicCombined))musicLight.Background=musicCombined;
    }
    void CheckAmbientHalo(){
        var pixels=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{32,64,196,255},4);
        var palette=SampleHaloPalette(pixels);
        CheckStudio(palette.Main.R>palette.Main.G&&palette.Main.G>palette.Main.B&&palette.Main!=palette.Edge,"Artwork supplies a coordinated two-light palette");
        var halo=new LiveHalo();SetHaloPalette(halo,palette,.72,false);Color prior=halo.Main.GradientStops[0].Color;
        AnimateHaloBrush(halo.Main,new Point(.4,.37),5);
        var other=new HaloPalette(Colors.RoyalBlue,Colors.SlateBlue);
        SetHaloPalette(halo,other,.72,true);
        CheckStudio(halo.Main.HasAnimatedProperties&&halo.Main.GradientStops[0].HasAnimatedProperties,"Live palette transition animates the existing brush and clock");
        var before=halo.Main.GradientStops[0].Color;FreezeHaloBrush(halo.Main);
        CheckStudio(!halo.Main.HasAnimatedProperties&&!halo.Main.GradientStops[0].HasAnimatedProperties&&halo.Main.GradientStops[0].Color==before&&prior.A>0,
            "Pause freezes rendered colors and stops motion without resetting to a fallback");
        var plain=new Placement();var bright=new Placement{StudioMusicLight=1.72};
        CheckStudio(!IsBrightCoverGlow(plain)&&IsBrightCoverGlow(bright)&&Math.Abs(MusicCoverGlowAmount(bright)-.72)<.00001&&
            MusicCoverGlowAmount(new Placement{StudioMusicLight=Double.NaN})==.72&&MusicCoverGlowAmount(new Placement{StudioMusicLight=99})==1,
            "Bright glow is opt-in and its persisted brightness stays finite and capped");
        var restored=json.Deserialize<Placement>(json.Serialize(bright.Draft()));
        CheckStudio(IsBrightCoverGlow(restored),"Opt-in bright cover glow round-trips through the saved widget");
        SetHaloPalette(halo,palette,.72,false,true);
        var brightColor=halo.Main.GradientStops[0].Color;
        CheckStudio(brightColor.A>prior.A&&brightColor.R>brightColor.G&&brightColor.G>brightColor.B,
            "Boosted glow is brighter without replacing the sampled cover tint");
        var pulse=MakeBrightHaloPulse(-4);
        CheckStudio(pulse.From==.55&&pulse.To==1&&pulse.AutoReverse&&pulse.Duration.TimeSpan>=TimeSpan.FromSeconds(1.8),
            "No sudden on/off flash: premium pulse stays above half opacity and takes more than three seconds per cycle");
        SetBrightHaloPulse(halo,true);CheckStudio(halo.Main.HasAnimatedProperties&&halo.Edge.HasAnimatedProperties,"Cover pulse reuses existing brushes");
        SetBrightHaloPulse(halo,false);
        CheckStudio(!halo.Main.HasAnimatedProperties&&halo.Main.Opacity==1&&
            BrightCoverGlowMoves(true,true,true,true,true)&&!BrightCoverGlowMoves(true,false,true,true,true)&&
            !BrightCoverGlowMoves(true,true,false,true,true)&&!BrightCoverGlowMoves(true,true,true,false,true)&&
            !BrightCoverGlowMoves(true,true,true,true,false),"Pausing, hiding or reduced motion suppresses the bright pulse");
        var baseColor=Brushes.Black;
        CheckStudio(FullCardGlow(baseColor,halo.Main,halo.Edge) is DrawingBrush&&!AllowMusicGlow(new Placement{Material="Прозрачный"}),
            "Halo composes over base only on eligible backgrounds");
    }
    Image roundnessCover;
    static double MusicCoverRoundPercent(Placement pos){
        var value=pos==null||pos.Look==null?-1:pos.Look.MusicCoverRound;
        return Double.IsNaN(value)||Double.IsInfinity(value)?-1:Bound(value,-1,100);
    }
    static void ClipMusicCover(Image picture,double percent){
        if(picture==null)return;
        if(percent<=0){picture.Clip=null;return;}
        double width=picture.ActualWidth>0?picture.ActualWidth:picture.Width;
        double height=picture.ActualHeight>0?picture.ActualHeight:picture.Height;
        if(!(width>0&&height>0)||Double.IsInfinity(width)||Double.IsInfinity(height))return;
        double radius=Math.Min(width,height)*percent/200;
        var previous=picture.Clip as RectangleGeometry;
        var rect=new Rect(0,0,width,height);
        if(previous!=null&&previous.Rect==rect&&previous.RadiusX==radius&&previous.RadiusY==radius)return;
        var geometry=new RectangleGeometry(rect,radius,radius);geometry.Freeze();picture.Clip=geometry;
    }
    void ApplyMusicCoverLook(Placement pos){
        if(cover==null)return;
        if(!ReferenceEquals(cover,roundnessCover)){
            roundnessCover=cover;
            cover.SizeChanged+=(sender,args)=>ClipMusicCover((Image)sender,MusicCoverRoundPercent(p.Layout["music"]));
        }
        ClipMusicCover(cover,MusicCoverRoundPercent(pos));
    }
    FrameworkElement DraftCover(Placement draft,double size,double rightMargin){
        var percent=MusicCoverRoundPercent(draft);
        var margin=new Thickness(0,0,rightMargin,0);
        if(art!=null){
            var picture=new Image{Source=art,Width=size,Height=size,Margin=margin,Stretch=Stretch.UniformToFill};
            ClipMusicCover(picture,percent);
            picture.SizeChanged+=(sender,args)=>ClipMusicCover(picture,percent);
            return picture;
        }
        var glyph=StudioTitle("♫",23);
        glyph.HorizontalAlignment=HorizontalAlignment.Center;glyph.VerticalAlignment=VerticalAlignment.Center;
        return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(percent<0?Math.Min(10,size/2):size*percent/200),
            Margin=margin,Background=ColorBrush("#303C46"),Child=glyph};
    }
    void AddMusicCoverOptions(StackPanel box,Placement draft,Action redraw){
        if(draft.Look==null)draft.Look=new WidgetLook();
        var caption=Label("",13,StudioMuted);caption.Margin=new Thickness(0,8,0,1);box.Children.Add(caption);
        var slider=new Slider{Name="MusicCoverRoundness",Minimum=0,Maximum=100,Value=Math.Max(0,MusicCoverRoundPercent(draft)),
            TickFrequency=1,IsSnapToTickEnabled=true,SmallChange=1,LargeChange=10};
        System.Windows.Automation.AutomationProperties.SetName(slider,L("Скругление обложки","Cover corners"));
        box.Children.Add(slider);
        Action label=()=>caption.Text=L("Скругление обложки · ","Cover corners · ")+Math.Round(slider.Value)+"%";
        Action changed=()=>{draft.Look.MusicCoverRound=slider.Value;label();redraw();};
        slider.ValueChanged+=(sender,args)=>changed();label();
        var presets=new WrapPanel{Margin=new Thickness(0,1,0,7)};
        var square=StudioButton(L("Квадрат","Square"),()=>{if(slider.Value==0)changed();else slider.Value=0;});
        var round=StudioButton(L("Круг","Circle"),()=>{if(slider.Value==100)changed();else slider.Value=100;});
        presets.Children.Add(square);presets.Children.Add(round);box.Children.Add(presets);
    }
    void CheckMusicCoverRadius(){
        var fixture=new Placement();
        CheckStudio(MusicCoverRoundPercent(fixture)==-1,"Old profiles keep their original art shape");
        var picture=new Image{Width=60,Height=60};
        ClipMusicCover(picture,0);CheckStudio(picture.Clip==null,"Square cover has no clip");
        ClipMusicCover(picture,100);var clipped=(RectangleGeometry)picture.Clip;
        CheckStudio(clipped.RadiusX==30&&clipped.RadiusY==30&&!clipped.FillContains(new Point(2,2))&&clipped.FillContains(new Point(30,30)),"Circle clips actual artwork");
        picture.Width=100;picture.Height=100;ClipMusicCover(picture,36);
        CheckStudio(((RectangleGeometry)picture.Clip).RadiusX==18,"Radius scales with artwork size");
        fixture.Look.MusicCoverRound=61;
        var oldArt=art;
        try{
            art=null;
            var preview=(Border)DraftCover(fixture,50,8);
            CheckStudio(preview.CornerRadius.TopLeft==50*61.0/200,"Fallback uses preview roundness");
            art=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{32,64,96,255},4);
            var artPreview=(Image)DraftCover(fixture,62,8);
            CheckStudio(ReferenceEquals(art,artPreview.Source)&&((RectangleGeometry)artPreview.Clip).RadiusX==62*61.0/200,"Actual preview artwork is clipped");
        }finally{art=oldArt;}
        var restored=json.Deserialize<Placement>(json.Serialize(fixture.Draft()));
        CheckStudio(MusicCoverRoundPercent(restored)==61,"Artwork roundness persists");
    }
    void StudioMusicOptions(StackPanel box,Placement draft,Action redraw){
        box.Children.Add(StudioTitle(L("Цвета плеера","Player colors"),16));
        var trackPalette=Option(box,L("Цвета по обложке трека","Match track cover colors"),UsesCoverPalette(draft));
        trackPalette.Name="MusicCoverPalette";
        trackPalette.ToolTip=L("Меняет акценты и цвет фона темы при смене обложки. Ручные цвета и выбранный материал сохраняются.","Updates accents and tints the theme background when cover art changes. Explicit colors and materials are kept.");
        Action setPalette=()=>{draft.Look.Parts[CoverPaletteFlag]=trackPalette.IsChecked==true;redraw();};
        trackPalette.Checked+=(s,e)=>setPalette();trackPalette.Unchecked+=(s,e)=>setPalette();
        box.Children.Add(StudioTitle(L("Подсветка плеера","Player glow"),16));
        box.Children.Add(Label(L("Свет в цвет обложки. На сплошном и прозрачном фоне подсветка отключена.","Match the album art. Glow is off on solid and transparent backgrounds."),12,StudioMuted));
        var artColor=Option(box,L("Свет в цвет обложки","Use album art colors"),draft.StudioMusicArt);
        var animation=Option(box,L("Движение света при воспроизведении","Animate glow during playback"),draft.StudioMusicGlow);
        box.Children.Add(Label(L("Яркость подсветки","Glow brightness"),13,StudioMuted));
        var strength=new Slider{Minimum=.15,Maximum=1,Value=MusicCoverGlowAmount(draft),TickFrequency=.05,IsSnapToTickEnabled=true};
        box.Children.Add(strength);
        var bright=Option(box,L("Яркая пульсация под обложку","Bright cover pulse"),IsBrightCoverGlow(draft));
        bright.Name="MusicBrightCoverPulse";
        bright.ToolTip=L("Плавно усиливает цвета обложки во время воспроизведения. При выключенных анимациях свет остаётся статичным.",
            "Softly pulses the album art colors during playback. When animations are disabled the glow remains steady.");
        bright.IsEnabled=artColor.IsChecked==true;
        Action flags=()=>{
            draft.StudioMusicArt=artColor.IsChecked==true;draft.StudioMusicGlow=animation.IsChecked==true;
            bright.IsEnabled=draft.StudioMusicArt;
            draft.StudioMusicLight=strength.Value+(bright.IsChecked==true?1:0);redraw();
        };
        foreach(var c in new[]{artColor,animation,bright}){c.Checked+=(s,e)=>flags();c.Unchecked+=(s,e)=>flags();}
        strength.ValueChanged+=(s,e)=>flags();
    }
    void MusicSceneryPreview(Border frame,StackPanel foreground,Placement draft,BitmapSource image){
        if(UsesCoverPalette(draft)&&image!=null&&CoverPaletteMayTint(draft,WidgetTheme(draft))){
            var fill=frame.Background as SolidColorBrush;
            if(fill!=null)frame.Background=new SolidColorBrush(CoverBaseColor(fill.Color,PreviewAlbumColor(image))){Opacity=fill.Opacity};
        }
        if(!AllowMusicGlow(draft))return;
        var palette=draft.StudioMusicArt?SampleHaloPalette(image):new HaloPalette(DefaultHaloColor,DefaultHaloEdge);
        var halo=new LiveHalo();SetHaloPalette(halo,palette,MusicCoverGlowAmount(draft),false,IsBrightCoverGlow(draft)&&draft.StudioMusicArt);
        frame.Background=FullCardGlow(frame.Background,halo.Main,halo.Edge);
    }
}