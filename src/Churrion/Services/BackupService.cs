using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace HandheldLauncher.Services;

public static class BackupService
{
    public sealed record Location(string Name, string Folder, bool Removable);

    public sealed record Backup(string Path, DateTime Date, string Device, Location Where);

    private const string Prefix = "Churrion-backup-";
    private const string DateFormat = "yyyy-MM-dd-HHmm";
    private static readonly string[] Files = { "settings.json", "profiles.json", "stats.json", "manual_games.json" };
    private const string ArtFolder = "custom-art/";

    public static IReadOnlyList<Location> Locations()
    {
        var list = new List<Location>
        {
            new(L.T("Documentos"), System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Churrion"), false)
        };
        try
        {
            foreach (var d in DriveInfo.GetDrives())
                if (d.DriveType == DriveType.Removable && d.IsReady)
                    list.Add(new(L.F("USB {0}", d.Name.TrimEnd('\\')), System.IO.Path.Combine(d.RootDirectory.FullName, "Churrion"), true));
        }
        catch { }
        return list;
    }

    public static List<Backup> Find()
    {
        var found = new List<Backup>();
        foreach (var loc in Locations())
        {
            try
            {
                if (!Directory.Exists(loc.Folder)) continue;
                foreach (var f in Directory.EnumerateFiles(loc.Folder, Prefix + "*.zip"))
                {
                    var name = System.IO.Path.GetFileNameWithoutExtension(f)[Prefix.Length..];
                    if (name.Length < DateFormat.Length) continue;
                    if (!DateTime.TryParseExact(name[..DateFormat.Length], DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)) continue;
                    var device = name.Length > DateFormat.Length + 1 ? name[(DateFormat.Length + 1)..] : "";
                    found.Add(new Backup(f, date, device, loc));
                }
            }
            catch { }
        }
        return found.OrderByDescending(b => b.Date).ToList();
    }

    public static string Export(Location where)
    {
        Directory.CreateDirectory(where.Folder);
        var device = new string(Environment.MachineName.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
        var path = System.IO.Path.Combine(where.Folder, $"{Prefix}{DateTime.Now.ToString(DateFormat, CultureInfo.InvariantCulture)}-{device}.zip");
        var temp = path + ".tmp";
        using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
        {
            foreach (var name in Files)
            {
                var src = System.IO.Path.Combine(AppPaths.Root, name);
                if (!File.Exists(src)) continue;
                var text = File.ReadAllText(src);
                if (name == "settings.json") text = WithoutSecrets(text);
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(text);
            }
            if (Directory.Exists(AppPaths.CustomArt))
                foreach (var f in Directory.EnumerateFiles(AppPaths.CustomArt))
                    zip.CreateEntryFromFile(f, ArtFolder + System.IO.Path.GetFileName(f), CompressionLevel.Fastest);
        }
        File.Move(temp, path, true);
        Diagnostics.Write($"Copia de seguridad exportada: {path}");
        return path;
    }

    public static void Restore(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        if (zip.GetEntry("settings.json") is not { } settingsEntry) throw new InvalidDataException("settings.json");
        foreach (var name in Files)
        {
            if (zip.GetEntry(name) is not { } entry) continue;
            using var r = new StreamReader(entry.Open());
            var text = r.ReadToEnd();
            var dest = System.IO.Path.Combine(AppPaths.Root, name);
            if (entry == settingsEntry) text = KeepLocalSecrets(text, dest);
            File.WriteAllText(dest, text);
        }
        foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith(ArtFolder) && e.Name.Length > 0))
            entry.ExtractToFile(System.IO.Path.Combine(AppPaths.CustomArt, entry.Name), true);
        Diagnostics.Write($"Copia de seguridad restaurada: {path}");
    }

    private static string WithoutSecrets(string json)
    {
        if (JsonNode.Parse(json) is not JsonObject o) return json;
        foreach (var k in o.Select(p => p.Key).Where(IsSecret).ToList()) o.Remove(k);
        return o.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static string KeepLocalSecrets(string json, string currentPath)
    {
        if (JsonNode.Parse(json) is not JsonObject o) return json;
        foreach (var k in o.Select(p => p.Key).Where(IsSecret).ToList()) o.Remove(k);
        try
        {
            if (File.Exists(currentPath) && JsonNode.Parse(File.ReadAllText(currentPath)) is JsonObject cur)
                foreach (var (k, v) in cur.Where(p => IsSecret(p.Key)).ToList())
                    o[k] = v?.DeepClone();
        }
        catch { }
        return o.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    private static bool IsSecret(string key) =>
        key.EndsWith("Enc", StringComparison.Ordinal) || key is "XboxGamertag" or "StandbyBackup";
}
