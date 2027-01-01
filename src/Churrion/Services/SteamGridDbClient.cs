using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public record SgdbImage(string Url, string Thumb, int Width, int Height);
public record SgdbGame(int Id, string Name, string? Year);

public class SteamGridDbClient
{
    private static readonly HttpClient Http = new()
    {
        BaseAddress = new Uri("https://www.steamgriddb.com/api/v2/"),
        Timeout = TimeSpan.FromSeconds(15)
    };

    private readonly AppSettings _settings;
    private readonly Dictionary<string, int?> _gameIds = new();

    public void Forget(string gameId) => _gameIds.Remove(gameId);
    private bool _authFailed;

    public SteamGridDbClient(AppSettings settings) => _settings = settings;

    public Func<string, int?>? GameIdOverride { get; set; }

    private static string TypeOf(ArtKind kind) => kind switch { ArtKind.Hero => "heroes", ArtKind.Logo => "logos", _ => "grids" };
    private static string? QueryOf(ArtKind kind) => kind == ArtKind.Cover ? "dimensions=600x900,342x482,660x930" : null;

    private const int MaxResults = 30;

    public async Task<List<SgdbGame>> SearchAsync(string term, CancellationToken ct = default)
    {
        var list = new List<SgdbGame>();
        var clean = System.Text.RegularExpressions.Regex.Replace(CleanTitle(term), @"\s+", " ");
        if (!Enabled || clean.Length == 0)
        {
            Diagnostics.Write($"SteamGridDB búsqueda «{clean}»: {(Enabled ? "vacía" : Status)}");
            return list;
        }
        var direct = System.Text.RegularExpressions.Regex.Match(term, @"^\s*(\d{5,})\s*$|steamgriddb\.com/game/(\d+)");
        if (direct.Success && int.TryParse(direct.Groups[1].Success ? direct.Groups[1].Value : direct.Groups[2].Value, out var sgdbId))
        {
            if (await GameByIdAsync(sgdbId, ct) is { } byId) list.Add(byId);
            Diagnostics.Write($"SteamGridDB búsqueda por id {sgdbId}: {(list.Count > 0 ? list[0].Name : "no existe")}");
            return list;
        }
        var words = clean.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var terms = new List<string> { clean };
        for (int skip = 1; skip < words.Length - 1 && terms.Count < 3; skip++)
            terms.Add(string.Join(' ', words.Skip(skip)));
        var first = new List<SgdbGame>();
        var rest = new List<SgdbGame>();
        foreach (var t in terms)
        {
            using var doc = await GetAsync($"search/autocomplete/{Uri.EscapeDataString(t)}", ct);
            if (doc == null || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) continue;
            foreach (var el in data.EnumerateArray())
                if (ParseGame(el) is { } g && !first.Concat(rest).Any(x => x.Id == g.Id))
                    (Normalize(g.Name).Contains(Normalize(clean)) || Normalize(clean).Contains(Normalize(g.Name)) ? first : rest).Add(g);
        }
        list.AddRange(first.Concat(rest).Take(MaxResults));
        Diagnostics.Write($"SteamGridDB búsqueda «{clean}» ({terms.Count} consultas): {list.Count} resultados ({string.Join(", ", list.Take(8).Select(g => g.Name))})");
        return list;
    }

    public async Task<SgdbGame?> GameBySteamAsync(string appId, CancellationToken ct = default)
    {
        if (!Enabled || string.IsNullOrEmpty(appId)) return null;
        using var doc = await GetAsync($"games/steam/{Uri.EscapeDataString(appId)}", ct);
        var game = doc != null && doc.RootElement.TryGetProperty("data", out var data) ? ParseGame(data) : null;
        Diagnostics.Write($"SteamGridDB Steam {appId}: {game?.Name ?? "sin juego"} ({game?.Id})");
        return game;
    }

    public async Task<SgdbGame?> GameByIdAsync(int id, CancellationToken ct = default)
    {
        if (!Enabled) return null;
        using var doc = await GetAsync($"games/id/{id}", ct);
        return doc != null && doc.RootElement.TryGetProperty("data", out var data) ? ParseGame(data) : null;
    }

