#!/usr/bin/env python3
"""Run the actual C# README blocks against a fresh local package and check stdout."""
from pathlib import Path
import re
import subprocess
import sys
import tempfile

root = Path(__file__).resolve().parents[1]
feed = Path(sys.argv[1]).resolve()
readme = (root / 'README.md').read_text()
blocks = re.findall(r'^```csharp\n(.*?)^```$', readme, re.S | re.M)
if not blocks:
    raise SystemExit('Missing C# examples')
with tempfile.TemporaryDirectory() as name:
    tmp = Path(name)
    (tmp / 'global.json').write_bytes((root / 'global.json').read_bytes())
    subprocess.run(['dotnet', 'new', 'console', '-f', 'net10.0', '-n', 'Example', '--no-restore'], cwd=tmp, check=True)
    project = tmp / 'Example'
    subprocess.run(['dotnet', 'add', 'package', 'DRNumber.NET', '--version', '0.9.0-beta.1',
                    '--source', feed, '--package-directory', tmp / 'packages'], cwd=project, check=True)
    for i, block in enumerate(blocks, 1):
        (project / 'Program.cs').write_text(block)
        output = subprocess.check_output(['dotnet', 'run', '-c', 'Release', '--no-restore'], cwd=project, text=True)
        expected = re.findall(r'// (.+)$', block, re.M)
        if not expected or output.splitlines() != expected:
            raise SystemExit(f'Example {i}: expected {expected}, observed {output!r}')
        print(f'PASS example {i}: {", ".join(expected)}')
