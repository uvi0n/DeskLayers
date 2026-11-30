using System;
using System.Collections.Generic;
using System.IO;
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
    Button previous,toggle,stop,next;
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
        var w=new Window {Title=names[Array.IndexOf(ids,id)],Owner=this,Width=320,SizeToContent=SizeToContent.Height,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var box=new StackPanel {Margin=new Thickness(20)};w.Content=box;
        box.Children.Add(Label("Оформление",18,Brushes.Black));
        var theme=new ComboBox {ItemsSource=new[]{"Общее","Midnight","Paper","Orchid"},SelectedItem=pos.Theme??"Общее"};box.Children.Add(theme);
        var inherit=Option(box,"Общий масштаб",pos.Scale<=0);
        var scale=new Slider {Minimum=.65,Maximum=1.65,Value=pos.Scale>0?pos.Scale:p.Scale,TickFrequency=.05,IsSnapToTickEnabled=true};box.Children.Add(scale);
        var options=new List<CheckBox>();
        if(id=="music"){
            var flags=new[]{pos.Art,pos.Title,pos.Artist,pos.Player,pos.Time,pos.Controls,pos.Volume};
            string[] captions={"Обложка","Название трека","Исполнитель","Название плеера","Время и длительность","Управление треком","Системная громкость"};
            for(int i=0;i<flags.Length;i++)options.Add(Option(box,captions[i],flags[i]));
        }
        box.Children.Add(ActionButton("Сохранить",delegate {
            if(id=="music"){
                if(!options.Exists(o=>o.IsChecked==true)){MessageBox.Show(w,"Выберите хотя бы один элемент.");return;}
                pos.Art=options[0].IsChecked==true;pos.Title=options[1].IsChecked==true;pos.Artist=options[2].IsChecked==true;
                pos.Player=options[3].IsChecked==true;pos.Time=options[4].IsChecked==true;pos.Controls=options[5].IsChecked==true;pos.Volume=options[6].IsChecked==true;
            }
            pos.Theme=theme.SelectedIndex==0?null:(string)theme.SelectedItem;pos.Scale=inherit.IsChecked==true?0:scale.Value;
            ApplyTheme();ShowTrack();Save();w.Close();
        }));w.ShowDialog();
    }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd,uint msg,IntPtr wParam,IntPtr lParam);
    void VolumeStep(int command){
        var hwnd=new WindowInteropHelper(tiles["music"]).Handle;
        SendMessage(hwnd,0x0319,hwnd,new IntPtr(command<<16));
    }
    void BuildPlayer(StackPanel stack){
        playerName=Metric(stack,11); elapsed=Metric(stack,12);
        transport=new StackPanel {Orientation=Orientation.Horizontal};stack.Children.Add(transport);
        previous=ActionButton("◀◀",delegate {Command(0);});toggle=ActionButton("▶",delegate {Command(1);});
        stop=ActionButton("■",delegate {Command(2);});next=ActionButton("▶▶",delegate {Command(3);});
        foreach(var b in new[]{previous,toggle,stop,next})transport.Children.Add(b);
        volume=new StackPanel {Orientation=Orientation.Horizontal,ToolTip="Системная громкость"};stack.Children.Add(volume);
        volume.Children.Add(ActionButton("Звук −",delegate {VolumeStep(9);}));volume.Children.Add(ActionButton("+",delegate {VolumeStep(10);}));
        progress.Tick+=delegate {PaintTime();};
    }
    async void Command(int action){
        var s=session;if(s==null)return;
        try{
            bool ok;
            if(action==0)ok=await s.TrySkipPreviousAsync();
            else if(action==3)ok=await s.TrySkipNextAsync();
            else if(action==2)ok=await s.TryStopAsync();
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
        elapsed.Visibility=ShowIf(pos.Time);transport.Visibility=ShowIf(pos.Controls);volume.Visibility=ShowIf(pos.Volume);
        previous.IsEnabled=toggle.IsEnabled=stop.IsEnabled=next.IsEnabled=false;
        duration=TimeSpan.Zero;playing=false;playerName.Text="";elapsed.Text="";
        if(session==null)return;
        try{
            var info=session.GetPlaybackInfo();var c=info.Controls;playing=info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            toggle.Content=playing?"Ⅱ":"▶";toggle.IsEnabled=playing?c.IsPauseEnabled:c.IsPlayEnabled;
            previous.IsEnabled=c.IsPreviousEnabled;next.IsEnabled=c.IsNextEnabled;stop.IsEnabled=c.IsStopEnabled;
            string source=session.SourceAppUserModelId;playerName.Text=Path.GetFileNameWithoutExtension(source.Split('!')[0].Split('_')[0]);
            if(String.IsNullOrEmpty(playerName.Text))playerName.Text=source;
            var t=session.GetTimelineProperties();position=t.Position-t.StartTime;duration=t.EndTime-t.StartTime;sampled=t.LastUpdatedTime;speed=info.PlaybackRate??1;
            PaintTime();if(playing && duration.TotalSeconds>0 && pos.Time && pos.Visible)progress.Start();
        }catch(Exception){}
    }
    void PaintTime(){
        if(duration.TotalSeconds<=0){elapsed.Text="";return;}
        double seconds=position.TotalSeconds+(playing?(DateTimeOffset.UtcNow-sampled).TotalSeconds*speed:0);
        var cursor=TimeSpan.FromSeconds(Math.Max(0,Math.Min(duration.TotalSeconds,seconds)));
        string format=duration.TotalHours>=1?@"h\:mm\:ss":@"m\:ss";elapsed.Text=cursor.ToString(format)+"  /  "+duration.ToString(format);
    }
}
