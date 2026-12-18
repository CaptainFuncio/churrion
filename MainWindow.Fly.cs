using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private FrameworkElement? _flyFrom;
    private int _flyGen;

    private FrameworkElement? CarouselCard() => _layout.Wide ? null : ActiveRow.SelectedCard();

    private FrameworkElement? GridCellElement(int index)
    {
        if (index < 0 || index >= _gridCells.Count) return null;
        return FindTagged(GridList, _gridCells[index]);
    }

    private static FrameworkElement? FindTagged(DependencyObject root, object tag)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement fe && ReferenceEquals(fe.Tag, tag)) return fe;
            if (FindTagged(child, tag) is { } hit) return hit;
        }
        return null;
    }

    private Rect BoundsOnFly(FrameworkElement el)
    {
        if (!el.IsVisible || el.ActualWidth < 4) return Rect.Empty;
        try { return el.TransformToVisual(FlyLayer).TransformBounds(new Rect(0, 0, el.ActualWidth, el.ActualHeight)); }
        catch (InvalidOperationException) { return Rect.Empty; }
    }

    private bool FlyCover(ImageSource? cover, Rect from, Rect to, int ms, Action done)
    {
        if (cover == null || from.IsEmpty || to.IsEmpty || Customization.ReducedMotion) return false;
        int gen = ++_flyGen;
        FlyCard.Background = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
        Canvas.SetLeft(FlyCard, to.X);
        Canvas.SetTop(FlyCard, to.Y);
        FlyCard.Width = to.Width;
        FlyCard.Height = to.Height;
        FlyCard.Visibility = Visibility.Visible;

        var time = Motion.T(ms);
        IEasingFunction ease = Motion.InOut;
        DoubleAnimation Run(double start) => new(start, 0, time) { EasingFunction = ease };
        var sx = new DoubleAnimation(from.Width / to.Width, 1, time) { EasingFunction = ease };
        var sy = new DoubleAnimation(from.Height / to.Height, 1, time) { EasingFunction = ease };
        var tx = Run(from.X - to.X);
        var ty = Run(from.Y - to.Y);
        ty.Completed += (_, _) =>
        {
            if (gen != _flyGen) return;
            FlyCard.Visibility = Visibility.Collapsed;
            FlyCard.Background = null;
            done();
        };
        FlyScale.BeginAnimation(ScaleTransform.ScaleXProperty, sx);
        FlyScale.BeginAnimation(ScaleTransform.ScaleYProperty, sy);
        FlyShift.BeginAnimation(TranslateTransform.XProperty, tx);
        FlyShift.BeginAnimation(TranslateTransform.YProperty, ty);
        return true;
    }

    private void FlyIntoDetails(GameEntry g, FrameworkElement? from)
    {
        _flyFrom = null;
        DetailsCover.Opacity = 1;
        if (from == null || g.Cover == null || Customization.ReducedMotion) return;
        DetailsShift.BeginAnimation(TranslateTransform.YProperty, null);
        DetailsShift.Y = 0;
        DetailsLayer.UpdateLayout();
        var src = BoundsOnFly(from);
        var dst = BoundsOnFly(DetailsCover);
        DetailsCover.Opacity = 0;
        if (!FlyCover(g.Cover, src, dst, 460, () => DetailsCover.Opacity = 1))
        {
            DetailsCover.Opacity = 1;
            return;
        }
        _flyFrom = from;
        from.Opacity = 0;
    }

    private void FlyOutOfDetails(GameEntry? g)
    {
        var target = _flyFrom;
        _flyFrom = null;
        if (target == null) return;
        target.Opacity = 1;
        if (g == null) return;
        var src = BoundsOnFly(DetailsCover);
        var dst = BoundsOnFly(target);
        if (g.Cover == null || dst.IsEmpty) return;
        target.Opacity = 0;
        DetailsCover.Opacity = 0;
        if (!FlyCover(g.Cover, src, dst, 320, () => target.Opacity = 1)) target.Opacity = 1;
    }
}
