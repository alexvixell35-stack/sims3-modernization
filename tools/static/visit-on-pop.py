#!/usr/bin/env python3
# docs/712 (frontroomonce) sibling scan: graph walks that check a visited table before Push/Enqueue but write it only
# after Pop/Dequeue (Lot.ValidateRoomForFrontDoor), so a node reachable from two queued nodes is handled twice.
# Heuristic per while-loop body: `x = s.Pop()` / `Dequeue()`, later `t[x] =` or `t.Add(x)`, and a `!t.ContainsKey(` /
# `!t.Contains(` guarding a Push/Enqueue, with no write of the table at the push. semgrep's C# parser misses the EA file.
#   python3 -I tools/static/visit-on-pop.py game-copy/decompiled mods
import os, re, sys

POP = re.compile(r'(\w+)\s*=\s*(\w+)\.(Pop|Dequeue)\(\)')
def scan(path):
    try: src = open(path, encoding='utf-8', errors='replace').read()
    except OSError: return
    for m in re.finditer(r'\bwhile\s*\(', src):
        o = src.find('{', m.end())
        if o < 0: continue
        depth, k = 0, o
        while k < len(src):  # the loop's own braces only
            depth += {'{': 1, '}': -1}.get(src[k], 0)
            if depth == 0: break
            k += 1
        body = src[o:k]
        p = POP.search(body)
        if not p: continue
        node, stack = p.group(1), p.group(2)
        after = body[p.end():]
        w = re.search(r'(\w+)\[' + re.escape(node) + r'\]\s*=|(\w+)\.Add\(' + re.escape(node) + r'\)', after)
        if not w: continue
        table = w.group(1) or w.group(2)
        g = re.search(r'!\s*' + re.escape(table) + r'\.(ContainsKey|Contains)\((\w+)\)', after)
        if not g: continue
        push = re.search(re.escape(stack) + r'\.(Push|Enqueue)\(' + re.escape(g.group(2)) + r'\)', after[g.end():g.end() + 600])
        if not push: continue
        seg = after[g.end():g.end() + push.end() + 120]  # the table written at the push (just before or after it): marked on push
        if re.search(re.escape(table) + r'(\[' + re.escape(g.group(2)) + r'\]\s*=|\.Add\(' + re.escape(g.group(2)) + r')', seg): continue
        line = src.count('\n', 0, m.start()) + 1
        print(f'{path}:{line}: visited table {table} written after {stack}.{p.group(3)}, checked before the push')

for root in sys.argv[1:]:
    for d, _, fs in os.walk(root):
        for f in fs:
            if f.endswith('.cs'): scan(os.path.join(d, f))
