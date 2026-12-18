using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private CancellationTokenSource? _xboxSignIn;

    private HashSet<string> _gamePassIds = new(StringComparer.OrdinalIgnoreCase);
    private bool _xboxNoticeShown;

    private List<GameEntry> _gamePassGames = new();

    private IEnumerable<GameEntry> AllOwned => _ownedSteam.Concat(_ownedEpic).Concat(_ownedGog).Concat(VisibleXbox).Concat(VisiblePass);

    private IEnumerable<GameEntry> VisibleXbox => _ownedXbox.Where(g => _settings.GamePassTab || !IsGamePassOnly(g));

    private IEnumerable<GameEntry> VisiblePass => _settings.GamePassTab
        ? _gamePassGames.Where(g => _settings.XboxOwned.ContainsKey(g.Id) || _ownedXbox.All(x => x.Id != g.Id))
        : Enumerable.Empty<GameEntry>();

    private bool IsXboxAccountGame(GameEntry g) => g.Source == GameSource.Xbox && (_ownedXbox.Any(x => x.Id == g.Id) || _gamePassGames.Any(x => x.Id == g.Id));

    private bool IsPassEntry(GameEntry g) => g.Source == GameSource.Xbox && IsGamePassOnly(g);

    private GameSource TabOf(GameEntry g) => IsPassEntry(g) ? GameSource.GamePass : g.Source;

    private bool InMyLibrary(GameEntry g) => g.IsInstalled || !IsPassEntry(g);

    private async Task<List<GameEntry>> GamePassLoadAsync(bool network)
    {
        if (!_settings.GamePassTab) return new();
        if (_gamePassIds.Count == 0 || network) _gamePassIds = await XboxAccount.GamePassAsync(network);
        var list = await XboxAccount.GamePassGamesAsync(_gamePassIds, network);
        Diagnostics.Write($"Game Pass sección: {list.Count} juegos de {_gamePassIds.Count} {XboxAccount.LastReport}");
        return list;
    }

    private bool IsGamePassOnly(GameEntry g) =>
        _settings.XboxOwned.TryGetValue(g.Id, out var mine) ? !mine : g.XboxProductId is { } p && _gamePassIds.Contains(p);

    private void SetXboxOwned(GameEntry g, bool mine)
    {
        _settings.XboxOwned[g.Id] = mine;
        SettingsService.Save(_settings);
        bool hide = !mine && !_settings.GamePassTab && !g.IsInstalled;
        if (hide)
        {
            ClosePopup();
            ShowToast(L.F("{0} se ha marcado como de Game Pass y se oculta", g.Title));
        }
        else ShowToast(mine ? L.F("{0} se ha marcado como tuyo", g.Title) : L.F("{0} se ha marcado como de Game Pass", g.Title));
        _ = RefreshAsync(quiet: true);
        RefreshPopup();
    }

    private void XboxOwnershipNotice()
    {
        if (_xboxNoticeShown || _ownedXbox.Count == 0 || _confirmOpen) return;
        _xboxNoticeShown = true;
        AskConfirm("xboxownership", "\uE946", L.T("Tus juegos de Xbox"),
            L.T("Microsoft no indica qué juegos has comprado y cuáles jugaste con Game Pass. Los que están ahora en Game Pass van a su propia sección, «Game Pass». Si alguno es tuyo, corrígelo desde sus opciones con «Es mío»."),
            L.T("Entendido"), () => { }, allowSkip: true);
    }

    private bool XboxSignedIn => _settings.XboxRefresh.Length > 0;

    private async Task<List<GameEntry>> XboxOwnedAsync(bool network)
    {
        if (!XboxSignedIn) return new();
        if (network)
        {
            var session = await XboxAccount.SessionAsync(_settings.XboxRefresh, CancellationToken.None);
            if (session != null)
            {
                bool changed = session.Refresh != _settings.XboxRefresh || session.Gamertag != _settings.XboxGamertag;
                _settings.XboxRefresh = session.Refresh;
                if (session.Gamertag != null) _settings.XboxGamertag = session.Gamertag;
                if (changed) SettingsService.Save(_settings);
                var titles = await XboxAccount.TitlesAsync(session, CancellationToken.None);
                Diagnostics.Write(XboxAccount.LastReport);
                _gamePassIds = await XboxAccount.GamePassAsync(true);
                if (titles != null)
                    Diagnostics.Write($"Game Pass: {_gamePassIds.Count} en catálogo · {titles.Count(t => t.XboxProductId != null)} con producto · {titles.Count(IsGamePassOnly)} de Game Pass");
                if (titles != null)
                {
                    XboxAccount.SaveCache(titles);
                    return titles;
                }
            }
            else Diagnostics.Write(XboxAccount.LastReport);
        }
        _gamePassIds = await XboxAccount.GamePassAsync(false);
        return await Task.Run(XboxAccount.LoadCache);
    }

    private void BuildXboxAccountItems(List<MenuEntry> items, int owned)
    {
        items.Add(new("\uE7FC", L.T("Sección Game Pass"), _settings.GamePassTab ? L.F("Mostrar · {0}", _gamePassGames.Count) : L.T("Ocultar"), () =>
            RunBusy("gamepass", async () =>
            {
                _settings.GamePassTab = !_settings.GamePassTab;
                SettingsService.Save(_settings);
                _gamePassGames = await GamePassLoadAsync(true);
                await RefreshAsync(quiet: true);
            })) { Busy = IsBusy("gamepass") });
        if (!XboxSignedIn)
        {
            items.Add(new("\uE77B", L.T("Iniciar sesión con Microsoft"), L.T("Para ver tus juegos sin instalar"), StartXboxSignIn));
            return;
        }
        items.Add(new("\uE895", L.T("Biblioteca"), IsBusy("xbox") ? L.T("Actualizando…") : L.F("{0} juegos", owned), () =>
            RunBusy("xbox", async () =>
            {
                _ownedXbox = await XboxOwnedAsync(true);
                await RefreshAsync(quiet: true);
                ShowToast(EmptyStoreHint(GameSource.Xbox) ?? L.F("{0} juegos de tu cuenta Microsoft", VisibleXbox.Count()));
            })) { Busy = IsBusy("xbox") });
        items.Add(new("\uE77B", L.T("Cuenta Microsoft"), _settings.XboxGamertag ?? L.T("Conectada"), () =>
            AskConfirm("xboxsignout", "\uE77B", L.T("¿Cerrar sesión de Microsoft?"),
                L.T("Los juegos de Xbox sin instalar dejarán de aparecer. Los instalados siguen igual."),
                L.T("Cerrar sesión"), SignOutXbox, allowSkip: false)));
    }

    private void SignOutXbox()
    {
        _settings.XboxRefresh = "";
        _settings.XboxGamertag = null;
        SettingsService.Save(_settings);
        XboxAccount.ClearCache();
        _ownedXbox = new();
        _ = RefreshAsync(quiet: true);
        ShowToast(L.T("Sesión de Microsoft cerrada"));
        RefreshMenuIfOpen();
    }

    private async void StartXboxSignIn()
    {
        _xboxSignIn?.Cancel();
        var cts = _xboxSignIn = new CancellationTokenSource();
        ShowToast(L.T("Preparando el inicio de sesión…"), persist: true);
        var code = await XboxAccount.StartAsync(cts.Token);
        HideToast();
        if (cts.IsCancellationRequested) return;
        if (code == null)
        {
            Diagnostics.Write(XboxAccount.LastReport);
            ShowError(L.T("No se pudo conectar con Microsoft"), L.T("Reintentar"), StartXboxSignIn);
            return;
        }

        AskConfirm("xboxsignin", "\uE77B", L.T("Inicia sesión con tu cuenta Microsoft"),
            L.T("Escanea el código con el móvil, o entra en microsoft.com/link y escribe este código."),
            L.T("Otro código"), StartXboxSignIn, allowSkip: false, extra: QrView(code.QrUrl, code.UserCode, "microsoft.com/link"), closed: () => cts.Cancel());

        try
        {
            var refresh = await XboxAccount.WaitAsync(code, cts.Token);
            if (cts.IsCancellationRequested) return;
            if (refresh == null)
            {
                Diagnostics.Write(XboxAccount.LastReport);
                if (_confirmOpen && _confirmId == "xboxsignin") CloseConfirm();
                ShowError(L.T("El código ha caducado o se canceló"), L.T("Reintentar"), StartXboxSignIn);
                return;
            }
            ShowToast(L.T("Conectando con Xbox…"), persist: true);
            var session = await XboxAccount.SessionAsync(refresh, cts.Token);
            if (_confirmOpen && _confirmId == "xboxsignin")
            {
                _confirmClosed = null;
                CloseConfirm();
            }
            if (session == null)
            {
                Diagnostics.Write(XboxAccount.LastReport);
                HideToast();
                ShowError(L.T("No se pudo iniciar sesión en Xbox"), L.T("Reintentar"), StartXboxSignIn);
                return;
            }
            _settings.XboxRefresh = session.Refresh;
            _settings.XboxGamertag = session.Gamertag;
            SettingsService.Save(_settings);
            SoundService.Play(UiSound.Select);
            ShowToast(session.Gamertag != null ? L.F("Sesión iniciada como {0}", session.Gamertag) : L.T("Sesión iniciada"));
            RunBusy("xbox", async () =>
            {
                _ownedXbox = await XboxOwnedAsync(true);
                await RefreshAsync(quiet: true);
                RefreshMenuIfOpen();
            });
        }
        catch (OperationCanceledException) { }
    }

    private static UIElement QrView(string url, string? big, string caption)
    {
        var panel = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        if (QrCode.Encode(url) is { } qr)
        {
            int n = qr.GetLength(0);
            var geo = new GeometryGroup { FillRule = FillRule.Nonzero };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    if (qr[y, x]) geo.Children.Add(new RectangleGeometry(new Rect(x, y, 1, 1)));
            var drawing = new DrawingGroup();
            drawing.Children.Add(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(-4, -4, n + 8, n + 8))));
            drawing.Children.Add(new GeometryDrawing(Brushes.Black, null, geo));
            drawing.Freeze();
            var image = new Image { Source = new DrawingImage(drawing), Width = 248, Height = 248 };
            RenderOptions.SetEdgeMode(image, EdgeMode.Aliased);
            panel.Children.Add(new Border
            {
                Child = image, CornerRadius = new CornerRadius(16), Background = Brushes.White, Padding = new Thickness(8),
                HorizontalAlignment = HorizontalAlignment.Center
            });
        }
        if (big != null)
            panel.Children.Add(new TextBlock
            {
                Text = big, FontSize = TypeScale.Title * 1.4, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 24, 0, 0)
            });
        panel.Children.Add(new TextBlock
        {
            Text = caption, FontSize = TypeScale.Caption, Opacity = 0.68,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, big != null ? 4 : 20, 0, 0)
        });
        return panel;
    }

    private void InstallXboxGame(GameEntry g)
    {
        if (!StoreInstalled(GameSource.Xbox))
        {
            ShowError(L.T("Para instalar juegos de Xbox necesitas la app de Xbox. Instálala desde Menú › Tiendas."));
            return;
        }
        CloseMenu();
        ClosePopup();
        try { Process.Start(new ProcessStartInfo(XboxAccount.InstallUri(g)) { UseShellExecute = true }); }
        catch
        {
            ShowError(L.F("No se pudo abrir {0} en la app de Xbox", g.Title));
            return;
        }
        MarkPendingDownload(g);
        ShowToast(L.F("Pulsa Instalar en la app de Xbox para descargar {0}", g.Title), persist: true);
    }
}
