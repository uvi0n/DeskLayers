using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

public partial class Desk {
    readonly List<Tuple<FrameworkElement,Placement>> slot12KaraokeViews=new List<Tuple<FrameworkElement,Placement>>();
    static string Slot12MediaValue(Placement placement,string key){
        string v;return placement.Extra!=null&&placement.Extra.Values!=null&&placement.Extra.Values.TryGetValue(key,out v)?v??"":"";
    }
    static bool Slot12MediaFlag(Placement placement,string key,bool fallback){
        bool v;return placement.Extra!=null&&placement.Extra.Flags!=null&&placement.Extra.Flags.TryGetValue(key,out v)?v:fallback;
    }
    void RegisterSlot12Media(Dictionary<string,Slot12Card> cards){
        cards["s12-album-day"]=new Slot12Card{Id="s12-album-day",Ru="Обложка дня",En="Album art",Icon="◉",DescriptionRu="Обложка и цвет текущего трека",DescriptionEn="Artwork and color of the current track",Width=250,Height=245,
            Build=(host,pos)=>host.Children.Add(Slot12Album(pos,false)),Preview=pos=>Slot12Album(pos,true),Options=(host,pos,redraw)=>Slot12MediaToggle(host,pos,"album-tint",true,L("Подсветка в цвет обложки","Artwork accent tint"),redraw)};
        cards["s12-karaoke"]=new Slot12Card{Id="s12-karaoke",Ru="Караоке",En="Karaoke",Icon="♫",DescriptionRu="Текст песни без плеера",DescriptionEn="Just the lyrics, without the player",Width=360,Height=163,
            Build=(host,pos)=>host.Children.Add(Slot12Karaoke(pos,false)),Preview=pos=>Slot12Karaoke(pos,true),Options=(host,pos,redraw)=>{
                Slot12MediaToggle(host,pos,"karaoke-auto",false,L("Искать текст песни автоматически","Look up lyrics automatically"),redraw);
                AddLyricsTimingSettings(host,pos,redraw);if(pos.Look!=null&&String.IsNullOrEmpty(pos.Look.LyricsStyle))pos.Look.LyricsStyle="karaoke";AddLyricsStyleSettings(host,pos,redraw);
            }};
        cards["s12-ambient"]=new Slot12Card{Id="s12-ambient",Ru="Живая мини-сцена",En="Ambient scene",Icon="✦",DescriptionRu="Дождь, звёзды и аквариум без сети",DescriptionEn="Local rain, stars or aquarium animation",Width=270,Height=181,
            Build=(host,pos)=>host.Children.Add(Slot12Ambient(pos,false)),Preview=pos=>Slot12Ambient(pos,true),Options=Slot12AmbientOptions};
        cards["s12-photo-day"]=new Slot12Card{Id="s12-photo-day",Ru="Фото дня",En="Photo of the day",Icon="▧",DescriptionRu="Одно фото в день из выбранной папки",DescriptionEn="One photo a day from a selected folder",Width=318,Height=223,
            Build=(host,pos)=>host.Children.Add(Slot12Photo(pos,false)),Preview=pos=>Slot12Photo(pos,true),Options=Slot12PhotoOptions};
    }
    void Slot12MediaToggle(Panel host,Placement placement,string key,bool fallback,string title,Action redraw){
        var box=new CheckBox{Content=title,IsChecked=Slot12MediaFlag(placement,key,fallback),Foreground=StudioText,Margin=new Thickness(0,6,0,6)};
        box.Checked+=(s,e)=>{placement.Extra.Flags[key]=true;if(redraw!=null)redraw();};
        box.Unchecked+=(s,e)=>{placement.Extra.Flags[key]=false;if(redraw!=null)redraw();};host.Children.Add(box);
    }
    void Slot12WhileVisible(FrameworkElement element,Placement placement,TimeSpan interval,Action draw,bool animation=false){
        if(IsDesignPreview||IsDesignSelfTest)return;
        var timer=new DispatcherTimer(DispatcherPriority.Background){Interval=interval};
        Func<bool> active=()=>element.IsLoaded&&element.IsVisible&&placement.Visible&&!WidgetsSuppressed&&!quitting;
        Action update=()=>{if(!active()){timer.Stop();return;}if(!timer.IsEnabled){draw();timer.Start();}};
        timer.Tick+=(s,e)=>{if(!active()){timer.Stop();return;}if(animation){var target=p.StudioMotion&&SystemParameters.ClientAreaAnimation?interval:TimeSpan.FromSeconds(1);if(timer.Interval!=target)timer.Interval=target;}draw();};
        element.Loaded+=(s,e)=>{FullscreenActivityChanged+=update;update();};
        element.Unloaded+=(s,e)=>{FullscreenActivityChanged-=update;timer.Stop();};
        element.IsVisibleChanged+=(s,e)=>update();
    }
    static Color Slot12ArtTint(BitmapSource source){
        if(source==null||source.PixelWidth<=0||source.PixelHeight<=0)return Color.FromRgb(54,128,151);
        try{
            var scaled=new TransformedBitmap(source,new ScaleTransform(1d/source.PixelWidth,1d/source.PixelHeight));
            var converted=new FormatConvertedBitmap(scaled,PixelFormats.Bgra32,null,0);
            var pixel=new byte[4];converted.CopyPixels(new Int32Rect(0,0,1,1),pixel,4,0);
            return Color.FromRgb((byte)(70+pixel[2]*.63),(byte)(70+pixel[1]*.63),(byte)(70+pixel[0]*.63));
        }catch(Exception e){if(!(e is ArgumentException||e is InvalidOperationException||e is NotSupportedException))throw;return Color.FromRgb(54,128,151);}
    }
    FrameworkElement Slot12Album(Placement pos,bool example){
        var panel=new DockPanel{LastChildFill=true};
        var captions=new StackPanel{Margin=new Thickness(4,8,4,0)};
        var caption=StudioTitle("",15);var by=Label("",11,StudioMuted);captions.Children.Add(MarkWidgetMoveRole(caption,"widget-heading"));captions.Children.Add(MarkWidgetMoveRole(by,"widget-caption"));DockPanel.SetDock(captions,Dock.Bottom);panel.Children.Add(captions);
        var poster=new Image{Stretch=Stretch.UniformToFill,MinHeight=80};
        var frame=new Border{Child=poster,BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(10),ClipToBounds=true,Background=StudioRail};panel.Children.Add(MarkWidgetMoveRole(frame,"widget-graphic"));
        BitmapSource previous=null;Color tint=Slot12ArtTint(null);
        Action draw=()=>{
            var source=example?Sample("Sleeve"):art;
            if(!ReferenceEquals(source,previous)){previous=source;poster.Source=source;tint=Slot12ArtTint(source);}
            caption.Text=example?L("Ночной маршрут","Night route"):String.IsNullOrWhiteSpace(lyricTrackTitle)?L("Нет трека","No track"):lyricTrackTitle;
            by.Text=example?"Slot":lyricTrackArtist??"";
            caption.Foreground=WidgetBrush(pos,"title",ThemeWidgetInk(pos));
            by.Foreground=WidgetBrush(pos,"artist",ThemeWidgetAccent(pos));
            frame.BorderBrush=Slot12MediaFlag(pos,"album-tint",true)?new SolidColorBrush(tint):Brushes.Transparent;
        };
        draw();if(!example)Slot12WhileVisible(panel,pos,TimeSpan.FromMilliseconds(850),draw);return panel;
    }
    bool Slot12KaraokeDemand(bool automatic){
        return !studioFocus&&slot12KaraokeViews.Any(entry=>entry.Item1.IsVisible&&entry.Item2.Visible&&
            (!automatic||Slot12MediaFlag(entry.Item2,"karaoke-auto",false)));
    }
    static Placement Slot12KaraokeLook(Placement pos){
        if(pos.Look!=null&&!String.IsNullOrEmpty(pos.Look.LyricsStyle))return pos;
        var copy=pos.Draft();copy.Look.LyricsStyle="karaoke";return copy;
    }
    FrameworkElement Slot12Karaoke(Placement pos,bool example){
        if(example){var looks=Slot12KaraokeLook(pos);return MarkWidgetMoveRole(LyricPreview(looks,ThemeWidgetInk(looks),ThemeWidgetAccent(looks)),"widget-primary");}
        var host=new StackPanel();var label=GuideText("",12,StudioMuted);host.Children.Add(MarkWidgetMoveRole(label,"widget-primary"));
        var lyrics=new LyricView();host.Children.Add(MarkWidgetMoveRole(lyrics,"widget-primary"));
        var plain=GuideText("",13,ThemeWidgetInk(pos));var plainScroll=new ScrollViewer{Content=plain,MaxHeight=98,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};host.Children.Add(MarkWidgetMoveRole(plainScroll,"widget-primary"));
        int last=-2;string lastText=null,lastKey=null,lastTheme=null;WidgetLook lastLook=null;
        Action draw=()=>{
            var key=CurrentLyricsTrack();var seconds=AdjustedLyricSeconds(pos,CurrentMediaSeconds());
            var total=duration.TotalSeconds>0?AdjustedLyricSeconds(pos,duration.TotalSeconds):0;
            var rows=lyricsKey==key?trackLyrics:new TimedLine[0];
            bool intro=false;int index=HasLyricClock()?VisibleLyricIndex(rows,seconds,out intro):-1;
            bool readable=index<0&&key.Length>0&&lyricsKey==key&&!String.IsNullOrWhiteSpace(currentReadableLyrics);
            if(index>=0&&(seconds<rows[index].Seconds||(NextLyricIndex(rows,index)<0&&seconds>=LastLyricStop(rows,index,total))))index=-1;
            label.Visibility=index<0&&!readable?Visibility.Visible:Visibility.Collapsed;
            plainScroll.Visibility=readable?Visibility.Visible:Visibility.Collapsed;
            if(readable&&plain.Text!=currentReadableLyrics){plain.Text=currentReadableLyrics;plainScroll.ScrollToTop();}
            label.Text=key.Length==0?L("Включи музыку","Play some music"):L("Ожидаю синхронный текст","Waiting for synced lyrics");
            lyrics.Visibility=index>=0?Visibility.Visible:Visibility.Collapsed;
            if(index<0){last=-2;lastKey=key;return;}
            var theme=WidgetTheme(pos);
            if(last!=index||lastText!=rows[index].Text||lastKey!=key||!ReferenceEquals(lastLook,pos.Look)||lastTheme!=theme){
                lyrics.SetLook(Slot12KaraokeLook(pos),ThemeWidgetInk(pos),ThemeWidgetAccent(pos));
                int next=NextLyricIndex(rows,index);
                lyrics.SetLines(rows[index].Text,FollowingLyrics(rows,index,VisibleLyricLines(pos)),p.StudioMotion&&SystemParameters.ClientAreaAnimation&&playing,lastKey==key&&last>=0&&NextLyricIndex(rows,last)==index,
                    next<0?Double.PositiveInfinity:Math.Max(0,rows[next].Seconds-seconds)*1000);
                last=index;lastKey=key;lastText=rows[index].Text;lastLook=pos.Look;lastTheme=theme;
            }
            lyrics.SetProgress(LyricProgress(rows,index,seconds,total));
        };
        var entry=Tuple.Create((FrameworkElement)host,pos);
        host.Loaded+=(s,e)=>{if(!slot12KaraokeViews.Contains(entry))slot12KaraokeViews.Add(entry);if(!IsDesignPreview&&!IsDesignSelfTest)CheckAutoLyrics();};
        host.Unloaded+=(s,e)=>{slot12KaraokeViews.Remove(entry);if(!IsDesignPreview&&!IsDesignSelfTest)CheckAutoLyrics();};
        host.IsVisibleChanged+=(s,e)=>{if(host.IsLoaded&&!IsDesignPreview&&!IsDesignSelfTest)CheckAutoLyrics();};
        draw();Slot12WhileVisible(host,pos,TimeSpan.FromMilliseconds(100),draw);return host;
    }
    sealed class Slot12Scene:FrameworkElement {
        public string Kind;
        public double Phase;
        static readonly Brush Base=SceneBrush(Color.FromRgb(13,25,42)),Aqua=SceneBrush(Color.FromRgb(125,215,196)),Ice=SceneBrush(Color.FromRgb(170,211,239));
        static readonly Pen Streak=ScenePen(Ice);
        static Brush SceneBrush(Color color){var brush=new SolidColorBrush(color);brush.Freeze();return brush;}
        static Pen ScenePen(Brush ink){var pen=new Pen(ink,.85);pen.Freeze();return pen;}
        protected override void OnRender(DrawingContext dc){
            var bounds=new Rect(0,0,ActualWidth,ActualHeight);dc.DrawRoundedRectangle(Base,null,bounds,12,12);
            if(bounds.Width<20||bounds.Height<20)return;
            dc.PushClip(new RectangleGeometry(bounds,12,12));int count=Kind=="fish"?9:35;
            for(int i=0;i<count;i++){
                double x=(i*41%97)/97d,y=(i*53%89)/89d;
                if(Kind=="fish"){
                    x=(x+Phase*(.035+(i%3)*.008))%1;
                    y+=Math.Sin(Phase*1.1+i)*.04;
                    var point=new Point(x*bounds.Width,y*bounds.Height);
                    dc.DrawEllipse(i%2==0?Ice:Aqua,null,point,8+i%4,3.8);
                    dc.DrawEllipse(Aqua,null,new Point(point.X-9,point.Y),3,3);
                }else if(Kind=="rain"){
                    y=(y+Phase*(.35+(i%4)*.06))%1;
                    dc.PushOpacity(.22+(i%5)*.11);
                    dc.DrawLine(Streak,new Point(x*bounds.Width,y*bounds.Height),new Point(x*bounds.Width-4,y*bounds.Height+8+i%8));dc.Pop();
                }else{
                    dc.PushOpacity(.42+Math.Sin(Phase*(.8+i%4*.13)+i)*.37);
                    dc.DrawEllipse(i%4==0?Aqua:Ice,null,new Point(x*bounds.Width,y*bounds.Height),1+i%3*.45,1+i%3*.45);dc.Pop();
                }
            }
            dc.Pop();
        }
    }
    FrameworkElement Slot12Ambient(Placement pos,bool example){
        var view=new Slot12Scene{Kind=Slot12MediaValue(pos,"ambient-scene"),MinHeight=105,Phase=.7};
        if(!example)Slot12WhileVisible(view,pos,TimeSpan.FromMilliseconds(33),()=>{
            var kind=Slot12MediaValue(pos,"ambient-scene");
            if(!p.StudioMotion||!SystemParameters.ClientAreaAnimation){if(kind!=view.Kind){view.Kind=kind;view.InvalidateVisual();}return;}
            view.Kind=kind;view.Phase+=.033;
            if(view.Phase>1500)view.Phase=.3;view.InvalidateVisual();
        },true);
        return MarkWidgetMoveRole(view,"widget-graphic");
    }
    void Slot12AmbientOptions(StackPanel host,Placement pos,Action redraw){
        var buttons=new WrapPanel();
        foreach(var choice in new[]{Tuple.Create("stars",L("Звёзды","Stars")),Tuple.Create("rain",L("Дождь","Rain")),Tuple.Create("fish",L("Аквариум","Aquarium"))}){
            var c=choice;
            var btn=StudioButton(c.Item2,()=>{pos.Extra.Values["ambient-scene"]=c.Item1;if(redraw!=null)redraw();});
            buttons.Children.Add(btn);
        }
        host.Children.Add(buttons);
    }
    static bool Slot12PhotoAllowed(string file){
        var extension=Path.GetExtension(file);
        return new[]{".jpg",".jpeg",".png",".bmp",".gif"}.Contains(extension,StringComparer.OrdinalIgnoreCase);
    }
    static string Slot12PhotoPick(string folderPath,DateTime day,int skip=0){
        Uri uri;
        if(!Uri.TryCreate(folderPath,UriKind.Absolute,out uri)||!uri.IsFile||uri.IsUnc)return null;
        try{
            var root=new DirectoryInfo(uri.LocalPath);
            if(!root.Exists||(root.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            var allowed=root.EnumerateFiles().Take(2048).Where(f=>Slot12PhotoAllowed(f.Name)&&
                (f.Attributes&FileAttributes.ReparsePoint)==0&&f.Length>0&&f.Length<=24L*1024*1024)
                .Select(f=>f.FullName).OrderBy(f=>f,StringComparer.OrdinalIgnoreCase).ToArray();
            return allowed.Length==0?null:allowed[(int)((day.Date.Ticks/TimeSpan.TicksPerDay+skip)%allowed.Length)];
        }catch(Exception e){if(!(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is NotSupportedException))throw;return null;}
    }
    static BitmapSource Slot12PhotoLoad(string file){
        if(file==null)return null;
        try{
            using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(input.Length>24L*1024*1024)return null;
                var metadata=BitmapDecoder.Create(input,BitmapCreateOptions.DelayCreation,BitmapCacheOption.OnDemand).Frames[0];
                if(metadata.PixelWidth<=0||metadata.PixelHeight<=0||metadata.PixelWidth>16384||metadata.PixelHeight>16384||(long)metadata.PixelWidth*metadata.PixelHeight>100000000)return null;
                input.Seek(0,SeekOrigin.Begin);
                var bitmap=new BitmapImage();bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;
                bitmap.DecodePixelWidth=720;bitmap.StreamSource=input;bitmap.EndInit();bitmap.Freeze();return bitmap;
            }
        }catch(Exception e){if(!(e is IOException||e is UnauthorizedAccessException||e is ArgumentException||e is NotSupportedException||e is FormatException||e is System.Runtime.InteropServices.COMException))throw;return null;}
    }
    FrameworkElement Slot12Photo(Placement pos,bool example){
        var panel=new Grid{MinHeight=138};
        var photo=new Image{Stretch=Stretch.UniformToFill};
        var placeholder=GuideText(L("Выбери папку с фотографиями","Choose a photo folder"),13,ThemeWidgetInk(pos));
        placeholder.HorizontalAlignment=HorizontalAlignment.Center;placeholder.VerticalAlignment=VerticalAlignment.Center;
        panel.Children.Add(MarkWidgetMoveRole(photo,"widget-graphic"));panel.Children.Add(MarkWidgetMoveRole(placeholder,"widget-graphic"));
        if(example){photo.Source=Sample("Mark");photo.Stretch=Stretch.Uniform;placeholder.Visibility=Visibility.Collapsed;return panel;}
        string checkedFolder=null;DateTime checkedDay=DateTime.MinValue;bool pending=false;int skip=0,checkedSkip=-1;
        Action refresh=async ()=>{
            var chosen=Slot12MediaValue(pos,"photo-folder");var day=DateTime.Today;
            if(pending||(chosen==checkedFolder&&day==checkedDay&&checkedSkip==skip))return;
            if(chosen!=checkedFolder||day!=checkedDay)skip=0;
            checkedFolder=chosen;checkedDay=day;checkedSkip=skip;int requested=skip;pending=true;
            try{
                var result=await Task.Run(()=>Slot12PhotoLoad(Slot12PhotoPick(chosen,day,requested)));
                if(!panel.IsVisible||WidgetsSuppressed||Slot12MediaValue(pos,"photo-folder")!=chosen){checkedDay=DateTime.MinValue;return;}
                photo.Source=result;placeholder.Visibility=result==null?Visibility.Visible:Visibility.Collapsed;
                placeholder.Text=chosen.Length==0?L("Выбери папку с фотографиями","Choose a photo folder"):L("Нет доступных фото","No readable photos in this folder");
            }finally{pending=false;}
        };
        var next=StudioButton("",()=>{if(pending||String.IsNullOrEmpty(Slot12MediaValue(pos,"photo-folder")))return;skip=(skip+1)%4096;refresh();});
        next.Content=panel;next.HorizontalContentAlignment=HorizontalAlignment.Stretch;next.VerticalContentAlignment=VerticalAlignment.Stretch;next.Padding=new Thickness(0);next.Margin=new Thickness(0);
        System.Windows.Automation.AutomationProperties.SetName(next,L("Следующее фото","Next photo"));
        next.ToolTip=L("Нажми для следующего фото","Click for the next photo");Slot12WhileVisible(panel,pos,TimeSpan.FromSeconds(12),refresh);return next;
    }
    void Slot12PhotoOptions(StackPanel host,Placement pos,Action redraw){
        var chosen=GuideText(Slot12MediaValue(pos,"photo-folder"),12,StudioMuted);host.Children.Add(chosen);
        host.Children.Add(StudioButton(L("Выбрать локальную папку","Choose local folder"),()=>{
            if(IsDesignPreview||IsDesignSelfTest)return;
            using(var picker=new System.Windows.Forms.FolderBrowserDialog{ShowNewFolderButton=false}){
                if(picker.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                pos.Extra.Values["photo-folder"]=picker.SelectedPath;chosen.Text=picker.SelectedPath;if(redraw!=null)redraw();
            }
        }));
        host.Children.Add(StudioButton(L("Очистить выбор","Clear folder"),()=>{pos.Extra.Values.Remove("photo-folder");chosen.Text="";if(redraw!=null)redraw();}));
    }
    void CheckSlot12Media(){
        CheckStudio(Slot12PhotoAllowed("A.JPG")&&!Slot12PhotoAllowed("a.exe")&&Slot12PhotoPick(@"\\server\share",DateTime.Today)==null,
            "Photo widget recognizes local media and rejects UNC sources");
        var pos=new Placement();var source=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{32,64,96,255},4);
        var tint=Slot12ArtTint(source);CheckStudio(tint.R>tint.B&&Slot12Album(pos,true)!=null&&Slot12Ambient(pos,true)!=null&&Slot12Karaoke(pos,true)!=null&&Slot12Photo(pos,true)!=null,
            "Album palette and four standalone media previews are available without external access");
    }
}
