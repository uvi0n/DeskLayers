using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

public sealed class TodayTaskItem {
    public string Text="";
    public bool Done;
    public TodayTaskItem Copy(){return (TodayTaskItem)MemberwiseClone();}
}
public sealed class TodayTasksOptions {
    public string Title="";
    public bool ShowCompleted=true,ShowProgress=true;
    public List<TodayTaskItem> Items=new List<TodayTaskItem>();
    public TodayTasksOptions Copy(){
        var copy=(TodayTasksOptions)MemberwiseClone();
        copy.Items=(Items??new List<TodayTaskItem>()).Where(item=>item!=null).Select(item=>item.Copy()).ToList();
        return copy;
    }
}
public partial class Desk {
    const int TodayTaskLimit=64,TodayTaskTextLimit=160;
    StackPanel todayTaskRows;
    TextBlock todayTaskTitle,todayTaskProgressText,todayTaskPlaceholder,todayTaskUndoText;
    ProgressBar todayTaskProgress;
    TextBox todayTaskEntry;
    Button todayTaskUndo,todayTaskAdd;
    ScrollViewer todayTaskScroll;
    StackPanel todayTaskProgressPanel,todayTaskUndoPanel;
    TodayTasksOptions todayTaskApplied;
    TodayTaskItem todayTaskDeleted;
    int todayTaskDeletedIndex;

    static TodayTasksOptions TodayTaskSettings(Placement pos){
        if(pos.Tasks==null)pos.Tasks=new TodayTasksOptions();
        if(pos.Tasks.Items==null)pos.Tasks.Items=new List<TodayTaskItem>();
        return pos.Tasks;
    }
    static string TodayTaskTitle(TodayTasksOptions options){
        return String.IsNullOrWhiteSpace(options.Title)?L("Задачи на сегодня","Today’s tasks"):options.Title;
    }
    static string TodayTaskClean(string text){
        string clean=(text??"").Trim();if(clean.Length<=TodayTaskTextLimit)return clean;
        return clean.Substring(0,TodayTaskTextLimit).TrimEnd();
    }
    static int CountTasks(TodayTasksOptions options){return options.Items.Count(task=>task!=null);}
    static int DoneTasks(TodayTasksOptions options){return options.Items.Count(task=>task!=null&&task.Done);}
    static string TodayTaskCount(TodayTasksOptions options){return DoneTasks(options)+" / "+CountTasks(options);}
    string TodayTasksBlockValue(string metric){
        Placement pos;
        if(!p.Layout.TryGetValue("tasks",out pos)||pos==null)return metric=="remaining"?"0":"0 / 0";
        var options=TodayTaskSettings(pos);
        return metric=="remaining"?(CountTasks(options)-DoneTasks(options)).ToString():TodayTaskCount(options);
    }
    static Brush TodayTaskInk(Placement pos,string code,Brush fallback){return WidgetBrush(pos,code,fallback);}

