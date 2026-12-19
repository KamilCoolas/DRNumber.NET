#!/usr/bin/env python3
"""Isolated timing, capacity and state diagnostics for the beta.3 release candidate."""
import argparse
import csv
import itertools
import os
from pathlib import Path
import resource
import subprocess
import time

parser = argparse.ArgumentParser()
parser.add_argument('assembly', type=Path)
parser.add_argument('output', type=Path)
parser.add_argument('--native-dir', type=Path, required=True)
parser.add_argument('--evidence', type=Path, required=True)
parser.add_argument('--cpu', type=int, default=6)
parser.add_argument('--supplement', action='store_true')
parser.add_argument('--diagnostics-only', action='store_true')
parser.add_argument('--cancellation-only', action='store_true')
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)
env = dict(os.environ, DOTNET_GCHeapHardLimit='10000000', DOTNET_DbgEnableMiniDump='0',
           LD_LIBRARY_PATH=str(args.native_dir.resolve()))
resource.setrlimit(resource.RLIMIT_CORE, (0, 0))


def run(*command):
    start = time.monotonic()
    peak = 0
    child_env = ['taskset', '-c', str(args.cpu), 'dotnet', str(args.assembly.resolve()), *command]
    with subprocess.Popen(child_env, env=env, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True) as child:
        while child.poll() is None:
            try:
                for line in Path(f'/proc/{child.pid}/status').read_text().splitlines():
                    if line.startswith(('VmRSS:', 'VmHWM:')):
                        peak = max(peak, int(line.split()[1]) * 1024)
            except FileNotFoundError:
                pass
            if peak > 512 * 1024 * 1024 or time.monotonic() - start > 45:
                child.terminate()
                try:
                    child.communicate(timeout=2)
                except subprocess.TimeoutExpired:
                    child.kill()
                    child.communicate()
                raise RuntimeError(f'Watchdog stopped {command}: {peak} bytes, {time.monotonic() - start:.1f} s')
            time.sleep(.01)
        stdout, stderr = child.communicate()
        if child.returncode != 0:
            raise RuntimeError(f'{command} exited {child.returncode}: {stderr}')
        return list(csv.reader(stdout.splitlines())), peak


def read(name):
    with name.open() as stream:
        return list(csv.DictReader(stream))


def diagnostics():
    with (args.output / 'state-diagnostics.csv').open('w', newline='') as stream:
        writer = csv.writer(stream)
        writer.writerow('width,count,shape,peak_prefix_n_bits,peak_prefix_d_bits,peak_prefix_state_bits,peak_limb_capacity_bytes,peak_controlled_integer_payload_bytes,final_limb_capacity_bytes,final_controlled_integer_payload_bytes,cleared_limb_capacity_bytes,cleared_controlled_integer_payload_bytes,initial_live_managed_bytes,sampled_peak_live_managed_bytes,peak_reconstructed_cross_product_bits,sampled_peak_rss_bytes'.split(','))
        for width, count, shape in itertools.product((64, 128), (16, 64, 256, 1024), ('shared', 'mixed', 'changing')):
            rows, peak = run('--resource-diagnostics', str(width), str(count), shape)
            writer.writerow([*rows[0], peak]); stream.flush()
    with (args.output / 'isolated-live-heap.csv').open('w', newline='') as stream:
        writer = csv.writer(stream)
        writer.writerow('width,count,shape,mode,initial_live_managed_bytes,sampled_peak_live_managed_bytes,retained_live_managed_bytes,cleared_live_managed_bytes,sampled_peak_rss_bytes'.split(','))
        for width, count, shape, mode in itertools.product((64, 128), (64, 1024), ('shared', 'mixed', 'changing'), ('legacy', 'controlled')):
            rows, peak = run('--resource-heap', str(width), str(count), shape, mode)
            writer.writerow([*rows[0], peak]); stream.flush()


