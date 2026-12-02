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
    void SizeCards(double width){foreach(Border card in cards.Children)card.Width=Math.Max(160,(width-24)/2-9);}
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
        var box=(StackPanel)token.Content;token.Content=null;var panel=new DockPanel{Background=ColorBrush("#15181C"),Margin=new Thickness(8)};
        var bar=new DockPanel{Margin=new Thickness(14)};DockPanel.SetDock(bar,Dock.Top);panel.Children.Add(bar);var back=ActionButton("‹  Библиотека",token.Close);bar.Children.Add(back);bar.Children.Add(Label("   Рабочий стол",25,white));
        var left=new StackPanel{Width=142,Margin=new Thickness(8)};DockPanel.SetDock(left,Dock.Left);panel.Children.Add(left);
        foreach(var key in tiles.Keys){string dest=key;var b=ActionButton(DisplayName(dest),()=>{token.Close();EditWidget(dest);});if(dest==id)b.Background=ColorBrush("#34604D");left.Children.Add(b);}
        var inspector=new StackPanel{Width=260,Background=Slate};var settings=new ScrollViewer{Content=inspector,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};DockPanel.SetDock(settings,Dock.Right);panel.Children.Add(settings);
        inspector.Children.Add(Label("   "+DisplayName(id),20,white));foreach(var lbl in box.Children.OfType<TextBlock>())lbl.Foreground=pale;inspector.Children.Add(box);
        if(p.Layout[id].Visible)inspector.Children.Add(ActionButton("Скрыть с рабочего стола",()=>{Toggle(id);Filter();token.Close();}));
        var canvas=new Grid{Background=ColorBrush("#24282D"),Margin=new Thickness(8,0,8,0)};panel.Children.Add(canvas);
        var sample=IsMedia(id)?MediaSurface(id,300):Preview(id,190);canvas.Children.Add(sample);
        if(IsMedia(id))canvas.SizeChanged+=(s,e)=>{sample.Width=Math.Max(120,Math.Min(canvas.ActualWidth-32,(canvas.ActualHeight-40)*(p.Layout[id].Ratio=="1:1"?1:p.Layout[id].Ratio=="4:3"?4.0/3:16.0/9)));};
        var cta=box.Children.OfType<Button>().LastOrDefault();if(cta!=null){cta.Background=ColorBrush("#81E8AF");cta.Foreground=Brushes.Black;cta.FontWeight=FontWeights.SemiBold;}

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
        var pos=p.Layout[id];var group=new StackPanel();box.Children.Insert(0,group);
        Action apply=()=>{if(MediaChanged!=null)MediaChanged(id);Save();};
        group.Children.Add(ActionButton("Выбрать файл",()=>{var d=new OpenFileDialog{Filter="Фото, GIF или видео|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.mp4;*.wmv;*.mov;*.avi;*.m4v"};if(d.ShowDialog()==true){pos.MediaPath=d.FileName;apply();}}));
        group.Children.Add(Label("Фото, GIF или видео",13,pale));foreach(bool aspect in new[]{true,false}){bool ratio=aspect;group.Children.Add(Label(ratio?"Соотношение сторон":"Заполнение",14,pale));var options=new WrapPanel();group.Children.Add(options);foreach(string v in ratio?new[]{"16:9","4:3","1:1"}:new[]{"Заполнить","Вписать"}){string value=v;var btn=ActionButton(value,()=>{if(ratio)pos.Ratio=value;else pos.Fit=value;foreach(Button opt in options.Children)opt.Background=ColorBrush((string)opt.Content==value?"#34604D":"#263145");apply();});if(value==(ratio?pos.Ratio:pos.Fit))btn.Background=ColorBrush("#34604D");options.Children.Add(btn);}}
    }
}

