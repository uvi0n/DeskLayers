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

public class Placement { public double X,Y, Width, Height; public string MediaPath="",Fit="Заполнить",Ratio="16:9"; public bool TrackBar=true; public bool Visible,Locked; public string Theme; public double Scale; public bool Art=true, Title=true, Artist=true, Player=true, Time=true, Controls=true, Volume=true; }
public class Profile {
    public Dictionary<string,Placement> Layout = new Dictionary<string,Placement>();
    public string Theme = "Midnight", Accent = "", City = "", Zone = "";
    public double X = 50, Y = 60, Scale = 1, Latitude, Longitude;
    public Dictionary<string,string> ThemeAccents=new Dictionary<string,string>(); public bool AutoUpdate=true, HideSwitcher=true, StayDesktop=true, MonthGrid=true, Monday=true, Weekends=true; public string ImageFile="",GifFile=""; public Dictionary<string,string> Titles=new Dictionary<string,string>(); public Dictionary<string,string[]> Blocks=new Dictionary<string,string[]>();
    public bool Clock = true, Weather = true;
    public string Forecast = "";
    public DateTime Updated;
}

public partial class Desk : Window {
    static readonly string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskLayers");
    static readonly string file = Path.Combine(folder, "profile.json");
    static readonly JavaScriptSerializer json = new JavaScriptSerializer();
    static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
    Profile p;

