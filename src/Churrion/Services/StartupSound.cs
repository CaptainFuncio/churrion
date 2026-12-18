namespace HandheldLauncher.Services;

public static class StartupSound
{
    public const int Rate = 44100;
    public const double Impact = 1.423;

    static double Midi(double m) => 440 * Math.Pow(2, (m - 69) / 12.0);

    static double Smooth(double x)
    {
        x = Math.Clamp(x, 0, 1);
        return x * x * (3 - 2 * x);
    }

    static void Add(float[] l, float[] r, int i, double v, double pan)
    {
        if (i < 0 || i >= l.Length) return;
        l[i] += (float)(v * Math.Sqrt(1 - pan));
        r[i] += (float)(v * Math.Sqrt(pan));
    }

    static void Pop(float[] l, float[] r, int at, double amp, double pan, Random rng)
    {
        int len = 30 + rng.Next(160);
        double prev = 0;
        for (int k = 0; k < len; k++)
        {
            double nz = rng.NextDouble() * 2 - 1;
            double hp = nz - prev; prev = nz;
            Add(l, r, at + k, hp * amp * Math.Exp(-k / (len * 0.25)), pan);
        }
    }

    static void Sizzle(float[] l, float[] r, double from, double to, Func<double, double> density, Func<double, double> hiss, Random rng)
    {
        int a = (int)(from * Rate), b = Math.Min(l.Length, (int)(to * Rate));
        double pl = 0, pr = 0, wob = 1;
        for (int i = a; i < b; i++)
        {
            double t = i / (double)Rate;
            if (rng.NextDouble() < density(t) / Rate)
                Pop(l, r, i, 0.08 + 0.35 * Math.Pow(rng.NextDouble(), 3), rng.NextDouble(), rng);
            wob += ((0.6 + rng.NextDouble() * 0.8) - wob) * 0.0008;
            double nl = rng.NextDouble() * 2 - 1, nr = rng.NextDouble() * 2 - 1;
            double hl = nl - pl, hr = nr - pr; pl = nl; pr = nr;
            double g = hiss(t) * wob;
            l[i] += (float)(hl * g); r[i] += (float)(hr * g);
        }
    }

    static void Boom(float[] l, float[] r, double at, double amp)
    {
        int s = (int)(at * Rate);
        double ph = 0;
        for (int k = 0; s + k < l.Length && k < Rate * 1.5; k++)
        {
            double t = k / (double)Rate;
            ph += 2 * Math.PI * (45 + 40 * Math.Exp(-t * 6)) / Rate;
            double env = Smooth(t / 0.015) * Math.Exp(-t * 3.2);
            Add(l, r, s + k, (Math.Sin(ph) + 0.4 * Math.Sin(2 * ph)) * env * amp, 0.5);
        }
    }

    static float[] BigVerb(float[] x, int seed, double feedback, double damp, double wet, int predelay)
    {
        int[] combs = { 1687, 1601, 2053, 2251, 1867, 1999 };
        int[] aps = { 347, 113, 37 };
        var shiftC = combs.Select(c => c + seed * 23).ToArray();
        var input = new float[x.Length];
        for (int i = predelay; i < x.Length; i++) input[i] = x[i - predelay];
        var wetBuf = new float[x.Length];
        foreach (var d in shiftC)
        {
            var buf = new float[d]; int p = 0; float low = 0;
            for (int i = 0; i < x.Length; i++)
            {
                float o = buf[p]; low = (float)(o * (1 - damp) + low * damp);
                buf[p] = input[i] + low * (float)feedback; wetBuf[i] += o / shiftC.Length; p = (p + 1) % d;
            }
        }
        foreach (var d in aps)
        {
            var buf = new float[d + seed * 7]; int p = 0;
            for (int i = 0; i < wetBuf.Length; i++)
            {
                float b = buf[p]; float o = -0.6f * wetBuf[i] + b;
                buf[p] = wetBuf[i] + 0.6f * o; wetBuf[i] = o; p = (p + 1) % buf.Length;
            }
        }
        var y = new float[x.Length];
        for (int i = 0; i < x.Length; i++) y[i] = (float)(x[i] * (1 - wet * 0.5) + wetBuf[i] * wet);
        return y;
    }

    static void Swoosh(float[] l, float[] r, double at, double dur, double f0, double f1, double amp, Random rng)
    {
        int s = (int)(at * Rate), n = (int)(dur * Rate);
        double lo = 0, bandL = 0, lo2 = 0, bandR = 0;
        for (int k = 0; k < n && s + k < l.Length; k++)
        {
            double t = k / (double)n;
            double fc = f0 * Math.Pow(f1 / f0, t);
            double f = 2 * Math.Sin(Math.PI * Math.Min(fc, 8000) / Rate);
            double env = Math.Sin(Math.PI * Math.Pow(t, 0.7));
            double nl = rng.NextDouble() * 2 - 1, nr = rng.NextDouble() * 2 - 1;
            lo += f * bandL; double hi = nl - lo - 0.25 * bandL; bandL += f * hi;
            lo2 += f * bandR; double hi2 = nr - lo2 - 0.25 * bandR; bandR += f * hi2;
            double pan = 0.5 + 0.35 * Math.Sin(t * Math.PI * 2);
            l[s + k] += (float)(bandL * env * amp * (1.2 - pan));
            r[s + k] += (float)(bandR * env * amp * (0.2 + pan));
        }
    }

