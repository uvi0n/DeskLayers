using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

public partial class Desk {

    static string DraftPickRoleAt(FrameworkElement view,Point at,FrameworkElement space){
        if(view==null||space==null)return null;
        string best=null;double area=Double.PositiveInfinity;
        foreach(var element in DraftPreviewNodes(view)){
            string roles=DraftRole(element);
            if(roles.Length==0||element.RenderSize.Width<=0||element.RenderSize.Height<=0)continue;
            var text=element as TextBlock;
            if(text!=null&&String.IsNullOrWhiteSpace(text.Text))continue;
            Rect bounds;
            try{
                bounds=element.TransformToVisual(space).TransformBounds(new Rect(element.RenderSize));
                if(text!=null&&text.TextAlignment==TextAlignment.Left&&text.TextWrapping==TextWrapping.NoWrap&&text.Text.IndexOf('\n')<0){
                    var metrics=new FormattedText(text.Text,UiCulture,text.FlowDirection,new Typeface(text.FontFamily,text.FontStyle,text.FontWeight,text.FontStretch),
                        text.FontSize,Brushes.Transparent,VisualTreeHelper.GetDpi(text).PixelsPerDip);
                    if(metrics.Width>0)bounds.Width=Math.Min(bounds.Width,metrics.Width*bounds.Width/element.RenderSize.Width);
                }
            }catch(InvalidOperationException){continue;}catch(ArgumentException){continue;}
            if(!bounds.Contains(at))continue;
            var size=bounds.Width*bounds.Height;
            if(size<=area){best=roles.Split(' ')[0];area=size;}
        }
        return best=="border"?"background":best;
    }

