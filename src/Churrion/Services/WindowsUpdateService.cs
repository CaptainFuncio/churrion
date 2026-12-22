using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace HandheldLauncher.Services;

public sealed record SystemUpdate(string Id, string Title, bool Driver, long Size);

public sealed record UpdateProgress(string Stage, int Index, int Total, string? Title, int Installed, bool Reboot, string? Message);

public static class WindowsUpdateService
{
    private static string ProgressFile => Path.Combine(AppPaths.Root, "wu-progress.json");
    private static string ScriptFile => Path.Combine(AppPaths.Root, "wu-install.ps1");

    public static Task<List<SystemUpdate>> SearchAsync() => Task.Run(() =>
    {
        var list = new List<SystemUpdate>();
        var type = Type.GetTypeFromProgID("Microsoft.Update.Session") ?? throw new InvalidOperationException("Windows Update");
        dynamic session = Activator.CreateInstance(type)!;
        session.ClientApplicationID = "Churrion";
        dynamic searcher = session.CreateUpdateSearcher();
        dynamic result = searcher.Search("IsInstalled=0 and IsHidden=0");
        dynamic updates = result.Updates;
        int count = updates.Count;
        for (int i = 0; i < count; i++)
        {
            dynamic u = updates.Item(i);
            string id = u.Identity.UpdateID;
            string title = u.Title;
            int kind = u.Type;
            decimal size = u.MaxDownloadSize;
            list.Add(new SystemUpdate(id, title, kind == 2, (long)size));
        }
        Diagnostics.Write($"Windows Update: {list.Count} disponibles");
        return list;
    });

    public static bool StartInstall(IEnumerable<SystemUpdate> updates)
    {
        try { File.Delete(ProgressFile); } catch { }
        File.WriteAllText(ScriptFile, Script);
        var ids = string.Join(",", updates.Select(u => u.Id));
        var psi = new ProcessStartInfo("powershell.exe",
            $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{ScriptFile}\" -Out \"{ProgressFile}\" -Ids \"{ids}\"")
        {
            UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden
        };
        try
        {
            Process.Start(psi);
            Diagnostics.Write("Windows Update: instalación iniciada");
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            Diagnostics.Write("Windows Update: permiso denegado");
            return false;
        }
    }

    public static UpdateProgress? ReadProgress()
    {
        try
        {
            if (!File.Exists(ProgressFile)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(ProgressFile));
            var r = doc.RootElement;
            string S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
            int I(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt32() : 0;
            bool B(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.True;
            return new UpdateProgress(S("stage"), I("index"), I("total"), S("title"), I("installed"), B("reboot"), S("message"));
        }
        catch { return null; }
    }

    public static void Restart()
    {
        try { Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { CreateNoWindow = true, UseShellExecute = false }); }
        catch (Exception ex) { Diagnostics.Write($"Reinicio: {ex.Message}"); }
    }

    private const string Script = """
param([string]$Out, [string]$Ids)
$ErrorActionPreference = 'Stop'
function W($o) { $o | ConvertTo-Json -Compress | Set-Content -LiteralPath $Out -Encoding UTF8 }
try {
    $s = New-Object -ComObject Microsoft.Update.Session
    $s.ClientApplicationID = 'Churrion'
    W @{ stage = 'search' }
    $r = $s.CreateUpdateSearcher().Search('IsInstalled=0 and IsHidden=0')
    $want = $Ids -split ','
    $list = @()
    foreach ($u in $r.Updates) {
        if ($want -contains $u.Identity.UpdateID) {
            if (-not $u.EulaAccepted) { $u.AcceptEula() }
            $list += $u
        }
    }
    $n = $list.Count
    $ok = 0
    $reboot = $false
    for ($i = 0; $i -lt $n; $i++) {
        $one = New-Object -ComObject Microsoft.Update.UpdateColl
        [void]$one.Add($list[$i])
        W @{ stage = 'download'; index = $i; total = $n; title = $list[$i].Title }
        $d = $s.CreateUpdateDownloader()
        $d.Updates = $one
        [void]$d.Download()
        W @{ stage = 'install'; index = $i; total = $n; title = $list[$i].Title }
        $inst = $s.CreateUpdateInstaller()
        $inst.Updates = $one
        $res = $inst.Install()
        if ($res.ResultCode -eq 2 -or $res.ResultCode -eq 3) { $ok++ }
        if ($res.RebootRequired) { $reboot = $true }
    }
    W @{ stage = 'done'; total = $n; installed = $ok; reboot = $reboot }
}
catch {
    W @{ stage = 'error'; message = $_.Exception.Message }
}
""";
}
