using System;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public sealed class MarketOptions {
    public string Source="USD",PinnedSource="";
    public decimal Amount=1m;
    public string[] Targets={"EUR","RUB","BYN","UAH","KZT","TRY","BTC","ETH","TON"};
    public bool ShowUpdated=true,ShowUsd=true;
    public int Columns=2;
    public MarketOptions Copy(){
        var copy=(MarketOptions)MemberwiseClone();
        copy.Targets=Targets==null?new string[0]:(string[])Targets.Clone();
        return copy;
    }
}
public partial class Desk {
    static readonly decimal MarketMaxAmount=1000000000000m;
    System.Windows.Controls.Primitives.UniformGrid liveMarketRows;
    readonly Dictionary<string,MarketCell> liveMarketCells=new Dictionary<string,MarketCell>(StringComparer.Ordinal);
    TextBlock liveMarketStatus,liveMarketHeader;
    StackPanel liveMarketHost,liveMarketHome;
    ContentControl liveMarketMode;
    Button liveMarketSettings,liveMarketRefresh,liveMarketExpand;
    Window liveMarketWindow,marketDetailWindow;
    MarketChartView activeMarketChart;
    MarketOptions marketApplied;
    string marketEditingCode;
    bool changingMarketFields;
    sealed class MarketCell {
        public Border Surface;
        public TextBox Amount;
        public TextBlock CodeLabel;
        public Button History;
    }

    static readonly string[] marketCodes=MarketBook.Fiat.Concat(MarketBook.Crypto).Distinct().ToArray();
    static string[] MarketCodes(){return marketCodes;}
    static string[] MarketCellCodes(MarketOptions options){
        var first=options.ShowUsd?new[]{"USD"}:new string[0];
        var pinned=String.IsNullOrEmpty(options.PinnedSource)?new string[0]:new[]{ValidMarketCode(options.PinnedSource,"USD")};
        return first.Concat(MarketTargets(options).Where(x=>x!="USD")).Concat(pinned).Concat(new[]{ValidMarketCode(options.Source,"USD")}).Distinct().ToArray();
    }
    static string ValidMarketCode(string code,string fallback){
        return MarketCodes().Contains(code??"")?code:fallback;
    }
    static MarketOptions MarketSettings(Placement pos){return pos.Markets??(pos.Markets=new MarketOptions());}
    static string[] MarketTargets(MarketOptions options){
        return (options.Targets??new MarketOptions().Targets).Where(x=>MarketCodes().Contains(x??"")).Distinct().ToArray();
    }
    static bool TryMarketAmount(string text,out decimal amount){
        amount=0;
        return !String.IsNullOrWhiteSpace(text)&&decimal.TryParse(text.Trim().Replace(',','.'),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out amount)&&
            amount>=0&&amount<=MarketMaxAmount;
    }
    static string FormatMarketAmount(decimal value){return value.ToString("0.############################",UiCulture);}
    static string FormatMarketRate(decimal value,string code){
        if(value==0m)return "0";
        var abs=Math.Abs(value);
        bool crypto=MarketBook.Crypto.Contains(code);
        if(abs<.000000000001m)return value.ToString("0.####E+0",UiCulture);
        if(abs<.001m)return value.ToString("0.############",UiCulture);
        if(crypto||abs<1m)return value.ToString("#,0.########",UiCulture);
        return value.ToString("#,0.00##",UiCulture);
    }
    static string FormatMarketCell(decimal value,string code){
        if(value>0&&value<.000001m)return value.ToString("0.############################",UiCulture);
        var display=FormatMarketRate(value,code);string group=UiCulture.NumberFormat.NumberGroupSeparator;
        return String.IsNullOrEmpty(group)?display:display.Replace(group,"");
    }

