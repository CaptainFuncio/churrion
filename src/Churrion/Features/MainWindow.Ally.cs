using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HandheldLauncher.Controls;
using HandheldLauncher.Models;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class MainWindow
{
    private void StartAllyButtons()
    {
        AllyButtons.Pressed += (key, code) => Dispatcher.BeginInvoke(new Action(() => OnAllyButton(key)));
        AllyButtons.Start();
    }

    private bool IsInGame()
    {
        if (_runningPid != 0 && IsAlive(_runningPid)) return true;
        if (_awaitingGamePid) return true;
        var (_, pid, full) = WindowList.Foreground();
        return pid != 0 && pid != Environment.ProcessId && full && !ForegroundTracker.IsLauncherProcess(pid);
    }

    private void OnAllyButton(AllyKey key)
    {
        if (key == AllyKey.CommandCenter && (_guideOpen || GuideAvailable)) { ToggleGuideFromDevice(); return; }
        if (!_splashDone || key != AllyKey.ArmouryCrateHold) return;
        bool front = IsActive && WindowState != WindowState.Minimized;
        if (!front || _tourOpen || _kbOpen) return;
        if (_switcherOpen) CloseSwitcher();
        else OpenSwitcher();
        SoundService.Play(UiSound.Open);
    }
}
