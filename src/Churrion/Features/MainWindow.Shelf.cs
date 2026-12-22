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

    private bool _shelfOpen;
    private int _shelfIndex;
    private double _shelfShift;
    private readonly List<StoreEntry> _shelfStores = new();
    private readonly List<Border> _shelfTiles = new();

    private void OpenShelf()
    {
        if (_shelfOpen || _stores.Count == 0) return;
        _shelfOpen = true;
        if (_homeShift == null) HomeBody.RenderTransform = _homeShift = new TranslateTransform();

        double rowBottom = RowsHost.Margin.Top + 415;
        double top = rowBottom + 56;
        _shelfShift = Math.Max(160, top + ShelfBlock - (1080 - ShelfBottom));
        Shelf.Height = ShelfBlock;
        Shelf.Margin = new Thickness(96, top, 96, 1080 - top - ShelfBlock);

        BuildShelf(keepSelection: false);
        foreach (var st in _stores) st.PropertyChanged += ShelfStore_Changed;

        Shelf.Visibility = Visibility.Visible;
        Shelf.BeginAnimation(OpacityProperty, Anim(1, 260));
        _homeShift.BeginAnimation(TranslateTransform.YProperty, Anim(-_shelfShift, 320));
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

    private void ShelfStore_Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(StoreEntry.State) || !_shelfOpen) return;
        Dispatcher.BeginInvoke(() => { if (_shelfOpen) BuildShelf(keepSelection: true); });
    }

    private void BuildShelf(bool keepSelection)
    {
        var keep = keepSelection && _shelfIndex < _shelfStores.Count ? _shelfStores[_shelfIndex] : null;
        _shelfStores.Clear();
        _shelfStores.AddRange(_stores.Where(s => s.State is StoreState.Installed or StoreState.Installing)
            .Concat(_stores.Where(s => s.State is not (StoreState.Installed or StoreState.Installing))));
        _shelfIndex = keep != null ? Math.Max(0, _shelfStores.IndexOf(keep)) : 0;

        ShelfItems.Children.Clear();
        _shelfTiles.Clear();
        for (int i = 0; i < _shelfStores.Count; i++)
        {
            var tile = ShelfTile(_shelfStores[i], i);
            _shelfTiles.Add(tile);
            ShelfItems.Children.Add(tile);
        }
        int installed = _shelfStores.Count(s => s.State == StoreState.Installed);
        ShelfCount.Text = L.F("{0} instaladas", installed);
        FocusShelf(_shelfIndex, animate: false);
    }

    private Border ShelfTile(StoreEntry store, int index)
    {
        bool installed = store.State is StoreState.Installed or StoreState.Installing;
        var letters = Monogram(store.Name);

        var circle = new Grid { Width = 76, Height = 76, HorizontalAlignment = HorizontalAlignment.Center };
        var dot = new Ellipse { Fill = new SolidColorBrush(Color.FromArgb((byte)(installed ? 0x1F : 0x10), 0xFF, 0xFF, 0xFF)) };
        circle.Children.Add(dot);
        if (store.Icon is { } icon)
        {
            dot.Visibility = Visibility.Collapsed;
            var img = new Image
            {
                Source = icon, Width = 64, Height = 64, Stretch = Stretch.Uniform, Opacity = installed ? 1 : 0.5,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            circle.Children.Add(img);
        }
        else
            circle.Children.Add(new TextBlock
            {
                Text = letters, FontSize = letters.Length > 1 ? 24 : 30, FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Opacity = installed ? 0.92 : 0.45
            });

        var name = new TextBlock
        {
            Text = store.Name, FontSize = 19, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(12, 16, 12, 0), Opacity = installed ? 1 : 0.55
        };
        var detail = new TextBlock
        {
            Text = StoreDetail(store), FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0)
        };
        if (installed) detail.Opacity = 0.55;
        else detail.SetResourceReference(TextBlock.ForegroundProperty, "AccentBrush");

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
            Tag = (dot, ring)
        };
        tile.SetResourceReference(Border.BorderBrushProperty, "Ink1A");
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            FocusShelf(index, animate: true);
            ActivateStore(store);
        };
        return tile;
    }

    private static string Monogram(string name)
    {
        var first = name.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "?";
        if (first.Length <= 3 && first.All(char.IsUpper)) return first;
        return char.ToUpperInvariant(first[0]).ToString();
    }

    private void FocusShelf(int index, bool animate)
    {
        if (_shelfTiles.Count == 0) return;
        _shelfIndex = Math.Clamp(index, 0, _shelfTiles.Count - 1);
        for (int i = 0; i < _shelfTiles.Count; i++)
        {
            bool on = i == _shelfIndex;
            var tile = _shelfTiles[i];
            var (dot, ring) = ((Ellipse, Border))tile.Tag;
            ring.BeginAnimation(OpacityProperty, Anim(on ? 1 : 0, animate ? 160 : 1));
            if (_shelfStores[i].Icon != null) { }
            else if (on) dot.SetResourceReference(Shape.FillProperty, "AccentBrush");
            else
            {
                bool installed = _shelfStores[i].State is StoreState.Installed or StoreState.Installing;
                dot.Fill = new SolidColorBrush(Color.FromArgb((byte)(installed ? 0x1F : 0x10), 0xFF, 0xFF, 0xFF));
            }
            var scale = (ScaleTransform)tile.RenderTransform;
            double s = on ? 1.04 : 1;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, Anim(s, animate ? 180 : 1));
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, Anim(s, animate ? 180 : 1));
        }

        double visible = 1920 - 192;
        double step = ShelfTileW + ShelfGap;
        double total = _shelfTiles.Count * step - ShelfGap;
        double offset = total <= visible ? 0 : Math.Clamp(_shelfIndex * step - (visible - ShelfTileW) / 2, 0, total - visible);
        ShelfScroll.BeginAnimation(TranslateTransform.XProperty, Anim(-offset, animate ? 260 : 1));
    }

    private void HandleShelfInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.Left: FocusShelf(_shelfIndex - 1, animate: true); break;
            case PadButton.Right: FocusShelf(_shelfIndex + 1, animate: true); break;
            case PadButton.A:
                if (_shelfIndex < _shelfStores.Count) ActivateStore(_shelfStores[_shelfIndex]);
                break;
            case PadButton.Up:
            case PadButton.B: CloseShelf(); break;
            case PadButton.Back: OpenMenu(); break;
            case PadButton.Start: OpenQuickMenu(); break;
            case PadButton.Y: CloseShelf(animate: false); OpenSearch(); break;
        }
    }
}
