using System.Numerics;
using DRNumber;

/// <summary>128-bit division, gcd, continued-fraction neighbors and the wide encoder against BigInteger.</summary>
static class WideChecks
{
    static readonly Layout F64=new(51,1023,28,6), F128=new(111,16383,58,10);

    internal static void Run()
    {
        var rng=new Random(20261401);
        int divisions=0, gcds=0, long256=0;
        for (int i=0;i<400_000;i++)
        {
            UInt128 u=Random128(rng), v=Random128(rng);
            if (v==0) v=1;
            if ((i&3)==0) v>>=rng.Next(0,100);
            if (v==0) v=1;
            var q=Wide128.DivRem(u,v,out var r);
            var (eq,er)=UInt128.DivRem(u,v);
            Check(q==eq && r==er,"Wide128.DivRem");
            divisions++;
            var g=Wide128.Gcd(u,v);
            Check((BigInteger)g==BigInteger.GreatestCommonDivisor((BigInteger)u,(BigInteger)v),"Wide128.Gcd");
            gcds++;
        }
        for (int i=0;i<400_000;i++)
        {
            UInt128 d=Random128(rng);
            if (d==0) d=1;
            if ((i&1)==0) d>>=rng.Next(0,120);
            if (d==0) d=1;
            UInt128 high=Random128(rng);
            if ((i&7)==0) high=d-1;           // largest quotient
            else high%=d;
            UInt128 low=(i&15)==0 ? UInt128.MaxValue : Random128(rng);
            var q=Wide128.DivRem256(high,low,d,out var r);
            var n=((BigInteger)high<<128)+(BigInteger)low;
            var expected=BigInteger.DivRem(n,(BigInteger)d,out var er);
            Check((BigInteger)q==expected && (BigInteger)r==er,"Wide128.DivRem256");
            long256++;
        }
        // Gcd of the pairs that arise in the encoder: multiples of a common factor.
        for (int i=0;i<100_000;i++)
        {
            UInt128 c=Random128(rng)>>rng.Next(1,126);
            if (c==0) c=1;
            UInt128 a=(Random128(rng)>>rng.Next(1,127))/c*c, b=(Random128(rng)>>rng.Next(1,127))/c*c;
            if (a==0 || b==0) continue;
            Check((BigInteger)Wide128.Gcd(a,b)==BigInteger.GreatestCommonDivisor((BigInteger)a,(BigInteger)b),
                "Wide128.Gcd multiples");
        }
        Console.WriteLine($"PASS 128-bit division {divisions:N0}, gcd {gcds:N0}, 256-by-128-bit division {long256:N0}");

        int encoded=0;
        for (int i=0;i<100_000;i++)
        {
            BigInteger n=RandomWide(rng), d=RandomWide(rng);
            if ((i%5)==0) { d=BigInteger.Abs(n+rng.Next(-5,6)); if (d.IsZero) d=1; }   // near one
            if ((i%7)==0) d=d*3+1;
            if (n.IsZero) n=1;
            var sign=(i&1)==0 ? 1 : -1;
            var signed=sign*n;
            CheckEncode(DRNumber64.FromFraction(signed,d).Bits,Oracle.Nearest(signed,d,F64),"DRNumber64 wide encode");
            CheckEncode(DRNumber128.FromFraction(signed,d).Bits,Oracle.Nearest(signed,d,F128),"DRNumber128 wide encode");
            encoded++;
        }
        Console.WriteLine($"PASS wide encoder vs oracle, {encoded:N0} fractions with 65 to 128-bit operands per type");

        // Values around the edges of the DRNumber64 rational exponent window (2^-32 .. 2^32) and operands up to 64 bits.
        int edges=0;
        for (int i=0;i<60_000;i++)
        {
            int nBits=rng.Next(30,65), log=rng.Next(-34,35);
            BigInteger n=(BigInteger)(Random128(rng)|UInt128.One<<(nBits-1)) & ((BigInteger.One<<nBits)-1);
            if (n.IsZero) n=1;
            BigInteger d=BigInteger.Max(1,log>=0 ? (n>>log) : (n<<-log));
            d+=rng.Next(-3,4);
            if (d<=0) d=1;
            var signed=(i&1)==0 ? n : -n;
            CheckEncode(DRNumber64.FromFraction(signed,d).Bits,Oracle.Nearest(signed,d,F64),"DRNumber64 window edge");
            CheckEncode(DRNumber128.FromFraction(signed,d).Bits,Oracle.Nearest(signed,d,F128),"DRNumber128 window edge");
            edges++;
        }
        Console.WriteLine($"PASS window edges vs oracle, {edges:N0} fractions per type");
        Accumulators(rng);
        Statistics(rng);
        Geometry(rng);
        MathApi(rng);
    }

