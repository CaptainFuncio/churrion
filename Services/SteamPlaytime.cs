using System.IO;
using System.Text;

namespace HandheldLauncher.Services;

public static class SteamPlaytime
{
    public sealed record Entry(double Minutes, DateTime? LastPlayed, double TwoWeeks = 0);

    private static Dictionary<string, Entry> _cache = new();
    private static string? _cacheFile;
    private static DateTime _cacheStamp;
    private static readonly object Gate = new();

    public static Dictionary<string, Entry> Read()
    {
        lock (Gate)
        {
            var file = NewestConfig();
            if (file == null) return _cache = new();
            var stamp = File.GetLastWriteTimeUtc(file);
            if (file == _cacheFile && stamp == _cacheStamp) return _cache;
            try
            {
                string text;
                using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(fs, Encoding.UTF8)) text = reader.ReadToEnd();
                _cache = Parse(text);
                _cacheFile = file;
                _cacheStamp = stamp;
                Diagnostics.Write($"Steam: horas jugadas de {_cache.Count} juegos");
            }
            catch (Exception ex)
            {
                Diagnostics.Write($"Steam: no se pudieron leer las horas jugadas: {ex.Message}");
                _cache = new();
            }
            return _cache;
        }
    }

    private static string? NewestConfig()
    {
        try
        {
            if (SteamScanner.SteamPath() is not { } root) return null;
            var users = Path.Combine(root, "userdata");
            if (!Directory.Exists(users)) return null;
            return Directory.EnumerateDirectories(users)
                .Select(d => Path.Combine(d, "config", "localconfig.vdf"))
                .Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
        catch { return null; }
    }

    private static Dictionary<string, Entry> Parse(string text)
    {
        var result = new Dictionary<string, Entry>();
        var path = new List<string>();
        string? pendingKey = null;
        string? currentApp = null;
        double minutes = 0, twoWeeks = 0;
        DateTime? last = null;
        int i = 0;

        while (i < text.Length)
        {
            char c = text[i];
            if (char.IsWhiteSpace(c)) { i++; continue; }
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i < text.Length && text[i] != '\n') i++;
                continue;
            }
            if (c == '{')
            {
                path.Add(pendingKey ?? "");
                pendingKey = null;
                if (IsAppPath(path))
                {
                    currentApp = path[^1];
                    minutes = 0;
                    twoWeeks = 0;
                    last = null;
                }
                i++;
                continue;
            }
            if (c == '}')
            {
                if (currentApp != null && IsAppPath(path))
                {
                    if (minutes > 0 || last != null) result[currentApp] = new Entry(minutes, last, twoWeeks);
                    currentApp = null;
                }
                if (path.Count > 0) path.RemoveAt(path.Count - 1);
                pendingKey = null;
                i++;
                continue;
            }
            if (c != '"') { i++; continue; }

            var token = ReadString(text, ref i);
            if (pendingKey == null) { pendingKey = token; continue; }

            if (currentApp != null && path.Count > 0 && IsAppPath(path))
            {
                if (pendingKey.Equals("Playtime", StringComparison.OrdinalIgnoreCase) && double.TryParse(token, out var m)) minutes = m;
                else if (pendingKey.Equals("Playtime2wks", StringComparison.OrdinalIgnoreCase) && double.TryParse(token, out var w)) twoWeeks = w;
                else if (pendingKey.Equals("LastPlayed", StringComparison.OrdinalIgnoreCase) && long.TryParse(token, out var unix) && unix > 0)
                    last = DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
            }
            pendingKey = null;
        }
        return result;
    }

    private static bool IsAppPath(List<string> path) =>
        path.Count >= 2 &&
        path[^2].Equals("apps", StringComparison.OrdinalIgnoreCase) &&
        path.Count >= 3 && path[^3].Equals("Steam", StringComparison.OrdinalIgnoreCase) &&
        path[^1].All(char.IsDigit);

    private static string ReadString(string text, ref int i)
    {
        var sb = new StringBuilder();
        i++;
        while (i < text.Length && text[i] != '"')
        {
            if (text[i] == '\\' && i + 1 < text.Length) { sb.Append(text[i + 1]); i += 2; continue; }
            sb.Append(text[i]);
            i++;
        }
        i++;
        return sb.ToString();
    }
}
