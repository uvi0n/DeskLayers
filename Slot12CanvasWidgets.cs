using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

public partial class Desk {
    const string CanvasPanelId="s12-desktop-panel",CanvasTextId="s12-desktop-text";
    const string CanvasOutlineFlag="canvas-outline-only";
    static bool IsCanvasDecoration(string id){
        var kind=WidgetKind(id);return kind==CanvasPanelId||kind==CanvasTextId;
    }
    void RegisterSlot12CanvasWidgets(Dictionary<string,Slot12Card> cards){
        AddSlot12Daily(cards,CanvasPanelId,"Панель рабочего стола","Desktop panel","▱",
            "Подложка с любым фоном, рамкой и подписями","A desktop backdrop with optional heading, caption and outline",342,184,
            (host,pos,preview)=>BuildCanvasDecoration(host,pos,true,preview),
            (host,pos,redraw)=>CanvasDecorationOptions(host,pos,true,redraw));
        AddSlot12Daily(cards,CanvasTextId,"Текст","Text","Aa",
            "Свободный текст: подпись, цитата или название зоны","Free text for labels, quotes or desktop sections",296,105,
            (host,pos,preview)=>BuildCanvasDecoration(host,pos,false,preview),
            (host,pos,redraw)=>CanvasDecorationOptions(host,pos,false,redraw));
    }
    FrameworkElement CanvasGalleryArtwork(string kind){
        var sample=new Placement();
        if(kind==CanvasPanelId){
            sample.Extra.Values["canvas-heading"]=L("Рабочая зона","Workspace");
            sample.Extra.Values["canvas-caption"]=L("Подложка для ярлыков и виджетов","A backdrop for shortcuts and widgets");
        }else sample.Extra.Values["canvas-text"]=L("Мой рабочий стол","My desktop");
        var node=new StackPanel();
        BuildCanvasDecoration(node,sample,kind==CanvasPanelId,true);
        return new Border{Child=node,CornerRadius=new CornerRadius(14),Padding=new Thickness(16,12,16,12),MinWidth=179,
            Background=kind==CanvasPanelId?ColorBrush("#512980B3"):Brushes.Transparent,
            BorderBrush=kind==CanvasPanelId?ColorBrush("#8CAADEF9"):Brushes.Transparent,
            BorderThickness=new Thickness(1),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    }
    static string CanvasPlainText(string value,int limit,bool multiline){
        if(String.IsNullOrEmpty(value))return "";
        var text=new StringBuilder(Math.Min(value.Length,limit));
        for(int i=0;i<value.Length&&text.Length<limit;i++){
            char ch=value[i];
            if(ch=='\r'){
                if(i+1<value.Length&&value[i+1]=='\n')i++;
                text.Append(multiline?'\n':' ');continue;
            }
            if(ch=='\n'||ch=='\t'){text.Append(ch=='\n'&&multiline?'\n':' ');continue;}
            if(Char.IsHighSurrogate(ch)){
                if(i+1<value.Length&&Char.IsLowSurrogate(value[i+1])){
                    if(text.Length+2>limit)break;
                    text.Append(ch);text.Append(value[++i]);
                }
                continue;
            }
            if(!Char.IsLowSurrogate(ch)&&!Char.IsControl(ch)&&Char.GetUnicodeCategory(ch)!=UnicodeCategory.Format)text.Append(ch);
        }
        return text.ToString();
    }
    static double CanvasTextSize(Placement pos,bool panel){
        double size;
        return pos.Extra!=null&&pos.Extra.Numbers!=null&&pos.Extra.Numbers.TryGetValue("canvas-size",out size)&&
            !Double.IsNaN(size)&&!Double.IsInfinity(size)?Bound(size,10,64):panel?22:30;
    }
    static bool CanvasFlag(Placement pos,string name){
        bool enabled;
        return pos.Extra!=null&&pos.Extra.Flags!=null&&pos.Extra.Flags.TryGetValue(name,out enabled)&&enabled;
    }
    static TextAlignment CanvasTextAlignment(Placement pos,bool panel){
        string align=DailyValue(pos,"canvas-align",panel?"left":"center");
        return align=="right"?TextAlignment.Right:align=="center"?TextAlignment.Center:TextAlignment.Left;
    }
    static VerticalAlignment CanvasVerticalAlignment(Placement pos,bool panel){
        string align=DailyValue(pos,"canvas-vertical",panel?"top":"center");
        return align=="top"?VerticalAlignment.Top:align=="bottom"?VerticalAlignment.Bottom:VerticalAlignment.Center;
    }
    void BuildCanvasDecoration(StackPanel host,Placement pos,bool panel,bool preview){
        host.Name=panel?"DesktopPanelContents":"DesktopTextContents";
        var size=CanvasTextSize(pos,panel);
        var heading=CanvasPlainText(DailyValue(pos,panel?"canvas-heading":"canvas-text",panel?"":L("Ваш текст","Your text")),panel?100:1600,!panel);
        var caption=panel?CanvasPlainText(DailyValue(pos,"canvas-caption"),300,true):"";
        var alignment=CanvasTextAlignment(pos,panel);
        if(heading.Length>0){
            var text=Label(heading,size,ThemeWidgetInk(pos));text.Name="CanvasHeading";
            text.FontWeight=panel||CanvasFlag(pos,"canvas-bold")?FontWeights.SemiBold:FontWeights.Normal;
            text.TextWrapping=TextWrapping.Wrap;text.TextAlignment=alignment;host.Children.Add(preview?MarkDraftRole(text,"text"):text);
        }
        if(caption.Length>0){
            var text=Label(caption,Math.Max(10,size*.62),ThemeWidgetAccent(pos));text.Name="CanvasCaption";
            text.TextWrapping=TextWrapping.Wrap;text.TextAlignment=alignment;host.Children.Add(preview?MarkDraftRole(text,"accent"):text);
        }
        if(preview&&panel&&host.Children.Count==0)host.MinHeight=65;
        PaintCanvasDecorationText(host,pos);
    }
    void PaintCanvasDecorationText(FrameworkElement root,Placement pos){
        var ink=ThemeWidgetInk(pos);var accent=ThemeWidgetAccent(pos);
        foreach(var text in DraftPreviewNodes(root).OfType<TextBlock>()){
            if(text.Name=="CanvasHeading")text.Foreground=WidgetBrush(pos,"text",ink);
            else if(text.Name=="CanvasCaption")text.Foreground=WidgetBrush(pos,"accent",accent);
        }
    }
    const double PanelGlassRadiusLimit=64;
    static Brush DesktopPanelGlassFill(Brush backdrop,Placement pos){
        var layer=new DrawingGroup();var square=new Rect(0,0,1,1);
        var tint=WidgetColor(pos,"background");
        var shade=tint==null?Color.FromRgb(30,34,37):ColorBrush(tint).Color;
        var dark=Color.FromRgb((byte)(shade.R*.70),(byte)(shade.G*.70),(byte)(shade.B*.70));
        var body=new LinearGradientBrush(WallpaperMix(shade,Colors.White,.10),dark,90);
        var lens=new RadialGradientBrush{
            Center=new Point(.72,.24),GradientOrigin=new Point(.68,.12),RadiusX=.66,RadiusY=.68
        };
        lens.GradientStops.Add(new GradientStop(Color.FromArgb(110,220,229,235),0));
        lens.GradientStops.Add(new GradientStop(Color.FromArgb(36,182,193,201),.60));
        lens.GradientStops.Add(new GradientStop(Colors.Transparent,1));
        var rimGlow=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
        rimGlow.GradientStops.Add(new GradientStop(Color.FromArgb(34,255,255,255),0));
        rimGlow.GradientStops.Add(new GradientStop(Colors.Transparent,.14));
        rimGlow.GradientStops.Add(new GradientStop(Colors.Transparent,.84));
        rimGlow.GradientStops.Add(new GradientStop(Color.FromArgb(30,175,187,198),1));
        using(var dc=layer.Open()){
            dc.DrawRectangle(body,null,square);
            if(backdrop!=null){
                dc.PushOpacity(.78);dc.DrawRectangle(backdrop,null,square);dc.Pop();
            }
            dc.DrawRectangle(lens,null,square);
            dc.DrawRectangle(rimGlow,null,square);
        }
        var brush=new DrawingBrush(layer){Stretch=Stretch.Fill,Opacity=Bound(pos.MaterialOpacity,0,1)};
        if(brush.CanFreeze)brush.Freeze();
        return brush;
    }
    static void ApplyCanvasDecorationFrame(string kind,Border frame,Placement pos,Window window=null,Brush sample=null){
        if(kind!=CanvasPanelId)return;
        if(CanvasFlag(pos,CanvasOutlineFlag)){
            frame.Background=Brushes.Transparent;frame.BorderBrush=WidgetBrush(pos,"border",ColorBrush("#B2C7DCF6"));
            frame.BorderThickness=new Thickness(1);
            frame.CornerRadius=new CornerRadius(Bound(pos.MaterialRadius,0,32));
            return;
        }
        if(pos.Material!="Стекло"||FullyClearBackground(pos))return;
        frame.Background=DesktopPanelGlassFill(sample??GlassWallpaperBrush(pos,window,.84),pos);
        frame.CornerRadius=new CornerRadius(Bound(pos.MaterialRadius,0,PanelGlassRadiusLimit));
        if(WidgetColor(pos,"border")==null){
            var bevel=new LinearGradientBrush{StartPoint=new Point(.15,0),EndPoint=new Point(.92,1)};
            bevel.GradientStops.Add(new GradientStop(Color.FromArgb(141,236,242,246),0));
            bevel.GradientStops.Add(new GradientStop(Color.FromArgb(54,211,219,224),.27));
            bevel.GradientStops.Add(new GradientStop(Color.FromArgb(39,112,123,136),.61));
            bevel.GradientStops.Add(new GradientStop(Color.FromArgb(116,214,225,230),1));
            bevel.Opacity=.32+.68*Bound(pos.MaterialOpacity,0,1);bevel.Freeze();
            frame.BorderBrush=bevel;frame.BorderThickness=new Thickness(1.3);
        }
    }
    void SaveDesktopPanelGlassProof(string path){
        const int W=1100,H=500;
        var background=new DrawingVisual();
        using(var d=background.RenderOpen()){
            var baseColor=new LinearGradientBrush(ColorBrush("#111518").Color,ColorBrush("#495457").Color,28);
            d.DrawRectangle(baseColor,null,new Rect(0,0,W,H));
            var ribbon=Geometry.Parse("M -60,420 C 160,120 365,155 560,310 C 730,450 930,230 1170,90");
            d.DrawGeometry(null,new Pen(ColorBrush("#304C58"),88),ribbon);
            d.DrawGeometry(null,new Pen(ColorBrush("#779196"),13),ribbon);
            d.DrawGeometry(null,new Pen(ColorBrush("#C5CECA"),3),ribbon);
            for(int i=0;i<34;i++)d.DrawLine(new Pen(ColorBrush(i%3==0?"#67777D":"#3B4D53"),1),new Point(i*33,78),new Point(i*33,H-38));
        }
        var wallpaper=new System.Windows.Media.Imaging.RenderTargetBitmap(W,H,96,96,PixelFormats.Pbgra32);
        wallpaper.Render(background);wallpaper.Freeze();
        var area=new Rect(98,170,904,194);
        var image=new ImageBrush(MakeSoftWallpaper(wallpaper)){
            Viewbox=new Rect(area.X/W,area.Y/H,area.Width/W,area.Height/H),ViewboxUnits=BrushMappingMode.RelativeToBoundingBox,Stretch=Stretch.Fill,Opacity=.84
        };
        var placement=new Placement{Material="Стекло",MaterialOpacity=.88,MaterialRadius=58,Width=area.Width,Height=area.Height};
        var dock=new Border();
        ApplyCanvasDecorationFrame(CanvasPanelId,dock,placement,null,image);
        CheckStudio(dock.Background is DrawingBrush&&dock.BorderBrush is LinearGradientBrush&&dock.CornerRadius.TopLeft==58&&
            PanelBelowIcons(placement)&&CanvasDecorationPassesPointer(CanvasPanelId,placement,1),"Glass dock is rounded, translucent and leaves native icon hit testing enabled");
        var root=new Canvas {Width=W,Height=H,Background=new ImageBrush(wallpaper),ClipToBounds=true};
        dock.Width=area.Width;dock.Height=area.Height;Canvas.SetLeft(dock,area.X);Canvas.SetTop(dock,area.Y);root.Children.Add(dock);
        var label=Label(L("Стеклянная панель","Glass desktop panel"),30,Brushes.White);label.FontWeight=FontWeights.SemiBold;
        Canvas.SetLeft(label,98);Canvas.SetTop(label,63);root.Children.Add(label);
        var hint=Label(L("Размытие обоев  /  Мягкий блик  /  Тонкая кромка","Wallpaper blur  /  Soft highlight  /  Fine edge"),14,ColorBrush("#C5D0D1"));
        Canvas.SetLeft(hint,100);Canvas.SetTop(hint,113);root.Children.Add(hint);
        root.Measure(new Size(W,H));root.Arrange(new Rect(0,0,W,H));root.UpdateLayout();
        var result=new System.Windows.Media.Imaging.RenderTargetBitmap(W,H,96,96,PixelFormats.Pbgra32);
        result.Render(root);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(result));
        using(var target=System.IO.File.Create(path))png.Save(target);
    }
    void CanvasChoice(StackPanel host,Placement pos,string key,string title,string[] ids,string[] labels,int chosen,Action redraw){
        host.Children.Add(StudioTitle(title,13));
        var field=new ComboBox{ItemsSource=labels,SelectedIndex=chosen,Margin=new Thickness(0,4,0,9)};
        System.Windows.Automation.AutomationProperties.SetName(field,title);host.Children.Add(field);
        field.SelectionChanged+=(sender,args)=>{
            if(field.SelectedIndex<0||field.SelectedIndex>=ids.Length)return;
            pos.Extra.Values[key]=ids[field.SelectedIndex];if(redraw!=null)redraw();
        };
    }
    static void ConnectDesktopPanelLayerOptions(CheckBox underIcons,CheckBox pinAbove){
        // The two options use different editor sections. Keep both controls in sync so
        // the size section cannot restore an old topmost flag when the draft is saved.
        if(pinAbove.IsChecked==true)underIcons.IsChecked=false;
        underIcons.Checked+=(s,e)=>{if(pinAbove.IsChecked==true)pinAbove.IsChecked=false;};
        pinAbove.Checked+=(s,e)=>{if(underIcons.IsChecked==true)underIcons.IsChecked=false;};
    }
    void CanvasDecorationOptions(StackPanel host,Placement pos,bool panel,Action redraw){
        if(panel){
            var underIcons=Option(host,L("Под значками Windows","Behind Windows icons"),PanelPrefersIconLayer(pos));
            underIcons.Name="DesktopPanelBehindIcons";

            underIcons.Checked+=delegate{pos.Extra.Flags[CanvasIconsFlag]=true;pos.AlwaysOnTop=false;if(redraw!=null)redraw();};
            underIcons.Unchecked+=delegate{pos.Extra.Flags[CanvasIconsFlag]=false;if(redraw!=null)redraw();};
            host.Children.Add(GuideText(L("Включи и сохрани настройки. Ярлыки и папки можно перетащить поверх панели прямо на рабочем столе Windows. Передвинуть саму панель можно в «Моих виджетах».",
                "Turn this on and save. Drag shortcuts and folders onto the panel on the Windows desktop. Move the panel itself in My widgets."),11,StudioMuted));
            DailyField(host,pos,"canvas-heading",L("Заголовок","Heading"),"", "",100,false,redraw);
            DailyField(host,pos,"canvas-caption",L("Подпись","Caption"),L("Оставь оба поля пустыми для чистой подложки.","Leave both fields empty for a blank panel."),"",300,true,redraw);
            var border=Option(host,L("Только рамка, без заливки","Outline only, no fill"),CanvasFlag(pos,CanvasOutlineFlag));border.Name="DesktopPanelOutlineOnly";
            border.Checked+=delegate{pos.Extra.Flags[CanvasOutlineFlag]=true;if(redraw!=null)redraw();};
            border.Unchecked+=delegate{pos.Extra.Flags[CanvasOutlineFlag]=false;if(redraw!=null)redraw();};
        }else{
            DailyField(host,pos,"canvas-text",L("Текст на рабочем столе","Desktop text"),"",L("Ваш текст","Your text"),1600,true,redraw);
            var bold=Option(host,L("Полужирный","Semibold"),CanvasFlag(pos,"canvas-bold"));bold.Name="DesktopTextBold";
            bold.Checked+=delegate{pos.Extra.Flags["canvas-bold"]=true;if(redraw!=null)redraw();};
            bold.Unchecked+=delegate{pos.Extra.Flags["canvas-bold"]=false;if(redraw!=null)redraw();};
        }
        var align=CanvasTextAlignment(pos,panel);
        CanvasChoice(host,pos,"canvas-align",L("Выравнивание","Text alignment"),new[]{"left","center","right"},
            new[]{L("Слева","Left"),L("По центру","Center"),L("Справа","Right")},
            align==TextAlignment.Center?1:align==TextAlignment.Right?2:0,redraw);
        var vertical=CanvasVerticalAlignment(pos,panel);
        CanvasChoice(host,pos,"canvas-vertical",L("Положение текста","Vertical text position"),new[]{"top","center","bottom"},
            new[]{L("Сверху","Top"),L("По центру","Center"),L("Снизу","Bottom")},
            vertical==VerticalAlignment.Center?1:vertical==VerticalAlignment.Bottom?2:0,redraw);
        var label=StudioTitle(L("Размер текста","Text size")+" · "+CanvasTextSize(pos,panel).ToString("0",UiCulture),13);host.Children.Add(label);
        var slider=new Slider{Name="CanvasTextSize",Minimum=10,Maximum=64,Value=CanvasTextSize(pos,panel),TickFrequency=1,IsSnapToTickEnabled=true,
            Margin=new Thickness(0,4,0,9)};
        System.Windows.Automation.AutomationProperties.SetName(slider,L("Размер текста","Text size"));host.Children.Add(slider);
        slider.ValueChanged+=(sender,args)=>{
            pos.Extra.Numbers["canvas-size"]=slider.Value;
            label.Text=L("Размер текста","Text size")+" · "+slider.Value.ToString("0",UiCulture);
            if(redraw!=null)redraw();
        };
        host.Children.Add(GuideText(L("Когда положение закреплено, клики проходят через виджет. Чтобы снова двигать его, разблокируй в «Моих виджетах».",
            "Lock position to let clicks pass through. Unlock it in My widgets to move it again."),11,StudioMuted));
    }
    const int CanvasMousePassthrough=0x20;
    static int CanvasExtendedStyle(int original,bool locked){
        return locked?original|CanvasMousePassthrough:original&~CanvasMousePassthrough;
    }
    static bool CanvasDecorationPassesPointer(string id,Placement pos,double opacity){
        return pos.Locked||opacity==0||(WidgetKind(id)==CanvasPanelId&&PanelBelowIcons(pos));
    }
    static void RefreshCanvasDecorationPointer(string id,Window window,Placement pos){
        if(!IsCanvasDecoration(id)||IsDesignSelfTest)return;
        var handle=new WindowInteropHelper(window).Handle;if(handle==IntPtr.Zero)return;
        int original=GetWindowLong(handle,-20),updated=CanvasExtendedStyle(original,CanvasDecorationPassesPointer(id,pos,window.Opacity));
        if(updated!=original)SetWindowLong(handle,-20,updated);
    }
    void CheckSlot12CanvasWidgets(){
        var panel=new Placement();
        CheckStudio(PanelBelowIcons(panel)&&CanvasDecorationPassesPointer(CanvasPanelId,panel,1),"Desktop panel defaults under native icons; its fallback cannot intercept Windows icon clicks");
        panel.Extra.Flags[CanvasIconsFlag]=false;
        CheckStudio(!PanelBelowIcons(panel)&&!PanelBelowIcons(panel.Draft())&&!CanvasDecorationPassesPointer(CanvasPanelId,panel,1),"Desktop icon layer can be disabled per panel and survives draft copy");
        panel.Extra.Flags[CanvasIconsFlag]=true;panel.AlwaysOnTop=true;
        CheckStudio(!PanelBelowIcons(panel),"Explicit topmost pin overrides icon layer");
        var options=new StackPanel();CanvasDecorationOptions(options,panel,true,null);
        var iconSetting=options.Children.OfType<CheckBox>().Single(check=>check.Name=="DesktopPanelBehindIcons");
        var topSetting=new CheckBox{IsChecked=true};ConnectDesktopPanelLayerOptions(iconSetting,topSetting);
        CheckStudio(iconSetting.IsChecked==false,"Pinned panels open the editor with the effective icon layer off");
        iconSetting.IsChecked=true;
        CheckStudio(topSetting.IsChecked==false&&PanelBelowIcons(json.Deserialize<Placement>(json.Serialize(panel.Draft()))),
            "Turning on the icon layer clears the conflicting pin in the actual editor controls and persisted draft");
        topSetting.IsChecked=true;
        CheckStudio(iconSetting.IsChecked==false&&!PanelPrefersIconLayer(panel),"Selecting Always on top clears the icon layer control");
        panel.AlwaysOnTop=false;
        var sample=Slot12Preview(CanvasPanelId,panel);
        CheckStudio(sample!=null&&!DraftPreviewNodes(sample).OfType<TextBlock>().Any(),"Desktop panel is genuinely empty by default");
        panel.Extra.Values["canvas-heading"]="Pinned shortcuts";panel.Extra.Values["canvas-caption"]="Line one\r\nLine two";
        panel.Extra.Flags[CanvasOutlineFlag]=true;panel.Look.Colors["border"]="#FAB014";
        var frame=(Border)DraftPreview(CanvasPanelId,panel,true,true,true);
        CheckStudio(frame.Background==Brushes.Transparent&&frame.BorderThickness.Left==1&&((SolidColorBrush)frame.BorderBrush).Color==(Color)ColorConverter.ConvertFromString("#FAB014")&&
            DraftPreviewNodes(frame).OfType<TextBlock>().Any(x=>x.Text=="Line one\nLine two"),"Desktop panel outline mode stays visible without a fill or discarded captions");
        var text=new Placement();text.Extra.Values["canvas-text"]="ONE\r\nTWO";text.Extra.Values["canvas-align"]="right";text.Extra.Numbers["canvas-size"]=46;
        var live=new StackPanel();BuildCanvasDecoration(live,text,false,false);var saved=(TextBlock)live.Children[0];
        CheckStudio(saved.Text=="ONE\nTWO"&&saved.FontSize==46&&saved.TextAlignment==TextAlignment.Right&&
            json.Deserialize<Placement>(json.Serialize(text)).Extra.Values["canvas-text"]=="ONE\r\nTWO","Desktop text preserves alignment, size and multiline contents");
        CheckStudio(CanvasExtendedStyle(0x80,true)==0xA0&&CanvasExtendedStyle(0xA0,false)==0x80,
            "Canvas lock changes pointer passthrough without losing other window styles");
    }
}