    void BuildTodayTasksWidget(StackPanel host,Placement pos){
        todayTaskApplied=null;
        todayTaskTitle=StudioTitle("",17);todayTaskTitle.Name="TodayTasksTitle";todayTaskTitle.TextTrimming=TextTrimming.CharacterEllipsis;
        host.Children.Add(MarkWidgetMoveRole(todayTaskTitle,"widget-heading"));

        todayTaskProgressPanel=new StackPanel{Margin=new Thickness(0,3,0,7)};
        todayTaskProgressText=Label("",11,ThemeWidgetAccent(pos));todayTaskProgressText.Name="TodayTasksProgress";
        todayTaskProgressPanel.Children.Add(MarkWidgetMoveRole(todayTaskProgressText,"widget-caption"));
        todayTaskProgress=new ProgressBar{Minimum=0,Maximum=1,Height=3,Margin=new Thickness(1,1,1,0),IsHitTestVisible=false};
        todayTaskProgressPanel.Children.Add(MarkWidgetMoveRole(todayTaskProgress,"widget-progress"));host.Children.Add(todayTaskProgressPanel);

        var input=new DockPanel{Margin=new Thickness(0,2,0,6)};
        todayTaskAdd=StudioButton("＋",()=>AddTodayTask(pos),true);
        todayTaskAdd.Name="TodayTasksAdd";todayTaskAdd.Width=29;todayTaskAdd.Height=29;todayTaskAdd.MinHeight=29;
        todayTaskAdd.Padding=new Thickness(0);todayTaskAdd.Margin=new Thickness(5,0,0,0);
        todayTaskAdd.ToolTip=L("Добавить задачу","Add a task");
        System.Windows.Automation.AutomationProperties.SetName(todayTaskAdd,(string)todayTaskAdd.ToolTip);
        DockPanel.SetDock(todayTaskAdd,Dock.Right);input.Children.Add(todayTaskAdd);
        todayTaskEntry=new TextBox{Name="TodayTasksEntry",MinHeight=29,MaxLength=TodayTaskTextLimit,VerticalContentAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(todayTaskEntry,L("Новая задача","New task"));
        var inputShell=new Grid();inputShell.Children.Add(todayTaskEntry);
        todayTaskPlaceholder=Label(L("Новая задача…","New task…"),11,ThemeWidgetAccent(pos));
        todayTaskPlaceholder.IsHitTestVisible=false;todayTaskPlaceholder.VerticalAlignment=VerticalAlignment.Center;
        todayTaskPlaceholder.Margin=new Thickness(7,1,3,0);todayTaskPlaceholder.TextTrimming=TextTrimming.CharacterEllipsis;
        inputShell.Children.Add(todayTaskPlaceholder);input.Children.Add(inputShell);host.Children.Add(MarkWidgetMoveRole(input,"widget-input"));
        todayTaskEntry.TextChanged+=(sender,args)=>UpdateTodayTaskEntryControls(pos);
        todayTaskEntry.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.Enter){AddTodayTask(pos);args.Handled=true;}};

