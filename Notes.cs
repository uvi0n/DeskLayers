using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public partial class Desk {
    const string Lemon="Стикер · лимон",Mint="Стикер · мята",Rose="Стикер · роза";
    readonly Dictionary<string,NoteSurface> notes=new Dictionary<string,NoteSurface>();
    static bool IsNote(string id){return id=="textnote" || id=="sketchnote";}
    void BuildNote(string id,StackPanel stack){
        var note=new NoteSurface(Path.Combine(folder,"notes"),id,stack);
        notes.Add(id,note);
    }
    sealed class NoteSurface {
        readonly string directory,id;
        readonly TextBox text;
        readonly InkCanvas canvas;
        readonly TextBlock feedback;
        readonly System.Windows.Shapes.Path fold;
        readonly DispatcherTimer saveTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(450)};
        bool textDirty,inkDirty;
        public NoteSurface(string directory,string id,StackPanel stack){
            this.directory=directory;this.id=id;
            stack.Width=264;
            var head=new DockPanel {Height=32,LastChildFill=false};
            fold=new System.Windows.Shapes.Path {Data=Geometry.Parse("M0,0 L18,0 18,18 Z"),Fill=Brushes.Gray,Width=18,Height=18,VerticalAlignment=VerticalAlignment.Top};
            DockPanel.SetDock(fold,Dock.Right);head.Children.Add(fold);
            stack.Children.Add(head);
            var sheet=new Grid {Height=175,ClipToBounds=true};stack.Children.Add(sheet);
            text=new TextBox {AcceptsReturn=true,AcceptsTab=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(2),FontSize=16,FontFamily=new FontFamily("Segoe UI"),IsUndoEnabled=true,UndoLimit=120};
            System.Windows.Automation.AutomationProperties.SetName(text,"Текст заметки");
            sheet.Children.Add(text);
            feedback=new TextBlock {FontSize=11,TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed};stack.Children.Add(feedback);
            if(id=="sketchnote"){
                canvas=new InkCanvas {Background=Brushes.Transparent,DefaultDrawingAttributes=new DrawingAttributes {Color=Color.FromRgb(98,128,217),Width=3,Height=3,FitToCurve=true}};
                sheet.Children.Add(canvas);
                var buttons=new List<Button>();
                Action<int> mode=delegate(int choice){
                    text.IsReadOnly=choice!=0;canvas.IsHitTestVisible=choice!=0;
                    canvas.EditingMode=choice==1?InkCanvasEditingMode.Ink:choice==2?InkCanvasEditingMode.EraseByStroke:InkCanvasEditingMode.None;
                    for(int i=0;i<buttons.Count;i++)buttons[i].Background=ColorBrush(i==choice?"#387268":"#263145");
                    if(choice==0)text.Focus();
                };
                string[] labels={"Текст","Перо","Ластик"};
                string[] shapes={"M2,3 L14,3 M8,3 L8,14 M5,14 L11,14","M2,14 L3,10 11,2 14,5 6,13 Z","M2,10 L10,2 15,7 8,14 6,14 Z M7,14 L16,14"};
                for(int i=0;i<labels.Length;i++){int index=i;var button=ActionButton("",delegate {mode(index);});Glyph(button,labels[i],shapes[i]);button.Height=28;buttons.Add(button);head.Children.Add(button);}
                mode(0);
            }
            try{
                if(File.Exists(FilePath(".txt")))text.Text=File.ReadAllText(FilePath(".txt"));
                if(canvas!=null && File.Exists(FilePath(".isf")))using(var input=File.OpenRead(FilePath(".isf")))canvas.Strokes=new StrokeCollection(input);
            }catch(Exception){Error("Не удалось прочитать сохранённую заметку.");}
            text.TextChanged+=delegate{textDirty=true;Schedule();};
            if(canvas!=null)canvas.Strokes.StrokesChanged+=delegate{inkDirty=true;Schedule();};
            saveTimer.Tick+=delegate{Flush();};
            text.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.S && Keyboard.Modifiers==ModifierKeys.Control){Flush();e.Handled=true;}};
        }
        string FilePath(string suffix){return Path.Combine(directory,id+suffix);}
        void Schedule(){saveTimer.Stop();saveTimer.Start();}
        void Error(string message){feedback.Text=message;feedback.Visibility=Visibility.Visible;}
        public void Flush(){
            saveTimer.Stop();if(!textDirty && !inkDirty)return;
            try{
                Directory.CreateDirectory(directory);
                if(textDirty){Atomic(".txt",delegate(Stream stream){using(var writer=new StreamWriter(stream))writer.Write(text.Text);});textDirty=false;}
                if(inkDirty){Atomic(".isf",delegate(Stream stream){canvas.Strokes.Save(stream);});inkDirty=false;}
                feedback.Visibility=Visibility.Collapsed;
            }catch(IOException){Error("Сохранение недоступно. Нажмите Ctrl+S для повтора.");}
            catch(UnauthorizedAccessException){Error("Нет доступа к папке заметок.");}
        }
        void Atomic(string extension,Action<Stream> write){
            string target=FilePath(extension),temp=target+".tmp";
            using(var stream=File.Create(temp))write(stream);
            if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
        }
        public void Style(Border border,string theme,Brush ink){
            bool sticky=theme==Lemon || theme==Mint || theme==Rose;
            fold.Visibility=sticky?Visibility.Visible:Visibility.Collapsed;
            if(sticky){
                string fill=theme==Lemon?"#FFE994":theme==Mint?"#B5E6C7":"#F5C4CF";
                border.Background=ColorBrush(fill);border.CornerRadius=new CornerRadius(3,3,16,3);
                fold.Fill=ColorBrush(theme==Lemon?"#CBA94C":theme==Mint?"#73AA88":"#CA8898");ink=ColorBrush("#322F33");
            }else border.CornerRadius=new CornerRadius(18);
            text.Foreground=text.CaretBrush=feedback.Foreground=ink;
        }
    }
}
