using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

public partial class Desk {
    // Keep Explorer in charge of its own icons, drag targets and wallpaper. The Slot
    // window remains a geometry/appearance model; a passive child displays only its art.
    const string CanvasIconsFlag="canvas-below-icons";
    const int ZoneLayered=0x80000,ZoneNoRedirection=0x200000,ZoneChild=0x40000000;
    readonly Dictionary<Window,ZoneSurface> zoneSurfaces=new Dictionary<Window,ZoneSurface>();
    readonly DispatcherTimer zoneWatch=new DispatcherTimer {Interval=TimeSpan.FromSeconds(2)};

    [StructLayout(LayoutKind.Sequential)] struct ZoneRect {public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] struct ZonePoint {public int X,Y;}
    [DllImport("user32",EntryPoint="GetWindowRect")] static extern bool ZoneWindowRect(IntPtr window,out ZoneRect rect);
    [DllImport("user32",EntryPoint="ScreenToClient")] static extern bool ZoneScreenToClient(IntPtr window,ref ZonePoint point);
    [DllImport("user32",EntryPoint="IsWindow")] static extern bool ZoneWindowExists(IntPtr window);
    [DllImport("user32")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr window);
    [DllImport("user32")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr value);

    struct ZoneHost {
        public IntPtr Parent,Icons;
        public ZoneHost(IntPtr parent,IntPtr icons){Parent=parent;Icons=icons;}
    }
    sealed class ZoneSurface : IDisposable {
        public HwndSource Source;
        public IntPtr Parent;
        public UIElement Visual;
        public bool DisposePending;
        public void Dispose(){if(Source!=null&&!Source.IsDisposed)Source.Dispose();}
    }

    static bool PanelPrefersIconLayer(Placement pos){
        bool enabled;
        return pos.Extra==null||pos.Extra.Flags==null||!pos.Extra.Flags.TryGetValue(CanvasIconsFlag,out enabled)||enabled;
    }
    static bool PanelBelowIcons(Placement pos){return !pos.AlwaysOnTop&&PanelPrefersIconLayer(pos);}
    void ZoneWatchTick(){
        var host=FindZoneHost();if(host.Parent==IntPtr.Zero&&zoneSurfaces.Count==0)return;var after=host.Icons;
        foreach(var entry in tiles){
            if(WidgetKind(entry.Key)!=CanvasPanelId||!entry.Value.IsVisible||entry.Value.WindowState==WindowState.Minimized||
                !PanelBelowIcons(p.Layout[entry.Key]))continue;
            ZoneSurface zone;
            if(!zoneSurfaces.TryGetValue(entry.Value,out zone)||zone.DisposePending||zone.Parent!=host.Parent||
                !ZoneChildOf(zone.Source.Handle,host.Parent)||GetWindow(zone.Source.Handle,3)!=after){SyncDesktop();return;}
            after=zone.Source.Handle;
        }
    }

