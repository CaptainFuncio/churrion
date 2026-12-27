using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private static readonly MenuPage[] CatPages =
    {
        MenuPage.Platforms, MenuPage.Apps, MenuPage.CatLibrary,
        MenuPage.CatLook, MenuPage.CatSystem, MenuPage.Updates, MenuPage.CatHelp, MenuPage.CatSearch
    };

    private MenuPage _menuCat = MenuPage.Platforms;
    private bool _menuCatsFocus = true;

    private static bool IsCat(MenuPage page) => Array.IndexOf(CatPages, page) >= 0;

    private static string CatTitle(MenuPage page) => page switch
    {
        MenuPage.Platforms => L.T("Tiendas"),
        MenuPage.Apps => L.T("Aplicaciones"),
        MenuPage.CatLibrary => L.T("Biblioteca"),
        MenuPage.CatLook => L.T("Personalización"),
        MenuPage.CatSystem => L.T("Sistema"),
        MenuPage.Updates => L.T("Actualizaciones"),
        MenuPage.CatSearch => L.T("Buscar en ajustes"),
        _ => L.T("Ayuda")
    };

    private static string CatIcon(MenuPage page) => page switch
    {
        MenuPage.Platforms => "\uE719",
        MenuPage.Apps => "\uE71D",
        MenuPage.CatLibrary => "\uE8F1",
        MenuPage.CatLook => "\uE790",
        MenuPage.CatSystem => "\uE713",
        MenuPage.Updates => "\uE895",
        MenuPage.CatSearch => "\uE721",
        _ => "\uE897"
    };

    private void BuildMenuCats()
    {
        var items = CatPages.Select(p => new MenuEntry(CatIcon(p), CatTitle(p), "", () => EnterCat(p))).ToList();
        SetListItems(MenuCats, "cats", items);
        int i = Array.IndexOf(CatPages, _menuCat);
        if (i >= 0 && MenuCats.SelectedIndex != i) MenuCats.SelectedIndex = i;
        MenuCats.Opacity = _menuCatsFocus ? 1 : 0.55;
    }

    private void EnterCat(MenuPage page)
    {
        _menuCatsFocus = false;
        if (_page != page) BuildMenu(page);
        else
        {
            SelectListIndex(MenuList, 0);
            BuildMenuCats();
            UpdateOverlayHints();
        }
    }

    private void FocusMenuCats(int index = -1)
    {
        _menuCatsFocus = true;
        MenuList.SelectedIndex = -1;
        BuildMenuCats();
        if (index >= 0) MenuCats.SelectedIndex = index;
        MenuBackHint.Text = L.T("Cerrar");
        UpdateOverlayHints();
    }

    private void FocusMenuContent()
    {
        if (!_menuCatsFocus) return;
        _menuCatsFocus = false;
        BuildMenuCats();
        MenuBackHint.Text = L.T("Atrás");
        UpdateOverlayHints();
    }

    private void MoveMenuCat(int delta)
    {
        int count = MenuCats.Items.Count;
        if (count == 0) return;
        int i = Math.Clamp(MenuCats.SelectedIndex + delta, 0, count - 1);
        MenuCats.SelectedIndex = i;
        if (i < CatPages.Length && _page != CatPages[i]) BuildMenu(CatPages[i]);
    }

    private int _lookTab;

    private static readonly string[] LookTabs = { "Tema", "Fondo", "Inicio", "Ficha", "Barra" };

    private void BuildLookTab(List<MenuEntry> items)
    {
        switch (_lookTab)
        {
            case 0: items.AddRange(SectionsOf(BuildCustomizeItems, "Perfiles", "Estilo")); break;
            case 1: items.AddRange(SectionsOf(BuildCustomizeItems, "Fondo")); break;
            case 2:
                BuildViewItems(items);
                items.AddRange(SectionsOf(BuildCustomizeItems, "Juegos"));
                break;
            case 3: items.AddRange(SectionsOf(BuildCustomizeItems, "Ficha del juego")); break;
            default: items.AddRange(SectionsOf(BuildCustomizeItems, "Barra superior")); break;
        }
    }

    private void UpdateMenuTabs()
    {
        bool on = _page == MenuPage.CatLook;
        MenuTabs.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        if (!on) return;
        MenuTabs.Children.Clear();
        for (int i = 0; i < LookTabs.Length; i++)
        {
            int tab = i;
            bool sel = i == _lookTab;
            var text = new TextBlock { Text = L.T(LookTabs[i]), FontSize = (double)FindResource("FontBody"), FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal };
            text.SetResourceReference(TextBlock.ForegroundProperty, sel ? "InkInverseBrush" : "InkBrush");
            var chip = new Border { CornerRadius = new CornerRadius(20), Padding = new Thickness(20, 8, 20, 9), Margin = new Thickness(0, 0, 8, 0), Child = text, Cursor = Cursors.Hand };
            chip.SetResourceReference(Border.BackgroundProperty, sel ? "AccentBrush" : "Ink1A");
            chip.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                SetLookTab(tab, focusContent: true);
            };
            MenuTabs.Children.Add(chip);
        }
    }

    private void SetLookTab(int tab, bool focusContent = false)
    {
        tab = (tab + LookTabs.Length) % LookTabs.Length;
        if (tab == _lookTab && _page == MenuPage.CatLook) return;
        _lookTab = tab;
        if (focusContent) _menuCatsFocus = false;
        BuildMenu(MenuPage.CatLook, _menuCatsFocus ? 0 : FirstSelectable());
        SoundService.Play(UiSound.Tab);
    }

    private int FirstSelectable()
    {
        int i = 0;
        foreach (var item in MenuList.Items)
        {
            if (item is MenuEntry { IsHeader: false }) return i;
            i++;
        }
        return 0;
    }

    private void HandleMenuInput(PadButton b)
    {
        if (!_menuCatsFocus && _page == MenuPage.CatLook && b is PadButton.LB or PadButton.RB)
        {
            SetLookTab(_lookTab + (b == PadButton.RB ? 1 : -1));
            if (MenuList.SelectedIndex < 0 || MenuList.SelectedItem is MenuEntry { IsHeader: true }) SelectListIndex(MenuList, FirstSelectable());
            return;
        }
        if (_menuCatsFocus)
        {
            switch (b)
            {
                case PadButton.Up: MoveMenuCat(-1); break;
                case PadButton.Down: MoveMenuCat(+1); break;
                case PadButton.LB: MoveMenuCat(-3); break;
                case PadButton.RB: MoveMenuCat(+3); break;
                case PadButton.Right:
                case PadButton.A: (MenuCats.SelectedItem as MenuEntry)?.Execute(); break;
                case PadButton.B:
                case PadButton.Back: CloseMenu(); break;
                case PadButton.Start: CloseMenu(); OpenQuickMenu(); break;
            }
            return;
        }
        switch (b)
        {
            case PadButton.Up: MoveList(MenuList, -1); break;
            case PadButton.Down: MoveList(MenuList, +1); break;
            case PadButton.LB: MoveList(MenuList, -5); break;
            case PadButton.RB: MoveList(MenuList, +5); break;
            case PadButton.Left:
                if (MenuList.SelectedItem is MenuEntry { Adjust: { } adjust }) adjust(-1);
                else MenuBack();
                break;
            case PadButton.Right: (MenuList.SelectedItem as MenuEntry)?.Adjust?.Invoke(+1); break;
            case PadButton.A: ActivateMenu(); break;
            case PadButton.B: MenuBack(); break;
            case PadButton.Back: CloseMenu(); break;
            case PadButton.Start: CloseMenu(); OpenQuickMenu(); break;
        }
    }

    private void MenuCats_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.OriginalSource is DependencyObject d &&
            ItemsControl.ContainerFromElement(MenuCats, d) is ListBoxItem { DataContext: MenuEntry entry })
        {
            int i = MenuCats.Items.IndexOf(entry);
            if (i >= 0 && i < CatPages.Length)
            {
                _menuCatsFocus = true;
                MenuCats.SelectedIndex = i;
                BuildMenu(CatPages[i]);
            }
        }
    }

    private List<MenuEntry> SectionsOf(Action<List<MenuEntry>> build, params string[] sections)
    {
        var all = new List<MenuEntry>();
        build(all);
        var wanted = sections.Select(L.T).ToList();
        var result = new List<MenuEntry>();
        foreach (var name in wanted)
        {
            bool inside = false;
            foreach (var e in all)
            {
                if (e.IsHeader)
                {
                    inside = e.Label == name;
                    if (inside) result.Add(e with { Detail = "" });
                    continue;
                }
                if (inside) result.Add(e);
            }
        }
        return result;
    }

    private void BuildViewItems(List<MenuEntry> items)
    {
        items.Add(MenuEntry.Header(L.T("Orden")));
        items.Add(new("\uE8CB", L.T("Orden de los juegos"), $"◀  {LibraryView.Name(_settings.Sort)}  ▶", () => CycleSort(+1)) { Adjust = CycleSort });
        items.Add(new(_settings.FavoritesOnly ? "\uE735" : "\uE734", L.T("Solo favoritos"), YesNo(_settings.FavoritesOnly), () =>
        {
            _settings.FavoritesOnly = !_settings.FavoritesOnly;
            SettingsService.Save(_settings);
            ApplyView(null);
            BuildMenu(MenuPage.CatHome, label: L.T("Solo favoritos"));
        }));
        items.Add(new("\uE7B3", L.T("Mostrar ocultos"), YesNo(_settings.ShowHidden), () =>
        {
            _settings.ShowHidden = !_settings.ShowHidden;
            SettingsService.Save(_settings);
            ApplyView(null);
            BuildMenu(MenuPage.CatHome, label: L.T("Mostrar ocultos"));
        }));
    }

    private void BuildLibraryCat(List<MenuEntry> items)
    {
        var library = SectionsOf(BuildSettingsItems, "Biblioteca", "Arte");
        items.AddRange(library.Take(1));
        items.Add(new("\uE710", L.T("Añadir juego"), L.T("Desde un ejecutable"), () =>
        {
            _browsePath = null;
            BuildMenu(MenuPage.AddGame);
        }) { IsLink = true });
        items.AddRange(library.Skip(1));
    }
}
