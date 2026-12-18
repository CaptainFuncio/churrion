using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace HandheldLauncher.Controls;

public class PadDiagram : Viewbox
{
    private readonly Canvas _canvas = new() { Width = 360, Height = 210 };
    private readonly Dictionary<string, (Shape Shape, Brush Normal, TextBlock? Label)> _parts = new();
    private static readonly Brush Idle = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));

    public PadDiagram()
    {
        Stretch = Stretch.Uniform;
        Child = _canvas;
        _canvas.Children.Add(new Path
        {
            Data = Geometry.Parse("M 70,40 C 110,28 250,28 290,40 C 330,52 352,120 352,160 C 352,194 330,206 308,196 C 288,186 272,160 250,150 L 110,150 C 88,160 72,186 52,196 C 30,206 8,194 8,160 C 8,120 30,52 70,40 Z"),
            Fill = Frozen(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)),
            Stroke = Frozen(Color.FromArgb(0x59, 0xFF, 0xFF, 0xFF)),
            StrokeThickness = 2
        });
        AddRect("lb", 58, 14, 76, 16, 8, "LB");
        AddRect("rb", 226, 14, 76, 16, 8, "RB");
        AddRect("view", 134, 66, 26, 16, 8, "\u29C9");
        AddRect("menu", 200, 66, 26, 16, 8, "\u2261");
        AddCircle("stick", 92, 88, 22, null, Idle);
        AddCircle("rstick", 230, 128, 19, null, Idle);
        AddDpad(124, 118);
        AddCircle("y", 272, 64, 13, "Y", Frozen(Color.FromRgb(0xFF, 0xD5, 0x4A)));
        AddCircle("x", 248, 88, 13, "X", Frozen(Color.FromRgb(0x5A, 0xA9, 0xFF)));
        AddCircle("b", 296, 88, 13, "B", Frozen(Color.FromRgb(0xFF, 0x6B, 0x6B)));
        AddCircle("a", 272, 112, 13, "A", Frozen(Color.FromRgb(0x7E, 0xD9, 0x57)));
    }

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private void Place(UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        _canvas.Children.Add(e);
    }

    private TextBlock? Label(string? text, double cx, double cy, double size, Brush color)
    {
        if (text == null) return null;
        var t = new TextBlock { Text = text, FontSize = size, FontWeight = FontWeights.Bold, Foreground = color, IsHitTestVisible = false, Tag = color };
        t.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Place(t, cx - t.DesiredSize.Width / 2, cy - t.DesiredSize.Height / 2);
        return t;
    }

    private void AddRect(string key, double x, double y, double w, double h, double r, string label)
    {
        var shape = new Rectangle { Width = w, Height = h, RadiusX = r, RadiusY = r, Fill = Idle };
        Place(shape, x, y);
        _parts[key] = (shape, Idle, Label(label, x + w / 2, y + h / 2, 10, Brushes.White));
    }

    private void AddCircle(string key, double cx, double cy, double radius, string? label, Brush color)
    {
        var shape = new Ellipse { Width = radius * 2, Height = radius * 2, Fill = label == null ? Idle : Frozen(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), Stroke = label == null ? null : color, StrokeThickness = 2 };
        Place(shape, cx - radius, cy - radius);
        _parts[key] = (shape, shape.Fill, Label(label, cx, cy, 12, color));
    }

    private void AddDpad(double cx, double cy)
    {
        var shape = new Path
        {
            Data = Geometry.Parse($"M {cx - 6},{cy - 18} h 12 v 12 h 12 v 12 h -12 v 12 h -12 v -12 h -12 v -12 h 12 Z"),
            Fill = Idle
        };
        _canvas.Children.Add(shape);
        _parts["dpad"] = (shape, Idle, null);
    }

    public void Highlight(params string[] keys)
    {
        var accent = TryFindResource("AccentBrush") as Brush ?? Brushes.White;
        foreach (var (key, (shape, normal, label)) in _parts)
        {
            bool on = keys.Contains(key);
            shape.BeginAnimation(OpacityProperty, null);
            shape.Fill = on ? accent : normal;
            shape.Opacity = 1;
            if (label != null) label.Foreground = on ? Brushes.Black : label.Tag as Brush ?? Brushes.White;
            if (on)
                shape.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.55, TimeSpan.FromMilliseconds(700))
                {
                    AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever
                });
        }
    }
}