    static bool ZoneChildOf(IntPtr child,IntPtr parent){
        return child!=IntPtr.Zero&&ZoneWindowExists(child)&&GetAncestor(child,1)==parent;
    }
    static IntPtr ZoneFindChild(IntPtr parent,string className,uint shellPid){
        var hwnd=GetTopWindow(parent);
        for(int i=0;i<256&&hwnd!=IntPtr.Zero;i++,hwnd=GetWindow(hwnd,2)){
            uint pid;
            if(DesktopWindowClass(hwnd)==className&&GetWindowThreadProcessId(hwnd,out pid)!=0&&pid==shellPid)return hwnd;
        }
        return IntPtr.Zero;
    }
    static ZoneHost FindZoneHost(){
        var shell=GetShellWindow();uint shellPid;
        if(!IsDesktop(shell)||GetWindowThreadProcessId(shell,out shellPid)==0)return new ZoneHost();
        var icons=ZoneFindChild(shell,"SHELLDLL_DefView",shellPid);
        if(icons!=IntPtr.Zero&&(GetWindowLong(shell,-20)&ZoneNoRedirection)!=0&&
            (GetWindowLong(icons,-20)&ZoneLayered)!=0)
            return new ZoneHost(shell,icons); // Windows 11 raised desktop: between icon view and wallpaper.
        // Classic shell: a separate wallpaper WorkerW can already be present behind the icon host.
        // Never send undocumented requests to create it or reorder any Explorer window.
        bool passedIcons=false;
        int scanned=0;
        for(var hwnd=GetTopWindow(IntPtr.Zero);hwnd!=IntPtr.Zero&&scanned++<512;hwnd=GetWindow(hwnd,2)){
            if(!IsDesktop(hwnd)||!IsWindowVisible(hwnd))continue;
            if(ZoneFindChild(hwnd,"SHELLDLL_DefView",shellPid)!=IntPtr.Zero){passedIcons=true;continue;}
            if(!passedIcons||DesktopWindowClass(hwnd)!="WorkerW")continue;
            ZoneRect bounds;
            if(ZoneWindowRect(hwnd,out bounds)&&bounds.Right-bounds.Left>=64&&bounds.Bottom-bounds.Top>=64)
                return new ZoneHost(hwnd,IntPtr.Zero);
        }
        return new ZoneHost();
    }
    static ZoneSurface CreateZoneSurface(ZoneHost host,UIElement visual){
        IntPtr prior=IntPtr.Zero;HwndSource source=null;
        try{
            try{
                var dpi=GetWindowDpiAwarenessContext(host.Parent);
                if(dpi!=IntPtr.Zero)prior=SetThreadDpiAwarenessContext(dpi);
            }catch(EntryPointNotFoundException){}
            var parameters=new HwndSourceParameters("SlotDesktopZone",1,1){
                ParentWindow=host.Parent,WindowStyle=ZoneChild,
                ExtendedWindowStyle=0x08000000|CanvasMousePassthrough,
                UsesPerPixelTransparency=true
            };
            source=new HwndSource(parameters);
            if(!ZoneChildOf(source.Handle,host.Parent)||(GetWindowLong(source.Handle,-20)&ZoneLayered)==0){
                source.Dispose();return null;
            }
            source.RootVisual=new Border {IsHitTestVisible=false,
                Background=new VisualBrush(visual){AutoLayoutContent=false,Stretch=Stretch.Fill}};
            return new ZoneSurface {Source=source,Parent=host.Parent,Visual=visual};
        }catch(InvalidOperationException){if(source!=null)source.Dispose();return null;}
        catch(System.ComponentModel.Win32Exception){if(source!=null)source.Dispose();return null;}
        finally{if(prior!=IntPtr.Zero)SetThreadDpiAwarenessContext(prior);}
    }
    static bool PositionZoneSurface(ZoneSurface zone,IntPtr after,ZoneRect bounds){
        var hwnd=zone.Source.Handle;
        var origin=new ZonePoint {X=bounds.Left,Y=bounds.Top};
        if(!ZoneScreenToClient(zone.Parent,ref origin))return false;
        int width=bounds.Right-bounds.Left,height=bounds.Bottom-bounds.Top;
        if(width<=0||height<=0||width>16384||height>16384)return false;
        ZoneRect previous;
        bool ordered=GetWindow(hwnd,3)==after; // GW_HWNDPREV, same parent only
        if(ordered&&IsWindowVisible(hwnd)&&ZoneWindowRect(hwnd,out previous)&&
            previous.Left==bounds.Left&&previous.Top==bounds.Top&&previous.Right==bounds.Right&&previous.Bottom==bounds.Bottom)return true;
        return SetWindowPos(hwnd,after,origin.X,origin.Y,width,height,0x0010|0x0040); // NOACTIVATE | SHOWWINDOW
    }
    void RemoveZoneSurface(Window window){
        ZoneSurface old;
        if(!zoneSurfaces.TryGetValue(window,out old))return;
        zoneSurfaces.Remove(window);old.Dispose();
        window.Opacity=1;
        SwitchStyle(window);
    }
    bool SyncZonePanel(string id,Window window,Placement pos,ZoneHost host,ref IntPtr after){
        if(WidgetKind(id)!=CanvasPanelId)return false;
        if(!PanelBelowIcons(pos)||!pos.Visible||!window.IsVisible||window.WindowState==WindowState.Minimized||
            WidgetsSuppressed||host.Parent==IntPtr.Zero){
            RemoveZoneSurface(window);RefreshWidgetPointerSurface(id,window,pos);return false;
        }
        ZoneRect bounds;
        if(!ZoneWindowRect(new WindowInteropHelper(window).Handle,out bounds)){RemoveZoneSurface(window);return false;}
        var visual=(UIElement)window.Content;ZoneSurface surface;
        if(zoneSurfaces.TryGetValue(window,out surface)&&
            (surface.DisposePending||surface.Parent!=host.Parent||surface.Source.IsDisposed||!ZoneChildOf(surface.Source.Handle,host.Parent)||
             !Object.ReferenceEquals(surface.Visual,visual))){
            RemoveZoneSurface(window);surface=null;
        }
        if(surface==null){
            surface=CreateZoneSurface(host,visual);
            if(surface==null)return false;
            zoneSurfaces.Add(window,surface);
            surface.Source.Disposed+=(s,e)=>{surface.DisposePending=true;QueueDesktopSync();};
        }
        if(!PositionZoneSurface(surface,after,bounds)){RemoveZoneSurface(window);RefreshWidgetPointerSurface(id,window,pos);return false;}
        after=surface.Source.Handle;
        if(window.Topmost)window.Topmost=false;
        if(window.Opacity!=0){window.Opacity=0;SwitchStyle(window);RefreshWidgetPointerSurface(id,window,pos);}
        return true;
    }
    static void RunNativeZoneSmoke(string path){
        if(!System.IO.Path.IsPathRooted(path))return;
        Window original=null;
        try{
            var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var host=FindZoneHost();
            if(host.Parent==IntPtr.Zero)throw new InvalidOperationException("No compatible Explorer desktop in this session.");
            // Exercise the same native surface used by a panel, without reading or changing the profile.
            var art=new Border {Background=new SolidColorBrush(Color.FromArgb(179,31,119,197))};
            original=new Window {ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,Opacity=0,Width=40,Height=32,Left=24,Top=24,Content=art,Background=Brushes.Transparent};
            original.Show();original.UpdateLayout();
            using(var zone=CreateZoneSurface(host,art)){
                if(zone==null)throw new InvalidOperationException("The child surface was not layered.");
                ZoneRect bounds;
                if(!ZoneWindowRect(new WindowInteropHelper(original).Handle,out bounds)||!PositionZoneSurface(zone,host.Icons,bounds))
                    throw new InvalidOperationException("Could not place surface on shell desktop.");
                var handle=zone.Source.Handle;
                if(!ZoneChildOf(handle,host.Parent)||GetWindow(handle,3)!=host.Icons||
                    (GetWindowLong(handle,-20)&(ZoneLayered|CanvasMousePassthrough))!=(ZoneLayered|CanvasMousePassthrough))
                    throw new InvalidOperationException("Icon depth or mouse passthrough not preserved.");
                var root=(FrameworkElement)zone.Source.RootVisual;
                root.UpdateLayout();
                // Confirm that the real rendering root has the original panel color and partial alpha.
                var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(40,32,96,96,PixelFormats.Pbgra32);
                bitmap.Render(root);byte[] pixel=new byte[4];
                bitmap.CopyPixels(new Int32Rect(16,12,1,1),pixel,4,0);
                if(pixel[3]<170||pixel[3]>190||pixel[0]<130||pixel[0]>144)
                    throw new InvalidOperationException("Panel lost its visible color or transparency.");
                int shellLeft=bounds.Left;
                bounds.Left+=11;bounds.Right+=11;
                ZoneRect moved;
                if(!PositionZoneSurface(zone,host.Icons,bounds)||!ZoneWindowRect(handle,out moved)||moved.Left!=shellLeft+11)
                    throw new InvalidOperationException("Panel position did not follow its source.");
            }
            var ordinary=new Window{ShowActivated=false,ShowInTaskbar=false,AllowsTransparency=true,WindowStyle=WindowStyle.None,
                ResizeMode=ResizeMode.NoResize,Opacity=0,Width=40,Height=32,Left=24,Top=24,Background=Brushes.Transparent};
            try{
                ordinary.Show();
                var appHwnd=new WindowInteropHelper(ordinary).Handle;
                var widgetHwnd=new WindowInteropHelper(original).Handle;
                // Recreate old behavior (topmost on Explorer focus), then apply the real depth policy.
                original.Topmost=true;
                var desktopFocus=WidgetDesktopMode(true,false,true,false);
                original.Topmost=WidgetTopmost(false,original.IsVisible,false);
                if(!desktopFocus||original.Topmost||!PlaceWidgetBelow(widgetHwnd,appHwnd)||
                    GetWindow(widgetHwnd,3)!=appHwnd||(GetWindowLong(widgetHwnd,-20)&WidgetExTopmost)!=0)
                    throw new InvalidOperationException("Clicking Explorer must leave an unpinned widget behind a normal app.");
                // Surrogate for Explorer moving its desktop surface ahead of an ordinary widget.
                // No key injection, foreground activation, or changes to the real desktop are needed.
                var previousForeground=GetForegroundWindow();
                ShowWindow(widgetHwnd,7); // SW_SHOWMINNOACTIVE
                if(!IsIconic(widgetHwnd))throw new InvalidOperationException("Win+D fixture did not minimize.");
                RestoreDesktopWidget(widgetHwnd);
                if(IsIconic(widgetHwnd)||!IsWindowVisible(widgetHwnd)||GetForegroundWindow()!=previousForeground)
                    throw new InvalidOperationException("Desktop restore must show the widget without taking focus.");
                if(!PlaceWidgetBelow(widgetHwnd,appHwnd)||!PlaceWidgetOnDesktop(widgetHwnd,appHwnd)||
                    !IsAboveDesktopSurface(widgetHwnd,appHwnd)||(GetWindowLong(widgetHwnd,-20)&WidgetExTopmost)!=0)
                    throw new InvalidOperationException("Show Desktop must lift the widget above the shell without pinning it.");
                if(!PlaceWidgetBelow(widgetHwnd,appHwnd)||GetWindow(widgetHwnd,3)!=appHwnd)
                    throw new InvalidOperationException("A returning app must cover an unpinned widget again.");
            }finally{ordinary.Close();}
            System.IO.File.WriteAllText(path,"PASS actual Explorer icon layer, transparency, movement and Win+D native minimize, no-activate restore, and widget/app depth");
        }catch(Exception e){
            System.IO.File.WriteAllText(path,"FAIL "+e);
            Environment.ExitCode=1;
        }finally{if(original!=null)original.Close();}
    }
    void WatchZoneWindow(string id,Window window){
        if(WidgetKind(id)!=CanvasPanelId||IsDesignSelfTest)return;
        window.LocationChanged+=(s,e)=>QueueDesktopSync();
        window.SizeChanged+=(s,e)=>QueueDesktopSync();
        window.IsVisibleChanged+=(s,e)=>{if(!window.IsVisible)RemoveZoneSurface(window);};
        window.Closed+=(s,e)=>RemoveZoneSurface(window);
    }
}
