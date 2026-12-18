using System.IO;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HandheldLauncher.Models;
using Microsoft.Win32;

namespace HandheldLauncher.Services;

public sealed record UninstallEntry(string Key, string Name, string? Location, string? Command, string? Publisher, string? Icon);

public static class InstalledPrograms
{
    public static List<UninstallEntry> Read()
    {
        var list = new List<UninstallEntry>();
        const string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        var roots = new[]
        {
            RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64),
            RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32),
            RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64)
        };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var root in roots)
        {
            using (root)
            using (var key = root.OpenSubKey(path))
            {
                if (key == null) continue;
                foreach (var name in key.GetSubKeyNames())
                {
                    try
                    {
                        using var sub = key.OpenSubKey(name);
                        if (sub?.GetValue("DisplayName") is not string display || string.IsNullOrWhiteSpace(display)) continue;
                        if (!seen.Add(name)) continue;
                        list.Add(new UninstallEntry(name, display.Trim(),
                            (sub.GetValue("InstallLocation") as string)?.Trim().Trim('"'),
                            sub.GetValue("UninstallString") as string,
                            sub.GetValue("Publisher") as string,
                            sub.GetValue("DisplayIcon") as string));
                    }
                    catch { }
                }
            }
        }
        return list;
    }

    public static bool InOtherStore(string? dir) =>
        dir != null && (dir.Contains(@"\steamapps\", StringComparison.OrdinalIgnoreCase) ||
                        dir.Contains(@"\Epic Games\", StringComparison.OrdinalIgnoreCase));
}

public class UbisoftScanner : IGameScanner
{
    public string Name => "Ubisoft";

    public IEnumerable<GameEntry> Scan()
    {
        var list = new List<GameEntry>();
        var entries = InstalledPrograms.Read()
            .Where(e => e.Key.StartsWith("Uplay Install ", StringComparison.OrdinalIgnoreCase))
            .GroupBy(e => e.Key["Uplay Install ".Length..], StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var installs = root.OpenSubKey(@"SOFTWARE\Ubisoft\Launcher\Installs");
            if (installs == null) continue;
            foreach (var id in installs.GetSubKeyNames())
            {
                try
                {
                    using var k = installs.OpenSubKey(id);
                    var dir = (k?.GetValue("InstallDir") as string)?.Replace('/', '\\').TrimEnd('\\');
                    if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || InstalledPrograms.InOtherStore(dir + "\\")) continue;
                    if (list.Any(g => g.Id == "ubisoft:" + id)) continue;
                    entries.TryGetValue(id, out var entry);
                    var title = entry?.Name ?? Path.GetFileName(dir);
                    list.Add(new GameEntry
                    {
                        Id = "ubisoft:" + id,
                        Title = title,
                        Source = GameSource.Ubisoft,
                        LaunchTarget = $"uplay://launch/{id}/0",
                        InstallPath = dir,
                        InstalledAt = Directory.GetCreationTime(dir),
                        UninstallCommand = entry?.Command,
                        IsInstalled = true
                    });
                }
                catch { }
            }
        }
        return list;
    }
}

public class EaScanner : IGameScanner
{
    public string Name => "EA";

    public IEnumerable<GameEntry> Scan()
    {
        var list = new List<GameEntry>();
        foreach (var e in InstalledPrograms.Read())
        {
            try
            {
                if (string.IsNullOrEmpty(e.Location) || !Directory.Exists(e.Location)) continue;
                if (InstalledPrograms.InOtherStore(e.Location.TrimEnd('\\') + "\\")) continue;
                var data = Path.Combine(e.Location, "__Installer", "installerdata.xml");
                bool ea = (e.Publisher?.Contains("Electronic Arts", StringComparison.OrdinalIgnoreCase) ?? false) ||
                          (e.Command?.Contains("EAInstaller", StringComparison.OrdinalIgnoreCase) ?? false);
                if (!ea || !File.Exists(data)) continue;

                var doc = XDocument.Load(data);
                var content = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "contentID")?.Value?.Trim();
                if (string.IsNullOrEmpty(content)) continue;
                var title = doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "gameTitle" &&
                                ((string?)x.Attribute("locale"))?.StartsWith("es", StringComparison.OrdinalIgnoreCase) == true)?.Value
                         ?? doc.Descendants().FirstOrDefault(x => x.Name.LocalName == "gameTitle")?.Value
                         ?? e.Name;

                if (list.Any(g => g.Id == "ea:" + content)) continue;
                var exe = LauncherExe(doc, e.Location);
                list.Add(new GameEntry
                {
                    Id = "ea:" + content,
                    Title = string.IsNullOrWhiteSpace(title) ? e.Name : title.Trim(),
                    Source = GameSource.EA,
                    LaunchTarget = exe ?? $"origin2://game/launch?offerIds={Uri.EscapeDataString(content)}&autoDownload=1",
                    WorkingDirectory = exe != null ? Path.GetDirectoryName(exe) : null,
                    InstallPath = e.Location,
                    InstalledAt = Directory.GetCreationTime(e.Location),
                    UninstallCommand = e.Command,
                    IsInstalled = true
                });
            }
            catch { }
        }
        return list;
    }

    private static string? LauncherExe(XDocument doc, string dir)
    {
        foreach (var fp in doc.Descendants().Where(x => x.Name.LocalName == "filePath"))
        {
            var raw = fp.Value.Trim();
            if (!raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) continue;
            var rel = Regex.Replace(raw, @"^\[[^\]]*\]", "").TrimStart('\\', '/');
            var full = Path.IsPathRooted(rel) ? rel : Path.Combine(dir, rel);
            if (File.Exists(full)) return full;
        }
        return null;
    }
}

