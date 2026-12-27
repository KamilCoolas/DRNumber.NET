"""Compute tolerance tests on exact fractions. Only round for display."""
from fractions import Fraction as F
import csv,math,sys,statistics as st
from collections import defaultdict,Counter
from pathlib import Path
v=Path(__file__).resolve().parent
sys.path.insert(0,str(v.parent/'v2'))
from audit import decode
sys.set_int_max_str_digits(100000)
w=Path(sys.argv[1])
data=v/'data'
def save(name,head,rows):
    with (data/(name+'.csv')).open('w') as f:
        writer=csv.writer(f,lineterminator='\n')
        writer.writerow(head.split())
        writer.writerows(rows)
def display(f):
    if not f:return '0'
    e=math.floor(math.log10(f.numerator)-math.log10(f.denominator))
    return f'{float(f/F(10)**e):.7f}e{e}'
def tol(x):return 999 if not x else max([0]+[k for k in [3,6,9,12,15,18,24,28,32] if x*10**k<=1])
sums={}
for r in csv.DictReader((data/'value.csv').open()):
    key=r['shape'],int(r['n'])
    if key not in sums:sums[key]={}
    z=r['raw']
    t=r['type']
    if t.startswith('DR'):q=F(*decode(z,int(t.split('-')[0][2:])))
    elif t=='binary128':
        b=int(z,16)
        k=(b>>112)&32767
        q=(-1 if b>>127 else 1)*((b%(1<<112))+(bool(k)<<112))*F(2)**(max(1,k)-16383-112)
    elif t=='Double':q=F(float(z))
    else:q=F(z)
    sums[key][t]=q
results=[]
def p(i):return (i*2654435761%2**32)%997-498
for (shape,count),group in sums.items():
    exact=F(sum(map(p,range(count))),1009) if shape=='shared' else sum(F(p(i),1009+i*6) for i in range(count))
    for t,q in group.items():
        if t in ['GMP','ERational','BigInteger','Rationals','Scaled']:assert q==exact,(shape,count,t)
        err=abs(q-exact)
        results.append([shape,count,t,int(q==exact),display(err),display(err/abs(exact)) if exact else '',tol(err/max(1,abs(exact)))])
save('sum-errors','shape n type exact abs rel tol',results)
trace=defaultdict(Counter)
for line in (w/'tracing.txt').read_text().splitlines():
    if line.startswith('@'):key=tuple(line[1:].split(','))
    else:trace[key][line]+=1
save('paths','id width policy stage path count',[[*k,t,c] for k,h in trace.items() for t,c in h.items()])
rows=[]
pairs=defaultdict(dict)
for r in csv.reader((w/'labmap.csv').open()):
    i,group,nb,db,e,gap,n,d,m,width,policy,fit,binary,word,zero=r[:15]
    a,b,c,x,y,z=[int(v,16) for v in r[15:21]]
    err=F(a,max(b,c))
    stored=F(x,max(y,z))
    ns,alloc,full,traffic=map(float,r[21:])
    load,final=[trace[i,width,policy,k]['big-integer-fallback'] for k in ['load','sum']]
    rows.append([*r[:14],int(zero=='True'),display(F(a,b)),display(F(a,c)) if c else '',display(err),display(stored),tol(err),load,final,ns,alloc,full,traffic])
    pairs[width,i][policy]=(word,err,stored,full,traffic,load+final,group)
assert len(rows)==1216
save('map','id shape num den exp gap n distinct binaryPct width policy fit binaryStored word underflow abs rel error storedError tol loadFallback sumFallback ns bytes full traffic',rows)
stats=[]
for width in ('64','128'):
    for shape in ('all','fields','blend','boundary'):
        matched=[(d['Binary'],d['BestFraction']) for (j,i),d in pairs.items() if j==width and (shape=='all' or d['Binary'][-1]==shape)]
        ratios=[float(b[1]/f[1]) for b,f in matched if f[1] and b[1]]
        counts=[sum(b[0]==f[0] for b,f in matched),sum(not b[1] and not f[1] for b,f in matched),sum(b[1]>f[1] for b,f in matched),sum(b[1]<f[1] for b,f in matched),sum(b[1]==f[1] and b[0]!=f[0] for b,f in matched)]
        for idx,name in enumerate(['Binary','BestFraction']):
            chosen=[p[idx] for p in matched]
            errs=sorted(p[1] for p in chosen)
            quantiles=[display(errs[math.ceil(k*len(errs))-1]) for k in [.5,.95,.99]]
            stats.append([width,shape,name,len(chosen),*counts,st.median(ratios) if ratios else '',sum(x==0 for x in errs),*quantiles,
                st.median(p[3] for p in chosen),st.median(p[4] for p in chosen),sum(p[5] for p in chosen),st.median(f[3]/b[3] for b,f in matched),
                *[sum(tol(x)>=k for x in errs) for k in [3,6,9,12,15,18,24,28,32]]])
save('policy','width shape policy n same commonExact betterBest worseBest tieDifferent medianRatioNonzero exact median p95 p99 medianFull medianBytes fallbacks medianCost e3 e6 e9 e12 e15 e18 e24 e28 e32',stats)
