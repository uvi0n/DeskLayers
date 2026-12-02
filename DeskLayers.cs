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

public class Placement { public WidgetLook Look=new WidgetLook(); public Placement Draft(){var copy=(Placement)MemberwiseClone();copy.Look=Look==null?new WidgetLook():Look.Copy();return copy;} public bool StudioMusicArt=true,StudioMusicGlow=true,StudioLyrics=false,StudioAutoLyrics=false; public double StudioMusicLight=.72; public string Material; public double MaterialOpacity=.8, MaterialRadius=16; public double X,Y, Width, Height; public string MediaPath="",Fit="Заполнить",Ratio="16:9"; public bool TrackBar=true; public bool Visible,Locked; public string Theme; public double Scale; public bool Art=true, Title=true, Artist=true, Player=true, Time=true, Controls=true, Volume=true; }
public class Profile {
    public Dictionary<string,Placement> Layout = new Dictionary<string,Placement>();
    public string Theme = "Midnight", Accent = "", City = "", Zone = "";
    public double X = 50, Y = 60, Scale = 1, Latitude, Longitude;
    public Dictionary<string,string> ThemeAccents=new Dictionary<string,string>(); public bool AutoUpdate=true, HideSwitcher=true, StayDesktop=true, MonthGrid=true, Monday=true, Weekends=true; public string ImageFile="",GifFile=""; public Dictionary<string,string> Titles=new Dictionary<string,string>(); public Dictionary<string,string[]> Blocks=new Dictionary<string,string[]>();
    public bool Clock = true, Weather = true;
    public string Forecast = "";
    public Dictionary<string,string> StudioLyricsFiles=new Dictionary<string,string>();
    public List<string> RecentAccents=new List<string>();
    public bool StudioMotion=true, StudioNeutralLayout=false, StudioWelcomePending=false;
    public Dictionary<string,Dictionary<string,StudioCoordinate>> LayoutPresets = new Dictionary<string,Dictionary<string,StudioCoordinate>>(); public Dictionary<string,StudioBlock[]> StudioBlocks = new Dictionary<string,StudioBlock[]>();
    public DateTime Updated;
}

