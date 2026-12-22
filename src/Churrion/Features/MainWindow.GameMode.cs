using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Windows;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private bool _gameMode;
    private int _gameModeGen;

    private void EnterGameMode()
    {
        if (_gameMode || !_splashDone) return;
        _gameMode = true;
        var gen = ++_gameModeGen;

        if (!_settings.PerfShortcut && !_settings.GuideOverlay) _pad.Stop();
        _statusTimer.Stop();
        _progressTimer.Stop();
        _rescanTimer.Stop();
        SetBackgroundPriority(true);
        Diagnostics.Write("Modo juego: activado");

        _ = Dispatcher.InvokeAsync(async () =>
        {
            await Task.Delay(6000);
            if (!_gameMode || gen != _gameModeGen) return;
            foreach (var g in _all) { ResetCover(g); ResetBanner(g); }
            _blurCache.Clear();
            _blurOrder.Clear();
            _art.TrimMemory();
            await Task.Run(TrimProcessMemory);
        });
    }

    private void ExitGameMode()
    {
        if (!_gameMode) return;
        _gameMode = false;
        _gameModeGen++;
        SetBackgroundPriority(false);
        _statusTimer.Start();
        UpdateStatusBar();
        UpdateDownloadTimer();
        UpdateCovers();
        Diagnostics.Write("Modo juego: desactivado");
    }

    private static void TrimProcessMemory()
    {
        try
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            using var p = Process.GetCurrentProcess();
            SetProcessWorkingSetSize(p.Handle, -1, -1);
        }
        catch { }
    }

    private static void SetBackgroundPriority(bool background)
    {
        try
        {
            using var p = Process.GetCurrentProcess();
            p.PriorityClass = background ? ProcessPriorityClass.BelowNormal : ProcessPriorityClass.Normal;
            var state = new PowerThrottlingState
            {
                Version = 1,
                ControlMask = ThrottleExecutionSpeed,
                StateMask = background ? ThrottleExecutionSpeed : 0
            };
            SetProcessInformation(p.Handle, ProcessPowerThrottling, ref state, Marshal.SizeOf<PowerThrottlingState>());
        }
        catch { }
    }

    private const int ProcessPowerThrottling = 4;
    private const uint ThrottleExecutionSpeed = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerThrottlingState
    {
        public uint Version;
        public uint ControlMask;
        public uint StateMask;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessInformation(IntPtr process, int infoClass, ref PowerThrottlingState info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, nint min, nint max);
}
