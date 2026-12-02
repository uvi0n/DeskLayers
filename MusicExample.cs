using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

public partial class Desk {
    static Path ExampleIcon(string geometry,Brush fill,double size){
        return new Path{Data=Geometry.Parse(geometry),Fill=fill,Stretch=Stretch.Uniform,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
    }
    static FrameworkElement MusicExample(){
        var paper=new Grid{Width=616,Height=232,Background=new LinearGradientBrush(Color.FromRgb(38,38,44),Color.FromRgb(23,25,29),32)};
        var body=new DockPanel{Margin=new Thickness(22,10,22,17)};paper.Children.Add(body);
        var heading=Caption(L("♫   Музыка","♫   Music"),20,white,true);DockPanel.SetDock(heading,Dock.Top);heading.Margin=new Thickness(0,0,0,10);body.Children.Add(heading);
        var cover=new Border{Width=164,Height=164,VerticalAlignment=VerticalAlignment.Center,CornerRadius=new CornerRadius(8),Background=new ImageBrush(Sample("Dynasty")){Stretch=Stretch.UniformToFill},Margin=new Thickness(0,0,22,0)};
        DockPanel.SetDock(cover,Dock.Left);body.Children.Add(cover);
        var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};body.Children.Add(info);
        info.Children.Add(Caption("ДИНАСТИЯ",26,white,true));info.Children.Add(Caption("VILLIAN, madk1d",17,ColorBrush("#CAD0D4"),false));
        var track=new Grid{Height=12,Margin=new Thickness(0,13,0,0)};
        track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(57,GridUnitType.Star)});track.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(93,GridUnitType.Star)});
        var baseLine=new Border{Height=4,CornerRadius=new CornerRadius(2),Background=ColorBrush("#50545A")};Grid.SetColumnSpan(baseLine,2);track.Children.Add(baseLine);
        track.Children.Add(new Border{Height=4,CornerRadius=new CornerRadius(2),Background=ColorBrush("#86ECB3")});track.Children.Add(new Ellipse{Width=10,Height=10,Fill=white,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,-5,0)});info.Children.Add(track);
        var times=new DockPanel();var end=Caption("2:30",13,pale,false);DockPanel.SetDock(end,Dock.Right);times.Children.Add(end);times.Children.Add(Caption("0:57",13,pale,false));info.Children.Add(times);
        var controls=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,4,0,0)};
        controls.Children.Add(ExampleIcon("M1,1 H4 V15 H1 Z M15,1 L5,8 L15,15 Z",white,17));controls.Children.Add(new Border{Width=44,Height=44,Margin=new Thickness(30,0,30,0),CornerRadius=new CornerRadius(22),Background=white,Child=ExampleIcon("M2,1 H6 V15 H2 Z M10,1 H14 V15 H10 Z",Brushes.Black,17)});controls.Children.Add(ExampleIcon("M12,1 H15 V15 H12 Z M1,1 L11,8 L1,15 Z",white,17));info.Children.Add(controls);
        return new Viewbox{Stretch=Stretch.Uniform,Child=paper};
    }
}
