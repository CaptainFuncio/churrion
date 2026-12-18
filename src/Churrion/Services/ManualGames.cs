using System.Diagnostics;
using System.IO;
using System.Text.Json;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public class ManualGame
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Path { get; set; } = "";
    public string? Arguments { get; set; }
    public DateTime Added { get; set; }
}

public static class ManualGames
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private static readonly object Gate = new();
    private static string FilePath => System.IO.Path.Combine(AppPaths.Root, "manual_games.json");

    public static readonly string[] Extensions = { ".exe", ".lnk", ".bat", ".url" };

    public static List<ManualGame> Load()
    {
        lock (Gate)
        {
            try
            {
                return File.Exists(FilePath)
                    ? JsonSerializer.Deserialize<List<ManualGame>>(File.ReadAllText(FilePath)) ?? new()
                    : new();
            }
            catch { return new(); }
        }
    }

    private static void Save(List<ManualGame> games)
    {
        lock (Gate)
        {
            try { File.WriteAllText(FilePath, JsonSerializer.Serialize(games, Options)); } catch { }
        }
    }

    public static string SuggestedName(string path)
    {
        try
        {
            if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                var info = FileVersionInfo.GetVersionInfo(path);
                if (!string.IsNullOrWhiteSpace(info.ProductName)) return info.ProductName.Trim();
            }
        }
        catch { }
        return System.IO.Path.GetFileNameWithoutExtension(path);
    }

    public static string Add(string title, string path)
    {
        var games = Load();
        var existing = games.FirstOrDefault(g => string.Equals(g.Path, path, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Title = title;
            Save(games);
            return existing.Id;
        }
        var id = "manual:" + Guid.NewGuid().ToString("N")[..12];
        games.Add(new ManualGame { Id = id, Title = title, Path = path, Added = DateTime.Now });
        Save(games);
        return id;
    }

    public static void Rename(string id, string title)
    {
        var games = Load();
        var g = games.FirstOrDefault(x => x.Id == id);
        if (g == null) return;
        g.Title = title;
        Save(games);
    }

    public static void Remove(string id)
    {
        var games = Load();
        if (games.RemoveAll(x => x.Id == id) > 0) Save(games);
    }
}

public class ManualScanner : IGameScanner
{
    public string Name => "Manual";

    public IEnumerable<GameEntry> Scan() => ManualGames.Load().Select(m => new GameEntry
    {
        Id = m.Id,
        Title = m.Title,
        Source = GameSource.Manual,
        LaunchTarget = m.Path,
        Arguments = m.Arguments,
        WorkingDirectory = Path.GetDirectoryName(m.Path),
        InstallPath = Path.GetDirectoryName(m.Path),
        InstalledAt = m.Added,
        IsInstalled = true
    });
}
