using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SD=System.Drawing;

namespace WechIsland.Music;

/// <summary>Local, bounded optical backdrop. No desktop pixels leave RAM; live capture is disabled unless our own
/// HWND can be excluded by Windows. The QA mode accepts only a generated synthetic image.</summary>
public sealed class OpticalLayer : Grid, IDisposable
{
    readonly Image backdrop=new(){Stretch=Stretch.Fill,IsHitTestVisible=false};
    readonly Rim rim;
    readonly DispatcherTimer timer=new(){Interval=TimeSpan.FromMilliseconds(100)}, rippleTimer=new(){Interval=TimeSpan.FromMilliseconds(16)}; readonly double[] lightMap=new double[15]; long rippleStamp; Point rippleCenter; double ripplePhase=1;
    readonly LensShader? shader;
    bool active=true,reduced,disposed;
    double strength=.55,opacity=.72,peak;
    Point? pointer;
    Color accent=Color.FromRgb(224,239,255);
    IntPtr excludedHwnd;
    bool affinityAttempted, affinitySet;
    bool qa=Environment.GetEnvironmentVariable("WECH_ISLAND_QA")=="1";
    string testPath="";
    double luminance=.28;
    public bool LiveRefractionAvailable{get;private set;}
    public bool ShaderAvailable=>shader!=null;
    public double BackgroundLuminance=>luminance; public bool BackdropAvailable=>backdrop.Source!=null; public double LuminanceAt(Point p){if(!BackdropAvailable||ActualWidth<=0||ActualHeight<=0)return .24;int x=Math.Clamp((int)Math.Round(p.X/ActualWidth*4),0,4),y=Math.Clamp((int)Math.Round(p.Y/ActualHeight*2),0,2);return lightMap[y*5+x];}
    public event Action? ContrastChanged;
    public string RefractionStatus=>LiveRefractionAvailable?"Live desktop lens":shader!=null?"Glass lens; live backdrop unavailable":"Transparent glass; shader unavailable";
    public OpticalLayer()
    {
        IsHitTestVisible=false;ClipToBounds=true;
        try{if(RenderCapability.IsPixelShaderVersionSupported(2,0)){shader=new LensShader();backdrop.Effect=shader;}}
        catch{shader=null;}
        Children.Add(backdrop);rim=new Rim(this){IsHitTestVisible=false};Children.Add(rim);
        timer.Tick+=(_,_)=>CaptureTick(); rippleTimer.Tick+=(_,_)=>{ripplePhase=Math.Clamp(Stopwatch.GetElapsedTime(rippleStamp).TotalMilliseconds/300.0,0,1);if(shader!=null)shader.RipplePhase=ripplePhase;rim.InvalidateVisual();if(ripplePhase>=1)rippleTimer.Stop();};
        Loaded+=(_,_)=>{UpdateSchedule();rim.InvalidateVisual();};
        Unloaded+=(_,_)=>{timer.Stop();ReleaseAffinity();ClearBackdrop();};
    }
    public double Peak{get=>peak;set{double v=Math.Clamp(value,0,1);if(Math.Abs(v-peak)<.014)return;peak=v;if(shader!=null&&!reduced)shader.Pulse=peak;rim.InvalidateVisual();}}
    public Point? Pointer{get=>pointer;set{pointer=value;rim.InvalidateVisual();}}
    public bool Reduced{get=>reduced;set{if(reduced==value)return;reduced=value;UpdateSchedule();rim.InvalidateVisual();}}
    public bool Active{get=>active;set{if(active==value)return;active=value;UpdateSchedule();}}
    public double RefractionStrength{get=>strength;set{strength=Math.Clamp(value,0,1);if(shader!=null)shader.Strength=strength;UpdateSchedule();}}
    public double GlassOpacity{get=>opacity;set{opacity=Math.Clamp(value,0,1);backdrop.Opacity=opacity;rim.InvalidateVisual();}}
    // Only QA can choose background: this is not a user-visible setting and no path is persisted.
    public string BackgroundPath{get=>testPath;set{if(!qa)return;testPath=value??"";LoadFixture();}}
    public void UpdateAccent(Color color){accent=color;rim.InvalidateVisual();} public void Ripple(Point point){if(reduced||!active||ActualWidth<=0||ActualHeight<=0)return;rippleCenter=point;rippleStamp=Stopwatch.GetTimestamp();ripplePhase=0;if(shader!=null){shader.RippleCenter=new Point(Math.Clamp(point.X/ActualWidth,0,1),Math.Clamp(point.Y/ActualHeight,0,1));shader.RipplePhase=0;}rippleTimer.Start();rim.InvalidateVisual();}
    void UpdateSchedule()
    {
        if(disposed)return;
        if(!IsLoaded||!active||reduced||strength<=.01||shader==null||qa)
        {timer.Stop();ReleaseAffinity();if(!qa)ClearBackdrop();return;}
        if(!timer.IsEnabled)timer.Start();
    }
    void LoadFixture()
    {
        if(!qa||string.IsNullOrEmpty(testPath))return;
        try{var b=new BitmapImage();b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.DecodePixelWidth=420;b.UriSource=new Uri(testPath,UriKind.Absolute);b.EndInit();b.Freeze();backdrop.Source=b;backdrop.Opacity=opacity;if(shader!=null)shader.Strength=strength;var fmt=new FormatConvertedBitmap(b,PixelFormats.Bgra32,null,0);byte[] px=new byte[4];for(int iy=0;iy<3;iy++)for(int ix=0;ix<5;ix++){int x=Math.Clamp((int)((ix+.5)*fmt.PixelWidth/5),0,fmt.PixelWidth-1),y=Math.Clamp((int)((iy+.5)*fmt.PixelHeight/3),0,fmt.PixelHeight-1);fmt.CopyPixels(new Int32Rect(x,y,1,1),px,4,0);lightMap[iy*5+ix]=(px[2]*.2126+px[1]*.7152+px[0]*.0722)/255;}luminance=lightMap[7];ContrastChanged?.Invoke();rim.InvalidateVisual();}
        catch{ClearBackdrop();}
    }
    void CaptureTick()
    {
        if(disposed||!active||reduced||qa||shader==null||!IsVisible||ActualWidth<30||ActualHeight<14){ReleaseAffinity();ClearBackdrop();return;}
        try{
            Window? window=Window.GetWindow(this);if(window==null){return;}
            IntPtr h=new WindowInteropHelper(window).Handle;if(h==IntPtr.Zero)return;
            if(excludedHwnd!=h)
            {
                if(affinityAttempted){timer.Stop();return;}
                affinityAttempted=true;
                // Only affects our own window; capture the tiny lens region, never the entire desktop.
                // GDI SRCCOPY deliberately omits CAPTUREBLT, so a layered WPF window is excluded.
                // If a future host is not layered, require supported own-window display affinity instead.
                if((GetWindowLong(h,-20)&0x00080000)!=0){excludedHwnd=h;affinitySet=false;}
                else if(SetWindowDisplayAffinity(h,0x11)&&GetWindowDisplayAffinity(h,out uint mode)&&mode==0x11){excludedHwnd=h;affinitySet=true;}
                else{ClearBackdrop();timer.Stop();return;}
            }
            timer.Interval=TimeSpan.FromMilliseconds(ActualWidth<=105?300:100);Point tl=PointToScreen(new Point(0,0)), br=PointToScreen(new Point(ActualWidth,ActualHeight));
            int w=Math.Clamp((int)Math.Round(br.X-tl.X),1,1000),ht=Math.Clamp((int)Math.Round(br.Y-tl.Y),1,500);
            if(w<30||ht<14)return;
            using var bmp=new SD.Bitmap(w,ht,SD.Imaging.PixelFormat.Format32bppArgb);
            using(var g=SD.Graphics.FromImage(bmp))g.CopyFromScreen((int)tl.X,(int)tl.Y,0,0,new SD.Size(w,ht),SD.CopyPixelOperation.SourceCopy);
            // A display-affinity implementation which returns protected black/empty pixels is treated as unavailable.
            var c1=bmp.GetPixel(w/4,ht/4);var c2=bmp.GetPixel(w*3/4,ht*3/4);var c3=bmp.GetPixel(w/2,ht/2);
            double prev=luminance;bool mapChange=backdrop.Source==null;for(int iy=0;iy<3;iy++)for(int ix=0;ix<5;ix++){double v=L(bmp.GetPixel(Math.Clamp((int)((ix+.5)*w/5),0,w-1),Math.Clamp((int)((iy+.5)*ht/3),0,ht-1)));mapChange|=Math.Abs(lightMap[iy*5+ix]-v)>.09;lightMap[iy*5+ix]=v;}
            luminance=(L(c1)+L(c2)+L(c3))/3;
            if(c1.ToArgb()==c2.ToArgb()&&c2.ToArgb()==c3.ToArgb()&&luminance<.006)
            {LiveRefractionAvailable=false;ClearBackdrop();return;}
            IntPtr hb=bmp.GetHbitmap();
            try{var image=Imaging.CreateBitmapSourceFromHBitmap(hb,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());image.Freeze();backdrop.Source=image;backdrop.Opacity=opacity;LiveRefractionAvailable=true;}
            finally{DeleteObject(hb);}
            if(mapChange||Math.Abs(prev-luminance)>.09){ContrastChanged?.Invoke();rim.InvalidateVisual();}
        }catch{ReleaseAffinity();ClearBackdrop();timer.Stop();}
    }
    static double L(SD.Color c)=>(c.R*.2126+c.G*.7152+c.B*.0722)/255;
    void ClearBackdrop(){backdrop.Source=null;LiveRefractionAvailable=false;rim.InvalidateVisual();}
    void ReleaseAffinity(){if(excludedHwnd!=IntPtr.Zero){try{if(affinitySet)SetWindowDisplayAffinity(excludedHwnd,0);}catch{}affinitySet=false;excludedHwnd=IntPtr.Zero;affinityAttempted=false;}LiveRefractionAvailable=false;}
    public void Dispose(){if(disposed)return;disposed=true;timer.Stop();rippleTimer.Stop();ReleaseAffinity();ClearBackdrop();}
    [DllImport("user32.dll",SetLastError=true)]static extern bool SetWindowDisplayAffinity(IntPtr h,uint affinity);
    [DllImport("user32.dll",SetLastError=true)]static extern bool GetWindowDisplayAffinity(IntPtr h,out uint affinity);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int GetWindowLong(IntPtr h,int index);
    [DllImport("gdi32.dll")]static extern bool DeleteObject(IntPtr h);
    sealed class Rim:FrameworkElement
    {
        readonly OpticalLayer p;
        public Rim(OpticalLayer p){this.p=p;}
        protected override void OnRender(DrawingContext dc){
            double w=ActualWidth,h=ActualHeight;if(w<4||h<4)return;
            double r=Math.Min(h*.5,21);var outer=new Rect(.65,.65,w-1.3,h-1.3);
            byte tint=(byte)(p.backdrop.Source==null?Math.Clamp(20+(1-p.opacity)*14,17,42):Math.Clamp(p.luminance*25,5,28));
            var wash=new LinearGradientBrush(new GradientStopCollection{new(Color.FromArgb(24,255,255,255),0),new(Color.FromArgb(tint,0,0,0),.43),new(Color.FromArgb(tint,0,0,0),.69),new(Color.FromArgb(14,235,247,255),1)},new Point(0,0),new Point(.75,1));
            dc.DrawRoundedRectangle(wash,null,outer,r,r);
            var edge=new LinearGradientBrush(new GradientStopCollection{new(Color.FromArgb(222,255,255,255),0),new(Color.FromArgb(70,223,245,255),.31),new(Color.FromArgb(30,255,255,255),.56),new(Color.FromArgb(153,224,240,255),1)},new Point(.08,0),new Point(.92,1));
            dc.DrawRoundedRectangle(null,new Pen(edge,1.1),outer,r,r);
            var inner=new Rect(2.0,2.0,Math.Max(1,w-4),Math.Max(1,h-4));
            dc.DrawRoundedRectangle(null,new Pen(new SolidColorBrush(Color.FromArgb(33,255,255,255)),.7),inner,Math.Max(1,r-1.4),Math.Max(1,r-1.4));
            if(!p.reduced&&p.ripplePhase<1){double rr=2+p.ripplePhase*Math.Max(w,h)*.8;var pen=new Pen(new SolidColorBrush(Color.FromArgb((byte)(80*(1-p.ripplePhase)),235,250,255)),1.1);dc.PushClip(new RectangleGeometry(outer,r,r));dc.DrawEllipse(null,pen,p.rippleCenter,rr,rr*.64);dc.Pop();}
            if(!p.reduced&&p.pointer is Point pt){
                var b=new RadialGradientBrush(new GradientStopCollection{new(Color.FromArgb((byte)(35+30*p.peak),p.accent.R,p.accent.G,p.accent.B),0),new(Colors.Transparent,1)});
                b.Center=new Point(Math.Clamp(pt.X/w,0,1),Math.Clamp(pt.Y/h,0,1));b.GradientOrigin=b.Center;b.RadiusX=.45;b.RadiusY=.85;
                dc.DrawRoundedRectangle(b,null,outer,r,r);
            }
        }
    }
}

