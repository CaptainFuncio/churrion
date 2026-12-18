using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public sealed record GameOption(string Title, string Description, IReadOnlyList<(string Label, bool On)>? Choices = null,
    ImageSource? Image = null, string? AHint = null, bool Sides = false, bool Danger = false);

public partial class MainWindow
{
    private bool _optionDetailHooked;

    private void BuildGameCardItems(List<MenuEntry> items, GameEntry game)
    {
        var profile = _profiles.Get(game.Id);

        if (!game.IsInstalled && game.DownloadProgress != null)
            BuildDownloadActions(items, game, includeView: false);

        var rates = new List<int?> { null };
        rates.AddRange(DisplayService.Available().Where(h => h >= 40).Select(h => (int?)h));
        string RateName(int? h) => h is int v ? $"{v} Hz" : L.T("Auto");
        items.Add(new("\uE7F4", L.T("Frecuencia de pantalla"), RateName(profile.RefreshRate), () => CycleGameHz(game, +1))
        {
            Adjust = d => CycleGameHz(game, d),
            Info = new GameOption(L.T("Frecuencia de pantalla"),
                L.T("La pantalla cambia a esta frecuencia al abrir el juego y vuelve a la normal al salir. Menos hercios ahorran batería; más hercios se ven más fluidos."),
                rates.Select(h => (RateName(h), h == profile.RefreshRate)).ToList(), Sides: true)
        });

        if (LosslessScaling.Installed)
        {
            var preset = LsPresetOf(profile);
            var order = new List<string?> { null, "smooth", "sharp", "both" };
            var choices = new List<(string, bool)> { (L.T("Apagado"), preset == "off") };
            choices.AddRange(LsPresets.Select(x => (L.T(x.Name), preset == x.Id)));
            if (preset == "custom") choices.Add((L.T("Personalizado"), true));
            items.Add(new("\uE740", "Lossless Scaling", LsPresetName(profile), () =>
            {
                _expandLsAdv = false;
                _tileFocus = LsTileIndex(_profiles.Get(game.Id));
                PushPopup(PopupKind.Lossless);
            })
            {
                Adjust = d =>
                {
                    var cur = LsPresetOf(_profiles.Get(game.Id));
                    int i = cur == "off" ? 0 : Math.Max(0, order.IndexOf(cur));
                    ApplyLsPreset(game, order[(i + d + order.Count) % order.Count]);
                },
                Info = new GameOption("Lossless Scaling", LsDescription(profile), choices, AHint: L.T("Ajuste fino"), Sides: true)
            });
        }
        else
            items.Add(new("\uE740", "Lossless Scaling", L.T("No instalado"), () => ShowToast(L.T("Lossless Scaling no está instalado en Steam")))
            {
                Info = new GameOption("Lossless Scaling", L.T("Instala Lossless Scaling desde Steam para escalar la imagen o generar fotogramas en este juego."))
            });

        items.Add(new(profile.Favorite ? "\uE735" : "\uE734", L.T("Favorito"), YesNo(profile.Favorite), () =>
            UpdateProfile(game, p => p.Favorite = !p.Favorite))
        {
            Info = new GameOption(L.T("Favorito"), L.T("Los favoritos se pueden ver solos con el filtro «Solo favoritos»."),
                new List<(string, bool)> { (L.T("Sí"), profile.Favorite), ("No", !profile.Favorite) }, AHint: L.T("Cambiar"))
        });
        if (IsXboxAccountGame(game))
        {
            bool mine = !IsGamePassOnly(game);
            items.Add(new("\uE7FC", L.T("Es mío"), YesNo(mine), () => SetXboxOwned(game, !mine))
            {
                Info = new GameOption(L.T("Es mío"),
                    L.T("Microsoft no dice si un juego lo compraste o lo jugaste con Game Pass. Márcalo como tuyo para que salga siempre, o como de Game Pass para tratarlo como tal."),
                    new List<(string, bool)> { (L.T("Sí"), mine), (L.T("Game Pass"), !mine) }, AHint: L.T("Cambiar"))
            });
        }
        items.Add(new("\uE7B3", L.T("Ocultar"), YesNo(profile.Hidden), () =>
            UpdateProfile(game, p => p.Hidden = !p.Hidden))
        {
            Info = new GameOption(L.T("Ocultar"), L.T("El juego deja de aparecer en tus listas mientras «Mostrar ocultos» esté desactivado."),
                new List<(string, bool)> { (L.T("Sí"), profile.Hidden), ("No", !profile.Hidden) }, AHint: L.T("Cambiar"))
        });

        items.Add(new("\uE70F", L.T("Nombre"), game.Title, () => RenameGame(game))
        {
            Info = new GameOption(L.T("Nombre"),
                game.DetectedTitle != null ? L.F("Detectado: {0}", game.DetectedTitle) : L.T("Cambia cómo se llama el juego en Churrion."),
                AHint: L.T("Cambiar nombre"))
        });
        if (game.DetectedTitle != null)
            items.Add(new("\uE777", L.T("Volver al nombre detectado"), "", () => SetCustomTitle(game, null))
            {
                Info = new GameOption(L.T("Volver al nombre detectado"), L.F("Detectado: {0}", game.DetectedTitle), AHint: L.T("Restablecer"))
            });

        bool sgdb = _art.SgdbHasKey;
        items.Add(new("\uE8B9", L.T("Arte"), !sgdb ? L.T("Requiere clave") : profile.SgdbGameName ?? L.T("Automático"), () => OpenArtStudio(game))
        {
            IsLink = true,
            Info = new GameOption(L.T("Arte"), L.T("Elige la portada, el fondo y el logo del juego."),
                Image: game.Cover, AHint: L.T("Abrir estudio de arte"))
        });

        if (game.IsInstalled && game.Source != GameSource.Manual)
            items.Add(new("\uE74D", L.T("Desinstalar"), IsBusy("uninstall:" + game.Id) ? L.T("Desinstalando…") : SourceName(game.Source), () =>
            {
                if (IsBusy("uninstall:" + game.Id)) return;
                AskConfirm("uninstall", "\uE74D", L.F("¿Desinstalar {0}?", game.Title),
                    L.T("Se borrarán los archivos del juego. Las partidas guardadas en la nube no se pierden."),
                    L.T("Desinstalar"), () => RunBusy("uninstall:" + game.Id, () => UninstallGameAsync(game)), allowSkip: false);
            })
            {
                Info = new GameOption(L.T("Desinstalar"), L.T("Se borrarán los archivos del juego. Las partidas guardadas en la nube no se pierden."),
                    AHint: L.T("Desinstalar"), Danger: true),
                Busy = IsBusy("uninstall:" + game.Id)
            });
        if (game.Source == GameSource.Manual)
            items.Add(new("\uE74D", L.T("Quitar de la biblioteca"), "", () =>
            {
                AskConfirm("remove", "\uE74D", L.F("¿Quitar {0}?", game.Title), L.T("Solo se quita de la biblioteca; no se borra ningún archivo."),
                    L.T("Quitar"), () =>
                    {
                        ManualGames.Remove(game.Id);
                        _art.ResetCustom(game);
                        ClosePopup();
                        ShowToast(L.F("{0} quitado", game.Title));
                        _ = RefreshAsync(quiet: true);
                    }, allowSkip: false);
            })
            {
                Info = new GameOption(L.T("Quitar de la biblioteca"), L.T("Solo se quita de la biblioteca; no se borra ningún archivo."),
                    AHint: L.T("Quitar"), Danger: true)
            });
    }

