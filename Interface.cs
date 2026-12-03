using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Automation;
using System.Windows.Threading;
using System.Web.Script.Serialization;

public partial class Desk {
    static readonly ControlTemplate buttonSkin=(ControlTemplate)XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Name='surface' CornerRadius='9' Background='{TemplateBinding Background}' BorderBrush='#50677A' BorderThickness='1' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='surface' Property='Background' Value='#426375'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='surface' Property='Background' Value='#244454'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='surface' Property='BorderBrush' Value='#A3F0DB'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='surface' Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    static void Glyph(Button b,string label,string data){
        var path=new System.Windows.Shapes.Path {Data=Geometry.Parse(data),Stroke=Brushes.White,StrokeThickness=1.7,StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Stretch=Stretch.Uniform,Width=15,Height=15};
        b.Content=path;b.Width=36;b.Height=32;b.Padding=new Thickness(7);b.ToolTip=label;AutomationProperties.SetName(b,label);
    }
    const string playShape="M4,2 L14,8 4,14 Z",pauseShape="M5,2 L5,14 M11,2 L11,14";
    static bool InteractiveResizeTarget(DependencyObject target){
        while(target!=null){
            if(target is System.Windows.Controls.Primitives.ButtonBase||target is System.Windows.Controls.Primitives.Thumb||target is Slider||
               target is System.Windows.Controls.Primitives.TextBoxBase||target is InkCanvas||target is DrawingInput)return true;
            if(target is Window)return false;
            if(target is FrameworkContentElement)target=((FrameworkContentElement)target).Parent;
            else if(target is Visual||target is System.Windows.Media.Media3D.Visual3D)target=VisualTreeHelper.GetParent(target);
            else return false;
        }
        return false;
    }
    static Point LimitTilePosition(Rect screen,Size size,Point proposed){
        // Keep a small handle visible on all four sides, including above the desktop.
        double xGrip=Math.Min(36,Math.Min(size.Width,screen.Width)),yGrip=Math.Min(36,Math.Min(size.Height,screen.Height));
        double left=Double.IsNaN(proposed.X)?screen.Left:proposed.X;
        double top=Double.IsNaN(proposed.Y)?screen.Top:proposed.Y;
        return new Point(Bound(left,screen.Left+xGrip-size.Width,screen.Right-xGrip),
            Bound(top,screen.Top+yGrip-size.Height,screen.Bottom-yGrip));
    }
    // Layered WPF windows pass input through pixels whose composed alpha is zero.
    // A one-byte alpha floor preserves a visually transparent surface while editing.
    static readonly SolidColorBrush widgetDragBackdrop=CreateWidgetDragBackdrop();
    static SolidColorBrush CreateWidgetDragBackdrop(){
        var brush=new SolidColorBrush(Color.FromArgb(1,0,0,0));brush.Freeze();return brush;
    }
    static void RefreshWidgetPointerSurface(string id,Window window,Placement pos){
        var next=pos.Locked?Brushes.Transparent:widgetDragBackdrop;
        if(!ReferenceEquals(window.Background,next))window.Background=next;
        RefreshCanvasDecorationPointer(id,window,pos);
    }
    static Point ResizeEdgeDirections(Point local,Size bounds){
        double left=Math.Max(0,local.X),right=Math.Max(0,bounds.Width-local.X);
        double top=Math.Max(0,local.Y),bottom=Math.Max(0,bounds.Height-local.Y);
        bool corner=Math.Min(left,right)<=23&&Math.Min(top,bottom)<=23;
        double grip=corner?23:10;
        return new Point(left<=grip?-1:right<=grip?1:0,top<=grip?-1:bottom<=grip?1:0);
    }
    void MoveWidget(Window window,Border surface,Placement placement){
        Point pointer=new Point(),position=new Point();Matrix toDips=Matrix.Identity;
        bool moved=false;
        window.MouseLeftButtonDown+=(sender,args)=>{
            if(placement.Locked||window.IsMouseCaptured||InteractiveResizeTarget(args.OriginalSource as DependencyObject))return;
            var presentation=PresentationSource.FromVisual(window);
            if(presentation==null||presentation.CompositionTarget==null)return;
            pointer=window.PointToScreen(args.GetPosition(window));position=new Point(window.Left,window.Top);
            toDips=presentation.CompositionTarget.TransformFromDevice;moved=false;
            if(surface.CaptureMouse()){window.Cursor=Cursors.SizeAll;args.Handled=true;}
        };
        window.MouseMove+=(sender,args)=>{
            if(!surface.IsMouseCaptured)return;
            if(args.LeftButton!=MouseButtonState.Pressed||placement.Locked){surface.ReleaseMouseCapture();return;}
            var difference=toDips.Transform(window.PointToScreen(args.GetPosition(window))-pointer);
            if(!moved&&Math.Abs(difference.X)<SystemParameters.MinimumHorizontalDragDistance&&Math.Abs(difference.Y)<SystemParameters.MinimumVerticalDragDistance)return;
            moved=true;
            var next=LimitTilePosition(RealLayoutBounds(),new Size(Math.Max(1,window.ActualWidth),Math.Max(1,window.ActualHeight)),position+difference);
            if(window.Left!=next.X)window.Left=next.X;
            if(window.Top!=next.Y)window.Top=next.Y;
            window.Cursor=Cursors.SizeAll;args.Handled=true;
        };
        window.MouseLeftButtonUp+=(sender,args)=>{
            if(surface.IsMouseCaptured){surface.ReleaseMouseCapture();args.Handled=true;}
        };
        surface.LostMouseCapture+=(sender,args)=>{
            if(!ReferenceEquals(args.OriginalSource,surface))return;
            window.Cursor=null;
            if(moved){moved=false;placement.X=window.Left;placement.Y=window.Top;Save();}
        };
        surface.Unloaded+=(sender,args)=>{if(surface.IsMouseCaptured)surface.ReleaseMouseCapture();};
    }
    void ResizeEdges(Window w,Border shell,Placement pos){
        int x=0,y=0;Point start=new Point();double width=0,height=0,left=0,top=0;bool resizing=false;
        Action<Point> edges=delegate(Point pt){
            var side=ResizeEdgeDirections(pt,new Size(w.ActualWidth,w.ActualHeight));
            x=(int)side.X;y=(int)side.Y;
        };
        w.PreviewMouseMove+=delegate(object sender,MouseEventArgs e){
            if(!w.IsMouseCaptured){
                if(pos.Locked||InteractiveResizeTarget(e.OriginalSource as DependencyObject)){w.Cursor=null;return;}edges(e.GetPosition(w));w.Cursor=x*y>0?Cursors.SizeNWSE:x*y<0?Cursors.SizeNESW:x!=0?Cursors.SizeWE:y!=0?Cursors.SizeNS:null;return;
            }
            if(!resizing)return;
            var now=w.PointToScreen(e.GetPosition(w));var delta=PresentationSource.FromVisual(w).CompositionTarget.TransformFromDevice.Transform(new Vector(now.X-start.X,now.Y-start.Y));
            w.SizeToContent=SizeToContent.Manual;
            pos.Width=w.Width=Math.Max(w.MinWidth,width+x*delta.X);pos.Height=w.Height=Math.Max(w.MinHeight,height+y*delta.Y);
            if(x<0)w.Left=left+width-w.Width;if(y<0)w.Top=top+height-w.Height;
            e.Handled=true;
        };
        w.PreviewMouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
            if(pos.Locked||InteractiveResizeTarget(e.OriginalSource as DependencyObject))return;
            edges(e.GetPosition(w));if(x==0&&y==0)return;
            start=w.PointToScreen(e.GetPosition(w));width=w.ActualWidth;height=w.ActualHeight;left=w.Left;top=w.Top;resizing=w.CaptureMouse();e.Handled=resizing;
        };
        w.PreviewMouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){if(w.IsMouseCaptured){w.ReleaseMouseCapture();e.Handled=true;}};
        w.LostMouseCapture+=delegate(object sender,MouseEventArgs e){
            if(e.OriginalSource!=w||!resizing)return;
            resizing=false;
            // Relative edge movement preserves a saved home on a temporarily detached display.
            pos.X+=w.Left-left;pos.Y+=w.Top-top;Save();
        };
    }
    class Place {public long id{get;set;}public string name{get;set;}public string country{get;set;}public string admin1{get;set;}public string timezone{get;set;}public double latitude{get;set;}public double longitude{get;set;}public string caption;public override string ToString(){return caption;}}
    class PlaceList {public Place[] results{get;set;}}
    static async Task<Place[]> Places(string query,string lang){
        string url="https://geocoding-api.open-meteo.com/v1/search?count=8&language="+lang+"&name="+Uri.EscapeDataString(query);
        try{
            var data=await http.GetStringAsync(url);
            return new JavaScriptSerializer().Deserialize<PlaceList>(data).results??new Place[0];
        }catch(System.Net.Http.HttpRequestException){return null;}
        catch(TaskCanceledException){return null;}
    }
    Func<Place> CitySearch(Window w,StackPanel panel,TextBox input){
        var list=new ListBox {MaxHeight=155,Visibility=Visibility.Collapsed};panel.Children.Add(list);
        var hint=Label(p.Zone??"",12,Brushes.DarkSlateGray);panel.Children.Add(hint);
        var debounce=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(350)};int revision=0;bool selecting=false;Place chosen=null;
        input.TextChanged+=delegate{if(selecting)return;revision++;chosen=null;debounce.Stop();list.Visibility=Visibility.Collapsed;hint.Text="";if(input.Text.Trim().Length>=2)debounce.Start();};
        debounce.Tick+=async delegate{
            debounce.Stop();int current=revision;string query=input.Text.Trim();hint.Text=L("Поиск…","Searching…");
            try{
                var hits=await Task.WhenAll(Places(query,"ru"),Places(query,"en"));if(current!=revision)return;
                var choices=new List<Place>();
                if(hits.All(a=>a==null)){hint.Text=L("Поиск недоступен. Проверьте подключение к сети.","Search is unavailable. Check your internet connection.");return;}
                foreach(var g in hits.Where(a=>a!=null).SelectMany(a=>a).GroupBy(t=>t.id)){
                    var t=g.First();t.caption=String.Join(" / ",g.Select(k=>k.name).Distinct())+"\n"+String.Join(" · ",new[]{t.admin1,t.country,t.timezone}.Where(v=>!String.IsNullOrEmpty(v)));choices.Add(t);
                }
                list.ItemsSource=choices;list.Visibility=ShowIf(choices.Count>0);hint.Text=choices.Count>0?L("Выберите город из списка","Choose a city from the list"):L("Совпадений нет","No matches");
            }catch(Exception){if(current==revision)hint.Text=L("Поиск недоступен. Измените запрос, чтобы повторить.","Search is unavailable. Edit the query to try again.");}
        };
        list.SelectionChanged+=delegate{var hit=list.SelectedItem as Place;if(hit==null)return;chosen=hit;selecting=true;input.Text=hit.name;selecting=false;list.Visibility=Visibility.Collapsed;hint.Text=hit.timezone;};
        w.Closed+=delegate{revision++;debounce.Stop();};return delegate{return chosen;};
    }
}
