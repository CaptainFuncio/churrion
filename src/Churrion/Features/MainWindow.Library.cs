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
    private async Task LoadOwnedAsync(bool network)
    {
        try
        {
            var steamTask = OwnedLibraries.SteamAsync(network);

            var local = Task.Run(() => (OwnedLibraries.Epic(), OwnedLibraries.Gog()));
            var xboxTask = XboxOwnedAsync(network);
            _ownedSteam = await steamTask;
            (_ownedEpic, _ownedGog) = await local;
            _ownedXbox = await xboxTask;
            _gamePassGames = await GamePassLoadAsync(network);
            _library.ApplyStats(AllOwned);
            if (network) await RefreshAsync(quiet: true);
        }
        catch (Exception ex) { Debug.WriteLine($"Bibliotecas: {ex.Message}"); }
    }

    private async Task RefreshAsync(bool quiet = false)
    {
        if (_refreshing) { _refreshAgain = true; return; }
        _refreshing = true;
        try
        {
            if (!quiet) ShowToast(L.T("Buscando juegos…"), persist: true);
            var wasDownloading = _all.Where(g => !g.IsInstalled && g.DownloadProgress != null).Select(g => g.Id).ToHashSet();
            var sw = Stopwatch.StartNew();
            var installed = await _library.ScanAsync();
            Diagnostics.Write($"Escaneo de biblioteca: {sw.ElapsedMilliseconds} ms · {installed.Count} instalados");
            Merge(installed);
            UpdateDetailsDownload();
            if (!quiet) HideToast();
            foreach (var id in wasDownloading)
            {
                if (id == _pendingInstallId || !_byId.TryGetValue(id, out var ready) || !ready.IsInstalled) continue;
                Notice(NoticeKind.Download, L.T("Descarga completada"), L.F("{0} ya está listo para jugar", ready.Title), ready, L.T("Jugar"), () => PlayFromToast(ready));
            }
            ApplyView(null);
            CheckPendingOperations();
            UpdateDownloadTimer();
        }
        finally
        {
            _refreshing = false;
            if (_refreshAgain) { _refreshAgain = false; _ = RefreshAsync(quiet: true); }
        }
    }

    private void Merge(List<GameEntry> installed)
    {
        var combined = new Dictionary<string, GameEntry>();
        foreach (var g in installed) combined[g.Id] = g;
        foreach (var g in AllOwned)
        {
            if (!combined.TryGetValue(g.Id, out var have)) combined[g.Id] = g.Clone();
            else if (g.XboxProductId != null) have.XboxProductId ??= g.XboxProductId;
        }

        foreach (var id in _byId.Keys.Where(k => !combined.ContainsKey(k)).ToList()) _byId.Remove(id);
        foreach (var (id, g) in combined)
        {
            if (_byId.TryGetValue(id, out var existing)) existing.CopyFrom(g);
            else _byId[id] = g.Clone();
        }
        _all = _byId.Values.ToList();
        ApplyPendingDownloads();
    }

    private void ApplyPendingDownloads()
    {
        bool changed = false;
        foreach (var (id, since) in _settings.PendingDownloads.ToList())
        {
            if (!_byId.TryGetValue(id, out var g) || g.IsInstalled || DateTime.UtcNow - since > TimeSpan.FromHours(24))
            {
                _settings.PendingDownloads.Remove(id);
                changed = true;
                continue;
            }
            if (g.DownloadProgress == null)
            {
                g.DownloadProgress = 0;
                g.DownloadAssumed = true;
            }
        }
        if (changed) SettingsService.Save(_settings);
    }

    private void MarkPendingDownload(GameEntry g)
    {
        _settings.PendingDownloads[g.Id] = DateTime.UtcNow;
        SettingsService.Save(_settings);
        if (g.DownloadProgress == null)
        {
            g.DownloadProgress = 0;
            g.DownloadAssumed = true;
        }
        ApplyView(g.Id);
        UpdateDownloadTimer();
    }

    private void ClearPendingDownload(GameEntry g)
    {
        _settings.PendingDownloads.Remove(g.Id);
        SettingsService.Save(_settings);
        if (g.DownloadAssumed)
        {
            g.DownloadProgress = null;
            g.DownloadAssumed = false;
        }
        if (_pendingInstallId == g.Id) _pendingInstallId = null;
        ApplyView(g.Id);
        UpdateDownloadTimer();
    }

    private void PlayFromToast(GameEntry g)
    {
        if (_gridOpen) CloseStoreGrid();
        if (_menuOpen) CloseMenu();
        if (GameIsRunning(g)) ResumeRunningGame(g);
        else if (g.IsInstalled) LaunchGame(g);
    }

    private void CheckPendingOperations()
    {
        if (_pendingInstallId != null && _byId.TryGetValue(_pendingInstallId, out var inst) &&
            (inst.IsInstalled || (inst.DownloadProgress != null && !inst.DownloadAssumed)))
        {
            _pendingInstallId = null;
            BringToFront();
            if (inst.IsInstalled) Notice(NoticeKind.Download, L.F("{0} instalado", inst.Title), L.T("Listo para jugar"), inst, L.T("Jugar"), () => PlayFromToast(inst));
            else NotifyGame("\uE896", L.F("Descargando {0}", inst.Title), null, inst, L.T("Ver"), () => OpenPopup(PopupKind.DownloadItem, inst, centered: true));
        }

        if (_pendingUninstallId != null && (!_byId.TryGetValue(_pendingUninstallId, out var un) || !un.IsInstalled))
        {
            var title = un?.Title ?? L.T("El juego");
            _pendingUninstallId = null;
            BringToFront();
            ShowToast(L.F("{0} desinstalado", title));
        }
    }

    private void UpdateDownloadTimer()
    {
        bool any = _all.Any(g => !g.IsInstalled && g.DownloadProgress != null);
        if (any && !_gameMode && !_progressTimer.IsEnabled) _progressTimer.Start();
        else if (!any) _progressTimer.Stop();
        UpdateDownloadsPill();
    }

    private bool _downloadsBusy;
    private DateTime _otherDownloadsCheck;

    private async void UpdateDownloads()
    {
        if (_downloadsBusy) return;
        _downloadsBusy = true;
        try
        {
            var games = _all.Where(g => g.Source == GameSource.Steam && !g.IsInstalled && g.DownloadProgress != null && g.SteamAppId != null).ToList();
            var done = await Task.Run(() => games.Where(g =>
                SteamScanner.FindManifest(g.SteamAppId!) is { } manifest &&
                SteamScanner.ReadState(manifest) is { Installed: true }).ToList());
            if (Selected is { } sel) UpdateInfoStatus(sel);
            UpdateDetailsDownload();
            UpdateDownloadsPill();
            var others = _all.Where(g => g.Source != GameSource.Steam && !g.IsInstalled && g.DownloadProgress != null).ToList();
            bool othersDone = false;
            if (others.Count > 0 && (DateTime.UtcNow - _otherDownloadsCheck).TotalSeconds > 30)
            {
                _otherDownloadsCheck = DateTime.UtcNow;
                var ready = await _library.InstalledIdsAsync(others.Select(g => g.Source));
                othersDone = others.Any(g => ready.Contains(g.Id));
            }
            if (done.Count > 0 || othersDone) _ = RefreshAsync(quiet: true);
        }
        catch (Exception ex) { Diagnostics.Write($"Descargas: {ex.Message}"); }
        finally { _downloadsBusy = false; }
    }

    private bool PassesFilters(GameEntry g) =>
        InMyLibrary(g) &&
        (_settings.ShowHidden || !g.IsHidden) &&
        (!_settings.FavoritesOnly || g.IsFavorite) &&
        (_query.Length == 0 || g.Title.Contains(_query, StringComparison.CurrentCultureIgnoreCase));

    private void ApplyView(string? keepId)
    {
        var prevId = keepId ?? Selected?.Id;

        foreach (var g in _all)
        {
            var p = _profiles.Find(g.Id);
            g.IsFavorite = p?.Favorite == true;
            g.IsHidden = p?.Hidden == true;
            if (p?.CustomTitle is { Length: > 0 } custom)
            {
                g.DetectedTitle ??= g.Title;
                g.Title = custom;
            }
            else if (g.DetectedTitle != null)
            {
                g.Title = g.DetectedTitle;
                g.DetectedTitle = null;
            }
            g.SourceIcon = IconFor(g.Source);
        }

        var pool = _all.Where(PassesFilters).ToList();
        var byTitle = StringComparer.CurrentCultureIgnoreCase;

        foreach (var info in _rows)
        {
            if (!info.Installables)
            {
                var items = LibraryView.Apply(pool.Where(g => g.IsInstalled || g.DownloadProgress != null), _settings.Sort, null).ToList();
                _homeTotal = items.Count;
                int limit = _settings.HomeLimit;
                if (limit > 0 && items.Count > limit)
                {
                    items = items.Take(limit).ToList();
                    _moreCard.Title = L.F("Ver los {0}", _homeTotal);
                    items.Add(_moreCard);
                }
                info.Row.Infinite = _settings.InfiniteRow && limit == 0;
                var sub = _query.Length > 0
                    ? L.F("Resultados de «{0}»", _query)
                    : _settings.FavoritesOnly ? L.F("{0}  ·  Favoritos", LibraryView.Name(_settings.Sort)) : LibraryView.Name(_settings.Sort);
                info.Row.SetHeader(info.Title, sub);
                info.Row.SetItems(items, prevId);
            }
            else
            {
                _groups.Clear();
                _installParts.Clear();
                foreach (var src in InstallSources)
                {
                    var part = pool.Where(g => g.Source == src && !g.IsInstalled && g.DownloadProgress == null)
                                   .OrderBy(g => g.Title, byTitle)
                                   .ToList();
                    if (part.Count == 0) continue;
                    _groups.Add((src, part.Count));
                    _installParts[src] = part;
                }
                if (_installTab is not { } tab || !_installParts.ContainsKey(tab))
                    _installTab = _groups.Count > 0 ? _groups[0].Source : null;
                var shown = _installTab is { } t ? _installParts[t] : new List<GameEntry>();
                info.Row.SetItems(shown, prevId);
                UpdateInstallHeader();
            }
        }

        if (!RowAvailable(_rowIndex)) _rowIndex = Math.Max(0, NextRow(+1, -1) ?? 0);
        ActivateRow(_rowIndex, animate: false);
        if (_gridOpen) RefreshGrid();
        else Dispatcher.BeginInvoke(WarmGridCovers, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
    }

    private bool _gridWarmed;

    private async void WarmGridCovers()
    {
        if (_gridWarmed || _gridOpen || _all.Count == 0) return;
        _gridWarmed = true;
        try
        {
            var first = SortGrid(_all.Where(g => !g.IsMoreCard && InGridFilter(g) && InMyLibrary(g))).Take(GridColumns * 3).ToList();
            foreach (var g in first)
            {
                if (_gridOpen) return;
                await _coverGate.WaitAsync();
                try { await _art.GetAsync(g, ArtKind.Cover, CancellationToken.None); }
                finally { _coverGate.Release(); }
            }
        }
        catch (Exception ex) { Diagnostics.Write($"Precarga de portadas: {ex.Message}"); }
    }

    private bool RowAvailable(int i) => i >= 0 && i < _rows.Count && !_rows[i].Installables && _rows[i].Row.Count > 0;

    private int? NextRow(int dir, int? from = null)
    {
        for (int i = (from ?? _rowIndex) + dir; i >= 0 && i < _rows.Count; i += dir)
            if (RowAvailable(i)) return i;
        return null;
    }

    private void ActivateRow(int index, bool animate)
    {
        _rowIndex = index;
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i].Row;
            row.IsActive = i == index && _topFocus == null && !_shelfOpen && !(_tabsFocused && _rows[i].Installables);
            PlaceRow(row, RowAvailable(i), Math.Sign(i - index), animate);
        }
        UpdateRowHint();

        if (RowAvailable(index) && ActiveRow.Selected is { } g)
        {
            HomeEmpty.Hide();
            ShowSelection(g);
        }
        else
        {
            _artCts?.Cancel();
            _shownId = null;
            LogoImage.Visibility = Visibility.Collapsed;
            InfoStatus.Visibility = Visibility.Collapsed;
            TitleText.BeginAnimation(OpacityProperty, null);
            TitleText.Opacity = 1;
            int installedCount = _all.Count(x => x.IsInstalled || x.DownloadProgress != null);
            int toInstall = _all.Count(x => !x.IsInstalled && x.DownloadProgress == null && InstallSources.Contains(x.Source) && InMyLibrary(x));
            string hint = "";
            if (_all.Count == 0 && _homeLoading)
            {
                TitleText.Text = "";
                HomeEmpty.Hide();
            }
            else if (_all.Count == 0)
            {
                TitleText.Text = "";
                HomeEmpty.Show("\uE7FC", L.T("Aún no hay juegos"),
                    _stores.Any(s => s.State == StoreState.Installed)
                        ? L.T("Abre tu tienda e inicia sesión para que aparezcan aquí tus juegos, o añade uno a mano.")
                        : L.T("Instala o vincula una tienda como Steam o Epic y aquí aparecerán tus juegos."),
                    L.T("Vincular tiendas"), () => { OpenMenu(); BuildMenu(MenuPage.Platforms); });
            }
            else if (installedCount == 0)
            {
                TitleText.Text = "";
                HomeEmpty.Show("\uE896", L.T("Aún no tienes juegos instalados"),
                    toInstall > 0 ? L.F("Tienes {0} juegos esperando en Por instalar.", toInstall) : L.T("Añade un juego desde Menú › Añadir juego."),
                    toInstall > 0 ? L.T("Ir a Por instalar") : null, toInstall > 0 ? () => OpenStoreGrid(filter: "available") : null);
            }
            else
            {
                HomeEmpty.Hide();
                TitleText.Text = L.T("Sin resultados");
                hint = _query.Length > 0 ? L.T("Prueba con otra búsqueda o pulsa B para borrarla.") : L.T("Revisa los filtros en Menú › Biblioteca.");
            }
            TitleText.Visibility = Visibility.Visible;
            InfoArt.Visibility = Visibility.Visible;
            UpdateHero(null);
            InfoExtra.Visibility = Visibility.Collapsed;
            InfoStatus.Text = hint;
            InfoStatus.Visibility = hint.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ShowHero(null);
        }
        UpdateCovers();
        UpdateMainHints();
    }

    private static void PlaceRow(GameRow row, bool available, int pos, bool animate)
    {
        if (!available) { row.Visibility = Visibility.Collapsed; return; }

        var tt = (TranslateTransform)row.RenderTransform;
        double y = pos * RowOffset, op = pos == 0 ? 1 : 0;
        row.IsHitTestVisible = pos == 0;

        if (!animate || (pos != 0 && row.Visibility != Visibility.Visible))
        {
            tt.BeginAnimation(TranslateTransform.YProperty, null);
            row.BeginAnimation(OpacityProperty, null);
            tt.Y = y;
            row.Opacity = op;
            row.Visibility = pos == 0 ? Visibility.Visible : Visibility.Hidden;
            return;
        }

        row.Visibility = Visibility.Visible;
        var fade = Anim(op, pos == 0 ? 260 : 180);
        if (pos != 0) fade.Completed += (_, _) => { if (!row.IsHitTestVisible) row.Visibility = Visibility.Hidden; };
        tt.BeginAnimation(TranslateTransform.YProperty, Anim(y, 280));
        row.BeginAnimation(OpacityProperty, fade);
    }

    private void UpdateRowHint()
    {
        var down = NextRow(+1);
        var up = NextRow(-1);
        var target = down ?? up;
        if (target is not int t)
        {
            bool shelf = StoresAvailable && RowAvailable(_rowIndex) && !ActiveRowInfo.Installables;
            RowHint.Visibility = shelf ? Visibility.Visible : Visibility.Collapsed;
            RowHintIcon.Text = "\uE70D";
            RowHintText.Text = L.T("Tiendas");
            RowHint.Tag = -2;
            return;
        }
        RowHint.Visibility = Visibility.Visible;
        RowHintIcon.Text = down != null ? "\uE70D" : "\uE70E";
        RowHintText.Text = _rows[t].Title;
        RowHint.Tag = t;
    }

    private static string SourceName(GameSource s) => s switch
    {
        GameSource.Steam => "Steam",
        GameSource.Epic => "Epic Games",
        GameSource.GOG => "GOG",
        GameSource.Xbox => "Xbox",
        GameSource.GamePass => "Game Pass",
        GameSource.EA => "EA app",
        GameSource.Ubisoft => "Ubisoft Connect",
        GameSource.BattleNet => "Battle.net",
        _ => L.T("Añadido")
    };

    private RowInfo InstallRow => _rows.First(r => r.Installables);

    private void UpdateInstallHeader()
    {
        var row = InstallRow.Row;
        row.SetHeader(L.T("Por instalar"), "");
        row.SetChips(_groups.Select(x => (IconFor(x.Source), SourceName(x.Source), x.Source == _installTab)).ToList(),
                     _tabsFocused && ActiveRowInfo.Installables);
    }

    private void SelectTab(int dir)
    {
        if (_groups.Count == 0) return;
        int cur = Math.Max(0, _groups.FindIndex(g => g.Source == _installTab));
        int next = Math.Clamp(cur + dir, 0, _groups.Count - 1);
        if (next == cur) return;
        ShowTab(_groups[next].Source);
    }

    private void ShowTab(GameSource source)
    {
        if (!_installParts.TryGetValue(source, out var games)) return;
        _installTab = source;
        InstallRow.Row.SetItems(games, null);
        UpdateInstallHeader();
        UpdateMainHints();
    }

    private void FocusTabs(bool on)
    {
        _tabsFocused = on;
        InstallRow.Row.IsActive = !on && ActiveRowInfo.Installables && _topFocus == null;
        UpdateInstallHeader();
        UpdateMainHints();
    }

    private void Row_ChipClicked(GameRow row, int index)
    {
        if (_menuOpen || _popupOpen || index >= _groups.Count) return;
        if (_topFocus != null) FocusTop(null);
        int i = _rows.FindIndex(r => r.Row == row);
        if (i != _rowIndex) SwitchRow(i);
        ShowTab(_groups[index].Source);
        if (_tabsFocused) FocusTabs(false);
    }

    private void ShowInstallGroup(GameSource source)
    {
        var idx = _rows.FindIndex(r => r.Installables);
        if (idx < 0 || !_installParts.ContainsKey(source)) { ShowToast(L.T("No hay juegos por instalar")); return; }
        OpenStoreGrid(source, "available");
    }

    private void GoHome()
    {
        if (_shelfOpen) CloseAppsPage();
        if (_topFocus != null) FocusTop(null);
        if (_tabsFocused) FocusTabs(false);
        int home = _rows.FindIndex(r => !r.Installables);
        if (home >= 0 && home != _rowIndex && RowAvailable(home)) SwitchRow(home);
    }

    private void SwitchRow(int target)
    {
        if (!RowAvailable(target) || target == _rowIndex) return;
        if (_tabsFocused) { _tabsFocused = false; UpdateInstallHeader(); }
        if (Selected?.Id is { } keep)
        {
            var idx = _rows[target].Row.IndexOf(keep);
            if (idx >= 0) _rows[target].Row.Select(idx, animate: false);
        }
        ActivateRow(target, animate: true);
    }

    private readonly GameEntry _moreCard = new() { Id = "__more__", IsMoreCard = true };
    private int _homeTotal;

    private void ShowMoreInfo()
    {
        _shownId = _moreCard.Id;
        _artCts?.Cancel();
        AnimateInfoIn();
        LogoImage.BeginAnimation(OpacityProperty, null);
        TitleText.BeginAnimation(OpacityProperty, null);
        LogoImage.Source = null;
        LogoImage.Visibility = Visibility.Collapsed;
        TitleText.Opacity = 1;
        TitleText.Text = L.T("Todos tus juegos");
        TitleText.Visibility = Visibility.Visible;
        InfoArt.Visibility = Visibility.Visible;
        InfoStatus.Visibility = Visibility.Collapsed;
        InfoExtra.Children.Clear();
        InfoExtra.Children.Add(new TextBlock
        {
            Text = L.F("{0} juegos instalados. Pulsa A para verlos todos en Biblioteca.", _homeTotal),
            FontSize = TypeScale.Body, Foreground = InfoText, Margin = new Thickness(2, 0, 0, 0)
        });
        InfoExtra.Visibility = Visibility.Visible;
        ApplyInfoAlign();
    }

    private void ShowSelection(GameEntry g)
    {
        if (g.IsMoreCard) ShowMoreInfo();
        else OnGameSelected(g);
    }

    private void Row_SelectionChanged(GameRow row, GameEntry g)
    {
        if (row != ActiveRow) return;
        ShowSelection(g);
        UpdateCovers();
        UpdateMainHints();
    }

    private void Row_CardClicked(GameRow row, int index)
    {
        if (_menuOpen || _popupOpen || _kbOpen || _artPickerOpen || RecentlySwiped) return;
        if (_topFocus != null) FocusTop(null);
        if (_tabsFocused) FocusTabs(false);
        var i = _rows.FindIndex(r => r.Row == row);
        if (i != _rowIndex) { SwitchRow(i); return; }
        if (index == row.SelectedIndex) PrimaryAction();
        else row.Select(index, animate: true);
    }

    private void UpdateCovers()
    {
        bool wide = _layout.Wide;
        var load = ActiveRow.Range(3, 12).ToList();
        var keep = new HashSet<GameEntry>(ActiveRow.Range(20, 30));
        foreach (var info in _rows) keep.UnionWith(info.Row.Range(2, 11));
        var keepCovers = wide ? new HashSet<GameEntry>() : new HashSet<GameEntry>(keep);
        if (_gridOpen) keepCovers.UnionWith(_gridCells.Select(c => c.Game));
        var keepBanners = wide ? keep : new HashSet<GameEntry>();

        foreach (var g in _all)
        {
            if ((g.Cover != null || g.CoverRequested) && !keepCovers.Contains(g)) ResetCover(g);
            if ((g.Banner != null || g.BannerRequested) && !keepBanners.Contains(g)) ResetBanner(g);
        }
        foreach (var g in load) _ = wide ? LoadBannerAsync(g) : LoadCoverAsync(g);
    }

    private static void ResetCover(GameEntry g)
    {
        g.Cover = null;
        g.CoverRequested = false;
        g.CoverState = ArtLoad.None;
    }

    private static void ResetBanner(GameEntry g)
    {
        g.Banner = null;
        g.BannerRequested = false;
        g.BannerState = ArtLoad.None;
    }

    private async Task LoadCoverAsync(GameEntry g)
    {
        if (g.CoverRequested || g.IsMoreCard) return;
        g.CoverRequested = true;
        if (_art.PeekCover(g) is { } ready)
        {
            g.Cover = ready;
            g.CoverState = ArtLoad.Ready;
            return;
        }
        if (g.Cover == null) g.CoverState = ArtLoad.Loading;

        await _coverGate.WaitAsync();
        try
        {
            if (!g.CoverRequested) return;
            var img = await _art.GetAsync(g, ArtKind.Cover, CancellationToken.None);
            if (!g.CoverRequested) return;
            if (img != null) g.Cover = img;
            g.CoverState = img != null ? ArtLoad.Ready : ArtLoad.Missing;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Portada {g.Title}: {ex.Message}");
            if (g.CoverRequested) g.CoverState = ArtLoad.Missing;
        }
        finally { _coverGate.Release(); }
    }

    private async Task LoadBannerAsync(GameEntry g)
    {
        if (g.BannerRequested || g.IsMoreCard) return;
        g.BannerRequested = true;
        if (g.Banner == null) g.BannerState = ArtLoad.Loading;

        await _coverGate.WaitAsync();
        try
        {
            if (!g.BannerRequested) return;
            ImageSource? img = await _art.GetBannerAsync(g, CancellationToken.None);
            img ??= await _art.GetAsync(g, ArtKind.Cover, CancellationToken.None);
            if (!g.BannerRequested) return;
            if (img != null) g.Banner = img;
            g.BannerState = img != null ? ArtLoad.Ready : ArtLoad.Missing;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Banner {g.Title}: {ex.Message}");
            if (g.BannerRequested) g.BannerState = ArtLoad.Missing;
        }
        finally { _coverGate.Release(); }
    }

    private static string? PlayedSummary(GameEntry g)
    {
        var parts = new List<string>();
        if (g.PlayMinutes >= 1) parts.Add(L.F("{0} jugadas", FormatPlaytime(g.PlayMinutes)));
        if (g.LastPlayed is { } last)
        {
            var days = (DateTime.Now.Date - last.Date).Days;
            parts.Add(days <= 0 ? L.T("Jugado hoy")
                    : days == 1 ? L.T("Jugado ayer")
                    : days < 30 ? L.F("Jugado hace {0} días", days)
                    : L.F("Jugado por última vez el {0}", last.ToString("d")));
        }
        return parts.Count == 0 ? null : string.Join("  ·  ", parts);
    }

    private void UpdateHero(GameEntry? g)
    {
        if (g == null)
        {
            InfoStore.Visibility = Visibility.Collapsed;
            return;
        }
        InfoStoreText.Text = SourceName(g.Source);
        InfoStoreIcon.Source = g.SourceIcon;
        InfoStoreIcon.Visibility = g.SourceIcon == null ? Visibility.Collapsed : Visibility.Visible;
        InfoStore.Visibility = _settings.ShowStoreTag ? Visibility.Visible : Visibility.Collapsed;
    }

    private void AnimateInfoIn()
    {
        if (Customization.ReducedMotion) return;
        if (_settings.HeroTransition == "parallax" && _heroDir != 0)
        {
            InfoPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(300)));
            InfoShift.BeginAnimation(TranslateTransform.YProperty, null);
            InfoShift.Y = 0;
            InfoShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(_heroDir * 140, 0, Motion.T(480))
            {
                EasingFunction = Motion.Out
            });
            return;
        }
        InfoShift.BeginAnimation(TranslateTransform.XProperty, null);
        InfoShift.X = 0;
        InfoPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0.35, 1, Motion.T(260)));
        InfoShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(16, 0, Motion.T(320))
        {
            EasingFunction = Motion.Out
        });
    }

    private void TopBar_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        OpenQuickMenu();
    }

    private void UpdateInfoStatus(GameEntry g)
    {
        InfoStore.Visibility = Visibility.Collapsed;
        InfoStatus.Visibility = Visibility.Collapsed;
        string? status = GameIsRunning(g) ? L.T("Abierto ahora")
                       : g.IsInstalled ? null
                       : g.DownloadProgress != null ? L.T("Descargando")
                       : L.T("No instalado");
        BuildInfoExtra(g, status);
    }

    private async void OnGameSelected(GameEntry g)
    {
        UpdateInfoStatus(g);
        if (g.Id == _shownId) return;
        _shownId = g.Id;
        AnimateInfoIn();

        LogoImage.BeginAnimation(OpacityProperty, null);
        TitleText.BeginAnimation(OpacityProperty, null);
        LogoImage.Source = null;
        LogoImage.Visibility = Visibility.Collapsed;
        TitleText.Visibility = Visibility.Collapsed;
        TitleText.Text = g.Title;
        InfoArt.Visibility = _settings.HomeTitle == "none" ? Visibility.Collapsed : Visibility.Visible;

        _artCts?.Cancel();
        _artCts = new CancellationTokenSource();
        var ct = _artCts.Token;

        try
        {
            await Task.Delay(120, ct);

            _ = ShowLogoWhenReadyAsync(_art.GetAsync(g, ArtKind.Logo, ct), ct);

            var hero = await _art.GetAsync(g, ArtKind.Hero, ct);
            if (ct.IsCancellationRequested) return;

            ImageSource? ambient = null, soft = null;
            if (hero != null)
            {
                if (_blurCache.TryGetValue(g.Id, out var cached))
                {
                    (ambient, soft) = cached;
                }
                else
                {
                    (ambient, soft) = await Task.Run(() =>
                        ((ImageSource)ImageFx.Blur(hero, 64, 2, 3), (ImageSource)ImageFx.Blur(hero, 220, 3, 3)), ct);
                    _blurCache[g.Id] = (ambient, soft);
                    _blurOrder.Enqueue(g.Id);
                    while (_blurOrder.Count > 12) _blurCache.Remove(_blurOrder.Dequeue());
                }
                if (ct.IsCancellationRequested) return;
            }
            ShowHero(hero, ambient, soft);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { Debug.WriteLine($"Arte: {ex.Message}"); }
    }

    private async Task ShowLogoWhenReadyAsync(Task<BitmapImage?> logoTask, CancellationToken ct)
    {
        BitmapImage? logo = null;
        try { logo = await logoTask; }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) { Debug.WriteLine($"Logo: {ex.Message}"); }
        if (ct.IsCancellationRequested) return;

        var fadeIn = new DoubleAnimation(0, 1, Motion.T(220));
        LogoImage.Source = logo;
        ApplyHomeTitle();
        if (LogoImage.Visibility == Visibility.Visible) LogoImage.BeginAnimation(OpacityProperty, fadeIn);
        if (TitleText.Visibility == Visibility.Visible) TitleText.BeginAnimation(OpacityProperty, fadeIn);
    }

    private void ApplyHomeTitle()
    {
        if (_shownId == null) return;
        var mode = _settings.HomeTitle;
        bool hasLogo = LogoImage.Source != null;
        InfoArt.Visibility = mode == "none" ? Visibility.Collapsed : Visibility.Visible;
        LogoImage.Visibility = mode == "logo" && hasLogo ? Visibility.Visible : Visibility.Collapsed;
        TitleText.Visibility = mode == "name" || (mode == "logo" && !hasLogo) ? Visibility.Visible : Visibility.Collapsed;
        TitleText.BeginAnimation(OpacityProperty, null);
        TitleText.Opacity = 1;
        LogoImage.BeginAnimation(OpacityProperty, null);
        LogoImage.Opacity = 1;
    }

    private static void SetSlot(Grid slot, ImageSource? hero, ImageSource? ambient, ImageSource? soft)
    {
        ((Image)slot.Children[0]).Source = ambient;
        ((Image)slot.Children[1]).Source = hero;
        var glass = (Grid)slot.Children[2];
        ((Image)glass.Children[0]).Source = ambient;
        ((Image)glass.Children[1]).Source = soft;
    }

    private void ShowHero(ImageSource? img, ImageSource? ambient = null, ImageSource? soft = null)
    {
        if (_settings.Background == "blur" && soft != null) img = soft;
        else if (_settings.Background == "theme") { img = null; ambient = null; soft = null; }
        if (ReferenceEquals(img, _heroShown) && !_heroForce) return;
        _heroForce = false;
        _heroShown = img;
        _ambientShown = ambient;
        _softShown = soft;
        var ver = ++_heroVersion;

        var front = _frontIsA ? SlotA : SlotB;
        var back = _frontIsA ? SlotB : SlotA;

        SetSlot(back, img, ambient, soft);
        if (HeroTransforms(back) is var (zoom, pan))
        {
            StopHero(zoom, pan);
            if (!Customization.ReducedMotion && img != null) AnimateHeroIn(zoom, pan, Math.Max(back.ActualWidth, ((FrameworkElement)back.Children[1]).ActualWidth));
        }
        _heroDir = 0;
        Panel.SetZIndex(back, 1);
        Panel.SetZIndex(front, 0);
        back.BeginAnimation(OpacityProperty, null);
        back.Opacity = 0;

        int fadeMs = Customization.ReducedMotion ? 300 : _settings.HeroTransition switch
        {
            "fade" => 560, "slide" => 360, "zoom" => 420, "drift" => 700, "parallax" => 420, "none" => 1, _ => 300
        };
        var fade = Anim(1, fadeMs);
        fade.Completed += (_, _) =>
        {
            if (ver != _heroVersion) return;
            front.BeginAnimation(OpacityProperty, null);
            front.Opacity = 0;
            SetSlot(front, null, null, null);
        };
        back.BeginAnimation(OpacityProperty, fade);
        _frontIsA = !_frontIsA;
    }

    private int _heroDir;

    private void AnimateHeroIn(ScaleTransform zoom, TranslateTransform pan, double width)
    {
        width = Math.Max(1, width);
        double Cover(double shift) => 1 + 2 * Math.Abs(shift) / width + 0.004;
        void Zoom(double from, double to, int ms, IEasingFunction ease)
        {
            var a = new DoubleAnimation(_heroBase * from, _heroBase * to, Motion.T(ms)) { EasingFunction = ease };
            zoom.BeginAnimation(ScaleTransform.ScaleXProperty, a);
            zoom.BeginAnimation(ScaleTransform.ScaleYProperty, a);
        }
        void Pan(double from, double to, int ms, IEasingFunction ease) =>
            pan.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from, to, Motion.T(ms)) { EasingFunction = ease });

        int dir = _heroDir == 0 ? 1 : _heroDir;
        switch (_settings.HeroTransition)
        {
            case "fade":
            case "none":
                break;
            case "slide":
                Zoom(Cover(180), 1, 620, Motion.Out);
                Pan(dir * 180, 0, 620, Motion.Out);
                break;
            case "zoom":
                Zoom(1.18, 1, 900, Motion.Out);
                break;
            case "parallax":
                Zoom(Math.Max(1.05, Cover(70)), 1, 900, Motion.Out);
                Pan(dir * 70, 0, 900, Motion.Out);
                break;
            case "drift":
                var slow = new SineEase { EasingMode = EasingMode.EaseInOut };
                double start = Cover(40);
                Zoom(start, Math.Max(1.1, start + 0.04), 18000, slow);
                Pan(dir * 40, -dir * 40, 18000, slow);
                break;
            default:
                Zoom(Math.Max(1.06, Cover(34)), 1, 1400, Motion.Out);
                if (_heroDir != 0) Pan(dir * 34, 0, 900, Motion.Out);
                break;
        }
    }

    private static (ScaleTransform Zoom, TranslateTransform Pan)? HeroTransforms(Grid slot) =>
        slot.Children[1] is Image { RenderTransform: TransformGroup group } && group.Children.Count == 2 &&
        group.Children[0] is ScaleTransform zoom && group.Children[1] is TranslateTransform pan
            ? (zoom, pan) : null;

    private void StopHero(ScaleTransform zoom, TranslateTransform pan)
    {
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        pan.BeginAnimation(TranslateTransform.XProperty, null);
        zoom.ScaleX = zoom.ScaleY = _heroBase;
        pan.X = 0;
    }

    private ImageSource? IconFor(GameSource source) =>
        _stores.FirstOrDefault(s => s.Source == (source == GameSource.GamePass ? GameSource.Xbox : source))?.Icon;

    private void ReloadArt()
    {
        _art.ClearCache();
        _blurCache.Clear();
        _blurOrder.Clear();
        foreach (var g in _all) { ResetCover(g); ResetBanner(g); }
        _shownId = null;
        ApplyView(Selected?.Id);
    }

    private void RefreshGameArt(GameEntry g)
    {
        ResetCover(g);
        ResetBanner(g);
        _blurCache.Remove(g.Id);
        if (_shownId == g.Id)
        {
            _shownId = null;
            OnGameSelected(g);
        }
        UpdateCovers();
        if (_gridOpen) LoadGridCovers(GridRowOf(_gridIndex));
        if (_detailsOpen && _detailsGame == g) _ = RefreshDetailsArtAsync(g);
    }
}
