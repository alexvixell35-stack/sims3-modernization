# why not TypeScript: one pipeline with align.py and feat.py, which need Python (numpy, capstone)
"""Per-function features of TS3W.exe from raw bytes + Ghidra bounds: ordered calls, strings, immediates, asserts."""
import sys,struct,re,pickle,bisect,capstone
from capstone.x86 import *
D=sys.argv[1]  # game-copy folder
b=open(D+'/bin/TS3W.exe','rb').read()
pe=struct.unpack_from('<I',b,0x3c)[0]; n=struct.unpack_from('<H',b,pe+6)[0]; o=pe+24+struct.unpack_from('<H',b,pe+20)[0]
S=[]
for i in range(n):
    nm=b[o+40*i:o+40*i+8].rstrip(b'\0').decode(); vs,va,rs,ro=struct.unpack_from('<IIII',b,o+40*i+8); S.append((nm,va+0x400000,vs,ro,rs))
def off(a):
    for nm,va,vs,ro,rs in S:
        if va<=a<va+min(vs,rs) : return ro+a-va
def cstr(a):
    p=off(a)
    if p is None or a<0xf90000: return None
    e=b.find(b'\0',p,p+600)
    if e<=p: return None
    s=b[p:e]
    return s.decode('latin1') if all(32<=c<127 or c in(9,10,13) for c in s) else None
F=[]
for l in open(D+'/ghidra-names-c/funcs.tsv'):
    a,sz,body,name,th,np,cc=l.rstrip('\n').split('\t')
    if a.startswith('EXT') or ':' in a: continue
    F.append((int(a,16),int(sz),[tuple(int(x,16) for x in r.split('-')) for r in body.split(';') if r and ':' not in r],name,th))
lo,hi=int(sys.argv[2],16),int(sys.argv[3],16)
md=capstone.Cs(capstone.CS_ARCH_X86,capstone.CS_MODE_32); md.detail=True
out={}
for a,sz,body,name,th in F:
    if not lo<=a<hi: continue
    ev=[];ni=0;ret=None
    for s,e in body:
        p=off(s)
        for i in md.disasm(b[p:p+e-s+1],s):
            ni+=1
            if i.mnemonic.startswith('ret'): ret=i.operands[0].imm if i.operands else 0
            if i.id in(X86_INS_CALL,X86_INS_JMP) and i.operands[0].type==X86_OP_IMM:
                t=i.operands[0].imm
                if i.id==X86_INS_CALL or not any(x<=t<=y for x,y in body): ev.append((i.address,'C',t))
                continue
            for op in i.operands:
                if op.type==X86_OP_IMM:
                    v=op.imm&0xffffffff; st=cstr(v) if i.id in(X86_INS_PUSH,X86_INS_MOV,X86_INS_CMP) and v>=0xf90000 else None
                    ev.append((i.address,'S',st) if st else (i.address,'P' if i.id==X86_INS_PUSH else 'I',v))
                elif op.type==X86_OP_MEM and op.mem.disp>0x400000:
                    ev.append((i.address,'I' if i.id==X86_INS_LEA else 'K' if i.id==X86_INS_CALL else 'M',op.mem.disp))
    ev.sort(key=lambda x:x[0]); out[a]=dict(size=sz,n=ni,ev=ev,ret=ret,gname=name,thunk=th)
pickle.dump(out,open(D+'/ghidra-names-c/feat.pkl','wb')); print(len(out))
