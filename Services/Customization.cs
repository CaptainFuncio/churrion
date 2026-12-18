using System.Windows;
using System.Windows.Media;

namespace HandheldLauncher.Services;

public static class Customization
{
    public static readonly (string Id, string Name)[] Corners =
    {
        ("round", "Redondeadas"),
        ("soft", "Suaves"),
        ("square", "Rectas")
    };

    public static readonly (string Id, string Name)[] Backgrounds =
    {
        ("art", "Arte del juego"),
        ("blur", "Desenfocado"),
        ("theme", "Color del tema")
    };

    public static readonly (string Id, string Name)[] TextSizes =
    {
        ("small", "Pequeño"),
        ("normal", "Normal"),
        ("large", "Grande"),
        ("xlarge", "Muy grande")
    };

    public static double TextScale(AppSettings s) => s.TextSize switch
    {
        "small" => 0.9,
        "large" => 1.12,
        "xlarge" => 1.25,
        _ => 1
    };

    public static readonly (string Id, string Name)[] InfoStyles =
    {
        ("minimal", "Mínima"),
        ("clean", "Limpia"),
        ("console", "Botones de consola"),
        ("stats", "Estadísticas"),
        ("achievements", "Logros")
    };

    public static readonly (string Id, string Name)[] DetailsStyles =
    {
        ("card", "Portada y pestañas"),
        ("column", "Portada y columna"),
        ("tabs", "Pestañas"),
        ("hero", "Héroe limpio")
    };

    public static readonly (string Id, string Name)[] HeroPositions =
    {
        ("center", "Centrado"),
        ("top", "Arriba"),
        ("bottom", "Abajo"),
        ("left", "Izquierda"),
        ("zoom", "Ampliar"),
        ("fit", "Ajustar"),
        ("full", "Pantalla completa")
    };

    public static readonly (string Id, string Name)[] ClockFormats =
    {
        ("system", "Del sistema"),
        ("24", "24 horas"),
        ("12", "12 horas")
    };

    public static readonly (string? Hex, string Name)[] Accents =
    {
        (null, "Del tema"),
        ("#5AA9FF", "Azul"),
        ("#3DDC97", "Verde"),
        ("#FFC23D", "Amarillo"),
        ("#FF8A3D", "Naranja"),
        ("#FF5A5F", "Rojo"),
        ("#FF8FB8", "Rosa"),
        ("#B36BFF", "Violeta"),
        ("#FFFFFF", "Blanco")
    };

    public const double MinScale = 0.7, MaxScale = 1.3, ScaleStep = 0.05;
    public const double MinGap = 0, MaxGap = 80, GapStep = 4;
    public const double MaxDim = 0.8, DimStep = 0.1;
    public const double MinGlass = 0.3, GlassStep = 0.05;
    public const double MinTitle = 13, MaxTitle = 26;
    public const double MinGrid = 0.7, MaxGrid = 1.4, GridStep = 0.05;
    public const double GridBaseWidth = 204, GridBaseHeight = 306, GridArea = 1752;

    public static double GridScale(AppSettings s) => Math.Clamp(s.GridCardScale, MinGrid, MaxGrid);
    public static double GridWidth(AppSettings s) => Math.Round(GridBaseWidth * GridScale(s));
    public static double GridHeight(AppSettings s) => Math.Round(GridBaseHeight * GridScale(s));
    public static double GridVerticalMargin(AppSettings s) => Math.Ceiling(GridHeight(s) * 0.03) + 18;

    public static int GridColumns(AppSettings s) => Math.Clamp((int)(GridArea / (GridWidth(s) + 24)), 3, 12);

    public static readonly (string Id, string Name)[] ScrollStyles =
    {
        ("smooth", "Suave"),
        ("fast", "Rápida"),
        ("slow", "Lenta"),
        ("elastic", "Elástica"),
        ("glide", "Planear"),
        ("spring", "Muelle"),
        ("cinema", "Cinemática"),
        ("none", "Sin animación")
    };

