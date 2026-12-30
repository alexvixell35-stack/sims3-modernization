# why not TypeScript: one pipeline with align.py and feat.py, which need Python (numpy, capstone)
"""Global monotone alignment: exe functions (address order) <-> source functions (TU order, source order)."""
import pickle,sys,re,math,struct,collections,json
import numpy as np
sys.path.insert(0,'ghidra-names-c'); from asserts import asserts
LO,HI=0xE44800,0xEBF800
o=pickle.load(open('ghidra-names-c/feat.pkl','rb')); src=pickle.load(open('ghidra-names-c/src.pkl','rb'))
b=open('bin/TS3W.exe','rb').read()
import capstone
def imports():
    pe=struct.unpack_from('<I',b,0x3c)[0];n=struct.unpack_from('<H',b,pe+6)[0];so=pe+24+struct.unpack_from('<H',b,pe+20)[0]
    S=[struct.unpack_from('<IIII',b,so+40*i+8) for i in range(n)]
    def off(r):
        for vs,va,rs,ro in S:
            if va<=r<va+max(vs,rs): return ro+r-va
    d=off(struct.unpack_from('<I',b,pe+24+96+8)[0]);R={}
    while True:
        ilt,_,_,nm,iat=struct.unpack_from('<IIIII',b,d); d+=20
        if not iat: return R
        k=0;t=off(ilt or iat)
        while True:
            v=struct.unpack_from('<I',b,t+4*k)[0]
            if not v: break
            if not v>>31:
                p=off(v)+2; R[0x400000+iat+4*k]=b[p:b.index(b'\0',p)].decode()
            k+=1
IMP=imports()
def tu(f):
    f=f['file']
    if f.startswith('eglib'): return (0,f)
    if f.startswith('libgc'): return (1,f)
    if 'arch/' in f: return (2,f)
    if 'interpreter' in f: return (3,f)
    if 'metadata' in f: return (4,f)
    if 'utils' in f: return (5,f)
    return None
SK={'libgc/'+x+'.c' for x in 'solaris_threads pthread_support AmigaOS MacOS irix_threads linux_threads aix_irix_threads darwin_stop_world pthread_stop_world backgraph checksums solaris_pthreads specific gc_dlopen hpux_test_and_clear test_cpp gc_cpp'.split()}|{'mono/metadata/'+x+'.c' for x in 'null-gc sgen-gc monodiet monosn pedump test-sre tpool-poll private dynamic-stream sysmath'.split()}|{'mono/interpreter/hacks.c','mono/interpreter/interp-static.c','mono/interpreter/main.c'}
SK-={'mono/metadata/sysmath.c'}
src=[s for s in src if tu(s) and s['file'] not in SK and not re.search(r'/(test|gen|if_|setjmp|threadlibs|add_gc)',s['file'])]
src.sort(key=lambda s:(tu(s),s['l0']))
ex=[a for a in sorted(o) if LO<=a<HI and o[a]['n']>0]
norm=lambda s:re.sub(r'\W','',s)
code=lambda v:0x401000<=v<0xf90000
def exfeat(a,names):
    f=o[a];t=collections.Counter();A=asserts(f);c=[x[2] for x in A if x[2]]
    for x in A:
        if x[2]: t['A'+norm(x[2])]+=1
    for x in f['ev']:
        if x[1]=='S' and x[2] not in c and not re.search(r'mono\\.*\.c$|^\* Assertion|assertion .*failed',x[2]): t['S'+x[2]]+=1
        elif x[1] in'CIP' and code(x[2]) and x[2] in names: t['C'+names[x[2]]]+=1
        elif x[1] in'KM' and x[2] in IMP: t['C'+IMP[x[2]].rstrip('AW') if IMP[x[2]][-1:] in 'AW' else 'C'+IMP[x[2]]]+=1
        elif x[1] in'PI' and 16<x[2]<0x400000: t['I%d'%x[2]]+=1
    return t,A
byname=collections.defaultdict(list)
for i,s in enumerate(src): byname[s['name']].append(i)
def srcfeat(s,names):
    t=collections.Counter()
    for x in s['strs']: t['S'+x]+=1; 
    for x in s['calls']: t['C'+(x.rstrip('AW') if x[-1:] in 'AW' else x)]+=1
    for x in s['ids']:
        if x in names and 'C'+x not in t: t['C'+x]+=1
    for x in set(s['ints']): t['I%d'%x]+=1
    return t
# assert conditions of source functions
RAW={}
def srcasserts(s):
    p=s['file']; q=('mono-src-names-c/'+p) if p.startswith('eglib') else 'mono-src-names-c/s3/mono-1.2.3/'+p
    if p not in RAW: RAW[p]=open(q,encoding='latin1').read().replace('\r','').split('\n')
    r=set();T='\n'.join(RAW[p][s['l0']-1:s['l1']])
    for m in re.finditer(r'(?:g_assert|g_return_if_fail|g_return_val_if_fail)\s*\(',T):
        d=1;k=m.end()
        while k<len(T) and d: d+=(T[k]=='(')-(T[k]==')'); k+=1
        c=T[m.end():k-1]; r.add('A'+norm(c)); 
        if 'val_if' in m[0]: r.add('A'+norm(c.rsplit(',',1)[0]))
    return r
SA=[srcasserts(s) for s in src]
def inl(i,seen=()):  # strings/calls reachable through same-file statics
    pass
