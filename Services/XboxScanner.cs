using System.IO;
using HandheldLauncher.Models;
using Windows.Management.Deployment;

namespace HandheldLauncher.Services;

public class XboxScanner : IGameScanner
{
    public string Name => "Xbox";

    public IEnumerable<GameEntry> Scan()
    {
        var list = new List<GameEntry>();
        IEnumerable<Windows.ApplicationModel.Package> packages;
        try { packages = new PackageManager().FindPackagesForUser(string.Empty); }
        catch { return list; }

        foreach (var p in packages)
        {
            try
            {
                if (p.IsFramework || p.IsResourcePackage) continue;
                var location = p.InstalledLocation?.Path;
                if (location == null || !File.Exists(Path.Combine(location, "MicrosoftGame.config"))) continue;

                var app = p.GetAppListEntries().FirstOrDefault();
                if (app == null) continue;

                list.Add(new GameEntry
                {
                    Id = "xbox:" + p.Id.FamilyName,
                    Title = p.DisplayName,
                    Source = GameSource.Xbox,
                    LaunchTarget = "explorer.exe",
                    Arguments = @"shell:AppsFolder\" + app.AppUserModelId,
                    InstalledAt = p.InstalledDate.LocalDateTime,
                    InstallPath = location,
                    PackageFullName = p.Id.FullName
                });
            }
            catch { }
        }
        return list;
    }
}
