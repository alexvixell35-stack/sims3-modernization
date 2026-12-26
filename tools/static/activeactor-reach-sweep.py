# why not TypeScript: a contributor static sweep over the decompiled C# (developer tool, runs with python3 -I on any OS).
# activeactornull sibling sweep, reach filter: the U rows of activeactor-sweep.py (a `Sim.ActiveActor.X` /
# `PlumbBob.SelectedActor.X` dereference with no null test in the method) kept only when the method is reached, through
# direct calls (game-copy/analysis/callgraph/index.json, depth <= 4), from a callback that runs with no active Sim: an
# AlarmManager.AddAlarm* / AddAlarmRepeating / AddAlarmDay callback, a OneShotFunction(Task) or Simulator.AddObject
# callback. UI, interaction Run / Test and mode-state roots are dropped (an actor or the player is there). Heuristic
# (text roots, class = file name): read the rows by hand.
#   python3 -I tools/static/activeactor-reach-sweep.py game-copy/decompiled game-copy/analysis/callgraph/index.json
# 2026-12-10: see docs/746 §5b for the rows read and their verdicts.
import json, os, re, subprocess, sys
from collections import deque
root, cg = sys.argv[1], sys.argv[2]
here = os.path.dirname(os.path.abspath(__file__))
rows = subprocess.run([sys.executable, '-I', os.path.join(here, 'activeactor-sweep.py'), root], capture_output=True, text=True).stdout
skip = re.compile(r'Sims3\.Gameplay\.UI|ModeState|PlayFlow|Tutorial|/Camera\.cs|PieMenu|Hud')
cb = re.compile(r'(?:AddAlarm\w*|OneShotFunction(?:Task)?|AddObject)\((.*)')
ident = re.compile(r'\b([A-Z]\w+)\b(?!\s*\()')
d = json.load(open(cg))
keys = [m['k'] for m in d['methods']]
byname = {}
for i, k in enumerate(keys):
    cls, _, rest = k.partition('::')
    byname.setdefault((cls.split('.')[-1].split('+')[-1], rest.split('(')[0]), []).append(i)
roots = {}
for dp, _, fs in os.walk(root):
    for f in fs:
        if not f.endswith('.cs') or skip.search(os.path.join(dp, f)): continue
        cls = f[:-3]
        for line in open(os.path.join(dp, f), encoding='utf-8', errors='ignore'):
            m = cb.search(line)
            if not m: continue
            for n in ident.findall(m.group(1)):   # every capitalised argument that is a method of the file's class
                for i in byname.get((cls, n), []): roots.setdefault(i, cls + '.' + n)
print(f'# {len(roots)} roots', file=sys.stderr)
reach = {}
q = deque((i, 0, r) for i, r in roots.items())
while q:
    i, dep, r = q.popleft()
    if i in reach: continue
    reach[i] = (r, dep)
    if dep >= 4: continue
    c = d['methods'][i].get('c', [])
    for j in c[0::2]: q.append((j, dep + 1, r))
reached = {}
for i, (r, dep) in reach.items():
    cls, _, rest = keys[i].partition('::')
    reached.setdefault((cls.split('.')[-1].split('+')[-1], rest.split('(')[0]), (r, dep))
for row in rows.splitlines():
    g, loc, meth, what = row.split('\t')
    if g != 'U' or skip.search(loc): continue
    cls = os.path.basename(loc.split(':')[0])[:-3]
    hit = reached.get((cls, meth))
    if hit: print(f"{loc}\t{cls}.{meth}\t{what}\tfrom {hit[0]} (depth {hit[1]})")
