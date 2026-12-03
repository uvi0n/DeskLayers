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
    Border Surface(UIElement content){return new Border{Child=content,CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),BorderBrush=ColorBrush("#383B40"),Background=ColorBrush("#1E2023"),Margin=new Thickness(3,0,6,9)};}
    FrameworkElement Brand(){var group=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(13,0,0,0)};group.Children.Add(new Image{Source=Sample("Mark"),Width=24,Height=24});var name=Label(BrandName,16,white);name.FontWeight=FontWeights.SemiBold;name.Margin=new Thickness(5,0,0,0);group.Children.Add(name);var border=new Border{Child=group,Width=143,Height=47};border.MouseLeftButtonDown+=(s,e)=>DragMove();return border;}
    DockPanel Heading(TextBlock title,bool library){var h=new DockPanel{Height=library?55:48};var end=new StackPanel();DockPanel.SetDock(end,Dock.Right);h.Children.Add(end);var row=new StackPanel{Orientation=Orientation.Horizontal};end.Children.Add(row);row.Children.Add(SlotHistoryControls(null,true));row.Children.Add(Flat("−",L("Свернуть","Minimize"),()=>WindowState=WindowState.Minimized));row.Children.Add(Flat("□",L("Развернуть","Maximize"),()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized));row.Children.Add(Flat("×",L("Закрыть","Close"),Hide));
        foreach(var control in row.Children.OfType<Button>())control.Foreground=StudioText;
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

