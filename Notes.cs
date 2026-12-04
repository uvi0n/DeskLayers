using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

public partial class Desk {
    const string Lemon="Стикер · лимон",Mint="Стикер · мята",Rose="Стикер · роза";
    readonly Dictionary<string,NoteSurface> notes=new Dictionary<string,NoteSurface>();
    static bool IsNote(string id){id=WidgetKind(id);return id.StartsWith("note-") || id=="textnote" || id=="sketchnote";}
    static bool IsSticky(string theme){return theme==Lemon||theme==Mint||theme==Rose;}

    static readonly string fakeNotes=Path.Combine(Path.GetTempPath(),"Slot-Notes-"+Guid.NewGuid().ToString("N"));
    void BuildNote(string id,StackPanel stack){notes.Add(id,new NoteSurface(IsDesignSelfTest?fakeNotes:Path.Combine(folder,"notes"),id,stack));}
    static readonly ControlTemplate noteToolSkin=(ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Grid><Border CornerRadius='5' Background='{TemplateBinding Background}'/><Border Name='hover' CornerRadius='5' Background='{TemplateBinding Foreground}' Opacity='0'/><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='hover' Property='Opacity' Value='.12'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='hover' Property='Opacity' Value='.22'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.38'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    static Button NoteTool(string text,string label,Action action){
        var b=new Button{Content=text,ToolTip=label,Focusable=false,MinWidth=24,Height=25,Padding=new Thickness(2,0,2,0),Margin=new Thickness(0,0,2,0),FontFamily=new FontFamily("Segoe UI"),FontSize=14,Template=noteToolSkin};
        AutomationProperties.SetName(b,label);if(action!=null)b.Click+=(s,e)=>action();return b;
    }
    sealed class NoteSurface {
        readonly string directory,id;
        readonly DockPanel root;
        readonly Grid sheet;
        readonly RichTextBox rich;
        readonly InkCanvas canvas;
        readonly TextBlock feedback;
        readonly System.Windows.Shapes.Path fold;
        readonly StackPanel tray;
        readonly WrapPanel formatting,modes;
        readonly List<Button> tools=new List<Button>(),modeButtons=new List<Button>();
        readonly DispatcherTimer saveTimer=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(450)};
        Brush ink=Brushes.White;
        Button undo,redo,bold,italic,underline;
        int mode;
        bool textDirty,inkDirty,isSticky;
        public NoteSurface(string directory,string id,StackPanel stack){
            this.directory=directory;this.id=id;
            root=new DockPanel{Height=184,LastChildFill=true,ClipToBounds=true};stack.Children.Add(root);
            var head=new DockPanel{LastChildFill=true};DockPanel.SetDock(head,Dock.Top);root.Children.Add(head);
            fold=new System.Windows.Shapes.Path{Data=Geometry.Parse("M0,0 L12,0 12,12 Z"),Width=12,Height=12,Margin=new Thickness(3,0,0,0),VerticalAlignment=VerticalAlignment.Top,IsHitTestVisible=false};
            DockPanel.SetDock(fold,Dock.Right);head.Children.Add(fold);
            tray=new StackPanel{Margin=new Thickness(0,0,0,5)};head.Children.Add(tray);
            formatting=new WrapPanel();tray.Children.Add(MarkWidgetMoveRole(formatting,"note-toolbar"));
            modes=new WrapPanel{Margin=new Thickness(0,4,0,0)};if(WidgetKind(id)=="sketchnote")tray.Children.Add(MarkWidgetMoveRole(modes,"note-modes"));
            feedback=new TextBlock{FontSize=11,TextWrapping=TextWrapping.Wrap,Visibility=Visibility.Collapsed};DockPanel.SetDock(feedback,Dock.Bottom);root.Children.Add(feedback);
            sheet=new Grid{ClipToBounds=true};root.Children.Add(sheet);
            rich=new RichTextBox{Background=Brushes.Transparent,BorderThickness=new Thickness(0),IsUndoEnabled=true,UndoLimit=120,AcceptsTab=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,FontSize=16,Padding=new Thickness(1,2,1,1)};
            rich.Document.PagePadding=new Thickness(0);rich.Document.Resources.Add(typeof(Paragraph),new Style(typeof(Paragraph)){Setters={new Setter(Block.MarginProperty,new Thickness(0,0,0,4))}});
            rich.Language=XmlLanguage.GetLanguage(System.Globalization.CultureInfo.CurrentCulture.Name);
            AutomationProperties.SetName(rich,L("Текст заметки","Note text"));rich.SpellCheck.IsEnabled=true;sheet.Children.Add(MarkWidgetMoveRole(rich,"note-text"));
            if(WidgetKind(id)=="sketchnote"){
                canvas=new InkCanvas{Background=Brushes.Transparent,DefaultDrawingAttributes=new DrawingAttributes{Color=Color.FromRgb(98,128,217),Width=3,Height=3,FitToCurve=true}};
                sheet.Children.Add(MarkWidgetMoveRole(canvas,"note-ink"));
                string[] name={L("Текст","Text"),L("Перо","Pen"),L("Ластик","Eraser")};
                for(int i=0;i<name.Length;i++){int index=i;var button=NoteTool(name[i],name[i],()=>SetMode(index));button.FontSize=12;button.MinWidth=45;modeButtons.Add(button);tools.Add(button);modes.Children.Add(button);}
            }
            undo=AddTool("↶",L("Отменить · Ctrl+Z","Undo · Ctrl+Z"),ApplicationCommands.Undo);
            redo=AddTool("↷",L("Повторить · Ctrl+Y","Redo · Ctrl+Y"),ApplicationCommands.Redo);
            bold=AddTool("B",L("Жирный · Ctrl+B","Bold · Ctrl+B"),EditingCommands.ToggleBold);bold.FontWeight=FontWeights.Bold;bold.Margin=new Thickness(5,0,2,0);
            italic=AddTool("I",L("Курсив · Ctrl+I","Italic · Ctrl+I"),EditingCommands.ToggleItalic);italic.FontStyle=FontStyles.Italic;
            underline=AddTool("U",L("Подчеркнуть · Ctrl+U","Underline · Ctrl+U"),EditingCommands.ToggleUnderline);underline.Content=new TextBlock{Text="U",TextDecorations=TextDecorations.Underline};
            AddTool("☷",L("Маркированный список","Bulleted list"),EditingCommands.ToggleBullets);
            var menu=new ContextMenu();
            MenuCommand(menu,L("Нумерованный список","Numbered list"),EditingCommands.ToggleNumbering);
            MenuCommand(menu,L("Увеличить шрифт","Increase font size"),EditingCommands.IncreaseFontSize);MenuCommand(menu,L("Уменьшить шрифт","Decrease font size"),EditingCommands.DecreaseFontSize);
            menu.Items.Add(new Separator());
            MenuCommand(menu,L("По левому краю","Align left"),EditingCommands.AlignLeft);MenuCommand(menu,L("По центру","Center"),EditingCommands.AlignCenter);MenuCommand(menu,L("По правому краю","Align right"),EditingCommands.AlignRight);
            menu.Items.Add(new Separator());
            MenuCommand(menu,L("Вырезать","Cut"),ApplicationCommands.Cut);MenuCommand(menu,L("Копировать","Copy"),ApplicationCommands.Copy);MenuCommand(menu,L("Вставить","Paste"),ApplicationCommands.Paste);MenuCommand(menu,L("Выделить всё","Select all"),ApplicationCommands.SelectAll);
            menu.Items.Add(new Separator());
            var export=new MenuItem{Header=L("Сохранить как…","Save as…"),InputGestureText="Ctrl+Shift+S"};export.Click+=(s,e)=>Export();menu.Items.Add(export);
            var more=NoteTool("⋯",L("Другие команды","More formatting tools"),()=>menu.IsOpen=true);menu.PlacementTarget=more;tools.Add(more);formatting.Children.Add(more);
            try{
                if(File.Exists(FilePath(".rtf")))using(var saved=File.OpenRead(FilePath(".rtf")))RichRange().Load(saved,DataFormats.Rtf);
                else if(File.Exists(FilePath(".txt")))RichRange().Text=File.ReadAllText(FilePath(".txt"));
            }catch(IOException){Error(L("Не удалось открыть текст заметки.","Could not open the note."));}
            catch(UnauthorizedAccessException){Error(L("Нет доступа к тексту заметки.","Permission denied when opening the note."));}
            catch(ArgumentException){Error(L("Не удалось открыть форматированный текст.","Could not open the formatted text."));}
            if(canvas!=null)try{
                if(File.Exists(FilePath(".isf")))using(var input=File.OpenRead(FilePath(".isf")))canvas.Strokes=new StrokeCollection(input);
            }catch(Exception){Error(L("Не удалось открыть рисунок.","Could not open the drawing."));}
            rich.Document.PagePadding=new Thickness(0);
            rich.IsUndoEnabled=false;rich.IsUndoEnabled=true;
            rich.TextChanged+=(s,e)=>{textDirty=true;Schedule();UpdateTools();};
            rich.SelectionChanged+=(s,e)=>UpdateTools();
            rich.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.S&&(Keyboard.Modifiers&ModifierKeys.Control)!=0){if((Keyboard.Modifiers&ModifierKeys.Shift)!=0)Export();else Flush();e.Handled=true;}};
            if(canvas!=null)canvas.Strokes.StrokesChanged+=(s,e)=>{inkDirty=true;Schedule();};
            saveTimer.Tick+=(s,e)=>Flush();SetMode(0,false);
        }
        public void Fit(double height){root.Height=Math.Max(0,height);}
        Button AddTool(string text,string label,RoutedCommand cmd){
            var b=NoteTool(text,label,()=>Run(cmd));tools.Add(b);formatting.Children.Add(b);return b;
        }
        void MenuCommand(ContextMenu m,string label,RoutedCommand c){m.Items.Add(new MenuItem{Header=label,Command=c,CommandTarget=rich});}
        void Run(RoutedCommand cmd){rich.Focus();if(cmd.CanExecute(null,rich))cmd.Execute(null,rich);UpdateTools();}
        void SetMode(int next,bool focus=true){
            mode=next;rich.IsReadOnly=mode!=0;formatting.IsEnabled=mode==0;
            if(canvas!=null){canvas.IsHitTestVisible=mode!=0;canvas.EditingMode=mode==1?InkCanvasEditingMode.Ink:mode==2?InkCanvasEditingMode.EraseByStroke:InkCanvasEditingMode.None;}
            if(focus && mode==0)rich.Focus();UpdateTools();
        }
        void UpdateTools(){
            var active=(SolidColorBrush)ink;var highlight=new SolidColorBrush(Color.FromArgb(43,active.Color.R,active.Color.G,active.Color.B));
            foreach(var b in tools){b.Foreground=ink;b.Background=Brushes.Transparent;}
            if(modeButtons.Count!=0)modeButtons[mode].Background=highlight;
            if(Equals(rich.Selection.GetPropertyValue(TextElement.FontWeightProperty),FontWeights.Bold))bold.Background=highlight;
            if(Equals(rich.Selection.GetPropertyValue(TextElement.FontStyleProperty),FontStyles.Italic))italic.Background=highlight;
            var decorations=rich.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
            if(decorations!=null&&decorations.Count>0)underline.Background=highlight;
            undo.IsEnabled=rich.CanUndo;redo.IsEnabled=rich.CanRedo;
        }
        TextRange RichRange(){return new TextRange(rich.Document.ContentStart,rich.Document.ContentEnd);}
        string FilePath(string suffix){return Path.Combine(directory,id+suffix);}
        void Schedule(){saveTimer.Stop();saveTimer.Start();}
        void Error(string message){feedback.Text=message;feedback.Visibility=Visibility.Visible;}
        void Export(){
            var dialog=new Microsoft.Win32.SaveFileDialog{Filter=L("Форматированный текст|*.rtf|Текст UTF-8|*.txt","Rich text|*.rtf|UTF-8 text|*.txt"),FileName=L("Заметка","Note")};
            if(dialog.ShowDialog()!=true)return;
            try{if(dialog.FilterIndex==1)using(var output=File.Create(dialog.FileName))RichRange().Save(output,DataFormats.Rtf);else File.WriteAllText(dialog.FileName,RichRange().Text);}
            catch(IOException){Error(L("Не удалось экспортировать заметку.","Could not export the note."));}catch(UnauthorizedAccessException){Error(L("Нет доступа к файлу экспорта.","Permission denied when exporting the note."));}
        }
        public void Personalize(Placement pos,FontFamily font,Brush body){
            tray.Visibility=ShowIf(WidgetPart(pos,"note-toolbar"));
            fold.Visibility=ShowIf(isSticky&&WidgetPart(pos,"note-fold")&&!FullyClearBackground(pos));
            rich.FontFamily=font;rich.Foreground=rich.CaretBrush=feedback.Foreground=body;rich.Visibility=ShowIf(WidgetPart(pos,"note-text"));
            if(canvas!=null){
                canvas.Visibility=ShowIf(WidgetPart(pos,"note-ink"));modes.Visibility=canvas.Visibility;
                if(canvas.Visibility!=Visibility.Visible&&mode!=0)SetMode(0,false);
                string chosen=WidgetColor(pos,"note-ink");canvas.DefaultDrawingAttributes.Color=chosen==null?Color.FromRgb(98,128,217):ColorBrush(chosen).Color;
            }
            ink=body;UpdateTools();
        }
        public bool HasUnsavedChanges {get{return textDirty||inkDirty;}}
        public void Flush(){
            saveTimer.Stop();if(!textDirty&&!inkDirty)return;
            try{
                Directory.CreateDirectory(directory);
                if(textDirty){Atomic(".rtf",stream=>RichRange().Save(stream,DataFormats.Rtf));textDirty=false;}
                if(inkDirty){Atomic(".isf",stream=>canvas.Strokes.Save(stream));inkDirty=false;}
                feedback.Visibility=Visibility.Collapsed;
            }catch(IOException){Error(L("Сохранение недоступно. Нажмите Ctrl+S для повтора.","Could not save. Press Ctrl+S to try again."));}
            catch(UnauthorizedAccessException){Error(L("Нет доступа к папке заметок.","Permission denied when opening the notes folder."));}
        }
        void Atomic(string extension,Action<Stream> write){
            string target=FilePath(extension),temp=target+".tmp";
            using(var stream=File.Create(temp))write(stream);
            if(File.Exists(target))File.Replace(temp,target,null);else File.Move(temp,target);
        }
        public void Style(Border border,string theme){
            isSticky=IsSticky(theme);
            if(isSticky){
                string fill=theme==Lemon?"#FFE994":theme==Mint?"#B5E6C7":"#F5C4CF";
                border.Background=ColorBrush(fill);border.CornerRadius=new CornerRadius(10);
                fold.Fill=ColorBrush(theme==Lemon?"#CBA94C":theme==Mint?"#73AA88":"#CA8898");
            }else border.CornerRadius=new CornerRadius(18);
        }
    }
}
