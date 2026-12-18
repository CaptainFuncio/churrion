using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HandheldLauncher.Controls;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private static readonly PopupKind[] QuickTabs = { PopupKind.Quick, PopupKind.Downloads, PopupKind.Power };

    private void FocusTop(int? index)
    {
        if (index != null && _infoFocus >= 0) SetInfoFocus(-1);
        if (index is int want && !_topIcons[want].IsVisible)
        {
            int? found = null;
            for (int d = 1; d < _topIcons.Length && found == null; d++)
            {
                if (want + d < _topIcons.Length && _topIcons[want + d].IsVisible) found = want + d;
                else if (want - d >= 0 && _topIcons[want - d].IsVisible) found = want - d;
            }
            index = found ?? _topIcons.Length - 1;
        }
        _topFocus = index;
        if (index is int i) _topLast = i;
        ActiveRow.IsActive = index == null;
        UpdateTopUi();
        UpdateMainHints();
    }

    private void UpdateTopUi()
    {
        int? lit = _topFocus;
        for (int i = 0; i < _topIcons.Length; i++)
        {
            FocusFx.Apply(_topIcons[i], i == lit);
            if (i == lit)
            {
                _topIcons[i].Background = FocusFill;
                System.Windows.Documents.TextElement.SetForeground(_topIcons[i], FocusInk);
            }
            else
            {
                _topIcons[i].ClearValue(Border.BackgroundProperty);
                _topIcons[i].ClearValue(System.Windows.Documents.TextElement.ForegroundProperty);
            }
        }
        ShowStatusPeek(_topFocus is int f && _topIcons[f] == TopStatus);
    }

    private void MoveTop(int dir)
    {
        if (_topFocus is not int i) return;
        int j = i + dir;
        while (j >= 0 && j < _topIcons.Length && !_topIcons[j].IsVisible) j += dir;
        if (j >= 0 && j < _topIcons.Length && j != i) FocusTop(j);
    }

    private void ActivateTop(int i)
    {
        var target = _topIcons[i];
        if (target == NavHome)
        {
            if (_gridOpen) { CloseStoreGrid(); FocusTop(i); }
            else { FocusTop(null); GoHome(); }
        }
        else if (target == NavInstall)
        {
            if (_gridOpen && !_gridSearchMode)
            {
                FocusTop(null);
                _gridZone = 3;
                UpdateGridFocus(false);
            }
            else
            {
                OpenStoreGrid();
                FocusTop(i);
                UpdateGridFocus(false);
            }
        }
        else if (target == NavSearch)
        {
            FocusTop(null);
            if (_gridOpen && _gridSearchMode) OpenGridSearch();
            else OpenSearch();
        }
        else if (target == TopDownloads) OpenQuickMenu(PopupKind.Downloads);
        else if (target == TopStatus) { FocusTop(null); OpenQuickMenu(); }
        else if (target == TopProfile) OpenProfile();
        else if (target == TopPower) { FocusTop(null); OpenPopup(PopupKind.Power, centered: true); }
    }

    private void OpenQuickMenu(PopupKind tab = PopupKind.Quick)
    {
        if (_popupOpen && _popupDocked)
        {
            SwitchQuickTab(tab);
            return;
        }
        OpenPopup(tab, docked: true);
    }

    private void SwitchQuickTab(PopupKind tab)
    {
        if (_popupRoot == tab && _popupBack.Count == 0) return;
        _popupBack.Clear();
        _popupRoot = tab;
        ShowPopupPage(tab, 0);
        PopupList.BeginAnimation(OpacityProperty, new DoubleAnimation(0.25, 1, Motion.T(Customization.ReducedMotion ? 1 : 200)));
        StartQuickScans(tab);
        SoundService.Play(UiSound.Move);
    }

    private void StepQuickTab(int dir)
    {
        int i = Math.Max(0, Array.IndexOf(QuickTabs, _popupRoot));
        SoundService.Play(UiSound.Tab);
        SwitchQuickTab(QuickTabs[(i + dir + QuickTabs.Length) % QuickTabs.Length]);
    }

    private void StartQuickScans(PopupKind kind)
    {
        switch (kind)
        {
            case PopupKind.Wifi: _ = ScanWifiAsync(); break;
            case PopupKind.Bluetooth: _ = ScanBtAsync(); break;
            case PopupKind.Display: _ = LoadBrightnessAsync(); break;
            case PopupKind.Quick: _ = LoadBrightnessAsync(); break;
        }
    }

    private int _tileFocus;

    private bool _airplaneBt;

    private MenuEntry? TileRow(List<(string Icon, string Label, string State, bool On, Action Toggle)> tiles, IReadOnlyList<string?>? big = null)
    {
        if (tiles.Count == 0) return null;
        _tileFocus = Math.Clamp(_tileFocus, 0, tiles.Count - 1);
        var list = tiles.Select((t, i) => new QuickTile(t.Icon, t.Label, t.State, t.On, i == _tileFocus, t.Toggle, big?.ElementAtOrDefault(i))).ToList();
        return new("", "", "", () => list[Math.Min(_tileFocus, list.Count - 1)].Toggle())
        {
            Tiles = list,
            TileColumns = _popupInCard ? Math.Max(4, list.Count) : _popupDocked && list.Count > 3 ? 2 : list.Count,
            Adjust = d =>
            {
                int next = Math.Clamp(_tileFocus + d, 0, list.Count - 1);
                if (next == _tileFocus) return;
                _tileFocus = next;
                RefreshPopup();
            }
        };
    }

    private void BuildQuickItems(List<MenuEntry> items)
    {
        var tiles = new List<(string Icon, string Label, string State, bool On, Action Toggle)>();
        if (_radios.HasWifi)
            tiles.Add(("\uE701", "Wi‑Fi", !_radios.WifiOn ? L.T("Desactivado") : _wifiConnected ?? RadioService.WifiName() ?? L.T("Sin conexión"), _radios.WifiOn, () => _ = ToggleWifiAsync()));
        if (_radios.HasBluetooth)
            tiles.Add(("\uE702", "Bluetooth", _radios.BluetoothOn ? L.T("Activado") : L.T("Desactivado"), _radios.BluetoothOn, () => _ = ToggleBluetoothAsync()));
        if (_radios.HasWifi || _radios.HasBluetooth)
        {
            bool air = AirplaneOn;
            tiles.Add(("\uE709", L.T("Modo avión"), air ? L.T("Activado") : L.T("Desactivado"), air, () => _ = ToggleAirplaneAsync()));
        }
        if (_audio.GetVolume() != null)
        {
            bool muted = _audio.GetMute();
            tiles.Add(("\uE74F", L.T("Silencio"), muted ? L.T("Activado") : L.T("Desactivado"), muted, () => ToggleMute()));
        }
        if (DiscordUpdater() != null)
            tiles.Add(("\uE8BD", "Discord", L.T("Abrir"), false, OpenDiscord));
        if (TileRow(tiles) is { } row) items.Add(row);
        if (_radios.HasWifi && _radios.WifiOn)
            items.Add(new("\uE701", L.T("Redes Wi‑Fi"), _wifiConnected ?? RadioService.WifiName() ?? L.T("Sin conexión"), () => PushPopup(PopupKind.Wifi)) { IsLink = true });
        if (_radios.HasBluetooth && _radios.BluetoothOn)
            items.Add(new("\uE702", L.T("Dispositivos Bluetooth"), "", () => PushPopup(PopupKind.Bluetooth)) { IsLink = true });
        BuildDisplayItems(items);
        BuildVolumeItems(items, mute: false);
        items.Add(OverlayQuickItem());
        if (Perf.Backend.SupportsChargeLimit)
            items.Add(new("\uE83F", L.T("Limitar carga al 80 %"), YesNo(_settings.ChargeLimit80), ToggleCharge));
    }

    private static string? DiscordUpdater()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var name in new[] { "Discord", "DiscordPTB", "DiscordCanary" })
        {
            var path = System.IO.Path.Combine(local, name, "Update.exe");
            if (System.IO.File.Exists(path)) return path;
        }
        return null;
    }

    private void OpenDiscord()
    {
        ClosePopup();
        try
        {
            var window = System.Diagnostics.Process.GetProcesses()
                .Where(p => p.ProcessName.StartsWith("Discord", StringComparison.OrdinalIgnoreCase))
                .Select(p => { try { return p.MainWindowHandle; } catch { return IntPtr.Zero; } })
                .FirstOrDefault(h => h != IntPtr.Zero);
            if (window != IntPtr.Zero)
            {
                WindowList.Activate(window);
                return;
            }
            if (DiscordUpdater() is not { } updater) return;
            var app = System.IO.Path.GetFileName(System.IO.Path.GetDirectoryName(updater)) + ".exe";
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(updater, $"--processStart {app}") { UseShellExecute = false });
            ShowToast(L.T("Abriendo Discord…"));
        }
        catch
        {
            ShowError(L.T("No se pudo abrir Discord"));
        }
    }

    private bool AirplaneOn =>
        (!_radios.HasWifi || !_radios.WifiOn) && (!_radios.HasBluetooth || !_radios.BluetoothOn);

    private async Task ToggleAirplaneAsync()
    {
        bool ok = true;
        if (AirplaneOn)
        {
            if (_radios.HasWifi) ok &= await _radios.SetWifiAsync(true);
            if (_radios.HasBluetooth && _airplaneBt) ok &= await _radios.SetBluetoothAsync(true);
        }
        else
        {
            _airplaneBt = _radios.BluetoothOn;
            if (_radios.HasWifi && _radios.WifiOn) ok &= await _radios.SetWifiAsync(false);
            if (_radios.HasBluetooth && _radios.BluetoothOn) ok &= await _radios.SetBluetoothAsync(false);
        }
        if (!ok) ShowError(L.T("No se pudo cambiar el modo avión"));
        UpdateConnectivityUi();
        if (_radios.WifiOn) _ = ScanWifiAsync();
    }

    private void BuildQuickTabs()
    {
        PopupTabs.Children.Clear();
        PopupTabs.ColumnDefinitions.Clear();
        for (int i = 0; i < QuickTabs.Length; i++)
        {
            var kind = QuickTabs[i];
            bool active = kind == _popupRoot;
            PopupTabs.ColumnDefinitions.Add(new ColumnDefinition());
            var label = new TextBlock
            {
                Text = kind switch { PopupKind.Downloads => L.T("Descargas"), PopupKind.Power => L.T("Energía"), _ => L.T("Ajustes") },
                FontSize = TypeScale.Caption,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = active ? 1 : 0.7
            };
            var tab = new Border
            {
                Height = 46,
                Margin = new Thickness(i == 0 ? 0 : 5, 0, i == QuickTabs.Length - 1 ? 0 : 5, 0),
                Child = label,
                Cursor = Cursors.Hand,
                Tag = kind
            };
            tab.SetResourceReference(Border.CornerRadiusProperty, "ItemRadius");
            FocusFx.Apply(tab, active, "quicktabs", kind);
            if (active)
            {
                tab.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
                label.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
            }
            else tab.Background = ThemeService.Ink(0x14);
            tab.MouseLeftButtonUp += (s, e) => { if (s is Border { Tag: PopupKind k }) { e.Handled = true; SwitchQuickTab(k); } };
            Grid.SetColumn(tab, i);
            PopupTabs.Children.Add(tab);
        }
    }

    private void OpenSearch()
    {
        OpenStoreGrid(search: true);
        _gridQuery = "";
        RefreshGrid(0);
        OpenGridSearch();
    }

    private void HandleTopInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.Left: MoveTop(-1); break;
            case PadButton.Right: MoveTop(+1); break;
            case PadButton.A: if (_topFocus is int i) ActivateTop(i); break;
            case PadButton.Down:
                if (_toasts.Count > 0) FocusToasts(0);
                else FocusTop(null);
                break;
            case PadButton.RB: FocusTop(null); OpenStoreGrid(); break;
            case PadButton.LB: FocusTop(null); GoHome(); break;
            case PadButton.Start: FocusTop(null); OpenQuickMenu(); break;
            case PadButton.B: GoHome(); break;
            case PadButton.Back: OpenMenu(); break;
            case PadButton.Y: OpenSearch(); break;
        }
    }

    private bool _popupCentered;
    private bool _popupDocked;
    private bool _popupInCard;

    private void OpenPopup(PopupKind kind, GameEntry? game = null, bool centered = false, bool docked = false)
    {
        if (_menuOpen) CloseMenu();
        bool wasOpen = _popupOpen;
        _popupCentered = centered || !docked;
        _popupDocked = docked;
        _popupOpen = true;
        Dispatcher.BeginInvoke(UpdateOverlayHints);
        _popupRoot = kind;
        _popupGame = game;
        _popupBack.Clear();
        _tileFocus = 0;
        if (kind == PopupKind.Game && !wasOpen) _expandPerf = false;
        if (kind == PopupKind.Game && game != null) _ = LoadPopupBannerAsync(game);
        if (kind == PopupKind.Profile) LoadProfileBanner();

        ShowPopupPage(kind, 0);
        PopupLayer.Visibility = Visibility.Visible;
        PlacePopup();
        UpdatePopupBackdrop();
        PopupLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(wasOpen ? 0.6 : 0, 1, Motion.T(Customization.ReducedMotion ? 1 : 160)));
        PopupShift.BeginAnimation(TranslateTransform.YProperty, null);
        PopupShift.BeginAnimation(TranslateTransform.XProperty, null);
        PopupScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        PopupScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        if (_popupDocked)
        {
            PopupScale.ScaleX = PopupScale.ScaleY = 1;
            PopupShift.Y = 0;
            PopupShift.BeginAnimation(TranslateTransform.XProperty, Anim(0, 280));
            if (!wasOpen) PopupShift.X = 520;
        }
        else if (_popupInCard)
        {
            PopupShift.X = 0;
            PopupShift.Y = 0;
            PopupScale.ScaleX = PopupScale.ScaleY = 1;
            if (!Customization.ReducedMotion)
                PopupShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(24, 0, Motion.Normal) { EasingFunction = Motion.Out });
        }
        else
        {
            PopupShift.X = 0;
            PopupShift.Y = 0;
            var pop = Anim(1, 220);
            PopupScale.ScaleX = PopupScale.ScaleY = 0.94;
            PopupScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
            PopupScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        }
        UpdateTopUi();
        if (!wasOpen) SoundService.Play(UiSound.Open);
        StartQuickScans(kind);
    }

    private bool _popupBackdropHooked;

    private void UpdatePopupBackdrop(bool layout = true)
    {
        if (!_popupBackdropHooked)
        {
            _popupBackdropHooked = true;
            PopupPanel.SizeChanged += (_, _) => { if (_popupOpen) UpdatePopupBackdrop(layout: false); };
        }
        bool show = _settings.BlurMenus && !_popupInCard;
        BackdropPopup.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        PopupAmbient.Source = _ambientShown;
        PopupSoft.Source = _softShown;
        if (layout) PopupLayer.UpdateLayout();
        ClipBackdrop(BackdropPopup, PopupPanel, PopupScale, PopupShift);
    }

    private static void ClipBackdrop(Grid backdrop, Controls.GlassPanel panel, ScaleTransform? scale, TranslateTransform? shift)
    {
        if (VisualTreeHelper.GetParent(panel) is not Visual parent || panel.ActualWidth < 1) return;
        var off = VisualTreeHelper.GetOffset(panel);
        Rect r;
        var box = panel.LayoutTransform.TransformBounds(new Rect(panel.RenderSize));
        box.Offset(off.X - box.X, off.Y - box.Y);
        try { r = parent.TransformToVisual(backdrop).TransformBounds(box); }
        catch (InvalidOperationException) { return; }
        double k = r.Width / panel.ActualWidth;
        if (k <= 0) return;
        var rad = panel.CornerRadius.TopLeft * k;
        var transform = new TransformGroup();
        if (scale != null)
        {
            var zoom = new ScaleTransform { CenterX = r.X + r.Width / 2, CenterY = r.Y + r.Height / 2 };
            BindingOperations.SetBinding(zoom, ScaleTransform.ScaleXProperty, new Binding(nameof(ScaleTransform.ScaleX)) { Source = scale });
            BindingOperations.SetBinding(zoom, ScaleTransform.ScaleYProperty, new Binding(nameof(ScaleTransform.ScaleY)) { Source = scale });
            transform.Children.Add(zoom);
        }
        if (shift != null)
        {
            var move = new TranslateTransform();
            BindingOperations.SetBinding(move, TranslateTransform.XProperty, new Binding(nameof(TranslateTransform.X)) { Source = shift });
            BindingOperations.SetBinding(move, TranslateTransform.YProperty, new Binding(nameof(TranslateTransform.Y)) { Source = shift });
            transform.Children.Add(new ScaleTransform(1 / k, 1 / k));
            transform.Children.Add(move);
            transform.Children.Add(new ScaleTransform(k, k));
        }
        backdrop.Clip = new RectangleGeometry(r, rad, rad) { Transform = transform };
    }

    private void PlacePopup()
    {
        PopupHints.Visibility = Visibility.Collapsed;
        PopupPanel.Chromeless = _popupInCard;
        if (_popupInCard)
        {
            PopupDim.Background = Brushes.Transparent;
            PopupPanel.Background = Brushes.Transparent;
            PopupPanel.BorderThickness = new Thickness(0);
            PopupPanel.CornerRadius = new CornerRadius(0);
            PopupPanel.Padding = new Thickness(0);
            PopupPanel.Width = 470;
            PopupPanel.Height = 630;
            PopupPanel.MaxHeight = 630;
            PopupPanel.HorizontalAlignment = HorizontalAlignment.Left;
            PopupPanel.VerticalAlignment = VerticalAlignment.Top;
            PopupPanel.Margin = new Thickness(248, 328, 0, 0);
            PopupList.Padding = new Thickness(0, 8, 0, 8);
            PopupList.Resources["ConsoleItemMargin"] = new Thickness(32, 3, 32, 3);
            PopupList.Resources["ConsoleTileMargin"] = new Thickness(40, 8, 40, 8);
            if (TryFindResource("CardTileBrush") is Brush tileFill) PopupList.Resources["TileFill"] = tileFill;
            return;
        }
        PopupList.Resources.Remove("ConsoleItemMargin");
        PopupList.Resources.Remove("ConsoleTileMargin");
        PopupList.Resources.Remove("TileFill");
        PopupList.Padding = new Thickness(0, 6, 0, 6);
        PopupDim.Background = new SolidColorBrush(Color.FromArgb(0xA6, 0, 0, 0));
        PopupPanel.SetResourceReference(GlassPanel.BackgroundProperty, "PanelBrush");
        PopupPanel.BorderThickness = new Thickness(1);
        PopupPanel.Height = double.NaN;
        if (_popupDocked)
        {
            PopupPanel.Width = 560;
            PopupPanel.HorizontalAlignment = HorizontalAlignment.Right;
            PopupPanel.VerticalAlignment = VerticalAlignment.Stretch;
            PopupPanel.Margin = new Thickness(0, 16, 16, 104);
            PopupPanel.MaxHeight = double.PositiveInfinity;
            var r = (Application.Current.TryFindResource("PanelRadius") as CornerRadius?)?.TopLeft ?? 24;
            PopupPanel.CornerRadius = new CornerRadius(r);
            PopupPanel.Padding = new Thickness(16, 40, 16, 24);
        }
        else
        {
            PopupPanel.SetResourceReference(GlassPanel.CornerRadiusProperty, "PanelRadius");
            PopupPanel.Padding = new Thickness(16, 24, 16, 16);
            PopupPanel.Width = _popupRoot switch { PopupKind.Power => 560, PopupKind.Setup => 720, PopupKind.Game => 940, PopupKind.Profile => 780, _ => 640 };
            PopupPanel.HorizontalAlignment = HorizontalAlignment.Center;
            PopupPanel.VerticalAlignment = VerticalAlignment.Center;
            PopupPanel.Margin = new Thickness(0);
            PopupPanel.MaxHeight = 960;
        }
    }

    private void ClosePopup()
    {
        if (!_popupOpen) return;
        _popupOpen = false;
        _popupBack.Clear();
        OptionDetail.Visibility = Visibility.Collapsed;
        UpdateOverlayHints();
        if (_perfHooked) Dispatcher.BeginInvoke(UpdatePerfOverlay);
        var fade = new DoubleAnimation(0, Motion.T(Customization.ReducedMotion ? 1 : _popupDocked ? 220 : 130));
        fade.Completed += (_, _) => { if (!_popupOpen) PopupLayer.Visibility = Visibility.Collapsed; };
        PopupLayer.BeginAnimation(OpacityProperty, fade);
        if (_popupDocked) PopupShift.BeginAnimation(TranslateTransform.XProperty, Anim(520, 220, EasingMode.EaseIn));
        UpdateTopUi();
        UpdateMainHints();
        if (_popupInCard)
        {
            _popupInCard = false;
            if (_detailsOptions && _detailsOpen) LeaveDetailsOptions(true);
        }
    }

    private void ShowPopupPage(PopupKind kind, int select, string? label = null)
    {
        _popup = kind;
        var items = new List<MenuEntry>();
        string title, sub = "";
        var game = _popupGame;

        switch (kind)
        {
            case PopupKind.Wifi:
                title = "Wi‑Fi";
                sub = _radios.WifiOn && _wifiNets is { Count: 0 } && _wifi.Error != null
                    ? L.T("Windows bloquea la lista de redes: activa Ubicación para apps de escritorio")
                    : WifiStatus();
                BuildWifiItems(items);
                break;
            case PopupKind.Bluetooth:
                title = "Bluetooth";
                sub = !_radios.HasBluetooth ? L.T("No disponible") : _radios.BluetoothOn ? L.T("Activado") : L.T("Desactivado");
                BuildBtItems(items);
                break;
            case PopupKind.Volume:
                title = L.T("Volumen");
                BuildVolumeItems(items);
                break;
            case PopupKind.Display:
                title = L.T("Pantalla");
                BuildDisplayItems(items);
                break;
            case PopupKind.Perf:
                title = L.T("Batería");
                sub = DeviceService.Current.Name;
                BuildPerfItems(items);
                break;
            case PopupKind.Power:
                title = L.T("Energía");
                BuildPowerItems(items);
                break;
            case PopupKind.Setup:
                BuildSetupItems(items, out title, out sub);
                break;
            case PopupKind.Quick:
                title = L.T("Ajustes");
                BuildQuickItems(items);
                break;
            case PopupKind.Downloads:
                title = L.T("Descargas");
                sub = DownloadsSummary();
                BuildDownloadItems(items);
                break;
            case PopupKind.DownloadItem when game != null:
                title = game.Title;
                sub = L.T("Descargando");
                BuildDownloadActions(items, game, includeView: true);
                break;
            case PopupKind.Overlay:
                title = L.T("Indicador de rendimiento");
                BuildOverlayItems(items);
                break;
            case PopupKind.Profile:
                title = UserProfile.Name;
                sub = ProfileSummary();
                BuildProfileItems(items);
                break;
            case PopupKind.Game when game != null:
                title = game.Title;
                sub = $"{SourceName(game.Source)}  ·  {(game.IsInstalled ? L.T("Instalado") : game.DownloadProgress != null ? L.T("Descargando") : L.T("No instalado"))}" +
                      (game.PlayMinutes >= 1 ? $"  ·  {L.F("{0} jugadas", FormatPlaytime(game.PlayMinutes))}" : "");
                BuildGameItems(items, game);
                break;
            case PopupKind.Lossless when game != null:
                title = "Lossless Scaling";
                sub = LsDescription(_profiles.Get(game.Id));
                BuildLosslessItems(items, game);
                break;
            case PopupKind.LosslessFine when game != null:
                title = L.T("Ajuste fino");
                sub = $"Lossless Scaling  ·  {game.Title}";
                BuildLosslessFineItems(items, game);
                break;
            default:
                title = "";
                break;
        }

        PopupTitle.Text = title;
        PopupSub.Text = sub;
        PopupSub.Visibility = sub.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        bool gamePopup = _popupRoot == PopupKind.Game;
        bool banner = (gamePopup && kind == PopupKind.Game) || kind == PopupKind.Profile;
        PopupBanner.Visibility = banner ? Visibility.Visible : Visibility.Collapsed;
        PopupBannerAvatar.Visibility = kind == PopupKind.Profile && UserProfile.Avatar != null ? Visibility.Visible : Visibility.Collapsed;
        PopupBannerCover.Visibility = gamePopup && kind == PopupKind.Game ? Visibility.Visible : Visibility.Collapsed;
        PopupBannerCover.Background = gamePopup && game?.Cover != null ? new ImageBrush(game.Cover) { Stretch = Stretch.UniformToFill } : null;
        PopupBanner.Height = gamePopup && kind == PopupKind.Game ? 250 : 270;
        PopupHeader.Visibility = banner ? Visibility.Collapsed : Visibility.Visible;
        if (_popupInCard && kind == PopupKind.Game)
        {
            PopupBanner.Visibility = Visibility.Collapsed;
            PopupHeader.Visibility = Visibility.Collapsed;
        }
        if (banner)
        {
            PopupBannerTitle.Text = title;
            PopupBannerSub.Text = sub;
        }
        PopupCover.Visibility = gamePopup ? Visibility.Visible : Visibility.Collapsed;
        PopupCoverBrush.ImageSource = gamePopup ? game?.Cover : null;
        PopupIconTile.Visibility = gamePopup ? Visibility.Collapsed : Visibility.Visible;
        PopupIcon.Text = kind switch
        {
            PopupKind.Wifi => "\uE701",
            PopupKind.Bluetooth => "\uE702",
            PopupKind.Volume => "\uE995",
            PopupKind.Display => "\uE7F4",
            PopupKind.Perf => "\uE945",
            PopupKind.Power => "\uE7E8",
            PopupKind.Lossless or PopupKind.LosslessFine => "\uE740",
            PopupKind.Downloads or PopupKind.DownloadItem => "\uE896",
            PopupKind.Setup => "\uE713",
            PopupKind.Overlay => "\uE9D9",
            _ => "\uE7FC"
        };
        bool quickRoot = _popupDocked && _popupBack.Count == 0;
        if (quickRoot)
        {
            var (pct, charging, hasBattery) = SystemStatus.Battery();
            var clock = DateTime.Now.ToString(Customization.ClockPattern(_settings.ClockFormat));
            PopupTitle.Text = L.T("Centro de control");
            string? left = charging ? null : SystemStatus.FormatTimeLeft(SystemStatus.BatteryTimeLeft());
            PopupSub.Text = hasBattery && pct is int bp
                ? $"{bp} %{(charging ? "  ·  " + L.T("cargando") : left != null ? "  ·  " + L.F("quedan {0}", left) : "")}  ·  {clock}"
                : clock;
            PopupSub.Visibility = Visibility.Visible;
        }
        PopupTabs.Visibility = quickRoot ? Visibility.Visible : Visibility.Collapsed;
        PopupTabHint.Visibility = quickRoot ? Visibility.Visible : Visibility.Collapsed;
        if (quickRoot) BuildQuickTabs();
        if (quickRoot) PopupIcon.Text = "\uE713";
        PopupBackHint.Text = _popupBack.Count > 0 || kind == PopupKind.Setup ? L.T("Atrás") : L.T("Cerrar");
        PopupSideHint.Text = gamePopup ? L.T("Cambiar") : kind == PopupKind.Volume ? L.T("Volumen") : L.T("Cambiar");
        SetListItems(PopupList, $"{kind}:{game?.Id}", items);
        var at = label == null ? select : Math.Max(0, items.FindIndex(e => e.Label == label));
        SelectListIndex(PopupList, at);
        UpdateOptionDetail();
        UpdateOverlayHints();
        if (_perfHooked) UpdatePerfOverlay();
    }

    private CancellationTokenSource? _bannerCts;

    private async Task LoadPopupBannerAsync(GameEntry g)
    {
        _bannerCts?.Cancel();
        var cts = _bannerCts = new CancellationTokenSource();
        PopupBannerArt.Background = g.Cover != null ? new ImageBrush(g.Cover) { Stretch = Stretch.UniformToFill } : null;
        PopupBannerLogo.Source = null;
        PopupBannerLogo.Visibility = Visibility.Collapsed;
        PopupBannerTitle.Visibility = Visibility.Visible;
        try
        {
            var hero = await _art.GetAsync(g, ArtKind.Hero, cts.Token);
            if (cts.IsCancellationRequested) return;
            if (hero != null)
            {
                PopupBannerArt.Background = new ImageBrush(hero) { Stretch = Stretch.UniformToFill };
                PopupBannerArt.BeginAnimation(OpacityProperty, new DoubleAnimation(0.4, 1, Motion.T(260)));
            }
            var logo = await _art.GetAsync(g, ArtKind.Logo, cts.Token);
            if (cts.IsCancellationRequested || logo == null) return;
            PopupBannerLogo.Source = logo;
            PopupBannerLogo.Visibility = Visibility.Visible;
            PopupBannerTitle.Visibility = Visibility.Collapsed;
        }
        catch (OperationCanceledException) { }
    }

    private void PopupBanner_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        double w = e.NewSize.Width, h = e.NewSize.Height;
        var r = Math.Min((Application.Current.TryFindResource("PanelRadius") as CornerRadius?)?.TopLeft ?? 24, h / 2);
        var shape = new StreamGeometry();
        using (var c = shape.Open())
        {
            c.BeginFigure(new Point(0, h), true, true);
            c.LineTo(new Point(0, r), false, false);
            c.ArcTo(new Point(r, 0), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new Point(w - r, 0), false, false);
            c.ArcTo(new Point(w, r), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            c.LineTo(new Point(w, h), false, false);
        }
        shape.Freeze();
        PopupBanner.Clip = shape;
    }

    private void RefreshPopup()
    {
        if (_popupOpen) ShowPopupPage(_popup, Math.Max(0, PopupList.SelectedIndex));
    }

    private void RefreshPopupIf(PopupKind kind)
    {
        if (!_popupOpen) return;
        if (_popup == kind) RefreshPopup();
        else if (_popup == PopupKind.Quick && kind is PopupKind.Wifi or PopupKind.Bluetooth or PopupKind.Volume or PopupKind.Display or PopupKind.Perf)
            RefreshPopup();
    }

    private string KindTitle(PopupKind kind) => kind switch
    {
        PopupKind.Wifi => "Wi‑Fi",
        PopupKind.Bluetooth => "Bluetooth",
        PopupKind.DownloadItem => _popupGame?.Title ?? L.T("Descargas"),
        PopupKind.Downloads => L.T("Descargas"),
        PopupKind.Power => L.T("Energía"),
        PopupKind.Lossless => "Lossless Scaling",
        PopupKind.LosslessFine => L.T("Ajuste fino"),
        _ => L.T("Ajustes")
    };

    private void PushPopup(PopupKind kind, int select = 0)
    {
        _popupBack.Push((_popup, Math.Max(0, PopupList.SelectedIndex)));
        ShowPopupPage(kind, select);
        StartQuickScans(kind);
    }

    private void PopupBack()
    {
        if (SetupOpen) { SetupBack(); return; }
        if (_popupBack.Count == 0)
        {
            ClosePopup();
            return;
        }
        var (kind, index) = _popupBack.Pop();
        _tileFocus = 0;
        ShowPopupPage(kind, index);
    }

    private void HandlePopupInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.Up:
            case PadButton.Down:
                int dy = b == PadButton.Up ? -1 : 1;
                if (PopupList.SelectedItem is MenuEntry { Tiles: { Count: > 0 } tl } tileRow && tileRow.TileColumns < tl.Count)
                {
                    int target = _tileFocus + dy * tileRow.TileColumns;
                    if (target >= 0 && target < tl.Count)
                    {
                        _tileFocus = target;
                        RefreshPopup();
                        break;
                    }
                    if (dy > 0 && _tileFocus / tileRow.TileColumns < (tl.Count - 1) / tileRow.TileColumns)
                    {
                        _tileFocus = tl.Count - 1;
                        RefreshPopup();
                        break;
                    }
                }
                MoveList(PopupList, dy);
                break;
            case PadButton.LB:
                if (_popupDocked && _popupBack.Count == 0) StepQuickTab(-1);
                else MoveList(PopupList, -5);
                break;
            case PadButton.RB:
                if (_popupDocked && _popupBack.Count == 0) StepQuickTab(+1);
                else MoveList(PopupList, +5);
                break;
            case PadButton.Left:
            case PadButton.Right:
                int d = b == PadButton.Left ? -1 : 1;
                if (PopupList.SelectedItem is MenuEntry { Adjust: { } adjust }) adjust(d);
                break;
            case PadButton.A: (PopupList.SelectedItem as MenuEntry)?.Execute(); break;
            case PadButton.B: PopupBack(); break;
            case PadButton.X:
                if (_popup == PopupKind.Volume && PopupList.SelectedItem is MenuEntry { Adjust: not null } vol) vol.Execute();
                else if (_popupRoot == PopupKind.Game) ClosePopup();
                break;
            case PadButton.Start:
                if (SetupOpen) break;
                if (_popupRoot == PopupKind.Quick) ClosePopup();
                else { ClosePopup(); OpenQuickMenu(); }
                break;
            case PadButton.Back: if (!SetupOpen) { ClosePopup(); OpenMenu(); } break;
        }
    }
}
