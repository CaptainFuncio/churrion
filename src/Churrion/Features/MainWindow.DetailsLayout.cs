using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private readonly List<string> _detailsTabList = new();
    private int _detailsTab;
    private bool _detailsPage2;
    private SteamExtras.Achievements? _detailsAch;

    private string DetailsStyle => _settings.DetailsStyle is "hero" or "tabs" or "column" ? _settings.DetailsStyle : "card";

    private bool TabbedDetails => DetailsStyle is "tabs" or "card";

    private (double W, double H) DetailsThumbSize() => (300, 169);

    private static void Place(UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
    }

    private bool _detailsOptions;

    private void ApplyDetailsLayout()
    {
        LayoutDetails();
        _detailsTab = 0;
        RefreshDetailsSections();
    }

    private static void FadeTo(UIElement e, double to)
    {
        double from = e.Opacity;
        e.BeginAnimation(OpacityProperty, null);
        e.Opacity = to;
        e.IsHitTestVisible = to > 0;
        if (!Customization.ReducedMotion && Math.Abs(from - to) > 0.01)
            e.BeginAnimation(OpacityProperty, new DoubleAnimation(from, to, Motion.Fast) { FillBehavior = FillBehavior.Stop });
    }

    private void OpenDetailsOptions()
    {
        if (_detailsOptions) return;
        if (TabbedDetails && _detailsTabList.IndexOf("options") is var i and >= 0) ShowDetailsTab(i, true);
        else EnterDetailsOptions();
        UpdateDetailsUi();
    }

    private void ShowGameOptions(GameEntry g)
    {
        OpenDetails(g, play: g.IsInstalled);
        OpenDetailsOptions();
    }

    private void EnterDetailsOptions()
    {
        if (_detailsGame is not { } g || _detailsOptions) return;
        _detailsOptions = true;
        if (_detailsGallery)
        {
            _detailsGallery = false;
            ShowDetailsShot(-1);
        }
        if (!TabbedDetails)
        {
            _detailsTabList.Clear();
            _detailsTabList.Add("summary");
            _detailsTabList.Add("options");
            _detailsTab = 1;
        }
        DetailsSummary.Visibility = Visibility.Collapsed;
        DetailsGallery.Visibility = Visibility.Collapsed;
        DetailsAch.Visibility = Visibility.Collapsed;
        FadeTo(DetailsHead, 0);
        FadeTo(DetailsCover, 0);
        DetailsOptionsTitle.Text = g.Title;
        Place(DetailsOptionsTitle, 270, 196);
        DetailsOptionsTitle.Visibility = Visibility.Visible;
        FadeTo(DetailsOptionsTitle, 1);
        Place(DetailsTabs, 270, 278);
        DetailsTabs.Visibility = Visibility.Visible;
        BuildDetailsTabs();
        _popupInCard = true;
        _tileFocus = 0;
        OpenPopup(PopupKind.Game, g, centered: true);
        UpdateDetailsHints();
    }

    private void LeaveDetailsOptions(bool showSummary)
    {
        if (!_detailsOptions) return;
        _detailsOptions = false;
        if (_popupOpen && _popupInCard) ClosePopup();
        DetailsOptionsTitle.Visibility = Visibility.Collapsed;
        LayoutDetails();
        FadeTo(DetailsHead, 1);
        if (DetailsCover.Visibility == Visibility.Visible) FadeTo(DetailsCover, 1);
        if (showSummary)
        {
            _detailsTab = 0;
            RefreshDetailsSections();
        }
        UpdateDetailsUi();
    }

    private void LayoutDetails()
    {
        _detailsPage2 = false;
        DetailsPageShift.BeginAnimation(TranslateTransform.YProperty, null);
        DetailsPageShift.Y = 0;
        DetailsFacts.Visibility = Visibility.Collapsed;
        DetailsMore.Visibility = Visibility.Collapsed;
        DetailsTabs.Visibility = Visibility.Collapsed;
        DetailsAch.Visibility = Visibility.Collapsed;
        DetailsSummary.Visibility = Visibility.Visible;
        DetailsSummaryLine.Visibility = Visibility.Collapsed;
        DetailsStatLine.Visibility = Visibility.Visible;
        DetailsCover.Visibility = Visibility.Collapsed;
        DetailsFrame.Visibility = Visibility.Visible;
        if (!_detailsOptions)
        {
            DetailsHead.BeginAnimation(OpacityProperty, null);
            DetailsHead.Opacity = 1;
            DetailsHead.IsHitTestVisible = true;
            DetailsCover.IsHitTestVisible = true;
            DetailsOptionsTitle.Visibility = Visibility.Collapsed;
        }
        DetailsHero.Visibility = Visibility.Hidden;
        DetailsShadeH.Visibility = DetailsShadeV.Visibility = Visibility.Collapsed;
        DetailsBack.Background = new SolidColorBrush(Color.FromArgb(0xC8, 0x05, 0x06, 0x0A));
        DetailsHints.Margin = new Thickness(216, 0, 0, 32);
        DetailsShotsScroll.Width = 1380;
        DetailsFrameArt.Height = DetailsFrameShade.Height = DetailsStyle == "hero" ? 600 : 360;

        void Head(double x, double y, double width, double logo)
        {
            DetailsHead.Width = width;
            DetailsLogoBox.Height = logo;
            DetailsLogo.MaxHeight = logo;
            DetailsTitle.MaxWidth = width - 20;
            Place(DetailsHead, x, y);
        }
        void Cover(double x, double y, double w, double h)
        {
            DetailsCover.Visibility = Visibility.Visible;
            DetailsCover.Width = w;
            DetailsCover.Height = h;
            Place(DetailsCover, x, y);
        }
        void Body(double y, double width, int lines)
        {
            Place(DetailsSummary, 270, y);
            Place(DetailsAch, 270, y);
            Place(DetailsGallery, 270, y);
            DetailsDescription.MaxWidth = width;
            DetailsDescription.MaxHeight = 31 * lines;
        }
        void Tabbed(double tabsY)
        {
            Place(DetailsTabs, 270, tabsY);
            DetailsTabs.Visibility = Visibility.Visible;
            DetailsStatLine.Visibility = Visibility.Collapsed;
            DetailsSummaryLine.Visibility = Visibility.Visible;
        }

        switch (DetailsStyle)
        {
            case "column":
                Cover(270, 170, 240, 360);
                Head(570, 176, 1080, 110);
                Body(500, 1080, 2);
                Place(DetailsSummary, 570, 500);
                Place(DetailsGallery, 270, 730);
                break;
            case "tabs":
                Head(270, 196, 1380, 130);
                Tabbed(566);
                Body(640, 1380, 5);
                break;
            case "hero":
                Head(270, 330, 1380, 130);
                Body(690, 1380, 1);
                Place(DetailsGallery, 270, 748);
                break;
            default:
                Cover(270, 250, 220, 330);
                Head(540, 262, 1100, 110);
                Tabbed(632);
                Body(704, 1380, 5);
                break;
        }
    }

    private void RefreshDetailsSections()
    {
        bool shots = _detailsShots.Count > 0;
        if (_detailsOptions && !TabbedDetails)
        {
            BuildDetailsTabs();
            return;
        }
        if (!TabbedDetails)
        {
            DetailsGallery.Visibility = shots ? Visibility.Visible : Visibility.Collapsed;
            DetailsMoreText.Text = shots ? L.T("Capturas y detalles") : L.T("Más detalles");
            UpdateDetailsHints();
            return;
        }
        var current = _detailsTab < _detailsTabList.Count ? _detailsTabList[_detailsTab] : "summary";
        _detailsTabList.Clear();
        _detailsTabList.Add("summary");
        if (shots) _detailsTabList.Add("shots");
        if (_detailsAch != null) _detailsTabList.Add("ach");
        _detailsTabList.Add("options");
        _detailsTab = Math.Max(0, _detailsTabList.IndexOf(current));
        if (_detailsOptions) { BuildDetailsTabs(); return; }
        ShowDetailsTab(_detailsTab, false);
    }

    private void ShowDetailsTab(int index, bool animate)
    {
        if (_detailsTabList.Count == 0) return;
        _detailsTab = Math.Clamp(index, 0, _detailsTabList.Count - 1);
        var tab = _detailsTabList[_detailsTab];
        if (tab == "options")
        {
            if (!_detailsOptions) EnterDetailsOptions();
            else BuildDetailsTabs();
            return;
        }
        if (_detailsOptions)
        {
            LeaveDetailsOptions(false);
            if (!TabbedDetails)
            {
                _detailsTab = 0;
                RefreshDetailsSections();
                return;
            }
        }
        if (tab != "shots" && _detailsGallery)
        {
            _detailsGallery = false;
            ShowDetailsShot(-1);
        }
        DetailsSummary.Visibility = tab == "summary" ? Visibility.Visible : Visibility.Collapsed;
        DetailsGallery.Visibility = tab == "shots" ? Visibility.Visible : Visibility.Collapsed;
        DetailsAch.Visibility = tab == "ach" ? Visibility.Visible : Visibility.Collapsed;
        BuildDetailsTabs();
        if (animate && !Customization.ReducedMotion)
        {
            FrameworkElement shown = tab switch { "shots" => DetailsGallery, "ach" => DetailsAch, _ => DetailsSummary };
            shown.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(220)));
        }
        UpdateDetailsHints();
    }

    private void BuildDetailsTabs()
    {
        DetailsTabs.Children.Clear();
        for (int i = 0; i < _detailsTabList.Count; i++)
        {
            bool on = i == _detailsTab;
            var label = new TextBlock
            {
                Text = _detailsTabList[i] switch
                {
                    "shots" => L.T("Capturas"),
                    "ach" => L.T("Logros"),
                    "options" => L.T("Opciones"),
                    _ => TabbedDetails ? L.T("Resumen") : L.T("Ficha")
                },
                FontSize = TypeScale.Body, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal, Opacity = on ? 1 : 0.6
            };
            var line = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 8, 0, 0), Opacity = on ? 1 : 0 };
            line.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            var stack = new StackPanel { Margin = new Thickness(0, 0, 40, 0), Cursor = System.Windows.Input.Cursors.Hand };
            stack.Children.Add(label);
            stack.Children.Add(line);
            int target = i;
            stack.MouseLeftButtonUp += (_, e) => { e.Handled = true; ShowDetailsTab(target, true); UpdateDetailsUi(); };
            DetailsTabs.Children.Add(stack);
        }
    }

    private void SetDetailsPage(bool second)
    {
        if (_detailsPage2 == second || second) return;
        _detailsPage2 = second;
        var to = second ? -1080 + 40 : 0;
        DetailsPageShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(to, Motion.T(Customization.ReducedMotion ? 1 : 460))
        {
            EasingFunction = Motion.InOut
        });
        UpdateDetailsHints();
    }

    private void UpdateDetailsHints()
    {
        var hints = new List<(string, string?)>();
        if (_detailsOptions)
        {
            hints.Add(("A", L.T("Elegir")));
            hints.Add(("◀▶", L.T("Cambiar")));
            hints.Add(("LB RB", L.T("Pestañas")));
            hints.Add(("B", L.T("Volver")));
            FillHints(DetailsHints, hints);
            return;
        }
        if (_detailsGallery)
        {
            hints.Add(("◀▶", L.T("Capturas")));
            hints.Add(("A", L.T("Ampliar")));
            hints.Add(("B", L.T("Volver")));
        }
        else if (_detailsPage2)
        {
            hints.Add(("B", L.T("Subir")));
        }
        else
        {
            hints.Add(("A", _detailsPlay ? L.T("Jugar") : _detailsGame?.DownloadProgress != null ? L.T("Ver descarga") : L.T("Instalar")));
            hints.Add(("X", L.T("Opciones")));
            if (TabbedDetails && _detailsTabList.Count > 1) hints.Add(("LB RB", L.T("Pestañas")));
            if (TabbedDetails && _detailsTabList.ElementAtOrDefault(_detailsTab) == "shots") hints.Add(("▼", L.T("Ver capturas")));
            if (!TabbedDetails && _detailsShots.Count > 0) hints.Add(("▼", L.T("Capturas")));
            hints.Add(("B", L.T("Volver")));
        }
        FillHints(DetailsHints, hints);
    }

    private void UpdateDetailsStats(GameEntry g, bool play, string? size)
    {
        var parts = new List<string>();
        var facts = new List<(string, string)>();
        string? drive = g.InstallPath is { Length: > 2 } ip && Path.GetPathRoot(ip) is { Length: > 0 } root ? root.TrimEnd('\\') : null;
        if (play)
        {
            if (g.PlayMinutes >= 1) parts.Add(L.F("{0} jugadas", FormatPlaytime(g.PlayMinutes)));
            if (PlayedPhrase(g) is { } when) parts.Add(when);
            facts.Add((L.T("Tiempo jugado"), g.PlayMinutes >= 1 ? FormatPlaytime(g.PlayMinutes) : "—"));
            facts.Add((L.T("Última sesión"), g.LastPlayed is { } last ? LastPlayedShort(last) : L.T("Nunca")));
        }
        else
        {
            if (size != null) parts.Add(size);
            parts.Add(InstallTarget(g));
            facts.Add((L.T("Tamaño"), size ?? "—"));
            facts.Add((L.T("Destino"), InstallTarget(g)));
        }
        _detailsAch = g.Source == GameSource.Steam && g.SteamAppId is { } appId ? SteamExtras.ReadAchievements(appId) : null;
        if (_detailsAch is { Total: > 0 } ach)
        {
            parts.Add(L.F("{0} de {1} logros", ach.Achieved, ach.Total));
            facts.Add((L.T("Logros"), $"{ach.Achieved} / {ach.Total}"));
        }
        else _detailsAch = null;
        parts.Add(play && drive != null ? $"{SourceName(g.Source)} · {L.F("Disco {0}", drive)}" : SourceName(g.Source));
        if (play && drive != null) facts.Add((L.T("Instalado en"), DriveLabel(drive)));
        facts.Add((L.T("Tienda"), SourceName(g.Source)));

        var text = string.Join("  ·  ", parts);
        DetailsStatLine.Text = text;
        DetailsSummaryLine.Text = text;

        DetailsFacts.Children.Clear();
        foreach (var (label, value) in facts)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            row.Children.Add(new TextBlock { Text = label, FontSize = TypeScale.Body, Opacity = 0.68 });
            row.Children.Add(new TextBlock { Text = value, FontSize = TypeScale.Body, FontWeight = FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Right, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 260 });
            DetailsFacts.Children.Add(row);
        }

        DetailsAch.Children.Clear();
        if (_detailsAch is { } a)
        {
            double f = a.Achieved / (double)a.Total;
            var big = new StackPanel { Orientation = Orientation.Horizontal };
            big.Children.Add(new TextBlock { Text = $"{a.Achieved} / {a.Total}", FontSize = 52, FontWeight = FontWeights.SemiBold });
            big.Children.Add(new TextBlock { Text = L.T("logros desbloqueados"), FontSize = TypeScale.Body, Opacity = 0.75, Margin = new Thickness(16, 0, 0, 8), VerticalAlignment = VerticalAlignment.Bottom });
            DetailsAch.Children.Add(big);
            var bar = ProgressBar(760, 10, f);
            bar.Margin = new Thickness(0, 24, 0, 0);
            DetailsAch.Children.Add(bar);
            DetailsAch.Children.Add(new TextBlock { Text = L.F("{0} % completado", Math.Round(f * 100)), FontSize = TypeScale.Body, Opacity = 0.75, Margin = new Thickness(2, 16, 0, 0) });
        }
    }

    private void FillHints(Panel panel, IEnumerable<(string Key, string? Label)> hints)
    {
        panel.Children.Clear();
        foreach (var (key, label) in hints)
        {
            if (label == null) continue;
            var cap = new Border { Style = (Style)FindResource("KeyCap") };
            if (key is "≡" or "⧉")
                cap.Child = new TextBlock { Style = (Style)FindResource("Icon"), Text = key == "≡" ? "\uE700" : "\uE8A9", FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center };
            else if (key == "◀▶")
            {
                cap.Child = new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE76B\uE76C", FontSize = 9, HorizontalAlignment = HorizontalAlignment.Center };
                cap.Width = 44;
            }
            else if (key == "▼")
                cap.Child = new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE70D", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
            else
            {
                cap.Child = new TextBlock { Style = (Style)FindResource("KeyCapText"), Text = key, FontSize = key.Length > 1 ? 11 : 14 };
                if (key.Length > 1) cap.Width = key.Length > 2 ? 64 : 40;
            }
            panel.Children.Add(cap);
            panel.Children.Add(new TextBlock { Style = (Style)FindResource("HintText"), Text = label });
        }
    }

    private void CycleDetailsStyle(int dir)
    {
        _settings.DetailsStyle = Customization.Cycle(Customization.DetailsStyles, DetailsStyle, dir);
        SaveCustom("Ficha al abrir un juego");
    }

    private void BuildDetailsSketch()
    {
        var c = MenuSketch;
        c.Children.Clear();
        var game = Selected;
        var front = _frontIsA ? SlotA : SlotB;
        var hero = (front.Children[1] as Image)?.Source;
        var bg = new Border { Width = 1920, Height = 1080 };
        if (hero != null) bg.Background = new ImageBrush(hero) { Stretch = Stretch.UniformToFill, Opacity = 0.75 };
        else bg.SetResourceReference(Border.BackgroundProperty, "ThemeDeep");
        c.Children.Add(bg);
        c.Children.Add(new Border
        {
            Width = 1920, Height = 1080,
            Background = new LinearGradientBrush(Color.FromArgb(0xF0, 0x05, 0x06, 0x0A), Color.FromArgb(0x30, 0x05, 0x06, 0x0A), 0)
        });

        var soft = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
        var faint = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));

        void Box(double x, double y, double w, double h, Brush fill, double r = 10)
        {
            var b = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(r), Background = fill };
            Place(b, x, y);
            c.Children.Add(b);
        }
        void Text(double x, double y, string text, double size, bool bold = false, double opacity = 1)
        {
            var t = new TextBlock { Text = text, FontSize = size, Foreground = Brushes.White, Opacity = opacity, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
            Place(t, x, y);
            c.Children.Add(t);
        }
        void Logo(double x, double y, double h)
        {
            if (LogoImage.Source is { } logo)
            {
                var img = new Image { Source = logo, MaxHeight = h, MaxWidth = h * 3.6, Stretch = Stretch.Uniform };
                Place(img, x, y);
                c.Children.Add(img);
            }
            else Text(x, y + h - 80, game?.Title ?? L.T("Juego"), 64, true);
        }
        void Buttons(double x, double y)
        {
            var play = new Border { Width = 230, Height = 68, CornerRadius = new CornerRadius(34), Background = Brushes.White };
            play.Child = new TextBlock { Text = L.T("Jugar"), FontSize = TypeScale.Subtitle, FontWeight = FontWeights.SemiBold, Foreground = Brushes.Black, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            Place(play, x, y);
            c.Children.Add(play);
            Box(x + 246, y, 68, 68, soft, 34);
        }
        void Lines(double x, double y, double w, int n)
        {
            for (int i = 0; i < n; i++) Box(x, y + i * 34, i == n - 1 ? w * 0.6 : w, 16, faint, 8);
        }
        void Thumbs(double x, double y, double w, double h, int n)
        {
            for (int i = 0; i < n; i++) Box(x + i * (w + 16), y, w, h, i == 0 ? soft : faint, 12);
        }

        Box(0, 0, 1920, 1080, new SolidColorBrush(Color.FromArgb(0xB4, 0x05, 0x06, 0x0A)), 0);
        var frame = new Border { Width = 1500, Height = 880, CornerRadius = new CornerRadius(30), BorderThickness = new Thickness(1), BorderBrush = faint };
        frame.SetResourceReference(Border.BackgroundProperty, "ThemeDeep");
        Place(frame, 210, 100);
        c.Children.Add(frame);
        var art = new Border { Width = 1500, Height = DetailsStyle == "hero" ? 560 : 330, CornerRadius = new CornerRadius(30, 30, 0, 0) };
        if (hero != null) art.Background = new ImageBrush(hero) { Stretch = Stretch.UniformToFill, Opacity = 0.7 };
        else art.Background = faint;
        Place(art, 210, 100);
        c.Children.Add(art);
        void Poster(double x, double y, double w, double h)
        {
            var small = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(16), Background = soft };
            if (game?.Cover != null) small.Background = new ImageBrush(game.Cover) { Stretch = Stretch.UniformToFill };
            Place(small, x, y);
            c.Children.Add(small);
        }
        void TabRow(double y)
        {
            Text(270, y, L.T("Resumen"), 30, true);
            Box(270, y + 48, 150, 6, (Brush)FindResource("AccentBrush"), 3);
            Text(470, y, L.T("Capturas"), 30, false, 0.6);
            Text(670, y, L.T("Logros"), 30, false, 0.6);
        }

        switch (DetailsStyle)
        {
            case "column":
                Poster(270, 170, 240, 360);
                Logo(570, 176, 110);
                Box(572, 310, 480, 18, soft, 9);
                Buttons(570, 352);
                Box(572, 452, 640, 18, faint, 9);
                Lines(572, 510, 1000, 2);
                Thumbs(270, 770, 300, 169, 4);
                break;
            case "tabs":
                Logo(270, 196, 130);
                Box(272, 350, 480, 18, soft, 9);
                Buttons(270, 392);
                TabRow(566);
                Lines(272, 680, 1300, 5);
                break;
            case "hero":
                Logo(270, 330, 130);
                Box(272, 484, 480, 18, soft, 9);
                Buttons(270, 526);
                Box(272, 630, 640, 18, faint, 9);
                Lines(272, 700, 1300, 1);
                Thumbs(270, 788, 300, 169, 4);
                break;
            default:
                Poster(270, 250, 220, 330);
                Logo(540, 262, 110);
                Box(542, 400, 480, 18, soft, 9);
                Buttons(540, 444);
                TabRow(630);
                Lines(272, 730, 1300, 4);
                break;
        }
    }
}
