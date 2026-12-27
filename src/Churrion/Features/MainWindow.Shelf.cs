using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private const double ShelfTileW = 228, ShelfTileH = 186, ShelfGap = 20, ShelfBlock = 300, ShelfBottom = 96, ShelfTop = 200;
    private const double AppsGridH = 1080 - ShelfTop - ShelfBottom - 90;
    private static int AppsCols => Math.Max(1, (int)((1920 - 192 + ShelfGap) / (ShelfTileW + ShelfGap)));

    private sealed class ShelfItem
    {
        public required string Name { get; init; }
        public required string Detail { get; init; }
        public ImageSource? Icon { get; init; }
        public bool Dim { get; init; }
        public required Action Activate { get; init; }
        public object? Key { get; init; }
        public Action? Remove { get; init; }
        public string? OrderKey { get; init; }
    }

    private sealed class ShelfRow
    {
        public required string Title { get; init; }
        public required string Count { get; init; }
        public bool Apps { get; init; }
        public List<ShelfItem> Items { get; } = new();
        public List<Border> Tiles { get; } = new();
        public TranslateTransform Scroll { get; } = new();
        public FrameworkElement? Panel { get; set; }
        public int Index;
    }

    private bool _shelfOpen;
    private int _shelfRow;
    private readonly List<ShelfRow> _shelfRows = new();
    private List<AppEntry> _apps = new();
    private List<AppEntry> _detectedApps = new();
    private bool _appsDetecting;

    private async Task DetectAppsAsync()
    {
        if (_appsDetecting) return;
        _appsDetecting = true;
        try
        {
            var detected = await Task.Run(AppService.Detect);
            var known = _detectedApps.Where(a => a.Icon != null).GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.First().Icon);
            foreach (var a in detected)
                if (known.TryGetValue(a.Id, out var icon)) a.Icon = icon;
            foreach (var a in detected) await AppService.LoadIconAsync(a);
            _detectedApps = detected;
            ComposeApps();
        }
        catch (Exception ex) { Diagnostics.Write($"Apps: {ex.Message}"); }
        finally { _appsDetecting = false; }
    }

    private string _appsKey = "";

    private void ComposeApps(bool force = false)
    {
        var known = _apps.GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.First());
        var list = _detectedApps.Where(a => !_settings.HiddenApps.Contains(a.Id)).ToList();
        foreach (var c in _settings.CustomApps)
        {
            var id = "custom:" + c.Target;
            list.Add(known.TryGetValue(id, out var entry) ? entry : AppService.FromCustom(c));
        }
        _apps = list;
        var key = string.Join("|", list.Select(a => a.Id + (a.Icon == null ? "" : "*")));
        if (force || key != _appsKey)
        {
            _appsKey = key;
            if (_shelfOpen) BuildShelf(keepSelection: true);
            RefreshMenuIfOpen();
        }
        var missing = list.Where(a => a.Icon == null && a.Id.StartsWith("custom:", StringComparison.Ordinal)).ToList();
        if (missing.Count > 0) _ = LoadAppIconsAsync(missing);
    }

    private async Task LoadAppIconsAsync(List<AppEntry> apps)
    {
        try
        {
            foreach (var a in apps) await AppService.LoadIconAsync(a);
        }
        catch (Exception ex) { Diagnostics.Write($"Apps: {ex.Message}"); }
        if (apps.Any(a => a.Icon != null)) ComposeApps();
    }

    private bool _shelfApps;

    private bool StoresAvailable => _settings.ShelfStores && _stores.Count > 0;

    private bool AppsAvailable => _settings.ShelfApps;

    private double _storesShift, _storesTop;

    private void OpenStoresShelf()
    {
        if (_shelfOpen || !StoresAvailable) return;
        if (_topFocus != null) FocusTop(null);
        _shelfOpen = true;
        _shelfApps = false;
        _shelfRow = 0;
        BuildShelf(keepSelection: false);
        foreach (var st in _stores) st.PropertyChanged += ShelfStore_Changed;
        if (_homeShift == null) HomeBody.RenderTransform = _homeShift = new TranslateTransform();

        double rowBottom = RowsHost.Margin.Top + 415;
        _storesTop = rowBottom + 120;
        _storesShift = Math.Max(160, _storesTop + ShelfBlock - (1080 - ShelfBottom));
        double from = _storesTop - ShelfTop, to = _storesTop - _storesShift - ShelfTop;

        Shelf.Visibility = Visibility.Visible;
        Shelf.BeginAnimation(OpacityProperty, Anim(1, 260));
        ShelfSlide.BeginAnimation(TranslateTransform.XProperty, null);
        ShelfSlide.X = 0;
        ShelfSlide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from, to, Motion.T(320)) { EasingFunction = Motion.Out });
        _homeShift.BeginAnimation(TranslateTransform.YProperty, Anim(-_storesShift, 320));
        foreach (var e in new UIElement[] { InfoPanel, HintBar, RowHint })
            e.BeginAnimation(OpacityProperty, Anim(0, 160));
        ActiveRow.IsActive = false;
        ScrollShelf(animate: false);
        UpdateNavTabs();
        Diagnostics.Write("Tiendas abiertas");
    }

    private void OpenAppsPage(bool fromRight = true)
    {
        if (_shelfOpen && _shelfApps) return;
        if (_shelfOpen) CloseAppsPage(showHome: false, animate: false);
        if (!AppsAvailable) return;
        if (_menuOpen) CloseMenu();
        if (_popupOpen) ClosePopup();
        if (_topFocus != null) FocusTop(null);
        if (_gridOpen) CloseStoreGrid();
        _shelfOpen = true;
        _shelfApps = true;
        _shelfRow = 0;

        BuildShelf(keepSelection: false);
        foreach (var st in _stores) st.PropertyChanged += ShelfStore_Changed;

        ShowHomeBody(false);
        PaintShelfBackdrop();
        ShelfBackdrop.Visibility = Visibility.Visible;
        ShelfBackdrop.BeginAnimation(OpacityProperty, Anim(1, 260));
        Shelf.Visibility = Visibility.Visible;
        Shelf.BeginAnimation(OpacityProperty, Anim(1, 220));
        double enter = Customization.ReducedMotion ? 0 : fromRight ? 80 : -80;
        ShelfSlide.BeginAnimation(TranslateTransform.YProperty, null);
        ShelfSlide.Y = 0;
        ShelfSlide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(enter, 0, Motion.Normal) { EasingFunction = Motion.Out });
        ScrollShelf(animate: false);
        UpdateNavTabs();
        SoundService.Play(UiSound.Tab);
        Diagnostics.Write("Apps abierta");
    }

    private void CloseAppsPage(bool showHome = true, bool animate = true)
    {
        if (!_shelfOpen) return;
        _shelfOpen = false;
        foreach (var st in _stores) st.PropertyChanged -= ShelfStore_Changed;
        int ms = animate ? 180 : 1;
        var fade = Anim(0, ms);
        fade.Completed += (_, _) => { if (!_shelfOpen) Shelf.Visibility = Visibility.Collapsed; };
        Shelf.BeginAnimation(OpacityProperty, fade);
        if (!_shelfApps)
        {
            int back = animate ? 280 : 1;
            ShelfSlide.BeginAnimation(TranslateTransform.YProperty, Anim(_storesTop - ShelfTop, back));
            _homeShift?.BeginAnimation(TranslateTransform.YProperty, Anim(0, back));
            foreach (var e in new UIElement[] { InfoPanel, HintBar, RowHint })
                e.BeginAnimation(OpacityProperty, Anim(1, Math.Max(back, 200)));
            if (showHome) ActivateRow(_rowIndex, animate: false);
            else ShowHomeBody(false);
            UpdateNavTabs();
            UpdateMainHints();
            return;
        }
        if (showHome)
        {
            var hideBg = Anim(0, Math.Max(ms, 220));
            hideBg.Completed += (_, _) => { if (!_shelfOpen) ShelfBackdrop.Visibility = Visibility.Collapsed; };
            ShelfBackdrop.BeginAnimation(OpacityProperty, hideBg);
            ShowHomeBody(true);
            ActivateRow(_rowIndex, animate: false);
        }
        else
        {
            ShelfBackdrop.BeginAnimation(OpacityProperty, null);
            ShelfBackdrop.Opacity = 0;
            ShelfBackdrop.Visibility = Visibility.Collapsed;
        }
        UpdateNavTabs();
        UpdateMainHints();
    }

    private void ScrollShelf(bool animate)
    {
        int fit = Math.Max(1, (int)((1080 - ShelfBottom - ShelfTop) / ShelfBlock));
        int extra = Math.Max(0, _shelfRow - (fit - 1));
        ShelfScrollY.BeginAnimation(TranslateTransform.YProperty, Anim(-extra * ShelfBlock, animate ? 320 : 1));
        for (int r = 0; r < _shelfRows.Count; r++)
            FocusShelf(_shelfRows[r], r == _shelfRow && _topFocus == null ? _shelfRows[r].Index : -1, animate);
    }

    private void ShelfStore_Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(StoreEntry.State) || !_shelfOpen) return;
        Dispatcher.BeginInvoke(() => { if (_shelfOpen) BuildShelf(keepSelection: true); });
    }

    private void BuildShelf(bool keepSelection)
    {
        var keep = keepSelection ? _shelfRows.Select(r => r.Index < r.Items.Count ? r.Items[r.Index].Key : null).ToList() : new();
        _shelfRows.Clear();
        ShelfRows.Children.Clear();

        if (!_shelfApps && StoresAvailable)
        {
            var stores = Ordered(_stores.Where(s => s.State is StoreState.Installed or StoreState.Installing)
                .Concat(_stores.Where(s => s.State is not (StoreState.Installed or StoreState.Installing))), s => s.Name, _settings.ShelfStoreOrder);
            var storeRow = new ShelfRow { Title = L.T("Tiendas"), Count = L.F("{0} instaladas", stores.Count(s => s.State == StoreState.Installed)) };
            foreach (var st in stores)
            {
                var store = st;
                storeRow.Items.Add(new ShelfItem
                {
                    Name = store.Name, Detail = StoreDetail(store), Icon = store.Icon, Key = store, OrderKey = store.Name,
                    Dim = store.State is not (StoreState.Installed or StoreState.Installing),
                    Activate = () => ActivateStore(store)
                });
            }
            _shelfRows.Add(storeRow);
        }

        if (_shelfApps && AppsAvailable)
        {
            var appRow = new ShelfRow { Title = L.T("Aplicaciones"), Count = L.F("{0} aplicaciones", _apps.Count), Apps = true };
            foreach (var a in Ordered(_apps, x => x.Id, _settings.ShelfAppOrder))
            {
                var app = a;
                appRow.Items.Add(new ShelfItem
                {
                    Name = app.Name, Detail = L.T("Abrir"), Icon = app.Icon, Key = app.Id, OrderKey = app.Id,
                    Activate = () =>
                    {
                        if (AppService.Launch(app)) ShowToast(L.F("Abriendo {0}…", app.Name));
                        else ShowError(L.F("No se pudo abrir {0}", app.Name));
                    },
                    Remove = () => AskRemoveApp(app)
                });
            }
            appRow.Items.Add(new ShelfItem
            {
                Name = L.T("Añadir app"), Detail = L.T("Del menú Inicio"), Key = "add",
                Activate = () => { _pickQuery = ""; OpenMenu(MenuPage.Apps); BuildMenu(MenuPage.PickApp); }
            });
            _shelfRows.Add(appRow);
        }

        for (int r = 0; r < _shelfRows.Count; r++)
        {
            var row = _shelfRows[r];
            if (r < keep.Count && keep[r] != null) row.Index = Math.Max(0, row.Items.FindIndex(i => Equals(i.Key, keep[r])));
            ShelfRows.Children.Add(ShelfRowView(row));
        }
        _shelfRow = Math.Clamp(_shelfRow, 0, _shelfRows.Count - 1);

        for (int r = 0; r < _shelfRows.Count; r++)
            FocusShelf(_shelfRows[r], r == _shelfRow ? _shelfRows[r].Index : -1, animate: false);
    }

    private FrameworkElement ShelfRowView(ShelfRow row)
    {
        var panel = new StackPanel { Height = ShelfBlock };
        var header = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
        header.Children.Add(new TextBlock { Text = row.Title, FontSize = (double)FindResource("FontSubtitle"), FontWeight = FontWeights.SemiBold });
        header.Children.Add(new TextBlock
        {
            Text = row.Count, FontSize = (double)FindResource("FontBody"), Opacity = 0.55,
            Margin = new Thickness(14, 0, 0, 3), VerticalAlignment = VerticalAlignment.Bottom
        });
        panel.Children.Add(header);
        var rule = new Rectangle { Height = 1, Margin = new Thickness(0, 0, 0, 28) };
        rule.SetResourceReference(Shape.FillProperty, "Ink1A");
        panel.Children.Add(rule);

        if (row.Apps)
        {
            panel.Height = double.NaN;
            var grid = new WrapPanel { Width = AppsCols * (ShelfTileW + ShelfGap), RenderTransform = row.Scroll, Margin = new Thickness(0, 10, 0, 0) };
            row.Panel = grid;
            for (int i = 0; i < row.Items.Count; i++)
            {
                var tile = ShelfTile(row, i);
                tile.Margin = new Thickness(0, 0, ShelfGap, ShelfGap);
                row.Tiles.Add(tile);
                grid.Children.Add(tile);
            }
            var clip = new Canvas { Height = AppsGridH, ClipToBounds = true, Margin = new Thickness(-10, -10, -10, 0) };
            var inner = new Canvas { Margin = new Thickness(10, 0, 0, 0) };
            inner.Children.Add(grid);
            clip.Children.Add(inner);
            panel.Children.Add(clip);
            return panel;
        }

        var items = new StackPanel { Orientation = Orientation.Horizontal, RenderTransform = row.Scroll };
        row.Panel = items;
        for (int i = 0; i < row.Items.Count; i++)
        {
            var tile = ShelfTile(row, i);
            row.Tiles.Add(tile);
            items.Children.Add(tile);
        }
        var host = new Canvas { Height = ShelfTileH + 10 };
        host.Children.Add(items);
        panel.Children.Add(host);
        return panel;
    }

    private Border ShelfTile(ShelfRow row, int index)
    {
        var item = row.Items[index];
        var circle = new Grid { Width = 76, Height = 76, HorizontalAlignment = HorizontalAlignment.Center };
        var dot = new Ellipse { Fill = new SolidColorBrush(Color.FromArgb((byte)(item.Dim ? 0x10 : 0x1F), 0xFF, 0xFF, 0xFF)) };
        circle.Children.Add(dot);
        if (item.Icon is { } icon)
        {
            dot.Visibility = Visibility.Collapsed;
            var img = new Image
            {
                Source = icon, Width = 64, Height = 64, Stretch = Stretch.Uniform, Opacity = item.Dim ? 0.5 : 1,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            circle.Children.Add(img);
        }
        else if (Equals(item.Key, "add"))
            circle.Children.Add(new TextBlock
            {
                Text = "\uE710", FontFamily = (FontFamily)FindResource("IconFont"), FontSize = 30,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            });
        else
        {
            var letters = Monogram(item.Name);
            circle.Children.Add(new TextBlock
            {
                Text = letters, FontSize = letters.Length > 1 ? 24 : 30, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Opacity = item.Dim ? 0.45 : 0.92
            });
        }

        var name = new TextBlock
        {
            Text = item.Name, FontSize = 19, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(12, 16, 12, 0), Opacity = item.Dim ? 0.55 : 1
        };
        var detail = new TextBlock { Text = item.Detail, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
        if (item.Dim) detail.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");
        else detail.Opacity = 0.55;

        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        body.Children.Add(circle);
        body.Children.Add(name);
        body.Children.Add(detail);

        var ring = new Border
        {
            CornerRadius = new CornerRadius(24), BorderThickness = new Thickness(4), Margin = new Thickness(-6), Opacity = 0,
            IsHitTestVisible = false
        };
        ring.SetResourceReference(Border.BorderBrushProperty, "AccentBrush");

        var grid = new Grid();
        grid.Children.Add(body);
        grid.Children.Add(ring);

        var tile = new Border
        {
            Width = ShelfTileW, Height = ShelfTileH, CornerRadius = new CornerRadius(20), BorderThickness = new Thickness(1.5),
            Background = new SolidColorBrush(Color.FromArgb(0x8C, 0x0E, 0x0C, 0x0B)),
            Margin = new Thickness(0, 0, ShelfGap, 0), Child = grid, Cursor = Cursors.Hand,
            RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = new ScaleTransform(1, 1),
            Tag = (dot, ring, item.Icon != null)
        };
        tile.SetResourceReference(Border.BorderBrushProperty, "Ink1A");
        tile.PreviewTouchDown += (_, e) => { PressShelfTile(tile, true); ShelfTouchDown(row, index, e); };
        tile.PreviewMouseLeftButtonDown += (_, _) => PressShelfTile(tile, true);
        tile.MouseLeave += (_, _) => { if (!_shelfDragging) PressShelfTile(tile, false); };
        tile.LostTouchCapture += (_, _) => { if (!_shelfDragging) PressShelfTile(tile, false); };
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            PressShelfTile(tile, false);
            if (DateTime.UtcNow < _shelfDragQuiet || _shelfDragging) return;
            _shelfRow = _shelfRows.IndexOf(row);
            row.Index = index;
            ScrollShelf(animate: true);
            SoundService.Play(UiSound.Select);
            FlashShelfTile(tile);
            item.Activate();
        };
        return tile;
    }

    private void PressShelfTile(Border tile, bool down)
    {
        if (tile.RenderTransform is not ScaleTransform scale) return;
        bool focused = tile.Tag is (Ellipse, Border ring, bool) && ring.Opacity > 0.5;
        double s = down ? 0.94 : focused ? 1.04 : 1;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(s, down ? 70 : 160));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(s, down ? 70 : 160));
        tile.Background = new SolidColorBrush(down ? Color.FromArgb(0xB4, 0x2A, 0x24, 0x20) : Color.FromArgb(0x8C, 0x0E, 0x0C, 0x0B));
    }

    private void FlashShelfTile(Border tile)
    {
        if (tile.Child is not Grid grid) return;
        var flash = new Border { CornerRadius = new CornerRadius(20), IsHitTestVisible = false, Opacity = 0.35 };
        flash.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        grid.Children.Add(flash);
        var fade = new DoubleAnimation(0.35, 0, Motion.T(320));
        fade.Completed += (_, _) => grid.Children.Remove(flash);
        flash.BeginAnimation(OpacityProperty, fade);
    }

    private static string Monogram(string name)
    {
        var first = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "?";
        if (first.Length <= 3 && first.All(char.IsUpper)) return first;
        return char.ToUpperInvariant(first[0]).ToString();
    }

    private void FocusShelf(ShelfRow row, int focus, bool animate)
    {
        if (row.Tiles.Count == 0) return;
        if (focus >= 0) focus = row.Index = Math.Clamp(focus, 0, row.Tiles.Count - 1);
        for (int i = 0; i < row.Tiles.Count; i++)
        {
            bool on = i == focus;
            var tile = row.Tiles[i];
            var (dot, ring, hasIcon) = ((Ellipse, Border, bool))tile.Tag;
            ring.BeginAnimation(OpacityProperty, Anim(on ? 1 : 0, animate ? 160 : 1));
            if (!hasIcon)
            {
                if (on) dot.SetResourceReference(Shape.FillProperty, "AccentBrush");
                else dot.Fill = new SolidColorBrush(Color.FromArgb((byte)(row.Items[i].Dim ? 0x10 : 0x1F), 0xFF, 0xFF, 0xFF));
            }
            var scale = (ScaleTransform)tile.RenderTransform;
            double s = on ? 1.04 : 1;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(s, animate ? 180 : 1));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(s, animate ? 180 : 1));
        }

        if (row.Apps)
        {
            double rowH = ShelfTileH + ShelfGap;
            int cols = AppsCols, rows = (row.Tiles.Count + cols - 1) / cols;
            int fit = Math.Max(1, (int)((AppsGridH - 10) / rowH));
            int at = Math.Max(0, row.Index) / cols;
            double top = Math.Clamp(at - (fit - 1), 0, Math.Max(0, rows - fit)) * rowH;
            row.Scroll.BeginAnimation(TranslateTransform.YProperty, Anim(-top, animate ? 260 : 1));
            return;
        }

        double visible = 1920 - 192;
        double step = ShelfTileW + ShelfGap;
        double total = row.Tiles.Count * step - ShelfGap;
        double offset = total <= visible ? 0 : Math.Clamp(row.Index * step - (visible - ShelfTileW) / 2, 0, total - visible);
        row.Scroll.BeginAnimation(TranslateTransform.XProperty, Anim(-offset, animate ? 260 : 1));
    }

    private void HandleShelfInput(PadButton b)
    {
        var row = _shelfRows[_shelfRow];
        if (row.Apps && HandleAppsGridInput(row, b)) return;
        switch (b)
        {
            case PadButton.Left: FocusShelf(row, Math.Max(0, row.Index - 1), animate: true); break;
            case PadButton.Right: FocusShelf(row, Math.Min(row.Items.Count - 1, row.Index + 1), animate: true); break;
            case PadButton.A:
                if (row.Index < row.Items.Count) row.Items[row.Index].Activate();
                break;
            case PadButton.Down:
                if (_shelfRow < _shelfRows.Count - 1) { _shelfRow++; ScrollShelf(animate: true); }
                break;
            case PadButton.Up:
                if (_shelfRow > 0) { _shelfRow--; ScrollShelf(animate: true); }
                else if (_shelfApps) { FocusTop(Array.IndexOf(_topIcons, NavApps)); ScrollShelf(animate: true); }
                else CloseAppsPage();
                break;
            case PadButton.LT: MoveShelfItem(row, -1); break;
            case PadButton.RT: MoveShelfItem(row, +1); break;
            case PadButton.LB:
                if (_shelfApps) { CloseAppsPage(showHome: false, animate: false); OpenStoreGrid(); }
                break;
            case PadButton.RB:
                CloseAppsPage(showHome: false, animate: false);
                if (_shelfApps) OpenSearch();
                else OpenStoreGrid();
                break;
            case PadButton.X:
                if (row.Index < row.Items.Count) row.Items[row.Index].Remove?.Invoke();
                break;
            case PadButton.B: CloseAppsPage(); break;
            case PadButton.Back: OpenMenu(); break;
            case PadButton.Start: OpenQuickMenu(); break;
            case PadButton.Y: CloseAppsPage(showHome: false, animate: false); OpenSearch(); break;
        }
    }

    private System.Windows.Threading.DispatcherTimer? _appHold;
    private DateTime _appHoldStart;
    private bool _appMoving;

    private bool HandleAppsGridInput(ShelfRow row, PadButton b)
    {
        int cols = AppsCols, count = row.Items.Count, i = row.Index;
        if (_appHold != null)
        {
            if (!_appMoving) return b == PadButton.A;
            int to = b switch
            {
                PadButton.Left => i - 1,
                PadButton.Right => i + 1,
                PadButton.Up => i - cols,
                PadButton.Down => i + cols,
                _ => -1
            };
            if (to >= 0) MoveShelfItemTo(row, Math.Clamp(to, 0, count - 1));
            return true;
        }
        switch (b)
        {
            case PadButton.Left: FocusShelf(row, Math.Max(0, i - 1), animate: true); return true;
            case PadButton.Right: FocusShelf(row, Math.Min(count - 1, i + 1), animate: true); return true;
            case PadButton.Up:
                if (i - cols >= 0) FocusShelf(row, i - cols, animate: true);
                else { FocusTop(Array.IndexOf(_topIcons, NavApps)); ScrollShelf(animate: true); }
                return true;
            case PadButton.Down:
                if (i + cols < count) FocusShelf(row, i + cols, animate: true);
                else if (i / cols < (count - 1) / cols) FocusShelf(row, count - 1, animate: true);
                return true;
            case PadButton.A:
                if (i >= count) return true;
                if (row.Items[i].OrderKey == null) { row.Items[i].Activate(); return true; }
                StartAppHold(row);
                return true;
        }
        return false;
    }

    private bool AHeld() => _pad.IsHeld(PadButton.A) || Keyboard.IsKeyDown(Key.Enter) || Keyboard.IsKeyDown(Key.Space);

    private void StartAppHold(ShelfRow row)
    {
        _appMoving = false;
        _appHoldStart = DateTime.UtcNow;
        _appHold = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        _appHold.Tick += (_, _) =>
        {
            bool held = AHeld();
            if (!_shelfOpen || _menuOpen || _popupOpen) held = false;
            if (!_appMoving)
            {
                if (!held)
                {
                    EndAppHold();
                    var current = _shelfRows.ElementAtOrDefault(_shelfRow);
                    if (_shelfOpen && current != null && current.Index < current.Items.Count) current.Items[current.Index].Activate();
                }
                else if ((DateTime.UtcNow - _appHoldStart).TotalMilliseconds >= 420)
                {
                    _appMoving = true;
                    LiftShelfTile(true);
                    Rumble(0.2, 40);
                    SoundService.Play(UiSound.Open);
                }
                return;
            }
            if (!held)
            {
                EndAppHold();
                if (_shelfOpen) LiftShelfTile(false);
            }
        };
        _appHold.Start();
    }

    private void EndAppHold()
    {
        _appHold?.Stop();
        _appHold = null;
        _appMoving = false;
    }

    private void MoveShelfItemTo(ShelfRow row, int to)
    {
        int from = row.Index;
        if (from >= row.Items.Count || row.Items[from].OrderKey == null) return;
        var keys = row.Items.Where(x => x.OrderKey != null).Select(x => x.OrderKey!).ToList();
        to = Math.Clamp(to, 0, keys.Count - 1);
        if (to == from) return;
        var key = keys[from];
        keys.RemoveAt(from);
        keys.Insert(to, key);
        if (row.Apps) _settings.ShelfAppOrder = keys;
        else _settings.ShelfStoreOrder = keys;
        SettingsService.Save(_settings);
        var moved = row.Items[from].Key;
        BuildShelf(keepSelection: true);
        var rebuilt = _shelfRows[_shelfRow];
        rebuilt.Index = Math.Max(0, rebuilt.Items.FindIndex(x => Equals(x.Key, moved)));
        for (int r = 0; r < _shelfRows.Count; r++)
            FocusShelf(_shelfRows[r], r == _shelfRow ? _shelfRows[r].Index : -1, animate: false);
        if (_appMoving) LiftShelfTile(true);
        SoundService.Play(UiSound.Move);
    }

    private void MoveAppToEnd(string id)
    {
        var keys = Ordered(_apps, x => x.Id, _settings.ShelfAppOrder).Select(x => x.Id).Where(k => k != id).ToList();
        keys.Add(id);
        _settings.ShelfAppOrder = keys;
    }

    private void AskRemoveApp(AppEntry app) =>
        AskConfirm("remove-app", "\uE74D", L.F("¿Quitar {0} de Aplicaciones?", app.Name),
            L.T("Solo se quita de Churrion; la app sigue instalada. Puedes volver a añadirla con «Añadir app»."),
            L.T("Quitar"), () => RemoveApp(app), allowSkip: true);

    private void RemoveApp(AppEntry app)
    {
        if (app.Id.StartsWith("custom:", StringComparison.Ordinal))
            _settings.CustomApps.RemoveAll(c => "custom:" + c.Target == app.Id);
        else if (!_settings.HiddenApps.Contains(app.Id))
            _settings.HiddenApps.Add(app.Id);
        SettingsService.Save(_settings);
        ComposeApps(force: true);
        ShowToast(L.F("{0} quitada de Aplicaciones", app.Name));
    }

    private async Task AddAppAsync(InstalledApp picked)
    {
        if (_settings.CustomApps.Any(c => c.Target == picked.Target)) { ShowToast(L.F("{0} ya está en Aplicaciones", picked.Name)); return; }
        var custom = new CustomApp { Name = picked.Name, Target = picked.Target };
        _settings.CustomApps.Add(custom);
        SettingsService.Save(_settings);
        var entry = AppService.FromCustom(custom);
        entry.Icon = picked.Icon;
        await AppService.LoadIconAsync(entry);
        _apps.Add(entry);
        MoveAppToEnd(entry.Id);
        SettingsService.Save(_settings);
        ComposeApps(force: true);
        ShowToast(L.F("{0} añadida a Aplicaciones", picked.Name));
        BuildMenu(MenuPage.Apps, label: picked.Name);
    }

    private void RestoreApp(AppEntry app)
    {
        _settings.HiddenApps.Remove(app.Id);
        ComposeApps(force: true);
        MoveAppToEnd(app.Id);
        SettingsService.Save(_settings);
        ComposeApps(force: true);
        ShowToast(L.F("{0} añadida a Aplicaciones", app.Name));
        BuildMenu(MenuPage.Apps, label: app.Name);
    }

    private List<InstalledApp>? _installedApps;
    private bool _installedLoading;

    private async Task LoadInstalledAppsAsync()
    {
        if (_installedLoading) return;
        _installedLoading = true;
        RefreshMenuIfOpen();
        try
        {
            var skip = new HashSet<string>(_settings.CustomApps.Select(c => c.Target), StringComparer.OrdinalIgnoreCase);
            _installedApps = await AppService.ListInstalledAsync(skip);
        }
        catch (Exception ex)
        {
            Diagnostics.Write($"Apps instaladas: {ex.Message}");
            _installedApps = new();
        }
        finally
        {
            _installedLoading = false;
            RefreshMenuIfOpen();
        }
    }

    private void BuildAppsPage(List<MenuEntry> items)
    {
        items.Add(new("\uE710", L.T("Añadir app"), L.T("Del menú Inicio"), () => { _pickQuery = ""; BuildMenu(MenuPage.PickApp); }) { IsLink = true });
        if (_apps.Count > 0)
        {
            items.Add(MenuEntry.Header(L.T("En Inicio")));
            foreach (var a in _apps)
            {
                var app = a;
                items.Add(new(app.Icon == null ? "\uE71D" : "", app.Name, L.T("Quitar"), () => AskRemoveApp(app)) { Image = app.Icon });
            }
        }
    }

    private string _pickQuery = "";

    private void BuildPickAppPage(List<MenuEntry> items)
    {
        items.Add(new("\uE721", L.T("Buscar"), _pickQuery.Length > 0 ? $"«{_pickQuery}»" : L.T("Escribe el nombre de la app"), () =>
            OpenKeyboard(KbMode.Text, L.T("Buscar app"), _pickQuery, false, v =>
            {
                _pickQuery = v?.Trim() ?? "";
                BuildMenu(MenuPage.PickApp);
            })));
        if (_pickQuery.Length > 0)
            items.Add(new("\uE711", L.T("Quitar búsqueda"), "", () =>
            {
                _pickQuery = "";
                BuildMenu(MenuPage.PickApp, label: L.T("Buscar"));
            }));
        items.Add(new("\uE72C", L.T("Recargar lista"), _installedLoading ? L.T("Buscando…") : "", () =>
        {
            if (_installedLoading) return;
            _installedApps = null;
            _ = LoadInstalledAppsAsync();
        }) { Busy = _installedLoading });

        if (_installedApps == null || _installedLoading)
        {
            if (_installedApps == null && !_installedLoading) _ = LoadInstalledAppsAsync();
            return;
        }
        bool Match(string name) => _pickQuery.Length == 0 || name.Contains(_pickQuery, StringComparison.CurrentCultureIgnoreCase);
        var hidden = _detectedApps.Where(a => _settings.HiddenApps.Contains(a.Id)).ToList();
        var taken = new HashSet<string>(_settings.CustomApps.Select(c => c.Target), StringComparer.OrdinalIgnoreCase);
        var list = _installedApps.Where(a => !taken.Contains(a.Target)).ToList();
        if (list.Count == 0 && hidden.Count == 0) { items.Add(new("\uE946", L.T("No hay más apps para añadir"), "", () => { })); return; }
        hidden = hidden.Where(a => Match(a.Name)).ToList();
        list = list.Where(a => Match(a.Name)).ToList();
        if (list.Count == 0 && hidden.Count == 0) { items.Add(new("\uE946", L.F("Ninguna app coincide con «{0}»", _pickQuery), "", () => { })); return; }
        items.Add(MenuEntry.Header(L.F("{0} aplicaciones", list.Count + hidden.Count)));
        foreach (var a in hidden)
        {
            var app = a;
            items.Add(new(app.Icon == null ? "\uE71D" : "", app.Name, "", () => RestoreApp(app)) { Image = app.Icon });
        }
        foreach (var a in list)
        {
            var app = a;
            items.Add(new(app.Icon == null ? "\uE71D" : "", app.Name, "", () => _ = AddAppAsync(app)) { Image = app.Icon });
        }
    }

    private static List<T> Ordered<T>(IEnumerable<T> items, Func<T, string> key, List<string> order)
    {
        var list = items.ToList();
        return list.Select((x, i) => (x, i))
            .OrderBy(t => order.IndexOf(key(t.x)) is var p && p >= 0 ? p : order.Count + t.i)
            .Select(t => t.x).ToList();
    }

    private void MoveShelfItem(ShelfRow row, int dir)
    {
        int from = row.Index, to = from + dir;
        if (from >= row.Items.Count || row.Items[from].OrderKey == null) return;
        if (to < 0 || to >= row.Items.Count || row.Items[to].OrderKey == null) return;
        var keys = row.Items.Where(i => i.OrderKey != null).Select(i => i.OrderKey!).ToList();
        (keys[from], keys[to]) = (keys[to], keys[from]);
        if (row.Apps) _settings.ShelfAppOrder = keys;
        else _settings.ShelfStoreOrder = keys;
        SettingsService.Save(_settings);
        var moved = row.Items[from].Key;
        BuildShelf(keepSelection: true);
        var rebuilt = _shelfRows[_shelfRow];
        rebuilt.Index = Math.Max(0, rebuilt.Items.FindIndex(i => Equals(i.Key, moved)));
        for (int r = 0; r < _shelfRows.Count; r++)
            FocusShelf(_shelfRows[r], r == _shelfRow ? _shelfRows[r].Index : -1, animate: false);
        SoundService.Play(UiSound.Move);
    }

    private TouchDevice? _shelfTouch;
    private Point _shelfTouchStart;
    private bool _shelfDragging;
    private DateTime _shelfDragQuiet;
    private System.Windows.Threading.DispatcherTimer? _shelfHold;

    private void ShelfTouchDown(ShelfRow row, int index, TouchEventArgs e)
    {
        if (row.Items[index].OrderKey == null || _shelfTouch != null) return;
        _shelfTouch = e.TouchDevice;
        _shelfTouchStart = e.GetTouchPoint(this).Position;
        _shelfDragging = false;
        _shelfHold?.Stop();
        _shelfHold = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _shelfHold.Tick += (_, _) =>
        {
            _shelfHold?.Stop();
            if (_shelfTouch == null || !_shelfOpen) return;
            _shelfRow = _shelfRows.IndexOf(row);
            if (_shelfRow < 0) { _shelfTouch = null; return; }
            row.Index = index;
            ScrollShelf(animate: true);
            _shelfDragging = true;
            _shelfTouch.Capture(this);
            LiftShelfTile(true);
            Rumble(0.2, 40);
        };
        _shelfHold.Start();
    }

    private void LiftShelfTile(bool on)
    {
        var row = _shelfRows[_shelfRow];
        if (row.Index >= row.Tiles.Count) return;
        var tile = row.Tiles[row.Index];
        var scale = (ScaleTransform)tile.RenderTransform;
        double s = on ? 1.1 : 1.04;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(s, 140));
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(s, 140));
        tile.Opacity = on ? 0.9 : 1;
        Panel.SetZIndex(tile, on ? 10 : 0);
    }

    private bool ShelfTouchMove(TouchEventArgs e)
    {
        if (_shelfTouch == null || e.TouchDevice != _shelfTouch) return false;
        var p = e.GetTouchPoint(this).Position;
        if (!_shelfDragging)
        {
            if ((p - _shelfTouchStart).Length > 20 * TouchScale) { _shelfHold?.Stop(); _shelfTouch = null; }
            return false;
        }
        var row = _shelfRows[_shelfRow];
        if (row.Panel == null) return true;
        var at = e.GetTouchPoint(row.Panel).Position;
        if (row.Apps)
        {
            int col = Math.Clamp((int)Math.Floor(at.X / (ShelfTileW + ShelfGap)), 0, AppsCols - 1);
            int line = Math.Max(0, (int)Math.Floor(at.Y / (ShelfTileH + ShelfGap)));
            int to = Math.Clamp(line * AppsCols + col, 0, row.Items.Count - 1);
            if (to != row.Index && row.Items[to].OrderKey != null)
            {
                MoveShelfItemTo(row, to);
                LiftShelfTile(true);
            }
            e.Handled = true;
            return true;
        }
        double x = at.X;
        int target = Math.Clamp((int)Math.Floor(x / (ShelfTileW + ShelfGap)), 0, row.Items.Count - 1);
        while (target != row.Index && row.Items[target].OrderKey != null)
        {
            int before = row.Index;
            MoveShelfItem(row, target > row.Index ? 1 : -1);
            row = _shelfRows[_shelfRow];
            if (row.Index == before) break;
            LiftShelfTile(true);
        }
        e.Handled = true;
        return true;
    }

    private bool ShelfTouchUp(TouchEventArgs e)
    {
        if (_shelfTouch == null || e.TouchDevice != _shelfTouch) return false;
        _shelfHold?.Stop();
        _shelfTouch = null;
        if (!_shelfDragging) return false;
        _shelfDragging = false;
        e.TouchDevice.Capture(null);
        LiftShelfTile(false);
        _shelfDragQuiet = DateTime.UtcNow.AddMilliseconds(400);
        e.Handled = true;
        return true;
    }

    private void PaintShelfBackdrop()
    {
        var t = ThemeService.Current;
        var accent = TryFindResource("AccentColor") is Color c ? c : t.Accent;
        Color Mix(Color a, Color b, double k) => Color.FromRgb(
            (byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
        var deep = Mix(t.BgDeep, Colors.Black, 0.35);

        ShelfBgBase.Fill = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(0.35, 1),
            GradientStops =
            {
                new GradientStop(Mix(t.BgMid, deep, 0.25), 0),
                new GradientStop(Mix(t.BgDeep, deep, 0.5), 0.55),
                new GradientStop(deep, 1)
            }
        };
        ShelfBgGlow.Fill = new RadialGradientBrush
        {
            Center = new Point(0.12, 0.02), GradientOrigin = new Point(0.12, 0.02), RadiusX = 0.75, RadiusY = 0.95,
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x55, accent.R, accent.G, accent.B), 0),
                new GradientStop(Color.FromArgb(0x18, accent.R, accent.G, accent.B), 0.45),
                new GradientStop(Color.FromArgb(0x00, accent.R, accent.G, accent.B), 1)
            }
        };
        ShelfBgSheen.Fill = new RadialGradientBrush
        {
            Center = new Point(0.95, 1.05), GradientOrigin = new Point(0.95, 1.05), RadiusX = 0.6, RadiusY = 0.7,
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x30, t.AccentAlt.R, t.AccentAlt.G, t.AccentAlt.B), 0),
                new GradientStop(Color.FromArgb(0x00, t.AccentAlt.R, t.AccentAlt.G, t.AccentAlt.B), 1)
            }
        };
    }

    private void HandleAppsTopInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.Left: MoveTop(-1); break;
            case PadButton.Right: MoveTop(+1); break;
            case PadButton.A: if (_topFocus is int i) ActivateTop(i); break;
            case PadButton.Down:
            case PadButton.B:
                FocusTop(null);
                ScrollShelf(animate: true);
                break;
            case PadButton.LB: FocusTop(null); CloseAppsPage(showHome: false, animate: false); OpenStoreGrid(); break;
            case PadButton.RB: FocusTop(null); CloseAppsPage(showHome: false, animate: false); OpenSearch(); break;
            case PadButton.Start: FocusTop(null); OpenQuickMenu(); break;
            case PadButton.Back: OpenMenu(); break;
        }
    }
}
