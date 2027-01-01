using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Media.Imaging;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public enum ArtKind { Hero, Logo, Cover }

public class ArtService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private readonly SteamGridDbClient _sgdb;
    private readonly Dictionary<string, BitmapImage> _mem = new();
    private readonly Queue<string> _memOrder = new();
    private const int MemLimit = 16;
    private readonly Dictionary<string, LinkedListNode<(string Key, BitmapImage Img)>> _covers = new();
    private readonly LinkedList<(string Key, BitmapImage Img)> _coverOrder = new();
    private const int CoverLimit = 150;

    public ArtService(AppSettings settings) => _sgdb = new SteamGridDbClient(settings);

    public SteamGridDbClient Sgdb => _sgdb;
    public bool SgdbHasKey => _sgdb.HasKey;

    public void Invalidate(GameEntry game)
    {
        _sgdb.Forget(game.Id);
        var safe = Safe(game.Id);
        foreach (var kind in Enum.GetValues<ArtKind>())
        {
            var key = $"{safe}_{kind}";
            _mem.Remove(key);
            ForgetCover(key);
            TryDelete(Path.Combine(AppPaths.Art, key + ".img"));
            TryDelete(Path.Combine(AppPaths.Art, key + ".none"));
        }
    }

    public async Task<bool> SetCustomAsync(GameEntry game, ArtKind kind, string url)
    {
        try
        {
            var bytes = await Http.GetByteArrayAsync(url);
            if (bytes.Length == 0) return false;
            var safe = Safe(game.Id);
            DeleteCustom(safe, kind);
            var ext = Path.GetExtension(new Uri(url).AbsolutePath).ToLowerInvariant();
            if (ext is not (".png" or ".jpg" or ".jpeg")) ext = ".png";
            await File.WriteAllBytesAsync(Path.Combine(AppPaths.CustomArt, CustomName(safe, kind) + ext), bytes);
            Invalidate(game);
            return true;
        }
        catch { return false; }
    }

    public void ResetCustom(GameEntry game, ArtKind kind)
    {
        DeleteCustom(Safe(game.Id), kind);
        Invalidate(game);
    }

    public void ResetCustom(GameEntry game)
    {
        var safe = Safe(game.Id);
        foreach (var kind in Enum.GetValues<ArtKind>()) DeleteCustom(safe, kind);
        Invalidate(game);
    }

    private static string CustomName(string safe, ArtKind kind) => kind switch
    {
        ArtKind.Logo => safe + "_logo",
        ArtKind.Cover => safe + "_cover",
        _ => safe
    };

    private static void DeleteCustom(string safe, ArtKind kind)
    {
        foreach (var ext in new[] { ".jpg", ".jpeg", ".png", ".webp" })
            TryDelete(Path.Combine(AppPaths.CustomArt, CustomName(safe, kind) + ext));
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { }
    }
    public string SgdbStatus => _sgdb.Status;

    public async Task<BitmapImage?> GetAsync(GameEntry game, ArtKind kind, CancellationToken ct)
    {
        var safe = Safe(game.Id);
        var key = $"{safe}_{kind}";
        if (_mem.TryGetValue(key, out var hit)) return hit;
        if (kind == ArtKind.Cover && CachedCover(key) is { } coverHit) return coverHit;

        var custom = FindCustom(safe, kind);
        if (custom != null)
        {
            var img = await Task.Run(() => Load(custom, kind), ct);
            if (img != null) return Remember(key, img, kind);
        }

        var cached = Path.Combine(AppPaths.Art, key + ".img");
        var none = Path.Combine(AppPaths.Art, key + ".none");
        if (File.Exists(cached))
        {
            var img = await Task.Run(() => Load(cached, kind), ct);
            if (img != null) return Remember(key, img, kind);
        }
        if (File.Exists(none))
        {
            var triedSgdb = File.ReadAllText(none).Trim() == "sgdb";
            if (triedSgdb || !_sgdb.Enabled) return null;
        }

        var primary = SteamUrls(game, kind, fallback: false);
        var fallback = SteamUrls(game, kind, fallback: true);
        if (primary.Count == 0 && fallback.Count == 0 && !_sgdb.Enabled) return null;

        bool definitive = true;
        bool sgdbTried = false;

        var r = await TryUrlsAsync(primary, cached, kind, ct);
        if (r.Img != null) return Remember(key, r.Img, kind);
        definitive &= r.Definitive;

        if (game.Source == GameSource.Steam && !string.IsNullOrEmpty(game.SteamAppId))
        {
            var hashed = await SteamAssetUrlsAsync(game.SteamAppId, kind, ct);
            if (hashed.Count > 0)
            {
                var h = await TryUrlsAsync(hashed, cached, kind, ct);
                Diagnostics.Write($"Steam arte {game.SteamAppId} {kind}: {(h.Img != null ? "oficial" : "no disponible")} · {hashed[0]}");
                if (h.Img != null) return Remember(key, h.Img, kind);
                definitive &= h.Definitive;
            }
        }

        if (_sgdb.Enabled)
        {
            sgdbTried = true;
            try
            {
                var url = await _sgdb.FindImageUrlAsync(game, kind, ct);
                if (url != null)
                {
                    var s = await TryUrlsAsync(new[] { url }, cached, kind, ct);
                    if (s.Img != null) return Remember(key, s.Img, kind);
                    definitive &= s.Definitive;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                definitive = false;
                System.Diagnostics.Debug.WriteLine($"SteamGridDB: {ex.Message}");
            }
        }

        var f = await TryUrlsAsync(fallback, cached, kind, ct);
        if (f.Img != null) return Remember(key, f.Img, kind);
        definitive &= f.Definitive;

        if (definitive)
        {
            try { File.WriteAllText(none, sgdbTried ? "sgdb" : ""); } catch { }
        }
        return null;
    }

    public void TrimMemory()
    {
        _mem.Clear();
        _memOrder.Clear();
        _covers.Clear();
        _coverOrder.Clear();
    }

    public void ClearCache()
    {
        _mem.Clear();
        _memOrder.Clear();
        _covers.Clear();
        _coverOrder.Clear();
        _sgdb.Reset();
        foreach (var pattern in new[] { "*.img", "*.none" })
            foreach (var f in Directory.EnumerateFiles(AppPaths.Art, pattern))
                try { File.Delete(f); } catch { }
    }

    private static async Task<(BitmapImage? Img, bool Definitive)> TryUrlsAsync(
        IEnumerable<string> urls, string dest, ArtKind kind, CancellationToken ct)
    {
        bool definitive = true;
        foreach (var url in urls)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var resp = await Http.GetAsync(url, ct);
                if (!resp.IsSuccessStatusCode)
                {
                    if ((int)resp.StatusCode >= 500 || (int)resp.StatusCode == 429) definitive = false;
                    continue;
                }

                var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
                await File.WriteAllBytesAsync(dest, bytes, ct);
                var img = await Task.Run(() => Load(dest, kind), ct);
                if (img != null) return (img, true);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { definitive = false; }
        }
        return (null, definitive);
    }

    private static readonly Dictionary<string, Dictionary<string, string>?> SteamAssets = new();

    private static async Task<List<string>> SteamAssetUrlsAsync(string appId, ArtKind kind, CancellationToken ct)
    {
        var urls = new List<string>();
        if (!SteamAssets.TryGetValue(appId, out var assets))
        {
            assets = await FetchSteamAssetsAsync(appId, ct);
            SteamAssets[appId] = assets;
        }
        if (assets == null || !assets.TryGetValue("asset_url_format", out var format)) return urls;
        var slot = format.Contains("${FILENAME}") ? "${FILENAME}" : format.Contains("%s") ? "%s" : null;
        if (slot == null) return urls;
        const string root = "https://shared.akamai.steamstatic.com/store_item_assets/";
        var files = kind switch
        {
            ArtKind.Hero => new[] { assets.GetValueOrDefault("library_hero_2x"), assets.GetValueOrDefault("library_hero") },
            ArtKind.Logo => new[] { assets.GetValueOrDefault("library_logo"), assets.GetValueOrDefault("library_logo_2x") },
            _ => new[] { assets.GetValueOrDefault("library_capsule_2x"), assets.GetValueOrDefault("library_capsule") }
        };
        foreach (var file in files)
            if (!string.IsNullOrEmpty(file))
            {
                var url = root + format.Replace(slot, file);
                if (!urls.Contains(url)) urls.Add(url);
            }
        return urls;
    }

    private static async Task<Dictionary<string, string>?> FetchSteamAssetsAsync(string appId, CancellationToken ct)
    {
        if (!int.TryParse(appId, out var id)) return null;
        try
        {
            var input = "{\"ids\":[{\"appid\":" + id + "}],\"context\":{\"language\":\"english\",\"country_code\":\"US\"},\"data_request\":{\"include_assets\":true}}";
            var url = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(input);
            using var resp = await Http.GetAsync(url, ct);
            if (!resp.IsSuccessStatusCode)
            {
                Diagnostics.Write($"Steam arte {appId}: HTTP {(int)resp.StatusCode}");
                return null;
            }
            var body = await resp.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("response", out var r) || !r.TryGetProperty("store_items", out var items) ||
                items.ValueKind != JsonValueKind.Array || items.GetArrayLength() == 0 ||
                !items[0].TryGetProperty("assets", out var a) || a.ValueKind != JsonValueKind.Object)
            {
                Diagnostics.Write($"Steam arte {appId}: sin assets · {body[..Math.Min(300, body.Length)]}");
                return null;
            }
            var map = new Dictionary<string, string>();
            foreach (var p in a.EnumerateObject())
                if (p.Value.ValueKind == JsonValueKind.String) map[p.Name] = p.Value.GetString() ?? "";
            Diagnostics.Write($"Steam arte {appId}: {string.Join(", ", map.Select(kv => kv.Key + "=" + kv.Value))}");
            return map;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            Diagnostics.Write($"Steam arte {appId}: {ex.Message}");
            return null;
        }
    }

    private static List<string> SteamUrls(GameEntry g, ArtKind kind, bool fallback)
    {
        var list = new List<string>();
        if (g.Source != GameSource.Steam || string.IsNullOrEmpty(g.SteamAppId)) return list;

        var id = g.SteamAppId;
        const string cf = "https://cdn.cloudflare.steamstatic.com/steam/apps";
        const string ak = "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps";

        if (kind == ArtKind.Hero)
        {
            if (fallback) list.Add($"{cf}/{id}/header.jpg");
            else { list.Add($"{cf}/{id}/library_hero.jpg"); list.Add($"{ak}/{id}/library_hero.jpg"); }
        }
        else if (kind == ArtKind.Logo)
        {
            if (!fallback)
            {
                list.Add($"{cf}/{id}/logo.png");
                list.Add($"{ak}/{id}/logo.png");
            }
        }
        else if (!fallback)
        {
            list.Add($"{cf}/{id}/library_600x900.jpg");
            list.Add($"{ak}/{id}/library_600x900.jpg");
        }
        return list;
    }

    private static string? FindCustom(string safeId, ArtKind kind)
    {
        var name = kind switch
        {
            ArtKind.Logo => safeId + "_logo",
            ArtKind.Cover => safeId + "_cover",
            _ => safeId
        };
        foreach (var ext in new[] { ".jpg", ".jpeg", ".png", ".webp" })
        {
            var p = Path.Combine(AppPaths.CustomArt, name + ext);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    public async Task<BitmapImage?> GetBannerAsync(GameEntry game, CancellationToken ct)
    {
        var safe = Safe(game.Id);
        var cached = Path.Combine(AppPaths.Art, $"{safe}_{ArtKind.Hero}.img");
        var path = FindCustom(safe, ArtKind.Hero);
        if (path == null && !File.Exists(cached) && await GetAsync(game, ArtKind.Hero, ct) == null) return null;
        path ??= File.Exists(cached) ? cached : null;
        return path == null ? null : await Task.Run(() => Load(path, ArtKind.Hero, 640), ct);
    }

    private static BitmapImage? Load(string path, ArtKind kind, int? width = null)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.IgnoreImageCache;
            bmp.UriSource = new Uri(path);
            bmp.DecodePixelWidth = width ?? kind switch { ArtKind.Hero => 1920, ArtKind.Logo => 560, _ => 300 };
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch
        {
            try { if (path.EndsWith(".img")) File.Delete(path); } catch { }
            return null;
        }
    }

    public BitmapImage? PeekCover(GameEntry game) => CachedCover($"{Safe(game.Id)}_{ArtKind.Cover}");

    private BitmapImage? CachedCover(string key)
    {
        if (!_covers.TryGetValue(key, out var node)) return null;
        _coverOrder.Remove(node);
        _coverOrder.AddFirst(node);
        return node.Value.Img;
    }

    private void ForgetCover(string key)
    {
        if (!_covers.Remove(key, out var node)) return;
        _coverOrder.Remove(node);
    }

    private BitmapImage Remember(string key, BitmapImage img, ArtKind kind)
    {
        if (kind == ArtKind.Cover)
        {
            ForgetCover(key);
            _covers[key] = _coverOrder.AddFirst((key, img));
            while (_coverOrder.Count > CoverLimit)
            {
                var last = _coverOrder.Last!;
                _coverOrder.RemoveLast();
                _covers.Remove(last.Value.Key);
            }
            return img;
        }
        _mem[key] = img;
        _memOrder.Enqueue(key);
        while (_memOrder.Count > MemLimit)
            _mem.Remove(_memOrder.Dequeue());
        return img;
    }

    private static string Safe(string id)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) id = id.Replace(c, '_');
        return id;
    }
}
