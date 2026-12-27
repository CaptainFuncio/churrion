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
    private double ShowOverlay(Grid layer, GlassPanel panel, TranslateTransform shift, Grid backdrop,
                               Image ambient, Image soft, TranslateTransform clipShift, Border dim, double hiddenX)
    {
        ambient.Source = _ambientShown;
        soft.Source = _softShown;
        layer.Visibility = Visibility.Visible;
        layer.UpdateLayout();

        shift.BeginAnimation(TranslateTransform.XProperty, null);
        shift.X = hiddenX;
        var r = panel.TransformToVisual(backdrop).TransformBounds(new Rect(panel.RenderSize));
        var scale = r.Width / Math.Max(1, panel.ActualWidth);
        r.X -= hiddenX * scale;
        var rad = panel.CornerRadius.TopLeft * scale;
        backdrop.Clip = new RectangleGeometry(r, rad, rad) { Transform = clipShift };

        clipShift.BeginAnimation(TranslateTransform.XProperty, null);
        clipShift.X = hiddenX * scale;

        shift.BeginAnimation(TranslateTransform.XProperty, Anim(0, 260));
        clipShift.BeginAnimation(TranslateTransform.XProperty, Anim(0, 260));
        dim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(200)));
        return scale;
    }

    private void UpdateMenuBackdrop()
    {
        if (!_menuOpen || MenuLayer.Visibility != Visibility.Visible || MenuPanel.ActualWidth < 1) return;
        Rect r;
        try { r = MenuPanel.TransformToVisual(BackdropMenu).TransformBounds(new Rect(MenuPanel.RenderSize)); }
        catch (InvalidOperationException) { return; }
        var scale = r.Width / MenuPanel.ActualWidth;
        if (scale <= 0) return;
        r.X -= MenuShift.X * scale;
        var rad = MenuPanel.CornerRadius.TopLeft * scale;
        _menuScale = scale;
        BackdropMenu.Clip = new RectangleGeometry(r, rad, rad) { Transform = _menuClipShift };
    }

    private static void HideOverlay(Grid layer, TranslateTransform shift, TranslateTransform clipShift, Border dim,
                                    double hiddenX, double scale, Func<bool> stillClosed)
    {
        var slide = Anim(hiddenX, 200, EasingMode.EaseIn);
        slide.Completed += (_, _) => { if (stillClosed()) layer.Visibility = Visibility.Collapsed; };
        shift.BeginAnimation(TranslateTransform.XProperty, slide);
        clipShift.BeginAnimation(TranslateTransform.XProperty, Anim(hiddenX * scale, 200, EasingMode.EaseIn));
        dim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, Motion.T(180)));
    }

    private void OpenMenu(MenuPage page = MenuPage.Home)
    {
        if (_popupOpen) ClosePopup();
        if (TryFindResource("PanelRadius") is CornerRadius pr)
            MenuPanel.CornerRadius = new CornerRadius(pr.TopRight);
        if (!_menuOpen)
        {
            _menuKey = null;
            _menuCatsFocus = page == MenuPage.Home;
        }
        else if (page != MenuPage.Home) _menuCatsFocus = false;
        BuildMenu(page);
        if (_menuOpen) return;
        _menuOpen = true;
        UpdateOverlayHints();
        BackdropMenu.Visibility = _settings.BlurMenus ? Visibility.Visible : Visibility.Collapsed;
        _menuScale = ShowOverlay(MenuLayer, MenuPanel, MenuShift, BackdropMenu, MenuAmbient, MenuSoft,
                                 _menuClipShift, MenuDim, MenuHiddenX);
    }

    private void CloseMenu()
    {
        if (!_menuOpen) return;
        _menuOpen = false;
        UpdateOverlayHints();
        ShowMenuPreview(false);
        HideOverlay(MenuLayer, MenuShift, _menuClipShift, MenuDim, MenuHiddenX, _menuScale, () => !_menuOpen);
    }

    private void OpenGameOptions()
    {
        if (Selected is not { } g) return;
        ShowGameOptions(g);
    }

    private void RefreshMenuIfOpen()
    {
        if (_menuOpen) BuildMenu(_page, MenuList.SelectedIndex);
    }

    private void CycleSoundKit(int dir)
    {
        var kits = SoundService.Kits;
        int i = Math.Max(0, Array.FindIndex(kits, k => k.Id == SoundService.Kit));
        var next = kits[(i + dir + kits.Length) % kits.Length].Id;
        _settings.SoundKit = next;
        SettingsService.Save(_settings);
        SoundService.SetKit(next);
        BuildMenu(MenuPage.Settings, label: L.T("Estilo de sonido"));
        SoundService.Play(UiSound.Done);
    }

    private static string YesNo(bool v) => v ? L.T("Sí") : "No";

    private static bool SameLook(MenuEntry a, MenuEntry b) =>
        a.Icon == b.Icon && a.Label == b.Label && a.Detail == b.Detail && a.Bar == b.Bar &&
        a.IsHeader == b.IsHeader && a.IsLink == b.IsLink && ReferenceEquals(a.Image, b.Image) &&
        a.Expanded == b.Expanded && a.Indent == b.Indent && a.Tiles == null && b.Tiles == null &&
        (a.Adjust == null) == (b.Adjust == null);

    private static void SetListItems(ListBox list, string key, List<MenuEntry> items)
    {
        if (Equals(list.Tag, key) && list.ItemsSource is ObservableCollection<MenuEntry> current &&
            current.Count == items.Count &&
            current.Select(e => (e.Label, e.IsHeader)).SequenceEqual(items.Select(e => (e.Label, e.IsHeader))))
        {
            int selected = list.SelectedIndex;
            for (int i = 0; i < items.Count; i++)
                if (!SameLook(current[i], items[i])) current[i] = items[i];
            if (selected >= 0 && list.SelectedIndex != selected) list.SelectedIndex = selected;
            return;
        }
        list.Tag = key;
        list.ItemsSource = new ObservableCollection<MenuEntry>(items);
    }

    private static void SelectListIndex(ListBox list, int index, int dir = 1)
    {
        if (list.ItemsSource is not IList<MenuEntry> items || items.Count == 0) return;
        index = Math.Clamp(index, 0, items.Count - 1);
        int i = index;
        while (i >= 0 && i < items.Count && items[i].IsHeader) i += dir;
        if (i < 0 || i >= items.Count)
        {
            i = index;
            while (i >= 0 && i < items.Count && items[i].IsHeader) i -= dir;
        }
        if (i < 0 || i >= items.Count) return;
        list.SelectedIndex = i;
        list.ScrollIntoView(items[i]);
    }

    private static void MoveList(ListBox list, int delta)
    {
        if (list.ItemsSource is not IList<MenuEntry> items || items.Count == 0) return;
        int dir = Math.Sign(delta);
        int i = Math.Max(0, list.SelectedIndex);
        for (int step = 0; step < Math.Abs(delta); step++)
        {
            int j = i + dir;
            while (j >= 0 && j < items.Count && items[j].IsHeader) j += dir;
            if (j < 0 || j >= items.Count) break;
            i = j;
        }
        list.SelectedIndex = i;
        list.ScrollIntoView(items[i]);
    }

    private void BuildMenu(MenuPage page, int select = 0, string? label = null)
    {
        page = page switch
        {
            MenuPage.Settings or MenuPage.Customize or MenuPage.View or MenuPage.SettingsSearch when _menuCat == MenuPage.CatSearch => MenuPage.CatSearch,
            MenuPage.SettingsSearch => MenuPage.CatSearch,
            MenuPage.Home => _menuCat,
            MenuPage.View => MenuPage.CatHome,
            MenuPage.Customize => _menuCat is MenuPage.CatHome or MenuPage.CatSystem ? _menuCat : MenuPage.CatLook,
            MenuPage.Settings => _menuCat is MenuPage.CatLibrary or MenuPage.CatHelp ? _menuCat : MenuPage.CatSystem,
            _ => page
        };
        if (IsCat(page)) _menuCat = page;
        else _menuCatsFocus = false;
        _page = page;
        var items = new List<MenuEntry>();
        string sub = L.T("Menú"), title = L.T("Menú");
        switch (page)
        {
            case MenuPage.Themes:
                sub = L.T("Apariencia");
                title = L.T("Tema");
                foreach (var th in ThemeService.All)
                {
                    var theme = th;
                    items.Add(new(theme.Id == ThemeService.Current.Id ? "\uE73E" : "\uE790", theme.Name, theme.Description, () => SetTheme(theme.Id)));
                }
                break;

            case MenuPage.CatLibrary:
                title = L.T("Biblioteca");
                BuildLibraryCat(items);
                break;

            case MenuPage.CatHome:
                title = L.T("Inicio");
                BuildViewItems(items);
                items.AddRange(SectionsOf(BuildCustomizeItems, "Juegos", "Ficha del juego"));
                break;

            case MenuPage.CatLook:
                title = L.T("Apariencia");
                items.AddRange(SectionsOf(BuildCustomizeItems, "Perfiles", "Estilo", "Fondo", "Barra superior"));
                break;

            case MenuPage.CatSystem:
                title = L.T("Sistema");
                items.AddRange(SectionsOf(BuildSettingsItems, "General", "Arranque"));
                items.AddRange(SectionsOf(BuildCustomizeItems, "Comportamiento"));
                items.AddRange(SectionsOf(BuildSettingsItems, "Copia de seguridad"));
                break;

            case MenuPage.CatHelp:
                title = L.T("Ayuda");
                items.AddRange(SectionsOf(BuildSettingsItems, "Ayuda"));
                break;

            case MenuPage.Platforms:
                title = L.T("Tiendas");
                var missing = _stores.Where(st => st.State is StoreState.NotInstalled or StoreState.Installing).ToList();
                if (missing.Count > 0) items.Add(MenuEntry.Header(L.T("Instaladas")));
                foreach (var st in _stores.Except(missing))
                {
                    var store = st;
                    string detail;
                    if (store.Source is { } src && (src != GameSource.Xbox || _ownedXbox.Count > 0))
                    {
                        int available = _all.Count(g => g.Source == src && !g.IsInstalled && g.DownloadProgress == null);
                        int installed = _all.Count(g => g.Source == src && g.IsInstalled);
                        detail = available > 0 ? L.F("{0} por instalar", available) : L.F("{0} instalados", installed);
                    }
                    else detail = store.State == StoreState.Installed ? L.T("Instalada") : L.T("No instalada");
                    items.Add(new(store.Icon == null ? "\uE719" : "", store.Name, detail, () =>
                    {
                        _platform = store;
                        _platformFrom = MenuPage.Platforms;
                        BuildMenu(MenuPage.Platform);
                    }) { Image = store.Icon, IsLink = true });
                }
                if (missing.Count > 0)
                {
                    items.Add(MenuEntry.Header(L.T("Disponibles para instalar")));
                    foreach (var st in missing)
                    {
                        var store = st;
                        bool busy = store.State == StoreState.Installing;
                        items.Add(new(store.Icon == null ? "\uE719" : "", store.Name, busy ? L.T("Instalando…") : L.T("A para instalar"), () => ActivateStore(store))
                        {
                            Image = store.Icon, Busy = busy
                        });
                    }
                }
                break;

            case MenuPage.Platform when _platform is { } p:
                sub = L.T("Tiendas");
                title = p.Name;
                if (p.Source is { } psrc && InstallSources.Contains(psrc))
                {
                    items.Add(MenuEntry.Header(L.T("Juegos")));
                    int available = _all.Count(g => g.Source == psrc && !g.IsInstalled && g.DownloadProgress == null);
                    items.Add(new("\uE896", L.T("Por instalar"), available.ToString(), () => ShowInstallGroup(psrc)) { IsLink = true });
                    var ownedCount = OwnedCount(psrc);
                    if (psrc == GameSource.Xbox)
                    {
                        BuildXboxAccountItems(items, ownedCount);
                        Dispatcher.BeginInvoke(XboxOwnershipNotice);
                    }
                    else
                        items.Add(new("\uE77B", L.T("Biblioteca"), L.F("{0} juegos", ownedCount), () =>
                            ShowToast(EmptyStoreHint(psrc) ?? L.F("Se lee de {0} con tu sesión iniciada", p.Name), persist: EmptyStoreHint(psrc) != null)));
                }
                items.Add(MenuEntry.Header(L.T("Aplicación")));
                var appLabel = p.State switch
                {
                    StoreState.Installed => L.F("Abrir {0}", p.Name),
                    StoreState.Installing => L.T("Instalando…"),
                    _ => L.F("Instalar {0}", p.Name)
                };
                items.Add(new(p.State == StoreState.Installed ? "\uE8A7" : "\uE896", appLabel, "", () => ActivateStore(p)));
                break;

            case MenuPage.AddGame:
                BuildBrowser(items, ref sub, ref title);
                break;

            case MenuPage.TopIcons:
                sub = L.T("Apariencia");
                title = L.T("Barra superior");
                BuildTopIconItems(items);
                break;

            case MenuPage.CustomProfile when CurrentProfile is { } cprof:
                sub = L.T("Apariencia");
                title = cprof.Name;
                BuildCustomProfileItems(items, cprof);
                break;

            case MenuPage.Apps:
                title = L.T("Apps");
                BuildAppsPage(items);
                break;

            case MenuPage.PickApp:
                sub = L.T("Apps");
                title = L.T("Añadir app");
                BuildPickAppPage(items);
                break;

            case MenuPage.Updates:
                title = L.T("Actualizaciones");
                BuildUpdatesPage(items);
                break;

            case MenuPage.CatSearch:
                title = L.T("Buscar en ajustes");
                items.Add(new("\uE721", L.T("Buscar"), _settingsQuery.Length > 0 ? $"«{_settingsQuery}»" : L.T("Escribe lo que quieres cambiar"), AskSettingsSearch));
                if (_settingsQuery.Length > 0) BuildSettingsSearch(items);
                break;
        }
        ShowMenuPreview(page is MenuPage.CatLook or MenuPage.CatHome or MenuPage.Themes or MenuPage.TopIcons or MenuPage.CustomProfile);
        bool cat = IsCat(page);
        MenuSub.Text = sub;
        MenuSub.Visibility = cat ? Visibility.Collapsed : Visibility.Visible;
        MenuTitle.Text = title;
        var (batPct, batCharging, hasBattery) = SystemStatus.Battery();
        MenuBattery.Text = hasBattery && batPct is int bp ? (batCharging ? L.F("{0} %  ·  cargando", bp) : $"{bp} %") : "";
        MenuBackHint.Text = _menuCatsFocus ? L.T("Cerrar") : L.T("Atrás");
        MenuFooter.Text = Environment.UserName;
        MenuClock.Text = DateTime.Now.ToString("t");
        int depth = MenuDepth(page);
        var key = $"{page}:{_platform?.Name}:{_browsePath}";
        if (_menuOpen && _menuKey != null && key != _menuKey) AnimateMenuContent(depth >= _menuDepth ? 1 : -1);
        _menuKey = key;
        _menuDepth = depth;
        SetListItems(MenuList, key, items);
        var at = label == null ? select : Math.Max(0, items.FindIndex(e => e.Label == label));
        if (_menuCatsFocus) MenuList.SelectedIndex = -1;
        else SelectListIndex(MenuList, at);
        BuildMenuCats();
        UpdateOverlayHints();
        QueueMenuPreviewMark();
    }

    private MenuPage _platformFrom = MenuPage.Platforms;

    private static MenuEntry Section(string name, string summary) => MenuEntry.Header(name) with { Detail = summary };

    private void BuildSettingsItems(List<MenuEntry> items)
    {
        string On(bool v, string text) => v ? $"{text} ✓" : text;

        items.Add(Section(L.T("General"), $"{L.Name(L.Current)}  ·  {(_settings.Sounds ? L.T("Con sonidos") : L.T("Sin sonidos"))}"));
        items.Add(new("\uE774", L.T("Idioma"), $"◀  {L.Name(L.Current)}  ▶", () => CycleLanguage(1))
        {
            Adjust = d => CycleLanguage(d)
        });
        items.Add(new("\uE995", L.T("Sonidos de navegación"), YesNo(_settings.Sounds), () =>
        {
            _settings.Sounds = !_settings.Sounds;
            SoundService.Enabled = _settings.Sounds;
            SettingsService.Save(_settings);
            BuildMenu(MenuPage.Settings, label: L.T("Sonidos de navegación"));
        }));
        items.Add(new("\uE8D6", L.T("Estilo de sonido"), $"◀  {L.T(SoundService.Kits.First(k => k.Id == SoundService.Kit).Name)}  ▶", () => CycleSoundKit(1))
        {
            Adjust = CycleSoundKit
        });

        items.Add(Section(L.T("Arranque"), StartupService.ConsoleMode ? L.T("Modo consola ✓")
            : StartupService.AutoStart ? L.T("Se inicia con Windows ✓") : L.T("Inicio manual")));
        items.Add(new("\uE7E8", L.T("Iniciar con Windows"), YesNo(StartupService.AutoStart), () =>
        {
            StartupService.AutoStart = !StartupService.AutoStart;
            BuildMenu(MenuPage.Settings, label: L.T("Iniciar con Windows"));
        }));
        items.Add(new("\uE7FC", L.T("Modo consola"), YesNo(StartupService.ConsoleMode), () =>
        {
            if (StartupService.ConsoleMode)
            {
                StartupService.ConsoleMode = false;
                BuildMenu(MenuPage.Settings, label: L.T("Modo consola"));
                return;
            }
            AskConfirm("console", "\uE7FC", L.T("¿Activar el modo consola?"),
                L.F("{0} sustituirá al escritorio de Windows al iniciar sesión. Puedes desactivarlo aquí cuando quieras.", AppName),
                L.T("Activar"), () =>
                {
                    StartupService.ConsoleMode = true;
                    BuildMenu(MenuPage.Settings, label: L.T("Modo consola"));
                }, allowSkip: false);
        }));

        bool sgdbOk = _art.SgdbHasKey && _art.SgdbStatus == L.T("Activo");
        items.Add(Section(L.T("Biblioteca"), ""));
        items.Add(RefreshLibraryItem());
        items.Add(Section(L.T("Arte"), $"SteamGridDB  ·  {On(sgdbOk, _art.SgdbStatus)}"));
        items.Add(new("\uE8B9", "SteamGridDB", On(sgdbOk, _art.SgdbStatus), () =>
            AskKey(L.T("Clave de API de SteamGridDB"), _settings.SteamGridDbApiKey, key =>
            {
                _settings.SteamGridDbApiKey = key;
                SettingsService.Save(_settings);
                ReloadArt();
            })));
        items.Add(new("\uE72C", L.T("Volver a descargar el arte"), "", () => { CloseMenu(); ReloadArt(); }));

        items.Add(Section(L.T("Actualizaciones"), UpdatesSummary));
        items.Add(new("\uE895", L.T("Actualizaciones"), L.T("Churrion, Windows y drivers"), () =>
        {
            BuildMenu(MenuPage.Updates);
            if (_sysUpdates == null && !_sysSearching && !_sysInstalling) _ = SearchSystemUpdatesAsync();
        }) { IsLink = true, Busy = _sysSearching || _sysInstalling || IsBusy("update-install") });

        BuildBackupItems(items);

        items.Add(Section(L.T("Ayuda"), L.T("Problemas y sugerencias")));
        items.Add(new("\uE939", L.T("Informar de un problema o sugerencia"), "GitHub", ShowFeedback));
        items.Add(new("\uE7BE", L.T("Ver el tour de nuevo"), "", () => { CloseMenu(); StartTour(); }));

        if (_settings.SkipConfirm.Count > 0)
            items.Add(new("\uE7BA", L.T("Volver a pedir confirmación"), L.F("{0} omitidas", _settings.SkipConfirm.Count), () =>
            {
                _settings.SkipConfirm.Clear();
                SettingsService.Save(_settings);
                ShowToast(L.T("Se volverá a pedir confirmación"));
                BuildMenu(MenuPage.Settings);
            }));
    }

    private void BuildBrowser(List<MenuEntry> items, ref string sub, ref string title)
    {
        if (_browsePath == null)
        {
            title = L.T("Añadir juego");
            sub = L.T("Elige el ejecutable del juego");
            items.Add(MenuEntry.Header(L.T("Lugares")));
            void Place(string name, string? path)
            {
                if (string.IsNullOrEmpty(path) || !Directory.Exists(path)) return;
                items.Add(new("\uE8B7", name, "", () => Browse(path)) { IsLink = true });
            }
            Place(L.T("Escritorio"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            Place(L.T("Descargas"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
            Place(L.T("Archivos de programa"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            Place(L.T("Archivos de programa (x86)"), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            items.Add(MenuEntry.Header(L.T("Unidades")));
            foreach (var d in DriveInfo.GetDrives())
            {
                try
                {
                    if (!d.IsReady || d.DriveType is not (DriveType.Fixed or DriveType.Removable)) continue;
                    var root = d.RootDirectory.FullName;
                    var name = string.IsNullOrWhiteSpace(d.VolumeLabel) ? root.TrimEnd('\\') : $"{d.VolumeLabel} ({root.TrimEnd('\\')})";
                    items.Add(new("\uEDA2", name, L.F("{0} GB libres", d.AvailableFreeSpace / 1_000_000_000), () => Browse(root)) { IsLink = true });
                }
                catch { }
            }
            return;
        }

        var path = _browsePath;
        title = Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } n ? n : path;
        sub = path;
        try
        {
            foreach (var dir in Directory.EnumerateDirectories(path)
                         .Where(x => (File.GetAttributes(x) & (FileAttributes.Hidden | FileAttributes.System)) == 0)
                         .OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase).Take(400))
            {
                var target = dir;
                items.Add(new("\uE8B7", Path.GetFileName(dir), "", () => Browse(target)) { IsLink = true });
            }
            foreach (var file in Directory.EnumerateFiles(path)
                         .Where(f => ManualGames.Extensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                         .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase).Take(400))
            {
                var target = file;
                items.Add(new("\uE7FC", Path.GetFileName(file), L.T("Añadir"), () => AddManualGame(target)));
            }
        }
        catch { }
        if (items.Count == 0) items.Add(MenuEntry.Header(L.T("No hay carpetas ni ejecutables aquí")));
    }

    private void Browse(string path)
    {
        try { Directory.EnumerateFileSystemEntries(path).FirstOrDefault(); }
        catch { ShowError(L.T("No se puede abrir esta carpeta")); return; }
        _browsePath = path;
        BuildMenu(MenuPage.AddGame);
    }

    private void AddManualGame(string file)
    {
        OpenKeyboard(KbMode.Text, L.T("Nombre del juego"), ManualGames.SuggestedName(file), false, async name =>
        {
            if (string.IsNullOrWhiteSpace(name)) name = ManualGames.SuggestedName(file);
            var id = ManualGames.Add(name.Trim(), file);
            CloseMenu();
            _browsePath = null;
            await RefreshAsync(quiet: true);
            _rowIndex = 0;
            ApplyView(id);
            ShowToast(L.F("{0} añadido", name.Trim()));
        });
    }

    private void CycleSort(int dir)
    {
        var modes = Enum.GetValues<SortMode>();
        _settings.Sort = modes[((int)_settings.Sort + dir + modes.Length) % modes.Length];
        SettingsService.Save(_settings);
        ApplyView(null);
        BuildMenu(MenuPage.CatHome, label: L.T("Orden de los juegos"));
    }

    private void PromptKey(string title, string current, Action<string> save, Action after)
    {
        string? clip = null;
        try { clip = Clipboard.GetText()?.Trim(); } catch { }
        if (clip != null && Regex.IsMatch(clip, "^[0-9a-fA-F]{32}$") && clip != current)
        {
            save(clip);
            after();
            return;
        }
        OpenKeyboard(KbMode.Text, title, current, false, v =>
        {
            save(v.Trim());
            after();
        });
    }

    private string _settingsQuery = "";

    private void AskSettingsSearch() =>
        OpenKeyboard(KbMode.Text, L.T("Buscar en ajustes"), _settingsQuery, false, v =>
        {
            _settingsQuery = v.Trim();
            _menuCatsFocus = false;
            BuildMenu(MenuPage.CatSearch, _settingsQuery.Length > 0 ? 2 : 0);
        });

    private static string Fold(string text)
    {
        var d = text.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(d.Length);
        foreach (var c in d)
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private void BuildSettingsSearch(List<MenuEntry> items)
    {
        var q = Fold(_settingsQuery);
        var found = new List<MenuEntry>();
        void Scan(string where, Action<List<MenuEntry>> build)
        {
            var all = new List<MenuEntry>();
            build(all);
            string? section = null;
            foreach (var e in all)
            {
                if (e.IsHeader) { section = e.Label; continue; }
                if (e.Tiles != null || string.IsNullOrEmpty(e.Label)) continue;
                if (Fold(e.Label).Contains(q) || (section != null && Fold(section).Contains(q)))
                    found.Add(e);
            }
        }
        Scan(L.T("Ajustes"), BuildSettingsItems);
        Scan(L.T("Personalizar"), BuildCustomizeItems);
        var results = found.GroupBy(e => e.Label).Select(g => g.First()).ToList();
        items.Add(MenuEntry.Header(results.Count == 0 ? L.T("Sin resultados") : L.F("{0} resultados", results.Count)));
        items.AddRange(results);
    }

    private void AskKey(string title, string current, Action<string> save) =>
        PromptKey(title, current, save, () => BuildMenu(_page, MenuList.SelectedIndex));

    private string? _menuKey;
    private int _menuDepth;

    private int MenuDepth(MenuPage page) => page switch
    {
        MenuPage.Themes or MenuPage.TopIcons or MenuPage.CustomProfile or MenuPage.Platform or MenuPage.PickApp or MenuPage.SettingsSearch => 2,
        MenuPage.AddGame => _browsePath == null ? 2 : 3 + _browsePath.TrimEnd('\\').Count(c => c == '\\'),
        _ => 1
    };

    private void AnimateMenuContent(int dir)
    {
        if (!_menuOpen || dir == 0 || Customization.ReducedMotion) return;
        MenuContentShift.BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(36 * dir, 0, Motion.T(220)) { EasingFunction = Motion.Out });
        MenuList.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, Motion.T(200)));
    }

    private void MenuBack()
    {
        if (_menuCatsFocus)
        {
            CloseMenu();
            return;
        }
        if (IsCat(_page))
        {
            FocusMenuCats();
            return;
        }
        switch (_page)
        {
            case MenuPage.Themes:
                BuildMenu(MenuPage.CatLook, label: L.T("Tema"));
                break;
            case MenuPage.TopIcons:
                BuildMenu(MenuPage.CatLook, label: L.T("Iconos de la barra superior"));
                break;
            case MenuPage.CustomProfile:
                BuildMenu(MenuPage.CatLook, label: CurrentProfile?.Name);
                break;
            case MenuPage.Platform:
                BuildMenu(_platformFrom, label: _platform?.Name);
                break;
            case MenuPage.PickApp:
                BuildMenu(MenuPage.Apps, label: L.T("Añadir app"));
                break;
            case MenuPage.AddGame when _browsePath != null:
                var leaving = _browsePath;
                _browsePath = Directory.GetParent(_browsePath.TrimEnd('\\'))?.FullName;
                BuildMenu(MenuPage.AddGame, label: Path.GetFileName(leaving.TrimEnd('\\')));
                break;
            case MenuPage.AddGame:
                BuildMenu(MenuPage.CatLibrary, label: L.T("Añadir juego"));
                break;
            default:
                BuildMenu(_menuCat);
                break;
        }
    }

    private void SetTheme(string id)
    {
        _settings.Theme = id;
        SettingsService.Save(_settings);
        ThemeService.Apply(id);
        UpdateTopUi();
        if (_menuOpen) BuildMenu(_page, MenuList.SelectedIndex);
    }

    private void CycleTheme(int dir)
    {
        var all = ThemeService.All;
        int i = Array.FindIndex(all, t => t.Id == ThemeService.Current.Id);
        SetTheme(all[(i + dir + all.Length) % all.Length].Id);
    }

    private void CycleLayout(int dir)
    {
        var all = CardLayout.All;
        int i = Array.FindIndex(all, l => l.Id == _layout.Id);
        _settings.Layout = all[(i + dir + all.Length) % all.Length].Id;
        SettingsService.Save(_settings);
        ApplyCardLayout(refresh: true);
        BuildMenu(MenuPage.Customize, label: L.T("Diseño de inicio"));
    }

    private void CycleRowPosition(int dir)
    {
        int i = Math.Max(0, Array.FindIndex(RowPositions, p => p.Id == _settings.RowPosition));
        _settings.RowPosition = RowPositions[(i + dir + RowPositions.Length) % RowPositions.Length].Id;
        _settings.RowLift = 0;
        SettingsService.Save(_settings);
        ApplyCardLayout(refresh: false);
        BuildMenu(MenuPage.Customize, label: L.T("Posición de los juegos"));
    }

    private void CycleLanguage(int dir)
    {
        var all = L.Languages;
        int i = Array.FindIndex(all, l => l.Id == L.Current);
        var next = all[((i < 0 ? 0 : i) + dir + all.Length) % all.Length];
        AskConfirm("language", "\uE774", L.F("¿Cambiar a {0}?", next.Name),
            L.T("La app se reiniciará para aplicar el idioma."), L.T("Cambiar"), () =>
            {
                _settings.Language = next.Id;
                SettingsService.Save(_settings);
                RestartApp();
            }, allowSkip: false);
    }

    private void RestartApp()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe != null) Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
        }
        catch (Exception ex) { Diagnostics.Write($"Reinicio: {ex.Message}"); }
        Application.Current.Shutdown();
    }

    private void ActivateMenu() => (MenuList.SelectedItem as MenuEntry)?.Execute();
}
