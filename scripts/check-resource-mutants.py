#!/usr/bin/env python3
"""Verify that resource-control regression checks kill selected contract faults."""
from pathlib import Path
import shutil
import subprocess
import tempfile

root = Path(__file__).resolve().parents[1]
mutants = [
    ('late-input-bound', 'BoundedParsing.cs',
     'if (length > limits.MaxInputLength) return DRNumberOperationStatus.InputLimitExceeded;',
     'if (length > int.MaxValue) return DRNumberOperationStatus.InputLimitExceeded;'),
    ('missed-exponent-bound', 'BoundedParsing.cs',
     'if (exponent > limits.MaxAbsoluteExponent) return DRNumberOperationStatus.BudgetExceeded;',
     'if (exponent > long.MaxValue) return DRNumberOperationStatus.BudgetExceeded;'),
    ('count-off-by-one', 'ControlledExact.cs', 'extra > limits.MaxCount - count',
     'extra > limits.MaxCount - count + 1'),
    ('non-atomic-pair', 'ControlledExact.cs',
     'var newFirst = Count == 0 ? firstValue : first;',
     'x = a;\n        var newFirst = Count == 0 ? firstValue : first;'),
]
with tempfile.TemporaryDirectory(prefix='drn-resource-mutants-') as name:
    work = Path(name)
    for file in ('global.json', 'Directory.Build.props'):
        shutil.copyfile(root / file, work / file)
    for folder in ('src/DRNumber', 'tests/DRNumber.Tests'):
        shutil.copytree(root / folder, work / folder, ignore=shutil.ignore_patterns('bin', 'obj'))
    for label, file, original, replacement in mutants:
        path = work / 'src/DRNumber' / file
        source = path.read_text()
        if source.count(original) != 1:
            raise SystemExit(f'Expected unique anchor for {label}')
        path.write_text(source.replace(original, replacement, 1))
        subprocess.run(['dotnet', 'build', 'tests/DRNumber.Tests', '-c', 'Release', '-m:1'], cwd=work,
                       check=True, stdout=subprocess.DEVNULL)
        execution = subprocess.run(['dotnet', 'tests/DRNumber.Tests/bin/Release/net10.0/DRNumber.Tests.dll',
                                    '--resource-control-only'], cwd=work, capture_output=True, text=True, timeout=60)
        if execution.returncode == 0 or 'Resource control check failed' not in execution.stderr:
            raise SystemExit(f'SURVIVED {label}: {execution.stdout}\n{execution.stderr}')
        print(f'KILLED {label}', flush=True)
        path.write_text(source)
