using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

public sealed class NetworkHealthOptions {
    public string Address="";
    public NetworkHealthOptions Copy(){return (NetworkHealthOptions)MemberwiseClone();}
}

public partial class Desk {
    sealed class NetworkHealthSample {
        readonly Queue<long?> samples=new Queue<long?>();
        public long? Last;
        public int Count {get{return samples.Count;}}
        public double Loss {get{return samples.Count==0?0:100d*samples.Count(x=>!x.HasValue)/samples.Count;}}
        public void Add(long? rtt){Last=rtt;if(samples.Count>=20)samples.Dequeue();samples.Enqueue(rtt);}
    }
    sealed class NetworkHealthPanel {
        public Panel Host;
        public Placement Placement;
        public TextBlock Title,Latency,Loss,Detail;
    }
    readonly List<NetworkHealthPanel> networkHealthPanels=new List<NetworkHealthPanel>();
    readonly Dictionary<string,NetworkHealthSample> networkHealthSamples=new Dictionary<string,NetworkHealthSample>(StringComparer.Ordinal);
    readonly DispatcherTimer networkHealthTimer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(15)};
    bool networkHealthTimerWired,networkHealthPending;
    int networkHealthIndex;
    static readonly byte[] networkHealthPingPayload=new byte[16];

    static IPAddress NetworkHealthAddress(string input){
        var value=(input??"").Trim();
        if(value.Length<2||value.Length>80||value.Any(x=>!("0123456789abcdefABCDEF.:%".Contains(x.ToString()))))return null;
        IPAddress ip;if(!IPAddress.TryParse(value,out ip))return null;
        if(ip.AddressFamily==AddressFamily.InterNetwork){
            // Require conventional dotted decimal; do not accept octal, hex or shortened aliases.
            var expected=ip.ToString();if(!String.Equals(value,expected,StringComparison.Ordinal))return null;
            var bytes=ip.GetAddressBytes();if(bytes[0]==0||bytes[0]>=224)return null;
        }else if(ip.AddressFamily==AddressFamily.InterNetworkV6){
            if(ip.Equals(IPAddress.IPv6Any)||ip.IsIPv6Multicast||ip.IsIPv4MappedToIPv6)return null;
        }else return null;
        return ip;
    }
    static string NetworkHealthKey(Placement pos){
        IPAddress ip=NetworkHealthAddress(pos.NetworkHealth==null?null:pos.NetworkHealth.Address);return ip==null?"":ip.ToString();
    }
    NetworkHealthPanel CreateNetworkHealthPanel(Panel host,Placement pos,bool example){
        var view=new NetworkHealthPanel{Host=host,Placement=pos,Title=StudioTitle(L("Сеть","Network"),15),
            Latency=Label("",23,StudioText),Loss=Label("",12,StudioText),Detail=Label("",10,StudioMuted)};
        view.Latency.FontWeight=FontWeights.SemiBold;
        view.Detail.TextTrimming=TextTrimming.CharacterEllipsis;
        foreach(var part in new[]{Tuple.Create(view.Title,"heading text","widget-heading"),Tuple.Create(view.Latency,"ping accent","widget-metric"),
            Tuple.Create(view.Loss,"packet-loss text","widget-secondary"),Tuple.Create(view.Detail,"text","widget-status")})
            host.Children.Add(MarkWidgetMoveRole(example?MarkDraftRole(part.Item1,part.Item2):part.Item1,part.Item3));
        PaintNetworkHealthPanel(view,example);
        return view;
    }
    void PaintNetworkHealthPanel(NetworkHealthPanel view,bool example){
        var pos=view.Placement;var ink=ThemeWidgetInk(pos);var accent=ThemeWidgetAccent(pos);
        view.Title.Text=L("Сеть","Network");view.Title.Foreground=WidgetBrush(pos,"heading",ink);
        view.Latency.Foreground=WidgetBrush(pos,"ping",accent);
        view.Loss.Foreground=WidgetBrush(pos,"packet-loss",ink);
        view.Detail.Foreground=WidgetBrush(pos,"text",ink);view.Detail.Opacity=.65;
        NetworkHealthSample sample=null;string key=NetworkHealthKey(pos);
        if(example){sample=new NetworkHealthSample();sample.Add(22);sample.Add(27);sample.Add(24);}
        else if(key.Length>0)networkHealthSamples.TryGetValue(key,out sample);
        view.Latency.Text=sample==null||!sample.Last.HasValue?"—":sample.Last.Value.ToString(UiCulture)+L(" мс"," ms");
        view.Loss.Text=L("Потери","Loss")+" · "+(sample==null?"—":sample.Loss.ToString("0.#",UiCulture)+"% · "+sample.Count.ToString(UiCulture)+" / 20");
        view.Detail.Text=example?L("Пример · ICMP","Example · ICMP"):key.Length==0?L("Укажи IP-адрес в настройках","Choose an IP address in settings"):
            sample==null?key+" · "+L("Ожидание первой проверки","Waiting for first sample"):
            sample.Last.HasValue?key+" · ICMP":key+" · "+L("Нет ответа на ICMP","No ICMP reply");
        view.Detail.ToolTip=view.Detail.Text;
    }
    void BuildNetworkHealthWidget(StackPanel host,Placement pos){
        var view=CreateNetworkHealthPanel(host,pos,false);
        if(IsDesignSelfTest||IsDesignPreview)return;
        if(!networkHealthTimerWired){
            networkHealthTimerWired=true;
            networkHealthTimer.Tick+=delegate{SampleNetworkHealth();};
            FullscreenActivityChanged+=SyncNetworkHealthTimer;
        }
        host.Loaded+=delegate{if(!networkHealthPanels.Contains(view))networkHealthPanels.Add(view);SyncNetworkHealthTimer();};
        host.Unloaded+=delegate{networkHealthPanels.Remove(view);SyncNetworkHealthTimer();};
        host.IsVisibleChanged+=delegate{SyncNetworkHealthTimer();};
    }
    NetworkHealthPanel[] VisibleNetworkPanels(){
        return networkHealthPanels.Where(x=>x.Host.IsVisible&&x.Placement.Visible&&!studioFocus).ToArray();
    }
    void SyncNetworkHealthTimer(){
        if(quitting||fullscreenPaused||IsDesignPreview||IsDesignSelfTest||VisibleNetworkPanels().Length==0)networkHealthTimer.Stop();
        else if(!networkHealthTimer.IsEnabled)networkHealthTimer.Start();
    }
    async void SampleNetworkHealth(){
        if(quitting||fullscreenPaused||networkHealthPending||ForegroundBlocksSlot())return;
        var panels=VisibleNetworkPanels();
        if(panels.Length==0){networkHealthTimer.Stop();return;}
        foreach(var panel in panels)PaintNetworkHealthPanel(panel,false);
        var allKeys=new HashSet<string>(networkHealthPanels.Select(x=>NetworkHealthKey(x.Placement)),StringComparer.Ordinal);
        foreach(string key in networkHealthSamples.Keys.Where(x=>!allKeys.Contains(x)).ToArray())networkHealthSamples.Remove(key);
        var candidates=panels.Select(x=>NetworkHealthKey(x.Placement)).Where(x=>x.Length>0).Distinct().ToArray();
        if(candidates.Length==0)return;
        string address=candidates[networkHealthIndex%candidates.Length];
        networkHealthIndex=(networkHealthIndex+1)%100000;
        var ip=NetworkHealthAddress(address);if(ip==null)return;
        networkHealthPending=true;
        var token=BackgroundWorkToken;
        long? result=null;
        try{
            using(var ping=new Ping()){
                var reply=await ping.SendPingAsync(ip,1100,networkHealthPingPayload);
                if(reply!=null&&reply.Status==IPStatus.Success)result=reply.RoundtripTime;
            }
        }catch(PingException){}catch(SocketException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        finally{networkHealthPending=false;}
        if(quitting||fullscreenPaused||token.IsCancellationRequested||ForegroundBlocksSlot())return;
        var active=VisibleNetworkPanels().Where(x=>NetworkHealthKey(x.Placement)==address).ToArray();
        if(active.Length==0)return;
        NetworkHealthSample sample;
        if(!networkHealthSamples.TryGetValue(address,out sample))networkHealthSamples[address]=sample=new NetworkHealthSample();
        sample.Add(result);foreach(var panel in active)PaintNetworkHealthPanel(panel,false);
    }
    FrameworkElement NetworkHealthWidgetPreview(Placement draft){
        var box=new StackPanel{Name="NetworkHealthPreview"};CreateNetworkHealthPanel(box,draft,true);return box;
    }
    void AddNetworkHealthOptions(StackPanel host,Placement draft,Action redraw){
        if(draft.NetworkHealth==null)draft.NetworkHealth=new NetworkHealthOptions();
        host.Children.Add(StudioTitle(L("Проверка соединения","Connection check"),14));
        var input=new TextBox{Name="NetworkHealthAddress",MaxLength=80,Text=draft.NetworkHealth.Address??"",MinHeight=27,Margin=new Thickness(0,4,0,4)};
        System.Windows.Automation.AutomationProperties.SetName(input,L("IP-адрес для проверки","Target IP address"));
        var hint=Label("",11,StudioMuted);hint.TextWrapping=TextWrapping.Wrap;
        Action apply=()=>{
            var value=input.Text.Trim();var ip=NetworkHealthAddress(value);
            if(value.Length!=0&&ip==null){draft.NetworkHealth.Address="";hint.Text=L("Адрес не распознан: запросы отключены. Нужен один IPv4 или IPv6 адрес.","Unrecognized address: probes disabled. Enter one IPv4 or IPv6 address.");if(redraw!=null)redraw();return;}
            draft.NetworkHealth.Address=ip==null?"":ip.ToString();
            hint.Text=ip==null?L("Адрес не задан: запросов нет.","No target set: no probes sent."):L("Адрес сохранится при применении настроек.","The address is staged until settings are saved.");
            if(redraw!=null)redraw();
        };
        input.LostKeyboardFocus+=delegate{apply();};
        input.KeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Enter){apply();e.Handled=true;}};
        host.Children.Add(Label(L("IP-адрес (например, адрес роутера)","IP address (for example, your router)"),12,StudioText));
        host.Children.Add(input);host.Children.Add(hint);
        var explain=Label(L("Только когда виджет виден: один короткий ICMP-запрос не чаще раза в 15 секунд. Без адреса запросов нет. Маршрут может блокировать ICMP, даже если сеть работает.","Only while the widget is visible: one small ICMP request at most every 15 seconds. No address means no requests. Some routes block ICMP even when the network works."),11,StudioMuted);
        explain.TextWrapping=TextWrapping.Wrap;host.Children.Add(explain);
    }
    void CheckNetworkHealthWidget(){
        CheckStudio(NetworkHealthAddress("192.168.1.1")!=null&&NetworkHealthAddress("::1")!=null&&NetworkHealthAddress("")==null&&
            NetworkHealthAddress("https://example.test")==null&&NetworkHealthAddress("router.local")==null&&NetworkHealthAddress("224.0.0.1")==null&&
            NetworkHealthAddress("192.168.000.1")==null&&NetworkHealthAddress("::ffff:192.168.1.1")==null,
            "Network health is opt in and accepts one literal unicast address only");
        var samples=new NetworkHealthSample();samples.Add(11);samples.Add(null);samples.Add(19);samples.Add(null);
        CheckStudio(samples.Loss==50&&samples.Last==null,"Network health counts no-response samples as loss without inventing ping");
        for(int i=0;i<20;i++)samples.Add(i);
        CheckStudio(samples.Count==20&&samples.Loss==0&&samples.Last==19,"Network health keeps only twenty recent samples");
        var native=new Placement();
        var copy=native.Draft();copy.NetworkHealth.Address="192.168.1.1";
        var restored=json.Deserialize<Placement>(json.Serialize(copy));
        var preview=NetworkHealthWidgetPreview(copy);
        CheckStudio(NetworkHealthKey(native)==""&&NetworkHealthKey(restored)=="192.168.1.1"&&
            StudioTestChildren(preview).OfType<TextBlock>().Any(x=>DraftRole(x)=="ping accent")&&
            StudioTestChildren(preview).OfType<TextBlock>().Any(x=>DraftRole(x)=="packet-loss text"),
            "Network health target is a private placement setting and its preview never probes");
    }
}
