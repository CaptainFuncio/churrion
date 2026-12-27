using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public class AppSettings
{
    public SortMode Sort { get; set; } = SortMode.LastPlayed;
    public GameSource? Source { get; set; }

    public bool FavoritesOnly { get; set; }
    public bool ShowHidden { get; set; }

    public bool ChargeLimit80 { get; set; }
    public bool ConsoleSleep { get; set; } = true;
    public string? StandbyBackup { get; set; }
    [JsonIgnore] public string SteamApiKey { get; set; } = "";
    public string SteamApiKeyEnc { get; set; } = "";
    [JsonIgnore] public string XboxRefresh { get; set; } = "";
    public string XboxRefreshEnc { get; set; } = "";
    public string? XboxGamertag { get; set; }
    public bool GamePassTab { get; set; } = true;
    public Dictionary<string, bool> XboxOwned { get; set; } = new();
    public string LosslessHotkey { get; set; } = "Ctrl+Alt+S";

    [JsonIgnore] public string SteamGridDbApiKey { get; set; } = "";
    public string SteamGridDbApiKeyEnc { get; set; } = "";

    public bool Sounds { get; set; } = true;
    public string Theme { get; set; } = "ember";
    public bool TourDone { get; set; }
    public bool? SetupDone { get; set; }
    public int SetupStep { get; set; }
    public bool SgdbPromptShown { get; set; }
    public List<string> SkipConfirm { get; set; } = new();
    public List<string> HiddenApps { get; set; } = new();
    public List<CustomApp> CustomApps { get; set; } = new();
    public List<string> ShelfStoreOrder { get; set; } = new();
    public bool ShelfStores { get; set; } = true;
    public bool ShelfApps { get; set; } = true;
    public List<string> ShelfAppOrder { get; set; } = new();
    public bool WelcomeDone { get; set; }
    public string? Language { get; set; }
    public bool LanguagePicked { get; set; }
    public string Layout { get; set; } = "classic";
    public string RowPosition { get; set; } = "bottom";
    public bool ShowHints { get; set; }
    public double CardScale { get; set; } = 1.0;
    public double? CardGap { get; set; }
    public string Corners { get; set; } = "round";
    public string Background { get; set; } = "art";
    public string HeroPosition { get; set; } = "zoom";
    public string InfoStyle { get; set; } = "clean";
    public string DetailsStyle { get; set; } = "hero";
    public string LibraryFilter { get; set; } = "all";
    public bool LightMode { get; set; }
    public bool CardRing { get; set; } = true;
    public bool CardEdge { get; set; } = true;
    public bool ShowStoreTag { get; set; }
    public string HomeTitle { get; set; } = "logo";
    public int HomeLimit { get; set; }
    public bool InfiniteRow { get; set; }
    public bool BlurMenus { get; set; } = true;
    public string SoundKit { get; set; } = "classic";
    public string HeroTransition { get; set; } = "settle";
    public double BackgroundDim { get; set; }
    public string? Accent { get; set; }
    public string ClockFormat { get; set; } = "system";
    public bool ShowBatteryPercent { get; set; } = true;
    public bool ShowStoreBadge { get; set; } = true;
    public bool ShowCardTitles { get; set; }
    public string? CardTitles { get; set; } = "none";
    public string RowHeaderAlign { get; set; } = "left";
    public double RowLift { get; set; }
    public string CardTitleAlign { get; set; } = "center";
    public double CardTitleSize { get; set; } = 17;
    public string CardTitleWeight { get; set; } = "semibold";
    public List<string> HiddenTopIcons { get; set; } = new();
    public bool ReducedMotion { get; set; }
    public double GlassOpacity { get; set; } = 0.65;
    public bool PlayDetails { get; set; } = true;
    public double GridCardScale { get; set; } = 1.0;
    public Dictionary<string, DateTime> PendingDownloads { get; set; } = new();
    public string CarouselScroll { get; set; } = "smooth";
    public string CarouselFocus { get; set; } = "lift";
    public int StyleVersion { get; set; }
    public bool Rumble { get; set; } = true;
    public int PerfLevel { get; set; }
    public string PerfPosition { get; set; } = "tr";
    public string PerfSize { get; set; } = "m";
    public int PerfOpacity { get; set; } = 55;
    public string PerfStyle { get; set; } = "theme";
    public bool PerfAlerts { get; set; } = true;
    public bool PerfPerGame { get; set; }
    public bool PerfShortcut { get; set; } = true;
    public List<string> PerfMetrics1 { get; set; } = new() { "fps" };
    public List<string> PerfMetrics2 { get; set; } = new() { "fps", "cpu", "gpu", "temp", "power", "battery" };
    public List<string> PerfMetrics3 { get; set; } = new() { "fps", "frametime", "cpu", "gpu", "temp", "power", "ram", "battery", "time" };
    public int ScreenSaverMinutes { get; set; } = 5;
    public string GridSort { get; set; } = "az";
    public string TextSize { get; set; } = "normal";
    public string InfoAlign { get; set; } = "left";
    public List<CustomProfile> CustomProfiles { get; set; } = new();
    public List<string> RecentSearches { get; set; } = new();
}

