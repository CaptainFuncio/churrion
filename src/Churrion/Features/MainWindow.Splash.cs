using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private readonly Stopwatch _splashClock = new();
    private bool _splashStarted;

    private void StartSplash()
    {
        if (_splashStarted) return;
        _splashStarted = true;
        _splashClock.Restart();
        SoundService.Play(UiSound.Startup);

        if (Customization.ReducedMotion)
        {
            SplashSymbol.Effect = null;
            SplashSymbolScale.ScaleX = SplashSymbolScale.ScaleY = 1;
            SplashSymbol.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300)));
            return;
        }

        var impact = TimeSpan.FromSeconds(StartupSound.Impact);
        var reveal = impact - TimeSpan.FromMilliseconds(60);
        var soft = new SineEase { EasingMode = EasingMode.EaseInOut };

        SplashSymbol.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, reveal) { EasingFunction = soft });
        var sharpen = new DoubleAnimation(26, 0, reveal) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } };
        sharpen.Completed += (_, _) => SplashSymbol.Effect = null;
        SplashBlur.BeginAnimation(BlurEffect.RadiusProperty, sharpen);

        var settle = new DoubleAnimationUsingKeyFrames { Duration = impact + TimeSpan.FromMilliseconds(700) };
        settle.KeyFrames.Add(new EasingDoubleKeyFrame(0.9, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        settle.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(reveal)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        settle.KeyFrames.Add(new EasingDoubleKeyFrame(1.06, KeyTime.FromTimeSpan(impact + TimeSpan.FromMilliseconds(110))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        settle.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(impact + TimeSpan.FromMilliseconds(700))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
        SplashSymbolScale.BeginAnimation(ScaleTransform.ScaleXProperty, settle);
        SplashSymbolScale.BeginAnimation(ScaleTransform.ScaleYProperty, settle);

        var flash = new DoubleAnimationUsingKeyFrames { BeginTime = impact, Duration = TimeSpan.FromMilliseconds(1300) };
        flash.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        flash.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(120))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        flash.KeyFrames.Add(new EasingDoubleKeyFrame(0.35, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(1300))) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } });
        flash.Completed += (_, _) =>
        {
            if (_splashDone) return;
            SplashGlow.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 0.6, TimeSpan.FromMilliseconds(1800))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = soft
            });
        };
        SplashGlow.BeginAnimation(OpacityProperty, flash);
        var bloom = new DoubleAnimation(0.6, 1.15, TimeSpan.FromMilliseconds(1100)) { BeginTime = impact, EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut } };
        SplashGlowScale.BeginAnimation(ScaleTransform.ScaleXProperty, bloom);
        SplashGlowScale.BeginAnimation(ScaleTransform.ScaleYProperty, bloom);
    }

    private int SplashTimeLeft()
    {
        if (Customization.ReducedMotion) return 0;
        var min = StartupSound.Impact * 1000 + 650;
        return (int)Math.Max(0, min - _splashClock.ElapsedMilliseconds);
    }

    private void FinishSplash()
    {
        if (Customization.ReducedMotion) return;
        var time = TimeSpan.FromMilliseconds(520);
        var ease = new CubicEase { EasingMode = EasingMode.EaseIn };
        var grow = new DoubleAnimation(1.14, time) { EasingFunction = ease };
        SplashSymbolScale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
        SplashSymbolScale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
        SplashSymbol.BeginAnimation(OpacityProperty, new DoubleAnimation(0, time) { EasingFunction = ease });
        SplashGlow.BeginAnimation(OpacityProperty, new DoubleAnimation(0, time));
        var wide = new DoubleAnimation(1.5, time) { EasingFunction = ease };
        SplashGlowScale.BeginAnimation(ScaleTransform.ScaleXProperty, wide);
        SplashGlowScale.BeginAnimation(ScaleTransform.ScaleYProperty, wide);
    }

    private void StopSplash()
    {
        SplashGlow.BeginAnimation(OpacityProperty, null);
        SplashSymbol.BeginAnimation(OpacityProperty, null);
        SplashSymbolScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        SplashSymbolScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        SplashGlowScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        SplashGlowScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        SplashSymbol.Source = null;
    }
}
