using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;


public class StudioBlockGeometry {
    public double X,Y,Width=150,Height=48;
}
public class StudioBlock {
    public string Content="", Ink="#F3F6F9";
    public double X,Y,Width=150,Height=48,Size=22;
    public bool Bold=false;
    public string Align="left";
    public double Opacity=1,Radius=10;
    public decimal MarketAmount=1m;
    public string MarketFrom="USD",MarketTo="EUR";
    public string BatteryFilter="",ShortcutName="",ShortcutTarget="";

    public string LayerName="", Group="";
    public bool LayerHidden,LayerLocked;
    public StudioBlockGeometry Compact;
    internal StudioBlockGeometry BuilderWide;
    public StudioBlock Copy(){
        var copy=(StudioBlock)MemberwiseClone();
        if(Compact!=null)copy.Compact=new StudioBlockGeometry{X=Compact.X,Y=Compact.Y,Width=Compact.Width,Height=Compact.Height};
        if(BuilderWide!=null)copy.BuilderWide=new StudioBlockGeometry{X=BuilderWide.X,Y=BuilderWide.Y,Width=BuilderWide.Width,Height=BuilderWide.Height};
        return copy;
    }
}
public partial class Desk {
    const string BuilderDragFormat="Slot.Block";
    Action paintOpenBuilderMarkets;
    bool builderMarketNeedsRates,builderNeedsPulse,builderNeedsBattery;
    bool OpenUtilityBuilderNeeds(string id){return studioSection=="Конструктор"&&(id=="pulse"?builderNeedsPulse:builderNeedsBattery);}
    void PaintOpenUtilityBuilder(){PaintOpenMarketBuilder();}
    static string PulseBuilderMetric(string kind){
        switch(kind){
            case "Загрузка CPU":return "cpu";case "Загрузка GPU":return "gpu";
            case "Память ПК":return "ram";case "Температура GPU":return "gpu-temp";default:return null;
        }
    }
    static bool IsUtilityReadout(string kind){return PulseBuilderMetric(kind)!=null||kind=="Заряд устройства"||kind=="Прогресс задач"||kind=="Осталось задач";}
    bool OpenBuilderNeedsMarketRates(){return studioSection=="Конструктор"&&builderMarketNeedsRates;}
    void PaintOpenMarketBuilder(){if(studioSection=="Конструктор"&&paintOpenBuilderMarkets!=null)paintOpenBuilderMarkets();}
    static bool IsMarketBuilderBlock(string kind){return kind=="Курс валюты"||kind=="Курс криптовалюты";}
    static readonly ControlTemplate BuilderCardSkin=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Name='surface' Background='{TemplateBinding Background}' CornerRadius='7' BorderBrush='#50677A' BorderThickness='1' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='surface' Property='Background' Value='#314755'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='surface' Property='Background' Value='#244454'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='surface' Property='BorderBrush' Value='#A3F0DB'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    static DataTemplate BuilderCardTemplate(BuilderBlockKind spec){
        var row=new FrameworkElementFactory(typeof(DockPanel));
        var thumb=new FrameworkElementFactory(typeof(Border));
        thumb.SetValue(DockPanel.DockProperty,Dock.Left);thumb.SetValue(Border.WidthProperty,34.0);thumb.SetValue(Border.HeightProperty,28.0);
        thumb.SetValue(Border.MarginProperty,new Thickness(0,0,7,0));thumb.SetValue(Border.BackgroundProperty,StudioRail);
        thumb.SetValue(Border.CornerRadiusProperty,new CornerRadius(6));
        var sample=new FrameworkElementFactory(typeof(TextBlock));sample.SetValue(TextBlock.TextProperty,spec.Example);
        sample.SetValue(TextBlock.ForegroundProperty,ColorBrush(spec.Accent));sample.SetValue(TextBlock.FontSizeProperty,spec.Example.Length>4?9.0:13.0);
        sample.SetValue(TextBlock.HorizontalAlignmentProperty,HorizontalAlignment.Center);sample.SetValue(TextBlock.VerticalAlignmentProperty,VerticalAlignment.Center);
        thumb.AppendChild(sample);row.AppendChild(thumb);
        var plus=new FrameworkElementFactory(typeof(TextBlock));plus.SetValue(DockPanel.DockProperty,Dock.Right);
        plus.SetValue(TextBlock.TextProperty,"＋");plus.SetValue(TextBlock.FontSizeProperty,12.0);plus.SetValue(TextBlock.ForegroundProperty,StudioMuted);
        plus.SetValue(TextBlock.MarginProperty,new Thickness(3,0,0,0));plus.SetValue(TextBlock.VerticalAlignmentProperty,VerticalAlignment.Center);row.AppendChild(plus);
        var title=new FrameworkElementFactory(typeof(TextBlock));title.SetValue(TextBlock.TextProperty,spec.Caption);title.SetValue(TextBlock.FontSizeProperty,12.0);
        title.SetValue(TextBlock.TextTrimmingProperty,TextTrimming.CharacterEllipsis);title.SetValue(TextBlock.VerticalAlignmentProperty,VerticalAlignment.Center);row.AppendChild(title);
        return new DataTemplate{VisualTree=row};
    }
    sealed class BuilderBlockKind {
        public readonly string Key,Ru,En,Example,Accent;
        public readonly int Group;
        public BuilderBlockKind(string key,string ru,string en,string example,string accent,int group){Key=key;Ru=ru;En=en;Example=example;Accent=accent;Group=group;}
        public string Caption {get{return L(Ru,En);}}
        public bool Matches(string query){return new[]{Key,Ru,En}.Any(x=>x.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0);}
    }
    static readonly BuilderBlockKind[] BuilderKinds={
        new BuilderBlockKind("Текст","Текст","Text","Aa","#C6A7ED",0),
        new BuilderBlockKind("Время","Время","Time","12:45","#9CE7C1",1),
        new BuilderBlockKind("Дата","Дата","Date","03 / 12","#9CE7C1",1),
        new BuilderBlockKind("День недели","День недели","Weekday","7","#9CE7C1",1),
        new BuilderBlockKind("Погода","Погода","Weather","☀ −4°","#91C9F0",2),
        new BuilderBlockKind("Город","Город","City","⌖","#91C9F0",2),
        new BuilderBlockKind("Трек","Трек","Track","♫","#F0BA95",3),
        new BuilderBlockKind("Исполнитель","Исполнитель","Artist","♬","#F0BA95",3),
        new BuilderBlockKind("Обложка","Обложка","Cover art","▧","#F0BA95",3),
        new BuilderBlockKind("Линия","Линия","Line","━","#C6A7ED",4),
        new BuilderBlockKind("Прямоугольник","Прямоугольник","Rectangle","■","#C6A7ED",4),
        new BuilderBlockKind("Круг","Круг","Ellipse","●","#C6A7ED",4),
        new BuilderBlockKind("Курс валюты","Курс валюты","Currency rate","€","#9CE7C1",5),
        new BuilderBlockKind("Курс криптовалюты","Курс криптовалюты","Crypto rate","₿","#E5BF8C",5),
        new BuilderBlockKind("Загрузка CPU","Загрузка CPU","CPU load","CPU","#91C9F0",6),
        new BuilderBlockKind("Загрузка GPU","Загрузка GPU","GPU load","GPU","#91C9F0",6),
        new BuilderBlockKind("Память ПК","Память ПК","Memory use","RAM","#91C9F0",6),
        new BuilderBlockKind("Температура GPU","Температура GPU","GPU temperature","54°","#F0BA95",6),
        new BuilderBlockKind("Заряд устройства","Заряд устройства","Device battery","85%","#9CE7C1",6),
        new BuilderBlockKind("Прогресс задач","Прогресс задач","Task progress","2 / 4","#9CE7C1",7),
        new BuilderBlockKind("Осталось задач","Осталось задач","Tasks left","2","#9CE7C1",7),
        new BuilderBlockKind("Ярлык","Ярлык","Shortcut","↗","#C6A7ED",7)
    };
    static string BlockKindCaption(string kind){
        var spec=BuilderKinds.FirstOrDefault(x=>x.Key==kind);return spec==null?kind:spec.Caption;
    }
    static string BlockKind(string value){return value.StartsWith("Текст:",StringComparison.Ordinal)?"Текст":value;}
    static string LayerTitle(StudioBlock b){return b.Content.StartsWith("Текст:",StringComparison.Ordinal)?b.Content.Substring(6):BlockKindCaption(b.Content);}
    static string BuilderLayerName(StudioBlock b){
        string title=String.IsNullOrWhiteSpace(b.LayerName)?LayerTitle(b):b.LayerName;
        return title.Length==0?BlockKindCaption(BlockKind(b.Content)):title;
    }
    static bool BuilderShape(string kind){return kind=="Линия"||kind=="Прямоугольник"||kind=="Круг";}
    string LayerValue(StudioBlock b){
        var now=DateTime.Now;
        var metric=PulseBuilderMetric(b.Content);if(metric!=null)return PulseBlockValue(metric);
        if(b.Content=="Заряд устройства")return BatteryBlockValue(b.BatteryFilter);
        if(b.Content=="Прогресс задач")return TodayTasksBlockValue("progress");
        if(b.Content=="Осталось задач")return TodayTasksBlockValue("remaining");
        if(IsMarketBuilderBlock(b.Content)){
            string source=ValidMarketCode(b.MarketFrom,"USD"),target=ValidMarketCode(b.MarketTo,b.Content=="Курс криптовалюты"?"BTC":"EUR");
            decimal value;
            return FormatMarketAmount(b.MarketAmount)+" "+source+" → "+(marketBook.TryConvert(b.MarketAmount,source,target,out value)?FormatMarketRate(value,target):"—")+" "+target;
        }
        switch(b.Content){
            case "Время":return now.ToString("HH:mm");
            case "Дата":return now.ToString("d MMMM",UiCulture);
            case "День недели":return UiCulture.TextInfo.ToTitleCase(now.ToString("dddd",UiCulture));
            case "Погода":return String.IsNullOrEmpty(p.Forecast)?L("Нет погоды","No weather"):p.Forecast;
            case "Город":return String.IsNullOrWhiteSpace(p.City)?L("Город не выбран","No city selected"):p.City;
            case "Трек":return status;
            case "Исполнитель":var displayArtist=DisplayedTrackArtist();return String.IsNullOrWhiteSpace(displayArtist)?L("Нет исполнителя","No artist"):displayArtist;
        }
        return LayerTitle(b);
    }
    static StudioBlock NewBuilderBlock(string kind,Point coordinates){
        var block=new StudioBlock{Content=kind=="Текст"?L("Текст:Новый текст","Текст:New text"):kind,X=coordinates.X,Y=coordinates.Y,Width=170,Height=38,Size=20};
        if(kind=="Время"){block.Width=164;block.Height=65;block.Size=42;}
        if(kind=="Обложка"){block.Width=78;block.Height=78;}
        if(kind=="Трек"||kind=="Исполнитель")block.Width=216;
        if(kind=="Линия"){block.Width=170;block.Height=24;block.Size=4;}
        if(kind=="Прямоугольник"){block.Width=114;block.Height=64;block.Ink="#527A92";}
        if(kind=="Круг"){block.Width=64;block.Height=64;block.Ink="#527A92";}
        if(IsMarketBuilderBlock(kind)){
            block.Width=248;block.Height=44;block.Size=19;
            block.MarketTo=kind=="Курс криптовалюты"?"BTC":"EUR";
        }
        NormalizeBlock(block);return block;
    }
    static string BuilderDropKind(IDataObject data){
        if(data==null||!data.GetDataPresent(BuilderDragFormat,false))return null;
        string type=data.GetData(BuilderDragFormat,false) as string;
        return BuilderKinds.Any(x=>x.Key==type)?type:null;
    }
    static double Bound(double value,double min,double max){return Math.Max(min,Math.Min(max,value));}

