using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HandheldLauncher.Controls;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private void BuildCustomizeItems(List<MenuEntry> items)
    {
        var s = _settings;
        var baseLayout = CardLayout.Get(s.Layout);
        double gap = s.CardGap ?? baseLayout.Gap;

        BuildCustomProfilesSection(items);
        items.Add(MenuEntry.Header(L.T("Estilo")));
        items.Add(new("\uE790", L.T("Tema"), $"◀  {ThemeService.Current.Name}  ▶", () => BuildMenu(MenuPage.Themes, label: ThemeService.Current.Name))
        {
            Adjust = d => CycleTheme(d), IsLink = true, Preview = "all"
        });
        items.Add(new(_settings.LightMode ? "\uE706" : "\uE708", L.T("Modo"), $"◀  {(_settings.LightMode ? L.T("Claro") : L.T("Oscuro"))}  ▶", () => ToggleLightMode())
        {
            Adjust = _ => ToggleLightMode(), Preview = "all"
        });
        items.Add(new("\uE7E6", L.T("Color de acento"), $"◀  {Customization.AccentName(s.Accent)}  ▶", () => CycleAccent(1))
        {
            Adjust = CycleAccent, Preview = "row"
        });
        items.Add(new("\uE71A", L.T("Esquinas"), $"◀  {Customization.Name(Customization.Corners, s.Corners)}  ▶", () => CycleCorners(1))
        {
            Adjust = CycleCorners, Preview = "row"
        });
        items.Add(new("\uE8D2", L.T("Tamaño del texto"), $"◀  {Customization.Name(Customization.TextSizes, s.TextSize)}  ▶", () => CycleTextSize(1))
        {
            Adjust = CycleTextSize, Preview = "top"
        });
        items.Add(new("\uE727", L.T("Opacidad de los paneles"), $"{Math.Round(s.GlassOpacity * 100)} %", () => { })
        {
            Adjust = d => SetGlassOpacity(s.GlassOpacity + d * Customization.GlassStep),
            SetBar = f => SetGlassOpacity(Customization.MinGlass + f * (1 - Customization.MinGlass)),
            Bar = (s.GlassOpacity - Customization.MinGlass) / (1 - Customization.MinGlass),
            Preview = "top"
        });
        items.Add(new("\uE7B3", L.T("Desenfoque tras los menús"), YesNo(s.BlurMenus), () => ToggleBlurMenus())
        {
            Adjust = _ => ToggleBlurMenus()
        });

        items.Add(ResetSectionItem("Estilo"));
        items.Add(MenuEntry.Header(L.T("Juegos")));
        items.Add(new(_layout.Icon, L.T("Diseño de inicio"), $"◀  {_layout.Label}  ▶", () => CycleLayout(1))
        {
            Adjust = d => CycleLayout(d), Preview = "row"
        });
        items.Add(new("\uE740", L.T("Tamaño de los juegos"), $"{Math.Round(s.CardScale * 100)} %", () => { })
        {
            Adjust = d => SetCardScale(s.CardScale + d * Customization.ScaleStep),
            SetBar = f => SetCardScale(Customization.MinScale + f * (Customization.MaxScale - Customization.MinScale)),
            Bar = (s.CardScale - Customization.MinScale) / (Customization.MaxScale - Customization.MinScale),
            Preview = "row"
        });
        items.Add(new("\uE7FB", L.T("Espacio entre juegos"), $"{gap:0} px", () => { })
        {
            Adjust = d => SetCardGap(gap + d * Customization.GapStep),
            SetBar = f => SetCardGap(Customization.MinGap + f * (Customization.MaxGap - Customization.MinGap)),
            Bar = (gap - Customization.MinGap) / (Customization.MaxGap - Customization.MinGap),
            Preview = "row"
        });
        items.Add(new("\uE8A0", L.T("Posición de los juegos"), $"◀  {RowPositionLabel}  ▶", () => CycleRowPosition(1))
        {
            Adjust = d => CycleRowPosition(d), Preview = "row"
        });
        items.Add(new("\uE74A", L.T("Altura de los juegos"), LiftLabel(s.RowLift), () => { })
        {
            Adjust = d => SetRowLift(s.RowLift + d * Customization.LiftStep),
            SetBar = f => SetRowLift(-Customization.MaxLift + f * 2 * Customization.MaxLift),
            Bar = (s.RowLift + Customization.MaxLift) / (2 * Customization.MaxLift),
            Preview = "row"
        });
        items.Add(new("\uE8E4", L.T("Título de la fila"), $"◀  {Customization.Name(Customization.RowHeaderModes, s.RowHeaderAlign)}  ▶", () => CycleRowHeader(1))
        {
            Adjust = CycleRowHeader, Preview = "row"
        });
        items.Add(new("\uE8B3", L.T("Animación del juego elegido"), $"◀  {Customization.Name(Customization.FocusStyles, s.CarouselFocus)}  ▶", () => CycleFocus(1))
        {
            Adjust = CycleFocus, Preview = "row"
        });
        items.Add(new("\uE8AB", L.T("Animación al desplazar"), $"◀  {Customization.Name(Customization.ScrollStyles, s.CarouselScroll)}  ▶", () => CycleScroll(1))
        {
            Adjust = CycleScroll, Preview = "row"
        });
        items.Add(new("\uE8C1", L.T("Nombre bajo la portada"), $"◀  {Customization.Name(Customization.CardTitleModes, Customization.Titles(s))}  ▶", () => CycleCardTitles(1))
        {
            Adjust = CycleCardTitles, Preview = "row"
        });
        if (Customization.Titles(s) == "all")
        {
            items.Add(new("\uE8E4", L.T("Alineación del nombre"), $"◀  {Customization.Name(Customization.TitleAligns, s.CardTitleAlign)}  ▶", () => CycleTitleAlign(1))
            {
                Adjust = CycleTitleAlign, Preview = "row"
            });
            items.Add(new("\uE8DD", L.T("Grosor del nombre"), $"◀  {Customization.Name(Customization.TitleWeights, s.CardTitleWeight)}  ▶", () => CycleTitleWeight(1))
            {
                Adjust = CycleTitleWeight, Preview = "row"
            });
            double ts = Customization.TitleSize(s);
            items.Add(new("\uE8E9", L.T("Tamaño del nombre"), $"{ts:0} pt", () => { })
            {
                Adjust = d => SetTitleSize(ts + d),
                SetBar = f => SetTitleSize(Customization.MinTitle + f * (Customization.MaxTitle - Customization.MinTitle)),
                Bar = (ts - Customization.MinTitle) / (Customization.MaxTitle - Customization.MinTitle),
                Preview = "row"
            });
        }
        items.Add(new("\uE8FD", L.T("Juegos en Inicio"), $"◀  {HomeLimitLabel(s.HomeLimit)}  ▶", () => CycleHomeLimit(1))
        {
            Adjust = CycleHomeLimit, Preview = "row"
        });
        items.Add(new("\uE895", L.T("Carrusel infinito"), s.HomeLimit == 0 ? YesNo(s.InfiniteRow) : L.T("Solo con «Todos»"), () => ToggleInfiniteRow())
        {
            Adjust = _ => ToggleInfiniteRow(), Preview = "row"
        });
        items.Add(new("\uE719", L.T("Tiendas bajo los juegos"), YesNo(s.ShelfStores), () => ToggleShelf(x => x.ShelfStores = !x.ShelfStores, "Tiendas bajo los juegos"))
        {
            Adjust = _ => ToggleShelf(x => x.ShelfStores = !x.ShelfStores, "Tiendas bajo los juegos")
        });
        items.Add(new("\uE71D", L.T("Apps bajo los juegos"), YesNo(s.ShelfApps), () => ToggleShelf(x => x.ShelfApps = !x.ShelfApps, "Apps bajo los juegos"))
        {
            Adjust = _ => ToggleShelf(x => x.ShelfApps = !x.ShelfApps, "Apps bajo los juegos")
        });
        items.Add(new("\uE7C9", L.T("Borde en el juego seleccionado"), YesNo(s.CardRing), () => ToggleCustom(x => x.CardRing = !x.CardRing, "Borde en el juego seleccionado"))
        {
            Adjust = _ => ToggleCustom(x => x.CardRing = !x.CardRing, "Borde en el juego seleccionado"), Preview = "row"
        });
        items.Add(new("\uE7FB", L.T("Borde fino en las portadas"), YesNo(s.CardEdge), () => ToggleCustom(x => x.CardEdge = !x.CardEdge, "Borde fino en las portadas"))
        {
            Adjust = _ => ToggleCustom(x => x.CardEdge = !x.CardEdge, "Borde fino en las portadas"), Preview = "row"
        });
        items.Add(new("\uE7BF", L.T("Icono de la tienda en la portada"), s.ShowStoreBadge ? L.T("Mostrar") : L.T("Ocultar"), () => ToggleCustom(x => x.ShowStoreBadge = !x.ShowStoreBadge, "Icono de la tienda en la portada"))
        {
            Adjust = _ => ToggleCustom(x => x.ShowStoreBadge = !x.ShowStoreBadge, "Icono de la tienda en la portada"), Preview = "row"
        });
        items.Add(new("\uE719", L.T("Icono de la tienda junto al nombre"), s.ShowStoreTag ? L.T("Mostrar") : L.T("Ocultar"), () => ToggleStoreTag())
        {
            Adjust = _ => ToggleStoreTag(), Preview = "info"
        });
        double gs = Customization.GridScale(s);
        items.Add(new("\uE80A", L.T("Tamaño en Por instalar"), L.F("{0} %  ·  {1} por fila", Math.Round(gs * 100), Customization.GridColumns(s)), () => { })
        {
            Adjust = d => SetGridScale(gs + d * Customization.GridStep),
            SetBar = f => SetGridScale(Customization.MinGrid + f * (Customization.MaxGrid - Customization.MinGrid)),
            Bar = (gs - Customization.MinGrid) / (Customization.MaxGrid - Customization.MinGrid),
            Preview = "grid"
        });

        items.Add(ResetSectionItem("Juegos"));
        items.Add(MenuEntry.Header(L.T("Ficha del juego")));
        items.Add(new("\uE8D2", L.T("Título en Inicio"), $"◀  {HomeTitleLabel}  ▶", () => CycleHomeTitle(1))
        {
            Adjust = CycleHomeTitle, Preview = "info"
        });
        items.Add(new("\uE8A9", L.T("Ficha en Inicio"), $"◀  {Customization.Name(Customization.InfoStyles, s.InfoStyle)}  ▶", () => CycleInfoStyle(1))
        {
            Adjust = CycleInfoStyle, Preview = "info"
        });
        items.Add(new("\uE8E4", L.T("Posición del título y la ficha"), $"◀  {Customization.Name(Customization.InfoAligns, s.InfoAlign)}  ▶", () => CycleInfoAlign(1))
        {
            Adjust = CycleInfoAlign, Preview = "info"
        });
        items.Add(new("\uE8A1", L.T("Ficha al abrir un juego"), $"◀  {Customization.Name(Customization.DetailsStyles, s.DetailsStyle)}  ▶", () => CycleDetailsStyle(1))
        {
            Adjust = CycleDetailsStyle, Preview = "details"
        });

        items.Add(ResetSectionItem("Ficha del juego"));
        items.Add(MenuEntry.Header(L.T("Fondo")));
        items.Add(new("\uE91B", L.T("Fondo"), $"◀  {Customization.Name(Customization.Backgrounds, s.Background)}  ▶", () => CycleBackground(1))
        {
            Adjust = CycleBackground, Preview = "bg"
        });
        items.Add(new("\uE8B1", L.T("Transición del fondo"), $"◀  {Customization.Name(Customization.HeroTransitions, s.HeroTransition)}  ▶", () => CycleHeroTransition(1))
        {
            Adjust = CycleHeroTransition, Preview = "bg"
        });
        if (s.Background != "theme")
            items.Add(new("\uE740", L.T("Posición del fondo"), $"◀  {Customization.Name(Customization.HeroPositions, s.HeroPosition)}  ▶", () => CycleHeroPosition(1))
            {
                Adjust = CycleHeroPosition, Preview = "bg"
            });
        items.Add(new("\uE706", L.T("Oscurecer fondo"), $"{Math.Round(s.BackgroundDim * 100)} %", () => { })
        {
            Adjust = d => SetBackgroundDim(s.BackgroundDim + d * Customization.DimStep),
            SetBar = f => SetBackgroundDim(f * Customization.MaxDim),
            Bar = s.BackgroundDim / Customization.MaxDim,
            Preview = "bg"
        });

        items.Add(ResetSectionItem("Fondo"));
        items.Add(MenuEntry.Header(L.T("Barra superior")));
        int shown = Customization.TopIcons.Count(t => !s.HiddenTopIcons.Contains(t.Id));
        items.Add(new("\uE8A1", L.T("Iconos de la barra superior"), L.F("{0} de {1}", shown, Customization.TopIcons.Length),
            () => BuildMenu(MenuPage.TopIcons)) { IsLink = true, Preview = "top" });
        items.Add(new("\uE823", L.T("Formato de hora"), $"◀  {Customization.Name(Customization.ClockFormats, s.ClockFormat)}  ▶", () => CycleClock(1))
        {
            Adjust = CycleClock, Preview = "top"
        });
        items.Add(new("\uE83F", L.T("Porcentaje de batería"), s.ShowBatteryPercent ? L.T("Mostrar") : L.T("Ocultar"), () => ToggleCustom(x => x.ShowBatteryPercent = !x.ShowBatteryPercent, "Porcentaje de batería"))
        {
            Adjust = _ => ToggleCustom(x => x.ShowBatteryPercent = !x.ShowBatteryPercent, "Porcentaje de batería"), Preview = "top"
        });

        items.Add(ResetSectionItem("Barra superior"));
        items.Add(MenuEntry.Header(L.T("Comportamiento")));
        items.Add(new("\uE768", L.T("Al pulsar A en un juego"), $"◀  {(s.PlayDetails ? L.T("Ver ficha") : L.T("Jugar al momento"))}  ▶", () => TogglePlayDetails())
        {
            Adjust = _ => TogglePlayDetails()
        });
        items.Add(new("\uE7FC", L.T("Guía de botones"), s.ShowHints ? L.T("Mostrar") : L.T("Ocultar"), () => ToggleCustom(x => x.ShowHints = !x.ShowHints, "Guía de botones"))
        {
            Adjust = _ => ToggleCustom(x => x.ShowHints = !x.ShowHints, "Guía de botones"), Preview = "hints"
        });
        items.Add(new("\uE916", L.T("Movimiento reducido"), YesNo(s.ReducedMotion), () => ToggleReducedMotion())
        {
            Adjust = _ => ToggleReducedMotion(), Preview = "all"
        });
        items.Add(new("\uE7FC", L.T("Vibración del mando"), YesNo(s.Rumble), () => ToggleCustom(x => x.Rumble = !x.Rumble, "Vibración del mando"))
        {
            Adjust = _ => ToggleCustom(x => x.Rumble = !x.Rumble, "Vibración del mando")
        });
        items.Add(new("\uE7F8", L.T("Salvapantallas"), SaverLabel(s.ScreenSaverMinutes), () => CycleSaver(1))
        {
            Adjust = CycleSaver
        });

        items.Add(ResetSectionItem("Comportamiento"));

        items.Add(new("\uE777", L.T("Restablecer personalización"), "", () =>
            AskConfirm("resetcustom", "\uE777", L.T("¿Restablecer la personalización?"),
                L.T("Se recuperan el diseño, el tamaño, las esquinas, el fondo y los colores originales del tema."),
                L.T("Restablecer"), ResetCustomization, allowSkip: false)) { Standalone = true, Preview = "all" });
    }

    private bool _previewFitHooked;

    private void FitMenuPreview()
    {
        double cw = ContentRoot.ActualWidth, ch = ContentRoot.ActualHeight, w = MenuPreview.ActualWidth;
        if (cw < 1 || ch < 1 || w < 4) return;
        double edge = MenuPreview.BorderThickness.Top + MenuPreview.BorderThickness.Bottom;
        double h = Math.Round((w - edge) * ch / cw + edge);
        if (Math.Abs(MenuPreview.Height - h) > 0.5) MenuPreview.Height = h;
    }

    private void ShowMenuPreview(bool on)
    {
        if (!_previewFitHooked)
        {
            _previewFitHooked = true;
            MenuPreview.SizeChanged += (_, e) => { if (e.WidthChanged) FitMenuPreview(); };
            ContentRoot.SizeChanged += (_, _) => FitMenuPreview();
        }
        if (on)
        {
            if (MenuPreviewView.Fill == null)
                MenuPreviewView.Fill = new VisualBrush(ContentRoot) { Stretch = Stretch.Uniform };
            MenuPreview.Visibility = Visibility.Visible;
            Dispatcher.BeginInvoke(FitMenuPreview, System.Windows.Threading.DispatcherPriority.Loaded);
            if (!Customization.ReducedMotion && MenuPreviewDot.HasAnimatedProperties == false)
                MenuPreviewDot.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, 0.25, Motion.T(900))
                {
                    AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
                });
        }
        else
        {
            MenuPreview.Visibility = Visibility.Collapsed;
            MenuPreviewView.Fill = null;
            MenuSketch.Children.Clear();
            MenuPreviewDot.BeginAnimation(OpacityProperty, null);
            MenuPreviewMark.BeginAnimation(OpacityProperty, null);
            MenuPreviewMark.Opacity = 0;
        }
    }

    private void MenuList_SelectionChanged(object sender, SelectionChangedEventArgs e) => QueueMenuPreviewMark();

    private void QueueMenuPreviewMark()
    {
        if (MenuPreview.Visibility != Visibility.Visible) return;
        Dispatcher.BeginInvoke(UpdateMenuPreviewMark, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void UpdateMenuPreviewMark()
    {
        if (MenuPreview.Visibility != Visibility.Visible) return;
        var key = (MenuList.SelectedItem as MenuEntry)?.Preview ?? _page switch
        {
            MenuPage.Themes => "all",
            MenuPage.TopIcons => "top",
            _ => null
        };
        MenuPreviewCaption.Text = key switch
        {
            "row" => L.T("En directo · Fila de juegos"),
            "top" => L.T("En directo · Barra superior"),
            "hints" => L.T("En directo · Guía de botones"),
            "bg" => L.T("En directo · Fondo"),
            "info" => L.T("En directo · Ficha del juego"),
            "details" => L.F("Vista previa · {0}", Customization.Name(Customization.DetailsStyles, DetailsStyle)),
            "grid" => L.T("Se ve en Por instalar"),
            "all" => L.T("En directo"),
            _ => L.T("No cambia nada en pantalla")
        };
        FrameworkElement? target = key switch
        {
            "row" => RowsHost,
            "top" => TopBar,
            "hints" => HintBar,
            "info" => InfoPanel,
            "bg" or "all" => ContentRoot,
            _ => null
        };
        bool sketch = key == "details";
        MenuSketchHost.Visibility = sketch ? Visibility.Visible : Visibility.Collapsed;
        MenuPreviewView.Visibility = sketch ? Visibility.Hidden : Visibility.Visible;
        if (sketch) BuildDetailsSketch();
        double cw = ContentRoot.ActualWidth, ch = ContentRoot.ActualHeight;
        double pw = MenuPreviewView.ActualWidth, ph = MenuPreviewView.ActualHeight;
        var motion = !Customization.ReducedMotion;
        if (target == null || !target.IsVisible || cw < 1 || ch < 1 || pw < 1 || ph < 1)
        {
            MenuPreviewMark.BeginAnimation(OpacityProperty, null);
            MenuPreviewMark.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, Motion.T(motion ? 160 : 1)));
            return;
        }
        Rect r;
        try
        {
            r = target == ContentRoot
                ? new Rect(0, 0, cw, ch)
                : target.TransformToAncestor(ContentRoot).TransformBounds(new Rect(target.RenderSize));
        }
        catch (InvalidOperationException) { return; }
        double k = Math.Min(pw / cw, ph / ch), ox = (pw - cw * k) / 2, oy = (ph - ch * k) / 2;
        double x = Math.Max(3, ox + r.X * k - 4), y = Math.Max(3, oy + r.Y * k - 4);
        double w = Math.Min(pw - 3 - x, r.Width * k + 8), h = Math.Min(ph - 3 - y, r.Height * k + 8);
        if (w < 8 || h < 8) return;

        var dur = Motion.T(motion ? 240 : 1);
        System.Windows.Media.Animation.DoubleAnimation To(double v) =>
            new(v, dur) { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut } };
        bool hidden = MenuPreviewMark.Opacity < 0.05;
        if (hidden)
        {
            Canvas.SetLeft(MenuPreviewMark, x);
            Canvas.SetTop(MenuPreviewMark, y);
            MenuPreviewMark.Width = w;
            MenuPreviewMark.Height = h;
        }
        MenuPreviewMark.BeginAnimation(Canvas.LeftProperty, To(x));
        MenuPreviewMark.BeginAnimation(Canvas.TopProperty, To(y));
        MenuPreviewMark.BeginAnimation(WidthProperty, To(w));
        MenuPreviewMark.BeginAnimation(HeightProperty, To(h));
        MenuPreviewMark.BeginAnimation(OpacityProperty, motion
            ? new System.Windows.Media.Animation.DoubleAnimation(1, 0.45, Motion.T(800)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever }
            : new System.Windows.Media.Animation.DoubleAnimation(1, Motion.T(1)));
    }

    private void BuildTopIconItems(List<MenuEntry> items)
    {
        foreach (var (id, icon, name) in Customization.TopIcons)
        {
            bool visible = !_settings.HiddenTopIcons.Contains(id);
            var key = id;
            var label = name;
            items.Add(new(icon, L.T(name), visible ? L.T("Mostrar") : L.T("Ocultar"), () => ToggleTopIcon(key, label))
            {
                Adjust = _ => ToggleTopIcon(key, label)
            });
        }
        items.Add(MenuEntry.Header(L.T("Siempre visibles")));
        items.Add(new("\uE896", L.T("Descargas"), L.T("Solo al descargar"), () => { }));
    }

    private void ToggleTopIcon(string id, string label)
    {
        if (!_settings.HiddenTopIcons.Remove(id)) _settings.HiddenTopIcons.Add(id);
        SettingsService.Save(_settings);
        ApplyTopIcons();
        BuildMenu(MenuPage.TopIcons, label: L.T(label));
    }

    private void ApplyTopIcons()
    {
        var hidden = _settings.HiddenTopIcons;
        Visibility V(string id) => hidden.Contains(id) ? Visibility.Collapsed : Visibility.Visible;
        TopWifi.Visibility = V("wifi");
        UpdateConnectivityUi();
        UpdatePadUi();
        TopPerf.Visibility = SystemStatus.Battery().HasBattery ? V("perf") : Visibility.Collapsed;
        TopProfile.Visibility = V("profile");
        TopPower.Visibility = V("power");
        ClockText.Visibility = V("clock");
        ClockDivider.Visibility = V("clock");
        UpdateTopBarVisibility();
        if (_topFocus is int f && !_topIcons[f].IsVisible) FocusTop(f);
        ScheduleGlass();
    }

    private void CycleScroll(int dir)
    {
        _settings.CarouselScroll = Customization.Cycle(Customization.ScrollStyles, _settings.CarouselScroll, dir);
        SaveCustom("Animación al desplazar");
        ActiveRow.Move(dir > 0 ? 1 : -1);
    }

    private void CycleFocus(int dir)
    {
        _settings.CarouselFocus = Customization.Cycle(Customization.FocusStyles, _settings.CarouselFocus, dir);
        SaveCustom("Animación del juego elegido");
        foreach (var info in _rows) info.Row.Rebuild();
        UpdateCovers();
    }

    private void SetGridScale(double value)
    {
        value = Math.Round(Math.Clamp(value, Customization.MinGrid, Customization.MaxGrid) / Customization.GridStep) * Customization.GridStep;
        if (Math.Abs(value - _settings.GridCardScale) < 0.001) return;
        _settings.GridCardScale = value;
        SaveCustom("Tamaño en Por instalar");
        if (_gridOpen) RefreshGrid(_gridIndex);
    }

    private void CycleTitleWeight(int dir)
    {
        _settings.CardTitleWeight = Customization.Cycle(Customization.TitleWeights, _settings.CardTitleWeight, dir);
        SaveCustom("Grosor del nombre");
    }

    private void CycleTitleAlign(int dir)
    {
        _settings.CardTitleAlign = Customization.Cycle(Customization.TitleAligns, _settings.CardTitleAlign, dir);
        SaveCustom("Alineación del nombre");
    }

    private void SetTitleSize(double value)
    {
        value = Math.Round(Math.Clamp(value, Customization.MinTitle, Customization.MaxTitle));
        if (Math.Abs(value - _settings.CardTitleSize) < 0.5) return;
        _settings.CardTitleSize = value;
        SaveCustom("Tamaño del nombre", layout: true);
    }

    private void CycleCardTitles(int dir)
    {
        _settings.CardTitles = Customization.Cycle(Customization.CardTitleModes, Customization.Titles(_settings), dir);
        SaveCustom("Nombre bajo la portada", layout: true);
        foreach (var info in _rows) info.Row.Rebuild();
    }

    private void CycleRowHeader(int dir)
    {
        _settings.RowHeaderAlign = Customization.Cycle(Customization.RowHeaderModes, _settings.RowHeaderAlign, dir);
        SaveCustom("Título de la fila");
    }

    private static string LiftLabel(double lift) => lift switch
    {
        > 0 => L.F("{0} px más arriba", lift),
        < 0 => L.F("{0} px más abajo", -lift),
        _ => L.T("Sin ajuste")
    };

    private void SetRowLift(double value)
    {
        value = Math.Round(Math.Clamp(value, -Customization.MaxLift, Customization.MaxLift) / Customization.LiftStep) * Customization.LiftStep;
        if (Math.Abs(value - _settings.RowLift) < 0.5) return;
        _settings.RowLift = value;
        SaveCustom("Altura de los juegos");
    }

    private void TogglePlayDetails()
    {
        _settings.PlayDetails = !_settings.PlayDetails;
        SaveCustom("Al pulsar A en un juego");
    }

    private void SetGlassOpacity(double value)
    {
        value = Math.Round(Math.Clamp(value, Customization.MinGlass, 1) / Customization.GlassStep) * Customization.GlassStep;
        if (Math.Abs(value - _settings.GlassOpacity) < 0.001) return;
        _settings.GlassOpacity = value;
        ThemeService.PanelOpacity = value;
        ThemeService.Apply(_settings.Theme);
        UpdateTopUi();
        SaveCustom("Opacidad de los paneles");
    }

    private void ToggleReducedMotion()
    {
        _settings.ReducedMotion = !_settings.ReducedMotion;
        SaveCustom("Movimiento reducido");
        foreach (var info in _rows) info.Row.Rebuild();
        if (_settings.ReducedMotion) ShowToast(L.T("Movimiento reducido activado. Al reiniciar también baja la tasa de animación a 30 fps."));
    }

    private void SaveCustom(string label, bool layout = false, bool hero = false)
    {
        SettingsService.Save(_settings);
        Customization.Apply(_settings);
        ApplyCardLayout(refresh: layout);
        if (hero) RedrawHero();
        UpdateStatusBar();
        ScheduleGlass();
        if (_menuOpen && _page is MenuPage.CatHome or MenuPage.CatLook or MenuPage.CatSystem) BuildMenu(MenuPage.Customize, label: L.T(label));
    }

    private static readonly (string Id, string Name)[] HomeTitleModes =
    {
        ("logo", "Logo del juego"),
        ("name", "Solo el nombre"),
        ("none", "Ocultar")
    };

    private string HomeTitleLabel => L.T(HomeTitleModes.FirstOrDefault(m => m.Id == _settings.HomeTitle, HomeTitleModes[0]).Name);

    private void CycleHomeTitle(int dir)
    {
        int i = Math.Max(0, Array.FindIndex(HomeTitleModes, m => m.Id == _settings.HomeTitle));
        _settings.HomeTitle = HomeTitleModes[(i + dir + HomeTitleModes.Length) % HomeTitleModes.Length].Id;
        ApplyHomeTitle();
        SaveCustom("Título en Inicio");
    }

    private static readonly int[] HomeLimits = { 0, 10, 15, 20, 30, 50 };

    private static string HomeLimitLabel(int limit) => limit == 0 ? L.T("Todos") : limit.ToString();

    private void CycleHomeLimit(int dir)
    {
        int i = Math.Max(0, Array.IndexOf(HomeLimits, _settings.HomeLimit));
        _settings.HomeLimit = HomeLimits[(i + dir + HomeLimits.Length) % HomeLimits.Length];
        ApplyView(null);
        SaveCustom("Juegos en Inicio");
    }

    private void ToggleInfiniteRow()
    {
        if (_settings.HomeLimit != 0)
        {
            ShowToast(L.T("Pon «Juegos en Inicio» en Todos para usar el carrusel infinito."));
            return;
        }
        _settings.InfiniteRow = !_settings.InfiniteRow;
        ApplyView(null);
        SaveCustom("Carrusel infinito");
    }

    private void CycleHeroTransition(int dir)
    {
        _settings.HeroTransition = Customization.Cycle(Customization.HeroTransitions, _settings.HeroTransition, dir);
        SaveCustom("Transición del fondo", hero: true);
    }

    private void ToggleBlurMenus()
    {
        _settings.BlurMenus = !_settings.BlurMenus;
        BackdropMenu.Visibility = _settings.BlurMenus ? Visibility.Visible : Visibility.Collapsed;
        if (_popupOpen) UpdatePopupBackdrop();
        SaveCustom("Desenfoque tras los menús");
    }

    private void ToggleStoreTag()
    {
        ToggleCustom(x => x.ShowStoreTag = !x.ShowStoreTag, "Icono de la tienda junto al nombre");
        if (Selected is { } g) UpdateInfoStatus(g);
    }

    private void ToggleCustom(Action<AppSettings> change, string label)
    {
        change(_settings);
        SaveCustom(label);
    }

    private void SetCardScale(double value)
    {
        value = Math.Round(Math.Clamp(value, Customization.MinScale, Customization.MaxScale) / Customization.ScaleStep) * Customization.ScaleStep;
        if (Math.Abs(value - _settings.CardScale) < 0.001) return;
        _settings.CardScale = value;
        SaveCustom("Tamaño de los juegos", layout: true);
    }

    private void SetCardGap(double value)
    {
        value = Math.Round(Math.Clamp(value, Customization.MinGap, Customization.MaxGap) / Customization.GapStep) * Customization.GapStep;
        if (_settings.CardGap is double g && Math.Abs(value - g) < 0.5) return;
        _settings.CardGap = value;
        SaveCustom("Espacio entre juegos", layout: true);
    }

    private void SetBackgroundDim(double value)
    {
        value = Math.Round(Math.Clamp(value, 0, Customization.MaxDim) / Customization.DimStep) * Customization.DimStep;
        if (Math.Abs(value - _settings.BackgroundDim) < 0.001) return;
        _settings.BackgroundDim = value;
        SaveCustom("Oscurecer fondo");
    }

    private void CycleCorners(int dir)
    {
        _settings.Corners = Customization.Cycle(Customization.Corners, _settings.Corners, dir);
        SaveCustom("Esquinas");
    }

    private void CycleTextSize(int dir)
    {
        _settings.TextSize = Customization.Cycle(Customization.TextSizes, _settings.TextSize, dir);
        ApplyTextScale();
        SaveCustom("Tamaño del texto");
    }

    private void ApplyTextScale()
    {
        double k = Customization.TextScale(_settings);
        Transform t = Math.Abs(k - 1) < 0.001 ? Transform.Identity : new ScaleTransform(k, k);
        if (!t.IsFrozen) t.Freeze();
        foreach (var e in new FrameworkElement[] { MenuPanel, PopupPanel, TopBar, NavBar, HintBar, ToastStack, TourCard })
            e.LayoutTransform = t;
        ScheduleGlass();
        Dispatcher.BeginInvoke(() =>
        {
            UpdateMenuBackdrop();
            if (_popupOpen) UpdatePopupBackdrop(layout: false);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void CycleHeroPosition(int dir)
    {
        _settings.HeroPosition = Customization.Cycle(Customization.HeroPositions, _settings.HeroPosition, dir);
        ApplyHeroPosition();
        SaveCustom("Posición del fondo");
    }

    private double _heroBase = 1;
    private Brush? _heroMask;

    private void ApplyHeroPosition()
    {
        var pos = _settings.HeroPosition;
        _heroBase = pos == "zoom" ? 1.2 : 1;
        foreach (var slot in new[] { SlotA, SlotB })
        {
            if (slot.Children[1] is Image hero) Place(hero, true);
            if (slot.Children[2] is Grid glass && glass.Children[1] is Image soft) Place(soft, false);
        }

        void Place(Image img, bool main)
        {
            _heroMask ??= img.OpacityMask;
            bool full = pos == "full";
            Grid.SetRowSpan(img, full ? 2 : 1);
            img.OpacityMask = full ? null : _heroMask;
            img.Stretch = pos == "fit" ? Stretch.Uniform : Stretch.UniformToFill;
            img.HorizontalAlignment = pos == "left" ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            img.VerticalAlignment = pos switch
            {
                "top" or "left" => VerticalAlignment.Top,
                "bottom" => VerticalAlignment.Bottom,
                _ => VerticalAlignment.Center
            };
            if (main && img.RenderTransform is ScaleTransform zoom)
            {
                zoom.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                zoom.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                zoom.ScaleX = zoom.ScaleY = _heroBase;
            }
            else if (!main)
            {
                img.RenderTransformOrigin = new Point(0.5, 0.4);
                img.RenderTransform = new ScaleTransform(_heroBase, _heroBase);
            }
        }
    }

    private void CycleBackground(int dir)
    {
        _settings.Background = Customization.Cycle(Customization.Backgrounds, _settings.Background, dir);
        SaveCustom("Fondo", hero: true);
    }

    private void CycleClock(int dir)
    {
        _settings.ClockFormat = Customization.Cycle(Customization.ClockFormats, _settings.ClockFormat, dir);
        SaveCustom("Formato de hora");
    }

    private void ToggleLightMode()
    {
        _settings.LightMode = !_settings.LightMode;
        ThemeService.Light = _settings.LightMode;
        ThemeService.Apply(_settings.Theme);
        UpdateNavTabs();
        UpdateTopUi();
        SaveCustom("Modo");
    }

    private void CycleAccent(int dir)
    {
        _settings.Accent = Customization.CycleAccent(_settings.Accent, dir);
        ThemeService.AccentOverride = _settings.Accent;
        ThemeService.Apply(_settings.Theme);
        UpdateTopUi();
        SaveCustom("Color de acento");
    }

    private static string[] SectionProps(string section) => section switch
    {
        "Estilo" => new[] { "Accent", "BlurMenus", "Corners", "GlassOpacity", "LightMode", "TextSize" },
        "Juegos" => new[] { "Layout", "CardScale", "CardGap", "RowPosition", "CardEdge", "CardRing", "CardTitleAlign", "CardTitleWeight", "CardTitleSize",
            "CarouselFocus", "CarouselScroll", "HomeLimit", "InfiniteRow", "ShowCardTitles", "CardTitles", "RowHeaderAlign", "RowLift", "ShowStoreBadge", "ShowStoreTag", "GridCardScale", "ShelfStores", "ShelfApps" },
        "Ficha del juego" => new[] { "HomeTitle", "DetailsStyle", "InfoStyle", "InfoAlign" },
        "Fondo" => new[] { "Background", "BackgroundDim", "HeroPosition", "HeroTransition" },
        "Barra superior" => new[] { "ClockFormat", "HiddenTopIcons", "ShowBatteryPercent" },
        "Comportamiento" => new[] { "PlayDetails", "ReducedMotion", "Rumble", "ScreenSaverMinutes", "ShowHints" },
        _ => Array.Empty<string>()
    };

    private MenuEntry ResetSectionItem(string section) =>
        new("\uE777", L.T("Restablecer esta sección"), "", () =>
            AskConfirm("resetsection", "\uE777", L.F("¿Restablecer «{0}»?", L.T(section)),
                L.T("Solo vuelven a sus valores originales las opciones de esta sección."),
                L.T("Restablecer"), () => ResetSection(section), allowSkip: true));

    private void ResetSection(string section)
    {
        var d = new AppSettings();
        var props = SectionProps(section);
        foreach (var name in props)
        {
            if (name == "HiddenTopIcons") { _settings.HiddenTopIcons.Clear(); continue; }
            if (typeof(AppSettings).GetProperty(name) is { CanWrite: true } p) p.SetValue(_settings, p.GetValue(d));
        }
        ApplyCustomState(section);
        ShowToast(L.F("«{0}» restablecida", L.T(section)));
    }

    private void ApplyCustomState(string label)
    {
        ThemeService.PanelOpacity = _settings.GlassOpacity;
        ThemeService.Light = _settings.LightMode;
        ThemeService.AccentOverride = _settings.Accent;
        ApplyHeroPosition();
        ApplyTextScale();
        ApplyTopIcons();
        ThemeService.Apply(_settings.Theme);
        ApplyHomeTitle();
        ApplyInfoAlign();
        UpdateNavTabs();
        UpdateTopUi();
        ApplyView(null);
        SaveCustom(label, layout: true, hero: true);
        foreach (var info in _rows) info.Row.Rebuild();
        if (Selected is { } shown) UpdateInfoStatus(shown);
    }

    private void ResetCustomization()
    {
        var d = new AppSettings();
        _settings.Layout = d.Layout;
        _settings.CardScale = d.CardScale;
        _settings.CardGap = null;
        _settings.Corners = d.Corners;
        _settings.Background = d.Background;
        _settings.BackgroundDim = d.BackgroundDim;
        _settings.HeroPosition = d.HeroPosition;
        ApplyHeroPosition();
        _settings.InfoStyle = d.InfoStyle;
        _settings.DetailsStyle = d.DetailsStyle;
        if (Selected is { } shown) UpdateInfoStatus(shown);
        _settings.TextSize = d.TextSize;
        ApplyTextScale();
        _settings.Accent = null;
        _settings.RowPosition = d.RowPosition;
        _settings.ShowHints = d.ShowHints;
        _settings.ShowStoreBadge = d.ShowStoreBadge;
        _settings.ShowStoreTag = d.ShowStoreTag;
        _settings.HomeTitle = d.HomeTitle;
        _settings.InfoAlign = d.InfoAlign;
        ApplyInfoAlign();
        _settings.HomeLimit = d.HomeLimit;
        _settings.InfiniteRow = d.InfiniteRow;
        _settings.BlurMenus = d.BlurMenus;
        _settings.HeroTransition = d.HeroTransition;
        ApplyHomeTitle();
        _settings.CardEdge = d.CardEdge;
        _settings.CardRing = d.CardRing;
        _settings.ShowBatteryPercent = d.ShowBatteryPercent;
        _settings.ClockFormat = d.ClockFormat;
        _settings.ShowCardTitles = d.ShowCardTitles;
        _settings.CardTitles = d.CardTitles;
        _settings.RowHeaderAlign = d.RowHeaderAlign;
        _settings.ShelfStores = d.ShelfStores;
        _settings.ShelfApps = d.ShelfApps;
        _settings.RowLift = d.RowLift;
        _settings.CardTitleAlign = d.CardTitleAlign;
        _settings.CardTitleSize = d.CardTitleSize;
        _settings.CardTitleWeight = d.CardTitleWeight;
        _settings.GridCardScale = d.GridCardScale;
        _settings.CarouselScroll = d.CarouselScroll;
        _settings.CarouselFocus = d.CarouselFocus;
        _settings.GlassOpacity = d.GlassOpacity;
        _settings.ReducedMotion = d.ReducedMotion;
        _settings.HiddenTopIcons.Clear();
        ThemeService.PanelOpacity = d.GlassOpacity;
        ApplyTopIcons();
        ThemeService.AccentOverride = null;
        ThemeService.Apply(_settings.Theme);
        UpdateTopUi();
        ApplyView(null);
        SaveCustom("Restablecer personalización", layout: true, hero: true);
        foreach (var info in _rows) info.Row.Rebuild();
        ShowToast(L.T("Personalización restablecida"));
    }

    private void RedrawHero()
    {
        _heroForce = true;
        _shownId = null;
        if (ActiveRow.Selected is { } g) ShowSelection(g);
    }

    private void ToggleShelf(Action<AppSettings> change, string label)
    {
        change(_settings);
        if (_shelfOpen)
        {
            if (_shelfApps ? AppsAvailable : StoresAvailable) BuildShelf(keepSelection: true);
            else CloseAppsPage();
        }
        UpdateNavTabs();
        UpdateRowHint();
        SaveCustom(label);
        RefreshMenuIfOpen();
    }
}
