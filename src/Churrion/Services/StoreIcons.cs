using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public static class StoreIcons
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<System.Windows.Media.ImageSource, System.Windows.Media.ImageSource> MonoCache = new();

    public static System.Windows.Media.ImageSource Mono(System.Windows.Media.ImageSource source)
    {
        if (source is not BitmapSource bmp) return source;
        if (MonoCache.TryGetValue(source, out var cached)) return cached;
        try
        {
            var bgra = new FormatConvertedBitmap(bmp, System.Windows.Media.PixelFormats.Bgra32, null, 0);
            int w = bgra.PixelWidth, h = bgra.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            bgra.CopyPixels(px, stride, 0);
            for (int i = 0; i < px.Length; i += 4)
            {
                double lum = (0.114 * px[i] + 0.587 * px[i + 1] + 0.299 * px[i + 2]) / 255.0;
                byte v = (byte)Math.Round(255 * (0.42 + 0.58 * lum));
                px[i] = px[i + 1] = px[i + 2] = v;
            }
            var mono = BitmapSource.Create(w, h, bmp.DpiX, bmp.DpiY, System.Windows.Media.PixelFormats.Bgra32, null, px, stride);
            mono.Freeze();
            MonoCache.AddOrUpdate(source, mono);
            return mono;
        }
        catch (Exception ex)
        {
            Diagnostics.Write($"Icono monocromo: {ex.Message}");
            return source;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint PrivateExtractIcons(string file, int index, int cx, int cy,
        IntPtr[] phicon, int[] piconid, uint nIcons, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(10) };

    public static BitmapSource? FromExe(string exe, int size = 128)
    {
        try
        {
            var handles = new IntPtr[1];
            var ids = new int[1];
            var n = PrivateExtractIcons(exe, 0, size, size, handles, ids, 1, 0);
            if (n == 0 || n == uint.MaxValue || handles[0] == IntPtr.Zero) return null;
            try
            {
                var src = Imaging.CreateBitmapSourceFromHIcon(handles[0], Int32Rect.Empty,
                                                               BitmapSizeOptions.FromEmptyOptions());
                src.Freeze();
                return src;
            }
            finally { DestroyIcon(handles[0]); }
        }
        catch { return null; }
    }

    public static Task<BitmapSource?> FromWebAsync(StoreEntry s) =>
        string.IsNullOrEmpty(s.IconDomain) ? Task.FromResult<BitmapSource?>(null) : FromDomainAsync(s.IconDomain, "store_" + s.WingetId);

    public static async Task<BitmapSource?> FromDomainAsync(string domain, string key)
    {
        var file = Path.Combine(AppPaths.Art, key + ".png");
        try
        {
            if (!File.Exists(file))
            {
                var url = $"https://www.google.com/s2/favicons?domain={domain}&sz=128";
                using var resp = await Http.GetAsync(url);
                if (!resp.IsSuccessStatusCode) return null;
                var bytes = await resp.Content.ReadAsByteArrayAsync();
                if (bytes.Length == 0) return null;
                await File.WriteAllBytesAsync(file, bytes);
            }
            return await Task.Run(() =>
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.UriSource = new Uri(file);
                bmp.DecodePixelWidth = 96;
                bmp.EndInit();
                bmp.Freeze();
                return (BitmapSource)bmp;
            });
        }
        catch
        {
            try { File.Delete(file); } catch { }
            return null;
        }
    }
}
