"""Generate a standalone English explorer with no remote assets."""
import csv,json,statistics as st
from collections import defaultdict
from pathlib import Path
sections=[
 ('Beta.3 vs Beta.4','Paired launches. Speedup is beta.3 time divided by beta.4 time. Brackets give approximate 95% intervals across three launches. Full includes input conversion. Moment rows time only the final encode.'),
 ('Arithmetic performance','Out-of-process BenchmarkDotNet. Times are per operation. Exact counts cover 256 phase-one inputs with unchanged contracts. Early tier transitions affect these short runs. Raw operators may return unreduced fractions.'),
 ('Binary vs BestFraction','Compare like IDs. The policy applies both to input and output. Error is measured against the original source sum. BestFraction minimizes final error for its own stored inputs.'),
 ('DR64 vs DR128','Each ID uses identical source fractions. The numerator and denominator columns describe source generation. The mix is a requested percentage before canonicalization.'),
 ('Exact reduction performance','Queries on prepared operands unless marked Load. Try operations may return false. Reuse includes Clear. Merge builds one half before merging a prepared second half.'),
 ('Allocation and retained memory','Payload is array data only. ERational counts reference slots only. GMP includes operand limbs. Native gross and peak are separate from GC traffic. RSS includes runtime and scratch storage.'),
 ('Dataset scaling','Tiering off. A row is a diagnostic interval, sometimes a single large operation. Times for repeated queries are per query. Amortized figures add setup divided by reuse count. Native setup includes disposal.'),
 ('Competitive comparisons','Separate raw arithmetic, normalization, exact export and fixed-format output. GMP returns both integers. Binary128 returns both words. A fast approximate result does not imply exactness.'),
 ('Bottleneck analysis','Independent diagnostic probes. Forced branches are not additive. Width histograms simulate integer expressions. They do not measure runtime object sizes.'),
 ('Accuracy–performance trade-offs','Normalized error uses |result − source| / max(1, |source|). Select a tolerance to retain qualifying rows. Check relative and absolute errors separately near zero.'),
 ('Rejected optimizations','Forcing every positive initial grid exponent to zero helped an even first term. It made large dyadics leave the fixed grid and broke the zero-allocation gate.'),
 ('Benchmark methodology','A1 defaults, A2 explicit tiering and PGO, A3 tiering without PGO, A4 tiering off, A5 Native AOT. The first two normally share settings. Different launches are independent.')]
def read(s):return list(csv.DictReader(open('data/'+s+'.csv')))
rows=[]
def add(tabs,shape,typ,op,phase,n='',policy='',ns='',alloc='',tol='',ev='Diagnostic',**kw):
    if typ.startswith('DR'):
        if typ.endswith('Binary'):policy='Binary'
        if typ.endswith('Best'):policy='BestFraction'
        typ='DR128' if typ.startswith('DR128') else 'DR64'
    typ={'PeterRaw':'ERational raw','RationalsRaw':'Rationals raw'}.get(typ,typ)
    def num(x):return round(float(x),4) if x!='' else ''
    d=dict(Profile=shape,Format=typ,Operation=op,Phase=phase,N=str(n),Policy=policy,ns=num(ns),Bytes=num(alloc),tol=tol,Evidence=ev,**kw)
    rows.append([tabs,{k:v for k,v in d.items() if v!=''}])
def count(shape):return 16 if shape in ('changing16','changing-sum') else 32 if shape.endswith('variance') else 64
key={(r['shape'],r['type']):r for r in read('key-errors') if r['policy']=='BestFraction'}
for r in read('comparison'):
    p,s,t,o=[r[k] for k in ('phase','shape','type','op')]
    if p in ['basic','controls','control2','retest','tieroff']:continue
    extra={'β3 ns':round(float(r['before']),2),'β3 B':round(float(r['b3bytes']),2),'Speedup':round(float(r['speedup']),3),'95% CI':f"{float(r['low']):.2f} – {float(r['high']):.2f}"}
    k=key.get((s,t)) if o in ('Full','Encode') else None
    if k:extra.update({'Inputs':'exact' if k['inputExact']=='1' else 'rounded','Error':f"{float(k['error']):.3g}",'Encode abs':f"{float(k['encodingAbs']):.3g}"})
    policy='BestFraction' if k or o in ('Sum','Dot','Best') else 'Binary' if o=='Binary' else ''
    add([4] if p=='cleanBatch' else [0],s,t,o,p,count(s),policy,r['after'],r['bytes'],k['tol'] if k else '',ev='Production' if p in ('steady','confirm') else 'Diagnostic',**extra)
