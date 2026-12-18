using System.Runtime.InteropServices;

namespace HandheldLauncher.Services;

public static class UiMixer
{
    public const int Rate = 44100;
    private const int BufferSamples = Rate / 100;
    private const int BufferCount = 6;
    private const int WakeSamples = Rate * 18 / 100;
    private static readonly TimeSpan IdleClose = TimeSpan.FromSeconds(25);

    private sealed class Voice
    {
        public required short[] Data;
        public int Position;
    }

    private static readonly object Gate = new();
    private static readonly List<Voice> Voices = new();
    private static Thread? _thread;
    private static bool _running;
    private static DateTime _lastSound;

    public static void Play(short[] clip)
    {
        if (clip.Length == 0) return;
        lock (Gate)
        {
            _lastSound = DateTime.UtcNow;
            bool cold = !_running;
            Voices.Add(new Voice { Data = clip, Position = cold ? -WakeSamples : 0 });
            if (Voices.Count > 8) Voices.RemoveAt(0);
            if (cold) Start();
        }
    }

    public static void Stop()
    {
        lock (Gate)
        {
            _running = false;
            Voices.Clear();
        }
    }

    private static void Start()
    {
        _running = true;
        _thread = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "UiMixer" };
        _thread.Start();
    }

    private static void Run()
    {
        var format = new WaveFormatEx
        {
            wFormatTag = 1, nChannels = 1, nSamplesPerSec = Rate, wBitsPerSample = 16,
            nBlockAlign = 2, nAvgBytesPerSec = Rate * 2, cbSize = 0
        };
        if (waveOutOpen(out var device, WaveMapper, ref format, IntPtr.Zero, IntPtr.Zero, 0) != 0)
        {
            lock (Gate) { _running = false; Voices.Clear(); }
            return;
        }

        int headerSize = Marshal.SizeOf<WaveHdr>();
        int flagsOffset = (int)Marshal.OffsetOf<WaveHdr>(nameof(WaveHdr.dwFlags));
        var headers = new IntPtr[BufferCount];
        var data = new IntPtr[BufferCount];
        var mix = new int[BufferSamples];
        var pcm = new short[BufferSamples];
        try
        {
            for (int i = 0; i < BufferCount; i++)
            {
                data[i] = Marshal.AllocHGlobal(BufferSamples * 2);
                headers[i] = Marshal.AllocHGlobal(headerSize);
                Marshal.StructureToPtr(new WaveHdr { lpData = data[i], dwBufferLength = (uint)(BufferSamples * 2) }, headers[i], false);
                waveOutPrepareHeader(device, headers[i], (uint)headerSize);
                Fill(mix, pcm, data[i]);
                waveOutWrite(device, headers[i], (uint)headerSize);
            }

            while (true)
            {
                lock (Gate)
                {
                    if (!_running) break;
                    if (Voices.Count == 0 && DateTime.UtcNow - _lastSound > IdleClose)
                    {
                        _running = false;
                        break;
                    }
                }
                bool wrote = false;
                for (int i = 0; i < BufferCount; i++)
                {
                    if ((Marshal.ReadInt32(headers[i], flagsOffset) & WhdrDone) == 0) continue;
                    Fill(mix, pcm, data[i]);
                    waveOutWrite(device, headers[i], (uint)headerSize);
                    wrote = true;
                }
                if (!wrote) Thread.Sleep(2);
            }
        }
        finally
        {
            waveOutReset(device);
            for (int i = 0; i < BufferCount; i++)
            {
                if (headers[i] != IntPtr.Zero)
                {
                    waveOutUnprepareHeader(device, headers[i], (uint)headerSize);
                    Marshal.FreeHGlobal(headers[i]);
                }
                if (data[i] != IntPtr.Zero) Marshal.FreeHGlobal(data[i]);
            }
            waveOutClose(device);
        }
    }

    private static void Fill(int[] mix, short[] pcm, IntPtr target)
    {
        Array.Clear(mix);
        lock (Gate)
        {
            for (int v = Voices.Count - 1; v >= 0; v--)
            {
                var voice = Voices[v];
                for (int i = 0; i < mix.Length; i++)
                {
                    int at = voice.Position + i;
                    if (at < 0) continue;
                    if (at >= voice.Data.Length) break;
                    mix[i] += voice.Data[at];
                }
                voice.Position += mix.Length;
                if (voice.Position >= voice.Data.Length) Voices.RemoveAt(v);
            }
        }
        for (int i = 0; i < mix.Length; i++) pcm[i] = (short)Math.Clamp(mix[i], short.MinValue, short.MaxValue);
        Marshal.Copy(pcm, 0, target, pcm.Length);
    }

    private const uint WaveMapper = 0xFFFFFFFF;
    private const int WhdrDone = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveFormatEx
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WaveHdr
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")] private static extern int waveOutOpen(out IntPtr hWaveOut, uint uDeviceID, ref WaveFormatEx lpFormat, IntPtr dwCallback, IntPtr dwInstance, uint dwFlags);
    [DllImport("winmm.dll")] private static extern int waveOutPrepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);
    [DllImport("winmm.dll")] private static extern int waveOutUnprepareHeader(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);
    [DllImport("winmm.dll")] private static extern int waveOutWrite(IntPtr hWaveOut, IntPtr lpWaveOutHdr, uint uSize);
    [DllImport("winmm.dll")] private static extern int waveOutReset(IntPtr hWaveOut);
    [DllImport("winmm.dll")] private static extern int waveOutClose(IntPtr hWaveOut);
}
