using System.ComponentModel;

namespace HandheldLauncher.Models;

public class CardItem : INotifyPropertyChanged
{
    public CardItem(GameEntry game, int index, double x, double w, double h, bool wide)
    {
        Game = game;
        Index = index;
        X = x;
        W = w;
        H = h;
        Wide = wide;
    }

    public GameEntry Game { get; }
    public int Index { get; }
    public double X { get; }
    public double W { get; }
    public double H { get; }
    public bool Wide { get; }

    public static string CurrentFocusMode { get; set; } = "zoom";
    public string FocusMode { get; } = CurrentFocusMode;

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
