using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HandheldLauncher.Services;

namespace HandheldLauncher.Controls;

public sealed class EmptyState : StackPanel
{
    private readonly TextBlock _icon = new() { FontSize = 56, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _title = new() { FontSize = TypeScale.Subtitle + 4, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 32, 0, 0), TextAlignment = TextAlignment.Center };
    private readonly TextBlock _text = new() { FontSize = TypeScale.Body, Opacity = 0.72, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 680, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0), LineHeight = 30 };
    private readonly TextBlock _buttonText = new() { FontSize = TypeScale.Body, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly Border _button;
    private readonly Border _circle;

    public Action? Action { get; private set; }

    public EmptyState()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Visibility = Visibility.Collapsed;
        _circle = new Border { Width = 150, Height = 150, CornerRadius = new CornerRadius(75), BorderThickness = new Thickness(3), Child = _icon, HorizontalAlignment = HorizontalAlignment.Center };
        _circle.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        _icon.SetResourceReference(TextBlock.FontFamilyProperty, "IconFont");
        _icon.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        _button = new Border
        {
            Height = 64, CornerRadius = new CornerRadius(32), Padding = new Thickness(32, 0, 32, 0), Margin = new Thickness(0, 32, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center, Cursor = Cursors.Hand, Child = _buttonText
        };
        _button.SetResourceReference(Border.BackgroundProperty, "InkBrush");
        _buttonText.SetResourceReference(TextBlock.ForegroundProperty, "InkInverseBrush");
        _button.MouseLeftButtonUp += (_, e) => { e.Handled = true; Action?.Invoke(); };
        Children.Add(_circle);
        Children.Add(_title);
        Children.Add(_text);
        Children.Add(_button);
    }

    public void Show(string glyph, string title, string text, string? action = null, Action? act = null)
    {
        _icon.Text = glyph;
        _title.Text = title;
        _text.Text = text;
        _text.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        Action = act;
        _buttonText.Text = action ?? "";
        _button.Visibility = action != null && act != null ? Visibility.Visible : Visibility.Collapsed;
        if (_button.Visibility == Visibility.Visible) FocusFx.Apply(_button, true);
        Visibility = Visibility.Visible;
    }

    public void Hide()
    {
        Visibility = Visibility.Collapsed;
        Action = null;
    }
}
