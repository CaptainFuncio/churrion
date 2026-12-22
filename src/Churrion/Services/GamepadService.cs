using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace HandheldLauncher.Services;

public enum PadButton { Up, Down, Left, Right, A, B, X, Y, Start, Back, LB, RB, LT, RT, Guide }

public class GamepadService
{
    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_GAMEPAD
    {
        public ushort wButtons;
        public byte bLeftTrigger, bRightTrigger;
        public short sThumbLX, sThumbLY, sThumbRX, sThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_STATE
    {
        public uint dwPacketNumber;
        public XINPUT_GAMEPAD Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_VIBRATION
    {
        public ushort Left, Right;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XINPUT_BATTERY_INFORMATION
    {
        public byte Type, Level;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetStateBasic(uint userIndex, out XINPUT_STATE state);

    [DllImport("xinput1_4.dll", EntryPoint = "#100")]
    private static extern uint XInputGetStateEx(uint userIndex, out XINPUT_STATE state);

    private static bool _noEx;

    private static uint XInputGetState(uint userIndex, out XINPUT_STATE state)
    {
        if (!_noEx)
        {
            try { return XInputGetStateEx(userIndex, out state); }
            catch (EntryPointNotFoundException) { _noEx = true; }
        }
        return XInputGetStateBasic(userIndex, out state);
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputSetState(uint userIndex, ref XINPUT_VIBRATION vibration);

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetBatteryInformation(uint userIndex, byte devType, out XINPUT_BATTERY_INFORMATION info);

    private const ushort DPAD_UP = 0x0001, DPAD_DOWN = 0x0002, DPAD_LEFT = 0x0004, DPAD_RIGHT = 0x0008,
                         START = 0x0010, BACK = 0x0020, LSHOULDER = 0x0100, RSHOULDER = 0x0200, GUIDE = 0x0400,
                         BTN_A = 0x1000, BTN_B = 0x2000, BTN_X = 0x4000, BTN_Y = 0x8000;
    private const int StickDeadzone = 16000;

    private static readonly TimeSpan RepeatDelay = TimeSpan.FromMilliseconds(350);
    private static readonly TimeSpan RepeatRate = TimeSpan.FromMilliseconds(110);
    private static readonly TimeSpan FastRate = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan FastAfter = TimeSpan.FromMilliseconds(1400);
    private static readonly TimeSpan RescanEvery = TimeSpan.FromSeconds(1);

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Dictionary<PadButton, DateTime> _nextFire = new();
    private readonly Dictionary<PadButton, DateTime> _since = new();
    private readonly HashSet<PadButton> _held = new();
    private readonly HashSet<PadButton> _now = new();

    private int _slot = -1;
    private DateTime _nextScan;
    private uint _lastPacket;

    public event Action<PadButton>? ButtonPressed;
    public event Action<bool>? ConnectionChanged;

    private readonly DispatcherTimer _rumbleStop = new();
    private int _rumbleSlot = -1;
    private bool _scanned;

    public GamepadService()
    {
        _timer.Tick += (_, _) => Poll();
        _rumbleStop.Tick += (_, _) => StopRumble();
    }

    public bool Connected => _slot >= 0;
    public bool IsHeld(PadButton b) => _held.Contains(b);

    public void Rumble(double strength, int ms)
    {
        if (_slot < 0) return;
        StopRumble();
        var v = (ushort)Math.Round(Math.Clamp(strength, 0, 1) * 65535);
        var vib = new XINPUT_VIBRATION { Left = v, Right = v };
        try { if (XInputSetState((uint)_slot, ref vib) != 0) return; }
        catch { return; }
        _rumbleSlot = _slot;
        _rumbleStop.Interval = TimeSpan.FromMilliseconds(Math.Max(16, ms));
        _rumbleStop.Start();
    }

    private void StopRumble()
    {
        _rumbleStop.Stop();
        if (_rumbleSlot < 0) return;
        var off = new XINPUT_VIBRATION();
        try { XInputSetState((uint)_rumbleSlot, ref off); } catch { }
        _rumbleSlot = -1;
    }

    public (bool Wireless, int Level)? Battery()
    {
        if (_slot < 0) return null;
        try
        {
            if (XInputGetBatteryInformation((uint)_slot, 0, out var info) != 0 || info.Type == 0) return null;
            return (info.Type is 2 or 3, Math.Clamp((int)info.Level, 0, 3));
        }
        catch { return null; }
    }

    private bool _seed = true;

    public void Start()
    {
        if (_timer.IsEnabled) return;
        _seed = true;
        _timer.Start();
    }
    public void Stop() { StopRumble(); _timer.Stop(); _held.Clear(); }

    private void Poll()
    {
        var t = DateTime.UtcNow;
        XINPUT_STATE s = default;

        if (_slot >= 0 && XInputGetState((uint)_slot, out s) != 0)
        {
            _slot = -1;
            ConnectionChanged?.Invoke(false);
        }

        if (_slot < 0)
        {
            _held.Clear();
            if (t < _nextScan) return;
            _nextScan = t + RescanEvery;
            for (uint i = 0; i < 4; i++)
                if (XInputGetState(i, out s) == 0) { _slot = (int)i; break; }
            bool first = !_scanned;
            _scanned = true;
            if (_slot < 0) return;
            if (!first) ConnectionChanged?.Invoke(true);
        }

        if (_seed)
        {
            _seed = false;
            _lastPacket = s.dwPacketNumber;
            Collect(s);
            foreach (var btn in _now)
            {
                _held.Add(btn);
                _nextFire[btn] = t + TimeSpan.FromDays(1);
                _since[btn] = t;
            }
            return;
        }

        if (s.dwPacketNumber == _lastPacket && _held.Count == 0) return;
        _lastPacket = s.dwPacketNumber;

        Collect(s);
        Fire(t);
    }

    private void Collect(XINPUT_STATE s)
    {
        var b = s.Gamepad.wButtons;
        var lx = s.Gamepad.sThumbLX;
        var ly = s.Gamepad.sThumbLY;
        _now.Clear();
        if ((b & DPAD_UP) != 0 || ly > StickDeadzone) _now.Add(PadButton.Up);
        if ((b & DPAD_DOWN) != 0 || ly < -StickDeadzone) _now.Add(PadButton.Down);
        if ((b & DPAD_LEFT) != 0 || lx < -StickDeadzone) _now.Add(PadButton.Left);
        if ((b & DPAD_RIGHT) != 0 || lx > StickDeadzone) _now.Add(PadButton.Right);
        if ((b & BTN_A) != 0) _now.Add(PadButton.A);
        if ((b & BTN_B) != 0) _now.Add(PadButton.B);
        if ((b & BTN_X) != 0) _now.Add(PadButton.X);
        if ((b & BTN_Y) != 0) _now.Add(PadButton.Y);
        if ((b & START) != 0) _now.Add(PadButton.Start);
        if ((b & BACK) != 0) _now.Add(PadButton.Back);
        if ((b & GUIDE) != 0) _now.Add(PadButton.Guide);
        if ((b & LSHOULDER) != 0) _now.Add(PadButton.LB);
        if ((b & RSHOULDER) != 0) _now.Add(PadButton.RB);
        if (s.Gamepad.bLeftTrigger > 120) _now.Add(PadButton.LT);
        if (s.Gamepad.bRightTrigger > 120) _now.Add(PadButton.RT);
    }

    private void Fire(DateTime t)
    {
        foreach (var btn in _now)
        {
            bool repeatable = btn <= PadButton.Right || btn is PadButton.LB or PadButton.RB;
            if (_held.Add(btn))
            {
                _nextFire[btn] = t + RepeatDelay;
                _since[btn] = t;
                ButtonPressed?.Invoke(btn);
            }
            else if (repeatable && t >= _nextFire[btn])
            {
                bool fast = btn <= PadButton.Right && t - _since[btn] >= FastAfter;
                _nextFire[btn] = t + (fast ? FastRate : RepeatRate);
                ButtonPressed?.Invoke(btn);
            }
        }
        _held.RemoveWhere(h => !_now.Contains(h));
    }
}
