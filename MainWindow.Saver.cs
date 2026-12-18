using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private static readonly int[] SaverChoices = { 0, 2, 5, 10, 15 };

    private DateTime _lastInput = DateTime.UtcNow;
    private bool _saverOn;
    private DispatcherTimer? _saverTimer;
    private Point? _saverMouse;
    private readonly ScaleTransform _saverZoom = new();
    private readonly TranslateTransform _saverPan = new();

    private static string SaverLabel(int minutes) =>
        minutes <= 0 ? L.T("Desactivado") : L.F("Tras {0} min", minutes);

    private void CycleSaver(int dir)
    {
        int i = Math.Max(0, Array.IndexOf(SaverChoices, _settings.ScreenSaverMinutes));
        _settings.ScreenSaverMinutes = SaverChoices[(i + dir + SaverChoices.Length) % SaverChoices.Length];
        SaveCustom("Salvapantallas");
    }

    private void StartSaverWatch()
    {
        if (_saverTimer != null) return;
        ArtHost.RenderTransformOrigin = new Point(0.5, 0.5);
        ArtHost.RenderTransform = new TransformGroup { Children = { _saverZoom, _saverPan } };
        _saverTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _saverTimer.Tick += (_, _) => CheckSaver();
        _saverTimer.Start();
        PreviewMouseDown += Saver_PreviewPointer;
        PreviewTouchDown += Saver_PreviewPointer;
        PreviewMouseMove += Saver_PreviewMouseMove;
    }

    private void Saver_PreviewPointer(object sender, InputEventArgs e)
    {
        _lastInput = DateTime.UtcNow;
        if (!_saverOn) return;
        ExitSaver();
        e.Handled = true;
    }

    private void Saver_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_saverMouse is { } last && (p - last).Length < 12) return;
        bool first = _saverMouse == null;
        _saverMouse = p;
        if (first) return;
        _lastInput = DateTime.UtcNow;
        if (_saverOn) ExitSaver();
    }

    private void CheckSaver()
    {
        if (_saverOn || _settings.ScreenSaverMinutes <= 0) return;
        if (!_splashDone || !IsActive || WindowState == WindowState.Minimized)
        {
            _lastInput = DateTime.UtcNow;
            return;
        }
        if (_menuOpen || _popupOpen || _detailsOpen || _launchOpen || _gridOpen || _kbOpen || _tourOpen ||
            _confirmOpen || _switcherOpen || _artPickerOpen) return;
        if (DateTime.UtcNow - _lastInput < TimeSpan.FromMinutes(_settings.ScreenSaverMinutes)) return;
        EnterSaver();
    }

    private void EnterSaver()
    {
        _saverOn = true;
        HideToast();
        ViewRoot.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(1200)));
        if (Customization.ReducedMotion) return;
        var drift = TimeSpan.FromSeconds(36);
        var ease = new SineEase { EasingMode = EasingMode.EaseInOut };
        _saverZoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, 1.14, drift) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        _saverZoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, 1.14, drift) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
        _saverPan.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, -70, drift) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = ease });
    }

    private void ExitSaver()
    {
        if (!_saverOn) return;
        _saverOn = false;
        _lastInput = DateTime.UtcNow;
        var show = new DoubleAnimation(1, TimeSpan.FromMilliseconds(320));
        show.Completed += (_, _) => { if (!_saverOn) ViewRoot.BeginAnimation(OpacityProperty, null); };
        ViewRoot.BeginAnimation(OpacityProperty, show);
        var settle = TimeSpan.FromMilliseconds(Customization.ReducedMotion ? 1 : 700);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        _saverZoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, settle) { EasingFunction = ease });
        _saverZoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, settle) { EasingFunction = ease });
        _saverPan.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, settle) { EasingFunction = ease });
    }
}
