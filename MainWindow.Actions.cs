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
    private async Task DetectStoresAsync()
    {
        if (_storesDetecting) return;
        _storesDetecting = true;
        try
        {
            var result = await Task.Run(() => StoreService.DetectAll(_stores));
            foreach (var (s, r) in result)
            {
                if (s.State == StoreState.Installing) continue;
                s.ExePath = r.Exe;
                s.State = r.Installed ? StoreState.Installed : StoreState.NotInstalled;
            }
            await LoadStoreIconsAsync();
            RefreshMenuIfOpen();
        }
        catch (Exception ex) { Debug.WriteLine($"Tiendas: {ex.Message}"); }
        finally { _storesDetecting = false; }
    }

    private async Task LoadStoreIconsAsync()
    {
        bool changed = false;
        foreach (var s in _stores)
        {
            if (s.IconFromExe) continue;

            if (s.ExePath != null && StoreIcons.FromExe(s.ExePath) is { } exeIcon)
            {
                s.Icon = exeIcon;
                s.IconFromExe = true;
                changed = true;
            }
            else if (s.Icon == null && !s.WebIconTried)
            {
                s.WebIconTried = true;
                if (await StoreIcons.FromWebAsync(s) is { } webIcon)
                {
                    s.Icon = webIcon;
                    changed = true;
                }
            }
        }
        if (!changed) return;
        foreach (var g in _all) g.SourceIcon = IconFor(g.Source);
    }

    private void ActivateStore(StoreEntry s)
    {
        switch (s.State)
        {
            case StoreState.Installed:
                if (StoreService.Launch(s)) { CloseMenu(); ShowToast(L.F("Abriendo {0}…", s.Name)); }
                else ShowError(L.F("No se pudo abrir {0}", s.Name));
                break;
            case StoreState.Installing:
                ShowToast(L.F("{0} se está instalando…", s.Name));
                break;
            default:
                _ = InstallStoreAsync(s);
                break;
        }
    }

    private async Task InstallStoreAsync(StoreEntry s)
    {
        if (!StoreService.WingetAvailable)
        {
            ShowError(L.F("No se puede instalar {0} en este equipo", s.Name));
            return;
        }

        s.State = StoreState.Installing;
        RefreshMenuIfOpen();
        ShowToast(L.F("Instalando {0}…", s.Name), persist: true);

        await StoreService.InstallAsync(s);

        s.State = StoreState.Unknown;
        await DetectStoresAsync();
        BringToFront();
        ShowToast(s.State == StoreState.Installed ? L.F("{0} instalado", s.Name) : L.F("No se pudo instalar {0}", s.Name));
        RefreshMenuIfOpen();
    }

    private static string StoreDetail(StoreEntry s) => s.State switch
    {
        StoreState.Installed => L.T("Abrir"),
        StoreState.NotInstalled => L.T("Instalar"),
        StoreState.Installing => L.T("Instalando…"),
        _ => "…"
    };

    private void ApplySavedHardwareSettings()
    {
        var b = Perf.Backend;

        if (_settings.ChargeLimit80 && b.SupportsChargeLimit) b.SetChargeLimit(80);
    }

    private void ApplyGameProfile(GameEntry g)
    {
        var p = _profiles.Find(g.Id);
        if (p == null) return;

        if (p.RefreshRate is int hz)
        {
            var current = DisplayService.Current();
            if (current != hz && DisplayService.Set(hz))
            {
                _restoreHz ??= current;
                _profileApplied = true;
            }
        }

        if (p.LosslessScaling && LosslessScaling.Installed)
        {
            bool changed = p.LsExe != null &&
                           LosslessScaling.EnsureGameProfile(p.LsExe, g.Title, p.Lossless?.ToElements() ?? new Dictionary<string, string>());
            if (changed || !LosslessScaling.Running) LosslessScaling.RestartMinimized();
            _lsPending = true;
        }
    }

    private void RestoreGlobalProfile()
    {
        if (!_profileApplied || _awaitingGamePid) return;
        if (_profileGamePid != 0 && ProcessRunning(_profileGamePid)) return;

        _profileApplied = false;
        _profileGamePid = 0;
        if (_restoreHz is int hz) DisplayService.Set(hz);
        _restoreHz = null;
        LosslessScaling.Restore();
    }

    private static bool ProcessRunning(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return !p.HasExited; }
        catch { return false; }
    }

    private void ConfirmGameStarted(int pid)
    {
        if (!_awaitingGamePid) return;
        _awaitingGamePid = false;
        _detectTimer?.Stop();
        _profileGamePid = pid;
        _runningGameId = _launchGame?.Id;
        _runningPid = pid;
        _sessionGameId = _launchGame?.Id;
        _sessionStart = DateTime.UtcNow;
        _sessionSleep = TimeSpan.Zero;
        Diagnostics.Write($"Juego abierto y estable: {_launchGame?.Title} ({pid})");
        WatchGame(pid);
        if (_launchOpen)
        {
            CompleteLaunchScreen();
            var leave = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            leave.Tick += (_, _) =>
            {
                leave.Stop();
                if (WindowList.Foreground().Pid == Environment.ProcessId)
                {
                    var target = WindowList.List(Environment.ProcessId).FirstOrDefault(w => w.Pid == pid);
                    if (target != null) WindowList.Activate(target.Handle);
                }
                WindowState = WindowState.Minimized;
                EnterGameMode();
            };
            leave.Start();
        }
        else
        {
            WindowState = WindowState.Minimized;
            EnterGameMode();
        }
    }

    private string LosslessHotkey => LosslessScaling.ReadHotkey() ?? _settings.LosslessHotkey;

    private async Task CheckUpdatesAsync(bool quiet)
    {
        if (string.IsNullOrWhiteSpace(_settings.UpdateRepo))
        {
            if (!quiet) ShowToast(L.T("Añade primero el repositorio de GitHub"));
            return;
        }
        _update = await UpdateService.CheckAsync(_settings.UpdateRepo);
        if (_update != null) ShowToast(L.F("Versión {0} disponible en Menú › Ajustes", _update.Tag));
        else if (!quiet) ShowToast(L.T("Tienes la última versión"));
        RefreshMenuIfOpen();
    }

    private async Task InstallUpdateAsync()
    {
        if (_update is not { } u) return;
        if (await UpdateService.InstallAsync(u)) Close();
        else ShowError(L.T("No se pudo descargar la actualización"), L.T("Reintentar"), () => _ = InstallUpdateAsync());
    }

    private void PrimaryAction()
    {
        if (ActiveRow.Selected is { IsMoreCard: true })
        {
            OpenStoreGrid(filter: "installed");
            return;
        }
        if (Selected is not { } g) return;
        if (GameIsRunning(g)) ResumeRunningGame(g);
        else if (g.IsInstalled)
        {
            if ((DateTime.UtcNow - _gameExitedAt).TotalSeconds < 3) return;
            if (_settings.PlayDetails) ShowPlayDetails(g, CarouselCard());
            else LaunchSelected();
        }
        else if (g.DownloadProgress != null) OpenDetails(g, play: false, CarouselCard());
        else ShowInstallDetails(g, CarouselCard());
    }

    private void LaunchSelected()
    {
        if (Selected is { } game) LaunchGame(game);
    }

    private async void LaunchGame(GameEntry game)
    {
        if (!game.IsInstalled || _launchOpen) return;

        if (_popupOpen) ClosePopup();
        CloseMenu();
        ShowLaunchScreen(game);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        await Task.Delay(Customization.ReducedMotion ? 400 : 900);
        if (!_launchOpen || _launchGame != game) return;

        ApplyGameProfile(game);
        _awaitingGamePid = true;
        Diagnostics.Write($"Lanzando {game.Title}");

        if (GameLauncher.Launch(game))
        {
            _library.MarkPlayed(game);
            ApplyView(game.Id);
            StartGameDetection();
            if (_lsPending)
            {
                _lsPending = false;
                _ = WatchForLosslessAsync(game);
            }
        }
        else
        {
            _awaitingGamePid = false;
            _lsPending = false;
            HideLaunchScreen();
            RestoreGlobalProfile();
            ShowError(L.F("No se pudo iniciar {0}", game.Title), L.T("Reintentar"), () => PlayFromToast(game));
        }
    }

    private void InstallGame(GameEntry g)
    {
        if (g.Source == GameSource.Steam && g.SteamAppId != null)
        {
            _ = InstallSteamSilentAsync(g);
            return;
        }
        if (g.Source is GameSource.Epic or GameSource.GOG)
        {
            _ = InstallViaStoreAsync(g);
            return;
        }
        if (g.Source == GameSource.Xbox)
        {
            InstallXboxGame(g);
            return;
        }
        if (!GameManager.CanInstall(g) || !GameManager.Install(g))
        {
            ShowError(L.F("No se puede instalar {0} desde aquí", g.Title));
            return;
        }
        _pendingInstallId = g.Id;
        CloseMenu();
        ClosePopup();
        MarkPendingDownload(g);
        ShowToast(L.F("Confirma la instalación de {0} en {1}", g.Title, g.SourceLabel), persist: true);
    }

    private static string StoreProcess(GameSource s) => s == GameSource.Epic ? "EpicGamesLauncher" : "GalaxyClient";

    private static bool StoreRunning(GameSource s) => Process.GetProcessesByName(StoreProcess(s)).Length > 0;

    private static IntPtr StoreWindow(GameSource s)
    {
        foreach (var p in Process.GetProcessesByName(StoreProcess(s)))
        {
            try { if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle; }
            catch { }
        }
        return IntPtr.Zero;
    }

    private async Task InstallViaStoreAsync(GameEntry g)
    {
        if (!GameManager.CanInstall(g))
        {
            ShowError(L.F("No se puede instalar {0} desde aquí", g.Title));
            return;
        }
        CloseMenu();
        ClosePopup();
        if (!StoreRunning(g.Source))
        {
            ShowToast(L.F("Abriendo {0}…", g.SourceLabel), persist: true);
            OpenUri(g.Source == GameSource.Epic ? "com.epicgames.launcher://store/library" : "goggalaxy://");
            for (int i = 0; i < 60 && StoreWindow(g.Source) == IntPtr.Zero; i++) await Task.Delay(500);
            await Task.Delay(g.Source == GameSource.Epic ? 9000 : 4000);
        }
        if (!GameManager.Install(g))
        {
            ShowError(L.F("No se puede instalar {0} desde aquí", g.Title));
            return;
        }
        _pendingInstallId = g.Id;
        MarkPendingDownload(g);
        ShowToast(L.F("Confirma la instalación de {0} en {1}", g.Title, g.SourceLabel), persist: true);
        for (int i = 0; i < 20; i++)
        {
            await Task.Delay(500);
            var h = StoreWindow(g.Source);
            if (h == IntPtr.Zero) continue;
            await Task.Delay(800);
            WindowList.Activate(h);
            break;
        }
    }

    private async Task UninstallGameAsync(GameEntry g)
    {
        CloseMenu();
        ClosePopup();
        ShowToast(L.F("Desinstalando {0}…", g.Title), persist: true);
        var result = await GameManager.UninstallAsync(g);
        switch (result)
        {
            case ManageResult.Done:
                ShowToast(L.F("{0} desinstalado", g.Title));
                await RefreshAsync(quiet: true);
                break;
            case ManageResult.InStore:
                _pendingUninstallId = g.Id;
                ShowToast(L.F("Confirma la desinstalación en {0}", g.SourceLabel), persist: true);
                break;
            case ManageResult.OpenedStore:
                _pendingUninstallId = g.Id;
                Notify("\uE74D", L.F("Abriendo {0}…", g.SourceLabel), L.F("Desinstala {0} desde allí; aquí desaparecerá solo.", g.Title));
                break;
            default:
                ShowError(L.F("No se pudo desinstalar {0}", g.Title), L.T("Reintentar"), () => _ = UninstallGameAsync(g));
                break;
        }
    }

    private async Task CloseRunningGameAsync()
    {
        var title = _tracker.LastTitle;
        CloseMenu();
        ClosePopup();
        ShowToast(L.F("Cerrando {0}…", title));
        bool ok = await _tracker.CloseLastAsync();
        ShowToast(ok ? L.F("{0} cerrado", title) : L.F("No se pudo cerrar {0}", title));
        RestoreGlobalProfile();
    }
}