    // Exact sums of sequences with unrelated denominators and exponent spreads, against BigInteger fractions.
    internal static void Accumulators(Random rng)
    {
        int runs=0, wideRuns=0;
        for (int run=0;run<4_000;run++)
        {
            var acc=new ExactAccumulator();
            BigInteger sn=0, sd=1;
            void Add(BigInteger n,BigInteger d)
            {
                sn=sn*d+n*sd;
                sd*=d;
                var g=BigInteger.GreatestCommonDivisor(sn,sd);
                if (!g.IsOne && !g.IsZero) { sn/=g; sd/=g; }
            }
            int terms=rng.Next(1,70);
            for (int i=0;i<terms;i++)
            {
                int kind=rng.Next(7);
                switch (kind)
                {
                    case 0:
                    {
                        var x=DRNumber64.FromFraction(rng.NextInt64(-(1L<<40),1L<<40),rng.NextInt64(1,1L<<40));
                        acc.Add(x); var (n,d)=x.AsFraction(); Add(n,d); break;
                    }
                    case 1:
                    {
                        var x=DRNumber64.FromFraction(rng.NextInt64(-(1L<<30),1L<<30),rng.NextInt64(1,1L<<30));
                        var y=DRNumber64.FromFraction(rng.NextInt64(-(1L<<30),1L<<30),rng.NextInt64(1,1L<<30));
                        acc.AddProduct(x,y); var (a,b)=x.AsFraction(); var (c,e)=y.AsFraction(); Add(a*c,b*e); break;
                    }
                    case 2:
                    {
                        var x=DRNumber128.FromFraction(Random128Big(rng),BigInteger.Abs(Random128Big(rng))+1);
                        acc.Subtract(x); var (n,d)=x.AsFraction(); Add(-n,d); break;
                    }
                    case 3:
                    {
                        var x=DRNumber128.FromFraction(rng.NextInt64(-(1L<<60),1L<<60),rng.NextInt64(1,1L<<60));
                        var y=DRNumber128.FromFraction(rng.NextInt64(-(1L<<60),1L<<60),rng.NextInt64(1,1L<<60));
                        acc.AddProduct(x,y); var (a,b)=x.AsFraction(); var (c,e)=y.AsFraction(); Add(a*c,b*e); break;
                    }
                    case 4:
                    {
                        var x=DRNumber128.FromDouble(Math.ScaleB(rng.NextDouble()-0.5,rng.Next(-300,300)));
                        var y=DRNumber128.FromDouble(Math.ScaleB(rng.NextDouble()-0.5,rng.Next(-300,300)));
                        acc.AddProduct(x,y); var (a,b)=x.AsFraction(); var (c,e)=y.AsFraction(); Add(a*c,b*e); break;
                    }
                    case 5:
                    {
                        var x=DRNumber64.FromDouble(Math.ScaleB(rng.NextDouble()-0.5,rng.Next(-40,40)));
                        acc.Add(x); var (n,d)=x.AsFraction(); Add(n,d); break;
                    }
                    default:
                    {
                        BigInteger n=(BigInteger)rng.NextInt64(-(1L<<50),1L<<50)*rng.NextInt64(1,1L<<50), d=(BigInteger)rng.NextInt64(1,1L<<50)*rng.NextInt64(1,1L<<20);
                        acc.AddFraction(n,d); Add(n,d); break;
                    }
                }
                if ((i%9)==8)
                {
                    var (cn,cd)=acc.ToFraction();
                    if (!cn.IsZero)
                    {
                        Check(cn==sn && cd==sd,$"accumulator running sum run {run} term {i} kind {kind} wide {acc.IsWide} got {cn}/{cd} want {sn}/{sd}");
                    }
                }
            }
            var (rn,rd)=acc.ToFraction();
            if (sn.IsZero) sd=1;
            Check(rn==sn && rd==sd,"accumulator exact sum");
            if (!sn.IsZero)
            {
                Check(acc.ToDRNumber64().Bits==DRNumber64.FromFraction(sn,sd).Bits,"accumulator DRNumber64 rounding");
                Check(acc.ToDRNumber128().Bits==DRNumber128.FromFraction(sn,sd).Bits,"accumulator DRNumber128 rounding");
            }
            if (acc.IsWide) wideRuns++;
            runs++;
        }
        Console.WriteLine($"PASS limb-buffer accumulator vs BigInteger sums, {runs:N0} sequences ({wideRuns:N0} reached the wide state)");
    }

