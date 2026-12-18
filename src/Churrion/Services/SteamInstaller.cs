using System.Diagnostics;
using System.IO;
using System.Text;
using HandheldLauncher.Models;
using Microsoft.Win32;

namespace HandheldLauncher.Services;

public enum SteamInstallResult { Started, Restarted, Busy, Failed }

public static class SteamInstaller
{
    public static int RunningAppId() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "RunningAppID", 0) is int n ? n : 0;

    private static bool SteamRunning()
    {
        var ps = Process.GetProcessesByName("steam");
        bool any = ps.Length > 0;
        foreach (var p in ps) p.Dispose();
        return any;
    }

    public static async Task<SteamInstallResult> InstallAsync(GameEntry g)
    {
        if (g.SteamAppId is not { } id) return SteamInstallResult.Failed;
        var root = SteamScanner.SteamPath();
        var exe = root == null ? null : Path.Combine(root, "steam.exe");
        if (exe == null || !File.Exists(exe)) return SteamInstallResult.Failed;
        if (SteamScanner.FindManifest(id) != null) return SteamInstallResult.Started;

        bool running = SteamRunning();
        if (running && RunningAppId() != 0) return SteamInstallResult.Busy;

        var dir = await Task.Run(() => SteamLocal.InstallDir(id)) ?? Sanitize(g.Title);
        var lib = PickLibrary();
        if (lib == null) return SteamInstallResult.Failed;

        var apps = Path.Combine(lib, "steamapps");
        var manifest = Path.Combine(apps, $"appmanifest_{id}.acf");
        try
        {
            Directory.CreateDirectory(apps);
            await File.WriteAllTextAsync(manifest, Manifest(id, g.Title, dir), new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Diagnostics.Write($"Instalación silenciosa {g.Title}: no se pudo escribir el manifiesto: {ex.Message}");
            return SteamInstallResult.Failed;
        }
        Diagnostics.Write($"Instalación silenciosa {g.Title}: manifiesto en {manifest} (carpeta {dir})");

        if (running)
        {
            Start(exe, "-shutdown");
            var until = DateTime.UtcNow.AddSeconds(45);
            while (SteamRunning() && DateTime.UtcNow < until) await Task.Delay(500);
            if (SteamRunning())
            {
                Diagnostics.Write("Instalación silenciosa: Steam no se cerró a tiempo");
                return SteamInstallResult.Failed;
            }
            await Task.Delay(1500);
        }
        if (!Start(exe, "-silent")) return SteamInstallResult.Failed;
        return running ? SteamInstallResult.Restarted : SteamInstallResult.Started;
    }

    public static void RemoveDebugFlag()
    {
        try
        {
            if (SteamScanner.SteamPath() is { } root)
            {
                var flag = Path.Combine(root, ".cef-enable-remote-debugging");
                if (File.Exists(flag)) File.Delete(flag);
            }
        }
        catch { }
    }

    public static void Cancel(GameEntry g)
    {
        if (g.SteamAppId is not { } id || SteamScanner.FindManifest(id) is not { } manifest) return;
        if (SteamScanner.ReadState(manifest) is { Done: 0, Total: 0 })
            try { File.Delete(manifest); } catch { }
    }

    private static bool Start(string exe, string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(exe)!
            });
            return true;
        }
        catch (Exception ex)
        {
            Diagnostics.Write($"Steam {args}: {ex.Message}");
            return false;
        }
    }

    private static string? PickLibrary() => TargetLibrary()?.Path;

    public static (string Path, long Free)? TargetLibrary()
    {
        string? best = null;
        long free = -1;
        foreach (var lib in SteamScanner.Libraries())
        {
            try
            {
                var space = new DriveInfo(Path.GetPathRoot(lib)!).AvailableFreeSpace;
                if (space > free) { free = space; best = lib; }
            }
            catch { }
        }
        return best == null ? null : (best, free);
    }

    private static string Sanitize(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string(title.Where(c => !invalid.Contains(c)).ToArray()).Trim().TrimEnd('.');
        return clean.Length == 0 ? "Game" : clean;
    }

    private static string Q(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private static string Manifest(string id, string name, string dir) =>
        "\"AppState\"\n{\n" +
        $"\t\"appid\"\t\t\"{id}\"\n" +
        "\t\"Universe\"\t\t\"1\"\n" +
        $"\t\"name\"\t\t\"{Q(name)}\"\n" +
        "\t\"StateFlags\"\t\t\"1026\"\n" +
        $"\t\"installdir\"\t\t\"{Q(dir)}\"\n" +
        "\t\"LastUpdated\"\t\t\"0\"\n" +
        "\t\"UpdateResult\"\t\t\"0\"\n" +
        "\t\"SizeOnDisk\"\t\t\"0\"\n" +
        "\t\"buildid\"\t\t\"0\"\n" +
        "\t\"BytesToDownload\"\t\t\"0\"\n" +
        "\t\"BytesDownloaded\"\t\t\"0\"\n" +
        "\t\"AutoUpdateBehavior\"\t\t\"0\"\n" +
        "\t\"AllowOtherDownloadsWhileRunning\"\t\t\"0\"\n" +
        "\t\"ScheduledAutoUpdate\"\t\t\"0\"\n" +
        "}\n";
}
