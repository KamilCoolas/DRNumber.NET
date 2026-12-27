"""Reconcile raw data and generate stratified tables. Run from CompetitiveSuite."""
import csv, gzip, json, math, shutil, statistics as st, sys
from pathlib import Path
from collections import defaultdict, Counter

out=Path('v2/evidence')
def rows(name):
    with open(name) as f: return list(csv.DictReader(f))

def save(name,header,values):
    with (out/name).open('w') as f:
        w=csv.writer(f,lineterminator='\n')
        w.writerow(header.split())
        w.writerows(values)

def capture(root):
    (out/'bdn').mkdir(exist_ok=True)
    for folder in (root/'final').glob('[123]-*'):
        assert (folder/'complete').exists()
        raw=(folder/'results/Operators-report-full-compressed.json').read_bytes()
        (out/'bdn'/(folder.name+'.json.gz')).write_bytes(gzip.compress(raw,mtime=0))
    shutil.copyfile(root/'final/settings.json',out/'bdn/settings.json')
    for path in (root/'panels').glob('*'):
        if path.suffix in ('.csv','.txt') and path.stat().st_size: shutil.copy(path,out)

def stats(groups, intervals=12):
    for key,rep in sorted(groups.items()):
        assert set(rep)=={1,2,3} and all(len(g)==intervals for g in rep.values()),key
        x=[v for g in rep.values() for v,_ in g]
        b=[a for g in rep.values() for _,a in g]
        means=[st.mean(v for v,_ in rep[j]) for j in (1,2,3)]
        half=4.30265273*st.stdev(means)/math.sqrt(3)
        m=st.median(x)
        assert min(x)>0 and min(b)>=0
        yield [*key,len(x),*[round(v,6) for v in (m,st.mean(x),st.stdev(x),st.median(abs(t-m) for t in x),
            st.mean(x)-half,st.mean(x)+half,1e9/m,st.median(b),*means)]]

common='n median_ns mean_ns sd_ns mad_ns low95 high95 rate_s managed_b mean1 mean2 mean3'
def performance():
    checks={(r['shape'],r['op'],r['method']):[r[k] for k in ('n','exact','tol12','bytes')] for r in rows(out/'check.csv')}
    groups=defaultdict(dict)
    for f in (out/'bdn').glob('*.json.gz'):
        rep=int(f.name[0])
        for r in json.loads(gzip.decompress(f.read_bytes()))['Benchmarks']:
            params=dict(v.split('=') for v in r['Parameters'].split('&'))
            k=params['Shape'],params['Operation'],r['Method']
            assert rep not in groups[k] and f.name==f'{rep}-{k[0]}.json.gz'
            groups[k][rep]=[(m['Nanoseconds']/m['Operations'],r['Memory']['BytesAllocatedPerOperation'])
                for m in r['Measurements'] if m['IterationMode']=='Workload' and m['IterationStage']=='Actual']
    assert len(groups)==len(checks)==320 and groups.keys()==checks.keys()
    save('scalar.csv','shape op method '+common+' checked exact tol12 thread_b',
         (r+checks[tuple(r[:3])] for r in stats(groups)))
    for suite in ['phases','extended']:
        groups=defaultdict(lambda:defaultdict(list))
        for rep in (1,2,3):
            with open(out/f'{suite}-{rep}.csv') as stream:
                for scenario,method,i,count,ops,ns,b in csv.reader(stream):
                    g=groups[scenario,method][rep]
                    assert int(i)==len(g)
                    n=int(count)*int(ops)
                    g.append((float(ns)/n,int(b)/n))
        assert len(groups)==dict(phases=182,extended=106)[suite]
        print(suite,len(groups))
        save(suite+'.csv','scenario method '+common,stats(groups))

def controls():
    groups=defaultdict(lambda:defaultdict(list))
    for r in rows(out/'control-raw.csv'):
        key=r['scenario'],r['method']+' tier '+r['tiered']
        group=groups[key][int(r['rep'])]
        assert int(r['interval'])==len(group) and int(r['loops'])>0
        group.append((float(r['ns']),float(r['bytes'])))
    summary=rows(out/'control.csv')
    assert len(groups)==len(summary)==38
    for actual,record in zip(stats(groups,20),sorted(summary,key=lambda r:(r['scenario'],r['method'])),strict=True):
        expected=list(record.values())
        assert actual[:2]==expected[:2]
        assert all(abs(a-float(b))<0.000002 for a,b in zip(actual[2:],expected[2:],strict=True))
    print('control',len(groups))

def accuracy():
    rec=rows(out/'audit/accuracy.csv')
    cov={(r['family'],r['split'],r['format'],r['op']):r for r in rows('coverage.csv')}
    err={(r['family'],r['model'],r['op']):r for r in rows('errors.csv')}
    sums=defaultdict(Counter)
    keys=list(rec[0])[5:]
    seen=set()
    for r in rec:
        f,s,w,p,o=list(r.values())[:5]
        key=(f,s,w,p,o)
        assert key not in seen
        seen.add(key)
        c=Counter({k:int(r[k]) for k in keys})
        assert c['mismatch']==0 and c['exact']<=c['tol12']<=c['n']-c['I']-c['O']-c['Z']
        if o!='right':
            a=cov[f,s,'DR'+w,o]
            assert c['n']==int(a['n']) and c['all_fit']==int(a['all_fit'])<=c['exact']<=int(a['target_fits'])
            if s=='verification' and p=='Binary':
                e=err[f,'DR'+w+'-Binary',o]
                assert all(c[k]==int(e[v]) for k,v in zip(('exact','I','O','Z','underflow','tol12'),
                    ('exact','input_overflow','result_overflow','rounded_divisor_zero','nonzero_to_zero','tol_1e-12')))
        if p=='BestFraction': assert c['n']==sum(c[k] for k in ('better','worse','same','unpaired'))
        sums[f,w,p,o].update(c)
    assert len(seen)==576 and sum(c['n'] for c in sums.values())==24000000
    save('measured.csv','family width policy op '+' '.join(keys),([*k,*[c[a] for a in keys]] for k,c in sums.items()))
    print('oracle',sum(c['oracle'] for c in sums.values()))

if __name__=='__main__':
    if len(sys.argv)>1: capture(Path(sys.argv[1]))
    accuracy()
    performance()
    controls()
