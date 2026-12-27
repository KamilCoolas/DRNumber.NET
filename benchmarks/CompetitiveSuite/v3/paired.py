"""Fresh child processes, alternating order and atomic checkpoints."""
import argparse,csv,os,subprocess,sys,hashlib,math,statistics as st
from collections import defaultdict
from pathlib import Path
p=argparse.ArgumentParser()
p.add_argument('out',type=Path)
p.add_argument('mode')
p.add_argument('versions',nargs='+',type=Path)
p.add_argument('--configs',default='1')
p.add_argument('--ms',type=int,default=3)
p.add_argument('--samples',type=int,default=5)
p.add_argument('--cpu',default='3')
p.add_argument('--reps',type=int,default=3)
a=p.parse_args()
a.out.mkdir(parents=True,exist_ok=True)
groups=defaultdict(lambda:defaultdict(list))
def output(name,head,rows):
    with (a.out/(name+'.csv')).open('w') as f:
        w=csv.writer(f,lineterminator='\n')
        w.writerow(head.split())
        w.writerows(rows)
for rep in range(a.reps):
    for config in a.configs[rep:]+a.configs[:rep]:
        for path in a.versions[::(-1 if rep%2 else 1)]:
            v=path.name
            exe=path/('aot/Phase2' if config=='5' else 'bin/Phase2/release/Phase2.dll')
            dest=a.out/f'{v}-A{config}-{rep}.csv'
            env=dict(os.environ)
            for k in ('DOTNET_TieredCompilation','DOTNET_TieredPGO','COMPlus_TieredCompilation','COMPlus_TieredPGO'):env.pop(k,None)
            if config in '234':env['DOTNET_TieredCompilation']='0' if config=='4' else '1'
            if config in '23':env['DOTNET_TieredPGO']='1' if config=='2' else '0'
            binary=[exe] if config=='5' else [exe,exe.with_name('DRNumber.dll')]
            stamp=' '.join(hashlib.sha256(b.read_bytes()).hexdigest() for b in binary)+f' {a.mode} {a.ms} {a.samples} {a.cpu}'
            meta=dest.with_suffix('.txt')
            if not dest.exists():
                print(dest.name,flush=True)
                cmd=['taskset','-c',a.cpu]+([] if config=='5' else ['dotnet'])+[exe,a.mode,str(a.ms),str(a.samples)]
                with dest.with_suffix('.tmp').open('w') as f:
                    r=subprocess.run(cmd,env=env,stdout=f,stderr=subprocess.PIPE,text=True,timeout=300)
                    if r.returncode: raise RuntimeError(r.stderr)
                    meta.write_text(stamp+'\n'+r.stderr)
                dest.with_suffix('.tmp').replace(dest)
            assert meta.read_text().splitlines()[0]==stamp
            for shape,t,op,i,count,n,ns,b in csv.reader(dest.open()):
                rows=groups[config,shape,t,op,v][rep]
                assert len(rows)==int(i)
                size=int(count)*int(n)
                rows.append((float(ns)/size,float(b)/size))
summary=[]
pairs=[]
for k,series in groups.items():
    assert len(series)==a.reps and all(len(g)==a.samples for g in series.values())
    x=[v for g in series.values() for v,_ in g]
    m=st.median(x)
    summary.append([*k,len(x),m,st.mean(x),st.median(abs(t-m) for t in x),st.stdev(x),1e9/m,st.median(v for g in series.values() for _,v in g)])
    if len(a.versions)==2 and k[-1]==a.versions[0].name:
        other=groups[(*k[:-1],a.versions[1].name)]
        med=lambda g:st.median(v for v,_ in g)
        ratios=[med(series[j])/med(other[j]) for j in range(a.reps)]
        logs=list(map(math.log,ratios))
        u=st.mean(logs)
        assert a.reps==3
        h=4.302653*st.stdev(logs)/math.sqrt(a.reps)
        pairs.append([*k[:-1],math.exp(u),math.exp(u-h),math.exp(u+h),*ratios])
output('metrics','config shape type op version n median mean mad sd per_s bytes',sorted(summary))
if pairs:output('pairs','config shape type op speedup lower upper r1 r2 r3',sorted(pairs))
