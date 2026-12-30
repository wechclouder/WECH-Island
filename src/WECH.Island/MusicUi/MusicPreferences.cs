using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;


namespace WechIsland.MusicUi;
public sealed class MusicPreferences
{
    public bool HideIdle {get;set;}=false; public bool ShowHippo {get;set;}=true;
    public bool HideInGame {get;set;}=false;
    public bool ReduceMotion {get;set;}=false;
    public bool AlbumAccent {get;set;}=true;
    public bool ExpandOnHover {get;set;}=true; public double SizeScale {get;set;}=1;
    public double Opacity {get;set;}=.84; public double Refraction {get;set;}=.65; 
    public double MotionSpeed {get;set;}=1;
    public string Accent {get;set;}="#CCD8F2";
    public string Tint {get;set;}="#151821";
    public int Monitor {get;set;}=0;
    public bool CustomPosition {get;set;}=false;
    public double XRatio {get;set;}=.5;
    public double YRatio {get;set;}=.008;
    static bool Qa=>Environment.GetEnvironmentVariable("WECH_ISLAND_QA")=="1";static string Pathname=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WECH Island Music","music-ui.json");
    public static MusicPreferences Load(){if(Qa)return new MusicPreferences();try{if(File.Exists(Pathname))return (JsonSerializer.Deserialize<MusicPreferences>(File.ReadAllText(Pathname))??new()).Validate();}catch{}return new();}
    MusicPreferences Validate(){Refraction=double.IsFinite(Refraction)?Math.Clamp(Refraction,0,1):.65;SizeScale=double.IsFinite(SizeScale)?Math.Clamp(SizeScale,.85,1.25):1;Opacity=double.IsFinite(Opacity)?Math.Clamp(Opacity,.45,1):.84;MotionSpeed=double.IsFinite(MotionSpeed)?Math.Clamp(MotionSpeed,.5,2):1;XRatio=double.IsFinite(XRatio)?Math.Clamp(XRatio,0,1):.5;YRatio=double.IsFinite(YRatio)?Math.Clamp(YRatio,0,1):.008;Accent=MusicVisual.ValidColor(Accent)?Accent:"#CCD8F2";Tint=MusicVisual.ValidColor(Tint)?Tint:"#151821";return this;}
    public void Save(){if(Qa)return;try{Validate();Directory.CreateDirectory(Path.GetDirectoryName(Pathname)!);var tmp=Pathname+".tmp";File.WriteAllText(tmp,JsonSerializer.Serialize(this,new JsonSerializerOptions{WriteIndented=true}));File.Move(tmp,Pathname,true);}catch{}}
}