    static ComboBox NewMarketSource(string source){
        var chooser=new ComboBox{MinWidth=72,MinHeight=29,ItemsSource=MarketCodes(),SelectedItem=source};
        System.Windows.Automation.AutomationProperties.SetName(chooser,L("Исходная валюта","Source currency"));
        return chooser;
    }
    static TextBox NewMarketAmount(decimal amount){
        var field=new TextBox{Text=FormatMarketAmount(amount),MinHeight=29,VerticalContentAlignment=VerticalAlignment.Center,MaxLength=30};
        System.Windows.Automation.AutomationProperties.SetName(field,L("Сумма для конвертации","Amount to convert"));
        return field;
    }
    void BuildMarketsWidget(StackPanel host,Placement pos){
        marketApplied=null;marketEditingCode=null;liveMarketHost=host;
        var head=new DockPanel{Margin=new Thickness(0,0,0,8)};
        liveMarketSettings=StudioButton("⚙",()=>{if(liveMarketMode.Content!=null)CloseMarketMode();else ShowMarketQuickSettings(pos);});
        liveMarketSettings.Name="MarketQuickSettings";liveMarketSettings.Width=32;liveMarketSettings.Height=27;liveMarketSettings.MinHeight=25;
        liveMarketSettings.Padding=new Thickness(0);liveMarketSettings.Margin=new Thickness(3,0,0,0);
        liveMarketSettings.ToolTip=L("Настроить список валют","Edit currency list");
        System.Windows.Automation.AutomationProperties.SetName(liveMarketSettings,liveMarketSettings.ToolTip.ToString());
        DockPanel.SetDock(liveMarketSettings,Dock.Right);head.Children.Add(MarkWidgetMoveRole(liveMarketSettings,"widget-action-0"));
        liveMarketExpand=StudioButton("↗",OpenDetailedMarketChart);liveMarketExpand.Name="MarketChartExpand";
        liveMarketExpand.Width=32;liveMarketExpand.Height=27;liveMarketExpand.MinHeight=25;liveMarketExpand.Padding=new Thickness(0);
        liveMarketExpand.Margin=new Thickness(3,0,0,0);liveMarketExpand.Visibility=Visibility.Collapsed;
        liveMarketExpand.ToolTip=L("Подробнее: открыть большой график","Details: open a larger chart");
        System.Windows.Automation.AutomationProperties.SetName(liveMarketExpand,liveMarketExpand.ToolTip.ToString());
        DockPanel.SetDock(liveMarketExpand,Dock.Right);head.Children.Add(MarkWidgetMoveRole(liveMarketExpand,"widget-action-2"));
        liveMarketRefresh=StudioButton("↻",()=>RequestMarketRefresh(true));
        liveMarketRefresh.Width=26;liveMarketRefresh.Height=26;liveMarketRefresh.MinHeight=24;liveMarketRefresh.Padding=new Thickness(0);liveMarketRefresh.Margin=new Thickness(3,0,0,0);
        liveMarketRefresh.ToolTip=L("Обновить котировки","Refresh rates");
        System.Windows.Automation.AutomationProperties.SetName(liveMarketRefresh,liveMarketRefresh.ToolTip.ToString());
        DockPanel.SetDock(liveMarketRefresh,Dock.Right);head.Children.Add(MarkWidgetMoveRole(liveMarketRefresh,"widget-action-1"));
        liveMarketHeader=StudioTitle(L("Курсы валют","Exchange rates"),16);liveMarketHeader.VerticalAlignment=VerticalAlignment.Center;
        liveMarketHeader.TextTrimming=TextTrimming.CharacterEllipsis;head.Children.Add(MarkWidgetMoveRole(liveMarketHeader,"widget-heading"));host.Children.Add(head);
        liveMarketHome=new StackPanel();host.Children.Add(liveMarketHome);
        liveMarketRows=new System.Windows.Controls.Primitives.UniformGrid{Name="MarketLiveRows",Columns=2};
        var scroll=new ScrollViewer{Content=liveMarketRows,MaxHeight=288,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        liveMarketHome.Children.Add(scroll);
        liveMarketStatus=Label("",10,ThemeWidgetAccent(pos));liveMarketStatus.Name="MarketLiveStatus";liveMarketStatus.TextWrapping=TextWrapping.Wrap;
        liveMarketStatus.Margin=new Thickness(1,4,1,0);liveMarketHome.Children.Add(MarkWidgetMoveRole(liveMarketStatus,"widget-status"));
        liveMarketMode=new ContentControl{Name="MarketInlineMode",Visibility=Visibility.Collapsed,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        host.Children.Add(liveMarketMode);
        host.Loaded+=(sender,args)=>{
            if(liveMarketWindow!=null)return;
            liveMarketWindow=Window.GetWindow(host);
            if(liveMarketWindow==null)return;
            liveMarketWindow.SizeChanged+=(o,e)=>ResizeMarketMode();
            liveMarketWindow.IsVisibleChanged+=(o,e)=>{if(!liveMarketWindow.IsVisible)CloseMarketMode();};
        };
        host.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.Escape&&liveMarketMode.Content!=null){
            var focused=Keyboard.FocusedElement as ComboBox;if(focused!=null&&focused.IsDropDownOpen)return;
            CloseMarketMode();liveMarketSettings.Focus();args.Handled=true;
        }};
        PaintMarketsWidget(pos);
    }
    double MarketModeHeight(){
        var wnd=liveMarketWindow; if(wnd==null)tiles.TryGetValue("markets",out wnd);
        if(wnd==null)return 215;
        var h=wnd.ActualHeight>0?wnd.ActualHeight:wnd.Height;
        var frame=wnd.Content as Border;var transform=frame==null?null:frame.LayoutTransform as ScaleTransform;
        double zoom=ContentZoom(liveMarketHost), frameScale=transform==null?1:transform.ScaleY;
        if(Double.IsNaN(h)||Double.IsInfinity(h)||frameScale<=0||zoom<=0)return 215;
        var padding=frame==null?26:frame.Padding.Top+frame.Padding.Bottom+frame.BorderThickness.Top+frame.BorderThickness.Bottom;
        return Math.Max(43,(h/frameScale-padding)/zoom-39);
    }
    void ResizeMarketMode(){
        var view=liveMarketMode==null?null:liveMarketMode.Content as FrameworkElement;
        if(view is MarketChartView)view.Height=MarketModeHeight();
        else if(view is ScrollViewer)view.MaxHeight=MarketModeHeight();
    }
    void OpenMarketMode(FrameworkElement view){
        liveMarketHome.Visibility=Visibility.Collapsed;liveMarketRefresh.Visibility=Visibility.Collapsed;liveMarketMode.Visibility=Visibility.Visible;
        liveMarketSettings.Content="←";liveMarketSettings.ToolTip=L("К списку валют","Back to rates");
        System.Windows.Automation.AutomationProperties.SetName(liveMarketSettings,liveMarketSettings.ToolTip.ToString());
        liveMarketMode.Content=view;ResizeMarketMode();
    }
    void CloseMarketMode(){
        var view=activeMarketChart;activeMarketChart=null;
        if(view!=null)view.Stop();
        if(marketDetailWindow!=null)marketDetailWindow.Close();
        if(liveMarketMode==null||liveMarketMode.Content==null)return;
        liveMarketMode.Content=null;liveMarketMode.Visibility=Visibility.Collapsed;liveMarketHome.Visibility=Visibility.Visible;liveMarketRefresh.Visibility=Visibility.Visible;
        liveMarketExpand.Visibility=Visibility.Collapsed;liveMarketHeader.Text=L("Курсы валют","Exchange rates");
        liveMarketSettings.Content="⚙";liveMarketSettings.ToolTip=L("Настроить список валют","Edit currency list");
        System.Windows.Automation.AutomationProperties.SetName(liveMarketSettings,liveMarketSettings.ToolTip.ToString());
    }
    static void SetMarketTarget(MarketOptions options,string code,bool enabled){
        if(code=="USD"){options.ShowUsd=enabled;if(!enabled&&options.PinnedSource==code)options.PinnedSource="";return;}
        var targets=MarketTargets(options).Where(x=>x!=code).ToList();
        if(enabled){if(MarketTargets(options).Contains(code))return;targets.Add(code);}
        else if(options.PinnedSource==code)options.PinnedSource="";
        options.Targets=targets.ToArray();
    }
    void ShowMarketQuickSettings(Placement pos){
        var box=new StackPanel{Name="MarketInlineSettings"};
        box.Children.Add(StudioTitle(L("Валюты на виджете","Currencies on the widget"),14));
        var opts=MarketSettings(pos);
        var hint=Label(L("Изменения применяются сразу. Текущая валюта остаётся, пока не введёте сумму в другой.","Changes apply immediately. The active currency stays until you enter an amount in another."),10,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new Thickness(0,3,0,6);box.Children.Add(hint);
        foreach(var group in new[]{MarketBook.Fiat,MarketBook.Crypto}){
            bool crypto=ReferenceEquals(group,MarketBook.Crypto);
            box.Children.Add(Label(crypto?L("Криптовалюты","Cryptocurrencies"):L("Валюты","Fiat currencies"),11,StudioMuted));
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,3,0,5)};box.Children.Add(grid);
            foreach(string code in group){
                var key=code;var check=Option(grid,key,key=="USD"?opts.ShowUsd:MarketTargets(opts).Contains(key));
                check.Name="MarketQuickCurrency";check.Tag=key;check.Foreground=StudioText;
                Action apply=()=>{
                    SetMarketTarget(opts,key,check.IsChecked==true);
                    PaintMarketsWidget(pos);if(!IsDesignSelfTest){Save();if(check.IsChecked==true)RequestMarketRefresh();}
                };
                check.Checked+=(sender,args)=>apply();check.Unchecked+=(sender,args)=>apply();
            }
        }
        OpenMarketMode(new ScrollViewer{Content=box,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
    }
    void ShowMarketHistory(Placement pos,string code){
        CloseMarketMode();
        var quote=ValidMarketCode(MarketSettings(pos).Source,"USD");
        activeMarketChart=BuildMarketChart(code,quote,pair=>liveMarketHeader.Text=pair);
        OpenMarketMode(activeMarketChart);liveMarketExpand.Visibility=Visibility.Visible;
    }
    void OpenDetailedMarketChart(){
        var plot=activeMarketChart;
        if(plot==null)return;
        if(marketDetailWindow!=null){if(!IsDesignSelfTest)marketDetailWindow.Activate();return;}
        var placeholder=Label(L("График открыт отдельно.","Chart is open in another window."),11,StudioMuted);
        placeholder.TextWrapping=TextWrapping.Wrap;liveMarketMode.Content=placeholder;
        plot.Height=Double.NaN;plot.SetDetail(true);
        var work=SystemParameters.WorkArea;
        var detail=new Window{Name="MarketDetailWindow",Title=L("График валюты","Currency chart"),Width=Math.Min(1020,work.Width*.88),
            Height=Math.Min(650,work.Height*.85),MinWidth=Math.Min(420,work.Width*.88),MinHeight=Math.Min(330,work.Height*.85),
            ShowInTaskbar=false,WindowStartupLocation=WindowStartupLocation.CenterOwner,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.CanResizeWithGrip,Background=StudioBase};
        if(liveMarketWindow!=null&&liveMarketWindow.IsVisible)detail.Owner=liveMarketWindow;
        else detail.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        marketDetailWindow=detail;
        var card=new DockPanel{Margin=new Thickness(20)};
        var head=new DockPanel{Margin=new Thickness(0,0,0,11)};DockPanel.SetDock(head,Dock.Top);card.Children.Add(head);
        var close=StudioButton(L("Закрыть","Close"),detail.Close);DockPanel.SetDock(close,Dock.Right);head.Children.Add(close);
        plot.Pair.FontSize=22;plot.Pair.FontWeight=FontWeights.SemiBold;plot.Pair.VerticalAlignment=VerticalAlignment.Center;
        MouseButtonEventHandler drag=(sender,args)=>{if(detail.IsVisible&&args.LeftButton==MouseButtonState.Pressed){detail.DragMove();args.Handled=true;}};plot.Pair.MouseLeftButtonDown+=drag;
        head.Children.Add(plot.Pair);
        card.Children.Add(plot);detail.Content=card;
        detail.PreviewKeyDown+=(sender,args)=>{
            if(args.Key!=Key.Escape)return;
            var focused=Keyboard.FocusedElement as ComboBox;if(focused!=null&&focused.IsDropDownOpen)return;
            args.Handled=true;detail.Close();
        };
        detail.Closed+=(sender,args)=>{
            marketDetailWindow=null;plot.Pair.MouseLeftButtonDown-=drag;card.Children.Remove(plot);head.Children.Remove(plot.Pair);detail.Content=null;
            if(ReferenceEquals(activeMarketChart,plot)){plot.SetDetail(false);liveMarketMode.Content=plot;ResizeMarketMode();}
        };
        if(!IsDesignSelfTest)detail.Show();
    }
    static readonly Dictionary<string,DrawingImage> marketBadges=new Dictionary<string,DrawingImage>();
    static Rect SymbolRect(double x,double y,double w,double h){return new Rect(x,y,w,h);}
    static void SymbolFill(DrawingContext dc,string color,double x,double y,double w,double h){
        dc.DrawRectangle(ColorBrush(color),null,SymbolRect(x,y,w,h));
    }
    static void SymbolPolygon(DrawingContext dc,string color,params double[] xy){
        var g=new StreamGeometry();
        using(var path=g.Open()){
            path.BeginFigure(new Point(xy[0],xy[1]),true,true);
            for(int i=2;i<xy.Length;i+=2)path.LineTo(new Point(xy[i],xy[i+1]),true,false);
        }
        dc.DrawGeometry(ColorBrush(color),null,g);
    }
    static void SymbolStar(DrawingContext dc,string color,double x,double y,double outer,double inner){
        var vertices=new double[20];
        for(int i=0;i<10;i++){
            double a=(i*.2-.5)*Math.PI,d=(i%2==0?outer:inner);
            vertices[2*i]=x+Math.Cos(a)*d;vertices[2*i+1]=y+Math.Sin(a)*d;
        }
        SymbolPolygon(dc,color,vertices);
    }
    static void SymbolLetters(DrawingContext dc,string text,string color,double fontSize){
        var f=new FormattedText(text,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI Symbol"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal),
            fontSize,ColorBrush(color));
        dc.DrawText(f,new Point((24-f.Width)/2,(16-f.Height)/2-.3));
    }
    static void SymbolHorizontal(DrawingContext dc,params string[] colors){
        double size=16.0/colors.Length;
        for(int i=0;i<colors.Length;i++)SymbolFill(dc,colors[i],0,i*size,24,size);
    }
    static void SymbolVertical(DrawingContext dc,params string[] colors){
        double size=24.0/colors.Length;
        for(int i=0;i<colors.Length;i++)SymbolFill(dc,colors[i],i*size,0,size,16);
    }
    static void SymbolCross(DrawingContext dc,string background,string cross,string outline=null){
        SymbolFill(dc,background,0,0,24,16);
        if(outline!=null){SymbolFill(dc,outline,6,0,5,16);SymbolFill(dc,outline,0,5.5,24,5);}
        SymbolFill(dc,cross,7,0,3,16);SymbolFill(dc,cross,0,6.5,24,3);
    }
    static void SymbolUnionJack(DrawingContext dc){
        SymbolFill(dc,"#1D2B69",0,0,24,16);
        SymbolPolygon(dc,"#FFFFFF",0,0,3,0,24,13,24,16,21,16,0,3);
        SymbolPolygon(dc,"#FFFFFF",21,0,24,0,24,3,3,16,0,16,0,13);
        SymbolPolygon(dc,"#BD3546",0,0,1,0,24,15,24,16,23,16,0,1);
        SymbolPolygon(dc,"#BD3546",23,0,24,0,24,1,1,16,0,16,0,15);
        SymbolFill(dc,"#FFFFFF",9.5,0,5,16);SymbolFill(dc,"#FFFFFF",0,5.5,24,5);
        SymbolFill(dc,"#BD3546",10.5,0,3,16);SymbolFill(dc,"#BD3546",0,6.5,24,3);
    }
    static void PaintMarketBadge(DrawingContext dc,string code){
        const string white="#FFFFFF",red="#C53748",blue="#2358AA",green="#27844F",yellow="#F9CE4D";
        switch(code){
            case "USD":
                SymbolFill(dc,white,0,0,24,16);
                for(int i=0;i<7;i++)SymbolFill(dc,red,0,i*32.0/13,24,16.0/13);
                SymbolFill(dc,"#24366B",0,0,10.2,8.65);
                for(int j=0;j<5;j++)for(int i=0;i<5;i++)dc.DrawEllipse(Brushes.White,null,new Point(1.1+i*1.86+(j%2)*.35,1+j*1.62),.32,.32);
                break;
            case "EUR":
                SymbolFill(dc,"#1847A2",0,0,24,16);
                for(int i=0;i<12;i++){double angle=i*Math.PI/6;SymbolStar(dc,yellow,12+Math.Cos(angle)*4.6,8+Math.Sin(angle)*4.6,.87,.36);}
                break;
            case "RUB":SymbolHorizontal(dc,white,"#3749A5","#CD3348");break;
            case "BYN":
                SymbolFill(dc,"#C83143",0,0,24,16);SymbolFill(dc,"#27884F",0,10.5,24,5.5);SymbolFill(dc,white,0,0,3.4,16);
                for(int i=0;i<5;i++){double y=i*3.5;SymbolPolygon(dc,red,0,y+1.25,1.65,y,3.3,y+1.25,1.65,y+2.5);}
                break;
            case "UAH":SymbolHorizontal(dc,"#1F69B9",yellow);break;
            case "KZT":
                SymbolFill(dc,"#20A8BA",0,0,24,16);
                for(int i=0;i<5;i++)SymbolStar(dc,yellow,2.6,2+i*3.1,1.15,.46);
                dc.DrawEllipse(ColorBrush(yellow),null,new Point(13,6.5),3.05,3.05);
                for(int i=0;i<10;i++){double a=i*Math.PI/5;dc.DrawEllipse(ColorBrush(yellow),null,new Point(13+Math.Cos(a)*3.9,6.5+Math.Sin(a)*3.9),.43,.43);}
                SymbolPolygon(dc,yellow,6,10.4,10.5,12,13,11.5,15.5,12,20,10.4,17,13.3,13,14.2,9,13.3);
                break;
            case "TRY":
                SymbolFill(dc,"#C62F3F",0,0,24,16);
                dc.DrawEllipse(Brushes.White,null,new Point(9.8,8),4.9,4.9);
                dc.DrawEllipse(ColorBrush("#C62F3F"),null,new Point(11.1,7.9),3.7,3.7);
                SymbolStar(dc,white,16.1,8,2.3,.9);break;
            case "GBP":SymbolUnionJack(dc);break;
            case "CHF":
                SymbolFill(dc,red,0,0,24,16);SymbolFill(dc,white,10.3,3,3.4,10);SymbolFill(dc,white,7,6.3,10,3.4);break;
            case "JPY":
                SymbolFill(dc,white,0,0,24,16);dc.DrawEllipse(ColorBrush(red),null,new Point(12,8),4.3,4.3);break;
            case "CNY":
                SymbolFill(dc,red,0,0,24,16);SymbolStar(dc,yellow,5.6,4.7,3.25,1.2);
                for(int i=0;i<4;i++)SymbolStar(dc,yellow,9.3+(i%2),2+i*1.8,.82,.36);break;
            case "CAD":
                SymbolVertical(dc,red,white,red);SymbolPolygon(dc,red,12,3,12.8,6,14.3,5.75,13.5,7.85,15.1,7.55,14.4,10,12.4,10.6,12.35,13,11.65,13,11.6,10.6,9.6,10,8.9,7.55,10.5,7.85,9.7,5.75,11.2,6);break;
            case "AUD":
                SymbolFill(dc,"#24366B",0,0,24,16);
                dc.PushTransform(new ScaleTransform(.49,.48));SymbolUnionJack(dc);dc.Pop();
                SymbolStar(dc,white,6,11.5,1.5,.55);SymbolStar(dc,white,19.5,5,1.2,.45);SymbolStar(dc,white,18,9,1.2,.45);SymbolStar(dc,white,21,10,1.1,.45);SymbolStar(dc,white,19.5,13,1.1,.45);break;
            case "PLN":SymbolHorizontal(dc,white,"#CE3B55");break;
            case "GEL":
                SymbolFill(dc,white,0,0,24,16);SymbolFill(dc,red,10.75,0,2.5,16);SymbolFill(dc,red,0,6.75,24,2.5);
                foreach(double x in new[]{6.0,18.0})foreach(double y in new[]{3.5,12.5}){SymbolFill(dc,red,x-1.6,y-.45,3.2,.9);SymbolFill(dc,red,x-.45,y-1.6,.9,3.2);}
                break;
            case "AMD":SymbolHorizontal(dc,red,blue,"#E99E4A");break;
            case "UZS":
                SymbolHorizontal(dc,"#339DCC",white,"#45A55F");SymbolFill(dc,red,0,4.9,24,.55);SymbolFill(dc,red,0,10.45,24,.55);
                dc.DrawEllipse(Brushes.White,null,new Point(4,2.45),1.4,1.4);dc.DrawEllipse(ColorBrush("#339DCC"),null,new Point(4.7,2.4),1.2,1.2);break;
            case "AED":SymbolHorizontal(dc,green,white,"#25272C");SymbolFill(dc,red,0,0,6,16);break;
            case "INR":SymbolHorizontal(dc,"#E69455",white,green);dc.DrawEllipse(null,new Pen(ColorBrush(blue),.65),new Point(12,8),2,2);SymbolFill(dc,blue,11.65,6,0.7,4);SymbolFill(dc,blue,10,7.65,4,.7);break;
            case "BRL":SymbolFill(dc,green,0,0,24,16);SymbolPolygon(dc,yellow,2.3,8,12,1.6,21.7,8,12,14.4);dc.DrawEllipse(ColorBrush(blue),null,new Point(12,8),3.4,3.4);SymbolPolygon(dc,white,8.8,7.2,15.2,8.55,15.1,9.35,8.7,8);break;
            case "KRW":SymbolFill(dc,white,0,0,24,16);dc.DrawEllipse(ColorBrush(red),null,new Point(12,8),3.5,3.5);dc.PushClip(new RectangleGeometry(SymbolRect(8.5,8,7,3.5)));dc.DrawEllipse(ColorBrush(blue),null,new Point(12,8),3.5,3.5);dc.Pop();
                foreach(double x in new[]{4.0,17.0})foreach(double y in new[]{3.3,10.6})for(int i=0;i<3;i++)SymbolFill(dc,"#232832",x,y+i*.85,2.9,.45);break;
            case "SEK":SymbolCross(dc,"#2B6DB0",yellow);break;
            case "NOK":SymbolCross(dc,"#B62D46","#24417A",white);break;
            case "SGD":
                SymbolHorizontal(dc,red,white);dc.DrawEllipse(Brushes.White,null,new Point(5.1,4),2.6,2.6);dc.DrawEllipse(ColorBrush(red),null,new Point(6.15,3.9),2.15,2.15);
                for(int i=0;i<5;i++){double a=i*Math.PI*2/5;SymbolStar(dc,white,8.5+Math.Cos(a)*1.72,4+Math.Sin(a)*1.72,.63,.26);}break;
            case "HKD":
                SymbolFill(dc,red,0,0,24,16);for(int i=0;i<5;i++){double a=i*Math.PI*2/5;dc.DrawEllipse(Brushes.White,null,new Point(12+Math.Cos(a)*2.1,8+Math.Sin(a)*2.1),1.37,1.1);}break;
            case "BTC":
                dc.DrawEllipse(ColorBrush("#F49727"),null,new Point(12,8),8,8);SymbolLetters(dc,"B",white,10);
                SymbolFill(dc,white,10.3,2.7,.72,10.6);SymbolFill(dc,white,12.4,2.7,.72,10.6);break;
            case "ETH":
                dc.DrawEllipse(ColorBrush("#5965A9"),null,new Point(12,8),8,8);
                SymbolPolygon(dc,"#FFFFFF",12,2.1,8.3,8.1,12,9.9,15.7,8.1);
                SymbolPolygon(dc,"#BEC7FA",12,2.1,12,9.9,15.7,8.1);
                SymbolPolygon(dc,"#D8DDFC",8.3,9.15,12,10.9,15.7,9.15,12,13.7);break;
            case "TON":
                dc.DrawEllipse(ColorBrush("#189BDC"),null,new Point(12,8),8,8);
                var pen=new Pen(Brushes.White,1.15){LineJoin=PenLineJoin.Round};
                dc.DrawGeometry(null,pen,Geometry.Parse("M 7.1,4.6 L 16.9,4.6 L 12,13 Z M 12,5 L 12,12.7"));break;
            default:
                dc.DrawRoundedRectangle(ColorBrush(MarketBook.Crypto.Contains(code)?"#3C4773":"#32495B"),null,SymbolRect(0,0,24,16),4,4);
                SymbolLetters(dc,code,white,7.2);break;
        }
    }
    static DrawingImage MarketBadgeDrawing(string code){
        DrawingImage image;
        if(marketBadges.TryGetValue(code,out image))return image;
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.DrawRectangle(Brushes.Transparent,null,SymbolRect(0,0,24,16));
            dc.PushClip(new RectangleGeometry(SymbolRect(0,0,24,16),3,3));PaintMarketBadge(dc,code);dc.Pop();
        }
        image=new DrawingImage(drawing);image.Freeze();marketBadges[code]=image;
        return image;
    }
    static Image NewMarketBadge(string code){
        var image=new Image{Source=MarketBadgeDrawing(code),Width=24,Height=16,Stretch=Stretch.Fill,Margin=new Thickness(5,0,0,0),VerticalAlignment=VerticalAlignment.Center};
        image.ToolTip=code;
        System.Windows.Automation.AutomationProperties.SetName(image,code);return image;
    }

