using System.Windows;

namespace ChurrionSetup;

public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        return app.Run(new SetupWindow());
    }
}
