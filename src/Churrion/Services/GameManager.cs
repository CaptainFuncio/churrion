using System.Diagnostics;
using System.IO;
using HandheldLauncher.Models;
using Windows.Management.Deployment;

namespace HandheldLauncher.Services;

public enum ManageResult { Done, InStore, OpenedStore, Failed }

public static class GameManager
{
    public static bool CanInstall(GameEntry g) => g.Source switch
    {
        GameSource.Steam => g.SteamAppId != null,
        GameSource.Epic => g.EpicNamespace != null && g.EpicItemId != null && g.EpicAppName != null,
        GameSource.GOG => g.GogId != null,
        GameSource.Xbox => g.Id.StartsWith("xbox:"),
        _ => false
    };

    public static bool Install(GameEntry g) => g.Source switch
    {
        GameSource.Steam when g.SteamAppId != null => Open($"steam://install/{g.SteamAppId}"),
        GameSource.Epic when CanInstall(g) =>
            Open($"com.epicgames.launcher://apps/{g.EpicNamespace}%3A{g.EpicItemId}%3A{g.EpicAppName}?action=install"),
        GameSource.GOG when g.GogId != null => Open($"goggalaxy://openGameView/gog_{g.GogId}"),
        GameSource.Xbox => Open(XboxAccount.InstallUri(g)),
        _ => false
    };

    public static async Task<ManageResult> UninstallAsync(GameEntry g)
    {
        switch (g.Source)
        {
            case GameSource.Steam when g.SteamAppId != null:
                return Open($"steam://uninstall/{g.SteamAppId}") ? ManageResult.InStore : ManageResult.Failed;

            case GameSource.Epic:
                return Open("com.epicgames.launcher://store/library") ? ManageResult.InStore : ManageResult.Failed;

            case GameSource.GOG when g.InstallPath != null:
                var uninstaller = Directory.Exists(g.InstallPath)
                    ? Directory.EnumerateFiles(g.InstallPath, "unins*.exe").OrderBy(f => f).FirstOrDefault()
                    : null;
                if (uninstaller == null) return OpenStoreApp(g) ? ManageResult.OpenedStore : ManageResult.Failed;
                try
                {
                    using var p = Process.Start(new ProcessStartInfo(uninstaller, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART")
                    {
                        UseShellExecute = true
                    });
                    if (p == null) return ManageResult.Failed;
                    await p.WaitForExitAsync();
                    return p.ExitCode == 0 ? ManageResult.Done : ManageResult.Failed;
                }
                catch { return ManageResult.Failed; }

            case GameSource.Xbox when g.PackageFullName != null:
                try
                {
                    var r = await new PackageManager().RemovePackageAsync(g.PackageFullName);
                    return r.IsRegistered ? ManageResult.Failed : ManageResult.Done;
                }
                catch { return ManageResult.Failed; }

            case GameSource.EA or GameSource.Ubisoft or GameSource.BattleNet when g.UninstallCommand != null && RunUninstall(g.UninstallCommand):
                return ManageResult.InStore;

            default:
                return OpenStoreApp(g) ? ManageResult.OpenedStore : ManageResult.Failed;
        }
    }

    public static bool OpenStoreApp(GameEntry g) => g.Source switch
    {
        GameSource.Steam => Open("steam://open/games"),
        GameSource.Epic => Open("com.epicgames.launcher://store/library"),
        GameSource.GOG => Open(g.GogId != null ? $"goggalaxy://openGameView/gog_{g.GogId}" : "goggalaxy://"),
        GameSource.Ubisoft => StartExe(UbisoftExe()) || Open("uplay://"),
        GameSource.EA => Open("origin2://library/open"),
        GameSource.BattleNet => Open("battlenet://"),
        GameSource.Xbox => Open("ms-settings:appsfeatures"),
        _ => false
    };

    private static string? UbisoftExe()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher")
                            ?? Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Ubisoft\Launcher");
            if (key?.GetValue("InstallDir") is not string dir) return null;
            return new[] { "UbisoftConnect.exe", "upc.exe" }.Select(f => Path.Combine(dir, f)).FirstOrDefault(File.Exists);
        }
        catch { return null; }
    }

    private static bool StartExe(string? exe)
    {
        if (exe == null) return false;
        try
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }

    private static bool RunUninstall(string command)
    {
        command = command.Trim();
        if (command.Contains("://")) return Open(command);
        string exe, args;
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            exe = command[1..end];
            args = command[(end + 1)..].Trim();
        }
        else
        {
            int space = command.IndexOf(".exe ", StringComparison.OrdinalIgnoreCase);
            exe = space < 0 ? command : command[..(space + 4)];
            args = space < 0 ? "" : command[(space + 5)..];
        }
        try
        {
            Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }

    private static bool Open(string uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }
}
