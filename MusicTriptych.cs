using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

public partial class Desk {
    sealed class TriptychHud : Grid {
        readonly Desk desk;
        readonly bool example;
        readonly TextBlock state,date,clock,album,progress;
        readonly DispatcherTimer timer;
        Placement pos;
        readonly Border topRule,centerRule,rightRule;
        readonly Path glyphRing;
        public TriptychHud(Desk owner,Placement style,bool preview,FrameworkElement artwork,StackPanel info,
            FrameworkElement source,FrameworkElement timeline,FrameworkElement buttons,FrameworkElement volume,
            FrameworkElement lyrics,FrameworkElement wave,string slot){
            desk=owner;pos=style;example=preview;Name="TriptychMusicHud";
            var root=new StackPanel{Margin=new Thickness(1,1,1,1)};Children.Add(root);
            Brush ink=WidgetBrush(style,"text",owner.ThemeWidgetInk(style));
            Brush accent=WidgetBrush(style,"accent",owner.ThemeWidgetAccent(style));
            topRule=HudRule(ink,.78,11);root.Children.Add(topRule);
            if(wave!=null&&slot=="top")root.Children.Add(wave);
            var lanes=new Grid{Margin=new Thickness(0,7,0,9)};
            lanes.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(.66,GridUnitType.Star)});
            lanes.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.43,GridUnitType.Star)});
            lanes.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1.32,GridUnitType.Star)});
            root.Children.Add(lanes);
            var left=new StackPanel{Margin=new Thickness(0,0,13,0)};
            state=HudLabel("HudPlayback",11,ink);left.Children.Add(state);
            var ring=new Path{Data=Geometry.Parse("M2,13 A10,10 0 0 1 21,8 M22,12 A10,10 0 0 1 3,17"),
                Stretch=Stretch.Uniform,Stroke=ink,StrokeThickness=1.6,Width=24,Height=24,
                HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,6,6,0),IsHitTestVisible=false};
            glyphRing=ring;left.Children.Add(ring);
            if(source!=null){source.Margin=new Thickness(0,3,0,0);left.Children.Add(source);}
            lanes.Children.Add(left);
            var center=new StackPanel{Margin=new Thickness(12,0,16,0)};
            info.HorizontalAlignment=HorizontalAlignment.Stretch;info.VerticalAlignment=VerticalAlignment.Top;
            info.Opacity=1;info.IsHitTestVisible=true;
            if(info.Children.Count>0&&info.Children[0] is TextBlock)((TextBlock)info.Children[0]).FontSize=18;
            center.Children.Add(info);
            centerRule=HudRule(accent,.48,5);center.Children.Add(centerRule);
            if(artwork!=null){
                artwork.Width=artwork.Height=76;artwork.Margin=new Thickness(0,3,0,0);
                artwork.HorizontalAlignment=HorizontalAlignment.Left;artwork.VerticalAlignment=VerticalAlignment.Top;
                center.Children.Add(artwork);
            }
            album=HudLabel("HudAlbum",11,ink);album.Margin=new Thickness(0,6,0,0);center.Children.Add(album);
            if(wave!=null&&slot=="left")center.Children.Add(wave);
            Grid.SetColumn(center,1);lanes.Children.Add(center);
            var right=new StackPanel{Margin=new Thickness(12,0,0,0)};
            date=HudLabel("HudDate",11,ink);right.Children.Add(date);
            rightRule=HudRule(accent,.48,4);right.Children.Add(rightRule);
            clock=HudLabel("HudClock",24,ink);right.Children.Add(clock);
            progress=HudLabel("HudProgress",11,accent);progress.Margin=new Thickness(0,5,0,0);right.Children.Add(progress);
            if(wave!=null&&slot=="right")right.Children.Add(wave);
            Grid.SetColumn(right,2);lanes.Children.Add(right);
            if(timeline!=null)root.Children.Add(timeline);
            if(wave!=null&&slot=="track")root.Children.Add(wave);
            if(buttons!=null){buttons.Opacity=1;buttons.IsHitTestVisible=HasInteractiveMusicButtons(buttons);root.Children.Add(buttons);}
            if(volume!=null)root.Children.Add(volume);
            if(wave!=null&&slot=="controls")root.Children.Add(wave);
            if(lyrics!=null)root.Children.Add(lyrics);
            if(wave!=null&&slot=="bottom")root.Children.Add(wave);
            if(!example&&!IsDesignSelfTest){
                timer=new DispatcherTimer(DispatcherPriority.Background){Interval=TimeSpan.FromSeconds(1)};
                timer.Tick+=(s,e)=>Refresh();
                Loaded+=(s,e)=>SyncTimer();Unloaded+=(s,e)=>timer.Stop();IsVisibleChanged+=(s,e)=>SyncTimer();
            }
            Refresh();
        }
        internal void UpdateInk(Brush ink,Brush accent){
            state.Foreground=date.Foreground=clock.Foreground=album.Foreground=ink;
            progress.Foreground=accent;glyphRing.Stroke=topRule.Background=ink;
            centerRule.Background=rightRule.Background=accent;
        }
        static Border HudRule(Brush brush,double opacity,double margin){
            return new Border{Height=1,Background=brush,Opacity=opacity,Margin=new Thickness(0,4,0,margin),IsHitTestVisible=false};
        }
        static TextBlock HudLabel(string name,double size,Brush ink){
            return new TextBlock{Name=name,FontSize=size,Foreground=ink,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
        }
        void SyncTimer(){if(IsLoaded&&IsVisible){Refresh();timer.Start();}else timer.Stop();}
        static void Set(TextBlock target,string text){if(target.Text!=text)target.Text=text;}
        void Refresh(){
            var now=example?new DateTime(2026,12,4,1,2,11):DateTime.Now;
            var culture=UiCulture;
            Set(state,(example||desk.playing?L("ИГРАЕТ","PLAYING"):desk.session!=null?L("ПАУЗА","PAUSED"):L("НЕТ ПЛЕЕРА","NO PLAYER")));
            Set(date,now.ToString("ddd, d MMM yyyy",culture).ToUpper(culture));Set(clock,now.ToString("HH:mm:ss",culture));
            string name=example?L("Северный свет","Northern Light"):desk.studioTrackAlbum;
            Set(album,String.IsNullOrWhiteSpace(name)?"":L("АЛЬБОМ: ","ALBUM: ")+name.ToUpper(culture));
            var length=example?138:desk.duration.TotalSeconds;
            var current=example?71:Math.Max(0,Math.Min(length,desk.CurrentMediaSeconds()));
            var format=length>=3600?@"h\:mm\:ss":@"m\:ss";
            Set(progress,!pos.Time&&!pos.TrackBar||length<=0?"":TimeSpan.FromSeconds(current).ToString(format)+" / "+TimeSpan.FromSeconds(length).ToString(format));
        }
    }

    void CheckTriptychHud(SavedWidgetStyle preset){
        var style=preset.Appearance;
        var view=DraftPreview("music",WidgetPresetAppearance(style),true,true,true);
        var display=DraftPreviewNodes(view).OfType<TriptychHud>().Single();
        var parts=DraftPreviewNodes(display).OfType<TextBlock>().Where(x=>x.Name.StartsWith("Hud",StringComparison.Ordinal)).ToDictionary(x=>x.Name,x=>x.Text);
        CheckStudio(parts.ContainsKey("HudPlayback")&&parts["HudClock"]=="01:02:11"&&parts["HudProgress"]=="1:11 / 2:18"&&
            parts["HudAlbum"].Length>8&&(((Border)view).Background as SolidColorBrush).Color.A==0,"Triptych art uses the real preset layout and transparent frame");
        var copy=SpawnWidgetStyle(preset);
        CheckStudio(copy!=null&&MusicLayoutKey(p.Layout[copy])=="triptych"&&
            DraftPreviewNodes((FrameworkElement)tiles[copy].Content).OfType<TriptychHud>().Count()==1,"Triptych is a functioning independent desktop music widget");
        RemoveWidgetCopies(new[]{copy});
    }
}
