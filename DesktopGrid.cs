using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

public partial class Desk {
    readonly Dictionary<string,Size> layoutSizeDraft=new Dictionary<string,Size>();
    readonly List<string> layoutSelection=new List<string>();
    bool layoutExpanded,layoutShowGrid,layoutSnapGrid=true;
    int layoutGridStep=16,layoutSidebarSection;

    bool DesktopWidgetCanArrange(string id){
        Placement pos;
        return id!=null&&tiles.ContainsKey(id)&&p.Layout.TryGetValue(id,out pos)&&DesktopMapVisible(id)&&!pos.Locked;
    }
    void SetDesktopSelection(string id,bool selected){
        if(!selected){layoutSelection.Remove(id);return;}
        if(DesktopWidgetCanArrange(id)&&!layoutSelection.Contains(id))layoutSelection.Add(id);
    }
    void ClearDesktopDraft(){
        layoutDraft.Clear();layoutSizeDraft.Clear();layoutAddedDraft.Clear();layoutWallpaperDraft=null;
    }
    int DesktopDraftCount(){return layoutDraft.Keys.Union(layoutSizeDraft.Keys).Union(layoutAddedDraft).Count()+(layoutWallpaperDraft!=null?1:0);}
    void ForgetDesktopWidgetDraft(string id){
        layoutDraft.Remove(id);layoutSizeDraft.Remove(id);layoutSelection.Remove(id);layoutAddedDraft.Remove(id);
    }
    bool DesktopAnyPending(string id){return layoutDraft.ContainsKey(id)||layoutSizeDraft.ContainsKey(id)||layoutAddedDraft.Contains(id);}
    static bool ValidDesktopDimension(double d){return !Double.IsNaN(d)&&!Double.IsInfinity(d)&&d>0;}
    bool SetDesktopSizeDraft(string id,Size requested){
        if(!DesktopWidgetCanArrange(id)||!ValidDesktopDimension(requested.Width)||!ValidDesktopDimension(requested.Height))return false;
        var tile=tiles[id];
        var size=new Size(Math.Max(tile.MinWidth,Math.Min(tile.MaxWidth,requested.Width)),Math.Max(tile.MinHeight,Math.Min(tile.MaxHeight,requested.Height)));
        var actual=LayoutLiveTileSize(id);
        if(Math.Abs(actual.Width-size.Width)<.5&&Math.Abs(actual.Height-size.Height)<.5)return layoutSizeDraft.Remove(id);
        layoutSizeDraft[id]=size;return true;
    }
    static double DesktopSnap(double value,double origin,int step){
        return origin+Math.Round((value-origin)/Math.Max(1,step),MidpointRounding.AwayFromZero)*Math.Max(1,step);
    }
    static Point GridSnappedPoint(Point desired,Rect area,int step){
        return new Point(DesktopSnap(desired.X,area.Left,step),DesktopSnap(desired.Y,area.Top,step));
    }
    static double DesktopPositionInRange(double desired,double min,double max,double origin,int step,bool snap){
        double choice=Bound(desired,min,max);
        if(!snap||max<=min)return choice;
        var first=origin+Math.Ceiling((min-origin)/step)*step;
        var last=origin+Math.Floor((max-origin)/step)*step;
        return first>last?choice:Bound(DesktopSnap(choice,origin,step),first,last);
    }
    Point DesktopWidgetMapPoint(string id,Rect area,Point desired,bool snap){
        var size=LayoutTileSize(id);
        if(!snap)return LimitTilePosition(area,size,desired);
        double xGrip=Math.Min(36,Math.Min(size.Width,area.Width)),yGrip=Math.Min(36,Math.Min(size.Height,area.Height));
        double x=DesktopPositionInRange(desired.X,area.Left+xGrip-size.Width,area.Right-xGrip,area.Left,layoutGridStep,true);
        double y=DesktopPositionInRange(desired.Y,area.Top+yGrip-size.Height,area.Bottom-yGrip,area.Top,layoutGridStep,true);
        return new Point(x,y);
    }
    void MoveDesktopSelection(string anchor,Dictionary<string,Point> original,Rect area,Vector offset){
        if(!original.ContainsKey(anchor))return;
        var ids=original.Keys.Where(DesktopWidgetCanArrange).ToArray();
        if(ids.Length==0)return;
        var at=original[anchor];
        var minX=ids.Max(id=>{var size=LayoutTileSize(id);return area.Left+Math.Min(36,Math.Min(size.Width,area.Width))-size.Width-original[id].X;});
        var maxX=ids.Min(id=>{var size=LayoutTileSize(id);return area.Right-Math.Min(36,Math.Min(size.Width,area.Width))-original[id].X;});
        var minY=ids.Max(id=>{var size=LayoutTileSize(id);return area.Top+Math.Min(36,Math.Min(size.Height,area.Height))-size.Height-original[id].Y;});
        var maxY=ids.Min(id=>{var size=LayoutTileSize(id);return area.Bottom-Math.Min(36,Math.Min(size.Height,area.Height))-original[id].Y;});
        if(maxX<minX||maxY<minY)return;
        double dx=DesktopPositionInRange(at.X+offset.X,at.X+minX,at.X+maxX,area.Left,layoutGridStep,layoutSnapGrid)-at.X;
        double dy=DesktopPositionInRange(at.Y+offset.Y,at.Y+minY,at.Y+maxY,area.Top,layoutGridStep,layoutSnapGrid)-at.Y;
        foreach(string id in ids)SetLayoutDraft(id,new Point(original[id].X+dx,original[id].Y+dy));
    }
    int ApplyDesktopGridCommand(string command,Rect area){
        string[] group=layoutSelection.Where(DesktopWidgetCanArrange).ToArray();
        if(group.Length<(command=="snap"?1:2))return 0;
        var leader=LayoutTilePoint(group[0]);var leaderSize=LayoutTileSize(group[0]);
        bool horizontal=command=="left"||command=="width";
        bool position=command=="left"||command=="top";
        if(command=="snap"){
            foreach(var id in group)SetLayoutDraft(id,DesktopWidgetMapPoint(id,area,LayoutTilePoint(id),true));
            return group.Length;
        }
        if(position){
            double min=group.Max(id=>{
                var size=LayoutTileSize(id);return horizontal?area.Left+Math.Min(36,Math.Min(size.Width,area.Width))-size.Width:
                    area.Top+Math.Min(36,Math.Min(size.Height,area.Height))-size.Height;
            });
            double max=group.Min(id=>{
                var size=LayoutTileSize(id);return horizontal?area.Right-Math.Min(36,Math.Min(size.Width,area.Width)):
                    area.Bottom-Math.Min(36,Math.Min(size.Height,area.Height));
            });
            double line=DesktopPositionInRange(horizontal?leader.X:leader.Y,min,max,horizontal?area.Left:area.Top,layoutGridStep,layoutSnapGrid);
            foreach(string id in group){
                var current=LayoutTilePoint(id);
                SetLayoutDraft(id,LimitTilePosition(area,LayoutTileSize(id),horizontal?new Point(line,current.Y):new Point(current.X,line)));
            }
        }else if(command=="width"||command=="height"){
            double minimum=group.Max(id=>horizontal?tiles[id].MinWidth:tiles[id].MinHeight);
            double maximum=group.Min(id=>horizontal?tiles[id].MaxWidth:tiles[id].MaxHeight);
            if(maximum<minimum)return 0;
            double size=DesktopPositionInRange(horizontal?leaderSize.Width:leaderSize.Height,minimum,maximum,0,layoutGridStep,layoutSnapGrid);
            foreach(string id in group){
                var previous=LayoutTileSize(id);
                SetDesktopSizeDraft(id,horizontal?new Size(size,previous.Height):new Size(previous.Width,size));
                SetLayoutDraft(id,LimitTilePosition(area,LayoutTileSize(id),LayoutTilePoint(id)));
            }
        }else return 0;
        return group.Length;
    }
    static Brush DesktopGridInk(Size map,Rect area,int step){
        double unit=map.Width/area.Width;
        var ink=new DrawingGroup();var subtle=new Pen(ColorBrush("#998A9DB1"),.65);var strong=new Pen(ColorBrush("#B5E5F2FB"),.85);
        using(var dc=ink.Open()){
            int stride=step*4;
            if(unit*step>=4){
                for(int i=step;i<area.Width;i+=step){double x=i*unit;dc.DrawLine(i%stride==0?strong:subtle,new Point(x,0),new Point(x,map.Height));}
                for(int i=step;i<area.Height;i+=step){double y=i*unit;dc.DrawLine(i%stride==0?strong:subtle,new Point(0,y),new Point(map.Width,y));}
            }else{
                for(int i=stride;i<area.Width;i+=stride){double x=i*unit;dc.DrawLine(strong,new Point(x,0),new Point(x,map.Height));}
                for(int i=stride;i<area.Height;i+=stride){double y=i*unit;dc.DrawLine(strong,new Point(0,y),new Point(map.Width,y));}
            }
        }
        ink.Freeze();
        var drawing=new DrawingBrush(ink){Stretch=Stretch.None,AlignmentX=AlignmentX.Left,AlignmentY=AlignmentY.Top,
            Viewbox=new Rect(0,0,map.Width,map.Height),ViewboxUnits=BrushMappingMode.Absolute,
            Viewport=new Rect(0,0,map.Width,map.Height),ViewportUnits=BrushMappingMode.Absolute};
        drawing.Freeze();return drawing;
    }
    void CheckDesktopGrid(){
        ShowStudioPlacements();
        var dock=StudioTestChildren(studioContent).OfType<Border>().Single(x=>x.Name=="DesktopMapSidebar");
        var overlay=StudioTestChildren(studioContent).OfType<Border>().Single(x=>x.Name=="DesktopMapGrid");
        var expand=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapExpand");
        var gridToggle=StudioTestChildren(studioContent).OfType<CheckBox>().Single(x=>x.Name=="DesktopGridVisible");
        var magnet=StudioTestChildren(studioContent).OfType<CheckBox>().Single(x=>x.Name=="DesktopGridMagnet");
        bool beforeExpanded=layoutExpanded,beforeGrid=layoutShowGrid,beforeSnap=layoutSnapGrid;
        expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(dock.Visibility==(beforeExpanded?Visibility.Visible:Visibility.Collapsed)&&
            StudioTestChildren(studioContent).OfType<Button>().Any(x=>x.Name=="DesktopGridCommand_width"),"Expanded desktop map leaves its layout actions available");
        expand.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        gridToggle.IsChecked=true;magnet.IsChecked=false;
        CheckStudio(overlay.Visibility==Visibility.Visible&&overlay.Background is DrawingBrush&&!layoutSnapGrid,"Grid visibility and drag magnet are independent");
        gridToggle.IsChecked=beforeGrid;magnet.IsChecked=beforeSnap;
        var area=new Rect(-1280,-160,3200,1320);
        var at=GridSnappedPoint(new Point(-877,-101),area,16);
        CheckStudio(at==new Point(-880,-96),"Desktop magnet measures from the negative virtual origin");
        var first=p.Layout["clock"];var second=p.Layout["weather"];
        bool firstVisible=first.Visible,secondVisible=second.Visible,firstLocked=first.Locked,secondLocked=second.Locked;
        var beforeFirst=LayoutLiveTileSize("clock");var beforeSecond=LayoutLiveTileSize("weather");
        var oldMoves=layoutDraft.ToArray();var oldSizes=layoutSizeDraft.ToArray();var oldSelection=layoutSelection.ToArray();
        bool oldSnap=layoutSnapGrid;
        try{
            ClearDesktopDraft();layoutSelection.Clear();layoutSnapGrid=true;
            first.Visible=second.Visible=true;first.Locked=second.Locked=false;
            SetLayoutDraft("clock",new Point(-877,110));SetLayoutDraft("weather",new Point(240,330));
            SetDesktopSelection("clock",true);SetDesktopSelection("weather",true);
            CheckStudio(ApplyDesktopGridCommand("left",area)==2&&LayoutTilePoint("clock").X==-880&&LayoutTilePoint("weather").X==-880,
                "Align left uses the first selected widget and keeps both coordinates identical");
            CheckStudio(ApplyDesktopGridCommand("top",area)==2&&LayoutTilePoint("clock").Y==LayoutTilePoint("weather").Y,
                "Align top works across negative and positive desktop positions");
            CheckStudio(ApplyDesktopGridCommand("width",area)==2&&LayoutTileSize("clock").Width==LayoutTileSize("weather").Width&&
                ApplyDesktopGridCommand("height",area)==2&&LayoutTileSize("clock").Height==LayoutTileSize("weather").Height,
                "Equal dimensions honor both widgets' minimum size");
            CheckStudio(LayoutLiveTileSize("clock")==beforeFirst&&LayoutLiveTileSize("weather")==beforeSecond,
                "Size commands are staged without changing the desktop");
            second.Locked=true;CheckStudio(ApplyDesktopGridCommand("left",area)==0&&!SetDesktopSizeDraft("weather",new Size(600,400)),
                "Group commands ignore locked widgets");
        }finally{
            first.Visible=firstVisible;first.Locked=firstLocked;second.Visible=secondVisible;second.Locked=secondLocked;
            ClearDesktopDraft();foreach(var pair in oldMoves)layoutDraft[pair.Key]=pair.Value;foreach(var pair in oldSizes)layoutSizeDraft[pair.Key]=pair.Value;
            layoutSelection.Clear();layoutSelection.AddRange(oldSelection);layoutSnapGrid=oldSnap;
        }
    }
}
