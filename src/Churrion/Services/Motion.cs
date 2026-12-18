using System.Windows.Media.Animation;

namespace HandheldLauncher.Services;

public static class Motion
{
    public const double Ring = 3;
    public static readonly TimeSpan Fast = TimeSpan.FromMilliseconds(160);
    public static readonly TimeSpan Normal = TimeSpan.FromMilliseconds(260);
    public static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(420);
    public static readonly IEasingFunction Out = Frozen(new CubicEase { EasingMode = EasingMode.EaseOut });
    public static readonly IEasingFunction InOut = Frozen(new CubicEase { EasingMode = EasingMode.EaseInOut });
    public static readonly IEasingFunction Spring = Frozen(new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.5 });

    public static TimeSpan T(double ms) => ms <= 1 ? TimeSpan.FromMilliseconds(1)
        : ms <= 190 ? Fast
        : ms <= 330 ? Normal
        : ms <= 600 ? Slow
        : TimeSpan.FromMilliseconds(ms);

    private static IEasingFunction Frozen(EasingFunctionBase e)
    {
        e.Freeze();
        return e;
    }
}
