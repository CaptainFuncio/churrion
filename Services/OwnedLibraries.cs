using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HandheldLauncher.Models;
using Microsoft.Data.Sqlite;

namespace HandheldLauncher.Services;

public static class OwnedLibraries
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private static string SteamCache => Path.Combine(AppPaths.Root, "owned_steam.json");

    public static string? SteamUserId()
    {
        var steam = SteamScanner.SteamPath();
        if (steam == null) return null;
        var file = Path.Combine(steam, "config", "loginusers.vdf");
        try
        {
            var text = File.ReadAllText(file);
            var blocks = Regex.Matches(text, "\"(\\d{17})\"\\s*\\{([^}]*)\\}");
            string? first = null;
            foreach (Match m in blocks)
            {
                first ??= m.Groups[1].Value;
                if (Regex.IsMatch(m.Groups[2].Value, "\"MostRecent\"\\s*\"1\"")) return m.Groups[1].Value;
            }
            return first;
        }
        catch { return null; }
    }

    public static async Task<List<GameEntry>> SteamAsync(bool network)
    {
        var local = await Task.Run(SteamLocal.Owned);
        Diagnostics.Write($"Steam propios: {SteamLocal.LastReport} · admin {Environment.IsPrivilegedProcess}");
        if (local.Count > 0) return local;
        var user = SteamUserId();
        if (network && user != null)
        {
            var pub = await SteamPublicAsync(user);
            Diagnostics.Write($"Steam perfil público {user}: {pub.Count}");
            if (pub.Count > 0) return pub;
        }
        try
        {
            var cached = File.Exists(SteamCache) ? ParseSteam(await File.ReadAllTextAsync(SteamCache)) : new();
            Diagnostics.Write($"Steam caché: {cached.Count}");
            return cached;
        }
        catch { return new(); }
    }

    private static async Task<List<GameEntry>> SteamPublicAsync(string user)
    {
        try
        {
            var html = await Http.GetStringAsync($"https://steamcommunity.com/profiles/{user}/games/?tab=all");
            string? json = null;
            var attr = Regex.Match(html, "data-profile-gameslist=\"([^\"]+)\"");
            if (attr.Success) json = WebUtility.HtmlDecode(attr.Groups[1].Value);
            else
            {
                var old = Regex.Match(html, @"var rgGames\s*=\s*(\[.*?\]);", RegexOptions.Singleline);
                if (old.Success) json = "{\"rgGames\":" + old.Groups[1].Value + "}";
            }
            if (json == null) return new();

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("rgGames", out var games) || games.ValueKind != JsonValueKind.Array) return new();

            var response = new List<object>();
            foreach (var g in games.EnumerateArray())
            {
                if (!g.TryGetProperty("appid", out var idEl) || !g.TryGetProperty("name", out var nameEl)) continue;
                var id = idEl.ValueKind == JsonValueKind.Number ? idEl.GetInt64() : long.TryParse(idEl.GetString(), out var p) ? p : 0;
                if (id == 0) continue;
                response.Add(new { appid = id, name = nameEl.GetString() });
            }
            var normalized = JsonSerializer.Serialize(new { response = new { games = response } });
            var list = ParseSteam(normalized);
            if (list.Count > 0) { try { await File.WriteAllTextAsync(SteamCache, normalized); } catch { } }
            return list;
        }
        catch { return new(); }
    }

    private static List<GameEntry> ParseSteam(string json)
    {
        var list = new List<GameEntry>();
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("response", out var resp) ||
            !resp.TryGetProperty("games", out var games)) return list;

        foreach (var g in games.EnumerateArray())
        {
            if (!g.TryGetProperty("appid", out var idEl)) continue;
            var id = idEl.GetInt64().ToString();
            if (id == SteamScanner.LosslessScalingAppId) continue;
            var name = g.TryGetProperty("name", out var n) ? n.GetString() : null;
            if (string.IsNullOrWhiteSpace(name)) continue;
            list.Add(new GameEntry
            {
                Id = $"steam:{id}",
                Title = name,
                Source = GameSource.Steam,
                SteamAppId = id,
                LaunchTarget = $"steam://rungameid/{id}",
                IsInstalled = false
            });
        }
        return list;
    }

    public static string EpicCatcacheStatus { get; private set; } = "";

    public static List<GameEntry> Epic()
    {
        var list = EpicV2.Owned();
        int before = list.Count;
        var files = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "EpicGamesLauncher", "Saved", "Data", "Catalog", "catcache.bin"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "EpicGamesLauncher", "Data", "Catalog", "catcache.bin")
        };
        files.AddRange(EpicV2.FindFiles("catcache.bin"));
        var existing = files.Distinct(StringComparer.OrdinalIgnoreCase).Where(File.Exists).ToList();
        foreach (var file in existing) ReadCatcache(file, list);
        if (before == 0)
        {
            int beforeScan = list.Count;
            foreach (var g in EpicCacheScan.Find())
                if (!list.Any(x => x.EpicAppName == g.EpicAppName)) list.Add(g);
            EpicCatcacheStatus += $", caché +{list.Count - beforeScan}";
        }
        EpicCatcacheStatus = existing.Count == 0 ? "sin catcache" : $"catcache +{list.Count - before}";
        Diagnostics.Write($"Epic: catcache {existing.Count} archivo(s), {list.Count - before} juegos extra, total {list.Count}");
        return list;
    }

    private static void ReadCatcache(string file, List<GameEntry> list)
    {
        try
        {
            if (!File.Exists(file)) return;
            string raw;
            using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(fs)) raw = reader.ReadToEnd();
            var json = Encoding.UTF8.GetString(Convert.FromBase64String(raw.Trim()));
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return;

            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.TryGetProperty("mainGameItem", out _)) continue;
                if (!IsEpicGame(item)) continue;

                var title = item.TryGetProperty("title", out var t) ? t.GetString() : null;
                var ns = item.TryGetProperty("namespace", out var nsEl) ? nsEl.GetString() : null;
                var catalogId = item.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
                string? appName = null;
                if (item.TryGetProperty("releaseInfo", out var rel) && rel.ValueKind == JsonValueKind.Array)
                    foreach (var r in rel.EnumerateArray())
                        if (r.TryGetProperty("appId", out var a)) { appName = a.GetString(); break; }

                if (string.IsNullOrWhiteSpace(title) || ns == null || catalogId == null || appName == null) continue;
                if (list.Any(x => x.EpicAppName == appName)) continue;

                list.Add(new GameEntry
                {
                    Id = $"epic:{appName}",
                    Title = title,
                    Source = GameSource.Epic,
                    EpicNamespace = ns,
                    EpicItemId = catalogId,
                    EpicAppName = appName,
                    LaunchTarget = $"com.epicgames.launcher://apps/{ns}%3A{catalogId}%3A{appName}?action=launch&silent=true",
                    IsInstalled = false
                });
            }
        }
        catch { }
    }

    private static bool IsEpicGame(JsonElement item)
    {
        if (!item.TryGetProperty("categories", out var cats) || cats.ValueKind != JsonValueKind.Array) return false;
        bool game = false;
        foreach (var c in cats.EnumerateArray())
        {
            var path = c.TryGetProperty("path", out var p) ? p.GetString() : null;
            if (path is "addons" or "digitalextras" or "plugins") return false;
            if (path == "games") game = true;
        }
        return game;
    }

    public static List<GameEntry> Gog()
    {
        var list = new List<GameEntry>();
        var db = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "GOG.com", "Galaxy", "storage", "galaxy-2.0.db");
        if (!File.Exists(db)) return list;

        var copy = Path.Combine(Path.GetTempPath(), "hl_galaxy.db");
        try
        {
            File.Copy(db, copy, true);
            using var con = new SqliteConnection($"Data Source={copy};Mode=ReadOnly");
            con.Open();
            using var cmd = con.CreateCommand();
            cmd.CommandText =
                "SELECT DISTINCT gp.releaseKey, gp.value FROM GamePieces gp " +
                "JOIN GamePieceTypes t ON t.id = gp.gamePieceTypeId " +
                "JOIN LibraryReleases lr ON lr.releaseKey = gp.releaseKey " +
                "WHERE t.type = 'originalTitle' AND gp.releaseKey LIKE 'gog_%'";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var key = r.GetString(0);
                var id = key.Substring(4);
                string? title = null;
                try
                {
                    using var j = JsonDocument.Parse(r.GetString(1));
                    if (j.RootElement.TryGetProperty("title", out var t)) title = t.GetString();
                }
                catch { }
                if (string.IsNullOrWhiteSpace(title)) continue;
                list.Add(new GameEntry
                {
                    Id = $"gog:{id}",
                    Title = title,
                    Source = GameSource.GOG,
                    GogId = id,
                    LaunchTarget = $"goggalaxy://openGameView/{key}",
                    IsInstalled = false
                });
            }
        }
        catch { }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { File.Delete(copy); } catch { }
        }
        return list;
    }
}
