#!/usr/bin/env python3
"""Verify the independently checked conversion and text regression fixtures."""

from pathlib import Path
import shutil
import subprocess
import tempfile

ROOT = Path(__file__).resolve().parent.parent
MUTANTS = [
    ("decimal-scale", "Conversion.cs", "d = PowerOfTen((flags >> 16) & 255);",
     "d = PowerOfTen(Math.Max(0, ((flags >> 16) & 255) - 1));"),
    ("decimal-power-factor", "Conversion.cs", "values[i] = values[i - 1] * 10;",
     "values[i] = values[i - 1] * 8;"),
    ("lost-coefficient", "Conversion.cs", " | ((UInt128)(uint)parts[2] << 64);", ";"),
    ("signed-minimum", "DRNumber128.Api.cs", "unchecked(UInt128.Zero - (UInt128)value)",
     "(value == Int128.MinValue ? UInt128.Zero : unchecked(UInt128.Zero - (UInt128)value))"),
    ("fraction-reduction", "DRNumber64.cs", "FixedWidth.Cancel(ref numerator,ref denominator);", ""),
    ("double-exponent", "DRNumber64.cs", "((source >> 52) & 2047)", "((source >> 51) & 2047)"),
    ("premature-floating-point", "DRNumber128.Api.cs",
     "Conversion.DecimalFraction(value, out var numerator, out var denominator, out bool negative);",
     "if (value == 0.1m) return FromDouble((double)value);\n"
     "            Conversion.DecimalFraction(value, out var numerator, out var denominator, out bool negative);"),
    ("double-midpoint", "DRNumber64.cs", "bits += bits & 1;", "bits++;"),
    ("double-rounding-via-single", "DRNumber64.cs", "ulong source = BitConverter.DoubleToUInt64Bits(x);",
     "ulong source = BitConverter.DoubleToUInt64Bits(x is >= 0.0625 and <= 1 ? (float)x : x);"),
    ("truncated-long-coefficient", "TextCodec.cs", "BigInteger.Parse(significant,",
     "BigInteger.Parse(significant[..Math.Min(19, significant.Length)],"),
    ("format-midpoint", "TextCodec.cs", "remainder > complement || (remainder == complement && (rounded & 1) != 0)",
     "remainder >= complement"),
    ("buffer-length", "TextCodec.cs", "if (length > destination.Length)", "if (length >= destination.Length)"),
    ("json-raw-word", "JsonConverters.cs", "WriteRaw(writer, value.Bits, DRNumber64.ByteSize);",
     "WriteRaw(writer, value.Bits ^ 1UL, DRNumber64.ByteSize);"),
    ("json-invalid-utf8", "JsonConverters.cs", "length = reader.CopyString(buffer);",
     "try { length = reader.CopyString(buffer); }\n"
     "                catch (InvalidOperationException) { buffer[0] = '1'; length = 1; }"),
]


def run(command, cwd):
    return subprocess.run(command, cwd=cwd, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)


with tempfile.TemporaryDirectory(prefix="drn-text-mutants-") as directory:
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

        for check in ("--conversion-text-only",):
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
