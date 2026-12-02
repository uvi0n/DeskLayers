using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

public partial class Desk {
    FrameworkElement DraftPreview(string id,Placement draft,bool month,bool monday,bool weekends){
        string theme=WidgetTheme(draft);
        var ink=WidgetBrush(draft,"text",ThemeWidgetInk(draft));var accent=ThemeWidgetAccent(draft);
        var body=new StackPanel{Width=IsMedia(id)?300:255};
        if(id=="music"){
            var line=new DockPanel();body.Children.Add(line);
            if(draft.Art){
                if(art!=null)line.Children.Add(new Image{Source=art,Width=62,Height=62,Margin=new Thickness(0,0,10,0)});
                else{var glyph=StudioTitle("♫",23);glyph.HorizontalAlignment=HorizontalAlignment.Center;glyph.VerticalAlignment=VerticalAlignment.Center;
                    line.Children.Add(new Border{Width=62,Height=62,CornerRadius=new CornerRadius(10),Margin=new Thickness(0,0,10,0),Background=ColorBrush("#303C46"),Child=glyph});}
            }
            var details=new StackPanel{VerticalAlignment=VerticalAlignment.Center};line.Children.Add(details);
            if(draft.Title)details.Children.Add(Caption(art==null?L("Название трека","Track title"):status,20,WidgetBrush(draft,"title",ink),true));if(draft.Artist)details.Children.Add(Label(art==null?L("Исполнитель","Artist"):performer,14,WidgetBrush(draft,"artist",accent)));
            var timelineInk=WidgetBrush(draft,"timeline",accent);var transportInk=WidgetBrush(draft,"transport",ink);
            if(draft.Player)body.Children.Add(Label("Spotify",11,accent));if(draft.TrackBar)body.Children.Add(new ProgressBar{Minimum=0,Maximum=150,Value=57,Height=4,Foreground=timelineInk,Margin=new Thickness(0,8,0,5)});
            if(draft.Time)body.Children.Add(Label("0:57                                   2:30",11,timelineInk));
            if(draft.Controls){var transport=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
                var circle=WidgetBrush(draft,"transport",ink);
                transport.Children.Add(ExampleIcon("M1,1 H4 V15 H1 Z M15,1 L5,8 L15,15 Z",transportInk,14));transport.Children.Add(new Border{Width=36,Height=36,Margin=new Thickness(18,4,18,4),CornerRadius=new CornerRadius(18),Background=circle,Child=ExampleIcon("M2,1 H6 V15 H2 Z M10,1 H14 V15 H10 Z",SwatchInk(((SolidColorBrush)circle).Color),14)});transport.Children.Add(ExampleIcon("M12,1 H15 V15 H12 Z M1,1 L11,8 L1,15 Z",transportInk,14));body.Children.Add(transport);}
            if(draft.Volume)body.Children.Add(SpotifyVolumePreview(transportInk));
            if(draft.StudioLyrics){var lineText=Label(L("Здесь появится строка трека","Synced lyrics appear here"),14,WidgetBrush(draft,"lyrics",ink));lineText.TextAlignment=TextAlignment.Center;body.Children.Add(lineText);}
        }else if(IsMedia(id))body.Children.Add(MediaSurface(id,300,draft));
        else if(id=="calendar"){
            if(WidgetPart(draft,"heading"))body.Children.Add(Label(calendar.Text,24,WidgetBrush(draft,"heading",ink)));
            if(month)body.Children.Add(CalendarMonth(draft,DateTime.Today,monthOffset,monday,weekends,null));
        }
        else if(id=="clock"){
            double timeSize=ClockType(draft.Width>0?draft.Width:218,draft.Height>0?draft.Height:105,draft.Scale>0?draft.Scale:p.Scale,WidgetPart(draft,"weekday")||WidgetPart(draft,"date"));
            if(WidgetPart(draft,"time"))body.Children.Add(Label(clock.Text,timeSize,WidgetBrush(draft,"time",ink)));
            var cc=new WrapPanel();if(WidgetPart(draft,"weekday")){var word=Label(clockDay.Text,Bound(timeSize*.32,11,45),WidgetBrush(draft,"weekday",accent));word.Margin=new Thickness(0,0,8,0);cc.Children.Add(word);}
            if(WidgetPart(draft,"date"))cc.Children.Add(Label(date.Text,Bound(timeSize*.32,11,45),WidgetBrush(draft,"date",accent)));body.Children.Add(cc);
        }
        else if(id=="weather"){
            if(WidgetPart(draft,"city"))body.Children.Add(Label(weatherCity.Text,14,WidgetBrush(draft,"city",ink)));
            if(WidgetPart(draft,"temperature"))body.Children.Add(Label(weather.Text,25,WidgetBrush(draft,"temperature",ink)));
            if(WidgetPart(draft,"updated")&&weatherUpdated.Text.Length>0)body.Children.Add(Label(weatherUpdated.Text,11,WidgetBrush(draft,"updated",accent)));
            if(WidgetPart(draft,"zone")&&weatherZone.Text.Length>0)body.Children.Add(Label(weatherZone.Text,11,WidgetBrush(draft,"zone",accent)));
        }
        else if(IsNote(id)){
            var noteInk=WidgetBrush(draft,"note-text",ink);
            if(WidgetPart(draft,"note-toolbar")){var row=new WrapPanel();foreach(string mark in new[]{"↶","↷","B","I","U","☷","⋯"}){
                var button=NoteTool(mark,mark,null);button.Foreground=noteInk;button.Background=Brushes.Transparent;button.IsHitTestVisible=false;row.Children.Add(button);}
                body.Children.Add(row);}
            if(WidgetPart(draft,"note-text"))body.Children.Add(Label(L("На сегодня\n\n□  Завершить макет","Today\n\n□  Finish the mockup"),18,noteInk));
            if(id=="sketchnote"&&WidgetPart(draft,"note-ink"))body.Children.Add(new System.Windows.Shapes.Path{
                Data=Geometry.Parse("M2,18 Q15,1 30,12 T66,10 T112,12"),Stroke=WidgetBrush(draft,"note-ink",ColorBrush("#6280D9")),StrokeThickness=2,Margin=new Thickness(2,3,0,0)});
        }
        else if(p.StudioBlocks.ContainsKey(id)){body.Width=420;body.Children.Add(StudioLayoutView(p.StudioBlocks[id],draft));}
        else if(blockPanels.ContainsKey(id))foreach(var t in blockPanels[id].Children.OfType<TextBlock>())body.Children.Add(Label(t.Text,t.FontSize,ink));
        double scale=draft.Scale>0?draft.Scale:p.Scale;
        if(IsBuilder(id)&&!WidgetPart(draft,"content"))body.Visibility=Visibility.Collapsed;
        System.Windows.Documents.TextElement.SetFontFamily(body,WidgetFont(draft,theme=="Pixel Arcade"?"Consolas":"Segoe UI"));
        var frame=new Border{Child=body,Padding=new Thickness(16),CornerRadius=new CornerRadius(theme=="Pixel Arcade"?1:16),Background=ThemeWidgetFill(theme),LayoutTransform=new ScaleTransform(scale,scale)};
        frame.ToolTip=draft.Locked?L("Положение закреплено","Position locked"):L("Положение свободно","Position unlocked");if(id=="music"&&(String.IsNullOrEmpty(draft.Material)||draft.Material=="Тема")&&theme!="Pixel Arcade")frame.Background=ColorBrush(Palette(theme).WidgetTop);StudioMaterial(frame,draft);ApplyCustomFrame(frame,draft);if(id=="music")MusicSceneryPreview(frame,body,draft,art);return frame;
    }
}
