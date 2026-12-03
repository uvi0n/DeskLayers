using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

public partial class Desk {
    static bool ValidAccent(string hex){return System.Text.RegularExpressions.Regex.IsMatch(hex??"","^#[0-9a-fA-F]{6}$");}
    static string NormalizeColorInput(string input){
        string text=(input??"").Trim();if(text.Length==0||text.Length>64)return null;
        if(ValidAccent(text))return text.ToUpperInvariant();
        if(System.Text.RegularExpressions.Regex.IsMatch(text,@"^[0-9a-fA-F]{6}$"))return "#"+text.ToUpperInvariant();
        if(System.Text.RegularExpressions.Regex.IsMatch(text,@"^#[0-9a-fA-F]{3}$"))return ("#"+text[1]+text[1]+text[2]+text[2]+text[3]+text[3]).ToUpperInvariant();
        if(text.StartsWith("rgb(",StringComparison.OrdinalIgnoreCase)){
            if(!text.EndsWith(")",StringComparison.Ordinal))return null;
            text=text.Substring(4,text.Length-5).Trim();
        }
        var rgb=System.Text.RegularExpressions.Regex.Match(text,@"^([0-9]{1,3})(?:\s*[,;]\s*|\s+)([0-9]{1,3})(?:\s*[,;]\s*|\s+)([0-9]{1,3})$");
        if(!rgb.Success)return null;
        int red=Int32.Parse(rgb.Groups[1].Value),green=Int32.Parse(rgb.Groups[2].Value),blue=Int32.Parse(rgb.Groups[3].Value);
        return red>255||green>255||blue>255?null:ColorHex(Color.FromRgb((byte)red,(byte)green,(byte)blue));
    }
    bool RememberAccent(string hex){
        if(!ValidAccent(hex))return false;
        string value=hex.ToUpperInvariant();
        p.RecentAccents=(p.RecentAccents??new List<string>()).Where(x=>ValidAccent(x)&&!String.Equals(x,value,StringComparison.OrdinalIgnoreCase)).Take(7).ToList();
        p.RecentAccents.Insert(0,value);Save();return true;
    }
    static string ColorHex(Color c){return String.Format("#{0:X2}{1:X2}{2:X2}",c.R,c.G,c.B);}
    static Brush SwatchInk(Color c){return c.R*.213+c.G*.715+c.B*.072>145?ColorBrush("#151D24"):Brushes.White;}
    Button AddStudioColorSwatch(DockPanel row,TextBox hex,string name){
        var palette=new StackPanel{Name=name+"Palette",Width=330,Margin=new Thickness(10,0,10,2)};
        var popup=new Popup{Name=name+"Popup",Placement=PlacementMode.Bottom,AllowsTransparency=true,StaysOpen=false,VerticalOffset=6,
            Child=new Border{Child=palette,Background=StudioPanel,BorderBrush=StudioEdge,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10)}};
        var swatch=StudioButton("",()=>{
            if(popup.IsOpen){popup.IsOpen=false;return;}
            if(palette.Children.Count==0)StudioColorPicker(palette,hex,()=>popup.IsOpen=false,()=>{var anchor=popup.PlacementTarget as Button;return anchor!=null?anchor.Background:null;});
            popup.IsOpen=true;
        });
        swatch.Name=name;
        swatch.Width=34;swatch.MinHeight=30;swatch.Margin=new Thickness(0,0,7,0);swatch.Padding=new Thickness(0);
        swatch.Cursor=Cursors.Hand;swatch.ToolTip=L("Открыть палитру и пипетку","Open palette and eyedropper");
        System.Windows.Automation.AutomationProperties.SetName(swatch,(System.Windows.Automation.AutomationProperties.GetName(hex)??hex.Name)+" · "+L("Открыть палитру","Open color palette"));
        popup.PlacementTarget=swatch;
        DockPanel.SetDock(swatch,Dock.Left);row.Children.Insert(0,swatch);
        // Keep the popup in the logical tree without consuming any width in the color row.
        DockPanel.SetDock(popup,Dock.Left);row.Children.Insert(1,popup);
        Action<bool> updateState=open=>System.Windows.Automation.AutomationProperties.SetItemStatus(swatch,open?L("Открыта","Expanded"):L("Закрыта","Collapsed"));
        updateState(false);
        popup.Opened+=(s,e)=>{updateState(true);palette.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));};
        popup.Closed+=(s,e)=>updateState(false);
        KeyboardNavigation.SetTabNavigation(palette,KeyboardNavigationMode.Cycle);
        palette.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;popup.IsOpen=false;swatch.Focus();}};
        swatch.Unloaded+=(s,e)=>popup.IsOpen=false;
        return swatch;
    }
    void StudioColorPicker(Panel panel,TextBox hex,Action close=null,Func<Brush> fallback=null){
        var host=new StackPanel{Margin=new Thickness(0,8,0,9)};panel.Children.Add(host);
        var layout=new DockPanel();host.Children.Add(layout);
        var disk=new Canvas{Width=164,Height=164,Margin=new Thickness(0,0,15,0),Cursor=Cursors.Cross,Background=Brushes.Transparent};
        DockPanel.SetDock(disk,Dock.Left);layout.Children.Add(disk);
        const int size=164;
        var pixels=new byte[size*size*4];
        for(int y=0;y<size;y++)for(int x=0;x<size;x++){
            var c=WheelColor((x+.5-size*.5)*88/size,(y+.5-size*.5)*88/size);int i=(y*size+x)*4;
            pixels[i]=c.B;pixels[i+1]=c.G;pixels[i+2]=c.R;pixels[i+3]=c.A;
        }
        var image=new Image{Source=BitmapSource.Create(size,size,96,96,PixelFormats.Bgra32,null,pixels,size*4),IsHitTestVisible=false};disk.Children.Add(image);
        var dot=new Border{Width=14,Height=14,CornerRadius=new CornerRadius(7),BorderBrush=Brushes.White,BorderThickness=new Thickness(2),IsHitTestVisible=false,Visibility=Visibility.Collapsed};disk.Children.Add(dot);
        var display=new StackPanel{VerticalAlignment=VerticalAlignment.Center};layout.Children.Add(display);
        var details=new StackPanel{Margin=new Thickness(13,7,13,7)};
        var hexText=StudioTitle("",19);var rgb=Label("",12,StudioMuted);details.Children.Add(hexText);details.Children.Add(rgb);
        bool bigger=false;Button sample=null;
        sample=StudioButton("",()=>{bigger=!bigger;sample.MinHeight=bigger?108:70;});
        sample.HorizontalContentAlignment=HorizontalAlignment.Stretch;sample.Content=details;sample.MinHeight=70;sample.ToolTip=L("Нажмите, чтобы увеличить образец","Click to enlarge the swatch");
        System.Windows.Automation.AutomationProperties.SetName(sample,L("Увеличить образец цвета","Enlarge color swatch"));display.Children.Add(sample);
        var recents=new WrapPanel{Margin=new Thickness(0,4,0,0)};
        Action show=()=>{string text=NormalizeColorInput(hex.Text);var current=fallback==null?null:fallback() as SolidColorBrush;Color c=text!=null?ColorBrush(text).Color:(current!=null?current.Color:ColorBrush("#9CE7C1").Color);
            sample.Background=new SolidColorBrush(c);hexText.Foreground=rgb.Foreground=SwatchInk(c);hexText.Text=ColorHex(c);rgb.Text=String.Format("R {0}   G {1}   B {2}",c.R,c.G,c.B);};
        Action paintRecent=null;
        Action<string> pick=value=>{hex.Text=value;if(RememberAccent(value))paintRecent();};
        paintRecent=()=>{recents.Children.Clear();foreach(var value in p.RecentAccents??new List<string>()){
            string color=value;if(!ValidAccent(color))continue;var swatch=StudioButton("",()=>pick(color));swatch.Background=ColorBrush(color);
            swatch.ToolTip=color;swatch.Width=30;swatch.Height=24;swatch.MinHeight=24;swatch.Padding=new Thickness(0);swatch.Margin=new Thickness(0,0,7,5);
            System.Windows.Automation.AutomationProperties.SetName(swatch,L("Недавний ","Recent ")+color);recents.Children.Add(swatch);
        }if(recents.Children.Count==0)recents.Children.Add(Label(L("Здесь появятся выбранные цвета.","Colors you pick will appear here."),12,StudioMuted));};
        bool valid=false;
        Action<Point> point=pt=>{
            var c=WheelColor((pt.X-size*.5)*88/size,(pt.Y-size*.5)*88/size);if(c.A==0)return;
            valid=true;Canvas.SetLeft(dot,pt.X-7);Canvas.SetTop(dot,pt.Y-7);dot.Background=new SolidColorBrush(c);dot.Visibility=Visibility.Visible;hex.Text=ColorHex(c);
        };
        disk.MouseLeftButtonDown+=(s,e)=>{valid=false;point(e.GetPosition(disk));disk.CaptureMouse();e.Handled=true;};
        disk.MouseMove+=(s,e)=>{if(disk.IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed)point(e.GetPosition(disk));};
        disk.MouseLeftButtonUp+=(s,e)=>{if(!disk.IsMouseCaptured)return;disk.ReleaseMouseCapture();if(valid)pick(hex.Text);e.Handled=true;};
        hex.TextChanged+=(s,e)=>show();show();
        var tools=new WrapPanel{Margin=new Thickness(0,7,0,0)};display.Children.Add(tools);
        tools.Children.Add(StudioButton(L("Пипетка","Eyedropper"),()=>{if(close!=null)close();OpenStudioEyedropper(pick);}));
        tools.Children.Add(StudioButton(L("По умолчанию","Reset to default"),()=>hex.Text=""));
        host.Children.Add(StudioTitle(L("Недавние цвета","Recent colors"),14));host.Children.Add(recents);paintRecent();
        hex.LostFocus+=(s,e)=>paintRecent();
        panel.IsVisibleChanged+=(s,e)=>{if(panel.IsVisible){show();paintRecent();}};
    }
    static Color? ReadStudioPixel(){
        try{
            var pt=Forms.Cursor.Position;
            using(var bmp=new System.Drawing.Bitmap(1,1))
            using(var g=System.Drawing.Graphics.FromImage(bmp)){
                g.CopyFromScreen(pt,System.Drawing.Point.Empty,bmp.Size);
                var c=bmp.GetPixel(0,0);return Color.FromRgb(c.R,c.G,c.B);
            }
        }catch(Exception){return null;}
    }
    void OpenStudioEyedropper(Action<string> choose){
        if(IsDesignSelfTest)return;
        var pick=new Window{Owner=this,WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,AllowsTransparency=true,Background=ColorBrush("#01000000"),Topmost=true,
            Left=SystemParameters.VirtualScreenLeft,Top=SystemParameters.VirtualScreenTop,Width=SystemParameters.VirtualScreenWidth,Height=SystemParameters.VirtualScreenHeight,Cursor=Cursors.Cross,ShowInTaskbar=false};
        var canvas=new Canvas{Background=Brushes.Transparent};pick.Content=canvas;
        var content=new StackPanel{Margin=new Thickness(9)};var swatch=new Border{Height=30,CornerRadius=new CornerRadius(6),Background=StudioNeutral};content.Children.Add(swatch);
        var value=StudioTitle(L("Пипетка","Eyedropper"),14);content.Children.Add(value);content.Children.Add(Label(L("Клик — выбрать · Esc — отменить","Click to pick · Esc to cancel"),10,StudioMuted));
        var lens=StudioCard(content,0);lens.IsHitTestVisible=false;lens.Width=190;canvas.Children.Add(lens);
        Color? current=null;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(48)};
        Action track=()=>{
            var pt=Mouse.GetPosition(canvas);
            Canvas.SetLeft(lens,Bound(pt.X+24,0,Math.Max(0,canvas.ActualWidth-lens.Width)));
            Canvas.SetTop(lens,Bound(pt.Y+23,0,Math.Max(0,canvas.ActualHeight-92)));
            if(pt.X>canvas.ActualWidth-220)Canvas.SetLeft(lens,Math.Max(0,pt.X-210));
            if(pt.Y>canvas.ActualHeight-110)Canvas.SetTop(lens,Math.Max(0,pt.Y-105));
            current=ReadStudioPixel();if(!current.HasValue)return;swatch.Background=new SolidColorBrush(current.Value);value.Text=ColorHex(current.Value);
        };
        timer.Tick+=(s,e)=>track();pick.Loaded+=(s,e)=>{track();timer.Start();};
        pick.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;pick.Close();}};
        pick.PreviewMouseLeftButtonDown+=(s,e)=>{e.Handled=true;var chosen=ReadStudioPixel()??current;pick.Close();if(chosen.HasValue)choose(ColorHex(chosen.Value));};
        pick.Closed+=(s,e)=>timer.Stop();pick.Show();
    }
    static Size StudioStartingSize(string id){
        id=WidgetKind(id);
        Size customSize;if(TrySlot12Size(id,out customSize))return customSize;if(id=="music")return new Size(344,170);
        if(id=="clock")return new Size(218,105);
        if(id=="weather")return new Size(278,115);
        if(id=="calendar")return new Size(305,240);
        if(id=="markets")return new Size(342,284);
        if(id=="pulse")return new Size(310,190);
        if(id=="launcher")return new Size(310,230);
        if(id=="tasks")return new Size(322,304);
        if(id=="battery")return new Size(300,144);if(id=="network")return new Size(270,132);
        if(IsMedia(id))return new Size(350,218);
        if(IsNote(id))return id=="sketchnote"?new Size(330,260):new Size(306,215);
        return new Size(462,316);
    }
}