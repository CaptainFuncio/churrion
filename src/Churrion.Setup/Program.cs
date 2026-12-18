using System.Windows;

namespace ChurrionSetup;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (args.Any(a => a.Equals("--update", StringComparison.OrdinalIgnoreCase)))
            return SetupEngine.RunUpdate();
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        return app.Run(new SetupWindow());
    }
}
