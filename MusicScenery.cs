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
    bool visualAnimated,hasAmbientColor,missingHaloSourceExpired;
    double previousLightStrength;
    HaloPalette displayedHalo,sampledHalo=new HaloPalette(DefaultHaloColor,DefaultHaloEdge);
    BitmapSource seenCover;
    DispatcherTimer deferMissingHalo;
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
        musicBase=background;musicCombined=null;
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
    static void SetHaloPalette(LiveHalo halo,HaloPalette palette,double amount,bool smooth){
        SetHaloColor(halo.Main,palette.Main,(byte)(36+138*amount),smooth);
        SetHaloColor(halo.Edge,palette.Edge,(byte)(18+62*amount),smooth);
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
        musicHalo=null;musicCombined=null;hasAmbientColor=false;visualAnimated=false;
        if(!Object.ReferenceEquals(musicLight.Background,musicBase))musicLight.Background=musicBase??StudioNeutral;
    }
    void RefreshMusicScenery(){
        if(musicLight==null)return;
        var pos=p.Layout["music"];Window tile;
        bool shown=!WidgetsSuppressed&&pos.Visible&&tiles.TryGetValue("music",out tile)&&tile.IsVisible;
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
        double amount=Bound(pos.StudioMusicLight,.15,1);
        if(musicHalo==null)musicHalo=new LiveHalo();
        if(previousMotion&&!animate){
            FreezeHaloBrush(musicHalo.Main);FreezeHaloBrush(musicHalo.Edge);
        }else if(!previousMotion&&animate){
            AnimateHaloBrush(musicHalo.Main,new Point(.40,.37),5.2);
            AnimateHaloBrush(musicHalo.Edge,new Point(.69,.61),6.4);
        }
        if(!hasAmbientColor||displayedHalo.Main!=palette.Main||displayedHalo.Edge!=palette.Edge||previousLightStrength!=amount||(!previousMotion&&animate)){
            SetHaloPalette(musicHalo,palette,amount,animate&&hasAmbientColor);
            displayedHalo=palette;previousLightStrength=amount;hasAmbientColor=true;
        }
        visualAnimated=animate;
        if(musicCombined==null)musicCombined=FullCardGlow(musicBase,musicHalo.Main,musicHalo.Edge);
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
        box.Children.Add(StudioTitle(L("Подсветка плеера","Player glow"),16));
        box.Children.Add(Label(L("Свет в цвет обложки. На сплошном и прозрачном фоне подсветка отключена.","Match the album art. Glow is off on solid and transparent backgrounds."),12,StudioMuted));
        var artColor=Option(box,L("Свет в цвет обложки","Use album art colors"),draft.StudioMusicArt);
        var animation=Option(box,L("Движение света при воспроизведении","Animate glow during playback"),draft.StudioMusicGlow);
        box.Children.Add(Label(L("Яркость подсветки","Glow brightness"),13,StudioMuted));
        var strength=new Slider{Minimum=.15,Maximum=1,Value=Bound(draft.StudioMusicLight,.15,1),TickFrequency=.05,IsSnapToTickEnabled=true};
        box.Children.Add(strength);
        Action flags=()=>{draft.StudioMusicArt=artColor.IsChecked==true;draft.StudioMusicGlow=animation.IsChecked==true;draft.StudioMusicLight=strength.Value;redraw();};
        foreach(var c in new[]{artColor,animation}){c.Checked+=(s,e)=>flags();c.Unchecked+=(s,e)=>flags();}
        strength.ValueChanged+=(s,e)=>flags();
    }
    static void MusicSceneryPreview(Border frame,StackPanel foreground,Placement draft,BitmapSource image){
        if(!AllowMusicGlow(draft))return;
        var palette=draft.StudioMusicArt?SampleHaloPalette(image):new HaloPalette(DefaultHaloColor,DefaultHaloEdge);
        var halo=new LiveHalo();SetHaloPalette(halo,palette,Bound(draft.StudioMusicLight,.15,1),false);
        frame.Background=FullCardGlow(frame.Background,halo.Main,halo.Edge);
    }
}