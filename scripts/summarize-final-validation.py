#!/usr/bin/env python3
"""Summarize measured intervals with explicit nearest-rank P95 and dispersion."""
import argparse
from collections import defaultdict
import csv
import math
from pathlib import Path
from statistics import median

parser = argparse.ArgumentParser()
parser.add_argument('directory', type=Path)
args = parser.parse_args()


def summarize(source, destination, keys, time_column, allocated_column):
    groups = defaultdict(list)
    with (args.directory / source).open() as stream:
        for row in csv.DictReader(stream):
            groups[tuple(row[key] for key in keys)].append(row)
    with (args.directory / destination).open('w', newline='') as stream:
        writer = csv.writer(stream)
        writer.writerow([*keys, 'samples', 'median_ns', 'p95_ns', 'mad_ns', 'min_ns', 'max_ns', 'median_allocated_bytes', 'median_tasks_per_second'])
        for key, rows in groups.items():
            values = sorted(float(row[time_column]) for row in rows)
            if len(values) != 20:
                raise SystemExit(f'Expected 20 measurements for {key}; received {len(values)}')
            med = median(values)
            writer.writerow([*key, len(values), f'{med:.3f}', f'{values[math.ceil(.95 * len(values)) - 1]:.3f}',
                             f'{median(abs(x - med) for x in values):.3f}', f'{values[0]:.3f}', f'{values[-1]:.3f}',
                             f'{median(float(row[allocated_column]) for row in rows):.3f}',
                             f'{1e9 * (int(rows[0]["accepted"]) if "accepted" in rows[0] else 1) / med:.3f}'])


summarize('isolated-timing.csv', 'isolated-timing-summary.csv', ['panel', 'scenario', 'method', 'phase', 'exact_result', 'tolerance_1e_12'], 'ns_per_task', 'allocated_bytes_per_task')
summarize('offset-statistics.csv', 'offset-statistics-summary.csv', ['scenario', 'method'], 'ns_per_task', 'allocated_bytes_per_task')
summarize('resource-percentiles.csv', 'resource-percentiles-summary.csv', ['width', 'count', 'shape', 'mode', 'status', 'accepted'], 'update_ns', 'update_allocated_bytes')
