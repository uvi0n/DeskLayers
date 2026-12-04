using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

public partial class Desk {
    void RegisterSlot12Daily(Dictionary<string,Slot12Card> cards){
        AddSlot12Daily(cards,"s12-countdown","До даты","Countdown","◷","До важной даты","Time until an important date",280,144,
            (h,p,d)=>DailyCountdown(h,p,d),(h,p,r)=>DailyCountdownOptions(h,p,r));
        AddSlot12Daily(cards,"s12-worldclock","Мировые часы","World clocks","◎","Города и тихие часы","Cities and quiet hours",304,214,
            (h,p,d)=>DailyWorld(h,p,d),(h,p,r)=>DailyWorldOptions(h,p,r));
        AddSlot12Daily(cards,"s12-habits","Привычки","Habits","✓","Календарь отметок","A calendar of check-ins",302,262,
            (h,p,d)=>DailyHabits(h,p,d),(h,p,r)=>DailyHabitsOptions(h,p,r));
        AddSlot12Daily(cards,"s12-snippets","Закреплённые заметки","Pinned snippets","▤","Тексты для копирования","Reusable text to copy",292,194,
            (h,p,d)=>DailySnippets(h,p,d),(h,p,r)=>DailySnippetsOptions(h,p,r));
        AddSlot12Daily(cards,"s12-quickactions","Быстрые действия","Quick actions","↗","Открыть папку, файл или ссылку","Open a folder, file or link",292,194,
            (h,p,d)=>DailyQuickActions(h,p,d),(h,p,r)=>DailyQuickOptions(h,p,r));
        AddSlot12Daily(cards,"s12-sunmoon","Солнце и Луна","Sun and Moon","◐","Рассвет, закат и фаза Луны","Sunrise, sunset and moon phase",302,195,
            (h,p,d)=>DailySunMoon(h,p,d),(h,p,r)=>DailySunOptions(h,p,r));
    }

    void AddSlot12Daily(Dictionary<string,Slot12Card> cards,string id,string ru,string en,string icon,string descRu,string descEn,
        double width,double height,Action<StackPanel,Placement,bool> render,Action<StackPanel,Placement,Action> options){
        cards[id]=new Slot12Card{Id=id,Ru=ru,En=en,Icon=icon,DescriptionRu=descRu,DescriptionEn=descEn,Width=width,Height=height,
            Build=(host,pos)=>{
                var panel=new StackPanel();host.Children.Add(panel);render(panel,pos,false);
            },Preview=pos=>{var panel=new StackPanel();render(panel,pos,true);return panel;},Options=options};
    }

