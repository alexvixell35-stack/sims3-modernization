#!/usr/bin/env python3
"""Handle-outlives-owner scan (docs/976). For every file: AlarmHandle / EventListener fields that are assigned from
AddAlarm* / AddListener but never passed to RemoveAlarm / RemoveListener anywhere in the file (kind=never), or whose
remove calls all sit in methods other than the file's teardown methods (kind=not-in-teardown)."""
import re, sys, os
TEAR = r'(LeaveJobNow|CleanUp|Cleanup|Dispose|OnDispose|Destroy|OnDestroy|RemoveSimFromRole|EndRole|OnRemoved|OnRemoval|Exit|CleanupSituation|OnReset|Shutdown|OnShutdown|RemoveAllAlarms|CleanUpAlarms|RemoveAlarms|RemoveListeners|CleanUpListeners|OnWorldQuit|OnHandToolDeleted|OnOccupationRemoved|RemoveInteractions|CancelAllActiveEvents|FinishWorking|OnExit|Remove)'
fld = re.compile(r'^\s*(?:\[[^\]]*\]\s*)*(?:public|private|protected|internal)\s+(?:static\s+)?(?:readonly\s+)?(AlarmHandle|EventListener)\s+(\w+)\s*(?:=[^;]*)?;', re.M)
meth = re.compile(r'^\t{1,3}(?:public|private|protected|internal)[^\n(;=]*?\b(\w+)\s*\([^)]*\)\s*\n\t{1,3}\{', re.M)
def methods(src):
    out=[]
    ms=list(meth.finditer(src))
    for i,m in enumerate(ms):
        end=ms[i+1].start() if i+1<len(ms) else len(src)
        out.append((m.group(1), src[m.start():end]))
    return out
for root in sys.argv[1:]:
    for dp,_,fns in os.walk(root):
        for fn in fns:
            if not fn.endswith('.cs'): continue
            p=os.path.join(dp,fn)
            try: src=open(p,encoding='utf-8',errors='replace').read()
            except: continue
            if 'AlarmHandle' not in src and 'EventListener' not in src: continue
            ms=None
            for m in fld.finditer(src):
                t,f=m.group(1),m.group(2)
                add = re.search(r'\b%s\s*=\s*[^;]*\b(AddAlarm\w*|AddListener\w*)\s*\('%re.escape(f), src)
                if not add: continue
                rem_re = r'\b(RemoveAlarm|RemoveListener)\s*\(\s*(?:ref\s+)?(?:this\.)?%s\b'%re.escape(f)
                if not re.search(rem_re, src):
                    # passed to a helper?
                    other = len(re.findall(r'\b%s\b'%re.escape(f), src))
                    print(f'never\t{t}\t{p[len(root):]}\t{f}\trefs={other}')
                    continue
                if ms is None: ms=methods(src)
                rm=[n for n,b in ms if re.search(rem_re,b)]
                tears=[n for n,b in ms if re.fullmatch(TEAR+r'\w*',n)]
                if tears and not any(re.fullmatch(TEAR+r'\w*',n) for n in rm):
                    print(f'not-in-teardown\t{t}\t{p[len(root):]}\t{f}\tremoved_in={",".join(sorted(set(rm)))}\tteardowns={",".join(sorted(set(tears)))}')
