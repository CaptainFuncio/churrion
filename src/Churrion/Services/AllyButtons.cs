using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HandheldLauncher.Services;

public enum AllyKey { ArmouryCrate, ArmouryCrateHold, CommandCenter, Other }

public static class AllyButtons
{
    [DllImport("hid.dll")] private static extern void HidD_GetHidGuid(out Guid guid);
    [DllImport("hid.dll")] private static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
    [DllImport("hid.dll")] private static extern bool HidD_FreePreparsedData(IntPtr data);
    [DllImport("hid.dll")] private static extern int HidP_GetCaps(IntPtr data, byte[] caps);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SetupDiGetClassDevs(ref Guid guid, IntPtr enumerator, IntPtr parent, uint flags);
    [DllImport("setupapi.dll")]
    private static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid guid, uint index, ref DeviceInterfaceData data);
    [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref DeviceInterfaceData data, IntPtr detail,
                                                               uint size, out uint required, IntPtr info);
    [DllImport("setupapi.dll")] private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
                                                    uint creation, uint flags, IntPtr template);

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInterfaceData
    {
        public int Size;
        public Guid ClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    private const uint Present = 0x2, InterfaceFlag = 0x10, GenericRead = 0x80000000, GenericWrite = 0x40000000;
    private const uint ShareRead = 1, ShareWrite = 2, OpenExisting = 3;
    private const int HidpSuccess = 0x00110000;
    private const ushort VendorPage = 0xFF31;
    private const byte ReportId = 0x5A;

    private static bool _started;

    public static event Action<AllyKey, byte>? Pressed;

    private static int _readers;

    public static void Start()
    {
        if (_started) return;
        _started = true;
        new Thread(Scan) { IsBackground = true, Name = "AllyButtons" }.Start();
    }

    public static void EnsureRunning()
    {
        if (!_started || Volatile.Read(ref _readers) > 0) return;
        Diagnostics.Write("Botones ASUS: reconectando tras la suspensión");
        _started = false;
        Start();
    }

    private static void Scan()
    {
        foreach (var path in DevicePaths())
        {
            if (!path.Contains("vid_0b05", StringComparison.OrdinalIgnoreCase)) continue;
            var handle = CreateFile(path, GenericRead | GenericWrite, ShareRead | ShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle.IsInvalid) handle = CreateFile(path, GenericRead, ShareRead | ShareWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
            if (handle.IsInvalid) continue;

            int length = 0;
            ushort page = 0;
            if (HidD_GetPreparsedData(handle, out var data))
            {
                var caps = new byte[64];
                if (HidP_GetCaps(data, caps) == HidpSuccess)
                {
                    page = BitConverter.ToUInt16(caps, 2);
                    length = BitConverter.ToUInt16(caps, 4);
                }
                HidD_FreePreparsedData(data);
            }
            if (page != VendorPage || length < 2) { handle.Dispose(); continue; }

            Diagnostics.Write($"Botones ASUS: escuchando {path}");
            var h = handle;
            var len = length;
            new Thread(() => Read(h, len)) { IsBackground = true, Name = "AllyButtonsRead" }.Start();
        }
    }

    private static void Read(SafeFileHandle handle, int length)
    {
        var seen = new HashSet<byte>();
        Interlocked.Increment(ref _readers);
        try
        {
            using var fs = new FileStream(handle, FileAccess.Read, length, false);
            var buffer = new byte[length];
            while (true)
            {
                int n = fs.Read(buffer, 0, length);
                if (n <= 0) break;
                if (buffer[0] != ReportId || n < 2) continue;
                var code = buffer[1];
                if (code == 0) continue;
                var key = code switch
                {
                    0xA6 => AllyKey.ArmouryCrate,
                    0xA7 => AllyKey.ArmouryCrateHold,
                    0x38 => AllyKey.CommandCenter,
                    _ => AllyKey.Other
                };
                if (key == AllyKey.Other && seen.Add(code)) Diagnostics.Write($"Botones ASUS: código 0x{code:X2}");
                Pressed?.Invoke(key, code);
            }
        }
        catch (Exception ex) { Diagnostics.Write("Botones ASUS: " + ex.Message); }
        finally { Interlocked.Decrement(ref _readers); }
    }

    private static List<string> DevicePaths()
    {
        var paths = new List<string>();
        HidD_GetHidGuid(out var guid);
        var set = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, Present | InterfaceFlag);
        if (set == IntPtr.Zero || set == new IntPtr(-1)) return paths;
        try
        {
            var data = new DeviceInterfaceData { Size = Marshal.SizeOf<DeviceInterfaceData>() };
            for (uint i = 0; SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref guid, i, ref data); i++)
            {
                SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out var size, IntPtr.Zero);
                if (size == 0) continue;
                var detail = Marshal.AllocHGlobal((int)size);
                try
                {
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupDiGetDeviceInterfaceDetail(set, ref data, detail, size, out _, IntPtr.Zero))
                    {
                        var path = Marshal.PtrToStringUni(detail + 4);
                        if (!string.IsNullOrEmpty(path)) paths.Add(path);
                    }
                }
                finally { Marshal.FreeHGlobal(detail); }
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return paths;
    }
}
