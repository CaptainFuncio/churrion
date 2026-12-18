using System.Text.Json;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private static readonly string[] CustomSections = { "Estilo", "Juegos", "Ficha del juego", "Fondo", "Barra superior", "Comportamiento" };
    private int _customProfile = -1;

    private CustomProfile? CurrentProfile =>
        _customProfile >= 0 && _customProfile < _settings.CustomProfiles.Count ? _settings.CustomProfiles[_customProfile] : null;

    private static IEnumerable<string> ProfileProps() => CustomSections.SelectMany(SectionProps).Prepend("Theme").Distinct();

    private Dictionary<string, JsonElement> SnapshotCustom()
    {
        var values = new Dictionary<string, JsonElement>();
        foreach (var name in ProfileProps())
            if (typeof(AppSettings).GetProperty(name) is { } p)
                values[name] = JsonSerializer.SerializeToElement(p.GetValue(_settings), p.PropertyType);
        return values;
    }

    private static bool ProfileMatches(CustomProfile cp, Dictionary<string, JsonElement> now) =>
        cp.Values.Count > 0 && cp.Values.All(kv => now.TryGetValue(kv.Key, out var v) && v.GetRawText() == kv.Value.GetRawText());

    private void BuildCustomProfilesSection(List<MenuEntry> items)
    {
        items.Add(MenuEntry.Header(L.T("Perfiles")));
        var now = SnapshotCustom();
        for (int i = 0; i < _settings.CustomProfiles.Count; i++)
        {
            int index = i;
            var cp = _settings.CustomProfiles[i];
            bool inUse = ProfileMatches(cp, now);
            items.Add(new(inUse ? "\uE73E" : "\uE771", cp.Name, inUse ? L.T("En uso") : L.F("Guardado el {0}", cp.Saved.ToString("d")), () =>
            {
                _customProfile = index;
                BuildMenu(MenuPage.CustomProfile);
            }) { IsLink = true });
        }
        items.Add(new("\uE710", L.T("Guardar como perfil nuevo"), L.T("Con la personalización actual"), AskNewProfile));
    }

    private void BuildCustomProfileItems(List<MenuEntry> items, CustomProfile cp)
    {
        bool inUse = ProfileMatches(cp, SnapshotCustom());
        items.Add(new("\uE768", L.T("Aplicar este perfil"), inUse ? L.T("En uso") : "", () => ApplyCustomProfile(cp)));
        items.Add(new("\uE74E", L.T("Guardar aquí la personalización actual"), L.F("Guardado el {0}", cp.Saved.ToString("d")), () =>
            AskConfirm("overwriteprofile", "\uE74E", L.F("¿Sobrescribir «{0}»?", cp.Name),
                L.T("El perfil pasará a tener la personalización que estás usando ahora."),
                L.T("Sobrescribir"), () =>
                {
                    cp.Values = SnapshotCustom();
                    cp.Saved = DateTime.Now;
                    SettingsService.Save(_settings);
                    ShowToast(L.F("Perfil «{0}» guardado", cp.Name));
                    if (_menuOpen) BuildMenu(MenuPage.CustomProfile, 1);
                }, allowSkip: true)));
        items.Add(new("\uE8AC", L.T("Renombrar"), "", () => AskProfileName(cp.Name, name =>
        {
            cp.Name = name;
            SettingsService.Save(_settings);
            if (_menuOpen) BuildMenu(MenuPage.CustomProfile, 2);
        })));
        items.Add(new("\uE74D", L.T("Eliminar"), "", () =>
            AskConfirm("deleteprofile", "\uE74D", L.F("¿Eliminar «{0}»?", cp.Name),
                L.T("Se borra solo el perfil. Tu personalización actual no cambia."),
                L.T("Eliminar"), () =>
                {
                    _settings.CustomProfiles.Remove(cp);
                    _customProfile = -1;
                    SettingsService.Save(_settings);
                    ShowToast(L.F("Perfil «{0}» eliminado", cp.Name));
                    if (_menuOpen) BuildMenu(MenuPage.Customize, label: L.T("Guardar como perfil nuevo"));
                }, allowSkip: false)));
    }

    private string UniqueProfileName(string name, CustomProfile? except)
    {
        string result = name;
        for (int n = 2; _settings.CustomProfiles.Any(p => p != except && string.Equals(p.Name, result, StringComparison.CurrentCultureIgnoreCase)); n++)
            result = $"{name} ({n})";
        return result;
    }

    private void AskProfileName(string current, Action<string> done) =>
        OpenKeyboard(KbMode.Text, L.T("Nombre del perfil"), current, false, v =>
        {
            var name = v.Trim();
            if (name.Length == 0) return;
            if (name.Length > 40) name = name[..40];
            done(UniqueProfileName(name, CurrentProfile));
        });

    private void AskNewProfile()
    {
        _customProfile = -1;
        AskProfileName(L.F("Perfil {0}", _settings.CustomProfiles.Count + 1), name =>
        {
            _settings.CustomProfiles.Add(new CustomProfile { Name = name, Saved = DateTime.Now, Values = SnapshotCustom() });
            SettingsService.Save(_settings);
            ShowToast(L.F("Perfil «{0}» guardado", name));
            if (_menuOpen) BuildMenu(MenuPage.Customize, label: name);
        });
    }

    private void ApplyCustomProfile(CustomProfile cp)
    {
        foreach (var (name, value) in cp.Values)
        {
            if (typeof(AppSettings).GetProperty(name) is not { CanWrite: true } p) continue;
            try { p.SetValue(_settings, value.Deserialize(p.PropertyType)); }
            catch (JsonException) { }
        }
        ApplyCustomState(cp.Name);
        ShowToast(L.F("Perfil «{0}» aplicado", cp.Name));
        if (_menuOpen) BuildMenu(MenuPage.CustomProfile);
    }
}
