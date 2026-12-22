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
    private const double ShelfTileW = 228, ShelfTileH = 186, ShelfGap = 20, ShelfBlock = 300, ShelfBottom = 96;

    private sealed class ShelfItem
    {
        public required string Name { get; init; }
        public required string Detail { get; init; }
        public ImageSource? Icon { get; init; }
        public bool Dim { get; init; }
        public required Action Activate { get; init; }
        public object? Key { get; init; }
    }

    private sealed class ShelfRow
    {
        public required string Title { get; init; }
        public required string Count { get; init; }
        public List<ShelfItem> Items { get; } = new();
        public List<Border> Tiles { get; } = new();
        public TranslateTransform Scroll { get; } = new();
        public int Index;
    }

    private bool _shelfOpen;
    private int _shelfRow;
    private double _shelfShift;
    private readonly List<ShelfRow> _shelfRows = new();
    private List<AppEntry> _apps = new();
    private bool _appsDetecting;

    private async Task DetectAppsAsync()
    {
        if (_appsDetecting) return;
        _appsDetecting = true;
        try
        {
            var apps = await Task.Run(AppService.Detect);
            foreach (var a in apps) await AppService.LoadIconAsync(a);
            _apps = apps;
            if (_shelfOpen) BuildShelf(keepSelection: true);
        }
        catch (Exception ex) { Diagnostics.Write($"Apps: {ex.Message}"); }
        finally { _appsDetecting = false; }
    }

    private void OpenShelf()
    {
        if (_shelfOpen || _stores.Count == 0) return;
        _shelfOpen = true;
        _shelfRow = 0;
        if (_homeShift == null) HomeBody.RenderTransform = _homeShift = new TranslateTransform();

        double rowBottom = RowsHost.Margin.Top + 415;
        double top = rowBottom + 56;
        _shelfShift = Math.Max(160, top + ShelfBlock - (1080 - ShelfBottom));
        Shelf.Margin = new Thickness(96, top, 96, 0);
        BuildShelf(keepSelection: false);

        foreach (var st in _stores) st.PropertyChanged += ShelfStore_Changed;

        Shelf.Visibility = Visibility.Visible;
        Shelf.BeginAnimation(OpacityProperty, Anim(1, 260));
        ScrollShelf(animate: true);
        foreach (var e in new UIElement[] { InfoPanel, HintBar, RowHint })
            e.BeginAnimation(OpacityProperty, Anim(0, 160));
        ActiveRow.IsActive = false;
        Diagnostics.Write("Estantería de tiendas abierta");
    }

    private void CloseShelf(bool animate = true)
    {
        if (!_shelfOpen) return;
        _shelfOpen = false;
        foreach (var st in _stores) st.PropertyChanged -= ShelfStore_Changed;
        int ms = animate ? 280 : 1;
        var fade = Anim(0, Math.Min(ms, 180));
        fade.Completed += (_, _) => { if (!_shelfOpen) Shelf.Visibility = Visibility.Collapsed; };
        Shelf.BeginAnimation(OpacityProperty, fade);
        _homeShift?.BeginAnimation(TranslateTransform.YProperty, Anim(0, ms));
        foreach (var e in new UIElement[] { InfoPanel, HintBar, RowHint })
            e.BeginAnimation(OpacityProperty, Anim(1, Math.Max(ms, 200)));
        ActivateRow(_rowIndex, animate: false);
    }

    private void ScrollShelf(bool animate)
    {
        _homeShift?.BeginAnimation(TranslateTransform.YProperty, Anim(-(_shelfShift + _shelfRow * ShelfBlock), animate ? 320 : 1));
        for (int r = 0; r < _shelfRows.Count; r++)
            FocusShelf(_shelfRows[r], r == _shelfRow ? _shelfRows[r].Index : -1, animate);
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

        var stores = _stores.Where(s => s.State is StoreState.Installed or StoreState.Installing)
            .Concat(_stores.Where(s => s.State is not (StoreState.Installed or StoreState.Installing))).ToList();
        var storeRow = new ShelfRow { Title = L.T("Tiendas"), Count = L.F("{0} instaladas", stores.Count(s => s.State == StoreState.Installed)) };
        foreach (var st in stores)
        {
            var store = st;
            storeRow.Items.Add(new ShelfItem
            {
                Name = store.Name, Detail = StoreDetail(store), Icon = store.Icon, Key = store,
                Dim = store.State is not (StoreState.Installed or StoreState.Installing),
                Activate = () => ActivateStore(store)
            });
        }
        _shelfRows.Add(storeRow);

        if (_apps.Count > 0)
        {
            var appRow = new ShelfRow { Title = L.T("Apps"), Count = L.F("{0} apps", _apps.Count) };
            foreach (var a in _apps)
            {
                var app = a;
                appRow.Items.Add(new ShelfItem
                {
                    Name = app.Name, Detail = L.T("Abrir"), Icon = app.Icon, Key = app.Id,
                    Activate = () =>
                    {
                        if (AppService.Launch(app)) ShowToast(L.F("Abriendo {0}…", app.Name));
                        else ShowError(L.F("No se pudo abrir {0}", app.Name));
                    }
                });
            }
            _shelfRows.Add(appRow);
        }

        for (int r = 0; r < _shelfRows.Count; r++)
        {
            var row = _shelfRows[r];
            if (r < keep.Count && keep[r] != null) row.Index = Math.Max(0, row.Items.FindIndex(i => Equals(i.Key, keep[r])));
            ShelfRows.Children.Add(ShelfRowView(row));
        }
        _shelfRow = Math.Clamp(_shelfRow, 0, _shelfRows.Count - 1);

        double top = Shelf.Margin.Top, height = ShelfBlock * _shelfRows.Count;
        Shelf.Height = height;
        Shelf.Margin = new Thickness(96, top, 96, 1080 - top - height);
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

        var items = new StackPanel { Orientation = Orientation.Horizontal, RenderTransform = row.Scroll };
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
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            _shelfRow = _shelfRows.IndexOf(row);
            row.Index = index;
            ScrollShelf(animate: true);
            item.Activate();
        };
        return tile;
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

        double visible = 1920 - 192;
        double step = ShelfTileW + ShelfGap;
        double total = row.Tiles.Count * step - ShelfGap;
        double offset = total <= visible ? 0 : Math.Clamp(row.Index * step - (visible - ShelfTileW) / 2, 0, total - visible);
        row.Scroll.BeginAnimation(TranslateTransform.XProperty, Anim(-offset, animate ? 260 : 1));
    }

    private void HandleShelfInput(PadButton b)
    {
        var row = _shelfRows[_shelfRow];
        switch (b)
        {
            case PadButton.Left: FocusShelf(row, row.Index - 1, animate: true); break;
            case PadButton.Right: FocusShelf(row, row.Index + 1, animate: true); break;
            case PadButton.A:
                if (row.Index < row.Items.Count) row.Items[row.Index].Activate();
                break;
            case PadButton.Down:
                if (_shelfRow < _shelfRows.Count - 1) { _shelfRow++; ScrollShelf(animate: true); }
                break;
            case PadButton.Up:
                if (_shelfRow > 0) { _shelfRow--; ScrollShelf(animate: true); }
                else CloseShelf();
                break;
            case PadButton.B: CloseShelf(); break;
            case PadButton.Back: OpenMenu(); break;
            case PadButton.Start: OpenQuickMenu(); break;
            case PadButton.Y: CloseShelf(animate: false); OpenSearch(); break;
        }
    }
}
