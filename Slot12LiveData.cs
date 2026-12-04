using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

public partial class Desk {
    const string Hourly12="s12-hourly", Transit12="s12-transit", Match12="s12-matches";
    const string TransitSecret12="SLOT_DIGITRANSIT_KEY", MatchSecret12="SLOT_FOOTBALL_DATA_TOKEN";
    static readonly CultureInfo Inv12=CultureInfo.InvariantCulture;
    static readonly DateTimeOffset Epoch12=new DateTimeOffset(1970,1,1,0,0,0,TimeSpan.Zero);
    static readonly HttpClient Http12=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(15)};
    sealed class Row12 {
        public string Name, Detail, Value;
        public double? Temperature;
        public DateTimeOffset When;
    }
    sealed class Result12 {
        public string Name, Error;
        public readonly List<Row12> Rows=new List<Row12>();
        public DateTimeOffset Timestamp;
    }
    sealed class Feed12 {
        public string Kind,Key,Url,Header,Secret,Body;
        public int Minutes;
    }
    sealed class CachedFeed12 {
        public DateTimeOffset Due, Seen;
        public Result12 Result;
    }
    sealed class Panel12 {
        public string Kind;
        public StackPanel Host;
        public ContentControl Content;
        public Placement Pos;
    }
    readonly List<Panel12> panels12=new List<Panel12>();
    readonly Dictionary<string,CachedFeed12> cache12=new Dictionary<string,CachedFeed12>();
    readonly DispatcherTimer timer12=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(20)};
    CancellationTokenSource request12;
    bool wired12;

    void RegisterSlot12LiveData(Dictionary<string,Slot12Card> cards){
        AddFeed12(cards,Hourly12,"Погода по часам","Hourly weather","☔","Температура и вероятность дождя.","Temperature and chance of rain.",304,258);
        AddFeed12(cards,Transit12,"Транспорт","Departures","⇄","Ближайшие отправления с остановки Digitransit.","Upcoming departures from a Digitransit stop.",295,182);
        AddFeed12(cards,Match12,"Табло матчей","Match board","⚽","Счёт и календарь избранной футбольной команды.","Scores and upcoming games of a selected football team.",310,183);
    }
    void AddFeed12(Dictionary<string,Slot12Card> cards,string kind,string ru,string en,string glyph,string ruHelp,string enHelp,double width,double height){
        cards.Add(kind,new Slot12Card{Id=kind,Ru=ru,En=en,Icon=glyph,DescriptionRu=ruHelp,DescriptionEn=enHelp,Width=width,Height=height,
            Build=(host,pos)=>BuildFeed12(kind,host,pos),
            Preview=pos=>RenderFeed12(kind,pos,ExampleFeed12(kind),null,true),
            Options=(host,pos,repaint)=>FeedOptions12(kind,host,pos,repaint)});
    }
    static string Pref12(Placement pos,string k){
        string v;return pos.Extra!=null&&pos.Extra.Values!=null&&pos.Extra.Values.TryGetValue(k,out v)?v??"":"";
    }
    static bool OptIn12(Placement pos){
        bool enabled;
        return pos.Extra!=null&&pos.Extra.Flags!=null&&pos.Extra.Flags.TryGetValue("live-enable",out enabled)&&enabled;
    }
    static string Region12(string v){return v=="waltti"||v=="finland"||v=="varely"?v:"hsl";}
    static bool StopId12(string v){return v!=null&&v.Length<=48&&Regex.IsMatch(v,@"\A[A-Za-z0-9_-]{1,16}:[A-Za-z0-9_-]{1,31}\z",RegexOptions.CultureInvariant);}
    static bool TeamId12(string v){int id;return v!=null&&v.Length<=8&&Int32.TryParse(v,NumberStyles.None,Inv12,out id)&&id>0;}
    static string Token12(string name){
        var v=Environment.GetEnvironmentVariable(name);
        return v!=null&&v.Length>=6&&v.Length<=200&&Regex.IsMatch(v,@"\A[A-Za-z0-9_.-]+\z",RegexOptions.CultureInvariant)?v:null;
    }
    void FeedOptions12(string kind,StackPanel host,Placement pos,Action repaint){
        if(kind==Hourly12){
            host.Children.Add(GuideText(L("Город берётся из настроек погоды Slot. Прогноз Open-Meteo обновляется раз в 30 минут, пока виджет видим.","Uses the city selected in Slot's weather settings. Refreshes from Open-Meteo every 30 minutes while visible."),12,StudioMuted));
            host.Children.Add(StudioButton("Open-Meteo · CC BY 4.0",()=>OpenDeskLink("https://open-meteo.com/en/terms")));
            return;
        }
        var active=Option(host,kind==Transit12?L("Подключить Digitransit","Enable Digitransit"):L("Подключить football-data.org","Enable football-data.org"),OptIn12(pos));
        active.Click+=(s,e)=>{pos.Extra.Flags["live-enable"]=active.IsChecked==true;if(repaint!=null)repaint();};
        if(kind==Transit12){
            var region=new ComboBox{ItemsSource=new[]{"hsl","waltti","finland","varely"},SelectedItem=Region12(Pref12(pos,"live-region")),Margin=new Thickness(0,4,0,4)};
            region.SelectionChanged+=(s,e)=>{pos.Extra.Values["live-region"]=Region12(region.SelectedItem as string);if(repaint!=null)repaint();};
            host.Children.Add(GuideText(L("Регион Digitransit","Digitransit region"),12,StudioMuted));host.Children.Add(region);
        }
        var label=kind==Transit12?L("GTFS ID остановки (например, HSL:1140447)","Stop GTFS ID (for example, HSL:1140447)"):L("Числовой ID футбольной команды","Numeric football team ID");
        var input=new TextBox{MaxLength=kind==Transit12?48:8,Text=Pref12(pos,"live-id"),Margin=new Thickness(0,4,0,5),MinHeight=27};
        System.Windows.Automation.AutomationProperties.SetName(input,label);
        input.TextChanged+=(s,e)=>{pos.Extra.Values["live-id"]=input.Text.Trim();if(repaint!=null)repaint();};
        host.Children.Add(GuideText(label,12,StudioMuted));host.Children.Add(input);
        string env=kind==Transit12?TransitSecret12:MatchSecret12;
        host.Children.Add(GuideText(L("Задай ключ поставщика в переменной среды Windows "+env+" и перезапусти Slot. Ключ не попадёт в настройки, экспорт или архив.",
            "Set Windows environment variable "+env+" to your provider key and restart Slot. Slot never writes that key to settings, exports, or backups."),11,StudioMuted));
        host.Children.Add(StudioButton(kind==Transit12?"Digitransit · API":"football-data.org · API",
            ()=>OpenDeskLink(kind==Transit12?"https://www.digitransit.fi/en/developers/api-registration/":"https://www.football-data.org/client/register")));
    }
    Feed12 ResolveFeed12(string kind,Placement pos,out string unavailable){
        unavailable=null;
        if(kind==Hourly12){
            if(String.IsNullOrWhiteSpace(p.City)||Double.IsNaN(p.Latitude)||Double.IsNaN(p.Longitude)||Math.Abs(p.Latitude)>90||Math.Abs(p.Longitude)>180){
                unavailable="city";return null;
            }
            var la=p.Latitude.ToString("0.####",Inv12);var lo=p.Longitude.ToString("0.####",Inv12);
            return new Feed12{Kind=kind,Key=kind+"|"+la+","+lo,Minutes=30,
                Url="https://api.open-meteo.com/v1/forecast?latitude="+la+"&longitude="+lo+"&hourly=temperature_2m,precipitation_probability&timezone=auto&forecast_hours=12"};
        }
        if(!OptIn12(pos)){unavailable="opt-in";return null;}
        string id=Pref12(pos,"live-id");
        if(kind==Transit12){
            if(!StopId12(id)){unavailable="stop";return null;}
            var secret=Token12(TransitSecret12);if(secret==null){unavailable="key";return null;}
            var region=Region12(Pref12(pos,"live-region"));
            return new Feed12{Kind=kind,Key=kind+"|"+region+"|"+id,Minutes=2,
                Url="https://api.digitransit.fi/routing/v2/"+region+"/gtfs/v1",Header="digitransit-subscription-key",Secret=secret,
                Body=new JavaScriptSerializer().Serialize(new{query="query($id:String!){stop(id:$id){name stoptimesWithoutPatterns(numberOfDepartures:8){scheduledDeparture realtimeDeparture realtime realtimeState serviceDay headsign trip{route{shortName}}}}}",variables=new{id=id}})};
        }
        if(!TeamId12(id)){unavailable="team";return null;}
        var key=Token12(MatchSecret12);if(key==null){unavailable="key";return null;}
        var now=DateTime.UtcNow.Date;
        return new Feed12{Kind=kind,Key=kind+"|"+id,Minutes=3,Header="X-Auth-Token",Secret=key,
            Url="https://api.football-data.org/v4/teams/"+id+"/matches?dateFrom="+now.AddDays(-1).ToString("yyyy-MM-dd",Inv12)+
                "&dateTo="+now.AddDays(6).ToString("yyyy-MM-dd",Inv12)+"&limit=18"};
    }

    async Task<Result12> DownloadFeed12(Feed12 input,CancellationToken cancel){
        using(var request=new HttpRequestMessage(input.Body==null?HttpMethod.Get:HttpMethod.Post,input.Url)){
            if(input.Header!=null)request.Headers.TryAddWithoutValidation(input.Header,input.Secret);
            if(input.Body!=null)request.Content=new StringContent(input.Body,Encoding.UTF8,"application/json");
            using(var reply=await Http12.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel).ConfigureAwait(false)){
                if(reply.StatusCode==HttpStatusCode.Unauthorized||reply.StatusCode==HttpStatusCode.Forbidden)return new Result12{Error="access"};
                if((int)reply.StatusCode==429)return new Result12{Error="limit"};
                if(reply.StatusCode==HttpStatusCode.NotFound)return new Result12{Error="not-found"};
                var length=reply.Content.Headers.ContentLength;
                if(!reply.IsSuccessStatusCode||length.HasValue&&length.Value>262144)return new Result12{Error="network"};
                using(cancel.Register(reply.Dispose))
                using(var data=await reply.Content.ReadAsStreamAsync().ConfigureAwait(false))
                using(var buffer=new MemoryStream()){
                    var bytes=new byte[4096];int read;
                    while((read=await data.ReadAsync(bytes,0,bytes.Length,cancel).ConfigureAwait(false))>0){
                        if(buffer.Length+read>262144)return new Result12{Error="network"};
                        buffer.Write(bytes,0,read);
                    }
                    var result=ParseFeed12(input.Kind,Encoding.UTF8.GetString(buffer.ToArray()),DateTimeOffset.UtcNow);
                    result.Timestamp=DateTimeOffset.UtcNow;return result;
                }
            }
        }
    }
    void BuildFeed12(string kind,StackPanel host,Placement pos){
        var panel=new Panel12{Kind=kind,Host=host,Pos=pos,Content=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch}};
        host.Children.Add(panel.Content);
        if(IsDesignPreview||IsDesignSelfTest){panel.Content.Content=RenderFeed12(kind,pos,ExampleFeed12(kind),null,true);return;}
        if(!wired12){
            wired12=true;timer12.Tick+=(s,e)=>PumpFeeds12();
            FullscreenActivityChanged+=SyncFeeds12;
            Application.Current.Exit+=(s,e)=>{timer12.Stop();if(request12!=null)request12.Cancel();};
        }
        host.Loaded+=(s,e)=>{if(!panels12.Contains(panel))panels12.Add(panel);SyncFeeds12();};
        host.Unloaded+=(s,e)=>{panels12.Remove(panel);SyncFeeds12();};
        host.IsVisibleChanged+=(s,e)=>SyncFeeds12();
        panel.Content.Content=RenderFeed12(kind,pos,null,"waiting",false);
    }
    Panel12[] ShownFeeds12(){return panels12.Where(x=>x.Host.IsVisible&&x.Pos.Visible&&!studioFocus).ToArray();}
    void SyncFeeds12(){
        if(quitting||fullscreenPaused||IsDesignPreview||ShownFeeds12().Length==0){
            timer12.Stop();if(request12!=null)request12.Cancel();return;
        }
        if(!timer12.IsEnabled)timer12.Start();
        PumpFeeds12();
    }
    async void PumpFeeds12(){
        if(quitting||fullscreenPaused||IsDesignPreview||ForegroundBlocksSlot()){if(request12!=null)request12.Cancel();return;}
        var panels=ShownFeeds12();
        if(panels.Length==0){timer12.Stop();return;}
        Feed12 next=null;CachedFeed12 pending=null;
        var now=DateTimeOffset.UtcNow;
        foreach(var panel in panels){
            string unavailable;
            var config=ResolveFeed12(panel.Kind,panel.Pos,out unavailable);
            CachedFeed12 cached=null;
            if(config!=null){
                if(!cache12.TryGetValue(config.Key,out cached)){
                    if(cache12.Count>=96)cache12.Remove(cache12.OrderBy(x=>x.Value.Seen).First().Key);
                    cache12.Add(config.Key,cached=new CachedFeed12());
                }
                cached.Seen=now;
                if(next==null&&cached.Due<=now){next=config;pending=cached;}
            }
            panel.Content.Content=RenderFeed12(panel.Kind,panel.Pos,cached==null?null:cached.Result,unavailable??"waiting",false);
        }
        if(next==null||request12!=null)return;
        var cancel=CancellationTokenSource.CreateLinkedTokenSource(BackgroundWorkToken);
        cancel.CancelAfter(TimeSpan.FromSeconds(25));request12=cancel;
        pending.Due=now.AddMinutes(next.Minutes);
        try{
            var data=await DownloadFeed12(next,cancel.Token);
            if(cancel.IsCancellationRequested)return;
            if(data.Error==null)pending.Result=data;
            else FailFeed12(pending,data.Error,now);
        }catch(Exception e){
            if(!(e is HttpRequestException||e is IOException||e is ArgumentException||e is InvalidOperationException||e is OperationCanceledException))throw;
            if(!cancel.IsCancellationRequested||!quitting&&!fullscreenPaused&&ShownFeeds12().Length>0&&!ForegroundBlocksSlot())FailFeed12(pending,"network",now);
            else if(fullscreenPaused||ShownFeeds12().Length==0)pending.Due=DateTimeOffset.UtcNow.AddSeconds(20);
        }finally{
            request12=null;cancel.Dispose();
            if(!quitting&&!fullscreenPaused&&!ForegroundBlocksSlot())foreach(var panel in ShownFeeds12()){
                string why;var config=ResolveFeed12(panel.Kind,panel.Pos,out why);
                if(config!=null&&config.Key==next.Key)panel.Content.Content=RenderFeed12(panel.Kind,panel.Pos,pending.Result,"waiting",false);
            }
        }
    }
    static void FailFeed12(CachedFeed12 target,string why,DateTimeOffset now){
        if(target.Result!=null&&target.Result.Rows.Count>0)target.Result.Error=why;
        else target.Result=new Result12{Error=why};
        if(why=="access"||why=="limit")target.Due=now.AddMinutes(15);
    }
    static object Field12(object o,string key){
        var fields=o as Dictionary<string,object>;object v;
        return fields!=null&&fields.TryGetValue(key,out v)?v:null;
    }
    static object[] Array12(object o,string key){return Field12(o,key) as object[]??new object[0];}
    static string Text12(object o,string key){
        var text=Field12(o,key) as string??"";
        return new String(text.Where(c=>!Char.IsControl(c)&&Char.GetUnicodeCategory(c)!=UnicodeCategory.Format).Take(120).ToArray()).Trim();
    }
    static double? Number12(object value){
        if(value==null||value is string||value is bool)return null;
        double n;
        return Double.TryParse(Convert.ToString(value,Inv12),NumberStyles.Float,Inv12,out n)&&!Double.IsNaN(n)&&!Double.IsInfinity(n)?(double?)n:null;
    }
    static string Format12(double n){return n.ToString("0",UiCulture);}
    static bool LiveMatch12(string state){return state=="IN_PLAY"||state=="PAUSED"||state=="EXTRA_TIME"||state=="PENALTY_SHOOTOUT";}
    static Result12 ParseFeed12(string kind,string input,DateTimeOffset now){
        var root=new JavaScriptSerializer{MaxJsonLength=262144,RecursionLimit=48}.DeserializeObject(input);
        if(!(root is Dictionary<string,object>))return new Result12{Error="network"};
        if(kind==Hourly12){
            var obj=Field12(root,"hourly");
            var dates=Array12(obj,"time");var temps=Array12(obj,"temperature_2m");var rain=Array12(obj,"precipitation_probability");
            if(dates.Length==0||dates.Length!=temps.Length)return new Result12{Error="network"};
            var result=new Result12();
            for(int i=0;i<Math.Min(12,dates.Length);i++){
                DateTime when;
                if(!DateTime.TryParseExact(dates[i] as string,"yyyy-MM-dd'T'HH:mm",Inv12,DateTimeStyles.None,out when))continue;
                double? temp=Number12(temps[i]);if(temp.HasValue&&(temp.Value < -100||temp.Value>70))temp=null;
                double? chance=i<rain.Length?Number12(rain[i]):null;
                result.Rows.Add(new Row12{Name=when.ToString("HH:mm",UiCulture),Temperature=temp,Value=temp.HasValue?Format12(temp.Value)+" °C":"—",
                    Detail=chance.HasValue&&chance.Value>=0&&chance.Value<=100?Format12(chance.Value)+"%":"—"});
            }
            if(result.Rows.Count==0)result.Error="network";return result;
        }
        if(kind==Transit12){
            if(Array12(root,"errors").Length>0)return new Result12{Error="access"};
            var stop=Field12(Field12(root,"data"),"stop");
            if(stop==null)return new Result12{Error="not-found"};
            var result=new Result12{Name=Text12(stop,"name")};
            foreach(var row in Array12(stop,"stoptimesWithoutPatterns").Take(24)){
                bool realtime=Object.Equals(Field12(row,"realtime"),true);
                string state=Text12(row,"realtimeState");bool cancelled=state=="CANCELED"||state=="CANCELLED";
                var day=Number12(Field12(row,"serviceDay"));var offset=Number12(Field12(row,realtime&&!cancelled?"realtimeDeparture":"scheduledDeparture"));
                if(!day.HasValue||!offset.HasValue||day.Value<0||day.Value>7258118400d||offset.Value<0||offset.Value>172800)continue;
                var when=Epoch12.AddSeconds(day.Value+offset.Value);if(when<now.AddMinutes(-1))continue;
                var route=Text12(Field12(Field12(row,"trip"),"route"),"shortName");
                result.Rows.Add(new Row12{Name=String.Join(" · ",new[]{route,Text12(row,"headsign")}.Where(x=>x.Length>0)),When=when,
                    Detail=cancelled?"canceled":realtime?"live":"scheduled"});
            }
            result.Rows.Sort((a,b)=>a.When.CompareTo(b.When));return result;
        }
        if(!(Field12(root,"matches") is object[]))return new Result12{Error="network"};
        var matches=new Result12();
        foreach(var row in Array12(root,"matches").Take(40)){
            DateTimeOffset when;
            if(!DateTimeOffset.TryParse(Text12(row,"utcDate"),Inv12,DateTimeStyles.AssumeUniversal,out when))continue;
            var home=Field12(row,"homeTeam");var away=Field12(row,"awayTeam");
            var homeName=Text12(home,"shortName");if(homeName.Length==0)homeName=Text12(home,"name");
            var awayName=Text12(away,"shortName");if(awayName.Length==0)awayName=Text12(away,"name");
            if(homeName.Length==0||awayName.Length==0)continue;
            var score=Field12(Field12(row,"score"),"fullTime");
            var one=Number12(Field12(score,"home"));var two=Number12(Field12(score,"away"));
            string state=Text12(row,"status");
            matches.Rows.Add(new Row12{Name=homeName+" — "+awayName,Detail=state,When=when,
                Value=one.HasValue&&two.HasValue&&one.Value>=0&&one.Value<=100&&two.Value>=0&&two.Value<=100&&state!="SCHEDULED"&&state!="TIMED"?Format12(one.Value)+":"+Format12(two.Value):"—"});
        }
        var sorted=matches.Rows.OrderBy(x=>LiveMatch12(x.Detail)?0:x.When>=now?1:2)
            .ThenBy(x=>x.When>=now||LiveMatch12(x.Detail)?x.When.UtcDateTime.Ticks:-x.When.UtcDateTime.Ticks).ToArray();
        matches.Rows.Clear();matches.Rows.AddRange(sorted);return matches;
    }

    static TimeZoneInfo TransitZone12(){
        try{return TimeZoneInfo.FindSystemTimeZoneById("FLE Standard Time");}
        catch(TimeZoneNotFoundException){return TimeZoneInfo.Utc;}
        catch(InvalidTimeZoneException){return TimeZoneInfo.Utc;}
    }
    static readonly TimeZoneInfo TransitClock12=TransitZone12();
    string StatusFeed12(string key){
        switch(key){
            case "city":return L("Укажи город в настройках погоды","Choose a city in Weather settings");
            case "opt-in":return L("Подключи источник в настройках виджета","Enable the provider in widget settings");
            case "stop":return L("Укажи GTFS ID остановки","Enter a stop GTFS ID");
            case "team":return L("Укажи ID команды","Enter a team ID");
            case "key":return L("Не задан ключ поставщика","Provider key is missing");
            case "access":return L("Нет доступа. Проверь ключ и покрытие.","Access denied. Check key and coverage.");
            case "not-found":return L("Объект не найден у поставщика","The provider could not find this item");
            case "limit":return L("Лимит источника. Повторим позже.","Provider rate limit. Retrying later.");
            case "network":return L("Источник пока недоступен","Data source is temporarily unavailable");
            case "live":return L("в реальном времени","real time");
            case "scheduled":return L("по расписанию","scheduled");
            case "canceled":case "CANCELLED":return L("отменён","canceled");
            case "FINISHED":case "AWARDED":return L("завершён","finished");
            case "POSTPONED":return L("перенесён","postponed");
            case "TIMED":case "SCHEDULED":return L("запланирован","scheduled");
            case "SUSPENDED":return L("приостановлен","suspended");
            default:return LiveMatch12(key)?L("идёт","live"):L("Ожидание данных…","Waiting for data…");
        }
    }
    FrameworkElement Live12Line(List<Row12> rows,Brush ink){
        const double width=244,height=32;
        var area=new Canvas{Width=width,Height=height,ClipToBounds=true,Margin=new Thickness(0,4,0,4),HorizontalAlignment=HorizontalAlignment.Center,IsHitTestVisible=false};
        var nums=rows.Where(x=>x.Temperature.HasValue).Select(x=>x.Temperature.Value).ToArray();
        if(nums.Length<2||rows.Count<2)return area;
        double low=nums.Min(),span=Math.Max(2,nums.Max()-low);
        Polyline line=null;
        for(int i=0;i<rows.Count;i++){
            var t=rows[i].Temperature;if(!t.HasValue){line=null;continue;}
            if(line==null){line=new Polyline{Stroke=ink,StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round};area.Children.Add(line);}
            line.Points.Add(new Point(3+(width-6)*i/(rows.Count-1d),height-4-(height-8)*(t.Value-low)/span));
        }
        return new Viewbox{Stretch=Stretch.Uniform,MaxHeight=height,Child=area,HorizontalAlignment=HorizontalAlignment.Stretch};
    }
    FrameworkElement RenderFeed12(string kind,Placement pos,Result12 data,string why,bool preview){
        var box=new StackPanel();
        var ink=WidgetBrush(pos,"text",ThemeWidgetInk(pos));var accent=WidgetBrush(pos,"accent",ThemeWidgetAccent(pos));
        string name=kind==Hourly12?L("Погода по часам","Hourly weather"):kind==Transit12?L("Отправления","Departures"):L("Табло матчей","Match board");
        var heading=StudioTitle(name,16);heading.Foreground=ink;box.Children.Add(MarkWidgetMoveRole(heading,"widget-heading"));
        string label=kind==Hourly12&&!preview?p.City:data==null?null:data.Name;
        if(!String.IsNullOrEmpty(label)){var place=Label(label,11,ink);place.Opacity=.71;box.Children.Add(MarkWidgetMoveRole(place,"widget-caption"));}
        if(data==null||data.Rows.Count==0){
            var info=GuideText(data!=null&&data.Error==null?L("Нет данных за выбранный период","No results for this time range"):StatusFeed12(data==null?why:data.Error),12,ink);
            box.Children.Add(MarkWidgetMoveRole(info,"widget-status"));
        }else{
            var now=DateTimeOffset.UtcNow;
            var rows=data.Rows.Where(x=>preview||kind!=Transit12||x.When>=now.AddMinutes(-1)).Take(kind==Hourly12?6:3).ToList();
            if(rows.Count==0)box.Children.Add(GuideText(L("Нет ближайших отправлений","No upcoming departures"),12,ink));
            if(kind==Hourly12)box.Children.Add(MarkWidgetMoveRole(Live12Line(rows,accent),"widget-graphic"));
            int slot=0;
            foreach(var row in rows){
                string result=row.Value;
                string detail=kind==Hourly12?L("Осадки ","Rain ")+row.Detail:StatusFeed12(row.Detail);
                if(kind==Transit12){
                    result=TimeZoneInfo.ConvertTime(row.When,TransitClock12).ToString("HH:mm",UiCulture);
                    detail+=preview||row.Detail=="canceled"?"":" · "+Format12(Math.Max(0,Math.Ceiling((row.When-now).TotalMinutes)))+L(" мин"," min");
                }else if(kind==Match12)detail=row.When.ToLocalTime().ToString("dd MMM HH:mm",UiCulture)+" · "+detail;
                var line=new DockPanel{Margin=new Thickness(0,1,0,1)};
                var value=Label(result??"—",13,accent);value.FontWeight=FontWeights.SemiBold;value.Margin=new Thickness(6,0,0,0);
                DockPanel.SetDock(value,Dock.Right);line.Children.Add(MarkWidgetMoveRole(value,IndexedMoveRole("widget-value-",slot)));
                if(kind==Hourly12){
                    var rain=Label(detail,11,ink);rain.Opacity=.72;DockPanel.SetDock(rain,Dock.Right);line.Children.Add(MarkWidgetMoveRole(rain,IndexedMoveRole("widget-detail-",slot)));
                    line.Children.Add(MarkWidgetMoveRole(Label(row.Name,12,ink),IndexedMoveRole("widget-label-",slot)));
                }else{
                    var stack=new StackPanel();stack.Children.Add(MarkWidgetMoveRole(Label(String.IsNullOrWhiteSpace(row.Name)?"—":row.Name,12,ink),IndexedMoveRole("widget-label-",slot)));
                    var sub=Label(detail,10,ink);sub.Opacity=.72;stack.Children.Add(MarkWidgetMoveRole(sub,IndexedMoveRole("widget-detail-",slot)));line.Children.Add(stack);
                }
                box.Children.Add(line);slot++;
            }
        }
        var source=kind==Hourly12?"Open-Meteo":kind==Transit12?"Digitransit":"football-data.org";
        string stamp=preview?L("Пример","Example"):data!=null&&data.Timestamp!=default(DateTimeOffset)?data.Timestamp.ToLocalTime().ToString("HH:mm",UiCulture):"";
        if(!preview&&data!=null&&data.Error!=null&&data.Rows.Count>0)stamp=L("Устарело","Stale")+" · "+stamp;
        var foot=Label(source+(stamp.Length==0?"":" · "+stamp),10,ink);foot.Opacity=.57;
        if(data!=null&&data.Error!=null)foot.ToolTip=StatusFeed12(data.Error);
        box.Children.Add(MarkWidgetMoveRole(foot,"widget-footer"));return box;
    }
    Result12 ExampleFeed12(string kind){
        var demo=new Result12{Name=kind==Hourly12?L("Демонстрационный прогноз","Forecast demo"):kind==Transit12?L("Пример остановки","Example stop"):null};
        var when=new DateTimeOffset(2026,1,15,12,0,0,TimeSpan.Zero);
        if(kind==Hourly12){
            var series=new[]{2,3,5,6,5,4};
            for(int i=0;i<series.Length;i++){var t=series[i];demo.Rows.Add(new Row12{Name=(12+i).ToString("00",UiCulture)+":00",Value=Format12(t)+" °C",Temperature=t,Detail=Format12(i*8)+"%"});}
        }else if(kind==Transit12){
            for(int i=0;i<3;i++)demo.Rows.Add(new Row12{Name=L("Маршрут ","Route ")+(24+i),When=when.AddMinutes(i*8),Detail="scheduled"});
        }else{
            demo.Rows.Add(new Row12{Name=L("Команда А — Команда Б","Team A — Team B"),When=when,Detail="FINISHED",Value="2:1"});
            demo.Rows.Add(new Row12{Name=L("Команда Б — Команда В","Team B — Team C"),When=when.AddDays(1),Detail="TIMED",Value="—"});
        }
        return demo;
    }
    void CheckSlot12LiveData(){
        CheckStudio(StopId12("HSL:1140447")&&!StopId12("HSL:1\"")&&TeamId12("23")&&!TeamId12("../23")&&Region12("hsl/v3")=="hsl",
            "Live provider IDs cannot alter network endpoints");
        var pos=new Placement();
        CheckStudio(!OptIn12(pos)&&Pref12(pos,"live-id")=="","Transit and matches require explicit opt-in");
        var t=Epoch12.AddSeconds(172800);
        var hourly=ParseFeed12(Hourly12,"{\"hourly\":{\"time\":[\"2026-01-15T12:00\",\"2026-01-15T13:00\"],\"temperature_2m\":[5,null],\"precipitation_probability\":[22,null]}}",t);
        CheckStudio(hourly.Rows.Count==2&&hourly.Rows[0].Detail=="22%"&&hourly.Rows[1].Value=="—","Hourly weather avoids zero for missing readings");
        var transit=ParseFeed12(Transit12,"{\"data\":{\"stop\":{\"name\":\"Station\",\"stoptimesWithoutPatterns\":[{\"serviceDay\":172800,\"scheduledDeparture\":600,\"realtimeDeparture\":660,\"realtime\":true,\"headsign\":\"Center\",\"trip\":{\"route\":{\"shortName\":\"2\"}}},{\"serviceDay\":172800,\"scheduledDeparture\":420,\"realtime\":false,\"realtimeState\":\"CANCELED\"}]}}}",t);
        CheckStudio(transit.Rows.Count==2&&transit.Rows[0].Detail=="canceled"&&transit.Rows[1].When==t.AddSeconds(660)&&transit.Rows[1].Name=="2 · Center",
            "Transit preserves cancellation and uses valid realtime offset");
        var match=ParseFeed12(Match12,"{\"matches\":[{\"status\":\"IN_PLAY\",\"utcDate\":\"2026-01-15T18:00:00Z\",\"homeTeam\":{\"shortName\":\"Team A\"},\"awayTeam\":{\"shortName\":\"Team B\"},\"score\":{\"fullTime\":{\"home\":0,\"away\":1}}},{\"status\":\"TIMED\",\"utcDate\":\"2026-01-16T18:00:00Z\",\"homeTeam\":{\"shortName\":\"Team A\"},\"awayTeam\":{\"shortName\":\"Team C\"},\"score\":{\"fullTime\":{\"home\":null,\"away\":null}}}]}",t);
        CheckStudio(match.Rows.Count==2&&match.Rows[0].Value=="0:1"&&match.Rows[1].Value=="—","Scoreboard renders zero only if provider supplied it");
    }
}
