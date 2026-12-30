# why not TypeScript: one pipeline with align.py and feat.py, which need Python (numpy, capstone)
"""Show decompiled functions (output of Decomp.java, local only) next to their Mono source. Usage (cwd = game-copy): view.py <repo root> <max lines> <addr>[=<source name>|=-] ..."""
import sys,csv,re,os,pickle,glob
R='../'  # cwd = game-copy
W=sys.argv.pop(1)+'/tools/ghidra/symbols/'  # repo root of the lane worktree
SRC='mono-src-names-c/'
nm={}
for f in('mono-names','mono-read','symbols'):
    for r in csv.DictReader(open(W+'ts3w-1.67.%s.csv'%f,encoding='utf8')):
        nm[int(r['address'],16)]=(r['name']+('?' if 'inferred' in r['comment'][:12] else ''),r['comment'])
src=pickle.load(open(R+'game-copy/ghidra-names-c/src.pkl','rb')); bn={}
for s in src: bn.setdefault(s['name'],[]).append(s)
def sq(t): 
    t=re.sub(r'/\*.*?\*/','',t,flags=re.S); t=re.sub(r'[ \t]+',' ',t); return re.sub(r'\n\s*\n+','\n',t)
def dec(a,mx=60):
    p=R+'game-copy/ghidra-names-c/dec/%08x.c'%a
    t=open(p,encoding='utf8').read()
    t=re.sub(r'(?:thunk_)?FUN_([0-9a-f]{8})',lambda m:nm.get(int(m[1],16),('F_'+m[1][2:],))[0],t)
    t=t.replace('undefined4','u4').replace('undefined','u')
    b=t.index('{'); h=t[:b]; body=t[b:]
    # drop local declarations
    body='\n'.join(l for l in body.split('\n') if not re.match(r'^  (?:[\w]+ )+[\*]*\w+(?: \[\d+\])*;$',l))
    L=sq(h+body).strip().split('\n'); 
    L=[l.rstrip() for l in L if l.strip() not in('{','}')]
    return '\n'.join(L[:mx])+('' if len(L)<=mx else '\n.. +%d'%(len(L)-mx))
def so(name,file=None,l0=None,mx=45):
    c=[s for s in bn.get(name,[]) if (file is None or s['file'].endswith(file))]
    if l0: c=[s for s in c if s['l0']==l0] or c
    if not c: return 'no source '+name
    s=c[0]; p=(SRC if s['file'].startswith('eglib') else SRC+'s3/mono-1.2.3/')+s['file']
    L=sq('\n'.join(open(p,encoding='latin1').read().replace('\r','').split('\n')[s['l0']-1:s['l1']])).split('\n')
    L=[l for l in L if l.strip() not in('{','}')]
    return s['file']+':%d\n'%s['l0']+'\n'.join(L[:mx])+('' if len(L)<=mx else '\n.. +%d'%(len(L)-mx))
if __name__=='__main__':
    mx=int(sys.argv[1])
    for x in sys.argv[2:]:
        x,_,n=x.partition('='); a=int(x,16); print('#### %x'%a,nm.get(a)); print(dec(a,mx))
        n=n or (nm.get(a) or('',))[0].rstrip('?'); 
        if n and n!='-': print('---- SRC'); print(so(n,mx=mx))
