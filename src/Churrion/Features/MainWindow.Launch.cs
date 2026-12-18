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

public partial class MainWindow
{
    private bool _launchOpen;
    private DispatcherTimer? _launchTimer, _detectTimer;
    private int _readyPid, _readyCount, _detectTicks;
    private DateTime _launchStart;
    private int _launchStep, _launchTicks;
    private double _launchProgress;
    private GameEntry? _launchGame;
    private HashSet<int> _preLaunchPids = new();
    private Process? _watchedGame;
    private int _watchedPid;
    private CancellationTokenSource? _lsWatch;
    private string? _runningGameId;
    private int _runningPid;

    private static readonly string[] LaunchTips =
    {
        L.T("Desliza hacia arriba desde el borde inferior para ver las aplicaciones abiertas."),
        L.T("En Opciones (X) puedes elegir la frecuencia de pantalla y Lossless Scaling solo para este juego."),
        L.T("Lossless Scaling se aplica solo en los juegos que tengas activados en Opciones."),
        L.T("Cuando cierres el juego volverás aquí automáticamente."),
        L.T("Pulsa A sobre un juego abierto para volver a él sin lanzarlo otra vez.")
    };

    private static readonly Dictionary<GameSource, string[]> StoreProcesses = new()
    {
        [GameSource.Steam] = new[] { "steam" },
        [GameSource.Epic] = new[] { "EpicGamesLauncher" },
        [GameSource.GOG] = new[] { "GalaxyClient" },
        [GameSource.EA] = new[] { "EADesktop" },
        [GameSource.Ubisoft] = new[] { "UbisoftConnect", "upc" },
        [GameSource.BattleNet] = new[] { "Battle.net" }
    };

    private bool GameIsRunning(GameEntry g) =>
        _runningGameId == g.Id && _runningPid != 0 && IsAlive(_runningPid);

    private void ResumeRunningGame(GameEntry g)
    {
        var windows = WindowList.List(Environment.ProcessId);
        var target = windows.FirstOrDefault(w => w.Pid == _runningPid && !ForegroundTracker.IsLauncherProcess(w.Pid));
        if (target == null && g.InstallPath is { Length: > 3 } dir)
            target = windows.FirstOrDefault(w => w.ExePath != null &&
                                                 w.ExePath.StartsWith(dir, StringComparison.OrdinalIgnoreCase) &&
                                                 !ForegroundTracker.IsLauncherProcess(w.Pid));
        if (target != null)
        {
            if (target.Pid != _runningPid)
            {
                Diagnostics.Write($"Juego: la ventana de {g.Title} es de otro proceso ({target.Pid}), lo sigo a él");
                _runningPid = target.Pid;
                WatchGame(target.Pid);
            }
            WindowList.Activate(target.Handle);
            WindowState = WindowState.Minimized;
            return;
        }

        Diagnostics.Write($"Juego: {g.Title} no tiene ventana abierta, se lanza de nuevo");
        _watchedPid = 0;
        _watchedGame?.Dispose();
        _watchedGame = null;
        EndPlaySession(TimeSpan.Zero);
        _runningGameId = null;
        _runningPid = 0;
        UpdateMainHints();
        LaunchGame(g);
    }

