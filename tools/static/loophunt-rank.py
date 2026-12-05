#!/usr/bin/env python3
"""loophunt-rank: join loop-shape hits from four tools, mark hotness and coverage, rank (docs/958).

Inputs (all outside the repo; they quote EA names and lines):
  --an DIR        game-copy/analysis (callgraph/index.json, hotlogic/hotlist2.tsv, loophunt/*, roslyn/out4/*.build.log)
  --repo DIR      this repo (docs/data/swap-stack-audit.csv, docs/data/usage-rank-1115.csv, alarm-callback-census.csv)
  --sibling TSV   docs/905 sibling-hits.tsv (methods already looked at)
  --out TSV       ranked output
Tools joined: hot-logic-walker (--all, LINEAROP/WAITNOCAP/DEEPNEST + old classes), CodeQL (tools/static/codeql-loophunt,
csv), ast-grep (tools/static/loophunt.astgrep.yml, json stream), Roslyn NetAnalyzers/Roslynator (CA1851) build logs.
Hotness 0..4 from hitch-report frames (report-frames.tsv) and per-tick roots in the managed call graph (depth from SimUpdate, autonomy, broadcaster, interaction
queue, alarms, Definition.Test), usage-rank and repeating alarms. Severity per shape. Score = hot * sev, +1 per extra tool.
"""
import argparse, bisect, collections, csv, json, os, re, sys

ap = argparse.ArgumentParser()
ap.add_argument('--an', required=True); ap.add_argument('--repo', required=True)
ap.add_argument('--sibling', default=''); ap.add_argument('--out', required=True)
ap.add_argument('--decode', default='', help='CodeQL db: decode its s3m/loophunt *.bqrs into <an>/loophunt/codeql-<query>.csv first')
ap.add_argument('--reports', default='', help='runs folder: rebuild <an>/loophunt/report-frames.tsv from its *report*.md tables')
A = ap.parse_args()
J = lambda *p: os.path.join(A.an, *p)

if A.decode:   # CodeQL drops results outside the source root (the decompile is symlinked in), so read the bqrs directly
    import subprocess, glob as _g
    for b in _g.glob(os.path.join(A.decode, 'results', 's3m', 'loophunt', '*.bqrs')):
        q = os.path.basename(b)[:-5]
        txt = subprocess.run(['codeql', 'bqrs', 'decode', '--format=csv', '--entities=url', b], capture_output=True, text=True, check=True).stdout
        name = {'LinearOpInLoop': 'Linear search or removal on a list inside a loop', 'InvariantScanInLoop': 'Population scan with loop-invariant inputs inside a loop',
                'SleepLoopNoExit': 'Sleep/yield loop with no exit, counter or clock', 'ModifyWhileIterating': 'Collection changed while a foreach walks it'}[q]
        with open(J('loophunt', f'codeql-{q}.csv'), 'w', newline='') as o:
            w = csv.writer(o)
            for r in list(csv.reader(txt.splitlines()))[1:]:
                m = re.match(r'file://.*?/decompiled/(.*):(\d+):(\d+):(\d+):(\d+)', r[0])
                if m: w.writerow([name, '', '', r[-1], '/' + m.group(1), m.group(2), m.group(3), m.group(4), m.group(5)])

if A.reports:   # managed frames of the hitch reports' stall-watch / caller tables, weighted by the row's seconds
    c = collections.Counter()
    import glob as _g
    for f in _g.glob(os.path.join(A.reports, '*report*.md')):
        for l in open(f, errors='ignore'):
            if not l.startswith('|'): continue
            cells = [x.strip() for x in l.strip().strip('|').split('|')]
            if len(cells) < 3: continue
            try: sec = float(cells[-1])
            except ValueError: sec = 0.0
            for cell in cells:
                for fr in re.split(r' < |; ', cell):
                    m = re.search(r'(?:script )?((?:[A-Za-z0-9_]+\.)*[A-Z][A-Za-z0-9_]*\.[A-Za-z_.][A-Za-z0-9_]*)$', fr.strip())
                    if not m or '/' in fr or m.group(1).startswith(('System.', 'Mono.', 'ScriptCore.', 'Sims3.SimIFace')): continue
                    c['.'.join(m.group(1).split('.')[-2:])] += max(sec, 0.01)
    with open(J('loophunt', 'report-frames.tsv'), 'w') as o:
        for k, v in c.most_common(): o.write(f'{k}\t{v:.2f}\n')

# ---- method ranges (from the walker's --all run) for mapping file:line -> method
ranges = collections.defaultdict(list)
for l in open(J('loophunt', 'walker-all.tsv.ranges')):
    f, a, b, m = l.rstrip('\n').split('\t'); ranges[f].append((int(a), int(b), m))
