"""One independent BenchmarkDotNet host per shape and replicate."""
import hashlib, json, os, subprocess, sys
from pathlib import Path

exe, out = map(Path, sys.argv[1:])
out.mkdir(parents=True, exist_ok=True)
opts = '--inProcess --warmupCount 5 --iterationCount 12 --iterationTime 12 --unrollFactor 1 --noOverheadEvaluation --noForcedGCs --outliers DontRemove --exporters json'.split()
env = dict(os.environ, DOTNET_TieredCompilation='0')
stamp = [hashlib.sha256(p.read_bytes()).hexdigest() for p in (exe,exe.with_name('DRNumber.dll'))] + opts
manifest = out/'settings.json'
if manifest.exists() and json.loads(manifest.read_text()) != stamp:
    raise RuntimeError('Use a new output directory for changed binaries or options')
manifest.write_text(json.dumps(stamp))
for rep in range(1,4):
    for shape in 'Small Large Integer Dyadic Shared Repeated Decimal Mixed'.split():
        dest = out/f'{rep}-{shape}'
        if (dest/'complete').exists():
            continue
        dest.mkdir(exist_ok=True)
        print(dest, flush=True)
        with (dest/'log.txt').open('w') as log:
            subprocess.run(['dotnet',exe,'--filter',f'*Operators*Shape*{shape}*',*opts,'--artifacts',dest],
                           env=env,stdout=log,stderr=subprocess.STDOUT,check=True)
        data = json.loads((dest/'results/Operators-report-full-compressed.json').read_text())['Benchmarks']
        if len(set(r['FullName'] for r in data))!=40 or any(not r['Statistics'] or r['Statistics']['N']!=12 for r in data):
            raise RuntimeError(f'Incomplete {dest}')
        (dest/'complete').touch()
