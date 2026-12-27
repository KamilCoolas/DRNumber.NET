from census import *
from fractions import Fraction
from collections import Counter
import statistics
def independently(q):
    n,d=abs(q.numerator),q.denominator
    def binary(p,emin,emax):
        if not n: return True
        if d&(d-1): return False
        high=n.bit_length()-d.bit_length()
        unit=max(high-p+1,emin)
        return high<=emax and (n<<max(-unit,0))%(d<<max(unit,0))==0
    def rat(bits,s):
        for j in range(-s,s):
            a=n<<max(-j,0)
            b=d<<max(j,0)
            g=math.gcd(a,b)
            if max(a,b)<g<<bits: return True
        return False
    return (binary(24,-149,127),binary(53,-1074,1023),
            any(10**i%d==0 and n*(10**i//d)<2**96 for i in range(29)),
            binary(52,-1073,1023) or rat(28,32),
            binary(112,-16493,16383) or rat(58,512),binary(113,-16494,16383))
def validate():
    checked=0
    def check(q):
        nonlocal checked
        assert fits(q.numerator,q.denominator)==independently(q),q
        checked+=1
    for f in FAMILIES:
        for x,y in pairs(f,'verification',40):
            a,b=Fraction(*x),Fraction(*y)
            for pair,q in zip(results(x,y),(a,a+b,a-b,a*b,a/b)):
                assert pair==(q.numerator,q.denominator)
                check(q)
    for k in (-16495,-16494,-16493,-1075,-1074,-1073,-150,-149,-568,-567,-58,-57,58,59,568,569,1023,1024,16383,16384):
        check(Fraction(2)**k)
        check(Fraction(2)**k/7)
    for i in (0,1,-1,2**96-1,2**96,2**96+1):
        for d in (1,10**28,10**29,7,3): check(Fraction(i,d))
    print(checked,'targets checked by independent enumeration')
    data=list(csv.DictReader(open('coverage.csv')))
    assert len(data)==len(FAMILIES)*2*len(OPS)*len(FORMATS)
    cells={}
    for r in data:
        key=tuple(r[k] for k in ('family','split','op','format'))
        assert key not in cells
        n,t,e,a=map(int,(r[k] for k in ('n','target_fits','operands_fit','all_fit')))
        assert 0<=a<=min(t,e)<=max(t,e)<=n
        assert n==FAMILIES[key[0]]//5*(4 if key[1]=='development' else 1)
        if key[2]=='input': assert a==e==t
        cells[key]=(n,t,e,a)
    with open('summary.csv','w') as stream:
        writer=csv.writer(stream,lineterminator='\n')
        writer.writerow(['family','op','format','n','target_fits','operands_fit','all_fit','target_pct','all_pct'])
        for f in FAMILIES:
            for o in OPS:
                for m in FORMATS:
                    n,t,e,a=[sum(x) for x in zip(*(cells[f,s,o,m] for s in ('development','verification')))]
                    writer.writerow([f,o,m,n,t,e,a,round(100*t/n,4),round(100*a/n,4)])
def timings():
    from collections import defaultdict
    groups=defaultdict(list)
    for r in csv.DictReader(open('beta3-source.csv')):
        groups[tuple(r[k] for k in ('panel','scenario','method','phase'))].append(r)
    assert len(groups)==362
    with open('beta3-replay.csv','w') as stream:
        w=csv.writer(stream,lineterminator='\n')
        w.writerow(['panel','scenario','method','phase','intervals','median_ns','mad_ns','p95_interval_ns','median_alloc_B','exact','within_tol'])
        for key,rows in sorted(groups.items()):
            assert sorted(int(r['interval']) for r in rows)==list(range(20))
            times=sorted(float(r['ns_per_task']) for r in rows)
            assert all(math.isfinite(x) and x>0 for x in times)
            med=statistics.median(times)
            flags={(r['exact_result'],r['tolerance_1e_12']) for r in rows}
            assert len(flags)==1
            w.writerow([*key,20,round(med,4),round(statistics.median(abs(x-med) for x in times),4),times[18],
                        statistics.median(float(r['allocated_bytes_per_task']) for r in rows),*flags.pop()])
    print('362 historical cells replayed')
if __name__=='__main__':
    validate()
    timings()
