#!/usr/bin/env python3
"""Check that the independent exact-batch tests reject specific arithmetic faults."""

from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent.parent
MUTANTS = [
    ("lost-sum-term", "ExactBatch.cs", "sum += ticks;", "sum -= ticks;"),
    ("rounded-fallback-product", "ExactBatch.cs",
     "state.AddProduct((DRNumber128)(object)x, (DRNumber128)(object)y);",
     "state.Add((DRNumber128)(object)x * (DRNumber128)(object)y);"),
    ("stale-square-state", "ExactMoments.cs", "        xx.Clear();\n", ""),
    ("skipped-wide-merge", "ExactAccumulator.cs", "        AddFraction(n, d);\n",
     "        AddFraction(n - n, d);\n"),
    ("lost-denominator-factor", "ExactBatch.cs", "                n *= factor;",
     "                n += factor;"),
    ("population-used-for-sample", "ExactMoments.cs", "BigInteger sample = count * (count - 1);",
     "BigInteger sample = count * count;"),
    ("fit-at-intercept", "ExactMoments.cs", "var position = firstX.Scale(count).Subtract(x);",
     "var position = MomentFraction.Zero.Subtract(x);"),
    ("wrong-final-rounding", "DRNumber64.Reductions.cs", "            rounding, out var value))",
     "            Rounding.Binary, out var value))"),
]


def run(command, cwd):
    return subprocess.run(command, cwd=cwd, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)


with tempfile.TemporaryDirectory(prefix="drn-batch-mutants-") as directory:
    sandbox = Path(directory)
    for name in ("global.json", "Directory.Build.props"):
        shutil.copyfile(ROOT / name, sandbox / name)
    for project_dir in ("src/DRNumber", "tests/DRNumber.Tests"):
        shutil.copytree(ROOT / project_dir, sandbox / project_dir, ignore=shutil.ignore_patterns("bin", "obj"))

    project = "tests/DRNumber.Tests/DRNumber.Tests.csproj"
    assembly = "tests/DRNumber.Tests/bin/Release/net10.0/DRNumber.Tests.dll"
    for mutation, filename, original, replacement in MUTANTS:
        source = sandbox / "src/DRNumber" / filename
        text = source.read_text()
        if text.count(original) != 1:
            raise SystemExit(f"Expected a single mutation anchor for {mutation}")
        source.write_text(text.replace(original, replacement, 1))
        build = run(["dotnet", "build", project, "-c", "Release", "-m:1"], sandbox)
        if build.returncode:
            raise SystemExit(build.stdout)
        result = run(["dotnet", assembly, "--exact-batch-only"], sandbox)
        if not result.returncode:
            raise SystemExit(f"SURVIVED {mutation}")
        failure = next((line.strip() for line in result.stdout.splitlines()
                        if "InvalidOperationException: Exact batch:" in line), "")
        if not failure:
            raise SystemExit(result.stdout)
        print(f"KILLED {mutation}: {failure}", flush=True)
        source.write_text(text)
