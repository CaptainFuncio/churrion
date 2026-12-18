using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;

namespace HandheldLauncher.Services;

public sealed record PerfSample(double? Fps, double? FrameMs, int? Cpu, int? Gpu, int? Temp, double? Watts,
    double? RamUsed, double? RamTotal, int? Battery, bool Charging, TimeSpan? BatteryLeft);

public sealed class PerfSampler : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PdhValue
    {
        public IntPtr Name;
        public uint Status;
        public uint Pad;
        public double Value;
    }

    [DllImport("kernel32.dll")] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhOpenQuery(string? source, IntPtr user, out IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhAddEnglishCounter(IntPtr query, string path, IntPtr user, out IntPtr counter);
    [DllImport("pdh.dll")] private static extern uint PdhCollectQueryData(IntPtr query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern uint PdhGetFormattedCounterArray(IntPtr counter, uint format, ref uint size, out uint count, IntPtr buffer);
    [DllImport("pdh.dll")] private static extern uint PdhCloseQuery(IntPtr query);

    private const uint PdhFmtDouble = 0x200, PdhMoreData = 0x800007D2;
    private const uint RtssSignature = 0x52545353;

    private readonly SystemStats _cpu = new();
    private IntPtr _query, _gpuCounter;
    private bool _gpuReady;

    public bool RtssFound { get; private set; }

    public PerfSampler()
    {
        try
        {
            if (PdhOpenQuery(null, IntPtr.Zero, out _query) == 0 &&
                PdhAddEnglishCounter(_query, @"\GPU Engine(*engtype_3D)\Utilization Percentage", IntPtr.Zero, out _gpuCounter) == 0)
            {
                PdhCollectQueryData(_query);
                _gpuReady = true;
            }
        }
        catch { _gpuReady = false; }
    }

    public PerfSample Sample(int foregroundPid, bool wantGpu)
    {
        var (fps, frame) = ReadRtss(foregroundPid);
        int? gpu = wantGpu ? ReadGpu() : null;
        double? used = null, total = null;
        var mem = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref mem))
        {
            total = mem.TotalPhys / 1073741824.0;
            used = (mem.TotalPhys - mem.AvailPhys) / 1073741824.0;
        }
        var (pct, charging, hasBattery) = SystemStatus.Battery();
        double? watts = SystemStats.BatteryWatts() is double w ? Math.Abs(w) : null;
        return new PerfSample(fps, frame, _cpu.CpuUsage(), gpu, Perf.Backend.CpuTemperature(), watts, used, total,
            hasBattery ? pct : null, charging, hasBattery && !charging ? SystemStatus.BatteryTimeLeft() : null);
    }

    private int? ReadGpu()
    {
        if (!_gpuReady) return null;
        try
        {
            if (PdhCollectQueryData(_query) != 0) return null;
            uint size = 0;
            uint status = PdhGetFormattedCounterArray(_gpuCounter, PdhFmtDouble, ref size, out var count, IntPtr.Zero);
            if (status != PdhMoreData || size == 0) return null;
            var buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArray(_gpuCounter, PdhFmtDouble, ref size, out count, buffer) != 0) return null;
                double sum = 0;
                int stride = Marshal.SizeOf<PdhValue>();
                for (int i = 0; i < count; i++)
                {
                    var v = Marshal.PtrToStructure<PdhValue>(buffer + i * stride);
                    if (v.Status == 0) sum += v.Value;
                }
                return (int)Math.Clamp(Math.Round(sum), 0, 100);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        catch { return null; }
    }

    private (double? Fps, double? FrameMs) ReadRtss(int foregroundPid)
    {
        try
        {
            using var map = MemoryMappedFile.OpenExisting("RTSSSharedMemoryV2", MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
            if (view.ReadUInt32(0) != RtssSignature) { RtssFound = false; return (null, null); }
            RtssFound = true;
            uint entrySize = view.ReadUInt32(8), arrOffset = view.ReadUInt32(12), arrSize = view.ReadUInt32(16);
            long best = -1;
            uint bestTime = 0;
            for (uint i = 0; i < arrSize; i++)
            {
                long e = arrOffset + (long)i * entrySize;
                if (e + 284 > view.Capacity) break;
                uint pid = view.ReadUInt32(e);
                if (pid == 0) continue;
                uint t1 = view.ReadUInt32(e + 272), frames = view.ReadUInt32(e + 276);
                if (frames == 0) continue;
                if (pid == foregroundPid) { best = e; break; }
                if (t1 > bestTime) { bestTime = t1; best = e; }
            }
            if (best < 0) return (null, null);
            uint time0 = view.ReadUInt32(best + 268), time1 = view.ReadUInt32(best + 272), count = view.ReadUInt32(best + 276), frameTime = view.ReadUInt32(best + 280);
            double? fps = time1 > time0 ? 1000.0 * count / (time1 - time0) : null;
            double? ms = frameTime > 0 ? frameTime / 1000.0 : fps is double f && f > 0 ? 1000 / f : null;
            return (fps, ms);
        }
        catch
        {
            RtssFound = false;
            return (null, null);
        }
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        _query = IntPtr.Zero;
    }
}
