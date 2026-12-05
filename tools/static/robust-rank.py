#!/usr/bin/env python3
"""robust-rank: join robustness hits (robust-walker, codeql-robust), mark hotness and coverage, rank (docs/990).

  --an DIR     game-copy/analysis (robust/ea.tsv, robust/codeql-*.csv, loophunt/walker-all.tsv.ranges, callgraph)
  --repo DIR   this repo (swap-stack-audit.csv for coverage; usage rank and alarm census for hotness)
  --ours TSV   robust-walker --ours output (its .hooks file maps our methods to the EA method they hook)
  --out TSV    ranked output (EA hits), and <out>.ours.tsv (our hits)
Score = hotness (hotness.py, 0..4; ours: the hooked EA method's) x severity of the worst class, +1 when CodeQL agrees.
"""
import argparse, collections, csv, os, re, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import hotness

ap = argparse.ArgumentParser()
ap.add_argument('--an', required=True); ap.add_argument('--repo', required=True)
ap.add_argument('--ours', action='append', default=[]); ap.add_argument('--out', required=True)
A = ap.parse_args()
J = lambda *p: os.path.join(A.an, *p)

SEV = {'NULLPROP': 3, 'DICTMISS': 3, 'ASNODEREF': 2.5, 'FIRSTEMPTY': 2.5, 'SWALLOW-HALF': 2.5, 'SWALLOW': 1,
       'STALESTATIC': 2, 'GROWONLY': 2, 'GROWONLY-INST': 1, 'SUBNOREMOVE': 2, 'HOOK-NOCATCH': 2.5, 'HOOK-LINQ': 1.5, 'HOOK-ALLOC': 1.5}
CQ = {'DictIndexerNoKeyCheck': 'DICTMISS', 'StaticGameObjectNeverCleared': 'STALESTATIC', 'SubscribeNoUnsubscribe': 'SUBNOREMOVE'}

WEAK = re.compile(r'(Household\.ActiveHousehold|Sim\.ActiveActor|PlumbBob\.SelectedActor|Sim\.SelectedActor) is null')   # set whenever live mode runs

def sev(cls, detail):
    m = re.search(r'\(sev ([\d.]+)\)', detail)
    s = float(m.group(1)) if m else SEV[cls]
    if '[player-only]' in detail or WEAK.search(detail): s *= 0.3   # pie menu only / null only outside live mode
    if '[in try]' in detail: s *= 0.5
    return s

def load(path):
    rows = []
    for l in list(open(path))[1:]:
        c, f, line, m, d = l.rstrip('\n').split('\t')
        rows.append((c, f, int(line), m, d))
    return rows

# method ranges from the loophunt walker (--all): file:line -> method, for the CodeQL rows
ranges = collections.defaultdict(list)
rp = J('loophunt', 'walker-all.tsv.ranges')
if os.path.exists(rp):
    for l in open(rp):
        f, a, b, m = l.rstrip('\n').split('\t'); ranges[f].append((int(a), int(b), m))
def meth_at(f, line):
    best = None
    for a, b, m in ranges.get(f, ()):
        if a <= line <= b and (best is None or b - a < best[1] - best[0]): best = (a, b, m)
    return best[2] if best else None

ea = load(J('robust', 'ea.tsv'))
cq = collections.defaultdict(set)   # (class, file, line) and (class, method) seen by CodeQL
cqn = collections.Counter()
for q, cls in CQ.items():
    p = J('robust', f'codeql-{q}.csv')
    if not os.path.exists(p): continue
    for r in csv.reader(open(p)):
        f, line = r[0].split(':')[0], int(r[0].split(':')[1]); cqn[q] += 1
        cq[cls].add((f, line)); m = meth_at(f, line)
        if m: cq[cls].add(m)

patched = set()   # 'Type[.Nested].Method' as the audit names it (no namespace): matched as a suffix
for r in csv.DictReader(open(os.path.join(A.repo, 'docs/data/swap-stack-audit.csv'))):
    patched.add(r['target'].replace('+', '.') + '.' + r['method'])
def is_patched(m):
    p = m.split('.')
    return any('.'.join(p[-k:]) in patched for k in (2, 3, 4))

hot = hotness.compute(A.an, A.repo, {m for _, _, _, m, _ in ea})

def rank(rows, hotof, out):
    res = []
    for c, f, line, m, d in rows:
        h = hotof(m)
        fs = re.search(r'\(first ([^:]+):(\d+)\)', d)   # field classes: how hot is the method that adds/writes it
        if fs and c in ('STALESTATIC', 'GROWONLY', 'GROWONLY-INST'): h = max(h, hotof(meth_at(fs.group(1), int(fs.group(2))) or ''))
        agree = (f, line) in cq.get(c, ()) or m in cq.get(c, ()) or (c == 'STALESTATIC' and any(k[0] == f for k in cq[c] if isinstance(k, tuple)))
        cov = 'patched' if is_patched(m) else 'new'
        res.append((round(h * sev(c, d) + (1 if agree else 0), 2), h, c, m, cov, 'codeql' if agree else '', f'{f}:{line}', d[:200]))
    res.sort(key=lambda r: (-r[0], r[3]))
    with open(out, 'w') as o:
        o.write('score\thot\tclass\tmethod\tcoverage\tagree\tsite\tdetail\n')
        for r in res: o.write('\t'.join(str(x) for x in r) + '\n')
    return res

res = rank(ea, lambda m: hot.get(m, 0), A.out)
cc = collections.Counter(r[2] for r in res); hc = collections.Counter(r[2] for r in res if r[1] > 0)
print('EA hits', len(res), 'by class', dict(cc)); print('EA hot>0 by class', dict(hc)); print('CodeQL rows', dict(cqn))
print('CodeQL agreement by class', {c: sum(1 for r in res if r[2] == c and r[5]) for c in CQ.values()})

for p in A.ours:
    tgt = {}
    if os.path.exists(p + '.hooks'):
        for l in open(p + '.hooks'):
            m, t, kind = l.rstrip('\n').split('\t')
            tgt[m] = max(tgt.get(m, ''), t, key=lambda x: hot.get(x, 0) if x else -1)
    hot.update(hotness.compute(A.an, A.repo, set(tgt.values())))
    out = A.out + '.' + os.path.basename(p)
    r2 = rank(load(p), lambda m: hot.get(tgt.get(m, ''), 0), out)
    print(os.path.basename(p), 'hits', len(r2), 'by class', dict(collections.Counter(r[2] for r in r2)),
          'hot>0', dict(collections.Counter(r[2] for r in r2 if r[1] > 0)))
