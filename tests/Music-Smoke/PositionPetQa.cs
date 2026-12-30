using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WechIsland;

internal static class PositionPetQa
{
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    public static bool Run(MainWindow w,string outDir)
    {
        if(Environment.GetEnvironmentVariable("WECH_ISLAND_QA")!="1")throw new InvalidOperationException("QA isolation required");
        var t=w.GetType();object? Field(string name)=>t.GetField(name,Private)?.GetValue(w);
        var apply=t.GetMethod("ApplyMode",Private)!;var place=t.GetMethod("Place",Private)!;
        var prefs=Field("_prefs")??throw new InvalidOperationException("Preferences missing");var pt=prefs.GetType();
        var idle=Field("_idlePet") as FrameworkElement;var expanded=Field("_expandedPet") as FrameworkElement;
        bool petPass=idle!=null&&expanded!=null,positionPass=false;int statePass=0;
        foreach(var mode in new[]{"idle","playing","expanded"}){
            apply.Invoke(w,new object[]{mode,false});w.UpdateLayout();
            (Field("_render") as DispatcherTimer)?.Stop();
            bool iv=idle?.IsVisible==true,ev=expanded?.IsVisible==true;
            bool visible=mode=="idle"?iv&&!ev:mode=="expanded"?!iv&&ev:!iv&&!ev;
            var pet=mode=="idle"?idle:mode=="expanded"?expanded:null;
            int colored=0,unique=0;bool renderOk=pet==null;
            if(pet!=null&&pet.IsVisible&&pet.ActualWidth>3&&pet.ActualHeight>3){
                var bmp=Render(pet);int stride=bmp.PixelWidth*4;var bytes=new byte[stride*bmp.PixelHeight];bmp.CopyPixels(bytes,stride,0);
                var colors=new System.Collections.Generic.HashSet<int>();
                for(int i=0;i<bytes.Length;i+=4)if(bytes[i+3]>16){colored++;colors.Add((bytes[i]<<16)|(bytes[i+1]<<8)|bytes[i+2]);}
                unique=colors.Count;renderOk=colored>10&&unique>6;Save(bmp,Path.Combine(outDir,"hippo-"+mode+".png"));
            }
            bool pass=visible&&renderOk;if(pass)statePass++;Console.WriteLine($"HIPPO {mode} {(pass?"PASS":"FAIL")} idleVisible={iv} expandedVisible={ev} renderedPixels={colored} uniqueRGB={unique}");
        }
        petPass=petPass&&statePass==3;
        // Toggle only QA-local in-memory preferences, then restore; Save is disabled by QA mode.
        var show=pt.GetProperty("ShowHippo");bool togglePass=false;
        if(show!=null){show.SetValue(prefs,false);apply.Invoke(w,new object[]{"idle",false});w.UpdateLayout();bool hiddenIdle=idle?.IsVisible==false;apply.Invoke(w,new object[]{"expanded",false});w.UpdateLayout();bool hiddenExpanded=expanded?.IsVisible==false;show.SetValue(prefs,true);apply.Invoke(w,new object[]{"expanded",false});w.UpdateLayout();togglePass=hiddenIdle&&hiddenExpanded&&expanded?.IsVisible==true;}
        petPass=petPass&&togglePass;Console.WriteLine($"HIPPO QA-only ShowHippo toggle {(togglePass?"PASS":"FAIL")}; restored in-memory default");
        // Move only QA window via the real in-process drag math; no physical pointer or production window.
        var move=t.GetMethod("MoveBy",Private);var save=t.GetMethod("SavePosition",Private);var reset=t.GetMethod("ResetPosition",Private);
        if(Field("_monitor") is Rect monitor&&monitor.Width>0&&monitor.Height>0&&move!=null&&save!=null&&reset!=null){
            apply.Invoke(w,new object[]{"expanded",false});reset.Invoke(w,null);w.UpdateLayout();
            double oldLeft=w.Left,oldTop=w.Top;move.Invoke(w,new object[]{60.0,48.0});w.UpdateLayout();
            bool normal=Math.Abs(w.Left-oldLeft-60)<2&&Math.Abs(w.Top-oldTop-48)<2;
            save.Invoke(w,null);bool custom=Equals(pt.GetProperty("CustomPosition")?.GetValue(prefs),true);
            double xr=pt.GetProperty("XRatio")?.GetValue(prefs) is double x?x:double.NaN,yr=pt.GetProperty("YRatio")?.GetValue(prefs) is double y?y:double.NaN;
            bool normalized=custom&&xr>=0&&xr<=1&&yr>=0&&yr<=1&&Math.Abs(xr-(w.Left+w.Width/2-monitor.Left)/monitor.Width)<.03&&Math.Abs(yr-(w.Top-monitor.Top)/monitor.Height)<.03;
            move.Invoke(w,new object[]{-100000.0,-100000.0});save.Invoke(w,null);w.UpdateLayout();var leftMonitor=Field("_monitor") is Rect ml?ml:monitor;bool leftBound=w.Left>=leftMonitor.Left-.5&&w.Top>=leftMonitor.Top-.5;
            move.Invoke(w,new object[]{100000.0,100000.0});save.Invoke(w,null);w.UpdateLayout();var rightMonitor=Field("_monitor") is Rect mr?mr:monitor;bool rightBound=w.Left+w.Width<=rightMonitor.Right+.5&&w.Top+w.Height<=rightMonitor.Bottom+.5;
            reset.Invoke(w,null);w.UpdateLayout();bool customAfter=Equals(pt.GetProperty("CustomPosition")?.GetValue(prefs),true);
            var resetMonitor=Field("_monitor") is Rect rm?rm:monitor;bool resetOk=!customAfter&&Math.Abs(w.Left+w.Width/2-(resetMonitor.Left+resetMonitor.Width*.5))<3&&w.Top>=resetMonitor.Top-.5&&w.Top<resetMonitor.Top+60;
            positionPass=normal&&normalized&&leftBound&&rightBound&&resetOk;
            Console.WriteLine($"POSITION {(positionPass?"PASS":"FAIL")} MoveByDelta={normal} normalizedPrefs={normalized} leftClamp={leftBound} rightClamp={rightBound} resetCenterTop={resetOk} QA-isolated; physical pointer drag not simulated");
        } else Console.WriteLine("POSITION FAIL missing MoveBy/SavePosition/ResetPosition or monitor");
        var interactive=t.GetMethod("InteractiveAncestor",BindingFlags.Static|BindingFlags.NonPublic);
        bool controlsProtected=false;if(interactive!=null){
            bool play=Equals(interactive.Invoke(null,new[]{Field("_play")}),true),timeline=Equals(interactive.Invoke(null,new[]{Field("_seekArea")}),true),shell=Equals(interactive.Invoke(null,new[]{Field("_shell")}),false);
            controlsProtected=play&&timeline&&shell;Console.WriteLine($"DRAG routing {(controlsProtected?"PASS":"FAIL")} playbackExcluded={play} timelineExcluded={timeline} shellFree={shell}; no pointer actions");
        }
        return petPass&&positionPass&&controlsProtected;
    }
    static RenderTargetBitmap Render(FrameworkElement e){e.UpdateLayout();var d=VisualTreeHelper.GetDpi(e);var bmp=new RenderTargetBitmap(Math.Max(1,(int)Math.Ceiling(e.ActualWidth*d.DpiScaleX)),Math.Max(1,(int)Math.Ceiling(e.ActualHeight*d.DpiScaleY)),d.PixelsPerInchX,d.PixelsPerInchY,PixelFormats.Pbgra32);bmp.Render(e);return bmp;}
    static void Save(BitmapSource bmp,string path){var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using var fs=File.Create(path);png.Save(fs);}
}
