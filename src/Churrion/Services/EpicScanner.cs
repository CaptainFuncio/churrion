using System.IO;
using System.Text.Json;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public class EpicScanner : IGameScanner
{
    public string Name => "Epic";

    public static string ManifestsDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Epic", "EpicGamesLauncher", "Data", "Manifests");

    public IEnumerable<GameEntry> Scan()
    {
        var seen = new HashSet<string>();
        foreach (var g in ScanManifests())
            if (seen.Add(g.Id)) yield return g;
        foreach (var g in EpicV2.Installed())
            if (seen.Add(g.Id)) yield return g;
        foreach (var g in EpicV2.FromLauncherInstalled())
            if (seen.Add(g.Id)) yield return g;
    }

    private static IEnumerable<GameEntry> ScanManifests()
    {
        var dir = ManifestsDir;
        if (!Directory.Exists(dir)) yield break;

        foreach (var file in Directory.EnumerateFiles(dir, "*.item"))
        {
            GameEntry? entry = null;
            try
            {
                using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var doc = JsonDocument.Parse(fs);
                var r = doc.RootElement;

                var appName = r.GetProperty("AppName").GetString() ?? "";
                var main = r.TryGetProperty("MainGameAppName", out var mg) ? mg.GetString() : appName;
                if (appName == "" || main != appName) continue;

                var title = r.GetProperty("DisplayName").GetString() ?? appName;
                var ns = r.GetProperty("CatalogNamespace").GetString() ?? "";
                var item = r.GetProperty("CatalogItemId").GetString() ?? "";
                var location = r.TryGetProperty("InstallLocation", out var il) ? il.GetString() : null;
                bool incomplete = r.TryGetProperty("bIsIncompleteInstall", out var inc) && inc.ValueKind == JsonValueKind.True;

                entry = new GameEntry
                {
                    Id = $"epic:{appName}",
                    Title = title,
                    Source = GameSource.Epic,
                    LaunchTarget = $"com.epicgames.launcher://apps/{ns}%3A{item}%3A{appName}?action=launch&silent=true",
                    EpicNamespace = ns,
                    EpicItemId = item,
                    EpicAppName = appName,
                    InstallPath = location,
                    InstalledAt = File.GetCreationTime(file),
                    IsInstalled = !incomplete,
                    DownloadProgress = incomplete ? 0 : null
                };
            }
            catch { }

            if (entry != null) yield return entry;
        }
    }
}
