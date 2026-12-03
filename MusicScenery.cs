using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

public partial class Desk {
    Border musicLight;
    Brush musicBase, musicCombined;
    bool visualAnimated;
    double previousLightStrength;
    Color musicAmbientColor;
    bool hasAmbientColor;
    BitmapSource seenCover;
    Color albumTone=Color.FromRgb(64,124,111);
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
    }
    void ResetMusicBase(Brush background){
        musicBase=background;hasAmbientColor=false;
    }
    static Brush FullCardGlow(Brush background,Brush glow){
        var group=new DrawingGroup();using(var dc=group.Open()){
            var rect=new Rect(0,0,1,1);dc.DrawRectangle(background??StudioNeutral,null,rect);dc.DrawRectangle(glow,null,rect);
        }
        return new DrawingBrush(group){Stretch=Stretch.Fill};
    }
    static bool AllowMusicGlow(Placement pos){return !FullyClearBackground(pos)&&pos.Material!="Сплошной цвет"&&(pos.StudioMusicArt||pos.StudioMusicGlow);}
    void RefreshMusicScenery(){
        if(musicLight==null)return;
        var pos=p.Layout["music"];Window tile;
        bool shown=!WidgetsSuppressed&&pos.Visible&&tiles.TryGetValue("music",out tile)&&tile.IsVisible;
        if(!shown||!AllowMusicGlow(pos)){
            musicCombined=null;hasAmbientColor=false;visualAnimated=false;
            if(!Object.ReferenceEquals(musicLight.Background,musicBase))musicLight.Background=musicBase??StudioNeutral;
            return;
        }
        if(pos.StudioMusicArt&&!Object.ReferenceEquals(art,seenCover)){
            seenCover=art;albumTone=VisualTone(art,new Rect(0,0,1,1),Color.FromRgb(64,124,111));
        }
        bool shouldAnimate=playing&&pos.StudioMusicGlow&&p.StudioMotion&&SystemParameters.ClientAreaAnimation;
        var tint=pos.StudioMusicArt?albumTone:Color.FromRgb(64,124,111);
        double amount=Bound(pos.StudioMusicLight,.15,1);
        if(!hasAmbientColor||musicAmbientColor!=tint||shouldAnimate!=visualAnimated||previousLightStrength!=amount){
            previousLightStrength=amount;
            hasAmbientColor=true;musicAmbientColor=tint;visualAnimated=shouldAnimate;
            var glow=new RadialGradientBrush(Color.FromArgb(141,tint.R,tint.G,tint.B),Colors.Transparent){Center=new Point(.22,.22),GradientOrigin=new Point(.18,.20),RadiusX=.90,RadiusY=1.18,Opacity=.18+.55*amount};
            if(shouldAnimate){
                var drift=new PointAnimation(new Point(.18,.25),new Point(.75,.63),TimeSpan.FromSeconds(4.5)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
                glow.BeginAnimation(RadialGradientBrush.CenterProperty,drift);
                glow.BeginAnimation(Brush.OpacityProperty,new DoubleAnimation(.13+.26*amount,.28+.62*amount,TimeSpan.FromSeconds(3.2)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}});
            }
            musicCombined=FullCardGlow(musicBase,glow);
        }
        if(!Object.ReferenceEquals(musicLight.Background,musicCombined))musicLight.Background=musicCombined??StudioNeutral;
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
        var tint=draft.StudioMusicArt?VisualTone(image,new Rect(0,0,1,1),Color.FromRgb(71,143,130)):Color.FromRgb(71,143,130);
        var glow=new RadialGradientBrush(Color.FromArgb(155,tint.R,tint.G,tint.B),Colors.Transparent){Center=new Point(.18,.15),RadiusX=1,RadiusY=1.25,Opacity=.30+.70*Bound(draft.StudioMusicLight,.15,1)};
        frame.Background=FullCardGlow(frame.Background,glow);
    }
}