public class BattleNetScanner : IGameScanner
{
    public string Name => "Battle.net";

    private static readonly Dictionary<string, string> Codes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["diablo3"] = "D3", ["wow"] = "WoW", ["wow_classic"] = "WoWC", ["wow_classic_era"] = "WoWC",
        ["hs_beta"] = "WTCG", ["heroes"] = "Hero", ["pro"] = "Pro", ["s1"] = "S1", ["s2"] = "S2",
        ["w3"] = "W3", ["osi"] = "OSI", ["fenris"] = "Fen", ["anbs"] = "ANBS", ["viper"] = "VIPR",
        ["odin"] = "ODIN", ["lazarus"] = "LAZR", ["zeus"] = "ZEUS", ["fore"] = "FORE", ["auks"] = "AUKS",
        ["rtro"] = "RTRO", ["wlby"] = "WLBY", ["gryphon"] = "GRY"
    };

    public static string? ClientPath()
    {
        foreach (var p in new[]
                 {
                     Environment.ExpandEnvironmentVariables(@"%ProgramFiles(x86)%\Battle.net\Battle.net.exe"),
                     Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\Battle.net\Battle.net.exe")
                 })
            if (File.Exists(p)) return p;
        return null;
    }

    public IEnumerable<GameEntry> Scan()
    {
        var list = new List<GameEntry>();
        var client = ClientPath();
        if (client == null) return list;

        foreach (var e in InstalledPrograms.Read())
        {
            try
            {
                if (e.Command == null || !e.Command.Contains("Blizzard Uninstaller", StringComparison.OrdinalIgnoreCase)) continue;
                var m = Regex.Match(e.Command, @"--uid=([^\s""]+)");
                if (!m.Success) continue;
                var uid = m.Groups[1].Value;
                if (uid.Equals("battle.net", StringComparison.OrdinalIgnoreCase) || uid.Equals("agent", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrEmpty(e.Location) && !Directory.Exists(e.Location)) continue;
                var code = Codes.TryGetValue(uid, out var c) ? c : uid.ToUpperInvariant();
                if (list.Any(g => g.Id == "battlenet:" + uid)) continue;
                list.Add(new GameEntry
                {
                    Id = "battlenet:" + uid,
                    Title = e.Name,
                    Source = GameSource.BattleNet,
                    LaunchTarget = client,
                    Arguments = $"--exec=\"launch {code}\"",
                    InstallPath = e.Location,
                    InstalledAt = !string.IsNullOrEmpty(e.Location) ? Directory.GetCreationTime(e.Location) : null,
                    UninstallCommand = e.Command,
                    IsInstalled = true
                });
            }
            catch { }
        }
        return list;
    }
}
