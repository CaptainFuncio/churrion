using System.IO;
using HandheldLauncher.Models;
using Microsoft.Win32;

namespace HandheldLauncher.Services;

public class GogScanner : IGameScanner
{
    public string Name => "GOG";

    public IEnumerable<GameEntry> Scan()
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
        if (root == null) yield break;

        foreach (var sub in root.GetSubKeyNames())
        {
            using var key = root.OpenSubKey(sub);
            if (key == null) continue;

            var id = key.GetValue("gameID") as string;
            var name = key.GetValue("gameName") as string;
            var exe = key.GetValue("exe") as string;
            var path = key.GetValue("path") as string;
            if (id == null || name == null || exe == null || !File.Exists(exe)) continue;

            yield return new GameEntry
            {
                Id = $"gog:{id}",
                Title = name,
                Source = GameSource.GOG,
                LaunchTarget = exe,
                Arguments = key.GetValue("launchParam") as string,
                WorkingDirectory = path,
                GogId = id,
                InstallPath = path,
                InstalledAt = File.GetCreationTime(exe)
            };
        }
    }
}
