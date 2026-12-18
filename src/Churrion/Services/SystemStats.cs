using System.Runtime.InteropServices;
using Windows.Devices.Power;

namespace HandheldLauncher.Services;

public class SystemStats
{
    [DllImport("kernel32.dll")]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    private long _idle, _kernel, _user;

    public int? CpuUsage()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        long di = idle - _idle, dk = kernel - _kernel, du = user - _user;
        _idle = idle; _kernel = kernel; _user = user;
        long total = dk + du;
        if (total <= 0) return null;
        return (int)Math.Clamp(100 * (total - di) / total, 0, 100);
    }

    public static double? BatteryWatts()
    {
        try
        {
            var mw = Battery.AggregateBattery.GetReport().ChargeRateInMilliwatts;
            return mw is int v ? v / 1000.0 : null;
        }
        catch { return null; }
    }
}
