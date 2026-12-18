using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using HandheldLauncher.Controls;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public enum NoticeKind { Info, Download, Achievement, Battery, Controller, ControllerOff }

public partial class MainWindow
{
    private NoticeOverlay? _overlay;
    private DispatcherTimer? _noticeWatch;
    private int _batteryWarned = 100;
    private (string Id, int Achieved)? _achWatch;
    private bool _achBusy;

    private static (string Glyph, Color Tint, UiSound Sound, double Rumble, int Ms) NoticeStyle(NoticeKind kind) => kind switch
    {
        NoticeKind.Download => ("\uE73E", Color.FromRgb(0x8B, 0xE0, 0xA4), UiSound.Done, 0.25, 120),
        NoticeKind.Achievement => ("\uE735", Color.FromRgb(0xF2, 0xD3, 0x5A), UiSound.Achievement, 0.45, 220),
        NoticeKind.Battery => ("\uE851", Color.FromRgb(0xFF, 0x7B, 0x7B), UiSound.Warning, 0.4, 300),
        NoticeKind.Controller => ("\uE7FC", Color.FromRgb(0x6F, 0xB7, 0xFF), UiSound.Connect, 0.35, 140),
        NoticeKind.ControllerOff => ("\uE7FC", Color.FromRgb(0x9A, 0xA4, 0xB2), UiSound.Disconnect, 0, 0),
        _ => ("\uE946", Color.FromRgb(0xF4, 0xA8, 0x3A), UiSound.Notice, 0, 0)
    };

    private void Notice(NoticeKind kind, string title, string? sub, GameEntry? game = null, string? action = null, Action? act = null)
    {
        var st = NoticeStyle(kind);
        SoundService.Play(st.Sound);
        if (st.Rumble > 0) Rumble(st.Rumble, st.Ms);
        if (!IsActive && _splashDone)
        {
            try
            {
                _overlay ??= new NoticeOverlay(FontFamily);
                _overlay.Push(st.Glyph, st.Tint, title, sub, null);
            }
            catch (Exception e) { Diagnostics.Write("Aviso sobre el juego: " + e.Message); }
        }
        if (game != null && act != null) NotifyGame(st.Glyph, title, sub, game, action, act, st.Tint);
        else Notify(st.Glyph, title, sub, false, game, st.Tint);
    }

