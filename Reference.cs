using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using System.Windows.Shapes;

public partial class Desk {
    static readonly ControlTemplate flatTemplate=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Name='bg' Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='bg' Property='Opacity' Value='.75'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='bg' Property='BorderBrush' Value='#86EFAC'/><Setter TargetName='bg' Property='BorderThickness' Value='1'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    Button Flat(string caption,string hint,Action click){var b=ActionButton(caption,click);b.Template=flatTemplate;b.Background=Brushes.Transparent;b.ToolTip=hint;b.Padding=new Thickness(9,4,9,4);b.Margin=new Thickness(0,1,0,1);AutomationProperties.SetName(b,hint);return b;}

    static readonly ControlTemplate headerIconTemplate=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>"+
        "<Grid Background='Transparent' SnapsToDevicePixels='True'><Border Name='hover' Background='{TemplateBinding Foreground}' CornerRadius='8' Opacity='0'/>"+
        "<Border Name='focus' BorderBrush='{TemplateBinding Foreground}' BorderThickness='1' CornerRadius='8' Opacity='0'/>"+
        "<ContentPresenter Name='glyph' HorizontalAlignment='Center' VerticalAlignment='Center'/></Grid>"+
        "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='hover' Property='Opacity' Value='.12'/></Trigger>"+
        "<Trigger Property='IsPressed' Value='True'><Setter TargetName='hover' Property='Opacity' Value='.25'/></Trigger>"+
        "<Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='focus' Property='Opacity' Value='.75'/></Trigger>"+
        "<Trigger Property='IsEnabled' Value='False'><Setter TargetName='glyph' Property='Opacity' Value='.34'/><Setter TargetName='hover' Property='Opacity' Value='0'/></Trigger>"+
        "</ControlTemplate.Triggers></ControlTemplate>");
    Button HeaderIcon(string role,string hint,Action click){
        var button=new Button{Width=36,Height=34,Margin=new Thickness(1,0,1,0),VerticalAlignment=VerticalAlignment.Center,
            Foreground=StudioText,Template=headerIconTemplate};
        button.Name="SlotHeader"+role;
        button.ToolTip=hint;AutomationProperties.SetName(button,hint);
        button.Click+=(s,e)=>click();
        string drawing;
        switch(role){
            case "Undo":drawing="M 3,8 L 7,4 M 3,8 L 7,12 M 3,8 H 11 C 16,8 16,15 11,15";break;
            case "Redo":drawing="M 15,8 L 11,4 M 15,8 L 11,12 M 15,8 H 7 C 2,8 2,15 7,15";break;
            case "Minimize":drawing="M 3.5,9 H 14.5";break;
            case "Maximize":drawing="M 3.5,3.5 H 14.5 V 14.5 H 3.5 Z";break;
            case "Close":drawing="M 4.5,4.5 L 13.5,13.5 M 13.5,4.5 L 4.5,13.5";break;
            default:throw new ArgumentOutOfRangeException("role");
        }
        var normal=Geometry.Parse(drawing);normal.Freeze();
        var glyph=new Path{Width=18,Height=18,StrokeThickness=1.6,StrokeLineJoin=PenLineJoin.Round,
            StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,IsHitTestVisible=false};
        glyph.SetBinding(Shape.StrokeProperty,new System.Windows.Data.Binding("Foreground"){Source=button});
        if(role=="Maximize"){
            var restored=Geometry.Parse("M 6.5,6.5 V 3.5 H 14.5 V 11.5 H 11.5 M 3.5,6.5 H 11.5 V 14.5 H 3.5 Z");restored.Freeze();
            var state=new DataTrigger{Binding=new System.Windows.Data.Binding("WindowState"){Source=this},Value=WindowState.Maximized};
            state.Setters.Add(new Setter(Path.DataProperty,restored));
            var style=new Style(typeof(Path));style.Setters.Add(new Setter(Path.DataProperty,normal));style.Triggers.Add(state);glyph.Style=style;
        }else glyph.Data=normal;
        button.Content=glyph;
        return button;
    }
    Border Surface(UIElement content){return new Border{Child=content,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),BorderBrush=ColorBrush("#383B40"),Background=ColorBrush("#1E2023"),Margin=new Thickness(3,0,6,9)};}
    FrameworkElement Brand(){var group=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(13,0,0,0)};group.Children.Add(new Image{Source=Sample("Mark"),Width=24,Height=24});var name=Label(BrandName,16,white);name.FontWeight=FontWeights.SemiBold;name.Margin=new Thickness(5,0,0,0);group.Children.Add(name);var border=new Border{Child=group,Width=143,Height=47};border.MouseLeftButtonDown+=(s,e)=>DragMove();return border;}
    DockPanel Heading(TextBlock title,bool library){var h=new DockPanel{Height=library?55:48};var end=new StackPanel();DockPanel.SetDock(end,Dock.Right);h.Children.Add(end);var row=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};end.Children.Add(row);var history=SlotHistoryControls(null,true);history.Margin=new Thickness(0,0,7,0);row.Children.Add(history);row.Children.Add(HeaderIcon("Minimize",L("Свернуть","Minimize"),()=>WindowState=WindowState.Minimized));row.Children.Add(HeaderIcon("Maximize",L("Развернуть или восстановить","Maximize or restore"),()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized));row.Children.Add(HeaderIcon("Close",L("Закрыть","Close"),Hide));
        if(library){var find=Flat("⚲",L("Поиск","Search"),()=>{search.Visibility=search.IsVisible?Visibility.Collapsed:Visibility.Visible;if(search.IsVisible)search.Focus();else search.Clear();});find.HorizontalAlignment=HorizontalAlignment.Right;end.Children.Add(find);}
        title.FontWeight=FontWeights.Bold;title.VerticalAlignment=VerticalAlignment.Center;title.MouseLeftButtonDown+=(s,e)=>DragMove();h.Children.Add(title);return h;}
    Border Rail(bool editor,Window token){var stack=new StackPanel();if(!editor)stack.Children.Add(Brand());var names=new[]{"Библиотека","Рабочий стол","Конструктор","Настройки"};string[] icons={"\uE80A","\uE7F4","\uE81E","\uE713"};
        for(int i=0;i<4;i++){int index=i;var b=Flat(icons[i],names[i],delegate{if(token!=null)token.Close();if(index==1){EditWidget("media");return;}if(index==2){Builder(null);return;}if(index==3){Settings();return;}filter="Все";Filter();});b.FontFamily=new FontFamily("Segoe MDL2 Assets");b.FontSize=21;b.Width=44;b.Height=40;b.HorizontalAlignment=HorizontalAlignment.Left;b.Margin=new Thickness(13,6,0,2);if(i==(editor?1:0)){b.Background=ColorBrush("#80F3AD");b.Foreground=Brushes.Black;}stack.Children.Add(b);}
        var menu=new ContextMenu();var n=new MenuItem{Header=L("+ Заметка","+ Note")};n.Click+=(s,e)=>NewNote();menu.Items.Add(n);stack.ContextMenu=menu;return new Border{Width=editor?67:143,BorderThickness=new Thickness(0,0,1,0),BorderBrush=ColorBrush("#34363B"),Child=stack};}
    string IconFor(string id){id=WidgetKind(id);return Slot12Icon(id)??(IsNote(id)?"▤":IsMedia(id)?"▧":id=="music"?"♫":id=="clock"?"◷":id=="calendar"?"▦":id=="weather"?"☁":id=="markets"?"⇄":id=="pulse"?"▥":id=="launcher"?"↗":id=="tasks"?"☑":id=="battery"?"▱":id=="network"?"⌁":"⊞");}
    static void PlaceArt(Canvas c,FrameworkElement v,double x,double y){Canvas.SetLeft(v,x);Canvas.SetTop(v,y);c.Children.Add(v);}
    static TextBlock Caption(string s,double size,Brush ink,bool bold){var t=Label(s,size,ink);t.Margin=new Thickness(0);if(bold)t.FontWeight=FontWeights.SemiBold;return t;}
    FrameworkElement CardArt(string id,string name,string glyph){
        if(id=="music")return MusicExample();
        bool large=id=="music"||id=="media";double height=large?232:191;
        var c=new Canvas{Width=616,Height=height,ClipToBounds=true,Background=new LinearGradientBrush(Color.FromRgb(32,34,38),Color.FromRgb(26,28,31),45)};
        if(IsMedia(id)){PlaceArt(c,new Border{Width=616,Height=height,Child=EmptyMedia(height)},0,0);PlaceArt(c,new Border{Width=42,Height=42,CornerRadius=new CornerRadius(21),Background=ColorBrush("#CF15181C"),Child=new TextBlock{Text="+",FontSize=30,Foreground=white,HorizontalAlignment=HorizontalAlignment.Center}},560,height-54);}
        else if(IsNote(id)){PlaceArt(c,new Image{Source=Sample("Memo"),Width=492,Height=141,Stretch=Stretch.Uniform,RenderTransform=new RotateTransform(-1)},67,46);}
        else if(id=="clock"){var t=Caption(DateTime.Now.ToString("HH:mm"),117,white,true);t.Width=616;t.TextAlignment=TextAlignment.Center;PlaceArt(c,t,0,27);}
        else{var preview=Preview(id,130);preview.Width=616;PlaceArt(c,preview,0,46);}
        PlaceArt(c,Caption(IconFor(id)+"   "+name,21,white,true),20,7);
        if(id=="music"||IsNote(id))PlaceArt(c,Caption("···",24,white,true),570,0);
        var view=new Viewbox{Stretch=Stretch.Uniform,Child=c};var border=new Border{CornerRadius=new CornerRadius(8),Child=view,ClipToBounds=true};border.SizeChanged+=(s,e)=>border.Clip=new RectangleGeometry(new Rect(0,0,border.ActualWidth,border.ActualHeight),8,8);return border;
    }
}