    // Mean, sample variance, covariance and least squares for both types against BigInteger fractions.
    internal static void Statistics(Random rng)
    {
        int sets=0;
        for (int run=0;run<1_500;run++)
        {
            int count=rng.Next(2,40);
            int style=rng.Next(4);
            var x=new DRNumber128[count];
            var y=new DRNumber128[count];
            DRNumber128 Make()
            {
                switch (style)
                {
                    case 0: return DRNumber128.FromFraction(rng.NextInt64(-1000,1000),rng.Next(1,13));
                    case 1: return DRNumber128.FromFraction(rng.NextInt64(-(1L<<50),1L<<50),rng.NextInt64(1,1L<<50));
                    case 2: return DRNumber128.FromDouble(Math.ScaleB(rng.NextDouble()-0.5,rng.Next(-80,80)));
                    default: return DRNumber128.FromFraction(rng.NextInt64(-(1L<<58),1L<<58),rng.NextInt64(1,1L<<58));
                }
            }
            for (int i=0;i<count;i++){x[i]=Make();y[i]=Make();}
            if (rng.Next(5)==0) for (int i=1;i<count;i++) x[i]=x[0];   // zero variance
            BigInteger N=count;
            // Reference moments over the exact rationals.
            var xf=new (BigInteger N,BigInteger D)[count];
            var yf=new (BigInteger N,BigInteger D)[count];
            for (int i=0;i<count;i++){xf[i]=x[i].AsFraction();yf[i]=y[i].AsFraction();}
            (BigInteger N,BigInteger D) Sum(Func<int,(BigInteger N,BigInteger D)> f)
            {
                BigInteger sn=0,sd=1;
                for (int i=0;i<count;i++){var (n,d)=f(i);sn=sn*d+n*sd;sd*=d;var g=BigInteger.GreatestCommonDivisor(sn,sd);if(!g.IsOne&&!g.IsZero){sn/=g;sd/=g;}}
                return (sn,sd);
            }
            var sx=Sum(i=>xf[i]);
            var sy=Sum(i=>yf[i]);
            var sxx=Sum(i=>(xf[i].N*xf[i].N,xf[i].D*xf[i].D));
            var sxy=Sum(i=>(xf[i].N*yf[i].N,xf[i].D*yf[i].D));
            // count*Sxx - Sx^2 and count*Sxy - Sx*Sy as fractions
            (BigInteger N,BigInteger D) Center((BigInteger N,BigInteger D) a,(BigInteger N,BigInteger D) b,(BigInteger N,BigInteger D) c)
                => (N*a.N*b.D*c.D-b.N*c.N*a.D,a.D*b.D*c.D);
            var cxx=Center(sxx,sx,sx);
            var cxy=Center(sxy,sx,sy);
            var syy=Sum(i=>(yf[i].N*yf[i].N,yf[i].D*yf[i].D));
            var cyy=Center(syy,sy,sy);
            DRNumber128 R128(BigInteger n,BigInteger d) => n.IsZero ? default : DRNumber128.FromFraction(n,d);
            DRNumber64 R64(BigInteger n,BigInteger d) => n.IsZero ? default : DRNumber64.FromFraction(n,d);

            Check(Statistics128.Mean(x).Bits==R128(sx.N,sx.D*N).Bits,"Statistics128.Mean");
            Check(Statistics128.PopulationVariance(x).Bits==R128(cxx.N,cxx.D*N*N).Bits,$"Statistics128.PopulationVariance run {run} n {count} style {style} got {Statistics128.PopulationVariance(x).AsFraction()} want {R128(cxx.N,cxx.D*N).AsFraction()}");
            Check(Statistics128.SampleVariance(x).Bits==R128(cxx.N,cxx.D*N*(N-1)).Bits,"Statistics128.SampleVariance");
            Check(Statistics128.PopulationCovariance(x,y).Bits==R128(cxy.N,cxy.D*N*N).Bits,"Statistics128.PopulationCovariance");
            Check(Statistics128.SampleCovariance(x,y).Bits==R128(cxy.N,cxy.D*N*(N-1)).Bits,"Statistics128.SampleCovariance");
            if (!cxx.N.IsZero)
            {
                var fit=Statistics128.FitLine(x,y);
                Check(fit.Slope.Bits==R128(cxy.N*cxx.D,cxy.D*cxx.N).Bits,"Statistics128.FitLine slope");
                // value at x0 = mean(y) + slope * (x0 - mean(x))
                var slopeN=cxy.N*cxx.D; var slopeD=cxy.D*cxx.N;
                var x0=xf[0];
                // mean(y)=sy/N ; x0-mean(x) = (x0.N*sx.D*N - sx.N*x0.D)/(x0.D*sx.D*N)
                BigInteger meanN=sy.N, meanD=sy.D*N;
                BigInteger dxN=x0.N*sx.D*N-sx.N*x0.D, dxD=x0.D*sx.D*N;
                BigInteger termN=slopeN*dxN, termD=slopeD*dxD;
                BigInteger totalN=meanN*termD+termN*meanD, totalD=meanD*termD;
                Check(fit.ValueAtFirstX.Bits==R128(totalN,totalD).Bits,"Statistics128.FitLine intercept");
            }
            else
            {
                bool threw=false;
                try { Statistics128.FitLine(x,y); } catch (ArithmeticException) { threw=true; }
                Check(threw,"Statistics128.FitLine zero variance");
            }

            // DRNumber64 inputs: rebuild the reference from the 64-bit values.
            var x64=new DRNumber64[count];
            var y64=new DRNumber64[count];
            for (int i=0;i<count;i++)
            {
                x64[i]=DRNumber64.FromFraction(rng.NextInt64(-(1L<<27),1L<<27),rng.NextInt64(1,1L<<27));
                y64[i]=DRNumber64.FromFraction(rng.NextInt64(-(1L<<27),1L<<27),rng.NextInt64(1,1L<<27));
                xf[i]=x64[i].AsFraction(); yf[i]=y64[i].AsFraction();
            }
            sx=Sum(i=>xf[i]); sy=Sum(i=>yf[i]);
            sxx=Sum(i=>(xf[i].N*xf[i].N,xf[i].D*xf[i].D));
            sxy=Sum(i=>(xf[i].N*yf[i].N,xf[i].D*yf[i].D));
            cxx=Center(sxx,sx,sx); cxy=Center(sxy,sx,sy);
            Check(Statistics64.Mean(x64).Bits==R64(sx.N,sx.D*N).Bits,"Statistics64.Mean");
            Check(Statistics64.PopulationVariance(x64).Bits==R64(cxx.N,cxx.D*N*N).Bits,$"Statistics64.PopulationVariance got {Statistics64.PopulationVariance(x64).AsFraction()} want {R64(cxx.N,cxx.D*N).AsFraction()} exact {cxx.N}/{cxx.D*N}");
            Check(Statistics64.SampleVariance(x64).Bits==R64(cxx.N,cxx.D*N*(N-1)).Bits,"Statistics64.SampleVariance");
            Check(Statistics64.PopulationCovariance(x64,y64).Bits==R64(cxy.N,cxy.D*N*N).Bits,"Statistics64.PopulationCovariance");
            Check(Statistics64.SampleCovariance(x64,y64).Bits==R64(cxy.N,cxy.D*N*(N-1)).Bits,"Statistics64.SampleCovariance");
            if (!cxx.N.IsZero)
                Check(Statistics64.FitLine(x64,y64).Slope.Bits==R64(cxy.N*cxx.D,cxy.D*cxx.N).Bits,"Statistics64.FitLine slope");
            sets++;
        }
        Console.WriteLine($"PASS Mean/SampleVariance/Covariance/FitLine for both types vs BigInteger, {sets:N0} data sets");
    }

