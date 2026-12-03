using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;

public partial class Desk {
    readonly Dictionary<string,Size> layoutSizeDraft=new Dictionary<string,Size>();
    readonly List<string> layoutSelection=new List<string>();
    bool layoutExpanded,layoutShowGrid,layoutSnapGrid=true,layoutSnapEdges=true;
    double layoutMapZoom=1;
    const double DesktopEdgeTolerancePixels=7;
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
        layoutDraft.Clear();layoutSizeDraft.Clear();layoutAddedDraft.Clear();layoutWallpaperDraft=null;DiscardPersonalMapSnapshot();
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
    struct DesktopEdgeMatch {
        public readonly double Offset;
        public readonly double? Guide;
        public DesktopEdgeMatch(double offset,double? guide){Offset=offset;Guide=guide;}
    }
    static DesktopEdgeMatch NearestDesktopEdge(IEnumerable<Rect> group,IEnumerable<Rect> references,double offset,double crossOffset,
        double minimum,double maximum,double tolerance,double crossTolerance,bool horizontal){
        double best=tolerance+.00001,choice=offset;
        double? guide=null;
        foreach(var moving in group)foreach(var fixedBox in references){
            double movingCrossStart=(horizontal?moving.Top:moving.Left)+crossOffset,movingCrossEnd=(horizontal?moving.Bottom:moving.Right)+crossOffset;
            double fixedCrossStart=horizontal?fixedBox.Top:fixedBox.Left,fixedCrossEnd=horizontal?fixedBox.Bottom:fixedBox.Right;
            if(movingCrossStart>fixedCrossEnd+crossTolerance||movingCrossEnd<fixedCrossStart-crossTolerance)continue;
            double a=horizontal?moving.Left:moving.Top,b=horizontal?moving.Right:moving.Bottom;
            double c=horizontal?fixedBox.Left:fixedBox.Top,d=horizontal?fixedBox.Right:fixedBox.Bottom;
            foreach(double source in new[]{a,b})foreach(double target in new[]{c,d}){
                double snapped=target-source,distance=Math.Abs(snapped-offset);
                if(snapped<minimum-.00001||snapped>maximum+.00001||distance>=best)continue;
                best=distance;choice=snapped;guide=target;
            }
        }
        return new DesktopEdgeMatch(choice,guide);
    }
    static double DesktopDragOffset(DesktopEdgeMatch edge,double originPosition,double min,double max,double virtualOrigin,int step,bool snapGrid){
        if(edge.Guide.HasValue)return edge.Offset;
        return DesktopPositionInRange(originPosition+edge.Offset,originPosition+min,originPosition+max,virtualOrigin,step,snapGrid)-originPosition;
    }
    static Rect[] DesktopMonitorRects(Rect area){
        try{
            var screens=System.Windows.Forms.Screen.AllScreens.Select(screen=>screen.Bounds).ToArray();
            if(screens.Length>0){
                int left=screens.Min(x=>x.Left),top=screens.Min(x=>x.Top);
                int right=screens.Max(x=>x.Right),bottom=screens.Max(x=>x.Bottom);
                if(right>left&&bottom>top){
                    double x=area.Width/(right-left),y=area.Height/(bottom-top);
                    return screens.Select(screen=>new Rect(area.Left+(screen.Left-left)*x,area.Top+(screen.Top-top)*y,screen.Width*x,screen.Height*y)).ToArray();
                }
            }
        }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
        return new[]{area};
    }
    Point? MoveDesktopSelection(string anchor,Dictionary<string,Point> original,Rect area,Vector offset,
        Rect[] monitors,double horizontalPixelsPerUnit,double verticalPixelsPerUnit){
        if(!original.ContainsKey(anchor))return null;
        var ids=original.Keys.Where(DesktopWidgetCanArrange).ToArray();
        if(ids.Length==0)return null;
        var at=original[anchor];
        var minX=ids.Max(id=>{var size=LayoutTileSize(id);return area.Left+Math.Min(36,Math.Min(size.Width,area.Width))-size.Width-original[id].X;});
        var maxX=ids.Min(id=>{var size=LayoutTileSize(id);return area.Right-Math.Min(36,Math.Min(size.Width,area.Width))-original[id].X;});
        var minY=ids.Max(id=>{var size=LayoutTileSize(id);return area.Top+Math.Min(36,Math.Min(size.Height,area.Height))-size.Height-original[id].Y;});
        var maxY=ids.Min(id=>{var size=LayoutTileSize(id);return area.Bottom-Math.Min(36,Math.Min(size.Height,area.Height))-original[id].Y;});
        if(maxX<minX||maxY<minY)return null;
        var matchX=new DesktopEdgeMatch(offset.X,null);var matchY=new DesktopEdgeMatch(offset.Y,null);
        if(layoutSnapEdges){
            var group=ids.Select(id=>new Rect(original[id],LayoutTileSize(id))).ToArray();
            var candidates=tiles.Keys.Where(id=>DesktopMapVisible(id)&&!original.ContainsKey(id)).Select(id=>new Rect(LayoutTilePoint(id),LayoutTileSize(id)))
                .Concat(monitors??new[]{area}).ToArray();
            double tx=DesktopEdgeTolerancePixels/Math.Max(.02,horizontalPixelsPerUnit),ty=DesktopEdgeTolerancePixels/Math.Max(.02,verticalPixelsPerUnit);
            matchX=NearestDesktopEdge(group,candidates,offset.X,offset.Y,minX,maxX,tx,ty,true);
            matchY=NearestDesktopEdge(group,candidates,offset.Y,matchX.Offset,minY,maxY,ty,tx,false);
        }
        double dx=DesktopDragOffset(matchX,at.X,minX,maxX,area.Left,layoutGridStep,layoutSnapGrid);
        double dy=DesktopDragOffset(matchY,at.Y,minY,maxY,area.Top,layoutGridStep,layoutSnapGrid);
        foreach(string id in ids)SetLayoutDraft(id,new Point(original[id].X+dx,original[id].Y+dy));
        return matchX.Guide.HasValue||matchY.Guide.HasValue?new Point(matchX.Guide??Double.NaN,matchY.Guide??Double.NaN):(Point?)null;
    }
    static Point DesktopZoomAnchor(Point pointer,Size oldView,Size oldMap,Point scroll,Size newView,Size newMap){
        double oldPadX=Math.Max(0,(oldView.Width-oldMap.Width)*.5),oldPadY=Math.Max(0,(oldView.Height-oldMap.Height)*.5);
        double newPadX=Math.Max(0,(newView.Width-newMap.Width)*.5),newPadY=Math.Max(0,(newView.Height-newMap.Height)*.5);
        double x=(pointer.X+scroll.X-oldPadX)/Math.Max(1,oldMap.Width),y=(pointer.Y+scroll.Y-oldPadY)/Math.Max(1,oldMap.Height);
        return new Point(Bound(newPadX+x*newMap.Width-pointer.X,0,Math.Max(0,newMap.Width-newView.Width)),
            Bound(newPadY+y*newMap.Height-pointer.Y,0,Math.Max(0,newMap.Height-newView.Height)));
    }
    ScrollViewer CreateDesktopMapViewport(Canvas map,Size size,Action<double> scaleChanged,out Action<double> centerZoom){
        var transform=new ScaleTransform(1,1);map.LayoutTransform=transform;map.HorizontalAlignment=HorizontalAlignment.Center;map.VerticalAlignment=VerticalAlignment.Center;
        var center=new Grid{Background=StudioNeutral};center.Children.Add(map);
        var scroll=new ScrollViewer{Name="DesktopMapViewport",Content=center,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch,
            CanContentScroll=false,Focusable=true,PanningMode=PanningMode.None};
        double fit=1;bool sizing=false,zooming=false;double cachedWidth=0,cachedHeight=0;
        Func<Size> view=()=>new Size(scroll.ViewportWidth>0?scroll.ViewportWidth:Math.Max(0,scroll.ActualWidth),
            scroll.ViewportHeight>0?scroll.ViewportHeight:Math.Max(0,scroll.ActualHeight));
        Action rescale=()=>{
            var viewport=view();if(viewport.Width<=2||viewport.Height<=2)return;
            cachedWidth=viewport.Width;cachedHeight=viewport.Height;
            center.MinWidth=viewport.Width;center.MinHeight=viewport.Height;
            fit=Math.Min(viewport.Width/size.Width,viewport.Height/size.Height);
            double scale=Math.Max(.04,fit*layoutMapZoom);
            if(Math.Abs(transform.ScaleX-scale)>.0005){transform.ScaleX=transform.ScaleY=scale;scaleChanged(scale);}
        };
        Action enqueue=()=>{
            if(sizing||zooming)return;sizing=true;
            scroll.Dispatcher.BeginInvoke(new Action(()=>{sizing=false;rescale();}),DispatcherPriority.Loaded);
        };
        scroll.SizeChanged+=(sender,args)=>enqueue();scroll.Loaded+=(sender,args)=>enqueue();
        scroll.ScrollChanged+=(sender,args)=>{
            if(Math.Abs(args.ViewportWidth-cachedWidth)>.5||Math.Abs(args.ViewportHeight-cachedHeight)>.5)enqueue();
        };
        Action<double,Point> doZoom=(requested,pointer)=>{
            double next=Bound(requested,.67,6);
            if(Math.Abs(next-layoutMapZoom)<.00001)return;
            var oldView=view();double oldScale=transform.ScaleX;var oldOffset=new Point(scroll.HorizontalOffset,scroll.VerticalOffset);
            layoutMapZoom=next;zooming=true;
            try{
                if(oldView.Width>2&&oldView.Height>2){
                    rescale();scroll.UpdateLayout();rescale();scroll.UpdateLayout();
                    var newView=view();double newScale=transform.ScaleX;
                    var anchored=DesktopZoomAnchor(pointer,oldView,new Size(size.Width*oldScale,size.Height*oldScale),oldOffset,
                        newView,new Size(size.Width*newScale,size.Height*newScale));
                    scroll.ScrollToHorizontalOffset(anchored.X);scroll.ScrollToVerticalOffset(anchored.Y);
                }
                else scaleChanged(oldScale);
            }finally{zooming=false;enqueue();}
        };
        centerZoom=target=>{var viewport=view();doZoom(target,new Point(viewport.Width*.5,viewport.Height*.5));};
        scroll.PreviewMouseWheel+=(sender,args)=>{
            if((Keyboard.Modifiers&ModifierKeys.Control)==0)return;
            doZoom(layoutMapZoom*Math.Pow(1.24,args.Delta/120.0),args.GetPosition(scroll));args.Handled=true;
        };
        bool panning=false,space=false;MouseButton panButton=MouseButton.Middle;Point panStart=new Point(),panOffset=new Point();
        Action finish=()=>{
            if(!panning)return;panning=false;scroll.Cursor=null;if(scroll.IsMouseCaptured)scroll.ReleaseMouseCapture();
        };
        scroll.PreviewKeyDown+=(sender,args)=>{if(args.Key==Key.Space&&(Keyboard.Modifiers&ModifierKeys.Control)==0){space=true;args.Handled=true;}};
        scroll.PreviewKeyUp+=(sender,args)=>{if(args.Key==Key.Space)space=false;};
        scroll.LostKeyboardFocus+=(sender,args)=>{if(!scroll.IsKeyboardFocusWithin)space=false;};
        scroll.PreviewMouseDown+=(sender,args)=>{
            if(args.ChangedButton!=MouseButton.Middle&&(args.ChangedButton!=MouseButton.Left||!(space||Keyboard.IsKeyDown(Key.Space))))return;
            panning=true;panButton=args.ChangedButton;panStart=args.GetPosition(scroll);panOffset=new Point(scroll.HorizontalOffset,scroll.VerticalOffset);
            scroll.Focus();scroll.Cursor=Cursors.SizeAll;scroll.CaptureMouse();args.Handled=true;
        };
        scroll.PreviewMouseMove+=(sender,args)=>{
            if(!panning)return;
            if((panButton==MouseButton.Middle?args.MiddleButton:args.LeftButton)!=MouseButtonState.Pressed){finish();return;}
            var delta=args.GetPosition(scroll)-panStart;
            scroll.ScrollToHorizontalOffset(panOffset.X-delta.X);scroll.ScrollToVerticalOffset(panOffset.Y-delta.Y);args.Handled=true;
        };
        scroll.PreviewMouseUp+=(sender,args)=>{if(panning&&args.ChangedButton==panButton){finish();args.Handled=true;}};
        scroll.LostMouseCapture+=(sender,args)=>{if(ReferenceEquals(args.OriginalSource,scroll)){panning=false;scroll.Cursor=null;}};
        scroll.Unloaded+=(sender,args)=>{space=false;finish();};
        return scroll;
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
    static Brush DesktopGridInk(Size map,Rect area,int step,double zoom){
        double unit=map.Width/area.Width;
        var ink=new DrawingGroup();double weight=1/Math.Max(.17,zoom);
        var subtle=new Pen(ColorBrush("#9698AEC4"),.7*weight);var strong=new Pen(ColorBrush("#CDE5F2FB"),.9*weight);
        using(var dc=ink.Open()){
            int stride=step*4;
            if(unit*step*zoom>=5){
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
        var viewer=StudioTestChildren(studioContent).OfType<ScrollViewer>().Single(x=>x.Name=="DesktopMapViewport");
        var zoom=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapZoomIn");
        var fit=StudioTestChildren(studioContent).OfType<Button>().Single(x=>x.Name=="DesktopMapZoomFit");
        var edgeToggle=StudioTestChildren(studioContent).OfType<CheckBox>().Single(x=>x.Name=="DesktopEdgeMagnet");
        double savedZoom=layoutMapZoom;bool savedEdges=layoutSnapEdges;
        layoutMapZoom=1;zoom.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        CheckStudio(layoutMapZoom>1&&viewer.HorizontalScrollBarVisibility==ScrollBarVisibility.Auto&&viewer.VerticalScrollBarVisibility==ScrollBarVisibility.Auto,
            "My Widgets zoom controls use a pannable viewport");
        fit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));CheckStudio(layoutMapZoom==1,"Fit resets the zoom ratio");
        edgeToggle.IsChecked=false;CheckStudio(!layoutSnapEdges&&layoutSnapGrid==beforeSnap,"Edge snap can be turned off separately");
        edgeToggle.IsChecked=savedEdges;layoutMapZoom=savedZoom;
        var pan=DesktopZoomAnchor(new Point(123,68),new Size(300,200),new Size(300,150),new Point(),new Size(300,200),new Size(600,300));
        CheckStudio(Math.Abs(pan.X-123)<.0001&&Math.Abs(pan.Y-18)<.0001,"Zoom keeps the same point under the cursor across centering and scroll offsets");
        var moving=new[]{new Rect(-960,-40,120,56)};var targets=new[]{new Rect(-784,-45,60,55)};
        var direct=NearestDesktopEdge(moving,targets,53,0,-200,300,DesktopEdgeTolerancePixels,DesktopEdgeTolerancePixels,true);
        CheckStudio(direct.Guide==-784&&direct.Offset==56&&DesktopDragOffset(direct,-960,-200,300,-1280,16,true)==56,
            "A widget edge snaps exactly on negative coordinates without subsequent grid rounding");
        foreach(double scale in new[]{.5,2.0}){
            double tolerance=DesktopEdgeTolerancePixels/scale;
            var near=NearestDesktopEdge(moving,targets,56+3/scale,0,-200,300,tolerance,tolerance,true);
            var far=NearestDesktopEdge(moving,targets,56+11/scale,0,-200,300,tolerance,tolerance,true);
            CheckStudio(near.Guide==-784&&far.Guide==null,"Edge attraction is measured in screen pixels at any zoom");
        }
        var remote=NearestDesktopEdge(moving,new[]{new Rect(-784,300,60,55)},53,0,-200,300,7,7,true);
        CheckStudio(remote.Guide==null,"Unrelated widget edges far away on the other axis do not magnetize");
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
            var start=new[]{"clock","weather"}.ToDictionary(id=>id,LayoutTilePoint);
            layoutSnapEdges=false;
            MoveDesktopSelection("clock",start,area,new Vector(32,32),new[]{area},1,1);
            CheckStudio((LayoutTilePoint("weather")-LayoutTilePoint("clock"))==(start["weather"]-start["clock"]),
                "Group drag keeps offsets rather than separately rounding widgets");
            layoutSnapEdges=savedEdges;
            SetLayoutDraft("clock",start["clock"]);SetLayoutDraft("weather",start["weather"]);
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
            layoutSelection.Clear();layoutSelection.AddRange(oldSelection);layoutSnapGrid=oldSnap;layoutMapZoom=savedZoom;layoutSnapEdges=savedEdges;
        }
    }
}
