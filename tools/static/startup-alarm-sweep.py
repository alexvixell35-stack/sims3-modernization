# why not TypeScript: a contributor static sweep over the decompiled C# (developer tool, runs with python3 -I on any OS).
# docs/746 sibling sweep (startdup): OnStartup* / OnLoad* bodies that add a persisted alarm (AlwaysPersisted or
# DeleteOnReset). "unassigned" = no handle kept, so nothing stops a second copy after a load (OnStartup runs again
# at load while the saved alarm comes back from the save). "assigned" rows are usually guarded by a handle test.
#   python3 -I tools/static/startup-alarm-sweep.py game-copy/decompiled
import os,re,sys
root=sys.argv[1]
hdr=re.compile(r'^\t(?:public|protected|private|internal)[^\n(]*\b(OnStartup\w*|OnLoad\w*)\s*\(\)\s*$',re.M)
for dp,_,fs in os.walk(root):
  for f in fs:
    if not f.endswith('.cs'): continue
    p=os.path.join(dp,f); s=open(p,encoding='utf-8',errors='ignore').read()
    for m in hdr.finditer(s):
      i=s.find('\n\t{',m.end()); j=s.find('\n\t}',i)
      body=s[i:j]
      for a in re.finditer(r'(\w+\s*=\s*)?[\w.]*AddAlarm\w*\([^;]*AlarmType\.(AlwaysPersisted|DeleteOnReset)[^;]*;',body):
        ln=s[:i+a.start()].count('\n')+1
        assigned=bool(a.group(1))
        print(f"{os.path.relpath(p,root)}:{ln} {m.group(1)} {a.group(2)} {'assigned' if assigned else 'unassigned'}")
