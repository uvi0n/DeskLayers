using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

public partial class Desk {
    readonly Grid stage=new Grid();readonly DockPanel home=new DockPanel();readonly WrapPanel cards=new WrapPanel();
    string filter="Все"; TextBox search; TextBlock section;
    readonly Dictionary<string,Border> covers=new Dictionary<string,Border>(); readonly Dictionary<string,StackPanel> blockPanels=new Dictionary<string,StackPanel>();
    static Brush Slate=ColorBrush("#182538");
    string DisplayName(string id){return p.Titles.ContainsKey(id)?p.Titles[id]:DefaultWidgetName(Array.IndexOf(ids,id));}
    bool IsBuilder(string id){return id=="custom" || id.StartsWith("block-");}
    void Shell(){
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.CanResize;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this,new System.Windows.Shell.WindowChrome{CaptionHeight=0,GlassFrameThickness=new Thickness(0),ResizeBorderThickness=new Thickness(5)});
        Content=stage;stage.Children.Add(home);home.Background=StudioBase;
        var rail=StudioNavigation();DockPanel.SetDock(rail,Dock.Left);home.Children.Add(rail);
        var main=new DockPanel{Margin=new Thickness(0,0,0,2)};home.Children.Add(main);
        var header=Heading(Label("",14,StudioText),false);header.Height=37;DockPanel.SetDock(header,Dock.Top);main.Children.Add(header);
        main.Children.Add(studioContent);studioContent.HorizontalContentAlignment=HorizontalAlignment.Stretch;studioContent.VerticalContentAlignment=VerticalAlignment.Stretch;
        galleryContent=StudioLibrary();SetStudioSection("Библиотека",galleryContent,false);
        Styles();if(IsDesignSelfTest)return;StartDesktopWatcher();var handle=new WindowInteropHelper(this).EnsureHandle();HwndSource.FromHwnd(handle).AddHook(HotMessage);
        if(!IsDesignPreview)RegisterHotKey(handle,71,0x4003,0x4E);
        Application.Current.SessionEnding+=(s,e)=>{foreach(var note in notes.Values)note.Flush();Save();};
    }
    void Card(string id,string name,string glyph){AddStudioCard(id,name);}
    void Filter(){
        if(search==null)return;
        string query=search.Text.Trim();
        int placed=0,matched=0;
        foreach(var e in covers){
            string id=e.Key;
            bool extra=p.Titles.ContainsKey(id),active=p.Layout[id].Visible;
            if(active)placed++;
            bool kind=filter=="Все"||filter=="Системные"&&!extra||filter=="Мои"&&extra||filter==DesktopFilter&&active;
            bool visible=kind&&DisplayName(id).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0;
            e.Value.Visibility=ShowIf(visible);if(visible)matched++;
        }
        RefreshLibraryResults(placed,matched,query.Length>0);
    }

    void RestoreExtras(){foreach(var id in p.Titles.Keys.Where(k=>k.StartsWith("note-")||k.StartsWith("block-")||k.StartsWith("media-")).ToArray()){CreateTile(id,p.Layout[id]);Card(id,DisplayName(id),IsNote(id)?"✎":"⊞");}}
    string CreateExtra(bool note,string name){string id=(note?"note-":"block-")+Guid.NewGuid().ToString("N");p.Layout[id]=new Placement{X=90,Y=90,Visible=true,Theme=note?(p.Titles.Keys.Count(IsNote)%2==0?Lemon:Rose):null};p.Titles[id]=name;CreateTile(id,p.Layout[id]);Card(id,name,note?"✎":"⊞");ApplyTheme();if(!IsDesignSelfTest&&!WidgetsSuppressed)tiles[id].Show();Save();Filter();return id;}
    void NewNote(){string id=CreateExtra(true,L("Заметка ","Note ")+(1+p.Titles.Keys.Count(IsNote)));tiles[id].Activate();}
    [DllImport("user32")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mods,uint vk);
    IntPtr HotMessage(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled){if(msg==0x312 && wp.ToInt32()==71){NewNote();handled=true;}return IntPtr.Zero;}
    [DllImport("user32")]static extern int GetWindowLong(IntPtr hwnd,int index);
    [DllImport("user32")]static extern int SetWindowLong(IntPtr hwnd,int index,int value);
    [DllImport("user32")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32",CharSet=CharSet.Unicode)]static extern int GetClassName(IntPtr hwnd,System.Text.StringBuilder text,int n);
    void SwitchStyle(Window w){var h=new WindowInteropHelper(w).Handle;if(h==IntPtr.Zero)return;int v=GetWindowLong(h,-20);SetWindowLong(h,-20,p.HideSwitcher?(v|128)&~0x40000:(v&~128)|0x40000);}
    delegate void ForegroundEvent(IntPtr hook,uint evt,IntPtr window,int obj,int child,uint thread,uint time);
    [DllImport("user32")]static extern IntPtr SetWinEventHook(uint low,uint high,IntPtr module,ForegroundEvent callback,uint process,uint thread,uint flags);
    [DllImport("user32")]static extern bool UnhookWinEvent(IntPtr handle);
    [DllImport("user32")]static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int width,int height,uint flags);
    ForegroundEvent desktopEvent; IntPtr desktopHook;
    static bool IsDesktop(IntPtr hwnd){var name=new System.Text.StringBuilder(80);GetClassName(hwnd,name,80);return name.ToString()=="Progman" || name.ToString()=="WorkerW";}
    readonly DispatcherTimer desktopSettle=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(180)};
    void SyncDesktop(){
        var foreground=GetForegroundWindow();
        bool desktop=p.StayDesktop && (IsDesktop(foreground) || tiles.Values.Any(w=>w.Topmost && new WindowInteropHelper(w).Handle==foreground));
        foreach(var tile in tiles){
            var w=tile.Value;
            if(!desktop || !p.Layout[tile.Key].Visible){if(w.Topmost)w.Topmost=false;continue;}
            if(!w.IsVisible)continue;
            if(w.WindowState==WindowState.Minimized)w.WindowState=WindowState.Normal;
            w.Topmost=true;
        }
    }
    void ScheduleDesktop(){
        SyncDesktop();
        desktopSettle.Stop();desktopSettle.Start();
    }
    void StartDesktopWatcher(){
        desktopSettle.Tick+=(s,e)=>{desktopSettle.Stop();SyncDesktop();};
        desktopEvent=delegate(IntPtr hook,uint evt,IntPtr hwnd,int obj,int child,uint thread,uint time){
            if(!p.StayDesktop||quitting)return;
            Dispatcher.BeginInvoke(new Action(ScheduleDesktop));
        };
        desktopHook=SetWinEventHook(3,3,IntPtr.Zero,desktopEvent,0,0,0);
        Application.Current.Exit+=(s,e)=>{desktopSettle.Stop();if(desktopHook!=IntPtr.Zero)UnhookWinEvent(desktopHook);};
    }
    void WireTile(Window w){
        w.SourceInitialized+=(s,e)=>SwitchStyle(w);
        w.StateChanged+=(s,e)=>{if(p.StayDesktop && w.WindowState==WindowState.Minimized)Dispatcher.BeginInvoke(new Action(ScheduleDesktop));};
        w.IsVisibleChanged+=(s,e)=>{if(p.StayDesktop && !quitting)Dispatcher.BeginInvoke(new Action(SyncDesktop));};
    }
    void Overlay(Window token){
        var body=(StackPanel)token.Content;token.Content=null;var panel=new DockPanel();
        var heading=new DockPanel();DockPanel.SetDock(heading,Dock.Top);panel.Children.Add(heading);
        var close=ActionButton("×",token.Close);DockPanel.SetDock(close,Dock.Right);heading.Children.Add(close);heading.Children.Add(Label(token.Title,21,white));
        foreach(var child in body.Children.OfType<TextBlock>())child.Foreground=pale;
        panel.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var shade=new Grid{Background=ColorBrush("#990D1420")};var surface=new Border{Width=460,MaxWidth=ActualWidth>100?ActualWidth:460,Margin=new Thickness(8,18,8,18),Padding=new Thickness(18),Background=Slate,CornerRadius=new CornerRadius(16),Child=panel};
        shade.Children.Add(surface);stage.Children.Add(shade);home.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=5};home.IsEnabled=false;
        token.Closed+=(s,e)=>{stage.Children.Remove(shade);home.Effect=null;home.IsEnabled=true;};
    }
    void ThemeCards(Panel host,ComboBox combo){
        combo.Visibility=Visibility.Collapsed;
        var row=new WrapPanel{Margin=new Thickness(0,4,0,9)};host.Children.Insert(host.Children.IndexOf(combo)+1,row);
        Action refresh=()=>{foreach(Button button in row.Children){bool selected=Equals(button.Tag,combo.SelectedItem);
            button.Background=selected?StudioSelected:StudioPanel;button.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;}};
        foreach(string variant in combo.Items){string name=variant;string display=name=="Общее"?L("Как в приложении","Match app"):IsSticky(name)?StickyName(name):PaletteName(Palette(name));
            var button=StudioButton(display,()=>combo.SelectedItem=name);button.Tag=name;row.Children.Add(button);}
        combo.SelectionChanged+=(s,e)=>refresh();refresh();
    }
    void AddWheel(Panel panel,TextBox hex){StudioColorPicker(panel,hex);}
    static Color WheelColor(double x,double y){double r=Math.Sqrt(x*x+y*y)/44;if(r>1)return Colors.Transparent;double h=(Math.Atan2(y,x)/Math.PI*3+6)%6;Func<double,byte> ch=n=>(byte)(255*(1-r*Math.Max(0,Math.Min(1,Math.Min((n+h)%6,4-(n+h)%6)))));return Color.FromRgb(ch(5),ch(3),ch(1));}
    StackPanel MonthPanel;string monthKey="";int monthOffset;
    void RenderMonth(){
        if(MonthPanel==null||!p.Layout.ContainsKey("calendar"))return;
        var look=p.Layout["calendar"];var today=DateTime.Today;
        string key=today.ToString("d")+":"+monthOffset+":"+p.MonthGrid+":"+p.Monday+":"+p.Weekends;
        if(key==monthKey)return;monthKey=key;MonthPanel.Children.Clear();if(!p.MonthGrid)return;
        MonthPanel.Children.Add(CalendarMonth(look,today,monthOffset,p.Monday,p.Weekends,delta=>{monthOffset=Math.Max(-1200,Math.Min(1200,monthOffset+delta));RenderMonth();}));
    }
    static bool IsCalendarWeekend(DateTime day){return day.DayOfWeek==DayOfWeek.Saturday||day.DayOfWeek==DayOfWeek.Sunday;}
    static string CalendarHolidayKey(DateTime day){return day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    static DateTime[] CalendarHolidayDates(WidgetLook look){
        if(look==null||look.CalendarHolidays==null)return new DateTime[0];
        var dates=new SortedSet<DateTime>();DateTime parsed;
        foreach(string value in look.CalendarHolidays)
            if(DateTime.TryParseExact(value,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out parsed)
                &&parsed.Year>=1900&&parsed.Year<=2100)dates.Add(parsed);
        return dates.ToArray();
    }
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<Placement,CalendarPreviewFocus> calendarPreviewMonths=
        new System.Runtime.CompilerServices.ConditionalWeakTable<Placement,CalendarPreviewFocus>();
    sealed class CalendarPreviewFocus {public DateTime Date;}
    int CalendarPreviewMonthOffset(Placement draft,DateTime today,int fallback){
        CalendarPreviewFocus focus;
        return calendarPreviewMonths.TryGetValue(draft,out focus)?(focus.Date.Year-today.Year)*12+focus.Date.Month-today.Month:fallback;
    }
    void AddCalendarHolidayOptions(StackPanel host,Placement draft,Action redraw){
        if(draft.Look==null)draft.Look=new WidgetLook();
        var box=new StackPanel{Name="CalendarHolidayOptions",Margin=new Thickness(0,10,0,5)};
        host.Children.Add(box);
        box.Children.Add(StudioTitle(L("Праздничные даты","Holiday dates"),15));
        var hint=Label(L("Добавьте свои даты. Цвет праздников можно изменить отдельно от выходных.",
            "Add your own dates. Holiday color is separate from weekends."),12,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);
        var row=new DockPanel{Margin=new Thickness(0,6,0,5)};box.Children.Add(row);
        var pick=new DatePicker{Name="CalendarHolidayDatePicker",SelectedDate=DateTime.Today,DisplayDateStart=new DateTime(1900,1,1),
            DisplayDateEnd=new DateTime(2100,12,31),Language=System.Windows.Markup.XmlLanguage.GetLanguage(widgetRussian.IetfLanguageTag),ToolTip=L("Выберите дату праздника","Choose a holiday date")};
        System.Windows.Automation.AutomationProperties.SetName(pick,L("Дата праздника","Holiday date"));
        var alert=Label("",12,StudioMuted);alert.TextWrapping=TextWrapping.Wrap;
        var list=new ListBox{Name="CalendarHolidayList",MaxHeight=112,Margin=new Thickness(0,0,0,5)};
        System.Windows.Automation.AutomationProperties.SetName(list,L("Добавленные праздники","Added holidays"));
        var empty=Label(L("Праздничных дат пока нет.","No holiday dates yet."),12,StudioMuted);
        Action refresh=()=>{
            var dates=CalendarHolidayDates(draft.Look);
            list.ItemsSource=dates.Select(x=>new CalendarHolidayChoice{Date=x,Text=x.ToString("d MMMM yyyy",widgetRussian)}).ToArray();
            list.Visibility=ShowIf(dates.Length>0);empty.Visibility=ShowIf(dates.Length==0);
        };
        Action<DateTime> focus=date=>{
            calendarPreviewMonths.Remove(draft);calendarPreviewMonths.Add(draft,new CalendarPreviewFocus{Date=date});redraw();
        };
        var add=StudioButton(L("Добавить","Add"),()=>{
            if(!pick.SelectedDate.HasValue){alert.Text=L("Выберите дату.","Choose a date.");return;}
            var date=pick.SelectedDate.Value.Date;var dates=CalendarHolidayDates(draft.Look);
            if(!dates.Contains(date)){
                draft.Look.CalendarHolidays=dates.Concat(new[]{date}).OrderBy(x=>x).Select(CalendarHolidayKey).ToList();
                refresh();
            }
            alert.Text="";list.SelectedItem=list.Items.Cast<CalendarHolidayChoice>().FirstOrDefault(x=>x.Date==date);
            focus(date);
        });add.Name="CalendarHolidayAdd";DockPanel.SetDock(add,Dock.Right);row.Children.Add(add);row.Children.Add(pick);
        pick.DateValidationError+=(s,e)=>{e.ThrowException=false;alert.Text=L("Введите корректную дату или выберите её в календаре.",
            "Enter a valid date or choose it in the calendar.");};
        box.Children.Add(alert);box.Children.Add(empty);box.Children.Add(list);
        var actions=new WrapPanel();box.Children.Add(actions);
        var remove=StudioButton(L("Удалить дату","Remove date"),()=>{
            var selected=list.SelectedItem as CalendarHolidayChoice;if(selected==null)return;
            draft.Look.CalendarHolidays=CalendarHolidayDates(draft.Look).Where(x=>x!=selected.Date).Select(CalendarHolidayKey).ToList();
            refresh();redraw();
        });remove.Name="CalendarHolidayRemove";
        var view=StudioButton(L("Найти дату в примере","Show date in preview"),()=>{var selected=list.SelectedItem as CalendarHolidayChoice;if(selected!=null)focus(selected.Date);});
        view.Name="CalendarHolidayFind";actions.Children.Add(view);actions.Children.Add(remove);
        var today=StudioButton(L("Текущий месяц","Current month"),()=>{calendarPreviewMonths.Remove(draft);redraw();});
        today.Name="CalendarHolidayCurrentMonth";actions.Children.Add(today);
        Action update=()=>view.IsEnabled=remove.IsEnabled=list.SelectedItem is CalendarHolidayChoice;
        list.SelectionChanged+=(s,e)=>update();refresh();update();
    }
    sealed class CalendarHolidayChoice {
        public DateTime Date;public string Text;
        public override string ToString(){return Text;}
    }
    static string CalendarDateRole(DateTime date,DateTime month,DateTime today,bool isHoliday){
        if(date.Month!=month.Month||date.Year!=month.Year)return "calendar-neighbor";
        if(isHoliday)return "calendar-holiday";
        if(date.Date==today.Date)return "calendar-today";
        return IsCalendarWeekend(date)?"calendar-weekend":"calendar-weekday";
    }
    Brush CalendarWeekendThemeInk(Placement look){
        bool light=WidgetTheme(look)=="Paper"||WidgetTheme(look)=="Sorbet";
        return ColorBrush(light?"#973D49":"#FFAEAA");
    }
    Brush CalendarDateInk(Placement look,string role,bool isWeekend,bool highlightWeekends){
        // Keep the shared color highest and the pre-existing single dates color as the editable base.
        string explicitColor=WidgetColor(look,"unified-ink")??WidgetColor(look,role);
        if(explicitColor==null&&role=="calendar-today")
            explicitColor=WidgetColor(look,isWeekend?"calendar-weekend":"calendar-weekday");
        if(explicitColor==null&&role=="calendar-holiday"){
            bool light=WidgetTheme(look)=="Paper"||WidgetTheme(look)=="Sorbet";
            return ColorBrush(light?"#765527":"#FFD17A");
        }
        if(explicitColor==null)explicitColor=WidgetColor(look,"days");
        if(explicitColor!=null)return ColorBrush(explicitColor);
        return isWeekend&&highlightWeekends?CalendarWeekendThemeInk(look):WidgetBrush(look,"text",ThemeWidgetInk(look));
    }
    Brush CalendarRoleSwatch(Placement look,string key){
        if(key=="weekdays")return WidgetBrush(look,key,ThemeWidgetAccent(look));
        bool weekend=key=="calendar-weekend"||(key=="calendar-today"&&IsCalendarWeekend(DateTime.Today));
        Brush ink=CalendarDateInk(look,key,weekend,p.Weekends);
        if(key=="calendar-neighbor"&&(WidgetColor(look,key)==null||WidgetColor(look,"unified-ink")!=null)){
            ink=ink.Clone();ink.Opacity=.56;
        }
        return ink;
    }
    StackPanel CalendarMonth(Placement look,DateTime today,int offset,bool monday,bool weekends,Action<int> navigate){
        var host=new StackPanel();var month=new DateTime(today.Year,today.Month,1).AddMonths(offset);
        var ink=WidgetBrush(look,"text",ThemeWidgetInk(look));var accent=ThemeWidgetAccent(look);
        if(WidgetPart(look,"month-nav")){
            var bar=new DockPanel{Margin=new Thickness(0,2,0,4)};host.Children.Add(bar);
            foreach(var d in new[]{-1,1}){
                int delta=d;var b=NoteTool(d<0?"‹":"›",d<0?L("Предыдущий месяц","Previous month"):L("Следующий месяц","Next month"),navigate==null?(Action)null:()=>navigate(delta));
                b.Background=Brushes.Transparent;b.Foreground=ink;b.FontSize=21;DockPanel.SetDock(b,d<0?Dock.Left:Dock.Right);bar.Children.Add(b);
            }
            var caption=Label(month.ToString("MMMM yyyy",widgetRussian),14,WidgetBrush(look,"month-nav",accent));caption.HorizontalAlignment=HorizontalAlignment.Center;caption.VerticalAlignment=VerticalAlignment.Center;bar.Children.Add(navigate==null?MarkDraftRole(caption,"month-nav accent"):caption);
        }
        var grid=new UniformGrid{Columns=7};host.Children.Add(grid);var start=month.AddDays(-(((int)month.DayOfWeek+(monday?6:0))%7));
        var holidays=new HashSet<DateTime>(CalendarHolidayDates(look.Look));
        for(int i=0;i<49;i++){
            bool heading=i<7;if(heading&&!WidgetPart(look,"weekdays"))continue;
            var d=start.AddDays(heading?i:i-7);bool isWeekend=IsCalendarWeekend(d);
            string role=heading?"weekdays":CalendarDateRole(d,month,today,holidays.Contains(d.Date));
            var tint=heading?WidgetBrush(look,"weekdays",isWeekend&&weekends?CalendarWeekendThemeInk(look):accent):
                CalendarDateInk(look,role,isWeekend,weekends);
            var t=Label(heading?d.ToString("ddd",widgetRussian):d.Day.ToString(),13,tint);t.TextAlignment=TextAlignment.Center;
            if(role=="calendar-neighbor"&&(WidgetColor(look,role)==null||WidgetColor(look,"unified-ink")!=null))t.Opacity=.56;
            var cell=new Border{Margin=new Thickness(1,0,1,1),CornerRadius=new CornerRadius(5),Child=t};
            if(role=="calendar-holiday"){
                cell.ToolTip=L("Праздник","Holiday")+" · "+d.ToString("D",widgetRussian);
                System.Windows.Automation.AutomationProperties.SetName(cell,(string)cell.ToolTip);
            }
            if(!heading&&d.Date==today.Date){var shade=((SolidColorBrush)accent).Color;cell.Background=new SolidColorBrush(Color.FromArgb(52,shade.R,shade.G,shade.B));t.FontWeight=FontWeights.Bold;}
            grid.Children.Add(navigate==null?MarkDraftRole(cell,heading?"weekdays accent":role+" days "+(isWeekend&&weekends?"accent":"text")):cell);
        }
        return host;
    }

    void BuildSpecial(string id,StackPanel stack){
        if(IsBuilder(id)){blockPanels[id]=stack;return;}
    }
    void RefreshBlocks(){foreach(var e in blockPanels){if(PaintStudioWidget(e.Key,e.Value))continue;string[] rows;if(!p.Blocks.TryGetValue(e.Key,out rows))rows=new[]{L("Текст:Мой виджет","Текст:My widget"),"Время"};var now=DateTime.Now;
        if(e.Value.Children.Count!=rows.Length){e.Value.Children.Clear();foreach(var row in rows)e.Value.Children.Add(Label("",18,pale));}
        for(int i=0;i<rows.Length;i++){string row=rows[i];((TextBlock)e.Value.Children[i]).Text=row=="Время"?now.ToString("HH:mm"):row=="Дата"?now.ToString("D",UiCulture):row=="Погода"?p.City+" "+p.Forecast:row=="Трек"?status:row=="Линия"?"────────":row.StartsWith("Текст:")?row.Substring(6):row;}}}
    public class WidgetFile {public string Name;public string[] Blocks;public StudioBlock[] Layout;}
    void Builder(string id){if(editor!=null)editor.Close();StudioBuilder(id);}
    void Styles(){
        using(var stream=typeof(Desk).Assembly.GetManifestResourceStream("StudioSkin")){var styles=(ResourceDictionary)System.Windows.Markup.XamlReader.Load(stream);Application.Current.Resources.MergedDictionaries.Add(styles);}
        InstallStudioSelect(Application.Current.Resources);
    }
}

