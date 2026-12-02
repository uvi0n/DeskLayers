using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

public partial class Desk {
    static bool IsDesignPreview, IsDesignSelfTest;
    static readonly Brush StudioBase=ColorBrush("#14191F"), StudioPanel=ColorBrush("#20262E"), StudioEdge=ColorBrush("#353E49"), StudioMint=ColorBrush("#9CE7C1"), StudioMuted=ColorBrush("#B2BDCA");
    StackPanel studioNav;
    readonly ContentControl studioContent=new ContentControl();
    UIElement galleryContent;
    Action refreshPlacementPage;
    string studioSection="Библиотека";
    static Border StudioCard(UIElement child,int pad){return new Border{Child=child,Background=StudioPanel,BorderBrush=StudioEdge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(pad)};}
    static TextBlock StudioTitle(string value,int size){var t=Label(value,size,Brushes.White);t.FontWeight=FontWeights.SemiBold;return t;}
    static Button StudioButton(string title,Action click,bool primary=false){
        var b=ActionButton(title,click);b.Background=primary?StudioMint:StudioPanel;b.Foreground=primary?ColorBrush("#14231D"):Brushes.White;b.MinHeight=34;b.Padding=new Thickness(13,6,13,6);
        if(primary)b.FontWeight=FontWeights.SemiBold;return b;
    }
    void AnimateStudio(FrameworkElement element,double offset){
        if(!p.StudioMotion || !SystemParameters.ClientAreaAnimation)return;
        var motion=new TranslateTransform(offset,0);element.RenderTransform=motion;
        var fade=new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(165)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}};
        element.BeginAnimation(UIElement.OpacityProperty,fade);
        motion.BeginAnimation(TranslateTransform.XProperty,new DoubleAnimation(offset,0,TimeSpan.FromMilliseconds(200)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
    }
    void SetStudioSection(string name,UIElement view,bool animate=true){
        studioSection=name;studioContent.Content=view;
        if(studioNav!=null)foreach(var b in studioNav.Children.OfType<Button>()){
            bool selected=Equals(b.Tag,name);
            b.Background=selected?ColorBrush("#2E5146"):Brushes.Transparent;b.Foreground=selected?StudioMint:Brushes.White;
        }
        if(animate && view is FrameworkElement)AnimateStudio((FrameworkElement)view,8);
    }
    FrameworkElement StudioNavigation(){
        studioNav=new StackPanel{Margin=new Thickness(10,8,10,8)};
        var brand=new DockPanel{Margin=new Thickness(8,10,0,24)};var logo=new Image{Source=Sample("Mark"),Width=32,Height=32,Margin=new Thickness(0,0,8,0)};
        brand.Children.Add(logo);brand.Children.Add(StudioTitle("DeskLayers",20));studioNav.Children.Add(brand);
        string[] labels={"Библиотека","Мои виджеты","Конструктор","Настройки"},glyphs={ "\uE80A","\uE7F4","\uE81E","\uE713" };
        for(int i=0;i<labels.Length;i++){
            int index=i;string label=labels[i];
            var b=Flat("",label,()=>{if(index==0)ShowStudioLibrary();else if(index==1)ShowStudioPlacements();else if(index==2)Builder(null);else Settings();});
            var row=new StackPanel{Orientation=Orientation.Horizontal};row.Children.Add(new TextBlock{Text=glyphs[i],FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=17,Width=27,VerticalAlignment=VerticalAlignment.Center,Foreground=StudioMuted});row.Children.Add(new TextBlock{Text=label,VerticalAlignment=VerticalAlignment.Center});
            b.Content=row;b.Tag=label;b.FontSize=14;b.Height=43;b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Margin=new Thickness(0,0,0,5);studioNav.Children.Add(b);
        }
        return new Border{Width=181,Background=ColorBrush("#171D25"),BorderBrush=StudioEdge,BorderThickness=new Thickness(0,0,1,0),Child=studioNav};
    }
    void ShowStudioLibrary(){if(editor!=null)editor.Close();refreshPlacementPage=null;SetStudioSection("Библиотека",galleryContent);Filter();}
    UIElement StudioLibrary(){
        var view=new DockPanel{Margin=new Thickness(25,1,14,12)};
        section=StudioTitle("Библиотека",31);DockPanel.SetDock(section,Dock.Top);view.Children.Add(section);
        var tagline=Label("Выберите виджет и настройте его под свой рабочий стол.",14,StudioMuted);tagline.Margin=new Thickness(0,3,0,15);DockPanel.SetDock(tagline,Dock.Top);view.Children.Add(tagline);
        var line=new DockPanel{Margin=new Thickness(0,0,8,15)};DockPanel.SetDock(line,Dock.Top);view.Children.Add(line);
        var filters=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(9,0,0,0)};DockPanel.SetDock(filters,Dock.Right);line.Children.Add(filters);
        foreach(var mode in new[]{"Все","Системные","Мои"}){
            string current=mode;var b=StudioButton(current,()=>{filter=current;Filter();foreach(Button f in filters.Children)f.Background=Equals(f.Content,current)?ColorBrush("#34594D"):StudioPanel;});
            if(mode=="Все")b.Background=ColorBrush("#34594D");filters.Children.Add(b);
        }
        search=new TextBox{MinWidth=95,MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center,ToolTip="Поиск виджетов"};
        System.Windows.Automation.AutomationProperties.SetName(search,"Поиск виджетов");
        var searchShell=new Grid();var placeholder=Label("Поиск виджетов…",14,StudioMuted);placeholder.Margin=new Thickness(13,0,5,0);placeholder.VerticalAlignment=VerticalAlignment.Center;placeholder.IsHitTestVisible=false;
        searchShell.Children.Add(search);searchShell.Children.Add(placeholder);line.Children.Add(searchShell);
        search.TextChanged+=(s,e)=>{placeholder.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Filter();};
        var scroll=new ScrollViewer{Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};view.Children.Add(scroll);scroll.SizeChanged+=(s,e)=>SizeCards(scroll.ActualWidth);
        return view;
    }
    void AddStudioCard(string id,string name){
        var body=new DockPanel();
        var foot=new DockPanel{Margin=new Thickness(12,9,8,9)};DockPanel.SetDock(foot,Dock.Bottom);body.Children.Add(foot);
        var cta=StudioButton("Настроить",()=>EditWidget(id),true);DockPanel.SetDock(cta,Dock.Right);foot.Children.Add(cta);
        var text=StudioTitle(IconFor(id)+"   "+name,14);text.VerticalAlignment=VerticalAlignment.Center;foot.Children.Add(text);
        var thumb=new Grid{ClipToBounds=true,Background=new ImageBrush(Sample("Alpine")){Stretch=Stretch.UniformToFill}};
        var art=new ContentControl{Content=StudioGalleryArt(id),HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(12),IsHitTestVisible=false};
        thumb.Children.Add(new Border{Background=ColorBrush("#660F171E")});thumb.Children.Add(art);body.Children.Add(thumb);
        thumb.Cursor=Cursors.Hand;thumb.MouseLeftButtonUp+=(s,e)=>EditWidget(id);
        var card=StudioCard(body,0);card.Tag=id;card.Margin=new Thickness(0,0,12,12);card.Width=280;card.Height=181;card.ClipToBounds=true;card.SizeChanged+=(s,e)=>card.Clip=new RectangleGeometry(new Rect(0,0,card.ActualWidth,card.ActualHeight),14,14);cards.Children.Add(card);covers[id]=card;
    }
    FrameworkElement StudioGalleryArt(string id){
        if(id=="music")return new Viewbox{Stretch=Stretch.Uniform,Child=MusicExample()};
        if(IsMedia(id))return new Image{Source=Sample("Mountain"),Stretch=Stretch.UniformToFill};
        if(IsNote(id))return new Image{Source=Sample("Memo"),Stretch=Stretch.Uniform,Margin=new Thickness(5)};
        var stack=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        string value=id=="clock"?DateTime.Now.ToString("HH:mm"):id=="weather"?(String.IsNullOrEmpty(p.Forecast)?"☁  — °C":p.Forecast):id=="calendar"?DateTime.Now.ToString("dd MMM",new CultureInfo("ru-RU")):"⊞";
        stack.Children.Add(StudioTitle(value,id=="clock"?37:28));
        if(id=="calendar")stack.Children.Add(Label("Пн   Вт   Ср   Чт   Пт   Сб   Вс",11,StudioMuted));
        return new Border{Child=stack,Background=ColorBrush("#D218202A"),CornerRadius=new CornerRadius(12),Padding=new Thickness(16,8,16,8)};
    }
    void ShowStudioPlacements(){
        if(editor!=null)editor.Close();
        var page=new DockPanel{Margin=new Thickness(24,0,14,13)};var title=StudioTitle("Мои виджеты",31);DockPanel.SetDock(title,Dock.Top);page.Children.Add(title);
        var desc=Label("Раскладка, видимость и положение виджетов.",14,StudioMuted);desc.Margin=new Thickness(0,3,0,12);DockPanel.SetDock(desc,Dock.Top);page.Children.Add(desc);
        var right=new StackPanel{Margin=new Thickness(0,0,0,0)};
        var side=StudioCard(right,13);side.Width=224;side.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(side,Dock.Right);page.Children.Add(side);
        var map=new Canvas{Width=700,Height=440,Background=new ImageBrush(Sample("Alpine")){Stretch=Stretch.UniformToFill},ClipToBounds=true};
        map.Clip=new RectangleGeometry(new Rect(0,0,700,440),15,15);var frame=StudioCard(new Viewbox{Stretch=Stretch.Uniform,Child=map},10);frame.ClipToBounds=true;page.Children.Add(frame);
        Action draw=delegate{
            if(studioSection!="Мои виджеты")return;
            right.Children.Clear();map.Children.Clear();map.Children.Add(new Border{Width=700,Height=440,Background=ColorBrush("#440C151E"),IsHitTestVisible=false});
            var active=tiles.Keys.Where(id=>p.Layout[id].Visible).ToArray();
            right.Children.Add(StudioTitle("Размещено · "+active.Length,17));
            right.Children.Add(StudioButton("＋ Добавить виджет",ShowStudioLibrary,true));
            if(active.Length==0)right.Children.Add(Label("На столе пока пусто.",13,StudioMuted));
            var area=new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,Math.Max(1,SystemParameters.VirtualScreenWidth),Math.Max(1,SystemParameters.VirtualScreenHeight));
            foreach(string k in active){
                string key=k;var pos=p.Layout[key];var row=new DockPanel{Margin=new Thickness(0,6,0,0)};
                var lockButton=StudioButton(pos.Locked?"🔒":"◇",()=>{pos.Locked=!pos.Locked;Save();refreshPlacementPage();});lockButton.ToolTip=pos.Locked?"Разблокировать положение":"Закрепить положение";DockPanel.SetDock(lockButton,Dock.Right);row.Children.Add(lockButton);
                var hide=StudioButton("◉",()=>Toggle(key));hide.ToolTip="Скрыть с рабочего стола";DockPanel.SetDock(hide,Dock.Right);row.Children.Add(hide);
                row.Children.Add(StudioButton(DisplayName(key),()=>EditWidget(key)));right.Children.Add(row);
                var positionButton=Flat("",DisplayName(key),()=>EditWidget(key));
                double bw=key=="music"?170:key=="clock"?105:116, bh=key=="music"?72:52;
                positionButton.Padding=new Thickness(0);positionButton.Width=bw;positionButton.Height=bh;
                positionButton.Content=IsNote(key)?(object)StudioTitle(DisplayName(key),13):new Viewbox{Child=StudioGalleryArt(key),Stretch=Stretch.Uniform};
                double x=Bound((pos.X-area.Left)*700/area.Width,0,700-bw),y=Bound((pos.Y-area.Top)*440/area.Height,0,440-bh);
                Canvas.SetLeft(positionButton,x);Canvas.SetTop(positionButton,y);map.Children.Add(positionButton);
            }
        };
        refreshPlacementPage=draw;map.SizeChanged+=(s,e)=>draw();SetStudioSection("Мои виджеты",page);draw();
    }
    void StudioInspector(Window token,string id,FrameworkElement preview){
        var box=(StackPanel)token.Content;token.Content=null;
        var cta=box.Children.OfType<Button>().Last();box.Children.Remove(cta);cta.Content=p.Layout[id].Visible?"Сохранить":"Добавить на рабочий стол";cta.Background=StudioMint;cta.Foreground=ColorBrush("#14231D");cta.Height=44;cta.FontWeight=FontWeights.SemiBold;
        var sheet=new DockPanel{Margin=new Thickness(18)};var titleRow=new DockPanel{Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(titleRow,Dock.Top);sheet.Children.Add(titleRow);
        var close=StudioButton("×",token.Close);close.ToolTip="Закрыть без изменений";DockPanel.SetDock(close,Dock.Right);titleRow.Children.Add(close);titleRow.Children.Add(StudioTitle("Настройка виджета",23));
        DockPanel.SetDock(cta,Dock.Bottom);sheet.Children.Add(cta);
        var scrollBody=new StackPanel();scrollBody.Children.Add(StudioTitle(IconFor(id)+"   "+DisplayName(id),18));scrollBody.Children.Add(Label("Предпросмотр",13,StudioMuted));
        var background=new Border{Height=184,CornerRadius=new CornerRadius(12),ClipToBounds=true,Background=new ImageBrush(Sample("Alpine")){Stretch=Stretch.UniformToFill},Margin=new Thickness(0,3,0,14),Child=new Viewbox{StretchDirection=StretchDirection.DownOnly,Margin=new Thickness(14),Child=preview}};
        scrollBody.Children.Add(background);foreach(var label in box.Children.OfType<TextBlock>())label.Foreground=StudioMuted;box.Margin=new Thickness(0,0,0,8);scrollBody.Children.Add(box);sheet.Children.Add(new ScrollViewer{Content=scrollBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var shade=new Grid{Background=ColorBrush("#6D10151C")};var surface=StudioCard(sheet,0);surface.HorizontalAlignment=HorizontalAlignment.Right;surface.Margin=new Thickness(8,10,10,10);
        Action resize=()=>surface.Width=Math.Max(320,Math.Min(620,stage.ActualWidth*.50));
        SizeChangedEventHandler change=(s,e)=>resize();stage.SizeChanged+=change;resize();shade.Children.Add(surface);stage.Children.Add(shade);home.IsEnabled=false;AnimateStudio(surface,26);
        token.Closed+=(s,e)=>{stage.SizeChanged-=change;stage.Children.Remove(shade);home.IsEnabled=true;};
    }
    static string[] MaterialValues={"Тема","Прозрачный","Стекло","Под обои","Пиксель"};
    static Brush WallpaperTint(){
        try{
            string path;using(var key=Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))path=key==null?null:key.GetValue("WallPaper") as string;
            if(!String.IsNullOrEmpty(path)&&File.Exists(path)){var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=12;img.UriSource=new Uri(path);img.EndInit();
                var pixel=new byte[4];var source=new FormatConvertedBitmap(img,PixelFormats.Bgra32,null,0);source.CopyPixels(new Int32Rect(source.PixelWidth/2,source.PixelHeight/2,1,1),pixel,4,0);
                return new SolidColorBrush(Color.FromArgb(224,(byte)(20+pixel[2]*.23),(byte)(25+pixel[1]*.23),(byte)(30+pixel[0]*.23)));}
        }catch(Exception){}
        return ColorBrush("#DD253039");
    }
    static void StudioMaterial(Border frame,Placement draft){
        string material=draft.Material??"Тема";
        if(material=="Тема")return;
        if(material=="Прозрачный"){frame.Background=ColorBrush("#01000000");frame.BorderThickness=new Thickness(0);}
        else if(material=="Пиксель"){frame.Background=PixelPaper();frame.BorderBrush=ColorBrush("#8FAC81");frame.BorderThickness=new Thickness(2);}
        else{
            Brush b=material=="Под обои"?WallpaperTint():(Brush)new LinearGradientBrush(ColorBrush("#B34A5C6E").Color,ColorBrush("#ED1B2530").Color,65);
            if(b.CanFreeze)b.Freeze();b=b.Clone();b.Opacity=.2+.8*Math.Max(0,Math.Min(1,draft.MaterialOpacity));
            frame.Background=b;frame.BorderBrush=ColorBrush("#5ABECFDC");frame.BorderThickness=new Thickness(1);
        }
        frame.CornerRadius=new CornerRadius(material=="Пиксель"?1:Math.Max(0,Math.Min(32,draft.MaterialRadius)));
    }
    void StudioSettings(Window token,StackPanel appearance,StackPanel motion,StackPanel desktop,StackPanel weatherPanel,StackPanel advanced,Button apply,TextBlock warning){
        var page=new DockPanel{Margin=new Thickness(24,0,14,14)};
        var head=new DockPanel();DockPanel.SetDock(head,Dock.Top);page.Children.Add(head);
        var done=StudioButton("Закрыть",token.Close);DockPanel.SetDock(done,Dock.Right);head.Children.Add(done);head.Children.Add(StudioTitle("Настройки",31));
        var bar=new WrapPanel{Margin=new Thickness(0,10,0,13)};DockPanel.SetDock(bar,Dock.Top);page.Children.Add(bar);
        var footer=new DockPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(footer,Dock.Bottom);page.Children.Add(footer);
        warning.Foreground=ColorBrush("#FFAF9F");apply.Background=StudioMint;apply.Foreground=ColorBrush("#14231D");apply.MinHeight=38;DockPanel.SetDock(apply,Dock.Right);footer.Children.Add(apply);footer.Children.Add(warning);
        var body=new ContentControl();page.Children.Add(body);
        var sections=new[]{appearance,motion,desktop,weatherPanel,advanced};
        var labels=new[]{"Внешний вид","Анимации","Рабочий стол","Погода","Дополнительно"};
        for(int i=0;i<labels.Length;i++){
            int index=i;var sectionPanel=sections[i];var group=StudioCard(sectionPanel,17);group.Margin=new Thickness(0,0,6,0);
            var view=new ScrollViewer{Content=group,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var tab=StudioButton(labels[i],()=>{body.Content=view;foreach(Button b in bar.Children)b.Background=Equals(b.Content,labels[index])?ColorBrush("#34594D"):StudioPanel;AnimateStudio(view,6);});
            if(i==0){body.Content=view;tab.Background=ColorBrush("#34594D");}bar.Children.Add(tab);
        }
        SetStudioSection("Настройки",page);token.Closed+=(s,e)=>{if(studioSection=="Настройки")ShowStudioLibrary();};
    }
}
