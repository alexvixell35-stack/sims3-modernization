# houseboathelmend sibling sweep: an alarm callback that pushes an interaction on a Sim every time it fires, with no test
# for the same interaction already queued or running. Roots: the method arguments of AddAlarm* calls (class = file
# name); a root is listed when its body, or a same-file method it calls (one level), pushes (PushSimInteraction,
# InteractionQueue.Add / AddNext / AddNextIfPossible / PushAsContinuation, .Push*Interaction) and none of them tests the
# queue (HasInteractionOfType, HasInteraction, GetCurrentInteraction, IsRunning, Contains, InteractionQueue.Has...).
# R = repeating alarm (AddAlarmRepeating), 1 = one-shot. Heuristic text sweep: read the rows by hand.
#   python3 -I tools/static/alarm-repush-sweep.py game-copy/decompiled
# 2026-12-10: 61 rows, 17 repeating. Read by hand, none re-pushes forever: BorrowHorseSituation.PushReturnHome (30 min) goes
# through MakeSimGoHome, which adds with AddAfterCheckingForDuplicates; GenieLamp (1 min) and BeekeepingBox (3 s) remove
# their alarm before the push; StrayPets sends only strays not instantiated; the rest push on the alarm's own household Sim
# (pregnancy, buffs, traits, careers) once per state change. Ranked list: the siblings-1210 table.
import os, re, sys
add = re.compile(r'AddAlarm(Repeating|Day)?\w*\((.*)')
ident = re.compile(r'\b([A-Z]\w+)\b(?!\s*\()')
push = re.compile(r'PushSimInteraction|InteractionQueue\.(?:Add|AddNext|AddNextIfPossible|PushAsContinuation)\b|\.Push\w*Interaction\(|\.AddInteraction\(')
test = re.compile(r'HasInteractionOfType|HasInteraction\b|GetCurrentInteraction|CurrentInteraction\b|\.IsRunning|\.Contains\(|InteractionQueue\.Has|HasQueuedInteraction|GetHeadInteraction|TryGetInteraction|Find\w*Interaction')
def body_of(s, name):
    m = re.search(r'\n\t+(?:(?:public|private|protected|internal|static|override|virtual)\s+)+[\w<>\[\],. ]+\s' + re.escape(name) + r'\([^)]*\)\s*\{', s)
    if not m: return None
    d, i = 0, m.end() - 1
    for j in range(i, len(s)):
        d += {'{': 1, '}': -1}.get(s[j], 0)
        if d == 0: return s[i:j]
    return None
for dp, _, fs in os.walk(sys.argv[1]):
    for f in fs:
        if not f.endswith('.cs'): continue
        p = os.path.join(dp, f)
        s = open(p, encoding='utf-8', errors='ignore').read()
        seen = set()
        for ln, line in enumerate(s.split('\n'), 1):
            m = add.search(line)
            if not m: continue
            kind = 'R' if m.group(1) == 'Repeating' else '1'
            for n in ident.findall(m.group(2)):
                if n in seen: continue
                b = body_of(s, n)
                if b is None: continue
                seen.add(n)
                calls = [c for c in set(re.findall(r'\b([A-Z]\w+)\(', b)) if c != n]
                text = b + ''.join(body_of(s, c) or '' for c in calls)
                if push.search(text) and not test.search(text):
                    print(f"{kind}\t{n}\t{os.path.relpath(p, sys.argv[1])}:{ln}")
