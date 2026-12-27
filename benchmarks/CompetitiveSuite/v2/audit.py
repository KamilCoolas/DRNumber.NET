"""Bounded streaming audit, independent decoding, atomic per-split checkpoints."""
import argparse, csv, hashlib, json, os, resource, subprocess, sys, time
from collections import Counter, defaultdict
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
from error_panel import encode, operate, MODES
from census import pairs, fits, results, reduce_pair, FAMILIES

OPS = ['input','right','add','subtract','multiply','divide']
KEYS = ['n','exact','all_fit','tol12','underflow','I','O','Z','oracle','mismatch','better','worse','same','unpaired']

def decode(word,width):
    if word in ('I','O','Z'): return word
    w = int(word,16)
    m,s,p,b = (28,6,51,1023) if width==64 else (58,10,111,16383)
    if w>>(width-1):
        e = (w>>(2*m)) % (1<<s)
        if e>=1<<(s-1): e -= 1<<s
        a,d = (w>>m)%(1<<m),w%(1<<m)
        if not d: raise ValueError(word)
    else:
        k = (w>>p)%(2*b+2)
        if k==2*b+1: raise ValueError(word)
        a,d,e = w%(1<<p)+(bool(k)<<p),1,max(1,k)-b-p
    if w & (1<<(width-2)): a = -a
    if not a and w: raise ValueError('noncanonical zero')
    return reduce_pair(a<<max(0,e),d<<max(0,-e))

def inspect(x,y,row,counts,fail,sampled=True):
    targets = [x,y,*results(x,y)[1:]]
    fs = [fits(*q) for q in targets]
    for width,idx,start in [(64,3,0),(128,4,14)]:
        spec = MODES[f'DR{width}-Binary']
        for j,q in enumerate([x,y]):
            token = row[start+j]
            if (token!='-')!=fs[j][idx] or (token!='-' and decode(token,width)!=q):
                fail(width,'TryExact',OPS[j])
        for offset,policy in [(2,'Binary'),(8,'BestFraction')]:
            words = [s.split('/') for s in row[start+offset:start+offset+6]]
            actual = [decode(s[0],width) for s in words]
            if offset==2: binary=actual
            for i,((a,b),z,word) in enumerate(zip(targets,actual,words)):
                c=counts[width,policy,OPS[i]]
                c['n']+=1
                eligible=fs[i][idx] and (i<2 or (fs[0][idx] and fs[1][idx]))
                c['all_fit']+=eligible
                # Even without a full oracle sweep, Binary on these same stored
                # inputs is an admissible candidate for BestFraction.
                bound_failed=False
                if i>=2 and any(isinstance(v,str) for v in actual[:2]): expected='I'
                elif i==5 and not actual[1][0]: expected='Z'
                else:
                    t=targets[i] if i<2 else operate(i-1,*actual[:2])
                    pred=encode(t,spec)
                    if pred is None: expected='I' if i<2 else 'O'
                    elif offset==2 or pred==t: expected=pred
                    elif not isinstance(z,tuple): expected='finite'
                    else:
                        u,v=t
                        pn,pd=pred
                        zn,zd=z
                        # Outside the entire rational envelope Binary must win.
                        m,scale=(28,32) if width==64 else (58,512)
                        limit=(1<<m)-1
                        gap=abs(pn*v-u*pd)
                        outside=((abs(u)*pd+gap)*limit<<scale)<v*pd or (
                            abs(u)*pd-gap > (limit*v*pd<<(scale-1)))
                        expected=pred if outside else 'bounded'
                        bound_failed=abs(zn*v-u*zd)*pd>gap*zd
                bad = bound_failed or (expected!='bounded' and z!=expected) or (eligible and z!=(a,b))
                bad |= (len(word)==2)!=(sampled and offset==8 and isinstance(z,tuple))
                if len(word)==2:
                    c['oracle']+=1
                    # Exact values can have several equivalent encodings.
                    bad |= decode(word[1],width)!=z or (z!=t and word[0]!=word[1])
                if bad:
                    c['mismatch']+=1
                    fail(width,policy,OPS[i])
                if isinstance(z,str):
                    c[z]+=1
                else:
                    n,d=z
                    diff=abs(n*b-a*d)
                    c['exact']+=not diff
                    c['tol12']+=diff*10**12<=d*max(abs(a),b)
                    c['underflow']+=bool(not n and a)
                if offset==8:
                    ref=binary[i]
                    if isinstance(z,str) or isinstance(ref,str): c['unpaired']+=1
                    else:
                        v=diff*ref[1]-abs(ref[0]*b-a*ref[1])*d
                        c['better' if v<0 else 'worse' if v>0 else 'same']+=1