    private static SgdbGame? ParseGame(JsonElement el)
    {
        if (el.ValueKind != JsonValueKind.Object || !el.TryGetProperty("id", out var idEl) || !idEl.TryGetInt32(out var id)) return null;
        var name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        string? year = null;
        if (el.TryGetProperty("release_date", out var rd) && rd.TryGetInt64(out var unix) && unix > 0)
            year = DateTimeOffset.FromUnixTimeSeconds(unix).Year.ToString();
        return new SgdbGame(id, name, year);
    }

    public async Task<List<SgdbImage>> ListAsync(GameEntry g, ArtKind kind, CancellationToken ct = default)
    {
        if (!Enabled) return new();
        var type = TypeOf(kind);
        var query = QueryOf(kind);
        var forced = GameIdOverride?.Invoke(g.Id);

        string path;
        if (forced is int fid) path = $"{type}/game/{fid}";
        else if (g.Source == GameSource.Steam && !string.IsNullOrEmpty(g.SteamAppId)) path = $"{type}/steam/{g.SteamAppId}";
        else
        {
            var id = await ResolveGameIdAsync(g, ct);
            if (id == null) return new();
            path = $"{type}/game/{id}";
        }

        var list = await ListCoreAsync(query == null ? path : $"{path}?{query}", ct);
        if (list.Count == 0 && query != null) list = await ListCoreAsync(path, ct);
        if (list.Count == 0 && forced == null && g.Source == GameSource.Steam)
        {
            var id = await ResolveGameIdAsync(g, ct);
            if (id != null) list = await ListCoreAsync($"{type}/game/{id}", ct);
        }
        return list;
    }

    private async Task<List<SgdbImage>> ListCoreAsync(string path, CancellationToken ct)
    {
        var list = new List<SgdbImage>();
        using var doc = await GetAsync(path, ct);
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return list;
        foreach (var el in data.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;
            if (!el.TryGetProperty("url", out var u) || u.GetString() is not { } url || !IsSupported(url)) continue;
            var thumb = el.TryGetProperty("thumb", out var t) && t.GetString() is { Length: > 0 } th ? th : url;
            int w = el.TryGetProperty("width", out var we) && we.TryGetInt32(out var wi) ? wi : 0;
            int h = el.TryGetProperty("height", out var he) && he.TryGetInt32(out var hi) ? hi : 0;
            list.Add(new SgdbImage(url, thumb, w, h));
        }
        return list;
    }

    private string? Key
    {
        get
        {
            var k = _settings.SteamGridDbApiKey?.Trim();
            if (string.IsNullOrEmpty(k))
                k = Environment.GetEnvironmentVariable("STEAMGRIDDB_API_KEY")?.Trim();
            return string.IsNullOrEmpty(k) ? null : k;
        }
    }

    public bool HasKey => Key != null;
    public bool Enabled => HasKey && !_authFailed;
    public string Status => !HasKey ? L.T("Sin clave") : _authFailed ? L.T("Clave no válida") : L.T("Activo");

    public void Reset()
    {
        _authFailed = false;
        _gameIds.Clear();
    }

    public async Task<string?> FindImageUrlAsync(GameEntry g, ArtKind kind, CancellationToken ct)
    {
        if (!Enabled) return null;
        var type = TypeOf(kind);
        var query = QueryOf(kind);

        if (GameIdOverride?.Invoke(g.Id) is int forced)
            return await PickAsync($"{type}/game/{forced}", kind, query, ct);

        if (g.Source == GameSource.Steam && !string.IsNullOrEmpty(g.SteamAppId))
        {
            var url = await PickAsync($"{type}/steam/{g.SteamAppId}", kind, query, ct);
            if (url != null) return url;
        }

        var gameId = await ResolveGameIdAsync(g, ct);
        return gameId == null ? null : await PickAsync($"{type}/game/{gameId}", kind, query, ct);
    }

