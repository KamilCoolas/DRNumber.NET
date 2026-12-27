"""Fresh task tables. Run from v3 after primary collection."""
import csv,statistics as st,math,sys,subprocess
from collections import defaultdict,Counter
from fractions import Fraction as F
from pathlib import Path
sys.path.insert(0,str(Path('../v2').resolve()))
from audit import decode
def read(name):return list(csv.DictReader(open('data/'+name+'.csv')))
def save(name,head,rows):
    with open('data/'+name+'.csv','w') as f:
        out=csv.writer(f,lineterminator='\n')
        out.writerow(head.split())
        out.writerows(rows)
def summary(x):
    m=st.median(x)
    return [m,st.mean(x),st.stdev(x),st.median(abs(t-m) for t in x),1e9/m]
def keys(r):return r['shape'],r['op'],r.get('type',r.get('method'))
prior={keys(r):r for r in csv.DictReader(open('../v2/evidence/scalar.csv'))}
def scalar(v):
    groups=defaultdict(list)
    for r in read(v):groups[keys(r)].append((float(r['ns'])/int(r['operations']),float(r['bytes'])))
    return {k:[*summary([a for a,b in g]),st.median(b for a,b in g)] for k,g in groups.items()}
short=scalar('scalar3')
current=scalar('scalar4')
assert short.keys()==current.keys()==prior.keys()
columns='median mean sd mad per_s bytes'
save('operators','shape op type b3 b3bytes '+columns+' exact tol12',[[*k,short[k][0],short[k][-1],*current[k],prior[k]['exact'],prior[k]['tol12']] for k in sorted(short)])
if Path('data/two4.csv').exists():
    a,b=scalar('two3'),scalar('two4')
    assert a.keys()==b.keys()==prior.keys()
    save('operators2','shape op type b3 b3bytes '+columns+' exact tol12',[[*k,a[k][0],a[k][-1],*b[k],prior[k]['exact'],prior[k]['tol12']] for k in sorted(a)])
save('long','shape op type version '+columns,[[*k,v,*r] for v in ['long3','long4'] for k,r in scalar(v).items()])
groups=defaultdict(list)
for i in '123':
    for name,t,j,count,ops,ns,b in csv.reader(open('data/phases'+i+'.csv')):
        k=int(count)*int(ops)
        groups[name,t].append((float(ns)/k,float(b)/k))
assert len(groups)==182
save('phases','shape type '+columns,[[*k,*summary([a for a,b in g]),st.median(b for a,b in g)] for k,g in sorted(groups.items())])
by=defaultdict(dict)
for r in read('runtime/metrics'):by[r['shape'],r['op'],r['config']][r['type']]=float(r['median'])
orders=[]
for (s,o,c),d in sorted(by.items()):
    orders.append([s,o,c,*sorted(d,key=d.get)])
save('order','shape op config first second third fourth fifth sixth seventh eighth',orders)
amort=[]
load={}
for r in read('scale'):
    if r['op'].startswith('Create'):load[r['shape'],r['n'],r['type']]=float(r['ns'])
for r in read('scale'):
    if r['op']!='Sum':continue
    s,n,t=r['shape'],r['n'],r['type']
    a=load[s,n,t.split('-')[0]]
    b=float(r['ns'])
    if r['reuse']=='1':
        for count in (1,10,100,1000):amort.append([s,n,t,'model',count,a,b,a/count+b])
    amort.append([s,n,t,'observed query',r['reuse'],a,b,a/int(r['reuse'])+b])
save('reuse','shape n type evidence reuse setup query amortized',amort)
def comparable(label):
    src=read(label+'/metrics')
    g=defaultdict(dict)
    for r in src:g[keys(r)][r['version']]=r
    for p in read(label+'/pairs'):
        a,b=g[keys(p)].values()
        yield [label,*keys(p),a['median'],b['median'],a['bytes'],b['bytes'],p['speedup'],p['lower'],p['upper']]
save('comparison','phase shape op type before after b3bytes bytes speedup low high',[r for label in ('confirm','main','dual','native','basic','controls','control2','retest','cleanBatch','tieroff','steady') if Path('data/'+label+'/pairs.csv').exists() for r in comparable(label)])
if len(sys.argv)>1:
    source={}
    for name,n,d in csv.reader(open('data/fractions.tsv'),delimiter='\t'):
        source[name]=F(int(n),int(d))
    raw=''.join(f'{x.numerator:x} {x.denominator:x} 1 1 1\n' for x in source.values())
    result=subprocess.check_output(['dotnet',sys.argv[1],'audit'],input=raw,text=True).splitlines()
    rows=[]
    for (name,stored),line in zip(source.items(),result,strict=True):
        target=stored
        if name in ['covariance','variance']:
            x=[F((2*i+1)*(-1 if i%5==0 else 1),1009) for i in range(32)]
            y=x if name=='variance' else [2*v-F(i%3,1009) for i,v in enumerate(x)]
            target=sum(a*b for a,b in zip(x,y))/32-sum(x)*sum(y)/1024
        for width,idx in [(64,0),(128,14)]:
            if target!=stored and width==128:continue
            for policy,off in [('BestFraction',8),('Binary',2)]:
                word=line.split()[idx+off].split('/')[0]
                z=F(*decode(word,width))
                err=abs(z-target)/max(1,abs(target))
                code=999 if not err else max([0]+[k for k in [3,6,9,12,15,18,24,28,32] if err*10**k<=1])
                rows.append([name,'DR'+str(width),policy,word,int(stored==target),int(z==stored),int(z==target),float(err),float(abs(z-stored)),code])
    save('key-errors','shape type policy word inputExact storedExact sourceExact error encodingAbs tol',rows)
