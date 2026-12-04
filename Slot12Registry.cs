using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

public sealed class Slot12Options {
    public Dictionary<string,string> Values=new Dictionary<string,string>(StringComparer.Ordinal);
    public Dictionary<string,double> Numbers=new Dictionary<string,double>(StringComparer.Ordinal);
    public Dictionary<string,bool> Flags=new Dictionary<string,bool>(StringComparer.Ordinal);
    public Slot12Options Copy(){
        return new Slot12Options{
            Values=new Dictionary<string,string>(Values??new Dictionary<string,string>(),StringComparer.Ordinal),
            Numbers=new Dictionary<string,double>(Numbers??new Dictionary<string,double>(),StringComparer.Ordinal),
            Flags=new Dictionary<string,bool>(Flags??new Dictionary<string,bool>(),StringComparer.Ordinal)
        };
    }
}

public sealed class Slot12Card {
    public string Id,Ru,En,Icon,DescriptionRu,DescriptionEn;
    public double Width=300,Height=175;
    public Action<StackPanel,Placement> Build;
    public Func<Placement,FrameworkElement> Preview;
    public Action<StackPanel,Placement,Action> Options;
}

public sealed class Slot12ModeEntry {
    public double X,Y,Width,Height;
    public bool Visible;
}

public partial class Desk {
    readonly Dictionary<string,StackPanel> slot12Hosts=new Dictionary<string,StackPanel>(StringComparer.Ordinal); readonly Dictionary<string,Slot12Card> slot12Cards=new Dictionary<string,Slot12Card>(StringComparer.Ordinal);
    static readonly Dictionary<string,Size> slot12Sizes=new Dictionary<string,Size>(StringComparer.Ordinal);
    static bool Slot12ValidId(string id){
        return id!=null&&id.Length>=6&&id.Length<=42&&id.StartsWith("s12-",StringComparison.Ordinal)
            &&id.Skip(4).All(c=>c>='a'&&c<='z'||c>='0'&&c<='9'||c=='-');
    }
    void RegisterSlot12Cards(){
        if(slot12Cards.Count!=0)return;
        RegisterSlot12System(slot12Cards);RegisterSlot12Daily(slot12Cards);RegisterSlot12Media(slot12Cards);RegisterSlot12LiveData(slot12Cards);RegisterSlot12CanvasWidgets(slot12Cards);RegisterSlot12Drawing(slot12Cards);
        slot12Cards["s12-profiles"]=new Slot12Card{
            Id="s12-profiles",Ru="Профили сетапа",En="Desktop profiles",Icon="▦",
            DescriptionRu="Сохраняет видимость, размер и положение виджетов. Три раскладки для игры, работы и музыки.",
            DescriptionEn="Saves widget visibility, size and position. Three layouts for gaming, work and music.",
            Width=316,Height=154,Build=BuildSlot12Profiles,Preview=Slot12ProfilesPreview,Options=Slot12ProfilesOptions
        };
        foreach(var pair in slot12Cards.ToArray()){
            var card=pair.Value;
            if(!Slot12ValidId(pair.Key)||card==null||card.Build==null||card.Preview==null){slot12Cards.Remove(pair.Key);continue;}
            card.Id=pair.Key;
            slot12Sizes[card.Id]=new Size(Bound(card.Width,160,650),Bound(card.Height,75,600));
        }
    }
    Slot12Card Slot12Descriptor(string key){
        Slot12Card card;return slot12Cards.TryGetValue(WidgetKind(key),out card)?card:null;
    }
    static bool TrySlot12Size(string id,out Size size){return slot12Sizes.TryGetValue(WidgetKind(id),out size);}
    string Slot12Name(string key){var card=Slot12Descriptor(key);return card==null?null:L(card.Ru,card.En);}
    string Slot12Icon(string key){Size ignored;return TrySlot12Size(key,out ignored)?"▦":null;}
    void CreateSlot12Tiles(){
        foreach(var id in slot12Cards.Keys.OrderBy(x=>x,StringComparer.Ordinal)){
            Placement pos;
            if(!p.Layout.TryGetValue(id,out pos)||pos==null){pos=InitialPlacement(p,id,ids.Length+slot12Cards.Count,IsDesignPreview);p.Layout[id]=pos;}
            if(pos.Extra==null)pos.Extra=new Slot12Options();
            CreateTile(id,pos);Card(id,Slot12Name(id),slot12Cards[id].Icon??"▦");
        }
    }
    bool TryBuildSlot12Widget(string id,StackPanel host,Placement pos){
        var card=Slot12Descriptor(id);if(card==null)return false;
        if(pos.Extra==null)pos.Extra=new Slot12Options();
        slot12Hosts[id]=host;RenderSlot12View(card,host,pos);return true;
    }
    void RenderSlot12View(Slot12Card card,StackPanel container,Placement pos){
        var interior=new StackPanel();
        container.Children.Clear();container.Children.Add(interior);card.Build(interior,pos);
    }
    void RefreshSlot12Widget(string id){
        var card=Slot12Descriptor(id);StackPanel root;Placement pos;
        if(card!=null&&slot12Hosts.TryGetValue(id,out root)&&p.Layout.TryGetValue(id,out pos))RenderSlot12View(card,root,pos);
    }
    FrameworkElement Slot12Preview(string id,Placement draft){
        var card=Slot12Descriptor(id);if(card==null)return null;
        if(draft.Extra==null)draft.Extra=new Slot12Options();
        return card.Preview(draft);
    }
    void AddSlot12Options(string id,StackPanel host,Placement draft,Action redraw){
        var card=Slot12Descriptor(id);if(card==null)return;
        if(draft.Extra==null)draft.Extra=new Slot12Options();
        if(card.Options!=null)card.Options(host,draft,redraw);
        else if(!String.IsNullOrEmpty(card.DescriptionRu))host.Children.Add(GuideText(L(card.DescriptionRu,card.DescriptionEn),12,StudioMuted));
    }
    static readonly string[] slot12ModeKeys={"gaming","work","music"};
    static string Slot12ModeLabel(string key){
        return key=="gaming"?L("Игра","Gaming"):key=="work"?L("Работа","Work"):L("Музыка","Music");
    }
    Dictionary<string,Dictionary<string,Slot12ModeEntry>> Slot12Modes(){
        if(p.DesktopModes==null)p.DesktopModes=new Dictionary<string,Dictionary<string,Slot12ModeEntry>>(StringComparer.Ordinal);
        return p.DesktopModes;
    }
    void CaptureSlot12Mode(string key){
        if(!slot12ModeKeys.Contains(key))return;
        var snapshot=new Dictionary<string,Slot12ModeEntry>(StringComparer.Ordinal);
        foreach(var pair in p.Layout){
            var pos=pair.Value;if(pos==null||WidgetKind(pair.Key)=="s12-profiles"||!tiles.ContainsKey(pair.Key))continue;
            snapshot[pair.Key]=new Slot12ModeEntry{X=pos.X,Y=pos.Y,Width=pos.Width,Height=pos.Height,Visible=pos.Visible};
        }
        Slot12Modes()[key]=snapshot;Save();
    }
    bool ApplySlot12Mode(string key){
        Dictionary<string,Slot12ModeEntry> snapshot;
        if(!slot12ModeKeys.Contains(key)||!Slot12Modes().TryGetValue(key,out snapshot)||snapshot==null)return false;
        ClearDesktopDraft();
        foreach(var pair in snapshot){
            Placement pos;Window w;
            if(pair.Value==null||!p.Layout.TryGetValue(pair.Key,out pos)||pos==null||!tiles.TryGetValue(pair.Key,out w))continue;
            var old=pair.Value;var size=StudioStartingSize(pair.Key);
            double width=old.Width>0&&old.Width<=3000?old.Width:size.Width,height=old.Height>0&&old.Height<=3000?old.Height:size.Height;
            var where=LimitTilePosition(RealLayoutBounds(),new Size(width,height),new Point(old.X,old.Y));
            pos.X=w.Left=where.X;pos.Y=w.Top=where.Y;pos.Visible=old.Visible;
            pos.Width=w.Width=Math.Max(w.MinWidth,width);pos.Height=w.Height=Math.Max(w.MinHeight,height);w.SizeToContent=SizeToContent.Manual;
            Sync(pair.Key);
        }
        Save();UpdateSuppressedWindows();RefreshSystemWidgetDemand();Filter();Tick();UpdatePlayer();SyncDesktop();
        if(refreshPlacementPage!=null)refreshPlacementPage();
        return true;
    }
    void BuildSlot12Profiles(StackPanel host,Placement pos){FillSlot12Profiles(host,false);}
    void FillSlot12Profiles(StackPanel host,bool example){
        host.Children.Add(MarkWidgetMoveRole(StudioTitle(L("Профили сетапа","Desktop profiles"),15),"widget-heading"));
        var row=new WrapPanel();host.Children.Add(row);
        var status=GuideText(example?L("Раскладки для рабочего стола","Layouts for your desktop"):L("Сохранить текущие позиции можно в настройках.","Save the current layout in settings."),11,StudioMuted);
        foreach(var key in slot12ModeKeys){
            string selected=key;
            var action=StudioButton(Slot12ModeLabel(key),()=>{
                status.Text=ApplySlot12Mode(selected)?L("Раскладка применена. Её можно отменить.","Layout applied. You can undo it."):
                    L("Сначала сохрани эту раскладку в настройках.","Save this layout in settings first.");
            });
            action.IsEnabled=!example;row.Children.Add(MarkWidgetMoveRole(action,IndexedMoveRole("widget-action-",row.Children.Count)));
        }
        host.Children.Add(MarkWidgetMoveRole(status,"widget-status"));
    }
    FrameworkElement Slot12ProfilesPreview(Placement draft){var stack=new StackPanel();FillSlot12Profiles(stack,true);return stack;}
    void Slot12ProfilesOptions(StackPanel host,Placement draft,Action redraw){
        host.Children.Add(GuideText(L("Сохраняются видимость, положение и размер по всем мониторам. Оформление и содержимое не меняются.",
            "Saves visibility, position and size across monitors. Styling and contents stay unchanged."),12,StudioMuted));
        var result=GuideText("",11,StudioGood);
        foreach(var key in slot12ModeKeys){
            string mode=key;
            var save=StudioButton(L("Запомнить · ","Save layout · ")+Slot12ModeLabel(mode),()=>{
                CaptureSlot12Mode(mode);result.Text=L("Сохранено: ","Saved: ")+Slot12ModeLabel(mode);
            });host.Children.Add(save);
        }
        host.Children.Add(result);
    }
    void CheckSlot12Registry(){
        CheckStudio(slot12Cards.Count==20&&slot12Cards.Keys.All(x=>tiles.ContainsKey(x)&&covers.ContainsKey(x))&&
            new[]{"network","battery","calendar","s12-drawing"}.All(x=>tiles.ContainsKey(x)),"All registered widget scenarios are reachable from the library");
        CheckSlot12Drawing();CheckSlot12CanvasWidgets();
        var draft=new Placement();draft.Extra.Values["mode"]="A";var copy=draft.Draft();copy.Extra.Values["mode"]="B";
        CheckStudio(draft.Extra.Values["mode"]=="A"&&Slot12ValidId("s12-example")&&!Slot12ValidId("s12-../bad"),"Slot 1.2 registry keys and independent preferences");
        var layout=new Profile();
        layout.DesktopModes["gaming"]=new Dictionary<string,Slot12ModeEntry>{{"music",new Slot12ModeEntry{X=-350,Y=40,Visible=true}}};
        var restored=json.Deserialize<Profile>(json.Serialize(layout));
        CheckStudio(restored.DesktopModes["gaming"]["music"].X==-350,"Desktop profiles preserve negative monitor coordinates");
    }
}
