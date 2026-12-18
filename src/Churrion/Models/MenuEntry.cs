using System.Windows.Media;

namespace HandheldLauncher.Models;

public record MenuEntry(string Icon, string Label, string Detail, Action Execute)
{
    public ImageSource? Image { get; init; }
    public Action<int>? Adjust { get; init; }
    public bool IsHeader { get; init; }
    public bool IsLink { get; init; }
    public double? Bar { get; init; }
    public Action<double>? SetBar { get; init; }
    public bool? Expanded { get; init; }
    public bool Indent { get; init; }
    public bool Standalone { get; init; }
    public string? Preview { get; init; }
    public object? Info { get; init; }
    public bool Busy { get; init; }
    public IReadOnlyList<QuickTile>? Tiles { get; init; }
    public int TileColumns { get; init; } = 4;
    public bool? SwitchOn => Adjust == null && Bar == null ? Detail == HandheldLauncher.L.T("Sí") ? true : Detail == "No" ? false : null : null;
    public double BarValue => Math.Clamp(Bar ?? 0, 0, 1);

    public static MenuEntry Header(string text) => new("", text, "", () => { }) { IsHeader = true };
}

public sealed record QuickTile(string Icon, string Label, string State, bool On, bool Focused, Action Toggle, string? Big = null);
