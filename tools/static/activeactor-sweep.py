# why not TypeScript: a contributor static sweep over the decompiled C# (developer tool, runs with python3 -I on any OS).
# docs/746 sibling sweep (activeactornull): every `Sim.ActiveActor.X` / `PlumbBob.SelectedActor.X` dereference in the
# decompiled gameplay code, marked G (a null test of the same property earlier in the method) or U (none), with the
# enclosing method. Heuristic (text, not Roslyn): read the U rows by hand.
#   python3 -I tools/static/activeactor-sweep.py game-copy/decompiled > out.tsv
import os,re,sys
root=sys.argv[1]
site=re.compile(r'(Sim\.ActiveActor|PlumbBob\.SelectedActor)\.([A-Za-z]\w*)')
hdr=re.compile(r'^\t+(?:public|protected|private|internal)[^\n;=]*\b(\w+)\s*\([^\n]*\)\s*$|^\t+(?:public|protected|private|internal)[^\n;(]*\b(\w+)\s*$',re.M)
for dp,_,fs in os.walk(root):
  for f in fs:
    if not f.endswith('.cs'): continue
    p=os.path.join(dp,f); s=open(p,encoding='utf-8',errors='ignore').read()
    heads=[(m.start(), m.group(1) or m.group(2)) for m in hdr.finditer(s)]
    for m in site.finditer(s):
      h=[x for x in heads if x[0]<m.start()]
      start,name=(h[-1] if h else (0,'?'))
      pre=s[start:m.start()]
      kind='Active' if 'ActiveActor' in m.group(1) else 'Selected'
      guarded=bool(re.search(r'(ActiveActor|SelectedActor)\s*(!=|==)\s*null|(ActiveActor|SelectedActor)\s+is\s|(ActiveActor|SelectedActor)\s*\?',pre))
      ln=s[:m.start()].count('\n')+1
      print(f"{'G' if guarded else 'U'}\t{os.path.relpath(p,root)}:{ln}\t{name}\t{kind}.{m.group(2)}")