    public static readonly (string Id, string Name)[] FocusStyles =
    {
        ("console", "Consola"),
        ("zoom", "Ampliar"),
        ("lift", "Elevar"),
        ("pop", "Rebote"),
        ("glow", "Solo marco"),
        ("spring", "Muelle"),
        ("float", "Flotar"),
        ("pulse", "Latido"),
        ("tilt", "Inclinar"),
        ("depth", "Profundidad"),
        ("curve", "Carrusel curvo"),
        ("card3d", "Carta 3D"),
        ("deck", "Baraja"),
        ("wave", "Ola"),
        ("none", "Sin animación")
    };

    public static readonly (string Id, string Name)[] HeroTransitions =
    {
        ("settle", "Acercar"),
        ("fade", "Fundido"),
        ("slide", "Deslizar"),
        ("zoom", "Zoom"),
        ("drift", "Ken Burns"),
        ("parallax", "Paralaje"),
        ("none", "Instantánea")
    };

    public static readonly (string Id, string Name)[] TitleWeights =
    {
        ("light", "Fina"),
        ("normal", "Normal"),
        ("semibold", "Seminegrita"),
        ("bold", "Negrita"),
        ("black", "Extra negrita")
    };

    public static FontWeight TitleWeight(AppSettings s) => s.CardTitleWeight switch
    {
        "light" => FontWeights.Light,
        "normal" => FontWeights.Normal,
        "bold" => FontWeights.Bold,
        "black" => FontWeights.Black,
        _ => FontWeights.SemiBold
    };

    public static readonly (string Id, string Name)[] InfoAligns =
    {
        ("left", "Izquierda"),
        ("center", "Centrado"),
        ("right", "Derecha")
    };

    public static readonly (string Id, string Name)[] TitleAligns =
    {
        ("center", "Centrado"),
        ("left", "Izquierda")
    };

    public static double TitleSize(AppSettings s) => Math.Clamp(s.CardTitleSize, MinTitle, MaxTitle);

    public static bool ConsoleRow(AppSettings s) => s.CarouselFocus == "console";

    public static readonly (string Id, string Name)[] RowHeaderModes =
    {
        ("left", "Izquierda"),
        ("center", "Centrado"),
        ("right", "Derecha"),
        ("hidden", "Oculto")
    };

    public static readonly (string Id, string Name)[] CardTitleModes =
    {
        ("none", "Ninguno"),
        ("current", "Solo el juego elegido"),
        ("all", "Todos")
    };

    public static string Titles(AppSettings s) => s.CardTitles is "none" or "current" or "all" ? s.CardTitles : s.ShowCardTitles ? "all" : "current";

    public const double MaxLift = 320, LiftStep = 8;

    public static double TitleSpace(AppSettings s) => Titles(s) switch
    {
        "none" => 0,
        "all" => Math.Round(TitleSize(s) * 1.35 + 22),
        _ => 56
    };

    public static bool ReducedMotion { get; set; }

    public static readonly (string Id, string Icon, string Name)[] TopIcons =
    {
        ("pad", "\uE7FC", "Mando"),
        ("wifi", "\uE701", "Wi-Fi"),
        ("perf", "\uE83F", "Batería"),
        ("clock", "\uE823", "Reloj"),
        ("profile", "\uE77B", "Perfil"),
        ("power", "\uE7E8", "Energía")
    };

    public static string Name((string Id, string Name)[] list, string id) =>
        L.T((Array.Find(list, x => x.Id == id) is { Name: { } n } ? n : list[0].Name));

    public static string Cycle((string Id, string Name)[] list, string id, int dir)
    {
        int i = Math.Max(0, Array.FindIndex(list, x => x.Id == id));
        return list[(i + dir + list.Length) % list.Length].Id;
    }

    public static string AccentName(string? hex) =>
        L.T(Array.Find(Accents, a => string.Equals(a.Hex, hex, StringComparison.OrdinalIgnoreCase)) is { Name: { } n } ? n : Accents[0].Name);

    public static string? CycleAccent(string? hex, int dir)
    {
        int i = Math.Max(0, Array.FindIndex(Accents, a => string.Equals(a.Hex, hex, StringComparison.OrdinalIgnoreCase)));
        return Accents[(i + dir + Accents.Length) % Accents.Length].Hex;
    }

