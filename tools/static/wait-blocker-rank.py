import sys,re,glob,collections,hashlib,os
S=collections.defaultdict(lambda:[0,0.0,set()])
Rm=re.compile(r'([\d.]+) sim-min')
def it(x):
    m=re.match(r'none \(transition (\w+) target (\S+) for (\S+)',x)
    return ('T:'+m.group(1)+'/'+m.group(3)) if m else x.split(' target ')[0].strip()
seen=set()
for f in glob.glob(sys.argv[1]):
    st=os.stat(f); h=hashlib.md5(open(f,'rb').read(65536)).hexdigest()
    if (st.st_size,h) in seen: continue
    seen.add((st.st_size,h)); run=f.split('/')[0]
    for line in open(f,errors='replace'):
        if 'wait: ' not in line or 'ts3fixes: ' not in line: continue
        k=None
        if 'lanewait: ' in line:
            m=re.search(r'held then by: (.+?) \((.+?)\) lane',line); k='lane'
        elif 'linewait: ' in line:
            m=re.search(r'ahead: \w+ (.+?) (?:household|npc|selected) (.+?)(?:,|;|$)',line); k='line'
        elif 'standwait: ' in line:
            m=re.search(r'near: (.+?) \((.+?)\)(?: [\d.]+ m)?',line); k='stand'
        else: continue
        mm=Rm.search(line)
        if not m or not mm: 
            S[(k,'(no blocker named)')][0]+=1; S[(k,'(no blocker named)')][1]+=float(mm.group(1)) if mm else 0; continue
        key=(k,it(m.group(2))[:60]); s=S[key]; s[0]+=1; s[1]+=float(mm.group(1)); s[2].add(run)
for kind in ('stand','lane','line'):
    rows=[(k,s) for k,s in S.items() if k[0]==kind]
    print('==',kind,round(sum(s[1] for k,s in rows)))
    for k,s in sorted(rows,key=lambda x:-x[1][1])[:int(sys.argv[2])]: print('  ',k[1],s[0],round(s[1]),'runs',len(s[2]))
