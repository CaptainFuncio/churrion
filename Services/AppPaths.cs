using System.IO;

namespace HandheldLauncher.Services;

public static class AppPaths
{
    public static readonly string Root = Directory.CreateDirectory(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HandheldLauncher")).FullName;

    public static readonly string Art = Directory.CreateDirectory(Path.Combine(Root, "art")).FullName;

    public static readonly string CustomArt = Directory.CreateDirectory(Path.Combine(Art, "custom")).FullName;
}
