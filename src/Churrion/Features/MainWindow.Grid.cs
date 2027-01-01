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
    private int GridColumns => Customization.GridColumns(_settings);
    private double GridRowHeight => Customization.GridHeight(_settings) + 2 * Customization.GridVerticalMargin(_settings);

    private bool _gridOpen;
    private bool _gridSearchMode, _searchFieldFocus = true;
    private string _searchFilter = "all";
    private int _gridZone = 2, _gridIndex;
    private string _gridQuery = "";
    private GameSource? _gridTab;
    private readonly List<GridCell> _gridCells = new();
    private readonly System.Collections.ObjectModel.ObservableCollection<GridRowItem> _gridRows = new();
    private readonly List<(int Row, int Col)> _gridPos = new();
    private int _gridTop;

    private int GridStoreCount => GridTabCounts().Count;
    private int GridSearchSlot => GridStoreCount + GridSortList.Length;

    private void FocusGridHeader()
    {
        if (_gridSearchMode)
        {
            _gridZone = 3;
            _searchFieldFocus = true;
            return;
        }
        _gridZone = 1;
        _gridTop = Math.Max(0, GridTabCounts().FindIndex(c => c.Source == _gridTab));
    }

    private static readonly (string Id, string Name)[] GridFilters =
    {
        ("all", "Todos"),
        ("installed", "Instalados"),
        ("available", "Por instalar"),
        ("storage", "Almacenamiento")
    };

    private (string Id, string Name)[] GridFilterList => _gridSearchMode ? GridFilters[..3] : GridFilters;

    private string GridFilter => _gridSearchMode ? _searchFilter
        : _settings.LibraryFilter is "installed" or "available" or "storage" ? _settings.LibraryFilter : "all";

    private bool StorageMode => !_gridSearchMode && GridFilter == "storage";

    private (string Id, string Name)[] GridSortList => StorageMode ? Array.Empty<(string, string)>() : GridSortModes;

    private bool InGridFilter(GameEntry g)
    {
        if (!_settings.ShowHidden && g.IsHidden) return false;
        if (!g.IsInstalled && g.DownloadProgress != null) return false;
        return GridFilter switch
        {
            "installed" or "storage" => g.IsInstalled,
            "available" => !g.IsInstalled && InstallSources.Contains(g.Source),
            _ => g.IsInstalled || InstallSources.Contains(g.Source)
        };
    }

    private static readonly GameSource[] TabOrder =
    {
        GameSource.Steam, GameSource.Epic, GameSource.GOG, GameSource.Xbox, GameSource.GamePass,
        GameSource.Manual, GameSource.EA, GameSource.Ubisoft, GameSource.BattleNet
    };

    private List<(GameSource? Source, int Count)>? _tabCounts;
    private DateTime _tabCountsAt;

    private List<(GameSource? Source, int Count)> GridTabCounts()
    {
        if (_tabCounts != null && DateTime.UtcNow - _tabCountsAt < TimeSpan.FromSeconds(1.5)) return _tabCounts;
        _tabCounts = ComputeTabCounts();
        _tabCountsAt = DateTime.UtcNow;
        return _tabCounts;
    }

    private List<(GameSource? Source, int Count)> ComputeTabCounts()
    {
        var pool = _all.Where(InGridFilter).ToList();
        var list = new List<(GameSource? Source, int Count)> { (null, pool.Count(InMyLibrary)) };
        foreach (var src in TabOrder)
        {
            int n = pool.Count(g => TabOf(g) == src);
            if (n > 0 || (GridFilter == "available" && InstallSources.Contains(src) && StoreInstalled(src))) list.Add((src, n));
        }
        return list;
    }

    private void SetGridFilter(string id)
    {
        if (GridFilter == id) return;
        if (_gridSearchMode) _searchFilter = id;
        else
        {
            _settings.LibraryFilter = id;
            SettingsService.Save(_settings);
            _gridQuery = "";
        }
        SoundService.Play(UiSound.Tab);
        RefreshGrid(0);
        if (StorageMode) _ = MeasureStorageAsync();
        if (_gridZone == 1) _gridTop = Math.Max(0, GridTabCounts().FindIndex(c => c.Source == _gridTab));
        if (_gridZone == 2 && _gridCells.Count == 0) _gridZone = 3;
        UpdateGridFocus(true);
        if (!Customization.ReducedMotion)
            GridList.BeginAnimation(OpacityProperty, new DoubleAnimation(0.3, 1, Motion.Normal));
    }

    private void StepGridFilter(int dir)
    {
        var list = GridFilterList;
        int cur = Math.Max(0, Array.FindIndex(list, f => f.Id == GridFilter));
        int next = Math.Clamp(cur + dir, 0, list.Length - 1);
        if (next != cur) SetGridFilter(list[next].Id);
    }

    private void BuildGridFilters()
    {
        GridFilterChips.Children.Clear();
        foreach (var (id, name) in GridFilterList)
        {
            bool on = id == GridFilter;
            bool lit = on && _gridZone == 3 && _topFocus == null && !(_gridSearchMode && _searchFieldFocus) && !(_kbOpen && InlineKeyboard);
            var label = new TextBlock
            {
                Text = L.T(name), FontSize = TypeScale.Caption, FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal,
                Opacity = on ? 1 : 0.72, VerticalAlignment = VerticalAlignment.Center
            };
            var chip = new Border
            {
                Height = 46, CornerRadius = new CornerRadius(23), Padding = new Thickness(24, 0, 24, 0), Child = label, Cursor = Cursors.Hand,
                Background = on ? ThemeService.InkSolid : Brushes.Transparent
            };
            if (on) label.Foreground = ThemeService.InkInverse;
            if (lit)
            {
                chip.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
                label.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
                chip.BorderThickness = new Thickness(3);
                chip.SetResourceReference(Border.BorderBrushProperty, "RingBrush");
            }
            FocusFx.Apply(chip, lit, "gridfilter", id);
            var target = id;
            chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; SetGridFilter(target); };
            GridFilterChips.Children.Add(chip);
        }
    }
    private readonly Dictionary<string, double> _gridSizes = new();
    private CancellationTokenSource? _gridInfoCts, _gridSizeCts;
    private string? _gridInfoId;
    private double _gridSizeProgress = -1;

    private static readonly (string Id, string Name)[] GridSortModes =
    {
        ("az", "A‑Z"),
        ("recent", "Jugados hace poco")
    };

    private bool IsInstallable(GameEntry g, GameSource s) =>
        g.Source == s && !g.IsInstalled && g.DownloadProgress == null && (_settings.ShowHidden || !g.IsHidden);

    private bool StoreInstalled(GameSource source) =>
        _stores.Any(s => s.Source == source && s.State == StoreState.Installed);

    private int OwnedCount(GameSource source) => source switch
    {
        GameSource.Steam => _ownedSteam.Count,
        GameSource.Epic => _ownedEpic.Count,
        GameSource.GOG => _ownedGog.Count,
        GameSource.Xbox => VisibleXbox.Count(g => !IsGamePassOnly(g)),
        GameSource.GamePass => _gamePassGames.Count,
        _ => _all.Count(g => g.Source == source)
    };

    private string? EmptyStoreHint(GameSource source)
    {
        var name = SourceName(source);
        if (_stores.Any(s => s.Source == source && s.State == StoreState.NotInstalled) && !_all.Any(g => g.Source == source))
            return L.F("{0} no está instalada en este equipo. Instálala desde Menú › Tiendas para ver aquí tus juegos.", name);
        if (InstallSources.Contains(source) && OwnedCount(source) == 0)
            return source switch
            {
                GameSource.Steam => L.T("No encuentro tu biblioteca de Steam. Abre Steam, inicia sesión y vuelve a pulsar Actualizar biblioteca."),
                GameSource.Epic => L.T("No encuentro tu lista de juegos de Epic. Abre el launcher de Epic, entra en Biblioteca, espera a que carguen tus juegos y pulsa Actualizar biblioteca."),
                GameSource.GOG => L.T("No encuentro tu biblioteca de GOG. Abre GOG Galaxy, inicia sesión y pulsa Actualizar biblioteca."),
                GameSource.Xbox => _settings.XboxRefresh.Length == 0
                    ? L.T("Inicia sesión con tu cuenta Microsoft en Menú › Tiendas › Xbox para ver aquí tus juegos.")
                    : L.T("No encuentro juegos de PC en tu cuenta Microsoft. Solo aparecen los que hayas abierto alguna vez."),
                _ => null
            };
        if (InstallSources.Contains(source) && !_all.Any(g => IsInstallable(g, source)))
            return _all.Any(g => g.Source == source && !g.IsInstalled && g.DownloadProgress != null)
                ? L.F("Todo lo demás de {0} ya está instalado o descargándose.", name)
                : L.F("Ya tienes instalados todos tus juegos de {0}.", name);
        return null;
    }

    private void OpenStoreGrid(GameSource? tab = null, string? filter = null, bool search = false)
    {
        bool fromApps = _shelfOpen;
        if (_shelfOpen) CloseAppsPage(showHome: false, animate: false);
        if (_menuOpen) CloseMenu();
        if (_popupOpen) ClosePopup();
        if (_topFocus != null) FocusTop(null);
        if (_kbOpen && InlineKeyboard) CloseKeyboard(accept: true);

        int fromTab = fromApps ? 2 : !_gridOpen ? 0 : _gridSearchMode ? 3 : 1;
        int toTab = search ? 3 : 1;
        double enter = Customization.ReducedMotion ? 0 : toTab >= fromTab ? 80 : -80;
        _gridSearchMode = search;
        if (search) _gridTab = null;
        else
        {
            if (filter != null && filter != GridFilter)
            {
                _settings.LibraryFilter = filter;
                SettingsService.Save(_settings);
            }
            var counts = GridTabCounts();
            if (tab is { } t && counts.Any(c => c.Source == t)) _gridTab = t;
            else if (tab != null || filter != null || (_gridTab is { } g && !counts.Any(c => c.Source == g))) _gridTab = null;
        }
        _gridOpen = true;
        _gridZone = search ? 3 : 2;
        _searchFieldFocus = true;
        SearchField.Visibility = search ? Visibility.Visible : Visibility.Collapsed;
        GridSearch.Visibility = search ? Visibility.Collapsed : Visibility.Visible;
        GridInfo.Visibility = search ? Visibility.Collapsed : Visibility.Hidden;
        GridEmpty.VerticalAlignment = search ? VerticalAlignment.Top : VerticalAlignment.Center;
        GridEmpty.Margin = new Thickness(0, search ? 40 : 0, 0, 0);
        GridYHint.Text = search ? L.T("Escribir") : L.T("Buscar");
        GridLbHint.Text = search ? L.T("Aplicaciones") : L.T("Inicio");
        GridRbHint.Text = L.T("Aplicaciones");
        GridRbKey.Visibility = GridRbHint.Visibility = search || !AppsAvailable ? Visibility.Collapsed : Visibility.Visible;
        _gridQuery = "";
        _gridInfoId = null;
        RefreshGrid(0);
        if (StorageMode) _ = MeasureStorageAsync();
        if (_settings.GridSort == "size") _settings.GridSort = "az";

        GridLayer.Visibility = Visibility.Visible;
        GridLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.Normal));
        GridShift.BeginAnimation(TranslateTransform.YProperty, null);
        GridShift.Y = 0;
        GridShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(enter, 0, Motion.Normal)
        {
            EasingFunction = Motion.Out
        });
        ShowHomeBody(false);
        UpdateNavTabs();
        SoundService.Play(UiSound.Tab);
    }

    private TranslateTransform? _homeShift;

    private void ShowHomeBody(bool show)
    {
        HomeBody.IsHitTestVisible = show;
        HomeBody.BeginAnimation(OpacityProperty, new DoubleAnimation(show ? 1 : 0, show ? Motion.Normal : Motion.Fast));
        if (_homeShift == null) HomeBody.RenderTransform = _homeShift = new TranslateTransform();
        if (Customization.ReducedMotion)
        {
            _homeShift.BeginAnimation(TranslateTransform.XProperty, null);
            _homeShift.X = 0;
            return;
        }
        _homeShift.BeginAnimation(TranslateTransform.XProperty, show
            ? new DoubleAnimation(-80, 0, Motion.Normal) { EasingFunction = Motion.Out }
            : new DoubleAnimation(0, -80, Motion.Fast) { EasingFunction = Motion.Out });
    }

    private ResourceDictionary? _artInk;

    private string? _artInkKey;

    private void ApplyArtInk()
    {
        var key = ThemeService.Current?.Id + ThemeService.Light;
        if (_artInk != null && _artInkKey != key)
        {
            foreach (var e in new FrameworkElement[] { HomeBody, LaunchLayer, ShotLayer, SplashLayer, SwitcherLayer, NavBar, Shelf })
                e.Resources.MergedDictionaries.Remove(_artInk);
            _artInk = null;
        }
        _artInkKey = key;
        _artInk ??= ThemeService.ArtInk();
        foreach (var e in new FrameworkElement[] { HomeBody, LaunchLayer, ShotLayer, SplashLayer, SwitcherLayer, NavBar, Shelf })
            e.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "InkBrush");
        foreach (var e in new FrameworkElement[] { HomeBody, LaunchLayer, ShotLayer, SplashLayer, SwitcherLayer, Shelf })
            if (!e.Resources.MergedDictionaries.Contains(_artInk)) e.Resources.MergedDictionaries.Add(_artInk);
        bool navOnArt = !_gridOpen || _shelfOpen || !ThemeService.Light;
        if (navOnArt && !NavBar.Resources.MergedDictionaries.Contains(_artInk)) NavBar.Resources.MergedDictionaries.Add(_artInk);
        else if (!navOnArt) NavBar.Resources.MergedDictionaries.Remove(_artInk);
    }

    private void UpdateNavTabs()
    {
        ApplyArtInk();
        bool search = _gridOpen && _gridSearchMode;
        bool lib = _gridOpen && !search;
        bool apps = _shelfOpen && _shelfApps;
        bool home = !_gridOpen && !apps;
        NavApps.Visibility = AppsAvailable ? Visibility.Visible : Visibility.Collapsed;
        NavAppsLine.Visibility = apps ? Visibility.Visible : Visibility.Hidden;
        NavAppsText.FontWeight = apps ? FontWeights.SemiBold : FontWeights.Normal;
        NavAppsText.Opacity = apps ? 1 : 0.72;
        NavHomeLine.Visibility = home ? Visibility.Visible : Visibility.Hidden;
        NavInstallLine.Visibility = lib ? Visibility.Visible : Visibility.Hidden;
        NavSearchLine.Visibility = search ? Visibility.Visible : Visibility.Hidden;
        NavHomeText.FontWeight = home ? FontWeights.SemiBold : FontWeights.Normal;
        NavHomeText.Opacity = home ? 1 : 0.72;
        NavInstallText.FontWeight = lib ? FontWeights.SemiBold : FontWeights.Normal;
        NavInstallText.Opacity = lib ? 1 : 0.72;
        NavSearchText.FontWeight = search ? FontWeights.SemiBold : FontWeights.Normal;
        NavSearchBody.Opacity = search ? 1 : 0.72;
    }

    private void CloseStoreGrid()
    {
        if (!_gridOpen) return;
        if (_kbOpen && InlineKeyboard) CloseKeyboard(accept: true);
        _gridOpen = false;
        _gridInfoCts?.Cancel();
        _gridSizeCts?.Cancel();
        _storageCts?.Cancel();
        var fade = new DoubleAnimation(0, Motion.T(180));
        fade.Completed += (_, _) =>
        {
            if (_gridOpen) return;
            GridLayer.Visibility = Visibility.Collapsed;
            GridList.ItemsSource = null;
            _gridRows.Clear();
            _gridCells.Clear();
            _gridPos.Clear();
            UpdateCovers();
        };
        GridLayer.BeginAnimation(OpacityProperty, fade);
        GridShift.BeginAnimation(TranslateTransform.XProperty, Anim(Customization.ReducedMotion ? 0 : 80, 180, EasingMode.EaseIn));
        ShowHomeBody(true);
        UpdateNavTabs();
        UpdateMainHints();
    }

    private void RefreshGrid(int? select = null)
    {
        if (_gridTab is GameSource.Xbox or GameSource.GamePass) Dispatcher.BeginInvoke(XboxOwnershipNotice);
        if (!_gridOpen) return;
        _tabCounts = null;
        var counts = GridTabCounts();
        if (_gridTab is { } current && !counts.Any(c => c.Source == current)) _gridTab = null;

        bool Matches(GameEntry g) => _gridQuery.Length == 0 || g.Title.Contains(_gridQuery, StringComparison.CurrentCultureIgnoreCase);
        bool InTab(GameEntry g) => _gridTab is { } tab ? TabOf(g) == tab : _gridSearchMode || InMyLibrary(g);
        bool waiting = _gridSearchMode && _gridQuery.Length == 0;
        var pool = _all.Where(g => !waiting && InGridFilter(g) && InTab(g) && Matches(g));
        var games = (_gridSearchMode
            ? pool.OrderBy(g => g.Title.StartsWith(_gridQuery, StringComparison.CurrentCultureIgnoreCase) ? 0 : 1)
                .ThenBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase)
            : SortGrid(pool)).ToList();
        var downloads = GridFilter is "installed" or "storage" ? new List<GameEntry>()
            : _all.Where(g => !waiting && !g.IsInstalled && g.DownloadProgress != null && InTab(g) && Matches(g))
                .OrderBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
        bool showState = GridFilter == "all";

        var newRows = new List<GridRowItem>();
        int cellCount = 0;
        _gridPos.Clear();
        void AddRows(List<GameEntry> list, string? header)
        {
            for (int i = 0; i < list.Count; i += GridColumns)
            {
                var cells = new List<GridCell>();
                foreach (var g in list.Skip(i).Take(GridColumns))
                {
                    _gridPos.Add((newRows.Count, cells.Count));
                    cells.Add(new GridCell(g, cellCount++) { SizeText = GridSizeText(g), ShowState = showState });
                }
                newRows.Add(new GridRowItem(cells, i == 0 ? header : null));
            }
        }
        AddRows(downloads, downloads.Count > 0 ? L.T("Descargando") : null);
        if (StorageMode)
        {
            foreach (var group in games.GroupBy(StorageService.DriveOf).OrderBy(d => d.Key.Length == 0 ? 1 : 0).ThenBy(d => d.Key))
            {
                var list = group.OrderByDescending(g => StorageService.Size(g) ?? -1)
                    .ThenBy(g => g.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
                AddRows(list, StorageHeader(group.Key, list));
            }
            games = new List<GameEntry>();
        }
        var section = GridFilter switch { "installed" => L.T("Instalados"), "available" => L.T("Por instalar"), _ => _gridSearchMode ? L.T("Resultados") : L.T("Biblioteca") };
        AddRows(games, downloads.Count > 0 && games.Count > 0 ? section : null);
        ApplyGridRows(newRows);

        _gridIndex = Math.Clamp(select ?? _gridIndex, 0, Math.Max(0, _gridCells.Count - 1));
        if (_gridCells.Count == 0 && _gridZone == 2) _gridZone = 3;

        SetGridSearchText();
        _gridHeaderStamp++;
        GridCount.Text = waiting ? "" : _gridQuery.Length > 0 ? (games.Count == 1 ? L.T("1 resultado") : L.F("{0} resultados", games.Count))
            : games.Count == 1 ? L.T("1 juego") : L.F("{0} juegos", games.Count);
        if (_gridCells.Count > 0) GridEmpty.Hide();
        else if (waiting)
            GridEmpty.Show("\uE721", L.T("Busca en todas tus bibliotecas"),
                _settings.RecentSearches.Count > 0 ? L.T("Escribe o elige una búsqueda reciente.") : L.T("Escribe y verás al momento tus juegos instalados y los que tienes por instalar."));
        else if (_gridQuery.Length > 0)
            GridEmpty.Show("\uE721", L.F("Nada coincide con «{0}»", _gridQuery), L.T("Prueba con otra palabra."), L.T("Buscar de nuevo"), OpenGridSearch);
        else if (GridFilter is "installed" or "storage")
            GridEmpty.Show("\uE896", L.T("Aún no tienes juegos instalados"), L.T("Elige uno en Por instalar para descargarlo."),
                L.T("Ver Por instalar"), () => SetGridFilter("available"));
        else if (!SystemStatus.NetworkAvailable())
            GridEmpty.Show("\uE871", L.T("Sin conexión"), L.T("Tus juegos instalados siguen disponibles. Por instalar necesita internet para cargar tu biblioteca."),
                L.T("Abrir Wi‑Fi"), () => OpenPopup(PopupKind.Wifi, centered: true));
        else if (_gridTab is { } emptyTab && EmptyStoreHint(emptyTab) is { } hint)
            GridEmpty.Show("\uE719", L.F("Sin juegos de {0}", SourceName(emptyTab)), hint, L.T("Ir a Tiendas"), () => { CloseStoreGrid(); OpenMenu(); BuildMenu(MenuPage.Platforms); });
        else if (GridFilter == "available")
            GridEmpty.Show("\uE73E", L.T("No hay juegos por instalar"), L.T("Todo lo que tienes ya está instalado."));
        else
            GridEmpty.Show("\uE719", L.T("Tu biblioteca está vacía"), L.T("Vincula una tienda como Steam o Epic y aquí aparecerán tus juegos."),
                L.T("Ir a Tiendas"), () => { CloseStoreGrid(); OpenMenu(); BuildMenu(MenuPage.Platforms); });
        UpdateGridFocus(scroll: true);
    }

    private static bool SameRow(GridRowItem a, GridRowItem b)
    {
        if (a.Header != b.Header || a.Cells.Count != b.Cells.Count) return false;
        for (int i = 0; i < a.Cells.Count; i++)
        {
            GridCell x = a.Cells[i], y = b.Cells[i];
            if (x.Index != y.Index || !ReferenceEquals(x.Game, y.Game) || x.SizeText != y.SizeText || x.ShowState != y.ShowState) return false;
        }
        return true;
    }

    private void ApplyGridRows(List<GridRowItem> rows)
    {
        bool bound = ReferenceEquals(GridList.ItemsSource, _gridRows);
        for (int r = 0; r < rows.Count && bound; r++)
            if (r < _gridRows.Count && SameRow(_gridRows[r], rows[r])) rows[r] = _gridRows[r];
        _gridCells.Clear();
        foreach (var row in rows) _gridCells.AddRange(row.Cells);
        if (!bound)
        {
            _gridRows.Clear();
            foreach (var row in rows) _gridRows.Add(row);
            GridList.ItemsSource = _gridRows;
            return;
        }
        for (int r = 0; r < rows.Count; r++)
        {
            if (r >= _gridRows.Count) _gridRows.Add(rows[r]);
            else if (!ReferenceEquals(_gridRows[r], rows[r])) _gridRows[r] = rows[r];
        }
        while (_gridRows.Count > rows.Count) _gridRows.RemoveAt(_gridRows.Count - 1);
    }

    private IEnumerable<GameEntry> SortGrid(IEnumerable<GameEntry> games)
    {
        var cmp = StringComparer.CurrentCultureIgnoreCase;
        return _settings.GridSort switch
        {
            "recent" => games.OrderByDescending(g => g.LastPlayed ?? DateTime.MinValue)
                             .ThenByDescending(g => g.PlayMinutes).ThenBy(g => g.Title, cmp),
            "size" => games.OrderBy(g => _gridSizes.TryGetValue(g.Id, out var gb) ? gb : double.MaxValue).ThenBy(g => g.Title, cmp),
            _ => games.OrderBy(g => g.Title, cmp)
        };
    }

    private void SetGridSort(string id)
    {
        if (_settings.GridSort == id) return;
        _settings.GridSort = id;
        SettingsService.Save(_settings);
        SoundService.Play(UiSound.Apply);
        RefreshGrid(0);
        if (id == "size") _ = LoadGridSizesAsync();
    }

    private string StorageHeader(string drive, List<GameEntry> games)
    {
        if (drive.Length == 0) return L.F("Otras ubicaciones  ·  {0} juegos", games.Count);
        long used = games.Sum(g => StorageService.Size(g) ?? 0);
        var head = L.F("Disco {0}  ·  {1} en {2} juegos", drive, StorageService.Format(used), games.Count);
        return StorageService.Space(drive) is { } s
            ? head + "  ·  " + L.F("{0} libres de {1}", StorageService.Format(s.Free), StorageService.Format(s.Total))
            : head;
    }

    private CancellationTokenSource? _storageCts;

    private async Task MeasureStorageAsync()
    {
        _storageCts?.Cancel();
        var cts = _storageCts = new CancellationTokenSource();
        var pending = _all.Where(g => g.IsInstalled && StorageService.NeedsMeasure(g)).ToList();
        if (pending.Count == 0) return;
        int done = 0;
        foreach (var g in pending)
        {
            if (cts.IsCancellationRequested || !_gridOpen || !StorageMode) break;
            if (StorageMode) GridCount.Text = L.F("Calculando tamaños… {0}/{1}", done, pending.Count);
            try { await StorageService.MeasureAsync(g, cts.Token); }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { Diagnostics.Write($"Almacenamiento {g.Title}: {ex.Message}"); }
            done++;
            foreach (var c in _gridCells)
                if (c.Game.Id == g.Id) c.SizeText = GridSizeText(g);
        }
        StorageService.Save();
        if (cts.IsCancellationRequested || !_gridOpen || !StorageMode) return;
        var keep = _gridIndex < _gridCells.Count ? _gridCells[_gridIndex].Game.Id : null;
        RefreshGrid();
        if (keep != null && _gridCells.FindIndex(c => c.Game.Id == keep) is var i and >= 0) { _gridIndex = i; UpdateGridFocus(true); }
    }

    private void AskUninstall(GameEntry game)
    {
        if (!game.IsInstalled || game.Source == GameSource.Manual || IsBusy("uninstall:" + game.Id)) return;
        AskConfirm("uninstall", "\uE74D", L.F("¿Desinstalar {0}?", game.Title),
            L.T("Se borrarán los archivos del juego. Las partidas guardadas en la nube no se pierden."),
            L.T("Desinstalar"), () => RunBusy("uninstall:" + game.Id, () => UninstallGameAsync(game)), allowSkip: false);
    }

    private string? GridSizeText(GameEntry g)
    {
        if (StorageMode) return StorageService.Size(g) is { } bytes ? StorageService.Format(bytes) : null;
        if (_settings.GridSort != "size" || !_gridSizes.TryGetValue(g.Id, out var gb) || gb >= double.MaxValue) return null;
        return gb < 1 ? $"{Math.Max(1, Math.Round(gb * 1024))} MB" : $"{gb.ToString(gb < 10 ? "0.#" : "0", System.Globalization.CultureInfo.CurrentCulture)} GB";
    }

    private static double? ParseSizeGb(string? size)
    {
        if (size == null) return null;
        var m = System.Text.RegularExpressions.Regex.Match(size, @"([\d.,]+)\s*(TB|GB|MB)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (!m.Success || !double.TryParse(m.Groups[1].Value.Replace(',', '.'), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var v)) return null;
        return m.Groups[2].Value.ToUpperInvariant() switch { "TB" => v * 1024, "MB" => v / 1024, _ => v };
    }

    private async Task LoadGridSizesAsync()
    {
        _gridSizeCts?.Cancel();
        var cts = _gridSizeCts = new CancellationTokenSource();
        var pending = _all.Where(g => !g.IsInstalled && InstallSources.Contains(g.Source) && !_gridSizes.ContainsKey(g.Id)).ToList();
        if (pending.Count == 0) return;
        int done = 0;
        foreach (var g in pending)
        {
            if (cts.IsCancellationRequested) return;
            _gridSizeProgress = done / (double)pending.Count;
            if (_gridOpen) BuildGridSorts();
            GameDetails? info = null;
            try { info = await StoreDetails.GetAsync(g, cts.Token); }
            catch (OperationCanceledException) { _gridSizeProgress = -1; return; }
            catch { }
            _gridSizes[g.Id] = ParseSizeGb(info?.Size) ?? double.MaxValue;
            foreach (var c in _gridCells)
                if (c.Game.Id == g.Id) c.SizeText = GridSizeText(g);
            done++;
        }
        _gridSizeProgress = -1;
        if (_gridOpen) BuildGridSorts();
        if (_gridOpen && !cts.IsCancellationRequested && _settings.GridSort == "size")
        {
            var keep = _gridIndex < _gridCells.Count ? _gridCells[_gridIndex].Game.Id : null;
            RefreshGrid(0);
            if (keep != null && _gridCells.FindIndex(c => c.Game.Id == keep) is var k and >= 0)
            {
                _gridIndex = k;
                UpdateGridFocus(true);
            }
        }
    }

    private void BuildGridSorts()
    {
        GridSorts.Children.Clear();
        if (_gridSearchMode) return;
        var sorts = GridSortList;
        for (int i = 0; i < sorts.Length; i++)
        {
            var (id, name) = sorts[i];
            bool active = _settings.GridSort == id;
            bool lit = _gridZone == 1 && _gridTop == GridStoreCount + i && _topFocus == null;
            var label = new TextBlock
            {
                Text = L.T(name), FontSize = TypeScale.Caption, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal, Opacity = active || lit ? 1 : 0.7
            };
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (active)
                content.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE73E", FontSize = 13, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(label);
            var body = new Grid();
            body.Children.Add(content);
            if (id == "size" && _gridSizeProgress >= 0)
            {
                content.Children.Add(new TextBlock
                {
                    Text = $"{_gridSizeProgress:P0}", FontSize = TypeScale.Caption, Opacity = 0.6, Margin = new Thickness(8, 1, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                var bar = new Border
                {
                    Height = 3, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 7), RenderTransformOrigin = new Point(0, 0.5),
                    RenderTransform = new ScaleTransform(Math.Max(0.04, _gridSizeProgress), 1)
                };
                bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                body.Children.Add(new Skeleton { Height = 3, CornerRadius = new CornerRadius(1.5), VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 7) });
                body.Children.Add(bar);
            }
            var chip = new Border
            {
                Height = 46, CornerRadius = new CornerRadius(23), Padding = new Thickness(16, 0, 16, 0),
                Margin = new Thickness(0, 0, 8, 0), BorderThickness = new Thickness(2), Child = body, Cursor = Cursors.Hand,
                Background = new SolidColorBrush(Color.FromArgb(active ? (byte)0x33 : (byte)0x14, 0xFF, 0xFF, 0xFF))
            };
            if (lit)
            {
                chip.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
                label.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
                if (content.Children[0] is TextBlock check && active) check.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
            }
            FocusFx.Apply(chip, lit, "gridtop", "sort:" + id);
            var target = id;
            chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; SetGridSort(target); };
            GridSorts.Children.Add(chip);
        }
    }

    private void ShowGridInfo(GameEntry? g)
    {
        if (g?.Id == _gridInfoId) return;
        _gridInfoId = g?.Id;
        _gridInfoCts?.Cancel();
        if (g == null)
        {
            GridInfo.Visibility = _gridSearchMode ? Visibility.Collapsed : Visibility.Hidden;
            return;
        }
        GridInfo.Visibility = _gridSearchMode ? Visibility.Collapsed : Visibility.Visible;
        var cts = _gridInfoCts = new CancellationTokenSource();
        GridInfoTitle.Text = g.Title;
        GridInfoMeta.Text = GridMeta(g, null, null);
        if (!Customization.ReducedMotion)
        {
            GridInfo.BeginAnimation(OpacityProperty, new DoubleAnimation(0.4, 1, Motion.T(200)));
            GridInfoShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(6, 0, Motion.T(240))
            {
                EasingFunction = Motion.Out
            });
        }
        _ = LoadGridInfoAsync(g, cts.Token);
    }

    private string GridMeta(GameEntry g, string? size, IEnumerable<string>? genres)
    {
        var parts = new List<string> { SourceName(g.Source) };
        if (StorageMode)
        {
            if (StorageService.Size(g) is { } bytes) size = StorageService.Format(bytes);
            if (StorageService.PathOf(g) is { } path) parts.Add(path);
        }
        if (g.DownloadProgress != null) parts.Add(L.T("Descargando"));
        if (size != null) parts.Add(size);
        if (genres?.Take(3).ToList() is { Count: > 0 } list) parts.Add(string.Join(", ", list));
        if (g.PlayMinutes >= 1) parts.Add(L.F("{0} jugadas", FormatPlaytime(g.PlayMinutes)));
        return string.Join("  ·  ", parts);
    }

    private async Task LoadGridInfoAsync(GameEntry g, CancellationToken ct)
    {
        try
        {
            await Task.Delay(120, ct);
            var info = await StoreDetails.GetAsync(g, ct);
            if (ct.IsCancellationRequested || info == null) return;
            if (ParseSizeGb(info.Size) is { } gb) _gridSizes[g.Id] = gb;
            GridInfoMeta.Text = GridMeta(g, info.Size, info.Genres);
        }
        catch (OperationCanceledException) { }
    }

    private bool SearchRecentsShown => _gridSearchMode && _gridQuery.Length == 0 && _settings.RecentSearches.Count > 0;

    private void BuildSearchRecents()
    {
        if (!SearchRecentsShown) return;
        for (int i = 0; i < _settings.RecentSearches.Count; i++)
        {
            var term = _settings.RecentSearches[i];
            bool lit = _gridZone == 1 && _gridTop == i && _topFocus == null && !_kbOpen;
            var icon = new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE81C", FontSize = 16, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
            var label = new TextBlock { Text = term, FontSize = TypeScale.Caption, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var remove = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Margin = new Thickness(8, 0, -8, 0), Background = Brushes.Transparent,
                Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE711", FontSize = 12, Opacity = 0.7,
                                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            };
            var chip = new Border
            {
                Height = 50, CornerRadius = new CornerRadius(25), Padding = new Thickness(16, 0, 16, 0), Margin = new Thickness(0, 0, 8, 0),
                Background = ThemeService.Ink(0x1A), Cursor = Cursors.Hand,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, label, remove } }
            };
            if (lit)
            {
                chip.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
                icon.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
                label.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
                ((TextBlock)remove.Child).SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
            }
            FocusFx.Apply(chip, lit, "gridtop", "recent:" + i);
            remove.MouseLeftButtonUp += (_, e) => { e.Handled = true; RemoveRecentSearch(term); };
            chip.MouseLeftButtonUp += (_, e) => { e.Handled = true; ApplyRecentSearch(term); };
            GridTabs.Children.Add(chip);
        }

        int all = _settings.RecentSearches.Count;
        bool clearLit = _gridZone == 1 && _gridTop == all && _topFocus == null && !_kbOpen;
        var clearIcon = new TextBlock { Style = (Style)FindResource("Icon"), Text = "\uE74D", FontSize = 16, Opacity = 0.75, VerticalAlignment = VerticalAlignment.Center };
        var clearLabel = new TextBlock { Text = L.T("Borrar historial"), FontSize = TypeScale.Caption, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.85 };
        var clear = new Border
        {
            Height = 50, CornerRadius = new CornerRadius(25), Padding = new Thickness(16, 0, 24, 0), Margin = new Thickness(6, 0, 0, 0),
            Background = Brushes.Transparent, BorderBrush = ThemeService.Ink(0x33), BorderThickness = new Thickness(1.5), Cursor = Cursors.Hand,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { clearIcon, clearLabel } }
        };
        if (clearLit)
        {
            clear.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
            clearIcon.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
            clearLabel.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
        }
        FocusFx.Apply(clear, clearLit, "gridtop", "recent:clear");
        clear.MouseLeftButtonUp += (_, e) => { e.Handled = true; ClearRecentSearches(); };
        GridTabs.Children.Add(clear);
    }

    private void RemoveRecentSearch(string term)
    {
        _settings.RecentSearches.Remove(term);
        SettingsService.Save(_settings);
        SoundService.Play(UiSound.Back);
        AfterRecentsChanged();
    }

    private void ClearRecentSearches()
    {
        if (_settings.RecentSearches.Count == 0) return;
        _settings.RecentSearches.Clear();
        SettingsService.Save(_settings);
        SoundService.Play(UiSound.Back);
        ShowToast(L.T("Historial de búsqueda borrado"));
        AfterRecentsChanged();
    }

    private void AfterRecentsChanged()
    {
        _gridHeaderStamp++;
        if (!SearchRecentsShown)
        {
            if (_gridZone == 1) { _gridZone = 3; _searchFieldFocus = true; }
            RefreshGrid(0);
            return;
        }
        _gridTop = Math.Clamp(_gridTop, 0, _settings.RecentSearches.Count);
        RefreshGrid(0);
    }

    private void ApplyRecentSearch(string term)
    {
        _gridQuery = term;
        RememberSearch(term);
        RefreshGrid(0);
        _gridZone = _gridCells.Count > 0 ? 2 : 3;
        _searchFieldFocus = true;
        UpdateGridFocus(true);
    }

    private void SetGridSearchText()
    {
        GridSearchText.Text = _gridQuery.Length > 0 ? _gridQuery
            : _gridTab is { } s ? L.F("Buscar en {0}…", SourceName(s)) : L.T("Buscar en la biblioteca…");
        GridSearchText.Opacity = _gridQuery.Length > 0 ? 1 : 0.55;
        if (_kbOpen && _kbMode == KbMode.GridSearch) ShowCaretInGrid();
    }

    private void UpdateSearchField()
    {
        if (!_gridSearchMode) return;
        bool typing = _kbOpen && InlineKeyboard;
        bool lit = _gridZone == 3 && _searchFieldFocus && _topFocus == null && !typing;
        var placeholder = L.T("Busca en todas tus bibliotecas");
        if (typing)
        {
            var (before, after) = KbSplit();
            bool empty = _kbText.Length == 0;
            SearchFieldText.Text = before;
            SearchFieldText.Opacity = 1;
            SearchFieldText.FontWeight = FontWeights.SemiBold;
            SearchFieldAfter.Text = empty ? placeholder : after;
            SearchFieldAfter.Opacity = empty ? 0.55 : 1;
            SearchFieldAfter.FontWeight = empty ? FontWeights.Normal : FontWeights.SemiBold;
            SearchCaret.Margin = new Thickness(before.Length > 0 ? 2 : 0, 0, 2, 0);
        }
        else
        {
            SearchFieldText.Text = _gridQuery.Length > 0 ? _gridQuery : placeholder;
            SearchFieldText.Opacity = _gridQuery.Length > 0 ? 1 : 0.55;
            SearchFieldText.FontWeight = _gridQuery.Length > 0 ? FontWeights.SemiBold : FontWeights.Normal;
            SearchFieldAfter.Text = "";
        }
        if (lit)
        {
            SearchField.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
            SearchFieldText.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
            SearchFieldIcon.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
        }
        else
        {
            SearchField.Background = ThemeService.Ink(typing ? (byte)0x24 : (byte)0x1A);
            SearchFieldText.ClearValue(TextBlock.ForegroundProperty);
            SearchFieldIcon.ClearValue(TextBlock.ForegroundProperty);
        }
        if (typing) SearchField.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");
        else SearchField.BorderBrush = Brushes.Transparent;
        FocusFx.Apply(SearchField, lit);
    }

    private void SearchField_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (_kbOpen) return;
        OpenGridSearch();
    }

    private void BuildGridTabs()
    {
        GridTabs.Children.Clear();
        if (_gridSearchMode)
        {
            BuildSearchRecents();
            return;
        }
        var counts = GridTabCounts();
        for (int i = 0; i < counts.Count; i++)
        {
            var (source, count) = counts[i];
            bool active = source == _gridTab;
            bool lit = _gridZone == 1 && _gridTop == i && _topFocus == null;
            var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (source is { } src && IconFor(src) is { } icon)
                content.Children.Add(new Image { Source = icon, Width = 26, Height = 26, Margin = new Thickness(0, 0, 8, 0) });
            var label = new TextBlock
            {
                Text = source is { } named ? SourceName(named) : L.T("Todas"), FontSize = TypeScale.Caption, VerticalAlignment = VerticalAlignment.Center,
                FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal, Opacity = active ? 1 : 0.7
            };
            if (lit) label.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
            content.Children.Add(label);
            var badge = new TextBlock { Text = count.ToString(), FontSize = TypeScale.Caption, Opacity = 0.6, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            if (lit) badge.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
            content.Children.Add(badge);
            var chip = new Border
            {
                Height = 50, CornerRadius = new CornerRadius(25), Padding = new Thickness(source == null ? 20 : 16, 0, 20, 0),
                Margin = new Thickness(0, 0, 8, 0), BorderThickness = new Thickness(1.5), Child = content, Cursor = Cursors.Hand
            };
            if (lit) chip.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
            else chip.Background = active ? ThemeService.InkSolid : Brushes.Transparent;
            if (active && !lit)
            {
                var ink = ThemeService.InkInverse;
                label.Foreground = ink;
                badge.Foreground = ink;
                label.Opacity = 1;
            }
            FocusFx.Apply(chip, lit, "gridtop", "store:" + (source?.ToString() ?? "all"));
            var target = source;
            chip.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                _gridTab = target;
                _gridZone = 2;
                _gridQuery = "";
                RefreshGrid(0);
            };
            GridTabs.Children.Add(chip);
        }
    }

    private int GridRowOf(int index) => index >= 0 && index < _gridPos.Count ? _gridPos[index].Row : 0;

    private string? _gridHeaderKey;
    private int _gridHeaderStamp;

    private void UpdateGridFocus(bool scroll)
    {
        bool top = _topFocus != null;
        bool typing = _kbOpen && InlineKeyboard;
        foreach (var c in _gridCells) c.IsFocused = !top && !typing && _gridZone == 2 && c.Index == _gridIndex;
        UpdateSearchField();
        bool searchLit = !top && _gridZone == 1 && _gridTop == GridSearchSlot;
        if (searchLit)
        {
            GridSearch.SetResourceReference(Border.BackgroundProperty, "FocusBrush");
            GridSearchText.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
            GridSearchIcon.SetResourceReference(TextBlock.ForegroundProperty, "FocusTextBrush");
        }
        else
        {
            GridSearch.Background = ThemeService.Ink(0x26);
            GridSearchText.ClearValue(TextBlock.ForegroundProperty);
            GridSearchIcon.ClearValue(TextBlock.ForegroundProperty);
        }
        FocusFx.Apply(GridSearch, searchLit);
        if (_gridZone != 1 || top) FocusFx.Forget("gridtop");
        if (_gridZone != 3 || top) FocusFx.Forget("gridfilter");
        var headerKey = string.Join("|", top, _gridZone == 2 ? -1 : _gridZone, _gridZone == 2 ? 0 : _gridTop, GridFilter, _gridTab,
            _settings.GridSort, _gridQuery, typing, _gridSearchMode, _searchFieldFocus, _gridCells.Count, _gridHeaderStamp);
        if (headerKey != _gridHeaderKey)
        {
            _gridHeaderKey = headerKey;
            BuildGridFilters();
            BuildGridTabs();
            BuildGridSorts();
        }
        var focused = _gridIndex < _gridCells.Count ? _gridCells[_gridIndex].Game : null;
        GridAHint.Text = focused == null ? L.T("Abrir") : focused.IsInstalled ? L.T("Jugar") : focused.DownloadProgress != null ? L.T("Ver descarga") : L.T("Instalar");
        GridXHint.Text = StorageMode && focused is { IsInstalled: true } && focused.Source != GameSource.Manual ? L.T("Desinstalar") : L.T("Opciones");
        if (_gridSearchMode && !top && _gridZone == 1 && SearchRecentsShown)
        {
            bool onClear = _gridTop >= _settings.RecentSearches.Count;
            GridAHint.Text = onClear ? L.T("Borrar historial") : L.T("Buscar");
            GridXHint.Text = onClear ? L.T("Borrar historial") : L.T("Quitar");
        }
        if (!_gridSearchMode && !top && _gridZone == 1)
        {
            var tabs = GridTabCounts();
            GridAHint.Text = _gridTop < tabs.Count ? (tabs[_gridTop].Source != _gridTab ? L.T("Filtrar") : L.T("Ver juegos"))
                : _gridTop == GridSearchSlot ? L.T("Buscar") : L.T("Ordenar");
        }
        ShowGridInfo(_gridIndex < _gridCells.Count ? _gridCells[_gridIndex].Game : null);

        if (scroll && _gridRows.Count > 0)
            ScrollGridToRow(_gridZone == 2 ? GridRowOf(_gridIndex) : 0);
        LoadGridCovers(GridRowOf(_gridIndex));
    }

    private void LoadGridCovers(int centerRow)
    {
        for (int r = Math.Max(0, centerRow - 2); r < Math.Min(_gridRows.Count, centerRow + 7); r++)
            foreach (var c in _gridRows[r].Cells) _ = LoadCoverAsync(c.Game);
    }

    private ScrollViewer? _gridScroller;

    private ScrollViewer? GridScroller()
    {
        if (_gridScroller != null) return _gridScroller;
        DependencyObject? d = GridList;
        while (d != null && d is not ScrollViewer)
            d = VisualTreeHelper.GetChildrenCount(d) > 0 ? VisualTreeHelper.GetChild(d, 0) : null;
        return _gridScroller = d as ScrollViewer;
    }

    public static readonly DependencyProperty GridOffsetProperty = DependencyProperty.Register(
        "GridOffset", typeof(double), typeof(MainWindow),
        new PropertyMetadata(0.0, (d, e) =>
        {
            var w = (MainWindow)d;
            if (w._gridScrolling) w.GridScroller()?.ScrollToVerticalOffset((double)e.NewValue);
        }));

    private bool _gridScrolling;
    private int _gridScrollGen;

    private void StopGridScroll()
    {
        _gridScrolling = false;
        _gridScrollGen++;
        BeginAnimation(GridOffsetProperty, null);
    }

    private static readonly IEasingFunction GridChainEase = new QuadraticEase { EasingMode = EasingMode.EaseOut };

    private void AnimateGridScroll(double target)
    {
        if (GridScroller() is not { } sv) return;
        target = Math.Clamp(target, 0, Math.Max(0, sv.ScrollableHeight));
        if (Customization.ReducedMotion || Math.Abs(target - sv.VerticalOffset) < 1)
        {
            StopGridScroll();
            sv.ScrollToVerticalOffset(target);
            return;
        }
        bool chained = _gridScrolling;
        StopGridScroll();
        var anim = new DoubleAnimation(sv.VerticalOffset, target, Motion.T(chained ? 200 : 300))
        {
            EasingFunction = chained ? GridChainEase : Motion.Out
        };
        int gen = ++_gridScrollGen;
        anim.Completed += (_, _) => { if (gen == _gridScrollGen) _gridScrolling = false; };
        _gridScrolling = true;
        BeginAnimation(GridOffsetProperty, anim);
    }

    private bool ScrollToRowContainer(int row)
    {
        if (GridScroller() is not { } sv) return true;
        if (GridList.ItemContainerGenerator.ContainerFromIndex(row) is not FrameworkElement c || !c.IsLoaded) return false;
        try
        {
            var y = c.TransformToAncestor(sv).Transform(new Point(0, 0)).Y;
            AnimateGridScroll(sv.VerticalOffset + y - 46);
        }
        catch (InvalidOperationException) { }
        return true;
    }

    private void ScrollGridToRow(int row)
    {
        row = Math.Clamp(row, 0, _gridRows.Count - 1);
        if (row == 0)
        {
            AnimateGridScroll(0);
            return;
        }
        if (ScrollToRowContainer(row)) return;
        AnimateGridScroll(16 + row * GridRowHeight - 46);
        Dispatcher.BeginInvoke(() =>
        {
            if (_gridOpen && row < _gridRows.Count) ScrollToRowContainer(row);
        }, DispatcherPriority.Loaded);
    }

    private void MoveGridRow(int dir)
    {
        if (_gridCells.Count == 0) return;
        var (row, col) = _gridPos[_gridIndex];
        int target = row + dir;
        if (target < 0)
        {
            FocusGridHeader();
            return;
        }
        if (target >= _gridRows.Count) return;
        var cells = _gridRows[target].Cells;
        _gridIndex = cells[Math.Min(col, cells.Count - 1)].Index;
    }

    private void GridList_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (!_gridOpen || _gridCells.Count == 0) return;
        LoadGridCovers((int)(e.VerticalOffset / GridRowHeight) + 1);
    }

    private void OpenGridSearch()
    {
        if (_gridSearchMode)
        {
            if (_topFocus != null) FocusTop(null);
            _gridZone = 3;
            _searchFieldFocus = true;
            OpenKeyboard(KbMode.Search, L.T("Buscar en todas las bibliotecas"), _gridQuery, false, null);
            return;
        }
        var title = _gridTab is { } s ? L.F("Buscar en {0}", SourceName(s)) : L.T("Buscar en la biblioteca");
        OpenKeyboard(KbMode.GridSearch, title, _gridQuery, false, null);
    }

    private void GridActivate()
    {
        if (_gridIndex >= _gridCells.Count) return;
        var g = _gridCells[_gridIndex].Game;
        if (_gridSearchMode) RememberSearch(_gridQuery);
        if (GameIsRunning(g)) { ResumeRunningGame(g); return; }
        if (g.IsInstalled)
        {
            if (_settings.PlayDetails) ShowPlayDetails(g, GridCellElement(_gridIndex));
            else LaunchGame(g);
            return;
        }
        if (g.DownloadProgress != null) { OpenDetails(g, play: false, GridCellElement(_gridIndex)); return; }
        if (GameManager.CanInstall(g)) ShowInstallDetails(g, GridCellElement(_gridIndex));
        else ShowGameOptions(g);
    }

    private void StepGridStore(int dir)
    {
        var counts = GridTabCounts();
        if (counts.Count < 2) return;
        int cur = Math.Max(0, counts.FindIndex(c => c.Source == _gridTab));
        int next = (cur + dir + counts.Count) % counts.Count;
        _gridTab = counts[next].Source;
        _gridQuery = "";
        if (_gridZone != 2) _gridTop = next;
        RefreshGrid(0);
    }

    private void HandleGridTopInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.Left: MoveTop(-1); break;
            case PadButton.Right: MoveTop(+1); break;
            case PadButton.A: if (_topFocus is int i) ActivateTop(i); return;
            case PadButton.Down:
                FocusTop(null);
                _gridZone = 3;
                break;
            case PadButton.LB:
                if (_gridSearchMode) { FocusTop(null); LibraryToApps(fromRight: false); }
                else { CloseStoreGrid(); FocusTop(0); }
                return;
            case PadButton.RB: if (!_gridSearchMode) { FocusTop(null); LibraryToApps(fromRight: true); } return;
            case PadButton.B: FocusTop(null); CloseStoreGrid(); return;
            case PadButton.Back: FocusTop(null); CloseStoreGrid(); OpenMenu(); return;
            case PadButton.Start: FocusTop(null); OpenQuickMenu(); return;
            case PadButton.Y: FocusTop(null); OpenGridSearch(); return;
            default: return;
        }
        UpdateGridFocus(false);
    }

    private void FocusGridTop()
    {
        FocusTop(Array.IndexOf(_topIcons, _gridSearchMode ? NavSearch : NavInstall));
        UpdateGridFocus(false);
    }

    private void HandleGridInput(PadButton b)
    {
        int count = _gridCells.Count;
        if (_topFocus != null) { HandleGridTopInput(b); return; }
        if (_gridSearchMode && HandleSearchTabInput(b)) return;
        if (_gridZone == 3)
        {
            switch (b)
            {
                case PadButton.Left: StepGridFilter(-1); return;
                case PadButton.Right: StepGridFilter(+1); return;
                case PadButton.LT: StepGridFilter(-1); return;
                case PadButton.RT: StepGridFilter(+1); return;
                case PadButton.Up: FocusGridTop(); return;
                case PadButton.Down: FocusGridHeader(); UpdateGridFocus(false); return;
                case PadButton.A:
                    if (count > 0) { _gridZone = 2; UpdateGridFocus(true); }
                    else GridEmpty.Action?.Invoke();
                    return;
                case PadButton.Y: OpenGridSearch(); return;
                case PadButton.LB: CloseStoreGrid(); return;
                case PadButton.RB: LibraryToApps(fromRight: true); return;
                case PadButton.B: CloseStoreGrid(); return;
                case PadButton.Back: CloseStoreGrid(); OpenMenu(); return;
                case PadButton.Start: OpenQuickMenu(); return;
            }
            return;
        }
        if (_gridZone != 2)
        {
            int stores = GridStoreCount;
            switch (b)
            {
                case PadButton.Left:
                case PadButton.Right:
                    int next = Math.Clamp(_gridTop + (b == PadButton.Left ? -1 : 1), 0, GridSearchSlot);
                    if (next == _gridTop) return;
                    _gridTop = next;
                    UpdateGridFocus(false);
                    return;
                case PadButton.A:
                    if (_gridTop < stores)
                    {
                        var pick = GridTabCounts()[_gridTop].Source;
                        if (pick != _gridTab)
                        {
                            int at = _gridTop;
                            _gridTab = pick;
                            _gridQuery = "";
                            SoundService.Play(UiSound.Tab);
                            RefreshGrid(0);
                            _gridZone = 1;
                            _gridTop = at;
                            UpdateGridFocus(false);
                        }
                        else if (count > 0) { _gridZone = 2; UpdateGridFocus(true); }
                        else GridEmpty.Action?.Invoke();
                    }
                    else if (_gridTop == GridSearchSlot) OpenGridSearch();
                    else SetGridSort(GridSortList[_gridTop - stores].Id);
                    return;
                case PadButton.Down:
                    if (count > 0) { _gridZone = 2; UpdateGridFocus(true); }
                    return;
                case PadButton.Up:
                    _gridZone = 3;
                    UpdateGridFocus(false);
                    return;
                case PadButton.Y: OpenGridSearch(); return;
                case PadButton.LB: CloseStoreGrid(); return;
                case PadButton.RB: LibraryToApps(fromRight: true); return;
                case PadButton.LT: StepGridFilter(-1); return;
                case PadButton.RT: StepGridFilter(+1); return;
                case PadButton.B: CloseStoreGrid(); return;
                case PadButton.Back: CloseStoreGrid(); OpenMenu(); return;
                case PadButton.Start: CloseStoreGrid(); OpenQuickMenu(); return;
            }
            return;
        }

        if (count == 0) { _gridZone = 3; UpdateGridFocus(true); return; }
        var (_, col) = _gridPos[Math.Clamp(_gridIndex, 0, count - 1)];
        switch (b)
        {
            case PadButton.Left: if (col > 0) _gridIndex--; break;
            case PadButton.Right:
                if (_gridIndex + 1 < count && _gridPos[_gridIndex + 1].Row == _gridPos[_gridIndex].Row) _gridIndex++;
                break;
            case PadButton.Up: MoveGridRow(-1); break;
            case PadButton.Down: MoveGridRow(+1); break;
            case PadButton.A: GridActivate(); return;
            case PadButton.X:
                if (_gridIndex >= count) return;
                var xGame = _gridCells[_gridIndex].Game;
                if (StorageMode && xGame.IsInstalled && xGame.Source != GameSource.Manual) AskUninstall(xGame);
                else ShowGameOptions(xGame);
                return;
            case PadButton.Y: OpenGridSearch(); return;
            case PadButton.LB: CloseStoreGrid(); return;
            case PadButton.RB: LibraryToApps(fromRight: true); return;
            case PadButton.LT: StepGridFilter(-1); return;
            case PadButton.RT: StepGridFilter(+1); return;
            case PadButton.B: CloseStoreGrid(); return;
            case PadButton.Back: CloseStoreGrid(); OpenMenu(); return;
            case PadButton.Start: CloseStoreGrid(); OpenQuickMenu(); return;
            default: return;
        }
        UpdateGridFocus(true);
    }

    private bool HandleSearchTabInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.Y: OpenGridSearch(); return true;
            case PadButton.LB: LibraryToApps(fromRight: false); return true;
            case PadButton.RB: return true;
            case PadButton.B: CloseStoreGrid(); return true;
            case PadButton.Back: CloseStoreGrid(); OpenMenu(); return true;
            case PadButton.Start: OpenQuickMenu(); return true;
            case PadButton.LT: StepGridFilter(-1); return true;
            case PadButton.RT: StepGridFilter(+1); return true;
        }
        int count = _gridCells.Count;
        if (_gridZone == 3)
        {
            switch (b)
            {
                case PadButton.Up: FocusGridTop(); return true;
                case PadButton.Down:
                    if (SearchRecentsShown) { _gridZone = 1; _gridTop = 0; }
                    else if (count > 0) _gridZone = 2;
                    else return true;
                    break;
                case PadButton.Left:
                    if (_searchFieldFocus) return true;
                    if (GridFilter == GridFilters[0].Id) _searchFieldFocus = true;
                    else { StepGridFilter(-1); return true; }
                    break;
                case PadButton.Right:
                    if (_searchFieldFocus) _searchFieldFocus = false;
                    else { StepGridFilter(+1); return true; }
                    break;
                case PadButton.A:
                    if (_searchFieldFocus) OpenGridSearch();
                    else if (count > 0) { _gridZone = 2; UpdateGridFocus(true); }
                    return true;
                case PadButton.X:
                    if (_gridQuery.Length == 0) return true;
                    _gridQuery = "";
                    RefreshGrid(0);
                    return true;
                default: return true;
            }
            UpdateGridFocus(true);
            return true;
        }
        if (_gridZone == 1)
        {
            int n = _settings.RecentSearches.Count;
            if (!SearchRecentsShown) { _gridZone = 3; UpdateGridFocus(false); return true; }
            switch (b)
            {
                case PadButton.Left: _gridTop = Math.Max(0, _gridTop - 1); break;
                case PadButton.Right: _gridTop = Math.Min(n, _gridTop + 1); break;
                case PadButton.Up: _gridZone = 3; _searchFieldFocus = true; break;
                case PadButton.A:
                    if (_gridTop >= n) ClearRecentSearches();
                    else ApplyRecentSearch(_settings.RecentSearches[_gridTop]);
                    return true;
                case PadButton.X:
                    if (_gridTop < n) RemoveRecentSearch(_settings.RecentSearches[_gridTop]);
                    else ClearRecentSearches();
                    return true;
                default: return true;
            }
            UpdateGridFocus(false);
            return true;
        }
        return false;
    }

    private void GridCell_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: GridCell cell } || RecentlySwiped) return;
        e.Handled = true;
        if (_kbOpen && InlineKeyboard) CloseKeyboard(accept: true, toResults: true);
        if (_gridZone == 2 && cell.Index == _gridIndex) { GridActivate(); return; }
        _gridZone = 2;
        _gridIndex = cell.Index;
        UpdateGridFocus(false);
    }

    private void GridSearch_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _gridZone = 1;
        _gridTop = GridSearchSlot;
        UpdateGridFocus(false);
        OpenGridSearch();
    }

    private void LibraryToApps(bool fromRight)
    {
        if (!AppsAvailable)
        {
            if (fromRight) OpenSearch();
            else OpenStoreGrid();
            return;
        }
        OpenAppsPage(fromRight);
    }
}
