using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Forms = System.Windows.Forms;

public class Profile {
    public string Theme = "Midnight", Accent = "", City = "";
    public double X = 50, Y = 60, Scale = 1, Latitude, Longitude;
    public bool Clock = true, Weather = true;
    public string Forecast = "";
    public DateTime Updated;
}

public class Desk : Window {
    static readonly string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskLayers");
    static readonly string file = Path.Combine(folder, "profile.json");
    static readonly JavaScriptSerializer json = new JavaScriptSerializer();
    static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
    Profile p;
    readonly StackPanel body = new StackPanel();
    readonly DispatcherTimer minute = new DispatcherTimer();
    readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
    GlobalSystemMediaTransportControlsSessionManager manager;
    GlobalSystemMediaTransportControlsSession session;
    TextBlock title, artist, clock, date, weather;
    Image cover;
    Button play, next, prev;
    Border frame;
    public Brush Accent;
    int revision, locationRequest;
    bool fetching;
    string status = "Ожидаю плеер", performer = "Включите музыку на компьютере";
    BitmapSource art;
    static SolidColorBrush ColorBrush(string value) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)); }
    static TextBlock Label(string value, double size, Brush ink) {
        return new TextBlock { Text=value, FontSize=size, Foreground=ink, TextTrimming=TextTrimming.CharacterEllipsis, Margin=new Thickness(0,2,0,2) };
    }
    static Button ActionButton(string name, Action action) {
        var b = new Button { Content=name, Padding=new Thickness(10,4,10,4), Margin=new Thickness(0,2,5,2), Background=ColorBrush("#263145"), Foreground=Brushes.White, BorderThickness=new Thickness(0), Cursor=Cursors.Hand };
        b.Click += delegate { action(); }; return b;
    }
    static Profile Read() {
        try { return json.Deserialize<Profile>(File.ReadAllText(file)) ?? new Profile(); } catch { return new Profile(); }
    }
    void Save() {
        p.X=Left; p.Y=Top;
        try { Directory.CreateDirectory(folder); File.WriteAllText(file+".tmp",json.Serialize(p)); if(File.Exists(file)) File.Replace(file+".tmp",file,null); else File.Move(file+".tmp",file); }
        catch(IOException) { }
    }
    public Desk() {
        p=Read(); WindowStyle=WindowStyle.None; AllowsTransparency=true; Background=Brushes.Transparent;
        ResizeMode=ResizeMode.NoResize; SizeToContent=SizeToContent.WidthAndHeight; ShowInTaskbar=false; Title="DeskLayers";
        Left=p.X; Top=p.Y;
        frame=new Border { Child=body, CornerRadius=new CornerRadius(18), Padding=new Thickness(20), BorderThickness=new Thickness(1), BorderBrush=ColorBrush("#465269") }; Content=frame;
        frame.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { if(e.ButtonState==MouseButtonState.Pressed) { DragMove(); Save(); } };
        tray.Icon=System.Drawing.SystemIcons.Application; tray.Text="DeskLayers"; tray.Visible=true;
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Показать",null,delegate { Show(); Activate(); });
        menu.Items.Add("Настройки",null,delegate { Show(); Settings(); });
        menu.Items.Add("Скрыть",null,delegate { Hide(); });
        menu.Items.Add("Выход",null,delegate { Close(); });
        tray.ContextMenuStrip=menu; tray.DoubleClick+=delegate { Show(); Activate(); };
        Render();
        Loaded+=async delegate { if(!Forms.Screen.AllScreens.Any(s=>s.WorkingArea.IntersectsWith(new System.Drawing.Rectangle((int)(Left*VisualTreeHelper.GetDpi(this).DpiScaleX),(int)(Top*VisualTreeHelper.GetDpi(this).DpiScaleY),64,64)))) { Left=50; Top=60; } await Connect(); };
        minute.Tick+=delegate { Tick(); }; Tick();
        IsVisibleChanged+=delegate { if(IsVisible) Tick(); else minute.Stop(); };
        Closed+=delegate { Save(); minute.Stop(); tray.Dispose(); };
    }
    void Render() {
        bool paper=p.Theme=="Paper", plum=p.Theme=="Orchid";
        var ink=paper?ColorBrush("#262B29"):Brushes.White;
        var muted=ColorBrush(paper?"#555D54":"#BCC6D8");
        Accent=ColorBrush(p.Accent.Length==7?p.Accent:paper?"#316949":plum?"#EDB0EF":"#82DFE1");
        frame.Background=ColorBrush(paper?"#F3EFE5":plum?"#302038":"#151E2C");
        body.Children.Clear(); body.Width=290; frame.LayoutTransform=new ScaleTransform(p.Scale,p.Scale);
        var head=new DockPanel(); var settings=ActionButton("⚙",Settings); settings.ToolTip="Настроить виджеты"; DockPanel.SetDock(settings,Dock.Right); head.Children.Add(settings); head.Children.Add(Label("D E S K L A Y E R S",12,Accent)); body.Children.Add(head);
        if(p.Clock) { clock=Label("",46,ink); date=Label("",14,muted); body.Children.Add(clock); body.Children.Add(date); }
        var row=new DockPanel { Margin=new Thickness(0,18,0,8) }; cover=new Image { Width=64,Height=64,Stretch=Stretch.UniformToFill,Source=art }; cover.Visibility=art==null?Visibility.Collapsed:Visibility.Visible; cover.Margin=new Thickness(0,0,12,0); row.Children.Add(cover);
        var labels=new StackPanel(); labels.Children.Add(Label("СЕЙЧАС ИГРАЕТ",10,Accent)); title=Label(status,20,ink); artist=Label(performer,13,muted); labels.Children.Add(title); labels.Children.Add(artist); row.Children.Add(labels); body.Children.Add(row);
        var actions=new StackPanel { Orientation=Orientation.Horizontal }; prev=ActionButton("⏮",delegate { Control(-1); }); play=ActionButton("▶",delegate { Control(0); }); next=ActionButton("⏭",delegate { Control(1); }); actions.Children.Add(prev); actions.Children.Add(play); actions.Children.Add(next); body.Children.Add(actions);
        weather=Label("",13,muted); weather.Margin=new Thickness(0,14,0,0); if(p.Weather) body.Children.Add(weather);
        UpdateClock(); UpdateButtons();
    }
    async void Control(int command) {
        var s=session; if(s==null) return;
        try { if(command<0) await s.TrySkipPreviousAsync(); else if(command>0) await s.TrySkipNextAsync(); else await s.TryTogglePlayPauseAsync(); } catch(Exception) { }
    }
    void UpdateButtons() {
        prev.IsEnabled=next.IsEnabled=play.IsEnabled=false;
        if(session==null) return;
        try { var info=session.GetPlaybackInfo(); var c=info.Controls;
            prev.IsEnabled=c.IsPreviousEnabled; next.IsEnabled=c.IsNextEnabled; play.IsEnabled=c.IsPlayPauseToggleEnabled;
            play.Content=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing?"Ⅱ":"▶";
        } catch(Exception) { }
    }
    async Task Connect() {
        try { manager=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            manager.CurrentSessionChanged+=(s,e)=>Dispatcher.BeginInvoke(new Action(Bind)); Bind();
        } catch(Exception) { title.Text="Медиасессии недоступны"; }
    }
    void Bind() {
        if(session!=null) { session.MediaPropertiesChanged-=Metadata; session.PlaybackInfoChanged-=Playback; }
        session=manager.GetCurrentSession();
        if(session!=null) { session.MediaPropertiesChanged+=Metadata; session.PlaybackInfoChanged+=Playback; }
        RefreshTrack(); UpdateButtons();
    }
    void Metadata(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) { Dispatcher.BeginInvoke(new Action(RefreshTrack)); }
    void Playback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) { Dispatcher.BeginInvoke(new Action(UpdateButtons)); }
    async void RefreshTrack() {
        int id=++revision; var s=session;
        status="Ожидаю плеер"; performer="Включите музыку на компьютере"; art=null; ShowTrack();
        if(s==null) return;
        try { var m=await s.TryGetMediaPropertiesAsync(); if(id!=revision) return;
            status=String.IsNullOrWhiteSpace(m.Title)?"Без названия":m.Title; performer=m.Artist; ShowTrack();
            if(m.Thumbnail==null) return;
            using(var stream=await m.Thumbnail.OpenReadAsync()) using(var input=stream.AsStreamForRead()) {
                var bmp=new BitmapImage(); bmp.BeginInit(); bmp.CacheOption=BitmapCacheOption.OnLoad; bmp.DecodePixelWidth=128; bmp.StreamSource=input; bmp.EndInit(); bmp.Freeze();
                if(id==revision) { art=bmp; ShowTrack(); }
            }
        } catch(Exception) { }
    }
    void ShowTrack() { title.Text=status; artist.Text=performer; cover.Source=art; cover.Visibility=art==null?Visibility.Collapsed:Visibility.Visible; }
    void UpdateClock() {
        var now=DateTime.Now;
        if(p.Clock) { clock.Text=now.ToString("HH:mm"); date.Text=now.ToString("dddd, d MMMM",new CultureInfo("ru-RU")); }
        weather.Text=p.City.Length==0?"Погода · выберите город":p.City+"  ·  "+(p.Forecast.Length==0?"ожидание данных":p.Forecast+"  ·  "+p.Updated.ToLocalTime().ToString("dd.MM HH:mm"));
    }
    DateTime retry;
    void Tick() {
        minute.Stop(); UpdateClock(); if(IsVisible && p.Weather && p.City.Length>0 && DateTime.UtcNow>=retry && (DateTime.UtcNow-p.Updated).TotalMinutes>=30) FetchWeather();
        minute.Interval=TimeSpan.FromMilliseconds(60010-DateTime.Now.TimeOfDay.TotalMilliseconds%60000); minute.Start();
    }
    async void FetchWeather() {
        if(fetching) return; fetching=true; int id=locationRequest;
        try { string url=String.Format(CultureInfo.InvariantCulture,"https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m",p.Latitude,p.Longitude);
            var data=json.DeserializeObject(await http.GetStringAsync(url)) as Dictionary<string,object>;
            var current=(Dictionary<string,object>)data["current"]; if(id!=locationRequest) return;
            p.Forecast=current["temperature_2m"]+" °C"; p.Updated=DateTime.UtcNow; Save(); UpdateClock();
        } catch(Exception) { retry=DateTime.UtcNow.AddMinutes(5); if(id==locationRequest && p.Forecast.Length==0) weather.Text=p.City+" · нет связи"; } finally { fetching=false; }
    }
    Window editor;
    void Settings() {
        if(editor!=null) { editor.Activate(); return; }
        var w=new Window { Title="Настройки DeskLayers",Width=350,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen };
        editor=w; w.Closed+=delegate { editor=null; }; var box=new StackPanel { Margin=new Thickness(20) }; w.Content=box;
        box.Children.Add(Label("Оформление",20,Brushes.Black)); var themes=new ComboBox { ItemsSource=new[]{"Midnight","Orchid","Paper"}, SelectedItem=p.Theme }; box.Children.Add(themes);
        box.Children.Add(Label("Акцент · #RRGGBB или пусто",13,Brushes.Black)); var accent=new TextBox { Text=p.Accent }; box.Children.Add(accent);
        box.Children.Add(Label("Масштаб",13,Brushes.Black)); var scale=new Slider { Minimum=.75,Maximum=1.5,Value=p.Scale,TickFrequency=.05,IsSnapToTickEnabled=true }; box.Children.Add(scale);
        var time=new CheckBox { Content="Часы и дата",IsChecked=p.Clock }; var meteo=new CheckBox { Content="Погода",IsChecked=p.Weather }; box.Children.Add(time); box.Children.Add(meteo);
        box.Children.Add(Label("Город · данные Open-Meteo",13,Brushes.Black)); var city=new TextBox { Text=p.City }; box.Children.Add(city);
        var message=Label("",13,Brushes.DarkRed); box.Children.Add(message);
        var apply=new Button { Content="Сохранить",Margin=new Thickness(0,8,0,0) }; box.Children.Add(apply);
        apply.Click+=async delegate {
            var hex=accent.Text.Trim(); if(hex.Length>0 && !System.Text.RegularExpressions.Regex.IsMatch(hex,"^#[0-9a-fA-F]{6}$")) { message.Text="Пример цвета: #82DFE1"; return; }
            string name=city.Text.Trim(); double lat=p.Latitude,lon=p.Longitude;
            apply.IsEnabled=false;
            try { if(meteo.IsChecked==true && name.Length>0 && name!=p.City) {
                var data=(Dictionary<string,object>)json.DeserializeObject(await http.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?count=1&language=ru&name="+Uri.EscapeDataString(name)));
                if(!data.ContainsKey("results")) { message.Text="Город не найден"; return; }
                var hit=(Dictionary<string,object>)((object[])data["results"])[0]; lat=Convert.ToDouble(hit["latitude"]); lon=Convert.ToDouble(hit["longitude"]); name=(string)hit["name"];
            } else if(meteo.IsChecked!=true) name=p.City;
            if(editor!=w) return;
            if(name!=p.City || lat!=p.Latitude || lon!=p.Longitude) { locationRequest++; p.Updated=DateTime.MinValue; p.Forecast=""; retry=DateTime.MinValue; }
            p.City=name; p.Latitude=lat; p.Longitude=lon; p.Theme=(string)themes.SelectedItem; p.Scale=scale.Value; p.Clock=time.IsChecked==true; p.Weather=meteo.IsChecked==true; p.Accent=hex;
            Render(); Save(); Tick(); w.Close();
            } catch(Exception) { message.Text="Не удалось найти город. Проверьте сеть."; } finally { apply.IsEnabled=true; }
        }; w.Show();
    }
    [STAThread] public static void Main() {
        using(var mutex=new System.Threading.Mutex(false,"Local\\DeskLayers.Widget")) {
            if(!mutex.WaitOne(0)) return;
            new Application { ShutdownMode=ShutdownMode.OnMainWindowClose }.Run(new Desk());
        }
    }
}