    private void AfterPowerSound(Action action)
    {
        SoundService.Play(UiSound.PowerOff);
        Rumble(0.4, 180);
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Customization.ReducedMotion ? 150 : 700) };
        t.Tick += (_, _) => { t.Stop(); action(); };
        t.Start();
    }

    private void StartNoticeWatch()
    {
        if (_noticeWatch != null) return;
        _noticeWatch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        _noticeWatch.Tick += (_, _) => { CheckBattery(); _ = CheckAchievementsAsync(); };
        _noticeWatch.Start();
        HookPerfOverlay();
    }

    private void CheckBattery()
    {
        var (pct, charging, hasBattery) = SystemStatus.Battery();
        if (!hasBattery || pct is not int p) return;
        if (charging) { _batteryWarned = 100; return; }
        if (p <= 10 && _batteryWarned > 10)
        {
            _batteryWarned = 10;
            Notice(NoticeKind.Battery, L.F("Batería casi agotada · {0} %", p), L.T("Conecta el cargador"));
        }
        else if (p <= 20 && _batteryWarned > 20)
        {
            _batteryWarned = 20;
            Notice(NoticeKind.Battery, L.F("Batería baja · {0} %", p), L.T("Conecta el cargador"));
        }
    }

    private async Task CheckAchievementsAsync()
    {
        if (_achBusy) return;
        if (_runningGameId == null || !_byId.TryGetValue(_runningGameId, out var g) || g.Source != GameSource.Steam || g.SteamAppId is not { } appId)
        {
            _achWatch = null;
            return;
        }
        _achBusy = true;
        try
        {
            var ach = await Task.Run(() => SteamExtras.ReadAchievements(appId));
            if (ach is not { Total: > 0 }) return;
            if (_achWatch is { } w && w.Id == g.Id && ach.Achieved > w.Achieved)
            {
                _achCache[g.Id] = ach;
                Notice(NoticeKind.Achievement, L.T("Logro desbloqueado"), L.F("{0} · {1} de {2}", g.Title, ach.Achieved, ach.Total));
            }
            _achWatch = (g.Id, ach.Achieved);
        }
        catch { }
        finally { _achBusy = false; }
    }

    private void UpdateOverlayHints()
    {
        (string Key, string? Label)[]? hints = null;
        if (_popupOpen && !_popupInCard)
            hints = new (string, string?)[]
            {
                ("LB RB", PopupTabHint.Visibility == Visibility.Visible ? L.T("Sección") : null),
                ("A", L.T("Elegir")),
                ("◀▶", PopupSideHint.Text),
                ("B", PopupBackHint.Text)
            };
        else if (_menuOpen)
            hints = new (string, string?)[] { ("A", L.T("Elegir")), ("◀▶", L.T("Cambiar")), ("B", MenuBackHint.Text) };
        DimScreenHints(hints != null);
        if (hints == null)
        {
            OverlayHints.Visibility = Visibility.Collapsed;
            return;
        }
        FillHints(OverlayHintPanel, hints.Where(h => h.Label != null));
        OverlayHints.Visibility = Visibility.Visible;
    }

    private bool? _screenHintsHidden;

    private void DimScreenHints(bool hide)
    {
        if (_screenHintsHidden == hide) return;
        _screenHintsHidden = hide;
        foreach (var e in new UIElement[] { HintBar, GridHints, DetailsHints })
            e.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(hide ? 0 : 1, Motion.T(hide ? 90 : 180)));
    }

    private bool _homeLoading;

    private async Task LoadLibraryAsync()
    {
        _homeLoading = true;
        try
        {
            await LoadOwnedAsync(network: false);
            await RefreshAsync(quiet: true);
        }
        finally { _homeLoading = false; }
    }

    private void ShowHomeSkeleton(bool on)
    {
        if (!on)
        {
            if (HomeSkeleton.Visibility != Visibility.Visible) return;
            var fade = new System.Windows.Media.Animation.DoubleAnimation(0, Motion.T(260));
            fade.Completed += (_, _) => { HomeSkeleton.Visibility = Visibility.Collapsed; HomeSkeleton.Children.Clear(); };
            HomeSkeleton.BeginAnimation(OpacityProperty, fade);
            if (_rowIndex >= 0 && _rowIndex < _rows.Count) ActivateRow(_rowIndex, animate: false);
            return;
        }
        HomeSkeleton.Children.Clear();
        void Info(double x, double y, double w, double h, double r, double rowX = -1, double rowW = -1)
        {
            if (rowX < 0) { rowX = x; rowW = w; }
            double start = _settings.InfoAlign switch
            {
                "right" => 1824 - rowW,
                "center" => (1920 - rowW) / 2,
                _ => rowX
            };
            Add(start + x - rowX, y, w, h, r);
        }
        void Add(double x, double y, double w, double h, double r)
        {
            var s = new Skeleton(w, h, r);
            System.Windows.Controls.Canvas.SetLeft(s, x);
            System.Windows.Controls.Canvas.SetTop(s, y);
            HomeSkeleton.Children.Add(s);
        }
        Info(96, 250, 560, 84, 14);
        Info(96, 352, 320, 26, 13);
        Info(96, 404, 230, 68, 34, 96, 416);
        Info(342, 404, 170, 68, 34, 96, 416);
        double top = RowsHost.Margin.Top;
        Add(96, top + 8, 240, 30, 15);
        double x = 96;
        for (int i = 0; i < 9 && x < 1920; i++)
        {
            Add(x, top + 52, _layout.Width, _layout.Height, 16);
            x += _layout.Step;
        }
        HomeSkeleton.BeginAnimation(OpacityProperty, null);
        HomeSkeleton.Opacity = 1;
        HomeSkeleton.Visibility = Visibility.Visible;
    }

    private readonly HashSet<string> _busy = new();

    private bool IsBusy(string key) => _busy.Contains(key);

    private async void RunBusy(string key, Func<Task> work)
    {
        if (!_busy.Add(key)) return;
        RefreshMenuIfOpen();
        RefreshPopup();
        try { await work(); }
        catch (Exception e) { Diagnostics.Write($"{key}: {e.Message}"); }
        finally
        {
            _busy.Remove(key);
            RefreshMenuIfOpen();
            RefreshPopup();
        }
    }

    private MenuEntry RefreshLibraryItem() =>
        new("\uE72C", L.T("Actualizar biblioteca"), IsBusy("refresh") ? L.T("Actualizando…") : "", () => RunBusy("refresh", async () =>
        {
            await Task.WhenAll(RefreshAsync(quiet: true), LoadOwnedAsync(network: true));
            ShowToast(L.F("Biblioteca actualizada · {0} juegos", _all.Count));
        }))
        { Busy = IsBusy("refresh") };
}