if args.cancellation_only:
    with (args.output / 'cancellation-20.csv').open('w', newline='') as stream:
        writer = csv.writer(stream)
        writer.writerow('repeat,width,status,accepted,elapsed_ns,signal_to_return_ns,allocated_bytes,sampled_peak_rss_bytes'.split(','))
        for width, repeat in itertools.product((64, 128), range(20)):
            rows, peak = run('--resource-cancel', str(width))
            writer.writerow([repeat, *rows[0], peak]); stream.flush()
    raise SystemExit(0)


if args.diagnostics_only:
    diagnostics()
    raise SystemExit(0)


if args.supplement:
    with (args.output / 'offset-statistics.csv').open('w', newline='') as stream:
        writer = csv.writer(stream)
        writer.writerow('scenario,method,interval,iterations,ns_per_task,allocated_bytes_per_task,sampled_peak_rss_bytes'.split(','))
        for scenario, method in itertools.product(('covariance', 'variance'), ('Exact64', 'Exact128', 'Encode64', 'Encode128')):
            rows, peak = run('--isolated-timing', 'offset-statistics', scenario, method)
            for row in rows:
                writer.writerow([scenario, method, *row, peak])
            stream.flush()
    with (args.output / 'resource-percentiles.csv').open('w', newline='') as stream:
        writer = csv.writer(stream)
        writer.writerow('repeat,width,count,shape,mode,status,accepted,prepare_ns,prepare_allocated_bytes,payload_bytes,update_ns,update_allocated_bytes,normalize_ns,encode_serialize_ns,numerator_bits,denominator_bits,post_gc_managed_bytes,peak_working_set_bytes,word,sampled_peak_rss_bytes'.split(','))
        cases = [(1024, shape) for shape in ('shared', 'repeated', 'changing', 'binary', 'mixed', 'integer')] + [(10000, 'shared'), (1000000, 'shared')]
        for width, (count, shape), mode, repeat in itertools.product((64, 128), cases, ('legacy', 'controlled', 'strict'), range(20)):
            rows, peak = run('--resource-control', str(width), str(count), shape, mode)
            writer.writerow([repeat, *rows[0], peak]); stream.flush()
    raise SystemExit(0)


mapping = {'double': 'Double', 'neumaier': 'Neumaier', 'decimal': 'Decimal', 'DR64': 'Dr64', 'DR128': 'Dr128',
           'BigInteger-rational': 'Managed', 'Rationals': 'Rationals', 'ERational': 'Peter', 'GMP': 'Gmp', 'binary128': 'Quad'}
with (args.output / 'isolated-timing.csv').open('w', newline='') as stream:
    writer = csv.writer(stream)
    writer.writerow('panel,scenario,method,phase,exact_result,tolerance_1e_12,interval,iterations,ns_per_task,allocated_bytes_per_task,sampled_peak_rss_bytes'.split(','))
    for panel, source in [('competitive', args.evidence / 'competitive-accuracy.csv'),
                          ('application', args.evidence / 'application-accuracy.csv'),
                          ('application', args.output / 'expanded-accuracy.csv')]:
        for item in read(source):
            if item['status'] != 'finite':
                continue
            method = mapping[item['method']]
            if panel == 'competitive' and method == 'Managed':
                method = 'Rational'
            for phase in ('Prepared', 'Full'):
                rows, peak = run('--isolated-timing', panel, item['task'], method + phase)
                if len(rows) != 20:
                    raise RuntimeError('Expected 20 intervals')
                for row in rows:
                    writer.writerow([panel, item['task'], item['method'], phase, item['exact_result'],
                                     item.get('tolerance_1e_12', item.get('relative_tolerance_1e_12')), *row, peak])
                stream.flush()
    for scenario, method in itertools.product(('ordinary', 'offset', 'degenerate'),
            ('Orient64', 'Orient128', 'Circle64', 'Circle128', 'Segment64', 'Segment128')):
        rows, peak = run('--isolated-timing', 'geometry', scenario, method)
        for row in rows:
            writer.writerow(['geometry', scenario, method, 'Prepared', '', '', *row, peak])
        stream.flush()

diagnostics()
