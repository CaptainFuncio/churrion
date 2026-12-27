using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HandheldLauncher.Controls;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private sealed record TourStepInfo(string Title, string Text, Func<Rect?> Target, int? Row = null, string[]? Pad = null, bool Language = false);

    private List<TourStepInfo> _tour = new();
    private int _tourIndex, _tourVersion;
    private bool _tourOpen;

    private void StartTour()
    {
        if (_menuOpen) CloseMenu();
        if (_popupOpen) ClosePopup();
        if (_topFocus != null) FocusTop(null);

        var other = L.Languages.First(l => l.Id != L.Current);
        _tour = new List<TourStepInfo>();
        if (!_settings.LanguagePicked)
            _tour.Add(new("Idioma · Language",
                L.F("Ahora mismo la app está en {0}. Pulsa X para cambiar a {1} o A para continuar.", L.Name(L.Current), other.Name),
                () => null, Pad: new[] { "x", "a" }, Language: true));
        _tour.AddRange(new List<TourStepInfo>
        {
            new(L.F("Bienvenido a {0}", AppName),
                L.T("Todos tus juegos de Steam, Epic, GOG y Xbox en un solo sitio, pensado para jugar con el mando. Te enseño los botones en un minuto."),
                () => null, Pad: Array.Empty<string>())
        });
        int installed = _rows.FindIndex(r => !r.Installables);
        if (RowAvailable(installed))
            _tour.Add(new(L.T("Inicio"),
                L.T("Muévete con la cruceta o el stick. A abre la ficha del juego para jugar y X sus opciones: favorito, Lossless Scaling, nombre y arte."),
                () => RowRect(installed), installed, new[] { "dpad", "stick", "a", "x" }));
        _tour.Add(new(L.T("Secciones"),
            L.T("Con LB y RB pasas entre Inicio, Biblioteca, Aplicaciones y Buscar. En Biblioteca filtras entre instalados y por instalar, como en la tienda de una consola."),
            () => ElementRect(NavBar, 10), Pad: new[] { "lb", "rb" }));
        _tour.Add(new(L.T("Centro de control"),
            L.T("El botón ≡ abre el menú rápido a la derecha: Wi‑Fi, Bluetooth, sonido, brillo, descargas y energía sin salir del launcher."),
            () => ElementRect(TopBar, 10), Pad: new[] { "menu" }));
        _tour.Add(new(L.T("Menú"),
            L.T("El botón ⧉ abre el menú a la izquierda: tiendas, aplicaciones, biblioteca, personalización y ajustes."),
            () => null, Pad: new[] { "view" }));
        _tour.Add(new(L.T("Buscar y volver"),
            L.T("Y busca en todas tus tiendas mientras escribes y B te devuelve siempre a tus juegos. Abajo tienes siempre la guía de botones."),
            () => ElementRect(HintBar, 10), Pad: new[] { "y", "b" }));
        _tour.Add(new(L.T("Hazlo tuyo"),
            L.T("En Menú › Personalización cambias tema, fondo y tamaño viendo el resultado en directo. Toca tu foto arriba a la derecha para ver tus horas de juego."),
            () => null));
        if (!HasSgdbKey)
            _tour.Add(new(L.T("Portadas"),
                L.T("Para tener portadas, fondos y logos en los juegos que no son de Steam, Churrion usa SteamGridDB. Al terminar te ayudo a conectarlo en un momento con el móvil."),
                () => null));

        _tourIndex = 0;
        _tourOpen = true;
        TourLayer.Visibility = Visibility.Visible;
        TourLayer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(260)));
        _ = ShowTourStepAsync();
    }

    private Rect? RowRect(int index)
    {
        var row = _rows[index].Row;
        try
        {
            var r = row.TransformToVisual(ViewRoot).TransformBounds(new Rect(row.RenderSize));
            return new Rect(72, r.Y - 14, 1920 - 144, Math.Min(r.Height, 410) + 10);
        }
        catch { return null; }
    }

    private Rect? ElementRect(FrameworkElement e, double pad)
    {
        try
        {
            var r = e.TransformToVisual(ViewRoot).TransformBounds(new Rect(e.RenderSize));
            r.Inflate(pad, pad);
            return r;
        }
        catch { return null; }
    }

    private async Task ShowTourStepAsync()
    {
        int version = ++_tourVersion;
        var step = _tour[_tourIndex];
        if (step.Row is int row && row != _rowIndex)
        {
            SwitchRow(row);
            TourCard.Opacity = 0;
            await Task.Delay(420);
            if (version != _tourVersion || !_tourOpen) return;
        }
        ViewRoot.UpdateLayout();

        TourStep.Text = L.F("Paso {0} de {1}", _tourIndex + 1, _tour.Count);
        TourTitle.Text = step.Title;
        TourText.Text = step.Text;
        TourPad.Visibility = step.Pad != null ? Visibility.Visible : Visibility.Collapsed;
        if (step.Pad != null) TourPad.Highlight(step.Pad);
        TourNextText.Text = _tourIndex == _tour.Count - 1 ? L.T("Empezar") : L.T("Siguiente");
        TourDots.Children.Clear();
        for (int i = 0; i < _tour.Count; i++)
        {
            var dot = new Border
            {
                Width = i == _tourIndex ? 26 : 8, Height = 8, CornerRadius = new CornerRadius(4),
                Margin = new Thickness(0, 0, 8, 0), Opacity = i == _tourIndex ? 1 : 0.35
            };
            if (i == _tourIndex) dot.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
            else dot.Background = Brushes.White;
            TourDots.Children.Add(dot);
        }

        var full = new RectangleGeometry(new Rect(0, 0, 1920, 1080));
        TourCard.Measure(new Size(640, double.PositiveInfinity));
        var cardH = TourCard.DesiredSize.Height;

        if (step.Target() is Rect r)
        {
            TourShade.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(r, 18, 18));
            TourRing.Visibility = Visibility.Visible;
            TourRing.Margin = new Thickness(r.X - 3, r.Y - 3, 0, 0);
            TourRing.Width = r.Width + 6;
            TourRing.Height = r.Height + 6;
            double y = r.Bottom + 36 + cardH < 1040 ? r.Bottom + 36 : Math.Max(40, r.Y - cardH - 36);
            double x = Math.Clamp(r.X + (r.Width > 900 ? 40 : r.Width - 640), 60, 1920 - 640 - 60);
            TourCard.HorizontalAlignment = HorizontalAlignment.Left;
            TourCard.VerticalAlignment = VerticalAlignment.Top;
            TourCard.Margin = new Thickness(x, y, 0, 0);
        }
        else
        {
            TourShade.Data = full;
            TourRing.Visibility = Visibility.Collapsed;
            TourCard.HorizontalAlignment = HorizontalAlignment.Center;
            TourCard.VerticalAlignment = VerticalAlignment.Center;
            TourCard.Margin = new Thickness(0);
        }

        TourCard.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Motion.T(220)));
        TourShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(18, 0, Motion.T(260))
        {
            EasingFunction = Motion.Out
        });
    }

    private void NextTourStep(int dir)
    {
        int next = _tourIndex + dir;
        if (next < 0) return;
        if (next >= _tour.Count) { EndTour(); return; }
        _tourIndex = next;
        _ = ShowTourStepAsync();
    }

    private void EndTour()
    {
        if (!_tourOpen) return;
        _tourOpen = false;
        _tourVersion++;
        _settings.TourDone = true;
        SettingsService.Save(_settings);
        var fade = new DoubleAnimation(0, Motion.T(220));
        fade.Completed += (_, _) => { if (!_tourOpen) TourLayer.Visibility = Visibility.Collapsed; };
        TourLayer.BeginAnimation(OpacityProperty, fade);
        GoHome();
        if (!HasSgdbKey)
        {
            _settings.SgdbPromptShown = true;
            SettingsService.Save(_settings);
            Dispatcher.BeginInvoke(() => ShowSgdbKeyHelp(), System.Windows.Threading.DispatcherPriority.Background);
        }
    }

    private void HandleTourInput(PadButton b)
    {
        switch (b)
        {
            case PadButton.A:
            case PadButton.Right: NextTourStep(+1); break;
            case PadButton.Left: NextTourStep(-1); break;
            case PadButton.X:
                if (_tour.ElementAtOrDefault(_tourIndex) is { Language: true })
                {
                    _settings.Language = L.Languages.First(l => l.Id != L.Current).Id;
                    SettingsService.Save(_settings);
                    RestartApp();
                }
                break;
            case PadButton.B:
            case PadButton.Start:
            case PadButton.Back: EndTour(); break;
        }
    }

    private void Tour_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        NextTourStep(+1);
    }
}
