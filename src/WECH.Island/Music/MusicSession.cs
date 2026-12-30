using System;
using System.IO;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;
using WechIsland.Core;

namespace WechIsland.Music;

/// <summary>Read-only system media metadata, explicit playback controls and transient amplitude.</summary>
public sealed class MusicSession : IDisposable
{
    private readonly Dispatcher ui=Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer fallback,meterTimer;
    private readonly CancellationTokenSource lifetime=new();
    private readonly PeakMeter meter=new();
    private readonly LoopbackSpectrum spectrum=new();
    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private GlobalSystemMediaTransportControlsSession? session;
    private bool disposed,busy,refreshAgain,visible,actionBusy;
    private int queued,tick;
    private DateTime retryAfter;
    private TimeSpan positionBase,duration;
    private long positionStamp=Stopwatch.GetTimestamp();
    private double rate=1;
    public event Action? Changed;
    public string Title {get;private set;}="";
    public string Artist {get;private set;}="";
    public string Source {get;private set;}="";
    public bool IsPlaying {get;private set;}
    public bool CanSeek {get;private set;}
    public bool HasSession => session!=null;
    public bool IsGameActive {get;private set;}
    public float Peak {get;private set;}
    public double[] Bands=>spectrum.Bands;
    public bool SpectrumAvailable=>spectrum.Available;
    public int? VolumePercent {get;private set;}
    public BitmapSource? Artwork {get;private set;}
    public TimeSpan Duration=>duration;
    public TimeSpan Position
    {
        get {
            var value=positionBase;
            if(IsPlaying) value+=TimeSpan.FromSeconds(Math.Clamp(Stopwatch.GetElapsedTime(positionStamp).TotalSeconds*rate,0,10));
            if(value<TimeSpan.Zero)return TimeSpan.Zero;
            if(duration>TimeSpan.Zero&&value>duration)return duration;
            return value;
        }
    }
    public MusicSession()
    {
        fallback=new DispatcherTimer(DispatcherPriority.Background,ui){Interval=TimeSpan.FromSeconds(1)};
        fallback.Tick+=FallbackTick;fallback.Start();
        meterTimer=new DispatcherTimer(DispatcherPriority.Background,ui){Interval=TimeSpan.FromMilliseconds(40)};
        meterTimer.Tick+=Sample;
        Refresh();
    }
    public void SetVisible(bool value)
    {
        if(disposed||visible==value)return;
        visible=value;SyncMeter();
    }
    public void Refresh()=>QueueRefresh();
    public void TogglePlayback()=>_ = Command("toggle");
    public void PreviousTrack()=>_ = Command("prev");
    public void NextTrack()=>_ = Command("next");
    public void Seek(TimeSpan position)=>_ = Command("seek",position);
    public void AdjustVolume(int deltaPercent)
    {
        if(disposed)return;
        if(AudioNative.ChangeVolume(Math.Clamp(deltaPercent,-100,100)/100f)) RefreshVolume();
    }
    private void FallbackTick(object? sender,EventArgs e)
    {
        if(disposed)return;
        tick++;
        bool game=ForegroundGame();
        if(game!=IsGameActive){IsGameActive=game;SyncMeter();Emit();}
        if(tick%2==0){RefreshVolume();QueueRefresh();}
    }
    private void RefreshVolume()
    {
        int? value=AudioNative.TryVolume(out float v,out _)?(int)Math.Round(Math.Clamp(v,0,1)*100):null;
        if(VolumePercent!=value){VolumePercent=value;Emit();}
    }
    private void QueueRefresh()
    {
        if(disposed || Interlocked.Exchange(ref queued,1)!=0)return;
        try{ui.BeginInvoke(DispatcherPriority.Background,new Action(()=>{Interlocked.Exchange(ref queued,0);if(!disposed)_=RefreshAsync();}));}catch{Interlocked.Exchange(ref queued,0);}
    }
    private void CurrentChanged(GlobalSystemMediaTransportControlsSessionManager sender,CurrentSessionChangedEventArgs args)=>QueueRefresh();
    private void MediaChanged(GlobalSystemMediaTransportControlsSession sender,MediaPropertiesChangedEventArgs args)=>QueueRefresh();
    private void StateChanged(GlobalSystemMediaTransportControlsSession sender,PlaybackInfoChangedEventArgs args)=>QueueRefresh();
    private void TimelineChanged(GlobalSystemMediaTransportControlsSession sender,TimelinePropertiesChangedEventArgs args)=>QueueRefresh();
    private void SetSession(GlobalSystemMediaTransportControlsSession? next)
    {
        if(ReferenceEquals(session,next))return;
        if(session!=null)
        {
            try{session.MediaPropertiesChanged-=MediaChanged;session.PlaybackInfoChanged-=StateChanged;session.TimelinePropertiesChanged-=TimelineChanged;}catch{}
        }
        session=next;Artwork=null;
        Title=Artist=Source="";positionBase=duration=TimeSpan.Zero;IsPlaying=CanSeek=false;
        if(next!=null)
        {
            next.MediaPropertiesChanged+=MediaChanged;next.PlaybackInfoChanged+=StateChanged;next.TimelinePropertiesChanged+=TimelineChanged;
        }
    }
    private async Task RefreshAsync()
    {
        if(disposed)return;
        if(busy){refreshAgain=true;return;}
        if(manager==null&&DateTime.UtcNow<retryAfter)return;
        busy=true;
        try
        {
            if(manager==null)
            {
                var acquired=await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(lifetime.Token);
                if(disposed)return;
                manager=acquired;manager.CurrentSessionChanged+=CurrentChanged;
            }
            var next=manager.GetCurrentSession();
            SetSession(next);
            if(next==null){SyncMeter();Emit();return;}
            var playback=next.GetPlaybackInfo();
            var timeline=next.GetTimelineProperties();
            IsPlaying=playback.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            CanSeek=playback.Controls.IsPlaybackPositionEnabled;
            rate=playback.PlaybackRate is double r && double.IsFinite(r) && r>0?r:1;
            duration=timeline.EndTime-timeline.StartTime;
            if(duration<TimeSpan.Zero)duration=TimeSpan.Zero;
            positionBase=timeline.Position-timeline.StartTime;
            if(IsPlaying&&timeline.LastUpdatedTime.Year>2000)positionBase+=TimeSpan.FromSeconds(Math.Clamp((DateTimeOffset.UtcNow-timeline.LastUpdatedTime).TotalSeconds*rate,0,duration>TimeSpan.Zero?duration.TotalSeconds:86400));
            positionStamp=Stopwatch.GetTimestamp();
            SyncMeter();
            var props=await next.TryGetMediaPropertiesAsync().AsTask(lifetime.Token);
            if(disposed||!ReferenceEquals(next,session))return;
            var title=props.Title??"";var artist=props.Artist??"";var source=next.SourceAppUserModelId??"";
            bool updateCover=Title!=title||Artist!=artist||Source!=source;
            Title=title;Artist=artist;Source=source;
            if(updateCover){Artwork=null;Emit(); Artwork=await ReadArtwork(props.Thumbnail);}
            if(!disposed)Emit();
        }
        catch(OperationCanceledException){}
        catch
        {
            if(!disposed){DetachManager();retryAfter=DateTime.UtcNow.AddSeconds(6);SyncMeter();Emit();}
        }
        finally{busy=false;if(refreshAgain&&!disposed){refreshAgain=false;QueueRefresh();}}
    }
    private async Task<BitmapSource?> ReadArtwork(IRandomAccessStreamReference? reference)
    {
        if(reference==null)return null;
        try{
            using var stream=await reference.OpenReadAsync().AsTask(lifetime.Token);
            if(stream.Size==0||stream.Size>5_000_000)return null;
            using var reader=new DataReader(stream.GetInputStreamAt(0));
            uint count=await reader.LoadAsync((uint)stream.Size).AsTask(lifetime.Token);
            if(count==0||disposed)return null;
            var bytes=new byte[count];reader.ReadBytes(bytes);
            using var mem=new MemoryStream(bytes);
            var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=256;image.StreamSource=mem;image.EndInit();image.Freeze();return image;
        }catch{return null;}
    }
    private async Task Command(string kind,TimeSpan position=default)
    {
        if(disposed||actionBusy)return;
        var current=session;if(current==null){Refresh();return;}
        actionBusy=true;
        try{
            switch(kind)
            {
                case "toggle":await current.TryTogglePlayPauseAsync().AsTask(lifetime.Token);break;
                case "prev":await current.TrySkipPreviousAsync().AsTask(lifetime.Token);break;
                case "next":await current.TrySkipNextAsync().AsTask(lifetime.Token);break;
                case "seek":
                    if(!CanSeek||duration<=TimeSpan.Zero)break;
                    var bounded=Math.Clamp(position.Ticks,0,duration.Ticks);
                    bool ok=await current.TryChangePlaybackPositionAsync(bounded+current.GetTimelineProperties().StartTime.Ticks).AsTask(lifetime.Token);
                    if(ok){positionBase=TimeSpan.FromTicks(bounded);positionStamp=Stopwatch.GetTimestamp();Emit();}
                    break;
            }
        }catch{}finally{actionBusy=false;Refresh();}
    }
    private void SyncMeter()
    {
        if(disposed||!visible||!IsPlaying||IsGameActive){meterTimer.Stop();meter.Reset();spectrum.Stop();Peak=0;}
        else {if(!meterTimer.IsEnabled)meterTimer.Start();spectrum.Start();}
    }
    private void Sample(object? sender,EventArgs e)
    {
        if(!visible||!IsPlaying||disposed||IsGameActive){SyncMeter();return;}
        Peak=meter.Read();
    }
    private void Emit(){if(!disposed)try{Changed?.Invoke();}catch{}}
    private void DetachManager()
    {
        SetSession(null);
        if(manager!=null){try{manager.CurrentSessionChanged-=CurrentChanged;}catch{}}
        manager=null;
    }
    public void Dispose()
    {
        if(disposed)return;
        disposed=true;fallback.Stop();fallback.Tick-=FallbackTick;meterTimer.Stop();meterTimer.Tick-=Sample;
        lifetime.Cancel();DetachManager();meter.Dispose();spectrum.Dispose();lifetime.Dispose();Changed=null;
    }
    private static bool ForegroundGame()
    {
        try{
            var hwnd=GetForegroundWindow();if(hwnd==IntPtr.Zero)return false;
            GetWindowThreadProcessId(hwnd,out uint pid);using var p=Process.GetProcessById((int)pid);
            string n=p.ProcessName;
            return n.StartsWith("FortniteClient-Win64-Shipping",StringComparison.OrdinalIgnoreCase)||
                n.Equals("cs2",StringComparison.OrdinalIgnoreCase)||n.Equals("VALORANT-Win64-Shipping",StringComparison.OrdinalIgnoreCase)||
                n.Equals("GTA5",StringComparison.OrdinalIgnoreCase)||n.Equals("r5apex",StringComparison.OrdinalIgnoreCase)||
                n.Equals("RobloxPlayerBeta",StringComparison.OrdinalIgnoreCase)||n.Equals("Minecraft.Windows",StringComparison.OrdinalIgnoreCase)||
                n.Equals("RocketLeague",StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
    [DllImport("user32.dll")]private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]private static extern uint GetWindowThreadProcessId(IntPtr hwnd,out uint pid);

    // One WASAPI output-meter COM object is reused while visible music plays.
    private sealed class PeakMeter:IDisposable
    {
        private object? obj;
        private IAudioMeterInformation? info;
        private long nextRefresh;
        public float Read()
        {
            long now=Stopwatch.GetTimestamp();
            if(now>=nextRefresh){Reset();Open();nextRefresh=now+Stopwatch.Frequency*5;}
            if(info==null)return 0;
            try{info.GetPeakValue(out float peak);return Math.Clamp(peak,0,1);}catch{Reset();nextRefresh=now+Stopwatch.Frequency;return 0;}
        }
        private void Open()
        {
            IMMDeviceEnumerator? en=null;IMMDevice? dev=null;
            try{
                en=(IMMDeviceEnumerator)new MMDeviceEnumerator();
                en.GetDefaultAudioEndpoint(0,1,out dev);
                Guid id=typeof(IAudioMeterInformation).GUID;
                dev.Activate(ref id,23,IntPtr.Zero,out obj);info=(IAudioMeterInformation)obj;
            }catch{Reset();}
            finally{Release(dev);Release(en);}
        }
        public void Reset(){info=null;Release(obj);obj=null;nextRefresh=0;}
        public void Dispose()=>Reset();
        private static void Release(object? o){if(o!=null&&Marshal.IsComObject(o))try{Marshal.ReleaseComObject(o);}catch{}}
        [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]private class MMDeviceEnumerator{}
        [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        private interface IMMDeviceEnumerator {
            void EnumAudioEndpoints(int flow,uint mask,out IntPtr coll);
            void GetDefaultAudioEndpoint(int flow,int role,out IMMDevice device);
        }
        [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        private interface IMMDevice {void Activate(ref Guid iid,uint clsctx,IntPtr act,[MarshalAs(UnmanagedType.IUnknown)]out object result);}
        [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
        private interface IAudioMeterInformation {void GetPeakValue(out float peak);}
    }
}


