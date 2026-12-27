"""Rebuild the same typed panel with a literal inclusion filter for longer retests."""
import csv,shutil,sys
from pathlib import Path
src=Path(__file__).parent
dest=Path(sys.argv[1])
dest.mkdir(exist_ok=True)
shutil.copy(src/'Phase2.csproj',dest)
keys=set()
for k in ['controls','basic']:
    for r in csv.DictReader((src/'data'/k/'pairs.csv').open()):
        if max(float(r[v]) for v in ['r1','r2','r3'])<1/1.1:
            keys.add('/'.join(r[x] for x in ('shape','type','op')))
keys.update(['Integer/DR64Best/Add','Shared/DR128Best/Add'])
(src/'data'/'selection.txt').write_text('\n'.join(sorted(keys))+'\n')
code=(src/'Engine.csx').read_text()
test='        if ((family+"/"+type+"/"+op) is not ('+' or '.join('"'+k+'"' for k in sorted(keys))+')) return;\n'
(dest/'Engine.csx').write_text(code.replace('        int count=1;',test+'        int count=1;'))
