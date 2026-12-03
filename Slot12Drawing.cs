using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    const string DrawingKind="s12-drawing";
    const int DrawingMaxStrokes=160,DrawingMaxPoints=18000,DrawingMaxStrokePoints=2048,DrawingHistoryDepth=25,DrawingMaxBytes=80000;
    const uint DrawingMagic=0x31444c53; // SLD1: bounded, data-only vector format.
    readonly Dictionary<string,DrawingBoardState> drawingBoards=new Dictionary<string,DrawingBoardState>(StringComparer.Ordinal);
    static readonly Color[] DrawingColors={Colors.White,Color.FromRgb(112,210,255),Color.FromRgb(120,237,182),
        Color.FromRgb(255,209,113),Color.FromRgb(255,135,161),Color.FromRgb(29,36,55)};
    struct DrawingPoint {
        public ushort X,Y;
        public DrawingPoint(ushort x,ushort y){X=x;Y=y;}
        public Point Scale(double w,double h){return new Point(X/65535d*w,Y/65535d*h);}
        public static DrawingPoint From(Point pt,double w,double h){
            return new DrawingPoint((ushort)Math.Round(Bound(pt.X/w,0,1)*65535),(ushort)Math.Round(Bound(pt.Y/h,0,1)*65535));
        }
    }
    sealed class DrawingMark {
        public readonly Color Color;
        public readonly byte Width;
        public readonly DrawingPoint[] Points;
        public readonly ushort Left,Top,Right,Bottom;
        public DrawingMark(Color color,byte width,DrawingPoint[] points){
            Color=color;Width=width;Points=points;
            Left=Top=UInt16.MaxValue;
            foreach(var point in points){
                Left=Math.Min(Left,point.X);Top=Math.Min(Top,point.Y);Right=Math.Max(Right,point.X);Bottom=Math.Max(Bottom,point.Y);
            }
        }
    }
    sealed class DrawingBoardState {
        public DrawingMark[] Marks=new DrawingMark[0];
        readonly List<DrawingMark[]> undo=new List<DrawingMark[]>(),redo=new List<DrawingMark[]>();
        public bool CanUndo{get{return undo.Count>0;}}
        public bool CanRedo{get{return redo.Count>0;}}
        public Color Ink=DrawingColors[0];
        public byte Width=4;
        public bool UseEraser;
        public bool CanAdd{get{return Marks.Length<DrawingMaxStrokes&&PointCount<DrawingMaxPoints;}}
        public int PointCount{get{return Marks.Sum(mark=>mark.Points.Length);}}
        public void Commit(DrawingMark[] before,DrawingMark[] after){
            if(Object.ReferenceEquals(before,after))return;
            undo.Add(before);if(undo.Count>DrawingHistoryDepth)undo.RemoveAt(0);redo.Clear();Marks=after;
        }
        public void Step(bool forward){
            var from=forward?redo:undo;var to=forward?undo:redo;
            if(from.Count==0)return;
            to.Add(Marks);Marks=from[from.Count-1];from.RemoveAt(from.Count-1);
        }
    }
    static string DrawingPath(string root,string id){
        return String.Equals(WidgetKind(id),DrawingKind,StringComparison.Ordinal)
            ?Path.Combine(root,"drawings",id+".ink"):null;
    }
    static DrawingMark[] DecodeDrawing(Stream source){
        if(source.Length<6||source.Length>DrawingMaxBytes)return null;
        try{
            using(var reader=new BinaryReader(source)){
                if(reader.ReadUInt32()!=DrawingMagic)return null;
                int count=reader.ReadUInt16(),points=0;if(count>DrawingMaxStrokes)return null;
                var result=new DrawingMark[count];
                for(int i=0;i<count;i++){
                    var color=Color.FromArgb(reader.ReadByte(),reader.ReadByte(),reader.ReadByte(),reader.ReadByte());
                    byte width=reader.ReadByte();int length=reader.ReadUInt16();points+=length;
                    if(color.A!=255||width<1||width>24||length<1||length>DrawingMaxStrokePoints||points>DrawingMaxPoints||
                        source.Length-source.Position<length*4)return null;
                    var line=new DrawingPoint[length];
                    for(int j=0;j<length;j++)line[j]=new DrawingPoint(reader.ReadUInt16(),reader.ReadUInt16());
                    result[i]=new DrawingMark(color,width,line);
                }
                return source.Position==source.Length?result:null;
            }
        }catch(IOException){return null;}
    }
    static void EncodeDrawing(Stream target,DrawingMark[] drawing){
        using(var writer=new BinaryWriter(target)){
            writer.Write(DrawingMagic);writer.Write((ushort)drawing.Length);
            foreach(var stroke in drawing){
                writer.Write(stroke.Color.A);writer.Write(stroke.Color.R);writer.Write(stroke.Color.G);writer.Write(stroke.Color.B);
                writer.Write(stroke.Width);writer.Write((ushort)stroke.Points.Length);
                foreach(var pt in stroke.Points){writer.Write(pt.X);writer.Write(pt.Y);}
            }
        }
    }
    static DrawingMark[] ReadDrawing(string path){
        if(path==null||!File.Exists(path)||!DesktopWallpaperSource.NoReparsePoints(path))return null;
        try{using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))return DecodeDrawing(input);}
        catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
    }
    static bool WriteDrawing(string path,DrawingMark[] drawing){
        if(path==null)return false;
        string directory=Path.GetDirectoryName(path),temp=null;
        try{
            var profileDir=Path.GetDirectoryName(directory);
            if(!DesktopWallpaperSource.NoReparsePoints(Path.GetDirectoryName(profileDir)))return false;
            if(Directory.Exists(profileDir)&&!DesktopWallpaperSource.NoReparsePoints(profileDir))return false;
            Directory.CreateDirectory(profileDir);
            if(Directory.Exists(directory)&&!DesktopWallpaperSource.NoReparsePoints(directory))return false;
            Directory.CreateDirectory(directory);
            if(!DesktopWallpaperSource.NoReparsePoints(directory)||(File.Exists(path)&&!DesktopWallpaperSource.NoReparsePoints(path)))return false;
            temp=Path.Combine(directory,Guid.NewGuid().ToString("N")+".tmp");
            using(var target=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))EncodeDrawing(target,drawing);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);temp=null;
            return true;
        }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
        finally{if(temp!=null)try{File.Delete(temp);}catch(IOException){}catch(UnauthorizedAccessException){}}
    }
    sealed class DrawingInput : InkCanvas {
        readonly DrawingBoardState board;
        readonly bool demo;
        DrawingMark[] before,erased,painted;
        DrawingGroup baseGeometry;
        Size paintedSize;
        readonly List<DrawingPoint> pending=new List<DrawingPoint>();
        Point last;
        bool active,erasing;
        int maximumForMark;
        public Action Changed,Limited;
        public DrawingInput(DrawingBoardState state,bool preview){
            board=state;demo=preview;Name="SlotDrawingCanvas";ClipToBounds=true;
            Background=Brushes.Transparent;EditingMode=InkCanvasEditingMode.None;EditingModeInverted=InkCanvasEditingMode.None;
            IsHitTestVisible=!demo;Focusable=!demo;Cursor=Cursors.Cross;
            MouseLeftButtonDown+=StartInk;MouseMove+=DragInk;MouseLeftButtonUp+=StopInk;
            LostMouseCapture+=(sender,args)=>Finish();Unloaded+=(sender,args)=>{if(IsMouseCaptured)ReleaseMouseCapture();};
        }
        static void PaintMark(DrawingContext dc,Color color,byte width,IList<DrawingPoint> points,Size canvas){
            if(points.Count==0)return;
            var brush=new SolidColorBrush(color);brush.Freeze();
            var first=points[0].Scale(canvas.Width,canvas.Height);
            if(points.Count==1){dc.DrawEllipse(brush,null,first,width*.5,width*.5);return;}
            var pen=new Pen(brush,width){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};pen.Freeze();
            var shape=new StreamGeometry();
            using(var builder=shape.Open()){
                builder.BeginFigure(first,false,false);
                for(int i=1;i<points.Count;i++)builder.LineTo(points[i].Scale(canvas.Width,canvas.Height),true,false);
            }
            shape.Freeze();dc.DrawGeometry(null,pen,shape);
        }
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);
            var view=RenderSize;
            if(view.Width<=0||view.Height<=0)return;
            var marks=erased??board.Marks;
            if(baseGeometry==null||!Object.ReferenceEquals(painted,marks)||paintedSize!=view){
                baseGeometry=new DrawingGroup();
                using(var group=baseGeometry.Open())foreach(var mark in marks)PaintMark(group,mark.Color,mark.Width,mark.Points,view);
                baseGeometry.Freeze();painted=marks;paintedSize=view;
            }
            dc.DrawDrawing(baseGeometry);
            if(active&&!erasing)PaintMark(dc,board.Ink,board.Width,pending,view);
        }
        static bool MarkHits(DrawingMark mark,Point probe,Size view){
            double radius=7+mark.Width*.5,limit=radius*radius;
            if(probe.X+radius<mark.Left/65535d*view.Width||probe.X-radius>mark.Right/65535d*view.Width||
                probe.Y+radius<mark.Top/65535d*view.Height||probe.Y-radius>mark.Bottom/65535d*view.Height)return false;
            var last=mark.Points[0].Scale(view.Width,view.Height);
            if((probe-last).LengthSquared<=limit)return true;
            for(int i=1;i<mark.Points.Length;i++){
                var current=mark.Points[i].Scale(view.Width,view.Height);var segment=current-last;
                double length=segment.LengthSquared,projection=length<=0?0:Bound(Vector.Multiply(probe-last,segment)/length,0,1);
                if((probe-(last+segment*projection)).LengthSquared<=limit)return true;
                last=current;
            }
            return false;
        }
        void Erase(Point pt){
            var remaining=erased.Where(mark=>!MarkHits(mark,pt,RenderSize)).ToArray();
            if(remaining.Length!=erased.Length)erased=remaining;
        }
        void Sample(Point sample){
            sample=new Point(Bound(sample.X,0,ActualWidth),Bound(sample.Y,0,ActualHeight));
            if(erasing){
                var delta=sample-last;int steps=Math.Min(40,Math.Max(1,(int)Math.Ceiling(delta.Length/6)));
                for(int i=1;i<=steps;i++)Erase(last+delta*(i/(double)steps));
            }else if(pending.Count==0||(sample-last).LengthSquared>=2.25){
                if(pending.Count>=maximumForMark){if(Limited!=null)Limited();return;}
                pending.Add(DrawingPoint.From(sample,ActualWidth,ActualHeight));
            }
            last=sample;InvalidateVisual();
        }
        void StartInk(object sender,MouseButtonEventArgs e){
            if(demo||active||ActualWidth<1||ActualHeight<1)return;
            e.Handled=true;
            erasing=board.UseEraser;
            if(!erasing&&!board.CanAdd){if(Limited!=null)Limited();return;}
            Focus();if(!CaptureMouse())return;
            before=board.Marks;erased=erasing?before:null;pending.Clear();
            maximumForMark=Math.Min(DrawingMaxStrokePoints,DrawingMaxPoints-board.PointCount);
            active=true;last=e.GetPosition(this);Sample(last);
        }
        void DragInk(object sender,MouseEventArgs e){
            if(!active)return;
            if(e.LeftButton!=MouseButtonState.Pressed){Finish();if(IsMouseCaptured)ReleaseMouseCapture();return;}
            Sample(e.GetPosition(this));e.Handled=true;
        }
        void StopInk(object sender,MouseButtonEventArgs e){
            if(!active)return;
            Sample(e.GetPosition(this));Finish();if(IsMouseCaptured)ReleaseMouseCapture();e.Handled=true;
        }
        public void Finish(){
            if(!active)return;
            active=false;
            var after=erasing?erased:pending.Count==0?before:
                before.Concat(new[]{new DrawingMark(board.Ink,board.Width,pending.ToArray())}).ToArray();
            board.Commit(before,after);before=erased=null;pending.Clear();InvalidateVisual();
            if(Changed!=null)Changed();
        }
    }
    void RegisterSlot12Drawing(Dictionary<string,Slot12Card> cards){
        cards[DrawingKind]=new Slot12Card{Id=DrawingKind,Ru="Доска для рисования",En="Drawing board",Icon="✎",Width=386,Height=268,
            DescriptionRu="Рисуй прямо на рабочем столе. Штрихи сохраняются только на этом ПК.",
            DescriptionEn="Draw directly on the desktop. Strokes stay on this PC.",
            Build=BuildDrawingBoard,Preview=draft=>DrawingBoardView(draft,null,true),
            Options=(host,draft,redraw)=>host.Children.Add(GuideText(L("Кисть, ластик, цвет и толщина находятся на самой доске. Настройки оформления меняют рамку, но не рисунок.",
                "Brush, eraser, colour and size are on the board itself. Appearance settings change the frame, not your drawing."),12,StudioMuted))};
    }
    void BuildDrawingBoard(StackPanel host,Placement pos){
        var id=p.Layout.FirstOrDefault(entry=>Object.ReferenceEquals(entry.Value,pos)).Key;
        host.Children.Add(DrawingBoardView(pos,id,IsDesignPreview||IsDesignSelfTest||id==null));
    }
    static DrawingMark[] DemoDrawing(){
        var mist=Color.FromRgb(112,210,255);var sun=Color.FromRgb(255,209,113);
        var landscape=Enumerable.Range(0,81).Select(i=>DrawingPoint.From(new Point(.08+i*.011,.72+.085*Math.Sin(i*.165)+.04*Math.Sin(i*.33)),1,1)).ToArray();
        var circle=Enumerable.Range(0,35).Select(i=>DrawingPoint.From(new Point(.66+.075*Math.Cos(i*Math.PI/17),.36+.13*Math.Sin(i*Math.PI/17)),1,1)).ToArray();
        return new[]{new DrawingMark(mist,4,landscape),new DrawingMark(sun,4,circle)};
    }
    FrameworkElement DrawingBoardView(Placement pos,string id,bool demo){
        DrawingBoardState board;
        string path=demo?null:DrawingPath(folder,id);
        if(demo)board=new DrawingBoardState{Marks=DemoDrawing()};
        else if(!drawingBoards.TryGetValue(id,out board)){
            foreach(var old in drawingBoards.Keys.Where(key=>!p.Layout.ContainsKey(key)).ToArray())drawingBoards.Remove(old);
            board=new DrawingBoardState{Marks=ReadDrawing(path)??new DrawingMark[0]};drawingBoards[id]=board;
        }
        var grid=new Grid{Name="SlotDrawingBoard",ClipToBounds=true,Height=demo?164:222};
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        grid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var tools=new WrapPanel{Margin=new Thickness(0,0,0,6)};grid.Children.Add(tools);
        var canvas=new DrawingInput(board,demo);
        AutomationProperties.SetName(canvas,L("Полотно для рисования","Drawing canvas"));
        var surround=new Border{Child=canvas,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),
            BorderBrush=ColorBrush("#546F85"),Background=ColorBrush("#3823364B"),ClipToBounds=true,Padding=new Thickness(3)};
        Grid.SetRow(surround,1);grid.Children.Add(surround);
        var status=Label("",10,StudioMuted);status.Margin=new Thickness(0);status.Visibility=Visibility.Collapsed;
        status.TextWrapping=TextWrapping.Wrap;Grid.SetRow(status,2);grid.Children.Add(status);
        Action<string> announce=message=>{status.Text=message;status.Visibility=ShowIf(!String.IsNullOrEmpty(message));};
        Action save=()=>{if(!demo)announce(WriteDrawing(path,board.Marks)?"":
            L("Не удалось сохранить рисунок. Он пока открыт на доске.","Couldn't save the drawing. It is still open on the board."));};
        canvas.Limited=()=>announce(L("Доска заполнена. Сотри часть штрихов, чтобы продолжить.","The board is full. Erase some strokes to keep drawing."));
        Action sync=null;
        Action<bool> history=forward=>{canvas.Finish();board.Step(forward);canvas.InvalidateVisual();save();if(sync!=null)sync();};
        Button pen=DrawingButton(tools,L("Кисть","Brush"),"M2,13 L3,10 11,2 14,5 6,13 2,14 Z",()=>{board.UseEraser=false;if(sync!=null)sync();});
        Button eraser=DrawingButton(tools,L("Ластик — убрать штрих","Eraser — remove stroke"),"M2,9 L8,3 Q9,2 10,3 L14,7 Q15,8 14,9 L9,14 6,14 2,10 Z M5,6 L12,12",()=>{board.UseEraser=true;if(sync!=null)sync();});
        Button undo=DrawingButton(tools,L("Отменить","Undo"),"M6,3 L2,7 6,11 M2,7 L10,7 Q14,7 14,11 L14,13",()=>history(false));
        Button redo=DrawingButton(tools,L("Повторить","Redo"),"M10,3 L14,7 10,11 M14,7 L6,7 Q2,7 2,11 L2,13",()=>history(true));
        var swatch=new Border{Width=13,Height=13,CornerRadius=new CornerRadius(3),BorderBrush=Brushes.White,BorderThickness=new Thickness(1)};
        var palette=StudioButton("",()=>{});palette.Content=swatch;palette.Width=29;palette.Height=palette.MinHeight=27;palette.Padding=new Thickness(3);
        palette.ToolTip=L("Цвет кисти","Brush colour");AutomationProperties.SetName(palette,(string)palette.ToolTip);tools.Children.Add(palette);
        var colorMenu=new ContextMenu();
        string[] labels={L("Белый","White"),L("Голубой","Sky blue"),L("Мятный","Mint"),L("Жёлтый","Yellow"),L("Розовый","Pink"),L("Графит","Graphite")};
        for(int i=0;i<DrawingColors.Length;i++){
            int choice=i;var item=new MenuItem{Header=labels[i],Icon=new Border{Width=14,Height=14,Background=new SolidColorBrush(DrawingColors[i]),CornerRadius=new CornerRadius(3)}};
            item.Click+=(sender,args)=>{board.Ink=DrawingColors[choice];board.UseEraser=false;if(sync!=null)sync();};colorMenu.Items.Add(item);
        }
        var custom=new TextBox{Width=108,Margin=new Thickness(10,4,10,5),MaxLength=7,ToolTip=L("Введите #RRGGBB и нажмите Enter","Enter #RRGGBB and press Enter")};
        AutomationProperties.SetName(custom,L("Цвет кисти HEX","Brush colour HEX"));
        custom.KeyDown+=(sender,args)=>{
            if(args.Key!=Key.Enter)return;
            args.Handled=true;var hex=custom.Text.Trim();if(!ValidAccent(hex))return;
            board.Ink=(Color)ColorConverter.ConvertFromString(hex);board.UseEraser=false;colorMenu.IsOpen=false;if(sync!=null)sync();
        };
        colorMenu.Items.Add(new Separator());colorMenu.Items.Add(custom);
        palette.Click+=(sender,args)=>{custom.Text=ColorHex(board.Ink);colorMenu.PlacementTarget=palette;colorMenu.IsOpen=true;};
        var size=StudioButton("",()=>{});size.Width=35;size.Height=size.MinHeight=27;size.Padding=new Thickness(3);size.ToolTip=L("Толщина кисти","Brush size");
        AutomationProperties.SetName(size,(string)size.ToolTip);tools.Children.Add(size);
        var sizeMenu=new ContextMenu();
        foreach(byte width in new byte[]{2,4,7,12,18,24}){
            byte choice=width;var item=new MenuItem{Header=width+" px"};
            item.Click+=(sender,args)=>{board.Width=choice;board.UseEraser=false;if(sync!=null)sync();};sizeMenu.Items.Add(item);
        }
        size.Click+=(sender,args)=>{sizeMenu.PlacementTarget=size;sizeMenu.IsOpen=true;};
        var clear=DrawingButton(tools,L("Очистить доску (можно отменить)","Clear board (can undo)"),"M3,5 L13,5 M6,5 L6,3 10,3 10,5 M4,5 L5,14 11,14 12,5 M7,7 L7,12 M9,7 L9,12",()=>{
            canvas.Finish();if(board.Marks.Length==0)return;board.Commit(board.Marks,new DrawingMark[0]);canvas.InvalidateVisual();save();if(sync!=null)sync();
        });
        sync=()=>{
            pen.Background=ColorBrush(board.UseEraser?"#283749":"#366481");eraser.Background=ColorBrush(board.UseEraser?"#366481":"#283749");
            canvas.Cursor=board.UseEraser?Cursors.Arrow:Cursors.Cross;
            undo.IsEnabled=board.CanUndo;redo.IsEnabled=board.CanRedo;clear.IsEnabled=board.Marks.Length>0;
            swatch.Background=new SolidColorBrush(board.Ink);size.Content=board.Width.ToString();
        };
        sync();canvas.Changed=()=>{save();sync();};
        grid.PreviewKeyDown+=(sender,args)=>{
            if(demo||(Keyboard.Modifiers&ModifierKeys.Control)==0)return;
            if(args.Key==Key.Z){history((Keyboard.Modifiers&ModifierKeys.Shift)!=0);args.Handled=true;}
            else if(args.Key==Key.Y){history(true);args.Handled=true;}
        };
        if(demo){tools.IsHitTestVisible=false;foreach(var b in tools.Children.OfType<Button>())b.Focusable=false;}
        else{
            Border shell=null;StackPanel content=null;
            Action fit=()=>{
                if(shell!=null&&content!=null&&shell.ActualHeight>0){
                    double room=shell.ActualHeight-shell.Padding.Top-shell.Padding.Bottom-shell.BorderThickness.Top-shell.BorderThickness.Bottom;
                    double height=Math.Max(54,Math.Min(1200,room/Math.Max(.05,ContentZoom(content))-3));
                    if(Math.Abs(grid.Height-height)>.9)grid.Height=height;
                }
            };
            SizeChangedEventHandler sizeChanged=(sender,args)=>fit();
            grid.Loaded+=(sender,args)=>{
                var window=Window.GetWindow(grid);shell=window==null?null:window.Content as Border;
                content=shell==null?null:shell.Child as StackPanel;if(shell!=null)shell.SizeChanged+=sizeChanged;fit();
            };
            grid.Unloaded+=(sender,args)=>{if(shell!=null)shell.SizeChanged-=sizeChanged;shell=null;content=null;};
        }
        return grid;
    }
    static Button DrawingButton(WrapPanel tools,string caption,string geometry,Action action){
        var button=StudioButton("",action);Glyph(button,caption,geometry);button.Width=27;button.Height=button.MinHeight=27;
        button.Padding=new Thickness(5);button.Margin=new Thickness(0,2,4,2);tools.Children.Add(button);return button;
    }
    void CheckSlot12Drawing(){
        var demo=DemoDrawing();
        byte[] raw;using(var stream=new MemoryStream()){EncodeDrawing(stream,demo);raw=stream.ToArray();}
        var read=DecodeDrawing(new MemoryStream(raw));
        CheckStudio(read!=null&&read.Length==2&&read[0].Color==demo[0].Color&&read[0].Points[4].X==demo[0].Points[4].X&&
            DecodeDrawing(new MemoryStream(raw.Take(raw.Length-1).ToArray()))==null&&
            DecodeDrawing(new MemoryStream(new byte[DrawingMaxBytes+1]))==null,
            "Drawing format round-trips real strokes and rejects damaged or oversized data");
        var scratch=Path.Combine(Path.GetTempPath(),"Slot-Drawing-Fixture-"+Guid.NewGuid().ToString("N"));
        var drawingFile=DrawingPath(scratch,DrawingKind);
        try{
            CheckStudio(WriteDrawing(drawingFile,demo)&&ReadDrawing(drawingFile).Length==2&&
                WriteDrawing(drawingFile,new DrawingMark[0])&&ReadDrawing(drawingFile).Length==0,
                "Drawing files create and atomically replace an isolated local board");
        }finally{
            if(File.Exists(drawingFile))File.Delete(drawingFile);
            var fixtureDirectory=Path.GetDirectoryName(drawingFile);if(Directory.Exists(fixtureDirectory))Directory.Delete(fixtureDirectory);
            if(Directory.Exists(scratch))Directory.Delete(scratch);
        }
        var state=new DrawingBoardState();var blank=state.Marks;
        state.Commit(blank,demo);state.Step(false);
        CheckStudio(state.Marks.Length==0&&state.CanRedo,"Drawing undo restores the exact earlier canvas");
        state.Step(true);CheckStudio(state.Marks.Length==2&&state.CanUndo,"Drawing redo restores the recorded strokes");
        var sample=DrawingPoint.From(new Point(120,40),240,160).Scale(480,320);
        CheckStudio(Math.Abs(sample.X-240)<.01&&Math.Abs(sample.Y-80)<.01&&DrawingPath(folder,"s12-drawing~../../elsewhere")==null,
            "Drawing resizes normalized points and rejects paths not derived from widget IDs");
        var preview=Slot12Preview(DrawingKind,new Placement());
        preview.Measure(new Size(330,164));preview.Arrange(new Rect(0,0,330,164));preview.UpdateLayout();
        var picture=new RenderTargetBitmap(330,164,96,96,PixelFormats.Pbgra32);picture.Render(preview);
        var pixels=new byte[330*164*4];picture.CopyPixels(pixels,330*4,0);
        bool hasInk=false;
        for(int i=0;i<pixels.Length;i+=4)if(pixels[i]>200&&pixels[i+1]>150&&pixels[i+2]<135&&pixels[i+3]>200){hasInk=true;break;}
        CheckStudio(hasInk&&preview.Name=="SlotDrawingBoard","Drawing board production preview renders colored vector ink");
    }
}
