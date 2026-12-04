#!/usr/bin/env python3
"""docs/990 sibling filter: keep semgrep run-subscribes-global-event hits whose file has no `<event> -=` anywhere.
Usage: robust-sub-sibling.py <semgrep.json> <source root>"""
import json, os, re, sys
res = json.load(open(sys.argv[1]))['results']
root = sys.argv[2]
for r in res:
    src = open(r['path'], encoding='utf-8', errors='replace').read()
    line = src.splitlines()[r['start']['line'] - 1].strip()  # semgrep hides 'lines' without a login
    m = re.search(r'\.(\w+)\s*\+=\s*(\w+)\s*;', line)
    # only handler subscriptions: the right side is a method declared in this file (drops `x.Points += 5`)
    if not m or not re.search(r'\bvoid\s+' + re.escape(m.group(2)) + r'\s*\(', src):
        continue
    ev = m.group(1)
    if re.search(r'\b' + re.escape(ev) + r'\s*-=', src):
        continue
    print('%s:%d\t%s\t%s' % (os.path.relpath(r['path'], root), r['start']['line'], ev, line))