    static void Pad2(float[] l, float[] r, double at, double[] notes, double amp, double attack, double hold, double release, double bright)
    {
        int s = (int)(at * Rate);
        for (int n = 0; n < notes.Length; n++)
            for (int v = -1; v <= 1; v++)
            {
                double f = Midi(notes[n]) * Math.Pow(2, v * 9 / 1200.0);
                double pan = 0.5 + 0.4 * Math.Sin(n * 2.3 + v * 1.1);
                double lfo = 0.13 + 0.05 * n + 0.03 * v;
                double ph = 0;
                for (int k = 0; s + k < l.Length; k++)
                {
                    double t = k / (double)Rate;
                    double env = Smooth(t / attack) * (t < hold ? 1 : Math.Exp(-(t - hold) / release));
                    if (t > hold && env < 1e-4) break;
                    ph += 2 * Math.PI * f * (1 + 0.0025 * Math.Sin(2 * Math.PI * lfo * t)) / Rate;
                    double sum = 0, g = 1;
                    for (int h = 1; h <= 5; h++) { sum += Math.Sin(h * ph + n + v) * g / h; g *= bright; }
                    Add(l, r, s + k, sum * env * amp, pan);
                }
            }
    }

    static void Glass(float[] l, float[] r, double at, double freq, double amp, double pan, double decay = 1.6)
    {
        int s = (int)(at * Rate);
        for (int k = 0; k < Rate * 5; k++)
        {
            double t = k / (double)Rate;
            double env = Math.Min(1, t / 0.004) * Math.Exp(-t * decay);
            if (k > 100 && env < 1e-4) break;
            double v = Math.Sin(2 * Math.PI * freq * t) + 0.5 * Math.Sin(2 * Math.PI * freq * 2.0 * t) * Math.Exp(-t * 3)
                     + 0.3 * Math.Sin(2 * Math.PI * freq * 3.01 * t) * Math.Exp(-t * 6) + 0.15 * Math.Sin(2 * Math.PI * freq * 4.17 * t) * Math.Exp(-t * 10);
            Add(l, r, s + k, v * env * amp, pan);
        }
    }

    static (float[], float[]) Finish2(float[] l, float[] r, double feedback, double wet)
    {
        l = BigVerb(l, 0, feedback, 0.35, wet, 1300);
        r = BigVerb(r, 1, feedback, 0.35, wet, 1500);
        float peak = 0;
        for (int i = 0; i < l.Length; i++) peak = Math.Max(peak, Math.Max(Math.Abs(l[i]), Math.Abs(r[i])));
        float sc = peak > 0 ? 0.85f / peak : 1;
        int n = l.Length;
        for (int i = 0; i < n; i++)
        {
            double f = i > n - Rate * 0.8 ? (n - i) / (Rate * 0.8) : 1;
            l[i] = (float)(l[i] * sc * f); r[i] = (float)(r[i] * sc * f);
        }
        return (l, r);
    }

    public static (float[] Left, float[] Right) Render()
    {
        var rng = new Random(44);
        int n = (int)(Rate * 5.5);
        float[] l = new float[n], r = new float[n];
        Sizzle(l, r, 0, 3.4, t => 30 + 600 * Smooth(t / 1.0) * (t < 1.1 ? 1 : Math.Exp(-(t - 1.1) * 1.6)), t => 0.025 * Smooth(t / 1.0) * (t < 1.1 ? 1 : Math.Exp(-(t - 1.1) * 2)), rng);
        int[] scale = { 74, 76, 78, 81, 83, 86, 88, 90, 93 };
        double at = 0.15;
        for (int i = 0; i < 26; i++)
        {
            double prog = i / 25.0;
            int idx = Math.Clamp((int)(prog * (scale.Length - 1)) + rng.Next(-2, 2), 0, scale.Length - 1);
            Pop(l, r, (int)(at * Rate), 0.25, rng.NextDouble(), rng);
            Glass(l, r, at, Midi(scale[idx]), 0.035 + 0.02 * prog, rng.NextDouble(), 3.0);
            at += 0.03 + 0.07 * rng.NextDouble() * (1 - prog * 0.6);
        }
        Swoosh(l, r, 0.4, 1.2, 400, 3500, 0.35, rng);
        Boom(l, r, at, 0.3);
        Pad2(l, r, at - 0.1, new double[] { 38, 50, 57, 62, 66, 69, 73 }, 0.02, 0.6, 1.3, 1.4, 0.4);
        Glass(l, r, at + 0.05, Midi(86), 0.07, 0.5, 1.0);
        return Finish2(l, r, 0.85, 0.7);
    }
}
