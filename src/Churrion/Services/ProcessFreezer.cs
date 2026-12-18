using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace HandheldLauncher.Services;

public static class ProcessFreezer
{
    private const uint SuspendResume = 0x0800, Snapshot = 0x2;

    private sealed record Frozen(int Pid, long Start);

    private static readonly List<Frozen> _frozen = new();
    private static readonly object _lock = new();

    private static string StatePath => Path.Combine(AppPaths.Root, "frozen.json");

    public static bool Any { get { lock (_lock) return _frozen.Count > 0; } }

    public static int Freeze(IEnumerable<int> roots)
    {
        lock (_lock)
        {
            var targets = new HashSet<int>();
            var tree = Children();
            foreach (var r in roots.Where(p => p > 0 && p != Environment.ProcessId)) Collect(r, tree, targets);
            foreach (var pid in targets)
            {
                if (_frozen.Any(f => f.Pid == pid) || StartOf(pid) is not long start) continue;
                if (Call(pid, true)) _frozen.Add(new Frozen(pid, start));
                else Diagnostics.Write($"Suspensión: no se pudo congelar {pid}");
            }
            Save();
            return _frozen.Count;
        }
    }

    public static void ThawAll()
    {
        lock (_lock)
        {
            if (_frozen.Count == 0) Load();
            foreach (var f in _frozen)
                if (StartOf(f.Pid) == f.Start) Call(f.Pid, false);
            _frozen.Clear();
            try { File.Delete(StatePath); } catch { }
        }
    }

    private static void Collect(int pid, Dictionary<int, List<int>> tree, HashSet<int> into)
    {
        if (pid == Environment.ProcessId || !into.Add(pid)) return;
        if (tree.TryGetValue(pid, out var kids))
            foreach (var k in kids) Collect(k, tree, into);
    }

    private static long? StartOf(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.StartTime.ToUniversalTime().Ticks;
        }
        catch { return null; }
    }

    private static bool Call(int pid, bool suspend)
    {
        var h = OpenProcess(SuspendResume, false, (uint)pid);
        if (h == IntPtr.Zero) return false;
        try { return (suspend ? NtSuspendProcess(h) : NtResumeProcess(h)) == 0; }
        finally { CloseHandle(h); }
    }

    private static Dictionary<int, List<int>> Children()
    {
        var map = new Dictionary<int, List<int>>();
        var snap = CreateToolhelp32Snapshot(Snapshot, 0);
        if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return map;
        try
        {
            var e = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
            for (bool ok = Process32First(snap, ref e); ok; ok = Process32Next(snap, ref e))
            {
                int parent = (int)e.ParentProcessId, pid = (int)e.ProcessId;
                if (parent == pid) continue;
                if (!map.TryGetValue(parent, out var list)) map[parent] = list = new List<int>();
                list.Add(pid);
            }
        }
        finally { CloseHandle(snap); }
        return map;
    }

    private static void Save()
    {
        try { File.WriteAllText(StatePath, JsonSerializer.Serialize(_frozen)); } catch { }
    }

    private static void Load()
    {
        try
        {
            if (File.Exists(StatePath) && JsonSerializer.Deserialize<List<Frozen>>(File.ReadAllText(StatePath)) is { } list)
                _frozen.AddRange(list);
        }
        catch { }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId, Threads, ParentProcessId;
        public int PriorityClassBase;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")] private static extern bool Process32First(IntPtr snap, ref ProcessEntry e);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")] private static extern bool Process32Next(IntPtr snap, ref ProcessEntry e);
    [DllImport("ntdll.dll")] private static extern int NtSuspendProcess(IntPtr h);
    [DllImport("ntdll.dll")] private static extern int NtResumeProcess(IntPtr h);
}