def run(names):
    inv=set(names.values())
    SF=[srcfeat(s,inv) for s in src]
    for f,a in zip(SF,SA):
        for x in a: f[x]+=1
    EF={a:exfeat(a,names) for a in ex}
    df=collections.Counter(); 
    for f in SF: df.update(f.keys())
    de=collections.Counter()
    for f,_ in EF.values(): de.update(f.keys())
    N=len(src);w=lambda k:math.log(N/(max(df[k],de[k])))*{'S':1.6,'A':1.6,'C':1.0,'I':0.35}[k[0]]
    idx=collections.defaultdict(list)
    for i,f in enumerate(SF):
        for k in f: idx[k].append(i)
    M=np.zeros((len(ex),N),dtype=np.float32)
    files=np.array([s['file'].replace('mono/','',1) if s['file'].startswith('mono') else s['file'] for s in src])
    sl=np.array([math.log(3+len(s['ids'])+2*len(s['calls'])) for s in src]); fl0=np.array([s['l0'] for s in src])
    for j,a in enumerate(ex):
        f,A=EF[a]
        for k,c in f.items():
            if k in df:
                for i in idx[k]: M[j,i]+=w(k)*(1+0.3*min(c-1,SF[i][k]-1,3))
            elif k[0]=='S': M[j]-=2
        # unmatched named callees
        ks=[k for k in f if k[0] in'CSA' and k in df]
        tot=sum(w(k) for k in ks); 
        if ks:
            got=np.zeros(N)
            for k in ks: got[idx[k]]+=w(k)
            M[j]-=0.45*(tot-got)
        for q in {x[0] for x in A}: M[j]-=np.where(files==q,0,25)
        M[j]-=0.7*np.abs(sl-(math.log(3+o[a]['n'])-0.55))
        if o[a]['n']<=2 and not f: M[j]-=1
    # DP: pointer moves forward; inside a translation unit it may jump back to the start at cost RS (MSVC emits in sweeps)
    M=M-DUP
    G=0.6;H=0.02;RS=3.0
    seg=[0]+[i for i in range(1,N) if src[i]['file']!=src[i-1]['file']]+[N]
    V=np.zeros(N+1)-H*np.arange(N+1); J=len(ex)
    B=np.zeros((J,N+1),dtype=np.int8); L=np.zeros((J,N+1),dtype=np.int32); Hh=H*np.arange(N+1)
    for j in range(J):
        U=V.copy(); rs={}; L[j]=np.arange(N+1); org=np.arange(N+1)
        for s,e in zip(seg,seg[1:]):
            k=s+1+int(np.argmax(V[s+1:e+1]))
            if V[k]-RS>U[s]: U[s]=V[k]-RS; org[s]=k
        t=U+Hh; c=np.maximum.accumulate(t); at=np.maximum.accumulate(np.where(t>=c,np.arange(N+1),0)); U=c-Hh; org=org[at]
        W=U-G; b=np.zeros(N+1,np.int8); dg=U[:-1]+M[j]; m=dg>W[1:]; W[1:][m]=dg[m]; b[1:][m]=1
        B[j]=b; L[j]=org; V=W
    i=int(np.argmax(V)); sc=V[i]; R=[]
    for j in range(J-1,-1,-1):
        if B[j,i]: i-=1; R.append((ex[j],i,float(M[j,i]+DUP[j,i])))
        i=int(L[j,i])
    R=R[::-1]
    # duplicates: the weaker claims pay next round
    best=collections.defaultdict(list)
    for a,i,s in R: best[i].append((s,a))
    pos={a:j for j,a in enumerate(ex)}; out=[]
    for i,l in best.items():
        l.sort(reverse=True); out.append((l[0][1],i,l[0][0]))
        for s,a in l[1:]: DUP[pos[a],i]+=2+max(0,s)*0.5
    global NDUP; NDUP=len(R)-len(best); R=sorted(out,reverse=True)
    V=[sc]
    return R[::-1],V[-1],M,EF,SF
DUP=np.zeros((len(ex),len(src)),dtype=np.float32)
if '--anchor' in sys.argv:  # names already verified in the symbols CSV pin their function; E6A030 left free (our match disagrees)
    import csv
    for r in csv.DictReader(open(sys.argv[-1],encoding='utf8')):
        a=int(r['address'],16)
        if a in ex and a!=0xE6A030 and r['name'] in byname: DUP[ex.index(a),byname[r['name']]]-=40
if __name__=='__main__':
    names={};prev=None
    for it in range(40):
        R,sc,M,EF,SF=run(names)
        new={a:src[i]['name'] for a,i,s in R}
        ch=sum(names.get(a)!=n for a,n in new.items()); print(it,len(R),round(sc),ch,NDUP,flush=True); names=new
        if ch<3 and not NDUP: break
    ei={a:j for j,a in enumerate(ex)}
    res=[]
    for a,i,s in R:
        f=EF[a][0]; sh=[k for k in f if k in SF[i]]
        res.append(dict(a=a,i=i,name=src[i]['name'],file=src[i]['file'],l0=src[i]['l0'],s=s,sh=sh,miss=[k for k in f if k not in SF[i] and k[0]in'CSA'],n=o[a]['n'],asserts=EF[a][1]))
    pickle.dump((res,ex,[(s['name'],s['file'],s['l0']) for s in src]),open('ghidra-names-c/align.pkl','wb'))
