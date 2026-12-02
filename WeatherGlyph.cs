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
    static DrawingImage WeatherArt(WeatherGlyphKind kind,string custom,bool onLight){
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
            if(kind==WeatherGlyphKind.Unknown){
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
        var key=kind.ToString()+"|"+theme+"|"+custom;
        if(!Equals(image.Tag,key)){
            image.Tag=key;image.Source=WeatherArt(kind,custom,theme=="Paper"||theme=="Sorbet");
            string description=WeatherDescription(kind);image.ToolTip=description;AutomationProperties.SetName(image,description);
        }
        image.Visibility=ShowIf(WidgetPart(look,"weather-icon"));
    }
}
