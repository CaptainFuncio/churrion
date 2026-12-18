using Microsoft.Win32;

namespace HandheldLauncher.Services;

public enum DeviceVendor { Unknown, Asus, Lenovo, Msi, Valve, Zotac, Ayaneo, Gpd, OneXPlayer }

public record DeviceInfo(string Name, DeviceVendor Vendor);

public static class DeviceService
{
    private static DeviceInfo? _current;

    public static DeviceInfo Current => _current ??= Detect();

    private static DeviceInfo Detect()
    {
        static string Read(string value) =>
            Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\BIOS", value, "") as string ?? "";

        var maker = Read("SystemManufacturer");
        var product = Read("SystemProductName");
        var family = Read("SystemFamily");
        var all = $"{maker} {product} {family}";
        bool Has(string s) => all.Contains(s, StringComparison.OrdinalIgnoreCase);

        if (Has("RC72")) return new("ROG Ally X", DeviceVendor.Asus);
        if (Has("RC73")) return new("ROG Xbox Ally", DeviceVendor.Asus);
        if (Has("RC71")) return new("ROG Ally", DeviceVendor.Asus);
        if (Has("Legion Go S")) return new("Legion Go S", DeviceVendor.Lenovo);
        if (Has("Legion Go") || Has("83E1")) return new("Legion Go", DeviceVendor.Lenovo);
        if (Has("Claw")) return new("MSI Claw", DeviceVendor.Msi);
        if (Has("Jupiter") || Has("Galileo")) return new("Steam Deck", DeviceVendor.Valve);
        if (Has("ZOTAC") && Has("ZONE")) return new("Zotac Zone", DeviceVendor.Zotac);
        if (Has("AYANEO") || Has("AYA NEO")) return new(string.IsNullOrWhiteSpace(product) ? "AYANEO" : product, DeviceVendor.Ayaneo);
        if (Has("GPD")) return new(string.IsNullOrWhiteSpace(product) ? "GPD" : product, DeviceVendor.Gpd);
        if (Has("ONE-NETBOOK") || Has("ONEXPLAYER")) return new(string.IsNullOrWhiteSpace(product) ? "OneXPlayer" : product, DeviceVendor.OneXPlayer);
        if (maker.Contains("ASUS", StringComparison.OrdinalIgnoreCase)) return new(product, DeviceVendor.Asus);
        if (maker.Contains("LENOVO", StringComparison.OrdinalIgnoreCase)) return new(family.Length > 0 ? family : product, DeviceVendor.Lenovo);
        return new(string.IsNullOrWhiteSpace(product) ? L.T("PC con Windows") : product, DeviceVendor.Unknown);
    }
}
