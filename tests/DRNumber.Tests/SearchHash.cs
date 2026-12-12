using System.Numerics;
using DRNumber;

// Deterministic digest of DRNumber64 results for inputs that reach the best-fraction search.
// Run once with and once without --baseline (BigInteger-only path); the two digests must be identical.
static class SearchHash
{
    public static void Run()
    {
        var rng = new Random(424242);
        ulong hash = 14695981039346656037UL;
        long count = 0;
        void Add(BigInteger n, BigInteger d)
        {
            if (d.IsZero) return;
            ulong bits = DRNumber64.FromFraction(n,d).Bits;
            hash = (hash ^ bits) * 1099511628211UL;
            count++;
        }
        BigInteger Random64(int bits) => bits == 1 ? BigInteger.One :
            (BigInteger.One << (bits-1)) | ((BigInteger)(ulong)rng.NextInt64() * 2 + rng.Next(2)) % (BigInteger.One << (bits-1));

        // Random operands of 1..64 bits.
        for (int i = 0; i < 400_000; i++)
        {
            int bn = rng.Next(1,65), bd = rng.Next(1,65);
            var n = Random64(bn) * (rng.Next(2) == 0 ? 1 : -1);
            Add(n, Random64(bd));
        }
        // Values scaled to every exponent around the useful range.
        for (int i = 0; i < 200_000; i++)
        {
            int shift = rng.Next(-45,46);
            var n = Random64(rng.Next(20,52));
            var d = Random64(rng.Next(20,52));
            if (shift >= 0) n <<= shift; else d <<= -shift;
            if (n.GetBitLength() <= 64 && d.GetBitLength() <= 64) Add(n,d);
        }
        // Exact midpoints between Farey neighbours: ties between two rational candidates.
        for (int i = 0; i < 100_000; i++)
        {
            ulong q1 = (ulong)rng.Next(2,1 << 28), q2 = (ulong)rng.Next(2,1 << 28);
            ulong p1 = (ulong)rng.Next(1,(int)Math.Min(q1,1<<28));
            // p2 = (p1*q2 + 1) / q1 when divisible; otherwise skip.
            BigInteger t = (BigInteger)p1 * q2 + 1;
            if (t % q1 != 0) { t = (BigInteger)p1 * q2 - 1; if (t % q1 != 0) continue; }
            var p2 = t / q1;
            if (p2 >= (1 << 28)) continue;
            var n = p1 * (BigInteger)q2 + p2 * q1;
            var d = 2 * (BigInteger)q1 * q2;
            int scale = rng.Next(-30,31);
            if (scale >= 0) n <<= scale; else d <<= -scale;
            Add(n,d);
            Add(n + 1,d);
            Add(n - 1,d);
        }
        // Neighbourhoods of powers of two.
        for (int i = 0; i < 100_000; i++)
        {
            int k = rng.Next(-40,41);
            var d = Random64(rng.Next(30,52));
            var n = (d << 30) + rng.Next(-3,4);
            if (k >= 0) n <<= Math.Min(k,12); else d <<= Math.Min(-k,12);
            if (n.GetBitLength() <= 64 && d.GetBitLength() <= 64) Add(n,d);
            Add(d * 2 + rng.Next(-2,3), d);
            Add(d * 2 - 1, d * 2);
        }
        // Arithmetic on stored values.
        for (int i = 0; i < 200_000; i++)
        {
            var x = DRNumber64.FromFraction(rng.Next(-100000,100001),rng.Next(1,100000));
            var y = DRNumber64.FromFraction(rng.Next(-100000,100001),rng.Next(1,100000));
            var z = (i & 3) switch { 0 => x + y, 1 => x - y, 2 => x * y, _ => y.Bits == 0 ? x : x / y };
            hash = (hash ^ z.Bits) * 1099511628211UL;
            count++;
        }
        Console.WriteLine($"HASH64 {hash:X16} over {count:N0} results");
        Run128();
    }

    static void Run128()
    {
        var rng = new Random(171717);
        ulong hash = 14695981039346656037UL;
        long count = 0;
        void Add(BigInteger n, BigInteger d)
        {
            if (d.IsZero) return;
            var bits = DRNumber128.FromFraction(n,d).Bits;
            hash = (hash ^ (ulong)bits ^ (ulong)(bits >> 64)) * 1099511628211UL;
            count++;
        }
        BigInteger RandomBits(int bits)
        {
            if (bits == 1) return BigInteger.One;
            var bytes = new byte[(bits + 7) / 8 + 1];
            rng.NextBytes(bytes);
            bytes[^1] = 0;
            var value = new BigInteger(bytes) % (BigInteger.One << (bits-1));
            return value | (BigInteger.One << (bits-1));
        }
        for (int i = 0; i < 60_000; i++)
        {
            var n = RandomBits(rng.Next(1,200)) * (rng.Next(2) == 0 ? 1 : -1);
            Add(n, RandomBits(rng.Next(1,200)));
        }
        for (int i = 0; i < 40_000; i++)
        {
            int shift = rng.Next(-560,561);
            var n = RandomBits(rng.Next(20,120));
            var d = RandomBits(rng.Next(20,120));
            if (shift >= 0) n <<= shift; else d <<= -shift;
            Add(n,d);
        }
        for (int i = 0; i < 20_000; i++)
        {
            BigInteger q1 = RandomBits(rng.Next(3,58)), q2 = RandomBits(rng.Next(3,58));
            BigInteger p1 = RandomBits(rng.Next(2,58));
            if (p1 >= q1) p1 = q1 - 1;
            if (p1 <= 0) continue;
            var t = p1 * q2 + 1;
            if (t % q1 != 0) { t = p1 * q2 - 1; if (t % q1 != 0) continue; }
            var p2 = t / q1;
            if (p2 >= (BigInteger.One << 58) || p2 <= 0) continue;
            var n = p1 * q2 + p2 * q1;
            var d = 2 * q1 * q2;
            int scale = rng.Next(-300,301);
            if (scale >= 0) n <<= scale; else d <<= -scale;
            Add(n,d);
            Add(n * 4 + 1,d * 4);
            Add(n * 4 - 1,d * 4);
        }
        for (int i = 0; i < 20_000; i++)
        {
            var d = RandomBits(rng.Next(30,110));
            Add((d << 1) + rng.Next(-2,3), d);
            Add((d << 1) - 1, d << 1);
            Add(d * 3 / 2 + rng.Next(-1,2), d);
        }
        for (int i = 0; i < 40_000; i++)
        {
            var x = DRNumber128.FromFraction(rng.Next(-100000,100001),rng.Next(1,100000));
            var y = DRNumber128.FromFraction(rng.Next(-100000,100001),rng.Next(1,100000));
            var z = (i & 3) switch { 0 => x + y, 1 => x - y, 2 => x * y, _ => y.Bits == 0 ? x : x / y };
            hash = (hash ^ (ulong)z.Bits ^ (ulong)(z.Bits >> 64)) * 1099511628211UL;
            count++;
        }
        Console.WriteLine($"HASH128 {hash:X16} over {count:N0} results");
    }
}
