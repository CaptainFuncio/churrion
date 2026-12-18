using System.IO;
using System.Text;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public static class SteamLocal
{
    private const uint AppInfo27 = 0x07564427, AppInfo28 = 0x07564428, AppInfo29 = 0x07564429;
    private const uint PackageInfo27 = 0x06565527, PackageInfo28 = 0x06565528;
    private const uint AppInfoShard = 0x0756442A;

    private static readonly Dictionary<uint, string> Dirs = new();

    public static string LastReport { get; private set; } = "";

    public static string? InstallDir(string appId)
    {
        if (!uint.TryParse(appId, out var id)) return null;
        lock (Dirs) if (Dirs.TryGetValue(id, out var known)) return known;
        try
        {
            var root = SteamScanner.SteamPath();
            if (root == null) return null;
            AllApps(Path.Combine(root, "appcache"), new HashSet<uint> { id });
        }
        catch { }
        lock (Dirs) return Dirs.TryGetValue(id, out var dir) ? dir : null;
    }

    public static List<GameEntry> Owned()
    {
        var list = new List<GameEntry>();
        try
        {
            var root = SteamScanner.SteamPath();
            LastReport = $"ruta {root ?? "-"}";
            if (root == null) return list;
            var cache = Path.Combine(root, "appcache");
            var pkgFile = Path.Combine(cache, "packageinfo.vdf");
            var appFile = Path.Combine(cache, "appinfo.vdf");
            var shardDir = Path.Combine(cache, "appinfo");
            LastReport += $" · packageinfo {Magic(pkgFile)} · appinfo {Magic(appFile)}";
            if (Directory.Exists(shardDir)) LastReport += $" · fragmentos {Directory.GetFiles(shardDir, "appinfo_*.vdf").Length}";
            var owned = ReadPackageApps(pkgFile);
            LastReport += $" · apps en licencias {owned.Count}";
            if (owned.Count == 0) return list;

            foreach (var (id, name, type, os) in AllApps(cache, owned))
            {
                if (!type.Equals("game", StringComparison.OrdinalIgnoreCase)) continue;
                if (os.Length > 0 && !os.Contains("windows", StringComparison.OrdinalIgnoreCase)) continue;
                var appId = id.ToString();
                if (appId == SteamScanner.LosslessScalingAppId || string.IsNullOrWhiteSpace(name)) continue;
                list.Add(new GameEntry
                {
                    Id = $"steam:{appId}",
                    Title = name.Trim(),
                    Source = GameSource.Steam,
                    SteamAppId = appId,
                    LaunchTarget = $"steam://rungameid/{appId}",
                    IsInstalled = false
                });
            }
            LastReport += $" · juegos {list.Count}";
        }
        catch (Exception e) { LastReport += $" · error {e.GetType().Name}: {e.Message}"; }
        return list;
    }

    private static string Magic(string path)
    {
        try
        {
            if (!File.Exists(path)) return "no existe";
            using var f = File.OpenRead(path);
            var b = new byte[4];
            return f.Read(b, 0, 4) == 4 ? $"0x{BitConverter.ToUInt32(b, 0):X8} {f.Length / 1024} KB" : "vacío";
        }
        catch (Exception e) { return e.GetType().Name; }
    }

    private static HashSet<uint> ReadPackageApps(string path)
    {
        var apps = new HashSet<uint>();
        if (!File.Exists(path)) return apps;
        var b = File.ReadAllBytes(path);
        var magic = BitConverter.ToUInt32(b, 0);
        if (magic != PackageInfo27 && magic != PackageInfo28) return apps;
        int i = 8;
        while (i + 4 <= b.Length)
        {
            var pid = BitConverter.ToUInt32(b, i);
            i += 4;
            if (pid == 0xFFFFFFFF) break;
            i += 20 + 4 + (magic == PackageInfo28 ? 8 : 0);
            var kv = ReadKv(b, ref i, null);
            if (pid == 0) continue;
            foreach (var pkg in kv.Values.OfType<Dictionary<string, object>>())
                if (pkg.TryGetValue("appids", out var ids) && ids is Dictionary<string, object> map)
                    foreach (var v in map.Values)
                        if (v is int n && n > 0) apps.Add((uint)n);
        }
        return apps;
    }

    private static List<(uint Id, string Name, string Type, string Os)> AllApps(string cache, HashSet<uint> wanted)
    {
        var byId = new Dictionary<uint, (uint, string, string, string)>();
        foreach (var app in ReadApps(Path.Combine(cache, "appinfo.vdf"), wanted)) byId[app.Id] = app;
        var dir = Path.Combine(cache, "appinfo");
        if (Directory.Exists(dir))
            foreach (var file in Directory.EnumerateFiles(dir, "appinfo_*.vdf"))
                try { foreach (var app in ReadShard(file, wanted)) byId[app.Id] = app; } catch { }
        return byId.Values.ToList();
    }

    private static List<(uint Id, string Name, string Type, string Os)> ReadShard(string path, HashSet<uint> wanted)
    {
        var result = new List<(uint, string, string, string)>();
        var b = File.ReadAllBytes(path);
        if (b.Length < 0x2C || BitConverter.ToUInt32(b, 0) != AppInfoShard) return result;
        int count = BitConverter.ToInt32(b, 0x10);
        int tableSize = BitConverter.ToInt32(b, 0x14);
        int stringCount = BitConverter.ToInt32(b, 0x18);
        int stringSize = BitConverter.ToInt32(b, 0x1C);
        if (count <= 0 || tableSize < count * 12) return result;
        int stride = tableSize / count;
        int strings = 0x2C + tableSize;
        int data = strings + stringSize;
        var table = new string[stringCount];
        int j = strings;
        for (int k = 0; k < stringCount; k++) table[k] = ReadCString(b, ref j);
        for (int e = 0; e < count; e++)
        {
            int entry = 0x2C + e * stride;
            var appId = BitConverter.ToUInt32(b, entry);
            if (!wanted.Contains(appId)) continue;
            int start = data + BitConverter.ToInt32(b, entry + 4);
            int size = BitConverter.ToInt32(b, entry + 8);
            if (start < data || start + size > b.Length) continue;
            try
            {
                int p = start + 20;
                if (size <= 20 || b[p] != 0) p = start;
                var app = Parse(appId, ReadKv(b, ref p, table));
                if (app != null) result.Add(app.Value);
            }
            catch { }
        }
        return result;
    }

    private static (uint, string, string, string)? Parse(uint appId, Dictionary<string, object> kv)
    {
        if (kv.TryGetValue("appinfo", out var ai) && ai is Dictionary<string, object> info &&
            info.TryGetValue("config", out var cf) && cf is Dictionary<string, object> config &&
            config.TryGetValue("installdir", out var idir) && idir is string dirName && dirName.Length > 0)
            lock (Dirs) Dirs[appId] = dirName;
        if (kv.TryGetValue("appinfo", out ai) && ai is Dictionary<string, object> info2 &&
            info2.TryGetValue("common", out var c) && c is Dictionary<string, object> common)
            return (appId,
                common.TryGetValue("name", out var n) ? n as string ?? "" : "",
                common.TryGetValue("type", out var t) ? t as string ?? "" : "",
                common.TryGetValue("oslist", out var o) ? o as string ?? "" : "");
        return null;
    }

    private static IEnumerable<(uint Id, string Name, string Type, string Os)> ReadApps(string path, HashSet<uint> wanted)
    {
        var result = new List<(uint, string, string, string)>();
        if (!File.Exists(path)) return result;
        var b = File.ReadAllBytes(path);
        var magic = BitConverter.ToUInt32(b, 0);
        if (magic != AppInfo27 && magic != AppInfo28 && magic != AppInfo29) return result;

        int i = 8;
        string[]? table = null;
        if (magic == AppInfo29)
        {
            var offset = (int)BitConverter.ToInt64(b, 8);
            i = 16;
            int j = offset;
            var count = BitConverter.ToUInt32(b, j);
            j += 4;
            table = new string[count];
            for (int k = 0; k < count; k++) table[k] = ReadCString(b, ref j);
        }
        int header = magic == AppInfo27 ? 40 : 60;

        while (i + 8 <= b.Length)
        {
            var appId = BitConverter.ToUInt32(b, i);
            i += 4;
            if (appId == 0) break;
            var size = BitConverter.ToInt32(b, i);
            i += 4;
            int end = i + size;
            if (wanted.Contains(appId))
            {
                try
                {
                    int p = i + header;
                    var app = Parse(appId, ReadKv(b, ref p, table));
                    if (app != null) result.Add(app.Value);
                }
                catch { }
            }
            i = end;
        }
        return result;
    }

    private static string ReadCString(byte[] b, ref int i)
    {
        int start = i;
        while (b[i] != 0) i++;
        var s = Encoding.UTF8.GetString(b, start, i - start);
        i++;
        return s;
    }

    private static Dictionary<string, object> ReadKv(byte[] b, ref int i, string[]? table)
    {
        var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        while (true)
        {
            var type = b[i++];
            if (type == 8) return d;
            string key;
            if (table != null) { key = table[BitConverter.ToInt32(b, i)]; i += 4; }
            else key = ReadCString(b, ref i);
            object value;
            switch (type)
            {
                case 0: value = ReadKv(b, ref i, table); break;
                case 1: value = ReadCString(b, ref i); break;
                case 2: value = BitConverter.ToInt32(b, i); i += 4; break;
                case 3: value = BitConverter.ToSingle(b, i); i += 4; break;
                case 7: value = BitConverter.ToUInt64(b, i); i += 8; break;
                case 10: value = BitConverter.ToInt64(b, i); i += 8; break;
                default: throw new InvalidDataException();
            }
            d[key] = value;
        }
    }
}
