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
    private void BuildGameItems(List<MenuEntry> items, GameEntry game)
    {
        if (_popupInCard)
        {
            BuildGameCardItems(items, game);
            return;
        }
        var profile = _profiles.Get(game.Id);
        bool sgdb = _art.SgdbHasKey;

        var tiles = new List<(string Icon, string Label, string State, bool On, Action Toggle)>();
        if (_popupInCard) { }
        else if (game.IsInstalled)
            tiles.Add(("\uE768", GameIsRunning(game) ? L.T("Continuar") : L.T("Jugar"),
                game.PlayMinutes >= 1 ? FormatPlaytime(game.PlayMinutes) : SourceName(game.Source), true, () =>
                {
                    ClosePopup();
                    if (GameIsRunning(game)) ResumeRunningGame(game);
                    else LaunchGame(game);
                }));
        else if (game.DownloadProgress == null && GameManager.CanInstall(game))
            tiles.Add(("\uE896", L.T("Instalar"), SourceName(game.Source), true, () => { ClosePopup(); ShowInstallDetails(game); }));
        if (!_popupInCard)
            tiles.Add(("\uE946", L.T("Ficha"), L.T("Detalles"), false, () => { ClosePopup(); OpenDetails(game, play: game.IsInstalled); }));
        tiles.Add((profile.Favorite ? "\uE735" : "\uE734", L.T("Favorito"), YesNo(profile.Favorite), profile.Favorite, () =>
            UpdateProfile(game, p => p.Favorite = !p.Favorite)));
        tiles.Add(("\uE7B3", L.T("Ocultar"), YesNo(profile.Hidden), profile.Hidden, () =>
            UpdateProfile(game, p => p.Hidden = !p.Hidden)));
        if (TileRow(tiles) is { } row) items.Add(row);
        if (!game.IsInstalled && game.DownloadProgress != null)
            BuildDownloadActions(items, game, includeView: false);

        var hzText = profile.RefreshRate is int r ? $"{r} Hz" : L.T("Predeterminada");
        var perfSummary = profile.RefreshRate == null && !profile.LosslessScaling
            ? L.T("Predeterminado")
            : string.Join(" · ", new[]
            {
                profile.RefreshRate is int hz ? $"{hz} Hz" : null,
                profile.LosslessScaling ? "Lossless" : null
            }.Where(x => x != null));
        items.Add(new("\uE7F4", L.T("Pantalla y escalado"), _expandPerf ? "" : perfSummary, () => { _expandPerf = !_expandPerf; RefreshPopup(); })
        {
            Expanded = _expandPerf
        });
        if (_expandPerf)
        {
            items.Add(new("\uE7F4", L.T("Frecuencia"), $"◀  {hzText}  ▶", () => CycleGameHz(game, +1))
            {
                Adjust = d => CycleGameHz(game, d), Indent = true
            });
            var lsText = !LosslessScaling.Installed ? L.T("No instalado") : LsPresetName(profile);
            items.Add(new("\uE740", "Lossless Scaling", lsText, () =>
            {
                if (!LosslessScaling.Installed) { ShowToast(L.T("Lossless Scaling no está instalado en Steam")); return; }
                _expandLsAdv = false;
                _tileFocus = LsTileIndex(_profiles.Get(game.Id));
                PushPopup(PopupKind.Lossless);
            }) { IsLink = LosslessScaling.Installed, Indent = true });
        }

        items.Add(new("\uE70F", L.T("Cambiar nombre"), game.DetectedTitle != null ? L.F("Detectado: {0}", game.DetectedTitle) : "", () => RenameGame(game)));
        if (game.DetectedTitle != null)
            items.Add(new("\uE777", L.T("Volver al nombre detectado"), "", () => SetCustomTitle(game, null)));
        items.Add(new("\uE8B9", L.T("Arte"), !sgdb ? L.T("Requiere clave") : profile.SgdbGameName ?? L.T("Automático"), () => OpenArtStudio(game))
        {
            IsLink = true
        });

        if (game.IsInstalled && game.Source != GameSource.Manual)
            items.Add(new("\uE74D", L.T("Desinstalar"), SourceName(game.Source), () =>
            {
                AskConfirm("uninstall", "\uE74D", L.F("¿Desinstalar {0}?", game.Title),
                    L.T("Se borrarán los archivos del juego. Las partidas guardadas en la nube no se pierden."),
                    L.T("Desinstalar"), () => RunBusy("uninstall:" + game.Id, () => UninstallGameAsync(game)), allowSkip: false);
            }));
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
            }));
    }

    private void RenameGame(GameEntry game)
    {
        OpenKeyboard(KbMode.Text, L.T("Nombre del juego"), game.Title, false, name =>
        {
            name = name.Trim();
            if (name.Length == 0) return;
            if (game.Source == GameSource.Manual)
            {
                ManualGames.Rename(game.Id, name);
                game.Title = name;
                AfterRename(game);
                return;
            }
            SetCustomTitle(game, name == (game.DetectedTitle ?? "") ? null : name);
        });
    }

    private void SetCustomTitle(GameEntry game, string? name)
    {
        _profiles.Update(game.Id, p => p.CustomTitle = name);
        ApplyView(game.Id);
        AfterRename(game);
    }

    private void AfterRename(GameEntry game)
    {
        var profile = _profiles.Get(game.Id);
        if (profile.SgdbGameId == null)
        {
            _art.Invalidate(game);
            RefreshGameArt(game);
        }
        _shownId = null;
        if (Selected is { } sel) OnGameSelected(sel);
        ShowToast(L.F("Ahora se llama «{0}»", game.Title));
        RefreshPopup();
        if (_art.SgdbHasKey && profile.SgdbGameId == null)
            AskConfirm("rename-art", "\uE8B9", L.T("¿Buscar arte con el nuevo nombre?"),
                L.F("Elige el juego correcto en SteamGridDB para «{0}».", game.Title), L.T("Buscar"), () => OpenArtStudio(game, search: game.Title), allowSkip: true);
    }

    private static readonly (object? Value, string Name)[] LsScalingTypes =
    {
        (null, L.T("Predeterminado")), ("Off", L.T("Desactivado")), ("LS1", "LS1"), ("FSR", "AMD FSR"), ("NIS", "NVIDIA NIS"),
        ("SGSR", "SGSR"), ("Integer", L.T("Entero")), ("NearestNeighbor", L.T("Vecino más próximo")), ("Anime4K", "Anime4K"), ("XBR", "xBR")
    };

    private static readonly (object? Value, string Name)[] LsFactors =
        new (object?, string)[] { (null, L.T("Predeterminado")), (0.0, L.T("Automático")) }
            .Concat(new[] { 1.25, 1.5, 1.75, 2.0, 2.5, 3.0 }.Select(f => ((object?)f, $"×{f.ToString(System.Globalization.CultureInfo.CurrentCulture)}")))
            .ToArray();

    private static readonly (object? Value, string Name)[] LsVersions =
        { ("LSFG4", "LSFG 4"), ("LSFG3", "LSFG 3"), ("LSFG2", "LSFG 2") };

    private static bool IsLsfgNew(string? v) => v is "LSFG3" or "LSFG4";

    private static string LsfgNew(LosslessOptions o) => o.FrameGeneration == "LSFG3" ? "LSFG3" : "LSFG4";

    private static readonly (object? Value, string Name)[] LsSizes =
        { (null, L.T("Predeterminado")), ("BALANCED", L.T("Equilibrada")), ("PERFORMANCE", L.T("Rendimiento")) };

    private static readonly (object? Value, string Name)[] LsCapture =
        { (null, L.T("Predeterminado")), ("DXGI", "DXGI"), ("WGC", "WGC") };

    private static readonly (object? Value, string Name)[] LsBool =
        { (null, L.T("Predeterminado")), (true, L.T("Sí")), (false, "No") };

    private static (object? Value, string Name)[] LsInts(IEnumerable<int> values, Func<int, string> name) =>
        new (object?, string)[] { (null, L.T("Predeterminado")) }.Concat(values.Select(v => ((object?)v, name(v)))).ToArray();

    private static readonly (object? Value, string Name)[] LsSharpness = LsInts(Enumerable.Range(0, 11), v => v.ToString());
    private static readonly (object? Value, string Name)[] LsTargets = LsInts(new[] { 30, 40, 45, 48, 50, 60, 72, 90, 100, 120, 144, 165, 180, 240 }, v => $"{v} FPS");
    private static readonly (object? Value, string Name)[] LsFlow = LsInts(Enumerable.Range(5, 16).Select(v => v * 5), v => $"{v} %");
    private static readonly (object? Value, string Name)[] LsLatency = LsInts(Enumerable.Range(1, 10), v => v.ToString());

    private void LsOption(List<MenuEntry> items, GameEntry game, string icon, string label,
                          (object? Value, string Name)[] options, object? current, Action<LosslessOptions, object?> set)
    {
        int i = Math.Max(0, Array.FindIndex(options, o => Equals(o.Value, current)));
        void Step(int d) => UpdateLossless(game, o => set(o, options[(i + d + options.Length) % options.Length].Value));
        items.Add(new(icon, label, $"◀  {options[i].Name}  ▶", () => Step(+1)) { Adjust = Step });
    }

    private void UpdateLossless(GameEntry game, Action<LosslessOptions> change) =>
        UpdateProfile(game, p =>
        {
            var o = p.Lossless ?? new LosslessOptions();
            change(o);
            p.Lossless = o.IsEmpty ? null : o;
        });

    private bool _expandLsAdv;

    private static readonly (string Id, string Icon, string Name, string Info)[] LsPresets =
    {
        ("smooth", "\uE9D9", "Más fluidez", "Genera fotogramas"),
        ("sharp", "\uE740", "Más resolución", "Escala con FSR"),
        ("both", "\uE945", "Ambos", "FSR y fotogramas")
    };

    private static string LsDescription(GameProfile p) => LsPresetOf(p) switch
    {
        "off" => L.T("Elige cómo quieres que Lossless Scaling mejore este juego."),
        "smooth" => L.T("Genera un fotograma extra entre cada dos: se nota más suave, con algo más de latencia. Ideal para juegos a 40–60 FPS."),
        "sharp" => L.T("El juego se dibuja a menos resolución y FSR lo escala a toda la pantalla: más FPS con una imagen algo más suave."),
        "both" => L.T("Combina el escalado FSR y los fotogramas generados para sacar el máximo rendimiento."),
        _ => L.T("Tienes un ajuste personalizado. Cámbialo en Ajuste fino o elige un modo.")
    };

    private static string LsPresetOf(GameProfile p)
    {
        if (!p.LosslessScaling) return "off";
        var o = p.Lossless ?? new LosslessOptions();
        bool scale = o.ScalingType == "FSR" && o.ScaleFactor is 0.0;
        bool noScale = o.ScalingType == "Off";
        bool gen = IsLsfgNew(o.FrameGeneration) && o.Lsfg3Mode == "FIXED" && o.Lsfg3Multiplier == 2;
        bool noGen = o.FrameGeneration == "Off";
        return gen && noScale ? "smooth" : scale && noGen ? "sharp" : scale && gen ? "both" : "custom";
    }

    private static string LsPresetName(GameProfile p) => LsPresetOf(p) switch
    {
        "off" => L.T("Desactivado"),
        "custom" => L.T("Personalizado"),
        var id => L.T(Array.Find(LsPresets, x => x.Id == id).Name)
    };

    private static int LsTileIndex(GameProfile p) =>
        LsPresetOf(p) switch { "off" => 0, var id => Math.Max(0, Array.FindIndex(LsPresets, x => x.Id == id) + 1) };

    private void ApplyLsPreset(GameEntry game, string? id)
    {
        SoundService.Play(UiSound.Apply);
        UpdateLsPreset(game, id);
    }

    private void UpdateLsPreset(GameEntry game, string? id) =>
        UpdateProfile(game, p =>
        {
            if (id == null)
            {
                p.LosslessScaling = false;
                return;
            }
            p.LosslessScaling = true;
            var o = p.Lossless ?? new LosslessOptions();
            bool scale = id is "sharp" or "both", gen = id is "smooth" or "both";
            o.ScalingType = scale ? "FSR" : "Off";
            o.ScaleFactor = scale ? 0.0 : null;
            o.FrameGeneration = gen ? LsfgNew(o) : "Off";
            o.Lsfg3Mode = gen ? "FIXED" : null;
            o.Lsfg3Multiplier = gen ? 2 : null;
            o.Lsfg3Target = null;
            o.Lsfg2Mode = null;
            if (gen) SetLowLatency(o, true);
            p.Lossless = o.IsEmpty ? null : o;
        });

    private void BuildLosslessItems(List<MenuEntry> items, GameEntry game)
    {
        var profile = _profiles.Get(game.Id);
        var o = profile.Lossless ?? new LosslessOptions();
        var preset = LsPresetOf(profile);

        var tiles = new List<(string Icon, string Label, string State, bool On, Action Toggle)>
        {
            ("\uE711", L.T("Apagado"), L.T("Sin Lossless"), preset == "off", () => ApplyLsPreset(game, null))
        };
        foreach (var (id, icon, name, info) in LsPresets)
        {
            var target = id;
            tiles.Add((icon, L.T(name), L.T(info), preset == id, () => ApplyLsPreset(game, target)));
        }
        var big = new List<string?> { L.T("Nativo"), "×2 FPS", "FSR", "FSR · ×2" };
        if (TileRow(tiles, big) is { } row) items.Add(row);
        if (!profile.LosslessScaling) return;

        if (o.FrameGeneration is "LSFG4" or "LSFG3" or "LSFG2")
        {
            bool lowNow = IsLowLatency(o);
            items.Add(new("\uE945", L.T("Baja latencia"), YesNo(lowNow), () => UpdateLossless(game, x => SetLowLatency(x, !lowNow))));
        }
        items.Add(new("\uE9D2", L.T("Mostrar FPS"), YesNo(o.DrawFps == true), () => UpdateLossless(game, x => x.DrawFps = x.DrawFps == true ? null : true)));
        items.Add(new("\uE713", L.T("Ajuste fino"), L.T("Fotogramas, escalado, nitidez, captura…"), () => PushPopup(PopupKind.LosslessFine)) { IsLink = true });
        if (!o.IsEmpty)
            items.Add(new("\uE777", L.T("Restablecer opciones"), "", () => UpdateProfile(game, p => p.Lossless = null)));
    }

    private void BuildLosslessFineItems(List<MenuEntry> items, GameEntry game)
    {
        var profile = _profiles.Get(game.Id);
        var o = profile.Lossless ?? new LosslessOptions();

        var fg = new List<(object? Value, string Name)>
        {
            (null, L.T("Predeterminado")), ("off", L.T("Desactivada")), (2, "×2"), (3, "×3"), (4, "×4"), ("adaptive", L.T("Adaptativo"))
        };
        object? fgNow = o.FrameGeneration switch
        {
            null => null,
            "Off" => "off",
            "LSFG2" => o.Lsfg2Mode switch { "X3" => 3, "X4" => 4, _ => 2 },
            _ => o.Lsfg3Mode == "ADAPTIVE" ? "adaptive" : o.Lsfg3Multiplier ?? 2
        };
        if (fgNow is int m && m > 4) fg.Insert(5, (m, $"×{m}"));
        LsOption(items, game, "\uE9D9", L.T("Fotogramas generados"), fg.ToArray(), fgNow, SetFrameGen);
        if (fgNow is "adaptive")
            LsOption(items, game, "\uE9D2", L.T("Objetivo"), LsTargets, o.Lsfg3Target, (x, v) => x.Lsfg3Target = (int?)v);

        LsOption(items, game, "\uE740", L.T("Escalado"), LsScalingTypes, o.ScalingType, (x, v) => x.ScalingType = (string?)v);
        bool scaling = o.ScalingType is not (null or "Off");
        if (scaling)
            LsOption(items, game, "\uE7B3", L.T("Nitidez"), LsSharpness, o.Sharpness, (x, v) => x.Sharpness = (int?)v);
        items.Add(MenuEntry.Header(L.T("Avanzado")));
        {
            var adv = new List<MenuEntry>();
            if (scaling)
                LsOption(adv, game, "\uE71E", L.T("Factor de escala"), LsFactors, o.ScaleFactor, (x, v) => x.ScaleFactor = (double?)v);
            if (o.FrameGeneration is "LSFG4" or "LSFG3" or "LSFG2")
            {
                LsOption(adv, game, "\uE8EF", L.T("Versión"), LsVersions, o.FrameGeneration, (x, v) =>
                {
                    x.FrameGeneration = (string?)v;
                    if (x.FrameGeneration == "LSFG2") x.Lsfg2Mode = $"X{Math.Clamp(x.Lsfg3Multiplier ?? 2, 2, 4)}";
                    else x.Lsfg3Mode ??= "FIXED";
                });
                LsOption(adv, game, "\uE7C9", L.T("Escala de flujo"), LsFlow, o.FlowScale, (x, v) => x.FlowScale = (int?)v);
                LsOption(adv, game, "\uE945", L.T("Calidad"), LsSizes, o.LsfgSize, (x, v) => x.LsfgSize = (string?)v);
            }
            LsOption(adv, game, "\uE7F4", L.T("Captura"), LsCapture, o.CaptureApi, (x, v) => x.CaptureApi = (string?)v);
            LsOption(adv, game, "\uE706", "HDR", LsBool, o.Hdr, (x, v) => x.Hdr = (bool?)v);
            LsOption(adv, game, "\uE7F4", "G‑Sync / FreeSync", LsBool, o.Gsync, (x, v) => x.Gsync = (bool?)v);
            LsOption(adv, game, "\uE916", L.T("Latencia máxima"), LsLatency, o.MaxFrameLatency, (x, v) => x.MaxFrameLatency = (int?)v);
            items.AddRange(adv);
        }
    }

    private static bool IsLowLatency(LosslessOptions o) => o.MaxFrameLatency == 1 && o.LsfgSize == "PERFORMANCE";

    private static void SetLowLatency(LosslessOptions o, bool on)
    {
        o.MaxFrameLatency = on ? 1 : null;
        o.LsfgSize = on ? "PERFORMANCE" : null;
        o.Gsync = on ? true : null;
    }

    private static void SetFrameGen(LosslessOptions x, object? v)
    {
        switch (v)
        {
            case null:
                x.FrameGeneration = null;
                x.Lsfg3Mode = null;
                x.Lsfg3Multiplier = null;
                x.Lsfg2Mode = null;
                break;
            case "off":
                x.FrameGeneration = "Off";
                break;
            case "adaptive":
                x.FrameGeneration = LsfgNew(x);
                x.Lsfg3Mode = "ADAPTIVE";
                x.Lsfg3Target ??= 60;
                break;
            case int n when x.FrameGeneration == "LSFG2" && n <= 4:
                x.Lsfg2Mode = $"X{n}";
                break;
            case int n:
                x.FrameGeneration = LsfgNew(x);
                x.Lsfg3Mode = "FIXED";
                x.Lsfg3Multiplier = n;
                break;
        }
    }

    private void UpdateProfile(GameEntry game, Action<GameProfile> change)
    {
        var before = _profiles.Get(game.Id);
        bool favorite = before.Favorite, hidden = before.Hidden;
        _profiles.Update(game.Id, change);
        var after = _profiles.Get(game.Id);
        if (after.Favorite != favorite || after.Hidden != hidden)
        {
            game.IsFavorite = after.Favorite;
            game.IsHidden = after.Hidden;
            if ((after.Favorite != favorite && _settings.FavoritesOnly) || (after.Hidden != hidden && !_settings.ShowHidden))
                ApplyView(Selected?.Id);
        }
        RefreshPopup();
    }

    private void CycleGameHz(GameEntry game, int dir)
    {
        var options = new List<int?> { null };
        options.AddRange(DisplayService.Available().Where(h => h >= 40).Select(h => (int?)h));
        UpdateProfile(game, p =>
        {
            var i = Math.Max(0, options.IndexOf(p.RefreshRate));
            p.RefreshRate = options[(i + dir + options.Count) % options.Count];
        });
    }
}
