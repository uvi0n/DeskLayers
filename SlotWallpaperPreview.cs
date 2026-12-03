using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    sealed class WallpaperSample {
        readonly byte[] pixels;
        readonly int width,height;
        readonly double[,] sum;
        readonly double cropX,cropY;
        public WallpaperSample(BitmapSource bitmap,double screenAspect){
            const int scale=40;
            var resized=new TransformedBitmap(bitmap,new ScaleTransform((double)scale/bitmap.PixelWidth,(double)scale/bitmap.PixelHeight));
            var converted=new FormatConvertedBitmap(resized,PixelFormats.Bgra32,null,0);
            width=converted.PixelWidth;height=converted.PixelHeight;
            pixels=new byte[width*height*4];converted.CopyPixels(pixels,width*4,0);
            double imageAspect=(double)bitmap.PixelWidth/bitmap.PixelHeight;
            cropX=Math.Min(1,screenAspect/imageAspect);cropY=Math.Min(1,imageAspect/screenAspect);
            sum=new double[width+1,height+1];
            for(int y=0;y<height;y++)for(int x=0;x<width;x++){
                var a=Light(x,y);
                var edge=Math.Abs(a-Light(Math.Min(width-1,x+1),y))+Math.Abs(a-Light(x,Math.Min(height-1,y+1)));
                sum[x+1,y+1]=edge+sum[x,y+1]+sum[x+1,y]-sum[x,y];
            }
        }
        double Light(int x,int y){
            int k=(y*width+x)*4;return .0722*pixels[k]+.7152*pixels[k+1]+.2126*pixels[k+2];
        }
        public double Busy(Rect box,Rect bounds){
            Func<double,double> xx=x=>.5+cropX*((x-bounds.Left)/bounds.Width-.5);
            Func<double,double> yy=y=>.5+cropY*((y-bounds.Top)/bounds.Height-.5);
            int x0=Math.Max(0,Math.Min(width-1,(int)(xx(box.Left)*width)));
            int y0=Math.Max(0,Math.Min(height-1,(int)(yy(box.Top)*height)));
            int x1=Math.Max(x0+1,Math.Min(width,(int)Math.Ceiling(xx(box.Right)*width)));
            int y1=Math.Max(y0+1,Math.Min(height,(int)Math.Ceiling(yy(box.Bottom)*height)));
            return (sum[x1,y1]-sum[x0,y1]-sum[x1,y0]+sum[x0,y0])/((x1-x0)*(y1-y0));
        }
        public Color Accent(){
            double r=0,g=0,b=0,total=0;
            for(int i=0;i<pixels.Length;i+=4){
                int max=Math.Max(pixels[i],Math.Max(pixels[i+1],pixels[i+2]));
                int min=Math.Min(pixels[i],Math.Min(pixels[i+1],pixels[i+2]));
                double sat=max-min,weight=sat*(.30+max/255.0);
                if(sat<12||pixels[i+3]<128)continue;
                r+=pixels[i+2]*weight;g+=pixels[i+1]*weight;b+=pixels[i]*weight;total+=weight;
            }
            return total<1?Color.FromRgb(115,170,210):Color.FromRgb((byte)(r/total),(byte)(g/total),(byte)(b/total));
        }
    }
    static Point RecommendWallpaperPosition(WallpaperSample sample,Rect desktop,Rect screen,Rect current,IEnumerable<Rect> occupied){
        if(screen.IsEmpty||desktop.IsEmpty||current.Width>screen.Width||current.Height>screen.Height||!screen.Contains(current))return current.Location;
        var others=occupied.ToArray();
        double width=current.Width,height=current.Height,margin=8;
        var padded=new Rect(screen.Left+margin,screen.Top+margin,Math.Max(0,screen.Width-2*margin),Math.Max(0,screen.Height-2*margin));
        if(padded.Width<width||padded.Height<height)return current.Location;
        double best=sample.Busy(current,desktop);
        var chosen=current.Location;
        for(int i=0;i<=6;i++)for(int j=0;j<=5;j++){
            var rect=new Rect(padded.Left+(padded.Width-width)*i/6,padded.Top+(padded.Height-height)*j/5,width,height);
            if(others.Any(other=>rect.IntersectsWith(other)))continue;
            double distance=(rect.Location-current.Location).Length/Math.Max(1,screen.Width+screen.Height);
            double score=sample.Busy(rect,desktop)+distance*9;
            if(score<best-3){best=score;chosen=rect.Location;}
        }
        return chosen;
    }
    BitmapSource ActiveWallpaperForTools(){
        var key=CurrentLayoutBackdrop;
        if(String.IsNullOrEmpty(key))return currentDesktopArt;
        var card=FindWallpaperCard(key);
        return card!=null&&card.Category!="preset"?DesktopWallpaperInstall.RenderStaticArt(WallpaperCardBrush(card),320,180):ReadSavedBackdrop(folder,key);
    }
    static Color WallpaperMix(Color a,Color b,double portion){
        return Color.FromRgb((byte)Math.Round(a.R+(b.R-a.R)*portion),(byte)Math.Round(a.G+(b.G-a.G)*portion),
            (byte)Math.Round(a.B+(b.B-a.B)*portion));
    }
    static Color[][] WallpaperColorPlans(Color tone){
        return new[]{
            new[]{Colors.White,WallpaperMix(tone,Colors.White,.55),WallpaperMix(tone,Color.FromRgb(12,21,34),.75)},
            new[]{Color.FromRgb(23,29,39),WallpaperMix(tone,Colors.Black,.58),WallpaperMix(tone,Colors.White,.86)},
            new[]{Colors.White,WallpaperMix(tone,Colors.White,.67),WallpaperMix(tone,Colors.Black,.85)}
        };
    }
    static string WallpaperFitHex(Color c){return String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);}
    FrameworkElement BuildWallpaperFitPanel(Action redraw){
        var box=new StackPanel{Margin=new Thickness(0,12,0,0)};
        box.Children.Add(StudioTitle(L("Подобрать под обои","Match wallpaper"),14));
        var hint=GuideText(L("Выбери виджеты на схеме. Предложенные позиции не меняют стол, пока не нажмёшь «Применить раскладку».",
            "Select widgets on the map. Suggested positions do not move your desktop widgets until you apply the layout."),11,StudioMuted);
        box.Children.Add(hint);
        var notice=GuideText("",11,StudioMuted);
        var recommend=StudioButton(L("Найти более спокойные места","Suggest quieter spots"),()=>{
            var image=ActiveWallpaperForTools();var bounds=RealLayoutBounds();
            var ids=layoutSelection.Where(DesktopWidgetCanArrange).Distinct().Take(32).ToArray();
            if(image==null||ids.Length==0){notice.Text=L("Нужны обои и хотя бы один выбранный виджет.","Choose wallpaper and select at least one widget.");return;}
            var sample=new WallpaperSample(image,bounds.Width/bounds.Height);
            var screens=DesktopMonitorRects(bounds);
            var occupied=tiles.Keys.Where(DesktopMapVisible).ToDictionary(id=>id,id=>new Rect(LayoutTilePoint(id),LayoutTileSize(id)));
            int moved=0;
            foreach(var id in ids){
                var current=occupied[id];
                var screen=screens.FirstOrDefault(x=>x.Contains(current));
                if(screen.IsEmpty||screen.Width<=0||screen.Height<=0)continue;
                var point=RecommendWallpaperPosition(sample,bounds,screen,current,occupied.Where(x=>x.Key!=id).Select(x=>x.Value));
                if(point!=current.Location&&SetLayoutDraft(id,point)){occupied[id]=new Rect(point,current.Size);moved++;}
            }
            notice.Text=moved==0?L("Более спокойных свободных мест не нашлось.","No quieter free spots found."):
                String.Format(L("Предложено перемещений: {0}. Проверь их перед применением.","Suggested moves: {0}. Review before applying."),moved);
            redraw();
        });
        recommend.Name="SlotWallpaperSuggestSpots";box.Children.Add(recommend);
        var palettes=new StackPanel();var colors=new ComboBox{IsEnabled=false};
        var swatches=new WrapPanel{Margin=new Thickness(0,4,0,3)};
        var fill=Option(palettes,L("Также заменить фон на сплошной","Also switch to a solid background"),false);
        Color[][] plans=null;
        Action showPlan=null;
        var load=StudioButton(L("Подобрать три палитры","Suggest three palettes"),()=>{
            var image=ActiveWallpaperForTools();
            if(image==null){notice.Text=L("Сначала выбери обои.","Choose wallpaper first.");return;}
            plans=WallpaperColorPlans(new WallpaperSample(image,1).Accent());colors.IsEnabled=true;colors.SelectedIndex=0;
            showPlan();notice.Text=L("Выбери палитру и примени её к выделенным виджетам.","Pick a palette and apply it to the selected widgets.");
        });
        box.Children.Add(load);
        showPlan=()=>{
            swatches.Children.Clear();
            if(plans==null||colors.SelectedIndex<0)return;
            foreach(var color in plans[colors.SelectedIndex]){
                var chip=new Border{Width=28,Height=17,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,0,5,0),
                    Background=new SolidColorBrush(color),ToolTip=WallpaperFitHex(color)};
                swatches.Children.Add(chip);
            }
        };
        colors.ItemsSource=new[]{L("Холодная","Cool"),L("Мягкая светлая","Soft light"),L("Тёмная контрастная","Dark contrast")};
        colors.SelectionChanged+=(sender,args)=>showPlan();
        box.Children.Add(colors);box.Children.Add(swatches);box.Children.Add(palettes);
        var paint=StudioButton(L("Применить к выбранным","Apply to selected widgets"),()=>{
            var ids=layoutSelection.Where(DesktopWidgetCanArrange).Distinct().ToArray();
            if(plans==null||colors.SelectedIndex<0||ids.Length==0){notice.Text=L("Сначала выбери палитру и виджеты.","Pick a palette and select widgets first.");return;}
            var palette=plans[colors.SelectedIndex];
            var prior=ids.ToDictionary(id=>id,id=>p.Layout[id].Draft());
            foreach(var id in ids){
                var look=p.Layout[id].Look=(p.Layout[id].Look??new WidgetLook()).Copy();
                look.Colors.Remove("unified-ink");look.Colors["text"]=WallpaperFitHex(palette[0]);
                look.Colors["accent"]=WallpaperFitHex(palette[1]);look.Colors["border"]=WallpaperFitHex(palette[1]);
                if(fill.IsChecked==true){
                    var pos=p.Layout[id];look.Colors["background"]=WallpaperFitHex(palette[2]);
                    pos.Material="Сплошной цвет";pos.FollowsLibrarySurface=false;pos.MaterialOpacity=Math.Max(.8,pos.MaterialOpacity);
                }
            }
            if(!SaveProfile()){
                foreach(var id in ids){var pos=p.Layout[id];var old=prior[id];pos.Look=old.Look;
                    pos.Material=old.Material;pos.MaterialOpacity=old.MaterialOpacity;pos.FollowsLibrarySurface=old.FollowsLibrarySurface;}
                notice.Text=L("Не удалось сохранить цвета.","Could not save the colors.");return;
            }
            ApplyTheme();redraw();notice.Text=String.Format(L("Палитра применена к {0} виджетам.","Palette applied to {0} widgets."),ids.Length);
        });
        paint.Name="SlotWallpaperApplyPalette";box.Children.Add(paint);box.Children.Add(notice);
        return box;
    }
    void CheckWallpaperFitTools(){
        var pixels=new byte[40*40*4];
        for(int y=0;y<40;y++)for(int x=0;x<40;x++){
            int i=(y*40+x)*4;byte v=(byte)(x<20?19:(x+y)%2==0?248:5);
            pixels[i]=pixels[i+1]=pixels[i+2]=v;pixels[i+3]=255;
        }
        var image=BitmapSource.Create(40,40,96,96,PixelFormats.Bgra32,null,pixels,160);
        var sample=new WallpaperSample(image,1);var desktop=new Rect(0,0,400,400);
        var at=new Rect(300,130,44,55);
        var result=RecommendWallpaperPosition(sample,desktop,desktop,at,new Rect[0]);
        var barrier=new Rect(0,0,190,400);
        var safe=RecommendWallpaperPosition(sample,desktop,desktop,at,new[]{barrier});
        CheckStudio(result.X<190&&desktop.Contains(result)&&!barrier.IntersectsWith(new Rect(safe,at.Size)),
            "Wallpaper recommendations prefer quiet regions, avoid other widgets and stay on the original monitor");
        var plans=WallpaperColorPlans(sample.Accent());
        CheckStudio(plans.Length==3&&plans.All(x=>x.Length==3)&&plans.Select(x=>WallpaperFitHex(x[2])).Distinct().Count()==3,
            "Wallpaper yields three readable, distinct color schemes");
    }
}