    // InCircle and SegmentsIntersect against an independent integer evaluation (4x4 lifted determinant).
    internal static void Geometry(Random rng)
    {
        int circles=0, segments=0, zeros=0, touching=0;
        for (int run=0;run<40_000;run++)
        {
            bool wide=rng.Next(2)==0;
            int mode=rng.Next(5);
            var pts=new (BigInteger N,BigInteger D)[8];
            // Cocircular, nearly cocircular, random and clustered configurations.
            long[][] circle={new long[]{3,4},new long[]{-3,4},new long[]{5,0},new long[]{0,-5},new long[]{4,-3},new long[]{-5,0},new long[]{0,5},new long[]{-4,-3}};
            long den=rng.Next(1,50);
            (BigInteger,BigInteger) Coord(long n)=>(n,den);
            for (int i=0;i<4;i++)
            {
                long cx,cy;
                if (mode<2){var c=circle[rng.Next(8)];cx=c[0];cy=c[1];}
                else if (mode==2){var c=circle[rng.Next(8)];cx=c[0]*1_000_000+rng.Next(-1,2);cy=c[1]*1_000_000+rng.Next(-1,2);}
                else {cx=rng.NextInt64(-1000,1000);cy=rng.NextInt64(-1000,1000);}
                pts[2*i]=Coord(cx); pts[2*i+1]=Coord(cy);
            }
            long shiftN=mode==4?rng.NextInt64(-(1L<<40),1L<<40):0;
            int scale=rng.Next(-20,20);
            BigInteger[] ints=new BigInteger[8];
            var fp64=new DRNumber64[8];
            var fp128=new DRNumber128[8];
            bool ok=true;
            for (int i=0;i<8;i++)
            {
                var (n,d)=pts[i];
                // Value = n/d * 2^scale + shift offset, built as an exact rational then stored exactly or skipped.
                BigInteger num=n*(BigInteger)Math.Pow(1,0)+shiftN*d, dd=d;
                var v128=DRNumber128.FromFraction(num<<Math.Max(0,scale),dd<<Math.Max(0,-scale),Rounding.BestFraction);
                var v64=DRNumber64.FromFraction(num<<Math.Max(0,scale),dd<<Math.Max(0,-scale),Rounding.BestFraction);
                fp128[i]=v128; fp64[i]=v64;
            }
            if (!ok) continue;
            // Reference on the stored 128-bit values.
            int expected128=InCircleReference(fp128.Select(v=>v.AsFraction()).ToArray());
            Check(Predicates.InCircle(fp128[0],fp128[1],fp128[2],fp128[3],fp128[4],fp128[5],fp128[6],fp128[7])==expected128,"InCircle128");
            int expected64=InCircleReference(fp64.Select(v=>v.AsFraction()).ToArray());
            Check(Predicates.InCircle(fp64[0],fp64[1],fp64[2],fp64[3],fp64[4],fp64[5],fp64[6],fp64[7])==expected64,"InCircle64");
            if (expected128==0) zeros++;
            circles++;

            // Segments: points from the same eight values (a,b) and (c,d).
            bool want128=SegmentsReference(fp128.Select(v=>v.AsFraction()).ToArray());
            Check(Predicates.SegmentsIntersect(fp128[0],fp128[1],fp128[2],fp128[3],fp128[4],fp128[5],fp128[6],fp128[7])==want128,"SegmentsIntersect128");
            bool want64=SegmentsReference(fp64.Select(v=>v.AsFraction()).ToArray());
            Check(Predicates.SegmentsIntersect(fp64[0],fp64[1],fp64[2],fp64[3],fp64[4],fp64[5],fp64[6],fp64[7])==want64,"SegmentsIntersect64");
            if (want128) touching++;
            segments++;
            _=wide;
        }
        Console.WriteLine($"PASS InCircle and SegmentsIntersect vs integer reference, {circles:N0} InCircle ({zeros:N0} cocircular), {segments:N0} segment pairs ({touching:N0} intersecting)");
    }

