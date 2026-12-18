using System.ComponentModel;
using System.Windows.Media;

namespace HandheldLauncher.Models;

public enum StoreState { Unknown, Installed, NotInstalled, Installing }

public class StoreEntry : INotifyPropertyChanged
{
    public StoreEntry(string name, string accent, string wingetId, string downloadUrl,
                      string[] exeCandidates, string[] uninstallNames, string? protocol)
    {
        Name = name;
        WingetId = wingetId;
        DownloadUrl = downloadUrl;
        ExeCandidates = exeCandidates;
        UninstallNames = uninstallNames;
        Protocol = protocol;

        var color = (Color)ColorConverter.ConvertFromString(accent);
        AccentBrush = new SolidColorBrush(color);
        AccentBrush.Freeze();

        var glow = new RadialGradientBrush { Center = new(0.05, 0), GradientOrigin = new(0.05, 0), RadiusX = 1.0, RadiusY = 1.3 };
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x8C, color.R, color.G, color.B), 0));
        glow.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, color.R, color.G, color.B), 1));
        glow.Freeze();
        AccentGlow = glow;
    }

    public string Name { get; }
    public string WingetId { get; }
    public string DownloadUrl { get; }
    public string[] ExeCandidates { get; }
    public string[] UninstallNames { get; }
    public string? Protocol { get; }

    public Brush AccentBrush { get; }
    public Brush AccentGlow { get; }

    public GameSource? Source { get; init; }

    public string WingetSource { get; init; } = "winget";

    public string? PackageFamily { get; init; }
    public string? Aumid { get; init; }

    public string IconDomain { get; init; } = "";

    public ImageSource? Icon { get; set; }
    public bool IconFromExe { get; set; }
    public bool WebIconTried { get; set; }

    public string? ExePath { get; set; }

    private StoreState _state;
    public StoreState State
    {
        get => _state;
        set
        {
            if (_state == value) return;
            _state = value;
            Raise(nameof(State)); Raise(nameof(StatusText)); Raise(nameof(StatusIcon));
            Raise(nameof(ActionText)); Raise(nameof(ActionIcon));
        }
    }

    public string StatusText => State switch
    {
        StoreState.Installed => L.T("Instalado"),
        StoreState.NotInstalled => L.T("No instalado"),
        StoreState.Installing => L.T("Instalando…"),
        _ => L.T("Comprobando…")
    };

    public string StatusIcon => State switch
    {
        StoreState.Installed => "\uE73E",
        StoreState.NotInstalled => "\uE896",
        StoreState.Installing => "\uE895",
        _ => "\uE823"
    };

    public string ActionText => State switch
    {
        StoreState.Installed => L.T("Abrir"),
        StoreState.Installing => L.T("Instalando…"),
        _ => L.T("Descargar")
    };

    public string ActionIcon => State == StoreState.Installed ? "\uE8A7" : "\uE896";

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; Raise(nameof(IsSelected)); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string p) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
}
