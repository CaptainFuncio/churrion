using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HandheldLauncher.Models;

namespace HandheldLauncher.Controls;

public partial class StoreRow : UserControl
{
    private List<StoreEntry> _items = new();
    private int _index = -1;
    private bool _active;

    public event Action<StoreEntry>? SelectionChanged;
    public event Action<int>? TileClicked;

    public StoreRow() => InitializeComponent();

    public int SelectedIndex => _index;
    public StoreEntry? Selected => _index >= 0 && _index < _items.Count ? _items[_index] : null;

    public void SetItems(List<StoreEntry> items)
    {
        _items = items;
        Items.ItemsSource = items;
        _index = -1;
        Select(0);
    }

    public bool IsActive
    {
        get => _active;
        set
        {
            _active = value;
            for (int k = 0; k < _items.Count; k++) _items[k].IsSelected = value && k == _index;
        }
    }

    public bool Move(int delta) => Select(_index + delta);

    public bool Select(int index)
    {
        if (_items.Count == 0) return false;
        index = Math.Clamp(index, 0, _items.Count - 1);
        if (index == _index) return false;
        if (Selected is { } old) old.IsSelected = false;
        _index = index;
        _items[index].IsSelected = _active;
        SelectionChanged?.Invoke(_items[index]);
        return true;
    }

    private void Tile_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: StoreEntry s })
        {
            TileClicked?.Invoke(_items.IndexOf(s));
            e.Handled = true;
        }
    }
}
