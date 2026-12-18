using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using HandheldLauncher.Services;

namespace HandheldLauncher.Controls;

public sealed class NoticeOverlay : Window
{
    private const int GwlExStyle = -20;
    private const int WsExTransparent = 0x20, WsExToolWindow = 0x80, WsExNoActivate = 0x08000000, WsExLayered = 0x80000;

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int index, int value);

    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private readonly StackPanel _stack = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 24, 24, 0) };

    public NoticeOverlay(FontFamily font)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        ResizeMode = ResizeMode.NoResize;
        FontFamily = font;
        Foreground = Brushes.White;
        Left = 0;
        Top = 0;
        Width = SystemParameters.PrimaryScreenWidth;
        Height = SystemParameters.PrimaryScreenHeight;
        double k = Math.Max(0.6, SystemParameters.PrimaryScreenHeight / 1080.0);
        _stack.LayoutTransform = new ScaleTransform(k, k);
        Content = new Grid { Children = { _stack }, IsHitTestVisible = false };
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var h = new WindowInteropHelper(this).Handle;
        SetWindowLong(h, GwlExStyle, GetWindowLong(h, GwlExStyle) | WsExTransparent | WsExToolWindow | WsExNoActivate | WsExLayered);
    }

    public void Push(string glyph, Color tint, string title, string? sub, ImageSource? art)
    {
        if (!IsVisible) Show();
        var card = Card(glyph, tint, title, sub, art);
        _stack.Children.Insert(0, card);
        while (_stack.Children.Count > 3) _stack.Children.RemoveAt(_stack.Children.Count - 1);

        var shift = new TranslateTransform(Customization.ReducedMotion ? 0 : 420, 0);
        card.RenderTransform = shift;
        card.Opacity = 0;
        card.BeginAnimation(OpacityProperty, new DoubleAnimation(1, Motion.T(220)));
        shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, Motion.T(380)) { EasingFunction = Motion.Out });

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4.2) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            var fade = new DoubleAnimation(0, Motion.T(260));
            fade.Completed += (_, _) =>
            {
                _stack.Children.Remove(card);
                if (_stack.Children.Count == 0) Hide();
            };
            card.BeginAnimation(OpacityProperty, fade);
            shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(420, Motion.T(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
        };
        timer.Start();
    }

    private static Border Card(string glyph, Color tint, string title, string? sub, ImageSource? art)
    {
        FrameworkElement badge = art != null
            ? new Border { Width = 44, Height = 64, CornerRadius = new CornerRadius(8), Background = new ImageBrush(art) { Stretch = Stretch.UniformToFill } }
            : new Border
            {
                Width = 48, Height = 48, CornerRadius = new CornerRadius(13),
                Background = new SolidColorBrush(Color.FromArgb(0x38, tint.R, tint.G, tint.B)),
                Child = new TextBlock
                {
                    Text = glyph, FontFamily = IconFont, FontSize = 22, Foreground = new SolidColorBrush(tint),
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
        var text = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontSize = TypeScale.Body, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 330 });
        if (!string.IsNullOrEmpty(sub))
            text.Children.Add(new TextBlock { Text = sub, FontSize = TypeScale.Caption, Opacity = 0.72, Margin = new Thickness(0, 3, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 330 });
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(badge);
        row.Children.Add(text);
        return new Border
        {
            Width = 460, Padding = new Thickness(16, 16, 16, 16), Margin = new Thickness(0, 0, 0, 8),
            CornerRadius = new CornerRadius(20), Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x12, 0x13, 0x19)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)), BorderThickness = new Thickness(1),
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Opacity = 0.45, Color = Colors.Black },
            Child = row
        };
    }
}
