namespace HandheldLauncher.Controls;

public sealed record CardLayout(string Id, string Name, string Icon, double Width, double Height, double Gap, double RowTop, bool Wide)
{
    public double Step => Width + Gap;
    public double TitleSpace { get; init; }
    public double RowHeight => Height + 112 + TitleSpace;
    public string Label => L.T(Name);

    public static readonly CardLayout[] All =
    {
        new("classic", "Clásico", "\uE8A9", 228, 342, 28, 556, false),
        new("compact", "Compacto", "\uF0E2", 176, 264, 22, 610, false),
        new("large", "Grande", "\uE740", 268, 402, 30, 486, false),
        new("wide", "Panorámico", "\uE7F4", 420, 236, 28, 636, true),
    };

    public static CardLayout Get(string? id) => Array.Find(All, l => l.Id == id) ?? All[0];
}
