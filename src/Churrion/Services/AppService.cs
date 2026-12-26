using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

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

public sealed class CustomApp
{
    public string Name { get; set; } = "";
    public string Target { get; set; } = "";
}

public sealed record InstalledApp(string Name, string Target, ImageSource? Icon);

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

    public static AppEntry FromCustom(CustomApp c) => new() { Id = "custom:" + c.Target, Name = c.Name, Aumid = c.Target };

    public static Task<List<InstalledApp>> ListInstalledAsync(ISet<string> skip) => RunSta(() =>
    {
        var list = new List<InstalledApp>();
        var type = Type.GetTypeFromProgID("Shell.Application");
        if (type == null) return list;
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic folder = shell.NameSpace("shell:AppsFolder");
        dynamic items = folder.Items();
        int count = items.Count;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < count; i++)
        {
            dynamic item = items.Item(i);
            string name = item.Name;
            string target = item.Path;
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(target)) continue;
            if (skip.Contains(target) || !seen.Add(name) || Junk(name, target)) continue;
            list.Add(new InstalledApp(name, target, ShellIcon(@"shell:AppsFolder\" + target)));
        }
        Marshal.FinalReleaseComObject(shell);
        return list.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    });

    private static readonly string[] JunkWords = { "uninstall", "desinstal", "readme", "léame", "help", "ayuda", "manual", "release notes", "website", "sitio web" };
    private static readonly string[] JunkExt = { ".url", ".chm", ".txt", ".pdf", ".html", ".htm", ".ini", ".log", ".msc" };

    private static bool Junk(string name, string target) =>
        target.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
        target.Contains("HandheldLauncher", StringComparison.OrdinalIgnoreCase) ||
        JunkExt.Any(e => target.EndsWith(e, StringComparison.OrdinalIgnoreCase)) ||
        JunkWords.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));

    private static Task<T> RunSta<T>(Func<T> work)
    {
        var tcs = new TaskCompletionSource<T>();
        var thread = new Thread(() =>
        {
            try { tcs.SetResult(work()); }
            catch (Exception ex) { tcs.SetException(ex); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }

    public static BitmapSource? ShellIcon(string parsingName, int size = 96)
    {
        IntPtr hbm = IntPtr.Zero;
        try
        {
            var iid = typeof(IShellItemImageFactory).GUID;
            SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out var factory);
            if (factory.GetImage(new NativeSize { Cx = size, Cy = size }, 0x1 | 0x4, out hbm) != 0 || hbm == IntPtr.Zero) return null;
            var info = new BitmapInfoHeader { Size = 40, Width = size, Height = -size, Planes = 1, BitCount = 32 };
            var px = new byte[size * size * 4];
            var dc = GetDC(IntPtr.Zero);
            try { if (GetDIBits(dc, hbm, 0, (uint)size, px, ref info, 0) == 0) return null; }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            bool alpha = false;
            for (int i = 3; i < px.Length; i += 4) if (px[i] != 0) { alpha = true; break; }
            if (!alpha) for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            var bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, px, size * 4);
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
        finally { if (hbm != IntPtr.Zero) DeleteObject(hbm); }
    }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(NativeSize size, int flags, out IntPtr bitmap);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeSize { public int Cx, Cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ClrUsed, ClrImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, IntPtr bindCtx, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);

    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint start, uint lines, byte[] bits, ref BitmapInfoHeader info, uint usage);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);

    public static async Task LoadIconAsync(AppEntry app)
    {
        if (app.Icon != null) return;
        if (app.Id.StartsWith("custom:", StringComparison.Ordinal))
        {
            app.Icon = await RunSta(() => (ImageSource?)ShellIcon(@"shell:AppsFolder\" + app.Aumid));
            return;
        }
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
