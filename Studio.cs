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
    static readonly string[] transportStyles={"spotify","square","outline","minimal"};
    static readonly ControlTemplate[] transportSkins={TransportSkin(40),TransportSkin(7),TransportSkin(9)};
    const string prevGeometry="M1,1 H4 V15 H1 Z M15,1 L5,8 L15,15 Z";
    const string nextGeometry="M12,1 H15 V15 H12 Z M1,1 L11,8 L1,15 Z";
    const string pauseGeometry="M2,1 H6 V15 H2 Z M10,1 H14 V15 H10 Z";
    const string playGeometry="M3,1 L15,8 L3,15 Z";
    Brush symbolInk=Brushes.White;
    static ControlTemplate TransportSkin(int radius){
        return (ControlTemplate)XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Name='disc' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='"+radius+"'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='disc' Property='Opacity' Value='.75'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='disc' Property='Opacity' Value='.56'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='disc' Property='Opacity' Value='.35'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    }
    static string TransportStyle(Placement pos){
        var style=pos!=null&&pos.Look!=null?pos.Look.TransportStyle:null;
        return Array.IndexOf(transportStyles,style)>=0?style:transportStyles[0];
    }
    static string TransportColorRole(string geometry){
        return geometry==prevGeometry?"transport-prev":geometry==nextGeometry?"transport-next":"transport-play";
    }
    static Brush TransportButtonBackground(Placement pos,bool primary,string style,Brush common){
        string custom=primary?WidgetColor(pos,"transport-play-background"):null;
        if(custom!=null)return ColorBrush(custom);
        if(primary&&(style=="spotify"||style=="square"))return common;
        var color=common as SolidColorBrush;
        return style=="square"&&color!=null?new SolidColorBrush(Color.FromArgb(30,color.Color.R,color.Color.G,color.Color.B)):Brushes.Transparent;
    }
    static Brush TransportGlyphInk(Placement pos,string role,Brush common,Brush background){
        string value=WidgetColor(pos,role);
        if(value!=null)return ColorBrush(value);
        var color=background as SolidColorBrush;
        return role=="transport-play"&&color!=null&&color.Color.A==255?SwatchInk(color.Color):common;
    }
    static void Symbol(Button b,string name,string geometry,bool primary,string style,Brush ink,Placement pos){
        bool square=style=="square", outlined=style=="outline";
        var background=TransportButtonBackground(pos,primary,style,ink);
        var fill=TransportGlyphInk(pos,TransportColorRole(geometry),ink,background);
        var key=style+geometry+fill+ink+background;
        if(!Equals(b.Tag,key)){
            b.Tag=key;b.Content=ExampleIcon(geometry,fill,primary?16:13);
            b.Template=transportSkins[square?1:outlined?2:0];
            b.Background=background;
            b.BorderBrush=outlined?ink:Brushes.Transparent;b.BorderThickness=new Thickness(outlined?1:0);
            b.Width=b.Height=primary?40:32;b.Padding=new Thickness(0);b.Margin=new Thickness(3,3,3,3);
        }
        b.ToolTip=name;AutomationProperties.SetName(b,name);
    }
    void TransportIcons(){
        var pos=p.Layout["music"];var style=TransportStyle(pos);
        Symbol(previous,L("Предыдущий трек","Previous track"),prevGeometry,false,style,symbolInk,pos);
        Symbol(toggle,playing?L("Пауза","Pause"):L("Воспроизвести","Play"),playing?pauseGeometry:playGeometry,true,style,symbolInk,pos);
        Symbol(next,L("Следующий трек","Next track"),nextGeometry,false,style,symbolInk,pos);
    }
    static StackPanel TransportPreview(string style,Brush ink,Placement pos=null){
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,IsHitTestVisible=false};
        foreach(var geometry in new[]{prevGeometry,pauseGeometry,nextGeometry}){
            var b=new Button{Focusable=false};
            Symbol(b,"",geometry,geometry==pauseGeometry,style,ink,pos);row.Children.Add(b);
        }
        return row;
    }
    void AddTransportOptions(StackPanel box,Placement draft,Action redraw){
        box.Children.Add(StudioTitle(L("Стиль кнопок","Button style"),15));
        var hint=Label(L("Для кнопок назад, пауза и вперёд.","Applies to previous, play/pause, and next."),12,StudioMuted);
        hint.Margin=new Thickness(0,4,0,8);box.Children.Add(hint);
        var names=new[]{L("Как в Spotify","Spotify-style"),L("Квадратные","Square"),L("Контурные","Outline"),L("Минимализм","Minimal")};
        var row=new WrapPanel{Margin=new Thickness(0,0,0,12)};box.Children.Add(row);
        Action refreshColors=null;
        Action highlight=()=>{foreach(Button b in row.Children)b.Background=Equals(b.Tag,TransportStyle(draft))?StudioSelected:StudioPanel;if(refreshColors!=null)refreshColors();};
        for(int i=0;i<names.Length;i++){
            string style=transportStyles[i],name=names[i];
            var button=StudioButton("",()=>{draft.Look.TransportStyle=style;highlight();redraw();});button.Tag=style;button.Width=158;
            var content=new StackPanel();content.Children.Add(TransportPreview(style,StudioText));
            var label=Label(name,12,StudioText);label.HorizontalAlignment=HorizontalAlignment.Center;content.Children.Add(label);
            button.Content=content;AutomationProperties.SetName(button,name);row.Children.Add(button);
        }
        highlight();
        refreshColors=AddTransportColorOptions(box,draft,redraw);
    }
    Action AddTransportColorOptions(StackPanel box,Placement draft,Action redraw){
        box.Children.Add(StudioTitle(L("Цвета кнопок","Button colors"),15));
        var codes=new[]{"transport-prev","transport-play","transport-next","transport-play-background"};
        var labels=new[]{L("Значок «Назад»","Previous icon"),L("Значок «Пуск / пауза»","Play / pause icon"),L("Значок «Вперёд»","Next icon"),L("Фон кнопки «Пуск / пауза»","Play / pause button background")};
        var roles=new ComboBox{Name="TransportColorRole",ItemsSource=labels,SelectedIndex=0,Margin=new Thickness(0,5,0,6)};
        AutomationProperties.SetName(roles,L("Выбрать цвет кнопки плеера","Choose a playback button color"));box.Children.Add(roles);
        var row=new DockPanel{Margin=new Thickness(0,0,0,4)};box.Children.Add(row);
        var swatch=new Border{Width=34,Margin=new Thickness(0,0,7,0),CornerRadius=new CornerRadius(7),BorderBrush=StudioEdge,BorderThickness=new Thickness(1)};
        DockPanel.SetDock(swatch,Dock.Left);row.Children.Add(swatch);
        var hex=new TextBox{Name="TransportColorHex",ToolTip=L("#RRGGBB; пусто - цвет по умолчанию","#RRGGBB; leave blank to use the default color"),Text=WidgetColor(draft,codes[0])??""};
        AutomationProperties.SetName(hex,L("HEX-код цвета кнопки","Button color HEX code"));row.Children.Add(hex);
        var feedback=Label("",12,StudioMuted);box.Children.Add(feedback);
        Action updateSwatch=()=>{
            int index=roles.SelectedIndex;if(index<0)return;
            string value=hex.Text.Trim();bool valid=ValidAccent(value);
            Brush common=WidgetBrush(draft,"transport",WidgetBrush(draft,"text",ThemeWidgetInk(draft)));
            var background=TransportButtonBackground(draft,true,TransportStyle(draft),common);
            swatch.Background=valid?ColorBrush(value):index==3?background:TransportGlyphInk(draft,codes[index],common,background);
            feedback.Text=valid?L("Свой цвет","Custom color"):value.Length==0?L("Цвет по умолчанию","Default color"):L("Введите цвет в формате #RRGGBB","Use the #RRGGBB format");
        };
        bool selecting=false;
        roles.SelectionChanged+=(sender,args)=>{
            if(roles.SelectedIndex<0)return;
            selecting=true;hex.Text=WidgetColor(draft,codes[roles.SelectedIndex])??"";selecting=false;updateSwatch();
        };
        hex.TextChanged+=(sender,args)=>{
            if(!selecting&&roles.SelectedIndex>=0){
                string value=hex.Text.Trim(),key=codes[roles.SelectedIndex];
                if(value.Length==0){draft.Look.Colors.Remove(key);redraw();}
                else if(ValidAccent(value)){draft.Look.Colors[key]=value.ToUpperInvariant();redraw();}
            }
            updateSwatch();
        };
        var paletteHost=new StackPanel();
        var palette=new Expander{Header=L("Палитра и пипетка","Palette and eyedropper"),Content=paletteHost,Foreground=StudioMuted,Margin=new Thickness(0,5,0,6)};
        palette.Expanded+=(sender,args)=>{if(paletteHost.Children.Count==0)StudioColorPicker(paletteHost,hex);};box.Children.Add(palette);
        box.Children.Add(StudioButton(L("Сбросить цвет кнопки","Reset button color"),()=>hex.Clear()));
        updateSwatch();return updateSwatch;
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
    static Brush PixelPaper(){
        var drawing=new DrawingGroup();
        using(var dc=drawing.Open()){
            dc.DrawRectangle(ColorBrush("#172826"),null,new Rect(0,0,8,8));
            dc.DrawRectangle(ColorBrush("#263E36"),null,new Rect(0,0,2,2));
        }
        return new DrawingBrush(drawing){TileMode=TileMode.Tile,ViewportUnits=BrushMappingMode.Absolute,Viewport=new Rect(0,0,8,8)};
    }
}

