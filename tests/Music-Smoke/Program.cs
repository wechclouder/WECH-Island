using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using WechIsland;
using WechIsland.Music;
using System.Windows.Threading;
using NAudio.Wave;

public static class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    [STAThread] public static int Main(string[] args)
    {
        Environment.SetEnvironmentVariable("WECH_ISLAND_QA","1");
        if(args.Contains("--spectrum-only"))return SpectrumOnly();
        var app = new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
        int result=1;
        app.Startup += async (_,_) =>
        {
            MainWindow? w=null;
            try {
                w=new MainWindow { Topmost=false, ShowActivated=false, IsHitTestVisible=false };
                if(args.Contains("--demo")){result=await DemoCapture.Run(w);return;} w.Show(); await Task.Delay(1800); w.UpdateLayout();
                var outDir=Path.Combine(AppContext.BaseDirectory,"screens"); Directory.CreateDirectory(outDir);
                                var tf=new Typeface(w.FontFamily,FontStyles.Normal,FontWeights.Normal,FontStretches.Normal);
                bool glyph=tf.TryGetGlyphTypeface(out var gt);Console.WriteLine($"FONT source={w.FontFamily.Source} glyphTypeface={glyph} family={(glyph?string.Join("|",gt!.FamilyNames.Values):"unavailable")}");
                var manager=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                var current=manager.GetCurrentSession(); bool realPlaying=false, titlePresent=false, artistPresent=false, titleSeen=false, adapterTitleMatch=false, adapterStateMatch=false;
                if(current!=null){
                    var media=await current.TryGetMediaPropertiesAsync();
                    realPlaying=current.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                    titlePresent=!string.IsNullOrWhiteSpace(media.Title); artistPresent=!string.IsNullOrWhiteSpace(media.Artist);
                                        titleSeen=titlePresent&&Texts(w).Any(s=>s.Equals(media.Title,StringComparison.Ordinal));
                    var adapter=w.GetType().GetField("_session",Private)?.GetValue(w);
                    if(adapter!=null){
                        var at=adapter.GetType();
                        adapterTitleMatch=titlePresent&&Equals(at.GetProperty("Title")?.GetValue(adapter),media.Title);
                                                adapterStateMatch=Equals(at.GetProperty("IsPlaying")?.GetValue(adapter),realPlaying);
                        var bands=at.GetProperty("Bands")?.GetValue(adapter) as double[];
                        var available=at.GetProperty("SpectrumAvailable")?.GetValue(adapter);
                        var peak=at.GetProperty("Peak")?.GetValue(adapter);
                                                Console.WriteLine($"REAL OUTPUT spectrumAvailable={available} bands={bands?.Length??0} nonzero={bands?.Count(x=>x>0.001)??0} max-band={bands?.DefaultIfEmpty(0).Max():F4} peak={peak}; read-only aggregate, no audio saved");
                        bool changed=false; int nonzeroSamples=0, validSamples=0;double maximum=0; double[]? previous=null;
                        for(int sample=0;sample<5;sample++){
                            await Task.Delay(220); var v=at.GetProperty("Bands")?.GetValue(adapter) as double[];
                            if(v==null||v.Length!=7)continue;
                            if(Equals(at.GetProperty("SpectrumAvailable")?.GetValue(adapter),true))validSamples++;
                            if(v.Any(x=>x>.001))nonzeroSamples++;maximum=Math.Max(maximum,v.Max());
                            if(previous!=null&&previous.Zip(v,(a,b)=>Math.Abs(a-b)).Any(x=>x>.001))changed=true;previous=v;
                        }
                        Console.WriteLine($"REAL OUTPUT samples=5 available={validSamples} nonzero={nonzeroSamples} varied={changed} max={maximum:F4} no audio saved");
                    }
                }
                var wt=w.GetType(); var modeField=wt.GetField("_currentMode",Private);
                string realMode=modeField?.GetValue(w)?.ToString()??"unknown";
                Console.WriteLine($"SMTC real session={(current!=null)} playing={realPlaying} title-present={titlePresent} artist-present={artistPresent} title-visible-match={titleSeen} adapter-title-match={adapterTitleMatch} adapter-state-match={adapterStateMatch} actual-mode={realMode}");
                Snap(w,Path.Combine(outDir,"00-real-session-private.png"));
                var apply=wt.GetMethod("ApplyMode",Private) ?? throw new MissingMethodException("ApplyMode(string,bool)");
                var dims=new[]{("idle",80.0,24.0),("playing",150.0,32.0),("expanded",290.0,128.0)};
                int ok=0;
                foreach(var (mode,width,height) in dims){
                    apply.Invoke(w,new object[]{mode,false});
                    w.UpdateLayout();
                    var dpi=VisualTreeHelper.GetDpi(w);
                    bool valid=Math.Abs(w.ActualWidth-width)<1 && Math.Abs(w.ActualHeight-height)<1 && w.ActualWidth>0&&w.ActualHeight>0;
                    Console.WriteLine($"LAYOUT {mode} {(valid?"PASS":"FAIL")} actual={w.ActualWidth:F2}x{w.ActualHeight:F2} DIP expected={width}x{height} physical={Math.Ceiling(w.ActualWidth*dpi.DpiScaleX)}x{Math.Ceiling(w.ActualHeight*dpi.DpiScaleY)} DPI={dpi.PixelsPerInchX:F0}x{dpi.PixelsPerInchY:F0}");
                    if(valid)ok++;
                    Snap(w,Path.Combine(outDir,mode+"-private.png"));
                }
                bool petPositionPass=PositionPetQa.Run(w,outDir);
                // v1.1 timeline QA. Real session is read-only; synthetic visual states invoke no media action.
                var timeline=wt.GetField("_seekArea",Private)?.GetValue(w) as FrameworkElement;
                bool timelinePass=false,focusPass=false,systemPass=false;
                if(timeline!=null){
                    (wt.GetField("_render",Private)?.GetValue(w) as DispatcherTimer)?.Stop();
                    wt.GetMethod("RenderFrame",Private)?.Invoke(w,null);w.UpdateLayout();
                    var tt=timeline.GetType();var adapter=wt.GetField("_session",Private)?.GetValue(w);var at=adapter?.GetType();
                    TimeSpan dt=at?.GetProperty("Duration")?.GetValue(adapter) is TimeSpan durationValue?durationValue:TimeSpan.Zero;bool known=dt.TotalSeconds>0;
                    bool can=Equals(at?.GetProperty("CanSeek")?.GetValue(adapter),true)&&known;
                    var realKnown=tt.GetProperty("DurationKnown")?.GetValue(timeline);var realCan=tt.GetProperty("CanSeek")?.GetValue(timeline);
                                        var durationText=(wt.GetField("_length",Private)?.GetValue(w) as TextBlock)?.Text??"";
                    bool durationLabel=known?durationText==$"{(int)dt.TotalMinutes}:{dt.Seconds:00}":durationText.Contains('—')||durationText.Contains('–')||durationText.Contains("--");
                    bool realMatch=Equals(realKnown,known)&&Equals(realCan,can)&&durationLabel;
                    Console.WriteLine($"TIMELINE real durationKnown={known} canSeek={can} uiKnown={realKnown} uiCanSeek={realCan} labelValid={durationLabel} match={realMatch}; no seek action");
                    var set=tt.GetMethod("SetProgress");int tlOk=0;
                    if(set!=null){
                        var scenarios=new[]{("known-seek",.42,true,true,.42,true),("known-no-seek",.65,true,false,.65,false),("unknown",.8,false,true,0.0,false),("clamp-high",1.4,true,true,1.0,true),("clamp-low",-.4,true,true,0.0,true)};
                        foreach(var (label,value,duration,seek,expectedFraction,expectedSeek) in scenarios){
                            set.Invoke(timeline,new object[]{value,duration,seek,true});w.UpdateLayout();
                            bool actualKnown=Equals(tt.GetProperty("DurationKnown")?.GetValue(timeline),true),actualSeek=Equals(tt.GetProperty("CanSeek")?.GetValue(timeline),true);
                            var fracObject=tt.GetProperty("DisplayFraction")?.GetValue(timeline);double frac=fracObject is double f?f:double.NaN;
                            var preview=tt.GetProperty("PreviewFraction")?.GetValue(timeline);bool passivePreview=preview==null;bool pass=actualKnown==duration&&actualSeek==expectedSeek&&double.IsFinite(frac)&&Math.Abs(frac-expectedFraction)<.025&&passivePreview;
                            Console.WriteLine($"TIMELINE {label} {(pass?"PASS":"FAIL")} fraction={frac:F3} known={actualKnown} seek={actualSeek} passivePreviewNull={passivePreview} synthetic only; cursor={timeline.Cursor}");if(pass)tlOk++;
                            if(label=="known-seek"||label=="unknown")Snap(w,Path.Combine(outDir,"timeline-"+label+"-private.png"));
                        }
                    }
                    timelinePass=realMatch&&tlOk==5;
                }
                var buttons=VisualNodes(w).OfType<Button>().Where(b=>b.IsVisible).ToArray();
                int noFocusStyle=buttons.Count(b=>b.FocusVisualStyle==null);
                focusPass=buttons.Length>=3&&noFocusStyle==buttons.Length;
                Console.WriteLine($"FOCUS {(focusPass?"PASS":"FAIL")} visible buttons={buttons.Length} focus-adorners-disabled={noFocusStyle}; no actual keyboard focus or clicks synthesized");
                var now=DateTime.Now;string expectedClock=now.ToString("HH:mm",CultureInfo.InvariantCulture);
                string expectedPrevious=now.AddMinutes(-1).ToString("HH:mm",CultureInfo.InvariantCulture),expectedNext=now.AddMinutes(1).ToString("HH:mm",CultureInfo.InvariantCulture);
                string idleClock=(wt.GetField("_idleClock",Private)?.GetValue(w) as TextBlock)?.Text??"";
                string systemClock=(wt.GetField("_systemClock",Private)?.GetValue(w) as TextBlock)?.Text??"";
                string battery=(wt.GetField("_idleBattery",Private)?.GetValue(w) as TextBlock)?.Text??"";
                bool ClockMatches(string str)=>str.Contains(expectedClock)||str.Contains(expectedPrevious)||str.Contains(expectedNext);
                bool clockPass=ClockMatches(idleClock)&&ClockMatches(systemClock);
                bool batteryValid=true;try{var pwr=System.Windows.Forms.SystemInformation.PowerStatus;bool hasBattery=!pwr.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)&&pwr.BatteryChargeStatus!=System.Windows.Forms.BatteryChargeStatus.Unknown&&pwr.BatteryLifePercent>=0&&pwr.BatteryLifePercent<=1; if(hasBattery){var pct=Math.Clamp((int)Math.Round(pwr.BatteryLifePercent*100),0,100);batteryValid=battery.Contains(pct.ToString()+"%",StringComparison.Ordinal);}else batteryValid=string.IsNullOrWhiteSpace(battery)||!battery.Contains('%');}catch{batteryValid=false;}
                systemPass=clockPass&&batteryValid;Console.WriteLine($"SYSTEM {(systemPass?"PASS":"FAIL")} idleClockMatches={ClockMatches(idleClock)} systemClockMatches={ClockMatches(systemClock)} batteryStateValid={batteryValid}; real read-only values, no Windows settings changed");
                // Shader A/B: synthetic high-contrast PNG, never sample the actual desktop.
                var optics=wt.GetField("_optics",Private)?.GetValue(w) as OpticalLayer;
                bool lensPass=false,contrastPass=false;
                if(optics!=null){
                    (wt.GetField("_render",Private)?.GetValue(w) as DispatcherTimer)?.Stop();
                    string fixture=Path.Combine(outDir,"lens-fixture-generated.png");MakeFixture(fixture);
                    optics.Reduced=false;optics.Peak=0;optics.Pointer=null;optics.BackgroundPath=fixture;optics.GlassOpacity=1;
                    optics.RefractionStrength=0;w.UpdateLayout();var noLens=Render(optics);Save(noLens,Path.Combine(outDir,"lens-zero.png"));
                    optics.RefractionStrength=1;w.UpdateLayout();var withLens=Render(optics);Save(withLens,Path.Combine(outDir,"lens-one.png"));
                    var metrics=CompareEdges(noLens,withLens);lensPass=optics.ShaderAvailable&&metrics.changed>0&&metrics.edgePixels>0;
                    Console.WriteLine($"LENS shaderAvailable={optics.ShaderAvailable} liveBackdrop={optics.LiveRefractionAvailable} edgePixels={metrics.edgePixels} changedPixels={metrics.changed} meanAbsRGB={metrics.mean:F4} {(lensPass?"PASS":"FAIL/UNAVAILABLE")}; same generated fixture only");
                    int contrastOk=0;
                    foreach(var theme in new[]{"dark","light","color"}){
                        string file=Path.Combine(outDir,"contrast-fixture-"+theme+".png");MakeFixture(file,theme);optics.BackgroundPath=file;optics.RefractionStrength=.72;optics.GlassOpacity=.84;
                        wt.GetMethod("ApplyContrast",Private)?.Invoke(w,null);w.UpdateLayout();
                        var ink=new List<bool>();foreach(var name in new[]{"_volume","_elapsed","_length"})if(wt.GetField(name,Private)?.GetValue(w) is TextBlock label&&label.Foreground is SolidColorBrush brush){var c=brush.Color;ink.Add(c.R+c.G+c.B<384);}
                        bool pass=ink.Count==3&&(theme=="dark"?ink.All(x=>!x):theme=="light"?ink.All(x=>x):true);if(pass)contrastOk++;
                        Console.WriteLine($"CONTRAST {theme} {(pass?"PASS":"FAIL")} backing-luma={optics.BackgroundLuminance:F3} dark-ink={string.Join(",",ink)} (volume,elapsed,duration)");
                        Snap(w,Path.Combine(outDir,"contrast-"+theme+"-private.png"));
                    }
                    contrastPass=contrastOk==3;
                } else Console.WriteLine("LENS unavailable: _optics not found");
                // Verify settings opening only, never adjust values. A direct method fallback is clearly labelled.
                var baseline=app.Windows.Cast<Window>().ToArray();
                bool eventRaised=false;
                try {
                    var args=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){RoutedEvent=UIElement.MouseRightButtonUpEvent};
                    w.RaiseEvent(args); eventRaised=true;
                } catch(Exception e){Console.WriteLine("RIGHT_EVENT unavailable: "+e.GetType().Name);}
                await Task.Delay(250);
                var additions=app.Windows.Cast<Window>().Except(baseline).Where(x=>x.IsVisible).ToArray();
                bool routed=additions.Length>0;
                if(!routed){
                    var settings=wt.GetMethod("OpenSettings",Private);
                    if(settings!=null){ settings.Invoke(w,null); await Task.Delay(250); additions=app.Windows.Cast<Window>().Except(baseline).Where(x=>x.IsVisible).ToArray(); }
                }
                foreach(var win in additions){win.UpdateLayout();Snap(win,Path.Combine(outDir,"settings-private.png"));win.Close();}
                Console.WriteLine($"SETTINGS event-raised={eventRaised} synthetic-routed-right-click={(routed?"PASS":"NOT_CONFIRMED")} settings-window-visible={(additions.Length>0?"PASS":"FAIL")} no-settings-changed=true");
                Console.WriteLine($"GEOMETRY={ok}/{dims.Length}; screenshots={outDir}; real controls not activated; track and volume unchanged by harness");
                result=ok==dims.Length&&additions.Length>0&&lensPass&&contrastPass&&timelinePass&&focusPass&&systemPass&&petPositionPass?0:2;
            } catch(Exception e) { Console.WriteLine(e.GetBaseException());result=3; }
            finally {
                if(w!=null){try{w.GetType().GetField("_closing",Private)?.SetValue(w,true);w.Close();}catch{}}
                app.Shutdown(result);
            }
        };
        app.Run();return result;
    }
    private static int SpectrumOnly()
    {
        var type=typeof(MainWindow).Assembly.GetType("WechIsland.Music.LoopbackSpectrum+Analyzer",true)!;
        var flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
        var push=type.GetMethod("Push",flags)??throw new MissingMethodException("Analyzer.Push");
        var tones=new[]{80,180,350,700,1500,3000,6000};int ok=0;
        for(int i=0;i<=tones.Length;i++){
            var analyzer=Activator.CreateInstance(type,flags,null,new object[]{new WaveFormat(48000,16,1)},null)!;
            var pcm=new byte[16384*2];int hz=i<tones.Length?tones[i]:0;
            for(int n=0;n<pcm.Length/2;n++){
                short v=(short)(hz==0?0:Math.Round(0.2*32767*Math.Sin(2*Math.PI*hz*n/48000.0)));
                pcm[n*2]=(byte)v;pcm[n*2+1]=(byte)(v>>8);
            }
            var bands=(double[]?)push.Invoke(analyzer,new object[]{pcm,pcm.Length});
            if(bands==null||bands.Length!=7){Console.WriteLine($"FFT {hz}Hz FAIL no bands");continue;}
            int max=Array.IndexOf(bands,bands.Max());bool pass=i<tones.Length?(max==i && bands[max]>0.08):bands.All(x=>x<0.001);
            pass=pass&&bands.All(x=>double.IsFinite(x)&&x>=0&&x<=1);
            Console.WriteLine($"FFT {hz}Hz {(pass?"PASS":"FAIL")} dominant={max} bands={string.Join(",",bands.Select(x=>x.ToString("F4",System.Globalization.CultureInfo.InvariantCulture)))}");if(pass)ok++;
        }
        Console.WriteLine($"SPECTRUM={ok}/{tones.Length+1}; in-memory PCM16 synthetic tones only, no device, no audio playback or recording.");return ok==tones.Length+1?0:4;
    }
    private static IEnumerable<DependencyObject> VisualNodes(DependencyObject d){yield return d;int n=VisualTreeHelper.GetChildrenCount(d);for(int i=0;i<n;i++)foreach(var child in VisualNodes(VisualTreeHelper.GetChild(d,i)))yield return child;}
    private static IEnumerable<string> Texts(DependencyObject d){
        if(d is TextBlock text)yield return text.Text;
        int n=VisualTreeHelper.GetChildrenCount(d);
        for(int i=0;i<n;i++)foreach(var s in Texts(VisualTreeHelper.GetChild(d,i)))yield return s;
    }
    private static void MakeFixture(string path,string theme="checker"){
        int w=420,h=180;var px=new byte[w*h*4];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            int off=(y*w+x)*4; bool check=((x/7+y/11)%2)==0;
                        if(theme=="dark"){px[off]=31;px[off+1]=24;px[off+2]=18;}
            else if(theme=="light"){px[off]=242;px[off+1]=244;px[off+2]=247;}
            else if(theme=="color"){bool bright=x>w/2;px[off]=(byte)(bright?206:60);px[off+1]=(byte)(bright?235:32);px[off+2]=(byte)(bright?250:24);}
            else {px[off]=(byte)(check?30:245);px[off+1]=(byte)(check?245:25);px[off+2]=(byte)(check?240:35);}px[off+3]=255;
        }
        var bmp=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,px,w*4);Save(bmp,path);
    }
    private static (int changed,int edgePixels,double mean) CompareEdges(BitmapSource a,BitmapSource b){
        if(a.PixelWidth!=b.PixelWidth||a.PixelHeight!=b.PixelHeight)return (0,0,0);
        int w=a.PixelWidth,h=a.PixelHeight,stride=w*4;var pa=new byte[stride*h];var pb=new byte[stride*h];
        a.CopyPixels(pa,stride,0);b.CopyPixels(pb,stride,0);int total=0,changed=0;double sum=0;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++){
            double dx=(x+.5)/w-.5,dy=(y+.5)/h-.5;if(Math.Abs(dx)<.30&&Math.Abs(dy)<.30)continue;
            int o=y*stride+x*4;if(pa[o+3]<24||pb[o+3]<24)continue;total++;
            int diff=Math.Abs(pa[o]-pb[o])+Math.Abs(pa[o+1]-pb[o+1])+Math.Abs(pa[o+2]-pb[o+2]);sum+=diff/3.0;
            if(diff>18)changed++;
        }
        return(changed,total,total>0?sum/total:0);
    }
    private static RenderTargetBitmap Render(FrameworkElement element){
        element.UpdateLayout();var dpi=VisualTreeHelper.GetDpi(element);
        int width=Math.Max(1,(int)Math.Ceiling(element.ActualWidth*dpi.DpiScaleX)),height=Math.Max(1,(int)Math.Ceiling(element.ActualHeight*dpi.DpiScaleY));
        var bmp=new RenderTargetBitmap(width,height,dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);bmp.Render(element);return bmp;
    }
    private static void Save(BitmapSource bmp,string path){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(path);png.Save(fs);}
    private static void Snap(FrameworkElement element,string path)=>Save(Render(element),path);
}