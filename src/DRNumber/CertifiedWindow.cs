using System.Numerics;

namespace DRNumber;

// Exact search for an inexact source in an interior binade. The truncated
// walk proposes adjacent fractions only. Its bracket is checked on the full
// integers before either endpoint is allowed to affect the result.
internal static class CertifiedWindow
{
    internal static bool TryNearest(BigInteger n, BigInteger d, int top, int field,
        int min, BigInteger binaryError, BigInteger unit, out (ulong N, ulong D, int E) winner)
    {
        winner = default;
        if (top < min || top >= -min - 1) return false;
        ulong limit = (1UL << field) - 1;
        ulong bestP = 0, bestQ = 1;
        int bestExp = 0, lowest = 0;
        BigInteger bestDiff = binaryError, bestDen = unit;
        // Outside [2^top, 2^(top+1)] the corresponding endpoint is no
        // farther. In this interval, moving a lower exponent up to top
        // grows q at most to p. Moving a higher one down grows p at most
        // to q. Thus these two grids suffice, including both endpoints.
        for (int j = top; j <= top + 1; j++)
        {
            int down = Math.Max(0, -j);
            BigInteger a = n << down, b = d << Math.Max(0, j);
            int cut = Math.Max(0, (int)Math.Max(a.GetBitLength(), b.GetBitLength()) - (field == 28 ? 64 : 128));
            var (p, q, r, s) = FixedWidth.BoundedNeighbors((UInt128)(a >> cut), (UInt128)(b >> cut), limit);
            if (q == 0 || s == 0 || p == 0 || r == 0) return false;
            BigInteger left = a * q - b * p, right = a * s - b * r;
            // Consecutive bounded convergents have determinant ±1 and
            // their mediant exceeds a field. No admissible point can lie
            // between them. The orientation may be reversed.
            if (left.Sign == right.Sign) return false;
            Consider(p, q, BigInteger.Abs(left));
            Consider(r, s, BigInteger.Abs(right));

            void Consider(ulong num, ulong den, BigInteger diff)
            {
                var scaleDen = (BigInteger)den << down;
                int cmp = (diff * bestDen).CompareTo(bestDiff * scaleDen);
                if (cmp > 0 || (cmp == 0 && bestP == 0)) return;
                int tn = BitOperations.TrailingZeroCount(num);
                int td = BitOperations.TrailingZeroCount(den);
                int e = j + tn - td;
                int first = Math.Max(min, e - (field - 1 - BitOperations.Log2(num >> tn)));
                if (cmp == 0)
                {
                    if (first > lowest) return;
                    // Search in increasing j. Products with the one-bit
                    // adjustment have at most 2*58+1 significant bits.
                    if (first == lowest && ((UInt128)num * bestQ << (j - bestExp)) >= (UInt128)bestP * den)
                        return;
                }
                bestP = num;
                bestQ = den;
                bestExp = j;
                lowest = first;
                bestDiff = diff;
                bestDen = scaleDen;
            }
        }
        if (bestP != 0)
        {
            int tn = BitOperations.TrailingZeroCount(bestP), td = BitOperations.TrailingZeroCount(bestQ);
            int shift = bestExp + tn - td - lowest;
            winner = ((bestP >> tn) << Math.Max(0, shift), (bestQ >> td) << Math.Max(0, -shift), lowest);
        }
        return true;
    }
}
