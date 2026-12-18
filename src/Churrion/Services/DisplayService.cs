using System.Runtime.InteropServices;

namespace HandheldLauncher.Services;

public static class DisplayService
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2;
        public int dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? device, int mode, ref DEVMODE dm);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettings(ref DEVMODE dm, int flags);

    private const int EnumCurrent = -1, DmDisplayFrequency = 0x400000, CdsUpdateRegistry = 0x01;

    private static DEVMODE NewMode() => new() { dmSize = (short)Marshal.SizeOf<DEVMODE>() };

    public static int Current()
    {
        var dm = NewMode();
        return EnumDisplaySettings(null, EnumCurrent, ref dm) ? dm.dmDisplayFrequency : 0;
    }

    public static List<int> Available()
    {
        var cur = NewMode();
        if (!EnumDisplaySettings(null, EnumCurrent, ref cur)) return new();
        var set = new SortedSet<int>();
        var dm = NewMode();
        for (int i = 0; EnumDisplaySettings(null, i, ref dm); i++)
        {
            if (dm.dmPelsWidth == cur.dmPelsWidth && dm.dmPelsHeight == cur.dmPelsHeight && dm.dmDisplayFrequency > 1)
                set.Add(dm.dmDisplayFrequency);
            dm = NewMode();
        }
        return set.ToList();
    }

    public static bool Set(int hz)
    {
        var dm = NewMode();
        if (!EnumDisplaySettings(null, EnumCurrent, ref dm)) return false;
        if (dm.dmDisplayFrequency == hz) return true;
        dm.dmDisplayFrequency = hz;
        dm.dmFields = DmDisplayFrequency;
        return ChangeDisplaySettings(ref dm, CdsUpdateRegistry) == 0;
    }
}
