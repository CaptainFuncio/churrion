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
    private async Task InitRadiosAsync()
    {
        await _radios.InitAsync();
        UpdateConnectivityUi();
    }

    private void UpdateConnectivityUi()
    {
        bool online = SystemStatus.NetworkAvailable();
        WifiIcon.Opacity = (_radios.HasWifi ? _radios.WifiOn && online : online) ? 1.0 : 0.4;
        TopBt.Visibility = _radios.HasBluetooth && _radios.BluetoothOn && !_settings.HiddenTopIcons.Contains("wifi") ? Visibility.Visible : Visibility.Collapsed;
        UpdateTopBarVisibility();
        if (StatusPeek.Visibility == Visibility.Visible) ShowStatusPeek(true);
        if (_popupOpen && _popup is PopupKind.Wifi or PopupKind.Bluetooth or PopupKind.Quick) RefreshPopup();
    }

    private static string VolumeGlyph(float vol, bool muted) =>
        muted || vol < 0.01f ? "\uE74F" : vol < 0.34f ? "\uE993" : vol < 0.67f ? "\uE994" : "\uE995";

    private void UpdateVolumeIcon()
    {
        RefreshPopupIf(PopupKind.Volume);
    }

    private string WifiStatus() =>
        !_radios.HasWifi ? (SystemStatus.NetworkAvailable() ? L.T("Conectado por cable") : L.T("No disponible"))
        : !_radios.WifiOn ? L.T("Desactivado")
        : RadioService.WifiName() is { } n ? L.F("Conectado a {0}", n) : L.T("Sin conexión");

    private void BuildWifiItems(List<MenuEntry> items)
    {
        if (!_radios.HasWifi)
        {
            items.Add(new("\uE783", L.T("Este equipo no tiene Wi‑Fi"), "", () => { }));
            return;
        }
        items.Add(new("\uE701", "Wi‑Fi", _radios.WifiOn ? L.T("Activado") : L.T("Desactivado"), () => _ = ToggleWifiAsync()));
        if (!_radios.WifiOn) return;

        items.Add(MenuEntry.Header(L.T("Redes")));
        if (_wifiNets == null || (_wifiScanning && _wifiNets.Count == 0))
        {
            items.Add(new("\uE895", L.T("Buscando redes…"), "", () => { }) { Busy = true });
            return;
        }
        if (_wifiNets.Count == 0) items.Add(new("\uE783", _wifi.Error ?? L.T("No se encontraron redes"), "", () => { }));
        foreach (var n in _wifiNets)
        {
            var net = n;
            bool connected = net.Ssid == _wifiConnected;
            items.Add(new(WifiGlyph(net.Bars), net.Ssid,
                connected ? L.T("Conectada") : net.Secured ? L.T("Protegida") : L.T("Abierta"),
                () => _ = WifiActionAsync(net, connected)));
        }
        items.Add(new("\uE72C", _wifiScanning ? L.T("Buscando…") : L.T("Buscar de nuevo"), "", () => { if (!_wifiScanning) _ = ScanWifiAsync(); }) { Busy = _wifiScanning });
    }

    private async Task ScanWifiAsync()
    {
        if (!_radios.WifiOn || _wifiScanning) return;
        _wifiScanning = true;
        RefreshPopupIf(PopupKind.Wifi);
        try
        {
            var nets = await _wifi.ScanAsync();
            _wifiConnected = await _wifi.ConnectedSsidAsync();
            _wifiNets = nets;
        }
        catch { _wifiNets ??= new(); }
        finally { _wifiScanning = false; }
        RefreshPopupIf(PopupKind.Wifi);
    }

    private void BuildBtItems(List<MenuEntry> items)
    {
        if (!_radios.HasBluetooth)
        {
            items.Add(new("\uE783", L.T("Este equipo no tiene Bluetooth"), "", () => { }));
            return;
        }
        items.Add(new("\uE702", "Bluetooth", _radios.BluetoothOn ? L.T("Activado") : L.T("Desactivado"), () => _ = ToggleBluetoothAsync()));
        if (!_radios.BluetoothOn) return;

        if (_btPaired is { Count: > 0 })
        {
            items.Add(MenuEntry.Header(L.T("Mis dispositivos")));
            foreach (var d in _btPaired)
            {
                var dev = d;
                items.Add(new("\uE702", dev.Name, dev.Connected ? L.T("Conectado") : L.T("Emparejado"), () =>
                {
                    AskConfirm("bt-forget", "\uE702", L.F("¿Olvidar {0}?", dev.Name), L.T("Tendrás que emparejarlo otra vez para usarlo."),
                        L.T("Olvidar"), () => _ = BtUnpairAsync(dev), allowSkip: false);
                }));
            }
        }

        items.Add(MenuEntry.Header(L.T("Otros dispositivos")));
        if (_btFound == null || (_btScanning && _btFound.Count == 0))
        {
            items.Add(new("\uE895", L.T("Buscando dispositivos…"), "", () => { }) { Busy = true });
            return;
        }
        if (_btFound.Count == 0) items.Add(new("\uE783", L.T("No se encontraron dispositivos"), "", () => { }));
        else
            foreach (var d in _btFound)
            {
                var dev = d;
                items.Add(new("\uE710", dev.Name, L.T("Emparejar"), () => _ = BtPairAsync(dev)));
            }
        items.Add(new("\uE72C", _btScanning ? L.T("Buscando…") : L.T("Buscar de nuevo"), "", () => { if (!_btScanning) _ = ScanBtAsync(); }) { Busy = _btScanning });
    }

    private async Task ScanBtAsync()
    {
        if (!_radios.BluetoothOn || _btScanning) return;
        _btScanning = true;
        _btFound = null;
        RefreshPopupIf(PopupKind.Bluetooth);
        try
        {
            _btPaired = await _bt.ListAsync(true);
            RefreshPopupIf(PopupKind.Bluetooth);
            _btFound = await _bt.ListAsync(false);
        }
        catch
        {
            _btPaired ??= new();
            _btFound = new();
        }
        finally { _btScanning = false; }
        RefreshPopupIf(PopupKind.Bluetooth);
    }

    private void BuildVolumeItems(List<MenuEntry> items, bool mute = true)
    {
        if (_audio.GetVolume() is not float vol)
        {
            items.Add(new("\uE74F", L.T("No hay salida de audio"), "", () => { }));
            return;
        }
        bool muted = _audio.GetMute();
        items.Add(new(VolumeGlyph(vol, muted), L.T("Volumen"), muted ? L.T("Silencio") : $"{Math.Round(vol * 100)} %",
            mute ? ToggleMute : () => PushPopup(PopupKind.Volume))
        {
            Adjust = d => ChangeVolume(d * 0.05f),
            SetBar = f => SetVolume((float)f),
            Bar = muted ? 0 : vol
        });
        if (!mute) return;
        var apps = _audio.Sessions();
        if (apps.Count == 0) return;
        items.Add(MenuEntry.Header(L.T("Aplicaciones")));
        var own = (uint)Environment.ProcessId;
        var rows = apps.Select(a => (App: a, Game: GameForExe(a.ExePath)))
            .OrderBy(x => x.App.System ? 3 : x.Game != null ? 0 : x.App.Pid == own ? 2 : 1)
            .ThenByDescending(x => x.App.Active)
            .ThenBy(x => x.App.Name, StringComparer.CurrentCultureIgnoreCase);
        foreach (var (app, game) in rows)
        {
            var key = app.Key;
            string name = app.System ? L.T("Sonidos del sistema")
                : app.Pid == own ? L.T("Sonidos de Churrion")
                : game?.Title ?? (app.Name.Length > 0 ? app.Name : L.T("Aplicación"));
            items.Add(new(app.System ? "\uE7F5" : "\uE767", name, app.Muted ? L.T("Silencio") : $"{Math.Round(app.Volume * 100)} %", () => ToggleAppMute(key, app.Muted))
            {
                Image = app.System || app.Pid == own ? null : game?.Cover ?? AppIcon(app.ExePath),
                Adjust = d => ChangeAppVolume(key, d * 0.05f),
                SetBar = f => SetAppVolume(key, (float)f),
                Bar = app.Muted ? 0 : app.Volume
            });
        }
    }

    private readonly Dictionary<string, ImageSource?> _appIcons = new(StringComparer.OrdinalIgnoreCase);

    private ImageSource? AppIcon(string? exe)
    {
        if (exe == null) return null;
        if (!_appIcons.TryGetValue(exe, out var icon)) _appIcons[exe] = icon = StoreIcons.FromExe(exe, 64);
        return icon;
    }

    private GameEntry? GameForExe(string? exe)
    {
        if (exe == null) return null;
        foreach (var g in _all)
        {
            var dir = g.InstallPath;
            if (!g.IsInstalled || string.IsNullOrEmpty(dir)) continue;
            dir = dir.TrimEnd('\\', '/') + "\\";
            if (exe.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) return g;
        }
        return null;
    }

    private void ChangeAppVolume(string key, float delta)
    {
        var app = _audio.Sessions().FirstOrDefault(a => a.Key == key);
        if (app == null) return;
        if (delta > 0 && app.Muted) _audio.SetAppMute(key, false);
        _audio.SetAppVolume(key, (app.Muted ? 0 : app.Volume) + delta);
        RefreshPopupIf(PopupKind.Volume);
    }

    private void SetAppVolume(string key, float v)
    {
        v = (float)Math.Round(Math.Clamp(v, 0f, 1f), 2);
        _audio.SetAppMute(key, false);
        _audio.SetAppVolume(key, v);
        RefreshPopupIf(PopupKind.Volume);
    }

    private void ToggleAppMute(string key, bool muted)
    {
        _audio.SetAppMute(key, !muted);
        RefreshPopupIf(PopupKind.Volume);
    }

    private void BuildDisplayItems(List<MenuEntry> items)
    {
        if (_brightness is int b)
            items.Add(new("\uE706", L.T("Brillo"), $"{b} %", () => { }) { Adjust = d => ChangeBrightness(d * 5), SetBar = f => SetBrightness((int)Math.Round(f * 100)), Bar = b / 100.0 });

        var rates = RefreshRates();
        var hz = DisplayService.Current();
        items.Add(new("\uE7F4", L.T("Frecuencia"), rates.Count > 1 ? $"◀  {hz} Hz  ▶" : $"{hz} Hz", ToggleRefreshRate)
        {
            Adjust = rates.Count > 1 ? CycleRefreshRate : null
        });
    }

    private async Task LoadBrightnessAsync()
    {
        _brightness = await Task.Run(() => BrightnessService.Get());
        RefreshPopupIf(PopupKind.Display);
    }

    private void BuildPerfItems(List<MenuEntry> items)
    {
        var (pct, charging, hasBattery) = SystemStatus.Battery();
        if (hasBattery && pct is int p)
            items.Add(new("\uE83F", L.T("Batería"), charging ? L.F("{0} %  ·  cargando", p) : $"{p} %", () => { }) { Bar = p / 100.0 });
        else
            items.Add(new("\uE83F", L.T("Este equipo no tiene batería"), "", () => { }));
        if (Perf.Backend.SupportsChargeLimit)
            items.Add(new("\uE83F", L.T("Limitar carga al 80 %"), YesNo(_settings.ChargeLimit80), ToggleCharge));
        items.Add(new("\uE708", L.T("Suspensión de consola"), YesNo(_settings.ConsoleSleep), ToggleConsoleSleep));
    }

    private void ToggleConsoleSleep()
    {
        _settings.ConsoleSleep = !_settings.ConsoleSleep;
        _settings.StandbyBackup = PowerService.ConsoleStandby(_settings.ConsoleSleep, _settings.StandbyBackup);
        SettingsService.Save(_settings);
        if (_settings.ConsoleSleep) ShowToast(L.T("El juego se congela al suspender y la consola no se despierta sola"));
        RefreshPopup();
    }

    private void BuildPowerItems(List<MenuEntry> items)
    {
        string? running = null;
        if (_runningGameId != null && _runningPid != 0 && IsAlive(_runningPid) && _byId.TryGetValue(_runningGameId, out var rg))
            running = rg.Title;
        else if (_tracker.LastIsRunning() && !ForegroundTracker.IsEverydayApp(_tracker.LastPid))
            running = _tracker.LastTitle;
        if (running != null)
        {
            items.Add(new("\uE711", L.T("Cerrar juego"), running, () =>
                AskConfirm("close-game", "\uE711", L.F("¿Cerrar {0}?", running), L.T("Perderás el progreso que no hayas guardado."),
                    L.T("Cerrar juego"), () => _ = CloseRunningGameAsync(), allowSkip: true)));
        }
        items.Add(new("\uE7F4", L.T("Salir al escritorio"), L.T("Modo escritorio de Windows"), () =>
            AskConfirm("desktop", "\uE7F4", L.T("¿Salir al escritorio?"), L.T("Churrion se minimiza y verás el escritorio de Windows. Para volver, abre Churrion desde la barra de tareas o el menú Inicio."),
                L.T("Salir al escritorio"), ExitToDesktop, allowSkip: true)));
        items.Add(new("\uE708", L.T("Suspender"), "", () =>
            AskConfirm("sleep", "\uE708", L.T("¿Suspender la consola?"), L.T("Los juegos abiertos se quedan en pausa hasta que vuelvas."),
                L.T("Suspender"), () => { ClosePopup(); AfterPowerSound(SleepNow); }, allowSkip: true)));
        items.Add(new("\uE777", L.T("Reiniciar"), "", () =>
            AskConfirm("restart", "\uE777", L.T("¿Reiniciar la consola?"), L.T("Se cerrarán todas las aplicaciones y juegos abiertos."),
                L.T("Reiniciar"), () => AfterPowerSound(PowerService.Restart), allowSkip: true)));
        items.Add(new("\uE7E8", L.T("Apagar"), "", () =>
            AskConfirm("shutdown", "\uE7E8", L.T("¿Apagar la consola?"), L.T("Se cerrarán todas las aplicaciones y juegos abiertos."),
                L.T("Apagar"), () => AfterPowerSound(PowerService.Shutdown), allowSkip: true)));
    }

    private void ExitToDesktop()
    {
        ClosePopup();
        if (!StartupService.ExplorerRunning)
        {
            Diagnostics.Write("Escritorio: iniciando el explorador");
            StartupService.OpenDesktop();
        }
        else if (StartupService.TaskbarHidden)
        {
            Diagnostics.Write("Escritorio: saliendo del modo Xbox");
            StartupService.ToggleXboxMode();
        }
        Dispatcher.BeginInvoke(() =>
        {
            Topmost = false;
            WindowState = WindowState.Minimized;
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private static List<int> RefreshRates() =>
        DisplayService.Available().Where(h => h >= 40).Distinct().OrderBy(h => h).ToList();

    private void ChangeVolume(float delta)
    {
        var v = _audio.GetVolume() ?? 0;
        if (delta > 0 && _audio.GetMute()) _audio.SetMute(false);
        _audio.SetVolume(Math.Clamp(v + delta, 0f, 1f));
        UpdateVolumeIcon();
        RefreshPopupIf(PopupKind.Volume);
    }

    private void SetVolume(float v)
    {
        v = (float)Math.Round(Math.Clamp(v, 0f, 1f), 2);
        bool muted = _audio.GetMute();
        if (Math.Abs((_audio.GetVolume() ?? 0) - v) < 0.005f && !(muted && v > 0)) return;
        if (v > 0 && muted) _audio.SetMute(false);
        _audio.SetVolume(v);
        UpdateVolumeIcon();
        RefreshPopupIf(PopupKind.Volume);
    }

    private void SetBrightness(int value)
    {
        if (_brightness is not int b) return;
        value = Math.Clamp(value, 0, 100);
        if (value == b) return;
        ChangeBrightness(value - b);
    }

    private void ToggleMute()
    {
        _audio.SetMute(!_audio.GetMute());
        UpdateVolumeIcon();
        RefreshPopupIf(PopupKind.Volume);
    }

    private void ChangeBrightness(int delta)
    {
        if (_brightness is not int b) return;
        _brightness = Math.Clamp(b + delta, 0, 100);
        _brightnessService.Set(_brightness.Value);
        RefreshPopupIf(PopupKind.Display);
    }

    private void ToggleCharge()
    {
        var on = !_settings.ChargeLimit80;
        if (!Perf.Backend.SetChargeLimit(on ? 80 : 100)) { ShowError(L.T("No se pudo cambiar el límite de carga")); return; }
        _settings.ChargeLimit80 = on;
        SettingsService.Save(_settings);
        RefreshPopup();
    }

    private void ToggleRefreshRate()
    {
        var rates = RefreshRates();
        if (rates.Count < 2) { ShowToast(L.T("La pantalla solo tiene una frecuencia")); return; }
        var max = rates.Max();
        var low = rates.Contains(60) ? 60 : rates.Min();
        if (!DisplayService.Set(DisplayService.Current() >= max ? low : max)) ShowError(L.T("No se pudo cambiar la frecuencia"));
        RefreshPopup();
    }

    private void CycleRefreshRate(int dir)
    {
        var rates = RefreshRates();
        if (rates.Count < 2) return;
        var i = rates.IndexOf(DisplayService.Current());
        var next = i < 0 ? rates.Max() : rates[Math.Clamp(i + dir, 0, rates.Count - 1)];
        if (!DisplayService.Set(next)) ShowError(L.T("No se pudo cambiar la frecuencia"));
        RefreshPopup();
    }

    private async Task ToggleWifiAsync()
    {
        if (!_radios.HasWifi) { ShowToast(L.T("Wi‑Fi no disponible")); return; }
        if (!await _radios.SetWifiAsync(!_radios.WifiOn)) ShowError(L.T("No se pudo cambiar el Wi‑Fi"), L.T("Reintentar"), () => _ = ToggleWifiAsync());
        UpdateConnectivityUi();
        if (_radios.WifiOn) _ = ScanWifiAsync();
    }

    private async Task ToggleBluetoothAsync()
    {
        if (!_radios.HasBluetooth) { ShowToast(L.T("Bluetooth no disponible")); return; }
        if (!await _radios.SetBluetoothAsync(!_radios.BluetoothOn)) ShowError(L.T("No se pudo cambiar el Bluetooth"), L.T("Reintentar"), () => _ = ToggleBluetoothAsync());
        UpdateConnectivityUi();
        if (_radios.BluetoothOn) _ = ScanBtAsync();
    }

    private static string WifiGlyph(int bars) => bars switch
    {
        <= 1 => "\uE872",
        2 => "\uE873",
        3 => "\uE874",
        _ => "\uE701"
    };

    private async Task WifiActionAsync(WifiNetwork n, bool connected)
    {
        if (connected)
        {
            AskConfirm("wifi-off", "\uE701", L.F("¿Desconectar de {0}?", n.Ssid), L.T("Podrás volver a conectarte desde esta lista."),
                L.T("Desconectar"), () => { _wifi.Disconnect(); _ = ScanWifiAsync(); }, allowSkip: false);
            return;
        }

        ShowToast(L.F("Conectando a {0}…", n.Ssid), persist: true);
        if (await _wifi.ConnectAsync(n, null))
        {
            ShowToast(L.F("Conectado a {0}", n.Ssid));
            await ScanWifiAsync();
            return;
        }
        HideToast();
        if (!n.Secured) { ShowError(L.F("No se pudo conectar a {0}", n.Ssid)); return; }

        OpenKeyboard(KbMode.Text, L.F("Contraseña de {0}", n.Ssid), "", true, async pwd =>
        {
            ShowToast(L.F("Conectando a {0}…", n.Ssid), persist: true);
            bool ok = await _wifi.ConnectAsync(n, pwd);
            ShowToast(ok ? L.F("Conectado a {0}", n.Ssid) : L.T("Contraseña incorrecta o red no disponible"));
            await ScanWifiAsync();
        });
    }

    private async Task BtPairAsync(BtDevice d)
    {
        ShowToast(L.F("Emparejando {0}…", d.Name), persist: true);
        bool ok = await _bt.PairAsync(d);
        ShowToast(ok ? L.F("{0} emparejado", d.Name) : L.F("No se pudo emparejar {0}", d.Name));
        await ScanBtAsync();
    }

    private async Task BtUnpairAsync(BtDevice d)
    {
        bool ok = await _bt.UnpairAsync(d);
        ShowToast(ok ? L.F("{0} olvidado", d.Name) : L.F("No se pudo olvidar {0}", d.Name));
        await ScanBtAsync();
    }
}
