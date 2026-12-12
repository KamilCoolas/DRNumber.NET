#!/usr/bin/env python3
"""Verify relative links and public-repository links in maintained Markdown files."""
from pathlib import Path
import re
from urllib.parse import unquote, urlsplit

root = Path(__file__).resolve().parents[1]
pages = [*root.glob('*.md'), *(root / 'docs').rglob('*.md'), *(root / '.github').rglob('*.md'),
         *(root / 'samples/Applications').rglob('*.md'), root / 'playground/README.md']
count = 0
for page in pages:
    for target in re.findall(r'\]\(([^ )]+)\)', page.read_text()):
        url = urlsplit(target)
        if url.netloc:
            base = '/KamilCoolas/DRNumber.NET/'
            if url.netloc != 'github.com' or not url.path.startswith((base + 'tree/main/', base + 'blob/main/')):
                continue
            path = root / unquote(url.path.split('/main/', 1)[1])
        else:
            path = page.parent / unquote(url.path)
        if not path.exists():
            raise SystemExit(f'{page.relative_to(root)}: missing {target}')
        count += 1
print(f'PASS {count} local and public-tree links across {len(pages)} Markdown files')
