using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public partial class Desk {
    readonly List<Action> marketChartCancellations=new List<Action>();
    void CancelMarketChart(){foreach(var cancel in marketChartCancellations.ToArray())cancel();}
    static string MarketHistoryValue(decimal rate,string quote){
        if(rate>0&&rate<.00000001m)return rate.ToString("0.#####E+0",UiCulture)+" "+quote;
        return (quote=="RUB"&&rate>=1?rate.ToString("#,0.00##",UiCulture):rate.ToString("#,0.##########",UiCulture))+" "+quote;
    }
    sealed class MarketChartView:Grid {
        public TextBlock Pair;
        public Action Stop;
        public Action<bool> SetDetail;
    }
    MarketChartView BuildMarketChart(string code,string quote,Action<string> pairChanged){
        bool crypto=MarketBook.IsCrypto(code);
        string marketQuote=crypto?"USD":MarketBook.Fiat.Contains(quote)&&quote!=code?quote:(code=="RUB"?"USD":"RUB");
        var root=new MarketChartView{Name="MarketChartPanel",ClipToBounds=true};
        root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        root.RowDefinitions.Add(new RowDefinition());
        root.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        var choice=new Grid{Margin=new Thickness(0,0,0,3)};
        choice.ColumnDefinitions.Add(new ColumnDefinition());choice.ColumnDefinitions.Add(new ColumnDefinition());
        var range=new ComboBox{Name="MarketChartRange",ItemsSource=new[]{L("7 дней","7 days"),L("30 дней","30 days"),L("90 дней","90 days"),L("Год","1 year")},SelectedIndex=1,MinHeight=27,Margin=new Thickness(0,0,3,0)};
        var styles=new[]{L("Линия","Line"),L("Область","Area"),L("Столбцы","Columns")};
        var stylesWithCandles=styles.Concat(new[]{L("Свечи","Candles")}).ToArray();
        var style=new ComboBox{Name="MarketChartStyle",ItemsSource=crypto?stylesWithCandles:styles,SelectedIndex=crypto?3:1,MinHeight=27,Margin=new Thickness(3,0,0,0)};
        System.Windows.Automation.AutomationProperties.SetName(range,L("Период графика","Chart period"));
        System.Windows.Automation.AutomationProperties.SetName(style,L("Стиль графика","Chart style"));
        choice.Children.Add(range);Grid.SetColumn(style,1);choice.Children.Add(style);root.Children.Add(choice);
        var chart=new MarketChartSurface{Name="MarketChartPlot",Visibility=Visibility.Collapsed};
        var body=new Grid();
        body.Children.Add(chart);
        var message=new DockPanel{VerticalAlignment=VerticalAlignment.Center};
        Action load=null;
        var retry=StudioButton("↻",()=>{if(load!=null)load();});retry.ToolTip=L("Повторить","Retry");
        retry.Width=28;retry.Padding=new Thickness(0);retry.MinHeight=25;retry.Margin=new Thickness(5,0,0,0);retry.Visibility=Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(retry,retry.ToolTip.ToString());
        DockPanel.SetDock(retry,Dock.Right);message.Children.Add(retry);
        var status=Label("",11,StudioText);status.TextWrapping=TextWrapping.Wrap;status.VerticalAlignment=VerticalAlignment.Center;
        message.Children.Add(status);body.Children.Add(message);
        Grid.SetRow(body,1);root.Children.Add(body);
        var source=Label("",10,StudioMuted);source.TextTrimming=TextTrimming.CharacterEllipsis;
        var info=Label("",11,StudioText);info.Margin=new Thickness(0,3,0,0);info.TextTrimming=TextTrimming.CharacterEllipsis;
        root.Pair=Label(code+" / "+marketQuote,16,StudioText);
        var legend=new StackPanel();legend.Children.Add(info);legend.Children.Add(source);
        Grid.SetRow(legend,2);root.Children.Add(legend);
        chart.Describe=detail=>{info.Text=detail;chart.ToolTip=detail;};
        chart.RateFontSize=8;
        bool detailed=false,closed=false,interrupted=false;
        CancellationTokenSource marketChartRequest=null;
        Action cancel=()=>{
            var active=marketChartRequest;marketChartRequest=null;
            if(active!=null)active.Cancel();
        };
        marketChartCancellations.Add(cancel);
        Action adapt=()=>{
            info.Visibility=ShowIf(detailed||root.ActualHeight>=105);
            source.Visibility=ShowIf(detailed||root.ActualHeight>=155);
            legend.Visibility=ShowIf(info.Visibility==Visibility.Visible||source.Visibility==Visibility.Visible);
        };
        root.SetDetail=large=>{detailed=large;chart.RateFontSize=large?11:8;chart.InvalidateVisual();adapt();};
        root.SizeChanged+=(sender,args)=>adapt();adapt();
        Action<string> changePair=pair=>{root.Pair.Text=pair;pairChanged(pair);};
        changePair(root.Pair.Text);
        var periods=new[]{7,30,90,365};
        load=async delegate{
            if(closed||range.SelectedIndex<0)return;
            if(fullscreenPaused){interrupted=true;status.Text=L("Загрузка на паузе.","Loading paused.");message.Visibility=Visibility.Visible;retry.Visibility=Visibility.Visible;return;}
            cancel();
            var active=new CancellationTokenSource();marketChartRequest=active;
            try{
                source.Text="";info.Text="";chart.Visibility=Visibility.Collapsed;retry.Visibility=Visibility.Collapsed;
                status.Text=L("Загружаем историю…","Loading history…");message.Visibility=Visibility.Visible;
                MarketHistoryResult result;
                if(IsDesignSelfTest){
                    var fixture=new DateTime(2026,1,1);
                    var points=crypto?new[]{new MarketHistoryPoint(fixture,77.4m,71m,79m,69m),
                        new MarketHistoryPoint(fixture.AddDays(1),81.8m,77m,88m,75m), new MarketHistoryPoint(fixture.AddDays(3),79.3m,81.7m,84m,77m)}:
                        new[]{new MarketHistoryPoint(fixture,77.4m),new MarketHistoryPoint(fixture.AddDays(1),81.8m),new MarketHistoryPoint(fixture.AddDays(3),79.3m)};
                    result=new MarketHistoryResult(code,marketQuote,crypto,MarketHistoryStatus.Ready,points);
                }else result=await MarketHistory.LoadAsync(code,quote,periods[range.SelectedIndex],active.Token);
                if(!ReferenceEquals(marketChartRequest,active)||active.IsCancellationRequested)return;
                changePair(result.Base+" / "+result.Quote);
                source.Text=crypto?L("Kraken · закрытые дневные свечи","Kraken · completed daily candles"):
                    L("Банк России · официальные курсы","Bank of Russia · official rates");
                if(!crypto&&result.Base!="RUB"&&result.Quote!="RUB")source.Text+=L(" · кросс-курс через RUB"," · cross-rate via RUB");
                source.ToolTip=source.Text;
                if(result.Status!=MarketHistoryStatus.Ready||result.Points==null||result.Points.Length==0){
                    status.Text=result.Status==MarketHistoryStatus.Unsupported?
                        L("Для этой валюты нет истории у источника.","This source does not cover this currency."):
                        L("Не удалось загрузить котировки за этот период.","Could not load rates for this period.");
                    retry.Visibility=ShowIf(result.Status!=MarketHistoryStatus.Unsupported);
                    return;
                }
                message.Visibility=Visibility.Collapsed;
                var available=result.HasCandles?stylesWithCandles:styles;
                if(!ReferenceEquals(style.ItemsSource,available)){
                    int prior=style.SelectedIndex;style.ItemsSource=available;style.SelectedIndex=prior>=0&&prior<available.Length?prior:1;
                }
                chart.StyleIndex=style.SelectedIndex;chart.Show(result.Points,result.Quote);chart.Visibility=Visibility.Visible;
            }catch(OperationCanceledException){if(ReferenceEquals(marketChartRequest,active)&&!active.IsCancellationRequested){status.Text=L("Источник не ответил.","The source did not respond.");retry.Visibility=Visibility.Visible;}}
            catch(Exception){if(ReferenceEquals(marketChartRequest,active)){status.Text=L("История пока недоступна.","History is temporarily unavailable.");retry.Visibility=Visibility.Visible;}}
            finally{if(ReferenceEquals(marketChartRequest,active))marketChartRequest=null;active.Dispose();}
        };
        range.SelectionChanged+=(sender,args)=>load();
        style.SelectionChanged+=(sender,args)=>{chart.StyleIndex=Math.Max(style.SelectedIndex,0);chart.RefreshDescription();};
        Action match=()=>{
            if(fullscreenPaused&&marketChartRequest!=null){interrupted=true;cancel();status.Text=L("Загрузка на паузе.","Loading paused.");message.Visibility=Visibility.Visible;}
            else if(!fullscreenPaused&&interrupted){interrupted=false;load();}
        };
        FullscreenActivityChanged+=match;
        root.Stop=()=>{if(closed)return;closed=true;FullscreenActivityChanged-=match;marketChartCancellations.Remove(cancel);cancel();};
        load();return root;
    }

    sealed class MarketChartSurface:FrameworkElement {
        MarketHistoryPoint[] data=new MarketHistoryPoint[0];
        string quote="";
        int selected=-1;
        Rect bounds=Rect.Empty;
        double chartMin,chartMax;
        public int StyleIndex=1;
        public double RateFontSize=8;
        public Action<string> Describe;
        public MarketChartSurface(){
            Focusable=true;Cursor=Cursors.Cross;
            System.Windows.Automation.AutomationProperties.SetName(this,L("История курса. Стрелки выбирают точку.","Rate history. Use the arrow keys to select a point."));
            MouseMove+=(sender,args)=>{
                if(data.Length==0||bounds.IsEmpty)return;
                var pos=args.GetPosition(this);
                if(pos.X<bounds.Left||pos.X>bounds.Right||pos.Y<bounds.Top||pos.Y>bounds.Bottom)return;
                int index=0;double distance=Double.PositiveInfinity;
                for(int i=0;i<data.Length;i++){double d=Math.Abs(At(data[i]).X-pos.X);if(d<distance){index=i;distance=d;}}
                Select(index);
            };
            MouseLeave+=(sender,args)=>{if(!IsKeyboardFocused)Select(-1);};
            MouseLeftButtonDown+=(sender,args)=>{Focus();args.Handled=true;};
            KeyDown+=(sender,args)=>{
                if(data.Length==0)return;
                if(args.Key==Key.Right)Select(selected<0?0:Math.Min(data.Length-1,selected+1));
                else if(args.Key==Key.Left)Select(selected<0?data.Length-1:Math.Max(0,selected-1));
                else if(args.Key==Key.Home)Select(0);
                else if(args.Key==Key.End)Select(data.Length-1);
                else return;
                args.Handled=true;
            };
        }
        public void Show(MarketHistoryPoint[] points,string unit){
            data=points.Where(x=>x.Rate>0).OrderBy(x=>x.Date).ToArray();quote=unit;selected=-2;Select(-1);
        }
        public void RefreshDescription(){int old=selected;selected=-2;Select(old);}
        void Select(int index){
            if(index==selected)return;selected=index;
            if(Describe!=null){
                int point=selected<0?data.Length-1:selected;
                string detail=point>=0?data[point].Date.ToString("dd MMM yyyy",UiCulture)+"  ·  "+MarketHistoryValue(data[point].Rate,quote):"";
                if(point>=0&&StyleIndex==3&&data[point].Low>0){
                    var c=data[point];
                    detail+="   ·   "+L("Откр. ","Open ")+MarketHistoryValue(c.Open,quote)+
                        "  ·  "+L("Мин. ","Low ")+MarketHistoryValue(c.Low,quote)+"  ·  "+L("Макс. ","High ")+MarketHistoryValue(c.High,quote);
                }
                Describe(detail);
                System.Windows.Automation.AutomationProperties.SetHelpText(this,detail);
            }
            InvalidateVisual();
        }
        double AtPrice(decimal rate){return bounds.Bottom-bounds.Height*((double)rate-chartMin)/(chartMax-chartMin);}
        Point At(MarketHistoryPoint point){
            var span=(data[data.Length-1].Date-data[0].Date).TotalSeconds;
            double offset=span==0?.5:(point.Date-data[0].Date).TotalSeconds/span;
            return new Point(bounds.Left+bounds.Width*offset,AtPrice(point.Rate));
        }
        FormattedText Words(string label,double size,Brush ink){
            return new FormattedText(label,UiCulture,FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,ink,VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
        protected override void OnRender(DrawingContext dc){
            var canvas=new Rect(RenderSize);if(canvas.Width<30||canvas.Height<12){bounds=Rect.Empty;return;}
            bool axes=canvas.Width>=155&&canvas.Height>=70;
            dc.DrawRoundedRectangle(StudioBase,new Pen(StudioEdge,1),canvas,8,8);
            if(data.Length==0)return;
            bool candles=StyleIndex==3&&data.All(x=>x.Low>0&&x.High>=x.Low);
            double low=(double)data.Min(x=>candles?x.Low:x.Rate),high=(double)data.Max(x=>candles?x.High:x.Rate),pad=Math.Max((high-low)*.13,Math.Max(high*.00001,1e-14));
            if(high==low)pad=Math.Max(high*.005,1e-14);
            chartMin=Math.Max(0,low-pad);chartMax=high+pad;
            double margin=axes?11:5, axisSpace=axes?RateFontSize*7+6:5;
            bounds=new Rect(margin,axes?10:4,Math.Max(1,canvas.Width-margin-axisSpace),Math.Max(1,canvas.Height-(axes?29:8)));
            if(axes)for(int i=0;i<4;i++){
                double fraction=i/3.0,y=bounds.Top+bounds.Height*fraction;
                dc.DrawLine(new Pen(StudioEdge,.75),new Point(bounds.Left,y),new Point(bounds.Right,y));
                var value=(chartMax-(chartMax-chartMin)*fraction);
                dc.DrawText(Words(value>=.001?value.ToString("0.#####",UiCulture):value.ToString("0.#E+0",UiCulture),RateFontSize,StudioMuted),new Point(bounds.Right+4,y-4));
            }
            if(axes){
                var date1=Words(data[0].Date.ToString("dd MMM",UiCulture),RateFontSize,StudioMuted);
                var date2=Words(data[data.Length-1].Date.ToString("dd MMM",UiCulture),RateFontSize,StudioMuted);
                dc.DrawText(date1,new Point(bounds.Left,bounds.Bottom+5));
                if(bounds.Width>date1.Width+date2.Width+6)dc.DrawText(date2,new Point(bounds.Right-date2.Width,bounds.Bottom+5));
            }
            var brush=StudioMint;var stroke=new Pen(brush,1.7);
            var fill=brush.Clone();fill.Opacity=.21;fill.Freeze();
            var points=data.Select(At).ToArray();
            if(candles){
                double bar=Math.Max(1,Math.Min(9,bounds.Width/Math.Max(3,data.Length)*.6));
                for(int i=0;i<points.Length;i++){
                    var row=data[i];double x=points[i].X,open=AtPrice(row.Open),close=points[i].Y;
                    Brush color=row.Rate>=row.Open?StudioMint:StudioError;
                    dc.DrawLine(new Pen(color,1),new Point(x,AtPrice(row.High)),new Point(x,AtPrice(row.Low)));
                    dc.DrawRectangle(color,null,new Rect(x-bar*.5,Math.Min(open,close),bar,Math.Max(.9,Math.Abs(close-open))));
                }
            }else if(StyleIndex==2){
                double bar=Math.Max(1,Math.Min(9,bounds.Width/Math.Max(3,data.Length)*.58));
                foreach(var point in points)dc.DrawRectangle(brush,null,new Rect(point.X-bar/2,point.Y,bar,Math.Max(.5,bounds.Bottom-point.Y)));
            }else if(points.Length>1){
                var path=new StreamGeometry();using(var f=path.Open()){
                    f.BeginFigure(points[0],false,false);
                    f.PolyLineTo(points.Skip(1).ToArray(),true,false);
                }
                if(StyleIndex==1){
                    var area=new StreamGeometry();using(var f=area.Open()){
                        f.BeginFigure(new Point(points[0].X,bounds.Bottom),true,true);
                        f.PolyLineTo(points,true,false);f.LineTo(new Point(points[points.Length-1].X,bounds.Bottom),true,false);
                    }dc.DrawGeometry(fill,null,area);
                }
                dc.DrawGeometry(null,stroke,path);
            }else dc.DrawEllipse(brush,null,points[0],3,3);
            int focus=selected<0?points.Length-1:selected;
            var mark=points[focus];if(selected>=0)dc.DrawLine(new Pen(StudioMuted,.7){DashStyle=DashStyles.Dash},new Point(mark.X,bounds.Top),new Point(mark.X,bounds.Bottom));
            dc.DrawEllipse(StudioBase,stroke,mark,3.2,3.2);
        }
    }
}
