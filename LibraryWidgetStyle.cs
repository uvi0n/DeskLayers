using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

public partial class Desk {
    static readonly string[] LibrarySurfaceStyles={"Стекло","Под обои","Тема","Сплошной цвет"};
    static bool HasLibrarySurfaceStyle(Profile profile){return profile!=null&&LibrarySurfaceStyles.Contains(profile.DefaultWidgetMaterial);}
    static string DefaultSurfaceFor(Profile profile,string id){
        if(!HasLibrarySurfaceStyle(profile)||IsNote(id))return null;
        if(WidgetKind(id)=="clock"||WidgetKind(id)=="weather")return "Прозрачный";
        if(WidgetKind(id)=="markets")return "Сплошной цвет";
        return profile.DefaultWidgetMaterial;
    }
    static void AdoptLibrarySurface(Profile profile,string id,Placement pos){
        if(pos==null||IsNote(id))return;
        if(!pos.FollowsLibrarySurface&&(!String.IsNullOrEmpty(pos.Material)||WidgetColor(pos,"background")!=null))return;
        if(!HasLibrarySurfaceStyle(profile))return;
        pos.Material=DefaultSurfaceFor(profile,id);
        pos.FollowsLibrarySurface=true;
    }
    void ShowLibraryWidgetStyles(){
        if(editor!=null)editor.Close();
        var token=new Window{Title=L("Общий стиль виджетов","Shared widget style")};editor=token;token.Closed+=(sender,args)=>{if(ReferenceEquals(editor,token))editor=null;};
        var dock=new DockPanel{Margin=new Thickness(18)};
        var header=new DockPanel{Margin=new Thickness(0,0,0,9)};DockPanel.SetDock(header,Dock.Top);dock.Children.Add(header);
        var close=StudioButton("×",token.Close);close.ToolTip=L("Закрыть","Close");DockPanel.SetDock(close,Dock.Right);header.Children.Add(close);
        header.Children.Add(StudioTitle(L("Общий стиль виджетов","Shared widget style"),23));
        var footer=new StackPanel{Margin=new Thickness(0,9,0,0)};DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);
        var body=new StackPanel();dock.Children.Add(new ScrollViewer{Content=body,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        body.Children.Add(GuideText(L("Выбранный фон получают новые виджеты и виджеты без своего оформления. Твои настроенные фоны останутся как есть.",
            "New widgets and widgets without a custom background use this style. Your custom backgrounds stay as they are."),13,StudioMuted));
        var buttons=new WrapPanel{Margin=new Thickness(0,10,0,8)};body.Children.Add(buttons);
        var sample=new Border{Padding=new Thickness(15),Height=92,CornerRadius=new CornerRadius(14),Margin=new Thickness(0,4,0,8),Child=Label(L("Так выглядит обычный виджет","Regular widget preview"),17,StudioText)};
        ((TextBlock)sample.Child).VerticalAlignment=VerticalAlignment.Center;body.Children.Add(sample);
        body.Children.Add(GuideText(L("Исключения: часы и погода прозрачные, курсы на тёмном фоне, стикеры сохраняют бумажные цвета.",
            "Exceptions: clock and weather are transparent, currencies use a dark background, and sticky notes keep their paper colors."),12,StudioMuted));
        string selected=HasLibrarySurfaceStyle(p)?p.DefaultWidgetMaterial:"Стекло";
        Action paint=()=>{
            foreach(Button b in buttons.Children)b.Background=Equals(b.Tag,selected)?StudioSelected:StudioPanel;
            var draft=new Placement{Material=selected,FollowsLibrarySurface=true};sample.Background=ThemeWidgetFill(p.Theme);
            ((TextBlock)sample.Child).Foreground=ThemeWidgetInk(draft);StudioMaterial(sample,draft);
        };
        foreach(string value in LibrarySurfaceStyles){
            string style=value;var choice=StudioButton(MaterialCaption(style),()=>{selected=style;paint();});choice.Tag=style;buttons.Children.Add(choice);
        }
        paint();var apply=StudioButton(L("Применить общий стиль","Apply shared style"),()=>{
            p.DefaultWidgetMaterial=selected;
            foreach(var pair in p.Layout)AdoptLibrarySurface(p,pair.Key,pair.Value);
            ApplyTheme();Save();token.Close();
        },true);apply.Name="ApplyLibraryWidgetStyle";footer.Children.Add(apply);
        var shade=new Grid{Background=ColorBrush("#8910151C")};
        var card=StudioCard(dock,0);card.Width=500;card.MaxWidth=Math.Max(330,ActualWidth-40);card.MaxHeight=Math.Max(290,ActualHeight-40);
        card.HorizontalAlignment=HorizontalAlignment.Center;card.VerticalAlignment=VerticalAlignment.Center;
        shade.Children.Add(card);MountStudioModal(shade,token,card,0);
    }
    void CheckLibrarySurfaceDefaults(){
        var model=new Profile{DefaultWidgetMaterial="Стекло"};
        var fresh=InitialPlacement(model,"clock",0,false);
        var music=new Placement();var weather=new Placement();var markets=new Placement();
        var note=new Placement{Theme=Rose};var custom=new Placement{Material="Пиксель"};
        AdoptLibrarySurface(model,"music",music);AdoptLibrarySurface(model,"weather",weather);
        AdoptLibrarySurface(model,"markets",markets);AdoptLibrarySurface(model,"note-test",note);AdoptLibrarySurface(model,"launcher",custom);
        CheckStudio(fresh.Material=="Прозрачный"&&music.Material=="Стекло"&&music.FollowsLibrarySurface&&weather.Material=="Прозрачный"&&
            markets.Material=="Сплошной цвет"&&markets.FollowsLibrarySurface&&note.Theme==Rose&&note.Material==null&&custom.Material=="Пиксель",
            "New shared glass appearance keeps transparent clocks and weather, dark markets, sticky paper, and explicit choices");
        model.DefaultWidgetMaterial="Под обои";AdoptLibrarySurface(model,"music",music);
        CheckStudio(music.Material=="Под обои","Changing library style updates only intentionally inherited backgrounds");
        var explicitColor=new Placement();explicitColor.Look.Colors["background"]="#112233";AdoptLibrarySurface(model,"battery",explicitColor);
        CheckStudio(explicitColor.Material==null&&!explicitColor.FollowsLibrarySurface,"Old user background colors are preserved");
        CheckStudio(StudioTestChildren(galleryContent).OfType<Button>().Any(b=>b.Name=="OpenLibraryWidgetStyle"),"Shared style is discoverable in the Library");
    }
}
