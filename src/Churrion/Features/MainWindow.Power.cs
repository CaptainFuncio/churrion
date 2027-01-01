using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private const int WmPowerBroadcast = 0x0218;
    private const int PbtApmSuspend = 0x4, PbtApmResumeSuspend = 0x7, PbtApmResumeAutomatic = 0x12, PbtPowerSettingChange = 0x8013;
    private static Guid ConsoleDisplayState = new("6FE69556-704A-47A0-8F24-C28D936FDA47");
    private static Guid PowerSource = new("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548");

    private bool _asleep;
    private int _sleepGamePid;
    private IntPtr _sleepGameWindow;
    private int _wakeGen;

    private void InitPowerEvents()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            HwndSource.FromHwnd(handle)?.AddHook(PowerHook);
            RegisterPowerSettingNotification(handle, ref ConsoleDisplayState, 0);
            RegisterPowerSettingNotification(handle, ref PowerSource, 0);
        }
        catch (Exception ex) { Diagnostics.Write($"Energía: {ex.Message}"); }
    }

    private IntPtr PowerHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmPowerBroadcast) return IntPtr.Zero;
        switch ((int)wParam)
        {
            case PbtApmSuspend:
                OnSleep();
                break;
            case PbtApmResumeSuspend:
            case PbtApmResumeAutomatic:
                OnWake();
                break;
            case PbtPowerSettingChange when lParam != IntPtr.Zero:
                var setting = Marshal.PtrToStructure<PowerBroadcastSetting>(lParam);
                if (setting.PowerSetting == ConsoleDisplayState)
                {
                    if (setting.Data == 0) OnSleep();
                    else if (setting.Data == 1) OnWake();
                }
                else if (setting.PowerSetting == PowerSource && setting.Data == 0)
                    ApplyChargeLimit("cargador conectado");
                break;
        }
        return IntPtr.Zero;
    }

    private void OnSleep()
    {
        if (_asleep) return;
        _asleep = true;
        if (_sessionStart != null) _sessionSleepAt = DateTime.UtcNow;
        _wakeGen++;
        _sleepGamePid = 0;
        _sleepGameWindow = IntPtr.Zero;
        try
        {
            var (h, pid, _) = WindowList.Foreground();
            bool launcherFront = pid == Environment.ProcessId || (IsActive && WindowState != WindowState.Minimized);
            if (!launcherFront && pid != 0 && IsInGame())
            {
                _sleepGamePid = pid;
                _sleepGameWindow = h;
            }
        }
        catch { }
        Diagnostics.Write(_sleepGamePid != 0 ? $"Suspensión con el juego {_sleepGamePid} delante" : "Suspensión");
        FreezeGames();
    }

    private void SleepNow()
    {
        FreezeGames();
        PowerService.Sleep(_settings.ConsoleSleep);
        var check = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        check.Tick += (_, _) =>
        {
            check.Stop();
            if (!_asleep && ProcessFreezer.Any) ProcessFreezer.ThawAll();
        };
        check.Start();
    }

    private void FreezeGames()
    {
        if (!_settings.ConsoleSleep || ProcessFreezer.Any) return;
        try
        {
            var roots = new List<int>();
            if (_runningPid != 0 && IsAlive(_runningPid)) roots.Add(_runningPid);
            if (_sleepGamePid != 0) roots.Add(_sleepGamePid);
            roots.RemoveAll(ForegroundTracker.IsLauncherProcess);
            if (roots.Count == 0) return;
            int n = ProcessFreezer.Freeze(roots);
            Diagnostics.Write($"Suspensión: {n} procesos del juego congelados");
        }
        catch (Exception ex) { Diagnostics.Write($"Suspensión: {ex.Message}"); }
    }

    private void OnWake()
    {
        if (!_asleep) return;
        _asleep = false;
        if (_sessionSleepAt is { } at)
        {
            _sessionSleep += DateTime.UtcNow - at;
            _sessionSleepAt = null;
        }
        Diagnostics.Write("Reanudación");
        _glassKey = "";
        ScheduleGlass();
        if (ProcessFreezer.Any) ProcessFreezer.ThawAll();
        AllyButtons.EnsureRunning();
        ApplyChargeLimit("reanudación");
        if (_sleepGamePid != 0) _ = ReturnToGameAfterWakeAsync(_sleepGamePid, _sleepGameWindow, ++_wakeGen);
    }

    private async Task ReturnToGameAfterWakeAsync(int pid, IntPtr window, int gen)
    {
        int stable = 0;
        await Task.Delay(700);
        for (int attempt = 0; attempt < 16 && gen == _wakeGen && !_asleep; attempt++)
        {
            if (!IsAlive(pid)) return;
            var (_, front, _) = WindowList.Foreground();
            if (front == pid)
            {
                if (++stable >= 3) { Diagnostics.Write("Reanudación: juego de vuelta delante"); return; }
            }
            else
            {
                stable = 0;
                if (front == Environment.ProcessId || IsActive) WindowState = WindowState.Minimized;
                var target = GameWindowOf(pid, window);
                if (target != IntPtr.Zero) WindowList.ForceForeground(target);
                EnterGameMode();
            }
            await Task.Delay(600);
        }
    }

    private static IntPtr GameWindowOf(int pid, IntPtr remembered)
    {
        if (remembered != IntPtr.Zero && IsWindow(remembered) && WindowPid(remembered) == pid) return remembered;
        try
        {
            foreach (var w in WindowList.List(Environment.ProcessId))
                if (w.Pid == pid) return w.Handle;
        }
        catch { }
        return IntPtr.Zero;
    }

    private static int WindowPid(IntPtr h)
    {
        GetWindowThreadProcessId(h, out var pid);
        return (int)pid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerBroadcastSetting
    {
        public Guid PowerSetting;
        public uint DataLength;
        public int Data;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr recipient, ref Guid powerSetting, int flags);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(IntPtr h);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
}