for f in ranges: ranges[f].sort()
def meth_at(f, line):
    best = None
    for a, b, m in ranges.get(f, ()):
        if a <= line <= b and (best is None or b - a < best[1] - best[0]): best = (a, b, m)
    return best[2] if best else None
def rel(p):
    p = p.replace('\\', '/')
    for k in ('/decompiled/', '/roslyn/src/'):
        if k in p: return p.split(k, 1)[1]
    return p.lstrip('/')

SEV = {'INFLOOP': 3, 'WAITNOCAP': 3, 'sleep-loop-no-exit': 3, 'lh-true-loop-sleeps-no-exit': 3,
       'MODENUM': 3, 'modify-while-iterating': 3, 'lh-remove-from-walked': 3, 'FWDREMOVE': 2.5,
       'LINEAROP-SAME': 2.5, 'linear-op-in-loop-SAME': 2.5, 'LINEAROP': 1.5, 'linear-op-in-loop-OTHER': 2,
       'REPEATCALL': 2.5, 'invariant-scan-in-loop': 2.5, 'NESTEDSCAN': 2.5, 'DEEPNEST': 2, 'lh-nested-same-collection': 2,
       'lh-copy-in-loop': 1.5, 'CA1851': 1.5, 'FIRSTEXIT': 2.5}
hits = collections.defaultdict(list)   # method -> [(shape, tool, file:line, detail)]
def add(m, shape, tool, f, line, detail):
    if m and shape in SEV: hits[m].append((shape, tool, f'{f}:{line}', detail[:160]))

for l in list(open(J('loophunt', 'walker-all.tsv')))[1:]:
    c, f, line, m, d = l.rstrip('\n').split('\t')
    if c == 'LINEAROP' and d.startswith('SAME '): c = 'LINEAROP-SAME'
    add(m, c, 'walker', f, line, d)
import glob
for cf in sorted(glob.glob(J('loophunt', 'codeql*.csv'))):
    for r in csv.reader(open(cf)):
        name, msg, f, line = r[0], r[3], rel(r[4]), int(r[5])
        shape = {'Linear search or removal on a list inside a loop': 'linear-op-in-loop-' + msg.split()[0],
                 'Population scan with loop-invariant inputs inside a loop': 'invariant-scan-in-loop',
                 'Sleep/yield loop with no exit, counter or clock': 'sleep-loop-no-exit',
                 'Collection changed while a foreach walks it': 'modify-while-iterating'}.get(name)
        add(meth_at(f, line), shape, 'codeql', f, line, msg)
if os.path.exists(J('loophunt', 'astgrep.jsonl')):
    for l in open(J('loophunt', 'astgrep.jsonl')):
        d = json.loads(l); f = d['file']; line = d['range']['start']['line'] + 1
        add(meth_at(f, line), d['ruleId'], 'astgrep', f, line, d['message'])
rx = re.compile(r'^(.*?)\((\d+),\d+\): warning (CA1851):')
seen = set()
for fn in ('Sims3GameplaySystems', 'Sims3GameplayObjects'):
    p = J('roslyn', 'out4', fn + '.build.log')
    if not os.path.exists(p): continue
    for l in open(p):
        m = rx.match(l)
        if not m or l in seen: continue
        seen.add(l); f = rel(m.group(1)); line = int(m.group(2))
        add(meth_at(f, line), m.group(3), 'roslyn', f, line, 'multiple enumeration of an IEnumerable')

# ---- hotness from the call graph
idx = json.load(open(J('callgraph', 'index.json'))); M = idx['methods']
def frame(k):
    t, m = k.split('::', 1); m = m.split('(')[0]
    if m == '.ctor': m = t.split('.')[-1].split('+')[-1]
    if m.startswith(('get_', 'set_', 'add_', 'remove_')): m = m.split('_', 1)[1]
    return t.replace('+', '.') + '.' + m
ROOT = re.compile(r'(Sims3\.Gameplay\.Actors\.SimUpdate::|Sims3\.Gameplay\.Actors\.Sim::(SimUpdate|Simulate|OnUpdate|UpdateRouting)|'
                  r'ReactionBroadcaster::(Simulate|PulseSims)|Sims3\.Gameplay\.Autonomy\.Autonomy::|AutonomyManager::|'
                  r'InteractionQueue::(Run|ProcessQueue|Update|Simulate)|AlarmManager::(Simulate|Update|Process)|'
                  r'\+Definition::Test\(|Motives::(Update|UpdateMotives)|BuffManager::(Update|Simulate)|LotManager::(Simulate|Update)|'
                  r'Situation::Update|ScoringFunction::|InteractionObjectPair::Test|Lot::(Simulate|Update))')
