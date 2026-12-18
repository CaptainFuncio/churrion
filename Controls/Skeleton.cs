using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HandheldLauncher.Controls;

public sealed class Skeleton : Border
{
    private readonly TranslateTransform _shift = new(-1, 0);

    public Skeleton()
    {
        CornerRadius = new CornerRadius(8);
        IsHitTestVisible = false;
        Background = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0.15),
            RelativeTransform = _shift,
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF), 0.3),
                new GradientStop(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF), 0.5),
                new GradientStop(Color.FromArgb(0x17, 0xFF, 0xFF, 0xFF), 0.7)
            }
        };
        IsVisibleChanged += (_, _) => Animate(IsVisible);
    }

    public Skeleton(double width, double height, double radius = 8) : this()
    {
        Width = width;
        Height = height;
        CornerRadius = new CornerRadius(radius);
    }

    private void Animate(bool on)
    {
        if (!on || Services.Customization.ReducedMotion)
        {
            _shift.BeginAnimation(TranslateTransform.XProperty, null);
            return;
        }
        var sweep = new DoubleAnimation(-1, 1, TimeSpan.FromMilliseconds(1500))
        {
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };
        _shift.BeginAnimation(TranslateTransform.XProperty, sweep);
    }
}
