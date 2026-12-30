using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WechIsland.Core;

internal static class AudioNative
{
    internal sealed record EndpointInfo(string Id,string Name,bool Headphones,float Volume,bool Muted);
    internal static EndpointInfo? OutputInfo()
    {
        IMMDeviceEnumerator? en=null;IMMDevice? dev=null;object? obj=null;IntPtr ptr=IntPtr.Zero;IPropertyStore? store=null;
        try {
            en=(IMMDeviceEnumerator)new MMDeviceEnumerator();
            en.GetDefaultAudioEndpoint(0,1,out dev);dev.GetId(out string id);
            string name="Выходное устройство";bool headphones=false;
            try {
                dev.OpenPropertyStore(0,out ptr);
                store=(IPropertyStore)Marshal.GetObjectForIUnknown(ptr);
                var key=new PropertyKey{Fmtid=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),Pid=14};
                if(store.GetValue(ref key,out var v)>=0){try{if(v.Type==31&&v.Ptr!=IntPtr.Zero)name=Marshal.PtrToStringUni(v.Ptr)??name;}finally{PropVariantClear(ref v);}}
                key=new PropertyKey{Fmtid=new Guid("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E"),Pid=0};
                if(store.GetValue(ref key,out v)>=0){try{headphones=(v.Type==19||v.Type==3)&&(v.UInt==3||v.UInt==5);}finally{PropVariantClear(ref v);}}
            }catch{}
            Guid guid=typeof(IAudioEndpointVolume).GUID;dev.Activate(ref guid,23,IntPtr.Zero,out obj);
            var ep=(IAudioEndpointVolume)obj;ep.GetMasterVolumeLevelScalar(out float level);ep.GetMute(out bool muted);
            return new EndpointInfo(id,name,headphones,level,muted);
        }catch{return null;}
        finally{Release(store);if(ptr!=IntPtr.Zero)Marshal.Release(ptr);Release(obj);Release(dev);Release(en);}
    }
    [StructLayout(LayoutKind.Sequential)] private struct PropertyKey { public Guid Fmtid; public uint Pid; }
    [StructLayout(LayoutKind.Explicit,Size=24)] private struct PropertyVariant
    { [FieldOffset(0)] public ushort Type; [FieldOffset(8)] public IntPtr Ptr; [FieldOffset(8)] public uint UInt; }
    [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropertyVariant value);
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
    private interface IPropertyStore {
        [PreserveSig]int GetCount(out uint count);
        [PreserveSig]int GetAt(uint index,out PropertyKey key);
        [PreserveSig]int GetValue(ref PropertyKey key,out PropertyVariant value);
        [PreserveSig]int SetValue(ref PropertyKey key,ref PropertyVariant value);
        [PreserveSig]int Commit();
    }
    internal sealed record AudioSession(uint Pid,string Name,float Volume,bool Muted,int Index);
    internal static bool TryVolume(out float volume, out bool muted) => ReadEndpoint(0,out volume,out muted);
    internal static bool TryMic(out float volume, out bool muted) => ReadEndpoint(1,out volume,out muted);
    internal static bool ChangeVolume(float delta)
    {
        return WithEndpoint(0, endpoint => { endpoint.GetMasterVolumeLevelScalar(out float v); Guid context=Guid.Empty; endpoint.SetMasterVolumeLevelScalar(Math.Clamp(v+delta,0f,1f),ref context); });
    }
    internal static bool SetVolume(float value) => WithEndpoint(0, ep => { Guid context=Guid.Empty; ep.SetMasterVolumeLevelScalar(Math.Clamp(value,0,1),ref context); });
    internal static bool ToggleMute(bool microphone) => WithEndpoint(microphone?1:0, ep=>{ep.GetMute(out bool muted); Guid context=Guid.Empty; ep.SetMute(!muted,ref context);});
    internal static float? Peak(bool microphone=false)
    {
        IMMDeviceEnumerator? en=null; IMMDevice? dev=null; object? obj=null;
        try {
            en=(IMMDeviceEnumerator)new MMDeviceEnumerator();
            en.GetDefaultAudioEndpoint(microphone?1:0,1,out dev);
            Guid guid=typeof(IAudioMeterInformation).GUID;
            dev.Activate(ref guid,23,IntPtr.Zero,out obj);
            ((IAudioMeterInformation)obj).GetPeakValue(out float value);
            return value;
        } catch { return null; }
        finally { Release(obj);Release(dev);Release(en); }
    }
    private static bool ReadEndpoint(int flow,out float value,out bool muted)
    {
        float v=0;bool m=false;
        bool success=WithEndpoint(flow,ep=>{ep.GetMasterVolumeLevelScalar(out v);ep.GetMute(out m);});
        value=v;muted=m;return success;
    }
    private static bool WithEndpoint(int flow,Action<IAudioEndpointVolume> action)
    {
        IMMDeviceEnumerator? en=null;IMMDevice? dev=null;object? obj=null;
        try {
            en=(IMMDeviceEnumerator)new MMDeviceEnumerator();
            en.GetDefaultAudioEndpoint(flow,1,out dev);
            Guid guid=typeof(IAudioEndpointVolume).GUID;
            dev.Activate(ref guid,23,IntPtr.Zero,out obj);
            action((IAudioEndpointVolume)obj);
            return true;
        } catch { return false; }
        finally { Release(obj);Release(dev);Release(en); }
    }

    internal static List<AudioSession> Sessions()
    {
        var list=new List<AudioSession>();
        WithSessionEnumerator(en=>{
            en.GetCount(out int count);
            for(int i=0;i<Math.Min(count,80);i++)
            {
                IAudioSessionControl? ctrl=null;
                try
                {
                    en.GetSession(i,out ctrl);
                    var c2=(IAudioSessionControl2)ctrl;
                    c2.GetProcessId(out uint pid);
                    string name="Системные звуки";
                    if(pid>0) { try{using var p=Process.GetProcessById((int)pid);name=p.ProcessName;}catch{name="Процесс "+pid;} }
                    var v=(ISimpleAudioVolume)ctrl;v.GetMasterVolume(out float vol);v.GetMute(out bool mute);
                    list.Add(new(pid,name,vol,mute,i));
                } catch { }
                finally{ Release(ctrl); }
            }
        });
        return list;
    }
    internal static bool SessionVolume(uint pid,float vol)
    {
        bool modified=false;
        WithSessionEnumerator(en=>{
            en.GetCount(out int n);
            for(int i=0;i<Math.Min(n,80);i++){
                IAudioSessionControl? ctrl=null;
                try{en.GetSession(i,out ctrl);((IAudioSessionControl2)ctrl).GetProcessId(out uint p);if(p==pid){Guid ctx=Guid.Empty;((ISimpleAudioVolume)ctrl).SetMasterVolume(Math.Clamp(vol,0f,1f),ref ctx);modified=true;}}
                catch{}finally{Release(ctrl);}
            }
        });
        return modified;
    }
    private static bool WithSessionEnumerator(Action<IAudioSessionEnumerator> action)
    {
        IMMDeviceEnumerator? en=null;IMMDevice? dev=null;object? obj=null;IAudioSessionEnumerator? session=null;
        try{
            en=(IMMDeviceEnumerator)new MMDeviceEnumerator();en.GetDefaultAudioEndpoint(0,1,out dev);
            Guid guid=typeof(IAudioSessionManager2).GUID;dev.Activate(ref guid,23,IntPtr.Zero,out obj);
            ((IAudioSessionManager2)obj).GetSessionEnumerator(out session);action(session);return true;
        }catch{return false;}
        finally{Release(session);Release(obj);Release(dev);Release(en);}
    }
    private static void Release(object? obj)
    {
        if(obj!=null && Marshal.IsComObject(obj)) try{Marshal.ReleaseComObject(obj);}catch{}
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class MMDeviceEnumerator {}
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow,uint mask,out IntPtr coll);
        void GetDefaultAudioEndpoint(int flow,int role,out IMMDevice device);
        void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id,out IMMDevice device);
        void RegisterEndpointNotificationCallback(IntPtr callback);
        void UnregisterEndpointNotificationCallback(IntPtr callback);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    private interface IMMDevice
    {
        void Activate(ref Guid iid,uint clsctx,IntPtr activationParams,[MarshalAs(UnmanagedType.IUnknown)] out object result);
        void OpenPropertyStore(uint mode,out IntPtr props);
        void GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
        void GetState(out uint state);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("5CDF2C82-841E-4546-9722-0CF74078229A")]
    private interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(IntPtr callback);
        void UnregisterControlChangeNotify(IntPtr callback);
        void GetChannelCount(out uint count);
        void SetMasterVolumeLevel(float db, ref Guid context);
        void SetMasterVolumeLevelScalar(float level, ref Guid context);
        void GetMasterVolumeLevel(out float db);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(uint channel,float db,ref Guid context);
        void SetChannelVolumeLevelScalar(uint channel,float level,ref Guid context);
        void GetChannelVolumeLevel(uint channel,out float db);
        void GetChannelVolumeLevelScalar(uint channel,out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)]bool mute,ref Guid context);
        void GetMute([MarshalAs(UnmanagedType.Bool)]out bool mute);
        void GetVolumeStepInfo(out uint step,out uint count);
        void VolumeStepUp(ref Guid context);
        void VolumeStepDown(ref Guid context);
        void QueryHardwareSupport(out uint supportMask);
        void GetVolumeRange(out float min,out float max,out float increment);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    private interface IAudioMeterInformation
    {
        void GetPeakValue(out float peak);
        void GetMeteringChannelCount(out uint count);
        void GetChannelsPeakValues(uint count,IntPtr values);
        void QueryHardwareSupport(out uint mask);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
    private interface IAudioSessionManager2
    {
        void GetAudioSessionControl(ref Guid guid,uint flags,out IntPtr ctrl);
        void GetSimpleAudioVolume(ref Guid guid,uint flags,out IntPtr volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator enumerator);
        void RegisterSessionNotification(IntPtr cb);
        void UnregisterSessionNotification(IntPtr cb);
        void RegisterDuckNotification([MarshalAs(UnmanagedType.LPWStr)]string id,IntPtr cb);
        void UnregisterDuckNotification(IntPtr cb);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
    private interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index,out IAudioSessionControl control);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
    private interface IAudioSessionControl
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)]out string value);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)]string value,ref Guid ctx);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)]out string value);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)]string value,ref Guid ctx);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(ref Guid group,ref Guid ctx);
        void RegisterAudioSessionNotification(IntPtr cb);
        void UnregisterAudioSessionNotification(IntPtr cb);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
    private interface IAudioSessionControl2
    {
        void GetState(out int state);
        void GetDisplayName([MarshalAs(UnmanagedType.LPWStr)]out string value);
        void SetDisplayName([MarshalAs(UnmanagedType.LPWStr)]string value,ref Guid ctx);
        void GetIconPath([MarshalAs(UnmanagedType.LPWStr)]out string value);
        void SetIconPath([MarshalAs(UnmanagedType.LPWStr)]string value,ref Guid ctx);
        void GetGroupingParam(out Guid group);
        void SetGroupingParam(ref Guid group,ref Guid ctx);
        void RegisterAudioSessionNotification(IntPtr cb);
        void UnregisterAudioSessionNotification(IntPtr cb);
        void GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)]out string id);
        void GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)]out string id);
        void GetProcessId(out uint pid);
        [PreserveSig]int IsSystemSoundsSession();
        void SetDuckingPreference([MarshalAs(UnmanagedType.Bool)]bool optOut);
    }
    [ComImport,InterfaceType(ComInterfaceType.InterfaceIsIUnknown),Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
    private interface ISimpleAudioVolume
    {
        void SetMasterVolume(float vol,ref Guid ctx);
        void GetMasterVolume(out float vol);
        void SetMute([MarshalAs(UnmanagedType.Bool)]bool mute,ref Guid ctx);
        void GetMute([MarshalAs(UnmanagedType.Bool)]out bool mute);
    }
}


