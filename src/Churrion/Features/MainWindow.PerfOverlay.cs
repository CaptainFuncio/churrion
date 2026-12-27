using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using HandheldLauncher.Controls;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private PerfOverlay? _perfWin;
    private PerfSampler? _sampler;
    private DispatcherTimer? _perfTimer, _perfState;
    private readonly List<double> _frameHist = new();
    private bool _perfBusy, _perfHooked;

    private static readonly (string Id, string Name)[] OverlayLevels =
    {
        ("0", "Desactivado"), ("1", "Solo FPS"), ("2", "Barra horizontal"), ("3", "Panel detallado")
    };
    private static readonly (string Id, string Name)[] OverlayPositions =
    {
        ("tr", "Arriba a la derecha"), ("tl", "Arriba a la izquierda"), ("tc", "Arriba en el centro"), ("bl", "Abajo a la izquierda"), ("br", "Abajo a la derecha")
    };
    private static readonly (string Id, string Name)[] OverlaySizes = { ("s", "Pequeño"), ("m", "Mediano"), ("l", "Grande") };
    private static readonly (string Id, string Name)[] OverlayStyles = { ("theme", "Colores del tema"), ("mono", "Monocromo"), ("retro", "Retro") };
    private static readonly (string Id, string Name)[] OverlayMetrics =
    {
        ("fps", "FPS"), ("frametime", "Tiempo por fotograma"), ("cpu", "CPU"), ("gpu", "GPU"), ("temp", "Temperatura"),
        ("power", "Consumo"), ("ram", "RAM"), ("battery", "Batería"), ("time", "Tiempo restante"), ("clock", "Reloj")
    };

    private GameEntry? RunningGame =>
        _runningGameId != null && _byId.TryGetValue(_runningGameId, out var g) ? g : null;

    private int OverlayLevel =>
        _settings.PerfPerGame && RunningGame is { } g && _profiles.Find(g.Id)?.OverlayLevel is int l ? l : _settings.PerfLevel;

    private int EditLevel => OverlayLevel == 0 ? 2 : OverlayLevel;

    private List<string> MetricsFor(int level) => level switch
    {
        1 => _settings.PerfMetrics1,
        3 => _settings.PerfMetrics3,
        _ => _settings.PerfMetrics2
    };

    private void HookPerfOverlay()
    {
        if (_perfHooked) return;
        _perfHooked = true;
        Activated += (_, _) => UpdatePerfOverlay();
        Deactivated += (_, _) => UpdatePerfOverlay();
        _pad.ButtonPressed += OnPadOverlay;
        _perfState = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _perfState.Tick += (_, _) => UpdatePerfOverlay();
        _perfState.Start();
    }

    private void UpdatePerfOverlay()
    {
        bool show = _splashDone && OverlayLevel > 0;
        if (!show)
        {
            _perfTimer?.Stop();
            if (_perfWin is { IsVisible: true }) _perfWin.Hide();
            return;
        }
        try
        {
            _sampler ??= new PerfSampler();
            _perfWin ??= new PerfOverlay(FontFamily);
            if (!_perfWin.IsVisible) _perfWin.Show();
        }
        catch (Exception e)
        {
            Diagnostics.Write("Indicador de rendimiento: " + e.Message);
            return;
        }
        if (_perfTimer == null)
        {
            _perfTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _perfTimer.Tick += (_, _) => _ = TickPerfAsync();
        }
        if (!_perfTimer.IsEnabled)
        {
            _perfTimer.Start();
            _ = TickPerfAsync();
        }
    }

    private async Task TickPerfAsync()
    {
        if (_perfBusy || _sampler == null || _perfWin == null) return;
        _perfBusy = true;
        try
        {
            int level = OverlayLevel;
            var metrics = MetricsFor(level);
            int pid = WindowList.Foreground().Pid;
            var sampler = _sampler;
            bool gpu = metrics.Contains("gpu");
            var sample = await Task.Run(() => sampler.Sample(pid, gpu));
            if (sample.FrameMs is double ms)
            {
                _frameHist.Add(ms);
                while (_frameHist.Count > 60) _frameHist.RemoveAt(0);
            }
            if (level == 0 || !_perfWin.IsVisible) return;
            var accent = TryFindResource("AccentColor") is Color c ? c : Color.FromRgb(0xF4, 0xA8, 0x3A);
            double scale = _settings.PerfSize switch { "s" => 0.85, "l" => 1.3, _ => 1.0 };
            _perfWin.Render(sample, new PerfOverlayLook(level, _settings.PerfPosition, scale, _settings.PerfOpacity, _settings.PerfStyle,
                _settings.PerfAlerts, metrics, accent, Customization.ClockPattern(_settings.ClockFormat)), _frameHist);
            _perfWin.KeepOnTop();
        }
        catch (Exception e) { Diagnostics.Write("Indicador de rendimiento: " + e.Message); }
        finally { _perfBusy = false; }
    }

    private void OnPadOverlay(PadButton b)
    {
        if (b != PadButton.Up || IsActive || !_settings.PerfShortcut || !_pad.IsHeld(PadButton.Back)) return;
        SetOverlayLevel((OverlayLevel + 1) % OverlayLevels.Length);
        Rumble(0.15, 60);
    }

    private void SetOverlayLevel(int level)
    {
        if (_settings.PerfPerGame && RunningGame is { } g) UpdateProfile(g, p => p.OverlayLevel = level);
        else
        {
            _settings.PerfLevel = level;
            SettingsService.Save(_settings);
        }
        UpdatePerfOverlay();
        _ = TickPerfAsync();
    }

    private void CycleOverlayLevel(int dir)
    {
        SetOverlayLevel((OverlayLevel + dir + OverlayLevels.Length) % OverlayLevels.Length);
        RefreshPopupIf(PopupKind.Overlay);
        if (_popup == PopupKind.Quick) RefreshPopup();
    }

    private void ChangePerf(Action<AppSettings> change)
    {
        change(_settings);
        SettingsService.Save(_settings);
        RefreshPopupIf(PopupKind.Overlay);
        UpdatePerfOverlay();
        _ = TickPerfAsync();
    }

    private static string Pick((string Id, string Name)[] list, string id) =>
        L.T(Array.Find(list, x => x.Id == id).Name ?? list[0].Name);

    private static string Next((string Id, string Name)[] list, string id, int dir)
    {
        int i = Math.Max(0, Array.FindIndex(list, x => x.Id == id));
        return list[(i + dir + list.Length) % list.Length].Id;
    }

    private MenuEntry OverlayQuickItem() =>
        new("\uE9D9", L.T("Indicador de rendimiento"), $"◀  {Pick(OverlayLevels, OverlayLevel.ToString())}  ▶", () => PushPopup(PopupKind.Overlay))
        {
            Adjust = CycleOverlayLevel,
            IsLink = true
        };

    private void BuildOverlayItems(List<MenuEntry> items)
    {
        var s = _settings;
        items.Add(new("\uE9D9", L.T("Nivel"), $"◀  {Pick(OverlayLevels, OverlayLevel.ToString())}  ▶", () => CycleOverlayLevel(1)) { Adjust = CycleOverlayLevel });
        items.Add(new("\uE8A0", L.T("Posición"), $"◀  {Pick(OverlayPositions, s.PerfPosition)}  ▶", () => ChangePerf(x => x.PerfPosition = Next(OverlayPositions, x.PerfPosition, 1)))
        {
            Adjust = d => ChangePerf(x => x.PerfPosition = Next(OverlayPositions, x.PerfPosition, d))
        });
        items.Add(new("\uE8E9", L.T("Tamaño"), $"◀  {Pick(OverlaySizes, s.PerfSize)}  ▶", () => ChangePerf(x => x.PerfSize = Next(OverlaySizes, x.PerfSize, 1)))
        {
            Adjust = d => ChangePerf(x => x.PerfSize = Next(OverlaySizes, x.PerfSize, d))
        });
        items.Add(new("\uE790", L.T("Fondo"), $"{s.PerfOpacity} %", () => { })
        {
            Adjust = d => ChangePerf(x => x.PerfOpacity = Math.Clamp(x.PerfOpacity + d * 10, 0, 100)),
            SetBar = f => ChangePerf(x => x.PerfOpacity = (int)Math.Round(Math.Clamp(f, 0, 1) * 10) * 10),
            Bar = s.PerfOpacity / 100.0
        });
        items.Add(new("\uE771", L.T("Estilo"), $"◀  {Pick(OverlayStyles, s.PerfStyle)}  ▶", () => ChangePerf(x => x.PerfStyle = Next(OverlayStyles, x.PerfStyle, 1)))
        {
            Adjust = d => ChangePerf(x => x.PerfStyle = Next(OverlayStyles, x.PerfStyle, d))
        });
        items.Add(new("\uE7BA", L.T("Colores de aviso"), YesNo(s.PerfAlerts), () => ChangePerf(x => x.PerfAlerts = !x.PerfAlerts)));
        items.Add(new("\uE7FC", L.T("Recordar el nivel de cada juego"), YesNo(s.PerfPerGame), () => ChangePerf(x => x.PerfPerGame = !x.PerfPerGame)));
        items.Add(new("\uE765", L.T("Atajo View + ▲ durante el juego"), YesNo(s.PerfShortcut), () => ChangePerf(x => x.PerfShortcut = !x.PerfShortcut)));

        int edit = EditLevel;
        var list = MetricsFor(edit);
        items.Add(MenuEntry.Header(L.F("Qué mostrar · {0}", Pick(OverlayLevels, edit.ToString()))));
        foreach (var (id, name) in OverlayMetrics)
        {
            var metric = id;
            items.Add(new("", L.T(name), YesNo(list.Contains(metric)), () => ChangePerf(x =>
            {
                var target = edit switch { 1 => x.PerfMetrics1, 3 => x.PerfMetrics3, _ => x.PerfMetrics2 };
                if (!target.Remove(metric)) target.Add(metric);
            })));
        }
        bool rtss = _sampler?.RtssFound == true;
        items.Add(MenuEntry.Header(L.T("Fuente de los FPS")));
        items.Add(new("\uE946", "RivaTuner Statistics Server", rtss ? L.T("Detectado") : L.T("No detectado"), () =>
            ShowToast(rtss ? L.T("Los FPS se leen de RivaTuner Statistics Server.") :
                L.T("Instala y abre RivaTuner Statistics Server para ver los FPS y el tiempo por fotograma."), persist: !rtss)));
    }
}
