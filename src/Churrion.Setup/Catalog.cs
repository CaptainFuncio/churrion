using System.Windows.Media;

namespace ChurrionSetup;

public sealed record ThemeChoice(string Id, string Name, Color Accent, Color Glow, Color Mid, Color Deep);

public static class Catalog
{
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static readonly ThemeChoice[] Themes =
    {
        new("aurora", "Aurora", C("#8AB4FF"), C("#2B3653"), C("#121622"), C("#07080B")),
        new("midnight", "Medianoche", C("#5AA9FF"), C("#22365E"), C("#0D1426"), C("#04060C")),
        new("vapor", "Vapor", C("#1A9FFF"), C("#1B2C44"), C("#121821"), C("#090C11")),
        new("oled", "OLED", C("#FFFFFF"), C("#000000"), C("#000000"), C("#000000")),
        new("ember", "Brasa", C("#FF8A3D"), C("#4A2412"), C("#1A0F0A"), C("#080504")),
        new("jade", "Jade", C("#3DDC97"), C("#123D2E"), C("#0A1712"), C("#030806")),
        new("sakura", "Sakura", C("#FF8FB8"), C("#4A2238"), C("#1C0F18"), C("#09050A"))
    };

    public static readonly string?[] Accents =
        { null, "#5AA9FF", "#3DDC97", "#FFC23D", "#FF8A3D", "#FF5A5F", "#FF8FB8", "#B36BFF", "#FFFFFF" };

    public static readonly (string Id, string Name)[] Layouts =
    {
        ("classic", "Clásico"), ("compact", "Compacto"), ("large", "Grande"), ("wide", "Panorámico")
    };

    public static readonly (string Id, string Name)[] Languages = { ("en", "English"), ("es", "Español") };

    public static readonly string[] CoverColors =
    {
        "#A5875F", "#3B4B66", "#5E3A3A", "#3D5A45", "#54486E", "#6A5A3A", "#39585E"
    };

    public static Color Hex(string hex) => C(hex);
}