    MarketCell NewMarketCell(string code,Placement pos,bool editable,Action<string> edited,Action<string,bool> committed,Action<string> openHistory=null){
        int slot=Array.IndexOf(MarketCodes(),code);
        var badge=NewMarketBadge(code);
        var label=Label(code,9,WidgetBrush(pos,"market-code",ThemeWidgetAccent(pos)));
        label.Name="MarketCurrencyCode";label.HorizontalAlignment=HorizontalAlignment.Center;label.Margin=new Thickness(0,0,0,0);label.FontWeight=FontWeights.SemiBold;
        var symbol=new StackPanel{Width=29,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
        badge.Margin=new Thickness(0);symbol.Children.Add(MarkWidgetMoveRole(badge,IndexedMoveRole("widget-detail-",slot)));symbol.Children.Add(MarkWidgetMoveRole(label,IndexedMoveRole("widget-label-",slot)));
        var line=new DockPanel{LastChildFill=true};
        Button history=null;
        if(editable){
            history=StudioButton("",()=>{if(openHistory!=null)openHistory(code);else ShowMarketHistory(pos,code);});history.Name="MarketCurrencyHistory";history.Tag=code;
            history.Content=symbol;history.Foreground=StudioText;history.Background=StudioPanel;history.Padding=new Thickness(2,2,2,2);
            history.Margin=new Thickness(1,0,0,0);history.MinHeight=29;history.Height=31;history.Width=33;
            history.ToolTip=L("История курса ","Rate history for ")+code;
            System.Windows.Automation.AutomationProperties.SetName(history,history.ToolTip.ToString());
            DockPanel.SetDock(history,Dock.Right);line.Children.Add(history);
        }else{DockPanel.SetDock(symbol,Dock.Right);line.Children.Add(symbol);}
        var amount=NewMarketAmount(0m);amount.Name="MarketCellAmount";amount.Tag=code;amount.IsReadOnly=!editable;
        amount.Background=Brushes.Transparent;amount.Foreground=WidgetBrush(pos,"market-value",ThemeWidgetInk(pos));
        amount.BorderThickness=new Thickness(0);amount.FontSize=13;amount.FontWeight=FontWeights.SemiBold;
        amount.Padding=new Thickness(0,0,2,0);amount.Margin=new Thickness(0);
        amount.MinHeight=30;amount.MaxLength=32;amount.Focusable=editable;
        System.Windows.Automation.AutomationProperties.SetName(amount,L("Сумма в ","Amount in ")+code);
        System.Windows.Automation.AutomationProperties.SetHelpText(amount,L("Измени сумму, чтобы пересчитать остальные валюты.","Edit an amount to convert all other currencies."));
        line.Children.Add(MarkWidgetMoveRole(amount,IndexedMoveRole("widget-value-",slot)));
        var surface=new Border{Tag=code,Child=line,Margin=new Thickness(2,0,2,5),Padding=new Thickness(6,1,3,1),
            BorderBrush=StudioEdge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Background=ColorBrush("#33141C25")};
        if(editable){
            amount.GotKeyboardFocus+=(sender,args)=>{surface.BorderBrush=WidgetBrush(pos,"market-code",ThemeWidgetAccent(pos));amount.SelectAll();};
            amount.LostKeyboardFocus+=(sender,args)=>committed(code,false);
            amount.TextChanged+=(sender,args)=>edited(code);
            amount.PreviewKeyDown+=(sender,args)=>{
                if(args.Key==Key.Enter){committed(code,false);args.Handled=true;}
                else if(args.Key==Key.Escape){committed(code,true);args.Handled=true;}
            };
        }
        return new MarketCell{Surface=surface,Amount=amount,CodeLabel=label,History=history};
    }
    void CommitMarketCell(Placement pos,string code,bool cancel){
        if(changingMarketFields)return;
        var options=MarketSettings(pos);decimal amount;
        if(marketEditingCode!=code){PaintMarketsWidget(pos);return;}
        marketEditingCode=null;
        if(!cancel&&liveMarketCells.ContainsKey(code)&&TryMarketAmount(liveMarketCells[code].Amount.Text,out amount)){
            bool changed=options.Source!=code||options.Amount!=amount;
            if(options.Source!="USD"&&!MarketTargets(options).Contains(options.Source)&&String.IsNullOrEmpty(options.PinnedSource))options.PinnedSource=ValidMarketCode(options.Source,"USD");
            options.Source=code;options.Amount=amount;
            if(changed&&!IsDesignSelfTest)Save();
        }
        PaintMarketsWidget(pos);
    }
    void RebuildMarketsGrid(Placement pos,MarketOptions options){
        marketApplied=options;marketEditingCode=null;changingMarketFields=true;
        liveMarketRows.Columns=options.Columns==1?1:2;liveMarketRows.Children.Clear();liveMarketCells.Clear();
        foreach(string code in MarketCellCodes(options)){
            var cell=NewMarketCell(code,pos,true,changed=>{
                if(changingMarketFields)return;
                marketEditingCode=changed;
                PaintMarketsWidget(pos);
                RequestMarketRefresh();
            },(changed,cancel)=>CommitMarketCell(pos,changed,cancel));
            liveMarketCells[code]=cell;liveMarketRows.Children.Add(cell.Surface);
        }
        changingMarketFields=false;
    }
    void UpdateMarketCell(MarketCell cell,Placement pos,string code,string source,decimal? amount,bool keepInput){
        cell.Surface.BorderBrush=keepInput||cell.Amount.IsKeyboardFocusWithin||code==source?WidgetBrush(pos,"market-code",ThemeWidgetAccent(pos)):StudioEdge;
        cell.Amount.Foreground=WidgetBrush(pos,"market-value",ThemeWidgetInk(pos));
        cell.CodeLabel.Foreground=WidgetBrush(pos,"market-code",ThemeWidgetAccent(pos));
        if(keepInput)return;
        decimal? converted=null;
        if(amount.HasValue){
            if(code==source)converted=amount.Value;
            else {decimal value;if(marketBook.TryConvert(amount.Value,source,code,out value))converted=value;}
        }
        string display=converted.HasValue?(code==source?FormatMarketAmount(converted.Value):FormatMarketCell(converted.Value,code)):"—";
        if(cell.Amount.Text!=display)cell.Amount.Text=display;
        cell.Amount.ToolTip=converted.HasValue?FormatMarketAmount(converted.Value)+" "+code:
            L("Нет курса. Можно ввести сумму вручную.","No rate. You can enter an amount directly.");
    }
    void PaintMarketsWidget(Placement pos){
        if(liveMarketRows==null)return;
        var options=MarketSettings(pos);
        if(!ReferenceEquals(marketApplied,options)||!MarketCellCodes(options).SequenceEqual(liveMarketRows.Children.OfType<Border>().Select(x=>(string)x.Tag)))
            RebuildMarketsGrid(pos,options);
        var source=marketEditingCode??ValidMarketCode(options.Source,"USD");
        decimal parsed;
        decimal? amount=marketEditingCode==null?(decimal?)options.Amount:
            TryMarketAmount(liveMarketCells[source].Amount.Text,out parsed)?(decimal?)parsed:null;
        changingMarketFields=true;
        try{
            foreach(var cell in liveMarketCells)UpdateMarketCell(cell.Value,pos,cell.Key,source,amount,marketEditingCode==cell.Key);
            liveMarketHeader.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));
            liveMarketStatus.Foreground=WidgetBrush(pos,"market-status",ThemeWidgetAccent(pos));
            liveMarketStatus.ToolTip=L("Валюты: Банк России. Криптовалюты: Kraken. Значения справочные.","Fiat: Bank of Russia. Crypto: Kraken. Indicative rates.");
            liveMarketStatus.Text=amount.HasValue?MarketQuoteStatus(options,source):L("Введите сумму от 0 до 1 трлн.","Enter a value between 0 and 1 trillion.");
            liveMarketStatus.Visibility=ShowIf(!String.IsNullOrEmpty(liveMarketStatus.Text));
        }finally{changingMarketFields=false;}
    }
    string MarketQuoteStatus(MarketOptions options,string source){
        var targets=MarketCellCodes(options).Where(x=>x!=source).ToArray();
        bool needsCrypto=MarketBook.Crypto.Contains(source)||targets.Any(x=>MarketBook.Crypto.Contains(x));
        bool needsFiat=(MarketBook.Fiat.Contains(source)||targets.Any(x=>MarketBook.Fiat.Contains(x)))&&targets.Length>0;
        var notes=new System.Collections.Generic.List<string>();
        if(needsFiat){
            if(!marketBook.FiatAt.HasValue)notes.Add(L("Валюты: нет данных","Fiat: unavailable"));
            else if(options.ShowUpdated)notes.Add(L("Валюты: ","Fiat: ")+marketBook.FiatAt.Value.ToString("dd MMM",UiCulture));
        }
        if(needsCrypto){
            if(!marketBook.CryptoAt.HasValue)notes.Add(L("Крипто: нет данных","Crypto: unavailable"));
            else if(options.ShowUpdated)notes.Add(L("Крипто: ","Crypto: ")+marketBook.CryptoAt.Value.LocalDateTime.ToString("dd MMM HH:mm",UiCulture));
        }
        return String.Join(" · ",notes);
    }
    FrameworkElement MarketsWidgetPreview(Placement draft){
        var options=MarketSettings(draft);
        string source=ValidMarketCode(options.Source,"USD");
        var body=new StackPanel{Width=255};
        var header=StudioTitle(L("Курсы валют","Exchange rates"),16);
        header.Foreground=WidgetBrush(draft,"heading",ThemeWidgetInk(draft));
        var headingRow=new DockPanel{Margin=new Thickness(0,0,0,8)};
        foreach(var action in new[]{Tuple.Create("⚙",0),Tuple.Create("↻",1)}){
            var glyph=Label(action.Item1,13,ThemeWidgetInk(draft));
            glyph.HorizontalAlignment=HorizontalAlignment.Center;glyph.VerticalAlignment=VerticalAlignment.Center;
            var control=new Border{Child=glyph,CornerRadius=new CornerRadius(5),Background=StudioPanel,
                Width=action.Item2==0?32:26,Height=27,Margin=new Thickness(3,0,0,0)};
            DockPanel.SetDock(control,Dock.Right);headingRow.Children.Add(MarkWidgetMoveRole(control,IndexedMoveRole("widget-action-",action.Item2)));
        }
        headingRow.Children.Add(MarkWidgetMoveRole(MarkDraftRole(header,"heading text"),"widget-heading"));body.Children.Add(headingRow);
        var rows=new System.Windows.Controls.Primitives.UniformGrid{Name="MarketPreviewRows",Columns=options.Columns==1?1:2,MaxHeight=240,ClipToBounds=true};
        body.Children.Add(rows);
        foreach(string code in MarketCellCodes(options)){
            var cell=NewMarketCell(code,draft,false,null,null);UpdateMarketCell(cell,draft,code,source,options.Amount,false);rows.Children.Add(cell.Surface);
        }
        string status=MarketQuoteStatus(options,source);
        if(!String.IsNullOrEmpty(status)){
            var note=Label(status,10,WidgetBrush(draft,"market-status",ThemeWidgetAccent(draft)));
            note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,4,0,0);body.Children.Add(MarkWidgetMoveRole(MarkDraftRole(note,"market-status accent"),"widget-status"));
        }
        return body;
    }
    void CheckMarketWidget(){
        var fixture=new Placement();var options=MarketSettings(fixture);decimal amount;
        CheckStudio(TryMarketAmount("1,025",out amount)&&amount==1.025m&&!TryMarketAmount("-5",out amount),"Currency input accepts decimal comma without accepting negative amounts");
        CheckStudio(FormatMarketRate(.000012m,"BTC").Replace(',','.')=="0.000012","Tiny crypto values remain distinguishable from zero");
        var result=MarketsWidgetPreview(fixture);
        var grid=StudioTestChildren(result).OfType<System.Windows.Controls.Primitives.UniformGrid>().Single(x=>x.Name=="MarketPreviewRows");
        var badges=StudioTestChildren(grid).OfType<Image>().ToArray();
        CheckStudio(grid.Columns==2&&grid.Children.Count==10&&badges.Length==10&&badges.All(i=>i.Source is DrawingImage)&&
            badges.Select(x=>x.Source).Distinct().Count()==10,"Two columns render all ten recognizable offline badges starting with USD");
        var panel=new StackPanel();AddMarketOptions(panel,fixture,()=>{});
        StudioTestChildren(panel).OfType<ComboBox>().Single(x=>x.Name=="MarketSettingsColumns").SelectedIndex=0;
        StudioTestChildren(panel).OfType<ComboBox>().Single(x=>x.Name=="MarketSettingsSource").SelectedItem="BTC";
        StudioTestChildren(panel).OfType<TextBox>().Single(x=>x.Name=="MarketSettingsAmount").Text="12.50";
        var copy=json.Deserialize<MarketOptions>(json.Serialize(options.Copy()));
        CheckStudio(copy.Columns==1&&copy.Source=="BTC"&&copy.Amount==12.5m&&copy.Targets.Contains("BYN"),"Custom converter settings persist");
        var live=p.Layout["markets"];var oldOptions=live.Markets;
        live.Markets=new MarketOptions();
        try{
            marketBook.LoadSelfTestQuotes();
            PaintMarketsWidget(live);
            string order=String.Join(",",liveMarketRows.Children.OfType<Border>().Select(c=>(string)c.Tag));
            var eur=liveMarketCells["EUR"].Amount;var usd=liveMarketCells["USD"].Amount;
            eur.Text="3.125";eur.CaretIndex=2;PaintMarketsWidget(live);
            CheckStudio(ReferenceEquals(eur,liveMarketCells["EUR"].Amount)&&eur.CaretIndex==2&&eur.Text=="3.125",
                "Recalculation keeps the edited input instance, exact text and caret");
            decimal usdAmount;
            CheckStudio(TryMarketAmount(usd.Text,out usdAmount)&&Math.Abs(usdAmount-3.90625m)<=.00005m&&liveMarketCells["BYN"].Amount.Text=="—"&&live.Markets.Source=="USD",
                "Editing EUR updates USD immediately and an unavailable currency does not become zero");
            CommitMarketCell(live,"EUR",false);
            CheckStudio(live.Markets.Source=="EUR"&&live.Markets.Amount==3.125m&&order==String.Join(",",liveMarketRows.Children.OfType<Border>().Select(c=>(string)c.Tag)),
                "Committing another base retains its precise amount and keeps the row order");
            live.Markets=live.Markets.Copy();PaintMarketsWidget(live);
            CheckStudio(liveMarketCells["EUR"].Amount.Text.Replace(',','.')=="3.125"&&order==String.Join(",",liveMarketRows.Children.OfType<Border>().Select(c=>(string)c.Tag)),
                "Reopening restores the new base without moving currency cards");
            liveMarketSettings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var usdChoice=StudioTestChildren(liveMarketMode).OfType<CheckBox>().Single(x=>Equals(x.Tag,"USD"));usdChoice.IsChecked=false;
            var gbp=StudioTestChildren(liveMarketMode).OfType<CheckBox>().Single(x=>Equals(x.Tag,"GBP"));gbp.IsChecked=true;
            CheckStudio(liveMarketHome.Visibility==Visibility.Collapsed&&liveMarketCells.ContainsKey("GBP")&&!liveMarketCells.ContainsKey("USD")&&live.Markets.Source=="EUR",
                "Inline settings add and remove currencies without resetting the conversion base");
            liveMarketSettings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var target=liveMarketCells["EUR"].History;
            CheckStudio(InteractiveResizeTarget(target),"The flag button bypasses widget resize/move gestures");
            target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var series=StudioTestChildren(liveMarketMode).OfType<MarketChartSurface>().Single();
            var newerStyle=StudioTestChildren(liveMarketMode).OfType<ComboBox>().Single(x=>x.Name=="MarketChartStyle");
            CheckStudio(newerStyle.SelectedIndex==1&&newerStyle.Items.Count==3,"Fiat keeps the area graph, with no manufactured candles");
            newerStyle.SelectedIndex=2;
            series.Measure(new Size(230,132));series.Arrange(new Rect(0,0,230,132));
            var pixels=new System.Windows.Media.Imaging.RenderTargetBitmap(230,132,96,96,PixelFormats.Pbgra32);pixels.Render(series);
            CheckStudio(series.StyleIndex==2&&series.Visibility==Visibility.Visible&&liveMarketHome.Visibility==Visibility.Collapsed,
                "Flag opens a history chart in the same widget with selectable plot style");
            CheckStudio(!StudioTestChildren(result).OfType<Button>().Any(),"Settings preview contains no active chart or settings buttons");
            CloseMarketMode();
            liveMarketCells["BTC"].History.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var compact=activeMarketChart;
            compact.Height=67;compact.Measure(new Size(200,67));compact.Arrange(new Rect(0,0,200,67));
            var cryptoPlot=StudioTestChildren(compact).OfType<MarketChartSurface>().Single();
            var cryptoStyle=StudioTestChildren(compact).OfType<ComboBox>().Single(x=>x.Name=="MarketChartStyle");
            var cryptoPeriod=StudioTestChildren(compact).OfType<ComboBox>().Single(x=>x.Name=="MarketChartRange");
            CheckStudio(cryptoStyle.SelectedIndex==3&&cryptoPlot.StyleIndex==3&&cryptoPlot.RenderSize.Height>22&&
                !StudioTestChildren(compact).OfType<ScrollViewer>().Any(),"Genuine crypto candlesticks are default and fit the compact chart without scrolling");
            cryptoPeriod.SelectedIndex=2;cryptoStyle.SelectedIndex=0;
            liveMarketExpand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(marketDetailWindow!=null&&!marketDetailWindow.IsVisible&&marketDetailWindow.Width>480&&Double.IsNaN(compact.Height)&&
                StudioTestChildren(marketDetailWindow).Contains(cryptoPlot)&&cryptoPeriod.SelectedIndex==2&&cryptoStyle.SelectedIndex==0,
                "Details moves the same chart to a larger view, preserving range and chart style");
            marketDetailWindow.Close();
            CheckStudio(ReferenceEquals(liveMarketMode.Content,compact)&&!Double.IsNaN(compact.Height),"Closing details returns to the compact chart");
            CloseMarketMode();
        }finally{CloseMarketMode();live.Markets=oldOptions;PaintMarketsWidget(live);}
    }
    void AddMarketOptions(StackPanel box,Placement draft,Action redraw){
        var options=MarketSettings(draft);
        if(options.Targets==null)options.Targets=new MarketOptions().Targets;
        box.Children.Add(StudioTitle(L("Конвертация","Conversion"),15));
        box.Children.Add(Label(L("Исходная валюта","From currency"),12,StudioMuted));
        var source=NewMarketSource(ValidMarketCode(options.Source,"USD"));source.Name="MarketSettingsSource";box.Children.Add(source);
        source.SelectionChanged+=(s,e)=>{
            var code=source.SelectedItem as string;
            if(code==null)return;
            options.Source=code;options.PinnedSource=code=="USD"||MarketTargets(options).Contains(code)?"":code;redraw();
        };
        box.Children.Add(Label(L("Сумма","Amount"),12,StudioMuted));
        var amount=NewMarketAmount(options.Amount);amount.Name="MarketSettingsAmount";box.Children.Add(amount);
        amount.TextChanged+=(s,e)=>{decimal value;if(TryMarketAmount(amount.Text,out value)){options.Amount=value;redraw();}};
        box.Children.Add(Label(L("Расположение","Result layout"),12,StudioMuted));
        var columns=new ComboBox{Name="MarketSettingsColumns",Margin=new Thickness(0,0,0,5)};
        columns.Items.Add(L("Один столбец","One column"));columns.Items.Add(L("Два столбца","Two columns"));columns.SelectedIndex=options.Columns==1?0:1;box.Children.Add(columns);
        columns.SelectionChanged+=(s,e)=>{if(columns.SelectedIndex>=0){options.Columns=columns.SelectedIndex+1;redraw();}};
        box.Children.Add(StudioTitle(L("Показывать курсы","Show rates for"),14));
        var hint=Label(L("Выберите валюты и криптовалюты. Базой может быть любая ячейка.","Pick fiat currencies and cryptocurrencies. Any field can be the base."),11,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);
        foreach(var group in new[]{MarketBook.Fiat,MarketBook.Crypto}){
            bool crypto=ReferenceEquals(group,MarketBook.Crypto);
            box.Children.Add(Label(crypto?L("Криптовалюты","Cryptocurrencies"):L("Валюты","Fiat currencies"),11,StudioMuted));
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,0,0,5)};box.Children.Add(grid);
            foreach(string code in group){
                string captured=code;
                var check=new CheckBox{Content=code,IsChecked=code=="USD"?options.ShowUsd:MarketTargets(options).Contains(code),Foreground=StudioText,Margin=new Thickness(0,2,5,2)};
                check.Tag=code;grid.Children.Add(check);
                Action change=()=>{
                    SetMarketTarget(options,captured,check.IsChecked==true);redraw();
                };
                check.Checked+=(s,e)=>change();check.Unchecked+=(s,e)=>change();
            }
        }
        var time=Option(box,L("Показывать время котировок","Show rate time"),options.ShowUpdated);
        time.Checked+=(s,e)=>{options.ShowUpdated=true;redraw();};time.Unchecked+=(s,e)=>{options.ShowUpdated=false;redraw();};
    }
}
