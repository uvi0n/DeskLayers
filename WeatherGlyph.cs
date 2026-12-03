using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

public partial class Desk {
    enum WeatherGlyphKind {Unknown,Sun,Moon,PartlyDay,PartlyNight,Cloud,Rain,Snow,Fog,Storm}
    Image liveWeatherGlyph;
    static readonly Geometry weatherCloudShape=WeatherShape("M7,25 C3,25 1,23 1,20 C1,17 4,14 7,14 C8,10 11,7 15,7 C20,7 23,10 24,14 C28,14 31,16 31,20 C31,23 28,25 25,25 Z");
    static readonly Geometry weatherMoonShape=WeatherShape("M21,3 C15,5 12,12 15,18 C18,24 24,26 29,22 C26,29 18,32 11,27 C4,23 2,15 7,8 C10,4 16,2 21,3 Z");
    static readonly Geometry weatherRayShape=WeatherShape("M16,2 L16,5 M16,27 L16,30 M2,16 L5,16 M27,16 L30,16 M6,6 L8,8 M24,24 L26,26 M6,26 L8,24 M24,8 L26,6");
    static readonly Geometry weatherRainShape=WeatherShape("M8,25 L6,30 M17,25 L15,31 M25,25 L23,30");
    static readonly Geometry weatherSnowShape=WeatherShape("M8,24 L8,30 M5.4,25.5 L10.6,28.5 M5.4,28.5 L10.6,25.5 M17,26 L17,32 M14.4,27.5 L19.6,30.5 M14.4,30.5 L19.6,27.5 M25,24 L25,30 M22.4,25.5 L27.6,28.5 M22.4,28.5 L27.6,25.5");
    static readonly Geometry weatherFogShape=WeatherShape("M4,24 L28,24 M8,28 L25,28 M4,31 L21,31");
    static readonly Geometry weatherStormShape=WeatherShape("M17,20 L24,20 20,25 24,25 15,32 17,26 13,26 Z");
    static readonly Geometry weatherUnknownShape=WeatherShape("M12,16 L20,16");
    static Geometry WeatherShape(string path){var shape=Geometry.Parse(path);shape.Freeze();return shape;}
    static Pen WeatherPen(Brush color,double thickness){
        return new Pen(color,thickness){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
    }
    static WeatherGlyphKind ClassifyWeather(int? code,bool? isDay){
        switch(code.GetValueOrDefault(-1)){
            case 0:return !isDay.HasValue?WeatherGlyphKind.Unknown:isDay.Value?WeatherGlyphKind.Sun:WeatherGlyphKind.Moon;
            case 1:case 2:return !isDay.HasValue?WeatherGlyphKind.Cloud:isDay.Value?WeatherGlyphKind.PartlyDay:WeatherGlyphKind.PartlyNight;
            case 3:return WeatherGlyphKind.Cloud;
            case 45:case 48:return WeatherGlyphKind.Fog;
            case 51:case 53:case 55:case 56:case 57:case 61:case 63:case 65:case 66:case 67:case 80:case 81:case 82:return WeatherGlyphKind.Rain;
            case 71:case 73:case 75:case 77:case 85:case 86:return WeatherGlyphKind.Snow;
            case 95:case 96:case 97:case 99:return WeatherGlyphKind.Storm;
            default:return WeatherGlyphKind.Unknown;
        }
    }
    static WeatherGlyphKind DisplayWeather(Profile profile,DateTime utcNow){
        if(profile==null||profile.Updated==DateTime.MinValue||utcNow-profile.Updated.ToUniversalTime()>TimeSpan.FromHours(2))return WeatherGlyphKind.Unknown;
        return ClassifyWeather(profile.WeatherCode,profile.WeatherIsDay);
    }
    static string WeatherDescription(WeatherGlyphKind kind){
        switch(kind){
            case WeatherGlyphKind.Sun:return L("Ясно, день","Clear, daytime");
            case WeatherGlyphKind.Moon:return L("Ясно, ночь","Clear, nighttime");
            case WeatherGlyphKind.PartlyDay:return L("Переменная облачность, день","Partly cloudy, daytime");
            case WeatherGlyphKind.PartlyNight:return L("Переменная облачность, ночь","Partly cloudy, nighttime");
            case WeatherGlyphKind.Cloud:return L("Облачно","Cloudy");
            case WeatherGlyphKind.Rain:return L("Дождь","Rain");
            case WeatherGlyphKind.Snow:return L("Снег","Snow");
            case WeatherGlyphKind.Fog:return L("Туман","Fog");
            case WeatherGlyphKind.Storm:return L("Гроза","Thunderstorm");
            default:return L("Нет актуальных данных о погоде","Current conditions unavailable");
        }
    }
    static bool TryCurrentWeather(Dictionary<string,object> response,out double temperature,out int? code,out bool? isDay){
        temperature=0;code=null;isDay=null;object value;
        if(response==null||!response.TryGetValue("current",out value))return false;
        var current=value as Dictionary<string,object>;
        if(current==null||!current.TryGetValue("temperature_2m",out value)||value==null||
           !Double.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out temperature)||
           Double.IsNaN(temperature)||Double.IsInfinity(temperature))return false;
        int n;
        if(current.TryGetValue("weather_code",out value)&&value!=null&&Int32.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Integer,CultureInfo.InvariantCulture,out n))code=n;
        if(current.TryGetValue("is_day",out value)&&value!=null&&Int32.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Integer,CultureInfo.InvariantCulture,out n)&&(n==0||n==1))isDay=n==1;
        return true;
    }
    static Brush WeatherTone(string custom,string light,string dark,bool onLight){
        return ColorBrush(custom??(onLight?light:dark));
    }

    static readonly string[] weatherArtStyleKeys={"classic","outline","pixel"};
    static string WeatherArtStyle(Placement pos){
        var style=pos==null||pos.Look==null?null:pos.Look.WeatherIconStyle;
        return Array.IndexOf(weatherArtStyleKeys,style)<0?"classic":style;
    }
    static string WeatherArtStyleName(string style){
        return style=="outline"?L("Контур","Outline"):style=="pixel"?L("Пиксель","Pixel"):L("Классика","Classic");
    }
    static readonly Geometry weatherOutlineCloud=WeatherShape("M9,22 C4,22 2,19.5 2,16.3 C2,12.7 5,10.3 8.7,10.3 C10.4,6.6 13.3,4.4 17,4.4 C21.4,4.4 25.2,7.9 25.8,12 C28.4,12.5 30,14.4 30,17.1 C30,20 27.7,22 24.7,22 Z");
    static readonly Geometry weatherOutlineMoon=WeatherShape("M22.2,4.3 C14.1,4.6 9.2,10.7 9.2,17.4 C9.2,23.5 14,28 20,28 C23.5,28 26.4,26.8 28.5,24.5 C24,24.8 20.2,22.4 18.5,18.3 C16.2,12.9 17.6,8.1 22.2,4.3 Z");
    static readonly Geometry weatherOutlineDrops=WeatherShape("M8.5,22.4 C7.7,24 6.7,25.1 6.7,26.3 A1.8,1.8 0 0 0 10.3,26.3 C10.3,25.1 9.3,24 8.5,22.4 Z M16,24.5 C15.2,26.1 14.2,27.2 14.2,28.4 A1.8,1.8 0 0 0 17.8,28.4 C17.8,27.2 16.8,26.1 16,24.5 Z M23.5,22.4 C22.7,24 21.7,25.1 21.7,26.3 A1.8,1.8 0 0 0 25.3,26.3 C25.3,25.1 24.3,24 23.5,22.4 Z");
    static readonly Geometry weatherOutlineSnow=WeatherShape("M16,21 L16,30 M12.1,23.25 L19.9,27.75 M12.1,27.75 L19.9,23.25 M6,23.8 L6,27.2 M4.3,25.5 L7.7,25.5 M26,23.8 L26,27.2 M24.3,25.5 L27.7,25.5");
    static readonly Geometry weatherOutlineMist=WeatherShape("M4,23.5 L10,23.5 M13,23.5 L27,23.5 M7.5,27 L21,27 M24,27 L29,27 M4.5,30.5 L15.5,30.5");
    static readonly Geometry weatherOutlineBolt=WeatherShape("M18.5,18.5 L13,24.8 17.5,24.8 14.2,30.3 23,23.6 18.6,23.6 21.6,18.5 Z");
    static readonly Geometry weatherOutlineQuestion=WeatherShape("M12.4,12 C12.8,7.5 20.5,7.5 20.5,12 C20.5,15.2 16.1,15.2 16.1,18.8");
    static void OutlineWeatherSun(DrawingContext dc,Brush tone){
        dc.DrawEllipse(null,WeatherPen(tone,1.8),new Point(16,16),7.4,7.4);
        dc.DrawGeometry(null,WeatherPen(tone,1.7),weatherRayShape);
    }
    static void OutlineWeather(DrawingContext dc,WeatherGlyphKind kind,Brush sun,Brush moon,Brush cloud,Brush wet,Brush flake,Brush neutral,Brush flash){
        if(kind==WeatherGlyphKind.Unknown){
            dc.DrawEllipse(null,WeatherPen(neutral,1.65),new Point(16,16),12,12);
            dc.DrawGeometry(null,WeatherPen(neutral,1.9),weatherOutlineQuestion);dc.DrawEllipse(neutral,null,new Point(16,23),1,1);return;
        }
        if(kind==WeatherGlyphKind.Sun){OutlineWeatherSun(dc,sun);return;}
        if(kind==WeatherGlyphKind.Moon){
            dc.DrawGeometry(null,WeatherPen(moon,1.8),weatherOutlineMoon);
            dc.DrawEllipse(moon,null,new Point(26,9),1.2,1.2);dc.DrawEllipse(moon,null,new Point(28.6,14),.75,.75);return;
        }
        bool partial=kind==WeatherGlyphKind.PartlyDay||kind==WeatherGlyphKind.PartlyNight;
        if(partial){
            // Trim the background to a gap behind the cloud; monochrome remains distinguishable.
            dc.PushClip(WeatherShape("M0,0 L31,0 31,9 16,9 11,13 11,17 0,17 Z"));
            dc.PushTransform(new MatrixTransform(.68,0,0,.68,0,0));
            if(kind==WeatherGlyphKind.PartlyDay)OutlineWeatherSun(dc,sun);else dc.DrawGeometry(null,WeatherPen(moon,2.2),weatherOutlineMoon);
            dc.Pop();dc.Pop();
            dc.PushTransform(new MatrixTransform(.76,0,0,.76,8,7.1));
        }else dc.PushTransform(new MatrixTransform(.93,0,0,kind==WeatherGlyphKind.Cloud?1:.75,1,kind==WeatherGlyphKind.Cloud?4:2.5));
        dc.DrawGeometry(null,WeatherPen(cloud,2),weatherOutlineCloud);dc.Pop();
        if(kind==WeatherGlyphKind.Rain)dc.DrawGeometry(wet,null,weatherOutlineDrops);
        else if(kind==WeatherGlyphKind.Snow)dc.DrawGeometry(null,WeatherPen(flake,1.45),weatherOutlineSnow);
        else if(kind==WeatherGlyphKind.Fog)dc.DrawGeometry(null,WeatherPen(neutral,1.65),weatherOutlineMist);
        else if(kind==WeatherGlyphKind.Storm)dc.DrawGeometry(flash,null,weatherOutlineBolt);
    }
    static Geometry WeatherPixels(params string[] rows){
        var result=new GeometryGroup();
        for(int y=0;y<rows.Length;y++)
            for(int x=0;x<rows[y].Length;x++)
                if(rows[y][x]=='#')result.Children.Add(new RectangleGeometry(new Rect(2*x,2*y,2,2)));
        result.Freeze();return result;
    }
    static readonly Geometry weatherPixelSun=WeatherPixels(
        "...#...#...#","....#..#..#",".............",".#....###....#","..#..#####..#",".....#####","##...#####...##",
        ".....#####","..#..#####..#",".#....###....#",".............","....#..#..#","...#...#...#");
    static readonly Geometry weatherPixelMoon=WeatherPixels(
        ".......###.....","......####..#..",".....####......","....#####....#.","...#####.......","...#####.......",
        "...######......","...########..#.","....##########.",".....########..","......######...",".......####....");
    static readonly Geometry weatherPixelCloud=WeatherPixels(
        "......####",".....######","....########","....#########",
        "..############",".##############",".##############","..############");
    static readonly Geometry weatherPixelSmallCloud=WeatherPixels(
        ".....###","....#####","...#######",".##########","############",".##########");
    static readonly Geometry weatherPixelRain=WeatherPixels(
        "...#....#...#","...#....#...#","..#....#...#","..#....#...#");
    static readonly Geometry weatherPixelSnow=WeatherPixels(
        "....#.......#","...###..#..###","....#..###..#","........#");
    static readonly Geometry weatherPixelMist=WeatherPixels(
        ".#######..#####","....######","#..####..######");
    static readonly Geometry weatherPixelBolt=WeatherPixels(
        ".......####","......####",".....#####",".......####","......###",".....##");
    static readonly Geometry weatherPixelUnknown=WeatherPixels(
        ".....######","....########","...##......##","..##..###...##","..##..#..#..##","..##....#...##","..##...#....##",
        "..##........##","..##...#....##","...##......##","....########",".....######");
    static void PixelWeatherDraw(DrawingContext dc,Geometry geometry,Brush tone,double x,double y){
        dc.PushTransform(new TranslateTransform(x,y));dc.DrawGeometry(tone,null,geometry);dc.Pop();
    }
    static void PixelWeather(DrawingContext dc,WeatherGlyphKind kind,Brush sun,Brush moon,Brush cloud,Brush wet,Brush flake,Brush neutral,Brush flash){
        if(kind==WeatherGlyphKind.Unknown){PixelWeatherDraw(dc,weatherPixelUnknown,neutral,0,4);return;}
        if(kind==WeatherGlyphKind.Sun){PixelWeatherDraw(dc,weatherPixelSun,sun,2,4);return;}
        if(kind==WeatherGlyphKind.Moon){PixelWeatherDraw(dc,weatherPixelMoon,moon,2,4);return;}
        if(kind==WeatherGlyphKind.PartlyDay||kind==WeatherGlyphKind.PartlyNight){
            dc.PushClip(WeatherShape("M0,0 L30,0 30,11 19,11 15,13 13,16 8,16 8,22 0,22 Z"));
            dc.PushTransform(new ScaleTransform(.8,.8));
            PixelWeatherDraw(dc,kind==WeatherGlyphKind.PartlyDay?weatherPixelSun:weatherPixelMoon,kind==WeatherGlyphKind.PartlyDay?sun:moon,0,0);
            dc.Pop();dc.Pop();PixelWeatherDraw(dc,weatherPixelSmallCloud,cloud,8,15);return;
        }
        PixelWeatherDraw(dc,weatherPixelCloud,cloud,0,kind==WeatherGlyphKind.Cloud?8:4);
        if(kind==WeatherGlyphKind.Rain)PixelWeatherDraw(dc,weatherPixelRain,wet,0,21);
        else if(kind==WeatherGlyphKind.Snow)PixelWeatherDraw(dc,weatherPixelSnow,flake,0,22);
        else if(kind==WeatherGlyphKind.Fog)PixelWeatherDraw(dc,weatherPixelMist,neutral,0,23);
        else if(kind==WeatherGlyphKind.Storm)PixelWeatherDraw(dc,weatherPixelBolt,flash,0,20);
    }
    void AddWeatherGlyphOptions(StackPanel host,Placement draft,Action redraw){
        host.Children.Add(StudioTitle(L("Стиль значков погоды","Weather icon style"),15));
        var row=new WrapPanel{Name="WeatherIconStyleChoices",Margin=new Thickness(0,4,0,10)};
        host.Children.Add(row);var options=new List<Button>();
        Action paint=()=>{
            var selected=WeatherArtStyle(draft);
            var custom=WidgetColor(draft,"unified-ink")??WidgetColor(draft,"weather-icon");
            string theme=WidgetTheme(draft);bool onLight=theme=="Paper"||theme=="Sorbet";
            foreach(var button in options){
                bool active=Equals(button.Tag,selected);
                button.Background=active?StudioSelected:StudioPanel;
                button.BorderBrush=active?StudioMint:StudioEdge;
                AutomationProperties.SetItemStatus(button,active?L("Выбрано","Selected"):"");
                var content=(StackPanel)button.Content;var icons=(StackPanel)content.Children[0];
                var states=new[]{WeatherGlyphKind.Sun,WeatherGlyphKind.Rain,WeatherGlyphKind.Snow};
                for(int i=0;i<icons.Children.Count;i++)((Image)icons.Children[i]).Source=WeatherArt(states[i],custom,onLight,(string)button.Tag);
            }
        };
        foreach(string value in weatherArtStyleKeys){
            string style=value;var title=WeatherArtStyleName(style);
            var button=StudioButton(title,()=>{
                draft.Look.WeatherIconStyle=style;paint();if(redraw!=null)redraw();
            });
            button.Name="WeatherIconStyle"+Char.ToUpperInvariant(style[0])+style.Substring(1);
            button.Tag=style;button.Margin=new Thickness(0,0,7,5);button.Padding=new Thickness(9,7,9,7);
            var content=new StackPanel();var icons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            for(int i=0;i<3;i++)icons.Children.Add(new Image{Width=22,Height=22,Margin=new Thickness(2,0,2,0),IsHitTestVisible=false});
            content.Children.Add(icons);
            var caption=Label(title,12,StudioText);caption.HorizontalAlignment=HorizontalAlignment.Center;content.Children.Add(caption);
            button.Content=content;AutomationProperties.SetName(button,title);
            options.Add(button);row.Children.Add(button);
        }
        paint();
    }


    static byte[] RenderWeatherFixture(DrawingImage artwork){
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())dc.DrawImage(artwork,new Rect(0,0,64,64));
        var raster=new System.Windows.Media.Imaging.RenderTargetBitmap(64,64,96,96,PixelFormats.Pbgra32);
        raster.Render(visual);var pixels=new byte[64*64*4];raster.CopyPixels(pixels,256,0);return pixels;
    }
    void CheckWeatherArtworkStyles(){
        var states=(WeatherGlyphKind[])Enum.GetValues(typeof(WeatherGlyphKind));
        foreach(var state in states){
            var signatures=new HashSet<string>();
            foreach(string style in weatherArtStyleKeys){
                var graphic=WeatherArt(state,null,false,style);var pixels=RenderWeatherFixture(graphic);int solid=0;
                for(int i=3;i<pixels.Length;i+=4)if(pixels[i]>=220)solid++;
                CheckStudio(graphic.IsFrozen&&graphic.Width>=32&&graphic.Width<=33&&graphic.Height>=32&&graphic.Height<=33&&solid>30,"Weather vector renders: "+style+" / "+state);
                CheckStudio(signatures.Add(Convert.ToBase64String(pixels)),"Weather styles have distinct artwork: "+style+" / "+state);
                var custom=RenderWeatherFixture(WeatherArt(state,"#FE19A1",true,style));bool hasTint=false;
                for(int i=0;i<custom.Length;i+=4)if(custom[i+3]>=250&&custom[i+2]>=248&&custom[i+1]<=26&&custom[i]>=156){hasTint=true;break;}
                CheckStudio(hasTint,"Weather custom tint remains active: "+style+" / "+state);
            }
        }
        var original=new Placement();
        var draft=original.Draft();var host=new StackPanel();int renders=0;
        AddWeatherGlyphOptions(host,draft,()=>renders++);
        var row=(WrapPanel)host.Children[1];var pixel=(Button)row.Children[2];
        pixel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(row.Children.Count==3&&renders==1&&WeatherArtStyle(draft)=="pixel"&&WeatherArtStyle(original)=="classic"&&
            WeatherArtStyle(json.Deserialize<Placement>(json.Serialize(draft)))=="pixel","Weather style picker updates only the draft and remembers the chosen set");
        var testGlyph=NewWeatherGlyph();PaintWeatherGlyph(testGlyph,original);var first=testGlyph.Source;
        PaintWeatherGlyph(testGlyph,draft);
        CheckStudio(testGlyph.Source!=first&&testGlyph.Tag.ToString().Contains("|pixel|"),"Live weather image uses placement-specific style when refreshed");
        var preview=DraftPreview("weather",draft,true,true,true);Image previewGlyph=null;
        foreach(var node in DraftPreviewNodes(preview)){
            var img=node as Image;if(img!=null&&img.Name=="WeatherConditionGlyph"){previewGlyph=img;break;}
        }
        CheckStudio(previewGlyph!=null&&Equals(previewGlyph.Tag,testGlyph.Tag),"Live and preview use the identical preset, theme, color and condition");
        draft.Look.WeatherIconStyle="invalid";
        CheckStudio(WeatherArtStyle(draft)=="classic","Unknown persisted weather style falls back to original artwork");
    }

    static DrawingImage WeatherArt(WeatherGlyphKind kind,string custom,bool onLight,string style="classic"){
        var sun=WeatherTone(custom,"#A9560B","#FFC45A",onLight);
        var moon=WeatherTone(custom,"#505EAC","#B5C9FF",onLight);
        var cloud=WeatherTone(custom,"#57768E","#B9D2E5",onLight);
        var wet=WeatherTone(custom,"#1265AE","#69BFFF",onLight);
        var flake=WeatherTone(custom,"#317193","#A7E5F3",onLight);
        var neutral=WeatherTone(custom,"#626B73","#A1AFBC",onLight);
        var flash=WeatherTone(custom,"#9D5410","#FED263",onLight);
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,32,32));
            if(style=="outline")OutlineWeather(dc,kind,sun,moon,cloud,wet,flake,neutral,flash);
            else if(style=="pixel")PixelWeather(dc,kind,sun,moon,cloud,wet,flake,neutral,flash);
            else if(kind==WeatherGlyphKind.Unknown){
                dc.DrawEllipse(null,WeatherPen(neutral,1.8),new Point(16,16),10,10);
                dc.DrawGeometry(null,WeatherPen(neutral,2),weatherUnknownShape);
            }else if(kind==WeatherGlyphKind.Sun){
                dc.DrawEllipse(sun,null,new Point(16,16),7.8,7.8);dc.DrawGeometry(null,WeatherPen(sun,2),weatherRayShape);
            }else if(kind==WeatherGlyphKind.Moon){
                dc.DrawGeometry(moon,null,weatherMoonShape);dc.DrawEllipse(moon,null,new Point(25,6),1.5,1.5);dc.DrawEllipse(moon,null,new Point(29,12),1.1,1.1);
            }else if(kind==WeatherGlyphKind.PartlyDay||kind==WeatherGlyphKind.PartlyNight){
                var sky=kind==WeatherGlyphKind.PartlyDay?sun:moon;
                dc.PushTransform(new MatrixTransform(.68,0,0,.68,0,-1));
                if(kind==WeatherGlyphKind.PartlyDay){dc.DrawEllipse(sky,null,new Point(16,16),7.8,7.8);dc.DrawGeometry(null,WeatherPen(sky,2.4),weatherRayShape);}
                else dc.DrawGeometry(sky,null,weatherMoonShape);
                dc.Pop();
                dc.PushTransform(new MatrixTransform(.79,0,0,.79,7,8));
                dc.DrawGeometry(custom==null?cloud:null,custom==null?null:WeatherPen(cloud,2),weatherCloudShape);
                dc.Pop();
            }else{
                bool plain=kind==WeatherGlyphKind.Cloud;
                dc.PushTransform(new MatrixTransform(.93,0,0,plain?.93:.74,1,plain?1:2));
                dc.DrawGeometry(cloud,null,weatherCloudShape);dc.Pop();
                if(kind==WeatherGlyphKind.Rain)dc.DrawGeometry(null,WeatherPen(wet,2.05),weatherRainShape);
                else if(kind==WeatherGlyphKind.Snow)dc.DrawGeometry(null,WeatherPen(flake,1.3),weatherSnowShape);
                else if(kind==WeatherGlyphKind.Fog)dc.DrawGeometry(null,WeatherPen(neutral,1.55),weatherFogShape);
                else if(kind==WeatherGlyphKind.Storm)dc.DrawGeometry(flash,null,weatherStormShape);
            }
        }
        var image=new DrawingImage(drawing);image.Freeze();return image;
    }
    static Image NewWeatherGlyph(){
        return new Image{Name="WeatherConditionGlyph",Width=36,Height=36,Stretch=Stretch.Uniform,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,9,0)};
    }
    void PaintWeatherGlyph(Image image,Placement look){
        if(image==null)return;
        var kind=DisplayWeather(p,DateTime.UtcNow);
        string theme=WidgetTheme(look),custom=WidgetColor(look,"unified-ink")??WidgetColor(look,"weather-icon");
        string style=WeatherArtStyle(look);
        var key=kind.ToString()+"|"+style+"|"+theme+"|"+custom;
        if(!Equals(image.Tag,key)){
            image.Tag=key;image.Source=WeatherArt(kind,custom,theme=="Paper"||theme=="Sorbet",style);
            string description=WeatherDescription(kind);image.ToolTip=description;AutomationProperties.SetName(image,description);
        }
        image.Visibility=ShowIf(WidgetPart(look,"weather-icon"));
    }
}
