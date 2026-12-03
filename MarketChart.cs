using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public partial class Desk {
    CancellationTokenSource marketChartRequest;
    void CancelMarketChart(){
        var running=marketChartRequest;marketChartRequest=null;
        if(running!=null)running.Cancel(); // Each request disposes after completion.
    }
    static string MarketHistoryValue(decimal rate,string quote){
        if(rate>0&&rate<.00000001m)return rate.ToString("0.#####E+0",UiCulture)+" "+quote;
        return (quote=="RUB"&&rate>=1?rate.ToString("#,0.00##",UiCulture):rate.ToString("#,0.##########",UiCulture))+" "+quote;
    }
    ScrollViewer BuildMarketChart(string code,string quote,double height){
        var box=new StackPanel{Name="MarketChartPanel"};
        var heading=StudioTitle(code,16);box.Children.Add(heading);
        var chooser=new Grid{Margin=new Thickness(0,5,0,4)};
        chooser.ColumnDefinitions.Add(new ColumnDefinition());chooser.ColumnDefinitions.Add(new ColumnDefinition());
        var range=new ComboBox{Name="MarketChartRange",ItemsSource=new[]{L("7 дней","7 days"),L("30 дней","30 days"),L("90 дней","90 days"),L("1 год","1 year")},SelectedIndex=1,MinHeight=27,Margin=new Thickness(0,0,4,0)};
        var styles=new[]{L("Линия","Line"),L("Область","Area"),L("Столбцы","Columns")};
        var stylesWithCandles=styles.Concat(new[]{L("Свечи","Candlesticks")}).ToArray();
        var style=new ComboBox{Name="MarketChartStyle",ItemsSource=styles,SelectedIndex=1,MinHeight=27,Margin=new Thickness(4,0,0,0)};
        System.Windows.Automation.AutomationProperties.SetName(range,L("Период графика","Chart period"));
        System.Windows.Automation.AutomationProperties.SetName(style,L("Стиль графика","Chart style"));
        chooser.Children.Add(range);Grid.SetColumn(style,1);chooser.Children.Add(style);box.Children.Add(chooser);
        var source=Label("",10,StudioMuted);source.TextWrapping=TextWrapping.Wrap;box.Children.Add(source);
        var status=Label("",11,StudioText);status.TextWrapping=TextWrapping.Wrap;status.Margin=new Thickness(0,4,0,0);box.Children.Add(status);
        var chart=new MarketChartSurface{Height=132,Margin=new Thickness(0,4,0,0),Name="MarketChartPlot",Visibility=Visibility.Collapsed};
        var info=Label("",11,StudioText);info.Margin=new Thickness(0,3,0,5);info.TextWrapping=TextWrapping.Wrap;
        chart.Describe=message=>info.Text=message;
        box.Children.Add(chart);box.Children.Add(info);
        Action load=null;
        var retry=StudioButton(L("Повторить","Retry"),()=>{if(load!=null)load();});
        retry.HorizontalAlignment=HorizontalAlignment.Left;retry.Visibility=Visibility.Collapsed;box.Children.Add(retry);
        var scroll=new ScrollViewer{Name="MarketChartScroll",Content=box,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=height};
        var periods=new[]{7,30,90,365};
        load=async delegate{
            if(range.SelectedIndex<0)return;
            if(fullscreenPaused){status.Text=L("Загрузка на паузе.","Loading paused.");status.Visibility=Visibility.Visible;retry.Visibility=Visibility.Visible;return;}
            CancelMarketChart();
            var active=new CancellationTokenSource();marketChartRequest=active;
            try{
                heading.Text=code;source.Text="";info.Text="";chart.Visibility=Visibility.Collapsed;retry.Visibility=Visibility.Collapsed;
                int wantedStyle=style.SelectedIndex;
                status.Text=L("Загружаем историю…","Loading history…");status.Visibility=Visibility.Visible;
                if(IsDesignSelfTest){
                    RenderMarketChartFixture(chart);
                    heading.Text=code+" / "+quote;source.Text="Fixture";status.Visibility=Visibility.Collapsed;chart.Visibility=Visibility.Visible;return;
                }
                var result=await MarketHistory.LoadAsync(code,quote,periods[range.SelectedIndex],active.Token);
                if(!ReferenceEquals(marketChartRequest,active)||active.IsCancellationRequested)return;
                heading.Text=result.Base+" / "+result.Quote;
                source.Text=result.Source=="Bank of Russia"?L("Банк России · официальные курсы","Bank of Russia · official rates"):
                    result.Source=="Kraken"?L("Kraken · закрытые дневные свечи","Kraken · completed daily candles"):result.Source??"";
                if(result.Source=="Bank of Russia"&&result.Base!="RUB"&&result.Quote!="RUB")
                    source.Text+=L(" · кросс-курс через RUB"," · cross-rate via RUB");
                if(result.Status!=MarketHistoryStatus.Ready||result.Points==null||result.Points.Length==0){
                    status.Text=result.Status==MarketHistoryStatus.Unsupported?
                        L("Для этой валюты нет истории у источника.","This source does not cover this currency."):
                        L("Не удалось загрузить котировки за этот период.","Could not load rates for this period.");
                    retry.Visibility=ShowIf(result.Status!=MarketHistoryStatus.Unsupported);
                    return;
                }
                status.Visibility=Visibility.Collapsed;
                style.ItemsSource=result.HasCandles?stylesWithCandles:styles;
                style.SelectedIndex=wantedStyle<0||wantedStyle>=style.Items.Count?1:wantedStyle;
                chart.StyleIndex=style.SelectedIndex;chart.Show(result.Points,result.Quote);chart.Visibility=Visibility.Visible;
            }catch(OperationCanceledException){if(ReferenceEquals(marketChartRequest,active)&&!active.IsCancellationRequested){status.Text=L("Источник не ответил.","The source did not respond.");retry.Visibility=Visibility.Visible;}}
            catch(Exception){if(ReferenceEquals(marketChartRequest,active)){status.Text=L("История пока недоступна.","History is temporarily unavailable.");retry.Visibility=Visibility.Visible;}}
            finally{if(ReferenceEquals(marketChartRequest,active))marketChartRequest=null;active.Dispose();}
        };
        range.SelectionChanged+=(sender,args)=>load();
        style.SelectionChanged+=(sender,args)=>{chart.StyleIndex=Math.Max(style.SelectedIndex,0);chart.InvalidateVisual();};
        bool interrupted=false;
        Action match=()=>{
            if(fullscreenPaused&&marketChartRequest!=null){interrupted=true;CancelMarketChart();status.Text=L("Загрузка на паузе.","Loading paused.");}
            else if(!fullscreenPaused&&interrupted){interrupted=false;if(scroll.IsVisible)load();else retry.Visibility=Visibility.Visible;}
        };
        scroll.Loaded+=(sender,args)=>{FullscreenActivityChanged-=match;FullscreenActivityChanged+=match;};
        scroll.Unloaded+=(sender,args)=>{FullscreenActivityChanged-=match;CancelMarketChart();};
        load();return scroll;
    }

    static void RenderMarketChartFixture(MarketChartSurface chart){
        chart.Show(new[]{new MarketHistoryPoint(new DateTime(2026,1,1),77.4m),
            new MarketHistoryPoint(new DateTime(2026,1,2),81.8m),new MarketHistoryPoint(new DateTime(2026,1,4),79.3m)},"RUB");
    }

    sealed class MarketChartSurface:FrameworkElement {
        MarketHistoryPoint[] data=new MarketHistoryPoint[0];
        string quote="";
        int selected=-1;
        Rect bounds=Rect.Empty;
        double chartMin,chartMax;
        public int StyleIndex=1;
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
        void Select(int index){
            if(index==selected)return;selected=index;
            if(Describe!=null){
                int point=selected<0?data.Length-1:selected;
                string detail=point>=0?data[point].Date.ToString("dd MMM yyyy",UiCulture)+"  ·  "+MarketHistoryValue(data[point].Rate,quote):"";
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
            var canvas=new Rect(RenderSize);if(canvas.Width<85||canvas.Height<50)return;
            dc.DrawRoundedRectangle(StudioBase,new Pen(StudioEdge,1),canvas,8,8);
            if(data.Length==0)return;
            bool candles=StyleIndex==3&&data.All(x=>x.Low>0&&x.High>=x.Low);
            double low=(double)data.Min(x=>candles?x.Low:x.Rate),high=(double)data.Max(x=>candles?x.High:x.Rate),pad=Math.Max((high-low)*.13,Math.Max(high*.00001,1e-14));
            if(high==low)pad=Math.Max(high*.005,1e-14);
            chartMin=Math.Max(0,low-pad);chartMax=high+pad;
            bounds=new Rect(12,9,Math.Max(45,canvas.Width-73),Math.Max(24,canvas.Height-30));
            for(int i=0;i<4;i++){
                double fraction=i/3.0,y=bounds.Top+bounds.Height*fraction;
                dc.DrawLine(new Pen(StudioEdge,.75),new Point(bounds.Left,y),new Point(bounds.Right,y));
                var value=(chartMax-(chartMax-chartMin)*fraction);
                dc.DrawText(Words(value>=.001?value.ToString("0.#####",UiCulture):value.ToString("0.#E+0",UiCulture),8,StudioMuted),new Point(bounds.Right+4,y-4));
            }
            var date1=Words(data[0].Date.ToString("dd MMM",UiCulture),8,StudioMuted);
            var date2=Words(data[data.Length-1].Date.ToString("dd MMM",UiCulture),8,StudioMuted);
            dc.DrawText(date1,new Point(bounds.Left,bounds.Bottom+5));
            if(bounds.Width>date1.Width+date2.Width+6)dc.DrawText(date2,new Point(bounds.Right-date2.Width,bounds.Bottom+5));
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
