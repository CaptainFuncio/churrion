using System.Diagnostics;
using System.IO;
using HandheldLauncher.Models;
using Microsoft.Win32;
using Windows.Management.Deployment;

namespace HandheldLauncher.Services;

public static class StoreService
{
    public static List<StoreEntry> Create() => new()
    {
        new("Steam", "#66C0F4", "Valve.Steam", "https://store.steampowered.com/about/",
            new[] { @"%ProgramFiles(x86)%\Steam\steam.exe", @"%ProgramFiles%\Steam\steam.exe" },
            new[] { "Steam" }, "steam://open/main") { Source = GameSource.Steam, IconDomain = "store.steampowered.com" },

        new("Epic Games", "#D9D9D9", "EpicGames.EpicGamesLauncher", "https://store.epicgames.com/download",
            new[]
            {
                @"%ProgramFiles(x86)%\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe",
                @"%ProgramFiles(x86)%\Epic Games\Launcher\Portal\Binaries\Win32\EpicGamesLauncher.exe",
                @"%ProgramFiles%\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe",
                @"%LocalAppData%\Epic Games\Launcher\EpicGamesLauncher.exe",
                @"%ProgramFiles%\Epic Games\Launcher\EpicGamesLauncher.exe"
            },
            new[] { "Epic Games Launcher" }, "com.epicgames.launcher://store") { Source = GameSource.Epic, IconDomain = "store.epicgames.com" },

        new("GOG Galaxy", "#B45CE6", "GOG.Galaxy", "https://www.gog.com/galaxy",
            new[] { @"%ProgramFiles(x86)%\GOG Galaxy\GalaxyClient.exe", @"%ProgramFiles%\GOG Galaxy\GalaxyClient.exe" },
            new[] { "GOG GALAXY" }, null) { Source = GameSource.GOG, IconDomain = "www.gog.com" },

        new("EA app", "#FF5A5A", "ElectronicArts.EADesktop", "https://www.ea.com/ea-app",
            new[] { @"%ProgramFiles%\Electronic Arts\EA Desktop\EA Desktop\EADesktop.exe" },
            new[] { "EA app" }, null) { Source = GameSource.EA, IconDomain = "www.ea.com" },

        new("Ubisoft Connect", "#4C8DFF", "Ubisoft.Connect", "https://ubisoftconnect.com/",
            new[]
            {
                @"%ProgramFiles(x86)%\Ubisoft\Ubisoft Game Launcher\UbisoftConnect.exe",
                @"%ProgramFiles(x86)%\Ubisoft\Ubisoft Game Launcher\upc.exe"
            },
            new[] { "Ubisoft Connect" }, "uplay://") { Source = GameSource.Ubisoft, IconDomain = "ubisoftconnect.com" },

        new("Battle.net", "#2AA3FF", "Blizzard.BattleNet", "https://download.battle.net/",
            new[] { @"%ProgramFiles(x86)%\Battle.net\Battle.net Launcher.exe", @"%ProgramFiles(x86)%\Battle.net\Battle.net.exe" },
            new[] { "Battle.net" }, "battlenet://") { Source = GameSource.BattleNet, IconDomain = "battle.net" },

        new("Xbox", "#2BB24C", "9MV0B5HZVK9Z", "https://www.xbox.com/apps/xbox-app-for-pc",
            Array.Empty<string>(), Array.Empty<string>(), null)
        {
            Source = GameSource.Xbox,
            IconDomain = "www.xbox.com",
            WingetSource = "msstore",
            PackageFamily = "Microsoft.GamingApp_8wekyb3d8bbwe",
            Aumid = "Microsoft.GamingApp_8wekyb3d8bbwe!Microsoft.Xbox.App"
        },
    };

    private record UninstallInfo(string Name, string? Icon, string? Location);

    public static Dictionary<StoreEntry, (bool Installed, string? Exe)> DetectAll(IEnumerable<StoreEntry> stores)
    {
        var uninstall = ReadUninstallEntries();
        var result = new Dictionary<StoreEntry, (bool, string?)>();

        foreach (var s in stores)
        {
            string? exe = null;

            if (s.PackageFamily != null)
            {
                result[s] = (PackageInstalled(s.PackageFamily), null);
                continue;
            }

            if (s.WingetId == "Valve.Steam" &&
                Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe", null) is string se)
            {
                se = se.Replace('/', '\\');
                if (File.Exists(se)) exe = se;
            }

            exe ??= s.ExeCandidates.Select(Environment.ExpandEnvironmentVariables).FirstOrDefault(File.Exists);

            bool installed = exe != null;
            if (!installed)
            {
                var entry = uninstall.FirstOrDefault(u =>
                    s.UninstallNames.Any(n => u.Name.StartsWith(n, StringComparison.OrdinalIgnoreCase)));
                if (entry != null)
                {
                    installed = true;
                    exe = ExeFromIcon(entry.Icon);
                }
            }

            result[s] = (installed, exe);
        }
        return result;
    }

    private static bool PackageInstalled(string family)
    {
        try { return new PackageManager().FindPackagesForUser(string.Empty, family).Any(); }
        catch { return false; }
    }

    private static List<UninstallInfo> ReadUninstallEntries()
    {
        var list = new List<UninstallInfo>();
        var roots = new (RegistryKey Hive, string Path)[]
        {
            (Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
            (Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        };

        foreach (var (hive, path) in roots)
        {
            try
            {
                using var root = hive.OpenSubKey(path);
                if (root == null) continue;
                foreach (var name in root.GetSubKeyNames())
                {
                    using var k = root.OpenSubKey(name);
                    if (k?.GetValue("DisplayName") is not string dn) continue;
                    list.Add(new UninstallInfo(dn, k.GetValue("DisplayIcon") as string, k.GetValue("InstallLocation") as string));
                }
            }
            catch { }
        }
        return list;
    }

    private static string? ExeFromIcon(string? icon)
    {
        if (string.IsNullOrWhiteSpace(icon)) return null;
        var p = icon.Trim().Trim('"');
        var comma = p.LastIndexOf(',');
        if (comma > 2 && !p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) p = p[..comma];
        p = p.Trim('"');
        return p.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(p) ? p : null;
    }

    public static bool Launch(StoreEntry s)
    {
        if (s.Aumid != null)
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\" + s.Aumid) { UseShellExecute = true });
                return true;
            }
            catch { return false; }
        }

        var target = s.ExePath ?? s.Protocol;
        if (target == null) return false;
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }

    private static string WingetPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Microsoft", "WindowsApps", "winget.exe");

    public static bool WingetAvailable => File.Exists(WingetPath);

    public static async Task<bool> InstallAsync(StoreEntry s)
    {
        try
        {
            var psi = new ProcessStartInfo(WingetPath,
                $"install --id {s.WingetId} --exact --silent --source {s.WingetSource} " +
                "--accept-source-agreements --accept-package-agreements --disable-interactivity")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            var outTask = p.StandardOutput.ReadToEndAsync();
            var errTask = p.StandardError.ReadToEndAsync();
            await p.WaitForExitAsync();
            await Task.WhenAll(outTask, errTask);
            Debug.WriteLine($"winget {s.WingetId}: {p.ExitCode}\n{outTask.Result}");
            return p.ExitCode == 0;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"winget {s.WingetId}: {ex.Message}");
            return false;
        }
    }

    public static void OpenDownloadPage(StoreEntry s)
    {
        try { Process.Start(new ProcessStartInfo(s.DownloadUrl) { UseShellExecute = true }); } catch { }
    }
}
