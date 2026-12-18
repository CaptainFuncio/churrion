using System.Management;
using System.Runtime.InteropServices;

namespace HandheldLauncher.Services;

public enum PerfMode { Silent, Performance, Turbo, Manual }

public interface IPerfBackend
{
    string Name { get; }
    bool SupportsTdp { get; }
    bool SupportsChargeLimit { get; }
    int MinTdp { get; }
    int MaxTdp { get; }
    bool Apply(PerfMode mode, int tdp);
    bool SetChargeLimit(int percent);
    int? CpuTemperature();
}

public sealed class AsusBackend : IPerfBackend
{
    public string Name => "ASUS Armoury";
    public bool SupportsTdp => true;
    public bool SupportsChargeLimit => true;
    public int MinTdp => AsusAcpi.MinTdp;
    public int MaxTdp => AsusAcpi.MaxTdp;
    public bool Apply(PerfMode mode, int tdp) => AsusAcpi.Apply(mode, tdp);
    public bool SetChargeLimit(int percent) => AsusAcpi.SetChargeLimit(percent);
    public int? CpuTemperature() => AsusAcpi.CpuTemperature();
}

public sealed class LenovoBackend : IPerfBackend
{
    public string Name => "Lenovo Legion Space";
    public bool SupportsTdp => false;
    public bool SupportsChargeLimit => false;
    public int MinTdp => 0;
    public int MaxTdp => 0;

    public static bool IsAvailable()
    {
        try
        {
            using var c = new ManagementClass(@"root\WMI", "LENOVO_GAMEZONE_DATA", null);
            using var instances = c.GetInstances();
            return instances.Count > 0;
        }
        catch { return false; }
    }

    public bool Apply(PerfMode mode, int tdp)
    {
        uint value = mode switch { PerfMode.Silent => 1u, PerfMode.Turbo => 3u, _ => 2u };
        try
        {
            using var c = new ManagementClass(@"root\WMI", "LENOVO_GAMEZONE_DATA", null);
            foreach (ManagementObject o in c.GetInstances())
                using (o)
                {
                    o.InvokeMethod("SetSmartFanMode", new object[] { value });
                    return true;
                }
        }
        catch { }
        return false;
    }

    public bool SetChargeLimit(int percent) => false;
    public int? CpuTemperature() => null;
}

public sealed class WindowsBackend : IPerfBackend
{
    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveOverlayScheme(Guid overlay);

    private static readonly Guid Efficiency = new("961cc777-2547-4f9d-8174-7d86181b8a7a");
    private static readonly Guid Balanced = Guid.Empty;
    private static readonly Guid Best = new("ded574b5-45a0-4f42-8737-46345c09c238");

    public string Name => "Windows";
    public bool SupportsTdp => false;
    public bool SupportsChargeLimit => false;
    public int MinTdp => 0;
    public int MaxTdp => 0;

    public bool Apply(PerfMode mode, int tdp)
    {
        var g = mode switch { PerfMode.Silent => Efficiency, PerfMode.Turbo => Best, _ => Balanced };
        try { return PowerSetActiveOverlayScheme(g) == 0; }
        catch { return false; }
    }

    public bool SetChargeLimit(int percent) => false;
    public int? CpuTemperature() => null;
}

public static class Perf
{
    private static IPerfBackend? _backend;
    private static readonly object Gate = new();

    public static IPerfBackend Backend
    {
        get
        {
            lock (Gate)
            {
                if (_backend != null) return _backend;
                if (AsusAcpi.Available) _backend = new AsusBackend();
                else if (DeviceService.Current.Vendor == DeviceVendor.Lenovo && LenovoBackend.IsAvailable()) _backend = new LenovoBackend();
                else _backend = new WindowsBackend();
                return _backend;
            }
        }
    }

    public static PerfMode[] Modes => Backend.SupportsTdp
        ? new[] { PerfMode.Silent, PerfMode.Performance, PerfMode.Turbo, PerfMode.Manual }
        : new[] { PerfMode.Silent, PerfMode.Performance, PerfMode.Turbo };

    public static string Name(PerfMode m) => m switch
    {
        PerfMode.Silent => L.T("Silencioso"),
        PerfMode.Performance => L.T("Rendimiento"),
        PerfMode.Turbo => "Turbo",
        _ => "Manual"
    };
}
