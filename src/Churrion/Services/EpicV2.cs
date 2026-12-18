using System.IO;
using System.Text.Json;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public static class EpicV2
{
    public static string Root => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "com.epicgames.eglv2");

    private static readonly string[] SkipSuffixes = { "Dev Kit", "Editor", "SDK", "Dedicated Server" };

    private static string? _lastLog;

    private static void Log(string text)
    {
        if (text == _lastLog) return;
        _lastLog = text;
        Diagnostics.Write(text);
    }

    private sealed record Item(string Namespace, string ItemId, string AppName, string Title);

    private static string ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(fs);
        return reader.ReadToEnd();
    }

    private static string? Str(JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static string Status { get; private set; } = "";

    public static List<string> EpicFolders()
    {
        var result = new List<string>();
        foreach (var baseDir in new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
        })
        {
            try
            {
                if (!Directory.Exists(baseDir)) continue;
                result.AddRange(Directory.EnumerateDirectories(baseDir)
                    .Where(d => Path.GetFileName(d).Contains("epic", StringComparison.OrdinalIgnoreCase)));
            }
            catch { }
        }
        return result;
    }

    private static readonly EnumerationOptions Deep = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 8 };

    private static bool Skip(string path) =>
        path.Contains("webcache", StringComparison.OrdinalIgnoreCase) ||
        path.Contains(Path.DirectorySeparatorChar + "Logs" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static List<string> FindFiles(string pattern)
    {
        var found = new List<string>();
        foreach (var dir in EpicFolders())
        {
            try { found.AddRange(Directory.EnumerateFiles(dir, pattern, Deep).Where(f => !Skip(f))); }
            catch { }
        }
        return found.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<string> LibraryFiles()
    {
        var found = FindFiles("*library*.json");
        Diagnostics.Write($"Epic: carpetas {string.Join(" | ", EpicFolders())}");
        Diagnostics.Write($"Epic: archivos de biblioteca {(found.Count == 0 ? "ninguno" : string.Join(" | ", found))}");
        return found.OrderByDescending(File.GetLastWriteTimeUtc).ToList();
    }

    private static IEnumerable<JsonElement> Records(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var e in root.EnumerateArray()) yield return e;
            yield break;
        }
        if (root.ValueKind != JsonValueKind.Object) yield break;
        foreach (var key in new[] { "items", "records", "data", "library" })
        {
            if (!root.TryGetProperty(key, out var v)) continue;
            if (v.ValueKind == JsonValueKind.Array)
                foreach (var e in v.EnumerateArray()) yield return e;
            else if (v.ValueKind == JsonValueKind.Object)
                foreach (var e in Records(v)) yield return e;
        }
    }

    private static List<Item> ReadLibrary()
    {
        var list = new List<Item>();
        var files = LibraryFiles();
        if (files.Count == 0)
        {
            Status = EpicFolders().Count == 0 ? "sin carpetas de Epic" : "sin archivo de biblioteca";
            Log($"Epic: no hay archivos de biblioteca en {Root}");
            return list;
        }

        Dictionary<string, string>? catalog = null;
        int skippedNoTitle = 0;
        foreach (var file in files)
        {
            JsonDocument doc;
            try { doc = JsonDocument.Parse(ReadShared(file)); }
            catch (Exception ex) { Diagnostics.Write($"Epic: no se pudo leer {Path.GetFileName(file)}: {ex.Message}"); continue; }
            using (doc)
            {
                foreach (var it in Records(doc.RootElement))
                {
                    try
                    {
                        if (it.ValueKind != JsonValueKind.Object) continue;
                        if (it.TryGetProperty("owned", out var owned) && owned.ValueKind == JsonValueKind.False) continue;
                        var rt = Str(it, "recordType");
                        if (rt != null && rt != "APPLICATION") continue;
                        it.TryGetProperty("appId", out var app);
                        var ns = Str(app, "namespaceId") ?? Str(app, "namespace") ?? Str(it, "namespace") ?? Str(it, "namespaceId");
                        var item = Str(app, "itemId") ?? Str(app, "catalogItemId") ?? Str(it, "catalogItemId") ?? Str(it, "itemId");
                        var name = Str(app, "appName") ?? Str(it, "appName");
                        if (ns == null || item == null || name == null) continue;
                        var title = Str(it, "title");
                        if (string.IsNullOrWhiteSpace(title))
                        {
                            catalog ??= ReadCatalogTitles();
                            if (!catalog.TryGetValue(item, out title)) { skippedNoTitle++; continue; }
                        }
                        if (SkipSuffixes.Any(x => title.EndsWith(x, StringComparison.OrdinalIgnoreCase))) continue;
                        list.Add(new Item(ns, item, name, title.Trim()));
                    }
                    catch { }
                }
            }
        }
        Status = $"{files.Count} archivo(s), {list.Select(x => x.AppName).Distinct().Count()} juegos" +
                 (skippedNoTitle > 0 ? $", {skippedNoTitle} sin título" : "");
        Log($"Epic: biblioteca {Status} ({string.Join(", ", files.Select(Path.GetFileName).Distinct())})");
        return list;
    }

    private static Dictionary<string, string> ReadCatalogTitles()
    {
        var map = new Dictionary<string, string>();
        try
        {
            var file = Path.Combine(Root, "cache", "prod", "catalog-cache.json");
            if (!File.Exists(file)) return map;
            using var doc = JsonDocument.Parse(ReadShared(file));
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Object) return map;
            foreach (var p in items.EnumerateObject())
            {
                if (!p.Value.TryGetProperty("item", out var item)) continue;
                var title = Str(item, "title");
                if (!string.IsNullOrWhiteSpace(title)) map[p.Name] = title.Trim();
            }
        }
        catch { }
        return map;
    }

    public static (string? Description, string? Developer)? CatalogInfo(string? itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return null;
        try
        {
            var file = Path.Combine(Root, "cache", "prod", "catalog-cache.json");
            if (!File.Exists(file)) return null;
            using var doc = JsonDocument.Parse(ReadShared(file));
            if (!doc.RootElement.TryGetProperty("items", out var items) || !items.TryGetProperty(itemId, out var entry) ||
                !entry.TryGetProperty("item", out var item)) return null;
            var desc = Str(item, "description");
            if (string.IsNullOrWhiteSpace(desc) || desc.Length < 40) desc = Str(item, "longDescription") ?? desc;
            return (desc, Str(item, "developer"));
        }
        catch { return null; }
    }

    private static GameEntry ToEntry(Item i, bool installed, string? dir) => new()
    {
        Id = $"epic:{i.AppName}",
        Title = i.Title,
        Source = GameSource.Epic,
        EpicNamespace = i.Namespace,
        EpicItemId = i.ItemId,
        EpicAppName = i.AppName,
        LaunchTarget = $"com.epicgames.launcher://apps/{i.Namespace}%3A{i.ItemId}%3A{i.AppName}?action=launch&silent=true",
        InstallPath = dir,
        IsInstalled = installed
    };

    public static List<GameEntry> Owned()
    {
        var list = ReadLibrary().GroupBy(i => i.AppName).Select(g => ToEntry(g.First(), false, null)).ToList();
        Log($"Epic: {list.Count} juegos en propiedad");
        return list;
    }

    private static GameEntry Resolve(List<Item> library, ref Dictionary<string, string>? catalog,
        string ns, string itemId, string? appName, string dir)
    {
        var match = library.FirstOrDefault(i => i.Namespace == ns && i.ItemId == itemId)
                 ?? (appName != null ? library.FirstOrDefault(i => i.AppName == appName) : null)
                 ?? library.FirstOrDefault(i => i.Namespace == ns);
        if (match == null)
        {
            catalog ??= ReadCatalogTitles();
            var title = catalog.TryGetValue(itemId, out var t) ? t : GameEntry.Pretty(Path.GetFileName(dir.TrimEnd('\\', '/')));
            match = new Item(ns, itemId, appName ?? itemId, title);
        }
        var entry = ToEntry(match, true, dir);
        try { entry.InstalledAt = Directory.GetCreationTime(dir); } catch { }
        return entry;
    }

    public static string LauncherInstalledFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat");

    public static List<GameEntry> FromLauncherInstalled()
    {
        var result = new List<GameEntry>();
        var file = LauncherInstalledFile;
        if (!File.Exists(file)) return result;
        try
        {
            using var doc = JsonDocument.Parse(ReadShared(file));
            if (!doc.RootElement.TryGetProperty("InstallationList", out var list) || list.ValueKind != JsonValueKind.Array) return result;
            var library = ReadLibrary();
            Dictionary<string, string>? catalog = null;
            foreach (var r in list.EnumerateArray())
            {
                try
                {
                    var dir = Str(r, "InstallLocation");
                    var appName = Str(r, "AppName");
                    if (dir == null || appName == null || !Directory.Exists(dir)) continue;
                    if (appName.StartsWith("UE_", StringComparison.OrdinalIgnoreCase)) continue;
                    result.Add(Resolve(library, ref catalog, Str(r, "NamespaceId") ?? "", Str(r, "ItemId") ?? "", appName, dir));
                }
                catch { }
            }
        }
        catch (Exception ex) { Diagnostics.Write($"Epic: no se pudo leer LauncherInstalled.dat: {ex.Message}"); }
        Log($"Epic: LauncherInstalled.dat con {result.Count} juegos");
        return result;
    }

    public static List<GameEntry> Installed()
    {
        var result = new List<GameEntry>();
        var file = Path.Combine(Root, "installations.jsonl");
        if (!File.Exists(file))
        {
            Log($"Epic: no existe {file}");
            return result;
        }

        var latest = new Dictionary<string, JsonElement>();
        var everComplete = new HashSet<string>();
        try
        {
            using var fs = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(fs);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var r = doc.RootElement;
                    var id = Str(r, "installationId");
                    if (id == null) continue;
                    latest[id] = r.Clone();
                    if (r.TryGetProperty("complete", out var c) && c.ValueKind == JsonValueKind.True) everComplete.Add(id);
                }
                catch { }
            }
        }
        catch (Exception ex) { Diagnostics.Write($"Epic: no se pudo leer installations.jsonl: {ex.Message}"); return result; }

        var library = ReadLibrary();
        Dictionary<string, string>? catalog = null;

        foreach (var (id, r) in latest)
        {
            try
            {
                if (Str(r, "parentInstallationId") != null) continue;
                var dir = Str(r, "dir");
                if (dir == null || !Directory.Exists(dir)) continue;
                var entry = Resolve(library, ref catalog, Str(r, "namespace") ?? "", Str(r, "itemId") ?? "", Str(r, "artifactId"), dir);
                if (!everComplete.Contains(id))
                {
                    entry.IsInstalled = false;
                    entry.DownloadProgress = 0;
                }
                result.Add(entry);
            }
            catch { }
        }
        var list = result.GroupBy(g => g.Id).Select(g => g.OrderByDescending(x => x.IsInstalled).First()).ToList();
        Log($"Epic: {list.Count} instalados ({string.Join(", ", list.Select(g => g.Title))})");
        return list;
    }
}
