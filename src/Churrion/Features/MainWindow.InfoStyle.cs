using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private readonly Dictionary<string, SteamExtras.Achievements?> _achCache = new();

    private static readonly Brush InfoText = new SolidColorBrush(Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF));
    private static readonly Brush InfoDim = new SolidColorBrush(Color.FromArgb(0xB8, 0xFF, 0xFF, 0xFF));
    private static readonly Brush InfoTrack = new SolidColorBrush(Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF));
    private static readonly Brush InfoTile = new SolidColorBrush(Color.FromArgb(0x99, 0x0B, 0x0C, 0x10));

    private SteamExtras.Achievements? AchievementsOf(GameEntry g)
    {
        if (g.Source != GameSource.Steam || g.SteamAppId is not { } appId) return null;
        if (_achCache.TryGetValue(g.Id, out var known)) return known;
        _achCache[g.Id] = null;
        _ = Task.Run(() => SteamExtras.ReadAchievements(appId)).ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully || t.Result is not { Total: > 0 } ach) return;
            _achCache[g.Id] = ach;
            if (Selected?.Id == g.Id) UpdateInfoStatus(g);
        }, TaskScheduler.FromCurrentSynchronizationContext());
        return null;
    }

    private void BuildInfoExtra(GameEntry g, string? status)
    {
        InfoExtra.Children.Clear();
        InfoExtra.Visibility = Visibility.Visible;
        var ach = _settings.InfoStyle is "stats" or "achievements" ? AchievementsOf(g) : null;
        string? last = g.LastPlayed is { } lp ? LastPlayedShort(lp) : null;
        string? total = g.PlayMinutes >= 1 ? FormatPlaytime(g.PlayMinutes) : null;

        switch (_settings.InfoStyle)
        {
            case "console":
                InfoExtra.Children.Add(MetaLine(g, true, null, new[] { SourceName(g.Source), status ?? PlayedPhrase(g), total }));
                InfoExtra.Children.Add(InfoButtons(g));
                break;
            case "stats":
                var tiles = new StackPanel { Orientation = Orientation.Horizontal };
                tiles.Children.Add(StatTile(L.T("Tiempo total"), total ?? "—", null));
                tiles.Children.Add(StatTile(L.T("Última sesión"), last ?? L.T("Nunca"), null));
                if (ach != null) tiles.Children.Add(StatTile(L.T("Logros"), ach.Achieved.ToString(), ach));
                InfoExtra.Children.Add(tiles);
                var below = MetaLine(g, true, null, new[] { SourceName(g.Source), status ?? (g.IsInstalled ? L.T("Instalado") : null) });
                below.Margin = new Thickness(2, 16, 0, 0);
                InfoExtra.Children.Add(below);
                break;
            case "achievements":
                if (ach != null)
                {
                    double f = ach.Achieved / (double)ach.Total;
                    var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 0) };
                    head.Children.Add(new TextBlock { Text = $"{ach.Achieved} / {ach.Total}", FontSize = TypeScale.Title, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
                    head.Children.Add(new TextBlock { Text = L.T("logros"), FontSize = TypeScale.Body, Foreground = InfoDim, Margin = new Thickness(16, 0, 0, 7), VerticalAlignment = VerticalAlignment.Bottom });
                    head.Children.Add(new TextBlock { Text = $"{Math.Round(f * 100)} %", FontSize = TypeScale.Body, Foreground = InfoDim, Margin = new Thickness(16, 0, 0, 7), VerticalAlignment = VerticalAlignment.Bottom });
                    InfoExtra.Children.Add(head);
                    var bar = ProgressBar(560, 8, f);
                    bar.Margin = new Thickness(2, 16, 0, 0);
                    InfoExtra.Children.Add(bar);
                }
                var sub = new TextBlock
                {
                    Text = status ?? string.Join("  ·  ", new[] { last, total }.Where(x => x != null)),
                    FontSize = TypeScale.Body, Foreground = InfoDim, Margin = new Thickness(2, ach != null ? 16 : 0, 0, 0)
                };
                if (sub.Text.Length > 0) InfoExtra.Children.Add(sub);
                break;
            case "clean":
                if (status != null)
                    InfoExtra.Children.Add(new TextBlock { Text = status, FontSize = TypeScale.Body, Foreground = InfoText, Margin = new Thickness(2, 0, 0, 0) });
                break;
            default:
                var line = new TextBlock
                {
                    Text = status ?? string.Join("  ·  ", new[] { last, total }.Where(x => x != null)),
                    FontSize = TypeScale.Body, Foreground = InfoText, Margin = new Thickness(2, 0, 0, 0)
                };
                if (line.Text.Length > 0) InfoExtra.Children.Add(line);
                break;
        }
        if (InfoExtra.Children.Count == 0) InfoExtra.Visibility = Visibility.Collapsed;
        ApplyInfoAlign();
    }

    private HorizontalAlignment InfoHAlign => _settings.InfoAlign switch
    {
        "center" => HorizontalAlignment.Center,
        "right" => HorizontalAlignment.Right,
        _ => HorizontalAlignment.Left
    };

    private void ApplyInfoAlign()
    {
        var h = InfoHAlign;
        var ta = h == HorizontalAlignment.Center ? TextAlignment.Center : h == HorizontalAlignment.Right ? TextAlignment.Right : TextAlignment.Left;
        InfoPanel.HorizontalAlignment = h;
        PlaceInfoPanel();
        InfoStore.HorizontalAlignment = h;
        InfoArt.HorizontalAlignment = h;
        LogoImage.HorizontalAlignment = h;
        TitleText.HorizontalAlignment = h;
        TitleText.TextAlignment = ta;
        InfoStatus.HorizontalAlignment = h;
        InfoStatus.TextAlignment = ta;
        foreach (var child in InfoExtra.Children)
        {
            if (child is not FrameworkElement fe) continue;
            fe.HorizontalAlignment = h;
            if (fe is TextBlock tb) tb.TextAlignment = ta;
        }
        HomeShade.Fill = _settings.InfoAlign switch
        {
            "right" => ShadeBrush(new Point(1, 0), new Point(0, 0), (0xA6, 0), (0x33, 0.45), (0x00, 0.7)),
            "center" => ShadeBrush(new Point(0, 0), new Point(1, 0), (0x26, 0), (0x66, 0.5), (0x26, 1)),
            _ => ShadeBrush(new Point(0, 0), new Point(1, 0), (0xA6, 0), (0x33, 0.45), (0x00, 0.7))
        };
    }

    private static LinearGradientBrush ShadeBrush(Point from, Point to, params (byte A, double At)[] stops)
    {
        var b = new LinearGradientBrush { StartPoint = from, EndPoint = to };
        foreach (var (a, at) in stops) b.GradientStops.Add(new GradientStop(Color.FromArgb(a, 0, 0, 0), at));
        b.Freeze();
        return b;
    }

    private void CycleInfoAlign(int dir)
    {
        _settings.InfoAlign = Customization.Cycle(Customization.InfoAligns, _settings.InfoAlign, dir);
        ApplyInfoAlign();
        SaveCustom("Posición del título y la ficha");
    }

    private static string? PlayedPhrase(GameEntry g)
    {
        if (g.LastPlayed is not { } last) return null;
        var days = (DateTime.Now.Date - last.Date).Days;
        return days <= 0 ? L.T("Jugado hoy") : days == 1 ? L.T("Jugado ayer") : days < 30 ? L.F("Jugado hace {0} días", days) : last.ToString("d");
    }

    private StackPanel MetaLine(GameEntry g, bool icon, Color? dot, IEnumerable<string?> parts)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 0, 0, 0) };
        if (dot is { } c)
            row.Children.Add(new Ellipse { Width = 12, Height = 12, Fill = new SolidColorBrush(c), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        if (icon && _settings.ShowStoreTag && g.SourceIcon != null)
            row.Children.Add(new Image { Source = g.SourceIcon, Width = 22, Height = 22, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(new TextBlock
        {
            Text = string.Join("  ·  ", parts.Where(p => !string.IsNullOrEmpty(p))),
            FontSize = TypeScale.Body, Foreground = InfoText, VerticalAlignment = VerticalAlignment.Center
        });
        return row;
    }

    private static Grid ProgressBar(double width, double height, double fraction)
    {
        var bar = new Grid { Width = width, Height = height, HorizontalAlignment = HorizontalAlignment.Left };
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(height / 2), Background = InfoTrack });
        var fill = new Border { CornerRadius = new CornerRadius(height / 2), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(height, width * Math.Clamp(fraction, 0, 1)) };
        fill.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        bar.Children.Add(fill);
        return bar;
    }

    private static Border StatTile(string label, string value, SteamExtras.Achievements? ach)
    {
        var body = new StackPanel();
        body.Children.Add(new TextBlock { Text = label.ToUpperInvariant(), FontSize = TypeScale.Caption, FontWeight = FontWeights.SemiBold, Foreground = InfoDim });
        var val = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        val.Children.Add(new TextBlock { Text = value, FontSize = TypeScale.Title, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White });
        if (ach != null)
            val.Children.Add(new TextBlock { Text = L.F("de {0}", ach.Total), FontSize = TypeScale.Body, Foreground = InfoDim, Margin = new Thickness(8, 0, 0, 5), VerticalAlignment = VerticalAlignment.Bottom });
        body.Children.Add(val);
        if (ach != null)
        {
            var bar = ProgressBar(220, 6, ach.Achieved / (double)ach.Total);
            bar.Margin = new Thickness(0, 8, 0, 0);
            body.Children.Add(bar);
        }
        return new Border
        {
            Background = InfoTile, CornerRadius = new CornerRadius(20), Padding = new Thickness(24, 16, 32, 16),
            Margin = new Thickness(0, 0, 16, 0), MinWidth = 180, Child = body
        };
    }

    private int _infoFocus = -1;
    private Border? _infoPrimary;
    private Border? _infoMore;

    private bool InfoButtonsAvailable => _settings.InfoStyle == "console" && _infoPrimary != null && Selected != null;

    private void PaintInfoButtons()
    {
        if (_infoPrimary != null) FocusFx.Apply(_infoPrimary, _infoFocus == 0);
        if (_infoMore != null)
        {
            FocusFx.Apply(_infoMore, _infoFocus == 1);
            if (_infoFocus == 1) _infoMore.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
            else _infoMore.Background = new SolidColorBrush(Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF));
        }
    }

    private void SetInfoFocus(int index)
    {
        _infoFocus = index;
        ActiveRow.IsActive = index < 0 && _topFocus == null;
        PaintInfoButtons();
        UpdateMainHints();
    }

    private void HandleInfoInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.Left: if (_infoFocus > 0) SetInfoFocus(0); break;
            case PadButton.Right: if (_infoFocus < 1) SetInfoFocus(1); break;
            case PadButton.Down:
            case PadButton.B: SetInfoFocus(-1); break;
            case PadButton.Up: SetInfoFocus(-1); FocusTop(_topLast); break;
            case PadButton.A:
                var focus = _infoFocus;
                SetInfoFocus(-1);
                if (focus == 0) PrimaryAction();
                else OpenGameOptions();
                break;
            case PadButton.X: SetInfoFocus(-1); OpenGameOptions(); break;
            case PadButton.Y: SetInfoFocus(-1); OpenSearch(); break;
            case PadButton.RB: SetInfoFocus(-1); OpenStoreGrid(); break;
            case PadButton.Back: SetInfoFocus(-1); OpenMenu(); break;
            case PadButton.Start: SetInfoFocus(-1); OpenQuickMenu(); break;
        }
    }

    private StackPanel InfoButtons(GameEntry g)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 24, 0, 0) };
        bool running = GameIsRunning(g);
        var (icon, label) = running ? ("\uE768", L.T("Continuar"))
            : g.IsInstalled ? ("\uE768", L.T("Jugar"))
            : g.DownloadProgress is double dp ? ("\uE896", dp > 0.001 ? L.F("Descargando · {0} %", Math.Round(Math.Clamp(dp, 0, 1) * 100)) : L.T("Descargando…"))
            : ("\uE896", L.T("Instalar"));
        var primary = Pill(icon, label, true);
        primary.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (Selected?.Id == g.Id) PrimaryAction(); };
        row.Children.Add(primary);
        _infoPrimary = primary;
        var more = new Border
        {
            Width = 72, Height = 72, CornerRadius = new CornerRadius(36), Margin = new Thickness(16, 0, 0, 0), Cursor = Cursors.Hand,
            Background = new SolidColorBrush(Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF)),
            Child = new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE712", FontSize = 22, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        more.MouseLeftButtonUp += (_, e) => { e.Handled = true; ShowGameOptions(g); };
        row.Children.Add(more);
        _infoMore = more;
        PaintInfoButtons();
        if (g.IsInstalled && _profiles.Get(g.Id).LosslessScaling)
        {
            var ls = Pill("\uE945", "Lossless", false);
            ls.Margin = new Thickness(16, 0, 0, 0);
            row.Children.Add(ls);
        }
        return row;
    }

    private Border Pill(string icon, string text, bool primary)
    {
        var fg = primary ? new SolidColorBrush(Color.FromRgb(0x0B, 0x0C, 0x10)) : Brushes.White;
        var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        content.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = icon, FontSize = 20, Foreground = fg, VerticalAlignment = VerticalAlignment.Center });
        content.Children.Add(new TextBlock { Text = text, FontSize = TypeScale.Body, FontWeight = FontWeights.SemiBold, Foreground = fg, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        return new Border
        {
            Height = 72, CornerRadius = new CornerRadius(36), Padding = new Thickness(primary ? 30 : 26, 0, primary ? 38 : 30, 0),
            Background = primary ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF)),
            Cursor = primary ? Cursors.Hand : null, Child = content
        };
    }

    private void CycleInfoStyle(int dir)
    {
        _settings.InfoStyle = Customization.Cycle(Customization.InfoStyles, _settings.InfoStyle, dir);
        if (Selected is { } g) UpdateInfoStatus(g);
        SaveCustom("Ficha en Inicio");
    }
}
