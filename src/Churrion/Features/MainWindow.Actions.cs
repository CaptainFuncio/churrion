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
            _ = DetectAppsAsync();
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
        if (_shelfOpen) BuildShelf(keepSelection: true);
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
        ApplyChargeLimit("inicio");
        _ = ReapplyChargeLimitAsync();
    }

    private async Task ReapplyChargeLimitAsync()
    {
        foreach (var wait in new[] { 15, 45, 120 })
        {
            await Task.Delay(TimeSpan.FromSeconds(wait));
            ApplyChargeLimit(null);
        }
    }

    private void ApplyChargeLimit(string? reason)
    {
        var b = Perf.Backend;
        if (!b.SupportsChargeLimit) return;
        int limit = _settings.ChargeLimit80 ? 80 : 100;
        bool ok = b.SetChargeLimit(limit);
        if (reason != null || !ok) Diagnostics.Write($"Límite de carga {limit} % ({reason ?? "reintento"}): {(ok ? "aplicado" : "falló")}");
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

    private double _updateProgress;

    private async Task CheckUpdatesAsync(bool quiet)
    {
        _update = await UpdateService.CheckAsync();
        if (_update == null && UpdateService.LastReport.Length > 0) Diagnostics.Write(UpdateService.LastReport);
        if (_update is { } u)
            NotifyAction("\uE896", L.F("Versión {0} disponible", u.Tag.TrimStart('v', 'V')), L.T("Churrion se cerrará y volverá a abrirse solo"),
                L.T("Actualizar"), () => RunBusy("update-install", InstallUpdateAsync));
        else if (!quiet) ShowToast(L.T("Tienes la última versión"));
        RefreshMenuIfOpen();
    }

    private async Task InstallUpdateAsync()
    {
        if (_update is not { } u) return;
        _updateProgress = 0;
        ShowToast(L.T("Descargando la actualización…"), persist: true);
        bool ok = await UpdateService.InstallAsync(u, p => Dispatcher.BeginInvoke(() =>
        {
            int before = (int)(_updateProgress * 100);
            _updateProgress = p;
            if ((int)(p * 100) != before) RefreshMenuIfOpen();
        }));
        if (ok)
        {
            ShowToast(L.T("Instalando la actualización. Churrion se abrirá solo al terminar."), persist: true);
            await Task.Delay(1500);
            Close();
        }
        else
        {
            Diagnostics.Write(UpdateService.LastReport);
            HideToast();
            ShowError(L.T("No se pudo descargar la actualización"), L.T("Reintentar"), () => RunBusy("update-install", InstallUpdateAsync));
        }
    }

    private void ShowUpdateResult()
    {
        if (UpdateService.TakeResult() is not { } r) return;
        if (r.Ok) Notify("\uE73E", L.F("Churrion se ha actualizado a la versión {0}", UpdateService.CurrentText), null);
        else ShowError(L.T("No se pudo instalar la actualización"), L.T("Reintentar"), () => RunBusy("update-install", async () =>
        {
            await CheckUpdatesAsync(quiet: true);
            await InstallUpdateAsync();
        }));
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

    private void ShowFeedback()
    {
        AskConfirm("feedback", "\uE939", L.T("Problemas y sugerencias"),
            L.T("Escanea el código con el móvil para abrir un issue en GitHub. Cuéntanos qué ha pasado o qué te gustaría ver en Churrion."),
            L.T("Hecho"), () => { }, allowSkip: false, extra: QrView(UpdateService.IssuesUrl, null, UpdateService.IssuesText));
    }

    private void BuildBackupItems(List<MenuEntry> items)
    {
        var backups = BackupService.Find();
        items.Add(Section(L.T("Copia de seguridad"), backups.Count > 0 ? L.F("Última: {0}", backups[0].Date.ToString("g")) : L.T("Ajustes, perfiles y portadas")));
        foreach (var loc in BackupService.Locations())
        {
            var where = loc;
            items.Add(new(where.Removable ? "\uE88E" : "\uE8B7", L.F("Exportar a {0}", where.Name), where.Removable ? "" : where.Folder, () =>
            {
                try
                {
                    BackupService.Export(where);
                    ShowToast(L.F("Ajustes guardados en {0}", where.Name));
                }
                catch (Exception ex)
                {
                    Diagnostics.Write($"Exportar ajustes: {ex.Message}");
                    ShowToast(L.T("No se pudo guardar la copia"));
                }
                BuildMenu(MenuPage.Settings, MenuList.SelectedIndex);
            }));
        }
        foreach (var b in backups.Take(3))
        {
            var backup = b;
            var detail = string.Join(" · ", new[] { backup.Date.ToString("g"), backup.Device, backup.Where.Name }.Where(x => x.Length > 0));
            items.Add(new("\uE777", L.T("Restaurar copia"), detail, () => AskConfirm("restore-backup", "\uE777", L.T("¿Restaurar esta copia?"),
                L.T("Se sustituirán tus ajustes, perfiles de juego, tiempo jugado y portadas personalizadas. Las cuentas conectadas se mantienen. La app se reiniciará."),
                L.T("Restaurar"), () =>
                {
                    try
                    {
                        BackupService.Restore(backup.Path);
                        RestartApp();
                    }
                    catch (Exception ex)
                    {
                        Diagnostics.Write($"Restaurar ajustes: {ex.Message}");
                        ShowToast(L.T("No se pudo restaurar la copia"));
                    }
                }, allowSkip: false)));
        }
    }
}
