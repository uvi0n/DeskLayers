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
    static void StudioTestOutside(Grid shade){
        shade.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
            RoutedEvent=UIElement.PreviewMouseLeftButtonDownEvent,Source=shade
        });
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
            CheckStudio(d.tiles["music"].Width==344&&d.tiles["clock"].Width==218&&d.tiles["textnote"].Height==215,"Per-widget starting sizes");
            d.p.Layout["note-fixture"]=new Placement{Width=401,Height=291};
            d.p.Titles["note-fixture"]="User size fixture";d.CreateTile("note-fixture",d.p.Layout["note-fixture"]);
            CheckStudio(d.tiles["note-fixture"].Width==401&&d.tiles["note-fixture"].Height==291,"Saved size untouched");
            CheckStudio(d.RememberAccent("#eeff11")&&d.RememberAccent("#334455")&&d.RememberAccent("#EEFF11")&&!d.RememberAccent("bad"),"Recent validation and duplicate guard");
            CheckStudio(d.p.RecentAccents.SequenceEqual(new[]{"#EEFF11","#334455"}),"Recent order");
            CheckStudio(d.studioSection=="Библиотека"&&d.cards.Children.Count==8,"Initial gallery");
            CheckStudio((string)((Border)d.cards.Children[d.cards.Children.Count-1]).Tag=="textnote","Plain note is last");
            CheckStudio(LayoutWallpaper(false) is SolidColorBrush,"Neutral background without wallpaper");
            CheckStudio(StudioTestChildren(d.covers["media"]).OfType<TextBlock>().Any(x=>x.Text=="Нет медиа"),"Media empty state");
            capture("01-library");d.search.Text="Часы";CheckStudio(d.covers["clock"].Visibility==Visibility.Visible&&d.covers["music"].Visibility==Visibility.Collapsed,"Gallery search");d.search.Clear();
            CheckStudio(ClockType(436,210,1,true)>ClockType(218,105,1,true),"Clock digits grow with window");
            var untouched=d.p.Layout["clock"];var draftLook=untouched.Draft();draftLook.Look.Parts["weekday"]=false;
            CheckStudio(WidgetPart(untouched,"weekday"),"Appearance edits do not mutate saved record");
            d.EditWidget("clock");measure();var appearance=d.stage.Children[1];
            var elements=StudioTestChildren(appearance).OfType<Expander>().Single(item=>Equals(item.Header,"Элементы виджета"));elements.IsExpanded=true;
            var part=StudioTestChildren(elements).OfType<CheckBox>().Single(item=>Equals(item.Content,"День недели"));part.IsChecked=false;
            var styled=StudioTestChildren(appearance).OfType<Expander>().Single(item=>Equals(item.Header,"Шрифт и цвета"));styled.IsExpanded=true;
            var fonts=StudioTestChildren(styled).OfType<ComboBox>().First();fonts.SelectedItem="Consolas";
            var hex=StudioTestChildren(styled).OfType<TextBox>().First();hex.Text="#FAB014";
            measure();capture("11-clock-personal");
            var save=StudioTestChildren(appearance).OfType<Button>().First(item=>Equals(item.Content,"Сохранить")||Equals(item.Content,"Добавить на рабочий стол"));save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(!WidgetPart(untouched,"weekday")&&d.clockDay.Visibility==Visibility.Collapsed&&WidgetPart(untouched,"date")&&WidgetColor(untouched,"text")=="#FAB014"&&untouched.Look.Font=="Consolas","Clock toggles and palette persisted");
            StudioTestOutside((Grid)appearance);
            CheckStudio(VisualParts("weather").Length==4&&VisualParts("calendar").Length==3&&VisualParts("sketchnote").Length==4&&VisualParts("media").Length==3,"Widget-specific elements exist");
            foreach(var key in ids){
                var test=d.p.Layout[key].Draft();test.Material="Прозрачный";test.Look.Colors["text"]="#AB2414";test.Look.Font="Consolas";
                var preview=d.DraftPreview(key,test,true,true,true) as Border;
                CheckStudio(preview!=null&&((SolidColorBrush)preview.Background).Color.A==0,"Transparent preview: "+key);
                CheckStudio(System.Windows.Documents.TextElement.GetFontFamily(preview.Child).Source=="Consolas","Preview font: "+key);
                var solidDraft=test.Draft();solidDraft.Material="Сплошной цвет";solidDraft.MaterialOpacity=1;solidDraft.Look.Colors["background"]="#AABBCC";
                var solidPreview=(Border)d.DraftPreview(key,solidDraft,true,true,true);
                CheckStudio(solidPreview.Background is SolidColorBrush&&((SolidColorBrush)solidPreview.Background).Color==ColorBrush("#AABBCC").Color,"Solid preview: "+key);
            }
            var mediaLook=d.p.Layout["media"].Draft();mediaLook.Look.Parts["media-content"]=false;
            var narrow=d.MediaSurface("media",300,mediaLook);
            narrow.Measure(new Size(142,140));narrow.Arrange(new Rect(0,0,142,140));
            CheckStudio(narrow.ActualWidth<=142&&StudioTestChildren(narrow).OfType<TextBlock>().Any(x=>x.Text=="Нет медиа"&&x.Visibility==Visibility.Visible),"Narrow media and independent empty state");
            var volumePreview=(DockPanel)SpotifyVolumePreview(Brushes.White);var compact=StudioTestChildren(volumePreview).OfType<Slider>().Single();
            CheckStudio(compact.Width==CompactVolumeWidth&&compact.Width<100&&volumePreview.HorizontalAlignment==HorizontalAlignment.Right,"Compact (Spotify-style) volume");
            var noteHost=new StackPanel();Directory.CreateDirectory(fakeNotes);File.WriteAllText(Path.Combine(fakeNotes,"sketchnote.txt"),"Старая заметка");
            var note=new NoteSurface(fakeNotes,"sketchnote",noteHost);
            var rich=StudioTestChildren(noteHost).OfType<RichTextBox>().Single();
            var inkCanvas=StudioTestChildren(noteHost).OfType<InkCanvas>().Single();
            CheckStudio(new System.Windows.Documents.TextRange(rich.Document.ContentStart,rich.Document.ContentEnd).Text.Contains("Старая заметка"),"Legacy sketch text loaded");
            rich.Selection.Select(rich.Document.ContentStart,rich.Document.ContentEnd);
            rich.Selection.ApplyPropertyValue(System.Windows.Documents.TextElement.FontWeightProperty,FontWeights.Bold);
            note.Flush();
            var reopenedHost=new StackPanel();var reopened=new NoteSurface(fakeNotes,"sketchnote",reopenedHost);
            var reopenedText=StudioTestChildren(reopenedHost).OfType<RichTextBox>().Single();
            var persistedRun=StudioTestChildren(reopenedText.Document).OfType<System.Windows.Documents.Run>().Single(r=>r.Text.Contains("Старая заметка"));
            CheckStudio(persistedRun.FontWeight==FontWeights.Bold&&File.Exists(Path.Combine(fakeNotes,"sketchnote.txt")),"Formatted sketch persists without deleting legacy source");
            StudioTestClick(noteHost,"Перо");CheckStudio(inkCanvas.EditingMode==InkCanvasEditingMode.Ink&&rich.IsReadOnly,"Pen mode");
            StudioTestClick(noteHost,"Ластик");CheckStudio(inkCanvas.EditingMode==InkCanvasEditingMode.EraseByStroke,"Eraser mode");
            StudioTestClick(noteHost,"Текст");CheckStudio(!rich.IsReadOnly&&!inkCanvas.IsHitTestVisible,"Back to text mode");
            CheckStudio(d.ResizeMode==ResizeMode.CanResize,"No visible shell resize grip");
            log.Add("PASS all 8 widget preview materials and fonts, responsive media, compact volume, and legacy sketch formatting");
            var parsed=json.Deserialize<Placement>(json.Serialize(untouched));CheckStudio(!WidgetPart(parsed,"weekday")&&parsed.Look.Font=="Consolas","Widget styling round-trip");
            CheckStudio(Math.Abs(VolumeDelta(40,70)-.3)<.001&&VolumeDelta(50,150)==.5&&d.volumeSlider.Maximum==100,"Spotify volume control and delta");
            var solid=d.p.Layout["clock"].Draft();solid.Material="Сплошной цвет";solid.MaterialOpacity=1;solid.Look.Colors["background"]="#C01234";
            var swatch=new Border();StudioMaterial(swatch,solid);
            CheckStudio(swatch.Background is SolidColorBrush&&((SolidColorBrush)swatch.Background).Color==ColorBrush("#C01234").Color,"Flat custom background");
            solid.Material="Прозрачный";StudioMaterial(swatch,solid);ApplyCustomFrame(swatch,solid);
            CheckStudio(((SolidColorBrush)swatch.Background).Color.A==0,"Transparent has alpha zero even with saved color");
            var good=new LyricsRecord{trackName=" Sound & Light ",artistName="A B",duration=62,syncedLyrics="[00:02]Example"};
            CheckStudio(ExactLyricsHit(good,"sound & light","A B",61)&&!ExactLyricsHit(good,"sound & light","A B",66)&&!ExactLyricsHit(good,"sound & light","C D",62),"Auto-LRC strict matching");
            CheckStudio(!new Placement().StudioAutoLyrics,"Automatic lookup requires opt-in");
            log.Add("PASS widget font, per-element colors and clock resize");
            log.Add("PASS gallery and search");
            d.p.Layout["weather"].Visible=false;d.EditWidget("weather");measure();
            CheckStudio(d.stage.Children.Count==2&&!d.home.IsEnabled,"Inspector opened");
            var drawer=d.stage.Children[1];
            var pinned=StudioTestChildren(drawer).OfType<Border>().Single(x=>x.Name=="PinnedWidgetPreview");
            CheckStudio(!StudioTestChildren(drawer).OfType<ScrollViewer>().Any(scroll=>StudioTestChildren(scroll).Contains(pinned)),"Widget preview is outside settings scroll");
            var options=StudioTestChildren(drawer).OfType<ComboBox>().First(box=>Object.ReferenceEquals(box.ItemsSource,MaterialValues));
            options.SelectedItem="Стекло";measure();capture("02-widget");
            StudioTestClick(drawer,"Добавить на рабочий стол");
            CheckStudio(d.p.Layout["weather"].Visible&&d.p.Layout["weather"].Material=="Стекло"&&d.stage.Children.Count==2,"Inspector saves without closing");
            StudioTestClick(drawer,"Сохранить");StudioTestOutside((Grid)drawer);CheckStudio(d.stage.Children.Count==1,"Outside click dismisses widget settings");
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
            var synced=ReadTimedLyrics("[offset:+100]\n[00:02.30][00:05.1]Alpha\n[00:04]Beta\n[00:08.010]");
            CheckStudio(synced.Length==4&&TimedIndex(synced,1)==-1&&synced[TimedIndex(synced,4.1)].Text=="Beta"&&synced[TimedIndex(synced,5.1)].Text=="Alpha","LRC offset, repeated timestamps and seeking");
            CheckStudio(ReadTimedLyrics("[00:99]invalid").Length==0&&TimedIndex(synced,20)==3&&synced[3].Text=="","Invalid timestamp and blank line");
            CheckStudio(LyricsServiceUrl("Sound & Light","A B","Demo",62).Contains("Sound%20%26%20Light"),"Lyrics query encoding");
            log.Add("PASS lyric parser, offsets, repeated timestamps and seeking");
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
            d.Settings();measure();var settings=d.stage.Children[1];capture("05-settings");
            var version=StudioTestChildren(settings).OfType<TextBlock>().Single(x=>x.Name=="InstalledVersionLabel");
            CheckStudio(version.Text=="Версия "+InstalledVersion&&InstalledVersion=="0.10.4","Installed version in settings");
            var themeCards=StudioTestChildren(settings).OfType<Button>().Where(b=>b.Tag is string&&appPalettes.Any(v=>v.Id==(string)b.Tag)).ToArray();
            CheckStudio(themeCards.Length==7&&themeCards.All(b=>((StackPanel)b.Content).Children[0] is Border),"All 7 settings themes have a preview");
            var explicitStyle=d.p.Layout["weather"];explicitStyle.Theme="Glacier";var previousClockText=WidgetColor(d.p.Layout["clock"],"text");
            foreach(var v in appPalettes){
                var selected=themeCards.Single(b=>Equals(b.Tag,v.Id));selected.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                StudioTestClick(settings,"Сохранить");measure();
                CheckStudio(d.p.Theme==v.Id&&StudioBase.Color==ColorBrush(v.Base).Color&&d.WidgetTheme(d.p.Layout["clock"])==v.Id&&d.WidgetTheme(explicitStyle)=="Glacier","Shell theme and inheritance: "+v.Id);
                CheckStudio(WidgetColor(d.p.Layout["clock"],"text")==previousClockText,"Theme switch preserves explicit color");
                if(v.Id=="Paper"||v.Id=="Orchid")capture("12-theme-"+v.Id);
            }
            themeCards.Single(b=>Equals(b.Tag,"Midnight")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));StudioTestClick(settings,"Сохранить");
            explicitStyle.Theme=null;d.ApplyTheme();
            log.Add("PASS settings version, all seven app themes and inherited/independent widget appearance");
            var expanded=StudioTestChildren(settings).OfType<Expander>().Single(x=>Equals(x.Header,"Свой цвет"));expanded.IsExpanded=true;measure();
            var colorSample=StudioTestChildren(settings).OfType<Button>().Single(x=>System.Windows.Automation.AutomationProperties.GetName(x)=="Увеличить образец цвета");
            CheckStudio(colorSample.MinHeight==70,"Default color sample size");colorSample.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            CheckStudio(colorSample.MinHeight==108,"Color sample expands");capture("10-colors");
            StudioTestClick(settings,"Анимации");
            var motion=StudioTestChildren(settings).OfType<CheckBox>().Single(b=>Equals(b.Content,"Анимировать переходы"));
            motion.IsChecked=false;StudioTestClick(settings,"Сохранить");CheckStudio(!d.p.StudioMotion&&d.stage.Children.Count==2,"Settings saves without closing");
            StudioTestClick(settings,"Дополнительно");
            CheckStudio(StudioTestChildren(settings).OfType<Button>().Any(b=>Equals(b.Content,"Репозиторий DeskLayers на GitHub"))&&StudioTestChildren(settings).OfType<Button>().Any(b=>Equals(b.Content,"Скачать DeskLayers.exe вручную")),"GitHub and manual download buttons");
            measure();capture("09-updates");StudioTestOutside((Grid)settings);CheckStudio(d.stage.Children.Count==1&&d.editor==null,"Outside click dismisses settings");
            d.Settings();CheckStudio(d.stage.Children.Count==2,"Settings can reopen");
            log.Add("PASS settings tabs, animation toggle and navigation");
            log.Add("PASS");
        }catch(Exception e){log.Add(e.ToString());Environment.ExitCode=1;}
        File.WriteAllLines(path,log);
    }
}