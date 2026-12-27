using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Threading;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private const string SgdbKeyUrl = "https://www.steamgriddb.com/profile/preferences/api";
    private static readonly Regex SgdbKeyPattern = new("^[0-9a-fA-F]{32}$", RegexOptions.Compiled);
    private DispatcherTimer? _sgdbClipWatch;
    private string? _sgdbClipSeen;

    private bool HasSgdbKey => !string.IsNullOrWhiteSpace(_settings.SteamGridDbApiKey);

    private void ShowSgdbKeyHelp(Action? done = null)
    {
        StartSgdbClipboardWatch();
        AskConfirm("sgdb-key", "\uE8B9", L.T("Portadas de SteamGridDB"),
            L.T("Escanea el código con el móvil, inicia sesión gratis y pulsa «Generate API Key». Si copias la clave en este equipo, Churrion la detecta y la guarda sola."),
            L.T("Escribir la clave"), () => AskSgdbKey(done), allowSkip: false,
            extra: QrView(SgdbKeyUrl, null, "steamgriddb.com  ›  Preferences  ›  API"),
            closed: StopSgdbClipboardWatch,
            alt: (L.T("Abrir la web en la consola"), OpenSgdbWeb));
    }

    private void OpenSgdbWeb()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(SgdbKeyUrl) { UseShellExecute = true });
            ShowToast(L.T("Copia la clave en la web y vuelve: Churrion la pegará sola"), persist: true);
        }
        catch (Exception ex)
        {
            Diagnostics.Write($"SteamGridDB: {ex.Message}");
            ShowError(L.T("No se pudo abrir el navegador"));
        }
    }

    private void AskSgdbKey(Action? done = null) =>
        AskKey(L.T("Clave de API de SteamGridDB"), _settings.SteamGridDbApiKey, key =>
        {
            SaveSgdbKey(key);
            done?.Invoke();
        });

    private void SaveSgdbKey(string key)
    {
        _settings.SteamGridDbApiKey = key.Trim();
        _settings.SgdbPromptShown = true;
        SettingsService.Save(_settings);
        ReloadArt();
        if (_popupOpen) RefreshPopup();
        RefreshMenuIfOpen();
    }

    private void StartSgdbClipboardWatch()
    {
        _sgdbClipSeen = ReadClipboardKey();
        _sgdbClipWatch?.Stop();
        _sgdbClipWatch = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _sgdbClipWatch.Tick += (_, _) => CheckClipboardForSgdbKey(fromWatch: true);
        _sgdbClipWatch.Start();
    }

    private void StopSgdbClipboardWatch()
    {
        _sgdbClipWatch?.Stop();
        _sgdbClipWatch = null;
    }

    private static string? ReadClipboardKey()
    {
        try
        {
            if (!Clipboard.ContainsText()) return null;
            var text = Clipboard.GetText().Trim();
            return SgdbKeyPattern.IsMatch(text) ? text.ToLowerInvariant() : null;
        }
        catch { return null; }
    }

    private void CheckClipboardForSgdbKey(bool fromWatch = false)
    {
        if (HasSgdbKey && !fromWatch) return;
        var key = ReadClipboardKey();
        if (key == null || key == _sgdbClipSeen || string.Equals(key, _settings.SteamGridDbApiKey, StringComparison.OrdinalIgnoreCase)) return;
        _sgdbClipSeen = key;
        StopSgdbClipboardWatch();
        SaveSgdbKey(key);
        if (_confirmOpen && _confirmId == "sgdb-key") CloseConfirm();
        Rumble(0.2, 60);
        ShowToast(L.T("Clave de SteamGridDB detectada y guardada"));
    }

    private void MaybePromptSgdbKey()
    {
        if (HasSgdbKey || _settings.SgdbPromptShown || _settings.SetupDone != true) return;
        _settings.SgdbPromptShown = true;
        SettingsService.Save(_settings);
        ShowSgdbKeyHelp();
    }
}
