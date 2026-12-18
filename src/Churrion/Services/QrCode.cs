using System.Text;

namespace HandheldLauncher.Services;

public static class QrCode
{
    private static readonly int[] Total = { 0, 26, 44, 70, 100, 134, 172, 196, 242, 292 };
    private static readonly int[] Ecc = { 0, 7, 10, 15, 20, 26, 18, 20, 24, 30 };
    private static readonly int[] Blocks = { 0, 1, 1, 1, 1, 1, 2, 2, 2, 2 };
    private static readonly int[][] Align =
    {
        new int[0], new int[0], new[] { 6, 18 }, new[] { 6, 22 }, new[] { 6, 26 }, new[] { 6, 30 },
        new[] { 6, 34 }, new[] { 6, 22, 38 }, new[] { 6, 24, 42 }, new[] { 6, 26, 46 }
    };

    private static readonly byte[] Exp = new byte[512];
    private static readonly byte[] Log = new byte[256];

    static QrCode()
    {
        int x = 1;
        for (int i = 0; i < 255; i++)
        {
            Exp[i] = (byte)x;
            Log[x] = (byte)i;
            x <<= 1;
            if (x >= 256) x ^= 0x11D;
        }
        for (int i = 255; i < 512; i++) Exp[i] = Exp[i - 255];
    }

    private static byte Mul(byte a, byte b) => a == 0 || b == 0 ? (byte)0 : Exp[Log[a] + Log[b]];

