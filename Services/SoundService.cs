using System.IO;
using System.Media;

namespace HandheldLauncher.Services;

public enum UiSound { Move, Select, Back, Open, Done, Tab, Apply, Error, Startup, Notice, Achievement, Warning, Connect, Disconnect, Launch, PowerOff }

public static class SoundService
{
    private static readonly Dictionary<UiSound, short[]> Players = new();
    private static DateTime _lastMove;

    private static bool _enabled = true;

    public static bool Enabled
    {
        get => _enabled;
        set
        {
            _enabled = value;
            if (!value) UiMixer.Stop();
        }
    }

    public static readonly (string Id, string Name)[] Kits =
    {
        ("classic", "Clásico"),
        ("soft", "Suave"),
        ("crystal", "Cristal"),
        ("wood", "Madera"),
        ("retro", "Retro 8 bits"),
        ("minimal", "Mínimo")
    };

    public static string Kit { get; private set; } = "classic";

    private enum Voice { Sine, Triangle, Square, Bell, Wood, Tick }

    private sealed record Spec((double Freq, double Seconds)[] Notes, double Volume);

    public static void Init()
    {
        BuildKit(Kit);
        _startup = Task.Run(LoadStartup);
    }

    public static void SetKit(string? id)
    {
        var kit = Kits.Any(k => k.Id == id) ? id! : "classic";
        bool ready;
        lock (Players) ready = Players.Count > 0;
        if (kit == Kit && ready) return;
        Kit = kit;
        if (ready) BuildKit(kit);
    }

    private static void BuildKit(string kit)
    {
        var (voice, decay, specs) = KitSpecs(kit);
        AddSystemSounds(specs);
        var built = new Dictionary<UiSound, short[]>();
        foreach (var (sound, spec) in specs) built[sound] = Make(spec.Notes, spec.Volume, voice, decay);
        lock (Players)
        {
            Players.Clear();
            foreach (var (k, v) in built) Players[k] = v;
        }
    }

    private static Spec S(double volume, params (double, double)[] notes) => new(notes, volume);

    private static void AddSystemSounds(Dictionary<UiSound, Spec> specs)
    {
        var select = specs[UiSound.Select];
        double f = select.Notes[0].Freq, v = select.Volume;
        double t = Math.Max(0.03, select.Notes[0].Seconds);
        specs[UiSound.Notice] = S(v, (f, t * 1.4), (f * 1.26, t * 1.4), (f * 1.5, t * 3));
        specs[UiSound.Achievement] = S(v * 1.1, (f, t * 1.6), (f * 1.26, t * 1.6), (f * 1.5, t * 1.6), (f * 2, t * 6));
        specs[UiSound.Warning] = S(v * 1.05, (f * 0.6, t * 2.4), (f * 0.5, t * 2.4), (f * 0.6, t * 2.4), (f * 0.5, t * 3.6));
        specs[UiSound.Connect] = S(v, (f * 0.75, t * 1.4), (f * 1.12, t * 2.4));
        specs[UiSound.Disconnect] = S(v, (f * 1.12, t * 1.4), (f * 0.75, t * 2.4));
        specs[UiSound.Launch] = S(v * 1.1, (f * 0.5, t * 1.8), (f * 0.75, t * 1.8), (f, t * 1.8), (f * 1.5, t * 7));
        specs[UiSound.PowerOff] = S(v * 1.05, (f * 1.5, t * 2.2), (f, t * 2.2), (f * 0.75, t * 2.2), (f * 0.5, t * 7));
    }

