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
        bool shown=!studioFocus&&pos.Visible&&tiles.TryGetValue("music",out tile)&&tile.IsVisible;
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