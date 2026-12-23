#!/usr/bin/env python3
"""Sibling rules of docs/973 over decompiled gameplay code (local game-copy/decompiled, never committed) or our mods.

  python3 tools/static/ep-career-siblings.py <dir> [<dir> ...]
  python3 tools/static/ep-career-siblings.py --self-check

Rules (regex over C# text, one row per hit: rule, file, detail):
  claim-not-released  an interaction writes `Target.<field> = Actor;` (a claim on its target) and no Cleanup / DoReset /
                      OnReset body in the file mentions the field: a Run that is cut short keeps the claim
                      (ShowStage.mPerformingSim shape; a target-side DoReset alone still counts as "mentioned", so
                      read the hits AND the target's reset path).
  autonomy-unpaired   a file whose IncrementAutonomyDisabled and DecrementAutonomyDisabled counts differ
                      (NPCShowManager.CreateNPCShow shape; pairs split over two files show up on both).
  handle-not-removed  a field that takes an AddAlarm* / AddListener* handle and is never passed to RemoveAlarm /
                      RemoveListener in the file.
Hits are leads, not findings: each needs the code read.
"""
import os, re, sys

SAFE = ('Cleanup', 'DoReset', 'OnReset', 'CleanupAfterExitReason')


def bodies(s, names):
    out = []
    for m in re.finditer(r'(?:void|bool)\s+(?:%s)\s*\([^)]*\)\s*\{' % '|'.join(names), s):
        i, d = m.end(), 1
        while i < len(s) and d:
            d += s[i] == '{'
            d -= s[i] == '}'
            i += 1
        out.append(s[m.end():i])
    return '\n'.join(out)


def scan(name, s):
    rows = []
    safe = None
    for f in sorted(set(re.findall(r'\bTarget\.(m\w+)\s*=\s*Actor\s*;', s))):
        if safe is None:
            safe = bodies(s, SAFE)
        if not re.search(r'\b' + f + r'\b', safe):
            cleared = re.search(r'\b' + f + r'\s*=\s*null', s) is not None
            rows.append(('claim-not-released', name, f + (' (cleared only outside Cleanup)' if cleared else ' (never cleared)')))
    inc, dec = len(re.findall(r'\bIncrementAutonomyDisabled\s*\(', s)), len(re.findall(r'\bDecrementAutonomyDisabled\s*\(', s))
    if inc != dec:
        rows.append(('autonomy-unpaired', name, '%d increment / %d decrement' % (inc, dec)))
    for m in re.finditer(r'(\b[\w\.]+)\s*=\s*(?:[\w\.]+\.)?(AddAlarm\w*|AddListener\w*)\s*\(', s):
        base = m.group(1).split('.')[-1]
        rem = 'RemoveAlarm' if m.group(2).startswith('AddAlarm') else 'RemoveListener'
        if not re.search(rem + r'\s*\(\s*(?:ref\s+)?[\w\.]*\b' + re.escape(base) + r'\b', s):
            rows.append(('handle-not-removed', name, '%s <- %s, line %d' % (m.group(1), m.group(2), s.count('\n', 0, m.start()) + 1)))
    return rows


def self_check():
    leak = 'class A { bool Run() { Target.mUser = Actor; Target.mUser = null; return true; } void Cleanup() { } }'
    ok = 'class A { bool Run() { Target.mUser = Actor; return true; } void Cleanup() { Target.mUser = null; } }'
    assert [r[0] for r in scan('x', leak)] == ['claim-not-released'], scan('x', leak)
    assert scan('x', ok) == []
    assert scan('x', 'a.IncrementAutonomyDisabled(); b.DecrementAutonomyDisabled();') == []
    assert scan('x', 'a.IncrementAutonomyDisabled();')[0][0] == 'autonomy-unpaired'
    assert scan('x', 'mH = AlarmManager.Global.AddAlarm(1f); AlarmManager.Global.RemoveAlarm(mH);') == []
    assert scan('x', 'mH = AlarmManager.Global.AddAlarm(1f);')[0][0] == 'handle-not-removed'
    assert scan('x', 'mL = EventTracker.AddListener(a, b); EventTracker.RemoveListener(mL);') == []
    print('ep-career-siblings self-check: ok')


def main():
    if '--self-check' in sys.argv:
        return self_check()
    roots = [a for a in sys.argv[1:] if not a.startswith('--')]
    if not roots:
        sys.exit(__doc__)
    n = 0
    for root in roots:
        for dp, _, fs in os.walk(root):
            for fn in sorted(fs):
                if not fn.endswith('.cs'):
                    continue
                p = os.path.join(dp, fn)
                for r in scan(os.path.relpath(p, root), open(p, errors='replace').read()):
                    n += 1
                    print('\t'.join(r))
    print('%d hit(s)' % n, file=sys.stderr)


if __name__ == '__main__':
    main()
