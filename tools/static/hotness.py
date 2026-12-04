"""hotness: how often an EA method runs in play, 0..4 (docs/958 §1, shared by loophunt-rank.py and robust-rank.py).

compute(an, repo, methods) -> {'Namespace.Type.Method': hot}
  an       game-copy/analysis (callgraph/index.json; loophunt/report-frames.tsv when present)
  repo     this repo (docs/data/usage-rank-1115.csv, docs/data/alarm-callback-census.csv)
  methods  the methods to look up in the hitch-report frames (the rest come from the call graph, usage rank and alarms)
Depth in the managed call graph from per-tick roots (root 4 ... depth 4 = 0), usage-rank top 100 types (3), repeating
alarm callbacks (2.5), and managed frames of hitch reports (1 + stall seconds, capped at 4).
"""
import collections, csv, json, os, re


def compute(an, repo, methods):
    J = lambda *p: os.path.join(an, *p)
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
        for r in csv.DictReader(open(os.path.join(repo, 'docs/data/usage-rank-1115.csv'))):
            if int(r['rank']) <= 100:
                for m in ('Test', 'Run', 'Definition.Test'):
                    hot[r['type'] + '.' + m] = max(hot[r['type'] + '.' + m], 3)
    except FileNotFoundError: pass
    # repeating alarm callbacks
    try:
        for r in csv.DictReader(open(os.path.join(repo, 'docs/data/alarm-callback-census.csv'))):
            if r.get('repeat'):
                hot[f"{r['namespace']}.{r['declaring_type']}.{r['callback']}"] = max(hot[f"{r['namespace']}.{r['declaring_type']}.{r['callback']}"], 2.5)
    except FileNotFoundError: pass

    # stall-watch / hitch-report frames ('Type.Method<TAB>seconds', from the s*-report.md tables): measured in play
    rf = J('loophunt', 'report-frames.tsv')
    rep = {}
    if os.path.exists(rf):
        for l in open(rf):
            k, v = l.rstrip('\n').split('\t'); rep[k] = float(v)
    for m in list(methods):
        s = rep.get('.'.join(m.split('.')[-2:]))
        if s: hot[m] = max(hot.get(m, 0), min(4, 1 + s))

    return hot
