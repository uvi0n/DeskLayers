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

public class StudioCoordinate {public double X,Y;}
public partial class Desk {
    static bool IsDesignPreview, IsDesignSelfTest;
    StackPanel studioNav;
    readonly ContentControl studioContent=new ContentControl();
    UIElement galleryContent;
    Action refreshPlacementPage;
    string studioSection="Библиотека";
    static Border StudioCard(UIElement child,int pad){return new Border{Child=child,Background=StudioPanel,BorderBrush=StudioEdge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(14),Padding=new Thickness(pad)};}
    static TextBlock StudioTitle(string value,int size){var t=Label(value,size,StudioText);t.FontWeight=FontWeights.SemiBold;return t;}
    static Button StudioButton(string title,Action click,bool primary=false){
        var b=ActionButton(title,click);b.Background=primary?StudioMint:StudioPanel;b.Foreground=primary?StudioOnAccent:StudioText;b.MinHeight=34;b.Padding=new Thickness(13,6,13,6);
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
            b.Background=selected?StudioSelected:Brushes.Transparent;b.Foreground=StudioText;
        }
        if(animate && view is FrameworkElement)AnimateStudio((FrameworkElement)view,8);
    }
    FrameworkElement StudioNavigation(){
        studioNav=new StackPanel{Margin=new Thickness(10,8,10,8)};
        var brand=new DockPanel{Margin=new Thickness(8,10,0,24)};var logo=new Image{Source=Sample("Mark"),Width=32,Height=32,Margin=new Thickness(0,0,8,0)};
        brand.Children.Add(logo);brand.Children.Add(StudioTitle(BrandName,20));studioNav.Children.Add(brand);
        string[] labels={"Библиотека","Мои виджеты","Конструктор","Настройки"},glyphs={ "\uE80A","\uE7F4","\uE81E","\uE713" };
        for(int i=0;i<labels.Length;i++){
            int index=i;string label=labels[i];
            var b=Flat("",SectionName(label),()=>{if(index==0)ShowStudioLibrary();else if(index==1)ShowStudioPlacements();else if(index==2)Builder(null);else Settings();});
            var row=new StackPanel{Orientation=Orientation.Horizontal};row.Children.Add(new TextBlock{Text=glyphs[i],FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=17,Width=27,VerticalAlignment=VerticalAlignment.Center,Foreground=StudioMuted});row.Children.Add(new TextBlock{Text=SectionName(label),VerticalAlignment=VerticalAlignment.Center});
            b.Content=row;b.Tag=label;b.FontSize=14;b.Height=43;b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Margin=new Thickness(0,0,0,5);studioNav.Children.Add(b);
        }
        var railContent=new DockPanel();
        var version=Label(L("Версия ","Version ")+InstalledVersion,12,StudioMuted);
        version.Name="SidebarVersionLabel";
        var footer=new Border{Margin=new Thickness(18,0,18,12),Padding=new Thickness(0,9,0,0),BorderBrush=StudioEdge,BorderThickness=new Thickness(0,1,0,0),Child=version};
        DockPanel.SetDock(footer,Dock.Bottom);railContent.Children.Add(footer);railContent.Children.Add(studioNav);
        return new Border{Width=181,Background=StudioRail,BorderBrush=StudioEdge,BorderThickness=new Thickness(0,0,1,0),Child=railContent};
    }
    static readonly Brush StudioNeutral=ColorBrush("#1C242C");
    static BitmapSource neutralPixels;
    static BitmapSource NeutralWallpaperImage(){
        if(neutralPixels==null){
            const int w=16,h=16;var pixels=new byte[w*h*4];
            for(int i=0;i<pixels.Length;i+=4){pixels[i]=46;pixels[i+1]=39;pixels[i+2]=31;pixels[i+3]=255;}
            neutralPixels=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,pixels,w*4);neutralPixels.Freeze();
        }
        return neutralPixels;
    }
    static string LocalWallpaperFile(){
        string path=null;
        try{using(var key=Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))path=key==null?null:key.GetValue("WallPaper") as string;
            Uri uri;if(!String.IsNullOrEmpty(path)&&Uri.TryCreate(path,UriKind.Absolute,out uri)&&uri.IsFile&&!uri.IsUnc&&File.Exists(path))return path;
            var cached=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Microsoft","Windows","Themes","TranscodedWallpaper");
            if(File.Exists(cached))return cached;
        }catch(Exception){}
        return null;
    }
    FrameworkElement EmptyMedia(double height,Placement look=null){
        var empty=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var icon=new TextBlock{Text="\uE91B",FontFamily=new FontFamily("Segoe MDL2 Assets"),Foreground=look==null?StudioMuted:ThemeWidgetAccent(look),FontSize=25,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,0,0,7)};
        empty.Children.Add(icon);var title=StudioTitle(L("Нет медиа","No media"),14);if(look!=null)title.Foreground=WidgetBrush(look,"text",ThemeWidgetInk(look));title.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(title);
        var hint=Label(L("Фото, GIF или видео","Photo, GIF, or video"),11,look==null?StudioMuted:ThemeWidgetAccent(look));hint.HorizontalAlignment=HorizontalAlignment.Center;empty.Children.Add(hint);
        return new Border{Child=empty,Height=height,Background=look==null?StudioRail:Brushes.Transparent,BorderBrush=StudioEdge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10)};
    }
    static void AddBlankDismiss(Grid shade,Window token){shade.PreviewMouseLeftButtonDown+=(s,e)=>{if(Object.ReferenceEquals(e.OriginalSource,shade)){e.Handled=true;token.Close();}};}
    void ShowStudioLibrary(){if(editor!=null)editor.Close();refreshPlacementPage=null;SetStudioSection("Библиотека",galleryContent);Filter();}
    UIElement StudioLibrary(){
        var view=new DockPanel{Margin=new Thickness(25,1,14,12)};
        var header=new DockPanel();DockPanel.SetDock(header,Dock.Top);view.Children.Add(header);
        var quick=StudioButton(L("Быстрый старт","Quick Start"),()=>ShowWelcome(false));quick.Name="StudioQuickStart";
        quick.ToolTip=L("Открыть короткий гид по Slot","Open the Slot quick guide");quick.VerticalAlignment=VerticalAlignment.Center;
        DockPanel.SetDock(quick,Dock.Right);header.Children.Add(quick);
        section=StudioTitle(SectionName("Библиотека"),31);header.Children.Add(section);
        var tagline=Label(L("Виджеты для рабочего стола","Desktop widgets"),14,StudioMuted);tagline.Margin=new Thickness(0,3,0,15);DockPanel.SetDock(tagline,Dock.Top);view.Children.Add(tagline);
        var line=new DockPanel{Margin=new Thickness(0,0,8,15)};DockPanel.SetDock(line,Dock.Top);view.Children.Add(line);
        var filters=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(9,0,0,0)};DockPanel.SetDock(filters,Dock.Right);line.Children.Add(filters);
        foreach(var mode in new[]{"Все","Системные","Мои",DesktopFilter}){
            string current=mode;var b=StudioButton(FilterName(current),()=>SetLibraryFilter(current));
            b.Tag=current;b.Padding=new Thickness(9,6,9,6);
            if(mode=="Все")b.Background=StudioSelected;filters.Children.Add(b);libraryFilters[current]=b;
        }
        search=new TextBox{MinWidth=95,MinHeight=36,VerticalContentAlignment=VerticalAlignment.Center,ToolTip=L("Поиск виджетов","Search widgets")};
        System.Windows.Automation.AutomationProperties.SetName(search,L("Поиск виджетов","Search widgets"));
        var searchShell=new Grid();var placeholder=Label(L("Поиск виджетов…","Search widgets…"),14,StudioMuted);placeholder.Margin=new Thickness(13,0,5,0);placeholder.VerticalAlignment=VerticalAlignment.Center;placeholder.IsHitTestVisible=false;
        searchShell.Children.Add(search);searchShell.Children.Add(placeholder);line.Children.Add(searchShell);
        search.TextChanged+=(s,e)=>{placeholder.Visibility=search.Text.Length==0?Visibility.Visible:Visibility.Collapsed;Filter();};
        view.Children.Add(BuildLibraryNotice());
        var scroll=new ScrollViewer{Content=cards,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        var results=new Grid();results.Children.Add(scroll);results.Children.Add(BuildLibraryEmpty());view.Children.Add(results);scroll.SizeChanged+=(s,e)=>SizeCards(scroll.ActualWidth);
        return view;
    }
    const string DesktopFilter="На столе";
    readonly Dictionary<string,Button> libraryFilters=new Dictionary<string,Button>();
    Border libraryNotice,libraryEmpty;
    TextBlock libraryNoticeText,libraryEmptyTitle,libraryEmptyDetail;
    Button libraryUndo,libraryEmptyAction,libraryLeaveFocus,libraryDismiss;
    string libraryUndoId;
    void SetLibraryFilter(string mode){filter=mode;Filter();}
    Border BuildLibraryNotice(){
        var row=new DockPanel{LastChildFill=true};
        libraryDismiss=StudioButton("×",()=>{libraryUndoId=null;RefreshLibraryNotice();});
        libraryDismiss.ToolTip=L("Закрыть сообщение","Dismiss message");System.Windows.Automation.AutomationProperties.SetName(libraryDismiss,L("Закрыть сообщение","Dismiss message"));
        libraryUndo=StudioButton(L("Вернуть","Undo"),UndoLibraryRemoval);libraryUndo.Name="LibraryUndoRemoval";
        libraryLeaveFocus=StudioButton(L("Выключить фокус","Turn off Focus"),()=>SetStudioFocus(false));
        foreach(var button in new[]{libraryDismiss,libraryUndo,libraryLeaveFocus}){DockPanel.SetDock(button,Dock.Right);row.Children.Add(button);}
        libraryNoticeText=GuideText("",13,StudioText);libraryNoticeText.VerticalAlignment=VerticalAlignment.Center;libraryNoticeText.Margin=new Thickness(8,0,8,0);row.Children.Add(libraryNoticeText);
        var notice=StudioCard(row,4);notice.Name="LibraryNotice";notice.Margin=new Thickness(0,0,8,10);notice.Visibility=Visibility.Collapsed;DockPanel.SetDock(notice,Dock.Top);
        libraryNotice=notice;return notice;
    }
    Border BuildLibraryEmpty(){
        var content=new StackPanel{Margin=new Thickness(19),MaxWidth=340};
        libraryEmptyTitle=GuideText("",20,StudioText);libraryEmptyTitle.FontWeight=FontWeights.SemiBold;content.Children.Add(libraryEmptyTitle);
        libraryEmptyDetail=GuideText("",13,StudioMuted);libraryEmptyDetail.Margin=new Thickness(0,6,0,12);content.Children.Add(libraryEmptyDetail);
        libraryEmptyAction=StudioButton(L("Показать все","Show all"),()=>{
            if(search.Text.Trim().Length>0)search.Clear();else SetLibraryFilter("Все");
        },true);libraryEmptyAction.HorizontalAlignment=HorizontalAlignment.Left;content.Children.Add(libraryEmptyAction);
        libraryEmpty=StudioCard(content,0);libraryEmpty.Name="LibraryEmptyState";libraryEmpty.HorizontalAlignment=HorizontalAlignment.Center;libraryEmpty.VerticalAlignment=VerticalAlignment.Center;
        libraryEmpty.Visibility=Visibility.Collapsed;return libraryEmpty;
    }
    void RefreshLibraryResults(int placed,int matched,bool query){
        if(libraryEmpty==null)return;
        libraryFilters[DesktopFilter].Content=FilterName(DesktopFilter)+" · "+placed;
        System.Windows.Automation.AutomationProperties.SetName(libraryFilters[DesktopFilter],L("Добавленные на рабочий стол: ","Widgets on the desktop: ")+placed);
        foreach(var pair in libraryFilters)pair.Value.Background=pair.Key==filter?StudioSelected:StudioPanel;
        libraryEmpty.Visibility=ShowIf(matched==0);
        if(matched==0){
            libraryEmptyTitle.Text=query?L("Ничего не нашлось","No widgets found"):filter==DesktopFilter?L("На столе пока пусто","Nothing on your desktop yet"):L("Здесь пока нет виджетов","No widgets here yet");
            libraryEmptyDetail.Text=query?L("Попробуй другой запрос или сбрось поиск.","Try a different search or clear it."):filter==DesktopFilter?L("Добавь часы, музыку или заметку из общей библиотеки.","Add a clock, music player, or note from the Library."):L("Перейди ко всем виджетам, чтобы выбрать что-нибудь.","Browse all widgets to find something you like.");
            libraryEmptyAction.Content=query?L("Сбросить поиск","Clear search"):L("Показать все","Show all");
        }
    }
    void RefreshLibraryNotice(){
        if(libraryNotice==null)return;
        bool undo=libraryUndoId!=null;
        libraryNotice.Visibility=ShowIf(undo||studioFocus);
        libraryUndo.Visibility=libraryDismiss.Visibility=ShowIf(undo);
        libraryLeaveFocus.Visibility=ShowIf(!undo&&studioFocus);
        libraryNoticeText.Text=undo?L("Виджет «","Widget “")+DisplayName(libraryUndoId)+L("» скрыт.","” was hidden."):L("Включён фокус: добавленные виджеты временно скрыты.","Focus is on. Your widgets are temporarily hidden.");
    }
    void ToggleFromLibrary(string id){
        bool wasVisible=p.Layout[id].Visible;
        libraryUndoId=null;
        Toggle(id);
        if(wasVisible&&!p.Layout[id].Visible)libraryUndoId=id;
        RefreshLibraryNotice();
        if(wasVisible&&filter==DesktopFilter&&!IsDesignSelfTest&&libraryUndo.IsVisible)libraryUndo.Focus();
    }
    void UndoLibraryRemoval(){
        string id=libraryUndoId;libraryUndoId=null;
        Placement pos;if(id!=null&&p.Layout.TryGetValue(id,out pos)&&!pos.Visible)Toggle(id);
        RefreshLibraryNotice();
    }
    readonly Dictionary<string,Button> desktopCardActions=new Dictionary<string,Button>();
    readonly Dictionary<string,Border> desktopCardBadges=new Dictionary<string,Border>();
    void SyncStudioCard(string id){
        Button toggle;Border badge;Placement placement;
        if(!desktopCardActions.TryGetValue(id,out toggle)||!desktopCardBadges.TryGetValue(id,out badge)||!p.Layout.TryGetValue(id,out placement))return;
        bool active=placement.Visible;
        toggle.Content=active?L("− Убрать","− Remove"):L("＋ Добавить","＋ Add");
        toggle.Background=active?StudioSelected:StudioMint;
        toggle.Foreground=active?StudioText:StudioOnAccent;
        toggle.ToolTip=active?L("Убрать с рабочего стола. Настройки и содержимое сохранятся.","Remove from the desktop without deleting settings or content."):L("Добавить на рабочий стол","Add to desktop");
        System.Windows.Automation.AutomationProperties.SetName(toggle,(active?L("Убрать с рабочего стола: ","Remove from desktop: "):L("Добавить на рабочий стол: ","Add to desktop: "))+DisplayName(id));
        badge.Visibility=ShowIf(active);
        if(active&&libraryUndoId==id){libraryUndoId=null;RefreshLibraryNotice();}
    }
    void AddStudioCard(string id,string name){
        var body=new DockPanel();
        var header=new DockPanel{Margin=new Thickness(10,6,10,5)};
        DockPanel.SetDock(header,Dock.Top);body.Children.Add(header);
        var status=Label(L("Добавлен","Added"),11,StudioGood);status.Name="WidgetDesktopStatus";status.Margin=new Thickness(0);
        var badge=new Border{Child=status,Padding=new Thickness(6,3,6,3),Margin=new Thickness(6,0,0,0),CornerRadius=new CornerRadius(7),Background=StudioSelected,VerticalAlignment=VerticalAlignment.Center};
        DockPanel.SetDock(badge,Dock.Right);header.Children.Add(badge);
        var text=StudioTitle(IconFor(id)+"   "+name,14);text.VerticalAlignment=VerticalAlignment.Center;text.ToolTip=name;header.Children.Add(text);
        var foot=new Grid{Margin=new Thickness(10,6,10,8)};DockPanel.SetDock(foot,Dock.Bottom);body.Children.Add(foot);
        foot.ColumnDefinitions.Add(new ColumnDefinition());foot.ColumnDefinitions.Add(new ColumnDefinition());
        var toggle=StudioButton("",()=>ToggleFromLibrary(id),true);
        toggle.Name="WidgetDesktopToggle";toggle.MinHeight=31;toggle.Padding=new Thickness(4,4,4,4);toggle.Margin=new Thickness(0,0,3,0);
        foot.Children.Add(toggle);
        var configure=StudioButton(L("Настроить","Customize"),()=>EditWidget(id));
        configure.Name="WidgetCardSettings";configure.MinHeight=31;configure.Padding=new Thickness(4,4,4,4);configure.Margin=new Thickness(3,0,0,0);
        System.Windows.Automation.AutomationProperties.SetName(configure,L("Настроить: ","Customize: ")+name);
        Grid.SetColumn(configure,1);foot.Children.Add(configure);
        var thumb=new Grid{ClipToBounds=true,Background=StudioBase};
        var art=new ContentControl{Content=StudioGalleryArt(id),HorizontalContentAlignment=HorizontalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,Margin=new Thickness(8,3,8,3),IsHitTestVisible=false};
        thumb.Children.Add(art);body.Children.Add(thumb);
        thumb.Cursor=Cursors.Hand;thumb.MouseLeftButtonUp+=(s,e)=>EditWidget(id);
        var card=StudioCard(body,0);card.Tag=id;card.Margin=new Thickness(0,0,12,12);card.Width=280;card.Height=181;card.ClipToBounds=true;card.SizeChanged+=(s,e)=>card.Clip=new RectangleGeometry(new Rect(0,0,card.ActualWidth,card.ActualHeight),14,14);if(id=="textnote")cards.Children.Add(card);
        else{Border last;int index=covers.TryGetValue("textnote",out last)?cards.Children.IndexOf(last):-1;
            if(index>=0)cards.Children.Insert(index,card);else cards.Children.Add(card);}
        covers[id]=card;desktopCardActions[id]=toggle;desktopCardBadges[id]=badge;SyncStudioCard(id);Filter();
    }
    FrameworkElement StudioGalleryArt(string id){
        if(id=="music")return new Viewbox{Stretch=Stretch.Uniform,Child=MusicExample()};
        if(IsUtilityWidget(id)){
            var box=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            string example=id=="pulse"?"CPU   GPU   RAM":id=="launcher"?"↗  "+L("Открыть","Open"):id=="tasks"?L("☑   Сделано 2 из 4","☑   2 of 4 done"):"▱   85%";
            box.Children.Add(StudioTitle(example,18));
            return new Border{Child=box,CornerRadius=new CornerRadius(10),Background=StudioRail,Padding=new Thickness(10,4,10,4)};
        }
        if(id=="markets"){
            var box=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            box.Children.Add(StudioTitle("USD  ⇄  EUR",22));
            var rates=Label("RUB   ·   BTC   ·   ETH",11,StudioMuted);rates.TextAlignment=TextAlignment.Center;box.Children.Add(rates);
            return new Border{Child=box,CornerRadius=new CornerRadius(10),Background=StudioRail,Padding=new Thickness(10,4,10,4)};
        }
        if(IsMedia(id))return Preview(id,94);
        if(englishUi&&IsNote(id)){
            var note=new StackPanel{Margin=new Thickness(10,4,10,5)};
            note.Children.Add(Label("Today",18,ColorBrush("#493A2C")));note.Children.Add(Label("□  Finish the draft",12,ColorBrush("#493A2C")));
            return new Border{Child=note,Background=ColorBrush("#FFE994"),CornerRadius=new CornerRadius(8)};
        }
        if(IsNote(id))return new Image{Source=Sample("Memo"),Stretch=Stretch.Uniform,Margin=new Thickness(5)};
        var stack=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        string value=id=="clock"?DateTime.Now.ToString("HH:mm"):id=="weather"?(String.IsNullOrEmpty(p.Forecast)?"☁  — °C":p.Forecast):id=="calendar"?DateTime.Now.ToString("dd MMM",UiCulture):"⊞";
        stack.Children.Add(StudioTitle(value,id=="clock"?37:28));
        if(id=="calendar")stack.Children.Add(Label(L("Пн   Вт   Ср   Чт   Пт   Сб   Вс","Mon  Tue  Wed  Thu  Fri  Sat  Sun"),11,StudioMuted));
        return new Border{Child=stack,Background=StudioRail,CornerRadius=new CornerRadius(12),Padding=new Thickness(16,8,16,8)};
    }
    bool studioFocus;
    System.Windows.Forms.ToolStripMenuItem studioFocusMenu;
    void SetStudioFocus(bool value){
        if(studioFocus==value)return;
        studioFocus=value;
        if(studioFocusMenu!=null)studioFocusMenu.Text=value?L("Вернуть виджеты","Show widgets again"):L("Фокус: скрыть виджеты","Focus: hide widgets");
        if(!IsDesignSelfTest)foreach(var entry in tiles){
            if(!value&&p.Layout[entry.Key].Visible)entry.Value.Show();
            else if(entry.Value.IsVisible){
                if(IsNote(entry.Key))notes[entry.Key].Flush();
                entry.Value.Hide();
            }
        }
        RefreshLibraryNotice();Tick();UpdatePlayer();SyncDesktop();
        if(refreshPlacementPage!=null)refreshPlacementPage();
    }
    readonly Dictionary<string,Point> layoutDraft=new Dictionary<string,Point>();
    static double LayoutDimension(double actual,double requested,double saved,double fallback){
        foreach(var value in new[]{actual,requested,saved,fallback})if(!Double.IsNaN(value)&&!Double.IsInfinity(value)&&value>0)return value;
        return 1;
    }
    Size LayoutTileSize(string id){
        var pos=p.Layout[id];var tile=tiles[id];var start=StudioStartingSize(id);
        return new Size(Math.Max(tile.MinWidth,LayoutDimension(tile.ActualWidth,tile.Width,pos.Width,start.Width)),
                        Math.Max(tile.MinHeight,LayoutDimension(tile.ActualHeight,tile.Height,pos.Height,start.Height)));
    }
    Point LayoutTilePoint(string id){
        Point at;if(layoutDraft.TryGetValue(id,out at))return at;
        var tile=tiles[id];var pos=p.Layout[id];
        return new Point(Double.IsNaN(tile.Left)?pos.X:tile.Left,Double.IsNaN(tile.Top)?pos.Y:tile.Top);
    }
    Point LayoutPosition(string id,Rect area,double dx,double dy){
        var at=LayoutTilePoint(id);
        return LimitTilePosition(area,LayoutTileSize(id),new Point(at.X+dx,at.Y+dy));
    }
    static Size DesktopMapSize(Rect area){
        double scale=720/Math.Max(area.Width,area.Height);
        return new Size(area.Width*scale,area.Height*scale);
    }
    static readonly Lazy<ControlTemplate> DesktopMapButton=new Lazy<ControlTemplate>(()=>(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
        "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Grid Background='Transparent' ClipToBounds='True'><ContentPresenter HorizontalAlignment='Stretch' VerticalAlignment='Stretch'/><Border Name='edge' IsHitTestVisible='False' BorderThickness='1.5' BorderBrush='{TemplateBinding BorderBrush}' Opacity='0'/></Grid><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='edge' Property='Opacity' Value='0.8'/></Trigger><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='edge' Property='Opacity' Value='1'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='edge' Property='Opacity' Value='1'/></Trigger></ControlTemplate.Triggers></ControlTemplate>"));
    void PaintDesktopMapWidget(Button button,string id,Canvas map,Rect area){
        var size=LayoutTileSize(id);var tile=tiles[id];var source=(Border)tile.Content;
        if(!tile.IsVisible&&(source.RenderSize.Width<=0||source.RenderSize.Height<=0)){
            // Lay out a widget hidden by Focus or the test harness without opening its Window.
            source.Measure(size);source.Arrange(new Rect(new Point(),size));
        }
        var preview=(Border)button.Content;var live=preview.Background as VisualBrush;
        if(live==null){live=new VisualBrush(source){AutoLayoutContent=false,ViewboxUnits=BrushMappingMode.Absolute,Stretch=Stretch.Fill};preview.Background=live;}
        var viewport=new Rect(new Point(),source.RenderSize.Width>0&&source.RenderSize.Height>0?source.RenderSize:size);
        if(live.Viewbox!=viewport)live.Viewbox=viewport;
        double scale=map.Width/area.Width;var at=LayoutTilePoint(id);
        button.Width=size.Width*scale;button.Height=size.Height*scale;
        Canvas.SetLeft(button,(at.X-area.Left)*scale);Canvas.SetTop(button,(at.Y-area.Top)*scale);
        button.BorderBrush=layoutDraft.ContainsKey(id)?StudioMint:StudioEdge;
    }
    bool SetLayoutDraft(string id,Point position){
        var pos=p.Layout[id];if(!pos.Visible||pos.Locked)return false;
        var tile=tiles[id];double x=Double.IsNaN(tile.Left)?pos.X:tile.Left,y=Double.IsNaN(tile.Top)?pos.Y:tile.Top;
        if(Math.Abs(x-position.X)<.5&&Math.Abs(y-position.Y)<.5)return layoutDraft.Remove(id);
        layoutDraft[id]=position;return true;
    }
    void CommitLayoutDraft(){
        try{
            foreach(var pair in layoutDraft){
                Placement pos;Window tile;
                if(!p.Layout.TryGetValue(pair.Key,out pos)||!tiles.TryGetValue(pair.Key,out tile)||pos.Locked||!pos.Visible)continue;
                pos.X=pair.Value.X;pos.Y=pair.Value.Y;tile.Left=pos.X;tile.Top=pos.Y;
            }
            if(layoutDraft.Count>0)Save();
        }finally{layoutDraft.Clear();}
    }
    string RememberLayout(string name){
        name=(name??"").Trim();
        if(name.Length<1||name.Length>32)return L("Введите имя от 1 до 32 символов.","Enter a name between 1 and 32 characters.");
        if(p.LayoutPresets.Keys.Any(k=>String.Equals(k,name,StringComparison.OrdinalIgnoreCase)))return L("Такое имя уже есть.","That name is already in use.");
        if(p.LayoutPresets.Count>=16)return L("Можно сохранить до 16 раскладок.","You can save up to 16 layouts.");
        var snapshot=p.Layout.Where(entry=>entry.Value.Visible&&tiles.ContainsKey(entry.Key)).ToDictionary(entry=>entry.Key,entry=>{
            Point d=LayoutTilePoint(entry.Key);
            return new StudioCoordinate{X=d.X,Y=d.Y};
        });
        if(snapshot.Count==0)return L("Нет виджетов для сохранения.","There are no widgets to save.");
        p.LayoutPresets[name]=snapshot;Save();return null;
    }
    bool PreviewLayout(string name,Rect area){
        Dictionary<string,StudioCoordinate> saved;
        if(!p.LayoutPresets.TryGetValue(name,out saved)||saved==null)return false;
        layoutDraft.Clear();
        foreach(var item in saved){
            Placement pos;Window tile;
            if(item.Value==null||!p.Layout.TryGetValue(item.Key,out pos)||!tiles.TryGetValue(item.Key,out tile)||pos.Locked||!pos.Visible)continue;
            double x=item.Value.X,y=item.Value.Y;
            if(Double.IsNaN(x)||Double.IsInfinity(x)||Double.IsNaN(y)||Double.IsInfinity(y))continue;
            SetLayoutDraft(item.Key,LimitTilePosition(area,LayoutTileSize(item.Key),new Point(x,y)));
        }
        return true;
    }
    static Rect RealLayoutBounds(){return new Rect(SystemParameters.VirtualScreenLeft,SystemParameters.VirtualScreenTop,Math.Max(1,SystemParameters.VirtualScreenWidth),Math.Max(1,SystemParameters.VirtualScreenHeight));}
    static Brush LayoutWallpaper(bool actual){
        if(actual)try{var path=LocalWallpaperFile();if(path!=null)return new ImageBrush(Still(path,1200)){Stretch=Stretch.UniformToFill};}catch(Exception){}
        return StudioNeutral;
    }
    void ShowStudioPlacements(){
        if(editor!=null)editor.Close();
        var page=new DockPanel{Margin=new Thickness(24,0,14,13)};var title=StudioTitle(SectionName("Мои виджеты"),31);DockPanel.SetDock(title,Dock.Top);page.Children.Add(title);
        var desc=Label(L("Перетащите виджеты на схеме. Изменения попадут на рабочий стол после применения.","Drag widgets on the map. Apply the layout to move them on your desktop."),14,StudioMuted);desc.Margin=new Thickness(0,3,0,12);DockPanel.SetDock(desc,Dock.Top);page.Children.Add(desc);
        var sideBody=new DockPanel();var side=StudioCard(sideBody,13);side.Width=234;side.Margin=new Thickness(12,0,0,0);DockPanel.SetDock(side,Dock.Right);page.Children.Add(side);
        var controls=new StackPanel();DockPanel.SetDock(controls,Dock.Bottom);sideBody.Children.Add(controls);
        var right=new StackPanel();sideBody.Children.Add(new ScrollViewer{Content=right,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        var feedback=Label("",13,StudioMuted);feedback.TextWrapping=TextWrapping.Wrap;controls.Children.Add(feedback);
        var snap=Option(controls,L("Привязка к сетке","Snap to grid"),true);
        Action draw=null;
        var apply=StudioButton(L("Применить раскладку","Apply layout"),()=>{CommitLayoutDraft();draw();},true);
        var cancel=StudioButton(L("Сбросить изменения","Discard changes"),()=>{layoutDraft.Clear();draw();});controls.Children.Add(apply);controls.Children.Add(cancel);
        var area=RealLayoutBounds();var mapSize=DesktopMapSize(area);
        var map=new Canvas{Name="DesktopWidgetMap",Width=mapSize.Width,Height=mapSize.Height,
            Background=LayoutWallpaper(!p.StudioNeutralLayout&&!IsDesignSelfTest),ClipToBounds=true};
        var ownWallpaper=Option(controls,L("Показывать мои обои","Show my wallpaper"),!p.StudioNeutralLayout);
        Action wallpaper=()=>{p.StudioNeutralLayout=ownWallpaper.IsChecked!=true;map.Background=LayoutWallpaper(!p.StudioNeutralLayout&&!IsDesignSelfTest);Save();};
        ownWallpaper.Checked+=(s,e)=>wallpaper();ownWallpaper.Unchecked+=(s,e)=>wallpaper();
        var presetBox=new StackPanel{Margin=new Thickness(0,0,0,10)};
        DockPanel.SetDock(presetBox,Dock.Top);sideBody.Children.Insert(1,presetBox);
        presetBox.Children.Add(StudioTitle(L("Раскладки","Layouts"),17));
        var presetMessage=Label("",12,StudioMuted);presetMessage.TextWrapping=TextWrapping.Wrap;
        var presetSelector=new ComboBox{Margin=new Thickness(0,5,0,2),MinHeight=27,ToolTip=L("Сохранённые варианты","Saved layouts")};presetBox.Children.Add(presetSelector);
        Action fillPresets=()=>{var selected=presetSelector.SelectedItem;presetSelector.ItemsSource=p.LayoutPresets.Keys.OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase).ToArray();
            if(selected!=null)presetSelector.SelectedItem=selected;};
        fillPresets();var restore=StudioButton(L("Предпросмотр раскладки","Preview layout"),()=>{
            if(presetSelector.SelectedItem==null){presetMessage.Text=L("Выберите раскладку.","Select a layout.");return;}
            if(PreviewLayout((string)presetSelector.SelectedItem,RealLayoutBounds())){draw();presetMessage.Text=L("Проверьте позиции и нажмите «Применить».","Review the positions, then click Apply layout.");}
        });presetBox.Children.Add(restore);
        var nameBox=new TextBox{Margin=new Thickness(0,6,0,2),MaxLength=32,ToolTip=L("Имя новой раскладки","New layout name")};
        System.Windows.Automation.AutomationProperties.SetName(nameBox,L("Имя новой раскладки","New layout name"));
        presetBox.Children.Add(nameBox);presetBox.Children.Add(StudioButton(L("Сохранить текущую","Save current layout"),()=>{
            string name=nameBox.Text.Trim();string error=RememberLayout(name);presetMessage.Text=error??L("Раскладка сохранена.","Layout saved.");
            if(error==null){fillPresets();presetSelector.SelectedItem=name;nameBox.Clear();}
        }));presetBox.Children.Add(presetMessage);
        var frame=StudioCard(new Viewbox{Stretch=Stretch.Uniform,Child=map},10);frame.ClipToBounds=true;page.Children.Add(frame);
        Action status=()=>{bool has=layoutDraft.Count>0;apply.IsEnabled=cancel.IsEnabled=has;feedback.Text=has?L("Изменено: ","Changes: ")+layoutDraft.Count+L(" · ещё не применено"," · not applied yet"):L("Перетаскивайте карточки или используйте стрелки.","Drag the cards or use the arrow keys.") ;};
        draw=delegate{
            if(studioSection!="Мои виджеты")return;
            right.Children.Clear();map.Children.Clear();
            var active=tiles.Keys.Where(id=>p.Layout[id].Visible).ToArray();
            foreach(var missing in layoutDraft.Keys.Except(active).ToArray())layoutDraft.Remove(missing);
            right.Children.Add(StudioTitle(L("Размещено · ","On desktop · ")+active.Length,17));
            var focus=StudioButton(studioFocus?L("Вернуть виджеты","Show widgets again"):L("Фокус: скрыть виджеты","Focus: hide widgets"),()=>SetStudioFocus(!studioFocus));
            focus.ToolTip=L("Временно скрывает виджеты, не меняя сохранённую раскладку.","Temporarily hides widgets without changing the saved layout.");right.Children.Add(focus);
            if(studioFocus){var msg=Label(L("Фокус активен. Позиции сохранены.","Focus is on. Positions are saved."),12,StudioMint);msg.TextWrapping=TextWrapping.Wrap;right.Children.Add(msg);}
            right.Children.Add(StudioButton(L("＋ Добавить виджет","＋ Add a widget"),ShowStudioLibrary));
            if(active.Length==0)right.Children.Add(Label(L("На столе пока пусто.","Nothing on your desktop yet."),13,StudioMuted));
            foreach(string k in active){
                string key=k;var pos=p.Layout[key];var row=new DockPanel{Margin=new Thickness(0,6,0,0)};
                var lockButton=StudioButton(pos.Locked?"🔒":"◇",()=>{pos.Locked=!pos.Locked;if(pos.Locked)layoutDraft.Remove(key);if(key=="music")RefreshMusicResizeGrips(pos);Save();draw();});lockButton.ToolTip=pos.Locked?L("Разблокировать положение","Unlock position"):L("Закрепить положение","Lock position");DockPanel.SetDock(lockButton,Dock.Right);row.Children.Add(lockButton);
                var hide=StudioButton("◉",()=>Toggle(key));hide.ToolTip=L("Скрыть с рабочего стола","Hide from desktop");DockPanel.SetDock(hide,Dock.Right);row.Children.Add(hide);
                row.Children.Add(StudioButton(DisplayName(key),()=>EditWidget(key)));right.Children.Add(row);
                var positionButton=new Button{Tag="layout:"+key,Padding=new Thickness(0),MinWidth=0,MinHeight=0,Margin=new Thickness(0),
                    Template=DesktopMapButton.Value,ToolTip=DisplayName(key),Cursor=pos.Locked?Cursors.Arrow:Cursors.SizeAll,
                    Content=new Border{Name="LayoutWidgetVisual",IsHitTestVisible=false}};
                System.Windows.Automation.AutomationProperties.SetName(positionButton,DisplayName(key));
                Point orig=new Point();Point at=new Point();bool moved=false;
                Action position=()=>PaintDesktopMapWidget(positionButton,key,map,area);position();
                var tile=tiles[key];EventHandler onLocation=(sender,args)=>position();SizeChangedEventHandler onSize=(sender,args)=>position();
                positionButton.Loaded+=(sender,args)=>{tile.LocationChanged+=onLocation;tile.SizeChanged+=onSize;position();};
                positionButton.Unloaded+=(sender,args)=>{tile.LocationChanged-=onLocation;tile.SizeChanged-=onSize;};
                positionButton.PreviewMouseLeftButtonDown+=(sender,e)=>{
                    if(e.ClickCount==2){EditWidget(key);e.Handled=true;return;}if(pos.Locked)return;
                    positionButton.Focus();orig=e.GetPosition(map);at=LayoutPosition(key,area,0,0);moved=false;
                    positionButton.CaptureMouse();e.Handled=true;
                };
                positionButton.PreviewMouseMove+=(sender,e)=>{
                    if(!positionButton.IsMouseCaptured||e.LeftButton!=MouseButtonState.Pressed)return;
                    var delta=e.GetPosition(map)-orig;if(!moved&&delta.Length<3)return;moved=true;
                    double scale=area.Width/map.Width;
                    double x=at.X+delta.X*scale,y=at.Y+delta.Y*scale;
                    if(snap.IsChecked==true){x=area.Left+Math.Round((x-area.Left)/16)*16;y=area.Top+Math.Round((y-area.Top)/16)*16;}
                    var cur=LayoutPosition(key,area,0,0);
                    SetLayoutDraft(key,LayoutPosition(key,area,x-cur.X,y-cur.Y));position();status();
                };
                positionButton.PreviewMouseLeftButtonUp+=(sender,e)=>{if(!positionButton.IsMouseCaptured)return;positionButton.ReleaseMouseCapture();e.Handled=true;};
                positionButton.PreviewKeyDown+=(sender,e)=>{
                    if(e.Key==Key.Enter){EditWidget(key);e.Handled=true;return;}
                    if(pos.Locked)return;
                    var step=(Keyboard.Modifiers&ModifierKeys.Shift)!=0?16:1;
                    int x=e.Key==Key.Left?-step:e.Key==Key.Right?step:0,y=e.Key==Key.Up?-step:e.Key==Key.Down?step:0;
                    if(x==0&&y==0)return;
                    SetLayoutDraft(key,LayoutPosition(key,area,x,y));position();status();e.Handled=true;
                };
                map.Children.Add(positionButton);
            }
            status();
        };
        refreshPlacementPage=draw;SetStudioSection("Мои виджеты",page);draw();
    }
    void StudioInspector(Window token,string id,FrameworkElement preview,Action<bool> colorPreview){
        var box=(StackPanel)token.Content;token.Content=null;
        var cta=box.Children.OfType<Button>().Last();box.Children.Remove(cta);cta.Content=p.Layout[id].Visible?L("Сохранить","Save"):L("Добавить на рабочий стол","Add to desktop");cta.Background=StudioMint;cta.Foreground=StudioOnAccent;cta.Height=44;cta.FontWeight=FontWeights.SemiBold;
        var sheet=new DockPanel{Margin=new Thickness(18)};var titleRow=new DockPanel{Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(titleRow,Dock.Top);sheet.Children.Add(titleRow);
        var close=StudioButton("×",token.Close);close.ToolTip=L("Закрыть без изменений","Close without saving");DockPanel.SetDock(close,Dock.Right);titleRow.Children.Add(close);titleRow.Children.Add(StudioTitle(L("Настройка виджета","Customize widget"),23));
        var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);sheet.Children.Add(footer);
        var state=Label("",12,StudioMint);footer.Children.Add(state);footer.Children.Add(cta);
        token.Tag=(Action)delegate{cta.Content=L("Сохранить","Save");state.Text=L("Сохранено","Saved");};
        var pinned=new StackPanel();DockPanel.SetDock(pinned,Dock.Top);sheet.Children.Add(pinned);
        var scrollBody=new StackPanel();pinned.Children.Add(StudioTitle(IconFor(id)+"   "+DisplayName(id),18));pinned.Children.Add(Label(L("Предпросмотр","Preview"),13,StudioMuted));
        var background=new Border{Name="PinnedWidgetPreview",Height=170,CornerRadius=new CornerRadius(12),ClipToBounds=true,Background=StudioNeutral,Margin=new Thickness(0,3,0,14),Child=new Viewbox{StretchDirection=StretchDirection.DownOnly,Margin=new Thickness(14),Child=preview}};
        pinned.Children.Add(background);foreach(var label in box.Children.OfType<TextBlock>())label.Foreground=StudioMuted;
        box.Margin=new Thickness(0,0,0,8);
        var scroll=new ScrollViewer{Content=scrollBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var captions=new[]{
            new{Key="widget-typography",Caption=id=="music"?L("Текст","Text"):L("Шрифт и цвета","Font and colors")},
            new{Key="widget-elements",Caption=IsMedia(id)||IsBuilder(id)?L("Содержимое","Content"):L("Элементы","Elements")},
            new{Key="music-controls",Caption=L("Кнопки","Controls")},
            new{Key="music-lyrics",Caption=L("Текст песни","Lyrics")},
            new{Key="music-effects",Caption=L("Подсветка","Lighting")},
            new{Key="music-wave",Caption=L("Волны","Waves")}
        };
        var panels=box.Children.OfType<StackPanel>().Where(panel=>captions.Any(tab=>Equals(tab.Key,panel.Tag))).ToDictionary(panel=>(string)panel.Tag);
        foreach(var panel in panels.Values){box.Children.Remove(panel);panel.Margin=new Thickness(0,0,0,8);}
        var tabs=new WrapPanel{Name="WidgetInspectorTabs",Margin=new Thickness(0,0,0,10)};
        var tabBody=new ContentControl{Name="WidgetInspectorActiveTab"};
        Action<StackPanel> select=panel=>{
            if(!ReferenceEquals(tabBody.Content,panel)){tabBody.Content=panel;scroll.ScrollToTop();}
            colorPreview(Equals(panel.Tag,"widget-typography"));
            foreach(Button choice in tabs.Children){
                bool active=ReferenceEquals(choice.Tag,panel);
                choice.Background=active?StudioSelected:StudioPanel;choice.FontWeight=active?FontWeights.SemiBold:FontWeights.Normal;
                System.Windows.Automation.AutomationProperties.SetItemStatus(choice,active?L("Открыто","Selected"):"");
            }
        };
        Action<string,StackPanel> add=(caption,panel)=>{
            var choice=StudioButton(caption,()=>select(panel));
            choice.Tag=panel;choice.Padding=new Thickness(10,5,10,5);tabs.Children.Add(choice);
        };
        add(L("Оформление","Appearance"),box);
        foreach(var tab in captions){
            StackPanel panel;
            if(panels.TryGetValue(tab.Key,out panel)&&panel.Children.Count>0)add(tab.Caption,panel);
        }
        pinned.Children.Add(tabs);scrollBody.Children.Add(tabBody);select(box);
        sheet.Children.Add(scroll);
        var shade=new Grid{Background=ColorBrush("#6D10151C")};var surface=StudioCard(sheet,0);surface.HorizontalAlignment=HorizontalAlignment.Right;surface.Margin=new Thickness(8,10,10,10);
        Action resize=()=>{surface.Width=Math.Max(320,Math.Min(620,stage.ActualWidth*.50));background.Height=Math.Max(82,Math.Min(182,stage.ActualHeight*.24));};
        SizeChangedEventHandler change=(s,e)=>resize();stage.SizeChanged+=change;resize();shade.Children.Add(surface);MountStudioModal(shade,token,surface,26);
        token.Closed+=(s,e)=>stage.SizeChanged-=change;
    }
    void MountStudioModal(Grid shade,Window token,FrameworkElement panel,double shift){
        AddBlankDismiss(shade,token);
        KeyEventHandler escape=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;token.Close();}};
        PreviewKeyDown+=escape;stage.Children.Add(shade);home.IsEnabled=false;AnimateStudio(panel,shift);
        token.Closed+=(s,e)=>{PreviewKeyDown-=escape;stage.Children.Remove(shade);home.IsEnabled=true;};
    }
    static string[] MaterialValues={"Тема","Сплошной цвет","Прозрачный","Стекло","Под обои","Пиксель"};
    static Brush WallpaperTint(){
        try{
            string path;using(var key=Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop"))path=key==null?null:key.GetValue("WallPaper") as string;
            if(!String.IsNullOrEmpty(path)&&File.Exists(path)){var img=new BitmapImage();img.BeginInit();img.CacheOption=BitmapCacheOption.OnLoad;img.DecodePixelWidth=12;img.UriSource=new Uri(path);img.EndInit();
                var pixel=new byte[4];var source=new FormatConvertedBitmap(img,PixelFormats.Bgra32,null,0);source.CopyPixels(new Int32Rect(source.PixelWidth/2,source.PixelHeight/2,1,1),pixel,4,0);
                return new SolidColorBrush(Color.FromArgb(224,(byte)(20+pixel[2]*.23),(byte)(25+pixel[1]*.23),(byte)(30+pixel[0]*.23)));}
        }catch(Exception){}
        return ColorBrush("#DD253039");
    }
    static void StudioMaterial(Border frame,Placement draft,Window tile=null){
        string material=draft.Material??"Тема";
        if(material=="Тема")return;
        if(FullyClearBackground(draft)){frame.Background=Brushes.Transparent;frame.BorderThickness=new Thickness(0);}
        else if(material=="Сплошной цвет"){var fill=(SolidColorBrush)WidgetBrush(draft,"background",ColorBrush("#222931"));fill=fill.Clone();fill.Opacity=Bound(draft.MaterialOpacity,0,1);frame.Background=fill;frame.BorderThickness=new Thickness(0);}
        else if(material=="Пиксель"){frame.Background=PixelPaper();frame.BorderBrush=ColorBrush("#8FAC81");frame.BorderThickness=new Thickness(2);}
        else{
            Brush b=material=="Под обои"?WallpaperAdaptive(draft,tile):FrostedWallpaper(draft,tile);
            frame.Background=b;frame.BorderBrush=ColorBrush("#5ABECFDC");frame.BorderThickness=new Thickness(1);
        }
        frame.CornerRadius=new CornerRadius(material=="Пиксель"?1:Math.Max(0,Math.Min(32,draft.MaterialRadius)));
    }
    void StudioSettings(Window token,StackPanel appearance,StackPanel motion,StackPanel desktop,StackPanel weatherPanel,StackPanel advanced,Button apply,TextBlock warning){
        var page=new DockPanel{Margin=new Thickness(24,0,14,14)};
        var head=new DockPanel();DockPanel.SetDock(head,Dock.Top);page.Children.Add(head);
        var done=StudioButton(L("Закрыть","Close"),token.Close);DockPanel.SetDock(done,Dock.Right);head.Children.Add(done);
        var version=Label(L("Версия ","Version ")+InstalledVersion,13,StudioMuted);version.Name="InstalledVersionLabel";version.VerticalAlignment=VerticalAlignment.Center;version.Margin=new Thickness(0,0,14,0);DockPanel.SetDock(version,Dock.Right);head.Children.Add(version);
        head.Children.Add(StudioTitle(SectionName("Настройки"),31));
        var bar=new WrapPanel{Margin=new Thickness(0,10,0,13)};DockPanel.SetDock(bar,Dock.Top);page.Children.Add(bar);
        var footer=new DockPanel{Margin=new Thickness(0,10,0,0)};DockPanel.SetDock(footer,Dock.Bottom);page.Children.Add(footer);
        warning.Foreground=StudioError;apply.Background=StudioMint;apply.Foreground=StudioOnAccent;apply.MinHeight=38;DockPanel.SetDock(apply,Dock.Right);footer.Children.Add(apply);footer.Children.Add(warning);
        var body=new ContentControl();page.Children.Add(body);
        var sections=new[]{appearance,motion,desktop,weatherPanel,advanced};
        var labels=new[]{L("Внешний вид","Appearance"),L("Анимации","Animations"),L("Рабочий стол","Desktop"),L("Погода","Weather"),L("Дополнительно","Advanced")};
        for(int i=0;i<labels.Length;i++){
            int index=i;var sectionPanel=sections[i];var group=StudioCard(sectionPanel,17);group.Margin=new Thickness(0,0,6,0);
            var view=new ScrollViewer{Content=group,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var tab=StudioButton(labels[i],()=>{body.Content=view;foreach(Button b in bar.Children)b.Background=Equals(b.Content,labels[index])?StudioSelected:StudioPanel;AnimateStudio(view,6);});
            if(i==0){body.Content=view;tab.Background=StudioSelected;}bar.Children.Add(tab);
        }
        var shade=new Grid{Background=ColorBrush("#8910151C")};
        var surface=StudioCard(page,0);surface.HorizontalAlignment=HorizontalAlignment.Center;surface.VerticalAlignment=VerticalAlignment.Center;
        Action resize=()=>{surface.Width=Math.Max(390,Math.Min(900,stage.ActualWidth-94));surface.Height=Math.Max(340,Math.Min(660,stage.ActualHeight-76));};
        SizeChangedEventHandler change=(s,e)=>resize();stage.SizeChanged+=change;resize();
        shade.Children.Add(surface);MountStudioModal(shade,token,surface,12);token.Closed+=(s,e)=>stage.SizeChanged-=change;
    }
}
