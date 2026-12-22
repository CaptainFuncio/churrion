using System.Windows;
using System.Windows.Media;

namespace HandheldLauncher.Services;

public sealed record Theme(
    string Id, string Name, string Description,
    Color Accent, Color AccentAlt,
    Color BgGlow, Color BgMid, Color BgDeep,
    Color Panel, Color PanelEdge,
    Color Focus, Color FocusAlt, Color FocusText,
    Color Ring, double GlassStrength);

public static class ThemeService
{
    private static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    public static readonly Theme[] All =
    {
        new("midnight", L.T("Medianoche"), L.T("Azul profundo y foco blanco, al estilo de las consolas de sobremesa"),
            C("#5AA9FF"), C("#9CC9FF"), C("#22365E"), C("#0D1426"), C("#04060C"),
            C("#F00B1120"), C("#33FFFFFF"), C("#FFF4F7FC"), C("#FFDCE6F5"), C("#FF0A0F1C"), C("#FFFFFFFF"), 0.55),
        new("vapor", "Vapor", L.T("Pizarra oscura con azul eléctrico, inspirado en el modo Big Picture"),
            C("#1A9FFF"), C("#66C0F4"), C("#1B2C44"), C("#121821"), C("#090C11"),
            C("#F2161C25"), C("#2E66C0F4"), C("#FF1A9FFF"), C("#FF0F6BDB"), C("#FFFFFFFF"), C("#FF66C0F4"), 0.35),
        new("aurora", "Aurora", L.T("Cristal líquido translúcido que deja ver el arte de cada juego"),
            C("#8AB4FF"), C("#C9B8FF"), C("#2B3653"), C("#121622"), C("#07080B"),
            C("#EE141822"), C("#40FFFFFF"), C("#38FFFFFF"), C("#24FFFFFF"), C("#FFFFFFFF"), C("#FFFFFFFF"), 1.0),
        new("oled", "OLED", L.T("Negro puro y alto contraste para ahorrar batería en pantallas OLED"),
            C("#FFFFFF"), C("#BDBDBD"), C("#000000"), C("#000000"), C("#000000"),
            C("#FF000000"), C("#26FFFFFF"), C("#FFFFFFFF"), C("#FFE6E6E6"), C("#FF000000"), C("#FFFFFFFF"), 0.15),
        new("ember", L.T("Brasa"), L.T("Carbón cálido con acentos ámbar, cómodo para sesiones nocturnas"),
            C("#FF8A3D"), C("#FFC07A"), C("#4A2412"), C("#1A0F0A"), C("#080504"),
            C("#F2170F0B"), C("#33FFB27A"), C("#FFFF8A3D"), C("#FFE56A1F"), C("#FF1C0B02"), C("#FFFFB27A"), 0.45),
        new("jade", "Jade", L.T("Verde esmeralda sobre negro, limpio y competitivo"),
            C("#3DDC97"), C("#9BF0C9"), C("#123D2E"), C("#0A1712"), C("#030806"),
            C("#F20B1511"), C("#333DDC97"), C("#FF3DDC97"), C("#FF22B676"), C("#FF03140C"), C("#FF9BF0C9"), 0.45),
        new("sakura", "Sakura", L.T("Rosa suave y ciruela, elegante y relajado"),
            C("#FF8FB8"), C("#FFC2D8"), C("#4A2238"), C("#1C0F18"), C("#09050A"),
            C("#F21A1118"), C("#33FFC2D8"), C("#FFFFC2D8"), C("#FFFF9CC2"), C("#FF2A0E1A"), C("#FFFFC2D8"), 0.5),
        new("neon", L.T("Neón"), L.T("Violeta y magenta con brillo de arcade nocturno"),
            C("#B36BFF"), C("#FF4FD8"), C("#2A1458"), C("#120A26"), C("#05030C"),
            C("#F20E0B1B"), C("#40B36BFF"), C("#FFB36BFF"), C("#FFFF4FD8"), C("#FFFFFFFF"), C("#FFFF4FD8"), 0.6),
    };

    public static Theme Current { get; private set; } = All[2];

    public static string? AccentOverride { get; set; }



    public static double PanelOpacity { get; set; } = 1.0;

    public static bool Light { get; set; }

