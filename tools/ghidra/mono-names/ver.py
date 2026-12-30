# why not TypeScript: one pipeline with align.py and feat.py, which need Python (numpy, capstone)
import pickle,sys,os,re,collections; sys.path.insert(0,'ghidra-names-c'); from asserts import asserts
o=pickle.load(open('ghidra-names-c/feat.pkl','rb')); A=[(a,)+x for a,f in o.items() for x in asserts(f)]
print(len(A),sum(x[2] is None for x in A))
N='mono-src-names-c/'
for v,p in dict(v1222='v1.2.2/mono-1.2.2/mono/',v12221='v1.2.2.1/mono-1.2.2.1/mono/',v123='s3/mono-1.2.3/mono/',v1231='s31/mono-1.2.3.1/mono/',v124='v1.2.4/mono-1.2.4/mono/').items():
    ok=n=0;d=collections.defaultdict(list)
    for a,q,l,c in A:
        if 'eglib' in q or not l: continue
        L=open(N+p+q,encoding='latin1').read().split('\n'); n+=1
        rx=lambda s:re.search(r'assert',s)
        hit=any(rx(L[k-1]) for k in range(max(1,l-1),min(l+1,len(L)+1)))
        if c and hit: hit=re.sub(r'\W','',c)[:12] in re.sub(r'\W','',''.join(L[max(0,l-2):l+2]))
        ok+=hit; d[q].append(hit)
    print(v,ok,n,{k:f'{sum(x)}/{len(x)}' for k,x in d.items() if sum(x)<len(x)})
