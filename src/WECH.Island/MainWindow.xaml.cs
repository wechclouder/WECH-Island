using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WechIsland.Music;
using WechIsland.MusicUi;
using Forms=System.Windows.Forms;

namespace WechIsland;
public partial class MainWindow : Window
{
    readonly MusicSession _session;
    readonly MusicPreferences _prefs;
    readonly Grid _root=new(), _compact=new(), _expanded=new(),_expandedHeader=new();
    readonly Border _shell=new(), _miniCover=new(), _largeCover=new();
    readonly Image _miniArt=new(),_largeArt=new(),_miniOld=new(),_largeOld=new(); readonly Grid _miniArtLayers=new(),_largeArtLayers=new(); readonly FrameworkElement _miniPlaceholder=MusicVisual.Icon("note",12),_largePlaceholder=MusicVisual.Icon("note",22); readonly PlayPauseGlyph _playGlyph=new(); int _artTransition;
    readonly TextBlock _miniTitle=MusicVisual.Text("",10,FontWeights.Medium),_miniArtist=MusicVisual.Text("",8,opacity:.64),
        _title=MusicVisual.Text("Нет музыки",14,FontWeights.Medium),_artist=MusicVisual.Text("",11,FontWeights.Normal,opacity:.67),
        _elapsed=MusicVisual.Text("—",10,opacity:.80),_length=MusicVisual.Text("—",10,opacity:.80),_volume=MusicVisual.Text("",9,opacity:.82); readonly TextBlock _idleClock=MusicVisual.Text("",10,FontWeights.Medium),_idleBattery=MusicVisual.Text("",8,FontWeights.Medium),_systemClock=MusicVisual.Text("",10,FontWeights.Medium);readonly StackPanel _idleInfo=new(){Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
    readonly SampleHistory _miniHistory=new(){Height=15},_history=new(){Width=55,Height=15};
    readonly OpticalLayer _optics=new();
    readonly Button _play=MusicVisual.Button("play",34,31,"Воспроизведение / пауза");
    readonly DispatcherTimer _render=new(){Interval=TimeSpan.FromMilliseconds(33)},_collapseTimer=new(){Interval=TimeSpan.FromMilliseconds(450)},_openTimer=new(){Interval=TimeSpan.FromMilliseconds(300)},_clockTimer=new(){Interval=TimeSpan.FromSeconds(15)};
    readonly Forms.NotifyIcon _tray;
    readonly MusicTimeline _seekArea=new();
    readonly StackPanel _miniMeta=new();readonly HippoPet _idlePet=new(){Width=22,Height=19},_expandedPet=new(){Width=21,Height=18};
    Window? _settings; HwndSource? _hwndSource;
    string _currentMode="idle",_lastTitle="",_lastArtist="";
    BitmapSource? _lastArtwork;
    bool _closing,_manualVisible,_positioning,_dragging,_pressed,_playingIcon,_shown;
    Point _press,_dragScreen;double _dragStartLeft,_dragStartTop;
    Rect _monitor;
    double _anchorX,_anchorY;
    Color _accent=Colors.White; float _lastOpticalPeak=-1;
    public MainWindow()
    {
        InitializeComponent();
        _prefs=MusicPreferences.Load();
        _session=new MusicSession();
        _session.Changed+=RefreshState;_optics.ContrastChanged+=ApplyContrast;
        FontFamily=PreferredFont();
        Content=_root;
        _shell.CornerRadius=new CornerRadius(14);_shell.BorderThickness=new Thickness(.8);
        _shell.Child=new Grid();_root.Children.Add(_shell);
        var layers=(Grid)_shell.Child;layers.Children.Add(_optics);
        _optics.IsHitTestVisible=false;
        layers.Children.Add(_compact);layers.Children.Add(_expanded);
        BuildCompact();BuildExpanded();
        _tray=new Forms.NotifyIcon{Visible=true,Text="WECH Island",Icon=TrayIcon()};
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("Настройки",null,(_,_)=>Dispatcher.Invoke(OpenSettings));
        menu.Items.Add("Показать",null,(_,_)=>Dispatcher.Invoke(()=>{_manualVisible=true;Show();RefreshState();}));
        menu.Items.Add("Выход",null,(_,_)=>Dispatcher.Invoke(Exit));
        _tray.ContextMenuStrip=menu;_tray.DoubleClick+=(_,_)=>Dispatcher.Invoke(()=>{_manualVisible=true;Show();Expand();});
        _collapseTimer.Tick+=(_,_)=>{_collapseTimer.Stop();if(!IsMouseOver&&_settings==null&&!_dragging&&!_seekArea.IsDragging)Collapse();};
        _openTimer.Tick+=(_,_)=>{_openTimer.Stop();if(IsMouseOver&&_prefs.ExpandOnHover&&!_session.IsGameActive&&!_dragging&&!_pressed&&_settings==null)Expand();};MouseEnter+=(_,_)=>{_collapseTimer.Stop();if(_prefs.ExpandOnHover&&!_session.IsGameActive&&!_dragging&&_settings==null&&_currentMode!="expanded"){_openTimer.Stop();_openTimer.Start();}};
        MouseLeave+=(_,_)=>{_optics.Pointer=null;_openTimer.Stop();if(_currentMode=="expanded"){_collapseTimer.Stop();_collapseTimer.Start();}};
        PreviewMouseMove+=(_,e)=>{_optics.Pointer=e.GetPosition(_optics);if(e.LeftButton==MouseButtonState.Released&&!_dragging)_pressed=false;if(_pressed&&e.LeftButton==MouseButtonState.Pressed){var now=PointToScreen(e.GetPosition(this));if(!_dragging&&(now-_dragScreen).Length>5){_dragging=true;_openTimer.Stop();_collapseTimer.Stop();CaptureMouse();_optics.Reduced=true;UpdatePet();}if(_dragging){var dpi=VisualTreeHelper.GetDpi(this);Left=_dragStartLeft+(now.X-_dragScreen.X)/dpi.DpiScaleX;Top=_dragStartTop+(now.Y-_dragScreen.Y)/dpi.DpiScaleY;e.Handled=true;}}};
        
        PreviewMouseLeftButtonDown+=(_,e)=>{if(!Reduced())_optics.Ripple(e.GetPosition(_optics));if(_currentMode!="expanded"||_expandedHeader.IsMouseOver||(Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)&&!InteractiveAncestor(e.OriginalSource as DependencyObject)))StartDrag(this,e);};PreviewMouseLeftButtonUp+=(_,e)=>{if(_dragging){FinishDrag();e.Handled=true;return;}bool click=_pressed&&_currentMode!="expanded"&&(e.GetPosition(this)-_press).Length<5;_pressed=false;if(click&&_settings==null){_openTimer.Stop();Expand();}};LostMouseCapture+=(_,_)=>{if(_dragging)FinishDrag();};
        MouseRightButtonUp+=(_,e)=>{e.Handled=true;OpenSettings();};
        PreviewMouseWheel+=(_,e)=>{_session.AdjustVolume(e.Delta>0?3:-3);e.Handled=true;};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){Collapse();e.Handled=true;}};
        _render.Tick+=(_,_)=>RenderFrame();_clockTimer.Tick+=(_,_)=>UpdateSystemStatus();
        SizeChanged+=(_,_)=>{Place();ClipCapsule();};
        SourceInitialized+=(_,_)=>{_hwndSource=HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);_hwndSource?.AddHook(WindowHook);};IsVisibleChanged+=(_,_)=>{_session.SetVisible(IsVisible);_optics.Active=IsVisible;if(IsVisible){StartRender();UpdateSystemStatus();_clockTimer.Start();}else{_render.Stop();_clockTimer.Stop();_openTimer.Stop();_collapseTimer.Stop();}};
        Loaded+=(_,_)=>{_shown=true;SelectMonitor();ApplyPreferences();UpdateSystemStatus();_clockTimer.Start();RefreshState();};
        Closing+=(_,e)=>{if(!_closing){e.Cancel=true;Hide();}};
        Closed+=(_,_)=>{_render.Stop();_collapseTimer.Stop();_openTimer.Stop();_clockTimer.Stop();if(_hwndSource!=null)_hwndSource.RemoveHook(WindowHook);_session.Changed-=RefreshState;_session.Dispose();_optics.ContrastChanged-=ApplyContrast;_idlePet.Dispose();_expandedPet.Dispose();_optics.Dispose();_tray.Visible=false;_tray.Dispose();};
        ApplyPreferences();ApplyMode("idle",false);
    }
    IntPtr WindowHook(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled){if(msg==0x0021&&_currentMode!="expanded"){handled=true;return new IntPtr(3);}return IntPtr.Zero;} static FontFamily PreferredFont(){try{return new FontFamily(new Uri("pack://application:,,,/WECH.Island;component/"),"./Music/Fonts/#Manrope");}catch{return new FontFamily("Segoe UI");}}
    static System.Drawing.Icon TrayIcon(){try{return System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath??"")??System.Drawing.SystemIcons.Application;}catch{return System.Drawing.SystemIcons.Application;}}
    void BuildCompact()
    {
        _compact.Margin=new Thickness(5,3,6,3);_compact.Background=Brushes.Transparent;
        _compact.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        _compact.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        _compact.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        _miniCover.Width=24;_miniCover.Height=24;_miniCover.CornerRadius=new CornerRadius(7);_miniCover.Margin=new Thickness(0,0,5,0);_miniCover.ClipToBounds=true;_miniCover.Background=MusicVisual.Brush("#FFFFFF",.10);
        _miniArt.Stretch=Stretch.UniformToFill;_miniOld.Stretch=Stretch.UniformToFill;_miniOld.Opacity=0;_miniArtLayers.Children.Add(_miniOld);_miniArtLayers.Children.Add(_miniArt);_miniArtLayers.Children.Add(_miniPlaceholder);_miniCover.Child=_miniArtLayers;_miniCover.SizeChanged+=(_,_)=>RoundCover(_miniCover);
        _compact.Children.Add(_miniCover); _idlePet.Margin=new Thickness(0,0,4,0);_idleInfo.Children.Add(_idlePet);_idleBattery.Margin=new Thickness(4,0,0,0);_idleInfo.Children.Add(_idleClock);_idleInfo.Children.Add(_idleBattery);Grid.SetColumnSpan(_idleInfo,3);_compact.Children.Add(_idleInfo);
        _miniMeta.VerticalAlignment=VerticalAlignment.Center;_miniMeta.Children.Add(_miniTitle);_miniMeta.Children.Add(_miniArtist);Grid.SetColumn(_miniMeta,1);_compact.Children.Add(_miniMeta);
        _miniHistory.Margin=new Thickness(8,0,5,0);Grid.SetColumn(_miniHistory,1);_compact.Children.Add(_miniHistory);
    }
    void BuildExpanded()
    {
        _expanded.Margin=new Thickness(10,7,10,8);
        _expanded.RowDefinitions.Add(new RowDefinition{Height=new GridLength(49)});
        _expanded.RowDefinitions.Add(new RowDefinition{Height=new GridLength(31)});
        _expanded.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        var header=_expandedHeader;header.Background=Brushes.Transparent;header.ToolTip="Перетащите обложку или заголовок, чтобы переместить островок";ToolTipService.SetInitialShowDelay(header,1100);header.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(49)});header.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});header.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        _largeCover.Width=44;_largeCover.Height=44;_largeCover.CornerRadius=new CornerRadius(9);_largeCover.Background=MusicVisual.Brush("#FFFFFF",.085);_largeCover.HorizontalAlignment=HorizontalAlignment.Left;_largeCover.ClipToBounds=true;_largeArt.Stretch=Stretch.UniformToFill;_largeOld.Stretch=Stretch.UniformToFill;_largeOld.Opacity=0;_largeArtLayers.Children.Add(_largeOld);_largeArtLayers.Children.Add(_largeArt);_largeArtLayers.Children.Add(_largePlaceholder);_largeCover.Child=_largeArtLayers;_largeCover.SizeChanged+=(_,_)=>RoundCover(_largeCover);header.Children.Add(_largeCover);
        var meta=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(3,0,4,0)};
        meta.Children.Add(_title);meta.Children.Add(_artist);Grid.SetColumn(meta,1);header.Children.Add(meta);
        _history.Margin=new Thickness(3,0,0,0);Grid.SetColumn(_history,2);header.Children.Add(_history);_expanded.Children.Add(header);
        var controls=new Grid();controls.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});controls.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});controls.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        var prev=MusicVisual.Button("prev",30,28,"Предыдущий трек");prev.Click+=(_,_)=>_session.PreviousTrack();
        _play.Content=_playGlyph;_play.Click+=(_,_)=>{_session.TogglePlayback();Pulse(_play);};
        var next=MusicVisual.Button("next",30,28,"Следующий трек");next.Click+=(_,_)=>_session.NextTrack();row.Children.Add(prev);row.Children.Add(_play);row.Children.Add(next);
        Grid.SetColumn(row,1);controls.Children.Add(row);var clockRow=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};_expandedPet.Margin=new Thickness(0,0,5,0);clockRow.Children.Add(_expandedPet);clockRow.Children.Add(_systemClock);controls.Children.Add(clockRow);_volume.HorizontalAlignment=HorizontalAlignment.Right;Grid.SetColumn(_volume,2);controls.Children.Add(_volume);Grid.SetRow(controls,1);_expanded.Children.Add(controls);
        var bottom=new Grid();bottom.RowDefinitions.Add(new RowDefinition{Height=new GridLength(13)});bottom.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
        _seekArea.SeekRequested+=fraction=>{if(_session.CanSeek&&_session.Duration.TotalSeconds>0)_session.Seek(TimeSpan.FromTicks((long)(_session.Duration.Ticks*Math.Clamp(fraction,0,1))));if(!IsMouseOver){_collapseTimer.Stop();_collapseTimer.Start();}};
        _seekArea.LostMouseCapture+=(_,_)=>{if(!IsMouseOver){_collapseTimer.Stop();_collapseTimer.Start();}};
        _seekArea.ToolTip="Перемотка доступна, если её поддерживает текущий плеер";_seekArea.PreviewChanged+=UpdateSeekPreview;
        bottom.Children.Add(_seekArea);var times=new Grid();times.Children.Add(_elapsed);_length.HorizontalAlignment=HorizontalAlignment.Right;times.Children.Add(_length);Grid.SetRow(times,1);bottom.Children.Add(times);Grid.SetRow(bottom,2);_expanded.Children.Add(bottom);
    }
    static void RoundCover(Border b){if(b.ActualWidth>0&&b.ActualHeight>0)b.Clip=new RectangleGeometry(new Rect(0,0,b.ActualWidth,b.ActualHeight),b.CornerRadius.TopLeft,b.CornerRadius.TopLeft);}
    static bool InteractiveAncestor(DependencyObject? element)
    {
        while(element!=null){if(element is Button||element is MusicTimeline)return true;try{element=VisualTreeHelper.GetParent(element)??LogicalTreeHelper.GetParent(element);}catch{return false;}}return false;
    }
    void StartDrag(object sender,MouseButtonEventArgs e){_openTimer.Stop();_press=e.GetPosition(this);_dragScreen=PointToScreen(_press);_dragStartLeft=Left;_dragStartTop=Top;_pressed=true;}
    void FinishDrag(){_pressed=false;_dragging=false;if(IsMouseCaptured)ReleaseMouseCapture();SavePosition();_optics.Reduced=Reduced();UpdatePet();if(!IsMouseOver&&_currentMode=="expanded"){_collapseTimer.Stop();_collapseTimer.Start();}}
    void MoveBy(double dx,double dy){if(double.IsFinite(dx)&&double.IsFinite(dy)){Left+=dx;Top+=dy;}}
    void SavePosition()
    {
        var screen=Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle);var all=Forms.Screen.AllScreens;_prefs.Monitor=Math.Max(0,Array.FindIndex(all,x=>x.DeviceName==screen.DeviceName));MonitorRect(screen);
        _anchorX=Left+Width/2;_anchorY=Top;_prefs.CustomPosition=true;_prefs.XRatio=Math.Clamp((_anchorX-_monitor.Left)/Math.Max(1,_monitor.Width),0,1);_prefs.YRatio=Math.Clamp((_anchorY-_monitor.Top)/Math.Max(1,_monitor.Height),0,1);Place();_prefs.Save();
    }
    void ResetPosition(){_prefs.CustomPosition=false;_prefs.XRatio=.5;_prefs.YRatio=.008;SelectMonitor();_prefs.Save();}
    void MonitorRect(Forms.Screen screen){var dpi=VisualTreeHelper.GetDpi(this);var r=screen.WorkingArea;_monitor=new Rect(r.X/dpi.DpiScaleX,r.Y/dpi.DpiScaleY,r.Width/dpi.DpiScaleX,r.Height/dpi.DpiScaleY);}
    void SelectMonitor(){var all=Forms.Screen.AllScreens;if(all.Length==0)return;MonitorRect(all[Math.Clamp(_prefs.Monitor,0,all.Length-1)]);_anchorX=_monitor.Left+_monitor.Width*(_prefs.CustomPosition?_prefs.XRatio:.5);_anchorY=_monitor.Top+(_prefs.CustomPosition?_monitor.Height*_prefs.YRatio:5);Place();}
    void Place(){if(_positioning||_dragging||_monitor.Width<=0)return;_positioning=true;try{Left=Math.Clamp(_anchorX-Width/2,_monitor.Left,Math.Max(_monitor.Left,_monitor.Right-Width));Top=Math.Clamp(_anchorY,_monitor.Top,Math.Max(_monitor.Top,_monitor.Bottom-Height));}finally{_positioning=false;}}
    void ClipCapsule(){if(_shell.Child is Grid g&&g.ActualWidth>0&&g.ActualHeight>0){double r=_currentMode=="expanded"?21:g.ActualHeight/2;_shell.CornerRadius=new CornerRadius(r);g.Clip=new RectangleGeometry(new Rect(0,0,g.ActualWidth,g.ActualHeight),r,r);}}
    void Expand(){if(_closing||!IsVisible||_settings!=null||_dragging)return;_openTimer.Stop();ApplyMode("expanded",true);}
    void Collapse(){if(_closing)return;ApplyMode(_session.HasSession?"playing":"idle",true);}
    void ApplyMode(string mode,bool animate)
    {
        if(mode!="idle"&&mode!="playing"&&mode!="expanded")mode="idle";
        bool changed=mode!=_currentMode;double ow=Width,oh=Height;_currentMode=mode;
        _compact.Visibility=mode=="expanded"?Visibility.Collapsed:Visibility.Visible;_expanded.Visibility=mode=="expanded"?Visibility.Visible:Visibility.Collapsed;
        bool compactPlaying=mode=="playing";UpdatePet();_idleInfo.Visibility=mode=="idle"?Visibility.Visible:Visibility.Collapsed;_miniCover.Visibility=compactPlaying?Visibility.Visible:Visibility.Collapsed;_miniMeta.Visibility=Visibility.Collapsed;_miniArtist.Visibility=compactPlaying?Visibility.Visible:Visibility.Collapsed;_miniHistory.Visibility=compactPlaying?Visibility.Visible:Visibility.Collapsed;
        _miniTitle.HorizontalAlignment=compactPlaying?HorizontalAlignment.Left:HorizontalAlignment.Center;
        if(mode=="idle"){_miniTitle.Text="";UpdateSystemStatus();}else _miniTitle.Text=string.IsNullOrWhiteSpace(_session.Title)?"Музыка":_session.Title;
        Width=(mode=="expanded"?290:compactPlaying?150:80)*_prefs.SizeScale;Height=(mode=="expanded"?128:compactPlaying?32:24)*_prefs.SizeScale;
        SizeToContent=SizeToContent.Manual;_root.RenderTransform=Transform.Identity;
        if(IsLoaded){InvalidateMeasure();UpdateLayout();Place();ClipCapsule();ApplyContrast();}
        if(changed&&animate&&!Reduced()&&IsLoaded){var scale=new ScaleTransform();_root.RenderTransformOrigin=new Point(.5,0);_root.RenderTransform=scale;var ease=new BackEase{Amplitude=.15,EasingMode=EasingMode.EaseOut};var d=TimeSpan.FromMilliseconds((mode=="expanded"?320:260)/_prefs.MotionSpeed);scale.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(Math.Clamp(ow/Width,.52,1.12),1,d){EasingFunction=ease,FillBehavior=FillBehavior.Stop});scale.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(Math.Clamp(oh/Height,.42,1.14),1,d){EasingFunction=ease,FillBehavior=FillBehavior.Stop});}
        StartRender();
    }
    void UpdatePet(){_idlePet.Visibility=_prefs.ShowHippo&&_currentMode=="idle"?Visibility.Visible:Visibility.Collapsed;_expandedPet.Visibility=_prefs.ShowHippo&&_currentMode=="expanded"?Visibility.Visible:Visibility.Collapsed;_idlePet.Paused=Reduced()||_dragging;_expandedPet.Paused=Reduced()||_dragging;} void UpdateSystemStatus()
    {
        string clock=DateTime.Now.ToString("HH:mm");_idleClock.Text=clock;_systemClock.Text=clock;_systemClock.ToolTip=DateTime.Now.ToString("dd MMMM yyyy");
        try{var power=Forms.SystemInformation.PowerStatus;var status=power.BatteryChargeStatus;float level=power.BatteryLifePercent;
            bool known=status!=Forms.BatteryChargeStatus.Unknown&&(status&Forms.BatteryChargeStatus.NoSystemBattery)==0&&float.IsFinite(level)&&level>=0&&level<=1;
            _idleBattery.Visibility=known?Visibility.Visible:Visibility.Collapsed;_idleBattery.Text=known?$"{Math.Round(level*100):0}%":"";_idleBattery.ToolTip=known?"Заряд батареи Windows":null;
        }catch{_idleBattery.Visibility=Visibility.Collapsed;_idleBattery.Text="";}
    }
    bool Reduced()=>_prefs.ReduceMotion||_session.IsGameActive;
    void StartRender(){if(!IsVisible){_render.Stop();return;}if(_currentMode=="idle"&&!_session.IsPlaying){_render.Stop();return;}_render.Interval=TimeSpan.FromMilliseconds(!_session.IsPlaying?250:Reduced()?125:33);_render.Start();}
    void RefreshState()
    {
        if(_closing)return;
        bool hide=(_prefs.HideIdle&&!_session.HasSession&&!_manualVisible)||(_prefs.HideInGame&&_session.IsGameActive);
        if(hide){if(IsVisible)Hide();return;}if(!IsVisible&&_shown){Show();_session.SetVisible(true);}
        if(_session.HasSession)_manualVisible=false;
        if(_currentMode!="expanded"){string desired=_session.HasSession?"playing":"idle";if(desired!=_currentMode)ApplyMode(desired,true);}
        string title=string.IsNullOrWhiteSpace(_session.Title)?"Нет музыки":_session.Title;
        _title.Text=title;_artist.Text=_session.Artist??"";_miniArtist.Text=_session.Artist??"";if(_currentMode=="playing")_miniTitle.Text=title;
        _volume.Text=_session.VolumePercent is int v?$"{v}%":"";_volume.ToolTip=_session.VolumePercent is int level?$"Системная громкость {level}% · колесо мыши"+(string.IsNullOrWhiteSpace(_session.Source)?"":$" · {_session.Source}"):"Системная громкость недоступна";
        if(_playingIcon!=_session.IsPlaying){_playingIcon=_session.IsPlaying;_playGlyph.SetPlaying(_playingIcon,!Reduced(),_prefs.MotionSpeed);if(!Reduced())Pulse(_play);}
        if(!ReferenceEquals(_lastArtwork,_session.Artwork)){_lastArtwork=_session.Artwork;UpdateArtwork(_lastArtwork);}
        if(_lastTitle!=title||_lastArtist!=_session.Artist){_lastTitle=title;_lastArtist=_session.Artist??"";if(!Reduced()&&_currentMode!="idle"){AnimateText(_title);AnimateText(_artist);}}
        _optics.Active=IsVisible;_optics.Reduced=Reduced()||_dragging;UpdatePet();ApplyContrast();StartRender();RenderFrame();
    }
    static Color AlbumColor(BitmapSource bitmap)
    {
        try{var resized=new TransformedBitmap(bitmap,new ScaleTransform(1.0/Math.Max(1,bitmap.PixelWidth)*12,1.0/Math.Max(1,bitmap.PixelHeight)*12));var f=new FormatConvertedBitmap(resized,PixelFormats.Bgra32,null,0);int stride=f.PixelWidth*4;var bytes=new byte[stride*f.PixelHeight];f.CopyPixels(bytes,stride,0);double r=0,g=0,b=0,w=0;for(int i=0;i+3<bytes.Length;i+=4){int lo=Math.Min(bytes[i],Math.Min(bytes[i+1],bytes[i+2]));int hi=Math.Max(bytes[i],Math.Max(bytes[i+1],bytes[i+2]));double q=(.2+(hi-lo)/255.0)*(bytes[i+3]/255.0);r+=bytes[i+2]*q;g+=bytes[i+1]*q;b+=bytes[i]*q;w+=q;}if(w>0)return Color.FromRgb((byte)Math.Clamp(r/w*.65+89,0,255),(byte)Math.Clamp(g/w*.65+89,0,255),(byte)Math.Clamp(b/w*.65+89,0,255));}catch{}return Colors.White;
    }
    void UpdateArtwork(BitmapSource? bitmap)
    {
        bool changed=!ReferenceEquals(_miniArt.Source,bitmap);
        if(changed)
        {
            int generation=++_artTransition;
            _miniOld.Source=_miniArt.Source;_largeOld.Source=_largeArt.Source;_miniArt.Source=bitmap;_largeArt.Source=bitmap;
            _miniPlaceholder.Visibility=bitmap==null?Visibility.Visible:Visibility.Collapsed;_largePlaceholder.Visibility=bitmap==null?Visibility.Visible:Visibility.Collapsed;
            foreach(var old in new[]{_miniOld,_largeOld}){old.BeginAnimation(OpacityProperty,null);old.Opacity=0;if(old.Source!=null&&!Reduced()){
                var fade=new DoubleAnimation(1,0,TimeSpan.FromMilliseconds(350/_prefs.MotionSpeed)){FillBehavior=FillBehavior.Stop};fade.Completed+=(_,_)=>{if(generation==_artTransition)old.Source=null;};old.BeginAnimation(OpacityProperty,fade);
            }else old.Source=null;}
            foreach(var art in new[]{_miniArt,_largeArt}){art.BeginAnimation(OpacityProperty,null);art.Opacity=1;if(bitmap!=null&&!Reduced())art.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(350/_prefs.MotionSpeed)){FillBehavior=FillBehavior.Stop});}
        }
        _accent=bitmap!=null&&_prefs.AlbumAccent?AlbumColor(bitmap):MusicVisual.ColorOf(_prefs.Accent);_optics.UpdateAccent(_accent);ApplyContrast();
    }
    void AnimateText(TextBlock text)
    {
        if(Reduced())return;
        var duration=TimeSpan.FromMilliseconds(180/_prefs.MotionSpeed);
        text.BeginAnimation(OpacityProperty,new DoubleAnimation(.2,1,duration){FillBehavior=FillBehavior.Stop});
        var blur=new BlurEffect{Radius=0,KernelType=KernelType.Gaussian};text.Effect=blur;var a=new DoubleAnimation(3.2,0,duration){FillBehavior=FillBehavior.Stop};
        a.Completed+=(_,_)=>{if(ReferenceEquals(text.Effect,blur)){text.Effect=null;ApplyContrast();}};blur.BeginAnimation(BlurEffect.RadiusProperty,a);
    }
    bool DarkInkAt(FrameworkElement element)
    {
        if(!_optics.BackdropAvailable)return false;
        try{var mid=element.TranslatePoint(new Point(element.ActualWidth/2,element.ActualHeight/2),_optics);double value=_optics.LuminanceAt(mid);if(element is TextBlock&&element.ActualWidth>30){var left=element.TranslatePoint(new Point(Math.Min(8,element.ActualWidth/4),element.ActualHeight/2),_optics);var right=element.TranslatePoint(new Point(Math.Max(0,element.ActualWidth-8),element.ActualHeight/2),_optics);value=.5*value+.25*_optics.LuminanceAt(left)+.25*_optics.LuminanceAt(right);}return value>.54;}catch{return _optics.BackgroundLuminance>.54;}
    }
    static Color Ink(bool dark)=>dark?Color.FromRgb(14,18,25):Color.FromRgb(250,251,255);
    void ApplyContrast()
    {
        
        foreach(var t in new[]{_miniTitle,_title,_miniArtist,_artist,_elapsed,_length,_volume,_idleClock,_idleBattery,_systemClock})
        {
            if(!t.IsVisible)continue;bool dark=DarkInkAt(t);Color c=Ink(dark);
            bool primary=t==_miniTitle||t==_title||t==_idleClock||t==_systemClock;double alpha=primary?1:.92;if(t.Foreground is not SolidColorBrush existing||existing.Color!=c||Math.Abs(existing.Opacity-alpha)>.01)t.Foreground=new SolidColorBrush(c){Opacity=alpha};
            Color opposite=dark?Colors.White:Colors.Black;if(t.Effect is not BlurEffect&&(t.Effect is not DropShadowEffect shadow||shadow.Color!=opposite))t.Effect=new DropShadowEffect{Color=opposite,Opacity=dark ? .55 : .75,BlurRadius=2,ShadowDepth=0};
        }
        Color AccentAt(FrameworkElement e)=>DarkInkAt(e)?Color.FromRgb((byte)(_accent.R*.28),(byte)(_accent.G*.28),(byte)(_accent.B*.28)):_accent;
        _miniHistory.Accent=AccentAt(_miniHistory);_history.Accent=AccentAt(_history);_seekArea.Accent=AccentAt(_seekArea);
        _seekArea.TrackInk=Ink(DarkInkAt(_seekArea));
        void Recolor(DependencyObject target){if(target is System.Windows.Shapes.Path p){Color c=Ink(DarkInkAt(p));p.Stroke=new SolidColorBrush(c);if(p.Fill!=null)p.Fill=new SolidColorBrush(c);}foreach(var item in LogicalTreeHelper.GetChildren(target))if(item is DependencyObject node)Recolor(node);}
        Recolor(_compact);Recolor(_expanded);_playGlyph.Ink=Ink(DarkInkAt(_playGlyph));
    }
    void RenderFrame()
    {
        if(!IsVisible)return;var bands=_session.Bands;bool spectrum=_session.IsPlaying&&_session.SpectrumAvailable;float peak=spectrum&&bands.Length>0?(float)Math.Clamp(bands[0],0,1):0;_miniHistory.SetBands(bands,spectrum,Reduced());_history.SetBands(bands,spectrum,Reduced());if(Math.Abs(peak-_lastOpticalPeak)>.008){_lastOpticalPeak=peak;_optics.Peak=peak;}_optics.Reduced=Reduced()||_dragging;
        var dur=_session.Duration;var pos=_session.Position;double fraction=dur.TotalSeconds>0?Math.Clamp(pos.TotalSeconds/dur.TotalSeconds,0,1):0;
        bool known=dur.TotalSeconds>0;_seekArea.SetProgress(fraction,known,_session.CanSeek,Reduced());UpdateTimeLabels();
    }
    void UpdateSeekPreview(){var duration=_session.Duration;if(_seekArea.PreviewFraction is double f&&duration.TotalSeconds>0&&_session.CanSeek){_seekArea.ToolTip="Перемотка: "+ClockText(TimeSpan.FromTicks((long)(duration.Ticks*f)));}else _seekArea.ToolTip=_session.CanSeek&&duration.TotalSeconds>0?"Нажмите или перетащите для перемотки":duration.TotalSeconds>0?"Текущий плеер не поддерживает перемотку":"Длительность недоступна";UpdateTimeLabels();}
    void UpdateTimeLabels(){var duration=_session.Duration;bool known=duration.TotalSeconds>0;_length.Text=known?ClockText(duration):"—";if(known&&_seekArea.IsDragging&&_seekArea.PreviewFraction is double f)_elapsed.Text="~"+ClockText(TimeSpan.FromTicks((long)(duration.Ticks*f)));else _elapsed.Text=known?ClockText(_session.Position):"—";}
    static string ClockText(TimeSpan t)=>t.TotalSeconds<0?"0:00":$"{(int)t.TotalMinutes}:{t.Seconds:00}";
    void Pulse(FrameworkElement element){if(Reduced())return;var scale=new ScaleTransform();element.RenderTransformOrigin=new Point(.5,.5);element.RenderTransform=scale;var a=new DoubleAnimation(.88,1,TimeSpan.FromMilliseconds(120/_prefs.MotionSpeed)){EasingFunction=new BackEase{Amplitude=.12,EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop};scale.BeginAnimation(ScaleTransform.ScaleXProperty,a);scale.BeginAnimation(ScaleTransform.ScaleYProperty,a.Clone());}
    void ApplyPreferences(){_shell.Background=Brushes.Transparent;_shell.BorderBrush=MusicVisual.Brush("#FFFFFF",.28);_optics.GlassOpacity=_prefs.Opacity;_optics.RefractionStrength=_prefs.Refraction;_optics.BackgroundPath="";_optics.Reduced=Reduced();_optics.Active=IsVisible;_optics.UpdateAccent(_accent);UpdateArtwork(_lastArtwork);UpdatePet();_prefs.Save();}
    void OpenSettings()
    {
        if(_settings!=null){_settings.Activate();return;}_collapseTimer.Stop();_openTimer.Stop();
        var panel=new StackPanel{Margin=new Thickness(13,10,13,12)};
        var h=MusicVisual.Text("Настройки",20,FontWeights.Medium);panel.Children.Add(h);
        void Toggle(string title,bool value,Action<bool> set){var c=new CheckBox{Content=title,IsChecked=value,FocusVisualStyle=null,Foreground=MusicVisual.Brush("#E9EDF5"),Margin=new Thickness(0,4,0,4)};c.Checked+=(_,_)=>{set(true);ApplyPreferences();};c.Unchecked+=(_,_)=>{set(false);ApplyPreferences();};panel.Children.Add(c);}
        void Slider(string title,double value,double min,double max,Action<double> set){var r=new Grid{Margin=new Thickness(0,3,0,3)};r.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(118)});r.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});r.Children.Add(MusicVisual.Text(title,10));var s=new Slider{Minimum=min,Maximum=max,Value=value,FocusVisualStyle=null,Height=22,VerticalAlignment=VerticalAlignment.Center};s.ValueChanged+=(_,e)=>{set(e.NewValue);ApplyPreferences();};Grid.SetColumn(s,1);r.Children.Add(s);panel.Children.Add(r);}
        Toggle("Питомец-бегемот",_prefs.ShowHippo,v=>_prefs.ShowHippo=v);Toggle("Открывать только нажатием",!_prefs.ExpandOnHover,v=>_prefs.ExpandOnHover=!v);Toggle("Автозапуск Windows",StartupEnabled(),SetStartup);Toggle("Скрывать без медиасессии",_prefs.HideIdle,v=>_prefs.HideIdle=v);Toggle("Скрывать во время игры",_prefs.HideInGame,v=>_prefs.HideInGame=v);Toggle("Экономить ресурсы / меньше движения",_prefs.ReduceMotion,v=>_prefs.ReduceMotion=v);
        Slider("Размер капсулы",_prefs.SizeScale,.85,1.25,v=>{_prefs.SizeScale=v;ApplyMode(_currentMode,false);});Slider("Прозрачность стекла",_prefs.Opacity,.45,1,v=>_prefs.Opacity=v);Slider("Сила оптического эффекта",_prefs.Refraction,0,1,v=>_prefs.Refraction=v);Slider("Скорость переходов",_prefs.MotionSpeed,.5,2,v=>_prefs.MotionSpeed=v);
        
        var actions=new Grid{Margin=new Thickness(0,6,0,0)};actions.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});actions.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});var reset=MusicVisual.Button("play",double.NaN,30,"Вернуть по центру");reset.Content="Вернуть по центру";reset.Margin=new Thickness(0,0,4,0);reset.Click+=(_,_)=>ResetPosition();actions.Children.Add(reset);var close=MusicVisual.Button("play",double.NaN,30,"Готово");close.Content="Готово";close.Background=MusicVisual.Brush("#FFFFFF",.13);close.Click+=(_,_)=>_settings?.Close();Grid.SetColumn(close,1);actions.Children.Add(close);panel.Children.Add(actions);
        _settings=new Window{Title="WECH Island · Настройки",Width=280,Height=392,ResizeMode=ResizeMode.NoResize,WindowStyle=WindowStyle.None,AllowsTransparency=true,WindowStartupLocation=WindowStartupLocation.CenterScreen,ShowInTaskbar=false,Topmost=true,Background=Brushes.Transparent,FontFamily=FontFamily,Content=new Border{CornerRadius=new CornerRadius(15),Background=MusicVisual.Brush("#222733",.96),BorderBrush=MusicVisual.Brush("#FFFFFF",.25),BorderThickness=new Thickness(1),Child=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden}}};
        _settings.Closed+=(_,_)=>{_settings=null;_manualVisible=false;RefreshState();if(!IsMouseOver)Collapse();};_settings.Show();
    }
    static bool StartupEnabled(){try{using var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");return k?.GetValue("WECH Island") is string value&&value=="\""+Environment.ProcessPath+"\"";}catch{return false;}} static void SetStartup(bool enabled){try{using var k=Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");if(enabled){k.SetValue("WECH Island","\""+Environment.ProcessPath+"\"");}else k.DeleteValue("WECH Island",false);}catch{MessageBox.Show("Не удалось изменить автозапуск.", "WECH Island");}} void Exit(){_closing=true;_settings?.Close();Close();Application.Current.Shutdown();}
}












