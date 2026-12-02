using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

public partial class Desk {
    readonly Grid stage=new Grid();readonly DockPanel home=new DockPanel();readonly WrapPanel cards=new WrapPanel();
    string filter="Все"; TextBox search; TextBlock section;
    readonly Dictionary<string,Border> covers=new Dictionary<string,Border>(); readonly Dictionary<string,StackPanel> blockPanels=new Dictionary<string,StackPanel>();
    static Brush Slate=ColorBrush("#182538");
    string DisplayName(string id){return p.Titles.ContainsKey(id)?p.Titles[id]:names[Array.IndexOf(ids,id)];}
    bool IsBuilder(string id){return id=="custom" || id.StartsWith("block-");}
    void Shell(){
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.CanResizeWithGrip;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome {CaptionHeight=0,GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(5)});
        Content=stage;stage.Children.Add(home);home.Margin=new Thickness(22);
        var bar=new DockPanel();DockPanel.SetDock(bar,Dock.Top);home.Children.Add(bar);
        var controls=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(controls,Dock.Right);bar.Children.Add(controls);
        controls.Children.Add(ActionButton("Настройки",Settings));controls.Children.Add(ActionButton("−",()=>WindowState=WindowState.Minimized));controls.Children.Add(ActionButton("□",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized));controls.Children.Add(ActionButton("×",Hide));
        var brand=Label("DeskLayers",24,white);brand.FontWeight=FontWeights.SemiBold;brand.MouseLeftButtonDown+=(s,e)=>DragMove();bar.Children.Add(brand);
        var nav=new WrapPanel{Margin=new Thickness(0,20,0,14)};DockPanel.SetDock(nav,Dock.Top);home.Children.Add(nav);
        foreach(var name in new[]{"Все","На столе","Заметки","Медиа","Мои"}){string tab=name;nav.Children.Add(ActionButton(tab,delegate{filter=tab;Filter();}));}
        nav.Children.Add(ActionButton("+ Виджет",()=>Builder(null)));nav.Children.Add(ActionButton("+ Заметка",NewNote));
        section=Label("Библиотека",23,white);DockPanel.SetDock(section,Dock.Top);home.Children.Add(section);
        search=new TextBox{Margin=new Thickness(0,6,0,16),Padding=new Thickness(9),ToolTip="Поиск виджетов",Background=Slate,Foreground=white,CaretBrush=white,BorderThickness=new Thickness(0)};DockPanel.SetDock(search,Dock.Top);home.Children.Add(search);System.Windows.Automation.AutomationProperties.SetName(search,"Поиск по библиотеке");search.TextChanged+=(s,e)=>Filter();
        home.Children.Add(new ScrollViewer{Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        StartDesktopWatcher();Styles();var handle=new WindowInteropHelper(this).EnsureHandle();HwndSource.FromHwnd(handle).AddHook(HotMessage);
        if(!RegisterHotKey(handle,71,0x4003,0x4E))nav.Children[nav.Children.Count-1].SetValue(ToolTipProperty,"Ctrl+Alt+N занято другим приложением");
        Application.Current.SessionEnding+=(s,e)=>{foreach(var note in notes.Values)note.Flush();Save();};
    }
    void Card(string id,string name,string glyph){
        var stack=new StackPanel(); var swatch=ThemeColor(IsNote(id)?"Sorbet":id=="music"?"Orchid":IsBuilder(id)?"Pixel Arcade":"Glacier");
        var sample=Label(id=="clock"?DateTime.Now.ToString("HH:mm"):id=="calendar"?DateTime.Today.ToString("dd MMM"):id=="music"?"◀     ▶     ▶|":IsNote(id)?"Aa   ✎":glyph,25,Brushes.White);
        stack.Children.Add(new Border{Background=new LinearGradientBrush(swatch,Color.FromRgb(34,43,61),25),Height=63,Padding=new Thickness(12,7,0,0),CornerRadius=new CornerRadius(8),Child=sample});
        stack.Children.Add(Label(name,17,white));var row=new WrapPanel();stack.Children.Add(row);switches[id]=ActionButton("",()=>{Toggle(id);Filter();});row.Children.Add(switches[id]);row.Children.Add(ActionButton("⚙",()=>EditWidget(id)));Sync(id);
        var card=new Border{Child=stack,Width=194,Padding=new Thickness(12),Margin=new Thickness(0,0,10,10),Background=Slate,CornerRadius=new CornerRadius(12)};cards.Children.Add(card);covers[id]=card;
    }
    void Filter(){section.Text=filter=="Все"?"Библиотека":filter;foreach(var e in covers){string id=e.Key;e.Value.Visibility=ShowIf(DisplayName(id).IndexOf(search.Text,StringComparison.CurrentCultureIgnoreCase)>=0 && (filter=="Все" || filter=="На столе" && p.Layout[id].Visible || filter=="Заметки" && IsNote(id) || filter=="Медиа" && new[]{"music","gif","image"}.Contains(id) || filter=="Мои" && (IsBuilder(id)||p.Titles.ContainsKey(id))));}}
    void RestoreExtras(){foreach(var id in p.Titles.Keys.Where(k=>k.StartsWith("note-")||k.StartsWith("block-")).ToArray()){CreateTile(id,p.Layout[id]);Card(id,DisplayName(id),IsNote(id)?"✎":"⊞");}}
    string CreateExtra(bool note,string name){string id=(note?"note-":"block-")+Guid.NewGuid().ToString("N");p.Layout[id]=new Placement{X=90,Y=90,Visible=true};p.Titles[id]=name;CreateTile(id,p.Layout[id]);Card(id,name,note?"✎":"⊞");ApplyTheme();tiles[id].Show();Save();Filter();return id;}
    void NewNote(){string id=CreateExtra(true,"Заметка "+(1+p.Titles.Keys.Count(IsNote)));tiles[id].Activate();}
    [DllImport("user32")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint vk);
    IntPtr HotMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled){if(msg==0x312 && wp.ToInt32()==71){NewNote();handled=true;}return IntPtr.Zero;}
    [DllImport("user32")]static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32")]static extern int SetWindowLong(IntPtr hwnd,int index,int value);
    [DllImport("user32")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder text,int n);
    void SwitchStyle(Window w){var h=new WindowInteropHelper(w).Handle;if(h==IntPtr.Zero)return;int v=GetWindowLong(h,-20);SetWindowLong(h,-20,p.HideSwitcher?(v|128)&~0x40000:(v&~128)|0x40000);}
    delegate void ForegroundEvent(IntPtr hook,uint evt,IntPtr window,int obj,int child,uint thread,uint time);
    [DllImport("user32")]static extern IntPtr SetWinEventHook(uint low,uint high,IntPtr module,ForegroundEvent callback,uint process,uint thread,uint flags);
    [DllImport("user32")]static extern bool UnhookWinEvent(IntPtr handle);
    [DllImport("user32")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
    ForegroundEvent desktopEvent; IntPtr desktopHook;
    static bool IsDesktop(IntPtr hwnd){var name=new System.Text.StringBuilder(80);GetClassName(hwnd,name,80);return name.ToString()=="Progman" || name.ToString()=="WorkerW";}
    readonly DispatcherTimer desktopSettle=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(180)};
    void SyncDesktop(){
        var foreground=GetForegroundWindow();
        bool desktop=p.StayDesktop && (IsDesktop(foreground) || tiles.Values.Any(w=>w.Topmost && new WindowInteropHelper(w).Handle==foreground));
        foreach(var tile in tiles){
            var w=tile.Value;
            if(!desktop || !p.Layout[tile.Key].Visible){if(w.Topmost)w.Topmost=false;continue;}
            if(!w.IsVisible)continue;
            if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
            w.Topmost=true;
        }
    }
    void ScheduleDesktop(){
        SyncDesktop();
        desktopSettle.Stop();desktopSettle.Start();
    }
    void StartDesktopWatcher(){
        desktopSettle.Tick+=(s,e)=>{desktopSettle.Stop();SyncDesktop();};
        desktopEvent=delegate(IntPtr hook,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time){
            if(!p.StayDesktop || quitting)return;
            Dispatcher.BeginInvoke(new Action(ScheduleDesktop));
        };
        desktopHook=SetWinEventHook(3,3,IntPtr.Zero,desktopEvent,0,0,0);
        Application.Current.Exit+=(s,e)=>{desktopSettle.Stop();if(desktopHook!=IntPtr.Zero)UnhookWinEvent(desktopHook);};
    }
    void WireTile(Window w){
        w.SourceInitialized+=(s,e)=>SwitchStyle(w);
        w.StateChanged+=(s,e)=>{if(p.StayDesktop && w.WindowState==WindowState.Minimized)Dispatcher.BeginInvoke(new Action(ScheduleDesktop));};
        w.IsVisibleChanged+=(s,e)=>{if(p.StayDesktop && !quitting)Dispatcher.BeginInvoke(new Action(SyncDesktop));};
    }
    static Color ThemeColor(string theme){switch(theme){case "Paper":return Colors.BurlyWood;case "Orchid":return Colors.DarkOrchid;case "Pixel Arcade":return Colors.SeaGreen;case "Sorbet":return Colors.LightCoral;case "Vinyl":return Colors.DimGray;case "Glacier":return Colors.SteelBlue;case Lemon:return Colors.Goldenrod;case Mint:return Colors.MediumSeaGreen;case Rose:return Colors.PaleVioletRed;default:return Colors.DarkSlateBlue;}}
    void Overlay(Window token){
        var body=(StackPanel)token.Content;token.Content=null;var panel=new DockPanel();
        var heading=new DockPanel();DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);
        var close=ActionButton("×",token.Close);DockPanel.SetDock(close,Dock.Right);heading.Children.Add(close);heading.Children.Add(Label(token.Title,21,white));
        foreach(var child in body.Children.OfType<TextBlock>())child.Foreground=pale;
        panel.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var shade=new Grid{Background=ColorBrush("#990D1420")};var surface=new Border{Width=460,MaxWidth=ActualWidth>100?ActualWidth:460,Margin=new Thickness(8,18,8,18),Padding=new Thickness(18),Background=Slate,CornerRadius=new CornerRadius(16),Child=panel};
        shade.Children.Add(surface);stage.Children.Add(shade);home.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=5};home.IsEnabled=false;
        token.Closed+=(s,e)=>{stage.Children.Remove(shade);home.Effect=null;home.IsEnabled=true;};
    }
    void ThemeCards(Panel host,ComboBox combo){
        combo.Visibility=Visibility.Collapsed;var row=new WrapPanel();host.Children.Insert(host.Children.IndexOf(combo)+1,row);
        Action refresh=()=>{foreach(Button b in row.Children)b.Opacity=Equals(b.Tag,combo.SelectedItem)?1:.7;};
        foreach(string variant in combo.Items){string name=variant;var b=ActionButton(name,()=>{combo.SelectedItem=name;refresh();});b.Tag=name;b.Background=new LinearGradientBrush(ThemeColor(name),Colors.MidnightBlue,30);row.Children.Add(b);}refresh();
    }
    void AddWheel(Panel panel,TextBox hex){
        var line=new WrapPanel();panel.Children.Add(line);line.Resources[typeof(Button)]=new Style(typeof(Button)){Setters={new Setter(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center)}};var wheel=new Image{Width=88,Height=88,Cursor=Cursors.Cross};var pixels=new byte[88*88*4];
        for(int y=0;y<88;y++)for(int x=0;x<88;x++){var c=WheelColor(x-44,y-44);int i=(y*88+x)*4;pixels[i]=c.B;pixels[i+1]=c.G;pixels[i+2]=c.R;pixels[i+3]=c.A;}
        wheel.Source=BitmapSource.Create(88,88,96,96,PixelFormats.Bgra32,null,pixels,352);line.Children.Add(wheel);
        wheel.MouseLeftButtonDown+=(s,e)=>{var q=e.GetPosition(wheel);var c=WheelColor(q.X-44,q.Y-44);if(c.A>0)hex.Text=c.ToString().Substring(3).Insert(0,"#");};
        line.Children.Add(ActionButton("Пипетка",delegate{var pick=new Window{WindowStyle=WindowStyle.None,AllowsTransparency=true,Background=new SolidColorBrush(Color.FromArgb(1,0,0,0)),Topmost=true,Left=SystemParameters.VirtualScreenLeft,Top=SystemParameters.VirtualScreenTop,Width=SystemParameters.VirtualScreenWidth,Height=SystemParameters.VirtualScreenHeight,Cursor=Cursors.Cross,ShowInTaskbar=false};pick.KeyDown+=(s,e)=>{if(e.Key==Key.Escape)pick.Close();};pick.MouseLeftButtonDown+=(s,e)=>{var pt=System.Windows.Forms.Cursor.Position;pick.Close();using(var bmp=new System.Drawing.Bitmap(1,1))using(var g=System.Drawing.Graphics.FromImage(bmp)){g.CopyFromScreen(pt,System.Drawing.Point.Empty,bmp.Size);var c=bmp.GetPixel(0,0);hex.Text=String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);}};pick.Show();}));
        line.Children.Add(ActionButton("По умолчанию",()=>hex.Text=""));
    }
    static Color WheelColor(double x,double y){double r=Math.Sqrt(x*x+y*y)/44;if(r>1)return Colors.Transparent;double h=(Math.Atan2(y,x)/Math.PI*3+6)%6;Func<double,byte> ch=n=>(byte)(255*(1-r*Math.Max(0,Math.Min(1,Math.Min((n+h)%6,4-(n+h)%6)))));return Color.FromRgb(ch(5),ch(3),ch(1));}
    StackPanel MonthPanel;string monthKey="";int monthOffset;
    void RenderMonth(){var today=DateTime.Today;var month=new DateTime(today.Year,today.Month,1).AddMonths(monthOffset);string key=today.ToString("d")+monthOffset+p.MonthGrid+p.Monday+p.Weekends;if(key==monthKey)return;monthKey=key;MonthPanel.Children.Clear();if(!p.MonthGrid)return;
        var bar=new DockPanel();MonthPanel.Children.Add(bar);var next=ActionButton("›",()=>{monthOffset++;RenderMonth();});DockPanel.SetDock(next,Dock.Right);bar.Children.Add(next);bar.Children.Add(ActionButton("‹",()=>{monthOffset--;RenderMonth();}));bar.Children.Add(Label(month.ToString("MMMM yyyy",new CultureInfo("ru-RU")),15,pale));
        var grid=new UniformGrid{Columns=7};MonthPanel.Children.Add(grid);var start=month.AddDays(-(((int)month.DayOfWeek+(p.Monday?6:0))%7));for(int i=0;i<49;i++){var d=start.AddDays(i<7?i:i-7);var t=Label(i<7?d.ToString("ddd",new CultureInfo("ru-RU")):d.Day.ToString(),13,white);t.TextAlignment=TextAlignment.Center;t.Opacity=i>=7 && d.Month!=month.Month?.45:1;t.Background=d==today && i>=7?Brushes.Teal:Brushes.Transparent;if(p.Weekends && (d.DayOfWeek==DayOfWeek.Sunday || d.DayOfWeek==DayOfWeek.Saturday))t.Foreground=Brushes.LightSalmon;grid.Children.Add(t);}}
    readonly Dictionary<string,Image> media=new Dictionary<string,Image>();
    readonly Dictionary<string,Action> reload=new Dictionary<string,Action>();
    void BuildSpecial(string id,StackPanel stack){
        if(IsBuilder(id)){blockPanels[id]=stack;return;}
        var display=new Image{MaxHeight=280,MaxWidth=500,Stretch=Stretch.Uniform};stack.Children.Add(display);media[id]=display;
        var choose=ActionButton("Выбрать файл",()=>PickMedia(id));stack.Children.Add(choose);
        var timer=new DispatcherTimer(); System.Drawing.Image gif=null;System.Drawing.Imaging.FrameDimension dim=null;int frame=0,total=0;int[] delays=null;
        Action paint=delegate{gif.SelectActiveFrame(dim,frame);using(var bmp=new System.Drawing.Bitmap(gif))using(var stream=new MemoryStream()){bmp.Save(stream,System.Drawing.Imaging.ImageFormat.Png);stream.Position=0;display.Source=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);}timer.Interval=TimeSpan.FromMilliseconds(delays[frame]);frame=(frame+1)%total;};
        timer.Tick+=(s,e)=>{if(gif!=null)paint();};
        reload[id]=delegate{timer.Stop();if(gif!=null){gif.Dispose();gif=null;}display.Source=null;choose.Visibility=Visibility.Visible;string path=id=="gif"?p.GifFile:p.ImageFile;if(!File.Exists(path))return;
            try{if(id=="image"){using(var input=File.OpenRead(path))display.Source=BitmapFrame.Create(input,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);}
            else{gif=System.Drawing.Image.FromFile(path);dim=new System.Drawing.Imaging.FrameDimension(gif.FrameDimensionsList[0]);total=gif.GetFrameCount(dim);delays=Enumerable.Repeat(100,total).ToArray();if(gif.PropertyIdList.Contains(0x5100)){var raw=gif.GetPropertyItem(0x5100).Value;for(int i=0;i<total && 4*i+4<=raw.Length;i++)delays[i]=Math.Max(30,BitConverter.ToInt32(raw,4*i)*10);}frame=0;paint();if(display.IsVisible && total>1)timer.Start();}
            choose.Visibility=Visibility.Collapsed;}catch(Exception){choose.Content="Выбрать другой файл";}};
        display.IsVisibleChanged+=(s,e)=>{if(display.IsVisible && gif!=null && total>1)timer.Start();else timer.Stop();};reload[id]();
    }
    void PickMedia(string id){var d=new OpenFileDialog{Filter=id=="gif"?"GIF|*.gif":"Изображения|*.png;*.jpg;*.jpeg;*.bmp"};if(d.ShowDialog()!=true)return;
        if(id=="gif")p.GifFile=d.FileName;else p.ImageFile=d.FileName;reload[id]();Save();}
    void RefreshBlocks(){foreach(var e in blockPanels){string[] rows;if(!p.Blocks.TryGetValue(e.Key,out rows))rows=new[]{"Текст:Мой виджет","Время"};var now=DateTime.Now;
        if(e.Value.Children.Count!=rows.Length){e.Value.Children.Clear();foreach(var row in rows)e.Value.Children.Add(Label("",18,pale));}
        for(int i=0;i<rows.Length;i++){string row=rows[i];((TextBlock)e.Value.Children[i]).Text=row=="Время"?now.ToString("HH:mm"):row=="Дата"?now.ToString("D"):row=="Погода"?p.City+" "+p.Forecast:row=="Трек"?status:row=="Линия"?"────────":row.StartsWith("Текст:")?row.Substring(6):row;}}}
    public class WidgetFile {public string Name;public string[] Blocks;}
    void Builder(string id){
        var w=new Window{Title="Конструктор виджета"};var box=new StackPanel{Margin=new Thickness(10)};w.Content=box;
        var name=new TextBox{Text=id==null?"Мой виджет":DisplayName(id)};box.Children.Add(name);var list=new ListBox{Height=135};box.Children.Add(list);
        string[] old;if(id!=null && p.Blocks.TryGetValue(id,out old))foreach(var v in old)list.Items.Add(v);
        var literal=new TextBox{Text="Мой текст"};box.Children.Add(literal);var buttons=new WrapPanel();box.Children.Add(buttons);
        foreach(var type in new[]{"Текст","Время","Дата","Трек","Погода","Линия"}){string kind=type;buttons.Children.Add(ActionButton("+ "+kind,()=>{if(list.Items.Count<32)list.Items.Add(kind=="Текст"?"Текст:"+literal.Text:kind);}));}
        var actions=new WrapPanel();box.Children.Add(actions);Action<int> move=delta=>{int i=list.SelectedIndex,j=i+delta;if(i<0 || j<0 || j>=list.Items.Count)return;var block=list.Items[i];list.Items.RemoveAt(i);list.Items.Insert(j,block);list.SelectedIndex=j;};
        actions.Children.Add(ActionButton("↑",()=>move(-1)));actions.Children.Add(ActionButton("↓",()=>move(1)));actions.Children.Add(ActionButton("Удалить блок",()=>{if(list.SelectedIndex>=0)list.Items.RemoveAt(list.SelectedIndex);}));
        Func<WidgetFile> data=()=>new WidgetFile{Name=name.Text.Trim(),Blocks=list.Items.Cast<string>().ToArray()};
        actions.Children.Add(ActionButton("Экспорт",()=>{var d=new SaveFileDialog{Filter="DeskLayers|*.dlwidget"};if(d.ShowDialog()==true)File.WriteAllText(d.FileName,json.Serialize(data()));}));
        actions.Children.Add(ActionButton("Импорт",()=>{var d=new OpenFileDialog{Filter="DeskLayers|*.dlwidget"};if(d.ShowDialog()!=true)return;try{if(new FileInfo(d.FileName).Length>65536)throw new FormatException();var item=json.Deserialize<WidgetFile>(File.ReadAllText(d.FileName));if(item.Name==null||item.Blocks==null||item.Blocks.Length>32||item.Blocks.Any(s=>s==null))throw new FormatException();name.Text=item.Name;list.Items.Clear();foreach(var s in item.Blocks)list.Items.Add(s);}catch(Exception){MessageBox.Show("Не удалось прочитать файл виджета.");}}));
        box.Children.Add(ActionButton("Сохранить виджет",()=>{var item=data();if(item.Name.Length==0 || item.Blocks.Length==0)return;string key=id??CreateExtra(false,item.Name);p.Blocks[key]=item.Blocks;if(key.StartsWith("block-")){p.Titles[key]=item.Name;tiles[key].Title=item.Name;((TextBlock)((StackPanel)covers[key].Child).Children[1]).Text=item.Name;}RefreshBlocks();Save();w.Close();}));Overlay(w);
    }
    void Styles(){
        using(var stream=typeof(Desk).Assembly.GetManifestResourceStream("StudioSkin")){var styles=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);Application.Current.Resources.MergedDictionaries.Add(styles);}
    }
}
