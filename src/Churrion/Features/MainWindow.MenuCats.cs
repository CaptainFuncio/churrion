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
        MenuPage.Platforms, MenuPage.Apps, MenuPage.CatLibrary, MenuPage.CatHome,
        MenuPage.CatLook, MenuPage.CatSystem, MenuPage.Updates, MenuPage.CatHelp, MenuPage.CatSearch
    };

    private MenuPage _menuCat = MenuPage.Platforms;
    private bool _menuCatsFocus = true;

    private static bool IsCat(MenuPage page) => Array.IndexOf(CatPages, page) >= 0;

    private static string CatTitle(MenuPage page) => page switch
    {
        MenuPage.Platforms => L.T("Tiendas"),
        MenuPage.Apps => L.T("Apps"),
        MenuPage.CatLibrary => L.T("Biblioteca"),
        MenuPage.CatHome => L.T("Inicio"),
        MenuPage.CatLook => L.T("Apariencia"),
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
        MenuPage.CatHome => "\uE80F",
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

    private void HandleMenuInput(PadButton b)
    {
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