    void StudioInspector(Window token,string id,ContentControl preview,Action<string> highlight,Action<string> chooseColor,
            FrameworkElement fontSection,IDictionary<string,CheckBox> flags,Func<Placement> readDraft,SavedWidgetStyle preset=null,bool personalPreset=false,Action refreshPreset=null){
        var appearance=(StackPanel)token.Content;token.Content=null;
        var save=appearance.Children.OfType<Button>().Last();appearance.Children.Remove(save);
        save.Content=preset!=null&&personalPreset?L("Сохранить пресет","Save preset"):preset==null&&p.Layout[id].Visible?L("Сохранить","Save"):L("Добавить на рабочий стол","Add to desktop");
        if(preset!=null&&!personalPreset){save.IsEnabled=CanAddWidgetCopy(id);if(!save.IsEnabled)save.ToolTip=L("Достигнут лимит копий этого виджета.","The limit for this widget has been reached.");}
        save.Name="WidgetInspectorSave";save.Background=StudioMint;save.Foreground=StudioOnAccent;
        save.MinHeight=40;save.Margin=new Thickness(0);save.HorizontalAlignment=HorizontalAlignment.Stretch;save.FontWeight=FontWeights.SemiBold;
        var shade=new Grid{Name="WidgetInspectorWorkspace",Background=StudioBase};
        var shell=new DockPanel{Margin=new Thickness(12)};
        var header=new DockPanel{Margin=new Thickness(0,0,0,12),LastChildFill=true};
        DockPanel.SetDock(header,Dock.Top);shell.Children.Add(header);
        var back=StudioButton(L("← Назад","← Back"),token.Close);
        back.Margin=new Thickness(0,0,13,0);back.ToolTip=L("Закрыть редактор (Esc)","Close the editor (Esc)");
        DockPanel.SetDock(back,Dock.Left);header.Children.Add(back);
        var close=HeaderIcon("Close",L("Закрыть редактор","Close editor"),token.Close);
        DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
        var maximize=HeaderIcon("Maximize",L("Развернуть или восстановить окно","Maximize or restore window"),()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
        DockPanel.SetDock(maximize,Dock.Right);header.Children.Add(maximize);
        var minimize=HeaderIcon("Minimize",L("Свернуть окно","Minimize window"),()=>WindowState=WindowState.Minimized);
        DockPanel.SetDock(minimize,Dock.Right);header.Children.Add(minimize);
        if(preset==null){var history=SlotHistoryControls(()=>{token.Close();if(p.Layout.ContainsKey(id))EditWidget(id);},true);history.Margin=new Thickness(0,0,7,0);DockPanel.SetDock(history,Dock.Right);header.Children.Add(history);}
        var nameBox=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Background=Brushes.Transparent};
        nameBox.MouseLeftButtonDown+=(sender,args)=>{
            if(args.ClickCount==2){WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;args.Handled=true;}
            else if(args.LeftButton==MouseButtonState.Pressed&&WindowState==WindowState.Normal&&!IsDesignSelfTest)
                try{DragMove();}catch(InvalidOperationException){}
        };
        nameBox.Children.Add(Label(preset==null?L("РЕДАКТОР ВИДЖЕТА","WIDGET EDITOR"):L("РЕДАКТОР ПРЕСЕТА","PRESET EDITOR"),10,StudioMuted));
        var title=StudioTitle(IconFor(id)+"  "+(preset==null?DisplayName(id):preset.Name),20);title.TextTrimming=TextTrimming.CharacterEllipsis;
        nameBox.Children.Add(title);header.Children.Add(nameBox);
        var status=Label("",12,StudioMint);status.Margin=new Thickness(0,0,0,7);status.Visibility=Visibility.Collapsed;
        token.Tag=(Action)delegate{if(preset==null)save.Content=L("Сохранить","Save");status.Text=L("Сохранено","Saved");status.Visibility=Visibility.Visible;};

        var main=new Grid{Name="WidgetInspectorPanes"};
        var first=new ColumnDefinition();var middle=new ColumnDefinition();var last=new ColumnDefinition();
        main.ColumnDefinitions.Add(first);main.ColumnDefinitions.Add(middle);main.ColumnDefinitions.Add(last);
        var top=new RowDefinition();var bottom=new RowDefinition();
        main.RowDefinitions.Add(top);main.RowDefinitions.Add(bottom);shell.Children.Add(main);

        var tabs=new WrapPanel{Name="WidgetInspectorTabs"};
        var musicTabs=new WrapPanel{Name="WidgetInspectorMusicSections",Visibility=Visibility.Collapsed,Margin=new Thickness(0,3,0,0)};
        var navigationGroups=new StackPanel();
        navigationGroups.Children.Add(tabs);navigationGroups.Children.Add(musicTabs);
        var nav=new DockPanel();
        var navHeading=StudioTitle(L("Разделы","Sections"),14);navHeading.Margin=new Thickness(4,0,0,7);
        DockPanel.SetDock(navHeading,Dock.Top);nav.Children.Add(navHeading);
        nav.Children.Add(new ScrollViewer{Content=navigationGroups,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        var leftPane=StudioCard(nav,11);leftPane.Name="WidgetInspectorNavigation";main.Children.Add(leftPane);

        var canvas=new DockPanel();
        var previewHeader=new StackPanel{Margin=new Thickness(0,0,0,8)};
        previewHeader.Children.Add(StudioTitle(L("Предпросмотр","Preview"),16));
        bool canMoveParts=draggablePartRoles.Any(role=>WidgetPartCanMove(id,role));
        previewHeader.Children.Add(GuideText(canMoveParts?
            L("Нажми для настройки. Перетащи элемент, чтобы переместить его.","Click to edit. Drag an element to move it."):
            L("Нажми на элемент, чтобы настроить его.","Click an element to edit it."),12,StudioMuted));
        if(canMoveParts){
            if(IsCanvasDecoration(id))previewHeader.Children.Add(GuideText(
                L("Текст можно вынести за рамку панели. Alt отключает привязку.","Move text outside the panel. Hold Alt to disable snapping."),11,StudioMuted));
            var reset=StudioButton(L("Сбросить позиции элементов","Reset element positions"),()=>{
                var partSurface=InspectorPartSurface(preview.Content as FrameworkElement);
                if(partSurface==null)return;
                var state=partSurface.Placement.Look;
                if(state!=null&&state.ElementPositions!=null)state.ElementPositions.Clear();
                partSurface.Track();highlight(null);
            });
            reset.Name="ResetWidgetElementPositions";reset.HorizontalAlignment=HorizontalAlignment.Left;
            previewHeader.Children.Add(reset);
        }
        DockPanel.SetDock(previewHeader,Dock.Top);canvas.Children.Add(previewHeader);
        var background=new Border{Name="PinnedWidgetPreview",CornerRadius=new CornerRadius(11),Background=StudioNeutral,ClipToBounds=true,
            Child=new Viewbox{Stretch=Stretch.Uniform,MaxWidth=740,MaxHeight=520,Margin=new Thickness(19),Child=preview}};
        canvas.Children.Add(background);
        var centerPane=StudioCard(canvas,13);main.Children.Add(centerPane);

        var props=new DockPanel();
        var propHead=new StackPanel{Margin=new Thickness(0,0,0,9)};
        var kicker=Label(L("НАСТРОЙКИ","SETTINGS"),10,StudioMuted);propHead.Children.Add(kicker);
        var propTitle=StudioTitle("",17);propTitle.TextWrapping=TextWrapping.Wrap;propHead.Children.Add(propTitle);
        DockPanel.SetDock(propHead,Dock.Top);props.Children.Add(propHead);
        var scrollBody=new StackPanel();
        var context=new StackPanel{Name="WidgetInspectorElementContext",Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,8)};
        scrollBody.Children.Add(context);
        var tabBody=new ContentControl{Name="WidgetInspectorActiveTab",HorizontalContentAlignment=HorizontalAlignment.Stretch};
        scrollBody.Children.Add(tabBody);
        var scroll=new ScrollViewer{Name="WidgetInspectorPropertyScroll",Content=scrollBody,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        var saveFooter=new StackPanel{Name="WidgetInspectorSaveFooter",Margin=new Thickness(0,12,0,0)};
        saveFooter.Children.Add(status);
        var saveStyle=StudioButton(L("Сохранить как пресет…","Save as preset…"),()=>{});
        saveStyle.Name="WidgetSaveAsPreset";saveStyle.Visibility=ShowIf(WidgetPresetSourceKind(id)!=null&&(preset==null||preset.Kind!="custom"));
        saveStyle.ToolTip=L("Сохранить оформление отдельно, не меняя виджет.","Save the appearance separately without changing this widget.");
        var presetName=new TextBox{Name="WidgetPresetName",MaxLength=48,Margin=new Thickness(0,0,0,5),ToolTip=L("Название пресета","Preset name")};
        var presetEditor=new StackPanel{Name="WidgetPresetNameEditor",Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,5)};
        presetEditor.Children.Add(GuideText(L("Название пресета","Preset name"),11,StudioMuted));presetEditor.Children.Add(presetName);
        Action savePreset=()=>{
            var result=RememberWidgetStyle(id,presetName.Text,readDraft());
            status.Text=result?L("Пресет сохранён в «Моих пресетах».","Preset saved in My presets."):
                L("Не удалось сохранить. Проверь имя и лимит пресетов.","Could not save. Check the name and preset limit.");
            status.Foreground=result?StudioMint:StudioError;status.Visibility=Visibility.Visible;
            if(result)presetEditor.Visibility=Visibility.Collapsed;
        };
        var presetActions=new WrapPanel();
        presetActions.Children.Add(StudioButton(L("Сохранить пресет","Save preset"),savePreset,true));
        presetActions.Children.Add(StudioButton(L("Отмена","Cancel"),()=>presetEditor.Visibility=Visibility.Collapsed));
        presetEditor.Children.Add(presetActions);
        presetName.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){savePreset();e.Handled=true;}};
        saveStyle.Click+=(s,e)=>{presetName.Text=preset==null?DisplayName(id):preset.Name;presetEditor.Visibility=Visibility.Visible;presetName.Focus();presetName.SelectAll();};
        var saveHere=StudioButton(L("Сохранить в галерее","Save in gallery"),()=>{
            bool saved=SaveStarterOverride(preset,readDraft());
            status.Text=saved?L("Стиль сохранён в галерее.","Style saved in the gallery."):
                L("Не удалось сохранить стиль.","Could not save the style.");
            status.Foreground=saved?StudioMint:StudioError;status.Visibility=Visibility.Visible;
            if(saved&&refreshPreset!=null)refreshPreset();
        });
        saveHere.Name="SaveStarterInGallery";saveHere.Visibility=ShowIf(preset!=null&&!personalPreset);
        saveFooter.Children.Add(saveHere);
        saveFooter.Children.Add(saveStyle);saveFooter.Children.Add(presetEditor);saveFooter.Children.Add(save);
        DockPanel.SetDock(saveFooter,Dock.Bottom);props.Children.Add(saveFooter);
        props.Children.Add(scroll);
        var rightPane=StudioCard(props,14);rightPane.Name="WidgetInspectorProperties";main.Children.Add(rightPane);

