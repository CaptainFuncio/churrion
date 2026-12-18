using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace HandheldLauncher.Services;

public static class FocusFx
{
    private static readonly Dictionary<string, object?> LastInGroup = new();
    private static readonly ConditionalWeakTable<Border, object> Lit = new();

    public static double ScaleFor(double width) =>
        width > 0 && !double.IsNaN(width) ? Math.Clamp(1 + 16 / width, 1.015, 1.06) : 1.04;

    public static void Apply(Border b, bool on, string? group = null, object? key = null)
    {
        if (b.RenderTransform is not ScaleTransform { IsFrozen: false } scale)
        {
            scale = new ScaleTransform(1, 1);
            b.RenderTransform = scale;
            b.RenderTransformOrigin = new Point(0.5, 0.5);
        }
        b.BorderThickness = new Thickness(Motion.Ring);
        if (on) b.SetResourceReference(Border.BorderBrushProperty, "RingBrush");
        else b.BorderBrush = Brushes.Transparent;

        bool was = Lit.TryGetValue(b, out _);
        bool changed;
        if (group != null)
        {
            changed = on && (!LastInGroup.TryGetValue(group, out var previous) || !Equals(previous, key));
            if (on) LastInGroup[group] = key;
        }
        else changed = was != on;
        if (on) Lit.AddOrUpdate(b, true);
        else Lit.Remove(b);

        double target = on ? ScaleFor(b.ActualWidth > 0 ? b.ActualWidth : b.Width) : 1;
        if (!changed || Customization.ReducedMotion)
        {
            if (group != null || changed)
            {
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleX = scale.ScaleY = target;
            }
            return;
        }
        var anim = on
            ? new DoubleAnimation(group != null ? 1 : scale.ScaleX, target, Motion.Normal) { EasingFunction = Motion.Spring }
            : new DoubleAnimation(1, Motion.Fast) { EasingFunction = Motion.Out };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, anim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, anim);
    }

    public static void Forget(string group) => LastInGroup.Remove(group);
}
