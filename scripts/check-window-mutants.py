#!/usr/bin/env python3
"""Verify the independently checked wide rounding regression fixtures."""

from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent.parent
MUTANTS = [
    ("reject-wide64", "DRNumber64.cs", "rounded = EncodeReduced(n,d,sign,!Baseline);", "rounded = default;"),
    ("reject-wide128", "DRNumber128.cs", "rounded = EncodeReduced(n,d,sign,!Baseline);", "rounded = default;"),
    ("reverse-order", "CertifiedWindow.cs", "cmp > 0 ||", "cmp < 0 ||"),
    ("second-neighbor", "CertifiedWindow.cs", "Consider(r, s, BigInteger.Abs(right));", ""),
    ("canonical-scale", "CertifiedWindow.cs", "int first = Math.Max(min,", "int first = 1 + Math.Max(min,"),
    ("one-grid", "CertifiedWindow.cs", "j <= top + 1", "j <= top"),
    ("residual", "CertifiedWindow.cs", "a * q - b * p", "a * q - b * p + a"),
    ("odd-gcd", "ExactAccumulator.cs", "b >>= (int)UInt128.TrailingZeroCount(b);", "b = 1;"),
]


def run(command, cwd):
    return subprocess.run(command, cwd=cwd, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)


with tempfile.TemporaryDirectory(prefix="drn-window-mutants-") as directory:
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
        if original not in text:
            raise SystemExit(f"Mutation anchor missing for {mutation}")
        source.write_text(text.replace(original, replacement, 1))
        build = run(["dotnet", "build", project, "-c", "Release", "-m:1"], sandbox)
        if build.returncode:
            raise SystemExit(build.stdout)

        for check in ("--window-only", "--certified-ties", "--smoke"):
            result = run(["dotnet", assembly, check], sandbox)
            if result.returncode:
                failure = next((line.strip() for line in result.stdout.splitlines()
                                if "InvalidOperationException:" in line), "")
                if not failure:
                    raise SystemExit(result.stdout)
                print(f"KILLED {mutation}: {failure}", flush=True)
                break
        else:
            raise SystemExit(f"SURVIVED {mutation}")
        source.write_text(text)
