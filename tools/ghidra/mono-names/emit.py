# why not TypeScript: one pipeline with align.py and feat.py, which need Python (numpy, capstone)
"""Write the names CSV, the conflicts CSV and a summary. Usage (cwd = game-copy): emit.py <repo root of the lane worktree>"""
import sys,pickle,csv,collections,random,re; sys.path.insert(0,'ghidra-names-c')
W=sys.argv.pop(1)
import align as A
res,ex,_=pickle.load(open('ghidra-names-c/align.pkl','rb'))
names={r['a']:r['name'] for r in res}; _,_,M,EF,SF=A.run(names); src=A.src; pos={a:j for j,a in enumerate(ex)}
kn={int(r['address'],16):r['name'] for r in csv.DictReader(open(W+'/tools/ghidra/symbols/ts3w-1.67.symbols.csv',encoding='utf8'))}
rows=[];conf=[];drift=collections.defaultdict(list);tot=collections.Counter()
for r in res:
    a,i,j=r['a'],r['i'],pos[r['a']]; m=M[j].copy(); s=float(m[i]); m[i]=-99; mg=s-float(m.max())
    f=EF[a][0]; sh=[k for k in f if k in SF[i]]; st=sum(k[0] in'SA' for k in sh); ca=sum(k[0]=='C' for k in sh); ic=sum(k[0]=='I' for k in sh)
    # line drift of asserts that occur once in the source function
    p=r['file']
    T=A.RAW[p]
    for q,l,c in EF[a][1]:
        if q==p.replace('mono/','',1) and l and c:
            h=[n for n in range(src[i]['l0'],src[i]['l1']+1) if 'assert' in T[n-1] and A.norm(c) in A.norm(T[n-1])]
            if len(h)==1: drift[p].append((h[0],l-h[0]))
    fileok=any(x[0]==p.replace('mono/','',1) for x in EF[a][1])
    v=s>=9 and mg>=3 and ((st and (ca or ic or st>1 or fileok)) or (ca>=2 and ic))
    if not v and (s<3 or mg<1.5 or not sh): tot['dropped']+=1; continue
    c='verified' if v else 'inferred'
    short=p.replace('mono/','',1)+':%d'%r['l0']
    e='[%s: mono 1.2.3 source match, %d strings/asserts, %d calls, %d constants, score %.0f, margin %.0f] %s <docs/handoff/fn-names-mono-1224>'%(c,st,ca,ic,s,mg,short)
    row=('0x%08X'%a,r['name'],'function',e)
    if a in kn:
        tot['known '+c+(' same' if kn[a]==r['name'] else ' diff')]+=1
        if kn[a]!=r['name']: conf.append(('0x%08X'%a,kn[a],r['name'],c,e))
        continue
    if r['name'] in kn.values():
        conf.append(('0x%08X'%a,'(name used at 0x%08X)'%[k for k in kn if kn[k]==r['name']][0],r['name'],c,e)); tot['name taken '+c]+=1; continue
    tot[c]+=1; rows.append(row)
D=W+'/tools/ghidra/symbols/'
for fn,h,R in((D+'ts3w-1.67.mono-names.csv','address,name,type,comment',rows),(D+'ts3w-1.67.mono-conflicts.csv','address,existing,proposed,confidence,comment',conf)):
    with open(fn,'w',newline='',encoding='utf8') as g: g.write(h+'\n'); csv.writer(g,lineterminator='\n').writerows(R)
print(dict(tot),'exe',len(ex),'bytes named %.3f'%(sum(A.o[int(r[0],16)]['size'] for r in rows)/sum(A.o[a]['size'] for a in ex)),'incl known fn',len({int(r[0],16) for r in rows}|{a for a in kn if a in pos}))
for c in conf:
    if c[3]=='verified': print(c[0][4:],c[1],'|',c[2],end='; ')
print()
for c in conf:
    if c[3]!='verified': print('inf',c[0][4:],c[1],'|',c[2],end='; ')
