using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private bool _detailsOpen;
    private int _detailsFocus;
    private GameEntry? _detailsGame;
    private CancellationTokenSource? _detailsCts;
    private bool _detailsPlay;

    private void ShowInstallDetails(GameEntry g, FrameworkElement? from = null)
    {
        if (!GameManager.CanInstall(g))
        {
            InstallGame(g);
            return;
        }
        OpenDetails(g, play: false, from);
    }

    private void ShowPlayDetails(GameEntry g, FrameworkElement? from = null) => OpenDetails(g, play: true, from);

    private void OpenDetails(GameEntry g, bool play, FrameworkElement? from = null)
    {
        _detailsPlay = play;
        CloseMenu();
        if (_popupOpen) ClosePopup();

        _detailsCts?.Cancel();
        _detailsCts = new CancellationTokenSource();
        _detailsGame = g;
        _detailsFocus = 0;
        _detailsGallery = false;
        _detailsOpen = true;

        DetailsTitle.Text = g.Title;
        DetailsTitle.Visibility = Visibility.Visible;
        DetailsLogo.Source = null;
        DetailsLogo.Visibility = Visibility.Collapsed;
        DetailsMeta.Text = "";
        DetailsMeta.Visibility = Visibility.Collapsed;
        DetailsDescription.Text = "";
        DetailsInstallText.Text = play ? L.T("Jugar") : L.T("Instalar");
        DetailsInstallIcon.Text = play ? "\uE768" : "\uE896";
        DetailsManage.Visibility = play ? Visibility.Visible : Visibility.Collapsed;
        _detailsShots.Clear();
        DetailsShots.Children.Clear();
        UpdateDetailsStats(g, play, null);
        ApplyDetailsLayout();
        UpdateDetailsDownload();
        DetailsHero.Background = null;
        _detailsHeroBrush = null;
        DetailsHero.Opacity = 0;
        if (g.Cover != null) DetailsCover.Background = new ImageBrush(g.Cover) { Stretch = Stretch.UniformToFill };
        else DetailsCover.SetResourceReference(Border.BackgroundProperty, "CardFallbackBrush");
        DetailsLoading.Visibility = Visibility.Visible;
        UpdateDetailsUi();

        DetailsLayer.Visibility = Visibility.Visible;
        FlyIntoDetails(g, from);
        bool motion = !Customization.ReducedMotion;
        DetailsLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(motion ? 220 : 1)));
        DetailsShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(motion ? 48 : 0, 0, Motion.T(motion ? 380 : 1))
        {
            EasingFunction = Motion.Out
        });
        SoundService.Play(UiSound.Open);

        _ = LoadDetailsAsync(g, _detailsCts.Token);
        _ = LoadGalleryAsync(g, _detailsCts.Token);
    }

    private async Task RefreshDetailsArtAsync(GameEntry g)
    {
        var ct = _detailsCts?.Token ?? CancellationToken.None;
        try
        {
            var cover = await _art.GetAsync(g, ArtKind.Cover, ct);
            var hero = await _art.GetAsync(g, ArtKind.Hero, ct);
            var logo = await _art.GetAsync(g, ArtKind.Logo, ct);
            if (ct.IsCancellationRequested || _detailsGame != g) return;
            if (cover != null) DetailsCover.Background = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
            if (hero != null)
            {
                DetailsHero.Background = _detailsHeroBrush = new ImageBrush(hero) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right };
                DetailsHero.BeginAnimation(OpacityProperty, null);
                DetailsHero.Opacity = 0.9;
            }
            if (logo != null)
            {
                DetailsLogo.BeginAnimation(OpacityProperty, null);
                DetailsLogo.Opacity = 1;
                DetailsLogo.Source = logo;
                DetailsLogo.Visibility = Visibility.Visible;
                DetailsTitle.Visibility = Visibility.Collapsed;
            }
            else
            {
                DetailsLogo.Source = null;
                DetailsLogo.Visibility = Visibility.Collapsed;
                DetailsTitle.Visibility = Visibility.Visible;
            }
        }
        catch (OperationCanceledException) { }
    }

    private readonly List<(Border Thumb, string Full)> _detailsShots = new();
    private int _detailsShot = -1;
    private Brush? _detailsHeroBrush;

    private async Task LoadGalleryAsync(GameEntry g, CancellationToken ct)
    {
        _detailsShots.Clear();
        _detailsShot = -1;
        DetailsShots.Children.Clear();
        RefreshDetailsSections();
        if (g.Source != GameSource.Steam || g.SteamAppId is not { } appId) return;

        var local = await Task.Run(() => SteamExtras.LocalScreenshots(appId));
        List<SteamExtras.Shot> store;
        try { store = await SteamExtras.StoreScreenshotsAsync(appId, ct); }
        catch (OperationCanceledException) { return; }
        if (ct.IsCancellationRequested || _detailsGame != g) return;
        var shots = local.Concat(store).Take(8).ToList();
        if (shots.Count == 0) return;

        DetailsGalleryTitle.Text = local.Count > 0 ? L.T("Tus capturas y de la tienda") : L.T("Capturas");
        foreach (var shot in shots)
        {
            var thumb = new BitmapImage();
            try
            {
                thumb.BeginInit();
                thumb.UriSource = new Uri(shot.Thumb);
                thumb.DecodePixelWidth = 480;
                thumb.CacheOption = BitmapCacheOption.OnLoad;
                thumb.EndInit();
            }
            catch { continue; }
            var tile = new Border
            {
                Width = DetailsThumbSize().W,
                Height = DetailsThumbSize().H,
                Margin = new Thickness(0, 0, 8, 0),
                CornerRadius = (CornerRadius)FindResource("SmallRadius"),
                BorderThickness = new Thickness(3),
                BorderBrush = Brushes.Transparent,
                Background = new ImageBrush(thumb) { Stretch = Stretch.UniformToFill },
                Cursor = Cursors.Hand
            };
            int index = _detailsShots.Count;
            tile.MouseLeftButtonUp += (_, e) => { e.Handled = true; ShowDetailsShot(index); OpenShotViewer(index); };
            _detailsShots.Add((tile, shot.Full));
            DetailsShots.Children.Add(tile);
        }
        if (_detailsShots.Count == 0) return;
        DetailsShotCount.Text = L.F("{0} capturas", _detailsShots.Count);
        DetailsShotsScroll.ScrollToHorizontalOffset(0);
        RefreshDetailsSections();
        if (!Customization.ReducedMotion && DetailsGallery.Visibility == Visibility.Visible)
            DetailsGallery.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(300)));
    }

    private void ShowDetailsShot(int index)
    {
        if (_detailsShots.Count == 0) return;
        _detailsShot = index;
        var ring = (Brush)FindResource("RingBrush");
        for (int i = 0; i < _detailsShots.Count; i++)
            _detailsShots[i].Thumb.BorderBrush = i == index ? ring : Brushes.Transparent;
        if (index >= 0) ScrollShotIntoView(index);
        else DetailsShotCount.Text = L.F("{0} capturas", _detailsShots.Count);
        SoundService.Play(UiSound.Move);
    }

    private void StepDetailsShot(int dir)
    {
        if (_detailsShots.Count == 0) return;
        int next = _detailsShot + dir;
        if (next < -1) next = _detailsShots.Count - 1;
        if (next >= _detailsShots.Count) next = -1;
        ShowDetailsShot(next);
    }

    private async Task LoadDetailsAsync(GameEntry g, CancellationToken ct)
    {
        try
        {
            var coverTask = g.Cover == null ? _art.GetAsync(g, ArtKind.Cover, ct) : Task.FromResult<System.Windows.Media.Imaging.BitmapImage?>(null);
            var heroTask = _art.GetAsync(g, ArtKind.Hero, ct);
            var logoTask = _art.GetAsync(g, ArtKind.Logo, ct);
            var infoTask = StoreDetails.GetAsync(g, ct);

            var cover = await coverTask;
            if (ct.IsCancellationRequested) return;
            if (cover != null) DetailsCover.Background = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };

            var hero = await heroTask;
            if (ct.IsCancellationRequested) return;
            if (hero != null)
            {
                DetailsHero.Background = _detailsHeroBrush = new ImageBrush(hero) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Right };
                DetailsHero.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.9, Motion.T(500)));
                if (!Customization.ReducedMotion)
                {
                    var settle = new DoubleAnimation(1.08, 1, Motion.T(1600)) { EasingFunction = Motion.Out };
                    DetailsZoom.BeginAnimation(ScaleTransform.ScaleXProperty, settle);
                    DetailsZoom.BeginAnimation(ScaleTransform.ScaleYProperty, settle);
                }
            }

            var logo = await logoTask;
            if (ct.IsCancellationRequested) return;
            if (logo != null)
            {
                DetailsLogo.Source = logo;
                DetailsLogo.Visibility = Visibility.Visible;
                DetailsTitle.Visibility = Visibility.Collapsed;
                DetailsLogo.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(260)));
            }

            var info = await infoTask;
            if (ct.IsCancellationRequested) return;
            ShowDetailsInfo(info);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Diagnostics.Write($"Ficha {g.Title}: {ex.Message}");
            if (!ct.IsCancellationRequested) ShowDetailsInfo(null);
        }
    }

    private void ShowDetailsInfo(GameDetails? info)
    {
        DetailsLoading.Visibility = Visibility.Collapsed;

        var meta = new[] { info?.Developer, info?.Released }.Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s!).ToList();
        if (info?.Genres?.Take(3).ToList() is { Count: > 0 } genres) meta.Add(string.Join(", ", genres));
        DetailsMeta.Text = string.Join("  ·  ", meta);
        DetailsMeta.Visibility = meta.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        DetailsDescription.Text = info?.Description ?? L.T("No hay descripción disponible.");
        DetailsDescription.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 0.86, Motion.T(250)));

        if (!_detailsPlay && _detailsGame is { } g)
        {
            UpdateDetailsStats(g, false, info?.Size);
            RefreshDetailsSections();
        }
    }

    private static string LastPlayedShort(DateTime last)
    {
        var days = (DateTime.Now.Date - last.Date).Days;
        return days <= 0 ? L.T("Hoy") : days == 1 ? L.T("Ayer") : days < 7 ? L.F("Hace {0} días", days) : last.ToString("d");
    }

    private string InstallTarget(GameEntry g)
    {
        if (g.Source == GameSource.Steam && SteamInstaller.TargetLibrary() is { } t)
        {
            var drive = (Path.GetPathRoot(t.Path) ?? t.Path).TrimEnd('\\');
            return L.F("{0} libres en {1}", FormatSize(t.Free), L.F("Disco {0}", drive));
        }
        return L.F("Se instala con {0}", SourceName(g.Source));
    }

    private static string DriveLabel(string drive)
    {
        try
        {
            var label = new DriveInfo(drive).VolumeLabel;
            if (!string.IsNullOrWhiteSpace(label)) return $"{label} ({drive})";
        }
        catch { }
        return L.F("Disco {0}", drive);
    }

    private void UpdateDetailsUi()
    {
        void Paint(Border b, bool focused, bool primary)
        {
            FocusFx.Apply(b, focused);
            if (focused)
            {
                b.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
                b.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "FocusTextBrush");
            }
            else
            {
                b.Background = ThemeService.Ink(primary ? (byte)0x33 : (byte)0x17);
                b.ClearValue(System.Windows.Documents.TextElement.ForegroundProperty);
            }
        }
        bool buttons = !_detailsGallery;
        Paint(DetailsInstall, buttons && !_detailsPage2 && _detailsFocus == 0, true);
        Paint(DetailsManage, buttons && !_detailsPage2 && _detailsPlay && _detailsFocus == 1, false);
        UpdateDetailsHints();
    }

    private void CloseDetails(bool flyBack = true)
    {
        if (!_detailsOpen) return;
        _detailsOpen = false;
        _detailsCts?.Cancel();
        if (_detailsOptions)
        {
            _detailsOptions = false;
            if (_popupOpen && _popupInCard) ClosePopup();
        }
        CloseShotViewer();
        _detailsGallery = false;
        FlyOutOfDetails(flyBack ? _detailsGame : null);
        var fade = new DoubleAnimation(0, Motion.T(140));
        fade.Completed += (_, _) =>
        {
            if (_detailsOpen) return;
            DetailsLayer.Visibility = Visibility.Collapsed;
            DetailsHero.Background = null;
            _detailsHeroBrush = null;
            DetailsLogo.Source = null;
            DetailsShots.Children.Clear();
            _detailsShots.Clear();
            DetailsCover.ClearValue(Border.BackgroundProperty);
            DetailsCover.Opacity = 1;
        };
        DetailsLayer.BeginAnimation(OpacityProperty, fade);
    }

    private void AcceptDetails()
    {
        var g = _detailsGame;
        bool play = _detailsPlay;
        CloseDetails(flyBack: !play);
        if (g == null) return;
        if (!play && g.DownloadProgress != null) OpenPopup(PopupKind.DownloadItem, g, centered: true);
        else if (!play) InstallGame(g);
        else if (GameIsRunning(g)) ResumeRunningGame(g);
        else LaunchGame(g);
    }

    private void UpdateDetailsDownload()
    {
        if (!_detailsOpen || _detailsGame is not { } g) return;
        if (!_detailsPlay && g.IsInstalled)
        {
            _detailsPlay = true;
            DetailsInstallText.Text = L.T("Jugar");
            DetailsInstallIcon.Text = "\uE768";
            DetailsManage.Visibility = Visibility.Visible;
            DetailsInstallFill.Visibility = Visibility.Collapsed;
            UpdateDetailsStats(g, true, null);
            UpdateDetailsUi();
            return;
        }
        if (_detailsPlay || g.DownloadProgress is not double p)
        {
            DetailsInstallFill.Visibility = Visibility.Collapsed;
            return;
        }
        p = Math.Clamp(p, 0, 1);
        DetailsInstallIcon.Text = "\uE896";
        DetailsInstallText.Text = p > 0.001 ? L.F("Descargando · {0} %", Math.Round(p * 100)) : L.T("Descargando…");
        DetailsInstallFill.Visibility = Visibility.Visible;
        DetailsInstall.UpdateLayout();
        double inner = Math.Max(0, DetailsInstall.ActualWidth - DetailsInstall.BorderThickness.Left - DetailsInstall.BorderThickness.Right);
        double target = Math.Max(p > 0.001 ? 62 : 0, inner * p);
        if (Customization.ReducedMotion || DetailsInstallFill.Width is double.NaN or 0) DetailsInstallFill.Width = target;
        else DetailsInstallFill.BeginAnimation(WidthProperty, new System.Windows.Media.Animation.DoubleAnimation(target, Motion.Slow) { EasingFunction = Motion.Out });
        UpdateDetailsHints();
    }

    private void ManageFromDetails() => OpenDetailsOptions();

    private void HandleDetailsInput(PadButton b)
    {
        if (_shotOpen) { HandleShotInput(b); return; }
        if (!_kbOpen && !_artPickerOpen)
        {
            if (b == PadButton.Start) { CloseDetails(); OpenQuickMenu(); return; }
            if (b == PadButton.Back) { CloseDetails(); OpenMenu(); return; }
        }
        if (_detailsOptions)
        {
            if (_kbOpen) { HandleKeyboardInput(b); return; }
            if (_artPickerOpen) { HandleArtInput(b); return; }
            if (!_popupOpen) { LeaveDetailsOptions(true); return; }
            if (b is PadButton.LB or PadButton.RB && _popupBack.Count == 0)
            {
                int n = _detailsTabList.Count;
                if (n > 1) ShowDetailsTab((_detailsTab + (b == PadButton.RB ? 1 : -1) + n) % n, true);
                UpdateDetailsUi();
                return;
            }
            if (b == PadButton.X && _popupBack.Count == 0) { ClosePopup(); return; }
            if (b == PadButton.Back) { CloseDetails(); OpenMenu(); return; }
            if (b == PadButton.Start) return;
            HandlePopupInput(b);
            return;
        }
        if (_detailsGallery)
        {
            int last = _detailsShots.Count - 1;
            switch (b)
            {
                case PadButton.Left: ShowDetailsShot(Math.Max(0, _detailsShot - 1)); return;
                case PadButton.Right: ShowDetailsShot(Math.Min(last, _detailsShot + 1)); return;
                case PadButton.LB:
                case PadButton.RB:
                    if (!TabbedDetails) return;
                    _detailsGallery = false;
                    ShowDetailsShot(-1);
                    int tabs = _detailsTabList.Count;
                    if (tabs > 1) ShowDetailsTab((_detailsTab + (b == PadButton.RB ? 1 : -1) + tabs) % tabs, true);
                    UpdateDetailsUi();
                    return;
                case PadButton.A: OpenShotViewer(_detailsShot); return;
                case PadButton.Up:
                case PadButton.B:
                    _detailsGallery = false;
                    ShowDetailsShot(-1);
                    SetDetailsPage(false);
                    UpdateDetailsUi();
                    return;
                case PadButton.Back: CloseDetails(); return;
            }
            return;
        }
        if (_detailsPage2)
        {
            if (b is PadButton.Up or PadButton.B) { SetDetailsPage(false); UpdateDetailsUi(); }
            else if (b == PadButton.Back) CloseDetails();
            return;
        }
        switch (b)
        {
            case PadButton.Left: _detailsFocus = Math.Max(0, _detailsFocus - 1); break;
            case PadButton.Right: _detailsFocus = Math.Min(_detailsPlay ? 1 : 0, _detailsFocus + 1); break;
            case PadButton.Down:
                bool shots = _detailsShots.Count > 0;
                if (shots && (!TabbedDetails || _detailsTabList.ElementAtOrDefault(_detailsTab) == "shots"))
                {
                    _detailsGallery = true;
                    ShowDetailsShot(Math.Max(0, _detailsShot));
                }
                break;
            case PadButton.A:
                if (_detailsFocus == 0) AcceptDetails();
                else if (_detailsPlay) ManageFromDetails();
                return;
            case PadButton.X:
                ManageFromDetails();
                return;
            case PadButton.LB:
            case PadButton.RB:
                if (TabbedDetails)
                {
                    int n = _detailsTabList.Count;
                    if (n > 1) ShowDetailsTab((_detailsTab + (b == PadButton.RB ? 1 : -1) + n) % n, true);
                }
                else StepDetailsShot(b == PadButton.RB ? 1 : -1);
                return;
            case PadButton.B:
            case PadButton.Back:
            case PadButton.Up:
                CloseDetails();
                return;
            default: return;
        }
        UpdateDetailsUi();
    }

    private void DetailsInstall_Click(object sender, MouseButtonEventArgs e) { e.Handled = true; AcceptDetails(); }
    private void DetailsManage_Click(object sender, MouseButtonEventArgs e) { e.Handled = true; ManageFromDetails(); }
}
