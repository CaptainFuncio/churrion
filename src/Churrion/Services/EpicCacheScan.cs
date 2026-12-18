using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public static class EpicCacheScan
{
    private const long MaxFile = 16 * 1024 * 1024;
    private const int MaxFiles = 20000;

    private static readonly string[] SkipExt =
        { ".log", ".dll", ".exe", ".pak", ".png", ".jpg", ".jpeg", ".webp", ".gif", ".ico", ".ttf", ".otf", ".woff", ".woff2", ".mp4", ".webm", ".ogg", ".wav" };

    private static readonly Regex RecordRx = new(@"\{[^{}]{0,1500}?""catalogItemId""\s*:\s*""([0-9a-f]{32})""[^{}]{0,1500}?\}", RegexOptions.Compiled);
    private static readonly Regex NsRx = new(@"""namespace""\s*:\s*""([^""]{1,64})""", RegexOptions.Compiled);
    private static readonly Regex AppRx = new(@"""appName""\s*:\s*""([^""]{1,128})""", RegexOptions.Compiled);
    private static readonly Regex TypeRx = new(@"""recordType""\s*:\s*""([A-Z_]+)""", RegexOptions.Compiled);
    private static readonly Regex IdTitleRx = new(@"""id""\s*:\s*""([0-9a-f]{32})""\s*,\s*""title""\s*:\s*""((?:[^""\\]|\\.){1,200})""", RegexOptions.Compiled);
    private static readonly Regex TitleIdRx = new(@"""title""\s*:\s*""((?:[^""\\]|\\.){1,200})""\s*,\s*""id""\s*:\s*""([0-9a-f]{32})""", RegexOptions.Compiled);

    public static List<GameEntry> Find()
    {
        var records = new Dictionary<string, (string Ns, string Item, string App)>();
        var titles = new Dictionary<string, string>();
        var notGames = new HashSet<string>();
        int scanned = 0, withData = 0;

        foreach (var file in Files())
        {
            if (++scanned > MaxFiles) break;
            string text;
            try { text = ReadText(file); }
            catch { continue; }
            if (text.Length == 0) continue;
            bool hit = false;

            if (text.Contains("catalogItemId", StringComparison.Ordinal))
            {
                foreach (Match m in RecordRx.Matches(text))
                {
                    var body = m.Value;
                    var ns = NsRx.Match(body);
                    var app = AppRx.Match(body);
                    if (!ns.Success || !app.Success) continue;
                    var type = TypeRx.Match(body);
                    if (type.Success && type.Groups[1].Value != "APPLICATION") continue;
                    if (ns.Groups[1].Value == "ue") continue;
                    records[app.Groups[1].Value] = (ns.Groups[1].Value, m.Groups[1].Value, app.Groups[1].Value);
                    hit = true;
                }
            }

            if (text.Contains("\"title\"", StringComparison.Ordinal))
            {
                foreach (Match m in IdTitleRx.Matches(text)) { AddTitle(text, m.Index, m.Groups[1].Value, m.Groups[2].Value); hit = true; }
                foreach (Match m in TitleIdRx.Matches(text)) { AddTitle(text, m.Index, m.Groups[2].Value, m.Groups[1].Value); hit = true; }
            }
            if (hit) withData++;
        }

        void AddTitle(string text, int at, string id, string raw)
        {
            if (titles.ContainsKey(id)) return;
            string title;
            try { title = System.Text.Json.JsonSerializer.Deserialize<string>($"\"{raw}\"") ?? raw; }
            catch { title = raw; }
            titles[id] = title.Trim();
            var window = text.Substring(at, Math.Min(2500, text.Length - at));
            var next = IdTitleRx.Match(window, 40);
            if (next.Success) window = window[..next.Index];
            if (window.Contains("\"mainGameItem\"", StringComparison.Ordinal) ||
                window.Contains("\"path\":\"addons\"", StringComparison.Ordinal) ||
                window.Contains("\"path\":\"digitalextras\"", StringComparison.Ordinal))
                notGames.Add(id);
        }

        var result = new List<GameEntry>();
        foreach (var (ns, item, app) in records.Values)
        {
            if (notGames.Contains(item) || !titles.TryGetValue(item, out var title) || title.Length == 0) continue;
            result.Add(new GameEntry
            {
                Id = $"epic:{app}",
                Title = title,
                Source = GameSource.Epic,
                EpicNamespace = ns,
                EpicItemId = item,
                EpicAppName = app,
                LaunchTarget = $"com.epicgames.launcher://apps/{ns}%3A{item}%3A{app}?action=launch&silent=true",
                IsInstalled = false
            });
        }
        Diagnostics.Write($"Epic: caché del launcher {scanned} archivos, {withData} con datos, {records.Count} registros, {titles.Count} títulos, {result.Count} juegos");
        return result;
    }

    private static IEnumerable<string> Files()
    {
        var opts = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 10 };
        foreach (var dir in EpicV2.EpicFolders())
        {
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(dir, "*", opts); }
            catch { continue; }
            foreach (var f in files)
            {
                if (f.Contains(Path.DirectorySeparatorChar + "Logs" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                if (SkipExt.Contains(Path.GetExtension(f).ToLowerInvariant())) continue;
                long size;
                try { size = new FileInfo(f).Length; }
                catch { continue; }
                if (size < 64 || size > MaxFile) continue;
                yield return f;
            }
        }
    }

    private static string ReadText(string file)
    {
        byte[] bytes;
        using (var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
        {
            bytes = new byte[fs.Length];
            fs.ReadExactly(bytes);
        }
        var sb = new StringBuilder(Encoding.UTF8.GetString(bytes));
        for (int i = 0; i + 3 < bytes.Length; i++)
        {
            if (bytes[i] != 0x1F || bytes[i + 1] != 0x8B || bytes[i + 2] != 0x08) continue;
            var inflated = Gunzip(bytes, i);
            if (inflated.Length > 0) { sb.Append('\n').Append(inflated); i += 16; }
        }
        if (LooksBase64(bytes))
        {
            try { sb.Append('\n').Append(Encoding.UTF8.GetString(Convert.FromBase64String(Encoding.ASCII.GetString(bytes).Trim()))); }
            catch { }
        }
        return sb.ToString();
    }

    private static string Gunzip(byte[] data, int offset)
    {
        try
        {
            using var input = new MemoryStream(data, offset, data.Length - offset);
            using var gz = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[64 * 1024];
            try
            {
                int n;
                while ((n = gz.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, n);
                    if (output.Length > 64 * 1024 * 1024) break;
                }
            }
            catch { }
            return output.Length == 0 ? "" : Encoding.UTF8.GetString(output.ToArray());
        }
        catch { return ""; }
    }

    private static bool LooksBase64(byte[] bytes)
    {
        if (bytes.Length < 64) return false;
        int check = Math.Min(bytes.Length, 256);
        for (int i = 0; i < check; i++)
        {
            byte b = bytes[i];
            bool ok = b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9' or (byte)'+' or (byte)'/' or (byte)'=' or (byte)'\r' or (byte)'\n';
            if (!ok) return false;
        }
        return true;
    }
}
