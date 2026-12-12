#!/usr/bin/env python3
"""Verify the independently checked wide rounding regression fixtures."""

from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent.parent
SEARCH = "WideSearch.cs"
DIVISION = "Wide128.cs"
MUTANTS = [
    ("lost-high-limb", SEARCH, "UInt128 high = shift < 128 ? wide >> (128 - shift) : wide << (shift - 128);",
     "UInt128 high = 0;"),
    ("truncated-shift", SEARCH, "UInt128 low = shift < 128 ? wide << shift : 0;",
     "UInt128 low = shift < 128 ? (ulong)(wide << shift) : 0;"),
    ("carry-in-scaled-product", SEARCH, "high * wideWeight + upper", "high * wideWeight"),
    ("borrow-in-distance", SEARCH, "shifted.High - narrow.High - (shifted.Low < narrow.Low ? 1u : 0u)",
     "shifted.High - narrow.High"),
    ("wide-remainder", DIVISION, "remainder = rest;", "remainder = rest >> 1;"),
    ("quotient-correction", DIVISION, "if (last < 0)", "if (last <= 0)"),
    ("candidate-comparison", SEARCH, "leftBits.CompareTo(rightBits)", "rightBits.CompareTo(leftBits)"),
    ("missed-neighbors", SEARCH, "Consider(neighbors.OtherP, neighbors.OtherQ);", ""),
    ("exponent-window", SEARCH, "first = last = minExponent;", "first = last = minExponent + 1;"),
    ("premature-search-end", "FixedWidth.cs", "UInt128 difference = u - v;",
     "if (u > v) return (a, b, 0, 0);\n                UInt128 difference = u - v;"),
    ("equal-error-order", SEARCH, "if (comparison > 0 || (comparison == 0 && bestP == 0))",
     "if (comparison > 0)"),
    ("canonical-exponent", SEARCH, "int lowest = Math.Max(minExponent, scale - (fieldBits - (64 - BitOperations.LeadingZeroCount(p))));",
     "int lowest = Math.Max(minExponent, scale - (fieldBits - (64 - BitOperations.LeadingZeroCount(p))) + 1);"),
    ("width-admission", SEARCH, "FixedWidth.Length(wide) + shift + fieldBits > 256",
     "FixedWidth.Length(wide) + shift + fieldBits > 257"),
]


def run(command, cwd):
    return subprocess.run(command, cwd=cwd, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)


with tempfile.TemporaryDirectory(prefix="drn-wide-mutants-") as directory:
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

        for check in ("--wide-rounding-only", "--division-only", "--smoke"):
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
