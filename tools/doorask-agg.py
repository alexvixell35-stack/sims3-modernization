# Door-ask breakdown over ts3native-full.log files (docs/729): per world, the last counter line of each log.
#   python3 tools/doorask-agg.py <file with one log path per line> [since yyyymmdd, matched against a phase-yyyymmdd dir name]
# Reads: "door memo x mode 3:", "door memo x misses:", "route plans:", "route task serve:", "route async: mode", "caps ... dmxHold",
# the per-job "door asks N live N ..." text of routefail / gohere lines, "doorgen: memo skips", and (builds with docs/729)
# "door hold rooms:" / "door asks by asker:". The world name comes from autotest.txt next to the log.
import re,sys,os,collections
files=[l.strip() for l in open(sys.argv[1]) if l.strip()]
since=sys.argv[2] if len(sys.argv)>2 else ''
D=collections.defaultdict
W=D(lambda:collections.Counter())
pat={
 'm3':re.compile(r'door memo x mode 3: armed (\d+), managed input bumps (\d+), asks before arming (\d+), hits (\d+) miss (\d+) inval (\d+) shadow (\d+) mismatch (\d+), household / unknown asks not answered from it (\d+), rows gone stale during the checked ask (\d+)'),
 'ms':re.compile(r'door memo x misses: no row (\d+), other generation (\d+), older than DoorMemoXMs (\d+); live answers not unlocked \(not stored\) (\d+); asks on lots with a privacy / mod door handler \(live, not kept\) (\d+); unlocked answers doorgen did not vouch for.*?\) (\d+)'),
 'rp':re.compile(r'route plans: off \d+ \(fails \d+\) on (\d+) \(fails (\d+)\) hostCalls (\d+)'),
 'ts':re.compile(r'route task serve: mode \d+, task runs with a call posted (\d+), served (\d+) \(queue (\d+) ms'),
 'ra':re.compile(r'route async: mode \d+ started (\d+) refused \d+ collected \d+ dropped \d+ job (\d+) ms'),
 'hold':re.compile(r'dmxHold (\d+)/(\d+) (\d+)'),
 'dh':re.compile(r'door hold rooms: mode (\d+) hh (\d+); held now: whole lots \d+, rooms \d+; room lists set (\d+) \(rooms (\d+)\), whole-lot holds set (\d+); asks into a held room \(live\) (\d+), asks on a lot with held rooms that passed to the memo (\d+), read during a change \(live\) (\d+); household memo answers (\d+)'),
 'da':re.compile(r'door asks by asker: unknown scope (\d+) \(live (\d+)\), household / selected (\d+) \(live (\d+)\), unseen (\d+) \(live (\d+)\), seen NPC (\d+) \(live (\d+)\)'),
}
names={'m3':['armed','bumps','unarmed','hits','miss','inval','shadow','mismatch','exempt','stale'],
 'ms':['cold','gen','age','notUnl','held','unnoted'],'rp':['plans','fails','host'],'ts':['posted','served','qms'],'ra':['jobs','jobms'],'hold':['holdHw','holdCap','holdFull'],
 'dh':['dhMode','dhHh','roomLists','listRooms','wholeHolds','heldRoom','passed','race','hhHits'],
 'da':['askUnk','liveUnk','askHh','liveHh','askUnseen','liveUnseen','askNpc','liveNpc']}
jd=re.compile(r'door asks (\d+) live (\d+) locked (\d+) discouraged (\d+) native (\d+).*?, (unseen|seen npc|seen|scope unknown)\s*$')
J=D(lambda:collections.Counter())
skip=collections.Counter()
for f in files:
    m=re.search(r'phase-(\d{8})',f)
    if since and (not m or m.group(1)<since): continue
    d=os.path.dirname(f); world='?'
    try:
        a=open(d+'/autotest.txt',errors='replace').read(3000); w=re.search(r'world ([^,]+?)\.world',a); world=w.group(1) if w else '?'
    except: pass
    last={}; dfm=dfg=dff=0; holdmax=0
    try: fh=open(f,errors='replace')
    except: continue
    for l in fh:
        if 'door' in l:
            if 'door memo x m' in l or 'door hold rooms' in l or 'door asks by asker' in l:
                for k in ('m3','ms','dh','da'):
                    q=pat[k].search(l)
                    if q: last[k]=q
            elif 'door fast mismatch' in l: dfm+=1
            elif 'door fast guess' in l: dfg+=1
            elif 'FAIL door' in l: dff+=1
            elif 'doorgen: memo skips' in l:
                q=re.search(r'memo skips (\w+) .*\((.*)\)',l)
                if q: skip[(q.group(2),q.group(1))]+=1
            elif 'routefail job' in l or 'gohere plan' in l:
                q=jd.search(l)
                if q:
                    c=J[('gohere ' if 'gohere' in l else 'routefail ')+q.group(6)]; c['n']+=1; c['asks']+=int(q.group(1)); c['live']+=int(q.group(2)); c['locked']+=int(q.group(3)); c['disc']+=int(q.group(4)); c['native']+=int(q.group(5))
        if 'route ' in l:
            for k in ('rp','ts','ra'):
                q=pat[k].search(l)
                if q: last[k]=q
        elif 'dmxHold' in l:
            q=pat['hold'].search(l)
            if q: last['hold']=q; holdmax=max(holdmax,int(q.group(1)))
    c=W[world]; c['files']+=1; c['dfMismatch']+=dfm; c['dfGuess']+=dfg; c['FAILdoor']+=dff
    for k,q in last.items():
        for n,v in zip(names[k],q.groups()):
            if k=='hold':
                if n=='holdHw': c['holdMaxAny']=max(c['holdMaxAny'],holdmax)
                if n=='holdFull' and int(v)>0: c['filesHoldFull']+=1
            else: c[n]+=int(v)
tot=collections.Counter()
for w,c in W.items():
    for k,v in c.items():
        if k=='holdMaxAny': tot[k]=max(tot[k],v)
        else: tot[k]+=v
W['ALL']=tot
cols=['files','jobs','jobms','plans','host','qms','hits','miss','cold','gen','age','shadow','exempt','held','notUnl','unnoted','unarmed','mismatch','stale','bumps','holdMaxAny','filesHoldFull','dfMismatch','dfGuess','FAILdoor','roomLists','heldRoom','passed','race','hhHits','askUnk','liveUnk','askHh','liveHh','askUnseen','liveUnseen','askNpc','liveNpc']
print('\t'.join(['world']+cols))
for w,c in sorted(W.items(),key=lambda x:-x[1]['host']): print('\t'.join([w]+[str(c[k]) for k in cols]))
print('\nper-job door lines by scope: n asks live locked discouraged nativeLocked')
for k,c in sorted(J.items()): print(k,c['n'],c['asks'],c['live'],c['locked'],c['disc'],c['native'])
print('\nmemo skips (first per type per log):')
for k,v in skip.most_common(40): print(v,k)
