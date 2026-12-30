using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WechIsland;
using WechIsland.Music;
using WechIsland.MusicUi;

internal static class DemoCapture
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    public static async Task<int> Run(MainWindow w)
    {
        var t=w.GetType();
        T? Field<T>(string name) where T:class =>t.GetField(name,Private)?.GetValue(w) as T;
        void Label(string name,string text){if(Field<TextBlock>(name) is TextBlock label)label.Text=text;}
        // Stop this harness's own adapter before showing the window. This does not pause or change the external player.
        Field<MusicSession>("_session")?.Dispose();
        var outDir=Path.Combine(AppContext.BaseDirectory,"demo-frames");Directory.CreateDirectory(outDir);
        var fixturePath=Path.Combine(outDir,"visual-fixture.png");Save(Fixture(420,180,false),fixturePath);
        var art=Fixture(96,96,true);
        var apply=t.GetMethod("ApplyMode",Private)??throw new MissingMethodException("ApplyMode");
        var updateArt=t.GetMethod("UpdateArtwork",Private);var render=Field<DispatcherTimer>("_render");
        w.Show();await Task.Delay(150); var optics=Field<OpticalLayer>("_optics")??throw new InvalidOperationException("No optics");
        optics.BackgroundPath=fixturePath;optics.GlassOpacity=.83;optics.RefractionStrength=.72;optics.Peak=0;
        updateArt?.Invoke(w,new object[]{art});
        foreach(var name in new[]{"_miniOld","_largeOld"})if(Field<Image>(name) is Image im){im.Source=null;im.Opacity=0;}
        if(Field<PlayPauseGlyph>("_playGlyph") is PlayPauseGlyph glyph)glyph.SetPlaying(true,false,1);
        async Task Segment(string mode,int count,int start,bool animate)
        {
            apply.Invoke(w,new object[]{mode,animate});render?.Stop();
            Label("_title","AFTERGLOW");Label("_artist","WECH DEMO · fixture");Label("_miniTitle","AFTERGLOW");Label("_miniArtist","WECH DEMO");Label("_volume","42%");Label("_length","2:48");
            for(int i=0;i<count;i++){
                int index=start+i;double time=index/16.0;
                // Synthetic BAR VISUALS ONLY. No audio waveform or captured audio is used.
                double[] bands=new double[7];for(int b=0;b<7;b++)bands[b]=mode=="idle"?0:.20+.66*Math.Abs(Math.Sin(time*(2.1+b*.3)+b*.82));
                Field<SampleHistory>("_miniHistory")?.SetBands(bands,mode!="idle",false);Field<SampleHistory>("_history")?.SetBands(bands,mode!="idle",false);
                optics.Peak=mode=="idle"?0:bands[0]*.45;
                Label("_elapsed",$"0:{(int)(24+time):D2}");
                                var timeline=Field<FrameworkElement>("_seekArea");var setTimeline=timeline?.GetType().GetMethod("SetProgress");if(setTimeline!=null)setTimeline.Invoke(timeline,new object[]{(24+time)/168,true,true,false});
                w.UpdateLayout();Save(Render(w),Path.Combine(outDir,$"frame-{index:D4}.png"));
                await Task.Delay(62);
            }
        }
        await Segment("idle",16,0,false);await Segment("playing",24,16,true);await Segment("expanded",32,40,true);await Segment("playing",16,72,true);await Segment("idle",8,88,true);
        Console.WriteLine($"DEMO frames=96 fps-target=16; actual WPF UI render over generated fixture, fictional track/art/bar visuals, silent; path={outDir}");return 0;
    }
    static BitmapSource Fixture(int w,int h,bool square){var bytes=new byte[w*h*4];for(int y=0;y<h;y++)for(int x=0;x<w;x++){
        double nx=x/(double)Math.Max(1,w-1),ny=y/(double)Math.Max(1,h-1);double a=Math.Max(0,1-Math.Sqrt(Math.Pow((nx-.23)*1.6,2)+Math.Pow((ny-.15)*1.3,2)));double b=Math.Max(0,1-Math.Sqrt(Math.Pow((nx-.84)*1.5,2)+Math.Pow((ny-.82)*1.5,2)));double line=square&&Math.Abs(ny-.78*nx-.1)<.035?1:0;int o=(y*w+x)*4;
        bytes[o]=(byte)Math.Clamp(37+80*a+80*b+line*35,0,255);bytes[o+1]=(byte)Math.Clamp(22+56*a+25*b+line*120,0,255);bytes[o+2]=(byte)Math.Clamp(28+18*a+79*b+line*130,0,255);bytes[o+3]=255;
        }return BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,bytes,w*4);}
    static BitmapSource Render(FrameworkElement w){var dpi=VisualTreeHelper.GetDpi(w);var bmp=new RenderTargetBitmap(Math.Max(1,(int)Math.Ceiling(w.ActualWidth*dpi.DpiScaleX)),Math.Max(1,(int)Math.Ceiling(w.ActualHeight*dpi.DpiScaleY)),dpi.PixelsPerInchX,dpi.PixelsPerInchY,PixelFormats.Pbgra32);bmp.Render(w);return bmp;}
    static void Save(BitmapSource image,string path){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(image));using var f=File.Create(path);png.Save(f);}
}
