using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

// Read-only Shell automation. No cross-process messages, persisted item paths, or app-owned icon cache.
public partial class Desk {
    sealed class DesktopPreviewIcon {
        public Point Pixel; public int Size, Spacing; public string Label; public BitmapSource Image;
    }
    sealed class DesktopPreviewIconSnapshot {
        public Rect Desktop; public Rect[] Screens; public DesktopPreviewIcon[] Icons;
    }
    // A panel can sit below an icon while its wrapped caption still reaches it.
    static bool DesktopIconAreaIntersects(Rect art,int cellWidth,int cellHeight,Rect[] targetAreas,bool includeLabel){
        if(targetAreas==null)return true;
        if(!includeLabel)return targetAreas.Any(area=>area.IntersectsWith(art));
        double cell=Math.Max(art.Width+8,Math.Min(640,cellWidth));
        double height=Math.Max(art.Height+64,Math.Min(640,cellHeight));
        var reach=new Rect(art.Left+(art.Width-cell)/2-4,art.Top-4,cell+8,height+8);
        return targetAreas.Any(area=>area.IntersectsWith(reach));
    }
    bool desktopMapShowIcons;
    int desktopMapIconRequest;

    [StructLayout(LayoutKind.Sequential)] struct IconNativePoint { public int X,Y; }
    [StructLayout(LayoutKind.Sequential)] struct IconNativeSize { public int Width,Height; }

