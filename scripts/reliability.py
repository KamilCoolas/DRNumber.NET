#!/usr/bin/env python3
"""Run reproducible fuzz and stress cases in bounded .NET worker processes."""

import argparse
import os
from pathlib import Path
import subprocess

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("test_dll", type=Path)
parser.add_argument("--full", action="store_true")
args = parser.parse_args()
seeds = (20261212, 7919, 62501, 2147483629) if args.full else (20261212,)
count = 2048 if args.full else 256
env = dict(os.environ, DOTNET_GCHeapHardLimit="10000000")  # 256 MiB, hexadecimal
print(f"Worker budget: 120 s, 256 MiB managed heap, seeds={seeds}, pairs={count}/width/seed/mode", flush=True)

def worker(*commands):
    try:
        subprocess.run(["dotnet", str(args.test_dll.resolve()), *commands], env=env, timeout=120, check=True)
    except (subprocess.TimeoutExpired, subprocess.CalledProcessError) as error:
        raise SystemExit(f"FAILED worker {commands}: {error}") from error

for mode in ((), ("--baseline",)):
    for seed in seeds:
        worker("--fuzz", str(seed), str(count), *mode)
    for scenario in ("text", "growth", "quotient"):
        worker("--resource-stress", scenario, *mode)