    private static (Voice Voice, double Decay, Dictionary<UiSound, Spec> Specs) KitSpecs(string kit) => kit switch
    {
        "soft" => (Voice.Triangle, 3.0, new()
        {
            [UiSound.Move] = S(0.16, (784, 0.05)),
            [UiSound.Select] = S(0.22, (523, 0.06), (659, 0.09)),
            [UiSound.Back] = S(0.2, (587, 0.06), (440, 0.09)),
            [UiSound.Open] = S(0.18, (440, 0.05), (659, 0.07)),
            [UiSound.Done] = S(0.22, (523, 0.08), (659, 0.08), (784, 0.18)),
            [UiSound.Tab] = S(0.15, (659, 0.04), (784, 0.06)),
            [UiSound.Apply] = S(0.2, (587, 0.06), (880, 0.1)),
            [UiSound.Error] = S(0.24, (220, 0.1), (196, 0.14))
        }),
        "crystal" => (Voice.Bell, 3.2, new()
        {
            [UiSound.Move] = S(0.11, (2637, 0.07)),
            [UiSound.Select] = S(0.16, (1760, 0.05), (2637, 0.14)),
            [UiSound.Back] = S(0.15, (2093, 0.05), (1568, 0.12)),
            [UiSound.Open] = S(0.14, (1568, 0.05), (2349, 0.12)),
            [UiSound.Done] = S(0.16, (1568, 0.08), (2093, 0.08), (3136, 0.28)),
            [UiSound.Tab] = S(0.11, (2349, 0.04), (3136, 0.08)),
            [UiSound.Apply] = S(0.15, (2093, 0.06), (3136, 0.16)),
            [UiSound.Error] = S(0.2, (440, 0.1), (330, 0.18))
        }),
        "wood" => (Voice.Wood, 8.0, new()
        {
            [UiSound.Move] = S(0.24, (1046, 0.05)),
            [UiSound.Select] = S(0.28, (659, 0.06), (988, 0.08)),
            [UiSound.Back] = S(0.26, (784, 0.06), (523, 0.08)),
            [UiSound.Open] = S(0.24, (587, 0.05), (880, 0.07)),
            [UiSound.Done] = S(0.28, (523, 0.07), (659, 0.07), (1046, 0.14)),
            [UiSound.Tab] = S(0.2, (880, 0.04), (1175, 0.05)),
            [UiSound.Apply] = S(0.26, (784, 0.06), (1175, 0.09)),
            [UiSound.Error] = S(0.3, (262, 0.08), (196, 0.12))
        }),
        "retro" => (Voice.Square, 2.2, new()
        {
            [UiSound.Move] = S(0.08, (1760, 0.025)),
            [UiSound.Select] = S(0.1, (988, 0.04), (1319, 0.05)),
            [UiSound.Back] = S(0.1, (784, 0.04), (523, 0.05)),
            [UiSound.Open] = S(0.09, (659, 0.03), (988, 0.04)),
            [UiSound.Done] = S(0.1, (523, 0.05), (659, 0.05), (784, 0.05), (1047, 0.1)),
            [UiSound.Tab] = S(0.08, (1319, 0.025), (1760, 0.03)),
            [UiSound.Apply] = S(0.1, (1047, 0.04), (1568, 0.06)),
            [UiSound.Error] = S(0.12, (196, 0.08), (147, 0.12))
        }),
        "minimal" => (Voice.Tick, 10.0, new()
        {
            [UiSound.Move] = S(0.16, (3000, 0.014)),
            [UiSound.Select] = S(0.2, (2000, 0.022)),
            [UiSound.Back] = S(0.2, (1500, 0.022)),
            [UiSound.Open] = S(0.18, (2200, 0.02)),
            [UiSound.Done] = S(0.2, (1800, 0.02), (2600, 0.03)),
            [UiSound.Tab] = S(0.15, (2600, 0.016)),
            [UiSound.Apply] = S(0.2, (2400, 0.026)),
            [UiSound.Error] = S(0.22, (400, 0.05))
        }),
        _ => (Voice.Sine, 4.0, new()
        {
            [UiSound.Move] = S(0.2, (1568, 0.03)),
            [UiSound.Select] = S(0.24, (880, 0.04), (1320, 0.06)),
            [UiSound.Back] = S(0.22, (990, 0.04), (660, 0.06)),
            [UiSound.Open] = S(0.2, (740, 0.035), (1110, 0.05)),
            [UiSound.Done] = S(0.24, (660, 0.07), (880, 0.07), (1320, 0.14)),
            [UiSound.Tab] = S(0.17, (1175, 0.025), (1568, 0.045)),
            [UiSound.Apply] = S(0.22, (1047, 0.05), (1568, 0.09)),
            [UiSound.Error] = S(0.26, (330, 0.07), (247, 0.12))
        })
    };

    private static Task<SoundPlayer>? _startup;
    private static readonly string StartupCache = Path.Combine(AppPaths.Root, "startup-crystal.wav");

    private static SoundPlayer LoadStartup()
    {
        byte[]? bytes = null;
        try { if (File.Exists(StartupCache)) bytes = File.ReadAllBytes(StartupCache); }
        catch { }
        if (bytes == null || bytes.Length < 1000)
        {
            bytes = Stereo(StartupSound.Render(), 0.5);
            try { File.WriteAllBytes(StartupCache, bytes); }
            catch { }
        }
        return Player(bytes);
    }

