using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public sealed class SavedWidgetStyle {
    public string Id,Name,Kind;
    public Placement Appearance;
    public StudioBlock[] Layers;
}

public partial class Desk {
    static readonly HashSet<string> replicableWidgets=new HashSet<string>(
        new[]{"music","media","clock","textnote","weather","calendar","custom","sketchnote","pulse","launcher","network","tasks","battery","markets"},StringComparer.Ordinal);
    const int MaxWidgetCopies=10;
    static string WidgetKind(string id){
        if(String.IsNullOrEmpty(id))return id??"";
        var separator=id.IndexOf('~');Guid key;
        return separator>0&&Guid.TryParseExact(id.Substring(separator+1),"N",out key)&&
            (replicableWidgets.Contains(id.Substring(0,separator))||Slot12ValidId(id.Substring(0,separator)))?id.Substring(0,separator):id;
    }
    static bool IsWidgetCopy(string id){return !String.Equals(id,WidgetKind(id),StringComparison.Ordinal);}
    IEnumerable<string> WidgetInstances(string kind){
        var use=WidgetKind(kind);
        return p.Layout.Keys.Where(id=>WidgetKind(id)==use&&p.Layout[id]!=null);
    }
    bool WidgetKindOnDesktop(string kind){return WidgetInstances(kind).Any(id=>tiles.ContainsKey(id)&&p.Layout[id].Visible);}
    bool CanAddWidgetCopy(string id){return !RetiredLibraryWidget(id)&&(replicableWidgets.Contains(id)||Slot12Descriptor(id)!=null)&&WidgetInstances(id).Count()<=MaxWidgetCopies;}
    static bool IsDynamicWidget(string id){
        if(IsWidgetCopy(id)||id=="media-legacy")return true;
        int split=id.IndexOf('-');Guid key;
        return split>0&&Guid.TryParseExact(id.Substring(split+1),"N",out key)&&
            (id.StartsWith("note-",StringComparison.Ordinal)||id.StartsWith("block-",StringComparison.Ordinal)||id.StartsWith("media-",StringComparison.Ordinal));
    }
    int WidgetCopyNumber(string id){
        if(!IsWidgetCopy(id))return 1;
        Placement pos;
        if(p.Layout.TryGetValue(id,out pos)&&pos!=null&&pos.CopyOrdinal>=2&&pos.CopyOrdinal<=MaxWidgetCopies+1)return pos.CopyOrdinal;
        return 2+Array.IndexOf(WidgetInstances(WidgetKind(id)).Where(IsWidgetCopy).OrderBy(x=>x,StringComparer.Ordinal).ToArray(),id);
    }
    string CopyWidget(string baseId){
        var kind=WidgetKind(baseId);
        if(!CanAddWidgetCopy(kind))return null;
        Placement original;if(!p.Layout.TryGetValue(baseId,out original)||original==null)return null;
        string[] old;StudioBlock[] blocks;
        p.Blocks.TryGetValue(baseId,out old);p.StudioBlocks.TryGetValue(baseId,out blocks);
        var copy=original.Draft();
        if(kind=="calendar"){
            copy.CopyCalendarGrid=WidgetCalendarGrid(baseId,original);
            copy.CopyCalendarMonday=WidgetCalendarMonday(baseId,original);
            copy.CopyCalendarWeekends=WidgetCalendarWeekends(baseId,original);
        }
        return CreateWidgetReplica(kind,copy,old,blocks,null);
    }
    string CreateWidgetReplica(string kind,Placement copy,string[] legacy,StudioBlock[] blocks,string title){
        if(!CanAddWidgetCopy(kind)||copy==null)return null;
        string id=kind+"~"+Guid.NewGuid().ToString("N");
        int copyNumber=Enumerable.Range(2,MaxWidgetCopies).First(x=>!WidgetInstances(kind).Any(key=>WidgetCopyNumber(key)==x));
        copy.Visible=true;copy.Locked=false;copy.AlwaysOnTop=false;
        var size=StudioStartingSize(kind);
        if(copy.Width>0)size.Width=copy.Width;if(copy.Height>0)size.Height=copy.Height;
        var bounds=RealLayoutBounds();
        var point=LimitTilePosition(bounds,size,new Point(copy.X+24,copy.Y+24));
        if(Math.Abs(point.X-copy.X)<8&&Math.Abs(point.Y-copy.Y)<8)
            point=LimitTilePosition(bounds,size,new Point(copy.X-24,copy.Y-24));
        copy.X=point.X;copy.Y=point.Y;
        copy.CopyOrdinal=copyNumber;p.Layout[id]=copy;
        if(legacy!=null)p.Blocks[id]=legacy.ToArray();
        if(blocks!=null)p.StudioBlocks[id]=blocks.Where(b=>b!=null).Select(b=>b.Copy()).ToArray();
        if(!String.IsNullOrEmpty(title))p.Titles[id]=title;
        ReconcileWidgetInstances();ApplyTheme();
        if(!IsDesignSelfTest&&!WidgetsSuppressed&&!TileHiddenByMusicIdle(id,copy))tiles[id].Show();
        Save();Tick();Filter();UpdatePlayer();if(refreshPlacementPage!=null)refreshPlacementPage();
        return id;
    }
    const int WidgetStyleLimit=36;
    string WidgetPresetSourceKind(string id){
        string kind=WidgetKind(id);
        if(IsBuilder(id))kind="custom";
        else if(IsMedia(id))kind="media";
        else if(IsNote(id)&&kind!="sketchnote")kind="textnote";
        return !RetiredLibraryWidget(kind)&&(replicableWidgets.Contains(kind)||Slot12Descriptor(kind)!=null)?kind:null;
    }
    static string WidgetPresetName(string text){
        return new String((text??"").Where(c=>!Char.IsControl(c)).Take(48).ToArray()).Trim();
    }
    List<SavedWidgetStyle> WidgetStylePresets(){
        if(p.SavedWidgetStyles==null)p.SavedWidgetStyles=new List<SavedWidgetStyle>();
        return p.SavedWidgetStyles;
    }
    Placement WidgetPresetAppearance(Placement source){
        var look=(source.Look??new WidgetLook()).Copy();
        look.CalendarEvents.Clear();look.CalendarHolidays.Clear();
        var copy=new Placement{Look=look,Material=source.Material,MaterialOpacity=source.MaterialOpacity,MaterialRadius=source.MaterialRadius,
            Theme=WidgetTheme(source),Scale=source.Scale,Fit=source.Fit,Ratio=source.Ratio,Width=source.Width,Height=source.Height,
            Art=source.Art,Title=source.Title,Artist=source.Artist,Player=source.Player,Time=source.Time,Controls=source.Controls,Volume=source.Volume,
            TrackBar=source.TrackBar,StudioMusicArt=source.StudioMusicArt,StudioMusicGlow=source.StudioMusicGlow,
            StudioMusicLight=source.StudioMusicLight,StudioLyrics=source.StudioLyrics,Pulse=(source.Pulse??new PulseOptions()).Copy(),
            CopyCalendarGrid=source.CopyCalendarGrid,CopyCalendarMonday=source.CopyCalendarMonday,CopyCalendarWeekends=source.CopyCalendarWeekends};
        if(CanvasFlag(source,CanvasOutlineFlag)||CanvasFlag(source,PanelCleanGlassFlag)||PanelGlassBlurPercent(source)!=20)
            CopyReadyPanelSurface(source,copy);
        CopyMusicInactiveBehavior(source,copy);if(source.Tasks!=null){copy.Tasks.ShowCompleted=source.Tasks.ShowCompleted;copy.Tasks.ShowProgress=source.Tasks.ShowProgress;}
        if(source.Markets!=null){copy.Markets.Columns=source.Markets.Columns;copy.Markets.ShowUpdated=source.Markets.ShowUpdated;copy.Markets.ShowUsd=source.Markets.ShowUsd;}
        return copy;
    }
    // Ready styles deliberately copy visual fields, not complete widget templates.
    // Saved presets can also contain content, visibility rules, sizes and positions.
    static void CopyReadyWidgetStyle(string kind,Placement style,Placement draft){
        if(style==null||draft==null)return;
        var source=(style.Look??new WidgetLook()).Copy();
        if(draft.Look==null)draft.Look=new WidgetLook();
        draft.Theme=style.Theme;
        draft.Material=MaterialValues.Contains(style.Material)?style.Material:"Тема";
        draft.MaterialOpacity=Double.IsNaN(style.MaterialOpacity)||Double.IsInfinity(style.MaterialOpacity)?1:Bound(style.MaterialOpacity,0,1);
        draft.MaterialRadius=Double.IsNaN(style.MaterialRadius)||Double.IsInfinity(style.MaterialRadius)?16:
            Bound(style.MaterialRadius,0,kind==CanvasPanelId?PanelGlassRadiusLimit:32);
        draft.FollowsLibrarySurface=false;
        draft.Look.Font=source.Font;
        draft.Look.ElementFonts=new Dictionary<string,string>(source.ElementFonts);
        draft.Look.Colors=source.Colors.Where(pair=>ValidAccent(pair.Value)).ToDictionary(pair=>pair.Key,pair=>pair.Value);
        if(kind==CanvasPanelId){
            CopyReadyPanelSurface(style,draft);
            if(draft.Material!="Стекло")draft.Extra.Flags[PanelCleanGlassFlag]=false;
        }
    }
    static void CopyReadyPanelSurface(Placement source,Placement target){
        if(target.Extra==null)target.Extra=new Slot12Options();
        target.Extra.Flags[CanvasOutlineFlag]=CanvasFlag(source,CanvasOutlineFlag);
        target.Extra.Flags[PanelCleanGlassFlag]=CanvasFlag(source,PanelCleanGlassFlag)&&!CanvasFlag(source,CanvasOutlineFlag);
        target.Extra.Numbers[PanelGlassBlurKey]=PanelGlassBlurPercent(source);
    }
    StackPanel ReadyWidgetStyles(string id,Action<Placement> apply){
        var section=new StackPanel{Name="WidgetReadyStyles",Tag="widget-ready-styles"};
        var hint=GuideText(L("Выберите стиль. Он сразу появится в предпросмотре. Размер, расположение и содержимое не меняются.",
            "Choose a style to preview it. Size, position and content stay unchanged."),12,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;section.Children.Add(hint);
        var selected=GuideText("",11,StudioMint);
        selected.TextWrapping=TextWrapping.Wrap;selected.Margin=new Thickness(0,5,0,4);section.Children.Add(selected);
        string kind=WidgetKind(id),presetKind=WidgetPresetSourceKind(id);
        var choices=new List<Button>();
        Action<string,string,Placement> add=(key,name,style)=>{
            Button button=null;
            button=StudioButton(name,()=>{
                apply(style);
                selected.Text=L("В предпросмотре: ","In preview: ")+name;
                foreach(var option in choices){
                    bool on=ReferenceEquals(option,button);
                    option.Background=on?StudioSelected:StudioPanel;
                    System.Windows.Automation.AutomationProperties.SetItemStatus(option,on?L("Выбран","Selected"):"");
                }
            });
            button.Name=key;button.Tag=style;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Margin=new Thickness(0,2,0,3);button.Padding=new Thickness(9,7,9,7);
            var row=new DockPanel{LastChildFill=true};
            var sample=new Border{Width=34,Height=20,CornerRadius=new CornerRadius(5),Margin=new Thickness(0,0,8,0),
                BorderBrush=StudioEdge,BorderThickness=new Thickness(1),VerticalAlignment=VerticalAlignment.Center};
            var ink=ColorBrush(WidgetColor(style,"text")??"#ECF4FF");
            string fillHex=WidgetColor(style,"background");
            if(style.Material=="Прозрачный")fillHex=WidgetColor(style,"text")=="#172538"?"#E2EDF7":"#314359";
            sample.Background=fillHex==null?(Brush)new LinearGradientBrush(ColorBrush("#273747").Color,ColorBrush("#546F85").Color,38):ColorBrush(fillHex);
            sample.Child=new TextBlock{Text="Aa",Foreground=ink,FontSize=11,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            DockPanel.SetDock(sample,Dock.Left);row.Children.Add(sample);
            row.Children.Add(new TextBlock{Text=name,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
            button.Content=row;
            System.Windows.Automation.AutomationProperties.SetName(button,name);
            choices.Add(button);section.Children.Add(button);
        };
        Func<string,string,double,double,string,string,string,Placement> make=(material,theme,opacity,radius,fill,ink,accent)=>{
            var style=StarterWidgetStyle("","", "", "",theme,material,radius,0,0,fill,ink,accent,null).Appearance;
            style.MaterialOpacity=opacity;return style;
        };
        section.Children.Add(StudioTitle(L("Для любого виджета","For any widget"),14));
        add("WidgetReadyStyleClearLight",L("Прозрачный · белый текст","Clear · light text"),make("Прозрачный","Glacier",0,15,null,"#F5F8FF","#CEDFF2"));
        add("WidgetReadyStyleClearDark",L("Прозрачный · тёмный текст","Clear · dark text"),make("Прозрачный","Paper",0,15,null,"#172538","#384F6B"));
        add("WidgetReadyStyleDark",L("Графит","Graphite"),make("Сплошной цвет","Midnight",1,16,"#202B39","#EAF0F8","#A8C3DF"));
        add("WidgetReadyStylePaper",L("Светлая бумага","Light paper"),make("Сплошной цвет","Paper",1,16,"#F4F0E7","#262D3B","#4E6382"));
        var glass=make("Стекло","Glacier",.82,22,null,"#F1F7FF","#C4DAF4");
        if(kind==CanvasPanelId){glass.Extra.Flags[PanelCleanGlassFlag]=true;glass.Extra.Numbers[PanelGlassBlurKey]=30;}
        add("WidgetReadyStyleGlass",kind==CanvasPanelId?L("Чистое стекло","Clean glass"):L("Стекло","Glass"),glass);
        add("WidgetReadyStyleWallpaper",L("Под обои","Match wallpaper"),make("Под обои","Glacier",.78,18,null,null,null));
        var tailored=BuiltInWidgetStyles().Where(item=>item.Kind==presetKind).ToArray();
        if(tailored.Length>0){
            section.Children.Add(StudioTitle(L("Для этого виджета","For this widget"),14));
            foreach(var item in tailored)add("WidgetReadyStyleBuiltIn",item.Name,item.Appearance);
        }
        var personal=(p.SavedWidgetStyles??new List<SavedWidgetStyle>()).Where(item=>item!=null&&item.Appearance!=null&&item.Kind==presetKind).Take(WidgetStyleLimit).ToArray();
        if(personal.Length>0){
            section.Children.Add(StudioTitle(L("Мои сохранённые стили","My saved styles"),14));
            foreach(var item in personal)add("WidgetReadyStylePersonal",item.Name,item.Appearance);
        }
        return section;
    }
    void CheckReadyWidgetStyles(Action<string> capture){
        var source=new Placement{Theme="Paper",Material="Сплошной цвет",MaterialOpacity=.9,Width=800,Height=500,
            X=900,Y=700,StudioLyrics=false,StudioAutoLyrics=false,Visible=false,Locked=false,MediaPath="fixture-source"};
        source.Look.Font="Georgia";source.Look.Colors["text"]="#223344";
        source.Look.Parts["caption"]=false;
        var target=new Placement{Theme="Glacier",Material="Прозрачный",X=31,Y=42,Width=280,Height=130,
            StudioLyrics=true,StudioAutoLyrics=true,Visible=true,Locked=true,MediaPath="fixture-retained"};
        target.Extra.Flags[CanvasIconsFlag]=true;target.Look.Parts["caption"]=true;
        CopyReadyWidgetStyle(CanvasPanelId,source,target);
        CheckStudio(target.X==31&&target.Y==42&&target.Width==280&&target.Height==130&&target.Visible&&target.Locked&&
            target.MediaPath=="fixture-retained"&&target.StudioLyrics&&target.StudioAutoLyrics&&target.Look.Parts["caption"]&&
            CanvasFlag(target,CanvasIconsFlag)&&WidgetColor(target,"text")=="#223344"&&target.Look.Font=="Georgia",
            "A ready style applies appearance without changing widget state, dimensions, content or selected elements");
        target.Look.Colors["text"]="#112233";
        CheckStudio(WidgetColor(source,"text")=="#223344","Ready styles do not mutate saved profiles");
        var glassStyle=new Placement{Material="Стекло"};glassStyle.Extra.Flags[PanelCleanGlassFlag]=true;glassStyle.Extra.Numbers[PanelGlassBlurKey]=40;
        var reloadedGlass=WidgetPresetAppearance(glassStyle);
        CheckStudio(CanvasFlag(reloadedGlass,PanelCleanGlassFlag)&&PanelGlassBlurPercent(reloadedGlass)==40,
            "Saved panel styles retain clean glass and blur");

        var oldClock=p.Layout["clock"];string oldMaterial=oldClock.Material;
        var style=new SavedWidgetStyle{Kind="clock",Id="ready-test-fixture",Name="Fixture ready style",Appearance=source};
        WidgetStylePresets().Add(style);
        try{
            EditWidget("clock");
            var workspace=stage.Children[1];
            StudioTestClick(workspace,L("Готовые стили","Ready styles"));
            var available=StudioTestChildren(workspace).OfType<Button>().ToArray();
            CheckStudio(available.Count(item=>item.Name=="WidgetReadyStyleBuiltIn")>=3&&
                available.Count(item=>item.Name=="WidgetReadyStylePersonal")==1,
                "The real clock inspector exposes compatible built-in and personal styles");
            available.Single(item=>item.Name=="WidgetReadyStylePersonal").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(oldClock.Material==oldMaterial,"Choosing a style only updates the draft");
            capture("40-ready-styles");
            StudioTestClick(workspace,L("Оформление","Appearance"));
            var color=StudioTestChildren(workspace).OfType<TextBox>().Single(item=>item.Name=="WidgetBackgroundColorHex");
            var material=StudioTestChildren(workspace).OfType<ComboBox>().Single(item=>ReferenceEquals(item.ItemsSource,MaterialValues));
            CheckStudio(material.SelectedItem.Equals("Сплошной цвет")&&color.Text.Length==0,"Appearance controls synchronize with draft style");
            editor.Close();
            CheckStudio(oldClock.Material==oldMaterial,"Closing the inspector discards the selected draft style");

            var saved=p.Layout["clock"].Draft();var frame=new Rect(saved.X,saved.Y,saved.Width,saved.Height);
            try{
                EditWidget("clock");workspace=stage.Children[1];
                StudioTestClick(workspace,L("Готовые стили","Ready styles"));
                StudioTestChildren(workspace).OfType<Button>().Single(item=>item.Name=="WidgetReadyStyleDark").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                StudioTestChildren(workspace).OfType<Button>().Single(item=>item.Name=="WidgetInspectorSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var applied=p.Layout["clock"];
                CheckStudio(applied.Material=="Сплошной цвет"&&WidgetColor(applied,"background")=="#202B39"&&
                    new Rect(applied.X,applied.Y,applied.Width,applied.Height)==frame,"Inspector Save applies the selected style without shifting or resizing the widget");
                editor.Close();
            }finally{p.Layout["clock"]=saved;ApplyTheme();}

            foreach(string kind in new[]{"music","weather","calendar","media",CanvasPanelId}){
                if(!p.Layout.ContainsKey(kind))continue;
                EditWidget(kind);workspace=stage.Children[1];
                StudioTestClick(workspace,L("Готовые стили","Ready styles"));
                CheckStudio(StudioTestChildren(workspace).OfType<Button>().Any(item=>item.Name=="WidgetReadyStyleGlass"),
                    "Ready styles are reachable for "+kind);
                editor.Close();
            }
        }finally{
            WidgetStylePresets().Remove(style);
            if(editor!=null)editor.Close();
        }
    }
    static StudioBlock WidgetPresetLayer(StudioBlock source){
        var layer=source.Copy();
        string kind=BlockKind(layer.Content??"");
        layer.Content=BuilderKinds.Any(x=>x.Key==kind)?kind:"Текст";
        if(layer.Content=="Текст")layer.Content="Текст:"+L("Текст","Text");
        layer.ShortcutName="";layer.ShortcutTarget="";layer.BatteryFilter="";layer.LayerName="";layer.Group="";
        NormalizeBlock(layer);return layer;
    }
    bool RememberWidgetStyle(string id,string rawName,Placement draft){
        string kind=WidgetPresetSourceKind(id),name=WidgetPresetName(rawName);
        var presets=WidgetStylePresets();
        if(kind==null||name.Length==0||draft==null||presets.Count>=WidgetStyleLimit||
            presets.Any(x=>x!=null&&String.Equals(x.Name,name,StringComparison.CurrentCultureIgnoreCase)))return false;
        var appearance=WidgetPresetAppearance(draft);
        var style=new SavedWidgetStyle{Id=Guid.NewGuid().ToString("N"),Kind=kind,Name=name,Appearance=appearance};
        if(kind=="custom"){
            StudioBlock[] layers;string[] legacy;
            if(!p.StudioBlocks.TryGetValue(id,out layers)||layers==null)
                layers=p.Blocks.TryGetValue(id,out legacy)&&legacy!=null?ConvertBlocks(legacy).ToArray():null;
            if(layers!=null)style.Layers=layers.Where(x=>x!=null).Take(BuilderLayerLimit).Select(WidgetPresetLayer).ToArray();
        }
        presets.Add(style);
        if(SaveProfile()||IsDesignSelfTest)return true;
        presets.Remove(style);return false;
    }
    bool ForgetWidgetStyle(SavedWidgetStyle preset){
        var presets=WidgetStylePresets();int index=presets.IndexOf(preset);
        if(index<0)return false;
        presets.RemoveAt(index);
        if(SaveProfile()||IsDesignSelfTest)return true;
        presets.Insert(index,preset);return false;
    }
    string SpawnWidgetStyle(SavedWidgetStyle preset){
        Placement template;
        if(preset==null||preset.Appearance==null||String.IsNullOrEmpty(preset.Kind)||
            !p.Layout.TryGetValue(preset.Kind,out template)||template==null)return null;
        var copy=WidgetPresetAppearance(preset.Appearance);
        if(preset.Kind=="music"&&preset.Id=="starter-glass"&&!WidgetStylePresets().Contains(preset))
            copy.StudioAutoLyrics=copy.StudioLyrics&&template.StudioAutoLyrics;
        copy.X=template.X;copy.Y=template.Y;
        var layers=preset.Kind=="custom"&&preset.Layers!=null?preset.Layers.Where(x=>x!=null).Take(BuilderLayerLimit).Select(WidgetPresetLayer).ToArray():null;
        return CreateWidgetReplica(preset.Kind,copy,null,layers,WidgetPresetName(preset.Name));
    }
    bool SaveStarterOverride(SavedWidgetStyle preset,Placement edited){
        if(preset==null||edited==null||!BuiltInWidgetStyles().Any(item=>item.Id==preset.Id&&item.Kind==preset.Kind))return false;
        if(p.StarterStyleOverrides==null)p.StarterStyleOverrides=new Dictionary<string,Placement>(StringComparer.Ordinal);
        Placement previous;
        bool had=p.StarterStyleOverrides.TryGetValue(preset.Id,out previous);
        var appearance=WidgetPresetAppearance(edited);
        p.StarterStyleOverrides[preset.Id]=appearance;
        if(SaveProfile()||IsDesignSelfTest){preset.Appearance=appearance;return true;}
        if(had)p.StarterStyleOverrides[preset.Id]=previous;else p.StarterStyleOverrides.Remove(preset.Id);
        return false;
    }
    bool ApplyWidgetPresetEdit(SavedWidgetStyle preset,Placement edited,bool personal){
        if(preset==null||edited==null)return false;
        if(!personal)return SpawnWidgetStyle(new SavedWidgetStyle{Id=preset.Id,Kind=preset.Kind,Name=preset.Name,Appearance=edited,Layers=preset.Layers})!=null;
        if(!WidgetStylePresets().Contains(preset))return false;
        var old=preset.Appearance;preset.Appearance=WidgetPresetAppearance(edited);
        if(SaveProfile()||IsDesignSelfTest)return true;
        preset.Appearance=old;return false;
    }
    Button PresetEditorButton(SavedWidgetStyle preset,Action refresh,bool starter){
        var edit=StudioButton(L("Настроить","Customize"),()=>EditWidget(preset.Kind,preset,refresh));
        edit.Name=starter?"StarterWidgetEdit":"WidgetPresetEdit";edit.Tag=preset.Id;
        edit.ToolTip=L("Настроить оформление до добавления на рабочий стол","Customize before adding to the desktop");return edit;
    }
    SavedWidgetStyle StarterWidgetStyle(string id,string kind,string name,string font,string theme,string material,double radius,
        double width,double height,string background,string ink,string accent,string border){
        var look=new WidgetLook{Font=font};
        foreach(var pair in new[]{new[]{"background",background},new[]{"text",ink},new[]{"accent",accent},new[]{"border",border}})
            if(pair[1]!=null)look.Colors[pair[0]]=pair[1];
        return new SavedWidgetStyle{Id="starter-"+id,Name=name,Kind=kind,Appearance=new Placement{Look=look,Theme=theme,
            Material=material,MaterialRadius=radius,MaterialOpacity=.9,Width=width,Height=height,Scale=1}};
    }
    SavedWidgetStyle[] BuiltInWidgetStyles(){
        const string solid="Сплошной цвет";
        const string clear="Прозрачный";
        var blue=StarterWidgetStyle("blue","clock",L("Синий час","Blue hour"),"Arial Black","Glacier",solid,22,282,150,"#16356A","#EAF4FF","#B3D8FF","#528BEA");
        var white=StarterWidgetStyle("white","clock",L("Белый контур","Chalk"),"Arial Black","Glacier",clear,0,410,158,null,"#FFFFFF","#ECF4FF",null);
        var ink=StarterWidgetStyle("ink","clock",L("Тушь","Ink"),"Arial Black","Paper",clear,0,410,158,null,"#142031","#233F59",null);
        foreach(var clockStyle in new[]{white,ink}){
            var typography=clockStyle.Appearance.Look;
            typography.ClockLayout="weekday-hero";
            typography.ElementFonts["weekday"]="Bahnschrift";
            typography.ElementFonts["date"]="Consolas";typography.ElementFonts["time"]="Consolas";
        }
        var stencil=StarterWidgetStyle("stencil-friday","clock",L("Белый трафарет","White stencil"),"Segoe UI","Glacier",clear,0,480,222,null,"#FFFFFF","#FFFFFF",null);
        stencil.Appearance.Look.ClockLayout="stencil";stencil.Appearance.MaterialOpacity=0;
        var calendarStyle=StarterWidgetStyle("editorial","calendar",L("Красные выходные","Red weekends"),"Georgia","Paper",solid,13,306,318,"#FBF5EA","#302420","#9D352D","#D9B6A7");
        var month=calendarStyle.Appearance;month.CopyCalendarGrid=true;month.CopyCalendarMonday=true;month.CopyCalendarWeekends=true;
        month.Look.CalendarTodayMarker="outline";
        month.Look.Colors["calendar-weekend"]="#B52D3C";month.Look.Colors["calendar-holiday"]="#B52D3C";
        month.Look.Colors["calendar-neighbor"]="#82736B";month.Look.Colors["calendar-today-marker"]="#B52D3C";
        var glass=StarterWidgetStyle("glass","music",L("Стеклянный альбом","Glass album"),"Segoe UI Variable","Glacier","Стекло",23,340,380,null,"#F0F6FF","#9BDBFF","#6A91BD");
        var player=glass.Appearance;player.Look.PlayerLayout="cover";player.Look.MusicCoverRound=18;
        player.StudioLyrics=true;player.Player=false;player.Volume=false;player.Look.WaveOn=false;
        var hud=StarterWidgetStyle("hud","music",L("Музыкальный HUD","Music HUD"),"Consolas","Glacier",clear,0,420,116,null,"#EFF5FF","#BDD6F2",null);
        var terminal=hud.Appearance;terminal.Look.PlayerLayout="compact";terminal.Look.MusicCoverRound=0;terminal.Look.TransportStyle="square";
        terminal.StudioLyrics=false;terminal.StudioMusicGlow=false;terminal.Player=false;terminal.Volume=false;terminal.Look.WaveOn=false;
        var triptych=StarterWidgetStyle("triptych","music",L("Музыкальный триптих","Music triptych"),"Consolas","Glacier",clear,0,640,224,null,"#F5F8FF","#CFDFF3",null);
        var terminalCard=triptych.Appearance;terminalCard.MaterialOpacity=0;
        terminalCard.Look.PlayerLayout="triptych";terminalCard.Look.MusicCoverRound=0;
        terminalCard.StudioLyrics=false;terminalCard.StudioMusicGlow=false;terminalCard.StudioMusicArt=false;
        terminalCard.Controls=false;terminalCard.Player=false;terminalCard.Volume=false;terminalCard.Look.WaveOn=false;
        var choices=new[]{triptych,stencil,white,ink,blue,hud,glass,calendarStyle};
        if(p.StarterStyleOverrides!=null)foreach(var style in choices){
            Placement modified;
            if(p.StarterStyleOverrides.TryGetValue(style.Id,out modified)&&modified!=null)style.Appearance=WidgetPresetAppearance(modified);
        }
        return choices;
    }
    string StarterWidgetType(string kind){
        return kind=="clock"?L("Часы","Clock"):kind=="calendar"?L("Календарь","Calendar"):L("Музыка","Music");
    }
    FrameworkElement StarterWidgetCard(SavedWidgetStyle preset,Action refresh){
        var body=new StackPanel();var style=preset.Appearance;
        var preview=DraftPreview(preset.Kind,style,style.CopyCalendarGrid??true,style.CopyCalendarMonday??true,style.CopyCalendarWeekends??true);preview.ToolTip=null;
        var previewBackdrop=preset.Id=="starter-ink"?new LinearGradientBrush(ColorBrush("#E3EFF6").Color,ColorBrush("#C9D0DE").Color,23):
            new LinearGradientBrush(ColorBrush("#19273B").Color,ColorBrush("#10141E").Color,23);
        var display=new Border{Background=previewBackdrop,CornerRadius=new CornerRadius(10),Height=140,Padding=new Thickness(9),
            Child=new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=preview},ClipToBounds=true};
        body.Children.Add(display);
        var meta=new DockPanel{Margin=new Thickness(0,7,0,0),MinHeight=41};
        var add=StudioButton(L("Добавить","Add"),()=>{if(SpawnWidgetStyle(preset)!=null)refresh();},true);
        add.Name="StarterWidgetAdd";add.IsEnabled=CanAddWidgetCopy(preset.Kind);
        var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,5,0)};
        var title=StudioTitle(preset.Name,15);title.TextWrapping=TextWrapping.Wrap;labels.Children.Add(title);
        labels.Children.Add(GuideText(StarterWidgetType(preset.Kind),11,StudioMuted));meta.Children.Add(labels);body.Children.Add(meta);
        var actions=new WrapPanel{Margin=new Thickness(0,5,0,0)};actions.Children.Add(PresetEditorButton(preset,refresh,true));actions.Children.Add(add);body.Children.Add(actions);
        var card=StudioCard(body,10);card.Width=246;card.Margin=new Thickness(0,0,8,8);return card;
    }
    void ShowSavedWidgetStyles(){
        if(editor!=null)editor.Close();refreshPlacementPage=null;
        var page=new DockPanel{Name="SavedWidgetStylesPage",Margin=new Thickness(25,1,14,12)};
        var header=new DockPanel{Margin=new Thickness(0,0,0,10)};
        DockPanel.SetDock(header,Dock.Top);page.Children.Add(header);
        var back=StudioButton(L("← Библиотека","← Library"),ShowStudioLibrary);DockPanel.SetDock(back,Dock.Right);header.Children.Add(back);
        header.Children.Add(StudioTitle(L("Пресеты виджетов","Widget presets"),31));
        var content=new StackPanel();
        content.Children.Add(StudioTitle(L("Готовые стили","Ready-made styles"),20));
        content.Children.Add(GuideText(L("Настройте стиль, сохраните его в своей галерее или добавьте сразу.",
            "Customize a style, save it in your gallery or add it as is."),13,StudioMuted));
        var catalog=new WrapPanel{Margin=new Thickness(0,12,0,13)};content.Children.Add(catalog);
        content.Children.Add(StudioTitle(L("Мои пресеты","My presets"),20));
        var list=new StackPanel{Margin=new Thickness(0,12,0,0)};content.Children.Add(list);
        var scroll=new ScrollViewer{Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};page.Children.Add(scroll);
        Action refresh=null;refresh=()=>{
            catalog.Children.Clear();foreach(var starter in BuiltInWidgetStyles())catalog.Children.Add(StarterWidgetCard(starter,refresh));
            list.Children.Clear();
            foreach(var item in WidgetStylePresets().Where(x=>x!=null&&x.Appearance!=null&&!String.IsNullOrWhiteSpace(x.Kind)).Take(WidgetStyleLimit)){
                var preset=item;var row=new DockPanel{LastChildFill=true};
                var delete=StudioButton(L("Удалить пресет","Delete preset"),()=>{
                    if(!IsDesignSelfTest&&MessageBox.Show(this,L("Удалить только пресет? Виджеты на столе останутся.","Delete the preset only? Desktop widgets will remain."),
                        L("Удалить пресет","Delete preset"),MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                    ForgetWidgetStyle(preset);refresh();
                });delete.Name="WidgetPresetDelete";DockPanel.SetDock(delete,Dock.Right);row.Children.Add(delete);
                var add=StudioButton(L("Добавить","Add"),()=>{if(SpawnWidgetStyle(preset)!=null)refresh();},true);
                add.Name="WidgetPresetAdd";add.IsEnabled=CanAddWidgetCopy(preset.Kind);
                add.ToolTip=L("Добавить отдельный экземпляр на рабочий стол","Add an independent widget to the desktop");
                DockPanel.SetDock(add,Dock.Right);row.Children.Add(add);
                var edit=PresetEditorButton(preset,refresh,false);DockPanel.SetDock(edit,Dock.Right);row.Children.Add(edit);
                var label=StudioTitle(WidgetPresetName(preset.Name),16);label.VerticalAlignment=VerticalAlignment.Center;label.TextTrimming=TextTrimming.CharacterEllipsis;
                var inks=new StackPanel{Orientation=Orientation.Horizontal};
                foreach(var ink in new[]{WidgetBrush(preset.Appearance,"text",ThemeWidgetInk(preset.Appearance)),WidgetBrush(preset.Appearance,"accent",ThemeWidgetAccent(preset.Appearance))})
                    inks.Children.Add(new Border{Width=12,Height=12,Margin=new Thickness(0,0,5,0),CornerRadius=new CornerRadius(4),Background=ink});
                var titleRow=new DockPanel();DockPanel.SetDock(inks,Dock.Left);titleRow.Children.Add(inks);titleRow.Children.Add(label);row.Children.Add(titleRow);
                var card=StudioCard(row,10);card.Margin=new Thickness(0,0,0,8);list.Children.Add(card);
            }
            if(list.Children.Count==0)list.Children.Add(GuideText(L("Открой настройки виджета и нажми «Сохранить как пресет».",
                "Open a widget’s settings and choose Save as preset."),13,StudioMuted));
        };refresh();SetStudioSection("Библиотека",page);
    }
    void RemoveWidgetCopy(string id){RemoveWidgetCopies(new[]{id});}
    int RemoveWidgetCopies(IEnumerable<string> ids){
        var copies=ids.Where(id=>IsWidgetCopy(id)&&p.Layout.ContainsKey(id)).Distinct(StringComparer.Ordinal).ToArray();
        if(copies.Length==0)return 0;
        foreach(var id in copies){
            if(IsNote(id)&&notes.ContainsKey(id))notes[id].Flush();
            p.Layout.Remove(id);p.Titles.Remove(id);p.Blocks.Remove(id);p.StudioBlocks.Remove(id);
            if(p.FavoriteWidgetIds!=null)p.FavoriteWidgetIds.RemoveAll(x=>x==id);
            foreach(var preset in p.LayoutPresets.Values)if(preset!=null)preset.Remove(id);
        }
        ReconcileWidgetInstances();Save();Tick();Filter();UpdatePlayer();if(refreshPlacementPage!=null)refreshPlacementPage();
        return copies.Length;
    }
    // Called after profile history restoration too. Do not write to storage or remove note files here.
    void ReconcileWidgetInstances(){
        foreach(var id in tiles.Keys.Where(IsDynamicWidget).ToArray()){
            Placement pos;
            if(p.Layout.TryGetValue(id,out pos)&&pos!=null)continue;
            var old=tiles[id];
            if(IsNote(id)&&notes.ContainsKey(id)){notes[id].Flush();notes.Remove(id);}
            old.Close();tiles.Remove(id);slot12Hosts.Remove(id);replicaReadouts.Remove(id);replicaMusic.Remove(id);
            if(covers.ContainsKey(id)){var parent=covers[id].Parent as Panel;if(parent!=null)parent.Children.Remove(covers[id]);covers.Remove(id);}
            blockPanels.Remove(id);desktopCardActions.Remove(id);desktopCardBadges.Remove(id);widgetFavoriteButtons.Remove(id);
            ForgetDesktopWidgetDraft(id);layoutSelection.Remove(id);
        }
        foreach(var id in p.Layout.Keys.Where(IsDynamicWidget).OrderBy(WidgetCopyNumber).ToArray()){
            var pos=p.Layout[id];
            if(pos==null||tiles.ContainsKey(id))continue;
            CreateTile(id,pos);Card(id,DisplayName(id),IconFor(id));
        }
        foreach(var pair in widgetCopyButtons.ToArray()){
            pair.Value.IsEnabled=CanAddWidgetCopy(pair.Key);
            pair.Value.ToolTip=pair.Value.IsEnabled?L("Добавить отдельный экземпляр со своими настройками","Add a separate instance with its own settings"):
                L("Достигнут лимит копий этого виджета","This widget has reached its copy limit");
        }
    }
    bool WidgetCalendarGrid(string id,Placement pos){return IsWidgetCopy(id)?pos.CopyCalendarGrid??p.MonthGrid:p.MonthGrid;}
    bool WidgetCalendarMonday(string id,Placement pos){return IsWidgetCopy(id)?pos.CopyCalendarMonday??p.Monday:p.Monday;}
    bool WidgetCalendarWeekends(string id,Placement pos){return IsWidgetCopy(id)?pos.CopyCalendarWeekends??p.Weekends:p.Weekends;}
    void SaveCalendarGridOptions(string id,Placement pos,bool grid,bool monday,bool weekends){
        if(IsWidgetCopy(id)){
            pos.CopyCalendarGrid=grid;pos.CopyCalendarMonday=monday;pos.CopyCalendarWeekends=weekends;
            Action draw;if(replicaReadouts.TryGetValue(id,out draw))draw();
        }else{p.MonthGrid=grid;p.Monday=monday;p.Weekends=weekends;monthKey="";RenderMonth();}
    }
    readonly Dictionary<string,Button> widgetCopyButtons=new Dictionary<string,Button>();
    readonly Dictionary<string,Action> replicaReadouts=new Dictionary<string,Action>();
    readonly Dictionary<string,ReplicaMusic> replicaMusic=new Dictionary<string,ReplicaMusic>();

    bool BuildReplicaReadout(string id,Window window,StackPanel body,Border frame,Placement pos){
        if(!IsWidgetCopy(id))return false;
        string kind=WidgetKind(id);
        if(kind=="music"){
            var view=new ReplicaMusic(this,window,body,frame,pos);replicaMusic[id]=view;
            view.Apply();return true;
        }
        if(kind=="network"){BuildNetworkHealthWidget(body,pos);return true;}
        if(kind=="pulse"){
            var heading=StudioTitle(L("Пульс ПК","PC pulse"),16);body.Children.Add(MarkWidgetMoveRole(heading,"widget-heading"));
            var rows=new PulseRow[PulseMetricCount];for(int i=0;i<rows.Length;i++)rows[i]=NewPulseRow(body,i);
            replicaReadouts[id]=()=>PaintPulseRows(pos,heading,rows);return true;
        }
        if(kind=="launcher"){
            var flexible=new StackPanel();body.Children.Add(flexible);
            replicaReadouts[id]=()=>FillLauncherWidget(flexible,pos,true);return true;
        }
        if(kind=="tasks"){
            var list=new TaskReplica(this,body,pos);replicaReadouts[id]=list.Paint;return true;
        }
        if(kind=="battery"){
            var content=new StackPanel{Name="BatteryLivePanel"};body.Children.Add(content);
            replicaReadouts[id]=()=>PaintBatteryPanel(content,pos,BatteryReplicaData(pos),false);return true;
        }
        if(kind=="markets"){
            var view=new MarketReplica(this,id,window,body,pos);replicaReadouts[id]=view.Paint;return true;
        }
        if(kind=="clock"){
            body.MinWidth=0;body.ClipToBounds=true;frame.ClipToBounds=true;
            var digits=Metric(body,42);digits.FontWeight=FontWeights.SemiBold;digits.TextAlignment=TextAlignment.Center;
            digits.TextTrimming=TextTrimming.None;digits.Margin=new Thickness(0,1,0,1);
            var side=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,ClipToBounds=true};body.Children.Add(side);
            var day=Metric(side,13);var calendarDate=Metric(side,13);
            Action redraw=()=>{
                ClockLooks(window,pos,digits,day,calendarDate);
            };
            window.SizeChanged+=(sender,args)=>redraw();replicaReadouts[id]=redraw;return true;
        }
        if(kind=="weather"){
            var city=Metric(body,13);var conditions=new DockPanel();body.Children.Add(conditions);
            var glyph=NewWeatherGlyph();DockPanel.SetDock(glyph,Dock.Left);conditions.Children.Add(glyph);
            var temperature=Label("",27,white);temperature.FontWeight=FontWeights.SemiBold;temperature.VerticalAlignment=VerticalAlignment.Center;conditions.Children.Add(temperature);
            var details=new WrapPanel();body.Children.Add(details);
            var updated=Label("",11,white);updated.Margin=new Thickness(0,0,9,0);details.Children.Add(updated);
            var zone=Label("",11,white);details.Children.Add(zone);
            replicaReadouts[id]=()=>{
                var ink=WidgetBrush(pos,"text",ThemeWidgetInk(pos));var accent=ThemeWidgetAccent(pos);
                PaintWeatherGlyph(glyph,pos);
                city.Text=String.IsNullOrEmpty(p.City)?L("Выберите город","Choose a city"):p.City;
                temperature.Text=String.IsNullOrEmpty(p.Forecast)?"— °C":p.Forecast;
                updated.Text=p.Updated==DateTime.MinValue?"":p.Updated.ToLocalTime().ToString(L("dd.MM HH:mm","dd MMM HH:mm"),UiCulture);
                zone.Text=p.Zone??"";
                city.Visibility=ShowIf(WidgetPart(pos,"city"));city.Foreground=WidgetBrush(pos,"city",ink);
                temperature.Visibility=ShowIf(WidgetPart(pos,"temperature"));temperature.Foreground=WidgetBrush(pos,"temperature",ink);
                updated.Visibility=ShowIf(WidgetPart(pos,"updated")&&updated.Text.Length>0);updated.Foreground=WidgetBrush(pos,"updated",accent);
                zone.Visibility=ShowIf(WidgetPart(pos,"zone")&&zone.Text.Length>0);zone.Foreground=WidgetBrush(pos,"zone",accent);
                PositionWeatherParts(frame,pos,city,glyph,temperature,updated,zone);
            };return true;
        }
        if(kind=="calendar"){
            var heading=Metric(body,24);var month=new StackPanel();body.Children.Add(month);
            int offset=0;Action redraw=null;
            redraw=()=>{
                DateTime today=DateTime.Today;
                heading.Text=today.ToString("dd MMMM",widgetRussian);heading.Visibility=ShowIf(WidgetPart(pos,"heading"));
                heading.Foreground=WidgetBrush(pos,"heading",WidgetBrush(pos,"text",ThemeWidgetInk(pos)));
                PositionWidgetParts(frame,pos,MarkDraftRole(heading,"heading"));
                month.Children.Clear();
                if(CalendarShowsAgenda(pos))month.Children.Add(BuildCalendarAgenda(pos,today,false));
                else if(WidgetCalendarGrid(id,pos))month.Children.Add(CalendarMonth(pos,today,offset,WidgetCalendarMonday(id,pos),WidgetCalendarWeekends(id,pos),
                    delta=>{offset=Math.Max(-1200,Math.Min(1200,offset+delta));redraw();}));
            };replicaReadouts[id]=redraw;return true;
        }
        return false;
    }
    void PaintReplicaReadouts(string kind){foreach(var pair in replicaReadouts.Where(x=>WidgetKind(x.Key)==kind).ToArray())pair.Value();}
    void PaintReplicaInstance(string id){Action draw;if(replicaReadouts.TryGetValue(id,out draw))draw();}
    void PaintReplicaMusic(double seconds){
        if(fullscreenPaused||quitting)return;
        foreach(var view in replicaMusic.Values.ToArray())view.Paint(seconds);
    }
    bool ReplicaMusicNeedsProgress(){return replicaMusic.Values.Any(view=>view.Pos.Visible&&(view.Pos.Time||view.Pos.TrackBar||view.Pos.StudioLyrics));}
    bool ReplicaFastLyrics(){return replicaMusic.Values.Any(view=>view.Pos.Visible&&view.Pos.StudioLyrics&&LyricStyle(view.Pos)=="karaoke");}
    bool ReplicaMusicUsesVolume(){return replicaMusic.Values.Any(view=>view.Pos.Visible&&view.Pos.Volume);}
    bool AnyReplicaLyrics(bool auto){return replicaMusic.Values.Any(view=>view.Pos.Visible&&view.Pos.StudioLyrics&&(!auto||view.Pos.StudioAutoLyrics));}

    sealed class ReplicaMusic {
        readonly Desk desk;readonly Window window;readonly StackPanel outer;readonly Border frame;
        readonly StackPanel columns=new StackPanel(),metadata=new StackPanel(),buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
        readonly Image cover=new Image{Stretch=Stretch.UniformToFill};
        MusicWave wave;
        readonly TextBlock title=Label("",19,white),artist=Label("",13,white),source=Label("",11,white);
        readonly TextBlock elapsed=Label("",11,white),total=Label("",11,white),teaser=Label("",12,white);
        readonly Button previous,toggle,next,mute;
        readonly Grid timeline=new Grid();
        readonly MusicSeekBar seek=new MusicSeekBar();
        readonly DockPanel volume;
        readonly Slider volumeSlider;
        readonly StackPanel lyricArea=new StackPanel();
        readonly LyricView lyrics=new LyricView();
        readonly System.Windows.Shapes.Path speaker;
        Brush ink,accent,transportInk,baseFill;
        readonly CoverCardTint cardTint=new CoverCardTint();
        BitmapSource lastArt;string layout,slot,volumeDock,sourcePosition,lastLine;
        RadialGradientBrush coverGlow;
        bool coverPulseMoving;
        int previousLyric=-1;
        int? lastVolume;
        internal Placement Pos {get;private set;}
        internal ReplicaMusic(Desk owner,Window w,StackPanel host,Border shell,Placement pos){
            desk=owner;window=w;outer=host;frame=shell;Pos=pos;
            outer.Children.Add(columns);outer.VerticalAlignment=VerticalAlignment.Top;
            title.FontWeight=FontWeights.SemiBold;metadata.Children.Add(title);metadata.Children.Add(artist);
            previous=ActionButton("",()=>desk.Command(0));toggle=ActionButton("",()=>desk.Command(1));next=ActionButton("",()=>desk.Command(3));
            foreach(var button in new[]{previous,toggle,next})buttons.Children.Add(button);
            timeline.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            timeline.ColumnDefinitions.Add(new ColumnDefinition());
            timeline.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
            timeline.Children.Add(elapsed);Grid.SetColumn(seek,1);timeline.Children.Add(seek);Grid.SetColumn(total,2);timeline.Children.Add(total);
            seek.PositionCommit=desk.BeginMusicSeek;
            teaser.Opacity=.5;teaser.TextWrapping=TextWrapping.Wrap;lyricArea.Children.Add(teaser);lyricArea.Children.Add(lyrics);
            lyricArea.SizeChanged+=(sender,args)=>lyrics.FitWithin(Math.Max(1,lyricArea.ActualWidth),Pos.Look!=null&&LyricRegionHeight(Pos)>0?LyricRegionHeight(Pos):320);
            speaker=new System.Windows.Shapes.Path{Data=SpeakerOffGeometry,StrokeThickness=1.6,Stretch=Stretch.Uniform,Width=14,Height=14};
            mute=ActionButton("",()=>{if(lastVolume.HasValue)desk.StoreVolume(desk.CurrentVolumeSource(),lastVolume.Value==0?Math.Max(1,desk.lastAudibleVolume):0);});
            mute.Content=speaker;volume=CreateVolumeRow(pos);
            volumeSlider=VolumeControl(0,white);DockPanel.SetDock(mute,Dock.Left);volume.Children.Add(mute);volume.Children.Add(volumeSlider);
            volumeSlider.PreviewMouseLeftButtonUp+=(sender,args)=>WriteVolume();
            volumeSlider.KeyUp+=(sender,args)=>{if(args.Key==Key.Left||args.Key==Key.Right||args.Key==Key.Home||args.Key==Key.End)WriteVolume();};
            cover.SizeChanged+=(sender,args)=>ClipMusicCover(cover,MusicCoverRoundPercent(Pos));
            window.IsVisibleChanged+=(sender,args)=>SyncCoverPulse();
        }
        void WriteVolume(){if(volumeSlider.IsEnabled)desk.StoreVolume(desk.CurrentVolumeSource(),volumeSlider.Value);}
        void ApplyCoverRoles(){
            var pos=Pos;
            ink=WidgetBrush(pos,"text",desk.ThemeWidgetInk(pos));accent=desk.ThemeWidgetAccent(pos);transportInk=WidgetBrush(pos,"transport",ink);
            title.Foreground=WidgetBrush(pos,"title",ink);artist.Foreground=WidgetBrush(pos,"artist",accent);
            source.Foreground=WidgetBrush(pos,"player-name",accent);
            seek.Foreground=elapsed.Foreground=total.Foreground=WidgetBrush(pos,"timeline",accent);speaker.Stroke=volumeSlider.Foreground=transportInk;
            if(wave!=null)wave.SetLook(pos,ink,accent);
            lyrics.SetLook(pos,ink,accent);teaser.Foreground=WidgetBrush(pos,"lyrics-next",accent);
            foreach(var hud in columns.Children.OfType<TriptychHud>())hud.UpdateInk(ink,accent);
        }
        internal void RefreshCoverAppearance(bool updateRoles){
            var pos=Pos;
            var fill=cardTint.Resolve(pos,desk.WidgetTheme(pos),baseFill,desk.currentPaletteColor,desk.CoverLookCanAnimate(window));
            if(updateRoles&&UsesCoverPalette(pos))ApplyCoverRoles();
            if(!ReferenceEquals(lastArt,desk.art)||!ReferenceEquals(frame.Background,fill)&&!AllowMusicGlow(pos)||updateRoles&&UsesCoverPalette(pos)){
                lastArt=desk.art;ReleaseCopyGlow();
                frame.Background=AllowMusicGlow(pos)&&lastArt!=null?FrostMusicCopy(fill,lastArt,pos,out coverGlow):fill;
            }
        }
        internal void Apply(){
            var pos=Pos;
            ApplyCoverRoles();
            volume.HorizontalAlignment=VolumeRowPlacement(pos);SetMusicVolumeSize(volumeSlider,pos);mute.Width=IsInlineMusicVolume(pos)&&pos.Controls?25:Double.NaN;
            var key=MusicLayoutKey(pos);var waveSlot=MusicWaveSlot(pos);
            var dock=IsInlineMusicVolume(pos)&&pos.Controls&&pos.Volume?VolumeAlignmentKey(pos):null;
            var namePosition=EffectiveMusicSourcePosition(pos,waveSlot);
            if(layout!=key||slot!=waveSlot||volumeDock!=dock||sourcePosition!=namePosition){
                layout=key;slot=waveSlot;volumeDock=dock;sourcePosition=namePosition;cover.Width=cover.Height=MusicCoverSize(layout);
                cover.Margin=layout=="cover"?new Thickness(0,0,0,8):new Thickness(0,0,9,0);
                if(slot=="off"){DetachMusicPart(wave);wave=null;}
                else if(wave==null)wave=desk.ExtraMusicWave(pos) as MusicWave;
                PlaceMusicParts(columns,layout,cover,metadata,source,timeline,buttons,volume,lyricArea,slot=="off"?null:wave,slot,dock,sourcePosition,desk,pos);
            }
            PositionMusicParts(frame,pos,title,artist,source,cover,timeline,buttons,volume,wave,lyricArea);
            ClipMusicCover(cover,MusicCoverRoundPercent(pos));
            SetMusicControlMargins(pos,timeline,buttons);
            if(wave!=null)wave.SetLook(pos,ink,accent);
            lyrics.SetDivider(ShowMusicLyricsDivider(pos));lyrics.SetLook(pos,ink,accent);teaser.Foreground=WidgetBrush(pos,"lyrics-next",accent);previousLyric=-1;
            baseFill=frame.Background;lastArt=null;ReleaseCopyGlow();RefreshCoverAppearance(true);
            Paint(desk.CurrentMediaSeconds());desk.SyncCurrentWaves();
        }
        internal void Paint(double seconds){
            var pos=Pos;
            if(!pos.Visible&&!IsDesignSelfTest)return;
            title.Text=desk.status;artist.Text=desk.DisplayedTrackArtist();
            source.Text=desk.playerName==null?"":desk.playerName.Text;
            title.Visibility=ShowIf(pos.Title);artist.Visibility=ShowIf(pos.Artist);source.Visibility=ShowIf(pos.Player);
            cover.Visibility=ShowIf(pos.Art);cover.Source=(ImageSource)desk.art??neutralMusicCover.Value;
            RefreshCoverAppearance(false);
            SyncCoverPulse();
            var controlStyle=TransportStyle(pos);
            Symbol(previous,L("Предыдущий трек","Previous track"),prevGeometry,false,controlStyle,transportInk,pos);
            Symbol(toggle,desk.playing?L("Пауза","Pause"):L("Воспроизвести","Play"),desk.playing?pauseGeometry:playGeometry,true,controlStyle,transportInk,pos);
            Symbol(next,L("Следующий трек","Next track"),nextGeometry,false,controlStyle,transportInk,pos);
            previous.IsEnabled=desk.previous!=null&&desk.previous.IsEnabled;
            toggle.IsEnabled=desk.toggle!=null&&desk.toggle.IsEnabled;
            next.IsEnabled=desk.next!=null&&desk.next.IsEnabled;
            buttons.Visibility=ShowIf(pos.Controls);RefreshMiniPlayerState(buttons);
            ApplyMusicTimelineMetrics(timeline,elapsed,seek,total,pos.Time,pos.TrackBar);
            seek.IsEnabled=desk.canSeek;
            double duration=desk.duration.TotalSeconds;
            string timeFormat=duration>=3600?@"h\:mm\:ss":@"m\:ss";
            elapsed.Text=duration>0?TimeSpan.FromSeconds(Bound(seconds,0,duration)).ToString(timeFormat):"";
            total.Text=duration>0?desk.duration.ToString(timeFormat):"";
            if(!seek.Scrubbing)seek.Value=duration>0?Bound(seconds/duration,0,1):0;
            volume.Visibility=ShowIf(pos.Volume);
            lastVolume=desk.session!=null?desk.volumePaintedLevel:null;if(lastVolume.HasValue&&!volumeSlider.IsMouseCaptureWithin)volumeSlider.Value=lastVolume.Value;
            mute.IsEnabled=volumeSlider.IsEnabled=lastVolume.HasValue;
            speaker.Data=lastVolume.GetValueOrDefault()>0?SpeakerOnGeometry:SpeakerOffGeometry;
            string muteText=lastVolume.GetValueOrDefault()>0?L("Выключить звук","Mute"):L("Вернуть звук","Unmute");
            mute.ToolTip=muteText;System.Windows.Automation.AutomationProperties.SetName(mute,muteText);
            PaintLyrics(seconds);
        }
        void ReleaseCopyGlow(){
            if(coverGlow!=null&&coverPulseMoving)coverGlow.BeginAnimation(Brush.OpacityProperty,null);
            coverGlow=null;coverPulseMoving=false;
        }
        internal void SyncCoverPulse(){
            if(coverGlow==null)return;
            var pos=Pos;
            bool next=BrightCoverGlowMoves(IsBrightCoverGlow(pos)&&pos.StudioMusicArt,desk.playing&&pos.StudioMusicGlow,
                desk.p.StudioMotion,SystemParameters.ClientAreaAnimation,!IsDesignSelfTest&&pos.Visible&&window.IsVisible&&!desk.WidgetsSuppressed);
            if(next==coverPulseMoving)return;
            coverPulseMoving=next;
            if(next)coverGlow.BeginAnimation(Brush.OpacityProperty,MakeBrightHaloPulse(.58));
            else{coverGlow.BeginAnimation(Brush.OpacityProperty,null);coverGlow.Opacity=1;}
        }
        static Brush FrostMusicCopy(Brush background,BitmapSource picture,Placement pos,out RadialGradientBrush glow){
            bool bright=IsBrightCoverGlow(pos)&&pos.StudioMusicArt;
            var tint=VisualTone(picture,new Rect(0,0,1,1),Color.FromRgb(64,124,111));
            double amount=MusicCoverGlowAmount(pos);
            if(bright)tint=HaloMix(tint,Colors.White,.13);
            glow=new RadialGradientBrush(Color.FromArgb(bright?(byte)(58+160*amount):(byte)141,tint.R,tint.G,tint.B),Color.FromArgb(0,tint.R,tint.G,tint.B)){
                Center=new Point(.22,.22),GradientOrigin=new Point(.18,.20),RadiusX=.90,RadiusY=1.18,Opacity=bright?1:.18+.55*amount};
            return FullCardGlow(background,glow);
        }
        void PaintLyrics(double seconds){
            var pos=Pos;var lines=desk.trackLyrics;
            if(!pos.StudioLyrics||!desk.HasLyricClock()||lines==null||lines.Length==0){
                string text=pos.StudioLyrics&&desk.session!=null?desk.currentReadableLyrics:"";
                if(String.IsNullOrEmpty(text)){lastLine=null;previousLyric=-1;lyricArea.Visibility=Visibility.Collapsed;return;}
                // Unsynced sources still get an honest readable excerpt.
                teaser.Text=text.Split('\n').FirstOrDefault(row=>!String.IsNullOrWhiteSpace(row))??"";
                teaser.Visibility=Visibility.Visible;lyrics.Visibility=Visibility.Collapsed;lyricArea.Visibility=Visibility.Visible;return;
            }
            seconds=AdjustedLyricSeconds(pos,seconds);
            double adjustedDuration=desk.duration.TotalSeconds>0?AdjustedLyricSeconds(pos,desk.duration.TotalSeconds):0;
            bool intro;int index=VisibleLyricIndex(lines,seconds,out intro);
            if(index<0){lastLine=null;previousLyric=-1;lyricArea.Visibility=Visibility.Collapsed;return;}
            var line=lines[index];
            if(NextLyricIndex(lines,index)<0&&seconds>=LastLyricStop(lines,index,adjustedDuration)){
                lastLine=null;previousLyric=-1;lyricArea.Visibility=Visibility.Collapsed;return;
            }
            lyricArea.Visibility=Visibility.Visible;
            bool waiting=seconds<line.Seconds;
            teaser.Visibility=ShowIf(waiting);lyrics.Visibility=ShowIf(!waiting);
            if(waiting){teaser.Text=line.Text;lastLine=null;previousLyric=-1;return;}
            if(previousLyric!=index||lastLine!=line.Text){
                int nextIndex=NextLyricIndex(lines,index);
                double hold=nextIndex<0?Double.PositiveInfinity:Math.Max(0,lines[nextIndex].Seconds-seconds)*1000;
                bool moving=previousLyric>=0&&NextLyricIndex(lines,previousLyric)==index&&!intro;
                lyrics.SetLines(line.Text,intro?new string[0]:FollowingLyrics(lines,index,VisibleLyricLines(pos)),desk.playing&&desk.p.StudioMotion&&SystemParameters.ClientAreaAnimation,moving,hold);
                lastLine=line.Text;previousLyric=index;
            }
            lyrics.SetProgress(LyricProgress(lines,index,seconds,adjustedDuration));
        }
    }
    sealed class TaskReplica {
        readonly Desk desk;readonly Placement pos;
        readonly TextBlock heading,progressText;
        readonly ProgressBar progress=new ProgressBar{Minimum=0,Height=3,IsHitTestVisible=false};
        readonly TextBox entry=new TextBox{Name="TodayTasksEntry",MaxLength=TodayTaskTextLimit};
        readonly StackPanel rows=new StackPanel{Name="TodayTasksRows"};
        readonly Button add,undo;
        TodayTaskItem removed;int removedIndex;
        internal TaskReplica(Desk owner,StackPanel body,Placement placement){
            desk=owner;pos=placement;heading=StudioTitle("",17);body.Children.Add(MarkWidgetMoveRole(heading,"widget-heading"));
            progressText=Label("",11,StudioText);body.Children.Add(MarkWidgetMoveRole(progressText,"widget-caption"));body.Children.Add(MarkWidgetMoveRole(progress,"widget-progress"));
            var input=new DockPanel{Margin=new Thickness(0,5,0,6)};
            add=StudioButton("＋",Add,true);add.Name="TodayTasksAdd";add.Padding=new Thickness(8,3,8,3);
            AutomationLabel(add,L("Добавить задачу","Add a task"));DockPanel.SetDock(add,Dock.Right);input.Children.Add(add);
            AutomationLabel(entry,L("Новая задача","New task"));input.Children.Add(entry);body.Children.Add(MarkWidgetMoveRole(input,"widget-input"));
            entry.TextChanged+=(sender,args)=>PaintInput();
            entry.KeyDown+=(sender,args)=>{if(args.Key==Key.Enter){Add();args.Handled=true;}};
            body.Children.Add(new ScrollViewer{Content=rows,MaxHeight=165,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
            undo=StudioButton(L("Вернуть задачу","Restore task"),()=>{
                var options=TodayTaskSettings(pos);
                if(removed==null||CountTasks(options)>=TodayTaskLimit)return;
                options.Items.Insert(Math.Min(options.Items.Count,removedIndex),removed);removed=null;Apply();
            });body.Children.Add(undo);
        }
        void PaintInput(){add.IsEnabled=TodayTaskClean(entry.Text).Length>0&&CountTasks(TodayTaskSettings(pos))<TodayTaskLimit;}
        void Add(){
            var options=TodayTaskSettings(pos);var value=TodayTaskClean(entry.Text);
            if(value.Length==0||CountTasks(options)>=TodayTaskLimit)return;
            options.Items.Add(new TodayTaskItem{Text=value});entry.Clear();Apply();
        }
        void Apply(){desk.TodayTasksMutated();Paint();}
        void PaintProgress(){
            var options=TodayTaskSettings(pos);var accent=WidgetBrush(pos,"tasks-progress",desk.ThemeWidgetAccent(pos));
            progressText.Text=TodayTaskCount(options)+" "+L("выполнено","completed");progressText.Foreground=accent;
            progress.Maximum=Math.Max(1,CountTasks(options));progress.Value=DoneTasks(options);progress.Foreground=accent;
            progress.Visibility=progressText.Visibility=ShowIf(options.ShowProgress);
        }
        internal void Paint(){
            var options=TodayTaskSettings(pos);
            heading.Text=TodayTaskTitle(options);heading.Foreground=WidgetBrush(pos,"heading",desk.ThemeWidgetInk(pos));
            PaintProgress();PaintInput();undo.Visibility=ShowIf(removed!=null);undo.IsEnabled=CountTasks(options)<TodayTaskLimit;
            rows.Children.Clear();
            foreach(var item in options.Items.Where(x=>x!=null&&(options.ShowCompleted||!x.Done))){
                var row=new DockPanel{Margin=new Thickness(0,2,0,2)};
                var mark=new CheckBox{Name="TodayTaskDone",IsChecked=item.Done,VerticalAlignment=VerticalAlignment.Center};
                AutomationLabel(mark,L("Отметить задачу: ","Toggle task: ")+item.Text);
                DockPanel.SetDock(mark,Dock.Left);row.Children.Add(mark);
                var remove=StudioButton("×",()=>{
                    var current=TodayTaskSettings(pos);removedIndex=current.Items.IndexOf(item);
                    if(removedIndex<0)return;removed=item;current.Items.RemoveAt(removedIndex);Apply();
                });remove.Name="TodayTaskRemove";remove.MinHeight=24;remove.Padding=new Thickness(6,1,6,1);
                AutomationLabel(remove,L("Удалить задачу","Remove task"));DockPanel.SetDock(remove,Dock.Right);row.Children.Add(remove);
                var field=new TextBox{Name="TodayTaskText",Text=item.Text??"",MaxLength=TodayTaskTextLimit,BorderThickness=new Thickness(0),Background=Brushes.Transparent,TextWrapping=TextWrapping.Wrap};
                row.Children.Add(field);desk.StyleTodayTaskRow(field,pos,item);
                Action commit=()=>{
                    if(!TodayTaskSettings(pos).Items.Contains(item))return;
                    string value=TodayTaskClean(field.Text);
                    if(value.Length>0&&value!=item.Text){
                        item.Text=value;desk.TodayTasksMutated();desk.StyleTodayTaskRow(field,pos,item);
                    }
                    if(field.Text!=item.Text)field.Text=item.Text;
                };
                field.LostKeyboardFocus+=(sender,args)=>commit();
                field.KeyDown+=(sender,args)=>{if(args.Key==Key.Enter){commit();args.Handled=true;}else if(args.Key==Key.Escape){field.Text=item.Text;args.Handled=true;}};
                Action toggle=()=>{
                    if(!TodayTaskSettings(pos).Items.Contains(item))return;
                    bool done=mark.IsChecked==true;if(item.Done==done)return;item.Done=done;
                    desk.StyleTodayTaskRow(field,pos,item);PaintProgress();desk.TodayTasksMutated();
                    if(done&&!TodayTaskSettings(pos).ShowCompleted)Paint();
                };
                mark.Checked+=(sender,args)=>toggle();mark.Unchecked+=(sender,args)=>toggle();rows.Children.Add(MarkWidgetMoveRole(row,IndexedMoveRole("widget-row-",rows.Children.Count)));
            }
        }
    }

    static void AutomationLabel(FrameworkElement element,string name){
        element.ToolTip=name;System.Windows.Automation.AutomationProperties.SetName(element,name);
    }
    sealed class MarketReplica {
        readonly Desk desk;readonly Window window;readonly Placement pos;
        readonly StackPanel list=new StackPanel();
        readonly TextBlock heading,status;
        readonly System.Windows.Controls.Primitives.UniformGrid cells=new System.Windows.Controls.Primitives.UniformGrid();
        readonly ContentControl detail=new ContentControl();
        readonly Button settings,expand,refresh;
        readonly Dictionary<string,MarketCell> rendered=new Dictionary<string,MarketCell>(StringComparer.Ordinal);
        MarketOptions painted;string editing;
        bool changing;
        MarketChartView chart;
        Window widened;
        internal MarketReplica(Desk owner,string instance,Window tile,StackPanel body,Placement settingsValue){
            desk=owner;window=tile;pos=settingsValue;
            var header=new DockPanel{Margin=new Thickness(0,0,0,5)};
            settings=StudioButton("⚙",()=>{if(chart!=null)ClosePlot();else desk.EditWidget(instance);});
            AutomationLabel(settings,L("Настроить курсы валют","Customize exchange rates"));DockPanel.SetDock(settings,Dock.Right);header.Children.Add(MarkWidgetMoveRole(settings,"widget-action-0"));
            expand=StudioButton("↗",ExpandPlot);AutomationLabel(expand,L("Открыть большой график","Open larger chart"));
            expand.Visibility=Visibility.Collapsed;DockPanel.SetDock(expand,Dock.Right);header.Children.Add(MarkWidgetMoveRole(expand,"widget-action-2"));
            refresh=StudioButton("↻",()=>desk.RequestMarketRefresh(true));AutomationLabel(refresh,L("Обновить котировки","Refresh rates"));
            DockPanel.SetDock(refresh,Dock.Right);header.Children.Add(MarkWidgetMoveRole(refresh,"widget-action-1"));
            heading=StudioTitle("",16);heading.VerticalAlignment=VerticalAlignment.Center;header.Children.Add(MarkWidgetMoveRole(heading,"widget-heading"));body.Children.Add(header);
            list.Children.Add(cells);
            status=Label("",10,StudioMuted);status.TextWrapping=TextWrapping.Wrap;list.Children.Add(MarkWidgetMoveRole(status,"widget-status"));body.Children.Add(list);
            body.Children.Add(detail);
            window.SizeChanged+=(sender,args)=>FitPlot();
            window.IsVisibleChanged+=(sender,args)=>{if(!window.IsVisible)ClosePlot();};
            window.Closed+=(sender,args)=>ClosePlot();
        }
        void FitPlot(){if(chart==null||widened!=null)return;
            double height=window.ActualHeight>0?window.ActualHeight:window.Height;
            chart.Height=Double.IsNaN(height)?155:Math.Max(58,height-76);
        }
        void OpenPlot(string code){
            ClosePlot();
            chart=desk.BuildMarketChart(code,ValidMarketCode(MarketSettings(pos).Source,"USD"),pair=>heading.Text=pair);
            detail.Content=chart;list.Visibility=refresh.Visibility=Visibility.Collapsed;expand.Visibility=Visibility.Visible;
            settings.Content="←";AutomationLabel(settings,L("К списку валют","Back to rates"));FitPlot();
        }
        void ClosePlot(){
            var current=chart;chart=null;if(current!=null)current.Stop();
            if(widened!=null)widened.Close();
            detail.Content=null;list.Visibility=refresh.Visibility=Visibility.Visible;expand.Visibility=Visibility.Collapsed;
            settings.Content="⚙";AutomationLabel(settings,L("Настроить курсы валют","Customize exchange rates"));
            heading.Text=L("Курсы валют","Exchange rates");
        }
        void ExpandPlot(){
            var current=chart;if(current==null||widened!=null||IsDesignSelfTest)return;
            detail.Content=null;current.Height=Double.NaN;current.SetDetail(true);
            var area=SystemParameters.WorkArea;
            var full=new Window{Title=heading.Text,ShowInTaskbar=false,Width=Math.Min(940,area.Width*.86),Height=Math.Min(600,area.Height*.82),
                Background=StudioBase,WindowStartupLocation=WindowStartupLocation.CenterOwner,Owner=window};
            var panel=new DockPanel{Margin=new Thickness(16)};
            var close=StudioButton(L("Закрыть","Close"),full.Close);DockPanel.SetDock(close,Dock.Top);panel.Children.Add(close);panel.Children.Add(current);full.Content=panel;
            full.KeyDown+=(sender,args)=>{if(args.Key==Key.Escape){args.Handled=true;full.Close();}};
            full.Closed+=(sender,args)=>{
                widened=null;panel.Children.Remove(current);
                if(ReferenceEquals(chart,current)){current.SetDetail(false);detail.Content=current;FitPlot();}
            };
            widened=full;full.Show();
        }
        void Commit(string code,bool cancel){
            if(changing)return;var options=MarketSettings(pos);
            if(editing==code){
                editing=null;MarketCell cell;decimal amount;
                if(!cancel&&rendered.TryGetValue(code,out cell)&&TryMarketAmount(cell.Amount.Text,out amount)){
                    bool changed=options.Source!=code||options.Amount!=amount;
                    if(options.Source!="USD"&&!MarketTargets(options).Contains(options.Source)&&String.IsNullOrEmpty(options.PinnedSource))
                        options.PinnedSource=ValidMarketCode(options.Source,"USD");
                    options.Source=code;options.Amount=amount;
                    if(changed&&!IsDesignSelfTest)desk.Save();
                }
            }
            Paint();
        }
        internal void Paint(){
            var options=MarketSettings(pos);
            changing=true;
            try{
                if(!ReferenceEquals(painted,options)||!MarketCellCodes(options).SequenceEqual(cells.Children.OfType<Border>().Select(x=>(string)x.Tag))){
                    editing=null;painted=options;cells.Columns=options.Columns==1?1:2;cells.Children.Clear();rendered.Clear();
                    foreach(var code in MarketCellCodes(options)){
                        var cell=desk.NewMarketCell(code,pos,true,changed=>{
                            if(changing)return;editing=changed;Paint();desk.RequestMarketRefresh();
                        },Commit,OpenPlot);
                        cells.Children.Add(cell.Surface);rendered[code]=cell;
                    }
                }
                string source=editing??ValidMarketCode(options.Source,"USD");MarketCell active;decimal parsed;
                decimal? amount=editing==null?(decimal?)options.Amount:
                    rendered.TryGetValue(source,out active)&&TryMarketAmount(active.Amount.Text,out parsed)?(decimal?)parsed:null;
                foreach(var cell in rendered)desk.UpdateMarketCell(cell.Value,pos,cell.Key,source,amount,editing==cell.Key);
                heading.Foreground=WidgetBrush(pos,"heading",desk.ThemeWidgetInk(pos));
                if(chart==null)heading.Text=L("Курсы валют","Exchange rates");
                status.Foreground=WidgetBrush(pos,"market-status",desk.ThemeWidgetAccent(pos));
                status.Text=amount.HasValue?desk.MarketQuoteStatus(options,source):L("Введите сумму от 0 до 1 трлн.","Enter a value between 0 and 1 trillion.");
                status.Visibility=ShowIf(status.Text.Length!=0);
            }finally{changing=false;}
        }
    }

    void CheckWidgetStylePresets(){
        var original=p.Layout["clock"];var draft=original.Draft();
        draft.Look.Font="Consolas";draft.Look.Colors["time"]="#FF3344";
        draft.Material="Прозрачный";draft.MaterialRadius=9;draft.Width=320;
        draft.MediaPath=@"C:\fixture\private-file.jpg";
        draft.Tasks.Items.Add(new TodayTaskItem{Text="private task"});
        draft.Extra.Values["secret"]="private token";
        draft.Look.CalendarHolidays.Add("2026-12-03");
        CheckStudio(RememberWidgetStyle("clock","  Clock fixture  ",draft)&&!RememberWidgetStyle("clock","clock fixture",draft),
            "A named preset can be saved but case-insensitive duplicates are rejected");
        var preset=WidgetStylePresets().Single(x=>x.Name=="Clock fixture");
        var serialized=json.Serialize(preset);
        var recovered=json.Deserialize<SavedWidgetStyle>(serialized);
        CheckStudio(recovered.Name=="Clock fixture"&&recovered.Appearance.Look.Font=="Consolas"&&recovered.Appearance.MediaPath==""&&
            recovered.Appearance.Tasks.Items.Count==0&&recovered.Appearance.Extra.Values.Count==0&&recovered.Appearance.Look.CalendarHolidays.Count==0&&
            !serialized.Contains("private"),"Preset persistence retains appearance but excludes personal files, contents and tokens");
        var instance=SpawnWidgetStyle(recovered);
        CheckStudio(instance!=null&&IsWidgetCopy(instance)&&DisplayName(instance)=="Clock fixture"&&p.Layout[instance].Width==320&&
            WidgetColor(p.Layout[instance],"time")=="#FF3344"&&WidgetColor(original,"time")!="#FF3344",
            "A saved preset places a named independent instance, leaving the original unchanged");
        p.Layout[instance].Look.Colors["time"]="#AA3311";
        CheckStudio(WidgetColor(recovered.Appearance,"time")=="#FF3344","Changing a placed instance leaves the saved style unchanged");
        var copies=new List<string>{instance};
        for(int i=1;i<MaxWidgetCopies;i++){
            string next=SpawnWidgetStyle(recovered);
            CheckStudio(next!=null&&!copies.Contains(next),"Presets can be repeatedly added as independent instances");
            copies.Add(next);
        }
        CheckStudio(SpawnWidgetStyle(recovered)==null&&!CanAddWidgetCopy("clock"),"Preset instances share the ordinary per-widget copy limit");
        CheckStudio(ForgetWidgetStyle(preset)&&p.Layout.ContainsKey(instance)&&p.Layout.ContainsKey("clock"),"Removing a template preserves every placed widget");
        RemoveWidgetCopies(copies);
        var layer=WidgetPresetLayer(new StudioBlock{Content="Текст:private caption",ShortcutTarget=@"C:\fixture\app.exe",Width=175,Size=28});
        CheckStudio(!layer.Content.Contains("private")&&layer.ShortcutTarget==""&&layer.Width==175&&layer.Size==28,
            "Builder presets keep layer geometry without personal text or shortcut paths");
    }
    void CheckBuiltInWidgetStyles(){
        var saved=WidgetStylePresets().Count;
        var catalog=BuiltInWidgetStyles();
        CheckStudio(catalog.Length==8&&catalog.Select(x=>x.Id).Distinct().Count()==8&&
            catalog.GroupBy(x=>x.Kind).Count()==3&&!catalog.Any(ForgetWidgetStyle),
            "Eight independent ready-made styles span clocks, a calendar and music, and are not deletable personal presets");
        CheckTriptychHud(catalog.Single(x=>x.Id=="starter-triptych"));
        var glass=catalog.Single(x=>x.Id=="starter-glass");
        var template=p.Layout["music"];bool auto=template.StudioAutoLyrics;
        try{
            CheckStudio(glass.Appearance.StudioLyrics,"Glass Album visibly enables lyrics by default");
            foreach(bool allowed in new[]{false,true}){
                template.StudioAutoLyrics=allowed;
                string glassId=SpawnWidgetStyle(glass);
                CheckStudio(glassId!=null&&p.Layout[glassId].StudioLyrics&&p.Layout[glassId].StudioAutoLyrics==allowed,
                    "Glass Album inherits existing automatic lyrics permission without creating an opt-in");
                RemoveWidgetCopy(glassId);
            }
            var disabled=glass.Appearance.Draft();disabled.StudioLyrics=false;
            var custom=new SavedWidgetStyle{Kind=glass.Kind,Name=glass.Name,Id=glass.Id,Appearance=disabled};
            string disabledId=SpawnWidgetStyle(custom);
            CheckStudio(disabledId!=null&&!p.Layout[disabledId].StudioLyrics&&!p.Layout[disabledId].StudioAutoLyrics,
                "Glass Album custom off state survives adding");
            RemoveWidgetCopy(disabledId);
        }finally{template.StudioAutoLyrics=auto;}
        var ink=catalog.Single(x=>x.Id=="starter-ink");var hud=catalog.Single(x=>x.Id=="starter-hud");
        CheckStudio(ink.Appearance.Look.ClockLayout=="weekday-hero"&&MusicLayoutKey(hud.Appearance)=="compact"&&
            MusicCoverRoundPercent(hud.Appearance)==0,"Reference-inspired clock and music presets use the intended production layout");
        foreach(var starter in catalog){
            var card=StarterWidgetCard(starter,()=>{});card.Measure(new Size(246,256));
            var nodes=DraftPreviewNodes(card).ToArray();
            CheckStudio(card.DesiredSize.Height<=282&&nodes.OfType<Viewbox>().Count()==1&&
                nodes.OfType<Button>().Count(x=>x.Name=="StarterWidgetAdd")==1&&nodes.OfType<Button>().Count(x=>x.Name=="StarterWidgetEdit")==1&&
                !nodes.OfType<Button>().Any(x=>x.Name=="WidgetPresetDelete"),"Built-in preset card has a fitted production preview and distinct add/customize actions");
        }
        string id=SpawnWidgetStyle(ink);
        CheckStudio(id!=null&&p.Layout[id].Look.ClockLayout=="weekday-hero"&&WidgetStylePresets().Count==saved,
            "Adding a built-in creates a widget, not a mutable entry in My presets");
        RemoveWidgetCopy(id);
    }
    void CheckDuplicateWidgets(){
        CheckWidgetStylePresets();
        CheckBuiltInWidgetStyles();
        var original=p.Layout["clock"];bool originalVisible=original.Visible;
        var key=CopyWidget("clock");
        CheckStudio(key!=null&&IsWidgetCopy(key)&&WidgetKind(key)=="clock"&&tiles[key]!=tiles["clock"]&&p.Layout[key]!=original,"Second clock is a real widget with independent state");
        p.Layout[key].Look.Colors["time"]="#FF3344";
        var roundTrip=json.Deserialize<Profile>(json.Serialize(p));
        CheckStudio(roundTrip.Layout[key].Look.Colors["time"]=="#FF3344"&&WidgetColor(original,"time")!="#FF3344","Copy look persists without modifying the original");
        var copy=p.Layout[key];
        RemoveWidgetCopy(key);
        CheckStudio(!tiles.ContainsKey(key)&&!p.Layout.ContainsKey(key)&&p.Layout["clock"].Visible==originalVisible,"Removing a copy keeps the original");
        p.Layout[key]=copy;ReconcileWidgetInstances();
        CheckStudio(tiles.ContainsKey(key)&&replicaReadouts.ContainsKey(key),"Restoring profile state recreates the copy");
        RemoveWidgetCopy(key);
        var music=CopyWidget("music");
        CheckStudio(music!=null&&replicaMusic.ContainsKey(music)&&!ReferenceEquals(tiles[music].Content,tiles["music"].Content),"Duplicate music owns the actual live player view");
        var otherMusic=CopyWidget("music");
        var retained=CopyWidget("music");
        CheckStudio(RemoveWidgetCopies(new[]{"clock","music",music,otherMusic,music})==2&&
            !tiles.ContainsKey(music)&&!tiles.ContainsKey(otherMusic)&&p.Layout.ContainsKey(retained)&&
            p.Layout.ContainsKey("music")&&p.Layout.ContainsKey("clock"),"Bulk removal deletes only the selected copies once and keeps originals and other copies");
        RemoveWidgetCopy(retained);
        var taskCopy=CopyWidget("tasks");
        var taskPanel=tiles[taskCopy].Content as Border;
        var field=StudioTestChildren(taskPanel).OfType<TextBox>().Single(x=>x.Name=="TodayTasksEntry");
        field.Text="Independent fixture";
        var add=StudioTestChildren(taskPanel).OfType<Button>().Single(x=>x.Name=="TodayTasksAdd");
        add.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(p.Layout[taskCopy].Tasks.Items.Any(x=>x.Text=="Independent fixture")&&
            !p.Layout["tasks"].Tasks.Items.Any(x=>x.Text=="Independent fixture"),"Task copy has functional controls and an independent list");
        RemoveWidgetCopy(taskCopy);
    }
}