        var panels=appearance.Children.OfType<StackPanel>().Where(x=>x.Tag is string).ToDictionary(x=>(string)x.Tag);
        foreach(var panel in panels.Values){appearance.Children.Remove(panel);panel.Margin=new Thickness(0,0,0,6);}
        appearance.Margin=new Thickness(0);
        panels["appearance"]=appearance;
        var labels=new Dictionary<string,string>{
            {"appearance",L("Оформление","Appearance")},{"widget-ready-styles",L("Готовые стили","Ready styles")},{"widget-size",L("Размер и положение","Size and position")},
            {"widget-elements",IsMedia(id)||IsBuilder(id)?L("Содержимое","Content"):L("Элементы","Elements")},
            {"widget-typography",WidgetKind(id)=="music"?L("Текст","Text"):L("Шрифт и цвета","Font and colors")},
            {"music-layout",L("Компоновка","Layout")},{"music-cover",L("Обложка","Album art")},
            {"music-controls",L("Кнопки","Controls")},{"music-lyrics",L("Текст песни","Lyrics")},
            {"music-effects",L("Подсветка","Lighting")},{"music-wave",L("Волны","Waves")}
        };
        var order=new[]{"appearance","widget-ready-styles","widget-size","widget-elements","widget-typography","music-layout","music-cover","music-controls","music-lyrics","music-effects","music-wave"};
        var names=VisualColors(id).Concat(VisualParts(id)).GroupBy(x=>x[0]).ToDictionary(x=>x.Key,x=>x.First()[1]);
        var roleRoutes=new Dictionary<string,string>{
            {"background","appearance"},{"album-art","music-cover"},{"waves","music-wave"},{"player-controls","music-controls"},{"player-volume","music-controls"},
            {"note-toolbar","widget-elements"},{"note-fold","widget-elements"},{"media-content","widget-elements"},
            {"media-placeholder","widget-elements"},{"media-error","widget-elements"},{"content","widget-elements"}
        };
        var specialTitles=new Dictionary<string,string>{
            {"background",L("Фон и рамка","Background and border")},{"album-art",L("Обложка","Album art")},
            {"timestamps",L("Отметки времени","Timestamps")},{"waves",L("Визуализатор звука","Audio visualizer")},{"player-controls",L("Кнопки воспроизведения","Playback buttons")},
            {"player-volume",L("Громкость","Volume")}
        };
        var quickRoutes=new Dictionary<string,string>{
            {"timeline","music-controls"},{"timestamps","music-controls"},{"lyrics","music-lyrics"},{"lyrics-next","music-lyrics"},{"launcher-label","widget-elements"},
            {"launcher-icon","widget-elements"},{"tasks-text","widget-elements"},{"tasks-completed","widget-elements"},{"tasks-progress","widget-elements"}
        };
        string activeTab=null, activeElement=null;bool pickingColor=false;
        var tabChoices=new List<Button>();
        Button musicToggle=null;
        Action<bool> showMusicSections=visible=>{
            musicTabs.Visibility=ShowIf(visible);
            if(musicToggle==null)return;
            var caption=L("Настройки плеера","Player settings");
            musicToggle.Content=caption+(visible?"  ▴":"  ▾");
            musicToggle.Background=activeTab!=null&&activeTab.StartsWith("music-",StringComparison.Ordinal)?StudioSelected:StudioPanel;
            System.Windows.Automation.AutomationProperties.SetName(musicToggle,caption);
            System.Windows.Automation.AutomationProperties.SetItemStatus(musicToggle,visible?L("Раскрыто","Expanded"):L("Свёрнуто","Collapsed"));
        };
        Action<string,string> select=(key,element)=>{
            StackPanel panel;if(!panels.TryGetValue(key,out panel))return;
            activeTab=key;activeElement=element;
            if(!ReferenceEquals(tabBody.Content,panel))tabBody.Content=panel;
            fontSection.Visibility=ShowIf(element==null||key!="widget-typography");
            context.Children.Clear();context.Visibility=ShowIf(element!=null);
            kicker.Text=element==null?L("НАСТРОЙКИ","SETTINGS"):L("ВЫБРАННЫЙ ЭЛЕМЕНТ","SELECTED ELEMENT");
            string label;
            propTitle.Text=element!=null&&(specialTitles.TryGetValue(element,out label)||names.TryGetValue(element,out label))?label:labels[key];

            if(element!=null){
                CheckBox option;
                if(flags.TryGetValue(element,out option)&&!panel.Children.Contains(option)){
                    var check=Option(context,L("Показывать элемент","Show this element"),option.IsChecked==true);
                    check.Name="InspectorPreviewElementVisibility";
                    check.SetBinding(CheckBox.IsCheckedProperty,new Binding("IsChecked"){Source=option,Mode=BindingMode.TwoWay});
                }
                string route;
                if(quickRoutes.TryGetValue(element,out route)&&route!=key&&panels.ContainsKey(route)){
                    var go=StudioButton(labels[route]+"  →",()=>{((Action<string>)preview.Tag)("section:"+route);});
                    go.HorizontalAlignment=HorizontalAlignment.Left;context.Children.Add(go);
                }
            }
            showMusicSections(key.StartsWith("music-",StringComparison.Ordinal));
            foreach(var choice in tabChoices){
                bool selected=Equals(choice.Tag,activeTab);
                choice.Background=selected?StudioSelected:StudioPanel;choice.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
                System.Windows.Automation.AutomationProperties.SetItemStatus(choice,selected?L("Открыто","Selected"):"");
            }
            scroll.ScrollToTop();
            highlight(element??(key=="widget-typography"?"text":null));
        };
        Action<string> activate=element=>{
            if(String.IsNullOrEmpty(element))return;
            if(element.StartsWith("color:")){
                string color=element.Substring(6);
                if(!pickingColor&&activeTab=="widget-typography"&&activeElement!=null)select("widget-typography",color);
                else highlight(color);
                return;
            }
            if(element.StartsWith("section:")){select(element.Substring(8),null);return;}
            string section;
            if(roleRoutes.TryGetValue(element,out section)&&panels.ContainsKey(section)){select(section,element);return;}
            select("widget-typography",element);
            pickingColor=true;try{chooseColor(element=="timestamps"?"timeline":element);}finally{pickingColor=false;}
            highlight(element);
        };
        preview.Tag=activate;
        preview.Cursor=Cursors.Hand;
        BindInspectorPartDrag(preview,activate);
        foreach(string key in order){
            StackPanel panel;
            if(!panels.TryGetValue(key,out panel)||panel.Children.Count==0)continue;
            var choice=StudioButton(labels[key],()=>select(key,null));
            if(key=="widget-ready-styles")choice.Name="WidgetReadyStylesTab";
            choice.Tag=key;choice.Padding=new Thickness(10,5,10,5);choice.HorizontalContentAlignment=HorizontalAlignment.Left;choice.Margin=new Thickness(0,0,5,5);
            if(key.StartsWith("music-",StringComparison.Ordinal))musicTabs.Children.Add(choice);
            else tabs.Children.Add(choice);
            tabChoices.Add(choice);
        }
        if(musicTabs.Children.Count>0){
            musicToggle=StudioButton("",()=>showMusicSections(musicTabs.Visibility!=Visibility.Visible));
            musicToggle.Name="WidgetInspectorMusicToggle";musicToggle.Padding=new Thickness(10,5,10,5);
            musicToggle.Margin=new Thickness(0,0,5,5);
            tabs.Children.Add(musicToggle);
        }
        select("appearance",null);

