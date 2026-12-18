using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private readonly HashSet<string> _silentInstalls = new();

    private async Task InstallSteamSilentAsync(GameEntry g)
    {
        CloseMenu();
        ClosePopup();
        if (!_silentInstalls.Add(g.Id)) return;
        try
        {
            ShowToast(L.F("Preparando la descarga de {0}…", g.Title), persist: true);
            var result = await SteamInstaller.InstallAsync(g);
            Diagnostics.Write($"Instalación silenciosa {g.Title}: {result}");
            switch (result)
            {
                case SteamInstallResult.Started:
                case SteamInstallResult.Restarted:
                    g.DownloadProgress ??= 0;
                    ShowToast(result == SteamInstallResult.Restarted
                        ? L.F("Descargando {0} · Steam se ha reiniciado en segundo plano", g.Title)
                        : L.F("Descargando {0} en segundo plano", g.Title));
                    await RefreshAsync(quiet: true);
                    UpdateDownloadTimer();
                    _ = VerifySilentInstallAsync(g.Id);
                    break;
                case SteamInstallResult.Busy:
                    OpenSteamInstallDialog(g, L.T("Steam está ejecutando un juego: confirma la instalación en Steam"));
                    break;
                default:
                    OpenSteamInstallDialog(g, L.F("Confirma la instalación de {0} en {1}", g.Title, g.SourceLabel));
                    break;
            }
        }
        finally { _silentInstalls.Remove(g.Id); }
    }

    private void OpenSteamInstallDialog(GameEntry g, string message)
    {
        if (!GameManager.Install(g))
        {
            ShowError(L.F("No se puede instalar {0} desde aquí", g.Title));
            return;
        }
        _pendingInstallId = g.Id;
        ShowToast(message, persist: true);
    }

    private async Task VerifySilentInstallAsync(string id)
    {
        var until = DateTime.UtcNow.AddSeconds(150);
        while (DateTime.UtcNow < until)
        {
            await Task.Delay(TimeSpan.FromSeconds(10));
            if (!_byId.TryGetValue(id, out var g) || g.SteamAppId == null) return;
            if (g.IsInstalled) return;
            var manifest = SteamScanner.FindManifest(g.SteamAppId);
            if (manifest == null) break;
            if (SteamScanner.ReadState(manifest) is { } s && (s.Total > 0 || s.Done > 0 || s.Installed)) return;
        }
        if (!_byId.TryGetValue(id, out var game) || game.IsInstalled) return;
        Diagnostics.Write($"Instalación silenciosa {game.Title}: Steam no empezó la descarga, se abre su ventana");
        SteamInstaller.Cancel(game);
        OpenSteamInstallDialog(game, L.T("Steam no empezó la descarga: confírmala en Steam"));
    }

    private List<GameEntry> ActiveDownloads() =>
        _all.Where(g => !g.IsInstalled && g.DownloadProgress != null).OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList();

    private void UpdateDownloadsPill()
    {
        var list = ActiveDownloads();
        bool show = list.Count > 0;
        bool was = DownloadsBar.Visibility == Visibility.Visible;
        if (show)
        {
            DownloadsTitle.Text = list.Count == 1 ? list[0].Title : L.F("{0} descargas", list.Count);
            DownloadsPercent.Text = L.T("Descargando");
        }
        if (show == was)
        {
            if (show) RefreshPopupIf(PopupKind.Downloads);
            return;
        }

        DownloadsBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        PlaceInfoPanel();
        if (show)
        {
            DownloadsBar.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(260)));
            DownloadsArrow.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-3, 3, Motion.T(700))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = Motion.InOut
            });
        }
        else
        {
            DownloadsArrow.BeginAnimation(TranslateTransform.YProperty, null);
            if (_topFocus is int f && _topIcons[f] == TopDownloads) FocusTop(0);
            RefreshPopupIf(PopupKind.Downloads);
        }
    }

    private string DownloadsSummary()
    {
        var list = ActiveDownloads();
        if (list.Count == 0) return "";
        return L.F("{0} descargando", list.Count);
    }

    private void BuildDownloadItems(List<MenuEntry> items)
    {
        var list = ActiveDownloads();
        if (list.Count == 0)
        {
            items.Add(MenuEntry.Header(L.T("No hay descargas en curso")));
            return;
        }
        foreach (var g in list)
        {
            var game = g;
            items.Add(new(game.SourceIcon == null ? "\uE896" : "", game.Title, L.T("Descargando"), () =>
            {
                _popupGame = game;
                PushPopup(PopupKind.DownloadItem);
            })
            {
                Image = game.SourceIcon,
                IsLink = true
            });
        }
    }

    private void ShowGameInRow(GameEntry game)
    {
        ClosePopup();
        FocusTop(null);
        int idx = ActiveRow.IndexOf(game.Id);
        if (idx >= 0) ActiveRow.Select(idx, animate: true);
    }

    private void BuildDownloadActions(List<MenuEntry> items, GameEntry game, bool includeView)
    {
        items.Add(new("\uE8A7", L.F("Ver la descarga en {0}", SourceName(game.Source)), "", () => OpenStoreDownloads(game)) { IsLink = true });
        if (game.Source != GameSource.Steam)
            items.Add(new("\uE711", L.T("Ya no se está descargando"), L.T("Quitar el aviso"), () =>
            {
                ClearPendingDownload(game);
                if (_popupOpen && _popup == PopupKind.DownloadItem) PopupBack();
                else RefreshPopup();
            }));
        if (includeView)
            items.Add(new("\uE8A7", L.T("Ver en Inicio"), "", () => ShowGameInRow(game)));
    }

    private void OnActivatedAfterStoreInstall()
    {
        if (_pendingInstallId == null || !_byId.TryGetValue(_pendingInstallId, out var g)) return;
        if (g.Source == GameSource.Steam || g.IsInstalled) return;
        _pendingInstallId = null;
        NotifyGame("\uE896", L.F("Descargando {0}", g.Title), L.F("En {0}. Te aviso cuando esté listo.", SourceName(g.Source)), g);
    }

    private void OpenStoreDownloads(GameEntry g)
    {
        ClosePopup();
        bool ok = g.Source switch
        {
            GameSource.Steam => OpenUri("steam://open/downloads"),
            GameSource.Epic => OpenUri("com.epicgames.launcher://store/library"),
            _ => _stores.FirstOrDefault(s => s.Source == g.Source) is { } store && StoreService.Launch(store)
        };
        if (ok) ShowToast(L.F("Abriendo {0}…", SourceName(g.Source)));
        else ShowError(L.F("No se pudo abrir {0}", SourceName(g.Source)));
    }

    private static bool OpenUri(string uri)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true });
            return true;
        }
        catch { return false; }
    }

    private static string FormatSize(long bytes)
    {
        double gb = bytes / 1_073_741_824.0;
        return gb >= 1 ? string.Format(CultureInfo.CurrentCulture, "{0:0.0} GB", gb)
                       : string.Format(CultureInfo.CurrentCulture, "{0:0} MB", bytes / 1_048_576.0);
    }

}
