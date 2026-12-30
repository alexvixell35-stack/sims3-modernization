# why not TypeScript: one pipeline with align.py and feat.py, which need Python (numpy, capstone)
"""Parse C sources into functions: file, line span, ordered calls, strings, ints. No preprocessing except #if 0/platform."""
import re,sys,pickle,glob,os
KW=set('if while for switch return sizeof defined do else case goto'.split())
T=set('__STDC__ G_HAVE_ISO_VARARGS PLATFORM_WIN32 _WIN32 WIN32 HAVE_BOEHM_GC USE_INCLUDED_LIBGC _MSC_VER G_OS_WIN32 HAVE_GC_H MSWIN32 GC_WIN32_THREADS THREADS I386 __i386__ ALL_INTERIOR_POINTERS JAVA_FINALIZATION GC_GCJ_SUPPORT ATOMIC_UNCOLLECTABLE'.split())
Z=set('__GNUC__ __linux__ __APPLE__ __cplusplus HAVE_SGEN_GC PLATFORM_MACOSX sun __sparc__ DGUX SOLARIS_THREADS AIX LINUX HPUX PLATFORM_ANDROID __CYGWIN__ CYGWIN32 PARALLEL_MARK DARWIN IRIX_THREADS FREEBSD NETBSD OPENBSD __OpenBSD__ SPARC POWERPC M68K ALPHA MIPS IA64 HP_PA SMALL_CONFIG PRINTSTATS GC_ASSERTIONS DEBUG_THREADS __WATCOMC__ MACOS OS2 AMIGA MSWINCE DJGPP PCR SRC_M3 SGI SUNOS4'.split())
def ev(c):
    c=re.sub(r'/\*.*?\*/','',c)
    c=re.sub(r'defined\s*\(?\s*(\w+)\s*\)?',lambda m:'1' if m[1] in T else '0' if m[1] in Z else 'U',c)
    c=re.sub(r'\b([A-Za-z_]\w*)\b',lambda m:m[1] if m[1]=='U' else '1' if m[1] in T else '0' if m[1] in Z else 'U',c)
    c=c.replace('&&',' and ').replace('||',' or ').replace('!=','<>').replace('!',' not ').replace('<>','!=')
    r=set()
    for u in(0,1):
        try: r.add(bool(eval(c.replace('U',str(u)))))
        except Exception: return None
    return r.pop() if len(r)==1 else None
def prep(t):
    out=[];st=[]
    L=t.split('\n');cont=False
    for l in L:
        m=re.match(r'\s*#\s*(\w+)\s*(.*)',l)
        if cont or m:
            d=m[1] if m and not cont else ''
            if d in('if','ifdef','ifndef'):
                a=m[2]
                v=ev(a) if d=='if' else ev('defined('+a.split()[0]+')')
                if d=='ifndef' and v is not None: v=not v
                st.append([v,v is True])
            elif d=='elif' and st:
                if st[-1][1]: st[-1][0]=False
                else:
                    v=ev(m[2]); st[-1][0]=v; st[-1][1]=v is True
            elif d=='else' and st: st[-1][0]=False if st[-1][1] else (True if st[-1][0] is False else None)
            elif d=='endif' and st: st.pop()
            cont=l.rstrip().endswith('\\'); out.append(''); continue
        out.append('' if any(s[0] is False for s in st) else l)
    return '\n'.join(out)
def clean(t):
    def r(m):
        s=m[0]
        return s if s[0] in'"\'' else re.sub(r'[^\n]',' ',s)
    return re.sub(r'"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])*\'|/\*.*?\*/|//[^\n]*',r,t,flags=re.S)
def parse(p):
    raw=re.sub(r'GC_PROTO\s*\(\((.*?)\)\)',r'(\1)',open(p,encoding='latin1').read().replace('\r','')); t=prep(clean(raw))
    # mask strings for brace matching
    mk=re.sub(r'"(?:\\.|[^"\\\n])*"|\'(?:\\.|[^\'\\\n])*\'',lambda m:'"'+'_'*(len(m[0])-2)+'"',t)
    fs=[];n=len(mk);last=0
    while True:
        j=mk.find('{',last)
        if j<0: break
        ce=mk.find('\n}',j); ce=n-1 if ce<0 else ce+1
        d=0;k=j
        while k<=ce and k<n:
            d+=(mk[k]=='{')-(mk[k]=='}')
            if d==0: break
            k+=1
        k=min(k,ce)
        lo=last; seg=mk[lo:j].split(';'); head=seg.pop()
        if ')' not in head:
            while seg and head.count('(')==0 and (len(seg)>0): head=seg.pop()+';'+head
        hs=j-len(head)
        m=None
        for x in re.finditer(r'\b([A-Za-z_]\w*)\s*\(',head):
            if x[1] not in KW and x[1] not in('__declspec','__attribute__','GC_API','G_GNUC_UNUSED','STATIC','GC_PROTO','UNLIKELY'): m=x;break
        if m and '=' not in head[:m.start()] and 'typedef' not in head and not re.search(r'=\s*$',head):
            nm=m[1]; bm=mk[j:k+1]; body=t[j:k+1]
            ln=t.count('\n',0,hs+m.start())+1
            calls=[c for c in re.findall(r'\b([A-Za-z_]\w*)\s*\(',bm) if c not in KW]
            strs=[]
            for g in re.finditer(r'"(?:\\.|[^"\\\n])*"(?:\s*"(?:\\.|[^"\\\n])*")*',body):
                q=''.join(x[1:-1] for x in re.findall(r'"(?:\\.|[^"\\])*"',g[0]))
                try: strs.append(q.encode('latin1').decode('unicode_escape'))
                except Exception: strs.append(q)
            pr=head[m.end():]; pr=pr[:pr.find(')')] if ')' in pr else pr
            ints=[int(x,16 if x[:2] in('0x','0X') else 10) for x in re.findall(r'(?<![\w.])(0[xX][0-9a-fA-F]+|[1-9]\d*)(?![\w.])',bm)]
            fs.append(dict(name=nm,file=p,l0=ln,l1=t.count('\n',0,k)+1,calls=calls,strs=strs,ints=ints,static=bool(re.search(r'\bstatic\b|\bSTATIC\b',head[:m.start()])),np=0 if pr.strip() in('','void') else pr.count(',')+1,ids=set(re.findall(r'\b[A-Za-z_]\w*\b',bm))))
        last=k+1
    return fs
if __name__=='__main__':
    b=sys.argv[1];o=[]
    for g in ['s3/mono-1.2.3/mono/%s/*.c'%d for d in('metadata','interpreter','utils','arch/x86','os/win32','profiler')]+['s3/mono-1.2.3/libgc/*.c','eglib/*.c']:
        for p in sorted(glob.glob(b+'/'+g)):
            f=parse(p); q=p.replace('\\','/')[len(b)+1:].replace('s3/mono-1.2.3/','')
            for x in f: x['file']=q
            o+=f
    pickle.dump(o,open(sys.argv[2],'wb'))
    import collections; print(len(o)); print(collections.Counter(x['file'] for x in o).most_common(100))