public partial class Desk : Window {
    static string folder {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),IsDesignPreview?"DeskLayers-Redesign-Preview":"DeskLayers");}}
    static string file {get{return Path.Combine(folder,"profile.json");}}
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
        if(IsDesignSelfTest)return new Profile{AutoUpdate=false};
        return ReadProfile(file);
    }
    static Profile ReadProfile(string profilePath){
        bool hasProfile=File.Exists(profilePath)||File.Exists(profilePath+".bak");
        foreach(string path in new[]{profilePath,profilePath+".bak"})try{var loaded=json.Deserialize<Profile>(File.ReadAllText(path));if(loaded!=null)return loaded;}catch(IOException){}catch(ArgumentException){}catch(InvalidOperationException){}
        return new Profile{StudioWelcomePending=!hasProfile};
    }
    void Save() {
        if(IsDesignSelfTest)return;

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
        int id=++revision; var s=session;studioTrackHasMetadata=false;studioTrackAlbum="";
        status="Ожидаю плеер"; performer="Включите музыку на компьютере"; art=null; ShowTrack();
        if(s==null) return;
        try { var m=await s.TryGetMediaPropertiesAsync(); if(id!=revision) return;
            status=String.IsNullOrWhiteSpace(m.Title)?"Без названия":m.Title; performer=m.Artist;studioTrackAlbum=m.AlbumTitle;studioTrackHasMetadata=!String.IsNullOrWhiteSpace(m.Title)&&!String.IsNullOrWhiteSpace(m.Artist); ShowTrack();
            if(m.Thumbnail==null) return;
            using(var stream=await m.Thumbnail.OpenReadAsync()) using(var input=stream.AsStreamForRead()) {
                var bmp=new BitmapImage(); bmp.BeginInit(); bmp.CacheOption=BitmapCacheOption.OnLoad; bmp.DecodePixelWidth=128; bmp.StreamSource=input; bmp.EndInit(); bmp.Freeze();
                if(id==revision) { art=bmp; ShowTrack(); }
            }
        } catch(Exception) { }
    }
    void ShowTrack() { title.Text=status; artist.Text=performer; cover.Source=art; cover.Visibility=art==null || !p.Layout["music"].Art?Visibility.Collapsed:Visibility.Visible;RefreshMusicScenery();RenderStudioLyrics(position.TotalSeconds);CheckAutoLyrics(); }
    void UpdateClock() {
        var now=DateTime.Now;
        if(clock!=null&&clockDay!=null&&date!=null&&calendar!=null){
            clock.Text=now.ToString("HH:mm");clockDay.Text=now.ToString("dddd",widgetRussian);
            date.Text=now.ToString("d MMMM",widgetRussian);calendar.Text=now.ToString("dd MMMM",widgetRussian);
        }
        UpdateWeatherFields();
    }
    DateTime retry;
    void Tick() {
        minute.Stop(); if(studioFocus)return; UpdateClock(); UpdateExtras(); if(p.Layout["weather"].Visible && p.City.Length>0 && DateTime.UtcNow>=retry && (DateTime.UtcNow-p.Updated).TotalMinutes>=30) FetchWeather();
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
    void OpenDeskLink(string url){
        if(IsDesignSelfTest)return;
        try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url){UseShellExecute=true});}
        catch(Exception){MessageBox.Show(this,"Не удалось открыть браузер.","DeskLayers");}
    }
    Window editor;
    void Settings(){
        if(editor!=null){Activate();return;}
        var w=new Window{Title="Настройки DeskLayers"};editor=w;w.Closed+=(s,e)=>editor=null;
        var appearance=new StackPanel();var motion=new StackPanel();var desktop=new StackPanel();var weatherPanel=new StackPanel();var advanced=new StackPanel();
        appearance.Children.Add(StudioTitle("Оформление приложения",21));
        var intro=Label("Виджеты наследуют эту тему, если у них не выбрано своё оформление.",13,StudioMuted);intro.TextWrapping=TextWrapping.Wrap;appearance.Children.Add(intro);
        var themes=new ComboBox{ItemsSource=appPalettes.Select(v=>v.Id).ToArray(),SelectedItem=Palette(p.Theme).Id,Visibility=Visibility.Collapsed};appearance.Children.Add(themes);
        var samplesRow=new WrapPanel{Margin=new Thickness(0,8,0,14)};appearance.Children.Add(samplesRow);
        foreach(var item in appPalettes){
            string value=item.Id;var content=new StackPanel{Width=126};content.Children.Add(ThemeSample(item));
            var label=Label(item.Name,13,StudioText);label.Margin=new Thickness(0,5,0,0);content.Children.Add(label);
            var b=StudioButton("",()=>themes.SelectedItem=value);b.Content=content;b.Margin=new Thickness(0,0,7,5);b.Padding=new Thickness(7);b.Tag=value;b.ToolTip=item.Name;
            System.Windows.Automation.AutomationProperties.SetName(b,item.Name);samplesRow.Children.Add(b);
        }
        Action marks=()=>{foreach(var b in samplesRow.Children.OfType<Button>()){
            bool selected=Equals(b.Tag,themes.SelectedItem);b.Background=selected?StudioSelected:StudioPanel;
            var caption=(TextBlock)((StackPanel)b.Content).Children[1];caption.Text=Palette((string)b.Tag).Name+(selected?"  ✓":"");
            caption.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
        }};
        themes.SelectionChanged+=(s,e)=>marks();marks();
        appearance.Children.Add(StudioTitle("Цвет акцента",17));var swatches=new WrapPanel();appearance.Children.Add(swatches);
        var accent=new TextBox{Text=p.Accent};foreach(string hexColor in new[]{"#9CE7C1","#9CB5DB","#BCA7E4","#E5A6A7","#DFC5A1","#9FAAB8"}){
            string value=hexColor;var b=StudioButton("   ",()=>accent.Text=value);b.Background=ColorBrush(value);b.ToolTip=value;swatches.Children.Add(b);}
        var colorDetails=new StackPanel();colorDetails.Children.Add(Label("Свой цвет · #RRGGBB",13,StudioMuted));colorDetails.Children.Add(accent);AddWheel(colorDetails,accent);
        var customColor=new Expander{Header="Свой цвет",Foreground=StudioMuted,Content=colorDetails,Margin=new Thickness(0,4,0,12)};
        appearance.Children.Add(customColor);customColor.Expanded+=(sender,args)=>{if(!IsDesignSelfTest)Dispatcher.BeginInvoke(new Action(()=>colorDetails.BringIntoView()),System.Windows.Threading.DispatcherPriority.Loaded);};
        themes.SelectionChanged+=(sender,args)=>{string custom;accent.Text=p.ThemeAccents.TryGetValue((string)themes.SelectedItem,out custom)?custom:"";};
        motion.Children.Add(StudioTitle("Плавные переходы",21));motion.Children.Add(Label("Мягкое появление страниц и панели настройки.",13,StudioMuted));
        var transitions=Option(motion,"Анимировать переходы",p.StudioMotion);
        desktop.Children.Add(StudioTitle("Рабочий стол",21));
        var sw=Option(desktop,"Скрывать виджеты в Alt+Tab",p.HideSwitcher);var desk=Option(desktop,"Оставлять виджеты при Win+D",p.StayDesktop);
        weatherPanel.Children.Add(StudioTitle("Город · Open-Meteo",21));var city=new TextBox{Text=p.City};weatherPanel.Children.Add(city);var selectedCity=CitySearch(w,weatherPanel,city);
        advanced.Children.Add(StudioTitle("Запуск и обновления",21));
        advanced.Children.Add(StudioButton("Быстрый старт",()=>{w.Close();ShowWelcome(false);}));
        advanced.Children.Add(StudioButton("Репозиторий DeskLayers на GitHub",()=>OpenDeskLink("https://github.com/uvi0n/DeskLayers")));
        advanced.Children.Add(StudioButton("Скачать DeskLayers.exe вручную",()=>OpenDeskLink("https://github.com/uvi0n/DeskLayers/raw/refs/heads/main/DeskLayers.exe")));
        var startup=Option(advanced,"Запускать при входе в Windows",StartupEnabled());var updates=Option(advanced,"Автоматически устанавливать обновления",p.AutoUpdate);
        if(IsDesignPreview){startup.IsEnabled=false;updates.IsEnabled=false;advanced.Children.Add(Label("В тестовом режиме эти параметры не меняются.",13,StudioMuted));}
        var message=Label("",13,StudioMuted);
        var apply=StudioButton("Сохранить",delegate{
            message.Foreground=StudioError;var hex=accent.Text.Trim();if(hex.Length>0&&!System.Text.RegularExpressions.Regex.IsMatch(hex,"^#[0-9a-fA-F]{6}$")){message.Text="Пример цвета: #9CE7C1";return;}
            string name=city.Text.Trim();double lat=p.Latitude,lon=p.Longitude;var hit=selectedCity();
            if(hit!=null){lat=hit.latitude;lon=hit.longitude;name=hit.name;}
            else if(name.Length>0&&name!=p.City){message.Text="Выберите город из подсказок.";return;}
            try{
                if(!IsDesignPreview&&StartupEnabled()!=(startup.IsChecked==true))SetStartup(startup.IsChecked==true);
                if(name!=p.City||lat!=p.Latitude||lon!=p.Longitude){locationRequest++;p.Updated=DateTime.MinValue;p.Forecast="";retry=DateTime.MinValue;}
                if(hit!=null)p.Zone=hit.timezone;else if(name.Length==0)p.Zone="";
                p.HideSwitcher=sw.IsChecked==true;p.StayDesktop=desk.IsChecked==true;p.StudioMotion=transitions.IsChecked==true;
                p.City=name;p.Latitude=lat;p.Longitude=lon;p.Theme=(string)themes.SelectedItem??"Midnight";p.Accent=hex;p.ThemeAccents[p.Theme]=hex;if(ValidAccent(hex))RememberAccent(hex);p.AutoUpdate=updates.IsChecked==true;
                SyncDesktop();foreach(var tile in tiles.Values)SwitchStyle(tile);ConfigureUpdates();ApplyTheme();Save();Tick();message.Foreground=StudioGood;message.Text="Сохранено";
            }catch(Exception){message.Text="Не удалось сохранить настройки.";}
        },true);
        StudioSettings(w,appearance,motion,desktop,weatherPanel,advanced,apply,message);
    }
}
