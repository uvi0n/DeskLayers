using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Documents;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

public partial class Desk {
    const string Lemon="Стикер · лимон",Mint="Стикер · мята",Rose="Стикер · роза";
    readonly Dictionary<string,NoteSurface> notes=new Dictionary<string,NoteSurface>();
    static bool IsNote(string id){return id.StartsWith("note-") || id=="textnote" || id=="sketchnote";}
    void BuildNote(string id,StackPanel stack){
        var note=new NoteSurface(Path.Combine(folder,"notes"),id,stack);
        notes.Add(id,note);
    }
    sealed class NoteSurface {
        readonly string directory,id;
        readonly TextBox text;
        readonly InkCanvas canvas;
        readonly RichTextBox rich;
        readonly TextBlock feedback;
        readonly System.Windows.Shapes.Path fold;
        readonly DockPanel noteToolbar;
        readonly DispatcherTimer saveTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(450)};
        bool textDirty,inkDirty;
        public NoteSurface(string directory,string id,StackPanel stack){
            this.directory=directory;this.id=id;
            stack.Width=264;
            var head=new DockPanel {Height=32,LastChildFill=false};noteToolbar=head;
            fold=new System.Windows.Shapes.Path {Data=Geometry.Parse("M0,0 L18,0 18,18 Z"),Fill=Brushes.Gray,Width=18,Height=18,VerticalAlignment=VerticalAlignment.Top};
            DockPanel.SetDock(fold,Dock.Right);head.Children.Add(fold);
            stack.Children.Add(head);
            var sheet=new Grid {Height=175,ClipToBounds=true};stack.Children.Add(sheet);
            text=new TextBox {AcceptsReturn=true,AcceptsTab=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(2),FontSize=16,FontFamily=new FontFamily("Segoe UI"),IsUndoEnabled=true,UndoLimit=120};
            System.Windows.Automation.AutomationProperties.SetName(text,"Текст заметки");
            text.SpellCheck.IsEnabled=true;text.Language=System.Windows.Markup.XmlLanguage.GetLanguage(System.Globalization.CultureInfo.CurrentCulture.Name);
            sheet.Children.Add(text);
            if(id!="sketchnote"){
                rich=new RichTextBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),IsUndoEnabled=true,AcceptsTab=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=16,Language=text.Language};
                rich.SpellCheck.IsEnabled=true;sheet.Children.Clear();sheet.Children.Add(rich);
                try{if(File.Exists(FilePath(".rtf")))using(var saved=File.OpenRead(FilePath(".rtf")))RichRange().Load(saved,DataFormats.Rtf);
                else if(File.Exists(FilePath(".txt")))RichRange().Text=File.ReadAllText(FilePath(".txt"));}catch(Exception){Error("Не удалось открыть заметку.");}
                rich.TextChanged+=(sender,args)=>{textDirty=true;Schedule();};
            }
            var tools=new ContextMenu();Action<string,Action> tool=(name,act)=>{var item=new MenuItem{Header=name};item.Click+=delegate{act();};tools.Items.Add(item);};
            tool("Отменить · Ctrl+Z",()=>text.Undo());tool("Повторить · Ctrl+Y",()=>text.Redo());tool("Вырезать · Ctrl+X",()=>text.Cut());tool("Копировать · Ctrl+C",()=>text.Copy());tool("Вставить · Ctrl+V",()=>text.Paste());tool("Выделить всё · Ctrl+A",()=>text.SelectAll());
            tool("ВЕРХНИЙ РЕГИСТР",()=>text.SelectedText=text.SelectedText.ToUpper());tool("нижний регистр",()=>text.SelectedText=text.SelectedText.ToLower());
            tool("Размер текста +",()=>text.FontSize=Math.Min(40,text.FontSize+2));tool("Размер текста −",()=>text.FontSize=Math.Max(10,text.FontSize-2));
            Action export=delegate{var dialog=new Microsoft.Win32.SaveFileDialog{Filter="Текст UTF-8|*.txt",FileName="Заметка.txt"};if(dialog.ShowDialog()==true)try{File.WriteAllText(dialog.FileName,text.Text);}catch(IOException ex){MessageBox.Show(ex.Message);}};
            tool("Сохранить как… · Ctrl+Shift+S",export);var actions=ActionButton("Правка ▾",delegate{tools.IsOpen=true;});tools.PlacementTarget=actions;head.Children.Add(actions);
            text.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.S && Keyboard.Modifiers==(ModifierKeys.Control|ModifierKeys.Shift)){export();e.Handled=true;}};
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
            if(rich!=null){
                tools.Items.Clear();
                Action<string,RoutedCommand> command=(label,cmd)=>{var item=new MenuItem{Header=label,Command=cmd,CommandTarget=rich};tools.Items.Add(item);};
                command("Отменить · Ctrl+Z",ApplicationCommands.Undo);command("Повторить · Ctrl+Y",ApplicationCommands.Redo);command("Вырезать",ApplicationCommands.Cut);command("Копировать",ApplicationCommands.Copy);command("Вставить",ApplicationCommands.Paste);command("Выделить всё",ApplicationCommands.SelectAll);
                command("Жирный · Ctrl+B",EditingCommands.ToggleBold);command("Курсив · Ctrl+I",EditingCommands.ToggleItalic);command("Подчеркнуть · Ctrl+U",EditingCommands.ToggleUnderline);command("Список",EditingCommands.ToggleBullets);command("Крупнее",EditingCommands.IncreaseFontSize);command("Мельче",EditingCommands.DecreaseFontSize);
                Action saveAs=delegate{var dialog=new Microsoft.Win32.SaveFileDialog{Filter="Форматированный текст|*.rtf|Текст Unicode|*.txt",FileName="Заметка"};if(dialog.ShowDialog()==true)try{using(var output=File.Create(dialog.FileName))RichRange().Save(output,dialog.FilterIndex==1?DataFormats.Rtf:DataFormats.UnicodeText);}catch(IOException ex){MessageBox.Show(ex.Message);}};
                tool("Сохранить как…",saveAs);rich.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.S && (Keyboard.Modifiers&ModifierKeys.Control)!=0){if((Keyboard.Modifiers&ModifierKeys.Shift)!=0)saveAs();else Flush();args.Handled=true;}};
                foreach(var pair in new[]{new {Label="B",Cmd=EditingCommands.ToggleBold},new {Label="I",Cmd=EditingCommands.ToggleItalic},new {Label="•",Cmd=EditingCommands.ToggleBullets}}){var button=ActionButton(pair.Label,()=>pair.Cmd.Execute(null,rich));button.Focusable=false;head.Children.Add(button);}
            }
            try{
                if(rich==null && File.Exists(FilePath(".txt")))text.Text=File.ReadAllText(FilePath(".txt"));
                if(canvas!=null && File.Exists(FilePath(".isf")))using(var input=File.OpenRead(FilePath(".isf")))canvas.Strokes=new StrokeCollection(input);
            }catch(Exception){Error("Не удалось прочитать сохранённую заметку.");}
            text.TextChanged+=delegate{textDirty=true;Schedule();};
            if(canvas!=null)canvas.Strokes.StrokesChanged+=delegate{inkDirty=true;Schedule();};
            saveTimer.Tick+=delegate{Flush();};
            text.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.S && Keyboard.Modifiers==ModifierKeys.Control){Flush();e.Handled=true;}};
        }
        System.Windows.Documents.TextRange RichRange(){return new System.Windows.Documents.TextRange(rich.Document.ContentStart,rich.Document.ContentEnd);}
        string FilePath(string suffix){return Path.Combine(directory,id+suffix);}
        void Schedule(){saveTimer.Stop();saveTimer.Start();}
        void Error(string message){feedback.Text=message;feedback.Visibility=Visibility.Visible;}
        public void Personalize(Placement pos,FontFamily font,Brush body){
            noteToolbar.Visibility=ShowIf(WidgetPart(pos,"note-toolbar")||WidgetPart(pos,"note-fold"));
            foreach(UIElement item in noteToolbar.Children)item.Visibility=ShowIf(item==fold?WidgetPart(pos,"note-fold"):WidgetPart(pos,"note-toolbar"));
            if(rich!=null){rich.FontFamily=font;rich.Foreground=body;rich.Visibility=ShowIf(WidgetPart(pos,"note-text"));}
            else{text.FontFamily=font;text.Foreground=body;text.Visibility=ShowIf(WidgetPart(pos,"note-text"));}
            if(canvas!=null){canvas.Visibility=ShowIf(WidgetPart(pos,"note-ink"));
                string chosen=WidgetColor(pos,"note-ink");canvas.DefaultDrawingAttributes.Color=chosen==null?Color.FromRgb(98,128,217):ColorBrush(chosen).Color;}
        }
        public void Flush(){
            saveTimer.Stop();if(!textDirty && !inkDirty)return;
            try{
                Directory.CreateDirectory(directory);
                if(textDirty && rich!=null){Atomic(".rtf",stream=>RichRange().Save(stream,DataFormats.Rtf));textDirty=false;}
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
            text.Foreground=text.CaretBrush=feedback.Foreground=ink;if(rich!=null)rich.Foreground=rich.CaretBrush=ink;
        }
    }
}

