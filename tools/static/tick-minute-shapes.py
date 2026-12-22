# tools/static/tick-minute-shapes.py <decompiled root>: sibling rule of oppreject5d (docs/3500).
# tick-vs-minutes sweep: (1) a line using CurrentTicks with a raw time literal and no Convert; (2) fields/locals stamped from
# CurrentTicks (x = SimClock.CurrentTicks) later compared/subtracted against a raw minutes/hours/days expression without Convert.
import os, re, sys
root = sys.argv[1]
lit = re.compile(r'(?<![\w.])(1440|60|24|720|360|10080|1440\.0|60\.0|24\.0)f?(?![\w.])|k\w*(Minutes|Hours|Days|Mins)\w*', re.I)
hits = []
for dp, _, fs in os.walk(root):
    for f in fs:
        if not f.endswith('.cs'): continue
        p = os.path.join(dp, f)
        try: src = open(p, encoding='utf-8', errors='replace').read()
        except Exception: continue
        if 'CurrentTicks' not in src: continue
        lines = src.split('\n')
        stamped = set()
        for l in lines:
            m = re.search(r'(\w+)(\[[^\]]*\])?\s*=\s*(\(\w+\)\s*)?SimClock\.CurrentTicks\s*;', l)
            if m: stamped.add(m.group(1))
        names = '|'.join(re.escape(s) for s in stamped)
        for i, l in enumerate(lines):
            if 'Convert' in l or 'ElapsedTime' in l: continue
            uses = 'CurrentTicks' in l and re.search(r'[-<>]', l)
            if uses and lit.search(l) and not re.search(r'=\s*(\(\w+\)\s*)?SimClock\.CurrentTicks\s*;', l):
                hits.append((p, i + 1, 'A', l.strip()))
            elif names and re.search(r'\b(' + names + r')\b', l) and re.search(r'[<>]=?|-', l) and lit.search(l) and 'CurrentTicks' in l:
                hits.append((p, i + 1, 'B', l.strip()))
for h in hits: print('%s:%d [%s] %s' % (h[0].replace(root, ''), h[1], h[2], h[3][:220]))
print('hits', len(hits))
