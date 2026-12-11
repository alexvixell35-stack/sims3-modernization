#!/usr/bin/env python3
# clipanim ranking (docs/882 §2): which interactions lose the most to routing, from ts3native-full.log files (deduped by size + head hash).
# usage: python3 -I tools/static/clipanim-rank.py <log>...   prints TSV: interaction, household routefail lines, of them goal < 3 m away on
# the level, top result kinds, top blocker kinds, NPC + household failed route jobs, runs. Keep the output outside git (Sim names stay out, EA names do not).
import sys,re,collections,os,hashlib,math
RF=re.compile(r'^ts3fixes: routefail: (.+?) (?:0x[0-9A-F]+ )?\w+ active, (.+?), (\w+) (?:a?sync) (\w+) blocker (\w+).*?goal ([-\d.]+),([-\d.]+),([-\d.]+), at ([-\d.]+),([-\d.]+),([-\d.]+)')
RJ=re.compile(r'^routefail job: route \w+, (.+?), job seq \d+ \d+ ms result (\d+),')
hh=collections.Counter(); near=collections.Counter(); kinds=collections.defaultdict(collections.Counter)
blk=collections.defaultdict(collections.Counter); job=collections.Counter(); runs=collections.defaultdict(set); seen=set()
def name(s):
    it=s.split(' target ')[0]
    m=re.match(r'none \(transition \w+ target \S+ for (\S+)',s)
    return m.group(1) if m else it
for f in sys.argv[1:]:
    try:
        st=os.stat(f); h=(st.st_size,hashlib.md5(open(f,'rb').read(65536)).hexdigest())
    except OSError: continue
    if h in seen: continue
    seen.add(h); d=os.path.dirname(f)
    for l in open(f,errors='replace'):
        if l.startswith('ts3fixes: routefail: '):
            m=RF.match(l)
            if not m: continue
            it=name(m.group(2)); hh[it]+=1; runs[it].add(d)
            kinds[it][m.group(4).replace('FailedBecause','')]+=1; blk[it][m.group(5)]+=1
            g=[float(x) for x in m.group(6,7,8)]; a=[float(x) for x in m.group(9,10,11)]
            if any(g) and abs(g[1]-a[1])<1.0 and math.hypot(g[0]-a[0],g[2]-a[2])<3.0: near[it]+=1
        elif l.startswith('routefail job: '):
            m=RJ.match(l)
            if m: it=name(m.group(1)); job[it]+=1; runs[it].add(d)
print('logs',len(seen))
for it in sorted(set(hh)|set(job),key=lambda k:-(hh[k]+job[k])):
    print('\t'.join(map(str,[it,hh[it],near[it],','.join('%s %d'%x for x in kinds[it].most_common(3)),','.join('%s %d'%x for x in blk[it].most_common(2)),job[it],len(runs[it])])))
