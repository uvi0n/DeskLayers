using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using Microsoft.Win32;

public partial class Desk {
    static readonly ControlTemplate GalleryTemplate=(ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Name='edge' Background='{TemplateBinding Background}' BorderBrush='#394047' BorderThickness='1' CornerRadius='11' Padding='{TemplateBinding Padding}'><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='#86E9BA'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='edge' Property='BorderBrush' Value='#86E9BA'/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
    void SizeCards(double width){
        foreach(Border card in cards.Children){
            card.Width=Math.Max(150,width/2-13);
            string id=(string)card.Tag;
            card.Height=card.Width*(id=="music" || id=="media"?232.0:191.0)/616.0;
        }
    }
    static readonly Dictionary<string,BitmapSource> samples=new Dictionary<string,BitmapSource>();
    static BitmapSource Sample(string key){if(!samples.ContainsKey(key))using(var stream=typeof(Desk).Assembly.GetManifestResourceStream(key)){var bmp=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);bmp.Freeze();samples[key]=bmp;}return samples[key];}
    static bool IsMedia(string id){return id=="media" || id.StartsWith("media-");}
    void MigrateMedia(){
        if(p.Layout.ContainsKey("media"))return;
        foreach(string old in new[]{"image","gif"}){
            Placement item;if(!p.Layout.TryGetValue(old,out item))continue;
            string path=old=="image"?p.ImageFile:p.GifFile;
            if(!item.Visible && String.IsNullOrEmpty(path))continue;
            string key=p.Layout.ContainsKey("media")?"media-legacy":"media";item.MediaPath=path;p.Layout[key]=item;
            if(key!="media")p.Titles[key]="Медиа · 2";
        }
        p.Layout.Remove("image");p.Layout.Remove("gif");
    }
    FrameworkElement Preview(string id,double height){
        var body=new Grid{Height=height,ClipToBounds=true};
        if(IsMedia(id)){
            var img=new Image{Source=Sample("Alpine"),Stretch=Stretch.UniformToFill};body.Children.Add(img);
            Action refresh=delegate{img.Source=Sample("Alpine");string path=p.Layout[id].MediaPath;if(File.Exists(path) && !Video(path))try{img.Source=Still(path,600);}catch(Exception){}};
            body.Loaded+=(s,e)=>refresh();return body;
        }
        if(id=="music"){
            var line=new DockPanel{Margin=new Thickness(10),VerticalAlignment=VerticalAlignment.Center};
            line.Children.Add(new Image{Source=art??Sample("Sleeve"),Width=72,Height=78,Stretch=Stretch.UniformToFill,Margin=new Thickness(0,0,14,0)});
            var details=new StackPanel();details.Children.Add(Label(session==null?"Нежный шум":status,18,white));details.Children.Add(Label(session==null?"Северный ветер":performer,13,pale));details.Children.Add(new Border{Height=3,Background=ColorBrush("#81E8AF"),Margin=new Thickness(0,12,0,6)});details.Children.Add(Label("◀     ●     ▶",15,white));line.Children.Add(details);body.Children.Add(line);
        }else if(IsNote(id)){
            var note=new StackPanel{Margin=new Thickness(18,9,10,9)};note.Children.Add(Label("На сегодня",21,Brushes.Black));note.Children.Add(Label("□   Завершить макет",15,Brushes.Black));note.Children.Add(Label("□   Собрать плейлист",15,Brushes.Black));body.Children.Add(new Border{Background=ColorBrush("#FFE58C"),CornerRadius=new CornerRadius(3),Child=note,Margin=new Thickness(22,6,22,6)});
        }else{
            string caption=id=="clock"?DateTime.Now.ToString("HH:mm"):id=="calendar"?DateTime.Today.ToString("dd MMMM"):id=="weather"?(String.IsNullOrEmpty(p.Forecast)?"☁   12 °C":p.Forecast):DisplayName(id);
            var label=Label(caption,id=="clock"?54:26,white);label.HorizontalAlignment=HorizontalAlignment.Center;label.VerticalAlignment=VerticalAlignment.Center;body.Children.Add(label);
        }return body;
    }
    void Inspector(Window token,string id){
        var box=(StackPanel)token.Content;token.Content=null;var panel=new DockPanel{Background=ColorBrush("#16181B")};
        var heading=Heading(Label("Рабочий стол",27,white),false);var top=new DockPanel();DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);var brand=Brand();DockPanel.SetDock(brand,Dock.Left);top.Children.Add(brand);top.Children.Add(heading);
        var rail=Rail(true,token);DockPanel.SetDock(rail,Dock.Left);panel.Children.Add(rail);
        var left=new StackPanel{Margin=new Thickness(9,12,9,12)};var side=Surface(new ScrollViewer{Content=left,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden});side.Width=165;DockPanel.SetDock(side,Dock.Left);panel.Children.Add(side);
        foreach(var key in tiles.Keys){string dest=key;var b=Flat(IconFor(key)+"    "+DisplayName(dest),DisplayName(dest),()=>{token.Close();EditWidget(dest);});b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Height=40;if(dest==id)b.Background=ColorBrush("#294F41");left.Children.Add(b);}
        var inspector=new DockPanel{Margin=new Thickness(13)};var right=Surface(inspector);right.Width=265;DockPanel.SetDock(right,Dock.Right);panel.Children.Add(right);
        var name=Label(IconFor(id)+"   "+DisplayName(id),18,white);name.FontWeight=FontWeights.SemiBold;DockPanel.SetDock(name,Dock.Top);inspector.Children.Add(name);
        var cta=box.Children.OfType<Button>().Last();box.Children.Remove(cta);cta.Background=ColorBrush("#83F5B1");cta.Foreground=Brushes.Black;cta.FontWeight=FontWeights.SemiBold;cta.Height=39;cta.Margin=new Thickness(0,8,0,5);DockPanel.SetDock(cta,Dock.Bottom);inspector.Children.Add(cta);
        foreach(var lbl in box.Children.OfType<TextBlock>())lbl.Foreground=pale;box.Margin=new Thickness(0,10,0,0);
        var visible=new StackPanel();if(IsMedia(id)){var group=(StackPanel)box.Children[0];box.Children.Remove(group);visible.Children.Add(group);var extra=new Expander{Header="Дополнительно",Content=box,Foreground=pale,Margin=new Thickness(0,6,0,0)};visible.Children.Add(extra);}else visible.Children.Add(box);
        if(p.Layout[id].Visible)box.Children.Add(ActionButton("Скрыть с рабочего стола",()=>{Toggle(id);Filter();token.Close();}));
        inspector.Children.Add(new ScrollViewer{Content=visible,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden});
        var canvas=new Grid();var backdrop=Surface(canvas);backdrop.Background=ColorBrush("#26292D");panel.Children.Add(backdrop);
        var sample=IsMedia(id)?MediaSurface(id,300):CardArt(id,DisplayName(id),IconFor(id));canvas.Children.Add(sample);
        canvas.SizeChanged+=(s,e)=>{sample.Width=Math.Max(110,Math.Min(canvas.ActualWidth*.80,(canvas.ActualHeight*.84)*(IsMedia(id)?(p.Layout[id].Ratio=="1:1"?1:p.Layout[id].Ratio=="4:3"?4.0/3:16.0/9):2.5)));if(!IsMedia(id))sample.Height=sample.Width*.4;};
        panel.SizeChanged+=(s,e)=>{right.Width=Math.Max(200,panel.ActualWidth*.254);side.Width=Math.Max(128,panel.ActualWidth*.162);};
        stage.Children.Add(panel);home.Visibility=Visibility.Hidden;token.Closed+=(s,e)=>{stage.Children.Remove(panel);home.Visibility=Visibility.Visible;Filter();};
    }
    static bool Video(string path){return new[]{".mp4",".wmv",".mov",".m4v",".avi"}.Contains(Path.GetExtension(path).ToLowerInvariant());}
    static BitmapSource Still(string path,int width){var img=new BitmapImage();using(var f=File.OpenRead(path)){img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=width;img.StreamSource=f;img.EndInit();}img.Freeze();return img;}
    event Action<string> MediaChanged;
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr handle);
    FrameworkElement MediaSurface(string id,int width){
        var host=new Grid{Width=width,ClipToBounds=true,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};var pos=p.Layout[id];
        var timer=new DispatcherTimer();System.Drawing.Image gif=null;System.Drawing.Imaging.FrameDimension dim=null;int frame=0,total=0;byte[] timing=null;
        var picture=new Image();var video=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,IsMuted=true};var error=Label("",13,white);error.VerticalAlignment=VerticalAlignment.Bottom;error.TextWrapping=TextWrapping.Wrap;
        host.Children.Add(picture);host.Children.Add(video);host.Children.Add(error);video.MediaEnded+=(s,e)=>{video.Position=TimeSpan.Zero;video.Play();};video.MediaFailed+=(s,e)=>error.Text="Не удалось воспроизвести файл";
        Action stop=delegate{timer.Stop();if(gif!=null){gif.Dispose();gif=null;}video.Close();video.Source=null;};
        Action paint=delegate{gif.SelectActiveFrame(dim,frame);using(var bmp=new System.Drawing.Bitmap(gif)){var handle=bmp.GetHbitmap();try{picture.Source=Imaging.CreateBitmapSourceFromHBitmap(handle,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());}finally{DeleteObject(handle);}}timer.Interval=TimeSpan.FromMilliseconds(timing!=null && timing.Length>4*frame+3?Math.Max(30,BitConverter.ToInt32(timing,frame*4)*10):100);frame=(frame+1)%total;};
        timer.Tick+=(s,e)=>paint();
        Action refresh=delegate{stop();host.Height=host.Width*(pos.Ratio=="1:1"?1:pos.Ratio=="4:3"?.75:9.0/16);if(!host.IsVisible)return;error.Text="";picture.Source=Sample("Alpine");video.Visibility=Visibility.Collapsed;
            picture.Stretch=video.Stretch=pos.Fit=="Вписать"?Stretch.Uniform:Stretch.UniformToFill;
            string path=pos.MediaPath;if(String.IsNullOrEmpty(path))return;if(!File.Exists(path)){error.Text="Файл не найден";return;}
            try{if(Video(path)){picture.Source=null;video.Visibility=Visibility.Visible;video.Source=new Uri(path);video.Play();}
            else if(Path.GetExtension(path).Equals(".gif",StringComparison.OrdinalIgnoreCase)){gif=System.Drawing.Image.FromFile(path);dim=new System.Drawing.Imaging.FrameDimension(gif.FrameDimensionsList[0]);total=gif.GetFrameCount(dim);timing=gif.PropertyIdList.Contains(0x5100)?gif.GetPropertyItem(0x5100).Value:null;frame=0;paint();if(total>1)timer.Start();}
            else picture.Source=Still(path,1200);}catch(Exception){stop();error.Text="Не удалось открыть файл";}};
        host.SizeChanged+=(s,e)=>{if(e.WidthChanged)host.Height=host.Width*(pos.Ratio=="1:1"?1:pos.Ratio=="4:3"?.75:9.0/16);};Action<string> changed=k=>{if(k==id)refresh();};host.Loaded+=(s,e)=>{MediaChanged-=changed;MediaChanged+=changed;refresh();};host.Unloaded+=(s,e)=>{MediaChanged-=changed;stop();};host.IsVisibleChanged+=(s,e)=>{if(host.IsLoaded)refresh();};return host;
    }
    void MediaOptions(StackPanel box,string id){
        var pos=p.Layout[id];var group=new StackPanel();box.Children.Insert(0,group);group.Resources[typeof(Button)]=new Style(typeof(Button)){Setters={new Setter(FrameworkElement.MinHeightProperty,30.0)}};
        Action apply=()=>{if(MediaChanged!=null)MediaChanged(id);Save();};
        group.Children.Add(ActionButton("Выбрать файл",()=>{var d=new OpenFileDialog{Filter="Фото, GIF или видео|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.mp4;*.wmv;*.mov;*.avi;*.m4v"};if(d.ShowDialog()==true){pos.MediaPath=d.FileName;apply();}}));
        group.Children.Add(Label("Фото, GIF или видео",13,pale));foreach(bool aspect in new[]{true,false}){bool ratio=aspect;var field=Label(ratio?"Соотношение сторон":"Заполнение",14,white);field.Margin=new Thickness(0,12,0,4);group.Children.Add(field);var menu=new ContextMenu();var drop=Flat((ratio?pos.Ratio:pos.Fit)+"    ⌄",ratio?"Соотношение сторон":"Заполнение",()=>menu.IsOpen=true);menu.PlacementTarget=drop;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;drop.Background=ColorBrush("#292B2F");group.Children.Add(drop);foreach(string v in ratio?new[]{"16:9","4:3","1:1"}:new[]{"Заполнить","Вписать"}){string value=v;var entry=new MenuItem{Header=v};entry.Click+=(s,e)=>{if(ratio)pos.Ratio=value;else pos.Fit=value;drop.Content=value+"    ⌄";apply();};menu.Items.Add(entry);}}
    }
}


