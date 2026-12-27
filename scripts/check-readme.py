#!/usr/bin/env python3
"""Run the actual C# README blocks against a fresh local package and check stdout."""
import ast
from pathlib import Path
import re
import subprocess
import sys
import tempfile

root = Path(__file__).resolve().parents[1]
feed = Path(sys.argv[1]).resolve()
version = subprocess.check_output(['dotnet', 'msbuild', 'src/DRNumber/DRNumber.csproj',
                                   '-getProperty:PackageVersion'], cwd=root, text=True).strip()
pages = ['README.md', 'docs/choosing-a-number/README.md', 'docs/use-cases/README.md',
         'docs/benchmarks/beta4/README.md', 'docs/beta4-notes.md']
readme = '\n'.join((root / p).read_text() for p in pages)
blocks = re.findall(r'^```csharp\n(.*?)^```$', readme, re.S | re.M)
if len(blocks) < 6:
    raise SystemExit('Missing C# examples')
with tempfile.TemporaryDirectory() as name:
    tmp = Path(name)
    (tmp / 'global.json').write_bytes((root / 'global.json').read_bytes())
    subprocess.run(['dotnet', 'new', 'console', '-f', 'net10.0', '-n', 'Example', '--no-restore'], cwd=tmp, check=True)
    project = tmp / 'Example'
    subprocess.run(['dotnet', 'add', 'package', 'DRNumber.NET', '--version', version,
                    '--source', feed, '--package-directory', tmp / 'packages'], cwd=project, check=True)
    for i, block in enumerate(blocks, 1):
        (project / 'Program.cs').write_text(block)
        output = subprocess.check_output(['dotnet', 'run', '-c', 'Release', '--no-restore'], cwd=project, text=True)
        expected = re.findall(r'// (.+)$', block, re.M)
        if not expected or output.splitlines() != expected:
            raise SystemExit(f'Example {i}: expected {expected}, observed {output!r}')
        print(f'PASS example {i}: {", ".join(expected)}')

    guide = (root / "playground/DRNumber.Playground/wwwroot/app.js").read_text()
    snippets = dict((name, ast.literal_eval(code)) for name, code in
                    re.findall(r"folder: '([A-Za-z]+)',\s*code: ('(?:[^'\\]|\\.)*')", guide))
    expected_snippets = {
        "Engineering": ("mm", "889/15"),
        "Finance": ("invoice", "1/20"),
        "Statistics": ("variance", "2/3054243"),
        "Geometry": ("sign", "1"),
        "ScientificComputing": ("v", f"{2**568}/7"),
        "DataProcessing": ("sum", "2/1009"),
    }
    if set(snippets) != set(expected_snippets):
        raise SystemExit("Missing or unexpected Playground C# example")
    for name, (value, expected) in expected_snippets.items():
        (project / "Program.cs").write_text(f"using DRNumber;\n{snippets[name]}\nConsole.WriteLine({value});\n")
        observed = subprocess.check_output(["dotnet", "run", "-c", "Release", "--no-restore"], cwd=project, text=True).strip()
        if observed != expected:
            raise SystemExit(f"{name}: expected {expected}, observed {observed}")
        print(f"PASS Playground snippet {name}")