    private void UpdateOptionDetail()
    {
        if (!_optionDetailHooked)
        {
            _optionDetailHooked = true;
            PopupList.SelectionChanged += (_, _) => UpdateOptionDetail();
        }
        bool show = _popupOpen && _popupInCard && _popup == PopupKind.Game;
        if (_popupInCard) PopupPanel.Width = show ? 470 : 1420;
        OptionDetail.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show || PopupList.SelectedItem is not MenuEntry entry) return;
        var info = entry.Info as GameOption ?? new GameOption(entry.Label, entry.Detail, AHint: L.T("Elegir"));
        var danger = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x6B));

        OptionDetailBody.Children.Clear();
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
        var icon = new TextBlock { Text = entry.Icon, FontSize = 30, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        if (TryFindResource("Icon") is Style iconStyle) icon.Style = iconStyle;
        icon.FontSize = 30;
        var title = new TextBlock { Text = info.Title, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
        title.SetResourceReference(TextBlock.FontSizeProperty, "FontTitle");
        if (info.Danger) { icon.Foreground = danger; title.Foreground = danger; }
        head.Children.Add(icon);
        head.Children.Add(title);
        OptionDetailBody.Children.Add(head);

        if (info.Description.Length > 0)
        {
            var desc = new TextBlock { Text = info.Description, TextWrapping = TextWrapping.Wrap, Opacity = 0.72, MaxWidth = 780, HorizontalAlignment = HorizontalAlignment.Left, LineHeight = 30 };
            desc.SetResourceReference(TextBlock.FontSizeProperty, "FontBody");
            OptionDetailBody.Children.Add(desc);
        }

        if (info.Choices is { Count: > 0 } choices)
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 32, 0, 0) };
            foreach (var (label, on) in choices)
            {
                var chip = new Border
                {
                    MinWidth = 150, Height = 86, Padding = new Thickness(24, 0, 24, 0), Margin = new Thickness(0, 0, 16, 16),
                    CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(on ? 0 : 1)
                };
                var text = new TextBlock { Text = label, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                text.SetResourceReference(TextBlock.FontSizeProperty, "FontSubtitle");
                if (on)
                {
                    chip.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
                    text.Foreground = Brushes.White;
                }
                else
                {
                    chip.SetResourceReference(Border.BackgroundProperty, "Ink14");
                    chip.SetResourceReference(Border.BorderBrushProperty, "Ink26");
                    text.Opacity = 0.8;
                }
                chip.Child = text;
                wrap.Children.Add(chip);
            }
            OptionDetailBody.Children.Add(wrap);
        }

        if (info.Image != null)
            OptionDetailBody.Children.Add(new Border
            {
                Width = 220, Height = 330, Margin = new Thickness(0, 32, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(16), Background = new ImageBrush(info.Image) { Stretch = Stretch.UniformToFill }
            });

        OptionDetailHints.Children.Clear();
        void Hint(string key, string text, bool glyph = false)
        {
            var cap = new Border();
            if (TryFindResource("KeyCap") is Style capStyle) cap.Style = capStyle;
            var t = new TextBlock { Text = key, HorizontalAlignment = HorizontalAlignment.Center };
            if (TryFindResource(glyph ? "Icon" : "KeyCapText") is Style ts) t.Style = ts;
            if (glyph) { t.FontSize = 9; cap.Width = 44; }
            cap.Child = t;
            OptionDetailHints.Children.Add(cap);
            var h = new TextBlock { Text = text };
            if (TryFindResource("HintText") is Style hs) h.Style = hs;
            OptionDetailHints.Children.Add(h);
        }
        if (info.Sides) Hint("\uE76B\uE76C", L.T("Elegir"), glyph: true);
        if (info.AHint != null) Hint("A", info.AHint);
        Hint("B", L.T("Atrás"));
    }
}