public static class MusicVisual
{
    public static bool ValidColor(string? s){try{return ColorConverter.ConvertFromString(s??"") is Color;}catch{return false;}}
    public static Color ColorOf(string s){try{return (Color)ColorConverter.ConvertFromString(s)!;}catch{return Colors.White;}}
    public static SolidColorBrush Brush(string hex,double alpha=1){var b=new SolidColorBrush(ColorOf(hex)){Opacity=alpha};b.Freeze();return b;}
    public static TextBlock Text(string text,double size=12,FontWeight? weight=null,double opacity=1)=>new(){Text=text,Foreground=Brush("#F5F6FA",opacity),FontSize=size,FontWeight=weight??FontWeights.Normal,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
    public static FrameworkElement Icon(string kind,double size=14)
    {
        var d=kind switch {"prev"=>"M4,3 L4,21 M20,4 L8,12 L20,20 Z","next"=>"M20,3 L20,21 M4,4 L16,12 L4,20 Z","pause"=>"M7,3 L7,21 M17,3 L17,21","note"=>"M9,18 L9,5 L20,3 L20,16 M9,18 A3,2.5 0 1 1 3,18 A3,2.5 0 1 1 9,18 M20,16 A3,2.5 0 1 1 14,16 A3,2.5 0 1 1 20,16","volume"=>"M3,9 L7,9 L12,5 L12,19 L7,15 L3,15 Z M16,8 Q20,12 16,16",_=>"M7,3 L7,21 L20,12 Z"};
        var path=new System.Windows.Shapes.Path{Data=Geometry.Parse(d),Stroke=Brush("#F8F9FC"),StrokeThickness=1.5,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,Stretch=Stretch.Uniform,Fill=kind=="play"?Brush("#F8F9FC"):null};
        return new Viewbox{Width=size,Height=size,Stretch=Stretch.Uniform,Child=path,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,IsHitTestVisible=false};
    }
    public static Button Button(string kind,double width,double height,string tooltip)
    {
        var b=new Button{Content=Icon(kind,kind is "play" or "pause"?15:13),Width=width,Height=height,Padding=new Thickness(0),BorderThickness=new Thickness(0),FocusVisualStyle=null,OverridesDefaultStyle=true,Background=Brush("#FFFFFF",(kind is "play" or "pause") ? .075 : 0),Foreground=Brush("#F5F6FA"),Cursor=System.Windows.Input.Cursors.Hand,ToolTip=tooltip,Focusable=true};
        var border=new FrameworkElementFactory(typeof(Border)){Name="surface"};border.SetValue(Border.CornerRadiusProperty,new CornerRadius(height/2));border.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
        var presenter=new FrameworkElementFactory(typeof(ContentPresenter));presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,HorizontalAlignment.Center);presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(presenter);
        var t=new ControlTemplate(typeof(Button)){VisualTree=border};
        var hover=new Trigger{Property=UIElement.IsMouseOverProperty,Value=true};hover.Setters.Add(new Setter(Border.BackgroundProperty,Brush("#FFFFFF",.09),"surface"));t.Triggers.Add(hover);
        var press=new Trigger{Property=System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty,Value=true};press.Setters.Add(new Setter(Border.BackgroundProperty,Brush("#FFFFFF",.15),"surface"));t.Triggers.Add(press);b.Template=t;
        Brush? resting=null;b.GotKeyboardFocus+=(_,_)=>{if(System.Windows.Input.Mouse.LeftButton!=System.Windows.Input.MouseButtonState.Pressed){resting=b.Background;b.Background=Brush("#FFFFFF",.13);}};b.LostKeyboardFocus+=(_,_)=>{if(resting!=null){b.Background=resting;resting=null;}};System.Windows.Automation.AutomationProperties.SetName(b,tooltip);return b;
    }
}
public sealed class SampleHistory : FrameworkElement
{
    readonly double[] values=new double[7];
    readonly double[] displayed=new double[7];
    Color accent=Colors.White;public Color Accent{get=>accent;set{if(accent==value)return;accent=value;InvalidateVisual();}}
    public bool Available{get;private set;} public SampleHistory(){System.Windows.Automation.AutomationProperties.SetName(this,"Эквалайзер: семь измеренных частотных полос");ToolTipService.SetInitialShowDelay(this,650);ToolTip="Спектр недоступен — полосы не имитируются.";}
    public void SetBands(double[]? bands,bool available,bool reduced)
    {
        bool old=Available;Available=available&&bands!=null&&bands.Length>=7;bool changed=old!=Available;if(changed)ToolTip=Available?"Эквалайзер: 60–120, 120–250, 250–500, 500–1000, 1–2k, 2–4k, 4–8k Гц. Измеренный спектр, не изменение звука.":"Спектр недоступен — полосы не имитируются.";
        for(int i=0;i<7;i++){values[i]=Available&&double.IsFinite(bands![i])?Math.Clamp(bands[i],0,1):0;double target=Math.Sqrt(values[i]);double next=Available?displayed[i]+(reduced?1:target>displayed[i] ? .58 : .25)*(target-displayed[i]):0;if(Math.Abs(next-displayed[i])>.004)changed=true;displayed[i]=next;}
        if(changed)InvalidateVisual();
    }
    protected override void OnRender(DrawingContext d){base.OnRender(d);if(ActualWidth<2||ActualHeight<2)return;double bw=Math.Clamp(ActualWidth/24,1.6,3.1);double gap=Math.Max(0,(ActualWidth-bw*7)/6);for(int i=0;i<7;i++){double p=displayed[i];double h=1.7+p*Math.Max(0,ActualHeight-1.7);var b=new SolidColorBrush(Accent){Opacity=Available ? .32+.66*p : .22};d.DrawRoundedRectangle(b,null,new Rect(i*(bw+gap),(ActualHeight-h)/2,bw,h),1.4,1.4);}}
}




