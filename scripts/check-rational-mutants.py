#!/usr/bin/env python3
"""Verify that the tests kill incorrect rational and mixed-arithmetic edits."""

from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent.parent
NARROW = "DRNumber64.cs"
WIDE = "DRNumber128.cs"
MUTANTS = [
    ("lost-carry", NARROW, "numerator = a + b;", "numerator = (a + b) & Limit;"),
    ("alignment", WIDE, "<< Math.Max(0, -shift);", "<< Math.Max(0, shift);"),
    ("signed-subtraction", NARROW, "numerator = a - b;", "numerator = a + b;"),
    ("cross-cancellation", "FixedWidth.cs", "a = d = 1;", "a = 1;"),
    ("scale-normalization", WIDE, "int scale = Math.Min(ex, ey);", "int scale = Math.Max(ex, ey);"),
    ("premature-truncation", WIDE, "ulong a = (ulong)((x.Bits >> RationalBits) & Limit) <<",
     "ulong a = (uint)((x.Bits >> RationalBits) & Limit) <<"),
    ("unchecked-shift", WIDE, "const int maxShift = 4;", "const int maxShift = 63;"),
    ("unreduced-exact-admission", NARROW, "FixedWidth.Cancel(ref numerator, ref denominator);",
     "/* Skip reduction. */"),
    ("canonical-exponent", NARROW, "Math.Max(-32,power-roomN);", "Math.Max(-31,power-roomN);"),
    ("rational-tie-order", "WideSearch.cs",
     "if (comparison>0 || (comparison==0 && bestP==0)) return;", "if (comparison>0) return;"),
    ("wrong-policy", WIDE, "=> Add(x,y,rounding == Rounding.Binary);",
     "=> Add(x,y,rounding == Rounding.BestFraction);"),
    ("shared-binary-policy", NARROW, "if (!roundBinary)", "if (roundBinary)"),
    ("wide-binary-continuation", WIDE, "if (exact || !roundBinary || scale != 0)",
     "if (exact || roundBinary || scale != 0)"),
    ("mixed-inverted-scale", WIDE, "scale = binaryScale - rationalScale;",
     "scale = rationalScale - binaryScale;"),
]


def run(command, cwd):
    return subprocess.run(command, cwd=cwd, text=True, stdout=subprocess.PIPE,
                          stderr=subprocess.STDOUT)


with tempfile.TemporaryDirectory(prefix="drn-rational-mutants-") as directory:
    sandbox = Path(directory)
    for filename in ("global.json", "Directory.Build.props"):
        shutil.copyfile(ROOT / filename, sandbox / filename)
    for project_dir in ("src/DRNumber", "tests/DRNumber.Tests"):
        shutil.copytree(ROOT / project_dir, sandbox / project_dir,
                        ignore=shutil.ignore_patterns("bin", "obj"))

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

        for check in ("--rational-only", "--division-only", "--smoke"):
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