    private void ShowLaunchScreen(GameEntry g)
    {
        SoundService.Play(UiSound.Launch);
        Rumble(0.55, 200);
        _launchOpen = true;
        _launchGame = g;
        _launchStart = DateTime.UtcNow;
        _launchAwayAt = null;
        _launchStep = 0;
        _launchTicks = 0;
        _launchProgress = 0;
        try { _preLaunchPids = WindowList.List(Environment.ProcessId).Select(w => w.Pid).ToHashSet(); }
        catch { _preLaunchPids = new(); }

        var front = _frontIsA ? SlotA : SlotB;
        var hero = (front.Children[1] as Image)?.Source;
        LaunchHero.Source = hero;
        LaunchBlur.Source = (front.Children[0] as Image)?.Source;
        if (hero == null) _ = LoadLaunchArtAsync(g);

        LaunchCoverBrush.ImageSource = g.Cover;
        LaunchCardTitle.Text = g.Title;
        if (g.Cover == null) _ = LoadLaunchCoverAsync(g);

        bool logo = LogoImage.Source != null;
        LaunchLogo.Source = logo ? LogoImage.Source : null;
        LaunchLogo.Visibility = logo ? Visibility.Visible : Visibility.Collapsed;
        LaunchTitle.Text = g.Title;
        LaunchTitle.Visibility = logo ? Visibility.Collapsed : Visibility.Visible;

        bool viaStore = StoreProcesses.ContainsKey(g.Source);
        LaunchStep1Text.Text = viaStore ? L.F("Abriendo {0}", SourceName(g.Source)) : L.T("Preparando el juego");
        LaunchStep2Text.Text = L.T("Iniciando el juego");
        var profile = _profiles.Find(g.Id);
        LaunchStep3Text.Text = profile is { LosslessScaling: true } ? L.T("Aplicando Lossless Scaling y tu perfil")
                             : profile?.RefreshRate != null ? L.T("Aplicando tu frecuencia de pantalla")
                             : L.T("Entrando en el juego");
        SetLaunchStep(1);
        LaunchTip.Text = LaunchTips[Random.Shared.Next(LaunchTips.Length)];
        LaunchBar.Width = 0;
        LaunchPercent.Text = "0 %";

        LaunchLayer.Visibility = Visibility.Visible;
        LaunchLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(320)));
        StartLaunchAnimations();

        _launchTimer?.Stop();
        _launchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        _launchTimer.Tick += (_, _) => LaunchTick();
        _launchTimer.Start();
    }

    private void StartLaunchAnimations()
    {
        if (Customization.ReducedMotion)
        {
            LaunchCard.BeginAnimation(OpacityProperty, null);
            LaunchInfo.BeginAnimation(OpacityProperty, null);
            LaunchCard.Opacity = 1;
            LaunchInfo.Opacity = 1;
            LaunchParticles.Children.Clear();
            foreach (var spin in new[] { LaunchStep1Spin, LaunchStep2Spin, LaunchStep3Spin })
                ((RotateTransform)spin.RenderTransform).BeginAnimation(RotateTransform.AngleProperty,
                    new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });
            return;
        }
        var ease = Motion.Out;
        LaunchZoom.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1.12, 1.02, TimeSpan.FromSeconds(30)) { EasingFunction = ease });
        LaunchZoom.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1.12, 1.02, TimeSpan.FromSeconds(30)) { EasingFunction = ease });
        LaunchPan.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-40, 30, TimeSpan.FromSeconds(30)));
        LaunchCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(500)));
        LaunchFloat.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-9, 9, TimeSpan.FromSeconds(2.6))
        {
            AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = Motion.InOut
        });
        LaunchInfo.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(600)) { BeginTime = TimeSpan.FromMilliseconds(150) });
        LaunchInfoShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(40, 0, Motion.T(600))
        {
            BeginTime = TimeSpan.FromMilliseconds(150), EasingFunction = ease
        });
        LaunchShimmer.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-160, 700, TimeSpan.FromSeconds(1.4))
        {
            RepeatBehavior = RepeatBehavior.Forever
        });
        LaunchSweepShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-1000, 2400, TimeSpan.FromSeconds(4.5))
        {
            RepeatBehavior = RepeatBehavior.Forever, EasingFunction = Motion.InOut
        });
        foreach (var spin in new[] { LaunchStep1Spin, LaunchStep2Spin, LaunchStep3Spin })
            ((RotateTransform)spin.RenderTransform).BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9)) { RepeatBehavior = RepeatBehavior.Forever });

        LaunchParticles.Children.Clear();
        var size = new Size(Math.Max(1, ActualWidth), Math.Max(1, ActualHeight));
        for (int i = 0; i < 14; i++)
        {
            double d = 3 + Random.Shared.NextDouble() * 5;
            var dot = new System.Windows.Shapes.Ellipse { Width = d, Height = d, Fill = Brushes.White, Opacity = 0 };
            Canvas.SetLeft(dot, Random.Shared.NextDouble() * size.Width);
            Canvas.SetTop(dot, 0);
            var move = new TranslateTransform();
            dot.RenderTransform = move;
            LaunchParticles.Children.Add(dot);
            var dur = TimeSpan.FromSeconds(7 + Random.Shared.NextDouble() * 6);
            var delay = TimeSpan.FromSeconds(Random.Shared.NextDouble() * 6);
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(size.Height + 20, size.Height * 0.25, dur)
            {
                BeginTime = delay, RepeatBehavior = RepeatBehavior.Forever
            });
            var fade = new DoubleAnimationUsingKeyFrames { BeginTime = delay, RepeatBehavior = RepeatBehavior.Forever, Duration = dur };
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.35, KeyTime.FromPercent(0.3)));
            fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));
            dot.BeginAnimation(OpacityProperty, fade);
        }
    }

    private void StopLaunchAnimations()
    {
        LaunchZoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        LaunchZoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        LaunchPan.BeginAnimation(TranslateTransform.XProperty, null);
        LaunchFloat.BeginAnimation(TranslateTransform.YProperty, null);
        LaunchShimmer.BeginAnimation(TranslateTransform.XProperty, null);
        LaunchSweepShift.BeginAnimation(TranslateTransform.XProperty, null);
        foreach (var spin in new[] { LaunchStep1Spin, LaunchStep2Spin, LaunchStep3Spin })
            ((RotateTransform)spin.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, null);
        LaunchParticles.Children.Clear();
        LaunchHero.Source = null;
        LaunchBlur.Source = null;
        LaunchCoverBrush.ImageSource = null;
    }

    private async Task LoadLaunchArtAsync(GameEntry g)
    {
        try
        {
            var hero = await _art.GetAsync(g, ArtKind.Hero, CancellationToken.None);
            if (!_launchOpen || _launchGame != g) return;
            if (hero != null) { LaunchHero.Source = hero; return; }
            var cover = g.Cover as BitmapSource ?? await _art.GetAsync(g, ArtKind.Cover, CancellationToken.None);
            if (cover != null && _launchOpen && _launchGame == g)
            {
                var blur = await Task.Run(() => { var b = ImageFx.Blur(cover, 96, 6, 3); if (!b.IsFrozen) b.Freeze(); return b; });
                if (_launchOpen && _launchGame == g) LaunchBlur.Source = blur;
            }
        }
        catch { }
    }

    private async Task LoadLaunchCoverAsync(GameEntry g)
    {
        try
        {
            var cover = await _art.GetAsync(g, ArtKind.Cover, CancellationToken.None);
            if (cover != null && _launchOpen && _launchGame == g) LaunchCoverBrush.ImageSource = cover;
        }
        catch { }
    }

    private void SetLaunchStep(int step)
    {
        _launchStep = step;
        var rows = new[]
        {
            (LaunchStep1Ring, LaunchStep1Spin, LaunchStep1Done, LaunchStep1Check, LaunchStep1Text),
            (LaunchStep2Ring, LaunchStep2Spin, LaunchStep2Done, LaunchStep2Check, LaunchStep2Text),
            (LaunchStep3Ring, LaunchStep3Spin, LaunchStep3Done, LaunchStep3Check, LaunchStep3Text)
        };
        for (int i = 0; i < rows.Length; i++)
        {
            var (ring, spin, done, check, text) = rows[i];
            int n = i + 1;
            bool isDone = n < step, active = n == step;
            ring.Visibility = isDone ? Visibility.Collapsed : Visibility.Visible;
            ring.Opacity = active ? 0.35 : 1;
            spin.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            done.Visibility = isDone ? Visibility.Visible : Visibility.Collapsed;
            check.Visibility = isDone ? Visibility.Visible : Visibility.Collapsed;
            text.BeginAnimation(OpacityProperty, new DoubleAnimation(isDone ? 0.75 : active ? 1 : 0.45, Motion.T(250)));
            text.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
        }
        LaunchStatus.Text = step switch
        {
            1 => L.T("Esperando a la tienda…"),
            2 => L.T("Cargando el juego…"),
            3 => L.T("Casi listo…"),
            _ => L.T("¡Listo!")
        };
        if (step > 3) SoundService.Play(UiSound.Done);
    }

    private void LaunchTick()
    {
        if (!_launchOpen || _launchGame is not { } g) return;
        _launchTicks++;
        var t = (DateTime.UtcNow - _launchStart).TotalSeconds;

        if (_launchStep == 1 && _launchTicks % 5 == 0)
        {
            bool storeUp = !StoreProcesses.TryGetValue(g.Source, out var names) ||
                           names.Any(n => Process.GetProcessesByName(n).Length > 0);
            if (storeUp && t > 0.8) SetLaunchStep(2);
        }

        double cap = _launchStep switch { 1 => 0.3, 2 => 0.88, 3 => 0.97, _ => 1.0 };
        double floor = _launchStep switch { 1 => 0.0, 2 => 0.3, 3 => 0.88, _ => 1.0 };
        _launchProgress = Math.Max(_launchProgress, floor);
        _launchProgress += (cap - _launchProgress) * 0.035;
        LaunchBar.Width = 680 * _launchProgress;
        LaunchPercent.Text = $"{Math.Round(_launchProgress * 100)} %";

        if (t > 120)
        {
            HideLaunchScreen();
            ShowToast(L.T("El juego está tardando más de lo normal"));
        }
    }

    private void StartGameDetection()
    {
        _readyPid = 0;
        _readyCount = 0;
        _detectTicks = 0;
        _detectTimer?.Stop();
        _detectTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _detectTimer.Tick += (_, _) =>
        {
            if (!_awaitingGamePid || (DateTime.UtcNow - _launchStart).TotalMinutes > 4)
            {
                _detectTimer?.Stop();
                if (_awaitingGamePid)
                {
                    _awaitingGamePid = false;
                    Diagnostics.Write("Juego: no se detectó ninguna ventana a pantalla completa");
                }
                return;
            }
            CheckGameReady();
        };
        _detectTimer.Start();
    }

    private void CheckGameReady()
    {
        _detectTicks++;
        var (h, pid, full) = WindowList.Foreground();
        if (pid == Environment.ProcessId)
        {
            _readyPid = 0;
            _readyCount = 0;
            if (_detectTicks % 2 == 0) BringNewGameWindowForward();
            return;
        }
        bool candidate = pid != 0 && !ForegroundTracker.IsLauncherProcess(pid) && !LosslessScaling.IsLosslessProcess(pid) &&
                         (full || WindowList.IsLarge(h));
        if (!candidate)
        {
            _readyPid = 0;
            _readyCount = 0;
            return;
        }
        if (pid == _readyPid) _readyCount++;
        else
        {
            _readyPid = pid;
            _readyCount = 1;
            if (_launchOpen && _launchStep < 3) SetLaunchStep(3);
        }
        if (_readyCount >= 6 && IsAlive(pid)) ConfirmGameStarted(pid);
    }

    private void BringNewGameWindowForward()
    {
        try
        {
            foreach (var w in WindowList.List(Environment.ProcessId))
            {
                if (_preLaunchPids.Contains(w.Pid) || ForegroundTracker.IsLauncherProcess(w.Pid)) continue;
                if (w.Process.Equals("LosslessScaling", StringComparison.OrdinalIgnoreCase)) continue;
                if (!WindowList.IsLarge(w.Handle)) continue;
                WindowList.Activate(w.Handle);
                return;
            }
        }
        catch { }
    }

    private void CompleteLaunchScreen()
    {
        if (!_launchOpen) return;
        if (_launchStep < 3) SetLaunchStep(3);
        _launchTimer?.Stop();
        var fill = new DoubleAnimation(680, Motion.T(380)) { EasingFunction = Motion.Out };
        fill.Completed += (_, _) =>
        {
            SetLaunchStep(4);
            LaunchPercent.Text = "100 %";
            var hold = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            hold.Tick += (_, _) => { hold.Stop(); HideLaunchScreen(); };
            hold.Start();
        };
        LaunchBar.BeginAnimation(WidthProperty, fill);
    }

    private void HideLaunchScreen()
    {
        if (!_launchOpen) return;
        _launchOpen = false;
        _launchTimer?.Stop();
        var fade = new DoubleAnimation(0, Motion.T(260));
        fade.Completed += (_, _) =>
        {
            if (_launchOpen) return;
            LaunchLayer.Visibility = Visibility.Collapsed;
            LaunchBar.BeginAnimation(WidthProperty, null);
            StopLaunchAnimations();
        };
        LaunchLayer.BeginAnimation(OpacityProperty, fade);
    }

    private void WatchGame(int pid)
    {
        _watchedGame?.Dispose();
        _watchedGame = null;
        _watchedPid = pid;
        if (_runningGameId != null) _runningPid = pid;
        try
        {
            var p = Process.GetProcessById(pid);
            p.EnableRaisingEvents = true;
            p.Exited += (_, _) => Dispatcher.BeginInvoke(new Action(() => _ = OnGameExitedAsync(pid)));
            _watchedGame = p;
        }
        catch { _ = PollGameAsync(pid); }
    }

    private static bool IsAlive(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            try { return !p.HasExited; }
            catch { return true; }
        }
        catch { return false; }
    }

    private async Task PollGameAsync(int pid)
    {
        while (_watchedPid == pid)
        {
            await Task.Delay(3000);
            if (_watchedPid != pid) return;
            if (!IsAlive(pid)) { await OnGameExitedAsync(pid); return; }
        }
    }

    private async Task OnGameExitedAsync(int pid)
    {
        if (pid != _watchedPid) return;
        await Task.Delay(4000);
        if (pid != _watchedPid) return;

        var (_, fgPid, full) = WindowList.Foreground();
        if (fgPid != 0 && fgPid != pid && fgPid != Environment.ProcessId && full && IsAlive(fgPid) &&
            !ForegroundTracker.IsLauncherProcess(fgPid))
        {
            Diagnostics.Write($"Juego: la ventana pasó a otro proceso ({fgPid}), sigo esperando");
            WatchGame(fgPid);
            return;
        }

        _watchedPid = 0;
        _watchedGame?.Dispose();
        _watchedGame = null;
        EndPlaySession(TimeSpan.FromSeconds(4));
        _runningGameId = null;
        _runningPid = 0;
        _gameExitedAt = DateTime.UtcNow;
        _lsWatch?.Cancel();
        ReturnToLauncher();
        UpdateMainHints();
    }

    private DateTime _gameExitedAt;
    private string? _sessionGameId;
    private DateTime? _sessionStart;
    private TimeSpan _sessionSleep;
    private DateTime? _sessionSleepAt;

    private void EndPlaySession(TimeSpan trailing)
    {
        if (_sessionGameId is not { } id || _sessionStart is not { } start) return;
        _sessionGameId = null;
        _sessionStart = null;
        var played = DateTime.UtcNow - start - _sessionSleep - trailing;
        if (_byId.TryGetValue(id, out var g) && played > TimeSpan.Zero)
        {
            _library.AddPlaytime(g, played);
            Diagnostics.Write($"Sesión de {g.Title}: {played.TotalMinutes:0} min");
        }
    }

    public static string FormatPlaytime(double minutes)
    {
        if (minutes < 1) return L.T("Menos de 1 min");
        if (minutes < 60) return L.F("{0} min", Math.Round(minutes));
        var hours = minutes / 60;
        return hours < 10 ? L.F("{0} h", hours.ToString("0.#")) : L.F("{0} h", Math.Round(hours));
    }
    private DateTime? _launchAwayAt;

    private void OnLauncherDeactivatedDuringLaunch()
    {
        if (_launchOpen) _launchAwayAt ??= DateTime.UtcNow;
    }

    private void OnLauncherActivatedDuringLaunch()
    {
        var away = _launchAwayAt;
        _launchAwayAt = null;
        if (!_launchOpen || away == null || (DateTime.UtcNow - away.Value).TotalSeconds < 4) return;
        if (_runningPid != 0 && IsAlive(_runningPid)) return;
        if (NewGameWindowExists()) return;
        Diagnostics.Write("Juego: se volvió al launcher durante la carga, se cierra la pantalla de carga");
        _awaitingGamePid = false;
        _detectTimer?.Stop();
        HideLaunchScreen();
        _gameExitedAt = DateTime.UtcNow;
        RestoreGlobalProfile();
    }

    private bool NewGameWindowExists()
    {
        try
        {
            return WindowList.List(Environment.ProcessId).Any(w =>
                !_preLaunchPids.Contains(w.Pid) && !ForegroundTracker.IsLauncherProcess(w.Pid) &&
                !w.Process.Equals("LosslessScaling", StringComparison.OrdinalIgnoreCase) && WindowList.IsLarge(w.Handle));
        }
        catch { return false; }
    }

    private void ReturnToLauncher()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Maximized;
        Show();
        BringToFront();
        HideLaunchScreen();
        RestoreGlobalProfile();
    }

    private async Task WatchForLosslessAsync(GameEntry game)
    {
        _lsWatch?.Cancel();
        var cts = new CancellationTokenSource();
        _lsWatch = cts;
        IntPtr last = IntPtr.Zero;
        int stable = 0;
        var until = DateTime.UtcNow.AddMinutes(3);
        Diagnostics.Write($"Lossless Scaling: esperando la ventana de {game.Title}");

        while (!cts.IsCancellationRequested && DateTime.UtcNow < until)
        {
            await Task.Delay(1000);
            var (h, pid, full) = WindowList.Foreground();
            bool candidate = h != IntPtr.Zero && pid != Environment.ProcessId && full &&
                             !ForegroundTracker.IsLauncherProcess(pid) && !LosslessScaling.IsLosslessProcess(pid);
            if (!candidate) { stable = 0; last = IntPtr.Zero; continue; }
            if (h == last) stable++;
            else { last = h; stable = 1; }
            if (stable < 3) continue;

            var exe = WindowList.ExePath((uint)pid) is { } path ? Path.GetFileName(path) : null;
            var profile = _profiles.Get(game.Id);
            if (exe != null && !string.Equals(profile.LsExe, exe, StringComparison.OrdinalIgnoreCase))
                _profiles.Update(game.Id, p => p.LsExe = exe);

            if (exe != null)
            {
                var values = profile.Lossless?.ToElements() ?? new Dictionary<string, string>();
                bool changed = await Task.Run(() => LosslessScaling.EnsureGameProfile(exe, game.Title, values));
                if (changed || !LosslessScaling.Running)
                {
                    await Task.Run(LosslessScaling.RestartMinimized);
                    Diagnostics.Write($"Lossless Scaling: perfil automático para {exe} {(changed ? "creado" : "listo")}");
                }
            }
            else if (!LosslessScaling.Running) await Task.Run(LosslessScaling.RestartMinimized);

            await Task.Delay(6000);
            if (cts.IsCancellationRequested) return;
            if (LosslessScaling.IsScaling())
            {
                Diagnostics.Write("Lossless Scaling: escalado automático activo");
                return;
            }
            if (WindowList.Foreground().Pid != pid) { stable = 0; last = IntPtr.Zero; continue; }
            var key = LosslessHotkey;
            var ok = await Task.Run(() => LosslessScaling.SendHotkey(key));
            await Task.Delay(2500);
            Diagnostics.Write(LosslessScaling.IsScaling()
                ? L.F("Lossless Scaling: activado con el atajo {0}", key)
                : ok ? L.F("Lossless Scaling: atajo {0} enviado pero no se detecta el escalado", key)
                     : L.F("Lossless Scaling: atajo «{0}» no válido", key));
            return;
        }
        if (!cts.IsCancellationRequested)
            Diagnostics.Write("Lossless Scaling: no se detectó una ventana de juego a pantalla completa");
    }
}
