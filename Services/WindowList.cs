using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace HandheldLauncher.Services;

public sealed record OpenWindow(IntPtr Handle, string Title, string Process, string? ExePath, int Pid);

public static class WindowList
{
    private delegate bool EnumProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc proc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder s, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, StringBuilder s, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int cmd);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out int value, int size);
    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool QueryFullProcessImageName(IntPtr h, uint flags, StringBuilder name, ref uint size);

    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rect Monitor, Work;
        public uint Flags;
    }

    private const int GwlExStyle = -20, DwmCloaked = 14, SwRestore = 9;
    private const long WsExToolWindow = 0x80;
    private const uint GwOwner = 4, WmClose = 0x0010, QueryLimited = 0x1000;

    private static readonly HashSet<string> SkipClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow"
    };

    private static readonly HashSet<string> SkipProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "TextInputHost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "LockApp", "GameBar",
        "XboxGameBarWidgets", "GameBarFTServer", "nvidia overlay", "ScreenClippingHost", "Widgets", "WidgetBoard"
    };

    public static List<OpenWindow> List(int excludePid)
    {
        var list = new List<OpenWindow>();
        EnumWindows((h, _) =>
        {
            try
            {
                if (!IsWindowVisible(h) || GetWindow(h, GwOwner) != IntPtr.Zero) return true;
                if ((GetWindowLongPtr(h, GwlExStyle).ToInt64() & WsExToolWindow) != 0) return true;
                if (DwmGetWindowAttribute(h, DwmCloaked, out var cloaked, 4) == 0 && cloaked != 0) return true;
                var cls = new StringBuilder(256);
                GetClassName(h, cls, cls.Capacity);
                if (SkipClasses.Contains(cls.ToString())) return true;
                var title = new StringBuilder(512);
                GetWindowText(h, title, title.Capacity);
                if (title.Length == 0) return true;
                GetWindowThreadProcessId(h, out var pid);
                if (pid == 0 || pid == excludePid) return true;
                using var p = Process.GetProcessById((int)pid);
                if (SkipProcesses.Contains(p.ProcessName)) return true;
                list.Add(new OpenWindow(h, title.ToString(), p.ProcessName, ExePath(pid), (int)pid));
            }
            catch { }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public static string? ExePath(uint pid)
    {
        var h = OpenProcess(QueryLimited, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            uint size = (uint)sb.Capacity;
            return QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { CloseHandle(h); }
    }

    public static void Activate(IntPtr h)
    {
        if (IsIconic(h)) ShowWindow(h, SwRestore);
        ForceForeground(h);
    }

    public static void Close(IntPtr h) => PostMessage(h, WmClose, IntPtr.Zero, IntPtr.Zero);

    public static void ForceForeground(IntPtr h)
    {
        var fg = GetForegroundWindow();
        if (fg == h) return;
        uint fgThread = GetWindowThreadProcessId(fg, out _);
        uint own = GetCurrentThreadId();
        keybd_event(0x12, 0, 0, UIntPtr.Zero);
        keybd_event(0x12, 0, 0x0002, UIntPtr.Zero);
        bool attached = fgThread != 0 && fgThread != own && AttachThreadInput(own, fgThread, true);
        try
        {
            BringWindowToTop(h);
            SetForegroundWindow(h);
        }
        finally
        {
            if (attached) AttachThreadInput(own, fgThread, false);
        }
    }

    public static bool IsLarge(IntPtr h)
    {
        if (!GetWindowRect(h, out var r)) return false;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(h, 2), ref info)) return false;
        var m = info.Monitor;
        long area = (long)(m.Right - m.Left) * (m.Bottom - m.Top);
        long win = (long)Math.Max(0, Math.Min(r.Right, m.Right) - Math.Max(r.Left, m.Left)) *
                   Math.Max(0, Math.Min(r.Bottom, m.Bottom) - Math.Max(r.Top, m.Top));
        return area > 0 && win >= area * 0.6;
    }

    public static bool HasFullscreenWindow(string processName)
    {
        bool found = false;
        var pids = System.Diagnostics.Process.GetProcessesByName(processName).Select(p => { var id = p.Id; p.Dispose(); return id; }).ToHashSet();
        if (pids.Count == 0) return false;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var pid);
            if (!pids.Contains((int)pid) || !IsWindowVisible(h)) return true;
            if (GetWindowRect(h, out var r))
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (GetMonitorInfo(MonitorFromWindow(h, 2), ref info))
                {
                    var m = info.Monitor;
                    if (r.Right - r.Left >= (m.Right - m.Left) * 0.9 && r.Bottom - r.Top >= (m.Bottom - m.Top) * 0.9)
                    {
                        found = true;
                        return false;
                    }
                }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static (IntPtr Handle, int Pid, bool Fullscreen) Foreground()
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero) return (h, 0, false);
        GetWindowThreadProcessId(h, out var pid);
        bool full = false;
        if (GetWindowRect(h, out var r))
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(MonitorFromWindow(h, 2), ref info))
            {
                var m = info.Monitor;
                long area = (long)(m.Right - m.Left) * (m.Bottom - m.Top);
                long win = (long)(Math.Min(r.Right, m.Right) - Math.Max(r.Left, m.Left)) *
                           (Math.Min(r.Bottom, m.Bottom) - Math.Max(r.Top, m.Top));
                full = area > 0 && win >= area * 0.9;
            }
        }
        return (h, (int)pid, full);
    }
}
