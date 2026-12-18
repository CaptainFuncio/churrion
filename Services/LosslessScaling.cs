using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Xml.Linq;

namespace HandheldLauncher.Services;

public static class LosslessScaling
{
    [DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    private const uint KeyUp = 0x0002;
    private static string? _exe;
    private static bool _searched;

    public static string? ExePath
    {
        get
        {
            if (_searched) return _exe;
            _searched = true;
            var dir = SteamScanner.InstallDir(SteamScanner.LosslessScalingAppId);
            var exe = dir == null ? null : Path.Combine(dir, "LosslessScaling.exe");
            _exe = exe != null && File.Exists(exe) ? exe : null;
            return _exe;
        }
    }

    public static bool Installed => ExePath != null;

    public static bool Running => Process.GetProcessesByName("LosslessScaling").Length > 0;

    public static string SettingsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Lossless Scaling", "Settings.xml");

    private static string RestorePath => Path.Combine(AppPaths.Root, "lossless_restore.json");

    private static XElement? MainProfile(XDocument doc)
    {
        var profiles = doc.Root?.Element("GameProfiles")?.Elements("Profile").ToList();
        if (profiles == null || profiles.Count == 0) return null;
        return profiles.FirstOrDefault(p => (string?)p.Element("Title") is null or "" or "Default") ?? profiles[0];
    }

    private static void Stop()
    {
        foreach (var p in Process.GetProcessesByName("LosslessScaling"))
        {
            try { p.Kill(); p.WaitForExit(3000); }
            catch { }
            finally { p.Dispose(); }
        }
    }

    public static string? ReadHotkey()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return null;
            var root = XDocument.Load(SettingsPath).Root;
            var key = root?.Element("Hotkey")?.Value?.Trim();
            if (string.IsNullOrEmpty(key)) return null;
            var mods = (root?.Element("HotkeyModifierKeys")?.Value ?? "")
                .Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(m => m switch { "Control" => "Ctrl", "Windows" => "Win", var x => x })
                .OrderBy(m => m switch { "Ctrl" => 0, "Alt" => 1, "Shift" => 2, _ => 3 });
            return string.Join("+", mods.Append(key));
        }
        catch { return null; }
    }

    public static bool IsLosslessProcess(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.ProcessName.Equals("LosslessScaling", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public static bool IsScaling() => Running && WindowList.HasFullscreenWindow("LosslessScaling");

    public static bool EnsureGameProfile(string exe, string gameTitle, IReadOnlyDictionary<string, string> values)
    {
        if (!File.Exists(SettingsPath)) return false;
        try
        {
            var doc = XDocument.Load(SettingsPath);
            var list = doc.Root?.Element("GameProfiles");
            if (list == null || MainProfile(doc) is not { } main) return false;
            var before = doc.ToString(SaveOptions.DisableFormatting);

            var profile = list.Elements("Profile").FirstOrDefault(p =>
                string.Equals((string?)p.Element("Path"), exe, StringComparison.OrdinalIgnoreCase));
            if (profile == null)
            {
                profile = new XElement(main);
                profile.Element("Path")?.Remove();
                var title = profile.Element("Title");
                var path = new XElement("Path", exe);
                if (title != null) title.AddAfterSelf(path);
                else profile.AddFirst(path);
                list.Add(profile);
            }

            SetValue(profile, "Title", $"{gameTitle} · Churrion");
            SetValue(profile, "AutoScale", "true");
            if (profile.Element("AutoScaleDelay") is { } delay && (delay.Value == "0" || delay.Value.Length == 0)) delay.Value = "3";
            foreach (var (name, value) in values)
                if (profile.Element(name) is { } el) el.Value = value;

            if (doc.ToString(SaveOptions.DisableFormatting) == before) return false;
            Stop();
            doc.Save(SettingsPath);
            return true;
        }
        catch { return false; }
    }

    private static void SetValue(XElement profile, string name, string value)
    {
        if (profile.Element(name) is { } el) el.Value = value;
        else profile.Add(new XElement(name, value));
    }

    public static void RestartMinimized()
    {
        if (ExePath == null) return;
        Stop();
        try
        {
            Process.Start(new ProcessStartInfo(ExePath, "-StartMinimized")
            {
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Minimized,
                WorkingDirectory = Path.GetDirectoryName(ExePath)
            });
        }
        catch { }
    }

    public static void Restore()
    {
        if (!File.Exists(RestorePath)) return;
        bool wasRunning = Running;
        Stop();
        try
        {
            var original = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(RestorePath));
            if (original != null && File.Exists(SettingsPath))
            {
                var doc = XDocument.Load(SettingsPath);
                if (MainProfile(doc) is { } profile)
                {
                    foreach (var (name, value) in original)
                        if (profile.Element(name) is { } el) el.Value = value;
                    doc.Save(SettingsPath);
                }
            }
            File.Delete(RestorePath);
        }
        catch { }
        if (wasRunning) EnsureRunning();
    }

    public static void EnsureRunning()
    {
        if (ExePath == null || Running) return;
        try
        {
            Process.Start(new ProcessStartInfo(ExePath, "-StartMinimized")
            {
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Minimized,
                WorkingDirectory = Path.GetDirectoryName(ExePath)
            });
        }
        catch { }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx, Dy;
        public uint Data, Flags, Time;
        public IntPtr Extra;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Vk, Scan;
        public uint Flags, Time;
        public IntPtr Extra;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, Input[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint type);

    private static Input Key(byte vk, bool up) => new()
    {
        Type = 1,
        U = new InputUnion
        {
            Keyboard = new KeyboardInput
            {
                Vk = vk,
                Scan = (ushort)MapVirtualKey(vk, 0),
                Flags = up ? KeyUp : 0
            }
        }
    };

    public static bool SendHotkey(string hotkey)
    {
        var keys = new List<byte>();
        foreach (var part in hotkey.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var vk = part.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => (byte)0x11,
                "ALT" => (byte)0x12,
                "SHIFT" => (byte)0x10,
                "WIN" => (byte)0x5B,
                var p when p.Length == 1 && char.IsLetterOrDigit(p[0]) => (byte)p[0],
                var p when p.Length is 2 or 3 && p[0] == 'F' && int.TryParse(p[1..], out var f) && f is >= 1 and <= 24 => (byte)(0x6F + f),
                _ => (byte)0
            };
            if (vk == 0) return false;
            keys.Add(vk);
        }
        if (keys.Count == 0) return false;

        var size = Marshal.SizeOf<Input>();
        uint sent = 0;
        foreach (var k in keys)
        {
            sent += SendInput(1, new[] { Key(k, false) }, size);
            Thread.Sleep(25);
        }
        Thread.Sleep(60);
        for (int i = keys.Count - 1; i >= 0; i--)
        {
            sent += SendInput(1, new[] { Key(keys[i], true) }, size);
            Thread.Sleep(15);
        }
        if (sent == (uint)keys.Count * 2) return true;
        foreach (var k in keys) keybd_event(k, 0, 0, UIntPtr.Zero);
        for (int i = keys.Count - 1; i >= 0; i--) keybd_event(keys[i], 0, KeyUp, UIntPtr.Zero);
        return true;
    }
}
