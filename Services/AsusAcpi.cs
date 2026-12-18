using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HandheldLauncher.Services;

public static class AsusAcpi
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
                                                    uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] inBuffer, uint inSize,
                                               byte[] outBuffer, uint outSize, out uint returned, IntPtr overlapped);

    private const uint ControlCode = 0x0022240C;
    private const uint DEVS = 0x53564544;
    private const uint DSTS = 0x53545344;

    private const uint PerformanceModeId = 0x00120075;
    private const uint BatteryLimitId = 0x00120057;
    private const uint PptSpl = 0x001200A0;
    private const uint PptSppt = 0x001200A3;
    private const uint PptFppt = 0x001200C1;
    private const uint TempCpuId = 0x00120094;

    public const int MinTdp = 7, MaxTdp = 30;

    private static SafeFileHandle? _handle;
    private static bool _tried;
    private static readonly object Gate = new();

    private static SafeFileHandle? Handle
    {
        get
        {
            lock (Gate)
            {
                if (_tried) return _handle;
                _tried = true;
                var h = CreateFile(@"\\.\ATKACPI", 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
                if (h.IsInvalid) h.Dispose(); else _handle = h;
                return _handle;
            }
        }
    }

    public static bool Available => Handle != null;

    private static byte[]? Call(uint method, byte[] args)
    {
        var h = Handle;
        if (h == null) return null;
        var input = new byte[8 + args.Length];
        BitConverter.GetBytes(method).CopyTo(input, 0);
        BitConverter.GetBytes((uint)args.Length).CopyTo(input, 4);
        args.CopyTo(input, 8);
        var output = new byte[16];
        lock (Gate)
            return DeviceIoControl(h, ControlCode, input, (uint)input.Length, output, (uint)output.Length,
                                   out _, IntPtr.Zero) ? output : null;
    }

    private static bool Set(uint device, int value)
    {
        var args = new byte[8];
        BitConverter.GetBytes(device).CopyTo(args, 0);
        BitConverter.GetBytes(value).CopyTo(args, 4);
        var r = Call(DEVS, args);
        return r != null && BitConverter.ToInt32(r, 0) == 1;
    }

    private static int? Get(uint device)
    {
        var args = new byte[8];
        BitConverter.GetBytes(device).CopyTo(args, 0);
        var r = Call(DSTS, args);
        return r == null ? null : BitConverter.ToInt32(r, 0) - 65536;
    }

    public static bool Apply(PerfMode mode, int manualTdp)
    {
        if (!Available) return false;
        switch (mode)
        {
            case PerfMode.Silent: return Set(PerformanceModeId, 2);
            case PerfMode.Performance: return Set(PerformanceModeId, 0);
            case PerfMode.Turbo: return Set(PerformanceModeId, 1);
            default:
                var w = Math.Clamp(manualTdp, MinTdp, MaxTdp);
                Set(PerformanceModeId, 0);
                bool ok = Set(PptSpl, w);
                ok &= Set(PptSppt, w);
                ok &= Set(PptFppt, w);
                return ok;
        }
    }

    public static bool SetChargeLimit(int percent) => Available && Set(BatteryLimitId, Math.Clamp(percent, 40, 100));

    public static int? CpuTemperature()
    {
        var t = Get(TempCpuId);
        return t is > 0 and < 120 ? t : null;
    }
}
