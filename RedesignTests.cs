using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;

public partial class Desk {
    static IEnumerable<DependencyObject> StudioTestChildren(DependencyObject root){
        yield return root;
        foreach(var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())foreach(var node in StudioTestChildren(child))yield return node;
    }
    static void CheckStudio(bool condition,string label){if(!condition)throw new InvalidOperationException(label);}
    static void StudioTestClick(DependencyObject root,string label){
        var b=StudioTestChildren(root).OfType<Button>().FirstOrDefault(candidate=>Equals(candidate.Content,label));
        CheckStudio(b!=null,"Missing button "+label);b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    static void RunDesignSelfTest(string path){
        var log=new List<string>();
        try{
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var d=new Desk(true);
            Action<string> capture=name=>{
                var image=new RenderTargetBitmap(1100,740,96,96,PixelFormats.Pbgra32);
                image.Render(d.stage);
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));
                using(var stream=File.Create(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)),name+".png")))encoder.Save(stream);
            };
            Action measure=()=>{d.stage.Measure(new Size(1100,740));d.stage.Arrange(new Rect(0,0,1100,740));d.stage.UpdateLayout();};
            measure();
            CheckStudio(d.studioSection=="Библиотека"&&d.cards.Children.Count==8,"Initial gallery");
            capture("01-library");d.search.Text="Часы";CheckStudio(d.covers["clock"].Visibility==Visibility.Visible&&d.covers["music"].Visibility==Visibility.Collapsed,"Gallery search");d.search.Clear();
            log.Add("PASS gallery and search");
            d.p.Layout["weather"].Visible=false;d.EditWidget("weather");measure();
            CheckStudio(d.stage.Children.Count==2&&!d.home.IsEnabled,"Inspector opened");
            var drawer=d.stage.Children[1];var options=StudioTestChildren(drawer).OfType<ComboBox>().First(box=>Object.ReferenceEquals(box.ItemsSource,MaterialValues));
            options.SelectedItem="Стекло";measure();capture("02-widget");
            StudioTestClick(drawer,"Добавить на рабочий стол");
            CheckStudio(d.p.Layout["weather"].Visible&&d.p.Layout["weather"].Material=="Стекло"&&d.stage.Children.Count==1,"Inspector save");
            var crop=GlassCrop(new Rect(-1600,-100,3200,1200),new Rect(-900,20,370,180),new Size(112,62));
            CheckStudio(crop.X>=0&&crop.Y>=0&&crop.Right<=1&&crop.Bottom<=1&&crop.Width>0,"Glass crop bounded");
            var bitmap=SoftWallpaper(false);CheckStudio(bitmap.IsFrozen&&bitmap.PixelWidth<=112&&bitmap.PixelHeight<=112,"Glass caches tiny blurred bitmap");
            CheckStudio(FrostedWallpaper(d.p.Layout["weather"],d.tiles["weather"]) is DrawingBrush,"Glass layout brush");
            CheckStudio(WallpaperAdaptive(d.p.Layout["weather"],d.tiles["weather"]) is LinearGradientBrush,"Adaptive wallpaper tint");
            var baselineColor=VisualTone(null,new Rect(0,0,1,1),Colors.Teal);CheckStudio(baselineColor==Colors.Teal,"No-cover fallback");
            var music=d.p.Layout["music"];music.StudioMusicArt=true;music.StudioMusicGlow=true;
            d.EditWidget("music");measure();StudioTestClick(d.stage.Children[1],"Подсветка");measure();
            CheckStudio(StudioTestChildren(d.stage.Children[1]).OfType<TextBlock>().Any(x=>x.Text=="Яркость подсветки"),"Music light tab and brightness");
            capture("08-music");
            StudioTestClick(d.stage.Children[1],"×");
            log.Add("PASS adaptive wallpaper, album light and brightness controls");
            log.Add("PASS inspector, blurred wallpaper glass and add widget");
            d.ShowStudioPlacements();measure();
            CheckStudio(d.studioSection=="Мои виджеты"&&StudioTestChildren(d.studioContent).OfType<Button>().Any(b=>Equals(b.Content,"Погода")),"Placement page showing weather");
            var weatherPos=d.p.Layout["weather"];var homePosition=new Point(weatherPos.X,weatherPos.Y);
            var testArea=new Rect(-1500,-120,3400,1300);
            var clamp=LimitLayoutPoint(testArea,new Size(200,150),new Point(-1800,1500));
            CheckStudio(clamp.X==-1500&&clamp.Y==1030,"Clamps across negative monitor coordinates");
            CheckStudio(d.SetLayoutDraft("weather",new Point(250,160))&&d.p.Layout["weather"].X==homePosition.X,"No immediate desktop move");
            weatherPos.Locked=true;CheckStudio(!d.SetLayoutDraft("weather",new Point(400,200)),"Locked widgets cannot move");weatherPos.Locked=false;
            d.refreshPlacementPage();measure();CheckStudio(d.RememberLayout("Фокус")==null&&d.RememberLayout("фокус")!=null,"Named preset and duplicate guard");
            capture("03-my-widgets");
            StudioTestClick(d.studioContent,"Сбросить изменения");CheckStudio(d.layoutDraft.Count==0&&weatherPos.X==homePosition.X,"Discard keeps the layout");
            d.SetLayoutDraft("weather",new Point(250,160));d.refreshPlacementPage();StudioTestClick(d.studioContent,"Применить раскладку");
            CheckStudio(d.layoutDraft.Count==0&&weatherPos.X==250&&weatherPos.Y==160&&d.tiles["weather"].Left==250,"Apply moves only saved layout");
            weatherPos.X=300;weatherPos.Y=210;
            CheckStudio(d.PreviewLayout("Фокус",new Rect(0,0,1200,900))&&d.layoutDraft["weather"].X==250&&weatherPos.X==300,"Preset restoration remains a draft");
            d.layoutDraft.Clear();
            log.Add("PASS layout staging, discard, apply, lock and negative monitor coordinates");
            log.Add("PASS named presets, duplicate name guard and safe restore");
            var beforeFocus=d.p.Layout.ToDictionary(v=>v.Key,v=>v.Value.Visible);
            StudioTestClick(d.studioContent,"Фокус: скрыть виджеты");
            CheckStudio(d.studioFocus&&beforeFocus.All(v=>d.p.Layout[v.Key].Visible==v.Value),"Focus hides without modifying persisted visibility");
            measure();capture("06-focus");
            StudioTestClick(d.studioContent,"Вернуть виджеты");CheckStudio(!d.studioFocus&&beforeFocus.All(v=>d.p.Layout[v.Key].Visible==v.Value),"Focus exit retains original visibility");
            log.Add("PASS focus is reversible and does not change saved visibility");
            d.Builder(null);measure();StudioTestClick(d.studioContent,"Время и погода");measure();capture("07-template");
            StudioTestClick(d.studioContent,"↶");CheckStudio(StudioTestChildren(d.studioContent).OfType<Button>().Any(b=>Equals(b.Content,"Время и погода")&&b.Visibility==Visibility.Visible),"Template undo restores blank state");
            log.Add("PASS empty-state template and undo");
            d.Builder(null);measure();
            StudioTestClick(d.studioContent,"＋ Время");StudioTestClick(d.studioContent,"＋ Погода");StudioTestClick(d.studioContent,"Дублировать слой");
            StudioTestClick(d.studioContent,"В центр холста");measure();capture("04-constructor");
            StudioTestClick(d.studioContent,"↶");StudioTestClick(d.studioContent,"↶");
            StudioTestClick(d.studioContent,"↶");StudioTestClick(d.studioContent,"↷");StudioTestClick(d.studioContent,"Сохранить");
            var widget=d.p.StudioBlocks.Keys.Single();
            CheckStudio(d.p.StudioBlocks[widget].Length==2&&d.tiles.ContainsKey(widget)&&d.blockPanels[widget].Children[0] is Canvas,"Builder save");
            var record=json.Deserialize<Profile>(json.Serialize(d.p));CheckStudio(record.StudioBlocks[widget][0].Content=="Время"&&record.LayoutPresets["Фокус"]["weather"].X==250,"Profile roundtrip");
            log.Add("PASS builder, undo/redo, layout serialization");
            d.Settings();measure();capture("05-settings");StudioTestClick(d.studioContent,"Анимации");
            var motion=StudioTestChildren(d.studioContent).OfType<CheckBox>().Single(b=>Equals(b.Content,"Анимировать переходы"));
            motion.IsChecked=false;StudioTestClick(d.studioContent,"Сохранить");CheckStudio(!d.p.StudioMotion&&d.studioSection=="Библиотека","Motion setting");
            d.Settings();d.ShowStudioPlacements();d.Settings();CheckStudio(d.studioSection=="Настройки","Settings can reopen");
            log.Add("PASS settings tabs, animation toggle and navigation");
            log.Add("PASS");
        }catch(Exception e){log.Add(e.ToString());Environment.ExitCode=1;}
        File.WriteAllLines(path,log);
    }
}