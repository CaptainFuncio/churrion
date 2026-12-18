using System.Diagnostics;
using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public static class GameLauncher
{
    public static bool Launch(GameEntry game)
    {
        try
        {
            var psi = new ProcessStartInfo(game.LaunchTarget)
            {
                UseShellExecute = true,
                Arguments = game.Arguments ?? "",
                WorkingDirectory = game.WorkingDirectory ?? ""
            };
            Process.Start(psi);
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"No se pudo lanzar {game.Title}: {ex.Message}");
            return false;
        }
    }
}
