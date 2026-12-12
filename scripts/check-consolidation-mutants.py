#!/usr/bin/env python3
"""Check numerical and admission faults in the arithmetic and parsing paths."""

from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent.parent
MUTANTS = [
    ("unsafe-discard", "DRNumber128.cs", "upper > lower - 176", "upper > lower - 1"),
    ("binary-exact-first-on-operand", "DRNumber128.cs",
     "            if (binary)\n            {\n                // A nonzero perturbation",
     "            if (false && binary)\n            {\n                // A nonzero perturbation"),
    ("wrong-modular-base", "ScaledRemainder.cs", "UInt128 power = 2 % modulus;", "UInt128 power = 3 % modulus;"),
    ("wrapped-128-bit-shift", "ScaledRemainder.cs",
     "UInt128 low = shift == 128 ? 0 : residue << shift;", "UInt128 low = residue << shift;"),
    ("wrong-modular-scale", "ScaledRemainder.cs", "scale = Math.Min(k, l);", "scale = Math.Max(k, l);"),
    ("wrong-remainder-sign", "DRNumber128.GenericMath.cs",
     "TryEncodeAccumulated(negative, n0", "TryEncodeAccumulated(!negative, n0"),
    ("wrong-remainder-rounding", "DRNumber128.GenericMath.cs",
     "d1, scale, rounding, out var value)", "d1, scale, Rounding.Binary, out var value)"),
    ("wrong-compact-fraction", "DRNumber128.Api.cs",
     "result = FromFraction(numerator, denominator);", "result = FromFraction(numerator + 1, denominator);"),
]


def run(args, cwd):
    return subprocess.run(args, cwd=cwd, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)


with tempfile.TemporaryDirectory(prefix="drn-consolidation-mutants-") as directory:
    sandbox = Path(directory)
    for name in ("global.json", "Directory.Build.props"):
        shutil.copyfile(ROOT / name, sandbox / name)
    for project_dir in ("src/DRNumber", "tests/DRNumber.Tests"):
        shutil.copytree(ROOT / project_dir, sandbox / project_dir, ignore=shutil.ignore_patterns("bin", "obj"))

    for name, filename, original, replacement in MUTANTS:
        candidate = sandbox / "src/DRNumber" / filename
        source = candidate.read_text()
        if source.count(original) != 1:
            raise SystemExit(f"Expected one anchor for {name}")
        candidate.write_text(source.replace(original, replacement, 1))
        build = run(["dotnet", "build", "tests/DRNumber.Tests", "-c", "Release", "-m:1"], sandbox)
        if build.returncode:
            raise SystemExit(build.stdout)
        result = run(["dotnet", "tests/DRNumber.Tests/bin/Release/net10.0/DRNumber.Tests.dll",
            "--consolidation-only"], sandbox)
        if not result.returncode:
            raise SystemExit(f"SURVIVED {name}")
        failure = next((line.strip() for line in result.stdout.splitlines()
                        if "InvalidOperationException: Consolidation:" in line), "")
        if not failure:
            raise SystemExit(result.stdout)
        print(f"KILLED {name}: {failure}", flush=True)
        candidate.write_text(source)
