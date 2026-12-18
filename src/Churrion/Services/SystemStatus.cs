using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace HandheldLauncher.Services;

public static class SystemStatus
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    public static (int? Percent, bool Charging, bool HasBattery) Battery()
    {
        if (!GetSystemPowerStatus(out var s)) return (null, false, false);
        bool hasBattery = (s.BatteryFlag & 128) == 0 && s.BatteryLifePercent != 255;
        bool charging = (s.BatteryFlag & 8) != 0 || s.ACLineStatus == 1;
        return (hasBattery ? s.BatteryLifePercent : null, charging, hasBattery);
    }

    public static TimeSpan? BatteryTimeLeft()
    {
        if (!GetSystemPowerStatus(out var s)) return null;
        bool charging = (s.BatteryFlag & 8) != 0 || s.ACLineStatus == 1;
        return !charging && s.BatteryLifeTime > 0 ? TimeSpan.FromSeconds(s.BatteryLifeTime) : null;
    }

    public static string? FormatTimeLeft(TimeSpan? left) =>
        left is not { } t ? null : t.TotalHours >= 1 ? $"{(int)t.TotalHours} h {t.Minutes} min" : $"{Math.Max(1, t.Minutes)} min";

    public static bool NetworkAvailable()
    {
        try { return NetworkInterface.GetIsNetworkAvailable(); } catch { return true; }
    }
}
