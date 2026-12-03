using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

public partial class Desk {
    public sealed class WallpaperCardSpec {
        public readonly string Key,Category,TitleRu,TitleEn,DescriptionRu,DescriptionEn,TintA,TintB,TintC,Motif,BackdropKey;
        public WallpaperCardSpec(string key,string category,string titleRu,string titleEn,string descriptionRu,string descriptionEn,
            string a,string b,string c,string motif,string backdropKey=null){
            Key=key;Category=category;TitleRu=titleRu;TitleEn=titleEn;DescriptionRu=descriptionRu;DescriptionEn=descriptionEn;
            TintA=a;TintB=b;TintC=c;Motif=motif;BackdropKey=backdropKey??key;
        }
        public string Title{get{return L(TitleRu,TitleEn);}}
        public string Description{get{return L(DescriptionRu,DescriptionEn);}}
    }
    static readonly WallpaperCardSpec[] WallpaperCards={
        new WallpaperCardSpec("shore","static","Тихий берег","Quiet shore","Холодный синий, туман и мягкие волны.","Cool blue, mist, and gentle waves.","#142E46","#346887","#C2DDEB","shore"),
        new WallpaperCardSpec("graphite","static","Графит","Graphite","Спокойный тёмный фон для ярких виджетов.","A quiet dark background for bright widgets.","#151C27","#323746","#8490A6","graphite"),
        new WallpaperCardSpec("dawn","static","Ранний свет","First light","Абрикосовый свет на лавандовом горизонте.","Apricot light over a lavender horizon.","#3C3259","#A46883","#FFCCA7","dawn"),
        new WallpaperCardSpec("moon","static","Лунная долина","Moonlit valley","Тёмный мягкий фон с луной и звёздами.","A quiet dark background with a moon and stars.","#111B31","#263B5D","#B8D9FA","moon"),
        new WallpaperCardSpec("moss","static","Мох и туман","Moss and mist","Спокойные зелёные слои для светлого текста.","Quiet green layers for light text.","#112824","#34584C","#B7CEC0","shore"),
        new WallpaperCardSpec("ink-rings","static","Чернильные кольца","Ink rings","Почти чёрный фон с тонким янтарным кольцом справа.","Near-black with a thin amber ring on the right.","#0A0C13","#1C1925","#F2AF71","eclipse"),
        new WallpaperCardSpec("cobalt-rings","static","Кобальтовый свет","Cobalt light","Холодный синий акцент без шума по краям.","A cool blue highlight with quiet edges.","#07142B","#13336A","#79CEFA","eclipse"),
        new WallpaperCardSpec("violet-fold","static","Складки индиго","Indigo folds","Мягкие лиловые ленты на тёмном фоне.","Soft lilac ribbons against a dark background.","#131128","#302454","#B4A3F2","folds"),
        new WallpaperCardSpec("copper-fold","static","Медные ленты","Copper ribbons","Тёплый градиент с полупрозрачными складками.","Warm gradient with translucent folds.","#191019","#673739","#FFB59A","folds"),
        new WallpaperCardSpec("blueprint","static","Чертёж","Blueprint","Сдержанная синяя сетка и геометрические контуры.","A restrained blue grid and geometric outlines.","#081825","#1A3D56","#78C9E1","grid"),
        new WallpaperCardSpec("jade-grid","static","Нефритовая сетка","Jade grid","Глубокий зелёный, разметка и мягкий свет.","Deep green with subtle markings and a soft glow.","#071D1D","#17514A","#91E5C0","grid"),
        new WallpaperCardSpec("paper-dune","static","Бумажные дюны","Paper dunes","Светлые песочные слои для тёмных виджетов.","Pale sand layers for dark widgets.","#B68766","#E1B78B","#FFF4D5","dune"),
        new WallpaperCardSpec("dusty-dune","static","Розовая пустыня","Rose desert","Тихий закат с тёплыми розовыми слоями.","A quiet sunset with warm rose layers.","#442641","#8A5064","#EEA984","dune"),
        new WallpaperCardSpec("aurora","animated","Северное сияние","Northern lights","Мягкое движение бирюзы и фиолетового света.","Soft teal and violet light in motion.","#13203B","#304483","#69E8C4","aurora"),
        new WallpaperCardSpec("orbit","animated","Орбита","Orbit","Синие орбиты и светящееся ядро.","Blue orbits around a luminous core.","#161C39","#3B50A2","#A1BBF9","orbit"),
        new WallpaperCardSpec("embers","animated","Тёплый шлейф","Ember trail","Медленные переливы тёплого света.","Slowly shifting warm light.","#31273E","#96505E","#F9AE82","embers"),
        new WallpaperCardSpec("minimal","preset","Чистый стол","Clean desktop","Часы и погода на спокойном фоне.","Clock and weather on a quiet background.","#202B38","#365261","#B5D9D4","shore","shore"),
        new WallpaperCardSpec("work","preset","Рабочий день","Workday","Задачи, календарь и часы на одной схеме.","Tasks, calendar, and clock in one layout.","#252F42","#4C6490","#BDBDEA","graphite","graphite"),
        new WallpaperCardSpec("music","preset","Музыкальный уголок","Music corner","Плеер и часы на фоне северного сияния.","Music and clock over northern lights.","#212446","#5E5DA6","#9CE7C1","aurora","aurora"),
        new WallpaperCardSpec("night","preset","Вечерний стол","After hours","Музыка, заметка и погода на лунном фоне.","Music, a note and weather over the moonlit valley.","#111B31","#263B5D","#B8D9FA","moon","moon"),
        new WallpaperCardSpec("stream","preset","Стрим-уголок","Stream corner","Музыка, микшер Windows и часы на темно-синем фоне.","Music, the Windows mixer, and a clock over a dark blue backdrop.","#07142B","#13336A","#79CEFA","eclipse","cobalt-rings"),
        new WallpaperCardSpec("economy","preset","Рынок и погода","Markets and weather","Курсы, погода и часы на нефритовой сетке.","Exchange rates, weather, and a clock over a jade grid.","#071D1D","#17514A","#91E5C0","grid","jade-grid")
    };
    static WallpaperCardSpec FindWallpaperCard(string key){return WallpaperCards.FirstOrDefault(x=>x.Key==key);}
    static string WallpaperCategoryCaption(string category){
        return category=="static"?L("Статичные","Static"):category=="animated"?L("Анимированные","Animated"):
            category=="preset"?L("Готовые раскладки","Ready-made layouts"):L("Все","All");
    }
    static Color WallpaperAlpha(string color,byte alpha){
        var c=ColorBrush(color).Color;return Color.FromArgb(alpha,c.R,c.G,c.B);
    }
    static Brush WallpaperLinear(string a,string b,Point start,Point end){
        return new LinearGradientBrush(ColorBrush(a).Color,ColorBrush(b).Color,start,end);
    }
    static RadialGradientBrush WallpaperGlow(string color,byte opacity){
        var brush=new RadialGradientBrush(WallpaperAlpha(color,opacity),WallpaperAlpha(color,0));
        brush.GradientStops.Insert(1,new GradientStop(WallpaperAlpha(color,(byte)(opacity/2)),.48));return brush;
    }
    static void WallpaperRidge(DrawingContext dc,string path,Brush fill,Brush stroke=null,double weight=1){
        dc.DrawGeometry(fill,stroke==null?null:new Pen(stroke,weight),Geometry.Parse(path));
    }
    static Brush WallpaperCardBrush(WallpaperCardSpec entry){
        if(entry==null)return StudioNeutral;
        var scene=new DrawingGroup();
        using(var dc=scene.Open()){
            var basePaint=new LinearGradientBrush{StartPoint=new Point(.02,.04),EndPoint=new Point(.94,.89)};
            basePaint.GradientStops.Add(new GradientStop(ColorBrush(entry.TintA).Color,0));
            basePaint.GradientStops.Add(new GradientStop(ColorBrush(entry.TintB).Color,.7));
            basePaint.GradientStops.Add(new GradientStop(ColorBrush(entry.TintA).Color,1));
            dc.DrawRectangle(basePaint,null,new Rect(0,0,480,250));
            dc.PushClip(new RectangleGeometry(new Rect(0,0,480,250)));
            var haze=WallpaperGlow(entry.TintC,134);
            if(entry.Motif=="eclipse"){
                dc.DrawEllipse(WallpaperGlow(entry.TintC,102),null,new Point(330,115),171,136);
                var fine=new SolidColorBrush(WallpaperAlpha(entry.TintC,108));
                var softer=new SolidColorBrush(WallpaperAlpha(entry.TintC,42));
                var shade=ColorBrush(entry.TintA);
                dc.DrawEllipse(shade,new Pen(fine,2.1),new Point(333,113),75,75);
                dc.DrawEllipse(null,new Pen(softer,.7),new Point(333,113),82,82);
                WallpaperRidge(dc,"M 268,105 C 274,55 313,32 347,39",null,fine,2.6);
                dc.DrawEllipse(fine,null,new Point(413,74),2.5,2.5);
            }else if(entry.Motif=="folds"){
                dc.DrawEllipse(haze,null,new Point(373,158),205,187);
                WallpaperRidge(dc,"M 150,250 C 287,171 240,92 362,64 C 414,52 434,26 467,0 L 480,0 480,250 Z",
                    WallpaperLinear(entry.TintA,entry.TintB,new Point(.18,.67),new Point(.95,.12)));
                WallpaperRidge(dc,"M 216,250 C 297,181 287,104 376,87 C 433,76 439,39 480,30 L 480,250 Z",
                    new SolidColorBrush(WallpaperAlpha(entry.TintC,49)));
                WallpaperRidge(dc,"M 288,250 C 338,175 325,144 397,124 C 452,109 452,75 500,47 L 500,250 Z",
                    new SolidColorBrush(WallpaperAlpha(entry.TintA,148)));
                WallpaperRidge(dc,"M 218,250 C 297,184 282,107 376,87 C 435,74 439,38 480,30",null,
                    new SolidColorBrush(WallpaperAlpha(entry.TintC,105)),1.4);
            }else if(entry.Motif=="grid"){
                dc.DrawEllipse(WallpaperGlow(entry.TintC,74),null,new Point(375,116),151,116);
                var thin=new Pen(new SolidColorBrush(WallpaperAlpha(entry.TintC,31)),.7);
                for(int x=20;x<480;x+=20)dc.DrawLine(thin,new Point(x,0),new Point(x,250));
                for(int y=10;y<250;y+=20)dc.DrawLine(thin,new Point(0,y),new Point(480,y));
                var fine=new SolidColorBrush(WallpaperAlpha(entry.TintC,110));
                WallpaperRidge(dc,"M 285,171 L 333,84 402,84 440,153 411,205 337,205 Z",null,fine,1.1);
                WallpaperRidge(dc,"M 302,173 L 343,101 392,101 422,154 404,189 347,189 Z",null,fine,.8);
                dc.DrawEllipse(null,new Pen(fine,.9),new Point(371,150),30,30);
                dc.DrawEllipse(fine,null,new Point(371,150),2.4,2.4);
            }else if(entry.Motif=="dune"){
                dc.DrawEllipse(haze,null,new Point(379,77),185,142);
                dc.DrawEllipse(new SolidColorBrush(WallpaperAlpha(entry.TintC,171)),null,new Point(370,82),27,27);
                WallpaperRidge(dc,"M 0,187 C 98,190 135,122 220,124 C 328,127 372,159 480,116 L 480,250 0,250 Z",
                    new SolidColorBrush(WallpaperAlpha(entry.TintC,75)));
                WallpaperRidge(dc,"M 0,215 C 112,213 136,168 246,162 C 367,160 406,137 480,144 L 480,250 0,250 Z",
                    new SolidColorBrush(WallpaperAlpha(entry.TintB,198)));
                WallpaperRidge(dc,"M 0,241 C 86,184 171,202 271,201 C 358,201 415,179 480,184 L 480,250 0,250 Z",
                    new SolidColorBrush(WallpaperAlpha(entry.TintA,210)));
            }else if(entry.Motif=="graphite"){
                dc.DrawEllipse(haze,null,new Point(329,96),234,184);
                var edge=new SolidColorBrush(WallpaperAlpha(entry.TintC,112));
                for(int i=0;i<6;i++)WallpaperRidge(dc,"M "+(90+i*22)+",250 L "+(250+i*21)+",28 "+(480+i*13)+",28",null,edge,.8);
                var wash=new SolidColorBrush(WallpaperAlpha(entry.TintA,154));
                WallpaperRidge(dc,"M 0,250 L 169,56 420,56 265,250 Z",wash);
                WallpaperRidge(dc,"M 198,250 L 390,0 480,0 480,94 357,250 Z",new SolidColorBrush(WallpaperAlpha(entry.TintC,46)));
            }else if(entry.Motif=="orbit"){
                var thin=new Pen(new SolidColorBrush(WallpaperAlpha(entry.TintC,105)),1);
                dc.DrawEllipse(haze,null,new Point(282,110),202,150);
                dc.PushTransform(new RotateTransform(-18,282,110));
                for(int i=0;i<4;i++)dc.DrawEllipse(null,thin,new Point(282,110),79+i*24,23+i*10);
                dc.DrawEllipse(new SolidColorBrush(WallpaperAlpha(entry.TintC,200)),null,new Point(282,110),28,28);
                dc.DrawEllipse(Brushes.White,null,new Point(380,117),2.6,2.6);dc.Pop();
            }else if(entry.Motif=="aurora"||entry.Motif=="embers"){
                dc.DrawEllipse(haze,null,new Point(305,85),279,123);
                var lighter=new SolidColorBrush(WallpaperAlpha(entry.TintC,100));var soft=new SolidColorBrush(WallpaperAlpha(entry.TintC,57));
                WallpaperRidge(dc,"M -30,197 C 72,247 147,45 258,46 C 347,46 374,118 518,24 L 518,48 C 387,163 342,79 254,84 C 153,90 96,270 -30,226 Z",soft);
                WallpaperRidge(dc,"M -22,188 C 99,223 151,39 255,35 C 351,29 413,112 500,45",null,lighter,2.5);
                WallpaperRidge(dc,"M -22,215 C 99,250 157,64 272,68 C 354,68 412,152 503,71",null,soft,1.3);
                WallpaperRidge(dc,"M -12,235 C 106,252 165,98 278,101 C 345,102 423,164 507,107",null,soft,1.1);
                for(int i=0;i<21;i++){
                    double x=(i*127+13)%480,y=(i*37+7)%194,r=i%6==0?1.42:.75;
                    dc.DrawEllipse(new SolidColorBrush(WallpaperAlpha(entry.TintC,(byte)(72+i%4*22))),null,new Point(x,y),r,r);
                }
            }else{
                dc.DrawEllipse(haze,null,new Point(326,92),214,166);
                if(entry.Motif=="moon"){
                    for(int i=0;i<38;i++){
                        double x=(i*137+21)%480,y=(i*29+12)%132,r=i%7==0?1.38:.57;
                        dc.DrawEllipse(new SolidColorBrush(WallpaperAlpha(entry.TintC,(byte)(72+i%4*32))),null,new Point(x,y),r,r);
                    }
                    dc.DrawEllipse(new SolidColorBrush(WallpaperAlpha(entry.TintC,219)),null,new Point(337,76),29,29);
                    dc.DrawEllipse(new SolidColorBrush(WallpaperAlpha(entry.TintB,100)),null,new Point(327,89),5,4);
                    dc.DrawEllipse(new SolidColorBrush(WallpaperAlpha(entry.TintB,82)),null,new Point(350,70),7,6);
                }
                if(entry.Motif=="dawn")dc.DrawEllipse(new SolidColorBrush(WallpaperAlpha(entry.TintC,208)),null,new Point(335,102),32,32);
                WallpaperRidge(dc,"M 0,164 C 110,106 140,132 206,151 C 291,179 341,103 480,122 L 480,250 0,250 Z",
                    new SolidColorBrush(WallpaperAlpha(entry.TintC,66)));
                WallpaperRidge(dc,"M 0,190 C 75,142 139,168 197,190 C 278,218 381,130 480,149 L 480,250 0,250 Z",
                    new SolidColorBrush(WallpaperAlpha(entry.TintB,185)));
                WallpaperRidge(dc,"M 0,225 C 92,183 158,209 236,221 C 331,233 398,186 480,199 L 480,250 0,250 Z",
                    new SolidColorBrush(WallpaperAlpha(entry.TintA,224)));
                WallpaperRidge(dc,"M 0,209 C 116,151 184,221 287,195 C 365,175 411,163 480,172",
                    null,new SolidColorBrush(WallpaperAlpha(entry.TintC,85)),1.2);
            }
            dc.Pop();
        }
        scene.Freeze();var brush=new DrawingBrush(scene){Stretch=Stretch.UniformToFill};brush.Freeze();return brush;
    }
    static void WallpaperPresetWidgets(DrawingContext dc,WallpaperCardSpec entry){
        var fill=ColorBrush("#E11B2738");var ink=ColorBrush("#FFF5FC");var muted=ColorBrush(entry.TintC);var edge=new Pen(muted,1.25);
        var boxes=entry.Key=="minimal"?new[]{new Rect(35,42,158,66),new Rect(35,123,128,55)}:
            entry.Key=="work"?new[]{new Rect(31,43,161,116),new Rect(207,43,120,75),new Rect(343,43,98,54)}:
            entry.Key=="night"?new[]{new Rect(35,57,194,105),new Rect(267,69,158,115),new Rect(35,182,135,49)}:
            entry.Key=="stream"?new[]{new Rect(22,35,194,91),new Rect(260,94,168,122),new Rect(293,22,128,50)}:
            entry.Key=="economy"?new[]{new Rect(23,38,195,131),new Rect(272,27,135,47),new Rect(272,91,157,70)}:
            new[]{new Rect(35,57,199,112),new Rect(263,57,130,57)};
        for(int i=0;i<boxes.Length;i++){
            var rect=boxes[i];dc.DrawRoundedRectangle(fill,edge,rect,7,7);
            double x=rect.X+10,y=rect.Y+11;
            if((entry.Key=="music"||entry.Key=="night"||entry.Key=="stream")&&i==0){
                dc.DrawRoundedRectangle(WallpaperLinear(entry.TintC,entry.TintB,new Point(),new Point(1,1)),null,new Rect(x,y,45,46),5,5);x+=56;
            }
            int bars=i==0&&rect.Height>74?4:2;
            for(int j=0;j<bars;j++){
                if(entry.Key=="work"&&i==0)dc.DrawEllipse(j==0?muted:null,new Pen(muted,.8),new Point(x+4,y+3+j*18),3.7,3.7);
                double extra=entry.Key=="work"&&i==0?13:0;
                dc.DrawRoundedRectangle(j==0?ink:muted,null,new Rect(x+extra,y+j*18,Math.Min(68-j*8,rect.Right-x-extra-8),j==0?7:4),2,2);
            }
        }
    }
    FrameworkElement WallpaperCardArt(WallpaperCardSpec entry,bool animate){
        var preview=new Grid{Background=WallpaperCardBrush(entry),ClipToBounds=true,IsHitTestVisible=false};
        if(entry.Category=="preset"){
            var detail=new DrawingGroup();
            using(var dc=detail.Open()){
                dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,480,250));WallpaperPresetWidgets(dc,entry);
            }
            detail.Freeze();preview.Children.Add(new Rectangle{Fill=new DrawingBrush(detail){Stretch=Stretch.UniformToFill}});
        }
        if(entry.Category=="animated"&&animate&&SystemParameters.ClientAreaAnimation&&!IsDesignSelfTest){
            var glow=WallpaperGlow(entry.TintC,170);
            glow.Center=new Point(.5,.4);glow.GradientOrigin=new Point(.45,.44);
            var translate=new TranslateTransform(-.20,.04);glow.RelativeTransform=translate;
            var haze=new Rectangle{Fill=glow,Opacity=.48};preview.Children.Add(haze);
            var duration=TimeSpan.FromSeconds(entry.Motif=="orbit"?8.5:6.5);
            Action stop=()=>{translate.BeginAnimation(TranslateTransform.XProperty,null);haze.BeginAnimation(UIElement.OpacityProperty,null);};
            Action match=()=>{
                if(fullscreenPaused||!preview.IsVisible){stop();return;}
                var cycle=new DoubleAnimation(-.22,.25,duration){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,
                    EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
                translate.BeginAnimation(TranslateTransform.XProperty,cycle);
                haze.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(.25,.58,TimeSpan.FromSeconds(4.5)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
            };
            preview.Loaded+=(sender,args)=>{FullscreenActivityChanged-=match;FullscreenActivityChanged+=match;match();};
            preview.IsVisibleChanged+=(sender,args)=>{if(preview.IsLoaded)match();};
            preview.Unloaded+=(sender,args)=>{FullscreenActivityChanged-=match;stop();};
        }
        return preview;
    }

    static string WallpaperInstallLabel(WallpaperCardSpec spec){
        return spec.Category=="preset"?L("Раскладка","Layout"):spec.Category=="animated"?
            L("На рабочий стол…","Set wallpaper…"):L("На рабочий стол","Set wallpaper");
    }
    static string WallpaperInstallMessage(DesktopWallpaperInstallResult result,bool expectEngine){
        if(result.Success&&expectEngine)return L("Обои применены в Wallpaper Engine.","Wallpaper applied in Wallpaper Engine.");
        if(result.Success)return result.WallpaperEngineRunning?L("Фон отправлен на рабочий стол. Если поверх остались живые обои, проверь Wallpaper Engine.",
            "Wallpaper applied. If a live wallpaper still covers it, check Wallpaper Engine."):L("Обои установлены.","Wallpaper applied.");
        switch(result.Status){
            case DesktopWallpaperInstallStatus.InvalidImage:return L("Не удалось открыть это изображение. Выбери PNG, JPG или BMP.","Couldn't open the image. Choose a PNG, JPG or BMP.");
            case DesktopWallpaperInstallStatus.InvalidProject:return L("Выбери проект Wallpaper Engine, который уже установлен через Steam или добавлен вручную.","Choose a Wallpaper Engine project already installed through Steam or added locally.");
            case DesktopWallpaperInstallStatus.WallpaperEngineNotRunning:return L("Сначала запусти Wallpaper Engine, потом нажми ещё раз.","Start Wallpaper Engine and try again.");
            case DesktopWallpaperInstallStatus.WallpaperEngineUnverified:return L("Не удалось подтвердить, что Wallpaper Engine применил обои.","Couldn't confirm that Wallpaper Engine applied the wallpaper.");
            case DesktopWallpaperInstallStatus.WallpaperEngineRejected:return L("Wallpaper Engine не принял этот проект.","Wallpaper Engine couldn't open this project.");
            case DesktopWallpaperInstallStatus.LocalStorageError:return L("Не удалось сохранить файл обоев.","Couldn't save the wallpaper file.");
            case DesktopWallpaperInstallStatus.MonitorUnavailable:return L("Экран отключён. Выбери подключённый экран.","The selected display is disconnected. Choose a connected display.");
            case DesktopWallpaperInstallStatus.Busy:return L("Сначала дождись установки предыдущих обоев.","Wait for the previous wallpaper to finish applying.");
            default:return L("Windows не разрешила сменить фон.","Windows didn't let Slot change the wallpaper.");
        }
    }
    Border WallpaperLibraryCard(WallpaperCardSpec spec,Action open,Action apply){
        var body=new StackPanel();
        var art=new Grid{Height=139,ClipToBounds=true};art.Children.Add(WallpaperCardArt(spec,false));
        var pill=Label(WallpaperCategoryCaption(spec.Category),10,Brushes.White);pill.FontWeight=FontWeights.SemiBold;
        var fill=new Border{Child=pill,Background=ColorBrush("#DB1C2635"),CornerRadius=new CornerRadius(10),Padding=new Thickness(9,3,9,3),Margin=new Thickness(10,9,0,0),
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false};art.Children.Add(fill);
        body.Children.Add(art);
        var text=new StackPanel{Margin=new Thickness(12,9,12,10)};
        var caption=StudioTitle(spec.Title,16);caption.TextTrimming=TextTrimming.CharacterEllipsis;text.Children.Add(caption);
        var description=Label(spec.Description,11,StudioMuted);description.TextWrapping=TextWrapping.Wrap;description.MinHeight=35;text.Children.Add(description);
        var actions=new UniformGrid{Columns=2,Margin=new Thickness(0,7,0,0)};
        var preview=StudioButton(L("Предпросмотр","Preview"),open);preview.Name="WallpaperCardPreview";preview.Padding=new Thickness(3);
        System.Windows.Automation.AutomationProperties.SetName(preview,L("Предпросмотр: ","Preview: ")+spec.Title);actions.Children.Add(preview);
        var choose=StudioButton(WallpaperInstallLabel(spec),apply,true);choose.Name="WallpaperCardChoose";choose.Padding=new Thickness(3);
        System.Windows.Automation.AutomationProperties.SetName(choose,(spec.Category=="preset"?L("Открыть раскладку: ","Open layout: "):L("Установить обои: ","Set wallpaper: "))+spec.Title);
        actions.Children.Add(choose);text.Children.Add(actions);body.Children.Add(text);
        var card=StudioCard(body,0);card.Tag=spec.Key;card.Name="WallpaperLibraryCard";card.ClipToBounds=true;card.Margin=new Thickness(0,0,10,10);return card;
    }
    FrameworkElement Wallpaper12Navigation(int active){
        var bar=new WrapPanel{Name="WallpaperWorkspaceNav",Margin=new Thickness(0,0,0,13)};
        var tabs=new[]{1,5,6,3,0};
        var titles=new[]{L("Поиск обоев","Wallpaper search"),L("Избранное","Favorites"),L("Скачанные","Downloads"),L("Мои обои","My wallpapers"),L("Коллекция Slot","Slot collection")};
        for(int i=0;i<tabs.Length;i++){
            int index=tabs[i];
            var button=StudioButton(titles[i],()=>OpenWallpaper12Tab(index),index==active);
            button.Name="Wallpaper12Tab"+index;button.IsEnabled=index!=active;
            bar.Children.Add(button);
        }
        return bar;
    }
    void OpenWallpaper12Tab(int index){
        if(editor!=null)editor.Close();refreshPlacementPage=null;
        if(index<0||index>6)index=1;
        var page=new DockPanel{Name="Wallpaper12Workspace",Margin=new Thickness(24,5,14,12)};
        var nav=Wallpaper12Navigation(index);DockPanel.SetDock(nav,Dock.Top);page.Children.Add(nav);
        if(index==0){
            var box=new StackPanel{Margin=new Thickness(10)};
            box.Children.Add(StudioTitle(L("Коллекция Slot","Slot collection"),32));
            var state=GuideText(L("Здесь появятся обои, отобранные для Slot.","Wallpapers selected for Slot will appear here."),14,StudioMuted);
            state.Name="SlotEmptyWallpaperCollection";state.Margin=new Thickness(0,10,0,0);box.Children.Add(state);
            page.Children.Add(box);
        }else page.Children.Add(index==1||index==5||index==6?BuildSlot12WallpaperCatalog(index==5,index==6):index==2?BuildSlot12LiveWallpaper():index==3?BuildSlotPersonalWallpapers():BuildSlotWallpaperRoutines());
        SetStudioSection("Обои",page);
    }
    void ShowWallpaperLibrary(){OpenWallpaper12Tab(1);}
    void ShowLegacyWallpaperLibrary(){
        if(editor!=null)editor.Close();refreshPlacementPage=null;
        var page=new DockPanel{Name="WallpaperLibraryPage",Margin=new Thickness(24,0,14,12)};
        var header=new StackPanel{Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(header,Dock.Top);page.Children.Add(header);
        var title=StudioTitle(L("Библиотека обоев","Wallpaper library"),31);header.Children.Add(title);
        var hint=Label(L("Выбирай обои для рабочего стола Windows или открывай готовую раскладку и проверяй её перед применением.",
            "Set a wallpaper on your Windows desktop or preview a ready-made widget layout before applying it."),13,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;header.Children.Add(hint);header.Children.Add(Wallpaper12Navigation(0));
        var choices=new WrapPanel{Margin=new Thickness(0,8,0,0)};header.Children.Add(choices);
        var localActions=new WrapPanel{Margin=new Thickness(0,6,0,0)};header.Children.Add(localActions);
        var notification=GuideText("",12,StudioMuted);notification.Name="DesktopWallpaperInstallStatus";notification.Visibility=Visibility.Collapsed;
        header.Children.Add(notification);
        bool changingWallpaper=false;
        Func<Func<Task<DesktopWallpaperInstallResult>>,bool,Task> run=async (apply,expectEngine)=>{
            if(changingWallpaper)return;
            notification.Visibility=Visibility.Visible;notification.Foreground=StudioMuted;
            if(IsDesignSelfTest){notification.Text=L("Проверка без смены обоев.","Test without changing wallpaper.");return;}
            changingWallpaper=true;notification.Text=L("Устанавливаю обои…","Applying wallpaper…");
            try{
                var result=await apply();
                notification.Foreground=result.Success?StudioGood:StudioError;
                notification.Text=WallpaperInstallMessage(result,expectEngine);
            }catch(Exception){notification.Foreground=StudioError;notification.Text=L("Не удалось установить обои.","Couldn't apply wallpaper.");}
            finally{changingWallpaper=false;}
        };
        var targetMonitor=StaticWallpaperMonitorPicker("SlotBuiltInWallpaperMonitor");localActions.Children.Add(targetMonitor);
        Action<WallpaperCardSpec> installFrame=async spec=>await run(async ()=>{
            var result=await DesktopWallpaperInstall.ApplyStaticArtworkAsync(WallpaperCardBrush(spec),SelectedStaticWallpaperMonitor(targetMonitor));
            RememberSlotWallpaperResult(result,null,spec.Title);return result;
        },false);
        Action<WallpaperCardSpec> installMotion=async spec=>await run(()=>DesktopWallpaperInstall.ApplyBuiltInAnimatedAsync(
            DesktopWallpaperInstall.RenderStaticArt(WallpaperCardBrush(spec),1920,1080),spec.TintC),true);
        var localPhoto=StudioButton(L("Установить своё фото…","Set your own image…"),async ()=>{
            if(IsDesignSelfTest)return;
            var input=new OpenFileDialog{Title=L("Изображение рабочего стола","Desktop wallpaper image"),Filter=L("Изображения|*.png;*.jpg;*.jpeg;*.bmp","Images|*.png;*.jpg;*.jpeg;*.bmp")};
            if(input.ShowDialog(this)==true)await run(async ()=>{
                var monitor=SelectedStaticWallpaperMonitor(targetMonitor);
                var result=await DesktopWallpaperInstall.ApplyLocalImageAsync(input.FileName,monitor);
                RememberSlotWallpaperResult(result,input.FileName,null);
                return result;
            },false);
        });
        localPhoto.Name="WallpaperLocalPhoto";localActions.Children.Add(localPhoto);
        var savedPhotos=StudioButton(L("Добавить в мои обои…","Add to my wallpapers…"),()=>OpenWallpaper12Tab(3));
        savedPhotos.Name="WallpaperMyPhotos";localActions.Children.Add(savedPhotos);
        var engineProject=StudioButton(L("Открыть в Wallpaper Engine…","Open in Wallpaper Engine…"),async ()=>{
            if(IsDesignSelfTest)return;
            var input=new OpenFileDialog{Title=L("Установленный проект Wallpaper Engine","Installed Wallpaper Engine project"),
                Filter=L("Локальный проект Wallpaper Engine|project.json;*.pkg;*.mp4;*.webm","Local Wallpaper Engine project|project.json;*.pkg;*.mp4;*.webm")};
            if(input.ShowDialog(this)==true)await run(()=>DesktopWallpaperInstall.ApplyWallpaperEngineProjectAsync(input.FileName),true);
        });
        engineProject.Name="WallpaperLocalEngineProject";localActions.Children.Add(engineProject);
        var myLayouts=StudioButton(L("Мои раскладки","My layouts"),()=>{layoutSidebarSection=1;ShowStudioPlacements();});
        myLayouts.Name="WallpaperMyLayouts";localActions.Children.Add(myLayouts);
        var searchPrompt=GuideText(L("Поиск по коллекциям Slot","Search Slot collections"),11,StudioMuted);
        searchPrompt.Margin=new Thickness(0,7,0,2);header.Children.Add(searchPrompt);
        var search=new TextBox{Name="WallpaperCollectionSearch",MinWidth=185,MaxWidth=370,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,0,0,4)};
        System.Windows.Automation.AutomationProperties.SetName(search,searchPrompt.Text);header.Children.Add(search);
        var filters=new Dictionary<string,Button>();string category="all";
        var scroll=new ScrollViewer{HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};page.Children.Add(scroll);
        var surface=new StackPanel();scroll.Content=surface;
        var detail=new ContentControl{Name="WallpaperLibraryDetail",Visibility=Visibility.Collapsed};surface.Children.Add(detail);
        var grid=new WrapPanel{Name="WallpaperLibraryCards"};surface.Children.Add(grid);
        var empty=Label(L("Нет обоев в этой категории","No wallpapers in this category"),13,StudioMuted);
        empty.Visibility=Visibility.Collapsed;surface.Children.Add(empty);
        Action<WallpaperCardSpec> open=null;
        Action<WallpaperCardSpec> choose=spec=>{
            if(spec.Category=="preset")OpenWallpaperPreset(spec.Key);
            else if(spec.Category=="animated")open(spec);
            else installFrame(spec);
        };
        open=spec=>{
            var selection=new DockPanel{Margin=new Thickness(12)};
            var top=new DockPanel{Margin=new Thickness(0,0,0,8)};DockPanel.SetDock(top,Dock.Top);selection.Children.Add(top);
            var close=StudioButton("×",()=>{detail.Content=null;detail.Visibility=Visibility.Collapsed;});
            close.Name="WallpaperDetailClose";close.MinWidth=30;close.Padding=new Thickness(2);
            System.Windows.Automation.AutomationProperties.SetName(close,L("Закрыть предпросмотр","Close wallpaper preview"));DockPanel.SetDock(close,Dock.Right);top.Children.Add(close);
            var head=new StackPanel();head.Children.Add(StudioTitle(spec.Title,19));
            head.Children.Add(Label(spec.Description,11,StudioMuted));top.Children.Add(head);
            var art=WallpaperCardArt(spec,p.StudioMotion);art.Height=244;DockPanel.SetDock(art,Dock.Top);selection.Children.Add(art);
            var foot=new WrapPanel{Margin=new Thickness(0,9,0,0)};
            if(spec.Category=="preset"){
                foot.Children.Add(StudioButton(L("Примерить раскладку","Preview this layout"),()=>choose(spec),true));
            }else{
                var desktop=StudioButton(spec.Category=="animated"?L("Установить статичный кадр","Set a still frame"):L("На рабочий стол","Set wallpaper"),()=>installFrame(spec),spec.Category!="animated");
                if(spec.Category=="animated"){
                    var motion=StudioButton(L("Установить анимацию","Set live wallpaper"),()=>installMotion(spec),true);
                    motion.Name="WallpaperDetailAnimateApply";motion.ToolTip=L("Wallpaper Engine должен быть запущен","Wallpaper Engine must be running");foot.Children.Add(motion);
                }
                desktop.Name="WallpaperDetailDesktopApply";foot.Children.Add(desktop);
                foot.Children.Add(StudioButton(L("Примерить с виджетами","Preview with widgets"),()=>SetLibraryWallpaper(spec)));
            }
            if(spec.Category=="animated"){
                var state=Label(p.StudioMotion&&SystemParameters.ClientAreaAnimation?L("Живой предпросмотр","Live preview"):
                    L("Анимации отключены","Animations are off"),11,StudioMuted);
                state.VerticalAlignment=VerticalAlignment.Center;foot.Children.Add(state);
            }
            selection.Children.Add(foot);detail.Content=StudioCard(selection,0);
            ((Border)detail.Content).Margin=new Thickness(0,0,10,13);
            detail.Visibility=Visibility.Visible;scroll.ScrollToTop();
        };
        Action size=()=>{
            double width=scroll.ViewportWidth>0?scroll.ViewportWidth:page.ActualWidth;if(width<=0)width=800;
            int columns=width>=760?3:width>=420?2:1;
            double each=Math.Max(132,Math.Floor((width-29)/columns)-10);
            foreach(var card in grid.Children.OfType<Border>())card.Width=each;
        };
        Action populate=()=>{
            grid.Children.Clear();
            var words=search.Text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            foreach(var item in WallpaperCards.Where(x=>(category=="all"||x.Category==category)&&words.All(word=>
                (x.TitleRu+" "+x.TitleEn+" "+x.DescriptionRu+" "+x.DescriptionEn).IndexOf(word,StringComparison.OrdinalIgnoreCase)>=0))){
                var entry=item;grid.Children.Add(WallpaperLibraryCard(entry,()=>open(entry),()=>choose(entry)));
            }
            empty.Visibility=ShowIf(grid.Children.Count==0);
            foreach(var filter in filters){
                filter.Value.Background=filter.Key==category?StudioSelected:StudioPanel;
                System.Windows.Automation.AutomationProperties.SetItemStatus(filter.Value,filter.Key==category?L("Выбрано","Selected"):"");
            }
            size();
        };
        foreach(string value in new[]{"all","static","animated","preset"}){
            string key=value;var filter=StudioButton(WallpaperCategoryCaption(key),()=>{
                category=key;detail.Content=null;detail.Visibility=Visibility.Collapsed;populate();scroll.ScrollToTop();
            });
            filter.Name="WallpaperFilter_"+key;choices.Children.Add(filter);filters.Add(key,filter);
        }
        search.TextChanged+=(sender,args)=>{detail.Content=null;detail.Visibility=Visibility.Collapsed;populate();scroll.ScrollToTop();};
        scroll.SizeChanged+=(sender,args)=>size();
        scroll.ScrollChanged+=(sender,args)=>{if(Math.Abs(args.ViewportWidthChange)>.5)size();};
        SetStudioSection("Обои",page);populate();
    }
    void CheckWallpaperLibrary(){
        ShowLegacyWallpaperLibrary();
        var cards=StudioTestChildren(studioContent).OfType<WrapPanel>().Single(x=>x.Name=="WallpaperLibraryCards");
        CheckStudio(cards.Children.Count==WallpaperCards.Length&&WallpaperCards.Length>=22&&WallpaperCards.Select(x=>x.Key).Distinct().Count()==WallpaperCards.Length&&WallpaperCards.All(x=>WallpaperCardBrush(x) is DrawingBrush),
            "Offline gallery has at least twenty-two distinct wallpaper and preset entries");
        var search=StudioTestChildren(studioContent).OfType<TextBox>().Single(x=>x.Name=="WallpaperCollectionSearch");
        search.Text="Кобальтовый";
        CheckStudio(cards.Children.Count==1&&Object.Equals(((Border)cards.Children[0]).Tag,"cobalt-rings")&&
            StudioTestChildren(studioContent).OfType<Button>().Any(x=>x.Name=="WallpaperMyLayouts"),
            "Offline gallery searches in Russian and exposes personal layouts");
        search.Text="Paper dunes";
        CheckStudio(cards.Children.Count==1&&Object.Equals(((Border)cards.Children[0]).Tag,"paper-dune"),
            "Offline gallery finds English terms with the same cards");
        search.Text="";
        var first=(Border)cards.Children[0];
        StudioTestChildren(first).OfType<Button>().Single(x=>x.Name=="WallpaperCardChoose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(StudioTestChildren(studioContent).OfType<TextBlock>().Single(x=>x.Name=="DesktopWallpaperInstallStatus").Visibility==Visibility.Visible&&studioSection=="Обои",
            "The primary static wallpaper action applies in place and has a test guard");
        var animated=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="WallpaperFilter_animated");
        animated.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(cards.Children.Count>=3&&cards.Children.OfType<Border>().All(x=>FindWallpaperCard((string)x.Tag).Category=="animated"),
            "Wallpaper gallery can filter to animated entries");
        var open=StudioTestChildren(cards.Children[0]).OfType<Button>().Single(x=>x.Name=="WallpaperCardPreview");
        open.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var detail=StudioTestChildren(studioContent).OfType<ContentControl>().Single(x=>x.Name=="WallpaperLibraryDetail");
        CheckStudio(detail.Visibility==Visibility.Visible&&detail.Content!=null,"Local fallback wallpaper stays previewable without animations");
        CheckStudio(StudioTestChildren(detail).OfType<Button>().Any(x=>x.Name=="WallpaperDetailAnimateApply")&&
            StudioTestChildren(detail).OfType<Button>().Any(x=>x.Name=="WallpaperDetailDesktopApply"),"Animated wallpaper makes live and still install choices explicit");
        var close=StudioTestChildren(detail).OfType<Button>().Single(x=>x.Name=="WallpaperDetailClose");
        close.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(detail.Visibility==Visibility.Collapsed,"Wallpaper preview dismisses without applying the entry");
        var presets=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="WallpaperFilter_preset");
        presets.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(cards.Children.Count>=3&&cards.Children.OfType<Border>().All(x=>FindWallpaperCard((string)x.Tag).Category=="preset")&&
            WallpaperCards.Where(x=>x.Category=="preset").All(x=>FindWallpaperCard(x.BackdropKey)!=null&&FindWallpaperCard(x.BackdropKey).Category!="preset"),
            "Ready layouts have a dedicated filter");
        ShowStudioLibrary();
    }
}
