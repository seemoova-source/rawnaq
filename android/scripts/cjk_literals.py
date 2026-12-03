#!/usr/bin/env python3
"""List Chinese string literals that are not yet wrapped in L("…") / LF("…").

Usage:  python3 scripts/cjk_literals.py [--count]
Read-only inventory used to drive the Arabic wrapping work; it never edits code.
"""
import re, sys
from pathlib import Path

here = Path(__file__).resolve().parent
root = here.parent                     # android/
sources = sorted(list((root / "app/src").rglob("*.kt")) + list((root / "core/src").rglob("*.kt")))
CJK = re.compile(r'[\u4e00-\u9fff]')
LIT = re.compile(r'"((?:[^"\\]|\\.)*)"')

def strip_comments(text: str) -> str:
    out, i, n = [], 0, len(text)
    while i < n:
        c = text[i]
        if text.startswith("//", i):
            j = text.find("\n", i); i = n if j < 0 else j; continue
        if text.startswith("/*", i):
            j = text.find("*/", i + 2); i = n if j < 0 else j + 2; continue
        if c == '"':
            j = i + 1
            while j < n and text[j] != '"':
                j += 2 if text[j] == "\\" else 1
            out.append(text[i:j + 1]); i = j + 1; continue
        out.append(c); i += 1
    return "".join(out)

total = 0
per_file = []
for path in sources:
    code = strip_comments(path.read_text(encoding="utf-8"))
    hits = []
    for m in LIT.finditer(code):
        body = m.group(1)
        if not CJK.search(body):
            continue
        before = code[max(0, m.start() - 3):m.start()]
        if before.endswith('L(') or before.endswith('LF('):
            continue
        hits.append(body)
    if hits:
        per_file.append((len(hits), path.relative_to(root.parent), hits))
        total += len(hits)

per_file.sort(reverse=True)
if "--count" in sys.argv:
    print(total)
else:
    print(f"{total} unwrapped Chinese literals in {len(per_file)} files\n")
    for n, path, hits in per_file[:15]:
        print(f"{n:5d}  {path}")
