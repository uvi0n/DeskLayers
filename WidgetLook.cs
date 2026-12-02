using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public sealed class WidgetLook {
    public string Font="";
    public Dictionary<string,string> Colors=new Dictionary<string,string>();
    public Dictionary<string,bool> Parts=new Dictionary<string,bool>();
    public WidgetLook Copy(){
        return new WidgetLook{Font=Font??"",Colors=new Dictionary<string,string>(Colors??new Dictionary<string,string>()),Parts=new Dictionary<string,bool>(Parts??new Dictionary<string,bool>())};
    }
}
public partial class Desk {
    TextBlock clockDay,weatherCity,weatherUpdated,weatherZone;
    const string DefaultFont="По умолчанию";
    static readonly CultureInfo widgetRussian=new CultureInfo("ru-RU");
    static bool WidgetPart(Placement pos,string code){
        bool on;
        return pos==null||pos.Look==null||pos.Look.Parts==null||!pos.Look.Parts.TryGetValue(code,out on)||on;
    }
    static string WidgetColor(Placement pos,string code){
        string v;
        return pos!=null&&pos.Look!=null&&pos.Look.Colors!=null&&pos.Look.Colors.TryGetValue(code,out v)&&ValidAccent(v)?v:null;
    }
    static Brush WidgetBrush(Placement pos,string code,Brush fallback){
        string value=WidgetColor(pos,code);return value==null?fallback:ColorBrush(value);
    }
    static FontFamily WidgetFont(Placement pos,string fallback){
        string font=pos!=null&&pos.Look!=null?pos.Look.Font:null;
        return new FontFamily(String.IsNullOrWhiteSpace(font)||font==DefaultFont?fallback:font);
    }
    static string[][] VisualParts(string id){
        if(id=="clock")return new[]{new[]{"time","Время"},new[]{"weekday","День недели"},new[]{"date","Дата"}};
        if(id=="weather")return new[]{new[]{"city","Город"},new[]{"temperature","Температура"},new[]{"updated","Время обновления"},new[]{"zone","Часовой пояс"}};
        if(id=="calendar")return new[]{new[]{"heading","Дата сверху"},new[]{"month-nav","Листание месяцев и заголовок"},new[]{"weekdays","Дни недели над сеткой"}};
        if(IsNote(id))return id=="sketchnote"?new[]{new[]{"note-toolbar","Панель заметки"},new[]{"note-text","Текст"},new[]{"note-fold","Уголок стикера"},new[]{"note-ink","Рисунок"}}:
            new[]{new[]{"note-toolbar","Панель заметки"},new[]{"note-text","Текст"},new[]{"note-fold","Уголок стикера"}};
        if(IsMedia(id))return new[]{new[]{"media-content","Фото, GIF или видео"},new[]{"media-placeholder","Заглушка без файла"},new[]{"media-error","Сообщения об ошибках"}};
        if(id=="music")return new string[0][];
        return new[]{new[]{"content","Содержимое конструктора"}};
    }
    static string[][] VisualColors(string id){
        var items=new List<string[]>{new[]{"text","Основной текст"},new[]{"accent","Доп. текст и акцент"},new[]{"border","Рамка"}};
        if(id=="clock")items.AddRange(new[]{new[]{"time","Цифры часов"},new[]{"weekday","День недели"},new[]{"date","Дата"}});
        if(id=="weather")items.AddRange(new[]{new[]{"city","Город"},new[]{"temperature","Температура"},new[]{"updated","Время обновления"},new[]{"zone","Часовой пояс"}});
        if(id=="calendar")items.AddRange(new[]{new[]{"heading","Дата сверху"},new[]{"month-nav","Заголовок месяца"},new[]{"weekdays","Подписи дней недели"},new[]{"days","Числа месяца"}});
        if(id=="music")items.AddRange(new[]{new[]{"title","Название трека"},new[]{"artist","Исполнитель"},new[]{"transport","Кнопки плеера"},new[]{"timeline","Шкала и отметки времени"},new[]{"lyrics","Текст трека"}});
        if(IsNote(id))items.AddRange(new[]{new[]{"note-text","Текст заметки"},new[]{"note-ink","Цвет нового штриха"}});
        return items.ToArray();
    }
    void AddWidgetLook(StackPanel box,string id,Placement draft,Action redraw){
        if(draft.Look==null)draft.Look=new WidgetLook();
        var body=new StackPanel();
        var names=new[]{DefaultFont,"Segoe UI","Segoe UI Variable","Bahnschrift","Arial","Calibri","Cambria","Cascadia Mono","Consolas","Georgia","Verdana","Times New Roman"};
        var installed=Fonts.SystemFontFamilies.Select(f=>f.Source).OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase);
        var all=names.Concat(installed).Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray();
        body.Children.Add(Label("Шрифт · установленный в Windows",13,StudioMuted));
        var fonts=new ComboBox{ItemsSource=all,SelectedItem=String.IsNullOrEmpty(draft.Look.Font)?DefaultFont:draft.Look.Font,Margin=new Thickness(0,4,0,9),IsTextSearchEnabled=true};body.Children.Add(fonts);
        fonts.SelectionChanged+=(s,e)=>{var f=fonts.SelectedItem as string;draft.Look.Font=f==DefaultFont?"":f??"";redraw();};
        var descriptors=VisualColors(id);
        var role=new ComboBox{ItemsSource=descriptors.Select(x=>x[1]).ToArray(),SelectedIndex=0,Margin=new Thickness(0,4,0,6)};
        body.Children.Add(Label("Цвет элемента",13,StudioMuted));body.Children.Add(role);
        var chip=new TextBox{Margin=new Thickness(0,0,0,5),ToolTip="#RRGGBB; пусто — цвет темы",Text=WidgetColor(draft,"text")??""};body.Children.Add(chip);
        bool changing=false;
        chip.TextChanged+=(s,e)=>{
            if(changing||role.SelectedIndex<0)return;string k=descriptors[role.SelectedIndex][0],hex=chip.Text.Trim();
            if(hex.Length==0){draft.Look.Colors.Remove(k);redraw();}
            else if(ValidAccent(hex)){draft.Look.Colors[k]=hex.ToUpperInvariant();redraw();}
        };
        role.SelectionChanged+=(s,e)=>{if(role.SelectedIndex<0)return;changing=true;chip.Text=WidgetColor(draft,descriptors[role.SelectedIndex][0])??"";changing=false;};
        var paletteHost=new StackPanel();var picker=new Expander{Header="Палитра и пипетка",Content=paletteHost,Foreground=StudioMuted,Margin=new Thickness(0,2,0,7)};body.Children.Add(picker);
        picker.Expanded+=(s,e)=>{if(paletteHost.Children.Count==0)StudioColorPicker(paletteHost,chip);};
        body.Children.Add(StudioButton("Вернуть цвет темы",()=>chip.Clear()));
        box.Children.Add(new Expander{Header="Шрифт и цвета",Content=body,Foreground=StudioMuted,Margin=new Thickness(0,8,0,4)});
        var elements=new StackPanel();
        foreach(var part in VisualParts(id)){
            string code=part[0];var visible=Option(elements,part[1],WidgetPart(draft,code));
            Action refresh=()=>{draft.Look.Parts[code]=visible.IsChecked==true;redraw();};
            visible.Checked+=(s,e)=>refresh();visible.Unchecked+=(s,e)=>refresh();
        }
        if(elements.Children.Count>0)box.Children.Add(new Expander{Header="Элементы виджета",Content=elements,Foreground=StudioMuted,Margin=new Thickness(0,4,0,6)});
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
        var accent=WidgetBrush(pos,"accent",ColorBrush("#A0DCDD"));
        clock.Foreground=WidgetBrush(pos,"time",WidgetBrush(pos,"text",white));
        clockDay.Foreground=WidgetBrush(pos,"weekday",accent);date.Foreground=WidgetBrush(pos,"date",accent);
        clock.Visibility=ShowIf(WidgetPart(pos,"time"));clockDay.Visibility=ShowIf(WidgetPart(pos,"weekday"));date.Visibility=ShowIf(WidgetPart(pos,"date"));
        double size=ClockType(w.ActualWidth>0?w.ActualWidth:w.Width,w.ActualHeight>0?w.ActualHeight:w.Height,pos.Scale>0?pos.Scale:p.Scale,clockDay.Visibility==Visibility.Visible||date.Visibility==Visibility.Visible);
        clock.FontSize=size;clockDay.FontSize=date.FontSize=Bound(size*.32,11,45);
    }
    void ApplyWeatherLooks(Placement pos){
        if(weather==null)return;
        var additional=WidgetBrush(pos,"accent",ColorBrush("#A0DCDD"));
        var content=WidgetBrush(pos,"text",white);
        weatherCity.Visibility=ShowIf(WidgetPart(pos,"city"));weatherCity.Foreground=WidgetBrush(pos,"city",content);
        weather.Visibility=ShowIf(WidgetPart(pos,"temperature"));weather.Foreground=WidgetBrush(pos,"temperature",content);
        weatherUpdated.Visibility=ShowIf(WidgetPart(pos,"updated")&&p.Updated!=DateTime.MinValue);weatherUpdated.Foreground=WidgetBrush(pos,"updated",additional);
        weatherZone.Visibility=ShowIf(WidgetPart(pos,"zone")&&!String.IsNullOrEmpty(p.Zone));weatherZone.Foreground=WidgetBrush(pos,"zone",additional);
    }
    void UpdateWeatherFields(){
        if(weather==null||!p.Layout.ContainsKey("weather"))return;
        weatherCity.Text=String.IsNullOrEmpty(p.City)?"Выберите город":p.City;
        weather.Text=String.IsNullOrEmpty(p.Forecast)?"— °C":p.Forecast;
        weatherUpdated.Text=p.Updated==DateTime.MinValue?"":p.Updated.ToLocalTime().ToString("dd.MM HH:mm");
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
            title.Foreground=WidgetBrush(pos,"title",ink);artist.Foreground=WidgetBrush(pos,"artist",accent);
            var timelineInk=WidgetBrush(pos,"timeline",accent);elapsed.Foreground=endTime.Foreground=track.Foreground=timelineInk;
            symbolInk=WidgetBrush(pos,"transport",ink);TransportIcons();if(volumeSlider!=null){volumeSlider.Foreground=symbolInk;var shape=volumeToggle.Content as System.Windows.Shapes.Path;if(shape!=null)shape.Stroke=symbolInk;}
            if(currentLyric!=null)currentLyric.Foreground=WidgetBrush(pos,"lyrics",ink);
        }
    }
}