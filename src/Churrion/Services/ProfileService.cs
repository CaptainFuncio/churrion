using System.IO;
using System.Text.Json;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public class ProfileService
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _file = Path.Combine(AppPaths.Root, "profiles.json");
    private Dictionary<string, GameProfile> _profiles = new();

    public ProfileService()
    {
        try
        {
            if (File.Exists(_file))
                _profiles = JsonSerializer.Deserialize<Dictionary<string, GameProfile>>(File.ReadAllText(_file)) ?? new();
        }
        catch { _profiles = new(); }
    }

    public GameProfile Get(string gameId) =>
        _profiles.TryGetValue(gameId, out var p) ? p : new GameProfile();

    public GameProfile? Find(string gameId) => _profiles.GetValueOrDefault(gameId);

    public void Update(string gameId, Action<GameProfile> change)
    {
        var p = Get(gameId);
        change(p);
        if (p.IsEmpty) _profiles.Remove(gameId); else _profiles[gameId] = p;
        try { File.WriteAllText(_file, JsonSerializer.Serialize(_profiles, Options)); } catch { }
    }
}
