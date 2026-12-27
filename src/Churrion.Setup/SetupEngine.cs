using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Management.Deployment;

namespace ChurrionSetup;

public sealed class SetupChoices
{
    public string Language { get; set; } = "es";
    public bool AutoStart { get; set; } = true;
    public bool DesktopShortcut { get; set; } = true;
    public bool LaunchWhenDone { get; set; } = true;
    public bool GamingHome { get; set; } = true;
    public bool Update { get; set; }
    public string? SgdbKey { get; set; }
}

public sealed class SetupFailed(string message) : Exception(message);

public static class SetupEngine
{
    public const string PackageName = "Funcio.Churrion";
    public const string Publisher = "CN=HandheldLauncher";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string GamingKey = @"Software\Microsoft\Windows\CurrentVersion\GamingConfiguration";
    private const string GamingValue = "GamingHomeApp";
    private const string RunValue = "HandheldLauncher";
    private const string UnlockKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock";
    private const string UnlockValue = "AllowDevelopmentWithoutDevLicense";

    public static string Version =>
        Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";

    public static bool HasPayload =>
        Assembly.GetExecutingAssembly().GetManifestResourceInfo("Churrion.msix") != null &&
        Assembly.GetExecutingAssembly().GetManifestResourceInfo("Churrion.cer") != null;

    public static string LogPath { get; } = Path.Combine(Path.GetTempPath(), "ChurrionSetup.log");

    private static void Log(string line)
    {
        try { File.AppendAllText(LogPath, $"{DateTime.Now:HH:mm:ss.fff}  {line}{Environment.NewLine}"); } catch { }
    }

    public static async Task<string> InstallAsync(SetupChoices c, Action<int, double> report)
    {
        try { File.WriteAllText(LogPath, ""); } catch { }
        Log($"Churrion setup {Version} on Windows {Environment.OSVersion.Version}");
        try
        {
            return await InstallCoreAsync(c, report);
        }
        catch (Exception e)
        {
            Log("ERROR " + e);
            throw new SetupFailed(e.Message + "\n" + S.F("Registro guardado en {0}", LogPath));
        }
    }

    private static async Task<string> InstallCoreAsync(SetupChoices c, Action<int, double> report)
    {
        report(0, 0);
        if (Environment.OSVersion.Version.Build < 26100)
            throw new SetupFailed(S.T("Churrion necesita Windows 11 24H2 o posterior."));
        if (!HasPayload)
            throw new SetupFailed(S.T("Este instalador no contiene el paquete de Churrion."));
        await Task.Delay(300);

        report(1, 0);
        var work = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ChurrionSetup-" + Guid.NewGuid().ToString("N")[..8])).FullName;
        try
        {
            var msix = Path.Combine(work, "Churrion.msix");
            var cer = Path.Combine(work, "Churrion.cer");
            await Task.Run(() =>
            {
                Extract("Churrion.msix", msix, p => report(1, p));
                Extract("Churrion.cer", cer, null);
            });

            Log("Payload extracted");
            report(2, 0);
            await Task.Run(() => TrustCertificate(cer));
            Log("Certificate trusted");
            await Task.Run(StopRunningApp);
            int? previous = ReadUnlock();
            WriteUnlock(1);
            try
            {
                await AddPackageAsync(msix, p => report(2, p));
            }
            finally
            {
                if (previous != 1) WriteUnlock(previous ?? 0);
            }

            Log("Package deployed");
            report(3, 0);
            var (aumid, exe) = FindApp();
            Log("App " + aumid);
            await RemoveOtherPackagesAsync();
            FixConsoleShell(exe);
            ApplyGamingHome(c, aumid);
            ApplyShortcuts(c, aumid, exe);
            report(3, 1);

            report(4, 0);
            if (!c.Update) WriteChoices(c);
            await Task.Delay(250);
            report(4, 1);
            Log("Done");
            return aumid;
        }
        finally
        {
            try { Directory.Delete(work, true); } catch { }
        }
    }

