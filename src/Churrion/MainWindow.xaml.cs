using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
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

public partial class MainWindow : Window
{
    public const string AppName = "Churrion";

    private enum MenuPage { Home, View, Platforms, Platform, AddGame, Customize, TopIcons, Settings, Themes, SettingsSearch, CustomProfile, Apps, PickApp, Updates, CatLibrary, CatHome, CatLook, CatSystem, CatHelp, CatSearch }
    private enum KbMode { Search, Text, GridSearch }
    private enum PopupKind { Wifi, Bluetooth, Volume, Display, Perf, Power, Game, Lossless, LosslessFine, Downloads, DownloadItem, Setup, Quick, Profile, Overlay }

    private sealed class RowInfo
    {
        public RowInfo(GameRow row, bool installables) { Row = row; Installables = installables; }
        public GameRow Row { get; }
        public bool Installables { get; }
        public string Title => Installables ? L.T("Por instalar") : L.T("Inicio");
    }

    private static readonly GameSource[] InstallSources = { GameSource.Steam, GameSource.Epic, GameSource.GOG, GameSource.Xbox };

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);

    private const double MenuHiddenX = -1340;
    private const double RowOffset = 150;

    private static Brush LightText => ThemeService.Ink(0xF2);
    private static Brush KeyBrush => ThemeService.Ink(0x1F);
    private static Brush ToggleOffBrush => ThemeService.Ink(0x33);
    private Brush FocusFill => (Brush)FindResource("FocusBrush");
    private Brush FocusInk => (Brush)FindResource("FocusTextBrush");
    private static readonly Brush WarnBrush = Frozen(Color.FromRgb(0xFF, 0x7A, 0x6E));

    private static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    private readonly LibraryService _library = new();
    private readonly GamepadService _pad = new();
    private readonly ArtService _art;
    private readonly AppSettings _settings = SettingsService.Load();
    private CardLayout _layout = CardLayout.All[0];
    private readonly ProfileService _profiles = new();
    private readonly AudioService _audio = new();
    private readonly RadioService _radios = new();
    private readonly WifiService _wifi = new();
    private readonly BluetoothService _bt = new();
    private readonly BrightnessService _brightnessService = new();
    private readonly ForegroundTracker _tracker = new();
    private readonly SemaphoreSlim _coverGate = new(3);
    private readonly DispatcherTimer _rescanTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly DispatcherTimer _progressTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly List<StoreEntry> _stores = StoreService.Create();

    private readonly Dictionary<string, GameEntry> _byId = new();
    private List<GameEntry> _all = new();
    private List<GameEntry> _ownedSteam = new(), _ownedEpic = new(), _ownedGog = new(), _ownedXbox = new();
    private readonly List<RowInfo> _rows = new();
    private readonly List<(GameSource Source, int Count)> _groups = new();
    private readonly Dictionary<GameSource, List<GameEntry>> _installParts = new();
    private GameSource? _installTab;
    private bool _tabsFocused;
    private int _rowIndex;
    private bool _refreshing, _refreshAgain, _splashDone;
    private string? _pendingInstallId, _pendingUninstallId;

    private bool _menuOpen, _popupOpen, _kbOpen, _artPickerOpen;
    private MenuPage _page;
    private PopupKind _popup, _popupRoot;
    private GameEntry? _popupGame;
    private readonly Stack<(PopupKind Kind, int Index)> _popupBack = new();
    private Border[] _topIcons = null!;
    private int? _topFocus;
    private int _topLast;
    private bool _expandPerf;
    private List<WifiNetwork>? _wifiNets;
    private string? _wifiConnected;
    private bool _wifiScanning, _btScanning;
    private List<BtDevice>? _btPaired, _btFound;
    private UpdateInfo? _update;
    private StoreEntry? _platform;
    private string? _browsePath;
    private List<SgdbGame> _sgdbResults = new();

    private GameEntry? _artGame;
    private int _artIndex;
    private CancellationTokenSource? _artPickCts;
    private bool _storesDetecting;
    private string _query = "";
    private int? _brightness;
    private string _hintKey = "";

    private bool _profileApplied, _awaitingGamePid, _lsPending;
    private int _profileGamePid;
    private int? _restoreHz;

    private CancellationTokenSource? _artCts;
    private string? _shownId;
    private ImageSource? _heroShown;
    private bool _heroForce;
    private bool _frontIsA = true;
    private int _heroVersion;
    private readonly Dictionary<string, (ImageSource Ambient, ImageSource Soft)> _blurCache = new();
    private readonly Queue<string> _blurOrder = new();
    private ImageSource? _ambientShown, _softShown;

    private bool _glassPending;
    private readonly TranslateTransform _menuClipShift = new();
    private double _menuScale = 1;

    private readonly List<List<(Border Key, string Value)>> _keys = new();
    private int _keyRow, _keyCol;
    private KbMode _kbMode;
    private Action<string>? _kbDone;
    private string _kbText = "";
    private bool _kbMask, _kbReveal, _kbShift, _kbSymbols;

    private RowInfo ActiveRowInfo => _rows[Math.Clamp(_rowIndex, 0, _rows.Count - 1)];
    private GameRow ActiveRow => ActiveRowInfo.Row;
    private GameEntry? Selected => ActiveRow.Selected is { IsMoreCard: false } g ? g : null;

    public MainWindow()
    {
        _art = new ArtService(_settings);
        InitializeComponent();
        ApplyArtInk();
        ThemeService.Changed += ApplyArtInk;
        L.Apply(this);
        InitBars();
        Application.Current.MainWindow = this;
        Application.Current.ShutdownMode = ShutdownMode.OnMainWindowClose;

        Title = AppName;
        ContentRendered += (_, _) => StartSplash();

        _art.Sgdb.GameIdOverride = id => _profiles.Find(id)?.SgdbGameId;

        _layout = EffectiveLayout();
        AddRow(false);
        AddRow(true);
        ApplyCardLayout(refresh: false);
        _topIcons = new[] { NavHome, NavInstall, NavApps, NavSearch, TopDownloads, TopStatus, TopProfile, TopPower };
        ProfileInitial.Text = Environment.UserName.Length > 0 ? Environment.UserName[..1].ToUpperInvariant() : "?";
        _ = LoadProfileAsync();
        foreach (var slot in new[] { SlotA, SlotB })
            if (slot.Children[1] is Image heroImage)
            {
                heroImage.RenderTransformOrigin = new Point(0.5, 0.4);
                heroImage.RenderTransform = new TransformGroup { Children = { new ScaleTransform(1, 1), new TranslateTransform() } };
                heroImage.CacheMode = new BitmapCache(1);
            }
        ApplyHeroPosition();
        ApplyTextScale();
        ApplyTopIcons();
        SoundService.Enabled = _settings.Sounds;
        SoundService.SetKit(_settings.SoundKit);
        SoundService.Init();
        StartAllyButtons();

        _rescanTimer.Tick += (_, _) => { _rescanTimer.Stop(); _ = RefreshAsync(quiet: true); };
        _progressTimer.Tick += (_, _) => UpdateDownloads();

        BackdropMenu.Clip = Geometry.Empty;
        MenuPanel.SizeChanged += (_, _) => UpdateMenuBackdrop();

        _radios.Changed += () => Dispatcher.BeginInvoke(new Action(UpdateConnectivityUi));
        _library.Changed += () => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (_gameMode) return;
            _rescanTimer.Stop();
            _rescanTimer.Start();
        }));

        GlassPanel.Changed += ScheduleGlass;
        SizeChanged += (_, _) => ScheduleGlass();
        LayoutUpdated += (_, _) => ScheduleGlass();

        Loaded += async (_, _) =>
        {
            InitPowerEvents();
            StartNoticeWatch();
            _pad.ButtonPressed += OnPad;
            _pad.ConnectionChanged += OnPadConnection;
            _pad.Start();

            _statusTimer.Tick += (_, _) => UpdateStatusBar();
            _statusTimer.Start();
            UpdateStatusBar();

            await Task.Run(() => Perf.Backend);
            await Task.Run(LosslessScaling.Restore);
            await Task.Run(ProcessFreezer.ThawAll);
            if (_settings.ConsoleSleep) _settings.StandbyBackup = PowerService.ConsoleStandby(true, _settings.StandbyBackup);
            ApplySavedHardwareSettings();
            _ = DetectStoresAsync();
            _ = InitRadiosAsync();
            var load = LoadLibraryAsync();
            if (!_splashStarted) StartSplash();
            if (SplashTimeLeft() is > 0 and var left) await Task.WhenAny(load, Task.Delay(left));
            if (SplashTimeLeft() is > 0 and var rest) await Task.Delay(rest);
            if (!load.IsCompleted) ShowHomeSkeleton(true);
            HideSplash();
            await load;
            ShowHomeSkeleton(false);
            Diagnostics.StartupDone(_all.Count);
            if (_settings.SetupDone != true) StartSetup();
            else if (!_settings.TourDone) StartTour();
            else MaybePromptSgdbKey();
            _library.StartWatching();
            StartSaverWatch();
            _ = LoadOwnedAsync(network: true);
            ShowUpdateResult();
            _ = CheckUpdatesAsync(quiet: true);
        };

        Activated += (_, _) =>
        {
            OnLauncherActivatedDuringLaunch();
            OnActivatedAfterStoreInstall();
            ExitGameMode();
            _pad.Start();
            UpdateStatusBar();
            RestoreGlobalProfile();
            if (_splashDone) CheckClipboardForSgdbKey();
            _ = DetectStoresAsync();
            if (_splashDone) { _rescanTimer.Stop(); _rescanTimer.Start(); }
        };
        Deactivated += (_, _) =>
        {
            OnLauncherDeactivatedDuringLaunch();
            _pad.Stop();
            if (IsInGame()) EnterGameMode();
        };
        Closed += (_, _) =>
        {
            EndPlaySession(TimeSpan.Zero);
            _pad.Stop();
            GlassPanel.Changed -= ScheduleGlass;
            _tracker.Dispose();
            _library.Dispose();
        };
    }

    private void AddRow(bool installables)
    {
        var row = new GameRow { Width = 1920, RenderTransform = new TranslateTransform(), Visibility = Visibility.Collapsed };
        row.SelectionChanged += Row_SelectionChanged;
        row.CardClicked += Row_CardClicked;
        row.ChipClicked += Row_ChipClicked;
        row.Wheel += (r, d) => { if (r == ActiveRow) r.Move(d); };
        row.ApplyLayout(_layout);
        RowsHost.Children.Add(row);
        _rows.Add(new RowInfo(row, installables));
    }

    private static readonly (string Id, string Name)[] RowPositions =
    {
        ("bottom", "Abajo"), ("center", "Centro"), ("top", "Arriba")
    };

    private string RowPositionLabel =>
        L.T(Array.Find(RowPositions, p => p.Id == _settings.RowPosition).Name ?? "Abajo");

    private bool _infoBelow;
    private double _infoNudge;

    private void PlaceInfoPanel()
    {
        double l = _settings.InfoAlign == "left" ? 96 : 0, r = _settings.InfoAlign == "right" ? 96 : 0;
        InfoPanel.Margin = _infoBelow ? new Thickness(l, 0, r, Math.Max(16, 104 - _infoNudge)) : new Thickness(l, Math.Max(16, 144 + _infoNudge), r, 0);
    }

    private CardLayout EffectiveLayout()
    {
        var b = CardLayout.Get(_settings.Layout);
        double k = Math.Clamp(_settings.CardScale, Customization.MinScale, Customization.MaxScale);
        double gap = _settings.CardGap is double g ? Math.Clamp(g, Customization.MinGap, Customization.MaxGap) : b.Gap;
        return b with { Width = Math.Round(b.Width * k), Height = Math.Round(b.Height * k), Gap = gap, TitleSpace = Customization.TitleSpace(_settings) };
    }

    private void ApplyCardLayout(bool refresh)
    {
        _layout = EffectiveLayout();
        BgDim.Opacity = Math.Clamp(_settings.BackgroundDim, 0, Customization.MaxDim);
        bool hints = _settings.ShowHints;
        HintBar.Visibility = hints ? Visibility.Visible : Visibility.Collapsed;
        Resources["HintsVisibility"] = hints ? Visibility.Visible : Visibility.Collapsed;
        Application.Current.Resources["CardRingVisibility"] = _settings.CardRing ? Visibility.Visible : Visibility.Collapsed;

        double h = _layout.RowHeight;
        double baseTop = _settings.RowPosition switch
        {
            "top" => 136,
            "center" => Math.Round((1080 - h) / 2 - 40),
            _ => 986 - h
        };
        double top = Math.Clamp(baseTop - _settings.RowLift, 56, Math.Max(56, 1080 - h));
        double delta = top - baseTop;
        bool below = _settings.RowPosition is "top" or "center";
        InfoPanel.VerticalAlignment = below ? VerticalAlignment.Bottom : VerticalAlignment.Top;
        _infoBelow = below;
        _infoNudge = below ? Math.Max(0, delta) : Math.Min(0, delta);
        ApplyInfoAlign();
        InfoArt.Height = below ? 150 : 170;
        LogoImage.MaxHeight = below ? 150 : 170;
        LogoImage.MaxWidth = below ? 460 : 560;
        TitleText.FontSize = below ? 54 : 70;
        TitleText.LineHeight = below ? 60 : 76;
        TitleText.MaxHeight = below ? 120 : 152;

        RowsHost.Margin = new Thickness(0, top, 0, 0);
        RowsHost.Height = h;
        foreach (var info in _rows) info.Row.ApplyLayout(_layout);
        if (refresh && _rows.Count > 0) UpdateCovers();
    }

    private static DoubleAnimation Anim(double to, int ms, EasingMode mode = EasingMode.EaseOut) =>
        new(to, Motion.T(Customization.ReducedMotion ? 1 : ms)) { EasingFunction = new CubicEase { EasingMode = mode } };

    private void HideSplash()
    {
        if (_splashDone) return;
        _splashDone = true;
        FinishSplash();
        var fade = Anim(0, 460);
        fade.BeginTime = TimeSpan.FromMilliseconds(Customization.ReducedMotion ? 0 : 160);
        fade.Completed += (_, _) =>
        {
            SplashLayer.Visibility = Visibility.Collapsed;
            StopSplash();
        };
        SplashLayer.BeginAnimation(OpacityProperty, fade);
    }

    public void ShowFromOtherInstance() => BringToFront();

    private void BringToFront()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
        Activate();
        Topmost = true;
        Topmost = false;
        SetForegroundWindow(new WindowInteropHelper(this).Handle);
    }

    private void ScheduleGlass()
    {
        if (_glassPending) return;
        _glassPending = true;
        Dispatcher.BeginInvoke(() => { _glassPending = false; UpdateGlass(); }, DispatcherPriority.Loaded);
    }

    private string _glassKey = "";

    private void UpdateGlass()
    {
        var target = (Grid)SlotA.Children[2];
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        var key = new System.Text.StringBuilder();

        foreach (var p in GlassPanel.Live)
        {
            if (!p.IsVisible || p.ActualWidth < 1) continue;
            Rect r;
            try { r = p.TransformToVisual(target).TransformBounds(new Rect(p.RenderSize)); }
            catch { continue; }
            var scale = r.Width / p.ActualWidth;
            var rad = Math.Min(p.CornerRadius.TopLeft * scale, Math.Min(r.Width, r.Height) / 2);
            group.Children.Add(new RectangleGeometry(r, rad, rad));
            key.Append($"{r.X:0.#},{r.Y:0.#},{r.Width:0.#},{r.Height:0.#},{rad:0.#};");
        }

        var k = key.ToString();
        if (k == _glassKey && target.Clip != null) return;
        _glassKey = k;
        group.Freeze();
        ((Grid)SlotA.Children[2]).Clip = group;
        ((Grid)SlotB.Children[2]).Clip = group;
    }

    private void UpdateTopBarVisibility()
    {
        bool status = TopPad.Visibility == Visibility.Visible || TopWifi.Visibility == Visibility.Visible
                      || TopBt.Visibility == Visibility.Visible || TopPerf.Visibility == Visibility.Visible;
        var sv = status ? Visibility.Visible : Visibility.Collapsed;
        if (TopStatus.Visibility != sv) TopStatus.Visibility = sv;
        bool any = status || DownloadsBar.Visibility == Visibility.Visible || ClockText.Visibility == Visibility.Visible
                   || TopProfile.Visibility == Visibility.Visible || TopPower.Visibility == Visibility.Visible;
        var tv = any ? Visibility.Visible : Visibility.Collapsed;
        if (TopBar.Visibility != tv) { TopBar.Visibility = tv; ScheduleGlass(); }
    }

    private void UpdateStatusBar()
    {
        UpdateTopBarVisibility();
        ClockText.Text = DateTime.Now.ToString(Customization.ClockPattern(_settings.ClockFormat));
        BatteryText.Visibility = _settings.ShowBatteryPercent ? Visibility.Visible : Visibility.Collapsed;

        var (pct, charging, hasBattery) = SystemStatus.Battery();
        BatteryPanel.Visibility = hasBattery ? Visibility.Visible : Visibility.Collapsed;
        PerfIcon.Visibility = hasBattery ? Visibility.Collapsed : Visibility.Visible;
        var perfVisible = hasBattery && !_settings.HiddenTopIcons.Contains("perf") ? Visibility.Visible : Visibility.Collapsed;
        if (TopPerf.Visibility != perfVisible) TopPerf.Visibility = perfVisible;
        if (hasBattery && pct is int p)
        {
            int level = Math.Clamp(p / 10, 0, 10);
            int glyph = charging
                ? (level >= 9 ? 0xE83E : 0xE85A + level)
                : (level == 10 ? 0xE83F : 0xE850 + level);
            BatteryIcon.Text = ((char)glyph).ToString();
            if (!charging && p <= 15) BatteryIcon.Foreground = WarnBrush;
            else BatteryIcon.ClearValue(TextBlock.ForegroundProperty);
            BatteryText.Text = p + "%";
        }

        UpdateConnectivityUi();
        UpdateVolumeIcon();
        UpdatePadUi();
    }

    private void UpdatePadUi()
    {
        var bat = _pad.Battery();
        bool show = bat is { Wireless: true } && !_settings.HiddenTopIcons.Contains("pad");
        var v = show ? Visibility.Visible : Visibility.Collapsed;
        if (TopPad.Visibility != v)
        {
            TopPad.Visibility = v;
            ScheduleGlass();
        }
        if (bat is { } b)
        {
            PadBattery.Text = PadBatteryGlyph(b.Level);
            if (b.Level == 0) PadBattery.Foreground = WarnBrush;
            else PadBattery.ClearValue(TextBlock.ForegroundProperty);
        }
    }

    private static string PadBatteryGlyph(int level) => level switch
    {
        0 => "\uE850",
        1 => "\uE853",
        2 => "\uE856",
        _ => "\uE83F"
    };

    private static string PadBatteryText(int level) => level switch
    {
        0 => L.T("Batería casi agotada"),
        1 => L.T("Batería baja"),
        2 => L.T("Batería media"),
        _ => L.T("Batería llena")
    };

    private void OnPadConnection(bool connected)
    {
        UpdatePadUi();
        if (!_splashDone) return;
        var bat = connected ? _pad.Battery() : null;
        Notice(connected ? NoticeKind.Controller : NoticeKind.ControllerOff, connected ? L.T("Mando conectado") : L.T("Mando desconectado"),
            bat is { Wireless: true } b ? PadBatteryText(b.Level) : null);
    }

    private void Rumble(double strength, int ms)
    {
        if (_settings.Rumble) _pad.Rumble(strength, ms);
    }

    private void SetHints(params (string Key, string? Label)[] hints)
    {
        var signature = string.Join("|", hints.Select(h => h.Key + h.Label));
        if (signature == _hintKey) return;
        _hintKey = signature;

        FillHints(HintPanel, hints);
    }

    private void UpdateMainHints()
    {
        if (_toastFocus >= 0)
        {
            var current = _toastFocus < _toasts.Count ? _toasts[_toastFocus] : null;
            SetHints(("A", current?.Act != null ? current.ActLabel : L.T("Cerrar")), ("X", L.T("Cerrar")), ("Y", L.T("Cerrar todas")), ("▲▼", L.T("Moverse")), ("B", L.T("Volver")));
            return;
        }
        if (_topFocus != null)
        {
            if (_toasts.Count > 0)
                SetHints(("A", L.T("Abrir")), ("◀▶", L.T("Moverse")), ("▼", L.T("Notificaciones")), ("B", L.T("Inicio")), ("≡", L.T("Centro de control")));
            else
                SetHints(("A", L.T("Abrir")), ("◀▶", L.T("Moverse")), ("RB", L.T("Biblioteca")), ("B", L.T("Inicio")), ("≡", L.T("Centro de control")));
            return;
        }
        bool store = ActiveRowInfo.Installables;
        if (store && _tabsFocused)
        {
            SetHints(("◀▶", L.T("Tienda")), ("A", L.T("Ver juegos")), ("B", L.T("Inicio")));
            return;
        }
        var g = Selected;
        string? a = ActiveRow.Selected is { IsMoreCard: true } ? L.T("Ver todos")
                  : g == null ? null
                  : GameIsRunning(g) ? L.T("Continuar")
                  : g.IsInstalled ? L.T("Jugar")
                  : g.DownloadProgress != null ? null
                  : GameManager.CanInstall(g) ? L.T("Instalar") : null;
        SetHints(("A", a), ("X", g == null ? null : L.T("Opciones")),
                 ("LB RB", store && _groups.Count > 1 ? L.T("Tienda") : null),
                 ("RB", store ? null : L.T("Biblioteca")),
                 ("Y", L.T("Buscar")),
                 ("B", store ? L.T("Inicio") : _query.Length > 0 ? L.T("Borrar búsqueda") : L.T("Energía")),
                 ("⧉", L.T("Menú")), ("≡", L.T("Centro de control")));
    }
}
