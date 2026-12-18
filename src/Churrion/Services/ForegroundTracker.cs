using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace HandheldLauncher.Services;

public class ForegroundTracker : IDisposable
{
    private delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc,
                                                 uint pid, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int max);

    private const uint EventSystemForeground = 3, OutOfContext = 0;

    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "TextInputHost",
        "LockApp", "SystemSettings", "ApplicationFrameHost", "Taskmgr", "dwm",
        "ShellHost", "ShellAppRuntime", "PickerHost", "OpenWith", "CredentialUIBroker", "consent", "LogonUI",
        "SecurityHealthSystray", "UserOOBEBroker", "SystemSettingsAdminFlows", "smartscreen", "WindowsInternal.ComposableShell.Experiences.TextInput.InputApp",
        "steam", "steamwebhelper", "EpicGamesLauncher", "EpicWebHelper", "GalaxyClient", "EADesktop",
        "UbisoftConnect", "upc", "UplayWebCore", "Battle.net", "Agent", "EALauncher", "EABackgroundService", "EALocalHostSvc", "XboxPcApp", "GameBar",
        "ArmouryCrate", "ArmouryCrateSE", "ArmouryCrate.UserSessionHelper", "GHelper",
        "UbisoftGameLauncher", "UbisoftGameLauncher64", "UplayService", "UbisoftExtension", "upc_overlay",
        "EasyAntiCheat", "EasyAntiCheat_EOS", "EasyAntiCheat_EOS_Setup", "start_protected_game", "BEService", "BattlEye",
        "CrashReportClient", "UnityCrashHandler64", "UnityCrashHandler32", "vc_redist.x64", "vc_redist.x86", "DXSETUP", "dotNetFx",
        "XboxGameBarWidgets", "GameBarFTServer", "GameBarElevatedFT_Alias", "XboxGameBarSpotify", "GameBarPresenceWriter",
        "nvidia overlay", "NVIDIA Share", "NVIDIA app", "nvcontainer", "ScreenClippingHost", "SnippingTool", "Widgets", "WidgetBoard",
        "WidgetService", "PhoneExperienceHost", "CrossDeviceResume", "RtkUWP", "LogiOverlay", "AMDRSServ", "RadeonSoftware", "ApCent"
    };

    private readonly WinEventProc _proc;
    private readonly IntPtr _hook;
    private readonly int _ownPid = Environment.ProcessId;

    public int LastPid { get; private set; }
    public string LastTitle { get; private set; } = "";

    public event Action<int>? ForegroundChanged;

    public ForegroundTracker()
    {
        _proc = OnEvent;
        _hook = SetWinEventHook(EventSystemForeground, EventSystemForeground, IntPtr.Zero, _proc, 0, 0, OutOfContext);
    }

    private void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        try
        {
            GetWindowThreadProcessId(hwnd, out var pid);
            if (pid == 0 || pid == _ownPid) return;
            using var p = Process.GetProcessById((int)pid);
            if (Ignored.Contains(p.ProcessName)) return;

            var sb = new StringBuilder(256);
            GetWindowText(hwnd, sb, sb.Capacity);
            var title = sb.ToString();
            if (string.IsNullOrWhiteSpace(title)) title = p.ProcessName;

            LastPid = (int)pid;
            LastTitle = title;
            ForegroundChanged?.Invoke(LastPid);
        }
        catch { }
    }

    private static readonly HashSet<string> Everyday = new(StringComparer.OrdinalIgnoreCase)
    {
        "Claude", "chrome", "msedge", "firefox", "zen", "brave", "opera", "opera_gx", "vivaldi", "Discord", "Spotify",
        "WindowsTerminal", "powershell", "pwsh", "cmd", "conhost", "Code", "devenv", "rider64", "notepad", "Notepad",
        "WINWORD", "EXCEL", "POWERPNT", "OUTLOOK", "olk", "Teams", "ms-teams", "Slack", "WhatsApp", "Telegram",
        "obs64", "vlc", "Photos", "CalculatorApp", "explorer", "SystemSettings",
        "XboxGameBarWidgets", "GameBar", "GameBarFTServer", "nvidia overlay", "NVIDIA Share", "NVIDIA app", "ScreenClippingHost",
        "SnippingTool", "Widgets", "WidgetBoard", "PhoneExperienceHost", "ApCent", "RSI Launcher", "EADesktop", "steamwebhelper"
    };

    public static bool IsEverydayApp(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return Everyday.Contains(p.ProcessName);
        }
        catch { return true; }
    }

    public static bool IsLauncherProcess(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return Ignored.Contains(p.ProcessName);
        }
        catch { return true; }
    }

    public bool LastIsRunning()
    {
        if (LastPid == 0) return false;
        try { using var p = Process.GetProcessById(LastPid); return !p.HasExited; }
        catch { return false; }
    }

    public async Task<bool> CloseLastAsync()
    {
        if (LastPid == 0) return false;
        try
        {
            using var p = Process.GetProcessById(LastPid);
            p.CloseMainWindow();
            var exited = await Task.Run(() => p.WaitForExit(3000));
            if (!exited) p.Kill(entireProcessTree: true);
            LastPid = 0;
            LastTitle = "";
            return true;
        }
        catch { return false; }
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWinEvent(_hook);
    }
}
