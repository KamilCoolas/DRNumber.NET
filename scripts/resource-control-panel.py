#!/usr/bin/env python3
"""Run each structural-budget measurement in a single isolated child process."""
import argparse
import csv
import itertools
import os
import subprocess
from pathlib import Path

parser = argparse.ArgumentParser()
parser.add_argument('assembly', type=Path)
parser.add_argument('output', type=Path)
parser.add_argument('--repetitions', type=int, default=3)
parser.add_argument('--full', action='store_true')
args = parser.parse_args()
shapes = ['shared', 'repeated', 'changing', 'binary', 'mixed', 'integer']
counts = [16, 64, 256, 1024, 10000, 100000, 1000000] if args.full else [16, 64, 256, 1024]
columns = 'width,count,shape,mode,status,accepted,prepare_ns,prepare_allocated_bytes,payload_bytes,update_ns,update_allocated_bytes,normalize_ns,encode_serialize_ns,numerator_bits,denominator_bits,post_gc_managed_bytes,peak_working_set_bytes,word'.split(',')
with args.output.open('w', newline='') as stream:
    writer = csv.writer(stream)
    writer.writerow(['repetition', *columns])
    for width, count, shape, mode in itertools.product((64, 128), counts, shapes, ('legacy', 'controlled', 'strict', 'cancel')):
        if count > 1024 and shape == 'changing' or count > 10000 and shape != 'shared':
            continue
        for repetition in range(args.repetitions):
            command = ['dotnet', str(args.assembly), '--resource-control', str(width), str(count), shape, mode]
            env = dict(os.environ, DOTNET_GCHeapHardLimit='10000000') # hex 256 MiB managed heap
            try:
                child = subprocess.run(command, env=env, capture_output=True, text=True, timeout=45)
                if child.returncode != 0:
                    print(f'{command[2:]} exited {child.returncode}: {child.stderr}', flush=True)
                    writer.writerow([repetition, width, count, shape, mode, 'PROCESS_FAILED', *([''] * 13)])
                else:
                    writer.writerow([repetition, *next(csv.reader(child.stdout.splitlines()))])
            except subprocess.TimeoutExpired:
                writer.writerow([repetition, width, count, shape, mode, 'TIMEOUT', *([''] * 13)])
            stream.flush()
