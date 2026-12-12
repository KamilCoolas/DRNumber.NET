#!/usr/bin/env python3
"""Check published evidence and render the two README tables."""
import argparse
import csv
import hashlib
from collections import defaultdict
from pathlib import Path
from statistics import median
import subprocess
import sys

root = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--write', action='store_true', help='refresh README tables and evidence checksums')
args = parser.parse_args()
data = root / 'docs/benchmarks'
methods = {'double': 'double', 'neumaier': 'double + Neumaier', 'decimal': 'decimal', 'DR64': 'DRNumber64',
           'DR128': 'DRNumber128', 'binary128': 'Native binary128', 'BigInteger-rational': 'Managed BigInteger rational',
           'GMP': 'GMP rational'}
names = dict(zip(('Double', 'Neumaier', 'Decimal', 'Dr64', 'Dr128', 'Quad', 'Rational', 'Gmp'), methods))
tasks = set('rational-add unit-conversion ratio decimal-invoice mixed-ratio shared-sum changing-sum dot covariance variance wide-exponent cancellation'.split())
unsupported = {('wide-exponent', m) for m in ('double', 'neumaier', 'decimal', 'DR64')}


def read(name):
    with (data / name).open() as stream:
        return list(csv.DictReader(stream))


def require(passes, message):
    if not passes:
        raise SystemExit(message)


def table(headers, rows):
    return ['| ' + ' | '.join(map(str, row)) + ' |' for row in [headers, ['---'] * len(headers), *rows]]


accuracy = read('competitive-accuracy.csv')
all_cases = {(task, m) for task in tasks for m in methods}
require(len(accuracy) == len(all_cases) and {(r['task'], r['method']) for r in accuracy} == all_cases,
        'Incomplete or duplicated accuracy cases')
for row in accuracy:
    missing = (row['task'], row['method']) in unsupported
    require(row['status'] == ('unsupported' if missing else 'finite'), 'Unexpected support classification')
    if missing:
        require(row['exact_result'] == row['relative_tolerance_1e_12'] == 'False', 'Unsupported success')

samples = defaultdict(list)
for row in read('competitive-samples.csv'):
    samples[row['task'], row['method'], row['phase']].append(float(row['ns_per_operation']))
times = {}
for phase, suffix in (('complete', 'Full'), ('prepared', 'Prepared')):
    cases = set()
    for row in read(f'competitive-{phase}.csv'):
        key = (row['Scenario'], names[row['method'].removesuffix(suffix)])
        require(key not in cases, 'Duplicate timing')
        cases.add(key)
        series = samples[*key, phase]
        require(len(series) == float(row['samples']) and f'{median(series):.3f}' == row['median_ns'],
                f'Raw iterations disagree with {phase} {key}')
        times[*key, phase] = float(row['median_ns'])
    require(cases == all_cases - unsupported, f'Missing or unsupported {phase} timing')
require(len(samples) == 2 * len(all_cases - unsupported), 'Unexpected samples')
projection = subprocess.check_output([sys.executable, root / 'scripts/summarize-competitive.py', data], text=True)
require(projection == (data / 'competitive-projections.csv').read_text(), 'Projections disagree')

summary = []
for m, label in methods.items():
    rows = [r for r in accuracy if r['method'] == m]
    require(sum(int(r['input_count']) for r in rows) == 436, 'Operand-slot denominator changed')
    summary.append([label, sum(int(r['preserved_inputs']) for r in rows),
                    sum(r['exact_result'] == 'True' for r in rows),
                    sum(r['relative_tolerance_1e_12'] == 'True' for r in rows),
                    sum(r['status'] != 'finite' for r in rows)])
lines = table(['Method', 'Inputs preserved / 436', 'Exact / 12', 'Within tolerance / 12', 'Unsupported'], summary)
selected = ['decimal-invoice', 'shared-sum', 'dot', 'covariance']
lines += ['', 'Median time per numeric source-to-result task (ns).', '']
lines += table(['Task', *methods.values()], [[t, *(f'{times[t, m, "complete"]:,.1f}' for m in methods)] for t in selected])
readme = root / 'README.md'
start, end = '<!-- panel-start -->', '<!-- panel-end -->'
before, rest = readme.read_text().split(start)
_, after = rest.split(end)
expected = before + start + '\n' + '\n'.join(lines) + '\n' + end + after
manifest = data / 'checksums.sha256'
checksums = ''.join(f'{hashlib.sha256(p.read_bytes()).hexdigest()}  {p.name}\n' for p in sorted(data.glob('*.csv')))
if args.write:
    readme.write_text(expected)
    manifest.write_text(checksums)
else:
    require(readme.read_text() == expected, 'README differs from CSV evidence')
    require(manifest.read_text() == checksums, 'Published CSV checksum mismatch')
print('PASS 96 accuracy cases, 184 eligible timings, projections and README tables')
