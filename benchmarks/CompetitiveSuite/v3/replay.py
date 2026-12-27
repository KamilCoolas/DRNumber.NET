"""Feed two different release builds, compare complete tokens, audit the candidate independently."""
from pathlib import Path
import csv,sys,hashlib,random,subprocess
from collections import Counter,defaultdict
from concurrent.futures import ProcessPoolExecutor
from contextlib import ExitStack
v=Path(__file__).resolve().parent
sys.path.insert(0,str(v.parent/'v2'))
import audit
from census import draw,pairs,FAMILIES

def task(spec):
    f,s,n=spec
    r=random.Random(93896570+list(FAMILIES).index(f))
    fresh=s=='fresh'
    values=((draw(r,f),draw(r,f)) for i in range(n)) if fresh else pairs(f,s,n)
    counts=defaultdict(Counter)
    digest=hashlib.sha256()
    def fail(*why): raise ValueError(f,s,i,why)
    with ExitStack() as stack:
        processes=[stack.enter_context(subprocess.Popen(['dotnet',exe,'audit'],text=True,
            stdin=subprocess.PIPE,stdout=subprocess.PIPE)) for exe in sys.argv[1:3]]
        for i,(x,y) in enumerate(values):
            sample=fresh or i%250==0
            inp=' '.join(format(k,'x') for k in (*x,*y))+f' {int(sample)}\n'
            for p in processes:
                p.stdin.write(inp)
                p.stdin.flush()
            left,right=[p.stdout.readline() for p in processes]
            if left!=right or len(right.split())!=28: fail(left,right)
            digest.update((inp+right).encode())
            if i==0: witness=(inp.strip(),right.strip())
            audit.inspect(x,y,right.split(),counts,fail,sample)
        for p in processes:
            p.stdin.close()
            if p.wait():fail('exit')
    print(f,s,n,flush=True)
    return [[f,s,*k,*[c[a] for a in audit.KEYS]] for k,c in counts.items()],[f,s,n,digest.hexdigest(),*witness]

if __name__=='__main__':
    cases=[(f,s,n*w//5) for f,n in FAMILIES.items() for s,w in [('development',4),('verification',1)]]
    cases+=[(f,'fresh',100) for f in FAMILIES]
    with ProcessPoolExecutor(8) as pool:
        result=list(pool.map(task,sorted(cases,key=lambda t:(t[0]!='wide',-t[2]))))
    rows=[r for group,_ in result for r in group]
    old=list(csv.reader((v.parent/'v2/evidence/audit/accuracy.csv').open()))
    assert sorted(old[1:])==sorted([list(map(str,r)) for r in rows if r[1]!='fresh'])
    for name,head,data in [('replay',old[0],rows),('witness','family split pairs sha256 input output'.split(),[w for _,w in result])]:
        with (v/'data'/(name+'.csv')).open('w') as f:
            w=csv.writer(f,lineterminator='\n')
            w.writerow(head)
            w.writerows(sorted(data))
