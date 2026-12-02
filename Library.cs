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
    static readonly string[] ids={"music","media","clock","textnote","weather","calendar","custom","sketchnote"};
    static readonly string[] names={"Музыка","Медиа","Часы","Заметка","Погода","Календарь","Конструктор","Заметка с рисунком"};
    static readonly string[] glyphs={"♫","▧","◷","✎","☁","▦","⊞","✐"};
    readonly Dictionary<string,Window> tiles=new Dictionary<string,Window>();
    readonly Dictionary<string,Button> switches=new Dictionary<string,Button>();
    TextBlock calendar;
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
        p=Read(); MigrateMedia(); Title="DeskLayers"; var area=SystemParameters.WorkArea;Width=Math.Min(1100,area.Width*.90);Height=Math.Min(740,area.Height*.88);MinWidth=Math.Min(740,Width);MinHeight=Math.Min(420,Height);
        Background=ColorBrush("#111722"); WindowStartupLocation=WindowStartupLocation.CenterScreen;
        Shell();
        for(int i=0;i<ids.Length;i++) {
            string id=ids[i]; Placement pos;
            if(!p.Layout.TryGetValue(id,out pos)) {
                pos=new Placement {X=p.X+(i/3)*245,Y=p.Y+(i%3)*130,Visible=id=="music" || (id=="clock" && p.Clock) || (id=="weather" && p.Weather)};
                p.Layout[id]=pos;
            }
            CreateTile(id,pos);
            Card(id,names[i],glyphs[i]);
        }
        RestoreExtras(); ApplyTheme(); minute.Tick+=delegate { Tick(); };
        if(IsDesignSelfTest){UpdateClock();UpdateExtras();return;}
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location); Icon=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(tray.Icon.Handle,Int32Rect.Empty,System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions()); tray.Text="DeskLayers"; tray.Visible=true;
        var menu=new Forms.ContextMenuStrip();menu.Items.Add("Библиотека",null,delegate { OpenLibrary(); });studioFocusMenu=(Forms.ToolStripMenuItem)menu.Items.Add("Фокус: скрыть виджеты",null,delegate { SetStudioFocus(!studioFocus); });menu.Items.Add("Выход",null,delegate { Quit(); });
        tray.ContextMenuStrip=menu;tray.DoubleClick+=delegate { OpenLibrary(); };
        Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e) { if(!quitting){e.Cancel=true;Hide();} };
        Dispatcher.BeginInvoke(new Action(async delegate {
            foreach(var id in tiles.Keys) if(p.Layout[id].Visible) tiles[id].Show();
            if(!background) OpenLibrary();
            Tick(); ConfigureUpdates(); await Connect();
        }));
    }
    void Quit(){quitting=true;foreach(var note in notes.Values)note.Flush();Save();minute.Stop();tray.Dispose();Application.Current.Shutdown();}
    void OpenLibrary(){Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();}
    void Sync(string id){ if(switches.ContainsKey(id))switches[id].Content=p.Layout[id].Visible?"Скрыть":"На рабочий стол"; }
    void Toggle(string id){
        var pos=p.Layout[id];pos.Visible=!pos.Visible;
        if(pos.Visible){if(!IsDesignSelfTest&&!studioFocus)tiles[id].Show();} else {if(IsNote(id))notes[id].Flush();tiles[id].Hide();}
        Sync(id);Save();Tick();UpdatePlayer();if(refreshPlacementPage!=null)refreshPlacementPage();
    }
    TextBlock Metric(StackPanel stack,double size){var t=Label("",size,white);stack.Children.Add(t);return t;}
    void CreateTile(string id,Placement pos) {
        var w=new Window {Title=DisplayName(id),WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,ShowActivated=false,SizeToContent=SizeToContent.WidthAndHeight,AllowsTransparency=true,Background=Brushes.Transparent};
        w.Left=Math.Max(SystemParameters.VirtualScreenLeft,Math.Min(pos.X,SystemParameters.VirtualScreenLeft+SystemParameters.VirtualScreenWidth-100));
        w.Top=Math.Max(SystemParameters.VirtualScreenTop,Math.Min(pos.Y,SystemParameters.VirtualScreenTop+SystemParameters.VirtualScreenHeight-60));
        var stack=new StackPanel {MinWidth=154,MaxWidth=290}; var shell=new Border { Child=stack,CornerRadius=new CornerRadius(18),Padding=new Thickness(20,12,20,14) };w.Content=shell;
        if(id=="music") {
            var row=new DockPanel();stack.Children.Add(row);cover=new Image {Width=60,Height=60,Stretch=Stretch.UniformToFill,Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,12,0)};row.Children.Add(cover);
            var info=new StackPanel {VerticalAlignment=VerticalAlignment.Center};row.Children.Add(info);title=Metric(info,20);artist=Metric(info,13);BuildPlayer(stack);BuildMusicScenery(shell,stack,w);ShowTrack();
        } else if(id=="clock"){
            clock=Metric(stack,42);clock.FontWeight=FontWeights.SemiBold;
            var secondary=new WrapPanel();stack.Children.Add(secondary);
            clockDay=Label("",13,white);clockDay.Margin=new Thickness(0,0,9,0);secondary.Children.Add(clockDay);
            date=Label("",13,white);secondary.Children.Add(date);
            w.SizeChanged+=(sender,args)=>ClockLooks(w,pos);
        }
        else if(id=="weather"){
            weatherCity=Metric(stack,13);weather=Metric(stack,27);weather.FontWeight=FontWeights.SemiBold;
            var meta=new WrapPanel();stack.Children.Add(meta);
            weatherUpdated=Label("",11,white);weatherUpdated.Margin=new Thickness(0,0,9,0);meta.Children.Add(weatherUpdated);
            weatherZone=Label("",11,white);meta.Children.Add(weatherZone);
        }
        else if(id=="calendar"){calendar=Metric(stack,24);MonthPanel=new StackPanel();stack.Children.Add(MonthPanel);}
        else if(IsNote(id))BuildNote(id,stack);
        else if(IsMedia(id)){stack.Children.Add(MediaSurface(id,300));}else BuildSpecial(id,stack);
        var menu=new ContextMenu();var pin=new MenuItem {Header="Закрепить положение"};menu.Items.Add(pin);
        menu.Opened+=delegate{pin.IsEnabled=!pos.Locked;};pin.Click+=delegate {pos.Locked=true;Save();};
        var hide=new MenuItem {Header="Скрыть"};hide.Click+=delegate{Toggle(id);};menu.Items.Add(hide);shell.ContextMenu=menu;
        bool note=IsNote(id);
        stack.MaxWidth=double.PositiveInfinity;stack.VerticalAlignment=note?VerticalAlignment.Stretch:VerticalAlignment.Center;
        if(note){stack.Width=double.NaN;stack.MinWidth=190;}
        w.MinWidth=id=="calendar"?275:id=="music"?218:note?225:160;w.MinHeight=note?130:48;
        if(pos.Width>0 && pos.Height>0){w.SizeToContent=SizeToContent.Manual;w.Width=pos.Width;w.Height=pos.Height;}
        else{var initial=StudioStartingSize(id);w.Width=initial.Width;
            if(IsMedia(id)||id=="calendar"){w.SizeToContent=SizeToContent.Height;w.MinHeight=Math.Max(w.MinHeight,initial.Height);}
            else{w.SizeToContent=SizeToContent.Manual;w.Height=initial.Height;}
        }
        if(note)w.SizeChanged+=delegate{if(w.SizeToContent==SizeToContent.Manual)((Grid)stack.Children[1]).Height=Math.Max(45,shell.ActualHeight-shell.Padding.Top-shell.Padding.Bottom-36);};
        if(id=="music")stack.LayoutUpdated+=delegate{double min=(stack.DesiredSize.Height+shell.Padding.Top+shell.Padding.Bottom)*(pos.Scale>0?pos.Scale:p.Scale);if(Math.Abs(w.MinHeight-min)>1)w.MinHeight=Math.Max(48,min);};
        ResizeEdges(w,shell,pos);ShowGrip(shell,pos);RefreshFrostOnMove(w,shell,pos);
        shell.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){if(!pos.Locked && e.ButtonState==MouseButtonState.Pressed){w.DragMove();pos.X=w.Left;pos.Y=w.Top;Save();}};
        w.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){if(!quitting){e.Cancel=true;if(pos.Visible)Toggle(id);}};
        tiles[id]=w; WireTile(w);
    }
    void ApplyTheme(){
        section.Foreground=String.IsNullOrEmpty(p.Accent)?white:ColorBrush(p.Accent);Background=StudioBase;
        foreach(var entry in tiles){ var pos=p.Layout[entry.Key]; var theme=pos.Theme??p.Theme; bool paper=theme=="Paper",plum=theme=="Orchid";
        string[] backgrounds=paper?new[]{"#F3E6CF","#EEEADF"}:plum?new[]{"#513551","#2F263E"}:new[]{"#252F39","#161E27"};
        bool pixel=theme=="Pixel Arcade",sorbet=theme=="Sorbet";
        if(sorbet)backgrounds=new[]{"#FFD8BA","#F1B9CB"};if(theme=="Vinyl")backgrounds=new[]{"#252327","#101012"};if(theme=="Glacier")backgrounds=new[]{"#184760","#23314E"};
        var ink=pos.Material=="Под обои"?white:pixel?ColorBrush("#BAF49C"):paper || sorbet?ColorBrush("#30272B"):white;
        var b=(Border)entry.Value.Content;b.Background=new LinearGradientBrush((Color)ColorConverter.ConvertFromString(backgrounds[0]),(Color)ColorConverter.ConvertFromString(backgrounds[1]),25);b.LayoutTransform=new ScaleTransform(pos.Scale>0?pos.Scale:p.Scale,pos.Scale>0?pos.Scale:p.Scale);
        entry.Value.FontFamily=WidgetFont(pos,pixel?"Consolas":"Segoe UI");ink=WidgetBrush(pos,"text",ink);entry.Value.UseLayoutRounding=pixel;
        if(!p.StudioBlocks.ContainsKey(entry.Key))foreach(var t in Texts(b))t.Foreground=ink; if(IsNote(entry.Key))notes[entry.Key].Style(b,theme,ink);
        if(pixel){b.Background=PixelPaper();b.CornerRadius=new CornerRadius(1);b.BorderBrush=ColorBrush("#85AC74");b.BorderThickness=new Thickness(2);}
        else {b.BorderThickness=new Thickness(0);if(!IsNote(entry.Key))b.CornerRadius=new CornerRadius(theme=="Vinyl"?6:18);}
        if(entry.Key=="music"&&String.IsNullOrEmpty(pos.Material) || entry.Key=="music"&&pos.Material=="Тема")b.Background=pixel?b.Background:paper||sorbet?ColorBrush("#E7DDCE"):ColorBrush("#222931");
        StudioMaterial(b,pos,entry.Value);ApplyCustomFrame(b,pos);if(entry.Key=="music")ResetMusicBase(b.Background);var accent=ColorBrush(p.Accent.Length==7?p.Accent:paper || sorbet?"#535447":pixel?"#ACEA89":plum?"#E5B4DC":"#A0DCDD");accent=(SolidColorBrush)WidgetBrush(pos,"accent",accent);if(entry.Key=="music")playerName.Foreground=accent;
        ApplySpecificLook(entry.Key,entry.Value,b,pos,ink,accent); } UpdateClock();RenderMonth();UpdatePlayer();
    }
    void UpdateExtras(){
        RenderMonth();RefreshBlocks();
    }
    [STAThread] public static void Main(string[] args){
        IsDesignSelfTest=args.Length==2&&args[0]=="--redesign-self-test";
        IsDesignPreview=IsDesignSelfTest||args.Contains("--redesign-preview");
        if(IsDesignSelfTest){RunDesignSelfTest(args[1]);return;}
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        if(InstallUpdate(args)) return;
        bool first;
        using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,(IsDesignPreview?@"Local\DeskLayers.Redesign.Preview":@"Local\DeskLayers.Library.Open"),out first)){
            if(!first){signal.Set();return;}
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown}; var desk=new Desk(args.Contains("--background"));
            var wait=ThreadPool.RegisterWaitForSingleObject(signal,delegate {desk.Dispatcher.BeginInvoke(new Action(desk.OpenLibrary));},null,-1,false);
            app.Run();wait.Unregister(null);
        }
    }
}


