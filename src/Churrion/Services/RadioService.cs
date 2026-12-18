using Windows.Devices.Radios;
using Windows.Networking.Connectivity;

namespace HandheldLauncher.Services;

public class RadioService
{
    private Radio? _wifi, _bt;

    public event Action? Changed;

    public bool HasWifi => _wifi != null || WlanAdapter() != null;
    public bool HasBluetooth => _bt != null;
    public bool WifiOn => _wifi != null ? _wifi.State == RadioState.On : WlanAdapter()?.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up;

    private static System.Net.NetworkInformation.NetworkInterface? WlanAdapter()
    {
        try
        {
            return System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => n.NetworkInterfaceType == System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211);
        }
        catch { return null; }
    }
    public bool BluetoothOn => _bt?.State == RadioState.On;

    public async Task InitAsync()
    {
        try
        {
            if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed) return;
            var radios = await Radio.GetRadiosAsync();
            _wifi = radios.FirstOrDefault(r => r.Kind == RadioKind.WiFi);
            _bt = radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            if (_wifi != null) _wifi.StateChanged += (_, _) => Changed?.Invoke();
            if (_bt != null) _bt.StateChanged += (_, _) => Changed?.Invoke();
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Radios: {ex.Message}"); }
    }

    public Task<bool> SetWifiAsync(bool on) => SetAsync(_wifi, on);
    public Task<bool> SetBluetoothAsync(bool on) => SetAsync(_bt, on);

    private static async Task<bool> SetAsync(Radio? radio, bool on)
    {
        if (radio == null) return false;
        try { return await radio.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed; }
        catch { return false; }
    }

    public static string? WifiName()
    {
        try
        {
            var p = NetworkInformation.GetInternetConnectionProfile();
            if (p == null || !p.IsWlanConnectionProfile) return null;
            var ssid = p.WlanConnectionProfileDetails?.GetConnectedSsid();
            return string.IsNullOrWhiteSpace(ssid) ? p.ProfileName : ssid;
        }
        catch { return null; }
    }
}
