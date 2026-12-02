using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Automation;
using Windows.Media.Control;

public partial class Desk {
    static readonly string[] palettes={"Midnight","Paper","Orchid","Pixel Arcade","Vinyl","Sorbet","Glacier"};
    static readonly ControlTemplate transportSkin=(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Name='disc' Background='{TemplateBinding Background}' CornerRadius='40'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='disc' Property='Opacity' Value='.78'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='disc' Property='Opacity' Value='.6'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='disc' Property='Opacity' Value='.35'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    Brush symbolInk=Brushes.White;
    void Symbol(Button b,string name,string geometry,bool primary){
        var icon=new System.Windows.Shapes.Path {Data=Geometry.Parse(geometry),Fill=primary?(WidgetColor(p.Layout["music"],"transport")==null?Brushes.Black:SwatchInk(ColorBrush(WidgetColor(p.Layout["music"],"transport")).Color)):symbolInk,Stretch=Stretch.Uniform,Width=primary?16:14,Height=primary?16:14};
        b.Content=icon;b.Template=transportSkin;b.Background=primary?WidgetBrush(p.Layout["music"],"transport",Brushes.White):Brushes.Transparent;b.Width=b.Height=primary?40:32;
        b.ToolTip=name;AutomationProperties.SetName(b,name);
    }
    void TransportIcons(){
        Symbol(previous,"Предыдущий трек","M1,1 H4 V15 H1 Z M15,1 L5,8 L15,15 Z",false);
        Symbol(toggle,playing?"Пауза":"Воспроизвести",playing?"M2,1 H6 V15 H2 Z M10,1 H14 V15 H10 Z":"M3,1 L15,8 L3,15 Z",true);
        Symbol(next,"Следующий трек","M12,1 H15 V15 H12 Z M1,1 L11,8 L1,15 Z",false);
    }
    Grid timeline;
    ProgressBar track;
    TextBlock endTime;
    GlobalSystemMediaTransportControlsSession dragSource;
    bool canSeek;
    void BuildTimeline(StackPanel parent){
        timeline=new Grid {Margin=new Thickness(0,5,0,6)};
        timeline.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});timeline.ColumnDefinitions.Add(new ColumnDefinition());timeline.ColumnDefinitions.Add(new ColumnDefinition {Width=GridLength.Auto});
        elapsed=Label("",11,white);endTime=Label("",11,white);Grid.SetColumn(endTime,2);
        var hit=new Border {Height=22,Background=Brushes.Transparent,Margin=new Thickness(7,0,7,0),Focusable=true};
        track=new ProgressBar {Minimum=0,Maximum=1,Height=5,Foreground=Brushes.White,Background=ColorBrush("#697380"),BorderThickness=new Thickness(0),VerticalAlignment=VerticalAlignment.Center};
        track.Template=(ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='ProgressBar'><Grid Name='PART_Track'><Border Background='{TemplateBinding Background}' CornerRadius='3'/><Border Name='PART_Indicator' HorizontalAlignment='Left' Background='{TemplateBinding Foreground}' CornerRadius='3'/></Grid></ControlTemplate>");
        hit.Child=track;Grid.SetColumn(hit,1);timeline.Children.Add(elapsed);timeline.Children.Add(hit);timeline.Children.Add(endTime);parent.Children.Add(timeline);
        Action<MouseEventArgs> preview=e=>track.Value=Math.Max(0,Math.Min(1,e.GetPosition(hit).X/Math.Max(1,hit.ActualWidth)));
        hit.MouseLeftButtonDown+=(s,e)=>{if(canSeek){dragSource=session;hit.CaptureMouse();preview(e);}e.Handled=true;};
        hit.MouseMove+=(s,e)=>{if(hit.IsMouseCaptured)preview(e);};
        hit.MouseLeftButtonUp+=async (s,e)=>{if(!hit.IsMouseCaptured)return;var source=dragSource;double fraction=track.Value;hit.ReleaseMouseCapture();e.Handled=true;
            if(source==null || source!=session || !canSeek)return;
            try{var t=source.GetTimelineProperties();long target=t.StartTime.Ticks+(long)((t.EndTime-t.StartTime).Ticks*fraction);await source.TryChangePlaybackPositionAsync(target);}catch(Exception){}UpdatePlayer();};
        hit.LostMouseCapture+=(s,e)=>{dragSource=null;};
    }
    sealed class CornerMarks:System.Windows.Documents.Adorner {
        public CornerMarks(UIElement owner):base(owner){IsHitTestVisible=false;}
        protected override void OnRender(DrawingContext dc){
            var size=AdornedElement.RenderSize;
            var pen=new Pen(new SolidColorBrush(Color.FromArgb(170,137,151,158)),2);
            for(int i=0;i<3;i++){double offset=5+4*i;dc.DrawLine(pen,new Point(size.Width-5-offset,size.Height-5),new Point(size.Width-5,size.Height-5-offset));}
        }
    }
    static void ShowGrip(Border shell,Placement pos){
        CornerMarks grip=null;
        shell.MouseEnter+=delegate{var layer=System.Windows.Documents.AdornerLayer.GetAdornerLayer(shell);if(!pos.Locked && layer!=null && grip==null){grip=new CornerMarks(shell);layer.Add(grip);}};
        shell.MouseLeave+=delegate{if(grip!=null){var layer=System.Windows.Documents.AdornerLayer.GetAdornerLayer(shell);if(layer!=null)layer.Remove(grip);grip=null;}};
    }
    static Brush PixelPaper(){
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.DrawRectangle(ColorBrush("#172826"),null,new Rect(0,0,8,8));
            dc.DrawRectangle(ColorBrush("#263E36"),null,new Rect(0,0,2,2));
        }
        return new DrawingBrush(drawing){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,8,8)};
    }
}

