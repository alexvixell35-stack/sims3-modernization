#!/usr/bin/env python3
"""docs/990 §4 sibling filter: keep objid-map-no-remove hits whose map is never shrunk or replaced in its file.
Usage: robust-objid-sibling.py <semgrep.json> <root>"""
import json, os, re, sys
root = sys.argv[2]
for r in json.load(open(sys.argv[1]))['results']:
    src = open(r['path'], encoding='utf-8', errors='replace').read()
    line = src.splitlines()[r['start']['line'] - 1].strip()  # semgrep hides 'lines' without a login
    m = re.match(r'(\w+)\s*(\[|\.Add\()', line)
    if not m:
        continue
    d = re.escape(m.group(1))
    if re.search(r'\b' + d + r'\s*\.(Remove|Clear|RemoveAll)\s*\(|\b' + d + r'\s*=\s*new\b', src):
        continue
    print('%s:%d\t%s' % (os.path.relpath(r['path'], root), r['start']['line'], line))
