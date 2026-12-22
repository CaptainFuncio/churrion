using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private sealed record GuidePage(string Icon, string Title, Func<string> Summary, Action<List<MenuEntry>>? Build, Action? Run = null, bool Danger = false);

    private Window? _guideWin;
    private Grid? _guideRoot;
    private bool _guideOpen;
    private IntPtr _guidePrev;
    private int _guidePage, _guideItem;
    private bool _guideInItems, _guideArmClose;
    private List<GuidePage> _guidePages = new();
    private List<MenuEntry> _guideEntries = new();

    private bool GuideAvailable => _settings.GuideOverlay && _splashDone && IsInGame() && !(IsActive && WindowState != WindowState.Minimized);

    private bool TryGuideInput(PadButton b)
    {
        if (_guideOpen) { HandleGuideInput(b); return true; }
        if (b == PadButton.Guide && GuideAvailable) { OpenGuide(); return true; }
        return false;
    }

    private void ToggleGuideFromDevice()
    {
        if (_guideOpen) CloseGuide();
        else if (GuideAvailable) OpenGuide();
    }

    private GameEntry? GuideGame => RunningGame;

    private void OpenGuide()
    {
        _guidePrev = WindowList.Foreground().Handle;
        _guidePage = 0;
        _guideItem = 0;
        _guideInItems = false;
        _guideArmClose = false;
        BuildGuidePages();

        if (_guideWin == null)
        {
            _guideRoot = new Grid();
            _guideWin = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                Topmost = true, ShowInTaskbar = false, ResizeMode = ResizeMode.NoResize,
                Left = 0, Top = 0, Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight,
                Content = new Viewbox { Stretch = Stretch.Uniform, Child = new Grid { Width = 1920, Height = 1080, Children = { _guideRoot } } },
                FontFamily = FontFamily, Foreground = Brushes.White
            };
            _guideWin.MouseDown += (_, e) => { if (e.OriginalSource == _guideRoot) CloseGuide(); };
        }

        _guideOpen = true;
        RenderGuide();
        _guideWin.Opacity = 0;
        _guideWin.Show();
        _guideWin.Activate();
        WindowList.ForceForeground(new WindowInteropHelper(_guideWin).Handle);
        _guideWin.BeginAnimation(OpacityProperty, Anim(1, 180));
        SoundService.Play(UiSound.Open);
        Diagnostics.Write("Menú del juego abierto");
    }

    private void CloseGuide()
    {
        if (!_guideOpen || _guideWin == null) return;
        _guideOpen = false;
        var win = _guideWin;
        var fade = Anim(0, 140);
        fade.Completed += (_, _) =>
        {
            if (_guideOpen) return;
            win.Hide();
            if (_guidePrev != IntPtr.Zero) WindowList.ForceForeground(_guidePrev);
        };
        win.BeginAnimation(OpacityProperty, fade);
        SoundService.Play(UiSound.Back);
    }

    private void BuildGuidePages()
    {
        var game = GuideGame;
        _guidePages = new List<GuidePage>
        {
            new("\uE945", L.T("Rendimiento"), () => SystemStatus.Battery() is (int p, _, true) ? $"{p} %" : "", items => BuildPerfItems(items)),
            new("\uE9D9", L.T("Indicador de FPS"), () => OverlayLevel > 0 ? L.T("Activado") : L.T("Desactivado"), items => BuildOverlayItems(items)),
        };
        if (game != null)
            _guidePages.Add(new("\uE740", "Lossless Scaling", () => LsDescription(_profiles.Get(game.Id)), items => BuildLosslessItems(items, game)));
        _guidePages.Add(new("\uE7F4", L.T("Pantalla"), () => "", items => BuildDisplayItems(items)));
        _guidePages.Add(new("\uE995", L.T("Audio"), () => "", items => BuildVolumeItems(items)));
        _guidePages.Add(new("\uE80F", L.T("Volver a Churrion"), () => "", null, () => { CloseGuide(); BringToFront(); }));
        _guidePages.Add(new("\uE711", L.T("Cerrar juego"), () => "", null, () =>
        {
            if (!_guideArmClose) { _guideArmClose = true; RenderGuide(); return; }
            CloseGuide();
            _ = CloseRunningGameAsync();
        }, Danger: true));
    }

    private void LoadGuideEntries()
    {
        var page = _guidePages[_guidePage];
        _guideEntries = new List<MenuEntry>();
        if (page.Build == null) return;
        var all = new List<MenuEntry>();
        try { page.Build(all); }
        catch (Exception ex) { Diagnostics.Write($"Menú del juego: {ex.Message}"); }
        _guideEntries = all.Where(e => !e.IsLink && e.Tiles == null && !(e.IsHeader && e.Label.Length == 0)).ToList();
    }

    private void RenderGuide()
    {
        if (_guideRoot == null) return;
        LoadGuideEntries();
        if (_guideInItems)
        {
            var selectable = Enumerable.Range(0, _guideEntries.Count).Where(i => !_guideEntries[i].IsHeader).ToList();
            if (selectable.Count == 0) _guideInItems = false;
            else if (!selectable.Contains(_guideItem)) _guideItem = selectable[0];
        }

        _guideRoot.Children.Clear();
        _guideRoot.Background = new SolidColorBrush(Color.FromArgb(0x59, 0, 0, 0));
        var accent = TryFindResource("AccentBrush") as Brush ?? Brushes.Orange;

        var left = GuidePanel(400);
        left.Margin = new Thickness(24);
        left.HorizontalAlignment = HorizontalAlignment.Left;
        var col = new DockPanel { LastChildFill = true };
        left.Child = col;

        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(28, 28, 28, 24) };
        DockPanel.SetDock(head, Dock.Top);
        var game = GuideGame;
        if (game?.Cover is { } cover)
            head.Children.Add(new Border
            {
                Width = 84, Height = 124, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 18, 0),
                Background = new ImageBrush(cover) { Stretch = Stretch.UniformToFill }
            });
        var info = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 230 };
        info.Children.Add(new TextBlock { Text = game?.Title ?? _tracker.LastTitle ?? L.T("Juego"), FontSize = 24, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (_sessionStart is { } start)
            info.Children.Add(new TextBlock { Text = L.F("{0} en esta sesión", FormatPlaytime((DateTime.UtcNow - start).TotalMinutes)), FontSize = 16, Opacity = 0.6, Margin = new Thickness(0, 6, 0, 0) });
        info.Children.Add(new TextBlock { Text = DateTime.Now.ToString(Customization.ClockPattern(_settings.ClockFormat)), FontSize = 16, Foreground = accent, Margin = new Thickness(0, 6, 0, 0) });
        head.Children.Add(info);
        col.Children.Add(head);

        var hints = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(28, 12, 28, 24) };
        DockPanel.SetDock(hints, Dock.Bottom);
        GuideHint(hints, "A", _guideInItems ? L.T("Cambiar") : L.T("Abrir"));
        GuideHint(hints, "B", _guideInItems ? L.T("Atrás") : L.T("Volver al juego"));
        col.Children.Add(hints);

        var list = new StackPanel { Margin = new Thickness(16, 0, 16, 0) };
        for (int i = 0; i < _guidePages.Count; i++)
        {
            var page = _guidePages[i];
            int index = i;
            bool on = i == _guidePage;
            bool focused = on && !_guideInItems;
            string label = page.Danger && _guideArmClose ? L.T("Pulsa A otra vez para cerrar") : page.Title;
            var row = GuideRow(page.Icon, label, page.Summary(), focused, on && _guideInItems, page.Danger, accent);
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                _guidePage = index;
                _guideInItems = false;
                ActivateGuidePage();
            };
            list.Children.Add(row);
        }
        col.Children.Add(list);
        _guideRoot.Children.Add(left);

        if (_guideEntries.Count > 0)
        {
            var right = GuidePanel(520);
            right.Margin = new Thickness(448, 180, 0, 0);
            right.HorizontalAlignment = HorizontalAlignment.Left;
            right.VerticalAlignment = VerticalAlignment.Top;
            right.MaxHeight = 860;
            var body = new StackPanel { Margin = new Thickness(28, 24, 28, 24) };
            body.Children.Add(new TextBlock { Text = _guidePages[_guidePage].Title, FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, 0, 0, 14) });
            for (int i = 0; i < _guideEntries.Count; i++)
            {
                int index = i;
                var entry = _guideEntries[i];
                var view = GuideEntry(entry, _guideInItems && i == _guideItem, accent);
                if (!entry.IsHeader)
                    view.MouseLeftButtonUp += (_, e) =>
                    {
                        e.Handled = true;
                        _guideInItems = true;
                        _guideItem = index;
                        RunGuideEntry(entry);
                    };
                body.Children.Add(view);
            }
            right.Child = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
            _guideRoot.Children.Add(right);
            if (_guideInItems && body.Children.Count > _guideItem + 1 && body.Children[_guideItem + 1] is FrameworkElement fe)
                fe.Loaded += (_, _) => fe.BringIntoView();
        }
    }

    private static Border GuidePanel(double width) => new()
    {
        Width = width, CornerRadius = new CornerRadius(26), BorderThickness = new Thickness(1.5),
        Background = new SolidColorBrush(Color.FromArgb(0xEB, 0x16, 0x13, 0x12)),
        BorderBrush = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF))
    };

    private Border GuideRow(string icon, string label, string detail, bool focused, bool current, bool danger, Brush accent)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var dot = new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Margin = new Thickness(0, 0, 16, 0),
            Background = focused || current ? accent : new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)),
            Child = new TextBlock
            {
                Text = icon, FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 18,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Foreground = focused || current ? new SolidColorBrush(Color.FromRgb(0x14, 0x0C, 0x06)) : Brushes.White
            }
        };
        grid.Children.Add(dot);
        var text = new TextBlock
        {
            Text = label, FontSize = 19, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            Foreground = danger ? new SolidColorBrush(Color.FromRgb(0xFF, 0x8A, 0x80)) : Brushes.White, TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        var det = new TextBlock { Text = detail, FontSize = 16, Opacity = 0.55, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        Grid.SetColumn(det, 2);
        grid.Children.Add(det);
        return new Border
        {
            Child = grid, Padding = new Thickness(14, 10, 18, 10), Margin = new Thickness(0, 0, 0, 6), CornerRadius = new CornerRadius(16),
            Background = focused ? new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)) : Brushes.Transparent,
            BorderBrush = focused ? accent : Brushes.Transparent, BorderThickness = new Thickness(2.5), Cursor = Cursors.Hand
        };
    }

    private FrameworkElement GuideEntry(MenuEntry entry, bool focused, Brush accent)
    {
        if (entry.IsHeader)
            return new TextBlock { Text = entry.Label.ToUpperInvariant(), FontSize = 14, FontWeight = FontWeights.SemiBold, Opacity = 0.5, Margin = new Thickness(6, 16, 0, 8) };

        var stack = new StackPanel();
        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.Children.Add(new TextBlock { Text = entry.Label, FontSize = 18, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        FrameworkElement value;
        if (entry.SwitchOn is bool on)
        {
            var knob = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Brushes.White, HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(3) };
            value = new Border { Width = 50, Height = 26, CornerRadius = new CornerRadius(13), Background = on ? accent : new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)), Child = knob };
        }
        else value = new TextBlock { Text = entry.Detail, FontSize = 16, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        Grid.SetColumn(value, 1);
        top.Children.Add(value);
        stack.Children.Add(top);

        if (entry.Bar != null)
        {
            var track = new Grid { Height = 6, Margin = new Thickness(0, 12, 0, 2) };
            track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)) });
            var fill = new Grid();
            fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, entry.BarValue), GridUnitType.Star) });
            fill.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1 - entry.BarValue), GridUnitType.Star) });
            fill.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = accent });
            track.Children.Add(fill);
            stack.Children.Add(track);
        }

        return new Border
        {
            Child = stack, Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 4), CornerRadius = new CornerRadius(14),
            Background = focused ? new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)) : Brushes.Transparent,
            BorderBrush = focused ? accent : Brushes.Transparent, BorderThickness = new Thickness(2.5), Cursor = Cursors.Hand
        };
    }

    private void GuideHint(Panel panel, string key, string label)
    {
        panel.Children.Add(new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 8, 0),
            Background = new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)),
            Child = new TextBlock { Text = key, FontSize = 14, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        });
        panel.Children.Add(new TextBlock { Text = label, FontSize = 16, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0) });
    }

    private void ActivateGuidePage()
    {
        var page = _guidePages[_guidePage];
        if (page.Run != null) { page.Run(); return; }
        LoadGuideEntries();
        int first = _guideEntries.FindIndex(e => !e.IsHeader);
        if (first >= 0) { _guideInItems = true; _guideItem = first; }
        RenderGuide();
    }

    private void RunGuideEntry(MenuEntry entry)
    {
        try { entry.Execute(); }
        catch (Exception ex) { Diagnostics.Write($"Menú del juego: {ex.Message}"); }
        if (_guideOpen) RenderGuide();
    }

    private void MoveGuideItem(int dir)
    {
        for (int i = _guideItem + dir; i >= 0 && i < _guideEntries.Count; i += dir)
            if (!_guideEntries[i].IsHeader) { _guideItem = i; break; }
    }

    private void HandleGuideInput(PadButton b)
    {
        SoundService.Play(b switch
        {
            PadButton.A => UiSound.Select,
            PadButton.B => UiSound.Back,
            _ => UiSound.Move
        });
        if (b is PadButton.Guide or PadButton.Start) { CloseGuide(); return; }

        if (!_guideInItems)
        {
            switch (b)
            {
                case PadButton.Up: _guidePage = Math.Max(0, _guidePage - 1); _guideArmClose = false; break;
                case PadButton.Down: _guidePage = Math.Min(_guidePages.Count - 1, _guidePage + 1); _guideArmClose = false; break;
                case PadButton.A:
                case PadButton.Right: ActivateGuidePage(); return;
                case PadButton.B: CloseGuide(); return;
                default: return;
            }
            RenderGuide();
            return;
        }

        var entry = _guideItem < _guideEntries.Count ? _guideEntries[_guideItem] : null;
        switch (b)
        {
            case PadButton.Up: MoveGuideItem(-1); break;
            case PadButton.Down: MoveGuideItem(+1); break;
            case PadButton.Left when entry?.Adjust != null: entry.Adjust(-1); break;
            case PadButton.Right when entry?.Adjust != null: entry.Adjust(+1); break;
            case PadButton.A when entry != null: RunGuideEntry(entry); return;
            case PadButton.Left:
            case PadButton.B: _guideInItems = false; break;
            default: return;
        }
        if (_guideOpen) RenderGuide();
    }
}
