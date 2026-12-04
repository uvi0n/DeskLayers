using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

public sealed class CalendarAgendaEntry {
    public string Day="";
    public string Title="";
    public CalendarAgendaEntry Copy(){return (CalendarAgendaEntry)MemberwiseClone();}
}

public partial class Desk {
    sealed class CalendarAgendaRow {
        public DateTime Date;
        public string Title,Key;
        public bool IsHoliday;
    }
    static bool CalendarShowsAgenda(Placement pos){return pos.Look!=null&&pos.Look.CalendarView=="agenda";}
    static string CleanCalendarAgendaTitle(string raw){
        return new String((raw??"").Trim().Where(x=>!Char.IsControl(x)&&Char.GetUnicodeCategory(x)!=UnicodeCategory.Format).Take(100).ToArray()).Trim();
    }
    static bool ReadAgendaDay(string input,out DateTime date){
        return DateTime.TryParseExact(input,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date)&&date.Year>=1900&&date.Year<=2200;
    }
    static CalendarAgendaRow[] CalendarSavedAgenda(Placement pos){
        var records=pos.Look==null?null:pos.Look.CalendarEvents;
        if(records==null)return new CalendarAgendaRow[0];
        var result=new List<CalendarAgendaRow>();
        var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in records.Take(64)){
            DateTime date;
            if(entry==null||!ReadAgendaDay(entry.Day,out date))continue;
            var title=CleanCalendarAgendaTitle(entry.Title);
            if(title.Length==0)continue;
            string key=CalendarHolidayKey(date)+"|"+title;
            if(keys.Add(key))result.Add(new CalendarAgendaRow{Date=date,Title=title,Key=key});
        }
        return result.OrderBy(x=>x.Date).ThenBy(x=>x.Title,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    static CalendarAgendaRow[] CalendarUpcomingAgenda(Placement pos,DateTime today){
        return CalendarSavedAgenda(pos).Concat(CalendarHolidayDates(pos.Look).Select(x=>new CalendarAgendaRow{Date=x,Key=CalendarHolidayKey(x),IsHoliday=true}))
            .Where(x=>x.Date>=today.Date).OrderBy(x=>x.Date).ThenBy(x=>x.IsHoliday).Take(5).ToArray();
    }
    static string CalendarAgendaKey(Placement pos){
        if(!CalendarShowsAgenda(pos))return "month";
        return "agenda:"+String.Join("\n",CalendarSavedAgenda(pos).Select(x=>x.Key).Concat(CalendarHolidayDates(pos.Look).Select(CalendarHolidayKey)));
    }
    static string CalendarAgendaTitle(CalendarAgendaRow row){return row.IsHoliday?L("Праздник","Holiday"):row.Title;}
    FrameworkElement BuildCalendarAgenda(Placement pos,DateTime today,bool preview){
        var stack=new StackPanel{Name="CalendarAgenda"};
        var accent=ThemeWidgetAccent(pos);var ink=ThemeWidgetInk(pos);
        var heading=Label(L("Ближайшие события","Upcoming events"),15,WidgetBrush(pos,"month-nav",accent));
        heading.FontWeight=FontWeights.SemiBold;heading.Margin=new Thickness(0,1,0,6);stack.Children.Add(MarkWidgetMoveRole(preview?MarkDraftRole(heading,"month-nav accent"):heading,"calendar-agenda-heading"));
        var rows=CalendarUpcomingAgenda(pos,today);
        if(rows.Length==0){
            var empty=Label(L("Нет событий. Добавь их в настройках календаря.","No upcoming events. Add one in calendar settings."),12,WidgetBrush(pos,"text",ink));
            empty.TextWrapping=TextWrapping.Wrap;empty.Opacity=.7;stack.Children.Add(MarkWidgetMoveRole(preview?MarkDraftRole(empty,"text"):empty,"calendar-agenda-empty"));
            return stack;
        }
        int slot=0;
        foreach(var record in rows){
            var row=new DockPanel{Margin=new Thickness(0,0,0,4)};
            string role=record.IsHoliday?"calendar-holiday":record.Date==today.Date?"calendar-today":"calendar-weekday";
            var date=Label(record.Date==today.Date?L("Сегодня","Today"):record.Date.ToString("d MMM",UiCulture),12,WidgetBrush(pos,role,accent));
            date.FontWeight=FontWeights.SemiBold;date.MinWidth=55;date.Margin=new Thickness(0,0,6,0);
            DockPanel.SetDock(date,Dock.Left);row.Children.Add(MarkWidgetMoveRole(preview?MarkDraftRole(date,role+" accent"):date,IndexedMoveRole("agenda-date-",slot)));
            var title=Label(CalendarAgendaTitle(record),12,WidgetBrush(pos,"text",ink));
            title.TextTrimming=TextTrimming.CharacterEllipsis;title.ToolTip=title.Text;row.Children.Add(MarkWidgetMoveRole(preview?MarkDraftRole(title,"text"):title,IndexedMoveRole("agenda-title-",slot++)));
            stack.Children.Add(row);
        }
        return stack;
    }
    void AddCalendarAgendaOptions(StackPanel host,Placement draft,Action redraw){
        if(draft.Look==null)draft.Look=new WidgetLook();
        host.Children.Add(StudioTitle(L("Вид календаря","Calendar view"),14));
        var mode=new ComboBox{Name="CalendarAgendaView",ItemsSource=new[]{L("Сетка месяца","Month grid"),L("Ближайшие события","Upcoming events")},
            SelectedIndex=CalendarShowsAgenda(draft)?1:0,MinHeight=28,Margin=new Thickness(0,4,0,6)};
        System.Windows.Automation.AutomationProperties.SetName(mode,L("Вид календаря","Calendar view"));
        host.Children.Add(mode);
        var editor=new StackPanel{Margin=new Thickness(0,0,0,8),Visibility=CalendarShowsAgenda(draft)?Visibility.Visible:Visibility.Collapsed};host.Children.Add(editor);
        var help=Label(L("События хранятся только в Slot. В списке также видны отмеченные праздники.","Events are saved locally in Slot. Marked holidays also appear in the list."),11,StudioMuted);
        help.TextWrapping=TextWrapping.Wrap;editor.Children.Add(help);
        var date=new DatePicker{Name="CalendarAgendaDate",SelectedDate=DateTime.Today,DisplayDateStart=new DateTime(1900,1,1),DisplayDateEnd=new DateTime(2200,12,31),Margin=new Thickness(0,5,0,3)};
        var title=new TextBox{Name="CalendarAgendaTitle",MaxLength=100,MinHeight=27,Margin=new Thickness(0,0,0,4)};
        var status=Label("",11,StudioMuted);status.TextWrapping=TextWrapping.Wrap;
        System.Windows.Automation.AutomationProperties.SetName(date,L("Дата события","Event date"));
        System.Windows.Automation.AutomationProperties.SetName(title,L("Название события","Event name"));
        editor.Children.Add(date);
        editor.Children.Add(Label(L("Название события","Event name"),12,StudioText));editor.Children.Add(title);
        var list=new ComboBox{Name="CalendarAgendaList",DisplayMemberPath="Label",MinHeight=28,Margin=new Thickness(0,4,0,4)};
        System.Windows.Automation.AutomationProperties.SetName(list,L("Сохранённые события","Saved events"));
        Action sync=()=>{list.ItemsSource=CalendarSavedAgenda(draft).Select(x=>new CalendarAgendaOption{Key=x.Key,Label=x.Date.ToString("d MMM yyyy",UiCulture)+" · "+x.Title}).ToArray();};
        Action changed=()=>{sync();if(redraw!=null)redraw();};
        var add=StudioButton(L("Добавить событие","Add event"),()=>{
            var name=CleanCalendarAgendaTitle(title.Text);
            if(!date.SelectedDate.HasValue||name.Length==0){status.Text=L("Укажи дату и название.","Choose a date and enter a name.");return;}
            var rows=CalendarSavedAgenda(draft);
            if(rows.Length>=64){status.Text=L("Достигнут лимит в 64 события.","The limit is 64 events.");return;}
            string day=CalendarHolidayKey(date.SelectedDate.Value);var key=day+"|"+name;
            if(rows.Any(x=>String.Equals(x.Key,key,StringComparison.OrdinalIgnoreCase))){status.Text=L("Такое событие уже есть.","That event already exists.");return;}
            draft.Look.CalendarEvents=rows.Select(x=>new CalendarAgendaEntry{Day=CalendarHolidayKey(x.Date),Title=x.Title}).Concat(new[]{new CalendarAgendaEntry{Day=day,Title=name}}).ToList();
            title.Clear();status.Text="";changed();
        });add.Name="CalendarAgendaAdd";editor.Children.Add(add);editor.Children.Add(status);editor.Children.Add(list);
        var remove=StudioButton(L("Удалить выбранное","Remove selected"),()=>{
            var selected=list.SelectedItem as CalendarAgendaOption;if(selected==null)return;
            draft.Look.CalendarEvents=CalendarSavedAgenda(draft).Where(x=>x.Key!=selected.Key).Select(x=>new CalendarAgendaEntry{Day=CalendarHolidayKey(x.Date),Title=x.Title}).ToList();
            changed();
        });remove.Name="CalendarAgendaRemove";remove.IsEnabled=false;list.SelectionChanged+=delegate{remove.IsEnabled=list.SelectedItem!=null;};editor.Children.Add(remove);
        mode.SelectionChanged+=delegate{
            if(mode.SelectedIndex<0)return;
            draft.Look.CalendarView=mode.SelectedIndex==1?"agenda":"month";
            editor.Visibility=CalendarShowsAgenda(draft)?Visibility.Visible:Visibility.Collapsed;
            if(redraw!=null)redraw();
        };
        sync();
    }
    sealed class CalendarAgendaOption {
        public string Key{get;set;}
        public string Label{get;set;}
    }
    void CheckCalendarAgenda(){
        var pos=new Placement();
        CheckStudio(!CalendarShowsAgenda(pos),"Calendar keeps the month view by default");
        pos.Look.CalendarView="agenda";pos.Look.CalendarHolidays.Add("2027-01-03");
        pos.Look.CalendarEvents.AddRange(new[]{new CalendarAgendaEntry{Day="2027-01-04",Title="Next"},
            new CalendarAgendaEntry{Day="2027-01-01",Title="Past"},new CalendarAgendaEntry{Day="2027-01-02",Title="Today"},
            new CalendarAgendaEntry{Day="2027-01-02",Title="today"},new CalendarAgendaEntry{Day="invalid",Title="Ignored"}});
        var copy=pos.Draft();copy.Look.CalendarEvents[0].Title="Only in draft";
        var restored=json.Deserialize<Placement>(json.Serialize(pos.Draft()));
        var rows=CalendarUpcomingAgenda(restored,new DateTime(2027,1,2));
        CheckStudio(CalendarShowsAgenda(restored)&&rows.Length==3&&rows[0].Title=="Today"&&rows[1].IsHoliday&&rows[2].Title=="Next",
            "Upcoming calendar sorts named events and holidays, skips past/invalid data and preserves independent draft copies");
        var preview=BuildCalendarAgenda(restored,new DateTime(2027,1,2),true);
        CheckStudio(StudioTestChildren(preview).OfType<TextBlock>().Any(x=>DraftRole(x)=="calendar-holiday accent"),"Upcoming calendar exposes the holiday role");
    }
}
