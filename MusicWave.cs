using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;

public partial class Desk {
    static readonly string[] WaveStyles={"mirror","bars","pixels","line","dots","smooth","silhouette","dot-mirror"};
    static readonly string[] WaveSlots={"right","left","top","track","controls","bottom"};
    static readonly string[] WavePalettes={"classic","gradient","flow","pulse","gradient-pulse"};
    MusicWave liveWave;
    SessionPeaks waveSource;
    readonly WaveFrameClock liveWaveFrames=new WaveFrameClock();
    bool waveRendering;
    double nextAudioSample,lastWaveTimestamp;
    MusicWave watchedWave;
    bool waveLifecycleWired;
    sealed class AttachedWave {
        public MusicWave View;
        public Placement Placement;
        public bool Preview;
        public WaveRunMode Mode;
        public readonly System.Diagnostics.Stopwatch Clock=new System.Diagnostics.Stopwatch();
    }
    readonly List<AttachedWave> attachedWaves=new List<AttachedWave>();
    string wavePlayerSource;
    readonly System.Diagnostics.Stopwatch decorativeClock=new System.Diagnostics.Stopwatch();
    enum WaveRunMode { Off, Rest, Still, Decorative, Audio }
    WaveRunMode waveRunMode;

    // Draw with WPF's composition clock, not a low-priority dispatcher timer competing
    // with media, input and layout. Bound updates on high-refresh monitors and ignore
    // repeated timestamps (Rendering can be raised more than once for the same frame).
    sealed class WaveFrameClock {
        internal const double FrameInterval=1.0/60, AudioInterval=1.0/30;
        double previous=Double.NaN,next;
        public void Reset(){previous=Double.NaN;next=0;}
        public bool Accept(double now,out double delta){
            delta=0;
            if(Double.IsNaN(now)||Double.IsInfinity(now))return false;
            if(Double.IsNaN(previous)||now<previous){
                previous=now;next=now+FrameInterval;delta=FrameInterval;return true;
            }
            if(now<=previous||now+.0008<next)return false;
            delta=Math.Min(.064,now-previous);
            previous=now;
            next=now-next>FrameInterval?now+FrameInterval:next+FrameInterval;
            return true;
        }
    }

    static int WaveChoice(string value,string[] options){return Math.Max(0,Array.IndexOf(options,value));}
    static string MusicWaveSlot(Placement pos){return pos.Look.WaveOn?WaveSlots[WaveChoice(pos.Look.WaveSlot,WaveSlots)]:"off";}

