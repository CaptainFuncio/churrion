using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HandheldLauncher.Services;

public static class PowerService
{
    [DllImport("powrprof.dll", SetLastError = true)]
    private static extern bool SetSuspendState(bool hibernate, bool forceCritical, bool disableWakeEvent);

    public static void Sleep() => SetSuspendState(false, false, false);

    public static void Restart() => Run("shutdown", "/r /t 0");

    public static void Shutdown() => Run("shutdown", "/s /t 0");

    private static void Run(string file, string args)
    {
        try { Process.Start(new ProcessStartInfo(file, args) { CreateNoWindow = true, UseShellExecute = false }); }
        catch { }
    }
}