    public static int RunUpdate()
    {
        var link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Churrion.lnk");
        bool autoStart;
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey)) autoStart = run?.GetValue(RunValue) != null;
        var c = new SetupChoices { Update = true, Language = S.Lang, AutoStart = autoStart, DesktopShortcut = File.Exists(link) };
        string? aumid = null, error = null;
        try { aumid = Task.Run(() => InstallAsync(c, (_, _) => { })).GetAwaiter().GetResult(); }
        catch (Exception e) { error = e.Message; }
        try
        {
            var dir = Directory.CreateDirectory(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HandheldLauncher")).FullName;
            File.WriteAllText(Path.Combine(dir, "update-result.json"),
                JsonSerializer.Serialize(new Dictionary<string, object?> { ["Ok"] = error == null, ["Error"] = error, ["Version"] = Version }));
        }
        catch { }
        try { Launch(aumid ?? FindApp().Aumid); } catch { }
        return error == null ? 0 : 1;
    }

    public static void Launch(string aumid) =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{aumid}") { UseShellExecute = true });

    private static void Extract(string resource, string target, Action<double>? progress)
    {
        using var src = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
                        ?? throw new SetupFailed(S.T("Este instalador no contiene el paquete de Churrion."));
        using var dst = File.Create(target);
        var buffer = new byte[1 << 20];
        long total = Math.Max(1, src.Length), done = 0;
        int read;
        while ((read = src.Read(buffer, 0, buffer.Length)) > 0)
        {
            dst.Write(buffer, 0, read);
            done += read;
            progress?.Invoke(done / (double)total);
        }
    }

    private static void TrustCertificate(string path)
    {
        using var cert = new X509Certificate2(File.ReadAllBytes(path));
        using var store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine);
        store.Open(OpenFlags.ReadWrite);
        store.Add(cert);
    }

    private static int? ReadUnlock()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = root.OpenSubKey(UnlockKey);
        return k?.GetValue(UnlockValue) is int v ? v : null;
    }

    private static void WriteUnlock(int value)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var k = root.CreateSubKey(UnlockKey);
            k.SetValue(UnlockValue, value, RegistryValueKind.DWord);
        }
        catch { }
    }

    private static void StopRunningApp()
    {
        foreach (var p in Process.GetProcessesByName("HandheldLauncher"))
        {
            try
            {
                Log($"Closing running Churrion (pid {p.Id})");
                p.Kill(true);
                p.WaitForExit(5000);
            }
            catch (Exception e) { Log("Close failed: " + e.Message); }
            finally { p.Dispose(); }
        }
    }

    private static async Task AddPackageAsync(string msix, Action<double> progress)
    {
        Log("AddPackageAsync " + msix);
        var op = await Task.Run(() => new PackageManager().AddPackageAsync(new Uri(msix), null,
            DeploymentOptions.ForceApplicationShutdown | DeploymentOptions.ForceUpdateFromAnyVersion));
        var last = new[] { Environment.TickCount64 };
        var lastPct = new[] { uint.MaxValue };
        op.Progress = (_, p) =>
        {
            if (p.percentage != lastPct[0])
            {
                lastPct[0] = p.percentage;
                Interlocked.Exchange(ref last[0], Environment.TickCount64);
                Log($"Progress {p.state} {p.percentage} %");
            }
            progress(p.percentage / 100.0);
        };
        var done = new TaskCompletionSource<DeploymentResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        op.Completed = (o, status) =>
        {
            Log("Deployment status " + status);
            if (status == AsyncStatus.Canceled) { done.TrySetException(new SetupFailed(S.T("La instalación se canceló."))); return; }
            try { done.TrySetResult(o.GetResults()); }
            catch (Exception e)
            {
                var code = status == AsyncStatus.Error ? $" (0x{o.ErrorCode?.HResult:X8})" : "";
                done.TrySetException(new SetupFailed(e.Message + code));
            }
        };
        while (!done.Task.IsCompleted)
        {
            await Task.WhenAny(done.Task, Task.Delay(1000));
            if (done.Task.IsCompleted) break;
            var status = op.Status;
            if (status != AsyncStatus.Started)
            {
                Log("Deployment status polled " + status);
                if (status == AsyncStatus.Completed)
                {
                    try { done.TrySetResult(op.GetResults()); } catch (Exception e) { done.TrySetException(new SetupFailed(e.Message)); }
                }
                else if (status == AsyncStatus.Canceled) done.TrySetException(new SetupFailed(S.T("La instalación se canceló.")));
                else done.TrySetException(new SetupFailed($"0x{op.ErrorCode?.HResult:X8} {op.ErrorCode?.Message}"));
                break;
            }
            if (Environment.TickCount64 - Interlocked.Read(ref last[0]) > 180_000)
            {
                Log("Deployment stalled for 3 minutes, cancelling");
                try { op.Cancel(); } catch { }
                throw new SetupFailed(S.T("La instalación no avanza. Cierra Churrion y la experiencia de pantalla completa si la estás usando, y vuelve a intentarlo."));
            }
        }
        var result = await done.Task;
        Log($"Result activity {result.ActivityId} error {result.ExtendedErrorCode?.HResult:X8} {result.ErrorText}");
        if (result.ExtendedErrorCode != null && result.ExtendedErrorCode.HResult != 0)
            throw new SetupFailed(string.IsNullOrWhiteSpace(result.ErrorText) ? result.ExtendedErrorCode.Message : result.ErrorText);
    }

    private static async Task RemoveOtherPackagesAsync()
    {
        var pm = new PackageManager();
        List<Windows.ApplicationModel.Package> others;
        try
        {
            others = pm.FindPackagesForUser(string.Empty)
                .Where(p => p.Id.Publisher == Publisher && p.Id.Name != PackageName && File.Exists(Path.Combine(p.InstalledLocation.Path, "HandheldLauncher.exe")))
                .ToList();
        }
        catch (Exception e)
        {
            Log("Previous packages not checked: " + e.Message);
            return;
        }
        foreach (var p in others)
        {
            try
            {
                Log("Removing previous package " + p.Id.FullName);
                await pm.RemovePackageAsync(p.Id.FullName);
            }
            catch (Exception e) { Log("Previous package not removed: " + e.Message); }
        }
    }

    private static void ApplyGamingHome(SetupChoices c, string aumid)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(GamingKey);
            var current = k.GetValue(GamingValue) as string;
            bool ours = current != null &&
                        (current.Contains(".HandheldLauncher_", StringComparison.OrdinalIgnoreCase) ||
                         current.StartsWith(PackageName + "_", StringComparison.OrdinalIgnoreCase));
            if (c.Update ? ours : c.GamingHome)
            {
                k.SetValue(GamingValue, aumid);
                Log("Full screen experience home set to " + aumid);
            }
        }
        catch (Exception e) { Log("Full screen experience home not set: " + e.Message); }
    }

    public static bool GamingHomeIsOurs()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(GamingKey);
            return k?.GetValue(GamingValue) is string v && v.StartsWith(PackageName + "_", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static void FixConsoleShell(string exe)
    {
        if (exe.Length == 0) return;
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows NT\CurrentVersion\Winlogon", true);
            if (k?.GetValue("Shell") is string s && s.Contains("HandheldLauncher", StringComparison.OrdinalIgnoreCase))
            {
                k.SetValue("Shell", $"\"{exe}\"");
                Log("Console mode path updated");
            }
        }
        catch (Exception e) { Log("Console mode path not updated: " + e.Message); }
    }

    private static (string Aumid, string Exe) FindApp()
    {
        var pm = new PackageManager();
        var pkg = pm.FindPackagesForUser(string.Empty, PackageName, Publisher)
                    .OrderByDescending(p => p.Id.Version.Major * 1_000_000L + p.Id.Version.Minor * 1_000L + p.Id.Version.Build)
                    .FirstOrDefault();
        if (pkg == null) throw new SetupFailed(S.T("No se pudo instalar"));
        string exe = "";
        try { exe = Path.Combine(pkg.InstalledLocation.Path, "HandheldLauncher.exe"); } catch { }
        return (pkg.Id.FamilyName + "!App", exe);
    }

    private static void ApplyShortcuts(SetupChoices c, string aumid, string exe)
    {
        var target = $"shell:AppsFolder\\{aumid}";
        using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            if (c.AutoStart) run.SetValue(RunValue, $"explorer.exe {target}");
            else run.DeleteValue(RunValue, false);
        }
        var link = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Churrion.lnk");
        if (!c.DesktopShortcut)
        {
            try { if (File.Exists(link)) File.Delete(link); } catch { }
            return;
        }
        try
        {
            var shell = (IShellLinkW)new ShellLink();
            shell.SetPath("explorer.exe");
            shell.SetArguments(target);
            shell.SetDescription("Churrion");
            if (exe.Length > 0) shell.SetIconLocation(exe, 0);
            ((System.Runtime.InteropServices.ComTypes.IPersistFile)shell).Save(link, false);
        }
        catch { }
    }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.Guid("00021401-0000-0000-C000-000000000046")]
    private class ShellLink { }

    [System.Runtime.InteropServices.ComImport]
    [System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
    [System.Runtime.InteropServices.Guid("000214F9-0000-0000-C000-000000000046")]
    private interface IShellLinkW
    {
        void GetPath([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] System.Text.StringBuilder file, int max, IntPtr data, int flags);
        void GetIDList(out IntPtr list);
        void SetIDList(IntPtr list);
        void GetDescription([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] System.Text.StringBuilder name, int max);
        void SetDescription([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string name);
        void GetWorkingDirectory([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] System.Text.StringBuilder dir, int max);
        void SetWorkingDirectory([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string dir);
        void GetArguments([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] System.Text.StringBuilder args, int max);
        void SetArguments([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string args);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int cmd);
        void SetShowCmd(int cmd);
        void GetIconLocation([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] System.Text.StringBuilder path, int max, out int index);
        void SetIconLocation([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string path, int index);
        void SetRelativePath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string path, int reserved);
        void Resolve(IntPtr hwnd, int flags);
        void SetPath([System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] string file);
    }

    private static void WriteChoices(SetupChoices c)
    {
        var dir = Directory.CreateDirectory(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HandheldLauncher")).FullName;
        var data = new Dictionary<string, object?>
        {
            ["Language"] = c.Language
        };
        if (c.SgdbKey is { } key && System.Text.RegularExpressions.Regex.IsMatch(key, "^[0-9a-fA-F]{32}$"))
            data["SteamGridDbKey"] = key.ToLowerInvariant();
        File.WriteAllText(Path.Combine(dir, "setup-choices.json"), JsonSerializer.Serialize(data));
    }
}
