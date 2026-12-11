#!/usr/bin/env python3
# docs/964: situation states that can get stuck for good. Runs rule 1 of situ-stuck.astgrep.yml (ChildSituation states that
# push situation interactions and set no alarm) over a decompiled tree, then classifies the failure callback of every push in
# each hit: nullfail (null; ok= names the success callback), emptyfail (a handler with an empty body), fail:<name> (a real
# handler), instance (a pre-built instance, not classified). A state with a nullfail push whose success callback is named, or
# an emptyfail push, is a "no way out" candidate (the state moves on only on success); read only those.
#   python3 -I tools/static/situ-stuck-scan.py <decompiled dir> [--all]     (--all: every hit, not only the candidates)
#   python3 -I tools/static/situ-stuck-scan.py --self-check
import json
import os
import re
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
PUSH = re.compile(r'(ForceSituationSpecificInteraction|CreateSituationSpecificInteraction|AddSituationSpecificInteraction)\(')
# index of (success, failure) callback per call shape (argument count at least that + 1)
SHAPE = {'ForceSituationSpecificInteraction': (4, 5), 'CreateSituationSpecificInteraction': (5, 6),
         'AddSituationSpecificInteraction': (4, 5)}


def block(src, start):
    i = src.index('{', start)
    d = 0
    for j in range(i, len(src)):
        if src[j] == '{':
            d += 1
        elif src[j] == '}':
            d -= 1
            if d == 0:
                return src[i:j + 1]
    return src[i:]


def args(s, i):
    d, cur, out = 0, '', []
    for ch in s[i:]:
        if ch == '(':
            d += 1
            if d == 1:
                continue
        if ch == ')':
            d -= 1
            if d == 0:
                out.append(cur.strip())
                return out
        if ch == ',' and d == 1:
            out.append(cur.strip())
            cur = ''
            continue
        cur += ch
    return out


def classify(body):
    res = []
    for cm in PUSH.finditer(body):
        a = args(body, cm.end() - 1)
        ok_i, fail_i = SHAPE[cm.group(1)]
        if len(a) <= fail_i:
            res.append('instance')
            continue
        ok, fail = a[ok_i], a[fail_i]
        if fail == 'null':
            res.append('nullfail(ok=%s)' % ok)
            continue
        mm = re.search(r'void ' + re.escape(fail.split('.')[-1]) + r'\s*\([^)]*\)\s*\{', body)
        if mm:
            res.append('emptyfail:' + fail if re.fullmatch(r'\{\s*\}', block(body, mm.start())) else 'fail:' + fail)
        else:
            res.append('fail?:' + fail)
    return sorted(set(res))


def hits_of(root):
    rule = os.path.join(HERE, 'situ-stuck.astgrep.yml')
    p = subprocess.run(['ast-grep', 'scan', '-r', rule, '--json=stream', root],
                       capture_output=True, text=True)
    hits = []
    for line in p.stdout.splitlines():
        r = json.loads(line)
        if r.get('ruleId') != 'situ-callback-only-state':
            continue
        m = re.search(r'class (\w+)', r['text'])
        if m:
            hits.append((r['file'], r['range']['start']['line'] + 1, m.group(1)))
    return hits


def scan(root, show_all):
    out = []
    for path, line, cls in hits_of(root):
        src = open(path, encoding='utf-8', errors='ignore').read()
        m = re.search(r'class ' + cls + r'\b[^{]*ChildSituation<', src)
        if not m:
            continue
        tags = ' '.join(classify(block(src, m.start())))
        if show_all or re.search(r'nullfail\(ok=(?!null)|emptyfail', tags):
            out.append((os.path.basename(path), line, cls, tags))
    return sorted(out)


FIXTURE = """class S : RootSituation {
  class A : ChildSituation<S> { public override void Init(S p) { ForceSituationSpecificInteraction(x, p.W, D.Singleton, null, Done, null); } void Done(Sim s, float f) { p.SetState(null); } }
  class B : ChildSituation<S> { public override void Init(S p) { ForceSituationSpecificInteraction(x, p.W, D.Singleton, null, Done, Fail); } void Done(Sim s, float f) { } void Fail(Sim s, float f) { } }
  class C : ChildSituation<S> { public override void Init(S p) { ForceSituationSpecificInteraction(x, p.W, D.Singleton, null, Done, Fail); } void Done(Sim s, float f) { } void Fail(Sim s, float f) { Exit(); } }
  class E : ChildSituation<S> { AlarmHandle h; public override void Init(S p) { h = AlarmManager.AddAlarm(1f, TimeUnit.Hours, Go, "x", AlarmType.AlwaysPersisted, p); ForceSituationSpecificInteraction(x, p.W, D.Singleton, null, Done, null); } }
  class F : ChildSituation<S> { public override void Init(S p) { ForceSituationSpecificInteraction(x, p.W, D.Singleton, null, null, null); } }
}
"""


def self_check():
    t = tempfile.mkdtemp()
    with open(os.path.join(t, 'S.cs'), 'w') as f:
        f.write(FIXTURE)
    got = [c for _, _, c, _ in scan(t, False)]
    every = [c for _, _, c, _ in scan(t, True)]
    ok = got == ['A', 'B'] and sorted(every) == ['A', 'B', 'C', 'F']
    print('situ-stuck-scan self-check: ' + ('ok' if ok else 'FAIL candidates %s, all %s' % (got, every)))
    sys.exit(0 if ok else 1)


if __name__ == '__main__':
    if '--self-check' in sys.argv:
        self_check()
    rows = scan(sys.argv[1], '--all' in sys.argv)
    for f, line, c, tags in rows:
        print('%s:%d %s %s' % (f, line, c, tags))
    print('situ-stuck-scan: %d state(s)' % len(rows), file=sys.stderr)