/// <summary>Two interpolated, filled vector polygons, play triangle → pause bars.</summary>
public sealed class PlayPauseGlyph : FrameworkElement
{
    public static readonly DependencyProperty ProgressProperty=DependencyProperty.Register(nameof(Progress),typeof(double),typeof(PlayPauseGlyph),new FrameworkPropertyMetadata(0.0,FrameworkPropertyMetadataOptions.AffectsRender));
    public double Progress{get=>(double)GetValue(ProgressProperty);set=>SetValue(ProgressProperty,value);}
    Color color=Colors.White;
    public Color Ink{get=>color;set{if(color==value)return;color=value;InvalidateVisual();}}
    public PlayPauseGlyph(){Width=15;Height=15;IsHitTestVisible=false;HorizontalAlignment=HorizontalAlignment.Center;VerticalAlignment=VerticalAlignment.Center;}
    public void SetPlaying(bool playing,bool animate,double speed)
    {
        double target=playing?1:0;double current=Progress;BeginAnimation(ProgressProperty,null);Progress=target;
        if(animate&&Math.Abs(current-target)>.02)BeginAnimation(ProgressProperty,new System.Windows.Media.Animation.DoubleAnimation(current,target,TimeSpan.FromMilliseconds(120/Math.Clamp(speed,.5,2))){EasingFunction=new System.Windows.Media.Animation.CubicEase{EasingMode=System.Windows.Media.Animation.EasingMode.EaseOut},FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);double p=Math.Clamp(Progress,0,1),w=ActualWidth/24,h=ActualHeight/24;
        if(w<=0||h<=0)return;
        Point P(double x,double y,double a,double b)=>new((x+(a-x)*p)*w,(y+(b-y)*p)*h);
        void Poly(Point a,Point b,Point c,Point d)
        {var g=new StreamGeometry();using(var ctx=g.Open()){ctx.BeginFigure(a,true,true);ctx.LineTo(b,true,false);ctx.LineTo(c,true,false);ctx.LineTo(d,true,false);}g.Freeze();dc.DrawGeometry(new SolidColorBrush(Ink),null,g);}
        Poly(P(5,3,6,3),P(12,8,10,3),P(12,16,10,21),P(5,21,6,21));
        Poly(P(12,8,15,3),P(19,12,19,3),P(19,12,19,21),P(12,16,15,21));
    }
}


/// <summary>Real seek position, not an animated timer. Preview moves only under an actual pointer drag.</summary>
public sealed class MusicTimeline : FrameworkElement
{
    double target,display,preview;
    bool hover;double hoverFraction;public double? PreviewFraction=>CanSeek?(IsDragging?preview:hover?hoverFraction:null):null;public event Action? PreviewChanged;
    Color accent=Colors.White,trackInk=Colors.White;
    public Color Accent{get=>accent;set{if(accent==value)return;accent=value;InvalidateVisual();}}
    public Color TrackInk{get=>trackInk;set{if(trackInk==value)return;trackInk=value;InvalidateVisual();}}
    public bool DurationKnown{get;private set;}
    public bool CanSeek{get;private set;}
    public bool IsDragging{get;private set;}
    public double DisplayFraction=>IsDragging?preview:display;
    public event Action<double>? SeekRequested;
    public MusicTimeline()
    {
        Height=14;Focusable=true;FocusVisualStyle=null;Cursor=System.Windows.Input.Cursors.Arrow;
        System.Windows.Automation.AutomationProperties.SetName(this,"Позиция воспроизведения");
        MouseEnter+=(_,e)=>{hover=true;hoverFraction=Ratio(e.GetPosition(this));PreviewChanged?.Invoke();InvalidateVisual();};MouseLeave+=(_,_)=>{hover=false;PreviewChanged?.Invoke();InvalidateVisual();};
        MouseLeftButtonDown+=(_,e)=>{if(!CanSeek||ActualWidth<=0)return;IsDragging=true;preview=Ratio(e.GetPosition(this));CaptureMouse();PreviewChanged?.Invoke();InvalidateVisual();e.Handled=true;};
        MouseMove+=(_,e)=>{hoverFraction=Ratio(e.GetPosition(this));if(IsDragging&&e.LeftButton==System.Windows.Input.MouseButtonState.Pressed){preview=hoverFraction;InvalidateVisual();e.Handled=true;}PreviewChanged?.Invoke();if(CanSeek)InvalidateVisual();};
        MouseLeftButtonUp+=(_,e)=>{if(!IsDragging)return;preview=Ratio(e.GetPosition(this));IsDragging=false;ReleaseMouseCapture();if(CanSeek)SeekRequested?.Invoke(preview);PreviewChanged?.Invoke();InvalidateVisual();e.Handled=true;};
        LostMouseCapture+=(_,_)=>{if(IsDragging){IsDragging=false;PreviewChanged?.Invoke();InvalidateVisual();}};
        PreviewKeyDown+=(_,e)=>{if(!CanSeek)return;double delta=e.Key==System.Windows.Input.Key.Left?-.025:e.Key==System.Windows.Input.Key.Right ? .025 : 0;if(delta!=0){SeekRequested?.Invoke(Math.Clamp(display+delta,0,1));e.Handled=true;}};
    }
    double Ratio(Point p)=>Math.Clamp((p.X-2)/Math.Max(1,ActualWidth-4),0,1);
    public void SetProgress(double fraction,bool durationKnown,bool seekable,bool reduced)
    {
        bool oldKnown=DurationKnown,oldSeek=CanSeek;
        DurationKnown=durationKnown;CanSeek=durationKnown&&seekable;
        target=durationKnown&&double.IsFinite(fraction)?Math.Clamp(fraction,0,1):0;
        var before=display;
        // Snap on source seek/track changes, interpolate small measured position changes.
        if(reduced||Math.Abs(target-display)>.10||!DurationKnown)display=target;else display+=.32*(target-display);
        if(!CanSeek&&IsDragging){IsDragging=false;if(IsMouseCaptured)ReleaseMouseCapture();}
        Cursor=CanSeek?System.Windows.Input.Cursors.Hand:System.Windows.Input.Cursors.Arrow;
        Focusable=CanSeek;if(oldKnown!=DurationKnown||oldSeek!=CanSeek)ToolTip=CanSeek?"Перетащите маркер или нажмите на шкалу":DurationKnown?"Плеер не поддерживает перемотку":"Длительность недоступна";
        if(oldKnown!=DurationKnown||oldSeek!=CanSeek||Math.Abs(before-display)>.0003)InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);double w=Math.Max(0,ActualWidth-4),y=ActualHeight/2;if(w<1||ActualHeight<3)return;
        // Transparent hit area, small luminous physical rail.
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,ActualWidth,ActualHeight));
        dc.DrawRoundedRectangle(new SolidColorBrush(trackInk){Opacity=.23},null,new Rect(2,y-1.5,w,3),1.5,1.5);
        double f=DurationKnown?DisplayFraction:0;
        if(f>0){double fw=w*f;var gradient=new LinearGradientBrush(Color.FromArgb(145,accent.R,accent.G,accent.B),Color.FromArgb(255,accent.R,accent.G,accent.B),0);dc.DrawRoundedRectangle(gradient,null,new Rect(2,y-1.5,fw,3),1.5,1.5);dc.DrawRoundedRectangle(new SolidColorBrush(accent){Opacity=.12},null,new Rect(2,y-2.5,fw,5),2.5,2.5);}
        if(CanSeek&&hover&&!IsDragging){double hx=2+w*hoverFraction;dc.DrawEllipse(null,new Pen(new SolidColorBrush(accent){Opacity=.68},.8),new Point(hx,y),2,2);}if(CanSeek&&(hover||IsDragging||IsKeyboardFocused)){double x=2+w*f;dc.DrawEllipse(new SolidColorBrush(accent){Opacity=.20},null,new Point(x,y),4.1,4.1);dc.DrawEllipse(new SolidColorBrush(accent),null,new Point(x,y),2.5,2.5);}
    }
}