    private static void PlayStartup()
    {
        if (_startup == null) return;
        if (_startup.IsCompletedSuccessfully)
        {
            try { _startup.Result.Play(); } catch { }
            return;
        }
        var asked = DateTime.UtcNow;
        _startup.ContinueWith(t =>
        {
            if (!t.IsCompletedSuccessfully || DateTime.UtcNow - asked > TimeSpan.FromMilliseconds(450)) return;
            try { t.Result.Play(); } catch { }
        }, TaskScheduler.Default);
    }

    public static void Play(UiSound sound)
    {
        if (!Enabled) return;
        if (sound == UiSound.Startup)
        {
            PlayStartup();
            return;
        }
        short[]? p;
        lock (Players) Players.TryGetValue(sound, out p);
        if (p == null) return;
        if (sound == UiSound.Move)
        {
            var now = DateTime.UtcNow;
            if (now - _lastMove < TimeSpan.FromMilliseconds(35)) return;
            _lastMove = now;
        }
        UiMixer.Play(p);
    }

    private static short[] Make((double Freq, double Seconds)[] notes, double volume, Voice voice, double decay)
    {
        const int rate = 44100;
        var samples = new List<short>();
        var noise = new Random(7);
        for (int k = 0; k < notes.Length; k++)
        {
            var (freq, seconds) = notes[k];
            bool last = k == notes.Length - 1;
            double ring = voice is Voice.Bell or Voice.Triangle && last ? 2.2 : 1;
            int n = (int)(rate * seconds * ring);
            for (int i = 0; i < n; i++)
            {
                double t = i / (double)rate;
                double w = 2 * Math.PI * freq * t;
                double attack = Math.Min(1, i / (rate * (voice == Voice.Tick ? 0.0008 : 0.004)));
                double env = attack * Math.Exp(-decay * i / n);
                double v = voice switch
                {
                    Voice.Triangle => 2 / Math.PI * Math.Asin(Math.Sin(w)),
                    Voice.Square => (Math.Sin(w) + Math.Sin(3 * w) / 3 + Math.Sin(5 * w) / 5 + Math.Sin(7 * w) / 7) * 0.9,
                    Voice.Bell => Math.Sin(w) + 0.45 * Math.Sin(2.76 * w) * Math.Exp(-6.0 * i / n) + 0.22 * Math.Sin(5.4 * w) * Math.Exp(-9.0 * i / n),
                    Voice.Wood => Math.Sin(w) + 0.4 * Math.Sin(3.98 * w) * Math.Exp(-18.0 * i / n) + 0.15 * Math.Sin(9.1 * w) * Math.Exp(-30.0 * i / n),
                    Voice.Tick => Math.Sin(w) * 0.7 + (noise.NextDouble() * 2 - 1) * 0.3 * Math.Exp(-40.0 * i / n),
                    _ => Math.Sin(w)
                };
                samples.Add((short)(Math.Clamp(v * env * volume, -1, 1) * short.MaxValue));
            }
        }
        int tail = Math.Min(samples.Count, rate / 200);
        for (int i = 0; i < tail; i++)
        {
            int at = samples.Count - tail + i;
            samples[at] = (short)(samples[at] * (1 - (i + 1) / (double)tail));
        }
        return samples.ToArray();
    }

    private static byte[] Stereo((float[] Left, float[] Right) pcm, double volume)
    {
        var samples = new List<short>(pcm.Left.Length * 2);
        for (int i = 0; i < pcm.Left.Length; i++)
        {
            samples.Add((short)(Math.Clamp(pcm.Left[i] * volume, -1, 1) * short.MaxValue));
            samples.Add((short)(Math.Clamp(pcm.Right[i] * volume, -1, 1) * short.MaxValue));
        }
        return Wave(samples, 2, StartupSound.Rate);
    }

    private static byte[] Wave(List<short> samples, short channels, int rate)
    {
        var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.ASCII, leaveOpen: true))
        {
            int data = samples.Count * 2;
            w.Write("RIFF"u8.ToArray()); w.Write(36 + data); w.Write("WAVE"u8.ToArray());
            w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write(channels);
            w.Write(rate); w.Write(rate * 2 * channels); w.Write((short)(2 * channels)); w.Write((short)16);
            w.Write("data"u8.ToArray()); w.Write(data);
            foreach (var s in samples) w.Write(s);
        }
        return ms.ToArray();
    }

    private static SoundPlayer Player(byte[] bytes)
    {
        var player = new SoundPlayer(new MemoryStream(bytes));
        player.Load();
        return player;
    }
}