def task(args):
    f,s,num,out,exe,stride=args
    dest=out/f'{f}-{s}.json'
    if dest.exists(): return
    counts=defaultdict(Counter)
    samples,errors=[],[]
    start=time.monotonic()
    with subprocess.Popen(['dotnet',exe,'audit'],text=True,stdin=subprocess.PIPE,stdout=subprocess.PIPE) as proc:
        for i,(x,y) in enumerate(pairs(f,s,num)):
            proc.stdin.write(' '.join(format(k,'x') for k in (*x,*y))+f' {int(i%stride==0)}\n')
            proc.stdin.flush()
            row=proc.stdout.readline().split()
            if len(row)!=28: raise RuntimeError((f,s,i,row))
            if i<2: samples.append([i,row])
            inspect(x,y,row,counts,lambda *why:errors.append([i,why,row]),i%stride==0)
        proc.stdin.close()
        if proc.wait(): raise RuntimeError(f)
    data=dict(family=f,split=s,pairs=num,seconds=time.monotonic()-start,
              worker_peak_kib=resource.getrusage(resource.RUSAGE_SELF).ru_maxrss,
              child_peak_kib=resource.getrusage(resource.RUSAGE_CHILDREN).ru_maxrss,
              samples=samples,errors=errors,rows=[[*k,*[c[a] for a in KEYS]] for k,c in counts.items()])
    tmp=dest.with_suffix('.tmp')
    tmp.write_text(json.dumps(data))
    tmp.replace(dest)
    print(f,s,num,round(data['seconds'],2),len(errors),flush=True)

if __name__=='__main__':
    p=argparse.ArgumentParser()
    p.add_argument('exe',type=Path)
    p.add_argument('out',type=Path)
    p.add_argument('--limit',type=int,default=80000)
    p.add_argument('--jobs',type=int,default=5)
    p.add_argument('--stride',type=int,default=1000)
    args=p.parse_args()
    out=args.out
    out.mkdir(parents=True,exist_ok=True)
    config=out/'config.json'
    stamp=[args.limit,args.stride,sys.version,*[hashlib.sha256(path.read_bytes()).hexdigest()
        for path in [args.exe,args.exe.with_name('DRNumber.dll'),Path(__file__),Path('census.py'),Path('error_panel.py')]]]
    if config.exists() and json.loads(config.read_text())!=stamp: raise RuntimeError('Different audit version')
    config.write_text(json.dumps(stamp))
    tasks=[(f,s,min(args.limit,n*w//5),out,args.exe,args.stride)
           for f,n in FAMILIES.items() for s,w in [('development',4),('verification',1)]]
    with ProcessPoolExecutor(args.jobs) as pool:
        list(pool.map(task,sorted(tasks,key=lambda x:(x[0]!="wide",-x[2]))))
    errors=0
    with (out/'accuracy.csv').open('w') as stream:
        writer=csv.writer(stream,lineterminator='\n')
        writer.writerow(['family','split','width','policy','op',*KEYS])
        for f,s,n,*_ in tasks:
            data=json.loads((out/f'{f}-{s}.json').read_text())
            assert data['pairs']==n and len(data['rows'])==24
            errors+=len(data['errors'])
            for row in data['rows']: writer.writerow([f,s,*row])
    if errors: raise RuntimeError(f'{errors} discrepancies')