public class CustomProfile
{
    public string Name { get; set; } = "";
    public DateTime Saved { get; set; }
    public Dictionary<string, JsonElement> Values { get; set; } = new();
}

public static class SettingsService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    private static string SettingsPath => Path.Combine(AppPaths.Root, "settings.json");

    public static AppSettings Load()
    {
        AppSettings settings = new();
        bool exists = false;
        bool found = File.Exists(SettingsPath);
        try
        {
            if (File.Exists(SettingsPath))
            {
                var text = File.ReadAllText(SettingsPath);
                settings = JsonSerializer.Deserialize<AppSettings>(text) ?? new();
                exists = true;
                settings.SteamApiKey = Unprotect(settings.SteamApiKeyEnc);
                settings.SteamGridDbApiKey = Unprotect(settings.SteamGridDbApiKeyEnc);
                settings.XboxRefresh = Unprotect(settings.XboxRefreshEnc);

                using var doc = JsonDocument.Parse(text);
                if (doc.RootElement.TryGetProperty("SteamApiKey", out var legacySteam) && legacySteam.GetString() is { Length: > 0 } ls)
                {
                    if (settings.SteamApiKey.Length == 0) settings.SteamApiKey = ls;
                    exists = false;
                }
                if (doc.RootElement.TryGetProperty("SteamGridDbApiKey", out var legacySgdb) && legacySgdb.GetString() is { Length: > 0 } lg)
                {
                    if (settings.SteamGridDbApiKey.Length == 0) settings.SteamGridDbApiKey = lg;
                    exists = false;
                }
            }
        }
        catch { }

        if (string.IsNullOrWhiteSpace(settings.SteamGridDbApiKey) && ReadKeyFile("steamgriddb.key") is { } sgdb)
        {
            settings.SteamGridDbApiKey = sgdb;
            exists = false;
        }
        if (string.IsNullOrWhiteSpace(settings.SteamApiKey) && ReadKeyFile("steam.key") is { } steam)
        {
            settings.SteamApiKey = steam;
            exists = false;
        }

        if (settings.SetupDone == null)
        {
            settings.SetupDone = found;
            exists = false;
        }
        if (!found) settings.StyleVersion = 7;
        if (settings.StyleVersion < 2)
        {
            settings.CarouselFocus = "console";
            settings.StyleVersion = 2;
            exists = false;
        }
        if (settings.StyleVersion < 3)
        {
            settings.DetailsStyle = "column";
            settings.StyleVersion = 3;
            exists = false;
        }
        if (settings.StyleVersion < 4)
        {
            settings.DetailsStyle = "card";
            settings.StyleVersion = 4;
            exists = false;
        }
        if (settings.StyleVersion < 5)
        {
            settings.Theme = "aurora";
            settings.StyleVersion = 5;
            exists = false;
        }
        if (settings.StyleVersion < 6)
        {
            if (found && settings.Language == null)
                settings.Language = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es" : "en";
            settings.StyleVersion = 6;
            exists = false;
        }
        if (settings.StyleVersion < 7)
        {
            if (settings.Accent == "game") settings.Accent = null;
            settings.StyleVersion = 7;
            exists = false;
        }
        if (ApplySetupChoices(settings)) exists = false;
        if (!exists) Save(settings);
        return settings;
    }

    private static bool ApplySetupChoices(AppSettings settings)
    {
        var path = Path.Combine(AppPaths.Root, "setup-choices.json");
        if (!File.Exists(path)) return false;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var r = doc.RootElement;
            string? Str(string name) => r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            if (Str("Language") is { Length: > 0 } lang)
            {
                settings.Language = lang;
                settings.LanguagePicked = true;
            }
            if (Str("SteamGridDbKey") is { Length: 32 } sgdb)
            {
                settings.SteamGridDbApiKey = sgdb;
                settings.SgdbPromptShown = true;
            }
            if (settings.SetupDone != true && settings.LanguagePicked) settings.SetupStep = Math.Max(settings.SetupStep, 1);
        }
        catch { }
        try { File.Delete(path); } catch { }
        return true;
    }

    private static string? ReadKeyFile(string name)
    {
        var dirs = new List<string> { Directory.GetCurrentDirectory() };
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 5 && d != null; i++, d = d.Parent) dirs.Add(d.FullName);

        foreach (var dir in dirs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var f = Path.Combine(dir, name);
                if (!File.Exists(f)) continue;
                var k = File.ReadAllText(f).Trim();
                if (k.Length > 0) return k;
            }
            catch { }
        }
        return null;
    }

    public static void Save(AppSettings s)
    {
        s.SteamApiKeyEnc = Protect(s.SteamApiKey);
        s.SteamGridDbApiKeyEnc = Protect(s.SteamGridDbApiKey);
        s.XboxRefreshEnc = Protect(s.XboxRefresh);
        try { File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s, Options)); } catch { }
    }

    private static string Protect(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        try { return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser)); }
        catch { return ""; }
    }

    private static string Unprotect(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser)); }
        catch { return ""; }
    }
}
