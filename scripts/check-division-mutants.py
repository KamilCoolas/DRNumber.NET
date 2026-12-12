#!/usr/bin/env python3
"""Check that each deliberately incorrect edit triggers a numerical assertion."""

from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent.parent
ROUND = "BinaryQuotient.cs"
narrow = "        UInt128 dividend = numerator;"
mutants = [
    ("quotient-direction", ROUND, "if (error > complement ||", "if (error < complement ||"),
    ("lost-remainder", ROUND, "ulong error = (ulong)remainder;", "ulong error = 0;"),
    ("midpoint-parity", ROUND, "(significand & 1) != 0", "(significand & 1) == 0"),
    ("wrong-exponent", ROUND, "int shift = scale - exponent + 51;", "int shift = scale - exponent + 52;"),
    ("double-rounding", ROUND, narrow, """        if (top < -1022)
        {
            int steps = -1022 - top;
            ulong normal = Round64(numerator, denominator, scale + steps, -1022, out distance);
            ulong significandAtTop = normal >= 2 * hidden ? 2 * hidden : (normal & (hidden - 1)) | hidden;
            ulong result = significandAtTop >> steps;
            ulong half = 1UL << (steps - 1);
            ulong tail = significandAtTop & ((half << 1) - 1);
            return result + (tail > half || (tail == half && (result & 1) != 0) ? 1UL : 0UL);
        }

""" + narrow),
    ("invalid-exact-bounds", "DRNumber64.cs", "Math.Min(31,power+roomD)", "Math.Min(31,power+roomD+1)"),
    ("subnormal-packing", ROUND, "return significand < hidden ? significand", "return significand < hidden ? significand << 1"),
    ("overflow-detection", ROUND, "if (top > 1023)", "if (top > 1024)"),
    ("lost-rational-candidates", "WideSearch.cs", "int first = top, last = top + 1;", "int first = top, last = top;"),
    ("canonical-tie-order", "WideSearch.cs",
     "if (comparison>0 || (comparison==0 && bestP==0)) return;", "if (comparison>0) return;"),
]

with tempfile.TemporaryDirectory(prefix="drn-division-mutants-") as name:
    sandbox = Path(name)
    for filename in ("Directory.Build.props", "global.json"):
        shutil.copyfile(ROOT / filename, sandbox / filename)
    for directory in ("src/DRNumber", "tests/DRNumber.Tests"):
        shutil.copytree(ROOT / directory, sandbox / directory,
                        ignore=shutil.ignore_patterns("bin", "obj"))
    project = "tests/DRNumber.Tests/DRNumber.Tests.csproj"
    assembly = "tests/DRNumber.Tests/bin/Release/net10.0/DRNumber.Tests.dll"
    for mutation, filename, original, replacement in mutants:
        source = sandbox / "src/DRNumber" / filename
        text = source.read_text()
        if original not in text:
            raise SystemExit(f"Mutation anchor missing for {mutation}")
        source.write_text(text.replace(original, replacement, 1))
        build = subprocess.run(["dotnet", "build", project, "-c", "Release", "-m:1"], cwd=sandbox,
                               text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        if build.returncode:
            raise SystemExit(build.stdout)
        commands = [["--division-only"], ["--smoke"]]
        commands.append(["--certified-ties"])
        for command in commands:
            run = subprocess.run(["dotnet", assembly, *command], cwd=sandbox,
                                 text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
            if run.returncode:
                failure = next((line.strip() for line in run.stdout.splitlines()
                                if "InvalidOperationException:" in line), "")
                if not failure:
                    raise SystemExit(run.stdout)
                print(f"KILLED {mutation}: {failure}", flush=True)
                break
        else:
            raise SystemExit(f"SURVIVED {mutation}")
        source.write_text(text)
