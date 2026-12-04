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
    void CheckCanvasTextFreePlacement(){
        foreach(var id in new[]{CanvasPanelId,CanvasTextId}){
            var draft=p.Layout[id].Draft();
            draft.Width=342;draft.Height=184;
            draft.Extra.Values["canvas-heading"]="Pinned shortcuts";
            draft.Extra.Values["canvas-caption"]="Two lines\nunder the heading";
            draft.Extra.Values["canvas-text"]="Free text";
            draft.Look.ElementPositions.Clear();
            var view=DraftPreview(id,draft,true,true,true);
            view.Measure(new Size(500,400));view.Arrange(new Rect(view.DesiredSize));view.UpdateLayout();
            var state=InspectorPartSurface(view);
            var first=state.Parts.Single(x=>x.Role==(id==CanvasPanelId?"canvas-heading":"canvas-text"));
            Rect natural;double sx,sy;
            CheckStudio(state.Geometry(first,out natural,out sx,out sy),"Canvas text has a movable layout box");
            var padded=state.Usable();var full=state.Usable(first.Role,true);
            CheckStudio(full.Top==0&&full.Left==0&&padded.Top>full.Top,"Canvas drag includes the area above the former padding");
            draft.Look.ElementPositions[first.Role]=new WidgetPartPosition{X=0,Y=0};
            state.Apply();view.UpdateLayout();state.Apply();
            CheckStudio(Math.Abs(natural.Top+(first.Offset==null?0:first.Offset.Y*sy)-padded.Top)<.05,"Legacy saved position stays padded");
            draft.Look.ElementPositions[first.Role]=WidgetPartDraggedTo(full,natural.Size,new Point(2,-28),7,true);
            if(id==CanvasPanelId)draft.Look.ElementPositions["canvas-caption"]=new WidgetPartPosition{X=1,Y=1,FullFrame=true};
            state.Apply();view.UpdateLayout();state.Apply();
            CheckStudio(Math.Abs(natural.Top+first.Offset.Y*sy)<.05&&Math.Abs(natural.Left+first.Offset.X*sx)<.05,
                "Dragging above the label reaches the top left: "+id+" bounds="+natural+" offset="+first.Offset.X+","+first.Offset.Y+" target="+draft.Look.ElementPositions[first.Role].X+","+draft.Look.ElementPositions[first.Role].Y+" scale="+sx+","+sy);
            var near=WidgetPartDraggedTo(full,natural.Size,new Point(3,3),0,true);
            CheckStudio(near.X>0&&near.Y>0,"Free dragging without snapping does not skip near-edge pixels");
            var saved=json.Deserialize<Placement>(json.Serialize(draft.Draft())).Draft();
            CheckStudio(saved.Look.ElementPositions[first.Role].FullFrame,"Full-frame positioning survives saving and reopening");
            if(id==CanvasPanelId){
                var second=state.Parts.Single(x=>x.Role=="canvas-caption");
                CheckStudio(state.Geometry(second,out natural,out sx,out sy)&&
                    Math.Abs(natural.Bottom+second.Offset.Y*sy-full.Bottom)<.05,
                    "The subtitle can stay at the bottom while the heading moves to the top");
                var wrapped=HighlightDraftPreview(view,first.Role);
                wrapped.Measure(new Size(900,760));wrapped.Arrange(new Rect(wrapped.DesiredSize));wrapped.UpdateLayout();
                CheckStudio(state.Geometry(first,out natural,out sx,out sy),"Header still has geometry in expanded editor");
                var moved=WidgetPartDraggedTo(state.Usable(first.Role,true),natural.Size,new Point(70,-48),7,true,true);
                draft.Look.ElementPositions[first.Role]=moved;
                state.Apply();wrapped.UpdateLayout();state.Apply();
                var actual=first.Node.TransformToVisual(view).TransformBounds(new Rect(first.Node.RenderSize));
                CheckStudio(moved.OutsideY==-48&&actual.Top< -45&&!view.ClipToBounds&&HasOutsidePanelCaption(draft),
                    "The actual heading visual moves above the visible frame");
                var hit=WidgetPartAt(state,new Point(85,actual.Top+actual.Height*.5));
                CheckStudio(ReferenceEquals(hit,first)&&first.Node.TranslatePoint(new Point(0,0),wrapped).Y>0,
                    "The text above the panel is still inside the editor and can be dragged again");
                var restored=json.Deserialize<Placement>(json.Serialize(draft.Draft())).Draft();
                CheckStudio(restored.Look.ElementPositions[first.Role].OutsideY==-48&&restored.Look.ElementPositions["canvas-caption"].OutsideY==0,
                    "Outside offsets are persisted independently in both placement and preset copies");
            }
        }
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
    static string CanvasLabelRole(TextBlock text,bool panel){
        return text.Name=="CanvasCaption"?"canvas-caption":panel?"canvas-heading":"canvas-text";
    }
    static double CanvasLabelNumber(Placement pos,string key,double fallback,double min,double max){
        double number;
        return pos.Extra!=null&&pos.Extra.Numbers!=null&&pos.Extra.Numbers.TryGetValue(key,out number)&&
            !Double.IsNaN(number)&&!Double.IsInfinity(number)?Bound(number,min,max):fallback;
    }
    static FontWeight CanvasPanelWeight(Placement pos,string key){
        switch(DailyValue(pos,key+"-weight",key=="canvas-heading"?"semibold":"normal")){
            case "light":return FontWeights.Light;
            case "medium":return FontWeights.Medium;
            case "semibold":return FontWeights.SemiBold;
            case "bold":return FontWeights.Bold;
            case "heavy":return FontWeights.Black;
            default:return FontWeights.Normal;
        }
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
            text.TextWrapping=TextWrapping.Wrap;text.TextAlignment=alignment;host.Children.Add(MarkDraftRole(text,panel?"canvas-heading text":"canvas-text text"));
        }
        if(caption.Length>0){
            var text=Label(caption,Math.Max(10,size*.62),ThemeWidgetAccent(pos));text.Name="CanvasCaption";
            text.TextWrapping=TextWrapping.Wrap;text.TextAlignment=alignment;host.Children.Add(MarkDraftRole(text,"canvas-caption accent"));
        }
        if(preview&&panel&&host.Children.Count==0)host.MinHeight=65;
        PaintCanvasDecorationText(host,pos);
    }
    void PaintCanvasDecorationText(FrameworkElement root,Placement pos){
        var ink=ThemeWidgetInk(pos);var accent=ThemeWidgetAccent(pos);
        bool panel=DraftPreviewNodes(root).Any(element=>element.Name=="DesktopPanelContents");
        foreach(var text in DraftPreviewNodes(root).OfType<TextBlock>()){
            if(text.Name!="CanvasHeading"&&text.Name!="CanvasCaption")continue;
            bool heading=text.Name=="CanvasHeading";
            string role=CanvasLabelRole(text,panel);
            Brush fallback=heading?WidgetBrush(pos,"text",ink):WidgetBrush(pos,"accent",accent);
            string configured=WidgetColor(pos,role);
            text.Foreground=configured==null?fallback:ColorBrush(configured);
            text.FontFamily=WidgetElementFont(pos,role,WidgetTheme(pos)=="Pixel Arcade"?"Consolas":"Segoe UI");
            if(panel){
                var size=CanvasTextSize(pos,true);
                text.FontSize=CanvasLabelNumber(pos,role+"-size",heading?size:Math.Max(10,size*.62),8,96);
                text.FontWeight=CanvasPanelWeight(pos,role);
                text.Opacity=CanvasLabelNumber(pos,role+"-opacity",100,0,100)/100;
            }
        }
    }
    const double PanelGlassRadiusLimit=64;
    const string PanelCleanGlassFlag="canvas-clean-glass",PanelGlassBlurKey="canvas-glass-blur";
    static int PanelGlassBlurPercent(Placement pos){
        double raw;
        if(pos.Extra==null||pos.Extra.Numbers==null||!pos.Extra.Numbers.TryGetValue(PanelGlassBlurKey,out raw)||
            Double.IsNaN(raw)||Double.IsInfinity(raw))return 20;
        return (int)Math.Round(Bound(raw,0,100)/10)*10;
    }
    static bool UsesDesktopPanelGlass(string id,Placement pos){
        return WidgetKind(id)==CanvasPanelId&&pos.Material=="Стекло"&&!FullyClearBackground(pos)&&!CanvasFlag(pos,CanvasOutlineFlag);
    }
    static Brush DesktopPanelGlassFill(Brush backdrop,Placement pos,bool clean){
        var layer=new DrawingGroup();var square=new Rect(0,0,1,1);
        using(var dc=layer.Open()){
            dc.DrawRectangle(backdrop??FrozenTone(NeutralAdaptive),null,square);
            // The wallpaper supplies all spatial lighting. Frosted mode adds only a uniform tint.
            if(!clean){
                var tint=WidgetColor(pos,"background");
                var shade=tint==null?Color.FromRgb(17,21,28):ColorBrush(tint).Color;
                dc.DrawRectangle(FrozenTone(Color.FromArgb(29,shade.R,shade.G,shade.B)),null,square);
            }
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
        if(!UsesDesktopPanelGlass(kind,pos))return;
        bool clean=CanvasFlag(pos,PanelCleanGlassFlag);
        var backdrop=sample??(window==null?DesktopPanelGlassPreview(PanelGlassBlurPercent(pos)/10):DesktopPanelBackdrop(pos,window).Fill);
        frame.Background=DesktopPanelGlassFill(backdrop,pos,clean);
        frame.CornerRadius=new CornerRadius(Bound(pos.MaterialRadius,0,PanelGlassRadiusLimit));
        if(clean){
            frame.BorderBrush=Brushes.Transparent;frame.BorderThickness=new Thickness(0);
        }else if(WidgetColor(pos,"border")==null){
            Color local=sample!=null||window==null?Color.FromRgb(105,119,135):DesktopPanelBackdrop(pos,window).Tone;
            Color edge=WallpaperMix(local,Colors.White,.29);
            frame.BorderBrush=FrozenTone(Color.FromArgb(115,edge.R,edge.G,edge.B));frame.BorderThickness=new Thickness(1);
        }
    }
    void SaveDesktopPanelGlassProof(string path){
        const int W=1100,H=600;
        var background=new DrawingVisual();
        using(var d=background.RenderOpen()){
            var baseColor=new LinearGradientBrush(ColorBrush("#111518").Color,ColorBrush("#495457").Color,28);
            d.DrawRectangle(baseColor,null,new Rect(0,0,W,H));
            var ribbon=Geometry.Parse("M -60,420 C 160,120 365,155 560,310 C 730,450 930,230 1170,90");
            d.DrawGeometry(null,new Pen(ColorBrush("#304C58"),88),ribbon);
            d.DrawGeometry(null,new Pen(ColorBrush("#779196"),13),ribbon);
            d.DrawGeometry(null,new Pen(ColorBrush("#C5CECA"),3),ribbon);
            var lowerRibbon=Geometry.Parse("M -60,545 C 190,535 305,365 556,433 C 735,481 912,630 1170,430");
            d.DrawGeometry(null,new Pen(ColorBrush("#55455C"),67),lowerRibbon);
            d.DrawGeometry(null,new Pen(ColorBrush("#AB8789"),7),lowerRibbon);
            for(int i=0;i<34;i++)d.DrawLine(new Pen(ColorBrush(i%3==0?"#67777D":"#3B4D53"),1),new Point(i*33,78),new Point(i*33,H-38));
        }
        var wallpaper=new System.Windows.Media.Imaging.RenderTargetBitmap(W,H,96,96,PixelFormats.Pbgra32);
        wallpaper.Render(background);wallpaper.Freeze();
        var area=new Rect(98,170,904,148);
        var testSource=new AdaptiveImage(wallpaper,W,H);
        var scene=new Rect(0,0,W,H);
        var upper=CreatePanelGlassBackdrop(testSource,scene,area,2,NeutralAdaptive);var image=upper.Item1;
        var second=new Rect(98,397,904,148);
        var lower=CreatePanelGlassBackdrop(testSource,scene,second,2,NeutralAdaptive);var secondImage=lower.Item1;
        CheckStudio(upper.Item2!=lower.Item2,"Panel glass follows the area under the panel");
        var placement=new Placement{Material="Стекло",MaterialOpacity=.88,MaterialRadius=58,Width=area.Width,Height=area.Height};
        CheckStudio(PanelGlassBlurPercent(placement)==20,"Glass blur has a backward-compatible default");
        var sharp=CreatePanelGlassBackdrop(testSource,scene,area,2,NeutralAdaptive,0).Item1;
        CheckStudio(sharp==Brushes.Transparent,"Zero glass blur leaves the original wallpaper unblurred");
        var heavy=(ImageBrush)CreatePanelGlassBackdrop(testSource,scene,area,2,NeutralAdaptive,10).Item1;
        var soft=(ImageBrush)image;
        var heavyBitmap=(System.Windows.Media.Imaging.BitmapSource)heavy.ImageSource;
        var softBitmap=(System.Windows.Media.Imaging.BitmapSource)soft.ImageSource;
        var heavyBytes=new byte[heavyBitmap.PixelWidth*heavyBitmap.PixelHeight*4];var softBytes=new byte[heavyBytes.Length];
        heavyBitmap.CopyPixels(heavyBytes,heavyBitmap.PixelWidth*4,0);softBitmap.CopyPixels(softBytes,softBitmap.PixelWidth*4,0);
        CheckStudio(!heavyBytes.SequenceEqual(softBytes),"Glass blur strength changes the rendered wallpaper texture");
        placement.Extra.Numbers[PanelGlassBlurKey]=100;
        CheckStudio(PanelGlassBlurPercent(json.Deserialize<Placement>(json.Serialize(placement)))==100,"Glass blur persists in the profile");
        placement.Extra.Numbers.Remove(PanelGlassBlurKey);
        var dock=new Border();
        ApplyCanvasDecorationFrame(CanvasPanelId,dock,placement,null,image);
        CheckStudio(dock.Background is DrawingBrush&&dock.BorderBrush is SolidColorBrush&&dock.CornerRadius.TopLeft==58&&
            PanelBelowIcons(placement)&&CanvasDecorationPassesPointer(CanvasPanelId,placement,1),"Glass dock is rounded, translucent and leaves native icon hit testing enabled");
        var root=new Canvas {Width=W,Height=H,Background=new ImageBrush(wallpaper),ClipToBounds=true};
        dock.Width=area.Width;dock.Height=area.Height;Canvas.SetLeft(dock,area.X);Canvas.SetTop(dock,area.Y);root.Children.Add(dock);
        var plain=new Border{Width=second.Width,Height=second.Height,BorderBrush=Brushes.White,BorderThickness=new Thickness(3)};
        placement.Look.Colors["border"]="#FFFFFF";placement.Extra.Flags[PanelCleanGlassFlag]=true;
        ApplyCanvasDecorationFrame(CanvasPanelId,plain,placement,null,secondImage);
        CheckStudio(plain.BorderThickness.Left==0&&plain.BorderBrush==Brushes.Transparent&&
            ((DrawingGroup)((DrawingBrush)plain.Background).Drawing).Children.Count==1,
            "Clean panel glass keeps just wallpaper blur and suppresses even custom outlines");
        Canvas.SetLeft(plain,second.X);Canvas.SetTop(plain,second.Y);root.Children.Add(plain);
        var plainLabel=Label(L("Чистое стекло","Clean glass"),20,Brushes.White);
        Canvas.SetLeft(plainLabel,98);Canvas.SetTop(plainLabel,359);root.Children.Add(plainLabel);
        var label=Label(L("Стеклянная панель","Glass desktop panel"),30,Brushes.White);label.FontWeight=FontWeights.SemiBold;
        Canvas.SetLeft(label,98);Canvas.SetTop(label,63);root.Children.Add(label);
        var hint=Label(L("Свет от обоев, без нарисованного блика","Wallpaper lighting, no painted highlight"),14,ColorBrush("#C5D0D1"));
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
    void CanvasPanelTypography(StackPanel host,Placement pos,string role,string title,Action redraw){
        string suffix=role=="canvas-heading"?"Heading":"Caption";
        Action changed=()=>{if(redraw!=null)redraw();};
        var options=new StackPanel{Margin=new Thickness(9,3,4,4)};
        var section=new Expander{Name="DesktopPanel"+suffix+"Style",Header=title,Content=options,Margin=new Thickness(0,4,0,6)};
        host.Children.Add(section);
        var inherited=L("Шрифт виджета","Widget font");
        string saved=WidgetElementFontName(pos,role);
        var choices=new[]{inherited}.Concat(installedWidgetFonts.Value).Concat(String.IsNullOrEmpty(saved)?new string[0]:new[]{saved})
            .Distinct(StringComparer.CurrentCultureIgnoreCase).ToArray();
        options.Children.Add(StudioTitle(L("Шрифт","Font"),13));
        var fonts=new ComboBox{Name="DesktopPanel"+suffix+"Font",ItemsSource=choices,SelectedItem=saved??inherited,ItemTemplate=fontChoice,
            IsTextSearchEnabled=true,IsEditable=true,MaxDropDownHeight=210,Margin=new Thickness(0,3,0,8)};
        options.Children.Add(fonts);
        System.Windows.Automation.AutomationProperties.SetName(fonts,title+" · "+L("Шрифт","Font"));
        fonts.SelectionChanged+=(sender,args)=>{
            if(fonts.SelectedItem==null) return;
            if(fonts.SelectedIndex==0)pos.Look.ElementFonts.Remove(role);
            else pos.Look.ElementFonts[role]=(string)fonts.SelectedItem;
            changed();
        };
        var weights=new[]{"light","normal","medium","semibold","bold","heavy"};
        CanvasChoice(options,pos,role+"-weight",L("Толщина шрифта","Font weight"),weights,
            new[]{L("Тонкий","Light"),L("Обычный","Regular"),L("Средний","Medium"),L("Полужирный","Semibold"),L("Жирный","Bold"),L("Очень жирный","Black")},
            Math.Max(0,Array.IndexOf(weights,DailyValue(pos,role+"-weight",suffix=="Heading"?"semibold":"normal"))),changed);
        var size=CanvasTextSize(pos,true);
        AddLyricRange(options,"DesktopPanel"+suffix+"Size",L("Размер","Size"),8,96,1,
            CanvasLabelNumber(pos,role+"-size",suffix=="Heading"?size:Math.Max(10,size*.62),8,96),
            x=>pos.Extra.Numbers[role+"-size"]=x,x=>x.ToString("0",UiCulture),changed);
        AddLyricRange(options,"DesktopPanel"+suffix+"Opacity",L("Непрозрачность текста","Text opacity"),0,100,1,
            CanvasLabelNumber(pos,role+"-opacity",100,0,100),x=>pos.Extra.Numbers[role+"-opacity"]=x,x=>x.ToString("0",UiCulture)+"%",changed);
        options.Children.Add(StudioTitle(L("Цвет текста","Text color"),13));
        var colorRow=new DockPanel{Margin=new Thickness(0,3,0,5)};
        var hex=new TextBox{Name="DesktopPanel"+suffix+"Color",Text=WidgetColor(pos,role)??"",
            ToolTip=L("HEX или RGB. Оставь пустым, чтобы взять цвет виджета.","HEX or RGB. Leave blank to use the widget's color.")};
        System.Windows.Automation.AutomationProperties.SetName(hex,title+" · "+L("Цвет","Color"));
        colorRow.Children.Add(hex);options.Children.Add(colorRow);
        var swatch=AddStudioColorSwatch(colorRow,hex,hex.Name+"Swatch");
        Action refresh=()=>{
            var color=WidgetColor(pos,role);
            swatch.Background=color==null?(suffix=="Heading"?WidgetBrush(pos,"text",ThemeWidgetInk(pos)):
                WidgetBrush(pos,"accent",ThemeWidgetAccent(pos))):ColorBrush(color);
        };
        refresh();
        hex.TextChanged+=(sender,args)=>{
            string value=NormalizeColorInput(hex.Text);
            if(value!=null)pos.Look.Colors[role]=value;
            else if(String.IsNullOrWhiteSpace(hex.Text))pos.Look.Colors.Remove(role);
            else return;
            refresh();changed();
        };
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
            CanvasPanelTypography(host,pos,"canvas-heading",L("Оформление заголовка","Heading style"),redraw);
            CanvasPanelTypography(host,pos,"canvas-caption",L("Оформление подписи","Caption style"),redraw);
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
        if(panel)return;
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
        panel.Look.ElementFonts["canvas-heading"]="Georgia";panel.Look.Colors["canvas-heading"]="#FECC92";
        panel.Extra.Values["canvas-heading-weight"]="heavy";panel.Extra.Numbers["canvas-heading-opacity"]=82;panel.Extra.Numbers["canvas-caption-size"]=15;
        var panelDraft=json.Deserialize<Placement>(json.Serialize(panel.Draft()));
        var styled=DraftPreview(CanvasPanelId,panelDraft,true,true,true);
        var labels=DraftPreviewNodes(styled).OfType<TextBlock>();
        var title=labels.Single(x=>x.Name=="CanvasHeading");var subtitle=labels.Single(x=>x.Name=="CanvasCaption");
        CheckStudio(title.FontFamily.Source=="Georgia"&&title.FontWeight==FontWeights.Black&&title.Opacity==.82&&
            ((SolidColorBrush)title.Foreground).Color==ColorBrush("#FECC92").Color&&subtitle.Opacity==1&&subtitle.FontSize==15,
            "Desktop panel heading and caption styling remain independent and survive saving");
        var text=new Placement();text.Extra.Values["canvas-text"]="ONE\r\nTWO";text.Extra.Values["canvas-align"]="right";text.Extra.Numbers["canvas-size"]=46;
        var live=new StackPanel();BuildCanvasDecoration(live,text,false,false);var saved=(TextBlock)live.Children[0];
        CheckStudio(saved.Text=="ONE\nTWO"&&saved.FontSize==46&&saved.TextAlignment==TextAlignment.Right&&
            json.Deserialize<Placement>(json.Serialize(text)).Extra.Values["canvas-text"]=="ONE\r\nTWO","Desktop text preserves alignment, size and multiline contents");
        CheckStudio(CanvasExtendedStyle(0x80,true)==0xA0&&CanvasExtendedStyle(0xA0,false)==0x80,
            "Canvas lock changes pointer passthrough without losing other window styles");
    }
}

