using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

public partial class Desk {
    FrameworkElement DraftPreview(string id,Placement draft,bool month,bool monday,bool weekends){
        string theme=draft.Theme??p.Theme;
        bool light=theme=="Paper" || theme=="Sorbet" || theme==Lemon || theme==Mint || theme==Rose;
        var ink=draft.Material=="Под обои"?Brushes.White:light?ColorBrush("#30272B"):theme=="Pixel Arcade"?ColorBrush("#BAF49C"):Brushes.White;
        string top="#252F39",bottom="#161E27";
        switch(theme){case "Paper":top="#F3E6CF";bottom="#EEEADF";break;case "Sorbet":top="#FFD8BA";bottom="#F1B9CB";break;case "Orchid":top="#513551";bottom="#2F263E";break;case "Vinyl":top="#252327";bottom="#101012";break;case "Glacier":top="#184760";bottom="#23314E";break;case Lemon:top=bottom="#FFE994";break;case Mint:top=bottom="#B5E6C7";break;case Rose:top=bottom="#F5C4CF";break;}
        var body=new StackPanel{Width=IsMedia(id)?300:255};
        if(id=="music"){
            var line=new DockPanel();body.Children.Add(line);
            if(draft.Art){
                if(art!=null)line.Children.Add(new Image{Source=art,Width=62,Height=62,Margin=new Thickness(0,0,10,0)});
                else{var glyph=StudioTitle("♫",23);glyph.HorizontalAlignment=HorizontalAlignment.Center;glyph.VerticalAlignment=VerticalAlignment.Center;
                    line.Children.Add(new Border{Width=62,Height=62,CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,10,0),Background=ColorBrush("#303C46"),Child=glyph});}
            }
            var details=new StackPanel{VerticalAlignment=VerticalAlignment.Center};line.Children.Add(details);
            if(draft.Title)details.Children.Add(Caption(art==null?"Название трека":status,20,ink,true));if(draft.Artist)details.Children.Add(Label(art==null?"Исполнитель":performer,14,ink));
            if(draft.Player)body.Children.Add(Label("Spotify",11,ink));if(draft.TrackBar)body.Children.Add(new ProgressBar{Minimum=0,Maximum=150,Value=57,Height=4,Foreground=ink,Margin=new Thickness(0,8,0,5)});
            if(draft.Time)body.Children.Add(Label("0:57                                   2:30",11,ink));
            if(draft.Controls){var transport=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
                transport.Children.Add(ExampleIcon("M1,1 H4 V15 H1 Z M15,1 L5,8 L15,15 Z",ink,14));transport.Children.Add(new Border{Width=36,Height=36,Margin=new Thickness(18,4,18,4),CornerRadius=new CornerRadius(18),Background=Brushes.White,Child=ExampleIcon("M2,1 H6 V15 H2 Z M10,1 H14 V15 H10 Z",Brushes.Black,14)});transport.Children.Add(ExampleIcon("M12,1 H15 V15 H12 Z M1,1 L11,8 L1,15 Z",ink,14));body.Children.Add(transport);}
            if(draft.Volume)body.Children.Add(Label("◀  −      +",14,ink));
        }else if(IsMedia(id))body.Children.Add(MediaSurface(id,300,draft));
        else if(id=="calendar"){body.Children.Add(Label(calendar.Text,24,ink));if(month){var g=new UniformGrid{Columns=7};body.Children.Add(g);var first=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);var start=first.AddDays(-(((int)first.DayOfWeek+(monday?6:0))%7));for(int i=0;i<49;i++){var d=start.AddDays(i<7?i:i-7);g.Children.Add(Label(i<7?d.ToString("ddd"):d.Day.ToString(),13,weekends && (d.DayOfWeek==DayOfWeek.Sunday || d.DayOfWeek==DayOfWeek.Saturday)?Brushes.Coral:ink));}}}
        else if(id=="clock"){body.Children.Add(Label(clock.Text,42,ink));body.Children.Add(Label(date.Text,14,ink));}
        else if(id=="weather")body.Children.Add(Label(weather.Text,16,ink));
        else if(IsNote(id))body.Children.Add(Label("На сегодня\n\n□  Завершить макет",18,ink));
        else if(p.StudioBlocks.ContainsKey(id)){body.Width=420;body.Children.Add(StudioLayoutView(p.StudioBlocks[id]));}
        else if(blockPanels.ContainsKey(id))foreach(var t in blockPanels[id].Children.OfType<TextBlock>())body.Children.Add(Label(t.Text,t.FontSize,ink));
        double scale=draft.Scale>0?draft.Scale:p.Scale;
        var frame=new Border{Child=body,Padding=new Thickness(16),CornerRadius=new CornerRadius(theme=="Pixel Arcade"?1:16),Background=theme=="Pixel Arcade"?PixelPaper():(Brush)new LinearGradientBrush(ColorBrush(top).Color,ColorBrush(bottom).Color,25),LayoutTransform=new ScaleTransform(scale,scale)};
        frame.ToolTip=draft.Locked?"Положение закреплено":"Положение свободно";if(id=="music"&&(String.IsNullOrEmpty(draft.Material)||draft.Material=="Тема")&&theme!="Pixel Arcade")frame.Background=light?ColorBrush("#E7DDCE"):ColorBrush("#222931");StudioMaterial(frame,draft);if(id=="music")MusicSceneryPreview(frame,body,draft,art);return frame;
    }
}
