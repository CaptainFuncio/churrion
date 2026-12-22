using System.Windows.Threading;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private List<SystemUpdate>? _sysUpdates;
    private bool _sysSearching, _sysInstalling, _sysReboot;
    private UpdateProgress? _sysProgress;
    private DispatcherTimer? _sysTimer;

    private string SystemUpdatesSummary =>
        _sysInstalling ? SystemProgressText()
        : _sysSearching ? L.T("Buscando…")
        : _sysReboot ? L.T("Reinicio pendiente")
        : _sysUpdates == null ? L.T("Sin comprobar")
        : _sysUpdates.Count == 0 ? L.T("Al día")
        : L.F("{0} disponibles", _sysUpdates.Count);

    private void BuildSystemUpdateItems(List<MenuEntry> items)
    {
        items.Add(Section(L.T("Sistema"), L.T("Windows y drivers")));
        items.Add(new("\uE7FC", L.T("Menú del juego con el botón Guía"), YesNo(_settings.GuideOverlay), () =>
        {
            _settings.GuideOverlay = !_settings.GuideOverlay;
            SettingsService.Save(_settings);
            RefreshMenuIfOpen();
        }));
        items.Add(new("\uE895", L.T("Actualizaciones de Windows"), SystemUpdatesSummary, () =>
        {
            BuildMenu(MenuPage.SystemUpdates);
            if (_sysUpdates == null && !_sysSearching && !_sysInstalling) _ = SearchSystemUpdatesAsync();
        }) { IsLink = true, Busy = _sysSearching || _sysInstalling });
    }

    private void BuildSystemUpdatesPage(List<MenuEntry> items)
    {
        if (_sysReboot)
            items.Add(new("\uE777", L.T("Reiniciar ahora"), L.T("Para terminar de instalar"), ConfirmSystemRestart));

        if (_sysInstalling)
        {
            items.Add(new("\uE896", L.T("Instalando actualizaciones"), SystemProgressText(), () => { }) { Busy = true });
            if (_sysProgress?.Title is { Length: > 0 } t) items.Add(new("", t, "", () => { }) { Indent = true });
            return;
        }
        if (_sysSearching)
        {
            items.Add(new("\uE72C", L.T("Buscando actualizaciones"), L.T("Puede tardar un par de minutos"), () => { }) { Busy = true });
            return;
        }
        if (_sysUpdates == null)
        {
            items.Add(new("\uE72C", L.T("Buscar actualizaciones"), "", () => _ = SearchSystemUpdatesAsync()));
            return;
        }
        if (_sysUpdates.Count == 0)
        {
            items.Add(new("\uE73E", L.T("Windows está al día"), "", () => { }));
            items.Add(new("\uE72C", L.T("Volver a buscar"), "", () => _ = SearchSystemUpdatesAsync()));
            return;
        }

        long total = _sysUpdates.Sum(u => u.Size);
        items.Add(new("\uE896", L.F("Instalar todo ({0})", _sysUpdates.Count), total > 0 ? FormatSize(total) : "", ConfirmSystemInstall));
        items.Add(new("\uE72C", L.T("Volver a buscar"), "", () => _ = SearchSystemUpdatesAsync()));

        var software = _sysUpdates.Where(u => !u.Driver).ToList();
        var drivers = _sysUpdates.Where(u => u.Driver).ToList();
        if (software.Count > 0)
        {
            items.Add(MenuEntry.Header(L.T("Windows")));
            foreach (var u in software) items.Add(new("\uE7F8", u.Title, u.Size > 0 ? FormatSize(u.Size) : "", () => { }));
        }
        if (drivers.Count > 0)
        {
            items.Add(MenuEntry.Header(L.T("Drivers")));
            foreach (var u in drivers) items.Add(new("\uE964", u.Title, u.Size > 0 ? FormatSize(u.Size) : "", () => { }));
        }
    }

    private async Task SearchSystemUpdatesAsync()
    {
        if (_sysSearching || _sysInstalling) return;
        _sysSearching = true;
        RefreshMenuIfOpen();
        try { _sysUpdates = await WindowsUpdateService.SearchAsync(); }
        catch (Exception ex)
        {
            Diagnostics.Write($"Windows Update: {ex.Message}");
            ShowError(L.T("No se pudo buscar actualizaciones"));
        }
        finally
        {
            _sysSearching = false;
            RefreshMenuIfOpen();
        }
    }

    private void ConfirmSystemInstall()
    {
        if (_sysUpdates is not { Count: > 0 } list) return;
        AskConfirm("system-updates", "\uE896", L.F("¿Instalar {0} actualizaciones?", list.Count),
            L.T("Windows pedirá permiso una vez. Puedes seguir usando Churrion mientras se instalan; algunas pueden necesitar reiniciar."),
            L.T("Instalar"), () =>
            {
                if (!WindowsUpdateService.StartInstall(list))
                {
                    ShowToast(L.T("Instalación cancelada"));
                    return;
                }
                _sysInstalling = true;
                _sysProgress = null;
                _sysTimer ??= new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background, (_, _) => PollSystemInstall(), Dispatcher);
                _sysTimer.Start();
                ShowToast(L.T("Instalando actualizaciones de Windows…"));
                RefreshMenuIfOpen();
            }, allowSkip: false);
    }

    private void PollSystemInstall()
    {
        var p = WindowsUpdateService.ReadProgress();
        if (p == null) return;
        bool changed = p != _sysProgress;
        _sysProgress = p;
        if (p.Stage is "done" or "error")
        {
            _sysTimer?.Stop();
            _sysInstalling = false;
            _sysUpdates = null;
            if (p.Stage == "error")
            {
                Diagnostics.Write($"Windows Update: {p.Message}");
                ShowError(L.T("No se pudieron instalar las actualizaciones"));
            }
            else if (p.Reboot)
            {
                _sysReboot = true;
                NotifyAction("\uE777", L.F("{0} de {1} actualizaciones instaladas", p.Installed, p.Total), L.T("Hay que reiniciar para terminar"),
                    L.T("Reiniciar"), ConfirmSystemRestart);
            }
            else ShowToast(L.F("{0} de {1} actualizaciones instaladas", p.Installed, p.Total));
            changed = true;
        }
        if (changed) RefreshMenuIfOpen();
    }

    private string SystemProgressText()
    {
        if (_sysProgress is not { } p || p.Total == 0) return L.T("Preparando…");
        return p.Stage == "download"
            ? L.F("Descargando {0} de {1}", p.Index + 1, p.Total)
            : L.F("Instalando {0} de {1}", p.Index + 1, p.Total);
    }

    private void ConfirmSystemRestart() =>
        AskConfirm("system-restart", "\uE777", L.T("¿Reiniciar ahora?"), L.T("Guarda tu partida antes. Churrion se abrirá de nuevo al iniciar Windows si lo tienes configurado."),
            L.T("Reiniciar"), WindowsUpdateService.Restart, allowSkip: false);
}
