using System.Runtime.InteropServices;

namespace HandheldLauncher.Services;

public class AudioService
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorCom { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams,
                                   [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr groupingParam, int flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr groupingParam, int flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator enumerator);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, out IAudioSessionControl2 session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid context);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid context);
        [PreserveSig] int GetGroupingParam(out Guid param);
        [PreserveSig] int SetGroupingParam(ref Guid param, ref Guid context);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr client);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    public sealed record AppAudio(string Key, uint Pid, string? ExePath, string Name, bool System, bool Active, float Volume, bool Muted);

    private const int ERender = 0, EMultimedia = 1, ClsctxAll = 23;
    private static Guid _iidSessionManager = typeof(IAudioSessionManager2).GUID;
    private static Guid _iidEndpointVolume = typeof(IAudioEndpointVolume).GUID;
    private static Guid _ctx = Guid.Empty;

    private static IAudioEndpointVolume? Endpoint()
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out var device) != 0) return null;
            if (device.Activate(ref _iidEndpointVolume, ClsctxAll, IntPtr.Zero, out var o) != 0) return null;
            return o as IAudioEndpointVolume;
        }
        catch { return null; }
    }

    private static IEnumerable<(IAudioSessionControl2 Control, ISimpleAudioVolume Volume)> RawSessions()
    {
        var list = new List<(IAudioSessionControl2, ISimpleAudioVolume)>();
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            if (enumerator.GetDefaultAudioEndpoint(ERender, EMultimedia, out var device) != 0) return list;
            if (device.Activate(ref _iidSessionManager, ClsctxAll, IntPtr.Zero, out var o) != 0 || o is not IAudioSessionManager2 manager) return list;
            if (manager.GetSessionEnumerator(out var sessions) != 0 || sessions.GetCount(out var count) != 0) return list;
            for (int i = 0; i < count; i++)
            {
                if (sessions.GetSession(i, out var control) != 0 || control == null) continue;
                if (control.GetState(out var state) != 0 || state == 2) continue;
                if (control is ISimpleAudioVolume volume) list.Add((control, volume));
            }
        }
        catch { }
        return list;
    }

    private static string KeyOf(IAudioSessionControl2 c, out uint pid, out string? exe, out bool system)
    {
        c.GetProcessId(out pid);
        system = c.IsSystemSoundsSession() == 0;
        exe = system || pid == 0 ? null : WindowList.ExePath(pid);
        if (system) return "system";
        return exe != null ? System.IO.Path.GetFileName(exe).ToLowerInvariant() : "pid:" + pid;
    }

    public List<AppAudio> Sessions()
    {
        var map = new Dictionary<string, AppAudio>();
        foreach (var (control, volume) in RawSessions())
        {
            try
            {
                var key = KeyOf(control, out var pid, out var exe, out var system);
                control.GetState(out var state);
                volume.GetMasterVolume(out var level);
                volume.GetMute(out var muted);
                string name = "";
                if (!system && exe != null)
                {
                    try { name = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).FileDescription?.Trim() ?? ""; } catch { }
                    if (name.Length == 0) name = System.IO.Path.GetFileNameWithoutExtension(exe);
                }
                else if (!system && control.GetDisplayName(out var dn) == 0 && !string.IsNullOrWhiteSpace(dn) && !dn.StartsWith('@')) name = dn;
                bool active = state == 1;
                if (map.TryGetValue(key, out var prev))
                    map[key] = prev with { Active = prev.Active || active, Volume = Math.Max(prev.Volume, level), Muted = prev.Muted && muted };
                else
                    map[key] = new AppAudio(key, pid, exe, name, system, active, level, muted);
            }
            catch { }
        }
        return map.Values.ToList();
    }

    public void SetAppVolume(string key, float level)
    {
        level = Math.Clamp(level, 0f, 1f);
        foreach (var (control, volume) in RawSessions())
            try { if (KeyOf(control, out _, out _, out _) == key) volume.SetMasterVolume(level, ref _ctx); } catch { }
    }

    public void SetAppMute(string key, bool mute)
    {
        foreach (var (control, volume) in RawSessions())
            try { if (KeyOf(control, out _, out _, out _) == key) volume.SetMute(mute, ref _ctx); } catch { }
    }

    public float? GetVolume()
    {
        var ep = Endpoint();
        return ep != null && ep.GetMasterVolumeLevelScalar(out var v) == 0 ? v : null;
    }

    public bool GetMute()
    {
        var ep = Endpoint();
        return ep != null && ep.GetMute(out var m) == 0 && m;
    }

    public void SetVolume(float level)
    {
        Endpoint()?.SetMasterVolumeLevelScalar(Math.Clamp(level, 0f, 1f), ref _ctx);
    }

    public void SetMute(bool mute)
    {
        Endpoint()?.SetMute(mute, ref _ctx);
    }
}