    private static readonly byte[] InkAlphas = { 0x08, 0x12, 0x14, 0x17, 0x1A, 0x1C, 0x1F, 0x22, 0x24, 0x26, 0x29, 0x2E, 0x30, 0x33, 0x38, 0x40, 0x55, 0x59, 0x66, 0x99, 0xB3, 0xCC, 0xD9, 0xE6, 0xF2 };
    private static readonly byte[] ScrimAlphas = { 0x00, 0x26, 0x40, 0x59, 0x80, 0x99, 0xB8, 0xCC, 0xE6, 0xF2 };

    public static Color InkColor { get; private set; } = Colors.White;
    public static Color InkInverseColor { get; private set; } = Color.FromRgb(0x0B, 0x0C, 0x10);
    private static readonly Dictionary<byte, Brush> InkCache = new();

    public static Brush Ink(byte alpha)
    {
        if (InkCache.TryGetValue(alpha, out var b)) return b;
        return InkCache[alpha] = F(new SolidColorBrush(A(InkColor, alpha)));
    }

    public static Brush InkSolid => Ink(0xFF);
    public static Brush InkInverse => F(new SolidColorBrush(InkInverseColor));

    public static ResourceDictionary ArtInk()
    {
        var d = new ResourceDictionary();
        foreach (var a in InkAlphas) d[$"Ink{a:X2}"] = F(new SolidColorBrush(Color.FromArgb(a, 0xFF, 0xFF, 0xFF)));
        d["InkBrush"] = Brushes.White;
        d["InkInverseBrush"] = F(new SolidColorBrush(Color.FromRgb(0x0B, 0x0C, 0x10)));
        d["KeyCapBrush"] = F(new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)));
        d["SubtleBrush"] = F(new SolidColorBrush(Color.FromArgb(0xA6, 0xFF, 0xFF, 0xFF)));
        d["ChipBrush"] = F(new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF)));
        d["FocusTextBrush"] = Brushes.White;
        var deep = Current?.BgDeep ?? Color.FromRgb(0x0B, 0x0C, 0x10);
        foreach (var a in ScrimAlphas) d[$"Scrim{a:X2}"] = A(deep, a);
        return d;
    }

    private static Theme Lighten(Theme t)
    {
        var accent = Mix(t.Accent, Colors.Black, 0.22);
        var panel = Mix(Mix(t.BgMid, t.Accent, 0.25), Colors.White, 0.9);
        return t with
        {
            Accent = accent,
            AccentAlt = Mix(t.AccentAlt, Colors.Black, 0.3),
            BgGlow = Mix(Mix(t.BgGlow, t.Accent, 0.5), Colors.White, 0.62),
            BgMid = Mix(Mix(t.BgMid, t.Accent, 0.2), Colors.White, 0.88),
            BgDeep = Mix(Mix(t.BgDeep, t.Accent, 0.15), Colors.White, 0.82),
            Panel = Color.FromArgb((byte)Math.Max(0xD8, (int)t.Panel.A), panel.R, panel.G, panel.B),
            PanelEdge = C("#1F0B0D13"),
            Focus = C("#FF1B1F29"),
            FocusAlt = C("#FF2C313D"),
            FocusText = Colors.White,
            Ring = accent,
            GlassStrength = 0.4
        };
    }

    public static event Action? Changed;

    public static Theme Find(string? id) => All.FirstOrDefault(t => t.Id == id) ?? All[2];

    private static T F<T>(T f) where T : Freezable { f.Freeze(); return f; }
    private static Color A(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

    public static void Apply(string? id)
    {
        var t = Find(id);
        Current = t;
        if (Light) t = Lighten(t);
        InkColor = Light ? C("#FF14171F") : Colors.White;
        InkInverseColor = Light ? Colors.White : Color.FromRgb(0x0B, 0x0C, 0x10);
        InkCache.Clear();
        if (AccentOverride is { } hex)
        {
            try
            {
                var a = C(hex);
                t = t with { Accent = a, AccentAlt = Mix(a, Colors.White, 0.35), Ring = Color.FromArgb(0xFF, a.R, a.G, a.B) };
            }
            catch { }
        }
        var r = Application.Current.Resources;
        var g = t.GlassStrength;

        r["AccentColor"] = t.Accent;
        r["AccentBrush"] = F(new SolidColorBrush(t.Accent));
        r["ThemeBg"] = F(new RadialGradientBrush
        {
            Center = new Point(0.78, 0.18), GradientOrigin = new Point(0.78, 0.18), RadiusX = 0.95, RadiusY = 0.95,
            GradientStops = { new GradientStop(t.BgGlow, 0), new GradientStop(t.BgMid, 0.5), new GradientStop(t.BgDeep, 1) }
        });
        r["ThemeDeep"] = F(new SolidColorBrush(t.BgDeep));
        r["CardFallbackBrush"] = F(new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop(Mix(Color.FromRgb(t.Accent.R, t.Accent.G, t.Accent.B), t.BgDeep, 0.5), 0),
                new GradientStop(Mix(t.BgMid, t.BgDeep, 0.3), 0.55),
                new GradientStop(t.BgDeep, 1)
            }
        });
        var k = Math.Clamp(PanelOpacity, 0.1, 1.0);
        var panel = A(t.Panel, (byte)Math.Round(t.Panel.A * k));
        r["PanelBrush"] = F(new LinearGradientBrush(Mix(panel, t.BgGlow, 0.14), panel, 90));
        var solid = Mix(A(t.BgDeep, 0xFF), t.Panel, t.Panel.A / 255.0);
        r["CardBrush"] = F(new LinearGradientBrush(Mix(solid, t.BgGlow, 0.14), solid, 90));
        r["CardTileBrush"] = F(new SolidColorBrush(Mix(solid, InkColor, Light ? 0.06 : 0.1)));
        r["TileFill"] = Ink(0x1F);
        r["PanelEdgeBrush"] = F(new SolidColorBrush(t.PanelEdge));
        r["FocusBrush"] = F(new LinearGradientBrush(A(t.Accent, 0x66), A(t.Accent, 0x24), 0));
        r["RailFocusBrush"] = r["FocusBrush"];
        r["RowIconBrush"] = Ink(0x1A);
        r["FocusTextBrush"] = F(new SolidColorBrush(InkColor));
        r["RingBrush"] = F(new LinearGradientBrush(t.Ring, A(t.Ring, 0xB3), 45));
        r["RingGlowBrush"] = F(new SolidColorBrush(A(t.Ring, 0x40)));
        r["SubtleBrush"] = F(new SolidColorBrush(A(InkColor, 0xA6)));
        r["KeyCapBrush"] = F(new SolidColorBrush(A(InkColor, 0x33)));
        r["ChipBrush"] = F(new SolidColorBrush(A(InkColor, 0x24)));
        r["InkBrush"] = F(new SolidColorBrush(InkColor));
        r["InkInverseBrush"] = F(new SolidColorBrush(InkInverseColor));
        foreach (var a in InkAlphas) r[$"Ink{a:X2}"] = Ink(a);
        foreach (var a in ScrimAlphas) r[$"Scrim{a:X2}"] = A(t.BgDeep, a);
        r["GlassFill"] = Light
            ? F(new LinearGradientBrush(Color.FromArgb(0xEE, 0xFF, 0xFF, 0xFF), Color.FromArgb(0xD9, 0xFF, 0xFF, 0xFF), 90))
            : F(new LinearGradientBrush(
            Color.FromArgb((byte)(0x30 * g + 0x10), 0xFF, 0xFF, 0xFF), Color.FromArgb((byte)(0x14 * g + 0x08), 0xFF, 0xFF, 0xFF), 90));
        r["GlassEdge"] = F(new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops =
            {
                new GradientStop(Color.FromArgb((byte)(0xB3 * g + 0x20), 0xFF, 0xFF, 0xFF), 0),
                new GradientStop(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF), 0.4),
                new GradientStop(Color.FromArgb((byte)(0x66 * g + 0x10), 0xFF, 0xFF, 0xFF), 1)
            }
        });
        r["GlassSheen"] = F(new LinearGradientBrush(Color.FromArgb((byte)(0x24 * g), 0xFF, 0xFF, 0xFF), Colors.Transparent, 90));
        if (Light)
            r["GlassEdge"] = F(new SolidColorBrush(Color.FromArgb(0x24, 0x0B, 0x0D, 0x13)));
        Changed?.Invoke();
    }

    private static Color Mix(Color a, Color b, double k) => Color.FromArgb(a.A,
        (byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
}
