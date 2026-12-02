using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public sealed class MarketOptions {
    public string Source="USD";
    public decimal Amount=1m;
    public string[] Targets={"EUR","RUB","BYN","UAH","KZT","TRY","BTC","ETH","TON"};
    public bool ShowUpdated=true;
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
    TextBox liveMarketAmount;
    ComboBox liveMarketSource;
    TextBlock liveMarketStatus,liveMarketHeader;
    Button liveMarketRefresh;
    MarketOptions marketApplied;
    bool changingMarketFields;

    static readonly string[] marketCodes=MarketBook.Fiat.Concat(MarketBook.Crypto).Distinct().ToArray();
    static string[] MarketCodes(){return marketCodes;}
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
    static string FormatMarketAmount(decimal value){return value.ToString("0.################",UiCulture);}
    static string FormatMarketRate(decimal value,string code){
        if(value==0m)return "0";
        var abs=Math.Abs(value);
        bool crypto=MarketBook.Crypto.Contains(code);
        if(abs<.000000000001m)return value.ToString("0.####E+0",UiCulture);
        if(abs<.001m)return value.ToString("0.############",UiCulture);
        if(crypto||abs<1m)return value.ToString("#,0.########",UiCulture);
        return value.ToString("#,0.00##",UiCulture);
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
        var options=MarketSettings(pos);
        marketApplied=null;
        var head=new DockPanel{Margin=new Thickness(0,0,0,6)};
        var refresh=StudioButton("↻",()=>RequestMarketRefresh(true));
        refresh.Width=26;refresh.Height=24;refresh.MinHeight=22;refresh.Padding=new Thickness(0);refresh.Margin=new Thickness(3,0,0,0);
        refresh.ToolTip=L("Обновить котировки","Refresh rates");
        System.Windows.Automation.AutomationProperties.SetName(refresh,refresh.ToolTip.ToString());
        DockPanel.SetDock(refresh,Dock.Right);head.Children.Add(refresh);liveMarketRefresh=refresh;
        var title=StudioTitle(L("Курсы валют","Exchange rates"),16);
        title.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));liveMarketHeader=title;head.Children.Add(title);host.Children.Add(head);
        var row=new DockPanel{Margin=new Thickness(0,0,0,4)};
        liveMarketSource=NewMarketSource(ValidMarketCode(options.Source,"USD"));liveMarketSource.Name="MarketLiveSource";
        liveMarketSource.Margin=new Thickness(6,0,0,0);DockPanel.SetDock(liveMarketSource,Dock.Right);row.Children.Add(liveMarketSource);
        liveMarketAmount=NewMarketAmount(options.Amount);liveMarketAmount.Name="MarketLiveAmount";row.Children.Add(liveMarketAmount);host.Children.Add(row);
        liveMarketRows=new System.Windows.Controls.Primitives.UniformGrid{Name="MarketLiveRows",Columns=2};
        var scroll=new ScrollViewer{Content=liveMarketRows,MaxHeight=275,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        host.Children.Add(scroll);
        liveMarketStatus=Label("",10,ThemeWidgetAccent(pos));liveMarketStatus.Name="MarketLiveStatus";liveMarketStatus.TextWrapping=TextWrapping.Wrap;
        liveMarketStatus.Margin=new Thickness(1,4,1,0);host.Children.Add(liveMarketStatus);
        liveMarketAmount.TextChanged+=(s,e)=>{if(!changingMarketFields)PaintMarketsWidget(pos);};
        Action commit=()=>{
            if(changingMarketFields)return;
            decimal amount;
            var model=MarketSettings(pos);
            if(!TryMarketAmount(liveMarketAmount.Text,out amount)){liveMarketAmount.Text=FormatMarketAmount(model.Amount);return;}
            if(model.Amount==amount)return;model.Amount=amount;Save();
        };
        liveMarketAmount.LostKeyboardFocus+=(s,e)=>commit();
        liveMarketAmount.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Enter){commit();e.Handled=true;}};
        liveMarketSource.SelectionChanged+=(s,e)=>{
            if(changingMarketFields||liveMarketSource.SelectedItem==null)return;
            string source=(string)liveMarketSource.SelectedItem;
            var model=MarketSettings(pos);
            if(source!=model.Source){model.Source=source;Save();RequestMarketRefresh();}
            PaintMarketsWidget(pos);
        };
        PaintMarketsWidget(pos);
    }
    void PaintMarketsWidget(Placement pos){
        if(liveMarketRows==null)return;
        var options=MarketSettings(pos);
        if(!ReferenceEquals(marketApplied,options)){
            marketApplied=options;changingMarketFields=true;
            liveMarketAmount.Text=FormatMarketAmount(options.Amount);
            liveMarketSource.SelectedItem=ValidMarketCode(options.Source,"USD");
            changingMarketFields=false;
        }
        decimal amount;
        var hasAmount=TryMarketAmount(liveMarketAmount.Text,out amount);
        PaintMarketRows(liveMarketRows,pos,options,hasAmount?(decimal?)amount:null,(string)liveMarketSource.SelectedItem??"USD");
        liveMarketHeader.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));
        liveMarketStatus.Foreground=WidgetBrush(pos,"market-status",ThemeWidgetAccent(pos));
        liveMarketStatus.ToolTip=L("Валюты: Банк России. Криптовалюты: Kraken. Значения справочные.","Fiat: Bank of Russia. Crypto: Kraken. Indicative rates.");
        liveMarketStatus.Text=hasAmount?MarketQuoteStatus(options,(string)liveMarketSource.SelectedItem??"USD"):L("Введите сумму от 0 до 1 трлн.","Enter a value between 0 and 1 trillion.");
        liveMarketStatus.Visibility=ShowIf(!String.IsNullOrEmpty(liveMarketStatus.Text));
    }
    string MarketQuoteStatus(MarketOptions options,string source){
        var targets=MarketTargets(options).Where(x=>x!=source).ToArray();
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
    void PaintMarketRows(System.Windows.Controls.Primitives.UniformGrid rows,Placement pos,MarketOptions options,decimal? amount,string source){
        rows.Columns=options.Columns==1?1:2;
        rows.Children.Clear();
        var nameInk=WidgetBrush(pos,"market-code",ThemeWidgetAccent(pos));
        var valueInk=WidgetBrush(pos,"market-value",ThemeWidgetInk(pos));
        foreach(string code in MarketTargets(options).Where(c=>c!=source)){
            decimal result=0m;
            bool present=amount.HasValue&&marketBook.TryConvert(amount.Value,source,code,out result);
            var line=new DockPanel{LastChildFill=true,Margin=new Thickness(0,1,0,1)};
            var name=Label(code,11,nameInk);name.FontWeight=FontWeights.SemiBold;name.Width=31;
            DockPanel.SetDock(name,Dock.Left);line.Children.Add(name);
            var value=Label(present?FormatMarketRate(result,code):"—",13,valueInk);value.TextAlignment=TextAlignment.Right;
            value.FontWeight=FontWeights.SemiBold;
            value.ToolTip=present?value.Text+" "+code:L("Для этой пары нет курса","No rate for this pair");
            if(present)value.MinWidth=26;
            double gap=rows.Columns==2?4:0;
            line.Children.Add(value);rows.Children.Add(new Border{Child=line,BorderBrush=StudioEdge,BorderThickness=new Thickness(0,0,0,1),Margin=new Thickness(gap,0,gap,0)});
        }
        if(rows.Children.Count==0)rows.Children.Add(Label(L("Добавьте валюты в настройках","Choose target currencies in Settings"),11,nameInk));
    }
    FrameworkElement MarketsWidgetPreview(Placement draft){
        var options=MarketSettings(draft);
        string source=ValidMarketCode(options.Source,"USD");
        var body=new StackPanel{Width=220};
        var header=StudioTitle(L("Курсы валют","Exchange rates"),16);
        header.Foreground=WidgetBrush(draft,"heading",ThemeWidgetInk(draft));body.Children.Add(header);
        body.Children.Add(Label(FormatMarketAmount(options.Amount)+"  "+source,12,ThemeWidgetInk(draft)));
        var rows=new System.Windows.Controls.Primitives.UniformGrid{Name="MarketPreviewRows",MaxHeight=170,ClipToBounds=true};body.Children.Add(rows);
        PaintMarketRows(rows,draft,options,options.Amount,source);
        string status=MarketQuoteStatus(options,source);
        if(!String.IsNullOrEmpty(status)){
            var note=Label(status,10,WidgetBrush(draft,"market-status",ThemeWidgetAccent(draft)));
            note.TextWrapping=TextWrapping.Wrap;note.Margin=new Thickness(0,4,0,0);body.Children.Add(note);
        }
        return body;
    }
    void CheckMarketWidget(){
        var fixture=new Placement();
        var options=MarketSettings(fixture);
        decimal amount;
        CheckStudio(TryMarketAmount("1,025",out amount)&&amount==1.025m&&!TryMarketAmount("-5",out amount),"Currency input accepts decimal comma without accepting negative amounts");
        CheckStudio(FormatMarketRate(.000012m,"BTC").Replace(',','.')=="0.000012","Tiny crypto values remain distinguishable from zero");
        var result=MarketsWidgetPreview(fixture);
        var grid=StudioTestChildren(result).OfType<System.Windows.Controls.Primitives.UniformGrid>().Single(x=>x.Name=="MarketPreviewRows");
        CheckStudio(grid.Columns==2&&grid.Children.Count==9,"Converter starts at one USD and all nine requested targets in two columns");
        var panel=new StackPanel();
        AddMarketOptions(panel,fixture,()=>{});
        StudioTestChildren(panel).OfType<ComboBox>().Single(x=>x.Name=="MarketSettingsColumns").SelectedIndex=0;
        StudioTestChildren(panel).OfType<ComboBox>().Single(x=>x.Name=="MarketSettingsSource").SelectedItem="BTC";
        StudioTestChildren(panel).OfType<TextBox>().Single(x=>x.Name=="MarketSettingsAmount").Text="12.50";
        var copy=json.Deserialize<MarketOptions>(json.Serialize(options.Copy()));
        CheckStudio(copy.Columns==1&&copy.Source=="BTC"&&copy.Amount==12.5m&&copy.Targets.Contains("BYN"),"Custom converter settings persist");
    }
    void AddMarketOptions(StackPanel box,Placement draft,Action redraw){
        var options=MarketSettings(draft);
        if(options.Targets==null)options.Targets=new MarketOptions().Targets;
        box.Children.Add(StudioTitle(L("Конвертация","Conversion"),15));
        box.Children.Add(Label(L("Исходная валюта","From currency"),12,StudioMuted));
        var source=NewMarketSource(ValidMarketCode(options.Source,"USD"));source.Name="MarketSettingsSource";box.Children.Add(source);
        source.SelectionChanged+=(s,e)=>{if(source.SelectedItem!=null){options.Source=(string)source.SelectedItem;redraw();}};
        box.Children.Add(Label(L("Сумма","Amount"),12,StudioMuted));
        var amount=NewMarketAmount(options.Amount);amount.Name="MarketSettingsAmount";box.Children.Add(amount);
        amount.TextChanged+=(s,e)=>{decimal value;if(TryMarketAmount(amount.Text,out value)){options.Amount=value;redraw();}};
        box.Children.Add(Label(L("Расположение","Result layout"),12,StudioMuted));
        var columns=new ComboBox{Name="MarketSettingsColumns",Margin=new Thickness(0,0,0,5)};
        columns.Items.Add(L("Один столбец","One column"));columns.Items.Add(L("Два столбца","Two columns"));columns.SelectedIndex=options.Columns==1?0:1;box.Children.Add(columns);
        columns.SelectionChanged+=(s,e)=>{if(columns.SelectedIndex>=0){options.Columns=columns.SelectedIndex+1;redraw();}};
        box.Children.Add(StudioTitle(L("Показывать курсы","Show rates for"),14));
        var hint=Label(L("Выберите валюты и криптовалюты. Исходная валюта не дублируется в списке.","Pick fiat currencies and cryptocurrencies. The source is not repeated."),11,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);
        foreach(var group in new[]{MarketBook.Fiat,MarketBook.Crypto}){
            bool crypto=ReferenceEquals(group,MarketBook.Crypto);
            box.Children.Add(Label(crypto?L("Криптовалюты","Cryptocurrencies"):L("Валюты","Fiat currencies"),11,StudioMuted));
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=3,Margin=new Thickness(0,0,0,5)};box.Children.Add(grid);
            foreach(string code in group){
                string captured=code;
                var check=new CheckBox{Content=code,IsChecked=options.Targets.Contains(code),Foreground=StudioText,Margin=new Thickness(0,2,5,2)};
                check.Tag=code;grid.Children.Add(check);
                Action change=()=>{
                    var targets=options.Targets.ToList();
                    if(check.IsChecked==true){if(!targets.Contains(captured))targets.Add(captured);}
                    else targets.RemoveAll(x=>x==captured);
                    options.Targets=targets.ToArray();redraw();
                };
                check.Checked+=(s,e)=>change();check.Unchecked+=(s,e)=>change();
            }
        }
        var time=Option(box,L("Показывать время котировок","Show rate time"),options.ShowUpdated);
        time.Checked+=(s,e)=>{options.ShowUpdated=true;redraw();};time.Unchecked+=(s,e)=>{options.ShowUpdated=false;redraw();};
    }
}