        todayTaskRows=new StackPanel{Name="TodayTasksRows"};
        todayTaskScroll=new ScrollViewer{Content=todayTaskRows,MaxHeight=156,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        host.Children.Add(todayTaskScroll);

        todayTaskUndoPanel=new StackPanel{Margin=new Thickness(0,4,0,0)};
        todayTaskUndoText=Label(L("Задача удалена","Task removed"),10,ThemeWidgetAccent(pos));
        todayTaskUndoText.Margin=new Thickness(0,2,0,3);todayTaskUndoPanel.Children.Add(todayTaskUndoText);
        todayTaskUndo=StudioButton(L("Вернуть","Undo"),()=>RestoreTodayTask(pos));todayTaskUndo.Name="TodayTasksUndo";
        todayTaskUndo.HorizontalAlignment=HorizontalAlignment.Left;todayTaskUndo.MinHeight=24;todayTaskUndo.Padding=new Thickness(7,2,7,2);
        todayTaskUndoPanel.Children.Add(todayTaskUndo);host.Children.Add(todayTaskUndoPanel);

        Window owner=null;
        Action resize=()=>{
            if(owner==null)return;
            double zoom=ContentZoom(host);
            var frame=owner.Content as Border;var frameScale=frame==null?null:frame.LayoutTransform as ScaleTransform;
            if(frameScale!=null)zoom*=Math.Max(.1,frameScale.ScaleY);
            double height=owner.ActualHeight>0?owner.ActualHeight:owner.Height;
            if(!Double.IsNaN(height)&&height>0)todayTaskScroll.MaxHeight=Bound(height/Math.Max(.1,zoom)-126,25,420);
        };
        SizeChangedEventHandler sized=(sender,args)=>resize();
        host.Loaded+=(s,e)=>{var window=Window.GetWindow(host);if(window!=null&&window!=owner){owner=window;owner.SizeChanged+=sized;}resize();};
        host.Unloaded+=(s,e)=>{if(owner!=null){owner.SizeChanged-=sized;owner=null;}};
        PaintTodayTasksWidget(pos);
    }
    void UpdateTodayTaskEntryControls(Placement pos){
        bool full=CountTasks(TodayTaskSettings(pos))>=TodayTaskLimit;
        todayTaskPlaceholder.Text=full?L("Достигнут лимит задач","Task limit reached"):L("Новая задача…","New task…");
        todayTaskPlaceholder.Visibility=ShowIf(todayTaskEntry.Text.Length==0);
        todayTaskAdd.IsEnabled=!full&&TodayTaskClean(todayTaskEntry.Text).Length>0;
        todayTaskAdd.ToolTip=full?L("До 64 задач в одном списке","Up to 64 tasks in one list"):L("Добавить задачу","Add a task");
    }
    void TodayTasksMutated(){
        if(!IsDesignSelfTest)Save();
        RefreshCustomWidgetReadouts();
    }
    void AddTodayTask(Placement pos){
        var options=TodayTaskSettings(pos);
        var text=TodayTaskClean(todayTaskEntry.Text);
        if(String.IsNullOrWhiteSpace(text)||CountTasks(options)>=TodayTaskLimit)return;
        options.Items.Add(new TodayTaskItem{Text=text});todayTaskEntry.Clear();
        PaintTodayTasksWidget(pos);TodayTasksMutated();
        if(!IsDesignSelfTest){todayTaskScroll.ScrollToEnd();todayTaskEntry.Focus();}
    }
    void RemoveTodayTask(Placement pos,TodayTaskItem item){
        var options=TodayTaskSettings(pos);int index=options.Items.IndexOf(item);if(index<0)return;
        todayTaskDeleted=item;todayTaskDeletedIndex=index;
        options.Items.RemoveAt(index);PaintTodayTasksWidget(pos);TodayTasksMutated();
    }
    void RestoreTodayTask(Placement pos){
        if(todayTaskDeleted==null)return;
        var options=TodayTaskSettings(pos);
        if(CountTasks(options)>=TodayTaskLimit)return;
        options.Items.Insert(Math.Min(todayTaskDeletedIndex,options.Items.Count),todayTaskDeleted);
        todayTaskDeleted=null;PaintTodayTasksWidget(pos);TodayTasksMutated();
    }
    void PaintTodayTaskProgress(Placement pos,TodayTasksOptions options){
        int total=CountTasks(options),done=DoneTasks(options);
        todayTaskProgressText.Text=TodayTaskCount(options)+" "+L("выполнено","completed");
        System.Windows.Automation.AutomationProperties.SetName(todayTaskProgress,L("Выполнено ","Completed ")+TodayTaskCount(options));
        todayTaskProgress.Maximum=Math.Max(1,total);todayTaskProgress.Value=done;
        todayTaskProgress.Foreground=TodayTaskInk(pos,"tasks-progress",ThemeWidgetAccent(pos));
        todayTaskProgressText.Foreground=TodayTaskInk(pos,"tasks-progress",ThemeWidgetAccent(pos));
        todayTaskProgressPanel.Visibility=ShowIf(options.ShowProgress);
    }
    void StyleTodayTaskRow(TextBox field,Placement pos,TodayTaskItem item){
        field.Foreground=item.Done?TodayTaskInk(pos,"tasks-completed",ThemeWidgetAccent(pos)):TodayTaskInk(pos,"tasks-text",ThemeWidgetInk(pos));
        field.TextDecorations=item.Done?TextDecorations.Strikethrough:null;
        field.ToolTip=L("Нажмите, чтобы изменить задачу","Click to edit the task");
        System.Windows.Automation.AutomationProperties.SetName(field,L("Текст задачи: ","Task text: ")+(item.Text??""));
    }
    Border TodayTaskRow(Placement pos,TodayTaskItem item){
        var row=new DockPanel{LastChildFill=true};
        var mark=new CheckBox{Name="TodayTaskDone",IsChecked=item.Done,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,1,0,1)};
        System.Windows.Automation.AutomationProperties.SetName(mark,L("Отметить задачу: ","Toggle task: ")+(item.Text??""));
        DockPanel.SetDock(mark,Dock.Left);row.Children.Add(mark);
        var remove=StudioButton("×",()=>RemoveTodayTask(pos,item));remove.Name="TodayTaskRemove";
        remove.MinHeight=21;remove.Height=21;remove.Width=23;remove.Padding=new Thickness(0);remove.Margin=new Thickness(3,1,0,1);remove.FontSize=12;
        remove.ToolTip=L("Удалить задачу","Remove task");
        System.Windows.Automation.AutomationProperties.SetName(remove,L("Удалить задачу: ","Remove task: ")+(item.Text??""));
        DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
        var field=new TextBox{Name="TodayTaskText",Text=item.Text??"",MaxLength=TodayTaskTextLimit,MinHeight=23,VerticalContentAlignment=VerticalAlignment.Center,
            BorderThickness=new Thickness(0),Margin=new Thickness(0),Padding=new Thickness(2,1,1,1),Background=Brushes.Transparent,TextWrapping=TextWrapping.Wrap};
        row.Children.Add(field);StyleTodayTaskRow(field,pos,item);
        Action commit=()=>{
            string text=TodayTaskClean(field.Text);
            if(text.Length==0){field.Text=item.Text??"";return;}
            if(!String.Equals(text,item.Text,StringComparison.Ordinal)){
                item.Text=text;field.Text=text;TodayTasksMutated();StyleTodayTaskRow(field,pos,item);
                System.Windows.Automation.AutomationProperties.SetName(mark,L("Отметить задачу: ","Toggle task: ")+text);
                System.Windows.Automation.AutomationProperties.SetName(remove,L("Удалить задачу: ","Remove task: ")+text);
            }
        };
        field.LostKeyboardFocus+=(sender,args)=>commit();
        field.PreviewKeyDown+=(sender,args)=>{
            if(args.Key==Key.Enter){commit();args.Handled=true;}
            else if(args.Key==Key.Escape){field.Text=item.Text??"";args.Handled=true;}
        };
        Action toggle=()=>{
            var options=TodayTaskSettings(pos);bool done=mark.IsChecked==true;if(item.Done==done)return;
            item.Done=done;StyleTodayTaskRow(field,pos,item);PaintTodayTaskProgress(pos,options);TodayTasksMutated();
            if(!options.ShowCompleted)PaintTodayTasksWidget(pos);
        };
        mark.Checked+=(s,e)=>toggle();mark.Unchecked+=(s,e)=>toggle();
        return new Border{Child=row,Tag=item,BorderBrush=StudioEdge,BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(0,2,0,2)};
    }
    void PaintTodayTasksWidget(Placement pos){
        if(todayTaskRows==null||pos==null)return;
        var options=TodayTaskSettings(pos);
        todayTaskTitle.Text=TodayTaskTitle(options);
        todayTaskTitle.Foreground=TodayTaskInk(pos,"heading",ThemeWidgetInk(pos));
        todayTaskEntry.Foreground=TodayTaskInk(pos,"tasks-text",ThemeWidgetInk(pos));
        todayTaskPlaceholder.Foreground=ThemeWidgetAccent(pos);todayTaskUndoText.Foreground=ThemeWidgetAccent(pos);
        PaintTodayTaskProgress(pos,options);UpdateTodayTaskEntryControls(pos);
        todayTaskUndoPanel.Visibility=ShowIf(todayTaskDeleted!=null);
        todayTaskUndo.IsEnabled=CountTasks(options)<TodayTaskLimit;

        var shown=options.Items.Where(task=>task!=null&&(options.ShowCompleted||!task.Done)).ToArray();
        var rendered=todayTaskRows.Children.OfType<Border>().Select(row=>row.Tag as TodayTaskItem).ToArray();
        if(!ReferenceEquals(todayTaskApplied,options)||!rendered.SequenceEqual(shown)||todayTaskRows.Children.Count==0){
            todayTaskApplied=options;todayTaskRows.Children.Clear();
            if(shown.Length==0){
                var message=Label(CountTasks(options)==0?L("Список пуст. Добавьте первую задачу.","No tasks yet. Add your first.")
                    :L("Все задачи выполнены.","All tasks complete."),11,ThemeWidgetAccent(pos));
                message.TextWrapping=TextWrapping.Wrap;message.Margin=new Thickness(0,4,0,2);todayTaskRows.Children.Add(MarkWidgetMoveRole(message,"widget-status"));
            }else foreach(var task in shown)todayTaskRows.Children.Add(MarkWidgetMoveRole(TodayTaskRow(pos,task),IndexedMoveRole("widget-row-",todayTaskRows.Children.Count)));
        }else foreach(var row in todayTaskRows.Children.OfType<Border>()){
            var field=((DockPanel)row.Child).Children.OfType<TextBox>().Single();
            StyleTodayTaskRow(field,pos,(TodayTaskItem)row.Tag);
        }
    }
    FrameworkElement TodayTasksWidgetPreview(Placement draft){
        var options=TodayTaskSettings(draft);
        var body=new StackPanel{Width=240};
        var title=StudioTitle(TodayTaskTitle(options),17);
        title.Foreground=TodayTaskInk(draft,"heading",ThemeWidgetInk(draft));body.Children.Add(MarkWidgetMoveRole(MarkDraftRole(title,"heading text"),"widget-heading"));
        if(options.ShowProgress){
            var count=Label(TodayTaskCount(options)+" "+L("выполнено","completed"),11,TodayTaskInk(draft,"tasks-progress",ThemeWidgetAccent(draft)));
            body.Children.Add(MarkWidgetMoveRole(MarkDraftRole(count,"tasks-progress accent"),"widget-caption"));
            body.Children.Add(MarkWidgetMoveRole(MarkDraftRole(new ProgressBar{Minimum=0,Maximum=Math.Max(1,CountTasks(options)),Value=DoneTasks(options),Height=3,Margin=new Thickness(0,0,0,6),
                Foreground=TodayTaskInk(draft,"tasks-progress",ThemeWidgetAccent(draft))},"tasks-progress accent"),"widget-progress"));
        }
        body.Children.Add(MarkWidgetMoveRole(MarkDraftRole(Label(L("＋ Новая задача…","＋ New task…"),11,ThemeWidgetAccent(draft)),"accent"),"widget-input"));
        var shown=options.Items.Where(item=>item!=null&&(options.ShowCompleted||!item.Done)).Take(6).ToArray();
        if(shown.Length==0){
            var empty=Label(CountTasks(options)==0?L("Список пуст","No tasks yet"):L("Все задачи выполнены","All tasks complete"),11,ThemeWidgetAccent(draft));
            empty.Margin=new Thickness(0,5,0,0);body.Children.Add(MarkWidgetMoveRole(MarkDraftRole(empty,"accent"),"widget-status"));
        }else for(int i=0;i<shown.Length;i++){
            var item=shown[i];var label=Label((item.Done?"☑  ":"☐  ")+(item.Text??""),12,item.Done?TodayTaskInk(draft,"tasks-completed",ThemeWidgetAccent(draft)):TodayTaskInk(draft,"tasks-text",ThemeWidgetInk(draft)));
            label.TextWrapping=TextWrapping.Wrap;label.MaxHeight=37;body.Children.Add(MarkWidgetMoveRole(MarkDraftRole(label,item.Done?"tasks-completed accent":"tasks-text text"),IndexedMoveRole("widget-row-",i)));
        }
        return body;
    }
    void AddTodayTasksOptions(StackPanel box,Placement draft,Action redraw){
        var options=TodayTaskSettings(draft);
        box.Children.Add(StudioTitle(L("Список задач","Task list"),15));
        box.Children.Add(Label(L("Заголовок виджета","Widget title"),11,StudioMuted));
        var title=new TextBox{Name="TodayTaskTitleSetting",Text=options.Title??"",MaxLength=50};
        title.ToolTip=L("Пустое поле вернёт название по умолчанию","Leave blank to use the default title");box.Children.Add(title);
        title.TextChanged+=(s,e)=>{options.Title=title.Text.Trim();redraw();};
        var done=Option(box,L("Показывать выполненные","Show completed tasks"),options.ShowCompleted);
        var progress=Option(box,L("Показывать прогресс","Show progress"),options.ShowProgress);
        done.Checked+=(s,e)=>{options.ShowCompleted=true;redraw();};done.Unchecked+=(s,e)=>{options.ShowCompleted=false;redraw();};
        progress.Checked+=(s,e)=>{options.ShowProgress=true;redraw();};progress.Unchecked+=(s,e)=>{options.ShowProgress=false;redraw();};
        var hint=Label(L("Добавляйте и меняйте задачи прямо на рабочем столе. Выполненные задачи сами не удаляются.",
            "Add and edit tasks on the desktop. Completed tasks are never cleared automatically."),11,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;box.Children.Add(hint);
    }
    void CheckTodayTasksWidget(){
        var tile=p.Layout["tasks"];var old=tile.Tasks;var oldDeleted=todayTaskDeleted;
        var sample=new Placement();TodayTaskSettings(sample).Items.Add(new TodayTaskItem{Text="Active"});
        TodayTaskSettings(sample).Items.Add(new TodayTaskItem{Text="Complete",Done=true});
        var roles=StudioTestChildren(TodayTasksWidgetPreview(sample)).OfType<FrameworkElement>().Select(DraftRole).ToArray();
        CheckStudio(roles.Contains("tasks-text text")&&roles.Contains("tasks-completed accent")&&roles.Contains("tasks-progress accent"),
            "Task preview assigns distinct colors to active tasks, completed tasks and progress");
        try{
            todayTaskDeleted=null;tile.Tasks=new TodayTasksOptions();PaintTodayTasksWidget(tile);
            todayTaskEntry.Text="   Test checklist item   ";todayTaskAdd.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            todayTaskEntry.Text="Second item";todayTaskAdd.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(tile.Tasks.Items.Count==2&&tile.Tasks.Items[0].Text=="Test checklist item","Desktop checklist adds nonempty tasks in order");
            var row=(Border)todayTaskRows.Children[0];
            ((DockPanel)row.Child).Children.OfType<CheckBox>().Single().IsChecked=true;
            CheckStudio(TodayTasksBlockValue("progress")=="1 / 2"&&TodayTasksBlockValue("remaining")=="1"&&todayTaskProgress.Value==1,
                "Checking off a task updates progress and constructor counters");
            var field=((DockPanel)row.Child).Children.OfType<TextBox>().Single();field.Text="Updated text";
            field.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice,0,field,null){RoutedEvent=Keyboard.LostKeyboardFocusEvent});
            CheckStudio(tile.Tasks.Items[0].Text=="Updated text","Desktop checklist can edit existing tasks");
            ((DockPanel)row.Child).Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(tile.Tasks.Items.Count==1&&todayTaskUndoPanel.Visibility==Visibility.Visible,"Deleting a task offers undo");
            todayTaskUndo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(tile.Tasks.Items.Count==2&&tile.Tasks.Items[0].Text=="Updated text"&&tile.Tasks.Items[0].Done,"Undo restores task, position and completion");
            var cloned=tile.Tasks.Copy();cloned.ShowCompleted=false;cloned.Items[0].Text="Changed only in draft";
            var saved=json.Deserialize<TodayTasksOptions>(json.Serialize(tile.Tasks));
            CheckStudio(saved.Items[0].Text=="Updated text"&&saved.Items[0].Done&&saved.Items[1].Text=="Second item",
                "Checklist persists independently of a draft and never auto-clears completed items");
        }finally{tile.Tasks=old;todayTaskDeleted=oldDeleted;todayTaskEntry.Clear();PaintTodayTasksWidget(tile);}
    }
}
