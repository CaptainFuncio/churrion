using System.Diagnostics;
using System.IO;
using System.Windows.Media;

namespace HandheldLauncher.Services;

public sealed class AppEntry
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public string? Exe { get; init; }
    public string Args { get; init; } = "";
    public string? Aumid { get; init; }
    public string? IconExe { get; init; }
    public string? IconDomain { get; init; }
    public ImageSource? Icon { get; set; }
}

public static class AppService
{
    private const string TvAgent = "Mozilla/5.0 (SMART-TV; Linux; Tizen 6.0) AppleWebKit/537.36 (KHTML, like Gecko) 76.0.3809.146/6.0 TV Safari/537.36";

    private static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    private static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private static string Pf => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
    private static string Pf86 => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

    private static string WebProfile => Path.Combine(AppPaths.Root, "web");

    public static List<AppEntry> Detect()
    {
        var list = new List<AppEntry>();
        var edge = First(Path.Combine(Pf86, @"Microsoft\Edge\Application\msedge.exe"), Path.Combine(Pf, @"Microsoft\Edge\Application\msedge.exe"));

        if (edge != null)
        {
            list.Add(Web("youtube", "YouTube", edge, "https://www.youtube.com/tv", "youtube.com", TvAgent));
            list.Add(Web("xcloud", "Xbox Cloud Gaming", edge, "https://www.xbox.com/play", "xbox.com", null));
            list.Add(Web("twitch", "Twitch", edge, "https://www.twitch.tv", "twitch.tv", null));
        }

        if (First(Path.Combine(Local, @"NVIDIA Corporation\GeForceNOW\CEF\GeForceNOW.exe")) is { } gfn)
            list.Add(new AppEntry { Id = "gfn", Name = "GeForce NOW", Exe = gfn, IconExe = gfn });

        if (First(Path.Combine(Pf, @"Moonlight Game Streaming\Moonlight.exe")) is { } moon)
            list.Add(new AppEntry { Id = "moonlight", Name = "Moonlight", Exe = moon, IconExe = moon });

        if (First(Path.Combine(Pf, @"Parsec\parsecd.exe"), Path.Combine(Roaming, @"Parsec\parsecd.exe")) is { } parsec)
            list.Add(new AppEntry { Id = "parsec", Name = "Parsec", Exe = parsec, IconExe = parsec });

        var discordUpdate = Path.Combine(Local, @"Discord\Update.exe");
        if (File.Exists(discordUpdate))
            list.Add(new AppEntry
            {
                Id = "discord", Name = "Discord", Exe = discordUpdate, Args = "--processStart Discord.exe",
                IconExe = LatestApp(Path.Combine(Local, "Discord"), "Discord.exe"), IconDomain = "discord.com"
            });

        if (First(Path.Combine(Roaming, @"Spotify\Spotify.exe")) is { } spotify)
            list.Add(new AppEntry { Id = "spotify", Name = "Spotify", Exe = spotify, IconExe = spotify });
        else if (Package("SpotifyAB.SpotifyMusic_zpdnekdrzrea0"))
            list.Add(new AppEntry { Id = "spotify", Name = "Spotify", Aumid = "SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify", IconDomain = "spotify.com" });

        if (Package("4DF9E0F8.Netflix_mcm4njqhnhss8"))
            list.Add(new AppEntry { Id = "netflix", Name = "Netflix", Aumid = "4DF9E0F8.Netflix_mcm4njqhnhss8!Netflix.App", IconDomain = "netflix.com" });

        if (edge != null)
            list.Add(new AppEntry { Id = "browser", Name = "Microsoft Edge", Exe = edge, IconExe = edge });

        return list;
    }

    public static bool Launch(AppEntry app)
    {
        try
        {
            if (app.Aumid != null)
                Process.Start(new ProcessStartInfo("explorer.exe", @"shell:AppsFolder\" + app.Aumid) { UseShellExecute = true });
            else if (app.Exe != null)
                Process.Start(new ProcessStartInfo(app.Exe, app.Args) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(app.Exe) ?? "" });
            else return false;
            Diagnostics.Write($"App abierta: {app.Name}");
            return true;
        }
        catch (Exception ex)
        {
            Diagnostics.Write($"App {app.Name}: {ex.Message}");
            return false;
        }
    }

    public static async Task LoadIconAsync(AppEntry app)
    {
        if (app.Icon != null) return;
        if (app.IconExe != null && StoreIcons.FromExe(app.IconExe) is { } exeIcon) { app.Icon = exeIcon; return; }
        if (app.IconDomain != null) app.Icon = await StoreIcons.FromDomainAsync(app.IconDomain, "app_" + app.Id);
    }

    private static AppEntry Web(string id, string name, string edge, string url, string domain, string? agent)
    {
        var args = $"--user-data-dir=\"{Path.Combine(WebProfile, id)}\" --app={url} --start-fullscreen --no-first-run";
        if (agent != null) args += $" --user-agent=\"{agent}\"";
        return new AppEntry { Id = id, Name = name, Exe = edge, Args = args, IconDomain = domain };
    }

    private static string? First(params string[] paths) => paths.FirstOrDefault(File.Exists);

    private static bool Package(string family) => Directory.Exists(Path.Combine(Local, "Packages", family));

    private static string? LatestApp(string root, string exe)
    {
        try
        {
            return Directory.GetDirectories(root, "app-*").OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase)
                .Select(d => Path.Combine(d, exe)).FirstOrDefault(File.Exists);
        }
        catch { return null; }
    }
}
