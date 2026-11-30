using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;

public partial class Desk {
    static readonly string[] ids={"music","clock","weather","calendar","year","disk","week","textnote","sketchnote"};
    static readonly string[] names={"Музыка","Часы","Погода","Календарь","Ход года","Диск","Неделя","Текстовая заметка","Заметка с рисунком"};
    static readonly string[] glyphs={"♫","◷","☁","▦","◒","▤","▥","✎","✐"};
    readonly Dictionary<string,Window> tiles=new Dictionary<string,Window>();
    readonly Dictionary<string,Button> switches=new Dictionary<string,Button>();
    TextBlock calendar,year,disk,week;
    bool quitting;
    static readonly Brush pale=ColorBrush("#B9C6DE"), white=Brushes.White;
    const string runKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    static bool StartupEnabled() { using(var k=Registry.CurrentUser.OpenSubKey(runKey)) return k!=null && k.GetValue("DeskLayers")!=null; }
    static void SetStartup(bool enabled) {
        using(var k=Registry.CurrentUser.CreateSubKey(runKey)) {
            if(enabled) k.SetValue("DeskLayers","\""+System.Reflection.Assembly.GetExecutingAssembly().Location+"\" --background");
            else k.DeleteValue("DeskLayers",false);
        }
    }
    public Desk(bool background) {
        p=Read(); Title="DeskLayers"; Width=680; Height=555; MinWidth=400; MinHeight=320;
        Background=ColorBrush("#111722"); WindowStartupLocation=WindowStartupLocation.CenterScreen;
        var root=new DockPanel { Margin=new Thickness(24) }; Content=root;
        var header=new DockPanel { Margin=new Thickness(0,0,0,20) }; DockPanel.SetDock(header,Dock.Top);root.Children.Add(header);
        var settings=ActionButton("Настройки",Settings); DockPanel.SetDock(settings,Dock.Right);header.Children.Add(settings);
        header.Children.Add(Label("Библиотека виджетов",26,white));
        var cards=new WrapPanel(); root.Children.Add(new ScrollViewer {Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        for(int i=0;i<ids.Length;i++) {
            string id=ids[i]; Placement pos;
            if(!p.Layout.TryGetValue(id,out pos)) {
                pos=new Placement {X=p.X+(i/3)*245,Y=p.Y+(i%3)*130,Visible=id=="music" || (id=="clock" && p.Clock) || (id=="weather" && p.Weather)};
                p.Layout[id]=pos;
            }
            CreateTile(id,pos);
            var stack=new StackPanel();
            var color=new[]{"#94CFDD","#BBA9E6","#EDBD86","#96CAB3","#D9A5BC","#A8BBD5","#D4CA90","#EDD88D","#B5DECC"}[i];
            stack.Children.Add(Label(glyphs[i],28,ColorBrush(color)));stack.Children.Add(Label(names[i],18,white));
            switches[id]=ActionButton("",delegate { Toggle(id); });stack.Children.Add(switches[id]); stack.Children.Add(ActionButton("Настроить",delegate { EditWidget(id); }));Sync(id);
            cards.Children.Add(new Border {Child=stack,Width=185,Padding=new Thickness(14),CornerRadius=new CornerRadius(14),Background=ColorBrush("#202A3A"),Margin=new Thickness(0,0,10,10)});
        }
        ApplyTheme(); minute.Tick+=delegate { Tick(); };
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); Icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(tray.Icon.Handle,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()); tray.Text="DeskLayers"; tray.Visible=true;
        var menu=new Forms.ContextMenuStrip();menu.Items.Add("Библиотека",null,delegate { OpenLibrary(); });menu.Items.Add("Выход",null,delegate { Quit(); });
        tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate { OpenLibrary(); };
        Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) { if(!quitting){e.Cancel=true;Hide();} };
        Dispatcher.BeginInvoke(new Action(async delegate {
            foreach(var id in ids) if(p.Layout[id].Visible) tiles[id].Show();
            if(!background) OpenLibrary();
            Tick(); ConfigureUpdates(); await Connect();
        }));
    }
    void Quit(){quitting=true;foreach(var note in notes.Values)note.Flush();Save();minute.Stop();tray.Dispose();Application.Current.Shutdown();}
    void OpenLibrary(){Show();WindowState=WindowState.Normal;Activate();}
    void Sync(string id){ switches[id].Content=p.Layout[id].Visible?"Скрыть":"На рабочий стол"; }
    void Toggle(string id){
        var pos=p.Layout[id];pos.Visible=!pos.Visible;
        if(pos.Visible) tiles[id].Show(); else {if(IsNote(id))notes[id].Flush();tiles[id].Hide();}
        Sync(id);Save();Tick();UpdatePlayer();
    }
    TextBlock Metric(StackPanel stack,double size){var t=Label("",size,white);stack.Children.Add(t);return t;}
    void CreateTile(string id,Placement pos) {
        var w=new Window {Title=names[Array.IndexOf(ids,id)],WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,ShowActivated=false,SizeToContent=SizeToContent.WidthAndHeight,AllowsTransparency=true,Background=Brushes.Transparent};
        w.Left=Math.Max(SystemParameters.VirtualScreenLeft,Math.Min(pos.X,SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth-100));
        w.Top=Math.Max(SystemParameters.VirtualScreenTop,Math.Min(pos.Y,SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight-60));
        var stack=new StackPanel {MinWidth=154,MaxWidth=290}; var shell=new Border { Child=stack,CornerRadius=new CornerRadius(18),Padding=new Thickness(20,12,20,14) };w.Content=shell;
        if(id=="music") {
            var row=new DockPanel();stack.Children.Add(row);cover=new Image {Width=60,Height=60,Stretch=Stretch.UniformToFill,Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,12,0)};row.Children.Add(cover);
            var info=new StackPanel {VerticalAlignment=VerticalAlignment.Center};row.Children.Add(info);title=Metric(info,20);artist=Metric(info,13);BuildPlayer(stack);ShowTrack();
        } else if(id=="clock"){clock=Metric(stack,42);date=Metric(stack,14);}
        else if(id=="weather"){weather=Metric(stack,16);}
        else if(id=="calendar"){calendar=Metric(stack,28);}
        else if(id=="year"){year=Metric(stack,23);}
        else if(id=="disk"){disk=Metric(stack,18);}
        else if(id=="week"){week=Metric(stack,20);} else BuildNote(id,stack);
        var menu=new ContextMenu();var pin=new MenuItem {Header="Закрепить положение",IsCheckable=true,IsChecked=pos.Locked};menu.Items.Add(pin);
        pin.Click+=delegate {pos.Locked=pin.IsChecked;Save();}; var hide=new MenuItem {Header="Скрыть"};hide.Click+=delegate {Toggle(id);};menu.Items.Add(hide);shell.ContextMenu=menu;
        ResizeEdges(w,shell,pos);
        shell.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){if(!pos.Locked && e.ButtonState==MouseButtonState.Pressed){w.DragMove();pos.X=w.Left;pos.Y=w.Top;Save();}};
        w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!quitting){e.Cancel=true;if(pos.Visible)Toggle(id);}};
        tiles[id]=w;
    }
    void ApplyTheme(){
        foreach(var entry in tiles){ var pos=p.Layout[entry.Key]; var theme=pos.Theme??p.Theme; bool paper=theme=="Paper",plum=theme=="Orchid";
        string[] backgrounds=paper?new[]{"#F3E6CF","#EEEADF"}:plum?new[]{"#513551","#2F263E"}:new[]{"#263B53","#172333"};
        var ink=paper?ColorBrush("#262B29"):white;
        var b=(Border)entry.Value.Content;b.Background=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(backgrounds[0]),(Color)ColorConverter.ConvertFromString(backgrounds[1]),25);b.LayoutTransform=new ScaleTransform(pos.Scale>0?pos.Scale:p.Scale,pos.Scale>0?pos.Scale:p.Scale);
        foreach(var t in Texts(b))t.Foreground=ink; if(IsNote(entry.Key))notes[entry.Key].Style(b,theme,ink);
        var accent=ColorBrush(p.Accent.Length==7?p.Accent:paper?"#53663F":plum?"#E5B4DC":"#A0DCDD");if(entry.Key=="music"){artist.Foreground=playerName.Foreground=elapsed.Foreground=accent;} if(entry.Key=="clock")date.Foreground=accent; } UpdatePlayer();
    }
    void UpdateExtras(){
        var d=DateTime.Today;
        if(p.Layout["year"].Visible) year.Text=d.Year+"   ·   "+(100*(d.DayOfYear-1)/(DateTime.IsLeapYear(d.Year)?366:365))+" %";
        if(p.Layout["week"].Visible){var monday=d.AddDays(-(((int)d.DayOfWeek+6)%7));week.Text=monday.ToString("dd.MM")+"  —  "+monday.AddDays(6).ToString("dd.MM");}
        if(p.Layout["disk"].Visible){try{var drive=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory));disk.Text=drive.Name+"   "+(drive.AvailableFreeSpace/(1024L*1024*1024))+" ГиБ свободно";}catch(IOException){disk.Text="Диск недоступен";}}
    }
    [STAThread] public static void Main(string[] args){
        if(InstallUpdate(args)) return;
        bool first;
        using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\DeskLayers.Library.Open",out first)){
            if(!first){signal.Set();return;}
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown}; var desk=new Desk(args.Contains("--background"));
            var wait=ThreadPool.RegisterWaitForSingleObject(signal,delegate {desk.Dispatcher.BeginInvoke(new Action(desk.OpenLibrary));},null,-1,false);
            app.Run();wait.Unregister(null);
        }
    }
}
