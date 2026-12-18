using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public static class XboxAccount
{
    private const string ClientId = "00000000441cc96b";
    private const string Scope = "service::user.auth.xboxlive.com::MBI_SSL";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private static string CachePath => Path.Combine(AppPaths.Root, "owned_xbox.json");

    public record DeviceCode(string UserCode, string Code, string Url, string QrUrl, int Interval, DateTime Expires);
    public record Session(string Uhs, string Token, string Xuid, string? Gamertag, string Refresh);
    private record CachedTitle(string Id, string Title, string? ProductId, DateTime? LastPlayed);

    public static string LastReport { get; private set; } = "";

    private static FormUrlEncodedContent Form(params (string Key, string Value)[] values) =>
        new(values.Select(v => new KeyValuePair<string, string>(v.Key, v.Value)));

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static async Task<DeviceCode?> StartAsync(CancellationToken ct)
    {
        try
        {
            using var resp = await Http.PostAsync("https://login.live.com/oauth20_connect.srf",
                Form(("client_id", ClientId), ("scope", Scope), ("response_type", "device_code")), ct);
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            var r = doc.RootElement;
            var user = Str(r, "user_code");
            var code = Str(r, "device_code");
            if (user == null || code == null)
            {
                LastReport = $"Xbox código: {(int)resp.StatusCode} {Str(r, "error")}";
                return null;
            }
            int interval = r.TryGetProperty("interval", out var i) && i.TryGetInt32(out var iv) ? iv : 5;
            int expires = r.TryGetProperty("expires_in", out var x) && x.TryGetInt32(out var xv) ? xv : 900;
            var url = Str(r, "verification_uri") ?? "https://www.microsoft.com/link";
            return new DeviceCode(user, code, url, $"https://login.live.com/oauth20_remoteconnect.srf?otc={Uri.EscapeDataString(user)}",
                interval, DateTime.UtcNow.AddSeconds(expires));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LastReport = $"Xbox código: {ex.Message}";
            return null;
        }
    }

    public static async Task<string?> WaitAsync(DeviceCode code, CancellationToken ct)
    {
        int delay = Math.Max(2, code.Interval);
        while (DateTime.UtcNow < code.Expires)
        {
            await Task.Delay(TimeSpan.FromSeconds(delay), ct);
            try
            {
                using var resp = await Http.PostAsync("https://login.live.com/oauth20_token.srf",
                    Form(("client_id", ClientId), ("device_code", code.Code), ("grant_type", "urn:ietf:params:oauth:grant-type:device_code")), ct);
                using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
                if (Str(doc.RootElement, "refresh_token") is { } refresh) return refresh;
                var error = Str(doc.RootElement, "error");
                if (error == "authorization_pending") continue;
                if (error == "slow_down") { delay += 5; continue; }
                LastReport = $"Xbox inicio de sesión: {error}";
                return null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                LastReport = $"Xbox inicio de sesión: {ex.Message}";
            }
        }
        return null;
    }

    public static async Task<Session?> SessionAsync(string refresh, CancellationToken ct)
    {
        try
        {
            using var tokenResp = await Http.PostAsync("https://login.live.com/oauth20_token.srf",
                Form(("client_id", ClientId), ("grant_type", "refresh_token"), ("refresh_token", refresh), ("scope", Scope)), ct);
            using var tokenDoc = JsonDocument.Parse(await tokenResp.Content.ReadAsStringAsync(ct));
            var access = Str(tokenDoc.RootElement, "access_token");
            if (access == null)
            {
                LastReport = $"Xbox sesión: {Str(tokenDoc.RootElement, "error")}";
                return null;
            }
            var newRefresh = Str(tokenDoc.RootElement, "refresh_token") ?? refresh;

            string? userToken = null;
            foreach (var prefix in new[] { "t=", "d=", "" })
            {
                userToken = await UserTokenAsync(prefix + access, ct);
                if (userToken != null) break;
            }
            if (userToken == null)
            {
                LastReport = "Xbox sesión: token de usuario rechazado";
                return null;
            }

            var body = JsonSerializer.Serialize(new
            {
                RelyingParty = "http://xboxlive.com",
                TokenType = "JWT",
                Properties = new { UserTokens = new[] { userToken }, SandboxId = "RETAIL" }
            });
            using var xsts = await PostJsonAsync("https://xsts.auth.xboxlive.com/xsts/authorize", body, ct);
            using var xdoc = JsonDocument.Parse(await xsts.Content.ReadAsStringAsync(ct));
            var token = Str(xdoc.RootElement, "Token");
            if (token == null || !xdoc.RootElement.TryGetProperty("DisplayClaims", out var claims) ||
                !claims.TryGetProperty("xui", out var xui) || xui.GetArrayLength() == 0)
            {
                LastReport = $"Xbox XSTS: {(int)xsts.StatusCode} {(xdoc.RootElement.TryGetProperty("XErr", out var xe) ? xe.ToString() : "")}";
                return null;
            }
            var who = xui[0];
            var uhs = Str(who, "uhs");
            var xuid = Str(who, "xid");
            if (uhs == null || xuid == null)
            {
                LastReport = "Xbox XSTS: sin identificador de usuario";
                return null;
            }
            return new Session(uhs, token, xuid, Str(who, "gtg"), newRefresh);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LastReport = $"Xbox sesión: {ex.Message}";
            return null;
        }
    }

    private static async Task<HttpResponseMessage> PostJsonAsync(string url, string json, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        req.Headers.Add("x-xbl-contract-version", "1");
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return await Http.SendAsync(req, ct);
    }

    private static async Task<string?> UserTokenAsync(string ticket, CancellationToken ct)
    {
        var body = JsonSerializer.Serialize(new
        {
            RelyingParty = "http://auth.xboxlive.com",
            TokenType = "JWT",
            Properties = new { AuthMethod = "RPS", SiteName = "user.auth.xboxlive.com", RpsTicket = ticket }
        });
        using var resp = await PostJsonAsync("https://user.auth.xboxlive.com/user/authenticate", body, ct);
        if (!resp.IsSuccessStatusCode) return null;
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
        return Str(doc.RootElement, "Token");
    }

    public static async Task<List<GameEntry>?> TitlesAsync(Session s, CancellationToken ct)
    {
        try
        {
            var lang = L.Current == "en" ? "en-US" : "es-ES";
            using var req = new HttpRequestMessage(HttpMethod.Get,
                $"https://titlehub.xboxlive.com/users/xuid({s.Xuid})/titles/titlehistory/decoration/detail,image?maxItems=5000");
            req.Headers.TryAddWithoutValidation("Authorization", $"XBL3.0 x={s.Uhs};{s.Token}");
            req.Headers.Add("x-xbl-contract-version", "2");
            req.Headers.Add("Accept-Language", lang);
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            using var resp = await Http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                LastReport = $"Xbox juegos: {(int)resp.StatusCode}";
                return null;
            }
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct));
            if (!doc.RootElement.TryGetProperty("titles", out var titles) || titles.ValueKind != JsonValueKind.Array) return new();

            var list = new List<GameEntry>();
            int seen = 0;
            foreach (var t in titles.EnumerateArray())
            {
                seen++;
                if (Str(t, "type") is { } type && type != "Game") continue;
                if (!t.TryGetProperty("devices", out var devices) || devices.ValueKind != JsonValueKind.Array ||
                    !devices.EnumerateArray().Any(d => d.ValueKind == JsonValueKind.String && d.GetString() == "PC")) continue;
                var pfn = Str(t, "pfn");
                var name = Str(t, "name");
                if (string.IsNullOrEmpty(pfn) || string.IsNullOrEmpty(name)) continue;

                string? product = Str(t, "productId");
                if (product == null && t.TryGetProperty("detail", out var detail) && detail.ValueKind == JsonValueKind.Object)
                {
                    product = Str(detail, "productId");
                    if (product == null && detail.TryGetProperty("availabilities", out var av) && av.ValueKind == JsonValueKind.Array)
                        product = av.EnumerateArray().Select(a => Str(a, "ProductId")).FirstOrDefault(p => p != null);
                }
                DateTime? last = null;
                if (t.TryGetProperty("titleHistory", out var hist) && Str(hist, "lastTimePlayed") is { } lp &&
                    DateTime.TryParse(lp, null, System.Globalization.DateTimeStyles.AdjustToUniversal, out var when))
                    last = when.ToLocalTime();

                list.Add(Entry(pfn, name, product, last));
            }
            LastReport = $"Xbox juegos: {list.Count} de PC entre {seen}";
            return list;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LastReport = $"Xbox juegos: {ex.Message}";
            return null;
        }
    }

    private static GameEntry Entry(string pfn, string title, string? product, DateTime? last) => new()
    {
        Id = "xbox:" + pfn,
        Title = title,
        Source = GameSource.Xbox,
        XboxProductId = product,
        LastPlayed = last,
        IsInstalled = false
    };

    public static void SaveCache(List<GameEntry> games)
    {
        try
        {
            var data = games.Select(g => new CachedTitle(g.Id, g.Title, g.XboxProductId, g.LastPlayed)).ToList();
            File.WriteAllText(CachePath, JsonSerializer.Serialize(data));
        }
        catch { }
    }

    public static List<GameEntry> LoadCache()
    {
        try
        {
            if (!File.Exists(CachePath)) return new();
            var data = JsonSerializer.Deserialize<List<CachedTitle>>(File.ReadAllText(CachePath)) ?? new();
            return data.Where(d => d.Id.StartsWith("xbox:")).Select(d => Entry(d.Id[5..], d.Title, d.ProductId, d.LastPlayed)).ToList();
        }
        catch { return new(); }
    }

    public static void ClearCache()
    {
        try { File.Delete(CachePath); } catch { }
    }

    private static string GamePassPath => Path.Combine(AppPaths.Root, "gamepass_pc.json");

    public static async Task<HashSet<string>> GamePassAsync(bool network)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool fresh = File.Exists(GamePassPath) && DateTime.Now - File.GetLastWriteTime(GamePassPath) < TimeSpan.FromHours(20);
        if (network && !fresh)
        {
            try
            {
                var market = L.Current == "en" ? "US" : "ES";
                var lang = L.Current == "en" ? "en-us" : "es-es";
                var json = await Http.GetStringAsync($"https://catalog.gamepass.com/sigls/v2?id=fdd9e2a7-0fee-49f6-ad69-4354098401ff&language={lang}&market={market}");
                using var doc = JsonDocument.Parse(json);
                foreach (var e in doc.RootElement.EnumerateArray())
                    if (Str(e, "id") is { Length: > 0 } id) set.Add(id);
                if (set.Count > 0)
                {
                    File.WriteAllText(GamePassPath, JsonSerializer.Serialize(set));
                    return set;
                }
            }
            catch (Exception ex) { LastReport = $"Game Pass: {ex.Message}"; }
        }
        try
        {
            if (File.Exists(GamePassPath))
                foreach (var id in JsonSerializer.Deserialize<List<string>>(File.ReadAllText(GamePassPath)) ?? new()) set.Add(id);
        }
        catch { }
        return set;
    }

    private static string GamePassTitlesPath => Path.Combine(AppPaths.Root, "gamepass_titles.json");
    private record PassTitle(string ProductId, string Title, string? Pfn);

    public static async Task<List<GameEntry>> GamePassGamesAsync(HashSet<string> ids, bool network)
    {
        var known = new Dictionary<string, PassTitle>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (File.Exists(GamePassTitlesPath))
                foreach (var t in JsonSerializer.Deserialize<List<PassTitle>>(File.ReadAllText(GamePassTitlesPath)) ?? new())
                    known[t.ProductId] = t;
        }
        catch { }

        var missing = ids.Where(id => !known.ContainsKey(id)).ToList();
        if (network && missing.Count > 0)
        {
            var market = L.Current == "en" ? "US" : "ES";
            var lang = L.Current == "en" ? "en-us" : "es-es";
            int fetched = 0;
            for (int i = 0; i < missing.Count; i += 20)
            {
                var batch = string.Join(",", missing.Skip(i).Take(20));
                try
                {
                    var json = await Http.GetStringAsync($"https://displaycatalog.mp.microsoft.com/v7.0/products?bigIds={batch}&market={market}&languages={lang},neutral&MS-CV=DGU1mcuYo0WMMp+F.1");
                    using var doc = JsonDocument.Parse(json);
                    if (!doc.RootElement.TryGetProperty("Products", out var products)) continue;
                    foreach (var p in products.EnumerateArray())
                    {
                        var id = Str(p, "ProductId");
                        if (id == null) continue;
                        string? title = null;
                        if (p.TryGetProperty("LocalizedProperties", out var lp) && lp.ValueKind == JsonValueKind.Array)
                            title = lp.EnumerateArray().Select(x => Str(x, "ProductTitle")).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));
                        string? pfn = p.TryGetProperty("Properties", out var props) ? Str(props, "PackageFamilyName") : null;
                        if (pfn == null && p.TryGetProperty("DisplaySkuAvailabilities", out var skus) && skus.ValueKind == JsonValueKind.Array)
                            foreach (var a in skus.EnumerateArray())
                                if (a.TryGetProperty("Sku", out var sku) && sku.TryGetProperty("Properties", out var sp) &&
                                    sp.TryGetProperty("Packages", out var packs) && packs.ValueKind == JsonValueKind.Array)
                                {
                                    pfn = packs.EnumerateArray().Select(x => Str(x, "PackageFamilyName")).FirstOrDefault(x => x != null);
                                    if (pfn != null) break;
                                }
                        if (title == null) continue;
                        known[id] = new PassTitle(id, title, pfn);
                        fetched++;
                    }
                }
                catch (Exception ex) { LastReport = $"Game Pass títulos: {ex.Message}"; }
            }
            if (fetched > 0)
                try { File.WriteAllText(GamePassTitlesPath, JsonSerializer.Serialize(known.Values.ToList())); } catch { }
        }

        return ids.Where(known.ContainsKey).Select(id => known[id]).Select(t => new GameEntry
        {
            Id = t.Pfn is { Length: > 0 } pfn ? "xbox:" + pfn : "xboxgp:" + t.ProductId,
            Title = t.Title,
            Source = GameSource.Xbox,
            XboxProductId = t.ProductId,
            IsInstalled = false
        }).ToList();
    }

    public static string InstallUri(GameEntry g) => g.XboxProductId is { Length: > 0 } id
        ? $"msxbox://game/?productId={id}"
        : $"ms-windows-store://search/?query={Uri.EscapeDataString(g.Title)}";
}
