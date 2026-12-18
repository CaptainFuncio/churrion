using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public sealed record GameDetails(string? Description, string? Developer, string? Released, IReadOnlyList<string> Genres, string? Size, string? Source = null);

public static class StoreDetails
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private static Dictionary<string, GameDetails>? _cache;
    private static readonly string CacheFile = Path.Combine(AppPaths.Root, "details.json");

    private static readonly Regex Tags = new("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex Comments = new("<!--.*?-->", RegexOptions.Compiled | RegexOptions.Singleline);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);
    private static readonly Regex Markdown = new(@"[#*_>]+", RegexOptions.Compiled);
    private static readonly Regex SizeRx = new(@"(?:Almacenamiento|Storage|Espacio(?: en disco)?|Hard (?:Drive|Disk)(?: Space)?|Disco duro)\s*:?\s*(?:</strong>)?\s*([\d.,]+)\s*(GB|MB|TB)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Churrion/1.0 (game launcher)");
        return c;
    }

    private static string Key(GameEntry g) => $"{L.Current}:{g.Id}";

    public static async Task<GameDetails?> GetAsync(GameEntry g, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            LoadCache();
            if (_cache!.TryGetValue(Key(g), out var hit)) return hit;
        }
        finally { Gate.Release(); }

        GameDetails? result = null;
        try { result = await FetchAsync(g, ct); }
        catch (OperationCanceledException) { return null; }
        catch (Exception ex) { Diagnostics.Write($"Detalles {g.Title}: {ex.Message}"); }

        if (result != null)
        {
            await Gate.WaitAsync(CancellationToken.None);
            try
            {
                _cache![Key(g)] = result;
                SaveCache();
            }
            finally { Gate.Release(); }
        }
        return result;
    }

    private static async Task<GameDetails?> FetchAsync(GameEntry g, CancellationToken ct)
    {
        GameDetails? d = null;
        switch (g.Source)
        {
            case GameSource.Steam when g.SteamAppId != null:
                d = await TryAsync(() => SteamAsync(g.SteamAppId, Lang, ct));
                if (d?.Description == null && !L.English) d = Merge(d, await TryAsync(() => SteamAsync(g.SteamAppId, "english", ct)));
                break;
            case GameSource.GOG when g.GogId != null:
                d = await TryAsync(() => GogAsync(g.GogId, ct));
                break;
            case GameSource.Epic:
                if (EpicV2.CatalogInfo(g.EpicItemId) is { } epic)
                    d = new GameDetails(Clean(epic.Description), epic.Developer, null, Array.Empty<string>(), null, "Epic");
                break;
        }

        if (d?.Description == null || d.Genres.Count == 0)
        {
            if (g.Source != GameSource.Steam && await TryAsync(() => FindSteamIdAsync(g.Title, ct)) is { } id)
            {
                var steam = await TryAsync(() => SteamAsync(id, Lang, ct));
                if (steam?.Description == null && !L.English) steam = Merge(steam, await TryAsync(() => SteamAsync(id, "english", ct)));
                d = Merge(d, steam);
            }
        }

        if (d?.Description == null)
        {
            var wiki = await TryAsync(() => WikipediaAsync(g.Title, L.English ? "en" : "es", ct));
            if (wiki == null && !L.English) wiki = await TryAsync(() => WikipediaAsync(g.Title, "en", ct));
            if (wiki != null) d = Merge(d, new GameDetails(wiki, null, null, Array.Empty<string>(), null, "Wikipedia"));
        }
        return d;
    }

    private static GameDetails? Merge(GameDetails? a, GameDetails? b)
    {
        if (a == null) return b;
        if (b == null) return a;
        return new GameDetails(
            a.Description ?? b.Description,
            a.Developer ?? b.Developer,
            a.Released ?? b.Released,
            a.Genres.Count > 0 ? a.Genres : b.Genres,
            a.Size ?? b.Size,
            a.Description != null ? a.Source : b.Source);
    }

    private static async Task<T?> TryAsync<T>(Func<Task<T?>> f) where T : class
    {
        try { return await f(); }
        catch (OperationCanceledException) { throw; }
        catch { return null; }
    }

    private static string Lang => L.English ? "english" : "spanish";

    private static async Task<GameDetails?> SteamAsync(string appId, string lang, CancellationToken ct)
    {
        var json = await Http.GetStringAsync($"https://store.steampowered.com/api/appdetails?appids={appId}&l={lang}&cc=es", ct);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty(appId, out var root) ||
            !root.TryGetProperty("success", out var ok) || ok.ValueKind != JsonValueKind.True ||
            !root.TryGetProperty("data", out var d)) return null;

        var desc = Clean(Str(d, "short_description"));
        if (desc == null || desc.Length < 30) desc = Trim(Clean(Str(d, "about_the_game")), 600) ?? desc;
        string? dev = d.TryGetProperty("developers", out var devs) && devs.ValueKind == JsonValueKind.Array
            ? string.Join(", ", devs.EnumerateArray().Select(x => x.GetString()).Where(x => !string.IsNullOrWhiteSpace(x)).Take(2))
            : null;
        string? released = d.TryGetProperty("release_date", out var rd) ? Str(rd, "date") : null;
        var genres = d.TryGetProperty("genres", out var gs) && gs.ValueKind == JsonValueKind.Array
            ? gs.EnumerateArray().Select(x => Str(x, "description")).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x!).Take(4).ToList()
            : new List<string>();
        string? size = null;
        if (d.TryGetProperty("pc_requirements", out var req) && req.ValueKind == JsonValueKind.Object)
        {
            var m = SizeRx.Match((Str(req, "recommended") ?? "") + " " + (Str(req, "minimum") ?? ""));
            if (m.Success) size = $"{m.Groups[1].Value} {m.Groups[2].Value.ToUpperInvariant()}";
        }
        return new GameDetails(desc, NullIfEmpty(dev), NullIfEmpty(released), genres, size, "Steam");
    }

    private static async Task<string?> FindSteamIdAsync(string title, CancellationToken ct)
    {
        var json = await Http.GetStringAsync(
            $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(title)}&l=english&cc=ES", ct);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return null;
        var want = Normalize(title);
        foreach (var it in items.EnumerateArray())
        {
            if (Str(it, "type") is { } type && type != "app") continue;
            if (Normalize(Str(it, "name") ?? "") != want) continue;
            if (it.TryGetProperty("id", out var id)) return id.ValueKind == JsonValueKind.Number ? id.GetInt64().ToString() : id.GetString();
        }
        return null;
    }

    private static async Task<GameDetails?> GogAsync(string gogId, CancellationToken ct)
    {
        var locale = L.English ? "en-US" : "es-ES";
        var json = await Http.GetStringAsync($"https://api.gog.com/products/{gogId}?expand=description&locale={locale}", ct);
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        string? desc = r.TryGetProperty("description", out var d) ? Clean(Str(d, "lead")) ?? Trim(Clean(Str(d, "full")), 600) : null;
        var released = Str(r, "release_date");
        if (released != null && DateTime.TryParse(released, out var dt)) released = dt.ToString("d MMM yyyy");
        return new GameDetails(desc, null, released, Array.Empty<string>(), null, "GOG");
    }

    private static async Task<string?> WikipediaAsync(string title, string lang, CancellationToken ct)
    {
        var hint = lang == "es" ? "videojuego" : "video game";
        var search = await Http.GetStringAsync(
            $"https://{lang}.wikipedia.org/w/api.php?action=query&list=search&format=json&srlimit=3&srsearch={Uri.EscapeDataString(title + " " + hint)}", ct);
        using var sdoc = JsonDocument.Parse(search);
        if (!sdoc.RootElement.TryGetProperty("query", out var q) || !q.TryGetProperty("search", out var hits)) return null;
        var want = Normalize(title);
        foreach (var hit in hits.EnumerateArray())
        {
            var page = Str(hit, "title");
            if (page == null) continue;
            var norm = Normalize(Regex.Replace(page, @"\s*\(.*?\)\s*$", ""));
            if (norm != want) continue;
            var summary = await Http.GetStringAsync($"https://{lang}.wikipedia.org/api/rest_v1/page/summary/{Uri.EscapeDataString(page.Replace(' ', '_'))}", ct);
            using var doc = JsonDocument.Parse(summary);
            if (Str(doc.RootElement, "type") == "disambiguation") continue;
            return Trim(Clean(Str(doc.RootElement, "extract")), 600);
        }
        return null;
    }

    private static string Normalize(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormD))
        {
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        }
        return sb.ToString();
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    private static string? Trim(string? s, int max)
    {
        if (s == null || s.Length <= max) return s;
        var cut = s.LastIndexOf(". ", max, StringComparison.Ordinal);
        return cut > max / 2 ? s[..(cut + 1)] : s[..max].TrimEnd() + "…";
    }

    private static string? Clean(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return null;
        var text = Comments.Replace(html, " ");
        text = WebUtility.HtmlDecode(Tags.Replace(text.Replace("<br>", " ").Replace("<br/>", " ").Replace("<br />", " "), " "));
        text = Markdown.Replace(text, " ");
        text = Spaces.Replace(text, " ").Trim();
        return text.Length == 0 ? null : text;
    }

    private static void LoadCache()
    {
        if (_cache != null) return;
        try
        {
            _cache = File.Exists(CacheFile)
                ? JsonSerializer.Deserialize<Dictionary<string, GameDetails>>(File.ReadAllText(CacheFile)) ?? new()
                : new();
        }
        catch { _cache = new(); }
    }

    private static void SaveCache()
    {
        try { File.WriteAllText(CacheFile, JsonSerializer.Serialize(_cache)); }
        catch { }
    }
}
