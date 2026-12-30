using System.IO;
using System.Windows;
using System.Windows.Threading;
using HandheldLauncher.Services;

namespace HandheldLauncher;

public partial class App : Application
{
    public App()
    {
        DispatcherUnhandledException += OnUiException;
        TaskScheduler.UnobservedTaskException += (_, e) => { Log(e.Exception); e.SetObserved(); };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => { if (e.ExceptionObject is Exception ex) Log(ex); };
    }

    private const string InstanceName = @"Local\Churrion.HandheldLauncher";
    private const string ShowSignalName = @"Local\Churrion.HandheldLauncher.Show";
    private static Mutex? _instance;
    private static EventWaitHandle? _showSignal;

    protected override void OnStartup(StartupEventArgs e)
    {
        if (!AcquireInstance(e.Args.Contains("--restart")))
        {
            try { EventWaitHandle.OpenExisting(ShowSignalName).Set(); } catch { }
            Environment.Exit(0);
            return;
        }
        ListenForShow();
        var settings = SettingsService.Load();
        ThemeService.AccentOverride = settings.Accent;
        ThemeService.PanelOpacity = settings.GlassOpacity;
        ThemeService.Light = settings.LightMode;
        if (settings.ReducedMotion)
            System.Windows.Media.Animation.Timeline.DesiredFrameRateProperty.OverrideMetadata(
                typeof(System.Windows.Media.Animation.Timeline), new FrameworkPropertyMetadata { DefaultValue = 30 });
        ThemeService.Apply(settings.Theme);
        Customization.Apply(settings);
        Task.Run(SteamInstaller.RemoveDebugFlag);
        Task.Run(StartupService.Refresh);
        base.OnStartup(e);
    }

    private static bool AcquireInstance(bool waitForPrevious)
    {
        _instance = new Mutex(true, InstanceName, out var first);
        if (first) return true;
        if (!waitForPrevious) return false;
        try { return _instance.WaitOne(15000); }
        catch (AbandonedMutexException) { return true; }
    }

    private void ListenForShow()
    {
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, ShowSignalName);
        var signal = _showSignal;
        new Thread(() =>
        {
            while (signal.WaitOne())
                Dispatcher.BeginInvoke(() => (MainWindow as MainWindow)?.ShowFromOtherInstance());
        }) { IsBackground = true }.Start();
    }

    private static void OnUiException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log(e.Exception);
        e.Handled = true;
    }

    public static void Log(Exception ex)
    {
        try
        {
            File.AppendAllText(Path.Combine(AppPaths.Root, "crash.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}\n\n");
        }
        catch { }
    }
}
