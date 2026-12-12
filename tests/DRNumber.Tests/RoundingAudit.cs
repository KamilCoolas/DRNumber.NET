using System.Numerics;
using DRNumber;
using Rationals;

// Whole-format reference, checking the production words, not just error bounds.
// Oracle searches binary words and sweeps all rational exponents independently.
static class RoundingAudit
{
    internal static void Run()
    {
        Audit<DRNumber64>(new(51,1023,28,6),DRNumber64.FromFraction,x=>x.Bits,x=>x.AsFraction(),
            DRNumber64.Add,DRNumber64.Subtract,DRNumber64.Multiply,DRNumber64.Divide);
        Audit<DRNumber128>(new(111,16383,58,10),DRNumber128.FromFraction,x=>x.Bits,x=>x.AsFraction(),
            DRNumber128.Add,DRNumber128.Subtract,DRNumber128.Multiply,DRNumber128.Divide);
    }

    static void Audit<T>(Layout layout,Func<BigInteger,BigInteger,Rounding,T> encode,Func<T,UInt128> bits,
        Func<T,(BigInteger N,BigInteger D)> decode,
        Func<T,T,Rounding,T> add,Func<T,T,Rounding,T> subtract,
        Func<T,T,Rounding,T> multiply,Func<T,T,Rounding,T> divide)
    {
        var random=new Random(121209+layout.Field);
        var limit=(BigInteger.One<<layout.Field)-1;
        int conversion=0, operations=0, overflow=0, rationalWins=0, exactRational=0, ties=0;

        void Check(BigInteger n,BigInteger d,Func<Rounding,T> produce,bool isOperation=false)
        {
            if(d.Sign<0) { n=-n; d=-d; }
            if(isOperation) operations++; else conversion++;
            // Overflow midpoint between max finite and the next dyadic quantum.
            BigInteger limitN=(BigInteger.One<<(layout.Bias+1))-
                (BigInteger.One<<(layout.Bias-layout.Fraction-1));
            if(BigInteger.Abs(n)>=limitN*d)
            {
                foreach(var policy in new[]{Rounding.BestFraction,Rounding.Binary})
                    try
                    {
                        _=produce(policy);
                        throw new InvalidOperationException($"{typeof(T).Name}: expected overflow under {policy}");
                    }
                    catch(OverflowException) { }
                overflow++;
                return;
            }

            UInt128 best=Oracle.Nearest(n,d,layout);
            T chosen=produce(Rounding.BestFraction);
            UInt128 actual=bits(chosen);
            if(best!=actual)
                throw new InvalidOperationException($"{typeof(T).Name} BestFraction {n}/{d}: expected {best:X}, got {actual:X}");
            var (exactN,exactD)=decode(chosen);
            bool exact=exactN*d==n*exactD;
            if((best&layout.Mode)!=0)
            {
                rationalWins++;
                if(exact) exactRational++;
            }
            UInt128 expectedBinary=exact ? best : Oracle.NearestBinary(n,d,layout);
            UInt128 actualBinary=bits(produce(Rounding.Binary));
            if(expectedBinary!=actualBinary)
                throw new InvalidOperationException($"{typeof(T).Name} Binary {n}/{d}: expected {expectedBinary:X}, got {actualBinary:X}");
        }

        void Convert(BigInteger n,BigInteger d,int exponent=0)
        {
            var (p,q)=Oracle.Scale(n,d,exponent);
            Check(p,q,policy=>encode(p,q,policy));
        }

        // Every rational exponent, both ends of the rational envelope and signs.
        BigInteger significand=(BigInteger.One<<(layout.Field+7))+91;
        for(int e=layout.MinRational-layout.Field-2;e<=layout.MaxRational+layout.Field+2;e++)
        {
            Convert(significand+1,significand,e);
            Convert(-(2*significand-1),significand,e);
            Convert(limit-2,limit,e);
        }

        // Guaranteed local Farey ties and perturbations, including both exponent limits.
        int[] offsets=[layout.MinRational,layout.MinRational+1,-1,0,1,layout.MaxRational-1,layout.MaxRational];
        foreach(int e in offsets)
        for(int j=0;j<20;j++)
        {
            BigInteger q=limit-j, r=q-1;
            BigInteger mid=q+r, den=2*q*r;
            Convert(mid,den,e);
            Convert(4*mid-1,4*den,e);
            Convert(-(4*mid+1),4*den,e);
            ties++;
        }

        // Binary ties with even and odd low words, subnormal transition and overflow.
        int[] exponents=[1-layout.Bias-layout.Fraction,1-layout.Bias,layout.MinRational-2,
                         layout.MaxRational+2,-1,0,1,layout.Bias];
        foreach(int e in exponents)
        for(int j=0;j<3;j++)
        {
            BigInteger midpoint=(BigInteger.One<<(layout.Fraction+1))+(2*j+1);
            Convert(midpoint,1,e-layout.Fraction-1);
        }
        Convert(1,1,-layout.Bias-layout.Fraction);
        Convert(-3,1,-layout.Bias-layout.Fraction-1);
        BigInteger max=(BigInteger.One<<(layout.Bias+1))-(BigInteger.One<<(layout.Bias-layout.Fraction));
        BigInteger halfUlp=BigInteger.One<<(layout.Bias-layout.Fraction-1);
        Convert(max,1);
        Convert(max+halfUlp-1,1);
        Convert(max+halfUlp,1);
        Convert(-(max+halfUlp+1),1);

        // Genuinely different operands and operations on values already stored.
        for(int i=0;i<320;i++)
        {
            int e = i%4==0 ? layout.MinRational-6 : i%4==1 ? layout.MaxRational+6 : random.Next(-40,41);
            int f = i%3==0 ? -e : random.Next(-32,33);
            BigInteger leftN=RandomBits(random.Next(layout.Field/2,layout.Field+9));
            BigInteger rightN=RandomBits(random.Next(layout.Field/2,layout.Field+9));
            var (a,b)=Oracle.Scale(i%2==0?leftN:-leftN,RandomBits(random.Next(11,layout.Field+8)),e);
            var (c,d)=Oracle.Scale(rightN,RandomBits(random.Next(11,layout.Field+8)),f);
            T x=encode(a,b,Rounding.BestFraction), y=encode(c,d,Rounding.BestFraction);
            CheckPair(x,y);
        }

        // Force binary-only operand pairs above and below the rational envelope.
        // The small addend hits the midpoint of two adjacent binary values.
        BigInteger hidden=BigInteger.One<<layout.Fraction;
        int outer=layout.MaxRational+layout.Field+6;
        foreach (int top in new[]{-outer,outer,layout.Bias/2+1})
        for (int j=0;j<4;j++)
            CheckPair(Dyadic(hidden+j,top-layout.Fraction),
                Dyadic(j%2==0?1:-1,top-layout.Fraction-1));

        // Exact position just above zero, plus the product at half the least binary quantum.
        CheckPair(Dyadic(1,1-layout.Bias-layout.Fraction),Dyadic(1,-1));
        CheckPair(Dyadic(hidden*2-1,layout.Bias-layout.Fraction),
            Dyadic(1,layout.Bias-layout.Fraction-1));

        Console.WriteLine($"PASS {typeof(T).Name} independent rounding audit: {conversion:N0} conversions, "+
            $"{operations:N0} operations, both policies, {ties:N0} constructed local rational midpoints, "+
            $"{rationalWins:N0} rational winners ({exactRational:N0} exact), {overflow:N0} overflow checks");

        T Dyadic(BigInteger n,int exponent)
        {
            var (p,q)=Oracle.Scale(n,1,exponent);
            return encode(p,q,Rounding.BestFraction);
        }

        void CheckPair(T x,T y)
        {
            var (xn,xd)=decode(x); var (yn,yd)=decode(y);
            var rx=new Rational(xn,xd); var ry=new Rational(yn,yd);
            Validate(rx+ry,policy=>add(x,y,policy));
            Validate(rx-ry,policy=>subtract(x,y,policy));
            Validate(rx*ry,policy=>multiply(x,y,policy));
            Validate(rx/ry,policy=>divide(x,y,policy));
        }

        void Validate(Rational reference,Func<Rounding,T> actual)
        {
            var value=reference.CanonicalForm;
            Check(value.Numerator,value.Denominator,actual,true);
        }

        BigInteger RandomBits(int length)
        {
            var bytes=new byte[(length+7)/8];
            random.NextBytes(bytes);
            return (new BigInteger(bytes,isUnsigned:true)&((BigInteger.One<<length)-1)) |
                (BigInteger.One<<(length-1));
        }
    }
}
