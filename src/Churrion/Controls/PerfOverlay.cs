using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using HandheldLauncher.Services;

namespace HandheldLauncher.Controls;

public sealed record PerfOverlayLook(int Level, string Position, double Scale, int Opacity, string Style, bool Alerts, IReadOnlyCollection<string> Metrics, Color Accent, string ClockPattern);

public sealed class PerfOverlay : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000, WsExLayered = 0x80000;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoActivate = 0x0010, SwpNoOwnerZOrder = 0x0200;

    private static readonly Color Good = Color.FromRgb(0xB6, 0xF5, 0x9A), Warn = Color.FromRgb(0xFF, 0xD2, 0x7A), Bad = Color.FromRgb(0xFF, 0x7B, 0x7B);
    private readonly Border _box = new() { CornerRadius = new CornerRadius(12) };
    private readonly FontFamily _font;

    public PerfOverlay(FontFamily font)
    {
        _font = font;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        Content = new Grid { Children = { _box }, IsHitTestVisible = false };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var h = new WindowInteropHelper(this).Handle;
        SetWindowLong(h, GwlExStyle, GetWindowLong(h, GwlExStyle) | WsExTransparent | WsExToolWindow | WsExNoActivate | WsExLayered);
    }

    public void KeepOnTop()
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h != IntPtr.Zero) SetWindowPos(h, HwndTopmost, 0, 0, 0, 0, SwpNoSize | SwpNoMove | SwpNoActivate | SwpNoOwnerZOrder);
    }

    public void Render(PerfSample s, PerfOverlayLook look, IReadOnlyList<double> frames)
    {
        double k = Math.Max(0.6, SystemParameters.PrimaryScreenHeight / 1080.0) * look.Scale;
        _box.LayoutTransform = new ScaleTransform(k, k);
        _box.Background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(look.Opacity * 2.55), 0, 0, 0));
        _box.Padding = look.Level == 3 ? new Thickness(16, 8, 16, 8) : new Thickness(16, 7, 16, 7);
        _box.HorizontalAlignment = look.Position switch { "tl" or "bl" => HorizontalAlignment.Left, "tc" => HorizontalAlignment.Center, _ => HorizontalAlignment.Right };
        _box.VerticalAlignment = look.Position is "bl" or "br" ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        _box.Margin = new Thickness(16);

        bool retro = look.Style == "retro", mono = look.Style == "mono";
        var font = retro ? new FontFamily("Consolas") : _font;
        var baseInk = retro ? Color.FromRgb(0x7C, 0xFC, 0x7C) : Colors.White;
        var labelInk = mono || retro ? Color.FromArgb(0x99, baseInk.R, baseInk.G, baseInk.B) : look.Accent;

        Color Value(string metric)
        {
            if (!look.Alerts || mono || retro) return baseInk;
            return metric switch
            {
                "fps" when s.Fps is double f => f < 30 ? Bad : f < 45 ? Warn : Good,
                "temp" when s.Temp is int t => t >= 85 ? Bad : t >= 75 ? Warn : baseInk,
                "battery" when s.Battery is int b && !s.Charging => b <= 15 ? Bad : b <= 25 ? Warn : baseInk,
                _ => baseInk
            };
        }

        var items = Ordered(look.Metrics).Select(m => (Id: m, Label: Label(m), Text: Text(m, s, look, look.Level == 3))).ToList();
        if (items.Count == 0) items.Add(("fps", "FPS", Text("fps", s, look, false)));

        TextBlock T(string text, Color c, bool bold, double size = 15) => new()
        {
            Text = text, Foreground = new SolidColorBrush(c), FontFamily = font, FontSize = size,
            FontWeight = bold ? FontWeights.Bold : FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center
        };

        if (look.Level == 1)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (id, label, text) in items)
            {
                if (row.Children.Count > 0) row.Children.Add(T("·", labelInk, false));
                row.Children.Add(T(id == "fps" ? text : $"{text}", Value(id), true, 17));
            }
            _box.Child = row;
            return;
        }

        if (look.Level == 2)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var (id, label, text) in items)
            {
                var cell = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(row.Children.Count == 0 ? 0 : 14, 0, 0, 0) };
                if (label.Length > 0) cell.Children.Add(T(label + " ", labelInk, false, 14));
                cell.Children.Add(T(text, Value(id), true));
                row.Children.Add(cell);
            }
            _box.Child = row;
            return;
        }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        int r = 0;
        foreach (var (id, label, text) in items)
        {
            if (id == "frametime") continue;
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = T(label.Length > 0 ? label : Label(id, longName: true), labelInk, false, 14);
            l.Margin = new Thickness(0, 2, 8, 2);
            var v = T(text, Value(id), true);
            Grid.SetRow(l, r); Grid.SetRow(v, r); Grid.SetColumn(v, 1);
            grid.Children.Add(l); grid.Children.Add(v);
            if (id == "fps" && look.Metrics.Contains("frametime"))
            {
                var g = Graph(frames, Value("fps"));
                Grid.SetRow(g, r); Grid.SetColumn(g, 2);
                grid.Children.Add(g);
            }
            r++;
        }
        if (!look.Metrics.Contains("fps") && look.Metrics.Contains("frametime"))
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var l = T("FT", labelInk, false, 14);
            var v = T(s.FrameMs is double ms ? $"{ms:0.0} ms" : "—", baseInk, true);
            var g = Graph(frames, baseInk);
            Grid.SetRow(l, r); Grid.SetRow(v, r); Grid.SetRow(g, r); Grid.SetColumn(v, 1); Grid.SetColumn(g, 2);
            grid.Children.Add(l); grid.Children.Add(v); grid.Children.Add(g);
        }
        _box.Child = grid;
    }

    private static readonly string[] Order = { "fps", "frametime", "cpu", "gpu", "temp", "power", "ram", "battery", "time", "clock" };

    private static IEnumerable<string> Ordered(IReadOnlyCollection<string> metrics) => Order.Where(metrics.Contains);

    public static string Label(string id, bool longName = false) => id switch
    {
        "fps" => "FPS",
        "frametime" => "FT",
        "cpu" => "CPU",
        "gpu" => "GPU",
        "temp" => longName ? "TEMP" : "",
        "power" => longName ? "W" : "",
        "ram" => "RAM",
        "battery" => longName ? "BAT" : "",
        "time" => longName ? "⏱" : "",
        "clock" => longName ? "⌚" : "",
        _ => ""
    };

    private static string Text(string id, PerfSample s, PerfOverlayLook look, bool detailed) => id switch
    {
        "fps" => s.Fps is double f ? (detailed && s.FrameMs is double ms ? $"{f:0} · {ms:0.0} ms" : $"{f:0}") : "—",
        "frametime" => s.FrameMs is double ft ? $"{ft:0.0} ms" : "—",
        "cpu" => s.Cpu is int c ? $"{c} %" : "—",
        "gpu" => s.Gpu is int g ? $"{g} %" : "—",
        "temp" => s.Temp is int t ? $"{t} °C" : "—",
        "power" => s.Watts is double w ? $"{w:0.#} W" : "—",
        "ram" => s.RamUsed is double u && s.RamTotal is double tot ? $"{u:0.0}/{tot:0} GB" : "—",
        "battery" => s.Battery is int b ? (s.Charging ? $"{b} % ⚡" : $"{b} %") : "—",
        "time" => s.BatteryLeft is { } left ? (left.TotalHours >= 1 ? $"{(int)left.TotalHours} h {left.Minutes:00}" : $"{Math.Max(1, left.Minutes)} min") : "—",
        "clock" => DateTime.Now.ToString(look.ClockPattern),
        _ => ""
    };

    private static FrameworkElement Graph(IReadOnlyList<double> frames, Color color)
    {
        const double w = 150, h = 30;
        var line = new Polyline { Stroke = new SolidColorBrush(color), StrokeThickness = 1.6, StrokeLineJoin = PenLineJoin.Round };
        if (frames.Count > 1)
        {
            double max = Math.Max(34, frames.Max());
            double step = w / (frames.Count - 1);
            for (int i = 0; i < frames.Count; i++) line.Points.Add(new Point(i * step, h - Math.Min(h, frames[i] / max * h)));
        }
        return new Canvas { Width = w, Height = h, Margin = new Thickness(16, 0, 0, 0), Children = { line }, VerticalAlignment = VerticalAlignment.Center };
    }
}
