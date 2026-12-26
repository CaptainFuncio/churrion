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

    private string UpdatesSummary
    {
        get
        {
            int pending = (_update != null ? 1 : 0) + (_sysUpdates?.Count ?? 0);
            if (_sysInstalling) return SystemProgressText();
            if (_sysReboot) return L.T("Reinicio pendiente");
            if (pending > 0) return L.F("{0} disponibles", pending);
            return L.F("Versión {0}", UpdateService.CurrentText);
        }
    }

    private void BuildUpdatesPage(List<MenuEntry> items)
    {
        if (_sysReboot)
            items.Add(new("\uE777", L.T("Reiniciar ahora"), L.T("Para terminar de instalar"), ConfirmSystemRestart));

        items.Add(MenuEntry.Header("Churrion"));
        items.Add(new("\uE946", L.T("Versión"), UpdateService.CurrentText, () => { }));
        if (_update is { } upd)
            items.Add(new("\uE896", L.F("Instalar versión {0}", upd.Tag.TrimStart('v', 'V')), IsBusy("update-install") ? L.F("Descargando… {0} %", (int)(_updateProgress * 100)) : "",
                () => RunBusy("update-install", InstallUpdateAsync)) { Busy = IsBusy("update-install") });
        else
            items.Add(new("\uE72C", L.T("Buscar actualizaciones"), IsBusy("updates") ? L.T("Buscando…") : L.T("Al día"),
                () => RunBusy("updates", () => CheckUpdatesAsync(quiet: false))) { Busy = IsBusy("updates") });

        if (_sysInstalling)
        {
            items.Add(MenuEntry.Header(L.T("Windows y drivers")));
            items.Add(new("\uE896", L.T("Instalando actualizaciones"), SystemProgressText(), () => { }) { Busy = true });
            if (_sysProgress?.Title is { Length: > 0 } t) items.Add(new("", t, "", () => { }) { Indent = true });
            return;
        }
        if (_sysSearching)
        {
            items.Add(MenuEntry.Header(L.T("Windows y drivers")));
            items.Add(new("\uE72C", L.T("Buscando actualizaciones"), L.T("Puede tardar un par de minutos"), () => { }) { Busy = true });
            return;
        }
        if (_sysUpdates == null)
        {
            items.Add(MenuEntry.Header(L.T("Windows y drivers")));
            items.Add(new("\uE72C", L.T("Buscar actualizaciones"), "", () => _ = SearchSystemUpdatesAsync()));
            return;
        }

        var software = _sysUpdates.Where(u => !u.Driver).ToList();
        var drivers = _sysUpdates.Where(u => u.Driver).ToList();

        items.Add(MenuEntry.Header("Windows"));
        if (software.Count == 0) items.Add(new("\uE73E", L.T("Windows está al día"), "", () => { }));
        else
        {
            items.Add(new("\uE896", L.F("Instalar todo ({0})", software.Count), SizeOf(software), () => ConfirmSystemInstall(software)));
            foreach (var u in software) items.Add(new("\uE7F8", u.Title, u.Size > 0 ? FormatSize(u.Size) : "", () => { }) { Indent = true });
        }

        items.Add(MenuEntry.Header(L.T("Drivers")));
        if (drivers.Count == 0) items.Add(new("\uE73E", L.T("Drivers al día"), "", () => { }));
        else
        {
            items.Add(new("\uE896", L.F("Instalar todo ({0})", drivers.Count), SizeOf(drivers), () => ConfirmSystemInstall(drivers)));
            foreach (var u in drivers) items.Add(new("\uE964", u.Title, u.Size > 0 ? FormatSize(u.Size) : "", () => { }) { Indent = true });
        }

        items.Add(new("\uE72C", L.T("Volver a buscar"), "", () => _ = SearchSystemUpdatesAsync()));
    }

    private static string SizeOf(List<SystemUpdate> list)
    {
        long total = list.Sum(u => u.Size);
        return total > 0 ? FormatSize(total) : "";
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

    private void ConfirmSystemInstall(List<SystemUpdate> list)
    {
        if (list.Count == 0) return;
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
            _ = SearchSystemUpdatesAsync();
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