    static BigInteger[] Common((BigInteger N,BigInteger D)[] v)
    {
        BigInteger common=1;
        foreach (var (_,d) in v) common=common/BigInteger.GreatestCommonDivisor(common,d)*d;
        return v.Select(f=>f.N*(common/f.D)).ToArray();
    }

    static BigInteger Det3(BigInteger[,] m) =>
        m[0,0]*(m[1,1]*m[2,2]-m[1,2]*m[2,1])-m[0,1]*(m[1,0]*m[2,2]-m[1,2]*m[2,0])+m[0,2]*(m[1,0]*m[2,1]-m[1,1]*m[2,0]);

    // Expand the 4x4 determinant of rows (x, y, x^2+y^2, 1) along the last column.
    static int InCircleReference((BigInteger N,BigInteger D)[] p)
    {
        var v=Common(p);
        var rows=new BigInteger[4][];
        for (int i=0;i<4;i++) rows[i]=new[]{v[2*i],v[2*i+1],v[2*i]*v[2*i]+v[2*i+1]*v[2*i+1],BigInteger.One};
        BigInteger det=0;
        for (int skip=0;skip<4;skip++)
        {
            var m=new BigInteger[3,3];
            int r=0;
            for (int i=0;i<4;i++)
            {
                if (i==skip) continue;
                for (int c=0;c<3;c++) m[r,c]=rows[i][c];
                r++;
            }
            // cofactor sign along column 3 (index 3): (-1)^(skip+3)
            BigInteger term=Det3(m);
            det+=((skip+3)%2==0?1:-1)*term;
        }
        // For counter-clockwise a,b,c this determinant is positive when d is inside.
        return det.Sign;
    }

