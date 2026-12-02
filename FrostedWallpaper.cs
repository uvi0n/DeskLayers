using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

public partial class Desk {
    static BitmapSource glassDemo, glassWallpaper;
    static string glassPath;
    static DateTime glassStamp;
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
        if(tryActual)try{
            string path;using(var key=Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))path=key==null?null:key.GetValue("WallPaper") as string;
            if(!String.IsNullOrEmpty(path)&&File.Exists(path)){
                DateTime stamp=File.GetLastWriteTimeUtc(path);
                if(glassWallpaper==null || !String.Equals(path,glassPath,StringComparison.OrdinalIgnoreCase)||stamp!=glassStamp){
                    glassWallpaper=MakeSoftWallpaper(Still(path,112));glassPath=path;glassStamp=stamp;
                }
                return glassWallpaper;
            }
        }catch(Exception){}
        if(glassDemo==null)glassDemo=MakeSoftWallpaper(Sample("Alpine"));return glassDemo;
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
    static void RefreshFrostOnMove(Window tile,Border frame,Placement model){
        if(IsDesignSelfTest)return;
        var rest=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(85)};
        rest.Tick+=(s,e)=>{rest.Stop();if(tile.IsVisible&&(model.Material=="Стекло"||model.Material=="Под обои"))StudioMaterial(frame,model,tile);};
        Action queue=()=>{if(model.Material=="Стекло"||model.Material=="Под обои"){rest.Stop();rest.Start();}};
        tile.LocationChanged+=(s,e)=>queue();tile.SizeChanged+=(s,e)=>queue();tile.Closed+=(s,e)=>rest.Stop();
    }
}