    public static bool[,]? Encode(string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        int version = 0;
        for (int v = 1; v <= 9; v++)
            if (4 + 8 + bytes.Length * 8 <= (Total[v] - Blocks[v] * Ecc[v]) * 8) { version = v; break; }
        if (version == 0) return null;

        int dataLen = Total[version] - Blocks[version] * Ecc[version];
        var bits = new List<bool>();
        void Put(int value, int count) { for (int i = count - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0); }
        Put(4, 4);
        Put(bytes.Length, 8);
        foreach (var b in bytes) Put(b, 8);
        Put(0, Math.Min(4, dataLen * 8 - bits.Count));
        while (bits.Count % 8 != 0) bits.Add(false);
        var data = new List<byte>();
        for (int i = 0; i < bits.Count; i += 8)
        {
            int b = 0;
            for (int j = 0; j < 8; j++) b = (b << 1) | (bits[i + j] ? 1 : 0);
            data.Add((byte)b);
        }
        for (int pad = 0; data.Count < dataLen; pad++) data.Add(pad % 2 == 0 ? (byte)0xEC : (byte)0x11);

        int blocks = Blocks[version], ecc = Ecc[version];
        int shortData = dataLen / blocks, longCount = dataLen % blocks;
        var gen = Generator(ecc);
        var dataBlocks = new List<byte[]>();
        var eccBlocks = new List<byte[]>();
        int at = 0;
        for (int b = 0; b < blocks; b++)
        {
            int len = shortData + (b >= blocks - longCount ? 1 : 0);
            var block = data.GetRange(at, len).ToArray();
            at += len;
            dataBlocks.Add(block);
            eccBlocks.Add(Remainder(block, gen));
        }
        var all = new List<byte>();
        for (int i = 0; i <= shortData; i++)
            foreach (var block in dataBlocks)
                if (i < block.Length) all.Add(block[i]);
        for (int i = 0; i < ecc; i++)
            foreach (var block in eccBlocks) all.Add(block[i]);

        int size = version * 4 + 17;
        var m = new bool[size, size];
        var f = new bool[size, size];
        void Set(int x, int y, bool dark) { m[y, x] = dark; f[y, x] = true; }

        for (int i = 0; i < size; i++)
        {
            Set(6, i, i % 2 == 0);
            Set(i, 6, i % 2 == 0);
        }
        foreach (var (cx, cy) in new[] { (3, 3), (size - 4, 3), (3, size - 4) })
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int xx = cx + dx, yy = cy + dy;
                    if (xx < 0 || yy < 0 || xx >= size || yy >= size) continue;
                    int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    Set(xx, yy, d != 2 && d != 4);
                }
        var pos = Align[version];
        for (int i = 0; i < pos.Length; i++)
            for (int j = 0; j < pos.Length; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == pos.Length - 1) || (i == pos.Length - 1 && j == 0)) continue;
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++)
                        Set(pos[i] + dx, pos[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }
        Format(m, f, size, 0, Set);
        if (version >= 7)
        {
            int rem = version;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int vbits = version << 12 | rem;
            for (int i = 0; i < 18; i++)
            {
                bool bit = ((vbits >> i) & 1) != 0;
                int a = size - 11 + i % 3, b = i / 3;
                Set(a, b, bit);
                Set(b, a, bit);
            }
        }

        int k = 0;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            for (int vert = 0; vert < size; vert++)
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    bool up = ((right + 1) & 2) == 0;
                    int y = up ? size - 1 - vert : vert;
                    if (f[y, x] || k >= all.Count * 8) continue;
                    m[y, x] = ((all[k >> 3] >> (7 - (k & 7))) & 1) != 0;
                    k++;
                }
        }

        bool[,]? best = null;
        int bestScore = int.MaxValue;
        for (int mask = 0; mask < 8; mask++)
        {
            var c = (bool[,])m.Clone();
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    if (!f[y, x] && Masked(mask, x, y)) c[y, x] = !c[y, x];
            Format(c, f, size, mask, (x, y, d) => c[y, x] = d);
            int score = Penalty(c, size);
            if (score < bestScore) { bestScore = score; best = c; }
        }
        return best;
    }

    private static bool Masked(int mask, int x, int y) => mask switch
    {
        0 => (x + y) % 2 == 0,
        1 => y % 2 == 0,
        2 => x % 3 == 0,
        3 => (x + y) % 3 == 0,
        4 => (x / 3 + y / 2) % 2 == 0,
        5 => x * y % 2 + x * y % 3 == 0,
        6 => (x * y % 2 + x * y % 3) % 2 == 0,
        _ => ((x + y) % 2 + x * y % 3) % 2 == 0
    };

    private static void Format(bool[,] m, bool[,] f, int size, int mask, Action<int, int, bool> set)
    {
        int data = 1 << 3 | mask;
        int rem = data;
        for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
        int bits = (data << 10 | rem) ^ 0x5412;
        bool Bit(int i) => ((bits >> i) & 1) != 0;
        for (int i = 0; i <= 5; i++) set(8, i, Bit(i));
        set(8, 7, Bit(6));
        set(8, 8, Bit(7));
        set(7, 8, Bit(8));
        for (int i = 9; i < 15; i++) set(14 - i, 8, Bit(i));
        for (int i = 0; i < 8; i++) set(size - 1 - i, 8, Bit(i));
        for (int i = 8; i < 15; i++) set(8, size - 15 + i, Bit(i));
        set(8, size - 8, true);
    }

    private static int Penalty(bool[,] c, int size)
    {
        int score = 0, dark = 0;
        for (int y = 0; y < size; y++)
        {
            int runX = 1, runY = 1;
            for (int x = 0; x < size; x++)
            {
                if (c[y, x]) dark++;
                if (x > 0)
                {
                    if (c[y, x] == c[y, x - 1]) runX++;
                    else { if (runX >= 5) score += runX - 2; runX = 1; }
                    if (c[x, y] == c[x - 1, y]) runY++;
                    else { if (runY >= 5) score += runY - 2; runY = 1; }
                }
                if (x > 0 && y > 0 && c[y, x] == c[y - 1, x] && c[y, x] == c[y, x - 1] && c[y, x] == c[y - 1, x - 1]) score += 3;
            }
            if (runX >= 5) score += runX - 2;
            if (runY >= 5) score += runY - 2;
        }
        int pct = dark * 100 / (size * size);
        score += Math.Abs(pct - 50) / 5 * 10;
        return score;
    }

    private static byte[] Generator(int degree)
    {
        var g = new byte[] { 1 };
        for (int i = 0; i < degree; i++)
        {
            var next = new byte[g.Length + 1];
            for (int j = 0; j < g.Length; j++)
            {
                next[j] ^= g[j];
                next[j + 1] ^= Mul(g[j], Exp[i]);
            }
            g = next;
        }
        return g;
    }

    private static byte[] Remainder(byte[] data, byte[] gen)
    {
        int degree = gen.Length - 1;
        var msg = new byte[data.Length + degree];
        Array.Copy(data, msg, data.Length);
        for (int i = 0; i < data.Length; i++)
        {
            byte coef = msg[i];
            if (coef == 0) continue;
            for (int j = 1; j < gen.Length; j++) msg[i + j] ^= Mul(gen[j], coef);
        }
        return msg[data.Length..];
    }
}