    static int OrientReference((BigInteger N,BigInteger D) ax,(BigInteger N,BigInteger D) ay,(BigInteger N,BigInteger D) bx,(BigInteger N,BigInteger D) by,
        (BigInteger N,BigInteger D) cx,(BigInteger N,BigInteger D) cy)
    {
        var v=Common(new[]{ax,ay,bx,by,cx,cy});
        return ((v[2]-v[0])*(v[5]-v[1])-(v[3]-v[1])*(v[4]-v[0])).Sign;
    }

    static bool SegmentsReference((BigInteger N,BigInteger D)[] p)
    {
        var v=Common(p);
        BigInteger[] q=v;
        int Orient(int a,int b,int c)=>((q[2*b]-q[2*a])*(q[2*c+1]-q[2*a+1])-(q[2*b+1]-q[2*a+1])*(q[2*c]-q[2*a])).Sign;
        bool On(int a,int b,int c)=>BigInteger.Min(q[2*a],q[2*b])<=q[2*c] && q[2*c]<=BigInteger.Max(q[2*a],q[2*b]) &&
                                    BigInteger.Min(q[2*a+1],q[2*b+1])<=q[2*c+1] && q[2*c+1]<=BigInteger.Max(q[2*a+1],q[2*b+1]);
        int o1=Orient(0,1,2),o2=Orient(0,1,3),o3=Orient(2,3,0),o4=Orient(2,3,1);
        if (o1*o2<0 && o3*o4<0) return true;
        return (o1==0&&On(0,1,2))||(o2==0&&On(0,1,3))||(o3==0&&On(2,3,0))||(o4==0&&On(2,3,1));
    }

