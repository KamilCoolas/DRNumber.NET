"""Combine strata and compare the prior workloads without folding unlike measures together."""
import csv,math,sys,json,statistics as st
from collections import Counter,defaultdict
from pathlib import Path
from fractions import Fraction
here=Path(__file__).parent
out=here/'data'
def read(p):
    with open(p) as f:return list(csv.DictReader(f))
def save(name,h,rows):
    with (out/(name+'.csv')).open('w') as f:
        w=csv.writer(f,lineterminator='\n')
        w.writerow(h.split())
        w.writerows(rows)
def import_bdn(root,name):
    records=json.loads(next((root/'results').glob('*.json')).read_text())['Benchmarks']
    result=[]
    for r in records:
        params=dict(v.split('=') for v in r['Parameters'].split('&'))
        for m in r['Measurements']:
            if m['IterationMode']=='Workload' and m['IterationStage']=='Actual':
                result.append((params['Shape'],r['Method'],params['Operation'],m['LaunchIndex'],m['IterationIndex'],m['Operations'],m['Nanoseconds'],r['Memory']['BytesAllocatedPerOperation']))
    assert len(result)==(30 if name.startswith('long') else 1600)
    save(name,'shape type op launch iteration operations ns bytes',result)
if len(sys.argv)>1:
    root=Path(sys.argv[1])
    import_bdn(root/'isolated','long3')
    import_bdn(root/'scalar3','scalar3')
v2=here.parent/'v2/evidence'
prior=[]
for file,size in [('scalar',320),('extended',106),('phases',182)]:
    rows=read(v2/(file+'.csv'))
    assert len(rows)==size
    for r in rows:
        prior.append((file,r.get('shape',r.get('scenario')),r['method'],r.get('op','task'),float(r['median_ns']),float(r.get('thread_b',r['managed_b'])),r.get('exact','')))
rank=[]
for w in ('DR64','DR128'):
    values=[v for v in prior if v[2].startswith(w)]
    for i in sorted(values,key=lambda v:-v[4])[:20]:rank.append((w,*i,'',''))
for i in sorted(prior,key=lambda v:-v[5])[:20]:rank.append(('allocations',*i,'',''))
for ref in ['RationalsRaw','PeterRaw']:
    base={(s,o):t for panel,s,m,o,t,b,e in prior if m==ref}
    ratio=[(*r,r[4]/base[r[1],r[3]],'exact-value raw' if r[-1]=='256' else 'rounded vs exact raw')
           for r in prior if r[0]=='scalar' and r[2].startswith('DR')]
    for row in sorted(ratio,key=lambda r:-r[-2])[:20]:rank.append(('overhead-'+ref,*row))
    for row in sorted([r for r in ratio if r[6]=='256'],key=lambda r:r[-2])[:20]:rank.append(('favorable-'+ref,*row))
save('rank','group suite shape type op ns bytes exact ratio contract',rank)
# Reconstruct the two-exponent walk independently with exact Python integers.
counts=Counter()
def mark(name,k,value):
    bits=abs(value).bit_length()
    bucket=next((str(b) for b in (32,64,128,192,256,384,512,1024) if bits<=b),'over1024')
    counts[name,k,bucket]+=1
def walk(name,n,d,bits):
    n=abs(n)
    mark(name,'numerator',n);mark(name,'denominator',d)
    e=n.bit_length()-d.bit_length()
    e-=int((n<<max(-e,0))<(d<<max(0,e)))
    step=e-(51 if bits==28 else 111)
    den=d<<max(0,step)
    err=(n<<max(0,-step))%den
    best,bd=min(err,den-err),1<<max(0,-step)
    limit=(1<<bits)-1
    for j in (e,e+1):
        a,b=n<<max(-j,0),d<<max(0,j)
        mark(name,'shift',a);mark(name,'shift',b)
        x,y=a,b
        p,q,r,s=0,1,1,0
        while y:
            t,rem=divmod(x,y);mark(name,'remainder',rem)
            m=min((limit-p)//r if r else limit,(limit-q)//s if s else limit)
            if t>m:
                p,q=p+m*r,q+m*s
                break
            p,q,r,s=r,s,p+t*r,q+t*s
            x,y=y,rem
        for u,v in [(p,q),(r,s)]:
            if not u or not v:continue
            mark(name,'product',a*v);mark(name,'product',b*u)
            diff=abs(a*v-b*u);den=v<<max(0,-j)
            mark(name,'error',diff);mark(name,'comparison',diff*bd);mark(name,'comparison',best*den)
            if diff*bd<best*den:best,bd=diff,den
for line in (out/'fractions.tsv').read_text().splitlines():
    f,n,d=line.split()
    for b in [28,58]:walk(f+'-'+str(b),int(n),int(d),b)
save('widths','scenario stage upper_bits count',((*k,v) for k,v in sorted(counts.items())))