for label in ['operators','operators2']:
    if not Path('data/'+label+'.csv').exists():continue
    for r in read(label):
        add([1],r['shape'],r['type'],r['op'],'BDN · '+('1 CPU' if label=='operators' else '2 CPUs'),256,ns=r['median'],alloc=r['bytes'],**{'β3 ns':round(float(r['b3']),2),'Exact /256':r['exact'],'1e−12 /256':r['tol12']})
for r in read('map'):
    add([2,3,9],r['shape'],'DR'+r['width'],'Sum','Full',r['n'],r['policy'],r['full'],r['traffic'],r['tol'],ID=r['id'],Inputs=r['fit']+'/'+r['n'],Error=r['error'],**{'Stored error':r['storedError'],'Abs':r['abs'],'Relative':r['rel'],'Zero loss':r['underflow'],'Bits':r['num']+'/'+r['den'],'Exp':r['exp'],'Gap':r['gap'],'Denoms':r['distinct'],'Mix %':r['binaryPct'],'Stored binary':r['binaryStored'],'BigInteger':int(r['loadFallback'])+int(r['sumFallback']),'Prepared ns':round(float(r['ns']),2),'Prepared B':r['bytes']})
err={(r['shape'],r['n'],r['type']):r for r in read('sum-errors')}
for r in read('scale'):
    s,n,t=r['shape'],r['n'],r['type']
    q=err.get((s,n,t)) if r['op']=='Sum' else None
    a,_,p=t.partition('-')
    add([5,6,9] if q else [5,6],s,a,r['op'],'Query ×'+r['reuse'] if r['op']=='Sum' else 'Size sweep',n,p,r['ns'],r['bytes'],q['tol'] if q else '',Payload=r['payload'] if r['payload']!='0' else '',Status=r['status'],Abs=q['abs'] if q else '',Relative=q['rel'] if q else '')
for r in read('native'):
    add([5],r['shape'],r['type'],'Sum','Native memory',r['n'],**{'Setup gross':r['setup_gross'],'Setup peak':r['setup_peak'],'Query gross':r['query_gross'],'Query peak':r['query_peak']})
for r in read('rss'):
    add([5],r['shape'],r['type'],'Process','Sampled RSS',r['n'],**{'RSS KiB':r['sampled_peak_kib']})
for r in read('reuse'):
    if r['evidence']!='model':continue
    a,_,p=r['type'].partition('-')
    add([6],r['shape'],a,'Amortized sum','Reuse ×'+r['reuse'],r['n'],p,r['amortized'],ev='Derived',**{'Setup ns':round(float(r['setup']),2)})
for r in read('phases'):
    t,_,o=r['type'].partition('.')
    add([7],r['shape'],t,o,'Phase replay',count(r['shape']),ns=r['median'],alloc=r['bytes'])
groups=defaultdict(list)
for i in '123':
    for s,n,t,o,_,_,ns,b,*_ in csv.reader(open(f'data/stages{i}.csv')):
        groups[s,n,t,o].append((float(ns),float(b)))
for (s,n,t,o),g in groups.items():
    add([8,7] if t in ['Rationals','ERational'] else [8],s,t,o,'Isolated component',n,ns=st.median(x for x,y in g),alloc=st.median(y for x,y in g))
for r in read('widths'):
    s,b=r['scenario'].rsplit('-',1)
    add([8],s,'DR64' if b=='28' else 'DR128',r['stage'],'Bit histogram',count(s),ev='Simulated',Upper=r['upper_bits'],Count=r['count'])
for r in read('rank'):
    add([8],r['shape'],r['type'],r['op'],r['group'],ns=r['ns'],alloc=r['bytes'],ev='Historical')
for b in ['original','trial']:
    for i in '123':
        for s,n,t,o,_,_,ns,alloc,*_ in csv.reader(open(f'data/grid-{b}-{i}.csv')):
            add([10],s,t,o,b,n,ns=ns,alloc=alloc,Run=i)
for r in read('runtime/metrics'):
    add([11],r['shape'],r['type'],r['op'],'A'+r['config'],256,ns=r['median'],alloc=r['bytes'],MAD=round(float(r['mad']),2))
doc=Path('view.html.in').read_text()
Path('index.html').write_text(doc.replace('/*DATA*/',json.dumps([sections,rows],separators=(',',':'),ensure_ascii=False).replace('</','<\\/')))