    static string DailyValue(Placement p,string key,string def=""){
        string value;
        return p.Extra!=null&&p.Extra.Values!=null&&p.Extra.Values.TryGetValue(key,out value)&&value!=null?value:def;
    }
    static string DailyText(string text,int limit){
        if(String.IsNullOrWhiteSpace(text))return "";
        return new String(text.Trim().Where(c=>!Char.IsControl(c)&&Char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(limit).ToArray()).Trim();
    }
    static string[] DailyLines(string raw,int limit){
        return (raw??"").Replace("\r","").Split('\n').Where(x=>!String.IsNullOrWhiteSpace(x)).Take(limit).ToArray();
    }
    Brush DailyInk(Placement p,string role="text"){return WidgetBrush(p,role,ThemeWidgetInk(p));}
    Brush DailyAccent(Placement p,string role="accent"){return WidgetBrush(p,role,ThemeWidgetAccent(p));}
    void DailyHeading(StackPanel panel,string title,Placement p){
        var label=StudioTitle(title,15);label.Foreground=DailyInk(p,"heading");panel.Children.Add(MarkWidgetMoveRole(label,"widget-heading"));
    }
    TextBlock DailyCaption(StackPanel panel,string title,Placement p){
        var label=Label(title,11,DailyInk(p));label.Opacity=.70;label.TextWrapping=TextWrapping.Wrap;panel.Children.Add(MarkWidgetMoveRole(label,"widget-caption"));return label;
    }
    TextBlock DailyMetric(StackPanel panel,string text,int size,Placement p){
        var label=StudioTitle(text,size);label.Foreground=DailyAccent(p);panel.Children.Add(MarkWidgetMoveRole(label,"widget-metric"));return label;
    }
    void DailyTime(StackPanel panel,Placement p,bool demo,TimeSpan interval,Action draw){
        if(demo||IsDesignPreview||IsDesignSelfTest){draw();return;}
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=interval};
        Action sync=()=>{
            if(quitting||fullscreenPaused||!p.Visible||!panel.IsVisible){timer.Stop();return;}
            draw();if(!timer.IsEnabled)timer.Start();
        };
        timer.Tick+=(sender,args)=>{
            if(quitting||fullscreenPaused||!p.Visible||!panel.IsVisible){timer.Stop();return;}
            draw();
        };
        bool wired=false;
        panel.Loaded+=(sender,args)=>{if(!wired){FullscreenActivityChanged+=sync;wired=true;}sync();};
        panel.Unloaded+=(sender,args)=>{timer.Stop();if(wired){FullscreenActivityChanged-=sync;wired=false;}};
        panel.IsVisibleChanged+=(sender,args)=>sync();
        draw();
    }
    void DailyField(StackPanel host,Placement draft,string key,string title,string hint,string def,int cap,bool multi,Action redraw){
        host.Children.Add(StudioTitle(title,14));
        var input=new TextBox{Text=DailyValue(draft,key,def),MaxLength=cap,MinHeight=29,Margin=new Thickness(0,5,0,5),
            AcceptsReturn=multi,TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,
            VerticalScrollBarVisibility=multi?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled};
        if(multi)input.Height=94;
        AutomationProperties.SetName(input,title);
        input.TextChanged+=(sender,args)=>{
            if(draft.Extra.Values==null)draft.Extra.Values=new Dictionary<string,string>();
            draft.Extra.Values[key]=input.Text;if(redraw!=null)redraw();
        };
        host.Children.Add(input);
        if(hint.Length>0){var tip=Label(hint,11,StudioMuted);tip.TextWrapping=TextWrapping.Wrap;host.Children.Add(tip);}
    }

    static bool DailyDeadline(string text,out DateTimeOffset bound){
        bound=default(DateTimeOffset);
        DateTime local;
        if(!DateTime.TryParseExact(text,new[]{"yyyy-MM-dd HH:mm","yyyy-MM-dd"},CultureInfo.InvariantCulture,DateTimeStyles.None,out local)
            ||local.Year<1900||local.Year>2200||TimeZoneInfo.Local.IsInvalidTime(local))return false;
        bound=new DateTimeOffset(local,TimeZoneInfo.Local.GetUtcOffset(local));
        return true;
    }
    void DailyCountdown(StackPanel host,Placement p,bool demo){
        DailyHeading(host,L("До даты","Countdown"),p);var metric=DailyMetric(host,"",26,p);var caption=DailyCaption(host,"",p);
        DailyTime(host,p,demo,TimeSpan.FromSeconds(15),()=>{
            var title=DailyText(DailyValue(p,"label"),60);
            DateTimeOffset date;var now=demo?new DateTimeOffset(2026,1,16,10,5,0,TimeSpan.Zero):DateTimeOffset.Now;
            if(!DailyDeadline(DailyValue(p,"at"),out date)){
                if(demo)date=now.AddDays(12).AddHours(7).AddMinutes(19);
                else{metric.Text="—";caption.Text=L("Выбери дату в настройках","Choose a date in settings");return;}
            }
            var left=date-now;
            metric.Text=left<=TimeSpan.Zero?L("Дата наступила","Date reached"):left.Days.ToString(UiCulture)+L(" д ","d ")+
                left.Hours.ToString("00",UiCulture)+":"+left.Minutes.ToString("00",UiCulture);
            caption.Text=(title.Length>0?title+" · ":"")+date.ToString("dd MMM yyyy, HH:mm",UiCulture);
        });
    }
    void DailyCountdownOptions(StackPanel h,Placement p,Action r){
        DailyField(h,p,"label",L("Название","Name"),"", "",60,false,r);
        DailyField(h,p,"at",L("Дата и время","Date and time"),L("Местное время, например 2027-01-21 19:00.","Local time, for example 2027-01-21 19:00."),"",30,false,r);
    }

