using System.ComponentModel;

namespace HandheldLauncher.Models;

public sealed class GridCell : INotifyPropertyChanged
{
    private bool _focused;

    public GridCell(GameEntry game, int index)
    {
        Game = game;
        Index = index;
    }

    public GameEntry Game { get; }
    public int Index { get; }

    public bool IsFocused
    {
        get => _focused;
        set
        {
            if (_focused == value) return;
            _focused = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsFocused)));
        }
    }

    private string? _size;

    public string? SizeText
    {
        get => _size;
        set
        {
            if (_size == value) return;
            _size = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SizeText)));
        }
    }

    public bool Installed => Game.IsInstalled;
    public bool ShowState { get; init; }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed record GridRowItem(IReadOnlyList<GridCell> Cells, string? Header = null);