public sealed class LensShader : ShaderEffect
{
    static readonly PixelShader pixel=new(){UriSource=new Uri("pack://application:,,,/WECH.Island;component/Music/Lens.ps")};
    public static readonly DependencyProperty InputProperty=RegisterPixelShaderSamplerProperty(nameof(Input),typeof(LensShader),0);
    public static readonly DependencyProperty StrengthProperty=DependencyProperty.Register(nameof(Strength),typeof(double),typeof(LensShader),new UIPropertyMetadata(.55,PixelShaderConstantCallback(0)));
    public static readonly DependencyProperty PulseProperty=DependencyProperty.Register(nameof(Pulse),typeof(double),typeof(LensShader),new UIPropertyMetadata(0.0,PixelShaderConstantCallback(1)));
    public static readonly DependencyProperty RipplePhaseProperty=DependencyProperty.Register(nameof(RipplePhase),typeof(double),typeof(LensShader),new UIPropertyMetadata(1.0,PixelShaderConstantCallback(2))); public static readonly DependencyProperty RippleCenterProperty=DependencyProperty.Register(nameof(RippleCenter),typeof(Point),typeof(LensShader),new UIPropertyMetadata(new Point(.5,.5),PixelShaderConstantCallback(3))); public double RipplePhase{get=>(double)GetValue(RipplePhaseProperty);set=>SetValue(RipplePhaseProperty,value);} public Point RippleCenter{get=>(Point)GetValue(RippleCenterProperty);set=>SetValue(RippleCenterProperty,value);}
    public Brush Input{get=>(Brush)GetValue(InputProperty);set=>SetValue(InputProperty,value);}
    public double Strength{get=>(double)GetValue(StrengthProperty);set=>SetValue(StrengthProperty,value);}
    public double Pulse{get=>(double)GetValue(PulseProperty);set=>SetValue(PulseProperty,value);}
    public LensShader(){PixelShader=pixel;UpdateShaderValue(InputProperty);UpdateShaderValue(StrengthProperty);UpdateShaderValue(PulseProperty);UpdateShaderValue(RipplePhaseProperty);UpdateShaderValue(RippleCenterProperty);}
}




