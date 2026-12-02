using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public sealed class WidgetLook {
    public string Font="";
    public int LyricLines=2;
    public bool LyricKeepAll=true;
    public double MusicHeaderScale=1;
    public bool WaveOn=false,WaveReverse=false;
    public string WaveStyle="mirror",WaveSlot="right";
    public double WaveWidth=75,WaveHeight=33,WaveX=0,WaveY=0,WaveDensity=30,WaveOpacity=85,WaveGain=1.35,WaveSmooth=60;
    public double LyricFontSize=13,LyricFadeMs=225,LyricHeight=0;
    public double MusicCoverRound=-1;
    public string LyricsStyle="fade",TransportStyle="spotify",VolumeAlignment="right",PlayerLayout="classic";
    public Dictionary<string,string> Colors=new Dictionary<string,string>();
    public Dictionary<string,bool> Parts=new Dictionary<string,bool>();
    public WidgetLook Copy(){
        return new WidgetLook{Font=Font??"",MusicCoverRound=MusicCoverRound,MusicHeaderScale=MusicHeaderScale,WaveOn=WaveOn,WaveReverse=WaveReverse,WaveStyle=WaveStyle,WaveSlot=WaveSlot,WaveWidth=WaveWidth,WaveHeight=WaveHeight,WaveX=WaveX,WaveY=WaveY,WaveDensity=WaveDensity,WaveOpacity=WaveOpacity,WaveGain=WaveGain,WaveSmooth=WaveSmooth,LyricsStyle=LyricsStyle,LyricLines=LyricLines,LyricKeepAll=LyricKeepAll,LyricFontSize=LyricFontSize,LyricFadeMs=LyricFadeMs,LyricHeight=LyricHeight,TransportStyle=TransportStyle??"spotify",VolumeAlignment=VolumeAlignment??"right",PlayerLayout=PlayerLayout??"classic",Colors=new Dictionary<string,string>(Colors??new Dictionary<string,string>()),Parts=new Dictionary<string,bool>(Parts??new Dictionary<string,bool>())};
    }
}
public partial class Desk {
    TextBlock clockDay,weatherCity,weatherUpdated,weatherZone;
    const string DefaultFont="По умолчанию";
    static CultureInfo widgetRussian { get { return UiCulture; } }
    static bool WidgetPart(Placement pos,string code){
        bool on;
        return pos==null||pos.Look==null||pos.Look.Parts==null||!pos.Look.Parts.TryGetValue(code,out on)||on;
    }
    static string WidgetColor(Placement pos,string code){
        string v;
        return pos!=null&&pos.Look!=null&&pos.Look.Colors!=null&&pos.Look.Colors.TryGetValue(code,out v)&&ValidAccent(v)?v:null;
    }
    static Brush WidgetBrush(Placement pos,string code,Brush fallback){
        bool foreground=code!="background"&&code!="border"&&code!="note-ink";
        string value=(foreground?WidgetColor(pos,"unified-ink"):null)??WidgetColor(pos,code);
        return value==null?fallback:ColorBrush(value);
    }
    static FontFamily WidgetFont(Placement pos,string fallback){
        string font=pos!=null&&pos.Look!=null?pos.Look.Font:null;
        return new FontFamily(String.IsNullOrWhiteSpace(font)||font==DefaultFont?fallback:font);
    }
    static string[][] VisualParts(string id){
        if(id=="clock")return new[]{new[]{"time",L("Время","Time")},new[]{"weekday",L("День недели","Day of the week")},new[]{"date",L("Дата","Date")}};
        if(id=="weather")return new[]{new[]{"weather-icon",L("Значок погоды","Weather icon")},new[]{"city",L("Город","City")},new[]{"temperature",L("Температура","Temperature")},new[]{"updated",L("Время обновления","Last updated")},new[]{"zone",L("Часовой пояс","Time zone")}};
        if(id=="calendar")return new[]{new[]{"heading",L("Дата сверху","Date header")},new[]{"month-nav",L("Листание месяцев и заголовок","Month title and navigation")},new[]{"weekdays",L("Дни недели над сеткой","Weekday headers")}};
        if(IsNote(id))return id=="sketchnote"?new[]{new[]{"note-toolbar",L("Панель заметки","Note toolbar")},new[]{"note-text",L("Текст","Text")},new[]{"note-fold",L("Уголок стикера","Folded corner")},new[]{"note-ink",L("Рисунок","Drawing")}}:
            new[]{new[]{"note-toolbar",L("Панель заметки","Note toolbar")},new[]{"note-text",L("Текст","Text")},new[]{"note-fold",L("Уголок стикера","Folded corner")}};
        if(IsMedia(id))return new[]{new[]{"media-content",L("Фото, GIF или видео","Photo, GIF or video")},new[]{"media-placeholder",L("Заглушка без файла","Empty state")},new[]{"media-error",L("Сообщения об ошибках","Error messages")}};
        if(id=="music"||id=="markets")return new string[0][];
        return new[]{new[]{"content",L("Содержимое конструктора","Builder content")}};
    }
    static string[][] VisualColors(string id){
        var items=new List<string[]>{new[]{"text",L("Основной текст","Main text")},new[]{"accent",L("Доп. текст и акцент","Secondary text and accent")},new[]{"border",L("Рамка","Border")}};
        if(id=="clock")items.AddRange(new[]{new[]{"time",L("Цифры часов","Clock digits")},new[]{"weekday",L("День недели","Day of the week")},new[]{"date",L("Дата","Date")}});
        if(id=="weather")items.AddRange(new[]{new[]{"weather-icon",L("Значок погоды","Weather icon")},new[]{"city",L("Город","City")},new[]{"temperature",L("Температура","Temperature")},new[]{"updated",L("Время обновления","Last updated")},new[]{"zone",L("Часовой пояс","Time zone")}});
        if(id=="markets")items.AddRange(new[]{new[]{"heading",L("Заголовок","Heading")},new[]{"market-code",L("Коды валют","Currency codes")},new[]{"market-value",L("Суммы","Amounts")},new[]{"market-status",L("Время обновления и статус","Update time and status")}});
        if(id=="calendar")items.AddRange(new[]{new[]{"heading",L("Дата сверху","Date header")},new[]{"month-nav",L("Заголовок месяца","Month title")},new[]{"weekdays",L("Подписи дней недели","Weekday labels")},new[]{"days",L("Числа месяца","Dates in the grid")}});
        if(id=="music")items.AddRange(new[]{new[]{"title",L("Название трека","Track title")},new[]{"artist",L("Исполнитель","Artist")},new[]{"player-name",L("Название плеера","Player name")},new[]{"transport",L("Громкость и базовый цвет значков","Volume and default icon color")},new[]{"timeline",L("Шкала и отметки времени","Progress bar and timestamps")},new[]{"lyrics",L("Активная строка текста трека","Current lyric line")},new[]{"lyrics-next",L("Следующая строка текста трека","Next lyric line")}});
        if(IsNote(id))items.AddRange(new[]{new[]{"note-text",L("Текст заметки","Note text")},new[]{"note-ink",L("Цвет нового штриха","New stroke color")}});
        return items.ToArray();
    }
    static readonly Lazy<string[]> installedWidgetFonts=new Lazy<string[]>(()=>new[]{"Segoe UI","Segoe UI Variable","Bahnschrift","Arial","Cascadia Mono","Consolas","Georgia","Verdana"}
        .Concat(Fonts.SystemFontFamilies.Select(f=>f.Source).OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase)).Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray());
    static readonly DataTemplate fontChoice=(DataTemplate)System.Windows.Markup.XamlReader.Parse(
        "<DataTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'><TextBlock Text='{Binding}' FontFamily='{Binding}' Padding='2,3'/></DataTemplate>");
    void AddWidgetLook(StackPanel box,string id,Placement draft,Action redraw){
        if(draft.Look==null)draft.Look=new WidgetLook();
        var body=new StackPanel();box.Children.Add(body);
        string defaultFontLabel=L(DefaultFont,"Default");
        string selected=String.IsNullOrEmpty(draft.Look.Font)||draft.Look.Font==DefaultFont?defaultFontLabel:draft.Look.Font;
        var all=new[]{defaultFontLabel}.Concat(installedWidgetFonts.Value).Concat(new[]{selected}).Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray();
        body.Children.Add(StudioTitle(L("Шрифт виджета","Widget font"),15));
        var searchFont=new TextBox{Name="WidgetFontSearch",Margin=new Thickness(0,6,0,3),ToolTip=L("Начните вводить название","Type part of a font name")};
        var searchHint=Label(L("Поиск по установленным шрифтам","Search installed fonts"),12,StudioMuted);
        searchHint.Margin=new Thickness(0,4,0,0);body.Children.Add(searchHint);body.Children.Add(searchFont);
        var fonts=new ComboBox{Name="WidgetFontChoice",ItemsSource=all,SelectedItem=selected,ItemTemplate=fontChoice,Margin=new Thickness(0,3,0,7),IsTextSearchEnabled=true,MaxDropDownHeight=240};
        System.Windows.Automation.AutomationProperties.SetName(fonts,L("Выбрать шрифт","Choose a font"));body.Children.Add(fonts);
        var fontSample=Label(L("Аа Бб Вв · Aa Bb Cc · 12:45","Aa Bb Cc · Аа Бб Вв · 12:45"),21,StudioText);
        var sampleFrame=StudioCard(fontSample,9);sampleFrame.Margin=new Thickness(0,0,0,12);body.Children.Add(sampleFrame);
        var noMatch=Label(L("Шрифт не найден.","No matching fonts."),12,StudioMuted);noMatch.Visibility=Visibility.Collapsed;body.Children.Insert(body.Children.Count-1,noMatch);
        Action showSample=()=>fontSample.FontFamily=WidgetFont(draft,WidgetTheme(draft)=="Pixel Arcade"?"Consolas":"Segoe UI");showSample();
        bool filtering=false;
        fonts.SelectionChanged+=(sender,eventArgs)=>{
            if(filtering||!(fonts.SelectedItem is string))return;selected=(string)fonts.SelectedItem;
            draft.Look.Font=selected==defaultFontLabel?"":selected;showSample();redraw();
        };
        searchFont.TextChanged+=(sender,eventArgs)=>{
            string q=searchFont.Text.Trim();var hits=all.Where(name=>name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0).ToArray();
            filtering=true;fonts.ItemsSource=hits;fonts.SelectedItem=selected;filtering=false;
            noMatch.Visibility=ShowIf(hits.Length==0);
        };
        searchFont.KeyDown+=(sender,eventArgs)=>{
            if(eventArgs.Key!=System.Windows.Input.Key.Down && eventArgs.Key!=System.Windows.Input.Key.Enter)return;
            if(fonts.Items.Count==0)return;
            if(eventArgs.Key==System.Windows.Input.Key.Enter&&fonts.Items.Count==1)fonts.SelectedIndex=0;
            else{fonts.Focus();fonts.IsDropDownOpen=true;}
            eventArgs.Handled=true;
        };
        body.Children.Add(StudioTitle(L("Цвета элементов","Element colors"),15));
        var descriptors=VisualColors(id).Concat(new[]{new[]{"unified-ink",L("Общий цвет текста и значков","Shared text and icon color")}}).ToArray();
        var unifiedNote=Label("",12,StudioMuted);unifiedNote.TextWrapping=TextWrapping.Wrap;
        var role=new ComboBox{Name="WidgetColorRole",ItemsSource=descriptors.Select(x=>x[1]).ToArray(),SelectedIndex=0,Margin=new Thickness(0,6,0,6)};
        System.Windows.Automation.AutomationProperties.SetName(role,L("Выбрать элемент для настройки цвета","Choose an element to recolor"));
        var quickClockColors=new List<Action>();
        if(id=="clock"){
            var choices=new WrapPanel{Name="ClockColorRoleQuickChoices",Margin=new Thickness(0,4,0,1)};body.Children.Add(choices);
            foreach(string roleKey in new[]{"time","weekday","date"}){
                string key=roleKey;int index=Array.FindIndex(descriptors,item=>item[0]==key);
                string name=descriptors[index][1];
                var button=StudioButton(name,()=>role.SelectedIndex=index);button.Tag=key;button.Padding=new Thickness(8,5,8,5);
                var content=new DockPanel();
                var sample=new Border{Width=13,Height=13,CornerRadius=new CornerRadius(4),Margin=new Thickness(0,0,6,0),BorderBrush=StudioEdge,BorderThickness=new Thickness(1)};
                DockPanel.SetDock(sample,Dock.Left);content.Children.Add(sample);content.Children.Add(new TextBlock{Text=name});
                button.Content=content;System.Windows.Automation.AutomationProperties.SetName(button,name);choices.Children.Add(button);
                quickClockColors.Add(()=>{
                    bool selectedRole=role.SelectedIndex==index;
                    button.Background=selectedRole?StudioSelected:StudioPanel;
                    button.FontWeight=selectedRole?FontWeights.SemiBold:FontWeights.Normal;
                    Brush fallback=key=="time"?WidgetBrush(draft,"text",ThemeWidgetInk(draft)):ThemeWidgetAccent(draft);
                    sample.Background=WidgetBrush(draft,key,fallback);
                });
            }
        }
        body.Children.Add(role);
        body.Children.Add(StudioButton(L("Общий цвет","Shared color"),()=>role.SelectedIndex=descriptors.Length-1));
        body.Children.Add(unifiedNote);
        var colorField=new DockPanel{Margin=new Thickness(0,0,0,5)};body.Children.Add(colorField);
        var swatch=new Border{Width=34,Margin=new Thickness(0,0,7,0),CornerRadius=new CornerRadius(7),BorderBrush=StudioEdge,BorderThickness=new Thickness(1)};
        DockPanel.SetDock(swatch,Dock.Left);colorField.Children.Add(swatch);
        var chip=new TextBox{Name="WidgetColorHex",ToolTip=L("#RRGGBB или rgb(29, 185, 84)","Use #RRGGBB or rgb(29, 185, 84)"),Text=WidgetColor(draft,"text")??""};colorField.Children.Add(chip);
        var colorStatus=Label("",12,StudioMuted);body.Children.Add(colorStatus);
        bool changing=false;
        Action paintSwatch=()=>{
            var value=NormalizeColorInput(chip.Text);string k=descriptors[Math.Max(0,role.SelectedIndex)][0];
            swatch.Background=value!=null?ColorBrush(value):k=="border"?StudioEdge:k=="text"?ThemeWidgetInk(draft):ThemeWidgetAccent(draft);
            colorStatus.Text=value!=null?value:String.IsNullOrWhiteSpace(chip.Text)?L("Цвет темы","Theme color"):L("Пример: #1DB954 или rgb(29, 185, 84)","Example: #1DB954 or rgb(29, 185, 84)");
            bool unified=WidgetColor(draft,"unified-ink")!=null;
            unifiedNote.Text=unified?L("Общий цвет включён. Сбросьте его, чтобы вернуть отдельные цвета.","Shared color is on. Reset it to restore individual colors."):
                k=="unified-ink"?L("Один цвет для текста и значков; фон не меняется.","One color for text and icons; backgrounds stay the same."):"";
            unifiedNote.Visibility=ShowIf(unifiedNote.Text.Length>0);
            foreach(var paint in quickClockColors)paint();
        };
        chip.TextChanged+=(sender,eventArgs)=>{
            if(!changing&&role.SelectedIndex>=0){
                string k=descriptors[role.SelectedIndex][0],hex=NormalizeColorInput(chip.Text);
                if(String.IsNullOrWhiteSpace(chip.Text)){draft.Look.Colors.Remove(k);redraw();}
                else if(hex!=null){draft.Look.Colors[k]=hex;redraw();}
            }
            paintSwatch();
        };
        role.SelectionChanged+=(sender,eventArgs)=>{if(role.SelectedIndex<0)return;changing=true;chip.Text=WidgetColor(draft,descriptors[role.SelectedIndex][0])??"";changing=false;paintSwatch();};
        paintSwatch();body.Loaded+=(sender,args)=>{showSample();paintSwatch();};
        var paletteHost=new StackPanel();var picker=new Expander{Header=L("Палитра и пипетка","Palette and eyedropper"),Content=paletteHost,Foreground=StudioMuted,Margin=new Thickness(0,5,0,7)};body.Children.Add(picker);
        picker.Expanded+=(sender,eventArgs)=>{if(paletteHost.Children.Count==0)StudioColorPicker(paletteHost,chip);};
        body.Children.Add(StudioButton(L("Вернуть цвет темы","Reset to theme color"),()=>chip.Clear()));
    }
    void AddWidgetParts(StackPanel box,string id,Placement draft,Action redraw){
        var parts=VisualParts(id);if(parts.Length==0)return;
        var title=StudioTitle(L("Что показывать","Show these elements"),15);title.Margin=new Thickness(0,8,0,4);box.Children.Add(title);
        foreach(var part in parts){
            string code=part[0];var visible=Option(box,part[1],WidgetPart(draft,code));
            Action refresh=()=>{draft.Look.Parts[code]=visible.IsChecked==true;redraw();};
            visible.Checked+=(s,e)=>refresh();visible.Unchecked+=(s,e)=>refresh();
        }
    }
    static double ClockType(double width,double height,double scale,bool hasMetadata){
        if(Double.IsNaN(width)||width<=0)width=218;
        if(Double.IsNaN(height)||height<=0)height=105;
        double scene=Math.Min(width/218,height/(hasMetadata?105:82));
        double maxWidth=(width/Math.Max(.5,scale)-38)/3.35;
        double maxHeight=(height/Math.Max(.5,scale)-23)/(hasMetadata?1.33:1.04);
        return Bound(Math.Min(46*scene,Math.Min(maxWidth,maxHeight)),13,250);
    }
    void ClockLooks(Window w,Placement pos){
        if(clock==null||date==null||clockDay==null)return;
        var accent=ThemeWidgetAccent(pos);
        clock.Foreground=WidgetBrush(pos,"time",WidgetBrush(pos,"text",ThemeWidgetInk(pos)));
        clockDay.Foreground=WidgetBrush(pos,"weekday",accent);date.Foreground=WidgetBrush(pos,"date",accent);
        clock.Visibility=ShowIf(WidgetPart(pos,"time"));clockDay.Visibility=ShowIf(WidgetPart(pos,"weekday"));date.Visibility=ShowIf(WidgetPart(pos,"date"));
        double size=ClockType(w.ActualWidth>0?w.ActualWidth:w.Width,w.ActualHeight>0?w.ActualHeight:w.Height,pos.Scale>0?pos.Scale:p.Scale,clockDay.Visibility==Visibility.Visible||date.Visibility==Visibility.Visible);
        clock.FontSize=size;clockDay.FontSize=date.FontSize=Bound(size*.32,11,45);
    }
    void ApplyWeatherLooks(Placement pos){
        if(weather==null)return;
        PaintWeatherGlyph(liveWeatherGlyph,pos);
        var additional=ThemeWidgetAccent(pos);
        var content=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
        weatherCity.Visibility=ShowIf(WidgetPart(pos,"city"));weatherCity.Foreground=WidgetBrush(pos,"city",content);
        weather.Visibility=ShowIf(WidgetPart(pos,"temperature"));weather.Foreground=WidgetBrush(pos,"temperature",content);
        weatherUpdated.Visibility=ShowIf(WidgetPart(pos,"updated")&&p.Updated!=DateTime.MinValue);weatherUpdated.Foreground=WidgetBrush(pos,"updated",additional);
        weatherZone.Visibility=ShowIf(WidgetPart(pos,"zone")&&!String.IsNullOrEmpty(p.Zone));weatherZone.Foreground=WidgetBrush(pos,"zone",additional);
    }
    void UpdateWeatherFields(){
        if(weather==null||!p.Layout.ContainsKey("weather"))return;
        weatherCity.Text=String.IsNullOrEmpty(p.City)?L("Выберите город","Choose a city"):p.City;
        weather.Text=String.IsNullOrEmpty(p.Forecast)?"— °C":p.Forecast;
        weatherUpdated.Text=p.Updated==DateTime.MinValue?"":p.Updated.ToLocalTime().ToString(L("dd.MM HH:mm","dd MMM HH:mm"),UiCulture);
        weatherZone.Text=p.Zone??"";ApplyWeatherLooks(p.Layout["weather"]);
    }
    static bool FullyClearBackground(Placement pos){return pos.Material=="Прозрачный"||(!String.IsNullOrEmpty(pos.Material)&&pos.Material!="Тема"&&pos.MaterialOpacity<=.001);}
    static void ApplyCustomFrame(Border frame,Placement pos){
        string fill=WidgetColor(pos,"background"),outline=WidgetColor(pos,"border");
        if(fill!=null&&String.IsNullOrEmpty(pos.Material))frame.Background=ColorBrush(fill);
        if(outline!=null){frame.BorderBrush=ColorBrush(outline);frame.BorderThickness=new Thickness(1);}
    }
    void ApplySpecificLook(string id,Window window,Border frame,Placement pos,Brush ink,Brush accent){
        if(id=="clock")ClockLooks(window,pos);
        else if(id=="weather")ApplyWeatherLooks(pos);
        else if(id=="calendar"){calendar.Visibility=ShowIf(WidgetPart(pos,"heading"));calendar.Foreground=WidgetBrush(pos,"heading",ink);monthKey="";}
        else if(IsNote(id))notes[id].Personalize(pos,WidgetFont(pos,"Segoe UI"),WidgetBrush(pos,"note-text",ink));
        else if(IsBuilder(id)){var stack=frame.Child as StackPanel;if(stack!=null)stack.Visibility=ShowIf(WidgetPart(pos,"content"));}
        if(id=="music"){
            ApplyMusicCoverLook(pos);
            title.Foreground=WidgetBrush(pos,"title",ink);artist.Foreground=WidgetBrush(pos,"artist",accent);
            var timelineInk=WidgetBrush(pos,"timeline",accent);elapsed.Foreground=endTime.Foreground=track.Foreground=timelineInk;
            playerName.Foreground=WidgetBrush(pos,"player-name",accent);
            symbolInk=WidgetBrush(pos,"transport",ink);TransportIcons();ApplyVolumeAppearance(pos,symbolInk);
            if(studioLyricsPanel!=null){studioLyricsPanel.SetLook(pos,ink,accent);ApplyLyricArea(pos);}
            if(plainLyricText!=null)plainLyricText.Foreground=WidgetBrush(pos,"lyrics",ink);
        }
    }
}