        Action reflow=()=>{
            double width=stage.ActualWidth;
            bool narrow=width>0&&width<800, stacked=width>0&&width<585;
            first.Width=narrow?new GridLength(0):new GridLength(186);
            last.Width=stacked?new GridLength(0):new GridLength(narrow?270:Math.Min(414,Math.Max(310,width*.28)));
            middle.Width=new GridLength(1,GridUnitType.Star);
            top.Height=narrow?GridLength.Auto:new GridLength(1,GridUnitType.Star);bottom.Height=new GridLength(narrow?1:0,narrow?GridUnitType.Star:GridUnitType.Pixel);
            Grid.SetColumn(leftPane,narrow?1:0);Grid.SetColumnSpan(leftPane,narrow&&!stacked?2:1);Grid.SetRow(leftPane,0);
            leftPane.Margin=narrow?new Thickness(0,0,0,8):new Thickness(0,0,10,0);
            tabs.ItemWidth=musicTabs.ItemWidth=narrow?Double.NaN:151;
            tabs.Width=musicTabs.Width=narrow?Double.NaN:151;
            navHeading.Visibility=ShowIf(!narrow);
            Grid.SetColumn(centerPane,1);Grid.SetRow(centerPane,narrow?1:0);centerPane.Margin=stacked?new Thickness(0,0,0,8):new Thickness(0,0,10,0);
            Grid.SetColumn(rightPane,stacked?1:2);Grid.SetRow(rightPane,narrow?1:0);
            if(stacked&&main.RowDefinitions.Count==2)main.RowDefinitions.Add(new RowDefinition());
            if(main.RowDefinitions.Count>2)main.RowDefinitions[2].Height=new GridLength(stacked?1:0,stacked?GridUnitType.Star:GridUnitType.Pixel);
            if(stacked){bottom.Height=new GridLength(1,GridUnitType.Star);Grid.SetRow(rightPane,2);}
        };
        SizeChangedEventHandler sizeChange=(sender,args)=>reflow();stage.SizeChanged+=sizeChange;reflow();
        shade.Children.Add(shell);MountStudioModal(shade,token,shell,0,true);
        token.Closed+=(sender,args)=>stage.SizeChanged-=sizeChange;
        if(!IsDesignSelfTest){
            if(!IsVisible)Show();
            if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
            Activate();
        }
        KeyEventHandler shortcut=(sender,args)=>{
            if(args.Key!=Key.S||Keyboard.Modifiers!=ModifierKeys.Control)return;
            args.Handled=true;
            save.Focus();
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        PreviewKeyDown+=shortcut;token.Closed+=(sender,args)=>PreviewKeyDown-=shortcut;
        if(!IsDesignSelfTest)back.Focus();
    }
}