    private async Task<int?> ResolveGameIdAsync(GameEntry g, CancellationToken ct)
    {
        if (_gameIds.TryGetValue(g.Id, out var cached)) return cached;

        var term = CleanTitle(GameEntry.Pretty(g.Title));
        if (term.Length == 0) return null;

        int? id = null;
        using var doc = await GetAsync($"search/autocomplete/{Uri.EscapeDataString(term)}", ct);
        if (doc != null &&
            doc.RootElement.TryGetProperty("data", out var data) &&
            data.ValueKind == JsonValueKind.Array)
        {
            var wanted = Normalize(g.Title);
            int? first = null;
            foreach (var el in data.EnumerateArray())
            {
                if (!el.TryGetProperty("id", out var idEl) || !idEl.TryGetInt32(out var gid)) continue;
                first ??= gid;
                var name = el.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (Normalize(name) == wanted) { id = gid; break; }
            }
            id ??= first;
        }

        _gameIds[g.Id] = id;
        return id;
    }

    private async Task<string?> PickAsync(string path, ArtKind kind, string? query, CancellationToken ct)
    {
        if (query != null)
        {
            var filtered = await PickCoreAsync($"{path}?{query}", kind, ct);
            if (filtered != null) return filtered;
        }
        return await PickCoreAsync(path, kind, ct);
    }

    private async Task<string?> PickCoreAsync(string path, ArtKind kind, CancellationToken ct)
    {
        using var doc = await GetAsync(path, ct);
        if (doc == null ||
            !doc.RootElement.TryGetProperty("data", out var data) ||
            data.ValueKind != JsonValueKind.Array)
            return null;

        var items = new List<(string Url, int W, int H)>();
        Collect(data, items);
        if (items.Count == 0) return null;

        if (kind == ArtKind.Logo) return items[0].Url;

        if (kind == ArtKind.Cover)
        {
            foreach (var it in items)
                if (it.H > 0 && (double)it.W / it.H is >= 0.6 and <= 0.75) return it.Url;
            return null;
        }

        foreach (var it in items)
            if (it.H > 0 && (double)it.W / it.H >= 2.4 && it.W >= 1600) return it.Url;
        foreach (var it in items)
            if (it.H > 0 && (double)it.W / it.H >= 2.0) return it.Url;
        return items[0].Url;
    }

    private static void Collect(JsonElement array, List<(string, int, int)> into)
    {
        foreach (var el in array.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object) continue;

            if (el.TryGetProperty("url", out var u) && u.GetString() is { } url && IsSupported(url))
            {
                int w = el.TryGetProperty("width", out var we) && we.TryGetInt32(out var wi) ? wi : 0;
                int h = el.TryGetProperty("height", out var he) && he.TryGetInt32(out var hi) ? hi : 0;
                into.Add((url, w, h));
            }
            else if (el.TryGetProperty("data", out var inner) && inner.ValueKind == JsonValueKind.Array)
            {
                Collect(inner, into);
            }
        }
    }

    private static bool IsSupported(string url)
    {
        try
        {
            var p = new Uri(url).AbsolutePath.ToLowerInvariant();
            return p.EndsWith(".png") || p.EndsWith(".jpg") || p.EndsWith(".jpeg");
        }
        catch { return false; }
    }

    private async Task<JsonDocument?> GetAsync(string path, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Key);

        using var resp = await Http.SendAsync(req, ct);
        if (resp.StatusCode is System.Net.HttpStatusCode.NotFound or System.Net.HttpStatusCode.BadRequest)
            return null;
        if (resp.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden)
        {
            _authFailed = true;
            throw new HttpRequestException("SteamGridDB: clave no válida");
        }
        resp.EnsureSuccessStatusCode();
        return JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
    }

    private static string CleanTitle(string title)
    {
        foreach (var c in new[] { '™', '®', '©', '/', '\\', '?', '#', ':' })
            title = title.Replace(c, ' ');
        return title.Trim();
    }

    private static string Normalize(string s) =>
        new(s.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
