using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private sealed class ToastItem
    {
        public Border Card = null!;
        public Controls.GlassPanel Host = null!;
        public Border Art = null!;
        public Border Badge = null!;
        public TextBlock Icon = null!, Title = null!, Sub = null!, ActText = null!;
        public StackPanel ActRow = null!;
        public DispatcherTimer Timer = null!;
        public TimeSpan Life;
        public bool Status;
        public GameEntry? Game;
        public Action? Act;
        public string ActLabel = "";
    }

    private readonly List<ToastItem> _toasts = new();
    private int _toastFocus = -1;
    private const int MaxToasts = 4;

    private bool _toastShown => _toasts.Count > 0;

    private void ShowToast(string text, bool persist = false) => Notify("\uE946", text, null, persist);

    private void NotifyGame(string icon, string title, string? sub, GameEntry game, string? action = null, Action? act = null, Color? tint = null) =>
        Push(icon, title, sub, false, game, tint, action, act);

    private void NotifyAction(string icon, string title, string? sub, string action, Action act) =>
        Push(icon, title, sub, false, null, null, action, act);

    private void ShowError(string text, bool persist = false)
    {
        SoundService.Play(UiSound.Error);
        Rumble(0.3, 90);
        Notify("\uE7BA", text, null, persist, tint: Color.FromRgb(0xFF, 0x7B, 0x7B));
    }

    private void ShowError(string text, string action, Action act)
    {
        SoundService.Play(UiSound.Error);
        Rumble(0.3, 90);
        Push("\uE7BA", text, null, false, null, Color.FromRgb(0xFF, 0x7B, 0x7B), action, act);
    }

    private void Notify(string icon, string title, string? sub, bool persist = false, GameEntry? game = null, Color? tint = null) =>
        Push(icon, title, sub, persist, game, tint, null, null);

    private void HideToast()
    {
        if (_toasts.FirstOrDefault(t => t.Status) is { } status) CloseToast(status);
    }

    private bool TryToastAction()
    {
        if (_toasts.FirstOrDefault(t => t.Act != null) is not { } item) return false;
        RunToast(item);
        return true;
    }

    private void RunToast(ToastItem item)
    {
        var act = item.Act;
        CloseToast(item);
        act?.Invoke();
    }

    private void Push(string icon, string title, string? sub, bool persist, GameEntry? game, Color? tint, string? action, Action? act)
    {
        bool status = game == null && act == null;
        var item = status ? _toasts.FirstOrDefault(t => t.Status) : null;
        bool fresh = item == null;
        item ??= BuildToast();
        item.Status = status;
        item.Game = game;
        item.Act = act;
        item.ActLabel = action ?? "";

        if (tint is { } c)
        {
            item.Badge.Background = new SolidColorBrush(Color.FromArgb(0x38, c.R, c.G, c.B));
            item.Icon.Foreground = new SolidColorBrush(c);
        }
        else
        {
            item.Badge.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            item.Icon.Foreground = new SolidColorBrush(Color.FromRgb(0x0B, 0x0D, 0x13));
        }
        item.Icon.Text = icon;
        item.Title.Text = title;
        item.Sub.Text = sub ?? "";
        item.Sub.Visibility = string.IsNullOrEmpty(sub) ? Visibility.Collapsed : Visibility.Visible;
        item.Art.Visibility = game != null ? Visibility.Visible : Visibility.Collapsed;
        item.Badge.Visibility = game != null ? Visibility.Collapsed : Visibility.Visible;
        item.Art.SetResourceReference(Border.BackgroundProperty, "CardFallbackBrush");
        if (game != null) _ = LoadToastArtAsync(item, game);
        item.ActRow.Visibility = act != null && action != null ? Visibility.Visible : Visibility.Collapsed;
        item.ActText.Text = action ?? "";

        item.Life = persist ? TimeSpan.Zero : TimeSpan.FromSeconds(act != null ? 8 : 3.6);
        item.Timer.Stop();
        if (item.Life > TimeSpan.Zero && _toastFocus < 0)
        {
            item.Timer.Interval = item.Life;
            item.Timer.Start();
        }

        if (fresh)
        {
            _toasts.Insert(0, item);
            ToastStack.Children.Insert(0, item.Host);
            if (_toastFocus >= 0) _toastFocus++;
            item.Host.Opacity = 0;
            item.Host.BeginAnimation(OpacityProperty, Anim(1, 200));
            while (_toasts.Count > MaxToasts)
            {
                var old = _toasts.LastOrDefault(t => _toasts.IndexOf(t) != _toastFocus) ?? _toasts[^1];
                RemoveToast(old, animate: false);
            }
        }
        else
        {
            item.Host.BeginAnimation(OpacityProperty, Anim(1, 200));
        }
        PaintToastFocus();
        UpdateMainHints();
        ScheduleGlass();
    }

    private ToastItem BuildToast()
    {
        var item = new ToastItem();
        item.Timer = new DispatcherTimer();
        item.Timer.Tick += (_, _) => { item.Timer.Stop(); CloseToast(item); };

        item.Art = new Border { Width = 54, Height = 78, CornerRadius = new CornerRadius(8), VerticalAlignment = VerticalAlignment.Center };
        item.Icon = new TextBlock { Style = (Style)FindResource("Icon"), FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        item.Badge = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(13), VerticalAlignment = VerticalAlignment.Center, Child = item.Icon };
        item.Title = new TextBlock { FontSize = TypeScale.Body, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 440 };
        item.Sub = new TextBlock { FontSize = TypeScale.Caption, Opacity = 0.72, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap, MaxWidth = 440 };
        var text = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(item.Title);
        text.Children.Add(item.Sub);

        var cap = new Border { Style = (Style)FindResource("KeyCap"), Child = new TextBlock { Style = (Style)FindResource("KeyCapText"), Text = "A" } };
        item.ActText = new TextBlock { Style = (Style)FindResource("HintText") };
        item.ActRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        item.ActRow.Children.Add(cap);
        item.ActRow.Children.Add(item.ActText);

        var closeIcon = new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE711", FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var close = new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Margin = new Thickness(16, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, Child = closeIcon, Background = ThemeService.Ink(0x14)
        };
        close.MouseEnter += (_, _) => close.Background = ThemeService.Ink(0x2E);
        close.MouseLeave += (_, _) => close.Background = ThemeService.Ink(0x14);
        close.MouseLeftButtonUp += (_, e) => { e.Handled = true; CloseToast(item); };

        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(item.Art);
        row.Children.Add(item.Badge);
        row.Children.Add(text);
        row.Children.Add(item.ActRow);
        row.Children.Add(close);

        item.Card = new Border
        {
            CornerRadius = new CornerRadius(18), Padding = new Thickness(16, 16, 16, 16), Background = Brushes.Transparent,
            BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(Motion.Ring), Cursor = Cursors.Hand, Child = row
        };
        item.Host = new Controls.GlassPanel
        {
            Content = item.Card, CornerRadius = new CornerRadius(18), Margin = new Thickness(0, 0, 0, 12),
            MinWidth = 380, MaxWidth = 760, HorizontalAlignment = HorizontalAlignment.Right, BorderThickness = new Thickness(1)
        };
        item.Host.SetResourceReference(Control.BackgroundProperty, "PanelBrush");
        item.Host.SetResourceReference(Control.BorderBrushProperty, "PanelEdgeBrush");
        item.Card.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (item.Act != null) RunToast(item);
            else CloseToast(item);
        };
        return item;
    }

    private async Task LoadToastArtAsync(ToastItem item, GameEntry g)
    {
        try
        {
            var cover = g.Cover ?? await _art.GetAsync(g, ArtKind.Cover, CancellationToken.None);
            if (cover != null && ReferenceEquals(item.Game, g)) item.Art.Background = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
        }
        catch (Exception ex) { Debug.WriteLine($"Aviso: {ex.Message}"); }
    }

    private void CloseToast(ToastItem item) => RemoveToast(item, animate: true);

    private void RemoveToast(ToastItem item, bool animate)
    {
        int index = _toasts.IndexOf(item);
        if (index < 0) return;
        item.Timer.Stop();
        _toasts.RemoveAt(index);
        if (_toastFocus >= 0)
        {
            if (_toasts.Count == 0) LeaveToasts(toTop: true);
            else if (index < _toastFocus || _toastFocus >= _toasts.Count) _toastFocus = Math.Max(0, _toastFocus - 1);
        }
        var card = item.Host;
        if (!animate || Customization.ReducedMotion)
        {
            ToastStack.Children.Remove(card);
            ScheduleGlass();
        }
        else
        {
            card.IsHitTestVisible = false;
            if (Controls.GlassPanel.Live.Remove(card)) ScheduleGlass();
            var fade = Anim(0, 160);
            fade.Completed += (_, _) => { ToastStack.Children.Remove(card); ScheduleGlass(); };
            card.BeginAnimation(OpacityProperty, fade);
        }
        PaintToastFocus();
        UpdateMainHints();
    }

    private void FocusToasts(int index)
    {
        if (_toasts.Count == 0) return;
        _topFocus = null;
        UpdateTopUi();
        ActiveRow.IsActive = false;
        _toastFocus = Math.Clamp(index, 0, _toasts.Count - 1);
        foreach (var t in _toasts) t.Timer.Stop();
        PaintToastFocus();
        UpdateMainHints();
    }

    private void LeaveToasts(bool toTop)
    {
        _toastFocus = -1;
        foreach (var t in _toasts)
            if (t.Life > TimeSpan.Zero)
            {
                t.Timer.Interval = t.Life;
                t.Timer.Start();
            }
        PaintToastFocus();
        if (toTop) FocusTop(_topLast);
        else FocusTop(null);
    }

    private void PaintToastFocus()
    {
        for (int i = 0; i < _toasts.Count; i++)
        {
            var card = _toasts[i].Card;
            if (i == _toastFocus) card.SetResourceReference(Border.BorderBrushProperty, "RingBrush");
            else card.BorderBrush = Brushes.Transparent;
        }
    }

    private void HandleToastInput(PadButton b)
    {
        if (_toastFocus >= _toasts.Count) { LeaveToasts(toTop: true); return; }
        var item = _toasts[_toastFocus];
        switch (b)
        {
            case PadButton.Up:
                if (_toastFocus == 0) LeaveToasts(toTop: true);
                else { _toastFocus--; PaintToastFocus(); UpdateMainHints(); }
                break;
            case PadButton.Down:
                if (_toastFocus < _toasts.Count - 1) { _toastFocus++; PaintToastFocus(); UpdateMainHints(); }
                break;
            case PadButton.A:
                if (item.Act != null) { LeaveToasts(toTop: false); RunToast(item); }
                else CloseToast(item);
                break;
            case PadButton.X:
                CloseToast(item);
                break;
            case PadButton.Y:
                foreach (var t in _toasts.ToList()) RemoveToast(t, animate: true);
                break;
            case PadButton.B:
                LeaveToasts(toTop: true);
                break;
        }
    }
}
