using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace HandheldLauncher.Services;

public sealed record UpdateInfo(Version Version, string Tag, string InstallerUrl);

public static class UpdateService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("HandheldLauncher");
        return c;
    }

    public static Version Current => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);

    public static string CurrentText => $"{Current.Major}.{Current.Minor}.{Current.Build}";

    public static async Task<UpdateInfo?> CheckAsync(string repo)
    {
        if (string.IsNullOrWhiteSpace(repo) || !repo.Contains('/')) return null;
        try
        {
            var json = await Http.GetStringAsync($"https://api.github.com/repos/{repo.Trim()}/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version) || version <= Current) return null;
            foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return new UpdateInfo(version, tag, a.GetProperty("browser_download_url").GetString() ?? "");
            }
        }
        catch { }
        return null;
    }

    public static async Task<bool> InstallAsync(UpdateInfo info)
    {
        try
        {
            var file = Path.Combine(Path.GetTempPath(), $"HandheldLauncherSetup-{info.Tag}.exe");
            await using (var src = await Http.GetStreamAsync(info.InstallerUrl))
            await using (var dst = File.Create(file))
                await src.CopyToAsync(dst);
            Process.Start(new ProcessStartInfo(file, "/SILENT /SUPPRESSMSGBOXES /NORESTART") { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }
}
