"""Generate one self-contained English file, without altering pilot 01."""
from pathlib import Path
import csv,json
from report import rows,out

def compact(records):
    return [list(records[0]),*[list(r.values()) for r in records]]

history=rows('beta3-replay.csv')
for r in rows('../../docs/benchmarks/beta3/final/offset-statistics-summary.csv'):
    history.append(dict(panel='offset-statistics',scenario=r['scenario'],method=r['method'],phase='Prepared',
        intervals=r['samples'],median_ns=r['median_ns'],mad_ns=r['mad_ns'],p95_interval_ns=r['p95_ns'],
        median_alloc_B=r['median_allocated_bytes'],exact='',within_tol=''))
data=dict(coverage=rows('summary.csv'),model=rows('errors.csv'),accuracy=rows(out/'measured.csv'),history=history)
for key in ('scalar','extended','phases','control'):
    data[key]=rows(out/(key+'.csv'))
records={k:compact(v) for k,v in data.items()}
template=Path('v2/english.html').read_text()
Path('DRNumber-benchmark.en.html').write_text(template.replace('/*DATA*/',json.dumps(records,separators=(',',':')).replace('</','<\\/')))