    const double BuilderCompactLimit=360;
    const int BuilderLayerLimit=32, BuilderFileLimit=65536;
    sealed class BuilderSnapshot {
        public string Name;
        public StudioBlock[] Layers;
        public int Primary;
        public int[] Selection;
        public bool Compact;
    }
    static string BuilderTrim(string value,int length){
        value=(value??"").Trim();
        return value.Length>length?value.Substring(0,length):value;
    }
    static StudioBlockGeometry CaptureBuilderGeometry(StudioBlock b){
        return new StudioBlockGeometry{X=b.X,Y=b.Y,Width=b.Width,Height=b.Height};
    }
    static void CopyBuilderGeometry(StudioBlock b,StudioBlockGeometry g){
        if(g==null)return;
        b.X=g.X;b.Y=g.Y;b.Width=g.Width;b.Height=g.Height;
    }
    static StudioBlock ProjectBuilderBlock(StudioBlock source,bool compact){
        var b=source.Copy();
        if(compact){
            b.BuilderWide=CaptureBuilderGeometry(source);
            CopyBuilderGeometry(b,source.Compact);
        }else{
            b.Compact=CaptureBuilderGeometry(source);
            CopyBuilderGeometry(b,source.BuilderWide);
            b.BuilderWide=null;
        }
        NormalizeBlock(b);return b;
    }

