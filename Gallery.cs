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
        int columns=width>=780?3:width>=500?2:1;
        foreach(Border card in cards.Children){
            card.Width=Math.Max(200,(width-28)/columns-12);
            card.Height=Math.Max(176,Math.Min(290,card.Width*.67));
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
            if(key!="media")p.Titles[key]=L("Медиа · 2","Media · 2");
        }
        p.Layout.Remove("image");p.Layout.Remove("gif");
    }
    FrameworkElement Preview(string id,double height){
        var body=new Grid{Height=height,ClipToBounds=true};
        if(IsMedia(id)){
            var empty=EmptyMedia(height);body.Children.Add(empty);
            var img=new Image{Stretch=Stretch.UniformToFill,Visibility=Visibility.Collapsed};body.Children.Add(img);
            Action refresh=delegate{img.Source=null;img.Visibility=Visibility.Collapsed;empty.Visibility=Visibility.Visible;string path=p.Layout[id].MediaPath;
                if(File.Exists(path)&&!Video(path))try{img.Source=Still(path,600);img.Visibility=Visibility.Visible;empty.Visibility=Visibility.Collapsed;}catch(Exception){}
            };
            body.Loaded+=(s,e)=>refresh();return body;
        }
        if(id=="music")return MusicExample();
        else if(IsNote(id)){
            var note=new StackPanel{Margin=new Thickness(18,9,10,9)};note.Children.Add(Label(L("На сегодня","Today"),21,Brushes.Black));note.Children.Add(Label(L("□   Завершить макет","□   Finish the draft"),15,Brushes.Black));note.Children.Add(Label(L("□   Собрать плейлист","□   Make a playlist"),15,Brushes.Black));body.Children.Add(new Border{Background=ColorBrush("#FFE58C"),CornerRadius=new CornerRadius(3),Child=note,Margin=new Thickness(22,6,22,6)});
        }else{
            string caption=id=="clock"?DateTime.Now.ToString("HH:mm"):id=="calendar"?DateTime.Today.ToString("dd MMMM",UiCulture):id=="weather"?(String.IsNullOrEmpty(p.Forecast)?"☁   12 °C":p.Forecast):DisplayName(id);
            var label=Label(caption,id=="clock"?54:26,white);label.HorizontalAlignment=HorizontalAlignment.Center;label.VerticalAlignment=VerticalAlignment.Center;body.Children.Add(label);
        }return body;
    }
    void Inspector(Window token,string id,FrameworkElement preview,Action<bool> colorPreview){StudioInspector(token,id,preview,colorPreview);}
    static bool Video(string path){return new[]{".mp4",".wmv",".mov",".m4v",".avi"}.Contains(Path.GetExtension(path).ToLowerInvariant());}
    static BitmapSource Still(string path,int width){var img=new BitmapImage();using(var f=File.OpenRead(path)){img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=width;img.StreamSource=f;img.EndInit();}img.Freeze();return img;}
    event Action<string> MediaChanged;
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr handle);
    FrameworkElement MediaSurface(string id,int width,Placement draft=null){
        var host=new Grid{MaxWidth=width,ClipToBounds=true,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Stretch};var pos=draft??p.Layout[id];
        Action fit=()=>host.Height=(host.ActualWidth>0?host.ActualWidth:width)*(pos.Ratio=="1:1"?1:pos.Ratio=="4:3"?.75:9.0/16);fit();
        var timer=new DispatcherTimer();System.Drawing.Image gif=null;System.Drawing.Imaging.FrameDimension dim=null;int frame=0,total=0;byte[] timing=null;
        var picture=new Image();var video=new MediaElement{LoadedBehavior=MediaState.Manual,UnloadedBehavior=MediaState.Close,IsMuted=true};var error=Label("",13,white);error.VerticalAlignment=VerticalAlignment.Bottom;error.TextWrapping=TextWrapping.Wrap;
        var placeholder=EmptyMedia(118,pos);placeholder.VerticalAlignment=VerticalAlignment.Stretch;placeholder.Height=double.NaN;
        Action appearance=()=>{var content=(Border)placeholder;var stack=(StackPanel)content.Child;
            ((TextBlock)stack.Children[0]).Foreground=ThemeWidgetAccent(pos);
            ((TextBlock)stack.Children[1]).Foreground=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
            ((TextBlock)stack.Children[2]).Foreground=ThemeWidgetAccent(pos);error.Foreground=WidgetBrush(pos,"text",ThemeWidgetInk(pos));
            content.Background=Brushes.Transparent;
            content.BorderThickness=new Thickness(0);
        };appearance();
        host.Children.Add(placeholder);host.Children.Add(picture);host.Children.Add(video);host.Children.Add(error);video.MediaEnded+=(s,e)=>{video.Position=TimeSpan.Zero;video.Play();};video.MediaFailed+=(s,e)=>{video.Visibility=Visibility.Collapsed;placeholder.Visibility=ShowIf(WidgetPart(pos,"media-placeholder"));error.Text=L("Не удалось воспроизвести файл","Could not play this file");};
        Action stop=delegate{timer.Stop();if(gif!=null){gif.Dispose();gif=null;}video.Close();video.Source=null;};
        Action paint=delegate{gif.SelectActiveFrame(dim,frame);using(var bmp=new System.Drawing.Bitmap(gif)){var handle=bmp.GetHbitmap();try{picture.Source=Imaging.CreateBitmapSourceFromHBitmap(handle,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());}finally{DeleteObject(handle);}}timer.Interval=TimeSpan.FromMilliseconds(timing!=null && timing.Length>4*frame+3?Math.Max(30,BitConverter.ToInt32(timing,frame*4)*10):100);frame=(frame+1)%total;};
        timer.Tick+=(s,e)=>paint();
        Action refresh=delegate{stop();fit();appearance();if(!host.IsVisible)return;error.Text="";error.Visibility=ShowIf(WidgetPart(pos,"media-error"));picture.Source=null;placeholder.Visibility=ShowIf(WidgetPart(pos,"media-placeholder"));video.Visibility=Visibility.Collapsed;
            picture.Stretch=video.Stretch=pos.Fit=="Вписать"?Stretch.Uniform:Stretch.UniformToFill;
            string path=pos.MediaPath;if(!WidgetPart(pos,"media-content")||String.IsNullOrEmpty(path))return;if(!File.Exists(path)){error.Text=L("Файл не найден","File not found");return;}
            try{if(Video(path)){picture.Source=null;video.Visibility=Visibility.Visible;video.Source=new Uri(path);video.Play();}
            else if(Path.GetExtension(path).Equals(".gif",StringComparison.OrdinalIgnoreCase)){gif=System.Drawing.Image.FromFile(path);dim=new System.Drawing.Imaging.FrameDimension(gif.FrameDimensionsList[0]);total=gif.GetFrameCount(dim);timing=gif.PropertyIdList.Contains(0x5100)?gif.GetPropertyItem(0x5100).Value:null;frame=0;paint();if(total>1)timer.Start();}
            else picture.Source=Still(path,1200);placeholder.Visibility=Visibility.Collapsed;}catch(Exception){stop();placeholder.Visibility=ShowIf(WidgetPart(pos,"media-placeholder"));error.Text=L("Не удалось открыть файл","Could not open this file");}};
        host.SizeChanged+=(s,e)=>{if(e.WidthChanged)fit();};Action<string> changed=k=>{if(k==id)refresh();};host.Loaded+=(s,e)=>{MediaChanged-=changed;MediaChanged+=changed;refresh();};host.Unloaded+=(s,e)=>{MediaChanged-=changed;stop();};host.IsVisibleChanged+=(s,e)=>{if(host.IsLoaded)refresh();};return host;
    }
    static string FitCaption(string fit){return fit=="Вписать"?L(fit,"Contain"):L(fit,"Fill");}
    void MediaOptions(StackPanel box,Placement pos,Action apply){
        var group=new StackPanel();box.Children.Insert(0,group);group.Resources[typeof(Button)]=new Style(typeof(Button)){Setters={new Setter(FrameworkElement.MinHeightProperty,30.0)}};

        group.Children.Add(ActionButton(L("Выбрать файл","Choose a file"),()=>{var d=new OpenFileDialog{Filter="Фото, GIF или видео|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.mp4;*.wmv;*.mov;*.avi;*.m4v"};if(d.ShowDialog()==true){pos.MediaPath=d.FileName;apply();}}));
        group.Children.Add(Label(L("Фото, GIF или видео","Photo, GIF, or video"),13,StudioMuted));foreach(bool aspect in new[]{true,false}){bool ratio=aspect;var field=Label(ratio?L("Соотношение сторон","Aspect ratio"):L("Заполнение","Fit"),14,StudioText);field.Margin=new Thickness(0,12,0,4);group.Children.Add(field);var menu=new ContextMenu();var drop=Flat((ratio?pos.Ratio:FitCaption(pos.Fit))+"    ⌄",ratio?L("Соотношение сторон","Aspect ratio"):L("Заполнение","Fit"),()=>menu.IsOpen=true);menu.PlacementTarget=drop;menu.Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom;drop.Background=StudioSelected;drop.Foreground=StudioText;group.Children.Add(drop);foreach(string v in ratio?new[]{"16:9","4:3","1:1"}:new[]{"Заполнить","Вписать"}){string value=v;var entry=new MenuItem{Header=ratio?v:FitCaption(v)};entry.Click+=(s,e)=>{if(ratio)pos.Ratio=value;else pos.Fit=value;drop.Content=(ratio?value:FitCaption(value))+"    ⌄";apply();};menu.Items.Add(entry);}}
    }
}


