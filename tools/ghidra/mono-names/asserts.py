# why not TypeScript: one pipeline with align.py and feat.py, which need Python (numpy, capstone)
"""(func, file, line, cond) for each assert in the exe."""
import re
def asserts(f):
    e=f['ev'];r=[]
    for i,x in enumerate(e):
        if x[1]=='S' and re.search(r'mono\\.*\.c$',x[2]):
            q=x[2].split('mono\\',1)[1].replace('\\','/'); q=q[5:] if q.startswith('mono/') else q
            line=cond=None; 
            for y in e[i-1:max(-1,i-4):-1]:
                if y[1]=='P' and 5<y[2]<20000: line=y[2];break
            for y in e[max(0,i-5):i]:
                if y[1]=='S': cond=y[2]
            r.append((q.replace('eglib/src/','eglib/'),line,cond))
    return r
