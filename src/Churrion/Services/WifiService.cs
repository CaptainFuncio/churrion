using Windows.Devices.WiFi;
using Windows.Networking.Connectivity;
using Windows.Security.Credentials;

namespace HandheldLauncher.Services;

public record WifiNetwork(string Ssid, int Bars, bool Secured, WiFiAvailableNetwork Raw);

public class WifiService
{
    private WiFiAdapter? _adapter;

    public string? Error { get; private set; }

    public async Task<bool> InitAsync()
    {
        if (_adapter != null) return true;
        try
        {
            if (await WiFiAdapter.RequestAccessAsync() != WiFiAccessStatus.Allowed)
            {
                Error = L.T("Windows no permite ver las redes. Activa la ubicación para aplicaciones de escritorio.");
                return false;
            }
            var adapters = await WiFiAdapter.FindAllAdaptersAsync();
            _adapter = adapters.FirstOrDefault();
            if (_adapter == null) Error = L.T("No se ha encontrado un adaptador Wi‑Fi");
            return _adapter != null;
        }
        catch (Exception ex)
        {
            Error = ex.Message;
            return false;
        }
    }

    public async Task<List<WifiNetwork>> ScanAsync()
    {
        if (!await InitAsync()) return new();
        Error = null;
        try { await _adapter!.ScanAsync(); } catch { }
        try
        {
            return _adapter!.NetworkReport.AvailableNetworks
                .Where(n => !string.IsNullOrWhiteSpace(n.Ssid))
                .GroupBy(n => n.Ssid)
                .Select(g => g.OrderByDescending(n => n.SignalBars).First())
                .OrderByDescending(n => n.SignalBars)
                .Select(n => new WifiNetwork(n.Ssid, n.SignalBars,
                    n.SecuritySettings.NetworkAuthenticationType is not (NetworkAuthenticationType.Open80211 or NetworkAuthenticationType.None),
                    n))
                .ToList();
        }
        catch { return new(); }
    }

    public async Task<string?> ConnectedSsidAsync()
    {
        if (_adapter == null) return null;
        try
        {
            var p = await _adapter.NetworkAdapter.GetConnectedProfileAsync();
            if (p == null) return null;
            var ssid = p.WlanConnectionProfileDetails?.GetConnectedSsid();
            return string.IsNullOrWhiteSpace(ssid) ? p.ProfileName : ssid;
        }
        catch { return null; }
    }

    public async Task<bool> ConnectAsync(WifiNetwork n, string? password)
    {
        if (_adapter == null) return false;
        try
        {
            var r = password == null
                ? await _adapter.ConnectAsync(n.Raw, WiFiReconnectionKind.Automatic)
                : await _adapter.ConnectAsync(n.Raw, WiFiReconnectionKind.Automatic, new PasswordCredential { Password = password });
            return r.ConnectionStatus == WiFiConnectionStatus.Success;
        }
        catch { return false; }
    }

    public void Disconnect()
    {
        try { _adapter?.Disconnect(); } catch { }
    }
}
