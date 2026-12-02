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
            log.Add("PASS inspector, glass and add widget");
            d.ShowStudioPlacements();measure();
            CheckStudio(d.studioSection=="Мои виджеты"&&StudioTestChildren(d.studioContent).OfType<Button>().Any(b=>Equals(b.Content,"Погода")),"Placement page showing weather");
            capture("03-my-widgets");log.Add("PASS placement reflects saved widget");
            d.Builder(null);measure();
            StudioTestClick(d.studioContent,"＋ Время");StudioTestClick(d.studioContent,"＋ Погода");measure();capture("04-constructor");StudioTestClick(d.studioContent,"↶");StudioTestClick(d.studioContent,"↷");StudioTestClick(d.studioContent,"Сохранить");
            var widget=d.p.StudioBlocks.Keys.Single();
            CheckStudio(d.p.StudioBlocks[widget].Length==2&&d.tiles.ContainsKey(widget)&&d.blockPanels[widget].Children[0] is Canvas,"Builder save");
            var record=json.Deserialize<Profile>(json.Serialize(d.p));CheckStudio(record.StudioBlocks[widget][0].Content=="Время","Profile roundtrip");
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