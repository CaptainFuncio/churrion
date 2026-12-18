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

    protected override void OnStartup(StartupEventArgs e)
    {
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
