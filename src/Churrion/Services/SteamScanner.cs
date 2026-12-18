using System.IO;
using System.Text.RegularExpressions;
using HandheldLauncher.Models;
using Microsoft.Win32;

namespace HandheldLauncher.Services;

public class SteamScanner : IGameScanner
{
    public string Name => "Steam";

    public const string LosslessScalingAppId = "993090";

    private static readonly HashSet<string> Ignored = new() { "228980", "250820", "1493710", "1070560", "1391110", "1628350", LosslessScalingAppId };

    private static readonly Regex PathRx = new("\"path\"\\s+\"(.+?)\"", RegexOptions.Compiled);
    private static readonly Regex AppIdRx = new("\"appid\"\\s+\"(\\d+)\"", RegexOptions.Compiled);
    private static readonly Regex NameRx = new("\"name\"\\s+\"(.+?)\"", RegexOptions.Compiled);
    private static readonly Regex DirRx = new("\"installdir\"\\s+\"(.+?)\"", RegexOptions.Compiled);
    private static readonly Regex FlagsRx = new("\"StateFlags\"\\s+\"(\\d+)\"", RegexOptions.Compiled);
    private static readonly Regex TotalRx = new("\"BytesToDownload\"\\s+\"(\\d+)\"", RegexOptions.Compiled);
    private static readonly Regex DoneRx = new("\"BytesDownloaded\"\\s+\"(\\d+)\"", RegexOptions.Compiled);

    public static string? SteamPath()
    {
        var p = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        return string.IsNullOrEmpty(p) ? null : p.Replace('/', '\\');
    }

    public static List<string> Libraries()
    {
        var steam = SteamPath();
        if (steam == null) return new();
        var libs = new List<string> { steam };
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(vdf))
                foreach (Match m in PathRx.Matches(File.ReadAllText(vdf)))
                    libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch { }
        return libs.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).ToList();
    }

    public static string? FindManifest(string appId)
    {
        foreach (var lib in Libraries())
        {
            var f = Path.Combine(lib, "steamapps", $"appmanifest_{appId}.acf");
            if (File.Exists(f)) return f;
        }
        return null;
    }

    public static string? InstallDir(string appId)
    {
        var f = FindManifest(appId);
        if (f == null) return null;
        try
        {
            var m = DirRx.Match(File.ReadAllText(f));
            return m.Success ? Path.Combine(Path.GetDirectoryName(f)!, "common", m.Groups[1].Value) : null;
        }
        catch { return null; }
    }

    public static (bool Installed, double Progress, long Done, long Total, int Flags)? ReadState(string manifest)
    {
        try
        {
            string text;
            using (var fs = new FileStream(manifest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs))
                text = reader.ReadToEnd();
            int flags = int.TryParse(FlagsRx.Match(text).Groups[1].Value, out var fl) ? fl : 0;
            long.TryParse(TotalRx.Match(text).Groups[1].Value, out var total);
            long.TryParse(DoneRx.Match(text).Groups[1].Value, out var done);
            bool installed = (flags & 4) != 0;
            return (installed, total > 0 ? (double)done / total : 0, done, total, flags);
        }
        catch { return null; }
    }

    public IEnumerable<GameEntry> Scan()
    {
        foreach (var lib in Libraries())
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;

            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                string text;
                try { text = File.ReadAllText(acf); } catch { continue; }

                var id = AppIdRx.Match(text).Groups[1].Value;
                var name = NameRx.Match(text).Groups[1].Value;
                if (id == "" || name == "" || Ignored.Contains(id)) continue;

                int flags = int.TryParse(FlagsRx.Match(text).Groups[1].Value, out var fl) ? fl : 0;
                long.TryParse(TotalRx.Match(text).Groups[1].Value, out var total);
                long.TryParse(DoneRx.Match(text).Groups[1].Value, out var done);
                bool installed = (flags & 4) != 0;
                var dir = DirRx.Match(text).Groups[1].Value;

                yield return new GameEntry
                {
                    Id = $"steam:{id}",
                    Title = name,
                    Source = GameSource.Steam,
                    LaunchTarget = $"steam://rungameid/{id}",
                    SteamAppId = id,
                    InstalledAt = File.GetCreationTime(acf),
                    InstallPath = dir == "" ? null : Path.Combine(apps, "common", dir),
                    IsInstalled = installed,
                    DownloadProgress = installed ? null : (total > 0 ? (double)done / total : 0)
                };
            }
        }
    }
}
