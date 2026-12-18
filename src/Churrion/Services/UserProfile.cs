using System.IO;
using System.Windows.Media.Imaging;

namespace HandheldLauncher.Services;

public static class UserProfile
{
    private const long SteamIdBase = 76561197960265728;

    public static string Name { get; private set; } = Environment.UserName;
    public static BitmapSource? Avatar { get; private set; }

    public static async Task LoadAsync()
    {
        Avatar = await Task.Run(SteamAvatar) ?? await WindowsPictureAsync();
    }

    private static BitmapSource? SteamAvatar()
    {
        try
        {
            if (SteamScanner.SteamPath() is not { } root) return null;
            var users = Path.Combine(root, "userdata");
            if (!Directory.Exists(users)) return null;
            var account = Directory.EnumerateDirectories(users)
                .Where(d => File.Exists(Path.Combine(d, "config", "localconfig.vdf")))
                .OrderByDescending(d => File.GetLastWriteTimeUtc(Path.Combine(d, "config", "localconfig.vdf")))
                .Select(Path.GetFileName)
                .FirstOrDefault();
            if (!long.TryParse(account, out var id)) return null;
            var file = Path.Combine(root, "config", "avatarcache", (SteamIdBase + id) + ".png");
            return File.Exists(file) ? Load(File.ReadAllBytes(file)) : null;
        }
        catch { return null; }
    }

    private static async Task<BitmapSource?> WindowsPictureAsync()
    {
        try
        {
            var users = await Windows.System.User.FindAllAsync();
            var user = users.FirstOrDefault();
            if (user == null) return null;
            if (await user.GetPropertyAsync(Windows.System.KnownUserProperties.DisplayName) is string display && display.Length > 0)
                Name = display;
            var picture = await user.GetPictureAsync(Windows.System.UserPictureSize.Size208x208);
            if (picture == null) return null;
            using var stream = await picture.OpenReadAsync();
            using var input = stream.AsStreamForRead();
            using var copy = new MemoryStream();
            await input.CopyToAsync(copy);
            return copy.Length > 0 ? Load(copy.ToArray()) : null;
        }
        catch { return null; }
    }

    private static BitmapSource? Load(byte[] bytes)
    {
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.StreamSource = new MemoryStream(bytes);
            bmp.DecodePixelWidth = 208;
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();
            return bmp;
        }
        catch { return null; }
    }
}
