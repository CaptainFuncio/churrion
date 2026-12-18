using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace HandheldLauncher.Services;

public record BtDevice(string Name, bool Paired, bool Connected, DeviceInformation Info);

public class BluetoothService
{
    private static readonly string[] Props = { "System.Devices.Aep.IsConnected", "System.Devices.Aep.IsPaired" };

    public async Task<List<BtDevice>> ListAsync(bool paired)
    {
        var result = new List<BtDevice>();
        var selectors = new[]
        {
            BluetoothDevice.GetDeviceSelectorFromPairingState(paired),
            BluetoothLEDevice.GetDeviceSelectorFromPairingState(paired)
        };
        foreach (var selector in selectors)
        {
            try
            {
                var found = await DeviceInformation.FindAllAsync(selector, Props, DeviceInformationKind.AssociationEndpoint);
                foreach (var d in found)
                {
                    if (string.IsNullOrWhiteSpace(d.Name) || result.Any(x => x.Info.Id == d.Id || x.Name == d.Name)) continue;
                    bool connected = d.Properties.TryGetValue("System.Devices.Aep.IsConnected", out var v) && v is bool b && b;
                    result.Add(new BtDevice(d.Name, paired, connected, d));
                }
            }
            catch { }
        }
        return result.OrderByDescending(x => x.Connected).ThenBy(x => x.Name).ToList();
    }

    public async Task<bool> PairAsync(BtDevice device)
    {
        try
        {
            var custom = device.Info.Pairing.Custom;
            void OnRequested(DeviceInformationCustomPairing s, DevicePairingRequestedEventArgs a) => a.Accept();
            custom.PairingRequested += OnRequested;
            try
            {
                var r = await custom.PairAsync(
                    DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch | DevicePairingKinds.DisplayPin);
                return r.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired;
            }
            finally { custom.PairingRequested -= OnRequested; }
        }
        catch { return false; }
    }

    public async Task<bool> UnpairAsync(BtDevice device)
    {
        try
        {
            var r = await device.Info.Pairing.UnpairAsync();
            return r.Status is DeviceUnpairingResultStatus.Unpaired or DeviceUnpairingResultStatus.AlreadyUnpaired;
        }
        catch { return false; }
    }
}