    [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface DesktopShellWindows {
        void S0();void S1();void S2();void S3();void S4();void S5();void S6();void S7();
        [return: MarshalAs(UnmanagedType.IDispatch)]
        object FindWindowSW([In,MarshalAs(UnmanagedType.Struct)] ref object loc,[In,MarshalAs(UnmanagedType.Struct)] ref object root,
            int windowClass,out int hwnd,int flags);
    }
    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopShellServiceProvider {
        [PreserveSig] int QueryService(ref Guid service,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out DesktopShellBrowser browser);
    }
    [ComImport, Guid("000214E2-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopShellBrowser {
        void Unused0();void Unused1();void Unused2();void Unused3();void Unused4();void Unused5();void Unused6();
        void Unused7();void Unused8();void Unused9();void Unused10();void Unused11();
        [PreserveSig] int QueryActiveShellView([MarshalAs(UnmanagedType.Interface)] out DesktopShellView view);
    }
    [ComImport, Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopShellView {
        [PreserveSig] int GetWindow(out IntPtr hwnd);
    }
    [ComImport, Guid("CDE725B0-CCC9-4519-917E-325D72FAB4CE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopFolderView {
        void Unused0();void Unused1();
        [PreserveSig] int GetFolder(ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out object folder);
        [PreserveSig] int Item(int index,out IntPtr pidl);
        [PreserveSig] int ItemCount(uint flags,out int count);
        void Unused2();void Unused3();void Unused4();
        [PreserveSig] int GetItemPosition(IntPtr pidl,out IconNativePoint point);
        [PreserveSig] int GetSpacing(out IconNativePoint point);
    }
    [ComImport, Guid("1AF3A467-214F-4298-908E-06B03E0B39F9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopFolderView2 {
        // IFolderView (14 vtable slots) followed by the IFolderView2 prefix in the Windows SDK.
        void S00();void S01();void S02();void S03();void S04();void S05();void S06();void S07();void S08();void S09();void S10();void S11();void S12();void S13();
        void SetGroupBy();void GetGroupBy();void SetViewProperty();void GetViewProperty();void SetTileViewProperties();
        void SetExtendedTileViewProperties();void SetText();void SetCurrentFolderFlags();
        [PreserveSig] int GetCurrentFolderFlags(out uint flags);
        void GetSortColumnCount();void SetSortColumns();void GetSortColumns();void GetItem();void GetVisibleItem();void GetSelectedItem();
        void GetSelection();void GetSelectionState();void InvokeVerbOnSelection();void SetViewModeAndIconSize();
        [PreserveSig] int GetViewModeAndIconSize(out int mode,out int size);
    }
    [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopShellItem {
        void BindToHandler();void GetParent();
        [PreserveSig] int GetDisplayName(uint sigdn,out IntPtr name);
    }
    [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopShellImageFactory {
        [PreserveSig] int GetImage(IconNativeSize size,uint flags,out IntPtr bitmap);
    }

    [ComImport, Guid("000214E5-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopShellIcon {
        [PreserveSig] int GetIconOf(IntPtr pidl,uint flags,out int index);
    }
    [ComImport, Guid("46EB5926-582E-4017-9FDF-E8998DAA0950"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface DesktopShellImageList {
        void Add();void ReplaceIcon();void SetOverlayImage();void Replace();void AddMasked();void Draw();void Remove();
        [PreserveSig] int GetIcon(int index,uint flags,out IntPtr icon);
    }
    [DllImport("shell32.dll")] static extern int SHGetImageList(int size,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out DesktopShellImageList list);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern uint GetDriveType(string root);
    [DllImport("shell32.dll")] static extern int SHCreateItemWithParent(IntPtr parent,[MarshalAs(UnmanagedType.Interface)] object folder,IntPtr pidl,ref Guid iid,
        [MarshalAs(UnmanagedType.Interface)] out DesktopShellItem item);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr after,string className,string title);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd,ref IconNativePoint point);

    static bool IsLocalDesktopIconItem(DesktopShellItem item){
        IntPtr pathPtr=IntPtr.Zero;
        try{
            if(item.GetDisplayName(0x80058000,out pathPtr)!=0||pathPtr==IntPtr.Zero)return false; // SIGDN_FILESYSPATH
            var path=Marshal.PtrToStringUni(pathPtr);
            return path!=null&&path.Length>=3&&path[1]==':'&&path[2]=='\\'&&GetDriveType(path.Substring(0,3))==3;
        }finally{if(pathPtr!=IntPtr.Zero)Marshal.FreeCoTaskMem(pathPtr);}
    }

    static void ReleasePreviewShellObject(object value) { if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value); }

    static DesktopPreviewIconSnapshot CaptureDesktopPreviewIcons(Func<bool> cancelled,bool silhouette=false,Rect[] targetAreas=null) {
        object collection=null,window=null,folder=null;
        DesktopShellView view=null;DesktopShellBrowser browser=null;DesktopShellImageList systemIcons=null;
        try{
            collection=Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39"),true));
            object desktop=0,root=null;int ignored;
            window=((DesktopShellWindows)collection).FindWindowSW(ref desktop,ref root,8,out ignored,1); // SWC_DESKTOP, SWFO_NEEDDISPATCH
            if(window==null)return null;
            var service=new Guid("4C96BE40-915C-11CF-99D3-00AA004AE837");var browserId=typeof(DesktopShellBrowser).GUID;
            if(((DesktopShellServiceProvider)window).QueryService(ref service,ref browserId,out browser)<0||browser==null||
                browser.QueryActiveShellView(out view)<0||view==null)return null;
            var folderView=(DesktopFolderView)view; IntPtr viewWindow;
            if(view.GetWindow(out viewWindow)<0||viewWindow==IntPtr.Zero)return null;
            // Explorer returns item positions relative to the list client. Older shell views without a list use the view itself.
            IntPtr list=FindWindowEx(viewWindow,IntPtr.Zero,"SysListView32",null);
            var origin=new IconNativePoint();
            if(!ClientToScreen(list!=IntPtr.Zero?list:viewWindow,ref origin))return null;
            var screens=System.Windows.Forms.Screen.AllScreens.Select(s=>new Rect(s.Bounds.X,s.Bounds.Y,s.Bounds.Width,s.Bounds.Height)).Where(s=>s.Width>0&&s.Height>0).ToArray();
            if(screens.Length==0)return null;
            var area=screens.Aggregate((a,b)=>Rect.Union(a,b));
            var items=new List<DesktopPreviewIcon>();
            var snapshot=new DesktopPreviewIconSnapshot{Desktop=area,Screens=screens};
            int iconSize=48,mode;uint flags;
            var extended=view as DesktopFolderView2;
            if(extended!=null){
                int nativeSize;
                if(extended.GetViewModeAndIconSize(out mode,out nativeSize)==0&&nativeSize>=16&&nativeSize<=256)iconSize=nativeSize;
                if(extended.GetCurrentFolderFlags(out flags)==0&&(flags&0x1000)!=0){snapshot.Icons=items.ToArray();return snapshot;} // FWF_NOICONS
            }
            int count;if(folderView.ItemCount(2,out count)<0)return null; // SVGIO_ALLVIEW
            var folderId=new Guid("000214E6-0000-0000-C000-000000000046"); // IShellFolder
            if(folderView.GetFolder(ref folderId,out folder)<0||folder==null)return null;
            var shellIcons=folder as DesktopShellIcon;
            var imageListId=typeof(DesktopShellImageList).GUID;
            if(shellIcons!=null)SHGetImageList(iconSize>=48?2:0,ref imageListId,out systemIcons);
            IconNativePoint spacing; if(folderView.GetSpacing(out spacing)!=0)spacing.X=iconSize+26;
            for(int i=0;i<Math.Min(count,512)&&!cancelled();i++){
                IntPtr pidl=IntPtr.Zero;DesktopShellItem item=null;
                try{
                    IconNativePoint at;
                    if(folderView.Item(i,out pidl)!=0||pidl==IntPtr.Zero||folderView.GetItemPosition(pidl,out at)!=0)continue;
                    var pixel=new Point((double)origin.X+at.X,(double)origin.Y+at.Y);
                    var itemArea=new Rect(pixel,new Size(iconSize,iconSize));
                    if(!screens.Any(s=>s.IntersectsWith(itemArea))||
                        !DesktopIconAreaIntersects(itemArea,spacing.X,spacing.Y,targetAreas,silhouette))continue;
                    var iid=typeof(DesktopShellItem).GUID;
                    if(SHCreateItemWithParent(IntPtr.Zero,folder,pidl,ref iid,out item)<0||item==null)continue;
                    string label=null;IntPtr name=IntPtr.Zero;
                    try{if(item.GetDisplayName(0,out name)==0&&name!=IntPtr.Zero)label=Marshal.PtrToStringUni(name);}
                    finally{if(name!=IntPtr.Zero)Marshal.FreeCoTaskMem(name);}
                    BitmapSource picture=null;IntPtr bmp=IntPtr.Zero;
                    try{
                        var factory=item as DesktopShellImageFactory;
                        var desired=new IconNativeSize{Width=Math.Min(96,iconSize),Height=Math.Min(96,iconSize)};
                        // Memory/disk cache only: no thumbnail extraction, target activation or provider fetch.
                        if(!silhouette&&factory!=null&&factory.GetImage(desired,0x14,out bmp)==0&&bmp!=IntPtr.Zero){
                            picture=Imaging.CreateBitmapSourceFromHBitmap(bmp,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                            picture.Freeze();
                        }
                    }finally{if(bmp!=IntPtr.Zero)DeleteObject(bmp);}
                    if(picture==null&&shellIcons!=null&&systemIcons!=null){
                        IntPtr hicon=IntPtr.Zero;int index;
                        try{
                            if(shellIcons.GetIconOf(pidl,2,out index)==0&&index>=0&&systemIcons.GetIcon(index,1,out hicon)==0&&hicon!=IntPtr.Zero){
                                picture=Imaging.CreateBitmapSourceFromHIcon(hicon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                                picture.Freeze();
                            }
                        }finally{if(hicon!=IntPtr.Zero)DestroyIcon(hicon);}
                    }
                    if(silhouette&&picture==null){
                        var factory=item as DesktopShellImageFactory;
                        var desired=new IconNativeSize{Width=Math.Min(96,iconSize),Height=Math.Min(96,iconSize)};
                        IntPtr cached=IntPtr.Zero;
                        try{
                            if(factory!=null&&factory.GetImage(desired,0x14,out cached)==0&&cached!=IntPtr.Zero){
                                picture=Imaging.CreateBitmapSourceFromHBitmap(cached,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                                picture.Freeze();
                            }
                        }finally{if(cached!=IntPtr.Zero)DeleteObject(cached);}
                    }
                    if(!silhouette&&picture==null&&IsLocalDesktopIconItem(item)){
                        // Some apps have no matching bitmap in this process's shell image list.
                        // Windows can supply their real icon on this background STA for a fixed disk item.
                        IntPtr localBitmap=IntPtr.Zero;
                        try{
                            var factory=item as DesktopShellImageFactory;
                            var desired=new IconNativeSize{Width=Math.Min(96,iconSize),Height=Math.Min(96,iconSize)};
                            if(factory!=null&&factory.GetImage(desired,4,out localBitmap)==0&&localBitmap!=IntPtr.Zero){
                                picture=Imaging.CreateBitmapSourceFromHBitmap(localBitmap,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                                picture.Freeze();
                            }
                        }finally{if(localBitmap!=IntPtr.Zero)DeleteObject(localBitmap);}
                    }
                    if(picture!=null||!String.IsNullOrEmpty(label))
                        items.Add(new DesktopPreviewIcon{Pixel=pixel,Size=iconSize,Spacing=Math.Max(iconSize,Math.Min(256,spacing.X)),Label=label,Image=picture});
                }catch(COMException){} catch(ArgumentException){}
                finally{ReleasePreviewShellObject(item);if(pidl!=IntPtr.Zero)Marshal.FreeCoTaskMem(pidl);}
            }
            snapshot.Icons=items.ToArray();
            return snapshot;
        }catch(COMException){}catch(InvalidCastException){}catch(InvalidOperationException){}catch(TargetInvocationException){}
        finally{ReleasePreviewShellObject(systemIcons);ReleasePreviewShellObject(folder);ReleasePreviewShellObject(view);ReleasePreviewShellObject(browser);ReleasePreviewShellObject(window);ReleasePreviewShellObject(collection);}
        return null;
    }

    static Rect DesktopIconMapBounds(Rect screen,Size map,Rect rect){
        return new Rect((rect.X-screen.X)*map.Width/screen.Width,(rect.Y-screen.Y)*map.Height/screen.Height,
            rect.Width*map.Width/screen.Width,rect.Height*map.Height/screen.Height);
    }

    static void SetDesktopPreviewLayerOrder(Canvas layer,IEnumerable<Button> widgets,Func<Button,bool> belowIcons){
        int low=1,high=1001;
        foreach(var widget in widgets)Panel.SetZIndex(widget,belowIcons(widget)?low++:high++);
        Panel.SetZIndex(layer,1000);
    }

    static void PaintDesktopPreviewIcons(Canvas layer,DesktopPreviewIconSnapshot snapshot){
        layer.Children.Clear();
        if(snapshot==null||snapshot.Desktop.IsEmpty)return;
        var map=new Size(layer.Width,layer.Height);
        // Keep icons and labels out of the empty gaps in L-shaped monitor layouts.
        var clip=new GeometryGroup{FillRule=FillRule.Nonzero};
        foreach(var screen in snapshot.Screens)clip.Children.Add(new RectangleGeometry(DesktopIconMapBounds(snapshot.Desktop,map,screen)));
        clip.Freeze();layer.Clip=clip;
        foreach(var icon in snapshot.Icons){
            var bounds=DesktopIconMapBounds(snapshot.Desktop,map,new Rect(icon.Pixel,new Size(icon.Size,icon.Size)));
            if(icon.Image!=null){
                var image=new Image{Source=icon.Image,Width=bounds.Width,Height=bounds.Height,Stretch=Stretch.Uniform};
                Canvas.SetLeft(image,bounds.Left);Canvas.SetTop(image,bounds.Top);layer.Children.Add(image);
            }
            if(String.IsNullOrEmpty(icon.Label))continue;
            double labelWidth=Math.Max(bounds.Width+4,icon.Spacing*map.Width/snapshot.Desktop.Width);
            var label=new TextBlock{Text=icon.Label,Width=labelWidth,Foreground=Brushes.White,TextAlignment=TextAlignment.Center,
                FontSize=Math.Max(4,12*map.Height/snapshot.Desktop.Height),TextTrimming=TextTrimming.CharacterEllipsis};
            label.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.Black,BlurRadius=3,ShadowDepth=0,Opacity=.9};
            Canvas.SetLeft(label,bounds.Left+(bounds.Width-labelWidth)*.5);
            Canvas.SetTop(label,bounds.Bottom+1);layer.Children.Add(label);
        }
    }

    void LoadDesktopPreviewIcons(Canvas layer,Action<DesktopPreviewIconSnapshot> finish){
        // No real desktop enumeration in screenshot/UI self-tests.
        if(IsDesignSelfTest){
            var testArea=new Rect(-1000,0,2000,1000);
            var asset=BitmapSource.Create(1,1,96,96,PixelFormats.Bgra32,null,new byte[]{250,170,100,255},4);asset.Freeze();
            finish(new DesktopPreviewIconSnapshot{Desktop=testArea,Screens=new[]{testArea},
                Icons=new[]{new DesktopPreviewIcon{Pixel=new Point(-900,20),Label="Example folder",Size=48,Spacing=80,Image=asset}}});
            return;
        }
        int request=Interlocked.Increment(ref desktopMapIconRequest);
        var dispatcher=layer.Dispatcher;
        var worker=new Thread(()=>{
            DesktopPreviewIconSnapshot result=CaptureDesktopPreviewIcons(()=>Volatile.Read(ref desktopMapIconRequest)!=request);
            if(Volatile.Read(ref desktopMapIconRequest)!=request||dispatcher.HasShutdownStarted)return;
            dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                if(desktopMapShowIcons&&Volatile.Read(ref desktopMapIconRequest)==request)finish(result);
            }));
        }){IsBackground=true,Name="Slot Desktop Preview Icons"};
        worker.SetApartmentState(ApartmentState.STA);worker.Start();
    }

    static void RunDesktopIconPreviewSmoke(string path) {
        // Only counts and boolean assertions leave the snapshot, never machine assets or names.
        var snapshot=CaptureDesktopPreviewIcons(()=>false);
        if(snapshot==null){
            System.IO.File.WriteAllText(path,"FAIL: Explorer snapshot unavailable");
            Environment.ExitCode=1;return;
        }
        int matched=snapshot.Icons.Count(i=>i.Image!=null);
        bool valid=snapshot.Icons.All(i=>snapshot.Screens.Any(s=>s.IntersectsWith(new Rect(i.Pixel,new Size(i.Size,i.Size)))));
        int named=snapshot.Icons.Count(i=>!String.IsNullOrEmpty(i.Label));bool pass=named>0&&matched>0&&valid;
        System.IO.File.WriteAllText(path,(pass?"PASS":"FAIL")+": Explorer items="+snapshot.Icons.Length+", names="+named+", assets="+matched+", valid positions="+valid+", monitors="+snapshot.Screens.Length);
        Environment.ExitCode=pass?0:1;
    }

}