    sealed class MusicWave:FrameworkElement {
        readonly double[] levels=new double[48];
        readonly double[] phase=new double[48],contour=new double[48],audioTargets=new double[48];
        Pen centerPen,linePen;
        double linePenWidth;
        readonly bool preview;
        int style,count,quietSpectrumFrames;
        bool frequencyMode,audioReactive,decorativeFrame;
        double gain,release,widthFraction,x,y,priorEnergy,pulse,shapeTravel;
        bool side,flip;
        Brush ink,edge;
        LinearGradientBrush gradient;
        int paletteMode;
        double paletteTime;
        double playbackActivity=1,waveOpacity=1;
        double ActivityScale {get{return playbackActivity*playbackActivity*(3-2*playbackActivity);}}
        internal bool HasPlaybackFrame {get{return playbackActivity>0;}}
        internal void SetPlaybackActivity(double value){
            if(playbackActivity==value)return;
            playbackActivity=value;Opacity=waveOpacity*ActivityScale;InvalidateVisual();
        }
        internal void AdvancePlaybackActivity(bool active,double elapsed){
            const double fadeOutSeconds=.40,fadeInSeconds=.18;
            double remaining=active?1-playbackActivity:playbackActivity;
            double step=Math.Max(0,elapsed)/(active?fadeInSeconds:fadeOutSeconds);
            if(remaining<=step+.000001)SetPlaybackActivity(active?1:0);
            else SetPlaybackActivity(playbackActivity+(active?step:-step));
        }
        internal LinearGradientBrush GradientPalette {get{return gradient;}}
        internal double PaletteOpacity {get{return ink==null?1:ink.Opacity;}}
        static Color WaveSolidColor(Brush brush,Color fallback){
            var solid=brush as SolidColorBrush;
            return solid==null?fallback:solid.Color;
        }
        internal static double WavePaletteShift(double elapsed){return .28*Math.Sin(elapsed*Math.PI*2/4.5);}
        internal static double WavePalettePulse(double elapsed){return .60+.40*(.5+.5*Math.Cos(elapsed*Math.PI*2/2.5));}
        void UpdatePaletteMotion(double elapsed){
            if(paletteMode<2)return;
            paletteTime=(paletteTime+elapsed)%22.5;
            if(paletteMode==3||paletteMode==4){
                var alpha=WavePalettePulse(paletteTime);
                ink.Opacity=alpha;
                if(!ReferenceEquals(ink,edge))edge.Opacity=alpha;
            }
            if(paletteMode==2)InvalidateVisual();
        }
        void ResetPaletteMotion(){
            paletteTime=0;
            if(paletteMode==3||paletteMode==4){
                ink.Opacity=1;
                if(!ReferenceEquals(ink,edge))edge.Opacity=1;
            }
        }
        public MusicWave(bool demo){preview=demo;Name="MusicVisualizer";IsHitTestVisible=false;ClipToBounds=true;
            // Positions remain stationary; decorative and measured sound modes vary only level.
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
            for(int i=0;i<count;i++){
                double sine=Math.Sin(i*Math.PI/Math.Max(1,count-1));
                contour[i]=(style==1||style==2)?.80+.20*sine:.18+.82*Math.Pow(Math.Max(0,sine),.60);
            }
            gain=LyricSetting(look.WaveGain,1.35,.5,3);
            release=LyricSetting(look.WaveSmooth,46,0,95)/100;
            flip=look.WaveReverse;audioReactive=look.WaveAudioReactive;SetMode(frequencyMode);
            waveOpacity=LyricSetting(look.WaveOpacity,85,10,100)/100;Opacity=waveOpacity*ActivityScale;
            var primary=WidgetColor(pos,"wave-ink");var secondary=WidgetColor(pos,"wave-accent");
            ink=primary==null?fallbackInk:ColorBrush(primary);
            edge=secondary==null?fallbackAccent:ColorBrush(secondary);
            if(ink==null)ink=Brushes.White;
            if(edge==null)edge=ink;
            paletteMode=WaveChoice(look.WavePalette,WavePalettes);
            gradient=null;
            if(paletteMode==1||paletteMode==2||paletteMode==4){
                var start=WaveSolidColor(ink,Colors.White);var end=WaveSolidColor(edge,Colors.DeepSkyBlue);
                var middle=WidgetColor(pos,"wave-third");
                gradient=new LinearGradientBrush{MappingMode=BrushMappingMode.Absolute,SpreadMethod=GradientSpreadMethod.Reflect};
                gradient.GradientStops.Add(new GradientStop(start,0));
                if(middle!=null)gradient.GradientStops.Add(new GradientStop(WaveSolidColor(ColorBrush(middle),start),.5));
                gradient.GradientStops.Add(new GradientStop(end,1));
                ink=edge=gradient;
            }else if(paletteMode==3){ink=ink.CloneCurrentValue();edge=edge.CloneCurrentValue();}
            ResetPaletteMotion();
            centerPen=edge==null?null:new Pen(edge,1);
            linePen=null;
            InvalidateVisual();
        }
        void SetMode(bool spectrum){
            frequencyMode=spectrum;
            var state=preview?L("Пример волн","Wave preview"):
                !audioReactive?L("Декоративные волны","Decorative waves"):
                spectrum?(flip?L("Частоты: басы справа","Frequency spectrum: lows on the right"):L("Частоты: басы слева","Frequency spectrum: lows on the left")):
                L("Волны от звука плеера","Player audio waves");
            System.Windows.Automation.AutomationProperties.SetName(this,state);
        }
        public void Clear(){
            quietSpectrumFrames=0;priorEnergy=pulse=shapeTravel=0;decorativeFrame=false;
            ResetPaletteMotion();
            Array.Clear(levels,0,levels.Length);Array.Clear(audioTargets,0,audioTargets.Length);SetMode(false);InvalidateVisual();
        }
        public void AdvanceDecorative(double elapsed,double paletteDelta=0){
            if(paletteDelta>0)UpdatePaletteMotion(paletteDelta);
            // Sample continuous, out-of-phase vertical bounce envelopes at fixed column centers.
            // A broad beat ties the columns together while their individual peaks remain distinct.
            double time=elapsed*(1.12-release*.50);
            double beat=.5+.5*Math.Sin(time*5.7);
            beat*=beat;
            decorativeFrame=true;
            for(int i=0;i<count;i++){
                double t=i/(double)Math.Max(1,count-1);
                double bounce=.5+.5*Math.Sin(time*(5.2+t*1.4)+phase[i]*.72+t*4);
                double swell=.5+.5*Math.Cos(time*2.35+t*8);
                double target=.10+contour[i]*(.14+.43*bounce+.21*swell+.12*beat);
                levels[i]=Math.Min(1,target*(.78+gain*.16));
            }
            InvalidateVisual();
        }
        internal bool HasFrequencyBands{get{return frequencyMode;}}
        double ShapeAt(int i){return contour[i];}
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
            AcceptAudio(raw,bands);
            PresentAudio(WaveFrameClock.AudioInterval);
        }
        public void AcceptAudio(double raw,double[] bands){
            decorativeFrame=false;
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
            if(spectrum!=frequencyMode)SetMode(spectrum);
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
                audioTargets[i]=1-Math.Exp(-target*gain*1.55);
            }
        }
        internal struct WaveSmoothingFrame {
            readonly double elapsed,smoothing;
            double attack,release;
            public WaveSmoothingFrame(double elapsed,double smoothing){
                this.elapsed=elapsed;this.smoothing=smoothing;attack=release=-1;
            }
            public double Apply(double before,double target){
                if(before==target)return before;
                double amount;
                if(target>before){
                    if(attack<0)attack=1-Math.Exp(-elapsed/(.017+smoothing*.020));
                    amount=attack;
                }else{
                    if(release<0)release=1-Math.Exp(-elapsed/(.058+smoothing*.062));
                    amount=release;
                }
                return before+(target-before)*amount;
            }
        }
        public void PresentAudio(double elapsed){
            UpdatePaletteMotion(elapsed);
            var frame=new WaveSmoothingFrame(elapsed,release);
            bool changed=false;
            for(int i=0;i<count;i++){
                double before=levels[i],target=audioTargets[i];
                if(before==target)continue;
                double after=frame.Apply(before,target);
                if(target==0&&after<.006)after=0;
                else if(Math.Abs(target-after)<.00015)after=target;
                levels[i]=after;
                changed|=Math.Abs(before-after)>.00001;
            }
            if(changed)InvalidateVisual();
        }
        Pen WavePen(double step){
            double thickness=Math.Max(1,Math.Min(2.4,step*.56));
            if(linePen==null||thickness!=linePenWidth){
                linePenWidth=thickness;linePen=new Pen(ink,thickness){LineJoin=PenLineJoin.Round};
            }
            return linePen;
        }
        internal double SampleAt(int i){
            int index=flip?count-1-i:i;
            return (preview&&!decorativeFrame?ShapeAt(index)*(.56+.40*Math.Sin(phase[index])):levels[index])*ActivityScale;
        }
        void TraceWave(StreamGeometryContext path,double start,double step,double half,double amplitude,bool invert,bool backwards){
            int direction=backwards?-1:1, index=backwards?count-1:0;
            double factor=amplitude*(invert?1:-1);
            Point from=new Point(BarCenter(start,step,index),half+factor*SampleAt(index));path.LineTo(from,true,true);
            for(int j=1;j<count;j++){
                index+=direction;Point to=new Point(BarCenter(start,step,index),half+factor*SampleAt(index));
                double mid=(from.X+to.X)*.5;
                path.BezierTo(new Point(mid,from.Y),new Point(mid,to.Y),to,true,true);from=to;
            }
        }
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);
            if(!HasPlaybackFrame||count<2||ActualWidth<4||ActualHeight<4||ink==null)return;
            double width=(ActualWidth-2)*(side?1:widthFraction),height=(ActualHeight-2)*.82,step=width/count;
            double x0=1+(ActualWidth-2-width)*(.5+x*.5),y0=1+(ActualHeight-2-height)*(.5+y*.5);
            // Side slots reserve their own column; offsets remain inside the element, away from title/controls.
            if(side){width*=.86;step=width/count;x0=1+(ActualWidth-2-width)*(.5+x*.5);}
            double half=y0+height*.5,bottom=y0+height;
            if(gradient!=null){
                // Absolute coordinates keep one palette across the entire wave, not one gradient per bar.
                double offset=paletteMode==2?WavePaletteShift(paletteTime)*width:0;
                var start=new Point(x0+offset,half);var end=new Point(x0+width+offset,half);
                if(gradient.StartPoint!=start)gradient.StartPoint=start;
                if(gradient.EndPoint!=end)gradient.EndPoint=end;
            }
            if(style==3||style==5){
                if(centerPen!=null)dc.DrawLine(centerPen,new Point(x0,half),new Point(x0+width,half));
            }
            if(style==3){
                var geometry=new StreamGeometry();
                using(var path=geometry.Open()){
                    path.BeginFigure(new Point(x0,half),false,false);
                    for(int i=0;i<count;i++)path.LineTo(new Point(BarCenter(x0,step,i),half-height*.49*SampleAt(i)*(i%2==0?1:-1)),true,true);
                    path.LineTo(new Point(x0+width,half),true,true);
                }
                geometry.Freeze();dc.DrawGeometry(null,WavePen(step),geometry);return;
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
                dc.DrawGeometry(filled?ink:null,filled?null:WavePen(step),shape);return;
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

    void CheckMusicWaves(string evidenceDirectory=null){
        var pos=p.Layout["music"];var original=pos.Look.Copy();var draft=pos.Draft();
        try{
            var legacy=json.Deserialize<Placement>("{}").Look;
            CheckStudio(!legacy.WaveOn&&!legacy.WaveAudioReactive&&WavePreview(draft)==null,"Waves stay off for older profiles unless enabled, and audio is opt-in");
            var editor=new StackPanel();int redraws=0;AddMusicVisualizerOptions(editor,draft,()=>redraws++);
            var style=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<ComboBox>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveStyle");
            var advanced=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<Expander>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveAdvanced");
            CheckStudio(style.Items.Count==WaveStyles.Length&&!advanced.IsExpanded,"All wave styles are directly selectable; fine controls are collapsed");
            System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<CheckBox>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveEnabled").IsChecked=true;
            System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<ComboBox>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveSlot").SelectedIndex=1;
            System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<TextBox>(StudioTestChildren(editor)),v=>v.Name=="WaveAccentColor").Text="rgb(31, 120, 229)";
            CheckStudio(redraws==3&&draft.Look.WaveOn&&draft.Look.WaveSlot=="left"&&WidgetColor(draft,"wave-accent")=="#1F78E5"&&!pos.Look.WaveOn,
                "Wave settings update only the draft; RGB accent is accepted");
            var audio=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<CheckBox>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveAudioReactive");
            CheckStudio(audio.IsChecked==false,"Enabled waves do not request audio capture by default");
            audio.IsChecked=true;CheckStudio(draft.Look.WaveAudioReactive&&redraws==4,"Sound reaction is opt-in and updates the draft");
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
            CheckStudio(saved.Look.WaveOn&&saved.Look.WaveAudioReactive&&saved.Look.WaveSlot=="bottom"&&saved.Look.WaveStyle=="dot-mirror"&&WidgetColor(saved,"wave-accent")=="#1F78E5","Wave choices survive persistence");
            draft.Look.Colors["text"]="#332211";draft.Look.WaveSmooth=90;draft.Look.WaveY=-70;
            var reset=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<Button>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveReset");
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var defaults=new WidgetLook();
            CheckStudio(draft.Look.WaveOn&&draft.Look.WaveSlot==defaults.WaveSlot&&draft.Look.WaveStyle==defaults.WaveStyle&&draft.Look.WaveY==0&&
                draft.Look.WaveSmooth==defaults.WaveSmooth&&!draft.Look.WaveAudioReactive&&!draft.Look.Colors.ContainsKey("wave-accent")&&draft.Look.Colors["text"]=="#332211",
                "Wave reset only restores the visualizer");
            CheckStudio(System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<ComboBox>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveSlot").SelectedIndex==0&&
                !System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<Expander>(StudioTestChildren(editor)),v=>v.Name=="MusicWaveAdvanced").IsExpanded,"Wave reset refreshes simple controls and closes Advanced");
            CheckWaveColorModes(draft);
            CheckDecorativeWaveMotion(draft);
            CheckWaveFramePacing(draft);
            CheckPlaybackWaveFade(draft);
            CheckLiveWaveMotion(draft);
            if(!String.IsNullOrEmpty(evidenceDirectory))SaveWaveFrameEvidence(draft,evidenceDirectory);
            CheckPlaybackSpectrum(liveWave);
            CheckStudio(SessionPeaks.MatchesName("Spotify","SPOTIFY.exe")&&!SessionPeaks.MatchesName("Game","SPOTIFY.exe"),"Meter matches only the selected app");
        }finally{pos.Look=original;PaintVisualizerLook(pos);ApplyMusicLayout(pos);}
    }

    void CheckWaveColorModes(Placement baseLook){
        var look=baseLook.Draft();look.Look.WaveSlot="bottom";
        CheckStudio(look.Look.WavePalette=="classic","Existing waves retain their classic colors");
        var options=new StackPanel();AddMusicVisualizerOptions(options,look,()=>{});
        var modes=System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<ComboBox>(StudioTestChildren(options)),x=>x.Name=="MusicWavePalette");
        modes.SelectedIndex=2;
        System.Linq.Enumerable.Single(System.Linq.Enumerable.OfType<TextBox>(StudioTestChildren(options)),x=>x.Name=="WaveThirdColor").Text="#EE3388";
        var copy=json.Deserialize<Placement>(json.Serialize(look.Draft()));
        CheckStudio(copy.Look.WavePalette=="flow"&&WidgetColor(copy,"wave-third")=="#EE3388","Wave effects and middle color survive copy and reload");
        var wave=new MusicWave(true);wave.SetLook(copy,Brushes.White,Brushes.Cyan);
        CheckStudio(wave.GradientPalette!=null&&wave.GradientPalette.GradientStops.Count==3&&wave.GradientPalette.GradientStops[1].Color==Color.FromRgb(238,51,136)&&
            wave.GradientPalette.MappingMode==BrushMappingMode.Absolute&&Math.Abs(MusicWave.WavePaletteShift(1))>.2,
            "The flowing palette uses all three colors across one shared coordinate system");
        copy.Look.WavePalette="gradient-pulse";wave.SetLook(copy,Brushes.White,Brushes.Cyan);
        wave.AdvanceDecorative(.84,1.25);
        CheckStudio(wave.PaletteOpacity>=.59&&wave.PaletteOpacity<=.61,"The slow pulse dims gradually without a hard flash");
        wave.Clear();wave.AdvanceDecorative(.84);
        CheckStudio(wave.PaletteOpacity==1,"With no animation tick the palette stays still at normal brightness");
    }

    void CheckDecorativeWaveMotion(Placement baseLook){
        var look=baseLook.Draft();look.Look.WaveSlot="bottom";look.Look.WaveAudioReactive=false;
        var drawing=new MusicWave(false);var size=new Size(220,36);
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(220,36,96,96,PixelFormats.Pbgra32);
        Func<double,byte[]> snapshot=seconds=>{
            drawing.AdvanceDecorative(seconds);drawing.Measure(size);drawing.Arrange(new Rect(new Point(),size));
            bitmap.Clear();bitmap.Render(drawing);var image=new byte[220*36*4];bitmap.CopyPixels(image,220*4,0);return image;
        };
        foreach(string shape in WaveStyles){
            look.Look.WaveStyle=shape;
            drawing.SetLook(look,ThemeWidgetInk(look),ThemeWidgetAccent(look));
            var a=snapshot(.84);var b=snapshot(1.71);
            int changed=0;for(int i=0;i<a.Length;i+=4)if(a[i+3]!=b[i+3])changed++;
            CheckStudio(changed>12&&!drawing.HasFrequencyBands,"Decorative drawing visibly animates without any audio data: "+shape);
        }
        CheckStudio(SelectWaveMode(true,true,false,false,false,false,true)==WaveRunMode.Rest
            &&SelectWaveMode(true,true,false,true,true,false,true)==WaveRunMode.Decorative
            &&SelectWaveMode(true,true,false,false,false,false,true,true)==WaveRunMode.Decorative,
            "Decorative live waves stop when music stops; editor previews can still demonstrate the style");
        CheckStudio(SelectWaveMode(true,true,false,false,false,false,false)==WaveRunMode.Rest
            &&SelectWaveMode(true,true,true,true,true,false,false)==WaveRunMode.Still,
            "Reduced motion prevents decorative motion and audio analysis");
    }

    void CheckPlaybackWaveFade(Placement baseLook){
        var look=baseLook.Draft();look.Look.WaveSlot="bottom";look.Look.WavePalette="gradient-pulse";
        var drawing=new MusicWave(false);var size=new Size(220,36);
        var bmp=new System.Windows.Media.Imaging.RenderTargetBitmap(220,36,96,96,PixelFormats.Pbgra32);
        Func<byte[]> snapshot=()=>{
            drawing.Measure(size);drawing.Arrange(new Rect(new Point(),size));drawing.UpdateLayout();
            bmp.Clear();bmp.Render(drawing);var data=new byte[220*36*4];bmp.CopyPixels(data,220*4,0);return data;
        };
        foreach(string shape in WaveStyles){
            look.Look.WaveStyle=shape;
            foreach(var runMode in new[]{WaveRunMode.Decorative,WaveRunMode.Audio}){
                drawing.SetLook(look,ThemeWidgetInk(look),ThemeWidgetAccent(look));
                var clock=new System.Diagnostics.Stopwatch();var mode=WaveRunMode.Off;
                SetWaveMode(drawing,runMode,ref mode,clock,true);
                for(int j=0;j<20;j++){
                    if(runMode==WaveRunMode.Decorative)drawing.AdvanceDecorative(.84+j/60.0,1.0/60);
                    else{drawing.AcceptAudio(.42,null);drawing.PresentAudio(1.0/60);}
                    drawing.AdvancePlaybackActivity(true,1.0/60);
                }
                double height=drawing.SampleAt((int)look.Look.WaveDensity/2),alpha=drawing.Opacity,palette=drawing.PaletteOpacity;
                var before=snapshot();CheckStudio(Array.Exists(before,b=>b>0),"Active "+runMode+" paints "+shape);
                SetWaveMode(drawing,WaveRunMode.Rest,ref mode,clock,true);
                CheckStudio(drawing.Opacity==alpha&&drawing.HasPlaybackFrame&&!clock.IsRunning&&NeedsWaveRender(drawing,mode),
                    "Pause keeps a frame for fade and stops phase time: "+shape);
                for(int j=0;j<12;j++)PresentWavePlaybackFrame(drawing,mode,clock,1.0/60);
                CheckStudio(drawing.Opacity>0&&drawing.Opacity<alpha&&drawing.SampleAt((int)look.Look.WaveDensity/2)<height&&
                    drawing.PaletteOpacity==palette,"Playback pause shrinks and fades without advancing the palette: "+shape);
                for(int j=0;j<16;j++)PresentWavePlaybackFrame(drawing,mode,clock,1.0/60);
                CheckStudio(!drawing.HasPlaybackFrame&&drawing.Opacity==0&&!NeedsWaveRender(drawing,mode)&&
                    Array.TrueForAll(snapshot(),b=>b==0),"Stopped playback removes all geometry and detaches rendering: "+shape);
                SetWaveMode(drawing,runMode,ref mode,clock,true);
                CheckStudio(drawing.Opacity==0,"Resuming keeps the first frame transparent: "+shape);
                PresentWavePlaybackFrame(drawing,mode,clock,1.0/60);
                CheckStudio(drawing.Opacity>0&&drawing.Opacity<alpha,"Resuming ramps in smoothly: "+shape);
                SetWaveMode(drawing,WaveRunMode.Rest,ref mode,clock,false);
                CheckStudio(drawing.Opacity==0&&!NeedsWaveRender(drawing,mode),"Reduced motion settles immediately: "+shape);
            }
        }
    }

    void CheckWaveFramePacing(Placement baseLook){
        var frames=new WaveFrameClock();
        int n=0;double dt;
        for(int i=0;i<288;i++)if(frames.Accept(i/144.0,out dt))n++;
        CheckStudio(n>=118&&n<=121&&!frames.Accept(287/144.0,out dt),"High-refresh displays cap wave draws near 60 Hz and reject duplicate renders");
        frames.Reset();
        CheckStudio(frames.Accept(0,out dt)&&!frames.Accept(.003,out dt)&&frames.Accept(.017,out dt)&&frames.Accept(.470,out dt)&&dt<=.064,
            "Composition cadence stays monotonic and bounds a late frame without replaying a backlog");
        var fullFrame=new MusicWave.WaveSmoothingFrame(1.0/30,.46);
        var halfFrame=new MusicWave.WaveSmoothingFrame(1.0/60,.46);
        double whole=fullFrame.Apply(.16,.83);
        double split=halfFrame.Apply(halfFrame.Apply(.16,.83),.83);
        double release=fullFrame.Apply(.83,.16);
        CheckStudio(Math.Abs(whole-split)<.00001&&whole>.55&&release>.50&&release<.83
            &&Math.Abs(fullFrame.Apply(.26,.65)-(.26+.39*(whole-.16)/.67))<.00001
            &&Math.Abs(fullFrame.Apply(.71,.34)-(.71-.37*(.83-release)/.67))<.00001
            &&fullFrame.Apply(.5,.5)==.5,
            "One pair of smoothing factors serves an entire mixed frame without changing rise, fall or stable levels");

        var look=baseLook.Draft();look.Look.WaveSlot="bottom";look.Look.WaveStyle="bars";look.Look.WaveDensity=30;
        var bar=new MusicWave(false);bar.SetLook(look,ThemeWidgetInk(look),ThemeWidgetAccent(look));
        int changed=0;double last0=0,last14=0,maxDelta=0;
        for(int i=0;i<90;i++){
            bar.AdvanceDecorative(i/60.0);
            double a=bar.SampleAt(0),b=bar.SampleAt(14);
            if(i>0){
                maxDelta=Math.Max(maxDelta,Math.Max(Math.Abs(a-last0),Math.Abs(b-last14)));
                if(Math.Abs(a-last0)>.002&&Math.Abs(b-last14)>.002)changed++;
            }
            last0=a;last14=b;
        }
        CheckStudio(changed>30&&maxDelta<.075&&MusicWave.BarCenter(12,6,14)==99,
            "Decorative bars bounce on fixed centers without snapping between adjacent display frames");
    }

    void SaveWaveFrameEvidence(Placement baseLook,string directory){
        // Contact sheet produced by the same drawing path as the live widget, useful
        // for comparing stroke quality and fixed columns without opening an app window.
        var evidence=new Grid{Width=1100,Height=510,Background=ColorBrush("#111722")};
        evidence.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(154)});
        for(int j=0;j<4;j++)evidence.ColumnDefinitions.Add(new ColumnDefinition());
        for(int j=0;j<=WaveStyles.Length;j++)evidence.RowDefinitions.Add(new RowDefinition());
        var header=Label("Slot / wave frames",17,Brushes.White);header.Margin=new Thickness(12,6,3,2);evidence.Children.Add(header);
        for(int j=0;j<4;j++){
            var stamp=Label((.84+j*.18).ToString("0.00",System.Globalization.CultureInfo.InvariantCulture)+" s",13,Brushes.White);
            stamp.Margin=new Thickness(12,6,3,2);Grid.SetColumn(stamp,j+1);evidence.Children.Add(stamp);
        }
        for(int row=0;row<WaveStyles.Length;row++){
            var title=Label(WaveStyles[row],15,Brushes.White);title.Margin=new Thickness(12,8,2,2);
            Grid.SetRow(title,row+1);evidence.Children.Add(title);
            for(int col=0;col<4;col++){
                var look=baseLook.Draft();
                look.Look.WaveStyle=WaveStyles[row];look.Look.WaveSlot="bottom";look.Look.WaveDensity=30;look.Look.WaveHeight=43;
                var wave=new MusicWave(false);wave.SetLook(look,ColorBrush("#A4D9FA"),ColorBrush("#66F1C4"));
                wave.AdvanceDecorative(.84+col*.18);Grid.SetRow(wave,row+1);Grid.SetColumn(wave,col+1);evidence.Children.Add(wave);
            }
        }
        var size=new Size(evidence.Width,evidence.Height);evidence.Measure(size);evidence.Arrange(new Rect(new Point(),size));evidence.UpdateLayout();
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(1100,510,96,96,PixelFormats.Pbgra32);
        bitmap.Render(evidence);
        var png=new System.Windows.Media.Imaging.PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using(var file=System.IO.File.Create(System.IO.Path.Combine(directory,"slot-wave-frames.png")))png.Save(file);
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
        CheckStudio(SelectWaveMode(true,true,true,true,true,false,true)==WaveRunMode.Audio
            &&SelectWaveMode(true,true,true,true,true,true,true)==WaveRunMode.Off
            &&SelectWaveMode(true,true,false,true,true,true,true)==WaveRunMode.Off
            &&SelectWaveMode(true,true,true,false,true,false,true)==WaveRunMode.Rest
            &&SelectWaveMode(true,true,true,true,false,false,true)==WaveRunMode.Rest
            &&SelectWaveMode(true,false,true,true,true,false,true)==WaveRunMode.Off,
            "Fullscreen, focus and invisible widgets stop all motion, and paused or source-less players stop audio analysis");
        CheckStudio(WaveMotionAllowed(true,true)&&!WaveMotionAllowed(true,false)&&!WaveMotionAllowed(false,true)&&
            SelectWaveMode(true,true,true,true,true,false,WaveMotionAllowed(false,true))==WaveRunMode.Still&&
            !IsWaveAnimated(SelectWaveMode(true,true,false,true,true,false,WaveMotionAllowed(false,true))),
            "Turning off Slot transitions or Windows animations keeps waves static and prevents audio capture");
    }

    void PaintVisualizerLook(Placement pos){
        if(liveWave==null)return;
        liveWave.SetLook(pos,ThemeWidgetInk(pos),ThemeWidgetAccent(pos));
        if(!IsDesignSelfTest){
            EnsureWaveLifecycle();
            if(watchedWave!=liveWave){
                if(watchedWave!=null)watchedWave.IsVisibleChanged-=WaveVisibilityChanged;
                watchedWave=liveWave;watchedWave.SetPlaybackActivity(0);watchedWave.IsVisibleChanged+=WaveVisibilityChanged;
            }
        }
        SyncWaveRuntime(pos);
        if(waveRunMode==WaveRunMode.Still){
            if(pos.Look.WaveAudioReactive)liveWave.Clear();
            else liveWave.AdvanceDecorative(.84);
        }
    }
    void EnsureWaveLifecycle(){
        if(waveLifecycleWired)return;
        waveLifecycleWired=true;
        SystemParameters.StaticPropertyChanged+=WaveMotionPreferenceChanged;
        StateChanged+=WaveHostStateChanged;
        FullscreenActivityChanged+=SyncCurrentWaves;
        Closed+=(s,e)=>{
            SystemParameters.StaticPropertyChanged-=WaveMotionPreferenceChanged;
            StateChanged-=WaveHostStateChanged;
            FullscreenActivityChanged-=SyncCurrentWaves;
            StopWaveCapture();SetWaveRendering(false);attachedWaves.Clear();
        };
    }
    void SyncCurrentWaves(){
        Placement pos;
        if(!quitting&&p.Layout.TryGetValue("music",out pos))SyncWaveRuntime(pos);
    }
    void WaveVisibilityChanged(object sender,DependencyPropertyChangedEventArgs args){SyncCurrentWaves();}
    void WaveHostStateChanged(object sender,EventArgs args){SyncCurrentWaves();}
    void WaveMotionPreferenceChanged(object sender,System.ComponentModel.PropertyChangedEventArgs args){
        if(args.PropertyName=="ClientAreaAnimation"||String.IsNullOrEmpty(args.PropertyName))
            Dispatcher.BeginInvoke(new Action(SyncCurrentWaves));
    }
    FrameworkElement WavePreview(Placement draft){return CreateAttachedWave(draft,true);}
    FrameworkElement ExtraMusicWave(Placement placement){return CreateAttachedWave(placement,false);}
    FrameworkElement CreateAttachedWave(Placement placement,bool preview){
        if(!placement.Look.WaveOn)return null;
        var wave=new MusicWave(preview);wave.SetLook(placement,ThemeWidgetInk(placement),ThemeWidgetAccent(placement));
        if(!preview&&!IsDesignSelfTest)wave.SetPlaybackActivity(0);
        if(!IsDesignSelfTest){
            var attachment=new AttachedWave{View=wave,Placement=placement,Preview=preview};
            wave.Loaded+=(s,e)=>{
                EnsureWaveLifecycle();
                if(!attachedWaves.Contains(attachment)){attachedWaves.Add(attachment);SyncCurrentWaves();}
            };
            wave.Unloaded+=(s,e)=>{attachedWaves.Remove(attachment);attachment.Clock.Stop();attachment.Mode=WaveRunMode.Off;SyncCurrentWaves();};
            wave.IsVisibleChanged+=WaveVisibilityChanged;
        }
        return wave;
    }
    static WaveRunMode SelectWaveMode(bool enabled,bool visible,bool audio,bool playing,bool hasSource,bool suppressed,bool motion,bool preview=false){
        if(!enabled||!visible||suppressed)return WaveRunMode.Off;
        if(!preview&&(!playing||!hasSource))return WaveRunMode.Rest;
        if(!motion)return WaveRunMode.Still;
        return audio?WaveRunMode.Audio:WaveRunMode.Decorative;
    }
    void StopWaveCapture(){if(waveSource!=null){waveSource.Stop();waveSource=null;}}
    void RefreshMusicVisualizer(Placement pos,string source){
        wavePlayerSource=source;SyncWaveRuntime(pos);
    }
    static bool SetWaveMode(MusicWave view,WaveRunMode mode,ref WaveRunMode current,System.Diagnostics.Stopwatch clock,bool motion){
        if(mode==current){
            if(mode==WaveRunMode.Rest&&!motion)view.SetPlaybackActivity(0);
            return false;
        }
        current=mode;
        if(mode==WaveRunMode.Decorative){
            clock.Restart();view.AdvanceDecorative(.84);
        }else{
            clock.Stop();
            if(mode==WaveRunMode.Off){
                view.SetPlaybackActivity(0);view.Clear();
            }else if(mode==WaveRunMode.Rest){
                // Keep the last frame and freeze color/phase while the visibility envelope settles.
                if(!motion)view.SetPlaybackActivity(0);
            }else if(mode==WaveRunMode.Still){
                view.AdvanceDecorative(.84);view.SetPlaybackActivity(1);
            }else view.AcceptAudio(0,null);
        }
        return true;
    }
    static bool IsWaveAnimated(WaveRunMode mode){return mode==WaveRunMode.Decorative||mode==WaveRunMode.Audio;}
    static bool NeedsWaveRender(MusicWave wave,WaveRunMode mode){
        return wave!=null&&(IsWaveAnimated(mode)||mode==WaveRunMode.Rest&&wave.HasPlaybackFrame);
    }
    static bool WaveMotionAllowed(bool appMotion,bool windowsMotion){return appMotion&&windowsMotion;}
    bool WaveMotionEnabled {get{return WaveMotionAllowed(p.StudioMotion,SystemParameters.ClientAreaAnimation);}}
    void SyncWaveRuntime(Placement pos){
        if(IsDesignSelfTest)return;
        bool playingSource=!String.IsNullOrEmpty(wavePlayerSource),blocked=quitting||WidgetsSuppressed;
        bool motion=WaveMotionEnabled;
        var mode=SelectWaveMode(pos.Look.WaveOn,liveWave!=null&&pos.Visible&&liveWave.IsVisible,
            pos.Look.WaveAudioReactive,playing,playingSource,blocked,motion);
        bool changing=liveWave!=null&&SetWaveMode(liveWave,mode,ref waveRunMode,decorativeClock,motion);
        if(mode==WaveRunMode.Still&&pos.Look.WaveAudioReactive&&changing)liveWave.Clear();
        bool audio=mode==WaveRunMode.Audio,animate=NeedsWaveRender(liveWave,mode);
        foreach(var wave in attachedWaves){
            bool visible=wave.View.IsVisible&&(wave.Preview?WindowState!=WindowState.Minimized:wave.Placement.Visible);
            var choice=SelectWaveMode(wave.Placement.Look.WaveOn,visible,!wave.Preview&&wave.Placement.Look.WaveAudioReactive,
                playing,playingSource,blocked,motion,wave.Preview);
            bool updated=SetWaveMode(wave.View,choice,ref wave.Mode,wave.Clock,motion);
            if(updated&&choice==WaveRunMode.Still&&!wave.Preview&&wave.Placement.Look.WaveAudioReactive)wave.View.Clear();
            changing|=updated;
            audio|=choice==WaveRunMode.Audio;animate|=NeedsWaveRender(wave.View,choice);
        }
        bool switchingAudio=audio&&(waveSource==null||!String.Equals(waveSource.Source,wavePlayerSource,StringComparison.OrdinalIgnoreCase));
        if(!audio||switchingAudio)StopWaveCapture();
        if(switchingAudio){
            waveSource=new SessionPeaks(wavePlayerSource);

        }
        if(changing||switchingAudio)nextAudioSample=Double.NegativeInfinity;
        SetWaveRendering(animate);
    }
    void SetWaveRendering(bool active){
        if(active==waveRendering)return;
        waveRendering=active;liveWaveFrames.Reset();nextAudioSample=lastWaveTimestamp=Double.NegativeInfinity;
        if(active)CompositionTarget.Rendering+=RenderActiveWaves;
        else CompositionTarget.Rendering-=RenderActiveWaves;
    }
    void RenderActiveWaves(object sender,EventArgs args){
        var frame=args as RenderingEventArgs;
        if(frame==null)return;
        if(quitting){StopWaveCapture();SetWaveRendering(false);return;}
        if(WidgetsSuppressed||!WaveMotionEnabled){SyncCurrentWaves();return;}
        double now=frame.RenderingTime.TotalSeconds,delta;
        if(!liveWaveFrames.Accept(now,out delta))return;
        if(now<lastWaveTimestamp)nextAudioSample=Double.NegativeInfinity;
        lastWaveTimestamp=now;
        if(waveSource!=null&&now>=nextAudioSample){
            nextAudioSample=now+WaveFrameClock.AudioInterval-.001;
            double level=waveSource.Level;var spectrum=waveSource.Spectrum;
            if(waveRunMode==WaveRunMode.Audio)liveWave.AcceptAudio(level,spectrum);
            foreach(var wave in attachedWaves)if(wave.Mode==WaveRunMode.Audio)wave.View.AcceptAudio(level,spectrum);
        }
        PresentWavePlaybackFrame(liveWave,waveRunMode,decorativeClock,delta);
        bool animate=NeedsWaveRender(liveWave,waveRunMode);
        foreach(var wave in attachedWaves){
            PresentWavePlaybackFrame(wave.View,wave.Mode,wave.Clock,delta);
            animate|=NeedsWaveRender(wave.View,wave.Mode);
        }
        if(!animate)SetWaveRendering(false);
    }
    static void PresentWavePlaybackFrame(MusicWave wave,WaveRunMode mode,System.Diagnostics.Stopwatch clock,double delta){
        if(wave==null)return;
        if(mode==WaveRunMode.Decorative)wave.AdvanceDecorative(clock.Elapsed.TotalSeconds+.84,delta);
        else if(mode==WaveRunMode.Audio)wave.PresentAudio(delta);
        if(IsWaveAnimated(mode))wave.AdvancePlaybackActivity(true,delta);
        else if(mode==WaveRunMode.Rest&&wave.HasPlaybackFrame){
            wave.AdvancePlaybackActivity(false,delta);
        }
    }
    void AddWaveColor(Panel box,Placement draft,string key,string title,Brush fallback,Action redraw){
        box.Children.Add(StudioTitle(title,13));
        var row=new DockPanel{Margin=new Thickness(0,4,0,4)};
        var input=new TextBox{Name=key=="wave-ink"?"WavePrimaryColor":key=="wave-third"?"WaveThirdColor":"WaveAccentColor",Text=WidgetColor(draft,key)??"",
            ToolTip=L("HEX или RGB. Пустое поле берёт цвет темы.","HEX or RGB. Leave blank for the theme color.")};
        System.Windows.Automation.AutomationProperties.SetName(input,title);row.Children.Add(input);box.Children.Add(row);
        var swatch=AddStudioColorSwatch(row,input,input.Name+"Swatch");
        Action sync=()=>{string value=WidgetColor(draft,key);swatch.Background=value==null?fallback:ColorBrush(value);};sync();
        input.TextChanged+=(sender,args)=>{
            string value=NormalizeColorInput(input.Text);
            if(String.IsNullOrWhiteSpace(input.Text))draft.Look.Colors.Remove(key);
            else if(value!=null)draft.Look.Colors[key]=value;
            else return;
            sync();redraw();
        };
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
        var on=Option(box,L("Показывать волны","Show waves"),look.WaveOn);on.Name="MusicWaveEnabled";
        var content=new StackPanel();box.Children.Add(content);content.Visibility=ShowIf(look.WaveOn);
        Action onToggle=()=>{look.WaveOn=on.IsChecked==true;content.Visibility=ShowIf(look.WaveOn);redraw();};
        on.Checked+=(sender,args)=>onToggle();on.Unchecked+=(sender,args)=>onToggle();
        PopulateMusicVisualizerOptions(content,draft,redraw);
    }
    void PopulateMusicVisualizerOptions(StackPanel content,Placement draft,Action redraw){
        var look=draft.Look;
        var hint=Label(L("На паузе волны плавно затухают. Реакцию на звук можно включить ниже.",
            "Waves fade out on pause. Enable sound reaction in Advanced if desired."),12,StudioMuted);
        hint.TextWrapping=TextWrapping.Wrap;hint.Margin=new Thickness(0,0,0,10);content.Children.Add(hint);
        string[] labels={L("Зеркальная волна","Mirrored wave"),L("Столбики","Bars"),L("Пиксели","Pixels"),L("Ломаная линия","Zigzag line"),
            L("Точки","Dots"),L("Плавная линия","Smooth line"),L("Силуэт","Silhouette"),L("Зеркальные точки","Mirrored dots")};
        WaveChoicePicker(content,"MusicWaveStyle",L("Стиль","Style"),WaveStyles,labels,look.WaveStyle,v=>{
            if(look.WaveStyle==v)return;look.WaveStyle=v;redraw();
        });
        WaveChoicePicker(content,"MusicWaveSlot",L("Расположение","Placement"),WaveSlots,
            new[]{L("Справа от трека","Right of track"),L("Слева от трека","Left of track"),L("В самом верху","At the top"),L("Перед прогрессом","Before progress"),L("Над текстом песни","Above lyrics"),L("В самом низу","At the bottom")},
            look.WaveSlot,v=>{look.WaveSlot=v;redraw();});
        var paletteBox=new StackPanel{Margin=new Thickness(0,0,0,9)};
        var palette=new Expander{Name="MusicWaveColors",Header=L("Цвет и перелив","Color and effects"),Content=paletteBox,Foreground=StudioMuted,Margin=new Thickness(0,0,0,6)};
        content.Children.Add(palette);
        var middleColor=new StackPanel();
        Action refreshPalette=()=>{int mode=WaveChoice(look.WavePalette,WavePalettes);middleColor.Visibility=ShowIf(mode==1||mode==2||mode==4);};
        WaveChoicePicker(paletteBox,"MusicWavePalette",L("Эффект цвета","Color effect"),WavePalettes,
            new[]{L("Обычный цвет","Classic color"),L("Градиент","Gradient"),L("Плавный перелив","Flowing gradient"),
                L("Мягкая пульсация","Soft pulse"),L("Пульсирующий градиент","Pulsing gradient")},
            look.WavePalette,v=>{look.WavePalette=v;refreshPalette();redraw();});
        AddWaveColor(paletteBox,draft,"wave-ink",L("Основной цвет","Main color"),ThemeWidgetInk(draft),redraw);
        AddWaveColor(paletteBox,draft,"wave-accent",L("Цвет акцента","Accent color"),ThemeWidgetAccent(draft),redraw);
        AddWaveColor(middleColor,draft,"wave-third",L("Цвет в центре (необязательно)","Middle color (optional)"),Brushes.Transparent,redraw);
        paletteBox.Children.Add(middleColor);refreshPalette();
        var details=new StackPanel();
        var advanced=new Expander{Name="MusicWaveAdvanced",Header=L("Дополнительно","Advanced"),Content=details,Margin=new Thickness(0,2,0,0),Foreground=StudioMuted};
        content.Children.Add(advanced);
        var audio=Option(details,L("Реагировать на звук","React to player audio"),look.WaveAudioReactive);
        audio.Name="MusicWaveAudioReactive";
        audio.ToolTip=L("Волны повторяют звук выбранного плеера. Без музыки они замирают.",
            "Waves follow the selected player's audio and rest when nothing is playing.");
        audio.Checked+=(s,e)=>{look.WaveAudioReactive=true;redraw();};
        audio.Unchecked+=(s,e)=>{look.WaveAudioReactive=false;redraw();};
        Action<string,string,double,double,double,double,Action<double>> slider=(name,label,min,max,tick,value,save)=>
            AddLyricRange(details,name,label,min,max,tick,LyricSetting(value,min,min,max),save,x=>x.ToString("0.##"),redraw);
        slider("WaveWidth",L("Ширина","Width"),25,100,1,look.WaveWidth,x=>look.WaveWidth=x);
        slider("WaveHeight",L("Высота","Height"),16,92,1,look.WaveHeight,x=>look.WaveHeight=x);
        slider("WaveHorizontal",L("Смещение по горизонтали","Horizontal offset"),-100,100,1,look.WaveX,x=>look.WaveX=x);
        slider("WaveVertical",L("Смещение по вертикали","Vertical offset"),-100,100,1,look.WaveY,x=>look.WaveY=x);
        slider("WaveDensity",L("Плотность","Density"),12,48,1,look.WaveDensity,x=>look.WaveDensity=x);
        slider("WaveOpacity",L("Непрозрачность","Opacity"),10,100,1,look.WaveOpacity,x=>look.WaveOpacity=x);
        slider("WaveGain",L("Амплитуда","Amplitude"),.5,3,.05,look.WaveGain,x=>look.WaveGain=x);
        slider("WaveSmoothing",L("Плавность","Smoothing"),0,95,1,look.WaveSmooth,x=>look.WaveSmooth=x);
        var reverse=Option(details,L("Отразить по горизонтали","Mirror horizontally"),look.WaveReverse);
        reverse.Checked+=(sender,args)=>{look.WaveReverse=true;redraw();};
        reverse.Unchecked+=(sender,args)=>{look.WaveReverse=false;redraw();};
        var reset=StudioButton(L("Сбросить настройки волн","Reset wave settings"),()=>{});
        reset.Name="MusicWaveReset";reset.HorizontalAlignment=HorizontalAlignment.Left;reset.Margin=new Thickness(0,8,0,0);
        reset.Click+=(sender,args)=>{
            var defaults=new WidgetLook();
            look.WaveStyle=defaults.WaveStyle;look.WaveSlot=defaults.WaveSlot;look.WavePalette=defaults.WavePalette;look.WaveReverse=defaults.WaveReverse;look.WaveAudioReactive=defaults.WaveAudioReactive;
            look.WaveWidth=defaults.WaveWidth;look.WaveHeight=defaults.WaveHeight;look.WaveX=defaults.WaveX;look.WaveY=defaults.WaveY;
            look.WaveDensity=defaults.WaveDensity;look.WaveOpacity=defaults.WaveOpacity;look.WaveGain=defaults.WaveGain;look.WaveSmooth=defaults.WaveSmooth;
            look.Colors.Remove("wave-ink");look.Colors.Remove("wave-accent");look.Colors.Remove("wave-third");
            content.Children.Clear();PopulateMusicVisualizerOptions(content,draft,redraw);redraw();
        };
        content.Children.Add(reset);
    }
}
