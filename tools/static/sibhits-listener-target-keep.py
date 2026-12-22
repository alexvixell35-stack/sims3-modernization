#!/usr/bin/env python3
"""Second step of tools/static/sibhits-listener-target.astgrep.yml (docs/967 §3): keep the hits whose handler is
registered as a global EventTracker listener in the same file (AddListener(id, H) or AddListener(id, H, null, null)).
  ast-grep scan -r tools/static/sibhits-listener-target.astgrep.yml <dirs> --json=stream > hits.jsonl
  python3 -I tools/static/sibhits-listener-target-keep.py hits.jsonl
Prints file, line, handler and 'reads-actor' when the handler reads the event's actor. Output quotes EA names: keep it
outside the repo."""
import json, re, sys

def keep(path):
    out = []
    for l in open(path):
        d = json.loads(l)
        m = re.search(r'ListenerAction (\w+)\(', d['lines'])
        if not m: continue
        h = m.group(1)
        t = open(d['file'], errors='replace').read()
        if re.search(r'EventTracker\.AddListener\([^,()]*(?:\([^)]*\))?[^,()]*, *(?:this\.)?%s *(?:\)|, *null, *null\))' % h, t):
            out.append((d['file'], d['range']['start']['line'] + 1, h, 'reads-actor' if '.Actor' in d['lines'] else ''))
    return out

if __name__ == '__main__':
    if len(sys.argv) < 2 or sys.argv[1] == '--self-check':
        import tempfile, os
        with tempfile.TemporaryDirectory() as td:
            src = os.path.join(td, 'A.cs')
            open(src, 'w').write('class A { void S() { L = EventTracker.AddListener((EventTypeId)5, OnX, null, null); M = EventTracker.AddListener(EventTypeId.kY, OnY, s); } }')
            js = os.path.join(td, 'h.jsonl')
            with open(js, 'w') as f:
                for h in ('OnX', 'OnY'):
                    f.write(json.dumps({'file': src, 'lines': 'private ListenerAction %s(Event e) { e.Actor; }' % h, 'range': {'start': {'line': 0}}}) + '\n')
            r = keep(js)
            assert [x[2] for x in r] == ['OnX'] and r[0][3] == 'reads-actor', r
        print('sibhits-listener-target-keep self-check ok')
        sys.exit(0)
    for f, n, h, a in keep(sys.argv[1]):
        print(f, n, h, a)
