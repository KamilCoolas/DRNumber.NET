#!/usr/bin/env python3
"""Run independent bounded parsing and cooperative cancellation probes."""
import argparse
import csv
import itertools
import os
from pathlib import Path
import subprocess

parser = argparse.ArgumentParser()
parser.add_argument('assembly', type=Path)
parser.add_argument('output_directory', type=Path)
args = parser.parse_args()
args.output_directory.mkdir(parents=True, exist_ok=True)
env = dict(os.environ, DOTNET_GCHeapHardLimit='10000000')


def run(*command):
    output = subprocess.check_output(['dotnet', str(args.assembly), *command], env=env, text=True, timeout=45)
    return next(csv.reader(output.splitlines()))


with (args.output_directory / 'resource-parsing.csv').open('w', newline='') as stream:
    writer = csv.writer(stream)
    writer.writerow('repeat,width,scenario,mode,status,input_bytes,iterations,ns_per_parse,bytes_per_parse,word'.split(','))
    for width, scenario, mode, repeat in itertools.product((64, 128),
            ('short', 'decimal', 'long', 'oversized', 'exponent'), ('legacy', 'bounded', 'strict', 'cancel'), range(5)):
        if mode == 'legacy' and scenario in ('oversized', 'exponent'):
            continue
        writer.writerow([repeat, *run('--resource-parse', str(width), scenario, mode)])
        stream.flush()

with (args.output_directory / 'resource-cancellation.csv').open('w', newline='') as stream:
    writer = csv.writer(stream)
    writer.writerow('repeat,width,status,accepted,elapsed_ns,signal_to_return_ns,allocated_bytes'.split(','))
    for width, repeat in itertools.product((64, 128), range(15)):
        writer.writerow([repeat, *run('--resource-cancel', str(width))])
        stream.flush()
