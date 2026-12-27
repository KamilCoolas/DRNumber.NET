"""Exhaust every adjacent gap and both sides of each tie for small rational layouts."""
from fractions import Fraction as F
from bisect import bisect_left

def neighbors(grid,x):
    i=bisect_left(grid,x)
    return grid[max(0,i-1):i+1]

for bits in range(2,7):
    limit=2**bits-1
    exps=range(-4,4)
    grids={e:sorted({F(p,q)*F(2)**e for p in range(1,limit+1) for q in range(1,limit+1)}) for e in exps}
    allwords={}
    for e,g in grids.items():
        for z in g:allwords.setdefault(z,e)
    full=sorted(allwords)
    cases=0
    for a,b in zip(full,full[1:]):
        for k in range(4):
            x=(a*(4-k)+b*k)/4
            i=x.numerator.bit_length()-x.denominator.bit_length()
            i-=x<F(2)**i
            if i not in range(-4,3):continue
            def score(v):return abs(v-x),allwords[v],v
            y=min([a,b],key=score)
            hits=[]
            for e in [i,i+1]:
                for z in neighbors(grids[e],x):
                    f=z/F(2)**e
                    p,q=f.as_integer_ratio()
                    t=(p&-p).bit_length()-1
                    u=(q&-q).bit_length()-1
                    first=max(-4,e+t-u-bits+(p>>t).bit_length())
                    assert first==allwords[z]
                    hits.append(z)
            assert min(hits,key=score)==y
            cases+=1
    print(bits,len(full),cases)
