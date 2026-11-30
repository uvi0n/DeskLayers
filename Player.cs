using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Windows.Media.Control;

public partial class Desk {
    TextBlock playerName,elapsed;
    StackPanel transport,volume;
    Button previous,toggle,next;
    readonly DispatcherTimer progress=new DispatcherTimer {Interval=TimeSpan.FromSeconds(1)};
    TimeSpan position,duration;
    DateTimeOffset sampled;
    double speed;
    bool playing;
    static IEnumerable<TextBlock> Texts(DependencyObject parent){
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(parent);i++){
            var child=VisualTreeHelper.GetChild(parent,i);
            if(child is TextBlock) yield return (TextBlock)child;
            if(!(child is Button))foreach(var t in Texts(child))yield return t;
        }
    }
    static CheckBox Option(Panel box,string caption,bool value){
        var check=new CheckBox {Content=caption,IsChecked=value,Margin=new Thickness(0,4,0,3)}; box.Children.Add(check);return check;
    }
    void EditWidget(string id){
        var pos=p.Layout[id];
        var w=new Window {Title=DisplayName(id),Width=320,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var box=new StackPanel {Margin=new Thickness(20)};w.Content=box;
        box.Children.Add(Label("Оформление",18,Brushes.Black));
        var theme=new ComboBox {ItemsSource=new[]{"Общее"}.Concat(palettes).Concat(IsNote(id)?new[]{Lemon,Mint,Rose}:new string[0]).ToArray(),SelectedItem=pos.Theme??"Общее"};box.Children.Add(theme);
        var inherit=Option(box,"Общий масштаб",pos.Scale<=0);
        var scale=new Slider {Minimum=.65,Maximum=1.65,Value=pos.Scale>0?pos.Scale:p.Scale,TickFrequency=.05,IsSnapToTickEnabled=true};box.Children.Add(scale);
        ThemeCards(box,theme); var locked=Option(box,"Закрепить положение",pos.Locked);
        var grid=Option(box,"Сетка месяца",p.MonthGrid);var monday=Option(box,"Неделя с понедельника",p.Monday);var weekends=Option(box,"Выделять выходные",p.Weekends);
        foreach(var c in new[]{grid,monday,weekends})c.Visibility=ShowIf(id=="calendar");
        if(id=="image" || id=="gif")box.Children.Add(ActionButton("Выбрать файл",delegate{PickMedia(id);}));
        if(IsBuilder(id))box.Children.Add(ActionButton("Редактировать блоки",delegate{w.Close();Builder(id);}));
        var options=new List<CheckBox>();
        if(id=="music"){
            var flags=new[]{pos.Art,pos.Title,pos.Artist,pos.Player,pos.Time,pos.Controls,pos.Volume,pos.TrackBar};
            string[] captions={"Обложка","Название трека","Исполнитель","Название плеера","Время и длительность","Управление треком","Громкость плеера","Полоса трека и перемотка"};
            for(int i=0;i<flags.Length;i++)options.Add(Option(box,captions[i],flags[i]));
        }
        box.Children.Add(ActionButton("Сохранить",delegate {
            if(id=="music"){
                if(!options.Exists(o=>o.IsChecked==true)){MessageBox.Show(w,"Выберите хотя бы один элемент.");return;}
                pos.Art=options[0].IsChecked==true;pos.Title=options[1].IsChecked==true;pos.Artist=options[2].IsChecked==true;
                pos.Player=options[3].IsChecked==true;pos.Time=options[4].IsChecked==true;pos.Controls=options[5].IsChecked==true;pos.Volume=options[6].IsChecked==true;pos.TrackBar=options[7].IsChecked==true;
            }
            pos.Locked=locked.IsChecked==true;if(id=="calendar"){p.MonthGrid=grid.IsChecked==true;p.Monday=monday.IsChecked==true;p.Weekends=weekends.IsChecked==true;monthKey="";RenderMonth();}pos.Theme=theme.SelectedIndex==0?null:(string)theme.SelectedItem;pos.Scale=inherit.IsChecked==true?0:scale.Value;
            ApplyTheme();ShowTrack();Save();w.Close();
        }));Overlay(w);
    }
    TextBlock level;
    void VolumeStep(float delta){
        try{var value=session==null?null:PlayerAudio.Adjust(session.SourceAppUserModelId,delta);level.Text=value.HasValue?value+" %":"Нет аудиосессии";}
        catch(Exception){level.Text="Нет аудиосессии";}
    }
    void BuildPlayer(StackPanel stack){
        playerName=Metric(stack,11); BuildTimeline(stack);
        transport=new StackPanel {Orientation=Orientation.Horizontal};stack.Children.Add(transport);
        previous=ActionButton("◀◀",delegate {Command(0);});toggle=ActionButton("▶",delegate {Command(1);});
        next=ActionButton("▶▶",delegate {Command(3);});
        Glyph(previous,"Предыдущий трек","M2,2 L2,14 M14,2 L4,8 14,14 Z");Glyph(toggle,"Воспроизвести",playShape);
        Glyph(next,"Следующий трек","M14,2 L14,14 M2,2 L12,8 2,14 Z");
        toggle.Background=ColorBrush("#396C67");
        transport.HorizontalAlignment=HorizontalAlignment.Center;TransportIcons();foreach(var b in new[]{previous,toggle,next})transport.Children.Add(b);
        volume=new StackPanel {Orientation=Orientation.Horizontal,ToolTip="Громкость плеера"};stack.Children.Add(volume);
        var less=ActionButton("",delegate {VolumeStep(-.05f);});var more=ActionButton("",delegate {VolumeStep(.05f);});
        Glyph(less,"Тише","M1,6 L4,6 8,2 8,14 4,10 1,10 Z M11,8 L16,8");
        Glyph(more,"Громче","M1,6 L4,6 8,2 8,14 4,10 1,10 Z M11,8 L17,8 M14,5 L14,11");
        volume.Children.Add(less);volume.Children.Add(more);level=Metric(volume,12);level.VerticalAlignment=VerticalAlignment.Center;
        progress.Tick+=delegate {PaintTime();};
    }
    async void Command(int action){
        var s=session;if(s==null)return;
        try{
            bool ok;
            if(action==0)ok=await s.TrySkipPreviousAsync();
            else if(action==3)ok=await s.TrySkipNextAsync();
            else if(playing)ok=await s.TryPauseAsync();
            else ok=await s.TryPlayAsync();
            if(!ok) UpdatePlayer();
        }catch(Exception){UpdatePlayer();}
    }
    void PlaybackChanged(GlobalSystemMediaTransportControlsSession s,PlaybackInfoChangedEventArgs e){Dispatcher.BeginInvoke(new Action(UpdatePlayer));}
    void TimelineChanged(GlobalSystemMediaTransportControlsSession s,TimelinePropertiesChangedEventArgs e){Dispatcher.BeginInvoke(new Action(UpdatePlayer));}
    static Visibility ShowIf(bool on){return on?Visibility.Visible:Visibility.Collapsed;}
    void UpdatePlayer(){
        progress.Stop();var pos=p.Layout["music"];
        title.Visibility=ShowIf(pos.Title);artist.Visibility=ShowIf(pos.Artist);playerName.Visibility=ShowIf(pos.Player);
        timeline.Visibility=ShowIf(pos.Time || pos.TrackBar);((FrameworkElement)track.Parent).Visibility=ShowIf(pos.TrackBar);elapsed.Visibility=endTime.Visibility=ShowIf(pos.Time);transport.Visibility=ShowIf(pos.Controls);volume.Visibility=ShowIf(pos.Volume);
        previous.IsEnabled=toggle.IsEnabled=next.IsEnabled=false;
        canSeek=false;endTime.Text="";if(dragSource==null)track.Value=0;duration=TimeSpan.Zero;playing=false;playerName.Text="";elapsed.Text="";
        if(session==null)return;
        try{
            var info=session.GetPlaybackInfo();var c=info.Controls;playing=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            TransportIcons();canSeek=c.IsPlaybackPositionEnabled;toggle.IsEnabled=playing?c.IsPauseEnabled:c.IsPlayEnabled;
            previous.IsEnabled=c.IsPreviousEnabled;next.IsEnabled=c.IsNextEnabled;
            string source=session.SourceAppUserModelId;playerName.Text=Path.GetFileNameWithoutExtension(source.Split('!')[0].Split('_')[0]);
            if(String.IsNullOrEmpty(playerName.Text))playerName.Text=source;
            var t=session.GetTimelineProperties();position=t.Position-t.StartTime;duration=t.EndTime-t.StartTime;sampled=t.LastUpdatedTime;speed=info.PlaybackRate??1;
            PaintTime();if(playing && duration.TotalSeconds>0 && (pos.Time || pos.TrackBar) && pos.Visible)progress.Start();
        }catch(Exception){}
    }
    void PaintTime(){
        if(duration.TotalSeconds<=0){elapsed.Text="";return;}
        double seconds=position.TotalSeconds+(playing?(DateTimeOffset.UtcNow-sampled).TotalSeconds*speed:0);
        var cursor=TimeSpan.FromSeconds(Math.Max(0,Math.Min(duration.TotalSeconds,seconds)));
        string format=duration.TotalHours>=1?@"h\:mm\:ss":@"m\:ss";elapsed.Text=cursor.ToString(format);endTime.Text=duration.ToString(format);if(dragSource==null)track.Value=cursor.TotalSeconds/duration.TotalSeconds;
    }
}

