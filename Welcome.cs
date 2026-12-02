using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

public partial class Desk {
    void MaybeShowWelcome(){if(p.StudioWelcomePending&&editor==null)ShowWelcome(true);}
    static TextBlock GuideText(string copy,double size,Brush ink){
        var label=Label(copy,size,ink);label.TextWrapping=TextWrapping.Wrap;label.TextTrimming=TextTrimming.None;return label;
    }
    static Border GuideStep(string number,string heading,string instruction){
        var row=new DockPanel{Margin=new Thickness(0,0,0,12)};
        var n=StudioTitle(number,13);n.VerticalAlignment=VerticalAlignment.Center;n.HorizontalAlignment=HorizontalAlignment.Center;
        var marker=new Border{Child=n,Width=30,Height=30,CornerRadius=new CornerRadius(10),Background=StudioSelected,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,0,11,0)};
        DockPanel.SetDock(marker,Dock.Left);row.Children.Add(marker);
        var text=new StackPanel();row.Children.Add(text);text.Children.Add(GuideText(heading,15,StudioText));text.Children.Add(GuideText(instruction,13,StudioMuted));
        return new Border{Child=row};
    }
    void ShowWelcome(bool first){
        if(editor!=null)return;
        var token=new Window{Title="Быстрый старт DeskLayers"};editor=token;
        var panel=new DockPanel{Margin=new Thickness(22,16,22,17)};
        var head=new DockPanel{Margin=new Thickness(0,0,0,10)};DockPanel.SetDock(head,Dock.Top);panel.Children.Add(head);
        var close=StudioButton("×",token.Close);close.VerticalAlignment=VerticalAlignment.Top;close.ToolTip="Закрыть гайд";
        AutomationProperties.SetName(close,"Закрыть гайд");DockPanel.SetDock(close,Dock.Right);head.Children.Add(close);
        var brand=new DockPanel();var image=new Image{Source=Sample("Mark"),Width=35,Height=35,Margin=new Thickness(0,0,10,0)};DockPanel.SetDock(image,Dock.Left);brand.Children.Add(image);
        var mark=StudioTitle("DeskLayers   /   Быстрый старт",15);mark.VerticalAlignment=VerticalAlignment.Center;brand.Children.Add(mark);head.Children.Add(brand);
        var bottom=new WrapPanel{Margin=new Thickness(0,8,0,0),HorizontalAlignment=HorizontalAlignment.Right};DockPanel.SetDock(bottom,Dock.Bottom);panel.Children.Add(bottom);
        if(first)bottom.Children.Add(StudioButton("Добавить часы и заметку",()=>{
            token.Close();foreach(string id in new[]{"clock","textnote"})if(!p.Layout[id].Visible)Toggle(id);ShowStudioLibrary();
        }));
        bottom.Children.Add(StudioButton(first?"В библиотеку":"Понятно",()=>{token.Close();if(first)ShowStudioLibrary();},true));
        var wrap=new StackPanel();
        var hero=new Grid{Margin=new Thickness(0,0,0,16)};hero.ColumnDefinitions.Add(new ColumnDefinition());hero.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var heroText=new StackPanel{VerticalAlignment=VerticalAlignment.Center};var headline=GuideText(first?"Рабочий стол по-твоему":"Виджеты под рукой",27,StudioText);headline.FontWeight=FontWeights.SemiBold;heroText.Children.Add(headline);
        heroText.Children.Add(GuideText("Часы, музыка, заметки и другие виджеты поверх обоев.",14,StudioMuted));hero.Children.Add(heroText);
        var visual=new Border{Child=ThemeSample(Palette(p.Theme)),Margin=new Thickness(16,0,0,0),Width=153,VerticalAlignment=VerticalAlignment.Center};
        Grid.SetColumn(visual,1);hero.Children.Add(visual);wrap.Children.Add(hero);
        wrap.Children.Add(GuideStep("01","Добавь из библиотеки","Нажми «Добавить» на карточке. «Убрать» скроет виджет, не стирая его настройки и данные."));
        wrap.Children.Add(GuideStep("02","Разложи по местам","Перетащи виджет на рабочем столе или в «Моих виджетах». Размер меняется за края."));
        wrap.Children.Add(GuideStep("03","Настрой под себя","Открой «Настроить» на карточке: там фон, шрифт и элементы. «Фокус» временно скрывает все виджеты."));
        panel.Children.Add(new ScrollViewer{Content=wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        var shade=new Grid{Name="WelcomeOverlay",Background=ColorBrush("#8910151C")};
        var surface=StudioCard(panel,0);surface.HorizontalAlignment=HorizontalAlignment.Center;surface.VerticalAlignment=VerticalAlignment.Center;shade.Children.Add(surface);
        Action resize=()=>{
            surface.Width=Math.Max(315,Math.Min(638,stage.ActualWidth-34));
            surface.MaxHeight=Math.Max(280,stage.ActualHeight-24);visual.Visibility=ShowIf(surface.Width>=538);
        };
        SizeChangedEventHandler change=(s,e)=>resize();stage.SizeChanged+=change;resize();
        token.Closed+=(s,e)=>{stage.SizeChanged-=change;editor=null;if(p.StudioWelcomePending){p.StudioWelcomePending=false;Save();}};
        MountStudioModal(shade,token,surface,12);
        if(!IsDesignSelfTest)bottom.Children[bottom.Children.Count-1].Focus();
    }
}
