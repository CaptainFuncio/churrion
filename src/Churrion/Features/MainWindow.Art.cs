using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private static readonly ArtKind[] ArtTabKinds = { ArtKind.Cover, ArtKind.Hero, ArtKind.Logo };
    private const int ArtGameTab = 3;

    private int _artTab;
    private bool _artSearching;
    private readonly Dictionary<ArtKind, List<SgdbImage>> _artLists = new();
    private readonly Dictionary<ArtKind, ImageSource?> _artCurrent = new();
    private readonly List<(Border Tile, ImageSource? Thumb, Action Apply)> _artCells = new();

    private static string ArtTabName(int tab) => tab switch
    {
        0 => L.T("Portada"),
        1 => L.T("Fondo"),
        2 => "Logo",
        _ => L.T("Juego")
    };

    private int ArtColumns => _artTab switch { 0 => 5, 1 => 2, _ => 3 };

    private static (double W, double H) ArtTileSize(ArtKind kind) => kind switch
    {
        ArtKind.Cover => (228, 342),
        ArtKind.Hero => (600, 194),
        _ => (390, 160)
    };

    private void OpenArtStudio(GameEntry game, int tab = 0, string? search = null)
    {
        if (!_art.SgdbHasKey)
        {
            ShowSgdbKeyHelp(() => { if (_art.SgdbHasKey) OpenArtStudio(game, tab, search); });
            return;
        }
        _artPickerOpen = true;
        _artGame = game;
        _artLists.Clear();
        _artCurrent.Clear();
        _sgdbResults = new();
        ArtPickerSub.Text = game.Title;
        ArtLayer.Visibility = Visibility.Visible;
        bool motion = !Customization.ReducedMotion;
        ArtLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(motion ? 200 : 1)));
        ArtShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(motion ? 36 : 0, 0, Motion.T(motion ? 340 : 1))
        {
            EasingFunction = Motion.Out
        });
        SoundService.Play(UiSound.Open);
        _ = LoadArtCurrentAsync(game);
        if (search == null && game.Source == GameSource.Steam && !string.IsNullOrEmpty(game.SteamAppId))
            _ = LoadSteamMatchAsync(game);
        if (search != null)
        {
            _artTab = ArtGameTab;
            _ = SearchArtGameAsync(search);
        }
        ShowArtTab(search != null ? ArtGameTab : tab);
    }

    private void CloseArtPicker()
    {
        if (!_artPickerOpen) return;
        _artPickerOpen = false;
        _artPickCts?.Cancel();
        var fade = new DoubleAnimation(0, Motion.T(Customization.ReducedMotion ? 1 : 160));
        fade.Completed += (_, _) =>
        {
            if (_artPickerOpen) return;
            ArtLayer.Visibility = Visibility.Collapsed;
            ArtStrip.Children.Clear();
            _artCells.Clear();
            ArtBg.Background = null;
            ArtPrevHero.ClearValue(Border.BackgroundProperty);
            ArtPrevCover.ClearValue(Border.BackgroundProperty);
            ArtPrevLogo.Source = null;
        };
        ArtLayer.BeginAnimation(OpacityProperty, fade);
        if (_popupOpen) RefreshPopup();
    }

    private void BuildArtTabs()
    {
        ArtTabs.Children.Clear();
        for (int i = 0; i <= ArtGameTab; i++)
        {
            bool active = i == _artTab;
            var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            panel.Children.Add(new TextBlock
            {
                Text = ArtTabName(i),
                FontSize = TypeScale.Body,
                FontWeight = FontWeights.SemiBold,
                Opacity = active ? 1 : 0.55,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            panel.Children.Add(new Border
            {
                Height = 3,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(4, 8, 4, 0),
                Background = active ? (Brush)FindResource("AccentBrush") : Brushes.Transparent
            });
            var tab = new Border { Style = (Style)FindResource("NavTab"), Child = panel, Tag = i, Cursor = Cursors.Hand };
            tab.MouseLeftButtonUp += (s, e) =>
            {
                if (s is Border { Tag: int n }) { e.Handled = true; ShowArtTab(n); }
            };
            ArtTabs.Children.Add(tab);
        }
    }

    private void ArtTabPrev_Click(object sender, MouseButtonEventArgs e) { e.Handled = true; ShowArtTab((_artTab + ArtGameTab) % (ArtGameTab + 1)); }
    private void ArtTabNext_Click(object sender, MouseButtonEventArgs e) { e.Handled = true; ShowArtTab((_artTab + 1) % (ArtGameTab + 1)); }

    private void ShowArtTab(int tab)
    {
        if (_artGame is not { } game) return;
        bool changed = tab != _artTab;
        _artTab = tab;
        _artIndex = 0;
        BuildArtTabs();
        ArtScroll.ScrollToVerticalOffset(0);
        ArtHintX.Visibility = tab == ArtGameTab ? Visibility.Collapsed : Visibility.Visible;
        ArtHintA.Text = tab == ArtGameTab ? L.T("Elegir") : L.T("Aplicar");
        if (changed && !Customization.ReducedMotion)
            ArtStrip.BeginAnimation(OpacityProperty, new DoubleAnimation(0.2, 1, Motion.T(220)));

        _artPickCts?.Cancel();
        _artPickCts = new CancellationTokenSource();
        var ct = _artPickCts.Token;
        ArtStrip.Children.Clear();
        _artCells.Clear();

        if (tab == ArtGameTab)
        {
            if (_sgdbResults.Count == 0 && !_artSearching) _ = SearchArtGameAsync(game.Title);
            else BuildGameCells();
            return;
        }
        var kind = ArtTabKinds[tab];
        if (_artLists.TryGetValue(kind, out var list))
        {
            BuildImageCells(kind, list);
            return;
        }
        ArtStatus.Text = L.T("Buscando en SteamGridDB…");
        ArtStatus.Visibility = Visibility.Visible;
        UpdateArtPreview();
        _ = LoadArtListAsync(game, kind, tab, ct);
    }

    private async Task LoadArtListAsync(GameEntry game, ArtKind kind, int tab, CancellationToken ct)
    {
        List<SgdbImage> images;
        try { images = await _art.Sgdb.ListAsync(game, kind, ct); }
        catch { images = new(); }
        if (ct.IsCancellationRequested || !_artPickerOpen) return;
        var list = images.Take(40).ToList();
        _artLists[kind] = list;
        if (_artTab == tab) BuildImageCells(kind, list);
    }

    private void BuildImageCells(ArtKind kind, List<SgdbImage> list)
    {
        ArtStrip.Children.Clear();
        _artCells.Clear();
        if (list.Count == 0)
        {
            ArtStatus.Text = L.T("No hay imágenes para este juego. Ve a «Juego» y elige el correcto.");
            ArtStatus.Visibility = Visibility.Visible;
            UpdateArtPreview();
            return;
        }
        ArtStatus.Visibility = Visibility.Collapsed;
        var (w, h) = ArtTileSize(kind);
        for (int i = 0; i < list.Count; i++)
        {
            var image = list[i];
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(image.Thumb);
            bmp.DecodePixelWidth = (int)(w * 1.4);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();

            var tile = new Border
            {
                Width = w,
                Height = h,
                Margin = new Thickness(8),
                CornerRadius = (CornerRadius)FindResource("TileRadius"),
                BorderThickness = new Thickness(3),
                BorderBrush = Brushes.Transparent,
                Background = kind == ArtKind.Logo ? ToggleOffBrush : KeyBrush,
                Cursor = Cursors.Hand,
                Child = new Border
                {
                    CornerRadius = (CornerRadius)FindResource("TileRadius"),
                    Margin = kind == ArtKind.Logo ? new Thickness(16) : new Thickness(0),
                    Background = new ImageBrush(bmp) { Stretch = kind == ArtKind.Logo ? Stretch.Uniform : Stretch.UniformToFill }
                }
            };
            int index = i;
            var url = image.Url;
            _artCells.Add((tile, bmp, () => _ = ApplyArtAsync(kind, url, bmp)));
            tile.MouseLeftButtonUp += (_, _) =>
            {
                _artIndex = index;
                UpdateArtFocus();
                _artCells[index].Apply();
            };
            ArtStrip.Children.Add(tile);
        }
        UpdateArtFocus();
    }

    private void BuildGameCells()
    {
        if (_artGame is not { } game) return;
        ArtStrip.Children.Clear();
        _artCells.Clear();
        if (_artSearching)
        {
            ArtStatus.Text = L.T("Buscando en SteamGridDB…");
            ArtStatus.Visibility = Visibility.Visible;
            UpdateArtPreview();
            return;
        }
        ArtStatus.Visibility = Visibility.Collapsed;
        var current = _profiles.Get(game.Id).SgdbGameId;
        AddGameCell("\uE8B9", L.T("Automático"), L.F("Lo elige {0}", AppName), current == null, () => SetArtGame(game, null));
        foreach (var r in _sgdbResults)
        {
            var result = r;
            AddGameCell("", result.Name, result.Year ?? "", result.Id == current, () => SetArtGame(game, result));
        }
        AddGameCell("\uE721", L.T("Buscar otro nombre"), L.T("Escribe el nombre del juego"), false, SearchArtPrompt);
        UpdateArtFocus();
    }

    private void AddGameCell(string icon, string name, string detail, bool chosen, Action apply)
    {
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(icon.Length > 0 ? 48 : 0, 0, chosen ? 40 : 0, 0) };
        text.Children.Add(new TextBlock { Text = name, FontSize = TypeScale.Body, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (detail.Length > 0)
            text.Children.Add(new TextBlock { Text = detail, FontSize = TypeScale.Caption, Opacity = 0.65, Margin = new Thickness(0, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
        var body = new Grid();
        if (icon.Length > 0)
            body.Children.Add(new TextBlock { Style = (Style)FindResource("Icon"), Text = icon, FontSize = 24, VerticalAlignment = VerticalAlignment.Center });
        body.Children.Add(text);
        if (chosen)
            body.Children.Add(new TextBlock
            {
                Style = (Style)FindResource("Icon"), Text = "\uE73E", FontSize = 22,
                Foreground = (Brush)FindResource("AccentBrush"),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
            });
        var tile = new Border
        {
            Width = 390,
            Height = 112,
            Margin = new Thickness(8),
            Padding = new Thickness(24, 16, 24, 16),
            CornerRadius = (CornerRadius)FindResource("TileRadius"),
            BorderThickness = new Thickness(3),
            BorderBrush = Brushes.Transparent,
            Background = new SolidColorBrush(Color.FromArgb(chosen ? (byte)0x33 : (byte)0x1F, 0xFF, 0xFF, 0xFF)),
            Cursor = Cursors.Hand,
            Child = body
        };
        int index = _artCells.Count;
        _artCells.Add((tile, null, apply));
        tile.MouseLeftButtonUp += (_, _) =>
        {
            _artIndex = index;
            UpdateArtFocus();
            apply();
        };
        ArtStrip.Children.Add(tile);
    }

    private void UpdateArtFocus()
    {
        var ring = (Brush)FindResource("RingBrush");
        for (int i = 0; i < _artCells.Count; i++)
            _artCells[i].Tile.BorderBrush = i == _artIndex ? ring : Brushes.Transparent;
        if (_artIndex < _artCells.Count) _artCells[_artIndex].Tile.BringIntoView();
        UpdateArtPreview();
    }

    private void UpdateArtPreview()
    {
        if (_artGame is not { } game) return;
        var cover = _artCurrent.GetValueOrDefault(ArtKind.Cover) ?? game.Cover;
        var hero = _artCurrent.GetValueOrDefault(ArtKind.Hero);
        var logo = _artCurrent.GetValueOrDefault(ArtKind.Logo);
        bool previewing = _artTab < ArtGameTab && _artIndex < _artCells.Count && _artCells[_artIndex].Thumb != null;
        if (previewing)
        {
            var thumb = _artCells[_artIndex].Thumb;
            switch (ArtTabKinds[_artTab])
            {
                case ArtKind.Cover: cover = thumb; break;
                case ArtKind.Hero: hero = thumb; break;
                default: logo = thumb; break;
            }
        }
        if (cover != null) ArtPrevCover.Background = new ImageBrush(cover) { Stretch = Stretch.UniformToFill };
        else ArtPrevCover.SetResourceReference(Border.BackgroundProperty, "CardFallbackBrush");
        if (hero != null)
        {
            ArtPrevHero.Background = new ImageBrush(hero) { Stretch = Stretch.UniformToFill };
            ArtBg.Background = new ImageBrush(hero) { Stretch = Stretch.UniformToFill };
        }
        else
        {
            ArtPrevHero.Background = ThemeService.Ink(0x14);
            ArtBg.Background = null;
        }
        ArtPrevLogo.Source = logo;
        ArtPrevLogo.Visibility = logo != null ? Visibility.Visible : Visibility.Collapsed;
        ArtPrevTitle.Text = game.Title;
        ArtPrevTitle.Visibility = logo != null ? Visibility.Collapsed : Visibility.Visible;
        ArtPrevCaption.Text = _artTab == ArtGameTab
            ? L.T("Elige el juego correcto si el arte no coincide.")
            : previewing ? L.T("Así quedaría. Pulsa A para aplicarlo.") : L.T("Vista previa con el arte actual.");
        var name = _profiles.Get(game.Id).SgdbGameName;
        ArtGameName.Text = L.F("Juego en SteamGridDB: {0}", name ?? L.T("Automático"));
    }

    private async Task LoadArtCurrentAsync(GameEntry game)
    {
        foreach (var kind in ArtTabKinds)
        {
            try { _artCurrent[kind] = await _art.GetAsync(game, kind, CancellationToken.None); }
            catch { _artCurrent[kind] = null; }
            if (!_artPickerOpen || _artGame != game) return;
            UpdateArtPreview();
        }
    }

    private async Task ApplyArtAsync(ArtKind kind, string url, ImageSource thumb)
    {
        if (_artGame is not { } game) return;
        ShowToast(L.T("Aplicando…"), persist: true);
        bool ok = await _art.SetCustomAsync(game, kind, url);
        if (!ok)
        {
            ShowError(L.T("No se pudo descargar la imagen"));
            return;
        }
        _artCurrent[kind] = thumb;
        SoundService.Play(UiSound.Apply);
        RefreshGameArt(game);
        if (_artPickerOpen) UpdateArtPreview();
        Notify("\uE73E", L.T("Arte actualizado"), ArtTabName(Array.IndexOf(ArtTabKinds, kind)));
    }

    private void ResetArtKind()
    {
        if (_artGame is not { } game || _artTab >= ArtGameTab) return;
        var kind = ArtTabKinds[_artTab];
        _art.ResetCustom(game, kind);
        RefreshGameArt(game);
        _artCurrent.Remove(kind);
        ShowToast(L.F("{0}: arte automático", ArtTabName(_artTab)));
        _ = LoadArtCurrentAsync(game);
    }

    private void SetArtGame(GameEntry game, SgdbGame? result)
    {
        _profiles.Update(game.Id, p => { p.SgdbGameId = result?.Id; p.SgdbGameName = result?.Name; });
        _art.Invalidate(game);
        RefreshGameArt(game);
        _artLists.Clear();
        _artCurrent.Clear();
        ShowToast(result == null ? L.T("SteamGridDB en automático") : L.F("Arte de «{0}»", result.Name));
        if (!_artPickerOpen) return;
        _ = LoadArtCurrentAsync(game);
        ShowArtTab(0);
    }

    private void SearchArtPrompt()
    {
        if (_artGame is not { } game) return;
        OpenKeyboard(KbMode.Text, L.T("Buscar en SteamGridDB"), game.Title, false, term =>
        {
            if (!string.IsNullOrWhiteSpace(term)) _ = SearchArtGameAsync(term.Trim());
        });
    }

    private async Task LoadSteamMatchAsync(GameEntry game)
    {
        try
        {
            if (await _art.Sgdb.GameBySteamAsync(game.SteamAppId!) is not { } match || _artGame != game || _sgdbResults.Count > 0) return;
            _sgdbResults = new() { match };
            if (_artTab == ArtGameTab && !_artSearching) BuildGameCells();
        }
        catch (Exception ex) { Diagnostics.Write($"SteamGridDB por Steam {game.SteamAppId}: {ex.Message}"); }
    }

    private async Task SearchArtGameAsync(string term)
    {
        _artSearching = true;
        if (_artTab == ArtGameTab) BuildGameCells();
        List<SgdbGame> results;
        string? error = null;
        try
        {
            results = await _art.Sgdb.SearchAsync(term);
            if (_artGame is { Source: GameSource.Steam, SteamAppId: { Length: > 0 } appId }
                && await _art.Sgdb.GameBySteamAsync(appId) is { } steamMatch)
            {
                results.RemoveAll(r => r.Id == steamMatch.Id);
                results.Insert(0, steamMatch);
            }
        }
        catch (Exception ex)
        {
            results = new();
            error = ex.Message;
            Diagnostics.Write($"SteamGridDB búsqueda «{term}»: {ex.Message}");
        }
        _artSearching = false;
        _sgdbResults = results;
        if (results.Count == 0) ShowToast(error != null ? L.F("SteamGridDB: {0}", error) : L.F("Sin resultados para «{0}»", term));
        if (!_artPickerOpen) return;
        if (_artTab == ArtGameTab) BuildGameCells();
        else ShowArtTab(ArtGameTab);
    }

    private void HandleArtInput(PadButton b)
    {
        int cols = ArtColumns, count = _artCells.Count;
        switch (b)
        {
            case PadButton.Left: if (_artIndex % cols > 0) _artIndex--; break;
            case PadButton.Right: if (_artIndex % cols < cols - 1 && _artIndex + 1 < count) _artIndex++; break;
            case PadButton.Up: if (_artIndex - cols >= 0) _artIndex -= cols; break;
            case PadButton.Down:
                if (_artIndex + cols < count) _artIndex += cols;
                else if (count > 0 && _artIndex / cols < (count - 1) / cols) _artIndex = count - 1;
                break;
            case PadButton.LB: ShowArtTab((_artTab + ArtGameTab) % (ArtGameTab + 1)); return;
            case PadButton.RB: ShowArtTab((_artTab + 1) % (ArtGameTab + 1)); return;
            case PadButton.A: if (_artIndex < count) _artCells[_artIndex].Apply(); return;
            case PadButton.X: ResetArtKind(); return;
            case PadButton.Y: SearchArtPrompt(); return;
            case PadButton.B:
            case PadButton.Back:
            case PadButton.Start: CloseArtPicker(); return;
        }
        UpdateArtFocus();
    }
}
