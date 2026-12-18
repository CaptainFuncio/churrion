using System.Management;

namespace HandheldLauncher.Services;

public class BrightnessService
{
    private int _pending = -1;
    private bool _running;
    private readonly object _gate = new();

    public static int? Get()
    {
        try
        {
            using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            foreach (ManagementObject o in s.Get())
                using (o) return Convert.ToInt32(o["CurrentBrightness"]);
        }
        catch { }
        return null;
    }

    public void Set(int percent)
    {
        lock (_gate)
        {
            _pending = Math.Clamp(percent, 0, 100);
            if (_running) return;
            _running = true;
        }

        Task.Run(() =>
        {
            while (true)
            {
                int v;
                lock (_gate)
                {
                    if (_pending < 0) { _running = false; return; }
                    v = _pending;
                    _pending = -1;
                }
                try
                {
                    using var s = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
                    foreach (ManagementObject o in s.Get())
                        using (o) { o.InvokeMethod("WmiSetBrightness", new object[] { 1u, (byte)v }); break; }
                }
                catch { }
            }
        });
    }
}
