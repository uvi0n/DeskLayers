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

public class StudioBlock {
    public string Content="", Ink="#F3F6F9";
    public double X,Y,Width=150,Height=48,Size=22;
    public StudioBlock Copy(){return (StudioBlock)MemberwiseClone();}
}
public partial class Desk {
    static readonly string[] BuilderKinds={"Текст","Время","Дата","Трек","Погода","Линия"};
    static string BlockKindCaption(string kind){
        switch(kind){
            case "Текст":return L(kind,"Text");
            case "Время":return L(kind,"Time");
            case "Дата":return L(kind,"Date");
            case "Трек":return L(kind,"Track");
            case "Погода":return L(kind,"Weather");
            case "Линия":return L(kind,"Line");
            default:return kind;
        }
    }
    static string BlockKind(string value){return value.StartsWith("Текст:")?"Текст":value;}
    static string LayerTitle(StudioBlock b){return b.Content.StartsWith("Текст:")?b.Content.Substring(6):b.Content;}
    string LayerValue(StudioBlock b){
        var now=DateTime.Now;
        switch(b.Content){case "Время":return now.ToString("HH:mm");case "Дата":return now.ToString("d MMMM",UiCulture);case "Погода":return String.IsNullOrEmpty(p.Forecast)?"☁":p.Forecast;case "Трек":return status;case "Линия":return "────────";}
        return LayerTitle(b);
    }
    static double Bound(double value,double min,double max){return Math.Max(min,Math.Min(max,value));}
    static void NormalizeBlock(StudioBlock b){
        if(b.Content==null)b.Content="";
        if(b.Content.Length>300)b.Content=b.Content.Substring(0,300);
        if(String.IsNullOrEmpty(b.Ink)||!System.Text.RegularExpressions.Regex.IsMatch(b.Ink,"^#[0-9a-fA-F]{6}$"))b.Ink="#F3F6F9";
        b.Width=Double.IsNaN(b.Width)?150:Bound(b.Width,25,420);b.Height=Double.IsNaN(b.Height)?48:Bound(b.Height,24,280);
        b.X=Double.IsNaN(b.X)?0:Bound(b.X,0,420-b.Width);b.Y=Double.IsNaN(b.Y)?0:Bound(b.Y,0,280-b.Height);b.Size=Double.IsNaN(b.Size)?22:Bound(b.Size,9,90);
    }
    static List<StudioBlock> ConvertBlocks(IEnumerable<string> rows){
        var list=new List<StudioBlock>();int i=0;
        foreach(var row in rows){var b=new StudioBlock{Content=row,X=18+(i/7)*95,Y=12+(i%7)*36,Width=i<7?380:95,Height=35,Size=19};NormalizeBlock(b);list.Add(b);i++;}
        return list;
    }
    TextBlock StudioBlockText(StudioBlock block){
        var t=Label(LayerValue(block),block.Size,ColorBrush(block.Ink));t.Margin=new Thickness(2,0,2,0);t.VerticalAlignment=VerticalAlignment.Center;return t;
    }
    Canvas StudioLayoutView(StudioBlock[] blocks,Placement placement=null){
        var canvas=new Canvas{Width=420,Height=280,ClipToBounds=true};
        foreach(var block in blocks){var t=StudioBlockText(block);if(placement!=null)t.Foreground=BlockInk(block,placement);var cell=new Border{Child=t,Width=block.Width,Height=block.Height,Tag=block};Canvas.SetLeft(cell,block.X);Canvas.SetTop(cell,block.Y);canvas.Children.Add(cell);}
        return canvas;
    }
    Brush BlockInk(StudioBlock block,Placement placement){return WidgetBrush(placement,"text",block.Ink=="#F3F6F9"?ThemeWidgetInk(placement):ColorBrush(block.Ink));}
    bool PaintStudioWidget(string id,StackPanel host){
        StudioBlock[] blocks;
        if(!p.StudioBlocks.TryGetValue(id,out blocks)||blocks==null||blocks.Length==0)return false;
        Canvas canvas=host.Children.Count==1?host.Children[0] as Canvas:null;
        if(canvas==null || !Object.ReferenceEquals(canvas.Tag,blocks)){host.Children.Clear();canvas=StudioLayoutView(blocks,p.Layout[id]);canvas.Tag=blocks;host.Children.Add(canvas);}
        else foreach(Border cell in canvas.Children){var block=(StudioBlock)cell.Tag;var label=(TextBlock)cell.Child;label.Text=LayerValue(block);label.Foreground=BlockInk(block,p.Layout[id]);}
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
        var tools=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(tools,Dock.Right);header.Children.Add(tools);header.Children.Add(StudioTitle(SectionName("Конструктор"),30));
        var leftPanel=new StackPanel();var left=StudioCard(new ScrollViewer{Content=leftPanel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},10);left.Width=155;DockPanel.SetDock(left,Dock.Left);view.Children.Add(left);
        var properties=new StackPanel();var right=StudioCard(new ScrollViewer{Content=properties,VerticalScrollBarVisibility=ScrollBarVisibility.Auto},12);right.Width=185;right.Margin=new Thickness(10,0,0,0);DockPanel.SetDock(right,Dock.Right);view.Children.Add(right);
        var canvas=new Canvas{Width=420,Height=280,ClipToBounds=true,Background=StudioNeutral};
        var canvasBorder=StudioCard(canvas,0);canvasBorder.ClipToBounds=true;
        var dot=new DrawingGroup();using(var dc=dot.Open()){dc.DrawRectangle(ColorBrush("#131921"),null,new Rect(0,0,14,14));dc.DrawEllipse(ColorBrush("#546574"),null,new Point(7,7),.7,.7);}
        var mesh=new DrawingBrush(dot){Viewport=new Rect(0,0,14,14),TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute};
        view.Children.Add(new Border{Background=mesh,CornerRadius=new CornerRadius(14),Margin=new Thickness(10,0,0,0),Child=new Viewbox{Stretch=Stretch.Uniform,Margin=new Thickness(18),Child=canvasBorder}});
        var name=new TextBox{Text=id==null?L("Мой виджет","My widget"):DisplayName(id),Margin=new Thickness(0,5,0,9)};
        var layerList=new StackPanel();
        StudioBlock[] saved;string[] rows;
        var blocks=id!=null&&p.StudioBlocks.TryGetValue(id,out saved)?saved.Select(b=>b.Copy()).ToList():id!=null&&p.Blocks.TryGetValue(id,out rows)?ConvertBlocks(rows):new List<StudioBlock>();
        int selected=-1;var undo=new Stack<StudioBlock[]>();var redo=new Stack<StudioBlock[]>();
        Func<StudioBlock[]> snapshot=()=>blocks.Select(b=>b.Copy()).ToArray();
        Action checkpoint=()=>{undo.Push(snapshot());redo.Clear();};
        bool snap=true;
        var info=Label("",12,StudioMuted);Action paint=null;Action prop=null;Action layers=null;
        Action refresh=()=>{layers();paint();prop();};
        Action<Stack<StudioBlock[]>,Stack<StudioBlock[]>> unwind=(from,to)=>{if(from.Count==0)return;to.Push(snapshot());blocks=from.Pop().ToList();selected=-1;refresh();};
        Action prev=()=>unwind(undo,redo);Action next=()=>unwind(redo,undo);
        var back=StudioButton("↶",prev);back.ToolTip=L("Отменить (Ctrl+Z)","Undo (Ctrl+Z)");tools.Children.Add(back);
        var forward=StudioButton("↷",next);forward.ToolTip=L("Повторить (Ctrl+Y)","Redo (Ctrl+Y)");tools.Children.Add(forward);
        var more=StudioButton("⋯",delegate{});tools.Children.Add(more);
        var menu=new ContextMenu();more.ContextMenu=menu;more.Click+=(s,e)=>{menu.PlacementTarget=more;menu.IsOpen=true;};
        Func<WidgetFile> data=()=>new WidgetFile{Name=name.Text.Trim(),Blocks=blocks.Select(b=>b.Content).ToArray(),Layout=snapshot()};
        var export=new MenuItem{Header=L("Экспорт .dlwidget","Export .dlwidget")};menu.Items.Add(export);export.Click+=(s,e)=>{var d=new SaveFileDialog{Filter="DeskLayers|*.dlwidget"};if(d.ShowDialog(this)==true)try{File.WriteAllText(d.FileName,json.Serialize(data()));}catch(IOException){info.Text=L("Не удалось записать файл.","Could not write the file.");}};
        var import=new MenuItem{Header=L("Импорт .dlwidget","Import .dlwidget")};menu.Items.Add(import);import.Click+=(s,e)=>{var d=new OpenFileDialog{Filter="DeskLayers|*.dlwidget"};if(d.ShowDialog(this)!=true)return;try{
            if(new FileInfo(d.FileName).Length>65536)throw new FormatException();var item=json.Deserialize<WidgetFile>(File.ReadAllText(d.FileName));
            if(item==null||String.IsNullOrWhiteSpace(item.Name)||item.Blocks==null||item.Blocks.Length>32||item.Blocks.Any(b=>b==null)||item.Layout!=null&&(item.Layout.Length>32||item.Layout.Any(b=>b==null)))throw new FormatException();
            checkpoint();name.Text=item.Name;blocks=item.Layout==null?ConvertBlocks(item.Blocks):item.Layout.ToList();foreach(var b in blocks)NormalizeBlock(b);selected=-1;refresh();
        }catch(Exception){info.Text=L("Не удалось прочитать файл виджета.","Could not read the widget file.");}};
        tools.Children.Add(StudioButton(L("Сохранить","Save"),()=>{
            if(blocks.Count==0||String.IsNullOrWhiteSpace(name.Text)){info.Text=L("Задайте имя и добавьте хотя бы один блок.","Enter a name and add at least one layer.");return;}
            var d=data();string key=id??CreateExtra(false,d.Name);p.Blocks[key]=d.Blocks;p.StudioBlocks[key]=d.Layout;
            if(key.StartsWith("block-")){p.Titles[key]=d.Name;tiles[key].Title=d.Name;CardsRefresh(key,d.Name);}
            RefreshBlocks();Save();ShowStudioLibrary();
        },true));
        var templateBox=new StackPanel{Margin=new Thickness(0,0,0,10)};
        templateBox.Children.Add(StudioTitle(L("Начать с шаблона","Start with a template"),14));
        templateBox.Children.Add(StudioButton(L("Время и погода","Time & Weather"),()=>{if(blocks.Count!=0)return;checkpoint();blocks=StudioTemplate(0);selected=1;refresh();},true));
        templateBox.Children.Add(StudioButton(L("Музыка и часы","Music & Clock"),()=>{if(blocks.Count!=0)return;checkpoint();blocks=StudioTemplate(1);selected=1;refresh();}));
        leftPanel.Children.Add(templateBox);leftPanel.Children.Add(StudioTitle(L("Блоки","Blocks"),16));
        foreach(string value in BuilderKinds){
            string kind=value;Action<Point?> add=where=>{if(blocks.Count>=32)return;checkpoint();var b=new StudioBlock{Content=kind=="Текст"?L("Текст:Новый текст","Текст:New text"):kind,X=where.HasValue?where.Value.X:30+(blocks.Count/4)*75,Y=where.HasValue?where.Value.Y:22+(blocks.Count%4)*64,Width=kind=="Время"?180:145,Height=kind=="Время"?66:39,Size=kind=="Время"?43:20};NormalizeBlock(b);blocks.Add(b);selected=blocks.Count-1;refresh();};
            var button=StudioButton("＋ "+BlockKindCaption(kind),()=>add(null));leftPanel.Children.Add(button);
            Point origin=new Point();button.PreviewMouseLeftButtonDown+=(s,e)=>origin=e.GetPosition(button);
            button.PreviewMouseMove+=(s,e)=>{var delta=e.GetPosition(button)-origin;if(e.LeftButton==MouseButtonState.Pressed&&delta.Length>8)DragDrop.DoDragDrop(button,new DataObject("DeskLayers.Block",kind),DragDropEffects.Copy);};
            canvas.AllowDrop=true;canvas.Drop+=(s,e)=>{if(Equals(e.Data.GetData("DeskLayers.Block"),kind)){add(e.GetPosition(canvas));e.Handled=true;}};
        }
        var snapOption=Option(leftPanel,L("Привязка к сетке","Snap to grid"),true);snapOption.Checked+=(s,e)=>snap=true;snapOption.Unchecked+=(s,e)=>snap=false;
        leftPanel.Children.Add(StudioTitle(L("Слои","Layers"),16));leftPanel.Children.Add(layerList);
        layers=()=>{templateBox.Visibility=ShowIf(blocks.Count==0);layerList.Children.Clear();for(int i=blocks.Count-1;i>=0;i--){int choice=i;var b=StudioButton(LayerTitle(blocks[i]),()=>{selected=choice;refresh();},choice==selected);layerList.Children.Add(b);}};
        Action<int> moveLayer=direction=>{if(selected<0||selected+direction<0||selected+direction>=blocks.Count)return;checkpoint();var item=blocks[selected];blocks.RemoveAt(selected);selected+=direction;blocks.Insert(selected,item);refresh();};
        Action delete=()=>{if(selected<0)return;checkpoint();blocks.RemoveAt(selected);selected=-1;refresh();};
        Action duplicate=()=>{if(selected<0||blocks.Count>=32)return;checkpoint();var copy=blocks[selected].Copy();copy.X+=16;copy.Y+=16;NormalizeBlock(copy);blocks.Insert(selected+1,copy);selected++;refresh();};
        Action center=()=>{if(selected<0)return;checkpoint();var b=blocks[selected];b.X=(420-b.Width)/2;b.Y=(280-b.Height)/2;NormalizeBlock(b);refresh();};
        paint=()=>{
            canvas.Children.Clear();canvas.Children.Add(new Border{Background=ColorBrush("#80101620"),Width=420,Height=280,IsHitTestVisible=false});
            if(blocks.Count==0){var empty=Label(L("Перетащите блок сюда","Drag a block here"),17,Brushes.White);Canvas.SetLeft(empty,116);Canvas.SetTop(empty,122);canvas.Children.Add(empty);}
            for(int i=0;i<blocks.Count;i++){
                int current=i;var b=blocks[i];var g=new Grid{Width=b.Width,Height=b.Height,Background=ColorBrush("#01000000"),Cursor=Cursors.SizeAll};g.Children.Add(StudioBlockText(b));
                var edge=new Border{BorderBrush=i==selected?StudioMint:Brushes.Transparent,BorderThickness=new Thickness(1),IsHitTestVisible=false};g.Children.Add(edge);
                Canvas.SetLeft(g,b.X);Canvas.SetTop(g,b.Y);canvas.Children.Add(g);
                Point start=new Point();double bx=0,by=0;bool copied=false;
                g.MouseLeftButtonDown+=(s,e)=>{selected=current;layers();prop();foreach(var grid in canvas.Children.OfType<Grid>())((Border)grid.Children[1]).BorderBrush=grid==g?StudioMint:Brushes.Transparent;start=e.GetPosition(canvas);bx=b.X;by=b.Y;copied=false;g.CaptureMouse();e.Handled=true;};
                g.MouseMove+=(s,e)=>{if(!g.IsMouseCaptured)return;var d=e.GetPosition(canvas)-start;if(d.Length<2&&!copied)return;if(!copied){checkpoint();copied=true;}double x=bx+d.X,y=by+d.Y;b.X=Bound(snap?Math.Round(x/8)*8:x,0,420-b.Width);b.Y=Bound(snap?Math.Round(y/8)*8:y,0,280-b.Height);Canvas.SetLeft(g,b.X);Canvas.SetTop(g,b.Y);};
                g.MouseLeftButtonUp+=(s,e)=>{if(!g.IsMouseCaptured)return;g.ReleaseMouseCapture();refresh();e.Handled=true;};
                if(i==selected){
                    var thumb=new Thumb{Width=12,Height=12,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Cursor=Cursors.SizeNWSE,Background=StudioMint};
                    g.Children.Add(thumb);double rw=0,rh=0;thumb.DragStarted+=(s,e)=>{checkpoint();rw=b.Width;rh=b.Height;};
                    thumb.DragDelta+=(s,e)=>{rw+=e.HorizontalChange;rh+=e.VerticalChange;b.Width=Bound(snap?Math.Round(rw/8)*8:rw,25,420-b.X);b.Height=Bound(snap?Math.Round(rh/8)*8:rh,24,280-b.Y);g.Width=b.Width;g.Height=b.Height;};thumb.DragCompleted+=(s,e)=>refresh();
                }
            }
        };
        prop=()=>{
            properties.Children.Clear();properties.Children.Add(StudioTitle(L("Свойства","Properties"),17));properties.Children.Add(Label(L("Имя виджета","Widget name"),12,StudioMuted));
            var parent=name.Parent as Panel;if(parent!=null)parent.Children.Remove(name);properties.Children.Add(name);
            var prior=info.Parent as Panel;if(prior!=null)prior.Children.Remove(info);properties.Children.Add(info);
            if(selected<0||selected>=blocks.Count){properties.Children.Add(Label(L("Выберите слой","Select a layer"),13,StudioMuted));return;}
            var b=blocks[selected];properties.Children.Add(StudioTitle(LayerTitle(b),14));
            Action<string,double,Action<double>> number=(label,value,update)=>{properties.Children.Add(Label(label,12,StudioMuted));var field=new TextBox{Text=Math.Round(value).ToString(CultureInfo.CurrentCulture)};properties.Children.Add(field);field.PreviewKeyDown+=(s,e)=>{if(e.Key!=Key.Enter)return;double raw;if(Double.TryParse(field.Text,out raw)&&!Double.IsNaN(raw)){checkpoint();update(raw);NormalizeBlock(b);refresh();}e.Handled=true;};};
            number("X, px",b.X,n=>b.X=n);number("Y, px",b.Y,n=>b.Y=n);number(L("Ширина, px","Width, px"),b.Width,n=>b.Width=n);number(L("Высота, px","Height, px"),b.Height,n=>b.Height=n);number(L("Шрифт, px","Font, px"),b.Size,n=>b.Size=n);
            properties.Children.Add(Label(L("Цвет · #RRGGBB","Color · #RRGGBB"),12,StudioMuted));var color=new TextBox{Text=b.Ink};properties.Children.Add(color);
            color.PreviewKeyDown+=(s,e)=>{if(e.Key!=Key.Enter)return;checkpoint();b.Ink=color.Text.Trim();NormalizeBlock(b);refresh();e.Handled=true;};
            if(BlockKind(b.Content)=="Текст"){properties.Children.Add(Label(L("Текст","Text"),12,StudioMuted));var literal=new TextBox{Text=LayerTitle(b)};properties.Children.Add(literal);literal.PreviewKeyDown+=(s,e)=>{if(e.Key!=Key.Enter)return;checkpoint();b.Content="Текст:"+literal.Text;NormalizeBlock(b);refresh();e.Handled=true;};}
            properties.Children.Add(StudioButton(L("Выше в слоях","Move layer up"),()=>moveLayer(1)));properties.Children.Add(StudioButton(L("Ниже в слоях","Move layer down"),()=>moveLayer(-1)));properties.Children.Add(StudioButton(L("Дублировать слой","Duplicate layer"),duplicate));properties.Children.Add(StudioButton(L("В центр холста","Center on canvas"),center));properties.Children.Add(StudioButton(L("Удалить блок","Delete layer"),delete));
        };
        view.PreviewKeyDown+=(s,e)=>{if(e.OriginalSource is TextBox)return;if((Keyboard.Modifiers&ModifierKeys.Control)!=0&&e.Key==Key.Z){prev();e.Handled=true;}if((Keyboard.Modifiers&ModifierKeys.Control)!=0&&e.Key==Key.Y){next();e.Handled=true;}
            if((Keyboard.Modifiers&ModifierKeys.Control)!=0&&e.Key==Key.D){duplicate();e.Handled=true;}
            if(selected<0 || (Keyboard.Modifiers&ModifierKeys.Control)!=0)return;
            int n=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?8:1;int x=e.Key==Key.Left?-n:e.Key==Key.Right?n:0,y=e.Key==Key.Up?-n:e.Key==Key.Down?n:0;
            if(x!=0||y!=0){checkpoint();var block=blocks[selected];block.X+=x;block.Y+=y;NormalizeBlock(block);refresh();e.Handled=true;}
        };
        SetStudioSection("Конструктор",view);refresh();
    }
    void CardsRefresh(string key,string name){Border card;if(!covers.TryGetValue(key,out card))return;int i=cards.Children.IndexOf(card);cards.Children.Remove(card);Card(key,name,"⊞");var newer=covers[key];cards.Children.Remove(newer);cards.Children.Insert(i,newer);newer.Width=card.Width;newer.Height=card.Height;}
}