/// <summary>Original, hand-drawn small hippo. No downloaded assets, no font glyphs.</summary>
public sealed class HippoPet : FrameworkElement, IDisposable
{
    readonly System.Windows.Threading.DispatcherTimer animation=new(){Interval=TimeSpan.FromMilliseconds(190)};
    readonly Brush body=Gradient("#B0BED6","#697B9B",.30,.12),head=Gradient("#D7E0EF","#758AAA",.28,.16),
        muzzle=Gradient("#D5DDEB","#9AAFCB",.32,.15),ear=Gradient("#C9C9E8","#7888A6",.28,.12),
        inner=Gradient("#D4B9D6","#927EAD",.2,.15),paw=Gradient("#BAC9DC","#7589A8",.3,.2);
    readonly Brush ink=MusicVisual.Brush("#37445B"),nostril=MusicVisual.Brush("#596780"),shine=MusicVisual.Brush("#FFFFFF",.66);
    readonly Pen seam=new(MusicVisual.Brush("#5A6C87",.65),.8),smile=new(MusicVisual.Brush("#52647F",.78),1.25){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
    readonly Geometry skull=Geometry.Parse("M 10,15 Q 12,5 32,5 Q 52,5 54,15 Q 60,28 51,37 Q 32,46 13,37 Q 4,28 10,15 Z"),mouth=Geometry.Parse("M 25,34 Q 32,39 39,34");int frame;bool paused,disposed;
    public bool Paused{get=>paused;set{if(paused==value)return;paused=value;Refresh();}}
    public HippoPet(){Width=22;Height=19;Focusable=false;IsHitTestVisible=false;HorizontalAlignment=HorizontalAlignment.Center;VerticalAlignment=VerticalAlignment.Center;animation.Tick+=(_,_)=>{frame++;InvalidateVisual();};Loaded+=(_,_)=>Refresh();Unloaded+=(_,_)=>animation.Stop();IsVisibleChanged+=(_,_)=>Refresh();System.Windows.Automation.AutomationProperties.SetName(this,"Питомец-бегемот");}
    static Brush Gradient(string light,string dark,double x,double y){var b=new RadialGradientBrush(MusicVisual.ColorOf(light),MusicVisual.ColorOf(dark)){Center=new Point(x,y),GradientOrigin=new Point(x,y),RadiusX=.9,RadiusY=.95};b.Freeze();return b;}
    void Refresh(){if(!disposed&&!paused&&IsLoaded&&IsVisible)animation.Start();else animation.Stop();InvalidateVisual();}
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);if(disposed||ActualWidth<3||ActualHeight<3)return;double scale=Math.Min(ActualWidth/64,ActualHeight/49);
        double breath=paused?0:Math.Sin(frame*.29)*.55;
        dc.PushTransform(new TranslateTransform((ActualWidth-64*scale)/2,(ActualHeight-49*scale)/2));
        dc.PushTransform(new ScaleTransform(scale,scale));
        // Shadow, plush body and two softly rounded paws.
        dc.DrawEllipse(MusicVisual.Brush("#030816",.24),null,new Point(32,44.7),24,3.2);
        dc.DrawEllipse(body,seam,new Point(33,32),24,13);
        dc.DrawEllipse(paw,seam,new Point(15,39.5),8.4,5.4);dc.DrawEllipse(paw,seam,new Point(49,39.5),8.4,5.4);
        foreach(double x in new[]{12.0,16.0,46.0,50.0})dc.DrawLine(new Pen(MusicVisual.Brush("#526784",.42),.75),new Point(x,42),new Point(x,43.7));
        dc.PushTransform(new TranslateTransform(0,-breath));
        // Tiny rounded ears with muted lilac inner lining.
        dc.DrawEllipse(ear,seam,new Point(14,11),7.2,7.5);dc.DrawEllipse(ear,seam,new Point(50,11),7.2,7.5);
        dc.DrawEllipse(inner,null,new Point(14.2,10.7),3.8,4.6);dc.DrawEllipse(inner,null,new Point(49.8,10.7),3.8,4.6);