    public static string ClockPattern(string id) => id switch
    {
        "24" => "HH:mm",
        "12" => "h:mm tt",
        _ => "t"
    };

    private static Brush HeaderLine(string align)
    {
        var b = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        var (a, m, z) = align switch
        {
            "right" => (0x00, 0x0A, 0x1F),
            "center" => (0x00, 0x1F, 0x00),
            _ => (0x1F, 0x0A, 0x00)
        };
        b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)a, 0xFF, 0xFF, 0xFF), 0));
        b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)m, 0xFF, 0xFF, 0xFF), 0.5));
        b.GradientStops.Add(new GradientStop(Color.FromArgb((byte)z, 0xFF, 0xFF, 0xFF), 1));
        b.Freeze();
        return b;
    }

    public static void Apply(AppSettings s)
    {
        var r = Application.Current.Resources;
        var (card, ringOut, ringIn, panel, item) = s.Corners switch
        {
            "soft" => (6.0, 13.0, 9.0, 14.0, 10.0),
            "square" => (0.0, 0.0, 0.0, 0.0, 4.0),
            _ => (12.0, 22.0, 17.0, 24.0, 16.0)
        };
        r["CardRadius"] = new CornerRadius(card);
        r["CardBottomRadius"] = new CornerRadius(0, 0, card, card);
        r["RingOuterRadius"] = new CornerRadius(ringOut);
        r["RingInnerRadius"] = new CornerRadius(ringIn);
        r["PanelRadius"] = new CornerRadius(panel);
        r["ItemRadius"] = new CornerRadius(item);
        r["TopIconRadius"] = new CornerRadius(Math.Max(3, item - 8));
        r["TileRadius"] = new CornerRadius(s.Corners switch { "soft" => 8.0, "square" => 3.0, _ => 14.0 });
        r["SmallRadius"] = new CornerRadius(s.Corners switch { "soft" => 6.0, "square" => 2.0, _ => 10.0 });
        r["StoreBadgeVisibility"] = s.ShowStoreBadge ? Visibility.Visible : Visibility.Collapsed;
        r["CardEdgeVisibility"] = s.CardEdge ? Visibility.Visible : Visibility.Collapsed;
        r["CardTitleVisibility"] = Titles(s) == "all" ? Visibility.Visible : Visibility.Collapsed;
        Controls.GameRow.TitleMode = Titles(s);
        r["RowHeaderAlignment"] = s.RowHeaderAlign switch
        {
            "center" => HorizontalAlignment.Center,
            "right" => HorizontalAlignment.Right,
            _ => HorizontalAlignment.Left
        };
        r["RowHeaderLine"] = HeaderLine(s.RowHeaderAlign);
        r["RowHeaderVisibility"] = s.RowHeaderAlign == "hidden" ? Visibility.Hidden : Visibility.Visible;
        var size = TitleSize(s);
        r["CardTitleSize"] = size;
        r["CardTitleWeight"] = TitleWeight(s);
        r["CardTitleAlignment"] = s.CardTitleAlign == "left" ? TextAlignment.Left : TextAlignment.Center;
        r["CardTitleMargin"] = new Thickness(s.CardTitleAlign == "left" ? 2 : 4, 0, 4, -(Math.Round(size * 1.35) + 14));
        ReducedMotion = s.ReducedMotion;
        Controls.GameRow.ScrollStyle = s.CarouselScroll;
        Models.CardItem.CurrentFocusMode = s.ReducedMotion && s.CarouselFocus is not ("glow" or "console") ? "none" : s.CarouselFocus;
        r["GridCardWidth"] = GridWidth(s);
        r["GridCardHeight"] = GridHeight(s);
        int cols = GridColumns(s);
        double hm = Math.Max(12, Math.Floor((GridArea - cols * GridWidth(s)) / (2.0 * cols)));
        r["GridCardMargin"] = new Thickness(hm, GridVerticalMargin(s), hm, GridVerticalMargin(s));
    }
}
