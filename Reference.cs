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
    FrameworkElement Brand(){var group=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(13,0,0,0)};group.Children.Add(new Image{Source=Sample("Mark"),Width=24,Height=24});var name=Label("DeskLayers",16,white);name.FontWeight=FontWeights.SemiBold;name.Margin=new Thickness(5,0,0,0);group.Children.Add(name);var border=new Border{Child=group,Width=143,Height=47};border.MouseLeftButtonDown+=(s,e)=>DragMove();return border;}
    DockPanel Heading(TextBlock title,bool library){var h=new DockPanel{Height=library?55:48};var end=new StackPanel();DockPanel.SetDock(end,Dock.Right);h.Children.Add(end);var row=new StackPanel{Orientation=Orientation.Horizontal};end.Children.Add(row);row.Children.Add(Flat("−","Свернуть",()=>WindowState=WindowState.Minimized));row.Children.Add(Flat("□","Развернуть",()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized));row.Children.Add(Flat("×","Закрыть",Hide));
        if(library){var find=Flat("⚲","Поиск",()=>{search.Visibility=search.IsVisible?Visibility.Collapsed:Visibility.Visible;if(search.IsVisible)search.Focus();else search.Clear();});find.HorizontalAlignment=HorizontalAlignment.Right;end.Children.Add(find);}
        title.FontWeight=FontWeights.Bold;title.VerticalAlignment=VerticalAlignment.Center;title.MouseLeftButtonDown+=(s,e)=>DragMove();h.Children.Add(title);return h;}
    Border Rail(bool editor,Window token){var stack=new StackPanel();if(!editor)stack.Children.Add(Brand());var names=new[]{"Библиотека","Рабочий стол","Конструктор","Настройки"};string[] icons={"\uE80A","\uE7F4","\uE81E","\uE713"};
        for(int i=0;i<4;i++){int index=i;var b=Flat(icons[i],names[i],delegate{if(token!=null)token.Close();if(index==1){EditWidget("media");return;}if(index==2){Builder(null);return;}if(index==3){Settings();return;}filter="Все";Filter();});b.FontFamily=new FontFamily("Segoe MDL2 Assets");b.FontSize=21;b.Width=44;b.Height=40;b.HorizontalAlignment=HorizontalAlignment.Left;b.Margin=new Thickness(13,6,0,2);if(i==(editor?1:0)){b.Background=ColorBrush("#80F3AD");b.Foreground=Brushes.Black;}stack.Children.Add(b);}
        var menu=new ContextMenu();var n=new MenuItem{Header="+ Заметка"};n.Click+=(s,e)=>NewNote();menu.Items.Add(n);stack.ContextMenu=menu;return new Border{Width=editor?67:143,BorderThickness=new Thickness(0,0,1,0),BorderBrush=ColorBrush("#34363B"),Child=stack};}
    string IconFor(string id){return IsNote(id)?"▤":IsMedia(id)?"▧":id=="music"?"♫":id=="clock"?"◷":id=="calendar"?"▦":id=="weather"?"☁":"⊞";}
    static void PlaceArt(Canvas c,FrameworkElement v,double x,double y){Canvas.SetLeft(v,x);Canvas.SetTop(v,y);c.Children.Add(v);}
    static TextBlock Caption(string s,double size,Brush ink,bool bold){var t=Label(s,size,ink);t.Margin=new Thickness(0);if(bold)t.FontWeight=FontWeights.SemiBold;return t;}
    FrameworkElement CardArt(string id,string name,string glyph){
        bool large=id=="music"||id=="media";double height=large?232:191;
        var c=new Canvas{Width=616,Height=height,ClipToBounds=true,Background=new LinearGradientBrush(Color.FromRgb(32,34,38),Color.FromRgb(26,28,31),45)};
        if(IsMedia(id)){PlaceArt(c,new Image{Source=Sample("Mountain"),Width=616,Height=height,Stretch=Stretch.UniformToFill},0,0);PlaceArt(c,new Border{Width=42,Height=42,CornerRadius=new CornerRadius(21),Background=ColorBrush("#CF15181C"),Child=new TextBlock{Text="+",FontSize=30,Foreground=white,HorizontalAlignment=HorizontalAlignment.Center}},560,height-54);}
        else if(id=="music"){
            PlaceArt(c,new Image{Source=Sample("Album"),Width=167,Height=167,Stretch=Stretch.UniformToFill},24,47);
            PlaceArt(c,Caption("Нежный шум",22,white,true),214,52);PlaceArt(c,Caption("Северный ветер",17,pale,false),214,82);
            PlaceArt(c,new Border{Width=375,Height=5,CornerRadius=new CornerRadius(3),Background=ColorBrush("#4C4E53")},214,119);PlaceArt(c,new Border{Width=144,Height=5,CornerRadius=new CornerRadius(3),Background=ColorBrush("#83F4AB")},214,119);PlaceArt(c,new Ellipse{Width=12,Height=12,Fill=white},350,115);PlaceArt(c,Caption("1:37 / 3:56",15,pale,false),515,128);
            PlaceArt(c,Caption("⤨      ◀",23,white,false),238,161);PlaceArt(c,new Border{Width=52,Height=52,CornerRadius=new CornerRadius(26),Background=white,Child=new TextBlock{Text="Ⅱ",Foreground=Brushes.Black,FontWeight=FontWeights.Bold,FontSize=26,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}},375,151);PlaceArt(c,Caption("▶      ⟳",23,white,false),459,161);
        }else if(IsNote(id)){PlaceArt(c,new Image{Source=Sample("Memo"),Width=492,Height=141,Stretch=Stretch.Uniform,RenderTransform=new RotateTransform(-1)},67,46);}
        else if(id=="clock"){var t=Caption(DateTime.Now.ToString("HH:mm"),117,white,true);t.Width=616;t.TextAlignment=TextAlignment.Center;PlaceArt(c,t,0,27);}
        else{var preview=Preview(id,130);preview.Width=616;PlaceArt(c,preview,0,46);}
        PlaceArt(c,Caption(IconFor(id)+"   "+name,21,white,true),20,7);
        if(id=="music"||IsNote(id))PlaceArt(c,Caption("···",24,white,true),570,0);
        var view=new Viewbox{Stretch=Stretch.Uniform,Child=c};var border=new Border{CornerRadius=new CornerRadius(8),Child=view,ClipToBounds=true};border.SizeChanged+=(s,e)=>border.Clip=new RectangleGeometry(new Rect(0,0,border.ActualWidth,border.ActualHeight),8,8);return border;
    }
}