    sealed class DailyCity {public string Name,Key;public TimeZoneInfo Zone;}
    static TimeZoneInfo DailyZone(string key){
        if(String.Equals(key,"UTC",StringComparison.OrdinalIgnoreCase))return TimeZoneInfo.Utc;
        if(String.Equals(key,"local",StringComparison.OrdinalIgnoreCase))return TimeZoneInfo.Local;
        try{return TimeZoneInfo.FindSystemTimeZoneById(key);}catch(TimeZoneNotFoundException){return null;}catch(InvalidTimeZoneException){return null;}
    }
    static DailyCity[] DailyCities(string value){
        var result=new List<DailyCity>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in DailyLines(value,16)){
            var split=line.Split(new[]{'|'},2);var name=DailyText(split[0],26);
            var key=split.Length==2?DailyText(split[1],64):"";
            if(name.Length==0||key.Length==0||!seen.Add(name))continue;
            var zone=DailyZone(key);if(zone==null)continue;
            result.Add(new DailyCity{Name=name,Key=key,Zone=zone});if(result.Count==5)break;
        }
        return result.ToArray();
    }
    static bool DailyQuiet(int hour,int start,int end){return start!=end&&(start<end?hour>=start&&hour<end:hour>=start||hour<end);}
    static int DailyHour(string value,int backup){int n;return Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out n)&&n>=0&&n<=23?n:backup;}
    string DailyDefaultCities(){return L("Местное время","Local")+"|local\n"+L("Лондон","London")+"|GMT Standard Time\n"+L("Хельсинки","Helsinki")+"|FLE Standard Time\n"+L("Токио","Tokyo")+"|Tokyo Standard Time";}
    void DailyWorld(StackPanel host,Placement p,bool demo){
        DailyHeading(host,L("Мировые часы","World clocks"),p);
        var rows=new StackPanel();host.Children.Add(rows);
        DailyTime(host,p,demo,TimeSpan.FromSeconds(30),()=>{
            rows.Children.Clear();var cities=DailyCities(DailyValue(p,"cities",DailyDefaultCities()));
            var now=demo?new DateTimeOffset(2026,1,16,19,45,0,TimeSpan.Zero):DateTimeOffset.UtcNow;
            int start=DailyHour(DailyValue(p,"quiet-start"),22),end=DailyHour(DailyValue(p,"quiet-end"),7);
            foreach(var city in cities){
                var local=TimeZoneInfo.ConvertTime(now,city.Zone);
                int slot=rows.Children.Count;
                var row=new DockPanel();rows.Children.Add(row);
                var value=StudioTitle(local.ToString("HH:mm",UiCulture),14);
                var quiet=DailyQuiet(local.Hour,start,end);value.Foreground=quiet?DailyInk(p):DailyAccent(p);
                DockPanel.SetDock(value,Dock.Right);row.Children.Add(MarkWidgetMoveRole(value,IndexedMoveRole("widget-value-",slot)));
                var caption=Label(city.Name+(quiet?L(" · Тихие часы"," · Quiet hours"):""),12,DailyInk(p));caption.Margin=new Thickness(0,4,8,2);row.Children.Add(MarkWidgetMoveRole(caption,IndexedMoveRole("widget-label-",slot)));
                var day=local.Date.Subtract(now.ToLocalTime().Date).Days;
                value.ToolTip=local.ToString("ddd, dd MMM",UiCulture)+(day!=0?" ("+(day>0?"+":"")+day.ToString(UiCulture)+")":"");
            }
            if(cities.Length==0)DailyCaption(rows,L("Не найдено допустимых часовых поясов","No valid time zones configured"),p);
        });
    }
    void DailyWorldOptions(StackPanel h,Placement p,Action r){
        DailyField(h,p,"cities",L("Города","Cities"),L("До 5 строк: название|часовой пояс Windows. Примеры: UTC, local, Moscow Standard Time, Eastern Standard Time.","Up to 5 lines: label|Windows time zone. Examples: UTC, local, Moscow Standard Time, Eastern Standard Time."),DailyDefaultCities(),650,true,r);
        DailyField(h,p,"quiet-start",L("Тихие часы: с","Quiet hours: start"),L("Час от 0 до 23.","Hour from 0 to 23."),"22",2,false,r);
        DailyField(h,p,"quiet-end",L("Тихие часы: до","Quiet hours: end"),L("Одинаковые значения отключают подсветку.","Equal values disable the indicator."),"7",2,false,r);
        var zones=new ComboBox{ItemsSource=TimeZoneInfo.GetSystemTimeZones().Select(z=>z.Id).ToArray(),MinHeight=27};
        AutomationProperties.SetName(zones,L("Часовые пояса Windows","Windows time zones"));
        h.Children.Add(zones);
        var label=Label("",11,StudioMuted);label.TextWrapping=TextWrapping.Wrap;h.Children.Add(label);
        zones.SelectionChanged+=(sender,args)=>label.Text=(string)zones.SelectedItem??"";
    }

    static string DailyHabitKey(string habit,DateTime day){
        return "habit:"+day.ToString("yyyyMMdd",CultureInfo.InvariantCulture)+":"+habit.ToUpperInvariant();
    }
    static bool DailyHabitIsSet(Placement p,string key){
        bool yes;return p.Extra!=null&&p.Extra.Flags!=null&&p.Extra.Flags.TryGetValue(key,out yes)&&yes;
    }
    static void DailyCleanHabits(Dictionary<string,bool> flags,DateTime now){
        foreach(var key in flags.Keys.Where(k=>k.StartsWith("habit:",StringComparison.Ordinal)).ToArray()){
            DateTime date;
            if(key.Length<15||!DateTime.TryParseExact(key.Substring(6,8),"yyyyMMdd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date)||date<now.Date.AddDays(-400))flags.Remove(key);
        }
    }
    string DailyDefaultHabits(){return L("Прогулка\nЧтение","Walk\nRead");}
    void DailyHabits(StackPanel host,Placement p,bool demo){
        DailyHeading(host,L("Привычки","Habits"),p);
        var panel=new StackPanel();host.Children.Add(panel);
        var selected=0;
        var month=(demo?new DateTime(2026,1,16):DateTime.Today);
        Action draw=null;draw=()=>{
            panel.Children.Clear();
            var now=demo?new DateTime(2026,1,16):DateTime.Today;
            var names=DailyLines(DailyValue(p,"habits",DailyDefaultHabits()),12).Select(x=>DailyText(x,42))
                .Where(x=>x.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToArray();
            if(names.Length==0){DailyCaption(panel,L("Добавь привычки в настройках","Add habits in settings"),p);return;}
            if(selected<0||selected>=names.Length)selected=0;
            var choose=new ComboBox{ItemsSource=names,SelectedIndex=selected,MinHeight=27,Margin=new Thickness(0,3,0,3)};
            AutomationProperties.SetName(choose,L("Выбрать привычку","Choose a habit"));
            choose.SelectionChanged+=(sender,args)=>{if(choose.SelectedIndex>=0&&choose.SelectedIndex!=selected){selected=choose.SelectedIndex;draw();}};
            panel.Children.Add(MarkWidgetMoveRole(choose,"widget-input"));
            var first=new DateTime(month.Year,month.Month,1);
            var nav=new DockPanel();panel.Children.Add(nav);
            var newer=StudioButton("›",()=>{month=month.AddMonths(1);draw();});
            newer.IsEnabled=first<new DateTime(now.Year,now.Month,1);
            var older=StudioButton("‹",()=>{month=month.AddMonths(-1);draw();});
            older.IsEnabled=first>new DateTime(now.Year,now.Month,1).AddMonths(-12);
            foreach(var button in new[]{newer,older}){button.MinHeight=22;button.Padding=new Thickness(7,0,7,0);}
            AutomationProperties.SetName(newer,L("Следующий месяц","Next month"));
            AutomationProperties.SetName(older,L("Предыдущий месяц","Previous month"));
            DockPanel.SetDock(newer,Dock.Right);DockPanel.SetDock(older,Dock.Left);nav.Children.Add(MarkWidgetMoveRole(newer,"widget-primary"));nav.Children.Add(MarkWidgetMoveRole(older,"widget-secondary"));
            var caption=Label(month.ToString("MMMM yyyy",UiCulture),11,DailyInk(p));
            caption.TextAlignment=TextAlignment.Center;nav.Children.Add(MarkWidgetMoveRole(caption,"widget-label"));
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=7,Margin=new Thickness(0,4,0,0)};
            for(int i=0;i<7;i++){
                var weekday=Label(new DateTime(2024,1,1).AddDays(i).ToString("ddd",UiCulture),10,DailyInk(p));
                weekday.HorizontalAlignment=HorizontalAlignment.Center;grid.Children.Add(weekday);
            }
            int offset=((int)first.DayOfWeek+6)%7;
            for(int i=0;i<offset;i++)grid.Children.Add(new Border());
            var name=names[selected];
            for(int number=1;number<=DateTime.DaysInMonth(first.Year,first.Month);number++){
                var day=first.AddDays(number-1);var key=DailyHabitKey(name,day);
                bool marked=DailyHabitIsSet(p,key)||(demo&&day.Day%3==0&&day<=now);
                var btn=StudioButton(marked?"✓":number.ToString(UiCulture),()=>{
                    if(demo||IsDesignSelfTest||IsDesignPreview)return;
                    if(p.Extra.Flags==null)p.Extra.Flags=new Dictionary<string,bool>();
                    if(!p.Extra.Flags.Remove(key))p.Extra.Flags[key]=true;
                    DailyCleanHabits(p.Extra.Flags,now);Save();draw();
                },marked);
                btn.IsEnabled=day<=now;btn.MinHeight=21;btn.Padding=new Thickness(0);btn.Margin=new Thickness(1);
                btn.ToolTip=name+" · "+day.ToString("ddd, dd MMM",UiCulture);
                AutomationProperties.SetName(btn,(string)btn.ToolTip+(marked?L(" · Отмечено"," · Checked"):""));
                grid.Children.Add(btn);
            }
            panel.Children.Add(MarkWidgetMoveRole(grid,"widget-grid"));
        };
        // Refresh across midnight without replacing controls on every time tick.
        DateTime last=DateTime.MinValue;
        DailyTime(host,p,demo,TimeSpan.FromMinutes(2),()=>{var today=DateTime.Today;if(last!=today){last=today;draw();}});

    }
    void DailyHabitsOptions(StackPanel h,Placement p,Action r){
        DailyField(h,p,"habits",L("Что отслеживать","Habits to track"),L("До 4 привычек, по одной на строку. Нажми день в виджете, чтобы отметить.","Up to 4 habits, one per line. Tap a day on the widget to check it off."),DailyDefaultHabits(),450,true,r);
    }

    sealed class DailyPair {public string Name,Target;}
    static DailyPair[] DailyPairs(string text,int limit,int cap){
        var result=new List<DailyPair>();
        foreach(var line in DailyLines(text,limit)){
            string[] cells=line.Split(new[]{'|'},2);if(cells.Length!=2)continue;
            string name=DailyText(cells[0],40),target=DailyText(cells[1],cap);
            if(name.Length>0&&target.Length>0)result.Add(new DailyPair{Name=name,Target=target});
        }
        return result.ToArray();
    }
    void DailySnippets(StackPanel host,Placement p,bool demo){
        DailyHeading(host,L("Закреплённые заметки","Pinned snippets"),p);
        var fixture=L("Приветствие|Привет! Спасибо за обратную связь.\nМой проект|https://github.com/uvi0n/Slot","Greeting|Hi! Thanks for the feedback.\nMy project|https://github.com/uvi0n/Slot");
        var pairs=DailyPairs(DailyValue(p,"snippets",demo?fixture:""),6,900);
        var notice=Label("",11,DailyAccent(p));
        int snipSlot=0;
        foreach(var entry in pairs){
            var snippet=entry;var row=new DockPanel{Margin=new Thickness(0,3,0,2)};
            var btn=StudioButton(L("Копировать","Copy"),()=>{
                if(demo||IsDesignPreview||IsDesignSelfTest)return;
                try{Clipboard.SetText(snippet.Target);notice.Text=L("Скопировано","Copied");}
                catch(System.Runtime.InteropServices.ExternalException){notice.Text=L("Буфер обмена занят","Clipboard is busy");}
            });
            AutomationProperties.SetName(btn,L("Копировать: ","Copy: ")+snippet.Name);
            btn.MinHeight=26;btn.Padding=new Thickness(8,3,8,3);DockPanel.SetDock(btn,Dock.Right);row.Children.Add(MarkWidgetMoveRole(btn,IndexedMoveRole("widget-action-",snipSlot)));
            row.Children.Add(MarkWidgetMoveRole(Label(snippet.Name,12,DailyInk(p)),IndexedMoveRole("widget-label-",snipSlot++)));host.Children.Add(row);
        }
        host.Children.Add(MarkWidgetMoveRole(notice,"widget-status"));
        if(pairs.Length==0)DailyCaption(host,L("Добавь записи в настройках","Add snippets in settings"),p);
    }
    void DailySnippetsOptions(StackPanel h,Placement p,Action r){
        DailyField(h,p,"snippets",L("Закреплённый текст","Pinned text"),L("До 6 строк: название|текст. Копируется только по кнопке.","Up to 6 lines: label|text. Clipboard changes only when you press Copy."),"",5000,true,r);
    }

    static readonly HashSet<string> DailyOpenFileTypes=new HashSet<string>(new[]{".txt",".pdf",".png",".jpg",".jpeg",".webp",".gif",".mp3",".wav",".mp4",".webm"},StringComparer.OrdinalIgnoreCase);
    static string DailyHttps(string value){
        Uri uri;
        if(!Uri.TryCreate(value,UriKind.Absolute,out uri)||uri.Scheme!=Uri.UriSchemeHttps||uri.HostNameType!=UriHostNameType.Dns||
            !uri.IsDefaultPort||uri.UserInfo.Length!=0||!uri.IdnHost.Contains(".")||uri.IdnHost.TrimEnd('.').EndsWith(".localhost",StringComparison.OrdinalIgnoreCase)||
            uri.IdnHost.TrimEnd('.').EndsWith(".local",StringComparison.OrdinalIgnoreCase))return null;
        return uri.AbsoluteUri;
    }
    static string DailyLocalTarget(string value){
        try{
            if(value.Length<3||value.Length>260||!Char.IsLetter(value[0])||value[1]!=':'||
                (value[2]!='\\'&&value[2]!='/')||value.Substring(2).Contains(":"))return null;
            var path=Path.GetFullPath(value);
            var isFolder=Directory.Exists(path);
            if(!isFolder&&(!DailyOpenFileTypes.Contains(Path.GetExtension(path))||!File.Exists(path)))return null;
            var drive=new DriveInfo(Path.GetPathRoot(path));
            if(drive.DriveType!=DriveType.Fixed&&drive.DriveType!=DriveType.Removable)return null;
            for(var current=path;!String.IsNullOrEmpty(current);){
                if((File.GetAttributes(current)&FileAttributes.ReparsePoint)!=0)return null;
                var parent=Directory.GetParent(current);
                if(parent==null)break;current=parent.FullName;
            }
            return path;
        }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
         catch(ArgumentException){return null;}catch(NotSupportedException){return null;}catch(System.Security.SecurityException){return null;}
    }
    void DailyQuickActions(StackPanel host,Placement p,bool demo){
        DailyHeading(host,L("Быстрые действия","Quick actions"),p);
        var fixture=L("Репозиторий Slot|https://github.com/uvi0n/Slot","Slot repository|https://github.com/uvi0n/Slot");
        var actions=DailyPairs(DailyValue(p,"actions",demo?fixture:""),6,500);
        var notices=Label("",11,DailyInk(p));
        int actionSlot=0;
        foreach(var entry in actions){
            var action=entry;
            var button=StudioButton("↗  "+action.Name,()=>{
                if(demo||IsDesignPreview||IsDesignSelfTest)return;
                var target=DailyHttps(action.Target)??DailyLocalTarget(action.Target);
                if(target==null){notices.Text=L("Адрес или файл недоступен","Link or file is unavailable");return;}
                try{using(var started=Process.Start(new ProcessStartInfo(target){UseShellExecute=true,Verb="open"})){}notices.Text="";}
                catch(System.ComponentModel.Win32Exception){notices.Text=L("Не удалось открыть","Could not open");}
                catch(InvalidOperationException){notices.Text=L("Не удалось открыть","Could not open");}
            });
            button.HorizontalAlignment=HorizontalAlignment.Stretch;button.HorizontalContentAlignment=HorizontalAlignment.Left;
            button.MinHeight=27;host.Children.Add(MarkWidgetMoveRole(button,IndexedMoveRole("widget-action-",actionSlot++)));
        }
        host.Children.Add(MarkWidgetMoveRole(notices,"widget-status"));
        if(actions.Length==0)DailyCaption(host,L("Добавь ссылки и папки в настройках","Add links and folders in settings"),p);
    }
    void DailyQuickOptions(StackPanel h,Placement p,Action r){
        DailyField(h,p,"actions",L("Ссылки, папки и файлы","Links, folders and files"),L("Строки: название|адрес HTTPS или полный локальный путь. Команды, ярлыки и исполняемые файлы не открываются.","Lines: label|HTTPS URL or full local path. Commands, shortcuts and executables cannot be opened."),"",3600,true,r);
    }

    sealed class DailySolar {public bool Polar,SunUp;public DateTime Rise,Set;}
    // Fractional-year equation of time and solar declination; NOAA GML solar equations.
    static DailySolar DailySolarEvents(DateTime day,double lat,double lon,double zoneHours){
        const double rad=Math.PI/180.0;
        var year=DateTime.IsLeapYear(day.Year)?366:365;
        var gamma=2*Math.PI/year*(day.DayOfYear-1);
        var e=229.18*(.000075+.001868*Math.Cos(gamma)-.032077*Math.Sin(gamma)-.014615*Math.Cos(2*gamma)-.040849*Math.Sin(2*gamma));
        var d=.006918-.399912*Math.Cos(gamma)+.070257*Math.Sin(gamma)-.006758*Math.Cos(2*gamma)+.000907*Math.Sin(2*gamma)-.002697*Math.Cos(3*gamma)+.00148*Math.Sin(3*gamma);
        var cos=(Math.Cos(90.833*rad)-Math.Sin(lat*rad)*Math.Sin(d))/(Math.Cos(lat*rad)*Math.Cos(d));
        if(cos<-1||cos>1)return new DailySolar{Polar=true,SunUp=cos<-1};
        var center=720-4*lon-e+zoneHours*60;var duration=Math.Acos(cos)/rad*4;
        return new DailySolar{Rise=day.Date.AddMinutes(center-duration),Set=day.Date.AddMinutes(center+duration)};
    }
    static double DailyMoonCycle(DateTimeOffset now){
        const double cycle=29.530588853;
        var elapsed=(now-new DateTimeOffset(2000,1,6,18,14,0,TimeSpan.Zero)).TotalDays;
        return (elapsed%cycle+cycle)%cycle/cycle;
    }
    static double DailyMoonLight(double fraction){return (1-Math.Cos(2*Math.PI*fraction))*.5;}
    static bool DailyCoordinate(string value,double limit,out double result){
        return Double.TryParse((value??"").Replace(',','.'),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint|NumberStyles.AllowLeadingWhite|NumberStyles.AllowTrailingWhite,
            CultureInfo.InvariantCulture,out result)&&!Double.IsNaN(result)&&!Double.IsInfinity(result)&&Math.Abs(result)<=limit;
    }
    bool DailySunLocation(Placement p,bool demo,out double lat,out double lon,out TimeZoneInfo zone){
        var zoneKey=DailyValue(p,"sun-zone","local");
        zone=DailyZone(zoneKey)??TimeZoneInfo.Local;
        if(demo){lat=60.1699;lon=24.9384;zone=DailyZone("FLE Standard Time")??TimeZoneInfo.Utc;return true;}
        if(String.IsNullOrWhiteSpace(DailyValue(p,"sun-lat"))&&String.IsNullOrWhiteSpace(DailyValue(p,"sun-lon"))&&!String.IsNullOrWhiteSpace(this.p.City)){
            lat=this.p.Latitude;lon=this.p.Longitude;return Math.Abs(lat)<=90&&Math.Abs(lon)<=180;
        }
        lat=lon=0;
        bool a=DailyCoordinate(DailyValue(p,"sun-lat"),90,out lat);
        bool b=DailyCoordinate(DailyValue(p,"sun-lon"),180,out lon);
        return a&&b;
    }
    void DailySunMoon(StackPanel host,Placement p,bool demo){
        DailyHeading(host,L("Солнце и Луна","Sun and Moon"),p);
        var sun=DailyMetric(host,"",20,p);var phase=DailyCaption(host,"",p);
        DailyTime(host,p,demo,TimeSpan.FromMinutes(5),()=>{
            var now=demo?new DateTimeOffset(2026,6,21,10,15,0,TimeSpan.Zero):DateTimeOffset.UtcNow;
            double lat,lon;TimeZoneInfo zone;
            if(DailySunLocation(p,demo,out lat,out lon,out zone)){
                var local=TimeZoneInfo.ConvertTime(now,zone);
                var noon=DateTime.SpecifyKind(local.Date.AddHours(12),DateTimeKind.Unspecified);
                var daylight=DailySolarEvents(local.Date,lat,lon,zone.GetUtcOffset(noon).TotalHours);
                sun.Text=daylight.Polar?(daylight.SunUp?L("Полярный день","Midnight sun"):L("Полярная ночь","Polar night")):
                    "↑ "+daylight.Rise.ToString("HH:mm",UiCulture)+"    ↓ "+daylight.Set.ToString("HH:mm",UiCulture);
            }else sun.Text=L("Нужно место для расчёта","Set a location");
            var cycle=DailyMoonCycle(now);int stage=(int)(cycle*8+.5)%8;
            var stages=new[]{L("Новолуние","New moon"),L("Растущий серп","Waxing crescent"),L("Первая четверть","First quarter"),
                L("Растущая Луна","Waxing gibbous"),L("Полнолуние","Full moon"),L("Убывающая Луна","Waning gibbous"),
                L("Последняя четверть","Last quarter"),L("Убывающий серп","Waning crescent")};
            phase.Text="◐ "+stages[stage]+" · "+Math.Round(DailyMoonLight(cycle)*100).ToString(UiCulture)+"% · "+L("приблизительно","approx.");
        });
    }
    void DailySunOptions(StackPanel h,Placement p,Action r){
        DailyField(h,p,"sun-lat",L("Широта","Latitude"),L("Пусто: использовать координаты из настроек погоды.","Blank: use the weather location."),"",28,false,r);
        DailyField(h,p,"sun-lon",L("Долгота","Longitude"),L("Например 24.94. Западные значения отрицательные.","For example 24.94. Western values are negative."),"",28,false,r);
        DailyField(h,p,"sun-zone",L("Часовой пояс","Time zone"),L("Идентификатор Windows, UTC или local. Расчёт приблизительный, без сети.","Windows time-zone ID, UTC or local. Calculations are approximate and offline."),"local",64,false,r);
    }

    void CheckSlot12Daily(){
        DateTimeOffset date;double n;
        CheckStudio(DailyDeadline("2027-04-14 08:35",out date)&&date.Hour==8&&!DailyDeadline("2027-02-31",out date)&&
            DailyCoordinate("-24,5",180,out n)&&n==-24.5&&!DailyCoordinate("181",180,out n),"Daily date and coordinates reject invalid input");
        CheckStudio(DailyQuiet(1,22,7)&&DailyQuiet(22,22,7)&&!DailyQuiet(7,22,7)&&!DailyQuiet(12,6,6)&&
            DailyCities("One|UTC\nOne|UTC\nBad|NoSuchZoneDefined").Length==1,"World clocks preserve a single timezone and wrap quiet hours across midnight");
        var equator=DailySolarEvents(new DateTime(2026,3,21),0,0,0);
        var pole=DailySolarEvents(new DateTime(2026,6,21),89,0,0);
        CheckStudio(!equator.Polar&&equator.Rise.Hour>=5&&equator.Rise.Hour<=6&&equator.Set.Hour>=17&&equator.Set.Hour<=18&&pole.Polar&&pole.SunUp&&
            Math.Abs(DailyMoonLight(.5)-1)<.00001,"Offline solar and moon fixtures cover equator and polar day");
        var fixture=new DateTime(2027,4,14);
        var flags=new Dictionary<string,bool>{{DailyHabitKey("Walk",fixture),true},{DailyHabitKey("Walk",fixture.AddDays(-401)),true},{"other",true}};
        DailyCleanHabits(flags,fixture);
        CheckStudio(flags.Count==2&&flags.ContainsKey(DailyHabitKey("walk",fixture))&&flags.ContainsKey("other"),"Habit retention is bounded, case normalized and non-habit preferences are preserved");
        CheckStudio(DailyHttps("https://example.com/a")!=null&&DailyHttps("https://127.0.0.1/a")==null&&
            DailyHttps("https://x@y.example/a")==null&&DailyHttps("https://machine.local/a")==null&&DailyHttps("file:///C:/test.txt")==null&&
            DailyLocalTarget(@"\\host\share\x.txt")==null&&DailyLocalTarget(@"C:\Windows\notepad.exe")==null,
            "Quick actions reject credentials, private literals, shell URLs, UNC and executable paths");
        var cards=new Dictionary<string,Slot12Card>();RegisterSlot12Daily(cards);
        foreach(var card in cards.Values)CheckStudio(card.Preview(new Placement())!=null,"Daily widget has a safe offline preview: "+card.Id);
        CheckStudio(cards.Count==6&&DailyPairs("One|first|kept\nBad\nTwo|second",5,40)[0].Target=="first|kept","Daily registry has six independently configurable widgets");
    }
}
