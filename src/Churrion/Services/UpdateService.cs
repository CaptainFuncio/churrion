using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace HandheldLauncher.Services;

public sealed record UpdateInfo(Version Version, string Tag, string InstallerUrl);

public static class UpdateService
{
    public const string Repo = "CaptainFuncio/churrion";
    public const string IssuesUrl = "https://github.com/" + Repo + "/issues/new/choose";
    public const string IssuesText = "github.com/" + Repo + "/issues";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("HandheldLauncher");
        return c;
    }

    public static Version Current => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);

    public static string CurrentText => Current.Revision > 0 ? $"{Current.Major}.{Current.Minor}.{Current.Build}.{Current.Revision}" : $"{Current.Major}.{Current.Minor}.{Current.Build}";

    public static string LastReport { get; private set; } = "";

    public static async Task<UpdateInfo?> CheckAsync()
    {
        try
        {
            using var resp = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            if (!resp.IsSuccessStatusCode)
            {
                LastReport = $"Actualizaciones: GitHub {(int)resp.StatusCode}";
                return null;
            }
            var json = await resp.Content.ReadAsStringAsync();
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
        catch (Exception ex) { LastReport = $"Actualizaciones: {ex.Message}"; }
        return null;
    }

    public static async Task<bool> InstallAsync(UpdateInfo info, Action<double>? progress)
    {
        try
        {
            var file = Path.Combine(Path.GetTempPath(), $"ChurrionSetup-{info.Tag}.exe");
            using (var resp = await Http.GetAsync(info.InstallerUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? 0, done = 0;
                await using var src = await resp.Content.ReadAsStreamAsync();
                await using var dst = File.Create(file);
                var buffer = new byte[1 << 16];
                int read;
                while ((read = await src.ReadAsync(buffer)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, read));
                    done += read;
                    if (total > 0) progress?.Invoke((double)done / total);
                }
            }
            Process.Start(new ProcessStartInfo(file, "--update") { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            LastReport = $"Actualizaciones: {ex.Message}";
            return false;
        }
    }

    private static string ResultPath => Path.Combine(AppPaths.Root, "update-result.json");

    public static (bool Ok, string? Error, string? Version)? TakeResult()
    {
        try
        {
            if (!File.Exists(ResultPath)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(ResultPath));
            var r = doc.RootElement;
            bool ok = r.TryGetProperty("Ok", out var o) && o.ValueKind == JsonValueKind.True;
            string? error = r.TryGetProperty("Error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
            string? version = r.TryGetProperty("Version", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            File.Delete(ResultPath);
            return (ok, error, version);
        }
        catch { return null; }
    }
}
