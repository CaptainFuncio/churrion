using System.Diagnostics;
using System.IO;

namespace HandheldLauncher.Services;

public static class Diagnostics
{
    public static readonly Stopwatch SinceStart = Stopwatch.StartNew();
    public static long? StartupMs { get; private set; }

    private static string LogPath => Path.Combine(AppPaths.Root, "perf.log");

    public static void Write(string text)
    {
        try
        {
            if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 512_000) File.Delete(LogPath);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {text}\n");
        }
        catch { }
    }

    public static void StartupDone(int games)
    {
        if (StartupMs != null) return;
        StartupMs = SinceStart.ElapsedMilliseconds;
        using var p = Process.GetCurrentProcess();
        Write($"Arranque: {StartupMs} ms · {games} juegos · {p.WorkingSet64 / 1_048_576} MB · {DeviceService.Current.Name}");
    }

    public static long MemoryMb()
    {
        using var p = Process.GetCurrentProcess();
        p.Refresh();
        return p.WorkingSet64 / 1_048_576;
    }
}
