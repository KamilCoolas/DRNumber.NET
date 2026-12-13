using System.Numerics;
using PeterO.Numbers;
using Rationals;

namespace DRNumber.Examples;

internal static class ThirdParty
{
    internal static Rational ToRational(Fraction x) => new(x.N, x.D);
    internal static ERational ToPeter(Fraction x) =>
        ERational.Create(EInteger.FromBytes(x.N.ToByteArray(), true), EInteger.FromBytes(x.D.ToByteArray(), true));

    internal static Fraction Decode(Rational x)
    {
        var normalized = x.CanonicalForm;
        return new(normalized.Numerator, normalized.Denominator);
    }

    internal static Fraction Decode(ERational x) =>
        new(new BigInteger(x.Numerator.ToBytes(true)), new BigInteger(x.Denominator.ToBytes(true)));
}
