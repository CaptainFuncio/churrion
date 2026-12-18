using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HandheldLauncher.Services;

public static class PowerService
{
    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

    public static void Sleep(bool blockWakes) => SetSuspendState(false, false, blockWakes);

    private static readonly Guid NoSubgroup = new("fea3413e-7e05-4911-9a71-700331f1c294");
    private static readonly Guid StandbyNetwork = new("f15576e8-98b7-4186-b944-eafa664402d9");
    private static readonly Guid SleepSubgroup = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    private static readonly Guid WakeTimers = new("bd3b718a-0680-4d9d-8ab2-e1d2b4ac806d");

    public static string? ConsoleStandby(bool on, string? saved)
    {
        try
        {
            if (PowerGetActiveScheme(IntPtr.Zero, out var ptr) != 0) return saved;
            var scheme = Marshal.PtrToStructure<Guid>(ptr);
            LocalFree(ptr);
            if (on)
            {
                saved ??= string.Join(",", Read(scheme, NoSubgroup, StandbyNetwork, true), Read(scheme, NoSubgroup, StandbyNetwork, false),
                    Read(scheme, SleepSubgroup, WakeTimers, true), Read(scheme, SleepSubgroup, WakeTimers, false));
                Write(scheme, NoSubgroup, StandbyNetwork, 0, 0);
                Write(scheme, SleepSubgroup, WakeTimers, 0, 0);
            }
            else if (saved != null)
            {
                var v = saved.Split(',').Select(s => uint.TryParse(s, out var n) ? n : uint.MaxValue).ToArray();
                if (v.Length == 4)
                {
                    Write(scheme, NoSubgroup, StandbyNetwork, v[0], v[1]);
                    Write(scheme, SleepSubgroup, WakeTimers, v[2], v[3]);
                }
                saved = null;
            }
            PowerSetActiveScheme(IntPtr.Zero, ref scheme);
        }
        catch (Exception ex) { Diagnostics.Write($"Suspensión: {ex.Message}"); }
        return saved;
    }

    private static uint Read(Guid scheme, Guid sub, Guid setting, bool ac)
    {
        uint value;
        int r = ac ? PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out value)
                   : PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, out value);
        return r == 0 ? value : uint.MaxValue;
    }

    private static void Write(Guid scheme, Guid sub, Guid setting, uint ac, uint dc)
    {
        int r1 = ac == uint.MaxValue ? 0 : PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, ac);
        int r2 = dc == uint.MaxValue ? 0 : PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref sub, ref setting, dc);
        if (r1 != 0 || r2 != 0) Diagnostics.Write($"Suspensión: ajuste {setting} no aplicado ({r1}/{r2})");
    }

    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);
    [DllImport("powrprof.dll")] private static extern int PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern int PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern int PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern int PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid sub, ref Guid setting, uint value);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr p);

    public static void Restart() => Run("shutdown", "/r /t 0");

    public static void Shutdown() => Run("shutdown", "/s /t 0");

    private static void Run(string file, string args)
    {
        try { Process.Start(new ProcessStartInfo(file, args) { CreateNoWindow = true, UseShellExecute = false }); }
        catch { }
    }
}
