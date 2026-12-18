using System.IO;
using System.Text.Json;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public class PlayStat
{
    public DateTime LastPlayed { get; set; }
    public int Launches { get; set; }
    public double Minutes { get; set; }
    public Dictionary<string, double> Daily { get; set; } = new();
}

public class LibraryService : IDisposable
{
    private readonly IGameScanner[] _scanners =
    {
        new SteamScanner(), new EpicScanner(), new GogScanner(), new XboxScanner(),
        new EaScanner(), new UbisoftScanner(), new BattleNetScanner(), new ManualScanner()
    };

    private readonly string _statsFile = Path.Combine(AppPaths.Root, "stats.json");
    private Dictionary<string, PlayStat> _stats = new();
    private readonly List<FileSystemWatcher> _watchers = new();

    public event Action? Changed;

    public LibraryService() => LoadStats();

    public Task<List<GameEntry>> ScanAsync() => Task.Run(() =>
    {
        var all = new List<GameEntry>();
        foreach (var s in _scanners)
        {
            try { all.AddRange(s.Scan()); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"{s.Name}: {ex.Message}"); }
        }
        ApplyStats(all);
        return all;
    });

    public void ApplyStats(IEnumerable<GameEntry> games)
    {
        Dictionary<string, SteamPlaytime.Entry>? steam = null;
        foreach (var g in games)
        {
            if (g.Source == GameSource.Steam && g.SteamAppId != null)
            {
                steam ??= SteamPlaytime.Read();
                if (steam.TryGetValue(g.SteamAppId, out var sp))
                {
                    g.SteamMinutes = sp.Minutes;
                    g.SteamTwoWeeks = sp.TwoWeeks;
                    if (sp.LastPlayed is { } lp && (g.LastPlayed == null || lp > g.LastPlayed)) g.LastPlayed = lp;
                }
            }
            if (_stats.TryGetValue(g.Id, out var st))
            {
                if (g.LastPlayed == null || st.LastPlayed > g.LastPlayed) g.LastPlayed = st.LastPlayed;
                g.Launches = st.Launches;
                g.TrackedMinutes = st.Minutes;
            }
        }
    }

    public void MarkPlayed(GameEntry game)
    {
        game.LastPlayed = DateTime.Now;
        game.Launches++;
        var st = _stats.TryGetValue(game.Id, out var old) ? old : new PlayStat();
        st.LastPlayed = game.LastPlayed.Value;
        st.Launches = game.Launches;
        _stats[game.Id] = st;
        SaveStats();
    }

    public void AddPlaytime(GameEntry game, TimeSpan played)
    {
        if (played.TotalMinutes < 1) return;
        var st = _stats.TryGetValue(game.Id, out var old) ? old : new PlayStat { LastPlayed = DateTime.Now };
        st.Minutes += played.TotalMinutes;
        st.Daily ??= new();
        var today = DateTime.Now.ToString("yyyy-MM-dd");
        st.Daily[today] = st.Daily.GetValueOrDefault(today) + played.TotalMinutes;
        var cutoff = DateTime.Now.AddDays(-60).ToString("yyyy-MM-dd");
        foreach (var stale in st.Daily.Keys.Where(k => string.CompareOrdinal(k, cutoff) < 0).ToList()) st.Daily.Remove(stale);
        _stats[game.Id] = st;
        game.TrackedMinutes = st.Minutes;
        SaveStats();
    }

    public double[] DailyMinutes(string id, int days)
    {
        var result = new double[days];
        if (!_stats.TryGetValue(id, out var st) || st.Daily == null) return result;
        var today = DateTime.Now.Date;
        for (int i = 0; i < days; i++)
            if (st.Daily.TryGetValue(today.AddDays(i - days + 1).ToString("yyyy-MM-dd"), out var m)) result[i] = m;
        return result;
    }

    public double RecentMinutes(string id, int days)
    {
        if (!_stats.TryGetValue(id, out var st) || st.Daily == null) return 0;
        var from = DateTime.Now.Date.AddDays(1 - days).ToString("yyyy-MM-dd");
        return st.Daily.Where(d => string.CompareOrdinal(d.Key, from) >= 0).Sum(d => d.Value);
    }

    private void SaveStats()
    {
        try { File.WriteAllText(_statsFile, JsonSerializer.Serialize(_stats)); } catch { }
    }

    private IGameScanner? ScannerFor(GameSource source) => source switch
    {
        GameSource.Steam => _scanners.OfType<SteamScanner>().FirstOrDefault(),
        GameSource.Epic => _scanners.OfType<EpicScanner>().FirstOrDefault(),
        GameSource.GOG => _scanners.OfType<GogScanner>().FirstOrDefault(),
        GameSource.Xbox => _scanners.OfType<XboxScanner>().FirstOrDefault(),
        GameSource.EA => _scanners.OfType<EaScanner>().FirstOrDefault(),
        GameSource.Ubisoft => _scanners.OfType<UbisoftScanner>().FirstOrDefault(),
        GameSource.BattleNet => _scanners.OfType<BattleNetScanner>().FirstOrDefault(),
        _ => null
    };

    public Task<HashSet<string>> InstalledIdsAsync(IEnumerable<GameSource> sources) => Task.Run(() =>
    {
        var ids = new HashSet<string>();
        foreach (var source in sources.Distinct())
        {
            if (ScannerFor(source) is not { } scanner) continue;
            try
            {
                foreach (var g in scanner.Scan())
                    if (g.IsInstalled) ids.Add(g.Id);
            }
            catch { }
        }
        return ids;
    });

    public void StartWatching()
    {
        foreach (var lib in SteamScanner.Libraries()) Watch(Path.Combine(lib, "steamapps"), "*.acf");
        Watch(EpicScanner.ManifestsDir, "*.item");
        Watch(EpicV2.Root, "installations.jsonl");
        Watch(Path.GetDirectoryName(EpicV2.LauncherInstalledFile)!, "LauncherInstalled.dat");
    }

    private void Watch(string dir, string filter)
    {
        if (!Directory.Exists(dir)) return;
        try
        {
            var w = new FileSystemWatcher(dir, filter)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
                EnableRaisingEvents = true
            };
            w.Created += OnFileEvent;
            w.Deleted += OnFileEvent;
            w.Changed += OnFileEvent;
            w.Renamed += OnFileEvent;
            _watchers.Add(w);
        }
        catch { }
    }

    private void OnFileEvent(object sender, FileSystemEventArgs e) => Changed?.Invoke();

    private void LoadStats()
    {
        try
        {
            if (File.Exists(_statsFile))
                _stats = JsonSerializer.Deserialize<Dictionary<string, PlayStat>>(File.ReadAllText(_statsFile)) ?? new();
        }
        catch { _stats = new(); }
    }

    public void Dispose()
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
    }
}