    readonly DispatcherTimer minute = new DispatcherTimer();
    readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
    GlobalSystemMediaTransportControlsSessionManager manager;
    GlobalSystemMediaTransportControlsSession session;
    TextBlock title, artist, clock, date, weather;
    Image cover;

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
        var b = new Button { Template=buttonSkin, Content=name, Padding=new Thickness(10,4,10,4), Margin=new Thickness(0,2,5,2), Background=ColorBrush("#263145"), Foreground=Brushes.White, BorderThickness=new Thickness(0), Cursor=Cursors.Hand };
        b.Click += delegate { action(); }; return b;
    }
    static Profile Read() {
        foreach(string path in new[]{file,file+".bak"})try{var loaded=json.Deserialize<Profile>(File.ReadAllText(path));if(loaded!=null)return loaded;}catch(IOException){}catch(ArgumentException){}catch(InvalidOperationException){}
        return new Profile();
    }
    void Save() {

        try { Directory.CreateDirectory(folder); File.WriteAllText(file+".tmp",json.Serialize(p)); if(File.Exists(file)) File.Replace(file+".tmp",file,file+".bak"); else File.Move(file+".tmp",file); }
        catch(IOException) { }
    }
    async Task Connect() {
        try { manager=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            manager.CurrentSessionChanged+=(s,e)=>Dispatcher.BeginInvoke(new Action(Bind)); Bind();
        } catch(Exception) { title.Text="Медиасессии недоступны"; }
    }
    void Bind() {
        if(session!=null) { session.PlaybackInfoChanged-=PlaybackChanged; session.TimelinePropertiesChanged-=TimelineChanged; session.MediaPropertiesChanged-=Metadata;  }
        session=manager.GetCurrentSession();
        if(session!=null) { session.PlaybackInfoChanged+=PlaybackChanged; session.TimelinePropertiesChanged+=TimelineChanged; session.MediaPropertiesChanged+=Metadata;  }
        RefreshTrack(); UpdatePlayer();
    }
    void Metadata(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) { Dispatcher.BeginInvoke(new Action(RefreshTrack)); }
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
    void ShowTrack() { title.Text=status; artist.Text=performer; cover.Source=art; cover.Visibility=art==null || !p.Layout["music"].Art?Visibility.Collapsed:Visibility.Visible; }
    void UpdateClock() {
        var now=DateTime.Now;
        if(clock!=null) { clock.Text=now.ToString("HH:mm"); calendar.Text=now.ToString("dd MMMM",new CultureInfo("ru-RU")); date.Text=now.ToString("dddd, d MMMM",new CultureInfo("ru-RU")); }
        weather.Text=p.City.Length==0?"Погода · выберите город":p.City+"  ·  "+(p.Forecast.Length==0?"ожидание данных":p.Forecast+"  ·  "+p.Updated.ToLocalTime().ToString("dd.MM HH:mm"))+(String.IsNullOrEmpty(p.Zone)?"":"\n"+p.Zone);
    }
    DateTime retry;
    void Tick() {
        minute.Stop(); UpdateClock(); UpdateExtras(); if(p.Layout["weather"].Visible && p.City.Length>0 && DateTime.UtcNow>=retry && (DateTime.UtcNow-p.Updated).TotalMinutes>=30) FetchWeather();
        minute.Interval=TimeSpan.FromMilliseconds(60010-DateTime.Now.TimeOfDay.TotalMilliseconds%60000); if(p.Layout.Any(pair=>tiles.ContainsKey(pair.Key) && pair.Key!="music" && !IsNote(pair.Key) && pair.Value.Visible)) minute.Start();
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
        if(editor!=null) { Activate(); return; }
        var w=new Window { Title="Настройки DeskLayers",Width=350,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterScreen };
        editor=w; w.Closed+=delegate { editor=null; }; var box=new StackPanel { Margin=new Thickness(20) }; w.Content=box;
        box.Children.Add(Label("Оформление",20,Brushes.Black)); var themes=new ComboBox { ItemsSource=palettes, SelectedItem=p.Theme }; box.Children.Add(themes);
        box.Children.Add(Label("Акцент · #RRGGBB или пусто",13,Brushes.Black)); var accent=new TextBox { Text=p.Accent }; box.Children.Add(accent);themes.SelectionChanged+=(sender,args)=>{string custom;accent.Text=p.ThemeAccents.TryGetValue((string)themes.SelectedItem,out custom)?custom:"";};
        box.Children.Add(Label("Масштаб",13,Brushes.Black)); var scale=new Slider { Minimum=.75,Maximum=1.5,Value=p.Scale,TickFrequency=.05,IsSnapToTickEnabled=true }; box.Children.Add(scale);
        var startup=new CheckBox { Content="Запускать виджеты при входе в Windows (рекомендуется)", IsChecked=StartupEnabled(), Margin=new Thickness(0,10,0,8) }; box.Children.Add(startup);
        var updates=Option(box,"Автоматически устанавливать обновления (рекомендуется)",p.AutoUpdate);
        box.Children.Add(Label("Город · данные Open-Meteo",13,Brushes.Black)); var city=new TextBox { Text=p.City }; box.Children.Add(city); var selectedCity=CitySearch(w,box,city);
        var sw=Option(box,"Скрывать виджеты в Alt+Tab",p.HideSwitcher);var desk=Option(box,"Оставлять виджеты на рабочем столе при Win+D",p.StayDesktop);
        AddWheel(box,accent); ThemeCards(box,themes);var message=Label("",13,Brushes.DarkRed); box.Children.Add(message);
        var apply=ActionButton("Сохранить",delegate {}); box.Children.Add(apply);
        apply.Click+=async delegate {
            var hex=accent.Text.Trim(); if(hex.Length>0 && !System.Text.RegularExpressions.Regex.IsMatch(hex,"^#[0-9a-fA-F]{6}$")) { message.Text="Пример цвета: #82DFE1"; return; }
            string name=city.Text.Trim(); double lat=p.Latitude,lon=p.Longitude;
            apply.IsEnabled=false;
            try { var hit=selectedCity();
            if(hit!=null){lat=hit.latitude;lon=hit.longitude;name=hit.name;}
            else if(name.Length>0 && name!=p.City){message.Text="Выберите город из списка подсказок.";return;}
            if(editor!=w) return;
            if(name!=p.City || lat!=p.Latitude || lon!=p.Longitude) { locationRequest++; p.Updated=DateTime.MinValue; p.Forecast=""; retry=DateTime.MinValue; }
            if(hit!=null)p.Zone=hit.timezone;else if(name.Length==0)p.Zone=""; p.HideSwitcher=sw.IsChecked==true;p.StayDesktop=desk.IsChecked==true;SyncDesktop();foreach(var tile in tiles.Values)SwitchStyle(tile);p.City=name; p.Latitude=lat; p.Longitude=lon; p.Theme=(string)themes.SelectedItem; p.Scale=scale.Value; SetStartup(startup.IsChecked==true); p.Accent=hex;p.ThemeAccents[p.Theme]=hex; p.AutoUpdate=updates.IsChecked==true; ConfigureUpdates();
            ApplyTheme(); Save(); Tick(); w.Close();
            } catch(Exception) { message.Text="Не удалось сохранить. Проверьте город и доступ."; } finally { apply.IsEnabled=true; }
        }; Overlay(w);
    }
}
