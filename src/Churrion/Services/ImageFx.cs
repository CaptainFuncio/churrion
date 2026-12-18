using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HandheldLauncher.Services;

public static class ImageFx
{
    public static BitmapSource Blur(BitmapSource src, int targetWidth, int radius, int passes)
    {
        double s = Math.Min(1.0, (double)targetWidth / src.PixelWidth);
        BitmapSource scaled = s < 1 ? new TransformedBitmap(src, new ScaleTransform(s, s)) : src;
        var conv = new FormatConvertedBitmap(scaled, PixelFormats.Pbgra32, null, 0);

        int w = conv.PixelWidth, h = conv.PixelHeight, stride = w * 4;
        var a = new byte[h * stride];
        conv.CopyPixels(a, stride, 0);
        var b = new byte[a.Length];

        for (int p = 0; p < passes; p++)
        {
            BoxH(a, b, w, h, radius);
            BoxV(b, a, w, h, radius);
        }

        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, a, stride);
        bmp.Freeze();
        return bmp;
    }

    private static void BoxH(byte[] src, byte[] dst, int w, int h, int r)
    {
        int div = 2 * r + 1;
        for (int y = 0; y < h; y++)
        {
            int row = y * w * 4;
            for (int c = 0; c < 4; c++)
            {
                int sum = 0;
                for (int k = -r; k <= r; k++) sum += src[row + Math.Clamp(k, 0, w - 1) * 4 + c];
                for (int x = 0; x < w; x++)
                {
                    dst[row + x * 4 + c] = (byte)(sum / div);
                    int add = Math.Min(x + r + 1, w - 1), rem = Math.Max(x - r, 0);
                    sum += src[row + add * 4 + c] - src[row + rem * 4 + c];
                }
            }
        }
    }

    private static void BoxV(byte[] src, byte[] dst, int w, int h, int r)
    {
        int div = 2 * r + 1, stride = w * 4;
        for (int x = 0; x < w; x++)
        {
            for (int c = 0; c < 4; c++)
            {
                int col = x * 4 + c, sum = 0;
                for (int k = -r; k <= r; k++) sum += src[Math.Clamp(k, 0, h - 1) * stride + col];
                for (int y = 0; y < h; y++)
                {
                    dst[y * stride + col] = (byte)(sum / div);
                    int add = Math.Min(y + r + 1, h - 1), rem = Math.Max(y - r, 0);
                    sum += src[add * stride + col] - src[rem * stride + col];
                }
            }
        }
    }
}