depth = {}
fr = [frame(x['k']) for x in M]
q = collections.deque()
for i, x in enumerate(M):
    if ROOT.search(x['k']): depth[i] = 0; q.append(i)
while q:
    i = q.popleft()
    if depth[i] >= 4: continue
    c = M[i]['c']
    for j in range(0, len(c), 2):
        t = c[j]
        if t not in depth: depth[t] = depth[i] + 1; q.append(t)
hot = collections.defaultdict(float)
for i, d in depth.items(): hot[fr[i]] = max(hot[fr[i]], 4 - d)   # root 4, depth 1 -> 3, ... depth 4 -> 0
# usage rank: per-sim-hour types (Definition.Test / Run / Lot)
try:
    for r in csv.DictReader(open(os.path.join(A.repo, 'docs/data/usage-rank-1115.csv'))):
        if int(r['rank']) <= 100:
            for m in ('Test', 'Run', 'Definition.Test'):
                hot[r['type'] + '.' + m] = max(hot[r['type'] + '.' + m], 3)
except FileNotFoundError: pass
# repeating alarm callbacks
try:
    for r in csv.DictReader(open(os.path.join(A.repo, 'docs/data/alarm-callback-census.csv'))):
        if r.get('repeat'):
            hot[f"{r['namespace']}.{r['declaring_type']}.{r['callback']}"] = max(hot[f"{r['namespace']}.{r['declaring_type']}.{r['callback']}"], 2.5)
except FileNotFoundError: pass

# stall-watch / hitch-report frames ('Type.Method<TAB>seconds', from the s*-report.md tables): measured in play
rf = J('loophunt', 'report-frames.tsv')
rep = {}
if os.path.exists(rf):
    for l in open(rf):
        k, v = l.rstrip('\n').split('\t'); rep[k] = float(v)
for m in list(hits):
    s = rep.get('.'.join(m.split('.')[-2:]))
    if s: hot[m] = max(hot.get(m, 0), min(4, 1 + s))
# ---- hotness (shared with robust-rank.py)
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hotness
hot = hotness.compute(A.an, A.repo, hits)

# ---- coverage: already scanned (docs/604 hot list), patched by ts3fixes, docs/905 hits
scanned604 = set()
for l in open(J('hotlogic', 'hotlist2.tsv')):
    p = l.rstrip('\n').split('\t')
    if len(p) >= 2:
        m = p[1]; m = m.split('_', 1)[1] if m.startswith(('get_', 'set_', 'add_', 'remove_')) else m
        scanned604.add(p[0] + '.' + m)
patched = set()   # '.<Type[.Nested]>.<method>' suffixes
for r in csv.DictReader(open(os.path.join(A.repo, 'docs/data/swap-stack-audit.csv'))):
    patched.add('.' + r['target'].replace('+', '.') + '.' + r['method'])
sib = set()
if A.sibling and os.path.exists(A.sibling):
    for r in csv.DictReader(open(A.sibling), delimiter='\t'): sib.add(r['method'].replace('+', '.'))
def short2(m): p = m.split('.'); return '.'.join(p[-2:])

rows = []
for m, hs in hits.items():
    h = hot.get(m, 0)
    sev = max(SEV[s] for s, *_ in hs)
    tools = {t for _, t, *_ in hs}
    score = h * sev + (len(tools) - 1)
    cov = []
    if m in scanned604: cov.append('604')
    if any(('.' + m).endswith(p) for p in patched if p.rsplit('.', 1)[1] == m.rsplit('.', 1)[1]): cov.append('patched')
    if short2(m) in {short2(x) for x in sib}: cov.append('905')
    best = max(hs, key=lambda x: SEV[x[0]])
    rows.append((score, h, sev, m, ','.join(sorted(tools)), ','.join(sorted({s for s, *_ in hs})), ','.join(cov) or 'new', best[2], best[3]))
rows.sort(key=lambda r: (-r[0], r[3]))
with open(A.out, 'w') as o:
    o.write('score\thot\tsev\tmethod\ttools\tshapes\tcoverage\tsite\tdetail\n')
    for r in rows: o.write('\t'.join(str(x) for x in r) + '\n')
tc = collections.Counter(t for hs in hits.values() for _, t, *_ in hs)
sc = collections.Counter(s for hs in hits.values() for s, *_ in hs)
print('methods with hits', len(rows), 'hot>0', sum(1 for r in rows if r[1] > 0), 'new&hot', sum(1 for r in rows if r[1] > 0 and r[6] == 'new'))
print('by tool', dict(tc)); print('by shape', dict(sc))
