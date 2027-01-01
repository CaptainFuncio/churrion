using System.Globalization;
using System.IO;
using System.Text.Json;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public static class StorageService
{
    private sealed record Entry(string Path, long Bytes, DateTime At);

    private static readonly string CacheFile = Path.Combine(AppPaths.Root, "storage.json");
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(3);
    private static Dictionary<string, Entry>? _cache;

    private static Dictionary<string, Entry> Cache
    {
        get
        {
            if (_cache != null) return _cache;
            try
            {
                _cache = File.Exists(CacheFile)
                    ? JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(CacheFile)) ?? new()
                    : new();
            }
            catch { _cache = new(); }
            return _cache;
        }
    }

    public static string? PathOf(GameEntry g)
    {
        var p = g.InstallPath;
        if (g.Source == GameSource.Manual || string.IsNullOrWhiteSpace(p)) return null;
        try
        {
            var full = Path.GetFullPath(p).TrimEnd('\\');
            if (!Directory.Exists(full) || full.Length <= 3) return null;
            return full;
        }
        catch { return null; }
    }

    public static string DriveOf(GameEntry g)
    {
        var p = PathOf(g);
        if (p == null) return "";
        try { return (Path.GetPathRoot(p) ?? "").TrimEnd('\\').ToUpperInvariant(); }
        catch { return ""; }
    }

    public static long? Size(GameEntry g)
    {
        var p = PathOf(g);
        if (p == null || !Cache.TryGetValue(g.Id, out var e) || !string.Equals(e.Path, p, StringComparison.OrdinalIgnoreCase)) return null;
        return e.Bytes > 0 ? e.Bytes : null;
    }

    public static bool NeedsMeasure(GameEntry g)
    {
        var p = PathOf(g);
        if (p == null) return false;
        return !Cache.TryGetValue(g.Id, out var e) || !string.Equals(e.Path, p, StringComparison.OrdinalIgnoreCase)
               || DateTime.UtcNow - e.At > MaxAge;
    }

    public static async Task<long?> MeasureAsync(GameEntry g, CancellationToken ct)
    {
        var p = PathOf(g);
        if (p == null) return null;
        long bytes = await Task.Run(() => FolderSize(p, ct), ct);
        Cache[g.Id] = new Entry(p, bytes, DateTime.UtcNow);
        return bytes > 0 ? bytes : null;
    }

    public static void Save()
    {
        try { File.WriteAllText(CacheFile, JsonSerializer.Serialize(Cache)); }
        catch { }
    }

    public static (long Free, long Total)? Space(string drive)
    {
        try
        {
            var d = new DriveInfo(drive.EndsWith(":") ? drive + "\\" : drive);
            return d.IsReady ? (d.AvailableFreeSpace, d.TotalSize) : null;
        }
        catch { return null; }
    }

    public static string Format(long bytes)
    {
        double gb = bytes / (1024.0 * 1024 * 1024);
        if (gb >= 1000) return (gb / 1024).ToString("0.#", CultureInfo.CurrentCulture) + " TB";
        if (gb >= 1) return gb.ToString(gb < 10 ? "0.#" : "0", CultureInfo.CurrentCulture) + " GB";
        return Math.Max(1, Math.Round(bytes / (1024.0 * 1024))) + " MB";
    }

    private static long FolderSize(string path, CancellationToken ct)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };
        long total = 0;
        foreach (var f in new DirectoryInfo(path).EnumerateFiles("*", options))
        {
            ct.ThrowIfCancellationRequested();
            try { total += f.Length; } catch { }
        }
        return total;
    }
}
