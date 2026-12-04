using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.Win32;

public sealed class LauncherShortcut {
    public string Name="", Target="";
    public LauncherShortcut Copy(){return (LauncherShortcut)MemberwiseClone();}
}
public sealed class LauncherOptions {
    public LauncherShortcut[] Items=new LauncherShortcut[0];
    public int Columns=2;
    public LauncherOptions Copy(){
        return new LauncherOptions{Columns=Columns,Items=(Items??new LauncherShortcut[0])
            .Where(item=>item!=null).Take(12).Select(item=>item.Copy()).ToArray()};
    }
}
public partial class Desk {
    StackPanel liveLauncherBody;
    const int LauncherLimit=12;
    static readonly HashSet<string> LauncherInterpreters=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
        "cmd.exe","powershell.exe","powershell_ise.exe","pwsh.exe","wscript.exe","cscript.exe",
        "mshta.exe","rundll32.exe","regsvr32.exe","wsl.exe","bash.exe","sh.exe","wt.exe"
    };
    static readonly HashSet<string> LauncherReserved=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
        "CON","PRN","AUX","NUL","COM0","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9",
        "LPT0","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9","CLOCK$",
        "COM¹","COM²","COM³","LPT¹","LPT²","LPT³","CONIN$","CONOUT$"
    };
    static bool TryLauncherTarget(string input,out string target,out string kind){
        target=null;kind=null;
        if(String.IsNullOrWhiteSpace(input)||input.Length>2048||input.Any(Char.IsControl))return false;
        string raw=input.Trim();
        if(raw.StartsWith("https://",StringComparison.OrdinalIgnoreCase)||raw.StartsWith("http://",StringComparison.OrdinalIgnoreCase)){
            Uri web;
            if(raw.Any(Char.IsWhiteSpace)||raw.IndexOf('\\')>=0||!Uri.TryCreate(raw,UriKind.Absolute,out web)||
                (web.Scheme!="https"&&web.Scheme!="http")||String.IsNullOrEmpty(web.Host)||!String.IsNullOrEmpty(web.UserInfo))return false;
            target=web.AbsoluteUri;kind="site";return true;
        }
        if(raw.Length<3||raw.Length>259||
            !((raw[0]>='A'&&raw[0]<='Z')||(raw[0]>='a'&&raw[0]<='z'))||raw[1]!=':'||
            (raw[2]!='\\'&&raw[2]!='/')||raw.Substring(2).IndexOfAny(new[]{':','"','<','>','|','*','?'})>=0)return false;
        foreach(string part in raw.Substring(3).Split(new[]{'\\','/'},StringSplitOptions.RemoveEmptyEntries)){
            if(part.EndsWith(".",StringComparison.Ordinal)||part.EndsWith(" ",StringComparison.Ordinal)||
                LauncherReserved.Contains(part.Split('.')[0].TrimEnd()))return false;
        }
        try{
            string clean=Path.GetFullPath(raw.Replace('/','\\'));
            string name=Path.GetFileName(clean.TrimEnd('\\'));
            string extension=Path.GetExtension(name);
            if(LauncherInterpreters.Contains(name)||
                new[]{".lnk",".url",".bat",".cmd",".ps1",".vbs",".js",".msc",".msi",".scr",".com",".hta",".pif"}.Contains(extension,StringComparer.OrdinalIgnoreCase)||
                raw.IndexOf(".exe ",StringComparison.OrdinalIgnoreCase)>=0)return false;
            target=clean;kind=String.Equals(extension,".exe",StringComparison.OrdinalIgnoreCase)?"exe":"folder";return true;
        }catch(ArgumentException){return false;}catch(NotSupportedException){return false;}catch(IOException){return false;}
    }
    static bool LauncherLocalReady(string target,string kind){
        string root=Path.GetPathRoot(target);
        var drive=new DriveInfo(root);
        if(drive.DriveType!=DriveType.Fixed&&drive.DriveType!=DriveType.Removable&&drive.DriveType!=DriveType.Ram)return false;
        string path=root;
        var attributes=FileAttributes.Directory;
        foreach(string part in target.Substring(root.Length).Split(new[]{'\\'},StringSplitOptions.RemoveEmptyEntries)){
            path=Path.Combine(path,part);
            attributes=File.GetAttributes(path);
            if((attributes&FileAttributes.ReparsePoint)!=0)return false;
        }
        bool directory=(attributes&FileAttributes.Directory)!=0;
        return kind=="exe"?!directory:directory;
    }
    string LauncherClick(string input){
        if(IsDesignPreview||IsDesignSelfTest)return "";
        string target,kind;
        if(!TryLauncherTarget(input,out target,out kind))return L("Недопустимый путь или ссылка.","Invalid path or link.");
        try{
            if(kind!="site"&&!LauncherLocalReady(target,kind))
                return L("Цель недоступна или не находится на локальном диске.","The target is unavailable or not on a local drive.");
            var start=new ProcessStartInfo(target){UseShellExecute=true,Verb="open"};
            if(kind=="exe")start.WorkingDirectory=Path.GetDirectoryName(target);
            using(var launched=Process.Start(start)){}
            return "";
        }catch(Win32Exception){return L("Не удалось открыть ярлык.","Could not open the shortcut.");}
         catch(IOException){return L("Не удалось открыть ярлык.","Could not open the shortcut.");}
         catch(UnauthorizedAccessException){return L("Доступ к ярлыку запрещён.","Access to the shortcut was denied.");}
         catch(InvalidOperationException){return L("Не удалось открыть ярлык.","Could not open the shortcut.");}
    }
    void LaunchSlotTarget(string input){
        string error=LauncherClick(input);
        if(error.Length>0)MessageBox.Show(error,L("Лаунчер","Launcher"),MessageBoxButton.OK,MessageBoxImage.Information);
    }
    static LauncherOptions LauncherSettings(Placement pos){
        return pos==null?new LauncherOptions():(pos.Launcher??(pos.Launcher=new LauncherOptions()));
    }
    string LauncherCaption(LauncherShortcut item,string target,string kind){
        if(!String.IsNullOrWhiteSpace(item.Name))return item.Name.Trim();
        if(kind=="site")return new Uri(target).Host;
        if(kind=="exe")return Path.GetFileNameWithoutExtension(target);
        if(kind=="folder"){var name=Path.GetFileName(target.TrimEnd('\\'));return String.IsNullOrEmpty(name)?target:name;}
        return L("Ярлык","Shortcut");
    }
    static System.Windows.Shapes.Path LauncherIcon(string kind,Brush color){
        string glyph=kind=="site"?"M3,5H10 M14,9V15H3V5 M9,10L16,3 M11,3H16V8":
            kind=="folder"?"M2,5H7L9,7H16V14H2Z":
            "M2,4H16V14H2Z M2,7H16 M5,10H11";
        return new System.Windows.Shapes.Path{Data=Geometry.Parse(glyph),Stroke=color,StrokeThickness=1.35,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,
            Stretch=Stretch.Uniform,Width=15,Height=15,Margin=new Thickness(0,0,7,0),VerticalAlignment=VerticalAlignment.Center};
    }
    void FillLauncherWidget(StackPanel body,Placement pos,bool interactive){
        var settings=LauncherSettings(pos);body.Children.Clear();
        var ink=WidgetBrush(pos,"launcher-label",ThemeWidgetInk(pos));
        var accent=WidgetBrush(pos,"launcher-icon",ThemeWidgetAccent(pos));
        var title=StudioTitle(L("Лаунчер","Launcher"),16);title.Foreground=WidgetBrush(pos,"heading",ThemeWidgetInk(pos));
        title.Margin=new Thickness(0,0,0,7);body.Children.Add(MarkWidgetMoveRole(interactive?title:MarkDraftRole(title,"heading text"),"widget-heading"));
        var list=(settings.Items??new LauncherShortcut[0]).Where(entry=>entry!=null).Take(LauncherLimit).ToArray();
        if(list.Length==0){
            var empty=Label(L("Добавьте приложения, папки или сайты в настройках виджета.","Add apps, folders or websites in widget settings."),12,ink);
            empty.TextWrapping=TextWrapping.Wrap;empty.Opacity=.72;body.Children.Add(MarkWidgetMoveRole(interactive?empty:MarkDraftRole(empty,"launcher-label text"),"widget-status"));return;
        }
        var buttons=new UniformGrid{Name="LauncherShortcutGrid",Columns=settings.Columns==1?1:settings.Columns==3?3:2};
        var status=Label("",10,accent);status.TextWrapping=TextWrapping.Wrap;status.Visibility=Visibility.Collapsed;
        int slot=0;
        foreach(var item in list){
            int index=slot++;
            string target,kind;
            bool valid=TryLauncherTarget(item.Target,out target,out kind);
            var label=LauncherCaption(item,target,kind);
            var line=new DockPanel{LastChildFill=true};
            var icon=LauncherIcon(kind,accent);DockPanel.SetDock(icon,Dock.Left);line.Children.Add(MarkWidgetMoveRole(icon,IndexedMoveRole("widget-detail-",index)));
            var caption=Label(label,11,ink);caption.TextTrimming=TextTrimming.CharacterEllipsis;
            caption.VerticalAlignment=VerticalAlignment.Center;caption.FontWeight=FontWeights.SemiBold;line.Children.Add(MarkWidgetMoveRole(caption,IndexedMoveRole("widget-label-",index)));
            if(!interactive){
                MarkDraftRole(icon,"launcher-icon accent");
                MarkDraftRole(caption,"launcher-label text");
                var tile=new Border{Child=line,MinHeight=25,Padding=new Thickness(7,4,7,4),Margin=new Thickness(2,0,2,4),
                    CornerRadius=new CornerRadius(8),BorderThickness=new Thickness(1),Background=ColorBrush("#49344150"),
                    BorderBrush=ColorBrush("#59758AA0"),Opacity=valid?1:.52};
                buttons.Children.Add(MarkWidgetMoveRole(MarkDraftRole(tile,"launcher-label text"),IndexedMoveRole("widget-action-",index)));
                continue;
            }
            var button=StudioButton("",delegate{
                if(!interactive||!valid)return;
                status.Text=LauncherClick(target);status.Visibility=ShowIf(status.Text.Length>0);
            });
            button.Content=line;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.Padding=new Thickness(7,4,7,4);
            button.Background=ColorBrush("#49344150");button.BorderBrush=ColorBrush("#59758AA0");
            button.Margin=new Thickness(2,0,2,4);button.MinHeight=25;button.IsHitTestVisible=interactive&&valid;
            button.Focusable=interactive&&valid;button.Opacity=valid?1:.52;
            button.ToolTip=valid?target:L("Укажите допустимую цель в настройках.","Set a supported target in settings.");
            System.Windows.Automation.AutomationProperties.SetName(button,label);buttons.Children.Add(MarkWidgetMoveRole(button,IndexedMoveRole("widget-action-",index)));
        }
        body.Children.Add(buttons);body.Children.Add(MarkWidgetMoveRole(status,"widget-status"));
    }
    void BuildLauncherWidget(StackPanel host,Placement pos){
        liveLauncherBody=new StackPanel();host.Children.Add(liveLauncherBody);PaintLauncherWidget(pos);
    }
    FrameworkElement LauncherWidgetPreview(Placement draft){
        var body=new StackPanel{Width=240};FillLauncherWidget(body,draft,false);return body;
    }
    void PaintLauncherWidget(Placement pos){
        if(liveLauncherBody!=null)FillLauncherWidget(liveLauncherBody,pos,true);
    }
    void AddLauncherOptions(StackPanel box,Placement draft,Action redraw){
        var setup=LauncherSettings(draft);
        box.Children.Add(StudioTitle(L("Ярлыки","Shortcuts"),15));
        var tip=Label(L("Приложения (.exe), локальные папки и ссылки HTTP/HTTPS. Без аргументов запуска.",
            "Apps (.exe), local folders and HTTP/HTTPS links. Launch arguments are not supported."),12,StudioMuted);
        tip.TextWrapping=TextWrapping.Wrap;box.Children.Add(tip);
        var cols=new ComboBox{Margin=new Thickness(0,5,0,8),SelectedIndex=-1};
        cols.Items.Add(L("Одна колонка","One column"));cols.Items.Add(L("Две колонки","Two columns"));cols.Items.Add(L("Три колонки","Three columns"));
        cols.SelectedIndex=setup.Columns==1?0:setup.Columns==3?2:1;box.Children.Add(cols);
        cols.SelectionChanged+=delegate{if(cols.SelectedIndex<0)return;setup.Columns=cols.SelectedIndex+1;redraw();};
        var list=new StackPanel();box.Children.Add(list);
        var add=StudioButton(L("+ Добавить ярлык","+ Add shortcut"),delegate{},true);box.Children.Add(add);
        Action rebuild=null;
        rebuild=delegate{
            list.Children.Clear();var items=(setup.Items??new LauncherShortcut[0]).Where(x=>x!=null).Take(LauncherLimit).ToArray();
            add.IsEnabled=items.Length<LauncherLimit;
            for(int i=0;i<items.Length;i++){
                var item=items[i];int index=i;
                var row=new StackPanel{Margin=new Thickness(0,0,0,8)};
                var heading=new DockPanel{LastChildFill=true};
                var remove=StudioButton(L("Убрать","Remove"),delegate{
                    setup.Items=items.Where((entry,j)=>j!=index).ToArray();rebuild();redraw();
                });
                DockPanel.SetDock(remove,Dock.Right);heading.Children.Add(remove);
                var title=Label(L("Название","Name"),11,StudioMuted);title.VerticalAlignment=VerticalAlignment.Center;heading.Children.Add(title);row.Children.Add(heading);
                var name=new TextBox{Text=item.Name??"",MaxLength=50,Margin=new Thickness(0,3,0,4)};
                row.Children.Add(name);name.TextChanged+=delegate{item.Name=name.Text;redraw();};
                row.Children.Add(Label(L("Путь или ссылка","Path or link"),11,StudioMuted));
                var field=new TextBox{Text=item.Target??"",MaxLength=2048,Margin=new Thickness(0,3,0,3)};
                row.Children.Add(field);
                var picks=new WrapPanel();
                var app=StudioButton(L("Выбрать EXE","Browse EXE"),delegate{
                    if(IsDesignPreview||IsDesignSelfTest)return;
                    var picker=new OpenFileDialog{Filter=L("Приложения (*.exe)|*.exe","Applications (*.exe)|*.exe"),CheckFileExists=true,Multiselect=false};
                    if(picker.ShowDialog()==true)field.Text=picker.FileName;
                });
                picks.Children.Add(app);
                var folder=StudioButton(L("Выбрать папку","Browse folder"),delegate{
                    if(IsDesignPreview||IsDesignSelfTest)return;
                    using(var picker=new System.Windows.Forms.FolderBrowserDialog{ShowNewFolderButton=false}){
                        if(picker.ShowDialog()==System.Windows.Forms.DialogResult.OK)field.Text=picker.SelectedPath;
                    }
                });
                picks.Children.Add(folder);row.Children.Add(picks);
                var hint=Label("",10,StudioMuted);hint.TextWrapping=TextWrapping.Wrap;row.Children.Add(hint);
                Action validate=delegate{
                    string target,kind;
                    bool valid=TryLauncherTarget(field.Text,out target,out kind);
                    hint.Text=valid?(kind=="site"?L("Сайт","Website"):kind=="exe"?L("Приложение","App"):L("Папка · наличие проверяется при открытии","Folder · checked when opened")):
                        String.IsNullOrWhiteSpace(field.Text)?L("Введите путь или ссылку","Enter a path or link"):L("Этот путь или ссылка не поддерживается","This path or link is not supported");
                };
                field.TextChanged+=delegate{item.Target=field.Text;validate();redraw();};validate();
                list.Children.Add(StudioCard(row,8));
            }
        };
        add.Click+=delegate{
            var items=(setup.Items??new LauncherShortcut[0]).Where(item=>item!=null).Take(LauncherLimit).ToList();
            if(items.Count>=LauncherLimit)return;
            items.Add(new LauncherShortcut());setup.Items=items.ToArray();rebuild();redraw();
        };
        rebuild();
    }
    void CheckLauncherWidget(){
        string target,kind;
        CheckStudio(TryLauncherTarget(@"C:\Program Files\Blink\Blink.exe",out target,out kind)&&kind=="exe","Launcher accepts a local app");
        CheckStudio(TryLauncherTarget(@"D:\My Projects",out target,out kind)&&kind=="folder","Launcher accepts a local folder");
        CheckStudio(TryLauncherTarget("https://example.test/music?from=slot",out target,out kind)&&kind=="site","Launcher accepts HTTPS");
        foreach(string bad in new[]{@"\\host\share\Blink.exe",@"\\?\C:\Blink.exe",@"C:relative.exe",@"C:\Blink.exe --args",
            @"C:\Blink.exe:stream",@"C:\Folder\..\Blink.exe",@"C:\cmd.exe",@"C:\open.lnk",@"C:\AUX\Blink.exe",
            "file:///C:/Blink.exe","mailto:user@example.test","https://user:pass@example.test","http://example.test\\evil","https://ex ample.test"})
            CheckStudio(!TryLauncherTarget(bad,out target,out kind),"Launcher rejects unsupported target: "+bad);
        var pos=new Placement{Launcher=new LauncherOptions{Items=new[]{new LauncherShortcut{Name="Blink",Target=@"C:\Blink.exe"}}}};
        var copy=pos.Launcher.Copy();copy.Items[0].Name="Different";
        CheckStudio(pos.Launcher.Items[0].Name=="Blink","Launcher settings copy does not mutate live items");
        var preview=LauncherWidgetPreview(pos);
        var parts=StudioTestChildren(preview).OfType<FrameworkElement>().ToArray();
        CheckStudio(!parts.OfType<Button>().Any()&&parts.Any(x=>DraftRole(x)=="launcher-icon accent")&&parts.Any(x=>DraftRole(x)=="launcher-label text"),
            "Launcher preview cannot run shortcuts but exposes its actual icon and label to the color editor");
    }
}
