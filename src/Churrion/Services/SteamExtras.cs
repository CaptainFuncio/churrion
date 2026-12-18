using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace HandheldLauncher.Services;

public static class SteamExtras
{
    public sealed record Achievements(int Achieved, int Total);
    public sealed record Shot(string Thumb, string Full);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private static readonly Dictionary<string, List<Shot>> ShotCache = new();

    private static IEnumerable<string> UserDirs()
    {
        if (SteamScanner.SteamPath() is not { } root) return Array.Empty<string>();
        var users = Path.Combine(root, "userdata");
        if (!Directory.Exists(users)) return Array.Empty<string>();
        try
        {
            return Directory.EnumerateDirectories(users)
                .OrderByDescending(d =>
                {
                    var cfg = Path.Combine(d, "config", "localconfig.vdf");
                    return File.Exists(cfg) ? File.GetLastWriteTimeUtc(cfg) : DateTime.MinValue;
                })
                .ToList();
        }
        catch { return Array.Empty<string>(); }
    }

    public static Achievements? ReadAchievements(string appId)
    {
        foreach (var dir in UserDirs())
        {
            var file = Path.Combine(dir, "config", "librarycache", appId + ".json");
            if (!File.Exists(file)) continue;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                if (doc.RootElement.ValueKind != JsonValueKind.Array) continue;
                foreach (var item in doc.RootElement.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() < 2) continue;
                    if (item[0].ValueKind != JsonValueKind.String || item[0].GetString() != "achievements") continue;
                    if (!item[1].TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) continue;
                    int achieved = Int(data, "nAchieved"), total = Int(data, "nTotal");
                    if (total > 0) return new Achievements(Math.Min(achieved, total), total);
                }
            }
            catch { }
        }
        return null;
    }

    private static int Int(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n) ? n : 0;

    public static List<Shot> LocalScreenshots(string appId)
    {
        var result = new List<Shot>();
        foreach (var dir in UserDirs())
        {
            var folder = Path.Combine(dir, "760", "remote", appId, "screenshots");
            if (!Directory.Exists(folder)) continue;
            try
            {
                foreach (var f in Directory.EnumerateFiles(folder, "*.jpg").OrderByDescending(File.GetLastWriteTimeUtc).Take(12))
                {
                    var thumb = Path.Combine(folder, "thumbnails", Path.GetFileName(f));
                    result.Add(new Shot(File.Exists(thumb) ? thumb : f, f));
                }
            }
            catch { }
        }
        return result;
    }

    public static async Task<List<Shot>> StoreScreenshotsAsync(string appId, CancellationToken ct)
    {
        lock (ShotCache)
            if (ShotCache.TryGetValue(appId, out var hit)) return hit;
        var list = new List<Shot>();
        try
        {
            var json = await Http.GetStringAsync($"https://store.steampowered.com/api/appdetails?appids={appId}&filters=screenshots", ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty(appId, out var root) && root.TryGetProperty("data", out var data) &&
                data.ValueKind == JsonValueKind.Object && data.TryGetProperty("screenshots", out var shots) && shots.ValueKind == JsonValueKind.Array)
            {
                foreach (var s in shots.EnumerateArray().Take(10))
                {
                    var thumb = s.TryGetProperty("path_thumbnail", out var t) ? t.GetString() : null;
                    var full = s.TryGetProperty("path_full", out var f) ? f.GetString() : null;
                    if (thumb != null && full != null) list.Add(new Shot(thumb, full));
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }
        lock (ShotCache) ShotCache[appId] = list;
        return list;
    }
}
