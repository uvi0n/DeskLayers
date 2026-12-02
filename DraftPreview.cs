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
        var ink=WidgetBrush(draft,"text",draft.Material=="Под обои"?Brushes.White:light?ColorBrush("#30272B"):theme=="Pixel Arcade"?ColorBrush("#BAF49C"):Brushes.White);var accent=WidgetBrush(draft,"accent",light?ColorBrush("#535447"):ColorBrush("#A0DCDD"));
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
            if(draft.Title)details.Children.Add(Caption(art==null?"Название трека":status,20,WidgetBrush(draft,"title",ink),true));if(draft.Artist)details.Children.Add(Label(art==null?"Исполнитель":performer,14,WidgetBrush(draft,"artist",accent)));
            if(draft.Player)body.Children.Add(Label("Spotify",11,ink));if(draft.TrackBar)body.Children.Add(new ProgressBar{Minimum=0,Maximum=150,Value=57,Height=4,Foreground=WidgetBrush(draft,"timeline",ink),Margin=new Thickness(0,8,0,5)});
            if(draft.Time)body.Children.Add(Label("0:57                                   2:30",11,ink));
            if(draft.Controls){var transport=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
                transport.Children.Add(ExampleIcon("M1,1 H4 V15 H1 Z M15,1 L5,8 L15,15 Z",ink,14));transport.Children.Add(new Border{Width=36,Height=36,Margin=new Thickness(18,4,18,4),CornerRadius=new CornerRadius(18),Background=Brushes.White,Child=ExampleIcon("M2,1 H6 V15 H2 Z M10,1 H14 V15 H10 Z",Brushes.Black,14)});transport.Children.Add(ExampleIcon("M12,1 H15 V15 H12 Z M1,1 L11,8 L1,15 Z",ink,14));body.Children.Add(transport);}
            if(draft.Volume)body.Children.Add(SpotifyVolumePreview(WidgetBrush(draft,"transport",ink)));
        }else if(IsMedia(id))body.Children.Add(MediaSurface(id,300,draft));
        else if(id=="calendar"){if(WidgetPart(draft,"heading"))body.Children.Add(Label(calendar.Text,24,WidgetBrush(draft,"heading",ink)));if(month){var g=new UniformGrid{Columns=7};body.Children.Add(g);var first=new DateTime(DateTime.Today.Year,DateTime.Today.Month,1);var start=first.AddDays(-(((int)first.DayOfWeek+(monday?6:0))%7));for(int i=0;i<49;i++){if(i<7&&!WidgetPart(draft,"weekdays"))continue;var d=start.AddDays(i<7?i:i-7);g.Children.Add(Label(i<7?d.ToString("ddd"):d.Day.ToString(),13,weekends && (d.DayOfWeek==DayOfWeek.Sunday || d.DayOfWeek==DayOfWeek.Saturday)?Brushes.Coral:ink));}}}
        else if(id=="clock"){
            double timeSize=ClockType(draft.Width>0?draft.Width:218,draft.Height>0?draft.Height:105,draft.Scale>0?draft.Scale:p.Scale,WidgetPart(draft,"weekday")||WidgetPart(draft,"date"));
            if(WidgetPart(draft,"time"))body.Children.Add(Label(clock.Text,timeSize,WidgetBrush(draft,"time",ink)));
            var cc=new WrapPanel();if(WidgetPart(draft,"weekday")){var word=Label(clockDay.Text,13,WidgetBrush(draft,"weekday",accent));word.Margin=new Thickness(0,0,8,0);cc.Children.Add(word);}
            if(WidgetPart(draft,"date"))cc.Children.Add(Label(date.Text,13,WidgetBrush(draft,"date",accent)));body.Children.Add(cc);
        }
        else if(id=="weather"){
            if(WidgetPart(draft,"city"))body.Children.Add(Label(weatherCity.Text,14,WidgetBrush(draft,"city",ink)));
            if(WidgetPart(draft,"temperature"))body.Children.Add(Label(weather.Text,25,WidgetBrush(draft,"temperature",ink)));
            if(WidgetPart(draft,"updated")&&weatherUpdated.Text.Length>0)body.Children.Add(Label(weatherUpdated.Text,11,WidgetBrush(draft,"updated",accent)));
            if(WidgetPart(draft,"zone")&&weatherZone.Text.Length>0)body.Children.Add(Label(weatherZone.Text,11,WidgetBrush(draft,"zone",accent)));
        }
        else if(IsNote(id)&&WidgetPart(draft,"note-text"))body.Children.Add(Label("На сегодня\n\n□  Завершить макет",18,ink));
        else if(p.StudioBlocks.ContainsKey(id)){body.Width=420;body.Children.Add(StudioLayoutView(p.StudioBlocks[id]));}
        else if(blockPanels.ContainsKey(id))foreach(var t in blockPanels[id].Children.OfType<TextBlock>())body.Children.Add(Label(t.Text,t.FontSize,ink));
        double scale=draft.Scale>0?draft.Scale:p.Scale;
        if(IsBuilder(id)&&!WidgetPart(draft,"content"))body.Visibility=Visibility.Collapsed;
        System.Windows.Documents.TextElement.SetFontFamily(body,WidgetFont(draft,theme=="Pixel Arcade"?"Consolas":"Segoe UI"));
        var frame=new Border{Child=body,Padding=new Thickness(16),CornerRadius=new CornerRadius(theme=="Pixel Arcade"?1:16),Background=theme=="Pixel Arcade"?PixelPaper():(Brush)new LinearGradientBrush(ColorBrush(top).Color,ColorBrush(bottom).Color,25),LayoutTransform=new ScaleTransform(scale,scale)};
        frame.ToolTip=draft.Locked?"Положение закреплено":"Положение свободно";if(id=="music"&&(String.IsNullOrEmpty(draft.Material)||draft.Material=="Тема")&&theme!="Pixel Arcade")frame.Background=light?ColorBrush("#E7DDCE"):ColorBrush("#222931");StudioMaterial(frame,draft);ApplyCustomFrame(frame,draft);if(id=="music")MusicSceneryPreview(frame,body,draft,art);return frame;
    }
}
