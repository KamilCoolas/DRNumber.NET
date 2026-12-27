"""One child per increasing size, bounded by elapsed time, managed heap and resident set."""
import subprocess,os,sys,time,csv
from pathlib import Path
out=Path(__file__).parent/'data'
folder=Path(sys.argv[2])
folder.mkdir(exist_ok=True,parents=True)
sizes=[16,64,256,1024,4096,10000,100000,1000000,10000000]
types='Double Decimal Scaled DR64 DR128 Rationals ERational BigInteger GMP binary128'.split()
rows=[]
aux=[]
peaks=[]
for shape in ['shared','changing']:
    stopped=set()
    for n in sizes:
        print(shape,n,flush=True)
        for t in types:
            if shape=='changing' and t=='Scaled':continue
            base=folder/f'{shape}-{t}-{n}'
            limit=4096 if shape=='changing' else (1000000 if t in types[5:] else 10000000)
            if t in stopped or n>limit:
                rows.append(f'{shape},{n},{t},All,1,0,,,,RESOURCE_LIMIT')
                continue
            status='OK'
            start=time.monotonic()
            peak=0
            with base.with_suffix('.csv').open('w') as f,base.with_suffix('.txt').open('w') as err:
                p=subprocess.Popen(['taskset','-c','6','dotnet',sys.argv[1],shape,str(n),t],stdout=f,stderr=err,
                    env=dict(os.environ,DOTNET_GCHeapHardLimit='40000000',DOTNET_TieredCompilation='0'))
                while p.poll() is None:
                    try:
                        rss=Path(f'/proc/{p.pid}/status').read_text().split('VmRSS:')[1].split()[0]
                        peak=max(peak,int(rss))
                    except (OSError,IndexError):pass
                    if peak>1400000: status='RESOURCE_LIMIT'
                    if time.monotonic()-start>30:status='TIMEOUT'
                    if status!='OK':
                        p.kill()
                        p.wait()
                        break
                    time.sleep(.025)
            peaks.append(f'{shape},{n},{t},{peak},{time.monotonic()-start:.3f},{status}')
            if status!='OK':
                rows.append(f'{shape},{n},{t},All,1,0,,,,{status}')
                stopped.add(t)
            else:
                if p.returncode:raise RuntimeError(base.with_suffix('.txt').read_text()[-500:])
                rows+=base.with_suffix('.csv').read_text().splitlines()
                aux+=base.with_suffix('.txt').read_text().splitlines()
for name,head,lines in [('scale','shape,n,type,op,reuse,reps,ns,bytes,payload,status',rows),
                        ('rss','shape,n,type,sampled_peak_kib,seconds,status',peaks)]:
    (out/(name+'.csv')).write_text('\n'.join([head,*lines])+'\n')
for kind,head in [('value','raw'),('state','num_bits,den_bits'),('native','setup_gross,setup_peak,query_gross,query_peak')]:
    lines=[x for x in aux if x.startswith(kind+',')]
    (out/(kind+'.csv')).write_text('\n'.join(['kind,shape,n,type,'+head,*lines])+'\n')