    static Rect BuilderSelectionBounds(IEnumerable<StudioBlock> blocks){
        var bounds=Rect.Empty;
        foreach(var b in blocks)bounds.Union(new Rect(b.X,b.Y,b.Width,b.Height));
        return bounds;
    }
    static void BuilderAlign(IList<StudioBlock> blocks,int mode){
        var r=BuilderSelectionBounds(blocks);
        if(r.IsEmpty)return;
        foreach(var b in blocks){
            if(mode==0)b.X=r.Left;
            if(mode==1)b.X=r.Left+(r.Width-b.Width)/2;
            if(mode==2)b.X=r.Right-b.Width;
            if(mode==3)b.Y=r.Top;
            if(mode==4)b.Y=r.Top+(r.Height-b.Height)/2;
            if(mode==5)b.Y=r.Bottom-b.Height;
            NormalizeBlock(b);
        }
    }
    static void BuilderDistribute(IList<StudioBlock> blocks,bool horizontal){
        if(blocks.Count<3)return;
        var entries=horizontal?blocks.OrderBy(x=>x.X).ToArray():blocks.OrderBy(x=>x.Y).ToArray();
        var bounds=BuilderSelectionBounds(entries);
        double cursor=horizontal?bounds.Left:bounds.Top;
        double occupied=entries.Sum(b=>horizontal?b.Width:b.Height);
        double gap=((horizontal?bounds.Width:bounds.Height)-occupied)/(entries.Length-1);
        foreach(var b in entries){
            if(horizontal)b.X=cursor;else b.Y=cursor;
            cursor+=(horizontal?b.Width:b.Height)+gap;
            NormalizeBlock(b);
        }
    }
    static bool BuilderCompact(Placement placement){
        return placement!=null&&placement.Width>0&&placement.Width<BuilderCompactLimit;
    }
    static bool SafeBuilderContent(string value){
        return !String.IsNullOrEmpty(value)&&value.Length<=300&&BuilderKinds.Any(x=>x.Key==BlockKind(value));
    }
    static WidgetFile ParseBuilderFile(string value){
        if(String.IsNullOrEmpty(value)||value.Length>BuilderFileLimit)throw new FormatException();
        var serializer=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=BuilderFileLimit,RecursionLimit=16};
        var item=serializer.Deserialize<WidgetFile>(value);
        if(item==null||String.IsNullOrWhiteSpace(item.Name)||item.Name.Length>80||item.Blocks==null||item.Blocks.Length<1||
           item.Blocks.Length>BuilderLayerLimit||item.Blocks.Any(x=>!SafeBuilderContent(x))||
           item.Layout!=null&&(item.Layout.Length<1||item.Layout.Length>BuilderLayerLimit||
                               item.Layout.Any(x=>x==null||!SafeBuilderContent(x.Content))))throw new FormatException();
        var layout=item.Layout==null?ConvertBlocks(item.Blocks):item.Layout.ToList();
        foreach(var b in layout){
            NormalizeBlock(b);
            // Shared files never carry runnable paths; explicitly configure shortcuts locally.
            b.ShortcutTarget="";
        }
        item.Name=BuilderTrim(item.Name,80);
        item.Layout=layout.ToArray();
        item.Blocks=layout.Select(b=>b.Content).ToArray();
        return item;
    }
    static string ExportBuilderFile(WidgetFile widget){
        var copies=widget.Layout.Select(b=>{
            var copy=b.Copy();copy.ShortcutTarget="";return copy;
        }).ToArray();
        var file=new WidgetFile{Name=widget.Name,Blocks=widget.Blocks,Layout=copies};
        var serializer=new System.Web.Script.Serialization.JavaScriptSerializer{MaxJsonLength=BuilderFileLimit,RecursionLimit=16};
        var jsonText=serializer.Serialize(file);
        if(System.Text.Encoding.UTF8.GetByteCount(jsonText)>BuilderFileLimit)throw new FormatException();
        return jsonText;
    }
    static void NormalizeBlock(StudioBlock b){
        b.LayerName=BuilderTrim(b.LayerName,60);
        Guid group;b.Group=Guid.TryParseExact(b.Group,"N",out group)?group.ToString("N"):"";
        if(b.Compact!=null){
            var box=b.Compact;
            box.Width=Double.IsNaN(box.Width)?150:Bound(box.Width,25,420);
            box.Height=Double.IsNaN(box.Height)?48:Bound(box.Height,24,280);
            box.X=Double.IsNaN(box.X)?0:Bound(box.X,0,420-box.Width);
            box.Y=Double.IsNaN(box.Y)?0:Bound(box.Y,0,280-box.Height);
        }

        if(b.Content==null)b.Content="";
        if(b.Content.Length>300)b.Content=b.Content.Substring(0,300);
        if(String.IsNullOrEmpty(b.Ink)||!System.Text.RegularExpressions.Regex.IsMatch(b.Ink,"^#[0-9a-fA-F]{6}$"))b.Ink="#F3F6F9";
        b.Width=Double.IsNaN(b.Width)?150:Bound(b.Width,25,420);b.Height=Double.IsNaN(b.Height)?48:Bound(b.Height,24,280);
        b.X=Double.IsNaN(b.X)?0:Bound(b.X,0,420-b.Width);b.Y=Double.IsNaN(b.Y)?0:Bound(b.Y,0,280-b.Height);b.Size=Double.IsNaN(b.Size)?22:Bound(b.Size,b.Content=="Линия"?1:9,90);
        b.Opacity=Double.IsNaN(b.Opacity)?1:Bound(b.Opacity,.05,1);b.Radius=Double.IsNaN(b.Radius)?10:Bound(b.Radius,0,60);
        if(b.Align!="left"&&b.Align!="center"&&b.Align!="right")b.Align="left";
        if(b.MarketAmount<0||b.MarketAmount>MarketMaxAmount)b.MarketAmount=1;
        b.BatteryFilter=(b.BatteryFilter??"").Trim();if(b.BatteryFilter.Length>120)b.BatteryFilter=b.BatteryFilter.Substring(0,120);
        b.ShortcutName=(b.ShortcutName??"").Trim();if(b.ShortcutName.Length>60)b.ShortcutName=b.ShortcutName.Substring(0,60);
        b.ShortcutTarget=(b.ShortcutTarget??"").Trim();if(b.ShortcutTarget.Length>2048)b.ShortcutTarget="";
        if(IsMarketBuilderBlock(b.Content)){
            b.MarketFrom=ValidMarketCode(b.MarketFrom,"USD");
            bool crypto=b.Content=="Курс криптовалюты";
            if(!(crypto?MarketBook.Crypto:MarketBook.Fiat).Contains(b.MarketTo??""))
                b.MarketTo=crypto?"BTC":"EUR";
        }
    }
    static List<StudioBlock> ConvertBlocks(IEnumerable<string> rows){
        var list=new List<StudioBlock>();int i=0;
        foreach(var row in rows){var b=new StudioBlock{Content=row,X=18+(i/7)*95,Y=12+(i%7)*36,Width=i<7?380:95,Height=35,Size=19};NormalizeBlock(b);list.Add(b);i++;}
        return list;
    }
    FrameworkElement StudioBlockElement(StudioBlock block,Placement placement=null,bool interactive=false){
        var ink=placement==null?ColorBrush(block.Ink):BlockInk(block,placement);
        string kind=BlockKind(block.Content);
        if(kind=="Обложка"){
            double radius=Math.Min(block.Radius,Math.Min(block.Width,block.Height)*.5);
            var view=new Grid{Background=StudioRail,Opacity=block.Opacity,Clip=new RectangleGeometry(new Rect(0,0,block.Width,block.Height),radius,radius)};
            var empty=StudioTitle("♫",23);empty.Foreground=StudioMuted;empty.HorizontalAlignment=HorizontalAlignment.Center;empty.VerticalAlignment=VerticalAlignment.Center;
            view.Children.Add(empty);
            view.Children.Add(new Image{Source=art,Stretch=Stretch.UniformToFill,Visibility=ShowIf(art!=null)});
            return view;
        }
        if(kind=="Круг")return new System.Windows.Shapes.Ellipse{Fill=ink,Opacity=block.Opacity};
        if(kind=="Линия")return new Border{Background=ink,CornerRadius=new CornerRadius(8),Height=Bound(block.Size*.5,1,16),VerticalAlignment=VerticalAlignment.Center,Opacity=block.Opacity};
        if(kind=="Прямоугольник")return new Border{Background=ink,CornerRadius=new CornerRadius(block.Radius),Opacity=block.Opacity};
        if(kind=="Ярлык"){
            string target,type;bool ready=TryLauncherTarget(block.ShortcutTarget,out target,out type);
            var button=StudioButton("↗  "+(String.IsNullOrWhiteSpace(block.ShortcutName)?L("Открыть","Open"):block.ShortcutName),
                ()=>{if(interactive&&ready)LaunchSlotTarget(block.ShortcutTarget);});
            button.Opacity=block.Opacity;button.FontSize=block.Size;button.Foreground=ink;
            button.Focusable=interactive;button.IsHitTestVisible=interactive;button.IsEnabled=!interactive||ready;
            button.ToolTip=ready?target:L("Укажи цель ярлыка в конструкторе","Set a shortcut target in the builder");
            return button;
        }
        var t=Label(LayerValue(block),block.Size,ink);t.Margin=new Thickness(3,0,3,0);t.VerticalAlignment=VerticalAlignment.Center;
        t.Opacity=block.Opacity;t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.CharacterEllipsis;
        if(block.Bold)t.FontWeight=FontWeights.SemiBold;
        t.TextAlignment=block.Align=="center"?TextAlignment.Center:block.Align=="right"?TextAlignment.Right:TextAlignment.Left;
        return t;
    }
    Canvas StudioLayoutView(StudioBlock[] blocks,Placement placement=null,bool interactive=false){
        var canvas=new Canvas{Width=420,Height=280,ClipToBounds=true};
        bool compact=BuilderCompact(placement);
        for(int i=0;i<blocks.Length;i++){
            var source=blocks[i];if(source==null||source.LayerHidden)continue;
            var block=compact&&source.Compact!=null?ProjectBuilderBlock(source,true):source;
            var cell=new Border{Child=StudioBlockElement(block,placement,interactive),Width=block.Width,Height=block.Height,Tag=block,ClipToBounds=true};
            Canvas.SetLeft(cell,block.X);Canvas.SetTop(cell,block.Y);canvas.Children.Add(MarkWidgetMoveRole(cell,IndexedMoveRole("widget-row-",i)));
        }
        return canvas;
    }
    Brush BlockInk(StudioBlock block,Placement placement){return WidgetBrush(placement,"text",block.Ink=="#F3F6F9"?ThemeWidgetInk(placement):ColorBrush(block.Ink));}
    bool PaintStudioWidget(string id,StackPanel host){
        StudioBlock[] blocks;
        if(!p.StudioBlocks.TryGetValue(id,out blocks)||blocks==null||blocks.Length==0)return false;
        Canvas canvas=host.Children.Count==1?host.Children[0] as Canvas:null;
        var key=canvas==null?null:canvas.Tag as Tuple<StudioBlock[],bool>;
        bool compact=BuilderCompact(p.Layout[id]);
        if(key==null||!Object.ReferenceEquals(key.Item1,blocks)||key.Item2!=compact){
            host.Children.Clear();canvas=StudioLayoutView(blocks,p.Layout[id],true);canvas.Tag=Tuple.Create(blocks,compact);host.Children.Add(canvas);
        }
        else foreach(Border cell in canvas.Children){
            var block=(StudioBlock)cell.Tag;var label=cell.Child as TextBlock;
            if(label!=null){var value=LayerValue(block);if(label.Text!=value)label.Text=value;label.Foreground=BlockInk(block,p.Layout[id]);}
            else if(block.Content=="Обложка"){
                var coverImage=(Image)((Grid)cell.Child).Children[1];
                if(coverImage.Source!=art){coverImage.Source=art;coverImage.Visibility=ShowIf(art!=null);}
            }else{
                var shortcut=cell.Child as Button;if(shortcut!=null&&block.Content=="Ярлык")shortcut.Foreground=BlockInk(block,p.Layout[id]);
                var shape=cell.Child as System.Windows.Shapes.Ellipse;if(shape!=null)shape.Fill=BlockInk(block,p.Layout[id]);
                var shapeBorder=cell.Child as Border;if(shapeBorder!=null)shapeBorder.Background=BlockInk(block,p.Layout[id]);
            }
        }
        return true;
    }
    static List<StudioBlock> StudioTemplate(int kind){
        var b=new List<StudioBlock>();
        if(kind==0){
            b.Add(new StudioBlock{Content=L("Текст:СЕГОДНЯ","Текст:TODAY"),X=23,Y=19,Width=170,Height=27,Size=14,Ink="#9CE7C1"});
            b.Add(new StudioBlock{Content="Время",X=22,Y=52,Width=318,Height=92,Size=67});
            b.Add(new StudioBlock{Content="Дата",X=24,Y=159,Width=290,Height=44,Size=25});
            b.Add(new StudioBlock{Content="Погода",X=24,Y=218,Width=200,Height=42,Size=23,Ink="#B8D7E8"});
        }else{
            b.Add(new StudioBlock{Content=L("Текст:СЕЙЧАС ИГРАЕТ","Текст:NOW PLAYING"),X=23,Y=25,Width=260,Height=32,Size=15,Ink="#9CE7C1"});
            b.Add(new StudioBlock{Content="Трек",X=23,Y=93,Width=374,Height=62,Size=32});
            b.Add(new StudioBlock{Content="Линия",X=23,Y=157,Width=340,Height=37,Size=25,Ink="#B8D7E8"});
            b.Add(new StudioBlock{Content="Время",X=24,Y=209,Width=210,Height=53,Size=33});
        }
        return b;
    }
    void StudioBuilder(string id){
        var view=new DockPanel{Margin=new Thickness(18,0,12,12)};
        var header=new DockPanel{Margin=new Thickness(0,0,0,12)};DockPanel.SetDock(header,Dock.Top);view.Children.Add(header);
        var tools=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(tools,Dock.Right);header.Children.Add(tools);
        var done=StudioButton("‹",ShowStudioLibrary);done.ToolTip=L("Назад в библиотеку","Back to library");
        DockPanel.SetDock(done,Dock.Left);header.Children.Add(done);
        var pageHeading=StudioTitle(id==null?L("Создать виджет","Create a widget"):L("Редактировать виджет","Edit widget"),28);
        pageHeading.VerticalAlignment=VerticalAlignment.Center;pageHeading.Margin=new Thickness(9,0,0,0);header.Children.Add(pageHeading);

        var leftPanel=new StackPanel();
        var library=new DockPanel{Name="BuilderBlockLibrary"};
        var libraryHeader=new StackPanel{Margin=new Thickness(0,0,0,7)};DockPanel.SetDock(libraryHeader,Dock.Top);library.Children.Add(libraryHeader);
        libraryHeader.Children.Add(StudioTitle(L("Блоки","Blocks"),17));
        var libraryHint=Label(L("Перетащи на холст или нажми ＋.","Drag onto the canvas or click ＋."),11,StudioMuted);libraryHint.TextWrapping=TextWrapping.Wrap;libraryHeader.Children.Add(libraryHint);
        var librarySearch=new TextBox{Name="BuilderBlockSearch",Margin=new Thickness(0,7,0,0),MinHeight=29,ToolTip=L("Поиск по библиотеке","Search the block library")};
        System.Windows.Automation.AutomationProperties.SetName(librarySearch,L("Поиск по библиотеке блоков","Search the block library"));
        var searchFrame=new Grid();searchFrame.Children.Add(librarySearch);var placeholder=Label(L("Найти блок…","Find a block…"),11,StudioMuted);
        placeholder.VerticalAlignment=VerticalAlignment.Center;placeholder.Margin=new Thickness(7,7,3,0);placeholder.IsHitTestVisible=false;searchFrame.Children.Add(placeholder);libraryHeader.Children.Add(searchFrame);
        var libraryScroll=new ScrollViewer{Content=leftPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};library.Children.Add(libraryScroll);
        var left=StudioCard(library,10);left.Width=202;DockPanel.SetDock(left,Dock.Left);view.Children.Add(left);
        var properties=new StackPanel();
        var inspector=new DockPanel();
        inspector.Children.Add(new ScrollViewer{Content=properties,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        var right=StudioCard(inspector,12);right.Width=210;right.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(right,Dock.Right);view.Children.Add(right);
        view.SizeChanged+=(sender,args)=>{double width=args.NewSize.Width;left.Width=Bound(width*.234,145,222);right.Width=Bound(width*.242,155,232);};
        var canvas=new Canvas{Name="BuilderCanvas",Width=420,Height=280,ClipToBounds=true,Background=StudioNeutral,AllowDrop=true,Focusable=true};
        var canvasBorder=StudioCard(canvas,0);canvasBorder.ClipToBounds=true;
        builderMarketNeedsRates=builderNeedsPulse=builderNeedsBattery=false;
        paintOpenBuilderMarkets=()=>{
            foreach(var cell in canvas.Children.OfType<Grid>()){
                var b=cell.Tag as StudioBlock;
                var label=cell.Children.Count==0?null:cell.Children[0] as TextBlock;
                if(b!=null&&label!=null&&(IsMarketBuilderBlock(b.Content)||IsUtilityReadout(b.Content))){var value=LayerValue(b);if(label.Text!=value)label.Text=value;}
            }
        };
        var dot=new DrawingGroup();using(var dc=dot.Open()){dc.DrawRectangle(ColorBrush("#131921"),null,new Rect(0,0,14,14));dc.DrawEllipse(ColorBrush("#546574"),null,new Point(7,7),.7,.7);}
        var mesh=new DrawingBrush(dot){Viewport=new Rect(0,0,14,14),TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute};

        var stage=new DockPanel{Margin=new Thickness(10,0,0,0)};
        var canvasToolbar=new WrapPanel{Margin=new Thickness(0,0,0,7)};
        DockPanel.SetDock(canvasToolbar,Dock.Top);stage.Children.Add(canvasToolbar);
        var canvasZoom=new Viewbox{Stretch=Stretch.Uniform,Margin=new Thickness(18),Child=canvasBorder};
        stage.Children.Add(new Border{Background=mesh,CornerRadius=new CornerRadius(14),Child=canvasZoom});
        view.Children.Add(stage);
        var name=new TextBox{Name="BuilderWidgetName",Text=id==null?L("Мой виджет","My widget"):DisplayName(id),MaxLength=80,Margin=new Thickness(0,4,0,7)};
        var layerList=new StackPanel();
        var layerScroller=new ScrollViewer{Content=layerList,MaxHeight=164,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var layerCount=Label("",12,StudioMuted);layerCount.FontWeight=FontWeights.SemiBold;layerCount.Margin=new Thickness(0,4,0,4);
        var layerHeader=new StackPanel();DockPanel.SetDock(layerHeader,Dock.Top);inspector.Children.Insert(0,layerHeader);
        layerHeader.Children.Add(Label(L("Имя виджета","Widget name"),12,StudioMuted));layerHeader.Children.Add(name);
        layerHeader.Children.Add(layerCount);layerHeader.Children.Add(layerScroller);
        var groupTools=new WrapPanel{Margin=new Thickness(0,5,0,3)};layerHeader.Children.Add(groupTools);
        var layersHelp=Label(L("Ctrl + клик: выбор нескольких слоёв","Ctrl + click: select multiple layers"),10,StudioMuted);
        layersHelp.TextWrapping=TextWrapping.Wrap;layerHeader.Children.Add(layersHelp);

        StudioBlock[] saved;string[] rows;
        var blocks=id!=null&&p.StudioBlocks.TryGetValue(id,out saved)&&saved!=null?saved.Where(b=>b!=null).Take(BuilderLayerLimit).Select(b=>{var copy=b.Copy();NormalizeBlock(copy);return copy;}).ToList():id!=null&&p.Blocks.TryGetValue(id,out rows)?ConvertBlocks(rows):new List<StudioBlock>();

        int selected=-1;
        var marked=new HashSet<int>();
        var undo=new List<BuilderSnapshot>();var redo=new List<BuilderSnapshot>();
        string committedName=name.Text;
        bool snap=true,compactPreview=false;
        var info=Label("",12,StudioMuted);info.TextWrapping=TextWrapping.Wrap;layerHeader.Children.Add(info);
        Action paint=null,prop=null,layers=null,updateToolbar=null;
        Func<StudioBlock[]> snapshot=()=>blocks.Select(b=>b.Copy()).ToArray();
        Func<BuilderSnapshot> state=()=>new BuilderSnapshot{Name=committedName,Layers=snapshot(),Primary=selected,Selection=marked.ToArray(),Compact=compactPreview};
        Action<List<BuilderSnapshot>> push=history=>{
            history.Add(state());if(history.Count>48)history.RemoveAt(0);
        };
        Action checkpoint=()=>{push(undo);redo.Clear();if(updateToolbar!=null)updateToolbar();};
        Action<int> single=index=>{marked.Clear();selected=index;if(index>=0)marked.Add(index);};
        Action commitName=()=>{
            string value=BuilderTrim(name.Text,80);
            if(value==committedName)return;
            checkpoint();committedName=value;name.Text=value;
        };
        name.LostKeyboardFocus+=(s,e)=>commitName();
        name.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){commitName();e.Handled=true;}};
        Action refresh=()=>{
            bool shouldFetch=blocks.Any(b=>!b.LayerHidden&&IsMarketBuilderBlock(b.Content));
            bool justEnabled=!builderMarketNeedsRates&&shouldFetch;builderMarketNeedsRates=shouldFetch;
            builderNeedsPulse=blocks.Any(b=>!b.LayerHidden&&PulseBuilderMetric(b.Content)!=null);
            builderNeedsBattery=blocks.Any(b=>!b.LayerHidden&&b.Content=="Заряд устройства");
            layers();paint();prop();if(updateToolbar!=null)updateToolbar();
            if(justEnabled)RequestMarketRefresh();
            if(builderNeedsPulse||builderNeedsBattery)RefreshSystemWidgetDemand();
        };
        Action<bool> preview=value=>{
            if(compactPreview==value)return;
            blocks=blocks.Select(b=>ProjectBuilderBlock(b,value)).ToList();compactPreview=value;
            refresh();
        };
        Action<List<BuilderSnapshot>,List<BuilderSnapshot>> unwind=(from,to)=>{
            if(from.Count==0)return;
            push(to);var last=from[from.Count-1];from.RemoveAt(from.Count-1);
            blocks=last.Layers.ToList();selected=last.Primary;marked=new HashSet<int>(last.Selection);
            compactPreview=last.Compact;committedName=last.Name;name.Text=last.Name;
            info.Text="";refresh();
        };
        Action prev=()=>unwind(undo,redo);Action next=()=>unwind(redo,undo);
        var back=StudioButton("↶",prev);back.Name="BuilderUndo";back.ToolTip=L("Отменить (Ctrl+Z)","Undo (Ctrl+Z)");tools.Children.Add(back);
        var forward=StudioButton("↷",next);forward.Name="BuilderRedo";forward.ToolTip=L("Повторить (Ctrl+Y)","Redo (Ctrl+Y)");tools.Children.Add(forward);
        var large=StudioButton(L("Обычный","Standard"),()=>preview(false));large.Name="BuilderPreviewStandard";canvasToolbar.Children.Add(large);
        var small=StudioButton(L("Компактный","Compact"),()=>preview(true));small.Name="BuilderPreviewCompact";canvasToolbar.Children.Add(small);
        var previewSize=Label("",11,StudioMuted);previewSize.VerticalAlignment=VerticalAlignment.Center;previewSize.Margin=new Thickness(7,0,0,0);canvasToolbar.Children.Add(previewSize);
        updateToolbar=()=>{
            back.IsEnabled=undo.Count>0;forward.IsEnabled=redo.Count>0;
            large.Background=compactPreview?StudioPanel:StudioSelected;small.Background=compactPreview?StudioSelected:StudioPanel;
            canvasZoom.MaxWidth=compactPreview?325:Double.PositiveInfinity;
            previewSize.Text=compactPreview?L("Ширина виджета меньше 360 px","For widgets narrower than 360 px"):L("Основной размер","Default size");
        };

        var more=StudioButton("⋯",delegate{});tools.Children.Add(more);
        var menu=new ContextMenu();more.ContextMenu=menu;more.Click+=(s,e)=>{menu.PlacementTarget=more;menu.IsOpen=true;};

        Func<WidgetFile> data=()=>{
            var layout=compactPreview?blocks.Select(b=>ProjectBuilderBlock(b,false)).ToArray():snapshot();
            return new WidgetFile{Name=BuilderTrim(name.Text,80),Blocks=layout.Select(b=>b.Content).ToArray(),Layout=layout};
        };
        var export=new MenuItem{Header=L("Поделиться файлом .dlwidget","Share a .dlwidget file")};menu.Items.Add(export);export.Click+=(s,e)=>{
            if(blocks.Count==0||String.IsNullOrWhiteSpace(name.Text)){info.Text=L("Сначала задай имя и добавь слой.","Enter a name and add a layer first.");return;}
            var d=new SaveFileDialog{Filter=L("Виджет Slot","Slot widget")+"|*.dlwidget",DefaultExt=".dlwidget",AddExtension=true,OverwritePrompt=true};
            if(d.ShowDialog(this)!=true)return;
            try{File.WriteAllText(d.FileName,ExportBuilderFile(data()));info.Text=L("Файл виджета сохранён.","Widget file saved.");}
            catch(Exception error){if(!(error is IOException||error is UnauthorizedAccessException||error is InvalidOperationException||error is FormatException))throw;
                info.Text=L("Не удалось записать файл виджета.","Could not write the widget file.");}
        };
        var import=new MenuItem{Header=L("Открыть файл .dlwidget","Open a .dlwidget file")};menu.Items.Add(import);import.Click+=(s,e)=>{
            var d=new OpenFileDialog{Filter=L("Виджет Slot","Slot widget")+"|*.dlwidget",CheckFileExists=true};
            if(d.ShowDialog(this)!=true)return;
            try{
                WidgetFile item;
                using(var stream=new FileStream(d.FileName,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    if(stream.Length>BuilderFileLimit)throw new FormatException();
                    using(var reader=new StreamReader(stream))item=ParseBuilderFile(reader.ReadToEnd());
                }
                checkpoint();committedName=item.Name;name.Text=item.Name;
                blocks=compactPreview?item.Layout.Select(b=>ProjectBuilderBlock(b,true)).ToList():item.Layout.ToList();
                single(-1);info.Text=L("Файл открыт. Пути ярлыков задаются заново.","Widget opened. Set shortcut targets again locally.");refresh();
            }catch(Exception error){if(!(error is IOException||error is UnauthorizedAccessException||error is InvalidOperationException||
                                         error is FormatException||error is ArgumentException))throw;
                info.Text=L("Не удалось прочитать файл виджета.","Could not read the widget file.");}
        };

        tools.Children.Add(StudioButton(L("Сохранить","Save"),()=>{
            if(blocks.Count==0||String.IsNullOrWhiteSpace(name.Text)){info.Text=L("Задайте имя и добавьте хотя бы один блок.","Enter a name and add at least one layer.");return;}
            var d=data();string key=id??CreateExtra(false,d.Name,false);p.Blocks[key]=d.Blocks;p.StudioBlocks[key]=d.Layout;
            if(key.StartsWith("block-",StringComparison.Ordinal)||p.Titles.ContainsKey(key)){p.Titles[key]=d.Name;tiles[key].Title=d.Name;CardsRefresh(key,d.Name);}
            RefreshBlocks();Save();ShowStudioLibrary();
        },true));
        var templateBox=new StackPanel{Margin=new Thickness(0,0,0,10)};
        templateBox.Children.Add(StudioTitle(L("Начать с шаблона","Start with a template"),14));
        templateBox.Children.Add(StudioButton(L("Время и погода","Time & Weather"),()=>{if(blocks.Count!=0)return;checkpoint();blocks=StudioTemplate(0);if(compactPreview)blocks=blocks.Select(b=>ProjectBuilderBlock(b,true)).ToList();single(1);refresh();},true));
        templateBox.Children.Add(StudioButton(L("Музыка и часы","Music & Clock"),()=>{if(blocks.Count!=0)return;checkpoint();blocks=StudioTemplate(1);if(compactPreview)blocks=blocks.Select(b=>ProjectBuilderBlock(b,true)).ToList();single(1);refresh();}));
        leftPanel.Children.Add(templateBox);
        var choices=new StackPanel();leftPanel.Children.Add(choices);
        Action<string,Point?> add=(kind,where)=>{
            if(blocks.Count>=BuilderLayerLimit)return;
            checkpoint();
            var point=where??new Point(24+(blocks.Count/4)*40,24+(blocks.Count%4)*48);
            if(snap)point=new Point(Math.Round(point.X/8)*8,Math.Round(point.Y/8)*8);
            var b=NewBuilderBlock(kind,point);if(compactPreview)b=ProjectBuilderBlock(b,true);blocks.Add(b);single(blocks.Count-1);refresh();
        };
        string[] russianGroups={"Основное","Часы и дата","Погода","Музыка","Фигуры","Валюты и крипто","Устройства","Задачи и ярлыки"},englishGroups={"Basics","Time & date","Weather","Music","Shapes","Currencies & crypto","Devices","Tasks & shortcuts"};
        string[] groups=russianGroups.Select((g,i)=>L(g,englishGroups[i])).ToArray();
        var cardsByKind=new Dictionary<string,Button>();var rowsByGroup=new StackPanel[groups.Length];
        for(int i=0;i<groups.Length;i++){
            var group=new StackPanel();rowsByGroup[i]=group;choices.Children.Add(group);
            var title=Label(groups[i],11,StudioMuted);title.FontWeight=FontWeights.SemiBold;
            title.Margin=new Thickness(1,8,0,3);group.Children.Add(title);
            foreach(var spec in BuilderKinds.Where(x=>x.Group==i)){
                string kind=spec.Key;
                var button=StudioButton("＋ "+spec.Caption,()=>add(kind,null));button.Tag=kind;button.Template=BuilderCardSkin;button.Cursor=Cursors.Hand;button.ContentTemplate=BuilderCardTemplate(spec);
                button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=new Thickness(4,3,5,3);button.MinHeight=36;
                button.Margin=new Thickness(0,0,0,4);button.ToolTip=L("Перетащи или нажми: ","Drag or click: ")+spec.Caption;
                System.Windows.Automation.AutomationProperties.SetName(button,L("Добавить блок: ","Add block: ")+spec.Caption);
                group.Children.Add(button);cardsByKind[kind]=button;
                Point origin=new Point();bool armed=false;
                button.PreviewMouseLeftButtonDown+=(sender,args)=>{origin=args.GetPosition(button);armed=true;};
                button.PreviewMouseLeftButtonUp+=(sender,args)=>armed=false;
                button.PreviewMouseMove+=(sender,args)=>{
                    if(!armed||args.LeftButton!=MouseButtonState.Pressed)return;
                    var delta=args.GetPosition(button)-origin;
                    if(Math.Abs(delta.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(delta.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                    armed=false;args.Handled=true;button.ReleaseMouseCapture();
                    DragDrop.DoDragDrop(button,new DataObject(BuilderDragFormat,kind),DragDropEffects.Copy);
                };
            }
        }
        var noBlocks=Label(L("Ничего не нашлось","No matching blocks"),12,StudioMuted);noBlocks.Name="BuilderNoBlocks";
        noBlocks.Margin=new Thickness(0,12,0,4);noBlocks.Visibility=Visibility.Collapsed;noBlocks.TextWrapping=TextWrapping.Wrap;choices.Children.Add(noBlocks);
        Action applyFilter=()=>{
            string query=librarySearch.Text.Trim();placeholder.Visibility=ShowIf(query.Length==0);
            templateBox.Visibility=ShowIf(blocks.Count==0&&query.Length==0);
            foreach(var spec in BuilderKinds)cardsByKind[spec.Key].Visibility=ShowIf(spec.Matches(query)||russianGroups[spec.Group].IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0||englishGroups[spec.Group].IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0);
            for(int i=0;i<groups.Length;i++)rowsByGroup[i].Visibility=ShowIf(rowsByGroup[i].Children.OfType<Button>().Any(b=>b.Visibility==Visibility.Visible));
            noBlocks.Visibility=ShowIf(!rowsByGroup.Any(group=>group.Visibility==Visibility.Visible));
        };
        librarySearch.TextChanged+=(sender,args)=>{applyFilter();libraryScroll.ScrollToTop();};
        Action<bool> dropCue=active=>{canvasBorder.BorderBrush=active?StudioMint:StudioEdge;};
        DragEventHandler inspect=(sender,args)=>{bool acceptable=blocks.Count<BuilderLayerLimit&&BuilderDropKind(args.Data)!=null;args.Effects=acceptable?DragDropEffects.Copy:DragDropEffects.None;dropCue(acceptable);args.Handled=true;};
        canvas.DragEnter+=inspect;canvas.DragOver+=inspect;canvas.DragLeave+=(sender,args)=>dropCue(false);
        canvas.Drop+=(sender,args)=>{
            dropCue(false);string kind=BuilderDropKind(args.Data);
            args.Effects=kind!=null&&blocks.Count<BuilderLayerLimit?DragDropEffects.Copy:DragDropEffects.None;
            if(args.Effects==DragDropEffects.Copy){add(kind,args.GetPosition(canvas));canvas.Focus();}
            args.Handled=true;
        };
        var snapOption=Option(leftPanel,L("Привязка к сетке","Snap to grid"),true);snapOption.Checked+=(sender,args)=>snap=true;snapOption.Unchecked+=(sender,args)=>snap=false;

        Action<IEnumerable<int>,bool> choose=(items,extend)=>{
            var indices=items.Distinct().Where(i=>i>=0&&i<blocks.Count).ToArray();
            if(!extend)marked.Clear();
            if(extend&&indices.All(marked.Contains)){foreach(int i in indices)marked.Remove(i);}
            else foreach(int i in indices)marked.Add(i);
            selected=indices.Length>0&&marked.Contains(indices[0])?indices[0]:marked.Count>0?marked.Max():-1;
        };
        Func<List<StudioBlock>> editable=()=>marked.OrderBy(i=>i).Where(i=>!blocks[i].LayerLocked).Select(i=>blocks[i]).ToList();
        string groupLabel=L("Группа","Group");
        var groupButton=StudioButton(L("Сгруппировать","Group"),()=>{
            var items=editable();if(items.Count<2)return;
            checkpoint();string group=Guid.NewGuid().ToString("N");foreach(var b in items)b.Group=group;refresh();
        });
        groupButton.Name="BuilderGroup";groupButton.ToolTip=L("Сгруппировать выбранные слои (Ctrl+G)","Group selected layers (Ctrl+G)");groupTools.Children.Add(groupButton);
        var ungroupButton=StudioButton(L("Разгруппировать","Ungroup"),()=>{
            var ids=new HashSet<string>(editable().Where(b=>b.Group.Length>0).Select(b=>b.Group));
            if(ids.Count==0)return;
            checkpoint();foreach(var b in blocks.Where(b=>ids.Contains(b.Group)))b.Group="";
            refresh();
        });
        ungroupButton.Name="BuilderUngroup";groupTools.Children.Add(ungroupButton);
        var alignButton=StudioButton(L("Выровнять","Align"),delegate{});alignButton.Name="BuilderAlign";
        var alignMenu=new ContextMenu();alignButton.ContextMenu=alignMenu;
        alignButton.Click+=(s,e)=>{alignMenu.PlacementTarget=alignButton;alignMenu.IsOpen=true;};
        string[] labelsRu={"По левому краю","По центру X","По правому краю","По верхнему краю","По центру Y","По нижнему краю","Равные интервалы по X","Равные интервалы по Y"};
        string[] labelsEn={"Left edges","Horizontal centers","Right edges","Top edges","Vertical centers","Bottom edges","Equal horizontal gaps","Equal vertical gaps"};
        for(int alignIndex=0;alignIndex<labelsRu.Length;alignIndex++){
            int mode=alignIndex;
            if(mode==6)alignMenu.Items.Add(new Separator());
            var item=new MenuItem{Header=L(labelsRu[mode],labelsEn[mode])};
            item.Click+=(s,e)=>{
                var items=editable();
                if(items.Count<(mode<6?2:3))return;
                checkpoint();if(mode<6)BuilderAlign(items,mode);else BuilderDistribute(items,mode==6);refresh();
            };
            alignMenu.Items.Add(item);
        }
        groupTools.Children.Add(alignButton);
        foreach(var action in new[]{groupButton,ungroupButton,alignButton}){
            action.Padding=new Thickness(7,3,7,3);action.MinHeight=25;action.FontSize=11;action.Margin=new Thickness(0,0,3,3);
        }
        int draggingLayer=-1;
        var collapsedGroups=new HashSet<string>();
        Action<int,bool> layerRow=(choice,indented)=>{
            var block=blocks[choice];
            var row=new DockPanel{Margin=new Thickness(indented?12:0,1,0,0),Name="BuilderLayerRow"};
            var visible=StudioButton(block.LayerHidden?"○":"●",()=>{checkpoint();block.LayerHidden=!block.LayerHidden;refresh();});
            var locked=StudioButton(block.LayerLocked?"▪":"▫",()=>{checkpoint();block.LayerLocked=!block.LayerLocked;refresh();});
            visible.Name="BuilderLayerVisibility";locked.Name="BuilderLayerLock";visible.ToolTip=block.LayerHidden?L("Показать слой","Show layer"):L("Скрыть слой","Hide layer");
            locked.ToolTip=block.LayerLocked?L("Разблокировать слой","Unlock layer"):L("Заблокировать слой","Lock layer");
            foreach(var icon in new[]{locked,visible}){
                DockPanel.SetDock(icon,Dock.Right);icon.Width=23;icon.MinHeight=25;icon.Padding=new Thickness(0);
                icon.Foreground=StudioMuted;
                System.Windows.Automation.AutomationProperties.SetName(icon,(string)icon.ToolTip);
                row.Children.Add(icon);
            }
            string title=BuilderLayerName(block);string shortTitle=title.Length>18?title.Substring(0,17)+"…":title;
            var button=StudioButton(shortTitle,()=>{choose(new[]{choice},(Keyboard.Modifiers&ModifierKeys.Control)!=0);refresh();},marked.Contains(choice));
            button.ToolTip=title;button.Name="BuilderChooseLayer";button.MinHeight=25;button.Padding=new Thickness(5,2,5,2);

            button.HorizontalContentAlignment=HorizontalAlignment.Left;if(block.LayerHidden)button.Opacity=.5;
            row.AllowDrop=true;Point dragStart=new Point();bool armed=false;
            button.PreviewMouseLeftButtonDown+=(s,e)=>{dragStart=e.GetPosition(button);armed=!block.LayerLocked;};
            button.PreviewMouseLeftButtonUp+=(s,e)=>armed=false;
            button.PreviewMouseMove+=(s,e)=>{
                if(!armed||e.LeftButton!=MouseButtonState.Pressed)return;
                var motion=e.GetPosition(button)-dragStart;
                if(Math.Abs(motion.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(motion.Y)<SystemParameters.MinimumVerticalDragDistance)return;
                armed=false;e.Handled=true;button.ReleaseMouseCapture();
                // Keep the layer index local instead of deserializing data from other windows.
                draggingLayer=choice;
                try{DragDrop.DoDragDrop(row,new DataObject(DataFormats.UnicodeText,"Slot Layer"),DragDropEffects.Move);}
                finally{draggingLayer=-1;}
            };
            Func<DragEventArgs,int> sourceOf=e=>{
                int from=draggingLayer;
                return from>=0&&from<blocks.Count&&from!=choice&&!blocks[from].LayerLocked?from:-1;
            };
            row.DragOver+=(s,e)=>{e.Effects=sourceOf(e)>=0?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;};
            row.Drop+=(s,e)=>{
                int from=sourceOf(e);e.Handled=true;e.Effects=from>=0?DragDropEffects.Move:DragDropEffects.None;
                if(from<0)return;
                // The list is drawn from front to back (larger canvas indexes first).
                int insert=choice+(e.GetPosition(row).Y<=row.ActualHeight/2?1:0);
                if(from<insert)insert--;if(from==insert)return;
                checkpoint();var dragged=blocks[from];blocks.RemoveAt(from);blocks.Insert(insert,dragged);single(insert);refresh();
            };
            row.Children.Add(button);layerList.Children.Add(row);

        };
        layers=()=>{
            applyFilter();layerList.Children.Clear();layerCount.Text=L("Слои · ","Layers · ")+blocks.Count;
            int movable=editable().Count;
            groupButton.IsEnabled=movable>=2;
            ungroupButton.IsEnabled=editable().Any(b=>b.Group.Length>0);
            alignButton.IsEnabled=movable>=2;
            foreach(var item in alignMenu.Items.OfType<MenuItem>().Skip(6))item.IsEnabled=movable>=3;
            var reported=new HashSet<string>();
            int groupNumber=0;
            for(int i=blocks.Count-1;i>=0;i--){
                string group=blocks[i].Group;
                if(String.IsNullOrEmpty(group)){layerRow(i,false);continue;}
                if(!reported.Add(group))continue;
                int[] children=Enumerable.Range(0,blocks.Count).Reverse().Where(j=>blocks[j].Group==group).ToArray();
                var groupRow=new DockPanel();
                bool closed=collapsedGroups.Contains(group);
                var collapse=StudioButton(closed?"▸":"▾",()=>{
                    if(!collapsedGroups.Add(group))collapsedGroups.Remove(group);
                    layers();
                });
                collapse.Name="BuilderCollapseGroup";collapse.ToolTip=closed?L("Раскрыть группу","Expand group"):L("Свернуть группу","Collapse group");
                collapse.Width=24;collapse.MinHeight=27;collapse.Padding=new Thickness(0);
                System.Windows.Automation.AutomationProperties.SetName(collapse,(string)collapse.ToolTip);
                DockPanel.SetDock(collapse,Dock.Left);groupRow.Children.Add(collapse);
                var label=StudioButton(groupLabel+" "+(++groupNumber)+" · "+children.Length,()=>{
                    choose(children,(Keyboard.Modifiers&ModifierKeys.Control)!=0);refresh();
                },children.All(marked.Contains));
                label.Name="BuilderLayerGroup";label.HorizontalContentAlignment=HorizontalAlignment.Left;
                label.MinHeight=27;label.Padding=new Thickness(5,2,5,2);groupRow.Children.Add(label);layerList.Children.Add(groupRow);
                if(!closed)foreach(int child in children)layerRow(child,true);
            }
        };
        Action<int> moveLayer=direction=>{
            var chosen=new HashSet<StudioBlock>(editable());if(chosen.Count==0)return;
            var moved=blocks.ToList();
            int start=direction>0?moved.Count-1:0,finish=direction>0?-1:moved.Count;
            for(int i=start;i!=finish;i-=direction){
                int other=i+direction;
                if(other>=0&&other<moved.Count&&chosen.Contains(moved[i])&&!chosen.Contains(moved[other])){
                    var temp=moved[i];moved[i]=moved[other];moved[other]=temp;
                }
            }
            if(moved.SequenceEqual(blocks))return;
            checkpoint();
            choose(Enumerable.Range(0,moved.Count).Where(i=>chosen.Contains(moved[i])).ToArray(),false);
            blocks=moved;refresh();
        };
        Action delete=()=>{
            var chosen=new HashSet<StudioBlock>(editable());if(chosen.Count==0)return;
            checkpoint();blocks.RemoveAll(chosen.Contains);single(-1);refresh();
        };
        Action duplicate=()=>{
            var items=editable();
            if(items.Count==0||blocks.Count+items.Count>BuilderLayerLimit)return;
            checkpoint();int index=blocks.Count;var duplicateGroups=new Dictionary<string,string>();
            foreach(var original in items){
                var copy=original.Copy();copy.X+=16;copy.Y+=16;
                if(copy.Group.Length>0){
                    string group;
                    if(!duplicateGroups.TryGetValue(copy.Group,out group)){group=Guid.NewGuid().ToString("N");duplicateGroups[copy.Group]=group;}
                    copy.Group=group;
                }
                NormalizeBlock(copy);blocks.Add(copy);
            }
            choose(Enumerable.Range(index,items.Count),false);refresh();
        };
        Action center=()=>{
            var items=editable();if(items.Count==0)return;
            var r=BuilderSelectionBounds(items);checkpoint();
            foreach(var b in items){b.X+=(420-r.Width)/2-r.X;b.Y+=(280-r.Height)/2-r.Y;NormalizeBlock(b);}
            refresh();
        };

        paint=()=>{
            canvas.Children.Clear();canvas.Children.Add(new Border{Background=ColorBrush("#80101620"),Width=420,Height=280,IsHitTestVisible=false});
            if(blocks.Count==0){
                var hint=new StackPanel{Width=380,IsHitTestVisible=false};
                var main=StudioTitle(L("Перетащи блок сюда","Drop a block here"),22);main.HorizontalAlignment=HorizontalAlignment.Center;hint.Children.Add(main);
                var detail=Label(L("Или выбери блок в библиотеке слева","Or select a block from the library"),13,StudioMuted);
                detail.Margin=new Thickness(0,8,0,0);detail.HorizontalAlignment=HorizontalAlignment.Center;hint.Children.Add(detail);
                Canvas.SetLeft(hint,20);Canvas.SetTop(hint,107);canvas.Children.Add(hint);
            }
            for(int i=0;i<blocks.Count;i++){
                int current=i;var b=blocks[i];if(b.LayerHidden)continue;var g=new Grid{Tag=b,Width=b.Width,Height=b.Height,Background=ColorBrush("#01000000"),Cursor=b.LayerLocked?Cursors.Arrow:Cursors.SizeAll,ClipToBounds=true};g.Children.Add(StudioBlockElement(b));
                var edge=new Border{BorderBrush=marked.Contains(i)?StudioMint:Brushes.Transparent,BorderThickness=new Thickness(1),IsHitTestVisible=false};g.Children.Add(edge);
                Canvas.SetLeft(g,b.X);Canvas.SetTop(g,b.Y);canvas.Children.Add(g);
                Point start=new Point();Rect bounds=Rect.Empty;Dictionary<StudioBlock,Point> moving=null;bool copied=false;

                g.MouseLeftButtonDown+=(s,e)=>{
                    canvas.Focus();
                    bool extend=(Keyboard.Modifiers&ModifierKeys.Control)!=0,individual=(Keyboard.Modifiers&ModifierKeys.Alt)!=0;
                    if(!marked.Contains(current)||extend||individual){
                        var indices=individual||b.Group.Length==0?new[]{current}:Enumerable.Range(0,blocks.Count).Where(j=>blocks[j].Group==b.Group).ToArray();
                        choose(indices,extend);
                    }else selected=current;
                    layers();prop();
                    foreach(var grid in canvas.Children.OfType<Grid>()){
                        int layer=blocks.IndexOf((StudioBlock)grid.Tag);
                        if(grid.Children.Count>1)((Border)grid.Children[1]).BorderBrush=marked.Contains(layer)?StudioMint:Brushes.Transparent;
                    }
                    if(!extend&&marked.Contains(current)&&!b.LayerLocked){
                        moving=editable().Where(x=>!x.LayerHidden).ToDictionary(x=>x,x=>new Point(x.X,x.Y));
                        if(moving.Count>0){bounds=BuilderSelectionBounds(moving.Keys);start=e.GetPosition(canvas);copied=false;g.CaptureMouse();}
                    }
                    e.Handled=true;
                };
                g.MouseMove+=(s,e)=>{
                    if(!g.IsMouseCaptured||moving==null||moving.Count==0)return;
                    var d=e.GetPosition(canvas)-start;if(d.Length<2&&!copied)return;
                    double dx=snap?Math.Round((bounds.X+d.X)/8)*8-bounds.X:d.X;
                    double dy=snap?Math.Round((bounds.Y+d.Y)/8)*8-bounds.Y:d.Y;
                    dx=Bound(dx,-bounds.Left,420-bounds.Right);dy=Bound(dy,-bounds.Top,280-bounds.Bottom);
                    if(!copied){if(Math.Abs(dx)<.01&&Math.Abs(dy)<.01)return;checkpoint();copied=true;}
                    foreach(var cell in canvas.Children.OfType<Grid>()){
                        var item=(StudioBlock)cell.Tag;Point origin;
                        if(!moving.TryGetValue(item,out origin))continue;
                        item.X=origin.X+dx;item.Y=origin.Y+dy;Canvas.SetLeft(cell,item.X);Canvas.SetTop(cell,item.Y);
                    }
                };
                g.MouseLeftButtonUp+=(s,e)=>{if(!g.IsMouseCaptured)return;g.ReleaseMouseCapture();refresh();e.Handled=true;};
                if(i==selected&&marked.Count==1&&!b.LayerLocked){

                    var thumb=new Thumb{Width=12,Height=12,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Cursor=Cursors.SizeNWSE,Background=StudioMint};
                    g.Children.Add(thumb);double rw=0,rh=0;Point dragOrigin=new Point();bool resizing=false;
                    thumb.DragStarted+=(s,e)=>{resizing=false;rw=b.Width;rh=b.Height;dragOrigin=Mouse.GetPosition(canvas);};
                    thumb.DragDelta+=(s,e)=>{
                        var delta=Mouse.GetPosition(canvas)-dragOrigin;
                        if(!resizing){if(delta.Length<1)return;checkpoint();resizing=true;}
                        double width=rw+delta.X,height=rh+delta.Y;
                        b.Width=Bound(snap?Math.Round(width/8)*8:width,25,420-b.X);b.Height=Bound(snap?Math.Round(height/8)*8:height,24,280-b.Y);
                        g.Width=b.Width;g.Height=b.Height;
                        if(b.Content=="Обложка"){g.Children.RemoveAt(0);g.Children.Insert(0,StudioBlockElement(b));}
                    };
                    thumb.DragCompleted+=(s,e)=>{if(e.Canceled&&resizing){b.Width=rw;b.Height=rh;}refresh();};
                }
            }
        };
        prop=()=>{

            properties.Children.Clear();
            if(selected<0||selected>=blocks.Count){
                var hint=Label(L("Выбери слой на холсте или в списке. Alt + клик выбирает отдельный слой в группе.","Select a layer on the canvas or in the list. Alt + click selects one layer in a group."),12,StudioMuted);
                hint.Margin=new Thickness(0,8,0,0);hint.TextWrapping=TextWrapping.Wrap;properties.Children.Add(hint);return;
            }
            if(marked.Count>1){
                var multi=Label(L("Выбрано слоёв: ","Layers selected: ")+marked.Count,12,StudioMuted);
                multi.Margin=new Thickness(0,8,0,0);properties.Children.Add(multi);
                var hint=Label(L("Перемести вместе, сгруппируй или выровняй.","Move, group, or align them together."),11,StudioMuted);
                hint.TextWrapping=TextWrapping.Wrap;properties.Children.Add(hint);
            }
            var b=blocks[selected];var kind=BlockKind(b.Content);

            bool cover=kind=="Обложка",shape=BuilderShape(kind),line=kind=="Линия",market=IsMarketBuilderBlock(kind);
            var selectedTitle=StudioTitle(BlockKindCaption(kind),16);selectedTitle.TextTrimming=TextTrimming.CharacterEllipsis;
            selectedTitle.Margin=new Thickness(0,10,0,6);properties.Children.Add(selectedTitle);

            properties.Children.Add(Label(L("Название слоя","Layer name"),11,StudioMuted));
            var layerName=new TextBox{Name="BuilderLayerName",Text=b.LayerName,MaxLength=60,
                ToolTip=L("Пустое поле оставляет стандартное имя","Leave empty for the default name")};
            properties.Children.Add(layerName);
            Action rename=()=>{
                string value=BuilderTrim(layerName.Text,60);
                if(value==b.LayerName||b.LayerLocked)return;
                checkpoint();b.LayerName=value;layers();
            };
            layerName.IsReadOnly=b.LayerLocked;
            layerName.LostKeyboardFocus+=(s,e)=>rename();
            layerName.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){rename();e.Handled=true;}};
            if(b.LayerLocked){
                var hint=Label(L("Слой заблокирован. Разблокируй его в списке слоёв.","Layer is locked. Unlock it in the layer list."),11,StudioMuted);
                hint.TextWrapping=TextWrapping.Wrap;properties.Children.Add(hint);return;
            }
            Action redraw=()=>{paint();layers();};
            if(market){
                AddBuilderMarketOptions(properties,b,checkpoint,redraw);
            }
            if(kind=="Заряд устройства"||kind=="Ярлык")AddUtilityBlockOptions(properties,b,checkpoint,redraw);
            if(kind=="Текст"){
                properties.Children.Add(Label(L("Содержимое","Content"),11,StudioMuted));
                var literal=new TextBox{Name="BuilderTextContent",Text=LayerTitle(b),MaxLength=294,TextWrapping=TextWrapping.Wrap,MinHeight=38};
                Action apply=()=>{string value="Текст:"+literal.Text;if(b.Content==value)return;checkpoint();b.Content=value;NormalizeBlock(b);redraw();};
                literal.LostKeyboardFocus+=(sender,args)=>apply();
                literal.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.Enter){apply();args.Handled=true;}};
                properties.Children.Add(literal);
            }
            Action<string> heading=label=>{
                var t=Label(label,11,StudioMuted);t.FontWeight=FontWeights.SemiBold;t.Margin=new Thickness(0,9,0,3);properties.Children.Add(t);
            };
            var updateFields=new List<Action>();bool committing=false;
            Func<Panel,string,Func<double>,Action<double>,TextBox> number=(host,label,value,update)=>{
                var column=new StackPanel{Margin=new Thickness(0,0,4,4)};
                column.Children.Add(Label(label,11,StudioMuted));
                var field=new TextBox{Text=value().ToString("0.##",CultureInfo.CurrentCulture),MinHeight=26};column.Children.Add(field);host.Children.Add(column);
                System.Windows.Automation.AutomationProperties.SetName(field,label);
                updateFields.Add(()=>field.Text=value().ToString("0.##",CultureInfo.CurrentCulture));
                Action apply=()=>{
                    if(committing)return;committing=true;
                    double raw;if(Double.TryParse(field.Text,out raw)&&!Double.IsNaN(raw)&&!Double.IsInfinity(raw)&&Math.Abs(raw-value())>.0001){checkpoint();update(raw);NormalizeBlock(b);redraw();}
                    foreach(var sync in updateFields)sync();committing=false;
                };
                field.LostKeyboardFocus+=(sender,args)=>apply();
                field.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.Enter){apply();args.Handled=true;}};
                return field;
            };
            Func<UniformGrid> pair=()=>{var row=new UniformGrid{Columns=2};properties.Children.Add(row);return row;};
            heading(L("Положение и размер","Position & size"));
            var position=pair();number(position,"X",()=>b.X,n=>b.X=n);number(position,"Y",()=>b.Y,n=>b.Y=n);
            var dimensions=pair();number(dimensions,L("Ширина","Width"),()=>b.Width,n=>b.Width=n);number(dimensions,L("Высота","Height"),()=>b.Height,n=>b.Height=n);
            heading(L("Внешний вид","Appearance"));
            var appearance=pair();number(appearance,L("Видимость, %","Opacity, %"),()=>b.Opacity*100,n=>b.Opacity=n/100);
            if(!shape&&!cover)number(appearance,L("Размер текста","Text size"),()=>b.Size,n=>b.Size=n);
            else if(line)number(appearance,L("Толщина","Thickness"),()=>b.Size*.5,n=>b.Size=Bound(n,1,16)*2);
            else if(cover||kind=="Прямоугольник")number(appearance,L("Скругление","Corner radius"),()=>b.Radius,n=>b.Radius=n);
            if(!cover){
                var colors=new DockPanel{Margin=new Thickness(0,4,0,5)};
                var swatch=new Border{Width=25,CornerRadius=new CornerRadius(5),Background=ColorBrush(b.Ink),Margin=new Thickness(0,0,5,0)};
                DockPanel.SetDock(swatch,Dock.Left);colors.Children.Add(swatch);
                var color=new TextBox{Name="BuilderBlockColor",Text=b.Ink,MinHeight=26,ToolTip=L("Цвет в HEX или RGB","Color in HEX or RGB")};colors.Children.Add(color);properties.Children.Add(colors);
                var palette=new WrapPanel();properties.Children.Add(palette);
                Action<string> apply=hex=>{if(hex==null||b.Ink==hex)return;checkpoint();b.Ink=hex;swatch.Background=ColorBrush(b.Ink);redraw();};
                color.LostKeyboardFocus+=(sender,args)=>{apply(NormalizeColorInput(color.Text));color.Text=b.Ink;};
                color.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.Enter){apply(NormalizeColorInput(color.Text));color.Text=b.Ink;args.Handled=true;}};
                foreach(string hex in new[]{"#F3F6F9","#9CE7C1","#91C9F0","#F0BA95","#C6A7ED","#242C39"}){
                    string value=hex;var sample=StudioButton("",()=>{apply(value);color.Text=b.Ink;});
                    sample.Width=20;sample.Height=19;sample.MinHeight=19;sample.Padding=new Thickness(0);sample.Margin=new Thickness(0,0,3,3);
                    sample.Background=ColorBrush(value);sample.ToolTip=value;System.Windows.Automation.AutomationProperties.SetName(sample,value);palette.Children.Add(sample);
                }
            }
            if(!shape&&!cover){
                var align=new ComboBox{Name="BuilderTextAlign",Margin=new Thickness(0,4,0,3)};var values=new[]{"left","center","right"};
                align.Items.Add(L("По левому краю","Align left"));align.Items.Add(L("По центру","Align center"));align.Items.Add(L("По правому краю","Align right"));
                align.SelectedIndex=Array.IndexOf(values,b.Align);align.SelectionChanged+=(sender,args)=>{if(align.SelectedIndex<0||b.Align==values[align.SelectedIndex])return;checkpoint();b.Align=values[align.SelectedIndex];redraw();};
                properties.Children.Add(align);
                var bold=Option(properties,L("Полужирный","Semibold"),b.Bold);
                Action setBold=()=>{if(b.Bold==(bold.IsChecked==true))return;checkpoint();b.Bold=bold.IsChecked==true;redraw();};
                bold.Checked+=(sender,args)=>setBold();bold.Unchecked+=(sender,args)=>setBold();
            }
            var layerActions=new Expander{Header=L("Действия со слоем","Layer actions"),Foreground=StudioMuted,Margin=new Thickness(0,8,0,0)};
            var operations=new StackPanel();layerActions.Content=operations;properties.Children.Add(layerActions);
            operations.Children.Add(StudioButton(L("Выше в слоях","Move layer up"),()=>moveLayer(1)));operations.Children.Add(StudioButton(L("Ниже в слоях","Move layer down"),()=>moveLayer(-1)));
            operations.Children.Add(StudioButton(L("Дублировать слой","Duplicate layer"),duplicate));operations.Children.Add(StudioButton(L("В центр холста","Center on canvas"),center));operations.Children.Add(StudioButton(L("Удалить блок","Delete layer"),delete));
        };

        canvas.MouseLeftButtonDown+=(sender,args)=>{if(ReferenceEquals(args.OriginalSource,canvas)){canvas.Focus();single(-1);refresh();}};
        view.PreviewKeyDown+=(s,e)=>{
            if(e.OriginalSource is TextBox)return;
            bool control=(Keyboard.Modifiers&ModifierKeys.Control)!=0,shift=(Keyboard.Modifiers&ModifierKeys.Shift)!=0;
            if(control){
                if(e.Key==Key.Z){if(shift)next();else prev();e.Handled=true;}
                if(e.Key==Key.Y){next();e.Handled=true;}
                if(e.Key==Key.D){duplicate();e.Handled=true;}
                if(e.Key==Key.G){
                    var action=shift?ungroupButton:groupButton;
                    if(action.IsEnabled)action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    e.Handled=true;
                }
                return;
            }
            if(selected<0||e.OriginalSource is ComboBox||e.OriginalSource is ComboBoxItem||e.OriginalSource is Slider)return;
            if(e.Key==Key.Delete){delete();e.Handled=true;return;}
            int n=shift?8:1;double x=e.Key==Key.Left?-n:e.Key==Key.Right?n:0,y=e.Key==Key.Up?-n:e.Key==Key.Down?n:0;
            if(x!=0||y!=0){
                var items=editable();var r=BuilderSelectionBounds(items);
                if(r.IsEmpty)return;
                x=Bound(x,-r.Left,420-r.Right);y=Bound(y,-r.Top,280-r.Bottom);
                if(x==0&&y==0)return;
                checkpoint();foreach(var b in items){b.X+=x;b.Y+=y;}refresh();e.Handled=true;
            }
        };

        SetStudioSection("Конструктор",view);refresh();
    }
    void AddUtilityBlockOptions(Panel box,StudioBlock b,Action checkpoint,Action redraw){
        if(b.Content=="Заряд устройства"){
            box.Children.Add(Label(L("Тип устройства","Device type"),11,StudioMuted));
            var edit=new ComboBox{Name="BatteryBuilderFilter",ItemsSource=batteryFilters.Select(BatteryName).ToArray(),
                SelectedIndex=Array.IndexOf(batteryFilters,BatteryFilter(b.BatteryFilter)),MinHeight=28};
            box.Children.Add(edit);
            edit.SelectionChanged+=(sender,args)=>{
                if(edit.SelectedIndex<0)return;
                string value=batteryFilters[edit.SelectedIndex];if(value==BatteryFilter(b.BatteryFilter))return;
                checkpoint();b.BatteryFilter=value;redraw();
            };return;
        }
        box.Children.Add(Label(L("Подпись ярлыка","Shortcut label"),11,StudioMuted));
        var title=new TextBox{Name="ShortcutBuilderName",Text=b.ShortcutName??"",MaxLength=60};box.Children.Add(title);
        box.Children.Add(Label(L("Полный путь или ссылка HTTP(S)","Full path or HTTP(S) URL"),11,StudioMuted));
        var target=new TextBox{Name="ShortcutBuilderTarget",Text=b.ShortcutTarget??"",MaxLength=2048};box.Children.Add(target);
        var status=Label("",11,StudioMuted);status.TextWrapping=TextWrapping.Wrap;box.Children.Add(status);
        Action commitTarget=()=>{
            var value=target.Text.Trim();string normalized,type;
            if(value.Length>0&&!TryLauncherTarget(value,out normalized,out type)){status.Text=L("Укажи существующую папку, EXE или веб-ссылку.","Choose an existing folder, EXE, or web link.");return;}
            status.Text="";if(value==b.ShortcutTarget)return;checkpoint();b.ShortcutTarget=value;redraw();
        };
        Action commitTitle=()=>{var value=title.Text.Trim();if(value==b.ShortcutName)return;checkpoint();b.ShortcutName=value;redraw();};
        title.LostKeyboardFocus+=(s,e)=>commitTitle();target.LostKeyboardFocus+=(s,e)=>commitTarget();
        title.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){commitTitle();e.Handled=true;}};
        target.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){commitTarget();e.Handled=true;}};
    }
    void AddBuilderMarketOptions(Panel box,StudioBlock block,Action checkpoint,Action redraw){
        var source=NewMarketSource(block.MarketFrom);source.Name="MarketBuilderSource";
        box.Children.Add(Label(L("Из валюты","From currency"),11,StudioMuted));box.Children.Add(source);
        var target=NewMarketSource(block.MarketTo);target.ItemsSource=block.Content=="Курс криптовалюты"?MarketBook.Crypto:MarketBook.Fiat;
        target.SelectedItem=block.MarketTo;target.Name="MarketBuilderTarget";
        System.Windows.Automation.AutomationProperties.SetName(target,L("В валюту","To currency"));
        box.Children.Add(Label(L("В валюту","To currency"),11,StudioMuted));box.Children.Add(target);
        source.SelectionChanged+=(sender,args)=>{string choice=source.SelectedItem as string;if(choice==null||choice==block.MarketFrom)return;checkpoint();block.MarketFrom=choice;redraw();};
        target.SelectionChanged+=(sender,args)=>{string choice=target.SelectedItem as string;if(choice==null||choice==block.MarketTo)return;checkpoint();block.MarketTo=choice;redraw();};
        var amount=NewMarketAmount(block.MarketAmount);amount.Name="MarketBuilderAmount";
        box.Children.Add(Label(L("Сумма","Amount"),11,StudioMuted));box.Children.Add(amount);
        Action apply=()=>{
            decimal value;if(TryMarketAmount(amount.Text,out value)&&value!=block.MarketAmount){checkpoint();block.MarketAmount=value;redraw();}
            amount.Text=FormatMarketAmount(block.MarketAmount);
        };
        amount.LostKeyboardFocus+=(sender,args)=>apply();
        amount.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.Enter){apply();args.Handled=true;}};
    }
    void CheckBuilderBlockLibrary(){
        ShowStudioLibrary();
        var entry=StudioTestChildren(studioContent).OfType<Button>().Single(b=>b.Name=="LibraryCreateWidget");
        CheckStudio(!studioNav.Children.OfType<Button>().Any(b=>Equals(b.Tag,"Конструктор")),"Builder entry is in Library, not its own navigation tab");
        entry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var library=StudioTestChildren(studioContent).OfType<DockPanel>().Single(x=>x.Name=="BuilderBlockLibrary");
        var searchBox=StudioTestChildren(library).OfType<TextBox>().Single(x=>x.Name=="BuilderBlockSearch");
        var canvas=StudioTestChildren(studioContent).OfType<Canvas>().Single(x=>x.Name=="BuilderCanvas");
        var cards=StudioTestChildren(library).OfType<Button>().Where(b=>b.Tag is string).ToArray();
        CheckStudio(cards.Length==BuilderKinds.Length&&cards.Length==22&&cards.All(x=>x.ContentTemplate!=null),"All constructor blocks have previews");
        searchBox.Text="cover";
        var coverButton=cards.Single(b=>(string)b.Tag=="Обложка");
        CheckStudio(coverButton.Visibility==Visibility.Visible&&cards.Count(b=>b.Visibility==Visibility.Visible)==1,"Bilingual builder search");
        searchBox.Text="nonsense";
        CheckStudio(StudioTestChildren(library).OfType<TextBlock>().Single(x=>x.Name=="BuilderNoBlocks").Visibility==Visibility.Visible,"Builder search no results");
        searchBox.Clear();
        CheckStudio(canvas.AllowDrop&&BuilderDropKind(new DataObject(BuilderDragFormat,"Обложка"))=="Обложка"&&BuilderDropKind(new DataObject(BuilderDragFormat,"unknown"))==null,"Drop accepts only known blocks");
        coverButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var coverCell=canvas.Children.OfType<Grid>().Single();
        CheckStudio(((StudioBlock)coverCell.Tag).Content=="Обложка"&&((Grid)coverCell.Children[0]).Children.OfType<Image>().Any(),"Click drops a cover block");
        cards.Single(b=>(string)b.Tag=="Текст").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        StudioTestChildren(studioContent).OfType<ComboBox>().Single(x=>x.Name=="BuilderTextAlign").SelectedIndex=1;
        var cell=canvas.Children.OfType<Grid>().Last();var block=(StudioBlock)cell.Tag;
        CheckStudio(((TextBlock)cell.Children[0]).TextAlignment==TextAlignment.Center,"Changing alignment updates the canvas");
        var saved=json.Deserialize<StudioBlock>(json.Serialize(block.Copy()));
        CheckStudio(saved.Align=="center"&&saved.Opacity==1,"New styling is saved");
        var legacy=json.Deserialize<StudioBlock>("{\"Content\":\"Трек\"}");
        CheckStudio(legacy.Align=="left"&&legacy.Opacity==1,"Legacy layouts keep default styling");
        cards.Single(b=>(string)b.Tag=="Курс криптовалюты").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var pair=StudioTestChildren(studioContent).OfType<ComboBox>().Single(x=>x.Name=="MarketBuilderTarget");
        pair.SelectedItem="ETH";
        var marketBlock=(StudioBlock)canvas.Children.OfType<Grid>().Last().Tag;
        CheckStudio(marketBlock.MarketFrom=="USD"&&marketBlock.MarketTo=="ETH"&&LayerValue(marketBlock).EndsWith(" ETH"),
            "Market blocks can choose a real pair and retain the currency code even offline");

        var compact=StudioTestChildren(studioContent).OfType<Button>().Single(b=>b.Name=="BuilderPreviewCompact");
        compact.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(canvas.Children.OfType<Grid>().Count()==3&&compact.IsEnabled,"Compact builder entry preserves every layer");
        var visibilityButton=StudioTestChildren(studioContent).OfType<Button>().First(b=>b.Name=="BuilderLayerVisibility");
        visibilityButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(canvas.Children.OfType<Grid>().Count()==2,"Layer visibility updates the canvas");
        StudioTestChildren(studioContent).OfType<Button>().Single(b=>b.Name=="BuilderUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(canvas.Children.OfType<Grid>().Count()==3,"Undo restores visibility in the compact layout");
        var wide=new StudioBlock{Content="Время",X=12,Y=10,Width=130,Height=45,LayerName="Custom label",Group=Guid.NewGuid().ToString("N")};
        var narrow=ProjectBuilderBlock(wide,true);narrow.X=32;narrow.Width=60;
        var both=ProjectBuilderBlock(narrow,false);
        CheckStudio(both.X==12&&both.Width==130&&both.Compact.X==32&&both.Compact.Width==60&&wide.Compact==null,
            "Compact coordinates round-trip independently from standard coordinates");
        var arrangement=new[]{new StudioBlock{Content="Время",X=15,Width=50},new StudioBlock{Content="Дата",X=80,Width=50},new StudioBlock{Content="Погода",X=240,Width=50}};
        BuilderDistribute(arrangement,true);
        CheckStudio(Math.Abs((arrangement[2].X-arrangement[1].X)-(arrangement[1].X-arrangement[0].X))<.01,"Builder distributes equal spacing");
        BuilderAlign(arrangement,0);CheckStudio(arrangement.All(x=>x.X==15),"Builder aligns selected edges");
        var shortcut=new StudioBlock{Content="Ярлык",ShortcutTarget=@"C:\private\personal.exe"};
        var file=new WidgetFile{Name="Shared",Blocks=new[]{both.Content,shortcut.Content},Layout=new[]{both,shortcut}};
        string export=ExportBuilderFile(file);var imported=ParseBuilderFile(export);
        CheckStudio(imported.Layout[0].LayerName=="Custom label"&&imported.Layout[0].Group==wide.Group&&imported.Layout[0].Compact.X==32&&
            imported.Layout[1].ShortcutTarget==""&&!export.Contains("personal.exe"),"Widget sharing preserves styling, groups and compact layout without private shortcut paths");
        bool unknown=false;
        try{ParseBuilderFile("{\"Name\":\"Shared\",\"Blocks\":[\"Unknown\"]}");}catch(FormatException){unknown=true;}
        CheckStudio(unknown,"Widget file rejects unknown layer types");
        ShowStudioLibrary();
    }
    void CardsRefresh(string key,string name){
        Border card;
        if(!covers.TryGetValue(key,out card))return;
        var parent=card.Parent as Panel;int index=parent==null?-1:parent.Children.IndexOf(card);
        if(parent!=null)parent.Children.Remove(card);
        Card(key,name,"⊞");var newer=covers[key];
        if(parent!=null&&ReferenceEquals(newer.Parent,parent)&&index>=0){
            parent.Children.Remove(newer);parent.Children.Insert(Math.Min(index,parent.Children.Count),newer);
        }
        newer.Width=card.Width;newer.Height=card.Height;
    }
}
