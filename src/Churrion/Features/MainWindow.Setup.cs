using System.Windows;
using HandheldLauncher.Controls;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private const int SetupSteps = 3;

    private bool SetupOpen => _popupOpen && _popupRoot == PopupKind.Setup;

    private void StartSetup()
    {
        _settings.SetupStep = Math.Clamp(_settings.SetupStep, 0, SetupSteps - 1);
        OpenPopup(PopupKind.Setup, centered: true);
    }

    private void BuildSetupItems(List<MenuEntry> items, out string title, out string sub)
    {
        int step = _settings.SetupStep;
        string stepText = L.F("Paso {0} de {1}", step + 1, SetupSteps);
        switch (step)
        {
            case 0:
                title = L.F("Te damos la bienvenida a {0}", AppName);
                sub = $"{stepText}  ·  {L.T("Idioma")}";
                foreach (var (id, name) in L.Languages)
                {
                    var lang = id;
                    bool current = L.Current == id;
                    items.Add(new("\uE774", name, current ? L.T("Seleccionado") : "", () => SetupLanguage(lang)));
                }
                items.Add(new("\uE72A", L.T("Continuar"), "", () => SetupGo(1)) { IsLink = true });
                items.Add(new("\uE711", L.T("Saltar la configuración"), L.T("Puedes cambiarlo todo luego en el menú"), FinishSetup));
                break;

            case 1:
                title = L.T("Tus tiendas");
                sub = $"{stepText}  ·  {L.T("Esto es lo que he encontrado en este equipo")}";
                foreach (var store in _stores.Where(s => s.Source != null))
                {
                    var src = store.Source!.Value;
                    int installed = _all.Count(g => g.Source == src && g.IsInstalled);
                    int owned = _all.Count(g => g.Source == src);
                    string detail = store.State == StoreState.NotInstalled && owned == 0
                        ? L.T("No instalada")
                        : store.State == StoreState.Unknown && owned == 0
                        ? L.T("Comprobando…")
                        : owned > installed
                            ? L.F("{0} instalados  ·  {1} en tu biblioteca", installed, owned)
                            : L.F("{0} instalados", installed);
                    items.Add(new(store.State == StoreState.NotInstalled && owned == 0 ? "\uE711" : "\uE73E", store.Name, detail, () =>
                        ShowToast(EmptyStoreHint(src) ?? L.F("{0} está lista", store.Name)))
                    {
                        Image = IconFor(src)
                    });
                }
                items.Add(new("\uE72A", L.T("Continuar"), "", () => SetupGo(2)) { IsLink = true });
                break;

            default:
                title = L.T("Portadas");
                sub = $"{stepText}  ·  {L.T("Opcional")}";
                bool hasKey = !string.IsNullOrWhiteSpace(_settings.SteamGridDbApiKey);
                items.Add(new("\uE8B9", L.T("Clave de SteamGridDB"), hasKey ? L.T("Guardada") : L.T("Mejores portadas para juegos que no son de Steam"), () =>
                    AskKey(L.T("Clave de API de SteamGridDB"), _settings.SteamGridDbApiKey, key =>
                    {
                        _settings.SteamGridDbApiKey = key;
                        SettingsService.Save(_settings);
                        ReloadArt();
                        RefreshPopup();
                    })));
                items.Add(new("\uE946", L.T("¿Cómo la consigo?"), "", () =>
                    ShowToast(L.T("Crea una cuenta gratis en steamgriddb.com y copia la clave en Perfil › Preferencias › API"), persist: true)));
                items.Add(new("\uE768", L.T("Empezar"), L.T("Después verás un tour rápido de los botones"), FinishSetup) { IsLink = true });
                break;
        }
    }

    private void SetupGo(int step)
    {
        _settings.SetupStep = Math.Clamp(step, 0, SetupSteps - 1);
        SettingsService.Save(_settings);
        ShowPopupPage(PopupKind.Setup, 0);
    }

    private void SetupBack()
    {
        if (_settings.SetupStep > 0) SetupGo(_settings.SetupStep - 1);
    }

    private void SetupLanguage(string id)
    {
        if (L.Current == id) { SetupGo(1); return; }
        _settings.Language = id;
        _settings.SetupStep = 1;
        SettingsService.Save(_settings);
        RestartApp();
    }

    private void FinishSetup()
    {
        _settings.SetupDone = true;
        _settings.SetupStep = 0;
        SettingsService.Save(_settings);
        ClosePopup();
        if (!_settings.TourDone) StartTour();
    }
}
