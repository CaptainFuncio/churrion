using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using HandheldLauncher.Services;

namespace ChurrionSetup;

public sealed class SetupWindow : Window
{
    private sealed class Spot
    {
        public required Border El;
        public Action? Activate;
        public Brush? Rest;
        public Brush? Hover;
        public bool Primary;
    }

    private static readonly Color Brand = Color.FromRgb(0xF4, 0xA8, 0x3A);
    private static readonly Brush BrandBrush = Freeze(new SolidColorBrush(Brand));
    private static readonly Brush Ink = Freeze(new SolidColorBrush(Color.FromRgb(0x0B, 0x0C, 0x10)));
    private static readonly Brush CardFill = Freeze(new SolidColorBrush(Color.FromArgb(0xD6, 0x16, 0x18, 0x20)));
    private static readonly Brush CardEdge = Freeze(new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF)));
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    private readonly SetupChoices _c = new() { Language = S.Lang };
    private readonly Grid _canvas = new() { Width = 1280, Height = 720 };
    private readonly Grid _page = new();
    private readonly StackPanel _steps = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 34, 96, 0) };
    private readonly Border _close;
    private readonly List<Spot> _focus = new();
    private readonly GamepadService _pad = new();
    private int _step, _fi;
    private bool _busy;
    private string? _aumid;
    private string? _error;
    private int _stage;
    private double _stageProgress;
    private DispatcherTimer? _countdown;
    private int _seconds;

    public SetupWindow()
    {
        Title = "Churrion";
        Width = 1280;
        Height = 720;
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily(new Uri("pack://application:,,,/"), "./Fonts/#Inter, Segoe UI");
        Foreground = Brushes.White;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        var work = SystemParameters.WorkArea;
        if (work.Width < 1400 || work.Height < 780) WindowState = WindowState.Maximized;

        var root = new Grid { Background = AuroraBackground() };
        root.MouseLeftButtonDown += (_, e) => { if (ReferenceEquals(e.OriginalSource, root) && WindowState == WindowState.Normal) try { DragMove(); } catch { } };
        _canvas.Children.Add(_page);
        _canvas.Children.Add(_steps);
        _close = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Background = Freeze(new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF))),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 26, 32, 0), Cursor = Cursors.Hand,
            Child = new TextBlock { Text = "\uE711", FontFamily = IconFont, FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        _close.MouseLeftButtonUp += (_, e) => { e.Handled = true; if (!_busy) Close(); };
        _canvas.Children.Add(_close);
        root.Children.Add(new Viewbox { Stretch = Stretch.Uniform, Child = _canvas });
        Content = root;

        PreviewKeyDown += OnKey;
        _pad.ButtonPressed += OnPad;
        Loaded += (_, _) => { _pad.Start(); Build(); };
        Closed += (_, _) => _pad.Stop();
    }

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    private static Brush AuroraBackground()
    {
        var g = new DrawingGroup();
        g.Children.Add(new GeometryDrawing(new LinearGradientBrush(Color.FromRgb(0x10, 0x14, 0x1C), Color.FromRgb(0x0A, 0x0B, 0x10), 60), null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush(Color.FromArgb(0x5A, 0x3C, 0xAA, 0xAA), Colors.Transparent)
        { Center = new Point(0.15, 0.2), GradientOrigin = new Point(0.15, 0.2), RadiusX = 0.6, RadiusY = 0.7 }, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        g.Children.Add(new GeometryDrawing(new RadialGradientBrush(Color.FromArgb(0x5A, 0x82, 0x5A, 0xDC), Colors.Transparent)
        { Center = new Point(0.85, 0.8), GradientOrigin = new Point(0.85, 0.8), RadiusX = 0.55, RadiusY = 0.65 }, null, new RectangleGeometry(new Rect(0, 0, 1, 1))));
        return Freeze(new DrawingBrush(g) { Stretch = Stretch.Fill });
    }

    private void Build()
    {
        _page.Children.Clear();
        _focus.Clear();
        BuildSteps();
        _close.Visibility = _busy ? Visibility.Collapsed : Visibility.Visible;
        int focus = _step switch
        {
            0 => BuildWelcome(),
            1 => BuildOptions(),
            2 => BuildCustomize(),
            _ => BuildProgress()
        };
        _fi = Math.Clamp(focus, 0, Math.Max(0, _focus.Count - 1));
        Dispatcher.BeginInvoke(() => UpdateFocus(false), DispatcherPriority.Loaded);
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220));
        var shift = new TranslateTransform();
        _page.RenderTransform = shift;
        _page.BeginAnimation(OpacityProperty, fade);
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(14, 0, TimeSpan.FromMilliseconds(280)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private void BuildSteps()
    {
        _steps.Children.Clear();
        string[] names = { S.T("Idioma"), S.T("Opciones"), S.T("Personalizar"), S.T("Instalar") };
        for (int i = 0; i < names.Length; i++)
        {
            bool on = i == _step, done = i < _step;
            var dot = new Border
            {
                Width = 28, Height = 28, CornerRadius = new CornerRadius(14),
                Background = on || done ? BrandBrush : Freeze(new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF))),
                Child = new TextBlock
                {
                    Text = done ? "\uE73E" : (i + 1).ToString(), FontFamily = done ? IconFont : FontFamily, FontSize = done ? 12 : 13, FontWeight = FontWeights.Bold,
                    Foreground = on || done ? Ink : Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(i == 0 ? 0 : 26, 0, 0, 0), Opacity = on || done ? 1 : 0.55 };
            row.Children.Add(dot);
            row.Children.Add(new TextBlock { Text = names[i], FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            _steps.Children.Add(row);
        }
    }

    private static TextBlock Text(string text, double size, FontWeight? weight = null, double opacity = 1, Thickness? margin = null) => new()
    {
        Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, Opacity = opacity,
        Margin = margin ?? new Thickness(0), TextWrapping = TextWrapping.Wrap
    };

    private static TextBlock Section(string text) => new()
    {
        Text = text, FontSize = 12.5, FontWeight = FontWeights.SemiBold, Opacity = 0.55, Margin = new Thickness(0, 22, 0, 10)
    };

    private Border Card(double width, UIElement child, double top = 0, VerticalAlignment? va = null) => new()
    {
        Width = width, Padding = new Thickness(40, 34, 40, 32), CornerRadius = new CornerRadius(28), Background = CardFill,
        BorderBrush = CardEdge, BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = va ?? VerticalAlignment.Top, Margin = new Thickness(0, top, 0, 0), Child = child,
        Effect = new DropShadowEffect { BlurRadius = 60, ShadowDepth = 0, Opacity = 0.45, Color = Colors.Black }
    };

    private Image Logo(double height) => new()
    {
        Source = new BitmapImage(new Uri("pack://application:,,,/Images/logo.png")), Height = height,
        HorizontalAlignment = HorizontalAlignment.Left, Stretch = Stretch.Uniform
    };

    private Spot Register(Border el, Action? activate, Brush? rest = null, Brush? hover = null, bool primary = false)
    {
        el.BorderThickness = new Thickness(3);
        el.BorderBrush = Brushes.Transparent;
        el.Cursor = Cursors.Hand;
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = new ScaleTransform(1, 1);
        var f = new Spot { El = el, Activate = activate, Rest = rest ?? el.Background, Hover = hover, Primary = primary };
        int index = _focus.Count;
        _focus.Add(f);
        el.MouseEnter += (_, _) => { if (_fi != index && index < _focus.Count && _focus[index] == f) { _fi = index; UpdateFocus(true); } };
        el.MouseLeftButtonUp += (_, e) => { e.Handled = true; _fi = index; UpdateFocus(false); f.Activate?.Invoke(); };
        return f;
    }

    private Border Btn(string text, bool primary, Action action)
    {
        var b = new Border
        {
            Height = 52, CornerRadius = new CornerRadius(26), Padding = new Thickness(30, 0, 30, 0), Margin = new Thickness(12, 0, 0, 0),
            Background = primary ? Brushes.White : Freeze(new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF))),
            Child = new TextBlock { Text = text, FontSize = 16.5, FontWeight = FontWeights.Bold, Foreground = primary ? Ink : Brushes.White, VerticalAlignment = VerticalAlignment.Center }
        };
        Register(b, action, primary: primary);
        return b;
    }

    private Border Chip(string text, bool selected, Action action)
    {
        var b = new Border
        {
            Height = 42, CornerRadius = new CornerRadius(21), Padding = new Thickness(20, 0, 20, 0), Margin = new Thickness(0, 0, 10, 0),
            Background = selected ? Brushes.White : Freeze(new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF))),
            Child = new TextBlock { Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = selected ? Ink : Brushes.White, VerticalAlignment = VerticalAlignment.Center }
        };
        Register(b, action);
        return b;
    }

    private StackPanel Buttons(params UIElement[] items)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 30, 0, 0) };
        foreach (var i in items) p.Children.Add(i);
        return p;
    }

    private int BuildWelcome()
    {
        var body = new StackPanel();
        body.Children.Add(Logo(64));
        body.Children.Add(Text(S.T("Te damos la bienvenida"), 32, FontWeights.Bold, 1, new Thickness(0, 30, 0, 0)));
        body.Children.Add(Text(S.T("Churrion reúne tus juegos de Steam, Epic, GOG y más en una interfaz de consola para tu portátil."), 17, null, 0.72, new Thickness(0, 10, 0, 0)));
        body.Children.Add(Section(S.T("IDIOMA")));
        var langs = new WrapPanel();
        int selected = 0;
        foreach (var (id, name) in Catalog.Languages)
        {
            if (id == _c.Language) selected = _focus.Count;
            var lang = id;
            langs.Children.Add(Chip(name, id == _c.Language, () => SetLanguage(lang)));
        }
        body.Children.Add(langs);
        body.Children.Add(Buttons(Btn(S.T("Salir"), false, Close), Btn(S.T("Continuar"), true, () => Go(1))));
        _page.Children.Add(Card(780, body, 120));
        return selected;
    }

    private void SetLanguage(string id)
    {
        if (_c.Language == id) return;
        _c.Language = id;
        S.Lang = id;
        int keep = _fi;
        Build();
        _fi = keep;
        UpdateFocus(false);
    }

    private Border Toggle(string glyph, string title, string sub, Func<bool> get, Action flip)
    {
        var knob = new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = Brushes.White, Margin = new Thickness(3) };
        var track = new Border { Width = 50, Height = 28, CornerRadius = new CornerRadius(14), Child = knob };
        void Paint()
        {
            bool on = get();
            track.Background = on ? BrandBrush : Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)));
            knob.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        }
        Paint();
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(18, 0, 0, 0) };
        text.Children.Add(Text(title, 17, FontWeights.Bold));
        if (sub.Length > 0) text.Children.Add(Text(sub, 13.5, null, 0.62, new Thickness(0, 2, 0, 0)));
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 20, VerticalAlignment = VerticalAlignment.Center, Width = 26, TextAlignment = TextAlignment.Center };
        grid.Children.Add(icon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        track.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(track, 2);
        grid.Children.Add(track);
        var row = new Border
        {
            Height = 76, CornerRadius = new CornerRadius(18), Padding = new Thickness(20, 0, 22, 0), Margin = new Thickness(0, 0, 0, 10),
            Background = Freeze(new SolidColorBrush(Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF))), Child = grid
        };
        Register(row, () => { flip(); Paint(); }, hover: Freeze(new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF))));
        return row;
    }

    private int BuildOptions()
    {
        var body = new StackPanel();
        body.Children.Add(Text(S.T("Opciones de instalación"), 28, FontWeights.Bold));
        body.Children.Add(Text(S.T("Puedes cambiarlas después en Ajustes."), 15, null, 0.62, new Thickness(0, 6, 0, 22)));
        body.Children.Add(Toggle("\uE7E8", S.T("Abrir al iniciar Windows"), S.T("Arranca directamente en Churrion, como una consola"), () => _c.AutoStart, () => _c.AutoStart = !_c.AutoStart));
        body.Children.Add(Toggle("\uE8FC", S.T("Acceso directo en el escritorio"), S.T("También aparece siempre en el menú Inicio"), () => _c.DesktopShortcut, () => _c.DesktopShortcut = !_c.DesktopShortcut));
        body.Children.Add(Toggle("\uE768", S.T("Abrir Churrion al terminar"), "", () => _c.LaunchWhenDone, () => _c.LaunchWhenDone = !_c.LaunchWhenDone));
        body.Children.Add(Text(S.T("Se instala para tu usuario. Puedes desinstalarlo desde Configuración › Aplicaciones."), 13.5, null, 0.55, new Thickness(4, 8, 0, 0)));
        body.Children.Add(Buttons(Btn(S.T("Atrás"), false, () => Go(0)), Btn(S.T("Continuar"), true, () => Go(2))));
        _page.Children.Add(Card(840, body, 110));
        return 0;
    }

    private ThemeChoice CurrentTheme => Catalog.Themes.FirstOrDefault(t => t.Id == _c.Theme) ?? Catalog.Themes[0];

    private Color CurrentAccent => _c.Accent is { } hex ? Catalog.Hex(hex) : CurrentTheme.Accent;

    private int BuildCustomize()
    {
        var left = new StackPanel();
        int first = -1;

        left.Children.Add(Section(S.T("TEMA")));
        var themes = new WrapPanel();
        foreach (var t in Catalog.Themes)
        {
            var theme = t;
            bool on = t.Id == _c.Theme;
            if (on) first = _focus.Count;
            var swatch = new Border
            {
                Width = 82, Height = 54, CornerRadius = new CornerRadius(14),
                Background = Freeze(new LinearGradientBrush(t.Glow, t.Deep, 60)),
                Child = new Border { Width = 18, Height = 4, CornerRadius = new CornerRadius(2), Background = Freeze(new SolidColorBrush(t.Accent)), VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(10, 0, 0, 10) }
            };
            if (on) { swatch.BorderBrush = Brushes.White; swatch.BorderThickness = new Thickness(2); }
            var stack = new StackPanel();
            stack.Children.Add(swatch);
            stack.Children.Add(new TextBlock { Text = S.T(t.Name), FontSize = 13, FontWeight = on ? FontWeights.Bold : FontWeights.Normal, Opacity = on ? 1 : 0.7, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0) });
            var cell = new Border { CornerRadius = new CornerRadius(18), Padding = new Thickness(4), Margin = new Thickness(0, 0, 6, 6), Background = Brushes.Transparent, Child = stack };
            Register(cell, () => { _c.Theme = theme.Id; Rebuild(); });
            themes.Children.Add(cell);
        }
        left.Children.Add(themes);

        left.Children.Add(Section(S.T("COLOR DE ACENTO")));
        var accents = new WrapPanel();
        foreach (var hex in Catalog.Accents)
        {
            var value = hex;
            bool on = hex == _c.Accent;
            var color = hex == null ? CurrentTheme.Accent : Catalog.Hex(hex);
            UIElement inner = hex == null
                ? new Grid { Children = { new Ellipse { Width = 30, Height = 30, Fill = Freeze(new SolidColorBrush(color)) }, new TextBlock { Text = "\uE790", FontFamily = IconFont, FontSize = 13, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } } }
                : new Ellipse { Width = 30, Height = 30, Fill = Freeze(new SolidColorBrush(color)) };
            var dot = new Border
            {
                Width = 44, Height = 44, CornerRadius = new CornerRadius(22), Margin = new Thickness(0, 0, 6, 0),
                Background = on ? Freeze(new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF))) : Brushes.Transparent, Child = inner
            };
            Register(dot, () => { _c.Accent = value; Rebuild(); });
            accents.Children.Add(dot);
        }
        left.Children.Add(accents);

        var lower = new StackPanel { Orientation = Orientation.Horizontal };
        var mode = new StackPanel { Margin = new Thickness(0, 0, 40, 0) };
        mode.Children.Add(Section(S.T("MODO")));
        var modes = new StackPanel { Orientation = Orientation.Horizontal };
        modes.Children.Add(Chip(S.T("Oscuro"), !_c.LightMode, () => { _c.LightMode = false; Rebuild(); }));
        modes.Children.Add(Chip(S.T("Claro"), _c.LightMode, () => { _c.LightMode = true; Rebuild(); }));
        mode.Children.Add(modes);
        lower.Children.Add(mode);
        var layout = new StackPanel();
        layout.Children.Add(Section(S.T("DISEÑO DE INICIO")));
        var layouts = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (id, name) in Catalog.Layouts)
        {
            var value = id;
            layouts.Children.Add(Chip(S.T(name), id == _c.Layout, () => { _c.Layout = value; Rebuild(); }));
        }
        layout.Children.Add(layouts);
        lower.Children.Add(layout);
        left.Children.Add(lower);

        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(Text(S.T("Hazlo tuyo"), 28, FontWeights.Bold));
        head.Children.Add(new TextBlock { Text = S.T("Todo esto y mucho más se cambia luego en Personalizar."), FontSize = 15, Opacity = 0.62, Margin = new Thickness(16, 0, 0, 4), VerticalAlignment = VerticalAlignment.Bottom });

        var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(340) });
        grid.Children.Add(left);
        var preview = Preview();
        preview.Margin = new Thickness(28, 22, 0, 0);
        Grid.SetColumn(preview, 1);
        grid.Children.Add(preview);

        var body = new StackPanel();
        body.Children.Add(head);
        body.Children.Add(grid);
        body.Children.Add(Buttons(Btn(S.T("Atrás"), false, () => Go(1)), Btn(S.T("Instalar"), true, StartInstall)));
        var card = Card(1160, body, 90);
        card.Padding = new Thickness(40, 30, 40, 28);
        _page.Children.Add(card);
        return first < 0 ? 0 : first;
    }

    private void Rebuild()
    {
        int keep = _fi;
        Build();
        _fi = Math.Clamp(keep, 0, _focus.Count - 1);
        UpdateFocus(false);
    }

    private Border Preview()
    {
        var t = CurrentTheme;
        var accent = Freeze(new SolidColorBrush(CurrentAccent));
        bool light = _c.LightMode;
        Brush ink = light ? Freeze(new SolidColorBrush(Color.FromRgb(0x14, 0x16, 0x1C))) : Brushes.White;
        Brush bg = light
            ? Freeze(new LinearGradientBrush(Color.FromRgb(0xEE, 0xF1, 0xF6), Color.FromRgb(0xD3, 0xD9, 0xE4), 70))
            : Freeze(new LinearGradientBrush(new GradientStopCollection { new(t.Glow, 0), new(t.Mid, 0.55), new(t.Deep, 1) }, 70));
        var g = new Grid();
        var nav = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 16, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        var home = new StackPanel();
        home.Children.Add(new TextBlock { Text = S.T("Inicio"), FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = ink });
        home.Children.Add(new Border { Height = 2, CornerRadius = new CornerRadius(1), Background = accent, Margin = new Thickness(0, 3, 0, 0) });
        nav.Children.Add(home);
        nav.Children.Add(new TextBlock { Text = S.T("Biblioteca"), FontSize = 12, Foreground = ink, Opacity = 0.6, Margin = new Thickness(16, 0, 0, 0) });
        nav.Children.Add(new TextBlock { Text = S.T("Buscar"), FontSize = 12, Foreground = ink, Opacity = 0.6, Margin = new Thickness(16, 0, 0, 0) });
        g.Children.Add(nav);
        var title = new StackPanel { Margin = new Thickness(18, 50, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        title.Children.Add(new TextBlock { Text = S.T("Tu juego"), FontSize = 20, FontWeight = FontWeights.Bold, Foreground = ink });
        title.Children.Add(new TextBlock { Text = S.T("Jugado hace 2 días"), FontSize = 11, Foreground = ink, Opacity = 0.65, Margin = new Thickness(0, 2, 0, 0) });
        g.Children.Add(title);
        var (count, w, h) = _c.Layout switch
        {
            "compact" => (7, 38.0, 57.0),
            "large" => (4, 64.0, 96.0),
            "wide" => (3, 96.0, 54.0),
            _ => (5, 48.0, 72.0)
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 0, 0, 18), VerticalAlignment = VerticalAlignment.Bottom };
        for (int i = 0; i < count; i++)
        {
            var color = Catalog.Hex(Catalog.CoverColors[i % Catalog.CoverColors.Length]);
            row.Children.Add(new Border
            {
                Width = w, Height = h, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 8, 0),
                Background = Freeze(new LinearGradientBrush(color, Color.FromRgb((byte)(color.R * 0.35), (byte)(color.G * 0.35), (byte)(color.B * 0.35)), 70)),
                BorderBrush = i == 0 ? accent : null, BorderThickness = new Thickness(i == 0 ? 2.5 : 0)
            });
        }
        g.Children.Add(row);
        g.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(9), Background = Freeze(new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0))), Padding = new Thickness(9, 3, 9, 3),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 10, 10, 0),
            Child = new TextBlock { Text = S.T("Vista previa"), FontSize = 11, FontWeight = FontWeights.SemiBold }
        });
        return new Border
        {
            Height = 230, CornerRadius = new CornerRadius(18), Background = bg, ClipToBounds = true,
            BorderBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x24, 0xFF, 0xFF, 0xFF))), BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Top, Child = g
        };
    }

    private static readonly string[] Stages =
    {
        "Comprobando el sistema", "Preparando el paquete", "Instalando Churrion", "Creando accesos directos", "Aplicando tu personalización"
    };

    private static readonly double[] StageWeight = { 0.04, 0.14, 0.68, 0.08, 0.06 };

    private double Overall()
    {
        double sum = 0;
        for (int i = 0; i < _stage && i < StageWeight.Length; i++) sum += StageWeight[i];
        if (_stage < StageWeight.Length) sum += StageWeight[_stage] * Math.Clamp(_stageProgress, 0, 1);
        return _aumid != null ? 1 : Math.Clamp(sum, 0, 1);
    }

    private TextBlock? _percent;
    private TextBlock? _countdownText;
    private ScaleTransform? _bar;
    private StackPanel? _stageList;

    private int BuildProgress()
    {
        var body = new StackPanel();
        var head = new Grid();
        head.Children.Add(Logo(48));
        _percent = new TextBlock { FontSize = 36, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        head.Children.Add(_percent);
        body.Children.Add(head);
        _bar = new ScaleTransform(0, 1);
        var track = new Grid { Height = 10, Margin = new Thickness(0, 26, 0, 22) };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(5), Background = Freeze(new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF))) });
        track.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(5), RenderTransform = _bar,
            Background = Freeze(new LinearGradientBrush(Brand, Color.FromRgb(0xE8, 0x6A, 0x3A), 0))
        });
        body.Children.Add(track);
        _stageList = new StackPanel();
        body.Children.Add(_stageList);
        _page.Children.Add(Card(780, body, 96));
        UpdateProgress();

        if (_aumid != null || _error != null)
        {
            var done = new StackPanel();
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bool ok = _error == null;
            row.Children.Add(new Border
            {
                Width = 54, Height = 54, CornerRadius = new CornerRadius(27), VerticalAlignment = VerticalAlignment.Center,
                Background = ok ? BrandBrush : Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x5A, 0x5F))),
                Child = new TextBlock { Text = ok ? "\uE73E" : "\uE711", FontFamily = IconFont, FontSize = 22, Foreground = Ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
            });
            var texts = new StackPanel { Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(Text(ok ? S.T("Churrion está listo") : S.T("No se pudo instalar"), 22, FontWeights.Bold));
            _countdownText = Text(ok ? (_countdown != null ? S.F("Abriendo Churrion en {0} s…", _seconds) : S.F("Versión {0}", SetupEngine.Version)) : _error!, 14, null, 0.65, new Thickness(0, 4, 0, 0));
            texts.Children.Add(_countdownText);
            Grid.SetColumn(texts, 1);
            row.Children.Add(texts);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            int primary;
            if (ok)
            {
                buttons.Children.Add(Btn(S.T("Cerrar"), false, Close));
                primary = _focus.Count;
                buttons.Children.Add(Btn(_countdown != null ? S.T("Jugar ahora") : S.T("Jugar"), true, PlayAndClose));
            }
            else
            {
                buttons.Children.Add(Btn(S.T("Cerrar"), false, Close));
                primary = _focus.Count;
                buttons.Children.Add(Btn(S.T("Reintentar"), true, StartInstall));
            }
            Grid.SetColumn(buttons, 2);
            row.Children.Add(buttons);
            done.Children.Add(row);
            if (ok) done.Children.Add(Text(S.T("Para usarlo como inicio del modo pantalla completa, ve a Configuración › Juegos › Experiencia de pantalla completa y elige Churrion."), 14, null, 0.62, new Thickness(72, 16, 0, 0)));
            var card = Card(780, done, 0, VerticalAlignment.Bottom);
            card.Margin = new Thickness(0, 0, 0, 56);
            card.Padding = new Thickness(30, 24, 30, 24);
            _page.Children.Add(card);
            return primary;
        }
        return 0;
    }

    private void UpdateProgress()
    {
        if (_percent == null || _bar == null || _stageList == null) return;
        double overall = Overall();
        _percent.Text = $"{Math.Round(overall * 100)} %";
        _bar.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(overall, TimeSpan.FromMilliseconds(220)));
        _stageList.Children.Clear();
        for (int i = 0; i < Stages.Length; i++)
        {
            bool done = _aumid != null || i < _stage;
            bool current = !done && i == _stage && _error == null;
            bool failed = _error != null && i == _stage;
            var row = new StackPanel { Orientation = Orientation.Horizontal, Height = 36, Opacity = done || current || failed ? 1 : 0.38 };
            row.Children.Add(new TextBlock
            {
                Text = done ? "\uE73E" : failed ? "\uE711" : current ? "\uE712" : "", FontFamily = IconFont, FontSize = 14, Width = 26,
                Foreground = failed ? Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0x5A, 0x5F))) : BrandBrush, VerticalAlignment = VerticalAlignment.Center
            });
            row.Children.Add(new TextBlock { Text = S.T(Stages[i]), FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) });
            _stageList.Children.Add(row);
        }
    }

    private async void StartInstall()
    {
        if (_busy) return;
        _busy = true;
        _error = null;
        _aumid = null;
        _stage = 0;
        _stageProgress = 0;
        _step = 3;
        Build();
        try
        {
            _aumid = await SetupEngine.InstallAsync(_c, (stage, p) => Dispatcher.BeginInvoke(() =>
            {
                _stage = stage;
                _stageProgress = p;
                UpdateProgress();
            }));
        }
        catch (Exception e)
        {
            _error = e.Message;
        }
        _busy = false;
        if (_aumid != null && _c.LaunchWhenDone)
        {
            _seconds = 5;
            _countdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            HookCountdown();
        }
        Build();
        _countdown?.Start();
    }

    private void HookCountdown()
    {
        if (_countdown == null) return;
        _countdown.Tick += (_, _) =>
        {
            _seconds--;
            if (_seconds <= 0) { PlayAndClose(); return; }
            if (_countdownText != null) _countdownText.Text = S.F("Abriendo Churrion en {0} s…", _seconds);
        };
    }

    private void PlayAndClose()
    {
        _countdown?.Stop();
        if (_aumid != null)
        {
            try { SetupEngine.Launch(_aumid); } catch { }
        }
        Close();
    }

    private void Go(int step)
    {
        if (_busy) return;
        _step = step;
        Build();
    }

    private void UpdateFocus(bool hover)
    {
        for (int i = 0; i < _focus.Count; i++)
        {
            var f = _focus[i];
            bool on = i == _fi;
            f.El.BorderBrush = on ? BrandBrush : Brushes.Transparent;
            if (f.Hover != null) f.El.Background = on ? f.Hover : f.Rest;
            if (f.El.RenderTransform is ScaleTransform st)
            {
                var a = new DoubleAnimation(on ? 1.04 : 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                st.BeginAnimation(ScaleTransform.ScaleXProperty, a);
                st.BeginAnimation(ScaleTransform.ScaleYProperty, a);
            }
        }
    }

    private void Move(int dx, int dy)
    {
        if (_focus.Count == 0) return;
        Point Center(FrameworkElement e)
        {
            try { return e.TranslatePoint(new Point(e.ActualWidth / 2, e.ActualHeight / 2), _canvas); }
            catch (InvalidOperationException) { return new Point(); }
        }
        var cur = Center(_focus[_fi].El);
        int best = -1;
        double bestScore = double.MaxValue;
        for (int i = 0; i < _focus.Count; i++)
        {
            if (i == _fi) continue;
            var c = Center(_focus[i].El);
            double vx = c.X - cur.X, vy = c.Y - cur.Y;
            double primary = dx != 0 ? vx * dx : vy * dy;
            if (primary <= 4) continue;
            double secondary = dx != 0 ? Math.Abs(vy) : Math.Abs(vx);
            double score = primary + secondary * 2.5;
            if (score < bestScore) { bestScore = score; best = i; }
        }
        if (best < 0) return;
        _fi = best;
        UpdateFocus(false);
    }

    private void ActivateFocused()
    {
        if (_fi >= 0 && _fi < _focus.Count) _focus[_fi].Activate?.Invoke();
    }

    private void PrimaryAction()
    {
        var p = _focus.LastOrDefault(f => f.Primary);
        p?.Activate?.Invoke();
    }

    private void Back()
    {
        if (_busy) return;
        if (_step == 0) Close();
        else if (_step == 3) { if (_aumid != null || _error != null) Close(); }
        else Go(_step - 1);
    }

    private void OnPad(PadButton b)
    {
        if (!IsActive) return;
        Handle(b);
    }

    private void Handle(PadButton b)
    {
        switch (b)
        {
            case PadButton.Up: Move(0, -1); break;
            case PadButton.Down: Move(0, 1); break;
            case PadButton.Left: Move(-1, 0); break;
            case PadButton.Right: Move(1, 0); break;
            case PadButton.A: ActivateFocused(); break;
            case PadButton.B: Back(); break;
            case PadButton.Start: PrimaryAction(); break;
        }
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        PadButton? b = e.Key switch
        {
            Key.Up => PadButton.Up,
            Key.Down => PadButton.Down,
            Key.Left => PadButton.Left,
            Key.Right => PadButton.Right,
            Key.Enter or Key.Space => PadButton.A,
            Key.Escape or Key.Back => PadButton.B,
            _ => null
        };
        if (b is not { } button) return;
        e.Handled = true;
        Handle(button);
    }
}
