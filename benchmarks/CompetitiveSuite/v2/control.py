"""Re-run historical isolated methods with matched heap and CPU, varying JIT tiering."""
import csv,os,subprocess,sys
from pathlib import Path
from statistics import median,mean,stdev
from math import sqrt
exe,native,dest=map(Path,sys.argv[1:])
cases=[('application',s,m) for s in ('changing-sum','changing-64','mixed-64','repeated-64')
       for m in ['Dr64Full','Dr128Full','RationalsFull','GmpFull']+(['PeterFull'] if s=='mixed-64' else [])]
cases.extend([('offset-statistics','covariance',m) for m in ('Encode64','Encode128')])
dest.mkdir(exist_ok=True,parents=True)
with (dest/'control-raw.csv').open('w') as stream,(dest/'control.csv').open('w') as results:
    raw=csv.writer(stream,lineterminator='\n')
    raw.writerow('scenario method tiered rep interval loops ns bytes'.split())
    summary=csv.writer(results,lineterminator='\n')
    summary.writerow('scenario method n median_ns mean_ns sd_ns mad_ns low95 high95 rate_s managed_b mean1 mean2 mean3'.split())
    for panel,s,m in cases:
        for tier in [1,0]:
            env=dict(os.environ,DOTNET_GCHeapHardLimit='10000000',DOTNET_DbgEnableMiniDump='0',
                     LD_LIBRARY_PATH=str(native.resolve()),DOTNET_TieredCompilation=str(tier))
            x,b,means=[],[],[]
            for rep in [1,2,3]:
                output=subprocess.check_output(['taskset','-c','6','dotnet',exe,'--isolated-timing',panel,s,m],
                                               text=True,env=env,timeout=45)
                g=list(csv.reader(output.splitlines()))
                assert [int(r[0]) for r in g]==list(range(20))
                for row in g:
                    raw.writerow([s,m,tier,rep,*row])
                    x.append(float(row[2]))
                    b.append(float(row[3]))
                means.append(mean(x[-20:]))
            half=4.30265273*stdev(means)/sqrt(3)
            v=median(x)
            summary.writerow([s,m+' tier '+str(tier),len(x),*[round(y,6) for y in
                (v,mean(x),stdev(x),median(abs(t-v) for t in x),mean(x)-half,mean(x)+half,1e9/v,median(b),*means)]])
