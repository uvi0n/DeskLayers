using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

public partial class Desk {
    static readonly string[] WaveStyles={"mirror","bars","pixels","line","dots","smooth","silhouette","dot-mirror"};
    static readonly string[] SimpleWaveStyles={"smooth","mirror","bars","dots"};
    static readonly string[] WaveSlots={"right","left","top","track","controls","bottom"};
    MusicWave liveWave;
    SessionPeaks waveSource;
    DispatcherTimer waveTimer;

    static int WaveChoice(string value,string[] options){return Math.Max(0,Array.IndexOf(options,value));}
    static string MusicWaveSlot(Placement pos){return pos.Look.WaveOn?WaveSlots[WaveChoice(pos.Look.WaveSlot,WaveSlots)]:"off";}

    sealed class MusicWave:FrameworkElement {
        readonly double[] levels=new double[48];
        readonly double[] phase=new double[48];
        readonly bool preview;
        int style,count,quietSpectrumFrames;
        bool frequencyMode;
        double gain,release,widthFraction,x,y,priorEnergy,pulse,shapeTravel;
        bool side,flip;
        Brush ink,edge;
        public MusicWave(bool demo){preview=demo;Name="MusicVisualizer";IsHitTestVisible=false;ClipToBounds=true;
            // The settings preview is illustrative. Live positions are always stationary frequency bands.
            for(int i=0;i<levels.Length;i++)phase[i]=((i*53+7)%97)*.0648;
            SetMode(false);
        }
        public void SetLook(Placement pos,Brush fallbackInk,Brush fallbackAccent){
            var look=pos.Look;
            string slot=MusicWaveSlot(pos);side=slot=="left"||slot=="right";
            Width=side?LyricSetting(look.WaveWidth,75,25,100)*1.02:Double.NaN;
            Height=LyricSetting(look.WaveHeight,33,16,92);
            VerticalAlignment=VerticalAlignment.Center;
            Margin=side?(slot=="right"?new Thickness(8,0,0,0):new Thickness(0,0,8,0)):new Thickness(0,4,0,4);
            widthFraction=LyricSetting(look.WaveWidth,75,25,100)/100;
            x=LyricSetting(look.WaveX,0,-100,100)/100;y=LyricSetting(look.WaveY,0,-100,100)/100;
            style=WaveChoice(look.WaveStyle,WaveStyles);
            count=(int)LyricSetting(look.WaveDensity,30,12,48);
            gain=LyricSetting(look.WaveGain,1.35,.5,3);
            release=LyricSetting(look.WaveSmooth,46,0,95)/100;
            flip=look.WaveReverse;SetMode(frequencyMode);
            Opacity=LyricSetting(look.WaveOpacity,85,10,100)/100;
            var primary=WidgetColor(pos,"wave-ink");var secondary=WidgetColor(pos,"wave-accent");
            ink=primary==null?fallbackInk:ColorBrush(primary);
            edge=secondary==null?fallbackAccent:ColorBrush(secondary);
            InvalidateVisual();
        }
        void SetMode(bool spectrum){
            frequencyMode=spectrum;
            var state=preview?L("Пример визуализатора","Sample visualizer"):
                spectrum?(flip?L("Частоты: басы справа","Frequency spectrum: lows on the right"):L("Частоты: басы слева","Frequency spectrum: lows on the left")):
                L("Визуализатор: только громкость","Audio visualizer: volume only");
            System.Windows.Automation.AutomationProperties.SetName(this,state);ToolTip=state;
        }
        public void Clear(){
            quietSpectrumFrames=0;priorEnergy=pulse=shapeTravel=0;
            Array.Clear(levels,0,levels.Length);SetMode(false);InvalidateVisual();
        }
        internal bool HasFrequencyBands{get{return frequencyMode;}}
        double ShapeAt(int i){
            double t=i/(double)Math.Max(1,count-1);
            if(style==1||style==2)return .80+.20*Math.Sin(t*Math.PI);
            return .18+.82*Math.Pow(Math.Sin(t*Math.PI),.60);
        }
        internal static double VisiblePeak(double raw){
            // Compress the audible range: quiet passages on the OS mixer should still draw.
            if(!(raw>.00015)||Double.IsInfinity(raw))return 0;
            return Math.Pow(Math.Max(0,Math.Min(1,(20*Math.Log10(raw)+76)/64)),.75);
        }
        static double BandPeak(double[] bands){
            double peak=0;
            if(bands!=null)for(int i=0;i<bands.Length;i++)if(bands[i]>peak&&bands[i]<=1)peak=bands[i];
            return peak>.004?peak:0;
        }
        static double SoftBand(double[] bands,int first,int last){
            double peak=0;
            for(int i=Math.Max(0,first-2);i<Math.Min(bands.Length,last+2);i++){
                double v=bands[i];if(v<=.004||v>1||Double.IsNaN(v))continue;
                int distance=i<first?first-i:i>=last?i-last+1:0;
                peak=Math.Max(peak,v*(distance==0?1:distance==1?.68:.34));
            }
            return peak;
        }
        internal static double BarCenter(double start,double spacing,int index){return start+spacing*(index+.5);}
        public void Advance(double raw,double[] bands=null){
            bool valid=bands!=null&&bands.Length==PlaybackSpectrumAnalyzer.Bands;
            double fft=valid?BandPeak(bands):0,volume=VisiblePeak(raw);
            // Empty PCM must not hide an audible Windows meter, including quiet passages.
            if(!valid||fft>0||volume==0)quietSpectrumFrames=0;
            else quietSpectrumFrames=Math.Min(3,quietSpectrumFrames+1);
            bool spectrum=valid&&(fft>0||frequencyMode&&quietSpectrumFrames<3);
            double energy=spectrum?Math.Max(fft*.78,volume*.55):volume;
            double difference=energy-priorEnergy;priorEnergy=energy;
            // Phase only follows measured changes; no autonomous animation at a static level or silence.
            if(energy>0&&Math.Abs(difference)>.005)shapeTravel=(shapeTravel+Math.Abs(difference)*7.5)%(Math.PI*2);
            pulse=Math.Max(pulse*.62,Math.Min(1,Math.Max(0,difference)*2.1));
            bool changed=spectrum!=frequencyMode;
            if(changed)SetMode(spectrum);
            for(int i=0;i<count;i++){
                double contour=ShapeAt(i);
                double texture=.66+.34*Math.Cos(phase[i]+shapeTravel);
                double articulation=(.55+.45*contour)*(.67+.33*texture)+pulse*(.08+.25*texture);
                double target=energy*articulation;
                if(spectrum){
                    int first=i*bands.Length/count,last=(i+1)*bands.Length/count;
                    double nearby=SoftBand(bands,first,last);
                    target=Math.Max(nearby*(.92+pulse*.26),energy*articulation*.38);
                }
                // Soft saturation keeps loud neighboring bars distinct instead of flattening them all at 100%.
                target=1-Math.Exp(-target*gain*1.55);
                double before=levels[i];
                levels[i]+=(target-before)*(target>before?.82-release*.23:.43-release*.23);
                if(target==0&&levels[i]<.006)levels[i]=0;
                changed|=before!=levels[i];
            }
            if(changed)InvalidateVisual();
        }
        internal double SampleAt(int i){
            int index=flip?count-1-i:i;
            return preview?ShapeAt(index)*(.56+.40*Math.Sin(phase[index])):levels[index];
        }
        void TraceWave(StreamGeometryContext path,double start,double step,double half,double amplitude,bool invert,bool backwards){
            int direction=backwards?-1:1, index=backwards?count-1:0;
            Func<int,double> coord=i=>half+amplitude*SampleAt(i)*(invert?1:-1);
            Point from=new Point(BarCenter(start,step,index),coord(index));path.LineTo(from,true,true);
            for(int j=1;j<count;j++){
                index+=direction;Point to=new Point(BarCenter(start,step,index),coord(index));
                double mid=(from.X+to.X)*.5;
                path.BezierTo(new Point(mid,from.Y),new Point(mid,to.Y),to,true,true);from=to;
            }
        }
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);
            if(count<2||ActualWidth<4||ActualHeight<4||ink==null)return;
            double width=(ActualWidth-2)*(side?1:widthFraction),height=(ActualHeight-2)*.82,step=width/count;
            double x0=1+(ActualWidth-2-width)*(.5+x*.5),y0=1+(ActualHeight-2-height)*(.5+y*.5);
            // Side slots reserve their own column; offsets remain inside the element, away from title/controls.
            if(side){width*=.86;step=width/count;x0=1+(ActualWidth-2-width)*(.5+x*.5);}
            double half=y0+height*.5,bottom=y0+height;
            if(style==3||style==5){
                var baseline=new Pen(edge,1);dc.DrawLine(baseline,new Point(x0,half),new Point(x0+width,half));
            }
            if(style==3){
                var geometry=new StreamGeometry();
                using(var path=geometry.Open()){
                    path.BeginFigure(new Point(x0,half),false,false);
                    for(int i=0;i<count;i++)path.LineTo(new Point(BarCenter(x0,step,i),half-height*.49*SampleAt(i)*(i%2==0?1:-1)),true,true);
                    path.LineTo(new Point(x0+width,half),true,true);
                }
                var pen=new Pen(ink,Math.Max(1,Math.Min(2.4,step*.56))){LineJoin=PenLineJoin.Round};dc.DrawGeometry(null,pen,geometry);return;
            }
            if(style==5||style==6){
                bool filled=style==6;
                var shape=new StreamGeometry();
                using(var path=shape.Open()){
                    path.BeginFigure(new Point(x0,half),filled,filled);
                    TraceWave(path,x0,step,half,height*.49,false,false);
                    path.LineTo(new Point(x0+width,half),true,true);
                    if(filled)TraceWave(path,x0,step,half,height*.49,true,true);
                }
                shape.Freeze();
                dc.DrawGeometry(filled?ink:null,filled?null:new Pen(ink,Math.Max(1,Math.Min(2.4,step*.56))),shape);return;
            }
            int segments=Math.Max(4,Math.Min(13,(int)(height/3)));
            for(int i=0;i<count;i++){
                double v=Math.Min(1,SampleAt(i)),cx=BarCenter(x0,step,i),w=Math.Max(.65,step*(style==2?.82:.61)),radius=w*.5;
                Brush color=i>=count-1-count/5?edge:ink;
                if(style==0||style==1){
                    double len=Math.Max(1.3,v*height);
                    dc.DrawRoundedRectangle(color,null,new Rect(cx-w*.5,style==0?half-len*.5:bottom-len,w,len),radius,radius);
                }else if(style==2){
                    int filled=Math.Max(1,(int)Math.Ceiling(v*segments));
                    double band=height/segments;
                    for(int j=0;j<filled;j++)dc.DrawRectangle(j==filled-1?edge:ink,null,new Rect(cx-w*.5,bottom-(j+1)*band,w,Math.Max(.9,band-1)));
                }else if(style==7){
                    double band=height/(segments*2);
                    int filled=v>.025?Math.Max(1,(int)Math.Round(v*segments)):0;
                    double dot=Math.Max(.45,Math.Min(band*.30,step*.28));
                    for(int j=-filled;j<=filled;j++)dc.DrawEllipse(color,null,new Point(cx,half+j*band),dot,dot);
                }else dc.DrawEllipse(color,null,new Point(cx,bottom-1-height*.95*v),Math.Max(.8,radius),Math.Max(.8,radius));
            }
        }
    }

    void CheckMusicWaves(){
        var pos=p.Layout["music"];var original=pos.Look.Copy();var draft=pos.Draft();
        try{
            CheckStudio(!json.Deserialize<Placement>("{}").Look.WaveOn&&WavePreview(draft)==null,"Audio waves are off for older profiles");
            var editor=new StackPanel();int redraws=0;AddMusicVisualizerOptions(editor,draft,()=>redraws++);
            var style=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<ComboBox>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveStyle");
            var advanced=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<Expander>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveAdvanced");
            CheckStudio(style.Items.Count==4&&!advanced.IsExpanded,"Compact wave settings include stationary bars; fine controls are collapsed");
            System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<CheckBox>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveEnabled").IsChecked=true;
            System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<ComboBox>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveSlot").SelectedIndex=1;
            System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<TextBox>(StudioTestChildren(editor)),v=>v.Name=="WaveAccentColor").Text="rgb(31, 120, 229)";
            CheckStudio(redraws==3&&draft.Look.WaveOn&&draft.Look.WaveSlot=="left"&&WidgetColor(draft,"wave-accent")=="#1F78E5"&&!pos.Look.WaveOn,
                "Wave settings update only the draft; RGB accent is accepted");
            var drawing=(MusicWave)WavePreview(draft);drawing.Measure(new Size(100,50));drawing.Arrange(new Rect(0,0,100,50));
            var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(100,50,96,96,PixelFormats.Pbgra32);
            foreach(string shape in WaveStyles){
                draft.Look.WaveStyle=shape;drawing.SetLook(draft,ThemeWidgetInk(draft),ThemeWidgetAccent(draft));drawing.Measure(new Size(100,50));drawing.Arrange(new Rect(0,0,100,50));
                bitmap.Clear();bitmap.Render(drawing);var pixels=new byte[100*50*4];bitmap.CopyPixels(pixels,400,0);
                CheckStudio(Array.Exists(pixels,b=>b!=0),"Wave preview renders "+shape);
            }
            pos.Look=draft.Look.Copy();
            foreach(string preset in MusicLayoutKeys)foreach(string slot in WaveSlots){
                pos.Look.PlayerLayout=preset;pos.Look.WaveSlot=slot;PaintVisualizerLook(pos);ApplyMusicLayout(pos);
                CheckStudio(liveWave.Parent!=null&&(slot!="bottom"||ReferenceEquals(liveMusicBody.Children[liveMusicBody.Children.Count-1],liveWave)),"Live wave location "+preset+" / "+slot);
            }
            liveWave.Clear();liveWave.Advance(.40);
            double[] rise=new double[12];for(int i=0;i<rise.Length;i++)rise[i]=liveWave.SampleAt(i);
            CheckStudio(Array.TrueForAll(rise,v=>v>0)&&Array.Exists(rise,v=>Math.Abs(v-rise[0])>.05),"One peak excites distinct stationary columns immediately");
            for(int k=0;k<8;k++)liveWave.Advance(0);
            for(int i=0;i<rise.Length;i++)CheckStudio(liveWave.SampleAt(i)<rise[i],"Quiet playback lowers the same columns");
            liveWave.Clear();CheckStudio(liveWave.SampleAt((int)pos.Look.WaveDensity-1)==0,"Stopping playback clears the meter");
            var saved=json.Deserialize<Placement>(json.Serialize(pos.Draft()));
            CheckStudio(saved.Look.WaveOn&&saved.Look.WaveSlot=="bottom"&&saved.Look.WaveStyle=="dot-mirror"&&WidgetColor(saved,"wave-accent")=="#1F78E5","Wave choices survive persistence");
            draft.Look.Colors["text"]="#332211";draft.Look.WaveSmooth=90;draft.Look.WaveY=-70;
            var reset=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<Button>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveReset");
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var defaults=new WidgetLook();
            CheckStudio(draft.Look.WaveOn&&draft.Look.WaveSlot==defaults.WaveSlot&&draft.Look.WaveStyle==defaults.WaveStyle&&draft.Look.WaveY==0&&
                draft.Look.WaveSmooth==defaults.WaveSmooth&&!draft.Look.Colors.ContainsKey("wave-accent")&&draft.Look.Colors["text"]=="#332211",
                "Wave reset only restores the visualizer");
            CheckStudio(System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<ComboBox>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveSlot").SelectedIndex==0&&
                !System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<Expander>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveAdvanced").IsExpanded,"Wave reset refreshes simple controls and closes Advanced");
            CheckLiveWaveMotion(draft);
            CheckPlaybackSpectrum(liveWave);
            CheckStudio(SessionPeaks.MatchesName("Spotify","SPOTIFY.exe")&&!SessionPeaks.MatchesName("Game","SPOTIFY.exe"),"Meter matches only the selected app");
        }finally{pos.Look=original;PaintVisualizerLook(pos);ApplyMusicLayout(pos);}
    }

    void CheckLiveWaveMotion(Placement baseLook){
        var look=baseLook.Draft();look.Look.WaveSlot="bottom";
        var drawing=new MusicWave(false);var size=new Size(220,36);
        var bounds=new Rect(0,0,size.Width,size.Height);
        var pixels=new System.Windows.Media.Imaging.RenderTargetBitmap(220,36,96,96,PixelFormats.Pbgra32);
        Func<byte[]> snapshot=()=>{
            drawing.Measure(size);drawing.Arrange(bounds);drawing.UpdateLayout();pixels.Clear();pixels.Render(drawing);
            var image=new byte[220*36*4];pixels.CopyPixels(image,220*4,0);return image;
        };
        CheckStudio(MusicWave.VisiblePeak(0)==0&&MusicWave.VisiblePeak(.0008)>.15&&MusicWave.VisiblePeak(.04)>MusicWave.VisiblePeak(.0008),
            "Visual gain exposes quiet audio but never invents noise");
        foreach(string shape in WaveStyles){
            look.Look.WaveStyle=shape;
            drawing.SetLook(look,ThemeWidgetInk(look),ThemeWidgetAccent(look));drawing.Clear();
            drawing.Advance(.0008);drawing.Advance(.0008);var quiet=snapshot();
            drawing.Advance(.033);drawing.Advance(.079);var active=snapshot();
            bool different=false;for(int i=0;i<quiet.Length&&!different;i++)different=active[i]!=quiet[i];
            CheckStudio(different,"Live drawing moves with measured audio: "+shape);
            for(int i=0;i<36;i++)drawing.Advance(0);
            CheckStudio(drawing.SampleAt((int)look.Look.WaveDensity/2)==0,"Live drawing rests in silence: "+shape);
        }
        look.Look.WaveStyle="bars";drawing.SetLook(look,ThemeWidgetInk(look),ThemeWidgetAccent(look));
        drawing.Clear();drawing.Advance(.0008);var low=snapshot();
        int topPixels=0;for(int i=3;i<220*6*4;i+=4)if(low[i]!=0)topPixels++;
        drawing.Advance(.06);drawing.Advance(.09);var high=snapshot();
        int lowRows=0,highRows=0,differingColumns=0;
        for(int x=0;x<220;x++){
            int inLow=0,inHigh=0;
            for(int y=0;y<36;y++){
                if(low[(y*220+x)*4+3]!=0)inLow++;
                if(high[(y*220+x)*4+3]!=0)inHigh++;
            }
            lowRows=Math.Max(lowRows,inLow);highRows=Math.Max(highRows,inHigh);
            if((inLow!=0)!=(inHigh!=0))differingColumns++;
        }
        CheckStudio(topPixels==0&&highRows>lowRows+3&&differingColumns<=4,"Unlabeled bars jump vertically without moving sideways");
        var sparse=new double[PlaybackSpectrumAnalyzer.Bands];sparse[16]=.58;
        drawing.Clear();drawing.Advance(0,sparse);
        int peakCell=16*(int)look.Look.WaveDensity/PlaybackSpectrumAnalyzer.Bands;
        CheckStudio(drawing.HasFrequencyBands&&drawing.SampleAt(peakCell)>drawing.SampleAt((int)look.Look.WaveDensity-3)&&
            drawing.SampleAt(peakCell-1)>0,"Sparse stereo spectrum is visible across neighboring fixed bands");
    }

    static void CheckPlaybackSpectrum(MusicWave live){
        CheckStudio(SessionPeaks.AllowsSpectrum("Spotify.exe")&&SessionPeaks.AllowsSpectrum("ru.yandex.desktop.music")&&
            !SessionPeaks.AllowsSpectrum("chrome.exe")&&!SessionPeaks.AllowsSpectrum("ru.yandex.desktop.music.preview"),"PCM capture is restricted to known desktop players");
        var analyzer=new PlaybackSpectrumAnalyzer();
        var pcm=new short[PlaybackSpectrumAnalyzer.Size*2];
        int previous=-1;
        foreach(double hz in new[]{85d,1000d,6500d}){
            for(int i=0;i<PlaybackSpectrumAnalyzer.Size;i++){
                pcm[i*2]=(short)(16000*Math.Sin(2*Math.PI*hz*i/ProcessAudioSpectrum.SampleRate));pcm[i*2+1]=(short)-pcm[i*2];
            }
            var bars=analyzer.Append(pcm,PlaybackSpectrumAnalyzer.Size,false);
            int peak=0;for(int b=1;b<bars.Length;b++)if(bars[b]>bars[peak])peak=b;
            CheckStudio(peak>previous&&bars[peak]>.4&&PlaybackSpectrumAnalyzer.FrequencyEdge(peak)<=hz*1.35&&
                PlaybackSpectrumAnalyzer.FrequencyEdge(peak+1)>=hz*.70,"Real stereo signal has the expected low, mid or high FFT peak");
            live.Clear();live.Advance(.4,bars);
            CheckStudio(live.HasFrequencyBands,"Production visualizer consumes real FFT bands");
            previous=peak;
        }
        var silent=analyzer.Append(pcm,PlaybackSpectrumAnalyzer.Size,true);
        CheckStudio(Array.TrueForAll(silent,value=>value==0),"Silent PCM clears frequency bands");
        live.Clear();live.Advance(.4,silent);
        CheckStudio(!live.HasFrequencyBands&&live.SampleAt(0)>0,"Silent yet available PCM cannot hide measured playback volume");
        var strong=new double[PlaybackSpectrumAnalyzer.Bands];strong[15]=.7;
        live.Advance(.4,strong);
        CheckStudio(live.HasFrequencyBands,"Audio frequencies resume when the PCM signal returns");
        for(int i=0;i<3;i++)live.Advance(.4,silent);
        CheckStudio(!live.HasFrequencyBands&&live.SampleAt(0)>0,"Silent capture falls back after three measured frames");
        live.Clear();live.Advance(0,silent);
        CheckStudio(live.SampleAt(0)==0,"No sound is never faked");
        CheckStudio(ShouldReadWave(true,true,true,false)&&!ShouldReadWave(true,true,true,true)&&
            !ShouldReadWave(true,true,false,false)&&!ShouldReadWave(true,false,true,false),"Fullscreen, focus, pause and invisible widgets stop audio analysis");
    }

    void PaintVisualizerLook(Placement pos){if(liveWave!=null)liveWave.SetLook(pos,ThemeWidgetInk(pos),ThemeWidgetAccent(pos));}
    FrameworkElement WavePreview(Placement draft){
        if(!draft.Look.WaveOn)return null;
        var wave=new MusicWave(true);wave.SetLook(draft,ThemeWidgetInk(draft),ThemeWidgetAccent(draft));return wave;
    }
    static bool ShouldReadWave(bool enabled,bool visible,bool active,bool suppressed){
        return enabled&&visible&&active&&!suppressed;
    }
    void RefreshMusicVisualizer(Placement pos,string source){
        if(liveWave==null)return;
        bool on=ShouldReadWave(pos.Look.WaveOn,pos.Visible,playing,WidgetsSuppressed)&&!IsDesignSelfTest;
        if(!on)source=null;
        if(waveSource!=null&&!String.Equals(waveSource.Source,source,StringComparison.OrdinalIgnoreCase)){
            waveSource.Stop();waveSource=null;if(waveTimer!=null)waveTimer.Stop();liveWave.Clear();
        }
        if(String.IsNullOrEmpty(source))return;
        if(waveTimer==null){
            waveTimer=new DispatcherTimer(DispatcherPriority.Background);
            waveTimer.Tick+=(sender,args)=>{
                var selected=waveSource;if(selected==null)return;
                var music=p.Layout["music"];
                if(!ShouldReadWave(music.Look.WaveOn,music.Visible,playing,WidgetsSuppressed)){RefreshMusicVisualizer(music,null);return;}
                liveWave.Advance(selected.Level,selected.Spectrum);
            };
        }
        // Turning off UI transitions must not silently disable an explicitly enabled audio meter.
        var interval=TimeSpan.FromMilliseconds(p.StudioMotion&&SystemParameters.ClientAreaAnimation?33:70);
        if(waveTimer.Interval!=interval)waveTimer.Interval=interval;
        if(waveSource==null)waveSource=new SessionPeaks(source);
        if(!waveTimer.IsEnabled)waveTimer.Start();
    }
    void AddWaveColor(Panel box,Placement draft,string key,string title,Brush fallback,Action redraw){
        box.Children.Add(StudioTitle(title,13));
        var row=new DockPanel{Margin=new Thickness(0,4,0,4)};
        var swatch=new Border{Width=28,CornerRadius=new CornerRadius(5),Margin=new Thickness(0,0,6,0)};
        DockPanel.SetDock(swatch,Dock.Left);row.Children.Add(swatch);
        var input=new TextBox{Name=key=="wave-ink"?"WavePrimaryColor":"WaveAccentColor",Text=WidgetColor(draft,key)??"",
            ToolTip=L("HEX или RGB. Пустое поле берёт цвет темы.","HEX or RGB. Leave blank for the theme color.")};
        System.Windows.Automation.AutomationProperties.SetName(input,title);row.Children.Add(input);box.Children.Add(row);
        Action sync=()=>{string value=WidgetColor(draft,key);swatch.Background=value==null?fallback:ColorBrush(value);};sync();
        input.TextChanged+=(sender,args)=>{
            string value=NormalizeColorInput(input.Text);
            if(String.IsNullOrWhiteSpace(input.Text))draft.Look.Colors.Remove(key);
            else if(value!=null)draft.Look.Colors[key]=value;
            else return;
            sync();redraw();
        };
        var palette=new StackPanel();
        var expander=new Expander{Header=L("Палитра и пипетка","Palette and eyedropper"),Content=palette,Foreground=StudioMuted,Margin=new Thickness(0,3,0,8)};
        expander.Expanded+=(sender,args)=>{if(palette.Children.Count==0)StudioColorPicker(palette,input);};box.Children.Add(expander);
    }
    static void WaveChoicePicker(Panel box,string name,string label,string[] keys,string[] captions,string value,Action<string> changed){
        box.Children.Add(StudioTitle(label,13));
        var menu=new ComboBox{Name=name,Margin=new Thickness(0,4,0,10)};
        System.Windows.Automation.AutomationProperties.SetName(menu,label);
        for(int i=0;i<keys.Length;i++)menu.Items.Add(new ComboBoxItem{Content=captions[i]});
        menu.SelectedIndex=WaveChoice(value,keys);box.Children.Add(menu);
        menu.SelectionChanged+=(sender,args)=>{if(menu.SelectedIndex>=0)changed(keys[menu.SelectedIndex]);};
    }
    void AddMusicVisualizerOptions(StackPanel box,Placement draft,Action redraw){
        var look=draft.Look;
        var on=Option(box,L("Показывать визуализатор","Show audio visualizer"),look.WaveOn);on.Name="MusicWaveEnabled";
        var content=new StackPanel();box.Children.Add(content);content.Visibility=ShowIf(look.WaveOn);
        Action onToggle=()=>{look.WaveOn=on.IsChecked==true;content.Visibility=ShowIf(look.WaveOn);redraw();};
        on.Checked+=(sender,args)=>onToggle();on.Unchecked+=(sender,args)=>onToggle();
        PopulateMusicVisualizerOptions(content,draft,redraw);
    }
    void PopulateMusicVisualizerOptions(StackPanel content,Placement draft,Action redraw){
        var look=draft.Look;
        var hint=Label(L("Двигается только от звука плеера. Если частоты недоступны, показывает громкость.",
            "Moves only with player audio. Shows volume when frequency data is unavailable."),12,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new Thickness(0,0,0,10);content.Children.Add(hint);
        string[] styles=SimpleWaveStyles;
        string[] labels={L("Плавная линия","Smooth line"),L("Зеркальная волна","Mirrored wave"),L("Столбики","Bars"),L("Точки","Dots")};
        if(Array.IndexOf(WaveStyles,look.WaveStyle)>=0&&Array.IndexOf(styles,look.WaveStyle)<0){
            styles=new[]{styles[0],styles[1],styles[2],styles[3],look.WaveStyle};
            labels=new[]{labels[0],labels[1],labels[2],labels[3],L("Мой сохранённый стиль","My saved style")};
        }
        WaveChoicePicker(content,"MusicWaveStyle",L("Стиль","Style"),styles,labels,look.WaveStyle,v=>{
            if(look.WaveStyle==v)return;look.WaveStyle=v;redraw();
        });
        WaveChoicePicker(content,"MusicWaveSlot",L("Расположение","Placement"),WaveSlots,
            new[]{L("Справа от трека","Right of track"),L("Слева от трека","Left of track"),L("В самом верху","At the top"),L("Перед прогрессом","Before progress"),L("Над текстом песни","Above lyrics"),L("В самом низу","At the bottom")},
            look.WaveSlot,v=>{look.WaveSlot=v;redraw();});
        var details=new StackPanel();
        var advanced=new Expander{Name="MusicWaveAdvanced",Header=L("Дополнительно","Advanced"),Content=details,Margin=new Thickness(0,2,0,0),Foreground=StudioMuted};
        content.Children.Add(advanced);
        AddWaveColor(details,draft,"wave-ink",L("Основной цвет","Main color"),ThemeWidgetInk(draft),redraw);
        AddWaveColor(details,draft,"wave-accent",L("Цвет акцента","Accent color"),ThemeWidgetAccent(draft),redraw);
        Action<string,string,double,double,double,double,Action<double>> slider=(name,label,min,max,tick,value,save)=>
            AddLyricRange(details,name,label,min,max,tick,LyricSetting(value,min,min,max),save,x=>x.ToString("0.##"),redraw);
        slider("WaveWidth",L("Ширина","Width"),25,100,1,look.WaveWidth,x=>look.WaveWidth=x);
        slider("WaveHeight",L("Высота","Height"),16,92,1,look.WaveHeight,x=>look.WaveHeight=x);
        slider("WaveHorizontal",L("Смещение по горизонтали","Horizontal offset"),-100,100,1,look.WaveX,x=>look.WaveX=x);
        slider("WaveVertical",L("Смещение по вертикали","Vertical offset"),-100,100,1,look.WaveY,x=>look.WaveY=x);
        slider("WaveDensity",L("Плотность","Density"),12,48,1,look.WaveDensity,x=>look.WaveDensity=x);
        slider("WaveOpacity",L("Непрозрачность","Opacity"),10,100,1,look.WaveOpacity,x=>look.WaveOpacity=x);
        slider("WaveGain",L("Чувствительность","Sensitivity"),.5,3,.05,look.WaveGain,x=>look.WaveGain=x);
        slider("WaveSmoothing",L("Плавность","Smoothing"),0,95,1,look.WaveSmooth,x=>look.WaveSmooth=x);
        var reverse=Option(details,L("Отразить по горизонтали","Mirror horizontally"),look.WaveReverse);
        reverse.Checked+=(sender,args)=>{look.WaveReverse=true;redraw();};
        reverse.Unchecked+=(sender,args)=>{look.WaveReverse=false;redraw();};
        var reset=new Button{Name="MusicWaveReset",Content=L("Сбросить настройки волн","Reset wave settings"),HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,8,0,0)};
        reset.Click+=(sender,args)=>{
            var defaults=new WidgetLook();
            look.WaveStyle=defaults.WaveStyle;look.WaveSlot=defaults.WaveSlot;look.WaveReverse=defaults.WaveReverse;
            look.WaveWidth=defaults.WaveWidth;look.WaveHeight=defaults.WaveHeight;look.WaveX=defaults.WaveX;look.WaveY=defaults.WaveY;
            look.WaveDensity=defaults.WaveDensity;look.WaveOpacity=defaults.WaveOpacity;look.WaveGain=defaults.WaveGain;look.WaveSmooth=defaults.WaveSmooth;
            look.Colors.Remove("wave-ink");look.Colors.Remove("wave-accent");
            content.Children.Clear();PopulateMusicVisualizerOptions(content,draft,redraw);redraw();
        };
        content.Children.Add(reset);
    }
}
