// Report-only: methods of ours CALLED BY hook frames (forward closure of the checked set, tools/waiting-hook-locals.ts discoverSet) that hold
// an object of our own class, a closure or a delegate in a local across a call that can reach a sleep. The ratchet never checks them: it
// only seeds from callers of *Orig and their callers (frames BELOW an Orig call), not from callees (frames ABOVE a sleeping call, e.g.
// the code a hook runs after Orig, like MvfKickOut before 2026-12-20). Class yes = a callee reaches a yield marker in the callgraph (conservative:
// virtual calls expand to every override), unknown/no = not proven. Needs game-copy/analysis/callgraph/index.json.
//   node tools/waiting-hook-callees.ts <Ts3Fixes.dll>   (prints: class, method, findings, witness callees)
import { readFileSync } from 'node:fs';
import { loadStandalone, decodeAll, rva } from './managed-callgraph.ts';
import { discoverSet, inspect, callSites } from './waiting-hook-locals.ts';
import { buildGraph } from './waiting-hook-sleep.ts';
const a = loadStandalone(process.argv[2],'Ts3Fixes');
const ix = JSON.parse(readFileSync('game-copy/analysis/callgraph/index.json','utf8'));
const g = buildGraph(ix, true);
const set = new Set(discoverSet(a));
const body=(m:any)=>{ if(!m.rva||(m.flags&0x400)||(m.impl&0x1000)||(m.flags&0x2000)) return undefined; const b=a.buf,p0=rva(a,m.rva); return (b[p0]&3)===2?{b,start:p0+1,len:b[p0]>>2}:{b,start:p0+(b.readUInt16LE(p0)>>12)*4,len:b.readUInt32LE(p0+4)}; };
const calls=(m:any)=>{ const d=body(m); const s=new Set<any>(); if(!d) return s; for(const x of decodeAll(d.b,d.start,d.len).ins){ if(![0x28,0x6f,0x73,0x29].includes(x.op)) continue; if((x.tok>>>24)===0x06) s.add(a.methods[(x.tok&0xffffff)-1]); } return s; };
const clos=new Set<any>(); let fr=[...set];
while(fr.length){const n:any[]=[]; for(const m of fr) for(const c of calls(m)) if(!set.has(c)&&!clos.has(c)&&!/Orig$|^O$/.test(c.name)){clos.add(c);n.push(c);} fr=n;}
console.log('set',set.size,'closure-callees',clos.size);
const strip=(t:string)=>{const i=t.lastIndexOf(')');return i>=0?t.slice(0,i+1):t;};
const out:string[]=[];
let errs=0; for(const m of clos){ let f:any[]; try{ f=inspect(a,m,new Set()); }catch{errs++; continue;} if(!f.length) continue;
  let cls='no'; const cs:string[]=[];
  let sites:any[]=[]; try{sites=callSites(a,m);}catch{} for(const s of sites){ const k=strip(s.callee); const i=g.byKey.get(k); if(i!==undefined){ if(g.yes[i]>=0){cls='yes';cs.push(k.replace(/\(.*/,''));} else if(g.unk[i]>=0&&cls==='no')cls='unknown'; } }
  out.push(`${cls}\t${m.id}\t${f.map(x=>x.kind+' '+x.type).join(' | ')}\t${[...new Set(cs)].slice(0,2).join(',')}`);
}
out.sort(); console.log("errs",errs,out.length); console.log(out.join('\n'));
// mutant: ["findings filter", "if(!f.length) continue;", "if(false) continue;"]
// mutant: ["yes class", "if(g.yes[i]>=0){cls='yes'", "if(g.yes[i]>=0){cls='unknown'"]
// mutant: ["set excluded", "if(!set.has(c)&&!clos.has(c)", "if(!clos.has(c)"]
// mutant: ["witness name only", "cs.push(k.replace(/\\(.*/,''))", "cs.push(k)"]