        dc.DrawGeometry(head,seam,skull);
        dc.DrawEllipse(MusicVisual.Brush("#FFFFFF",.16),null,new Point(25,10.8),9.5,2.8);
        dc.DrawEllipse(MusicVisual.Brush("#DBB9D2",.24),null,new Point(13,23),4.5,3.2);dc.DrawEllipse(MusicVisual.Brush("#DBB9D2",.24),null,new Point(51,23),4.5,3.2);
        bool blink=!paused&&frame%34==32;
        foreach(double x in new[]{20.0,44.0})
        {
            if(blink)dc.DrawLine(smile,new Point(x-2.6,17),new Point(x+2.6,17));
            else{dc.DrawEllipse(ink,null,new Point(x,17),2.7,3.5);dc.DrawEllipse(shine,null,new Point(x-.7,16),.9,1.1);}
        }
        // Broad dimensional muzzle with distinctive hippo nostrils and a quiet smile.
        dc.DrawEllipse(muzzle,seam,new Point(32,29.5),22.0,12.5);
        dc.DrawEllipse(MusicVisual.Brush("#F6FBFF",.24),null,new Point(26,22.4),10.6,2.7);
        foreach(double x in new[]{22.0,42.0}){dc.DrawEllipse(nostril,null,new Point(x,27),3.2,2.1);dc.DrawEllipse(MusicVisual.Brush("#35445B",.45),null,new Point(x,27.3),1.9,1.1);}
        dc.DrawGeometry(null,smile,mouth);
        dc.DrawRoundedRectangle(MusicVisual.Brush("#F5F2EE",.9),null,new Rect(27.6,35.1,2.8,3.4),1,1);
        dc.DrawRoundedRectangle(MusicVisual.Brush("#F5F2EE",.9),null,new Rect(33.6,35.1,2.8,3.4),1,1);
        dc.Pop();dc.Pop();dc.Pop();
    }
    public void Dispose(){disposed=true;animation.Stop();}
}



