#!/usr/bin/env python3
"""Verify relative links and public-repository links in maintained Markdown files."""
from pathlib import Path
import re
from urllib.parse import unquote, urlsplit

root = Path(__file__).resolve().parents[1]
pages = [*root.glob('*.md'), *(root / 'docs').rglob('*.md'), *(root / '.github').rglob('*.md'),
         *(root / 'samples/Applications').rglob('*.md'), root / 'playground/README.md']
suite = root / 'benchmarks/CompetitiveSuite'
pages += [suite / page for page in ('README.md', 'PUBLIC.md', 'v3/README.md', 'v3/RELEASE.md',
                                    'beta4-review/README.md')]
count = 0
for page in pages:
    for target in re.findall(r'\]\(([^ )]+)\)', page.read_text()):
        url = urlsplit(target)
        if url.netloc:
            base = '/KamilCoolas/DRNumber.NET/'
            if url.netloc != 'github.com' or not url.path.startswith(base):
                continue
            match = re.fullmatch(r'(?:tree|blob)/(?:main|v0\.9\.0-beta\.4)/(.+)', url.path[len(base):])
            if not match:
                continue
            path = root / unquote(match[1])
        else:
            path = page.parent / unquote(url.path)
        if not path.exists():
            raise SystemExit(f'{page.relative_to(root)}: missing {target}')
        count += 1
print(f'PASS {count} local and public-tree links across {len(pages)} Markdown files')
