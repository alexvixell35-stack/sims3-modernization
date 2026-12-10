# hudselectkeep sibling sweep: EventTracker.ProcessEvent drops a listener for the session the first time its handler throws.
# Lists every EventTracker.AddListener(EventTypeId.<id>, <handler>) for the given ids (default: selection, death, age and
# household-change events), with the handler's file and whether its body has a try. Read the rows without one by hand.
#   python3 -I tools/static/listener-drop-sweep.py game-copy/decompiled [kEventSimSelected kSimDied ...]
# 2026-12-10: kEventSimSelected 11 (9 hooked by hudselectkeep; UniqueObjectSpawner reads no Sim, TelemetryStats has no
# player effect); the death / age / household rows are leads in the hudselectkeep notes (SelectListenKeep.cs).
import os, re, sys
ids = sys.argv[2:] or ['kEventSimSelected', 'kSimDied', 'kSelectableSimDied', 'kHouseholdSelected', 'kSimAgeTransition',
                       'kSimDescriptionDisposed', 'kSimInstantiated', 'kHouseholdMerged', 'kHouseholdSplit']
add = re.compile(r'AddListener\(EventTypeId\.(' + '|'.join(ids) + r')\s*,\s*([\w.]+)')
for dp, _, fs in os.walk(sys.argv[1]):
    for f in fs:
        if not f.endswith('.cs'): continue
        p = os.path.join(dp, f)
        s = open(p, encoding='utf-8', errors='ignore').read()
        for m in add.finditer(s):
            h = m.group(2).split('.')[-1]
            b = re.search(r'\b' + re.escape(h) + r'\(Event \w+\)\s*\{', s)
            body = ''
            if b:
                d, i = 0, b.end() - 1
                for j in range(i, len(s)):
                    d += {'{': 1, '}': -1}.get(s[j], 0)
                    if d == 0: body = s[i:j]; break
            tried = 'try' if re.search(r'\btry\b', body) else ('?' if not b else '-')
            print(f"{m.group(1)}\t{tried}\t{h}\t{os.path.relpath(p, sys.argv[1])}:{s[:m.start()].count(chr(10)) + 1}")
