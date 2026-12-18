using HandheldLauncher.Models;

namespace HandheldLauncher.Services;

public interface IGameScanner
{
    string Name { get; }
    IEnumerable<GameEntry> Scan();
}
