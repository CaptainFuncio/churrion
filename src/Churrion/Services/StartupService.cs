using System.Diagnostics;
using Microsoft.Win32;

namespace HandheldLauncher.Services;

public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string WinlogonKey = @"Software\Microsoft\Windows NT\CurrentVersion\Winlogon";
    private const string ValueName = "HandheldLauncher";

    private static string ExePath => Environment.ProcessPath ?? "";

    public static bool AutoStart
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey);
            return k?.GetValue(ValueName) is string;
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) k.SetValue(ValueName, $"\"{ExePath}\"");
            else k.DeleteValue(ValueName, false);
        }
    }

    public static bool ConsoleMode
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(WinlogonKey);
            return k?.GetValue("Shell") is string s &&
                   s.Contains("HandheldLauncher", StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var k = Registry.CurrentUser.CreateSubKey(WinlogonKey);
            if (value) k.SetValue("Shell", $"\"{ExePath}\"");
            else k.DeleteValue("Shell", false);
        }
    }

    public static void Refresh()
    {
        try
        {
            if (!ExePath.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase)) return;
            var quoted = $"\"{ExePath}\"";
            using (var w = Registry.CurrentUser.OpenSubKey(WinlogonKey, true))
                if (w?.GetValue("Shell") is string s && s.Contains("HandheldLauncher", StringComparison.OrdinalIgnoreCase) && s != quoted)
                    w.SetValue("Shell", quoted);
            using (var r = Registry.CurrentUser.OpenSubKey(RunKey, true))
                if (r?.GetValue(ValueName) is string v && v.Contains("HandheldLauncher.exe", StringComparison.OrdinalIgnoreCase) && v != quoted)
                    r.SetValue(ValueName, quoted);
        }
        catch { }
    }

    public static void OpenDesktop()
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true }); } catch { }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindow(string cls, string? title);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    public static bool ExplorerRunning => Process.GetProcessesByName("explorer").Length > 0;

    public static bool TaskbarHidden
    {
        get
        {
            var tray = FindWindow("Shell_TrayWnd", null);
            return tray != IntPtr.Zero && !IsWindowVisible(tray);
        }
    }

    public static void ToggleXboxMode()
    {
        keybd_event(0x5B, 0, 0, UIntPtr.Zero);
        keybd_event(0x7A, 0, 0, UIntPtr.Zero);
        keybd_event(0x7A, 0, 0x0002, UIntPtr.Zero);
        keybd_event(0x5B, 0, 0x0002, UIntPtr.Zero);
    }
}