    // Floor/Ceiling/Truncate/Round/Pow/Reciprocal/IsInteger/TryGetFraction against BigInteger arithmetic.
    internal static void MathApi(Random rng)
    {
        static BigInteger FloorDiv(BigInteger n,BigInteger d){var q=BigInteger.DivRem(n,d,out var r);return r.Sign<0?q-1:q;}
        static BigInteger RoundRef(BigInteger n,BigInteger d,MidpointRounding mode)
        {
            var f=FloorDiv(n,d);
            var twice=2*(n-f*d);          // 2*frac*d, compare with d
            int c=twice.CompareTo(d);
            // The directed modes act as Truncate, Floor and Ceiling, like Math.Round.
            if (mode==MidpointRounding.ToZero) return n.Sign>=0?f:(twice.IsZero?f:f+1);
            if (mode==MidpointRounding.ToNegativeInfinity) return f;
            if (mode==MidpointRounding.ToPositiveInfinity) return twice.IsZero?f:f+1;
            if (c<0) return f;
            if (c>0) return f+1;
            return mode==MidpointRounding.ToEven ? (f.IsEven?f:f+1) : (n.Sign>=0?f+1:f);
        }
        int count=0;
        var modes=new[]{MidpointRounding.ToEven,MidpointRounding.AwayFromZero,MidpointRounding.ToZero,MidpointRounding.ToNegativeInfinity,MidpointRounding.ToPositiveInfinity};
        for (int run=0;run<30_000;run++)
        {
            int style=rng.Next(4);
            long n=style==0 ? rng.NextInt64(-40,40) : rng.NextInt64(-(1L<<26),1L<<26);
            long d=style==0 ? rng.Next(1,6)*2 : rng.NextInt64(1,1L<<26);
            if (style==3) { n=(n|1)*(rng.Next(2)==0?1:-1); d=2; }   // exact halves
            var x64=DRNumber64.FromFraction(n,d);
            var x128=DRNumber128.FromFraction((BigInteger)n*(rng.Next(2)==0?1:1_000_003),d);
            foreach (var (fn,fd,is64) in new[]{(x64.AsFraction().N,x64.AsFraction().D,true),(x128.AsFraction().N,x128.AsFraction().D,false)})
            {
                BigInteger fl=FloorDiv(fn,fd), ce=-FloorDiv(-fn,fd), tr=fn.Sign<0?ce:fl;
                bool isInt=fd.IsOne;
                if (is64)
                {
                    Check(x64.IsInteger==isInt,"DRNumber64.IsInteger");
                    Check(x64.Floor().AsFraction()==(fl,1) && x64.Ceiling().AsFraction()==(ce,1) && x64.Truncate().AsFraction()==(tr,1),"DRNumber64 Floor/Ceiling/Truncate");
                    foreach (var m in modes)
                        Check(x64.Round(m).AsFraction()==(RoundRef(fn,fd,m),1),$"DRNumber64.Round {m}");
                    Check(x64.TryGetFraction(out var num,out var den) && (BigInteger)num==fn && (BigInteger)den==fd,"DRNumber64.TryGetFraction");
                    int e=rng.Next(-5,6);
                    if (!x64.IsZero || e>=0)
                    {
                        BigInteger pn=BigInteger.Pow(fn,Math.Abs(e)), pd=BigInteger.Pow(fd,Math.Abs(e));
                        var want=e>=0 ? (pn.IsZero?default:DRNumber64.FromFraction(pn,pd)) : DRNumber64.FromFraction(pd,pn);
                        if (e==0) want=DRNumber64.One;
                        Check(DRNumber64.Pow(x64,e).Bits==want.Bits,"DRNumber64.Pow");
                    }
                    if (!x64.IsZero) Check(x64.Reciprocal().Bits==DRNumber64.FromFraction(fd,fn).Bits,"DRNumber64.Reciprocal");
                    Check(x64.Signum==fn.Sign && DRNumber64.Abs(x64).AsFraction()==(BigInteger.Abs(fn),fd),"DRNumber64.Signum/Abs");
                }
                else
                {
                    Check(x128.IsInteger==isInt,"DRNumber128.IsInteger");
                    Check(x128.Floor().AsFraction()==(fl,1) && x128.Ceiling().AsFraction()==(ce,1) && x128.Truncate().AsFraction()==(tr,1),"DRNumber128 Floor/Ceiling/Truncate");
                    foreach (var m in modes)
                        Check(x128.Round(m).AsFraction()==(RoundRef(fn,fd,m),1),$"DRNumber128.Round {m}");
                    Check(x128.TryGetFraction(out var num,out var den) && (BigInteger)num==fn && (BigInteger)den==fd,"DRNumber128.TryGetFraction");
                    int e=rng.Next(-5,6);
                    if (!x128.IsZero || e>=0)
                    {
                        BigInteger pn=BigInteger.Pow(fn,Math.Abs(e)), pd=BigInteger.Pow(fd,Math.Abs(e));
                        var want=e>=0 ? (pn.IsZero?default:DRNumber128.FromFraction(pn,pd)) : DRNumber128.FromFraction(pd,pn);
                        if (e==0) want=DRNumber128.One;
                        Check(DRNumber128.Pow(x128,e).Bits==want.Bits,"DRNumber128.Pow");
                    }
                    if (!x128.IsZero) Check(x128.Reciprocal().Bits==DRNumber128.FromFraction(fd,fn).Bits,"DRNumber128.Reciprocal");
                    Check(x128.Signum==fn.Sign && DRNumber128.Abs(x128).AsFraction()==(BigInteger.Abs(fn),fd),"DRNumber128.Signum/Abs");
                }
            }
            count++;
        }
        bool threw=false;
        try { DRNumber64.Pow(default,-1); } catch (DivideByZeroException) { threw=true; }
        Check(threw,"DRNumber64.Pow zero negative");
        threw=false;
        try { DRNumber128.Pow(default,-1); } catch (DivideByZeroException) { threw=true; }
        Check(threw,"DRNumber128.Pow zero negative");
        Check(DRNumber64.Clamp(DRNumber64.FromFraction(5,1),DRNumber64.FromFraction(1,1),DRNumber64.FromFraction(3,1)).AsFraction()==(3,1),"Clamp");
        Console.WriteLine($"PASS Floor/Ceiling/Truncate/Round(5 modes)/Pow/Reciprocal/IsInteger/TryGetFraction, {count:N0} values per type");
    }

    static BigInteger Random128Big(Random rng) => (BigInteger)(Random128(rng)>>rng.Next(0,100))*(rng.Next(2)==0?1:-1);

    static void CheckEncode(UInt128 actual,UInt128 expected,string name)
    {
        if (actual!=expected) throw new InvalidOperationException($"{name}: {actual:X} != {expected:X}");
    }

    static UInt128 Random128(Random rng)
    {
        int length=rng.Next(1,129);
        var bytes=new byte[16];
        rng.NextBytes(bytes);
        UInt128 value=((UInt128)BitConverter.ToUInt64(bytes,0)<<64)|BitConverter.ToUInt64(bytes,8);
        return length==128 ? value : value&((UInt128.One<<length)-1);
    }

    static BigInteger RandomWide(Random rng)
    {
        int length=rng.Next(65,129);
        UInt128 value=Random128(rng);
        value|=UInt128.One<<(length-1);
        if (length<128) value&=(UInt128.One<<length)-1;
        return (BigInteger)value;
    }

    static void Check(bool pass,string name)
    {
        if (!pass) throw new InvalidOperationException(name);
    }
}
