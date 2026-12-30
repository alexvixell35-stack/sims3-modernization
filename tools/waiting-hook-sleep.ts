// Sleep triage for the save-stack findings (tools/waiting-hook-locals.ts, docs/51 section 872, docs/handoff/save-stack-check-1220.md):
// for every finding, can the call the object is held across reach a sleep or yield?  Own code only holds the value across calls;
// a frame is saved asleep only if one of those calls can sleep.
//   class per finding: yes (a sleep/yield marker is reachable, witness path printed) | unknown (an unresolved virtual/interface/
//   delegate call or unmapped stub, no sleep proven) | no (every call in the live range is closed and sleep-free).
//   Game callees: closure over game-copy/analysis/callgraph/index.json (call, cv, newobj, dlg edges; virt/iface/ifaceN edges also enter
//   every game override via virtualTargets; BCL-declared virtuals are not expanded, docs/103 [inferred]); `dinv` (delegate invoke in
//   game code) and unresolved non-BCL stubs are unknown. *Orig stub -> game method(s): from the ldtoken/ldstr arguments of the
//   Fixes.Patch(target, name, args, hook, hookMethod, stub) calls in the DLL (all overloads of the named method, conservative).
//   Own helper: recursion over all its calls (cycle = adds nothing). System.* / Mono.* callee = no [inferred].
// Usage (run from the repo root; needs game-copy/analysis/callgraph/index.json and game-copy/assemblies):
//   node tools/waiting-hook-sleep.ts <Ts3Fixes.dll> [--report out.json] [--emit-allow] [--csv-check] [--self-check]
//   --no-dlg: do not follow delegate-creation (dlg) edges (a listener registered, not called, in the live range): a lower bound, report only
//   --emit-allow: print `allow <method> <type> # no-sleep <hash>: reason` lines for the methods whose findings are all `no`
import { createHash } from 'node:crypto';
import { existsSync, readFileSync, writeFileSync } from 'node:fs';
import { decodeAll, loadStandalone, methodLocals, ownTags, rva, tokenText, virtualTargets, type Asm, type Index, type Method } from './managed-callgraph.ts';
import { callSites, discoverSet, inspect, type Finding } from './waiting-hook-locals.ts';

const INDEX = 'game-copy/analysis/callgraph/index.json';
export type Cls = 'yes' | 'unknown' | 'no';
export type FResult = { f: Finding; cls: Cls; why: string; calls: string[] };
export type MResult = { id: string; cls: Cls; findings: FResult[]; hash: string };
const YIELD_EXTRA = /::World_WaitForDetailedLots$|^Sims3\.SimIFace\.World::WaitForDetailedLots\(/;
const BCL_ASM = /^(mscorlib|System(\..*)?|Mono\..*)$/;
const BCL_ID = /^(System|Mono|Microsoft)\./;
const worst = (a: Cls, b: Cls): Cls => (a === 'yes' || b === 'yes' ? 'yes' : a === 'unknown' || b === 'unknown' ? 'unknown' : 'no');

/** Reachability over the game index: yes[n] = n reaches a yield marker, unk[n] = n reaches an unresolved call. */
export type Graph = { vt: (d: number) => number[]; ix: Index; byKey: Map<string, number>; yes: Int32Array; unk: Int32Array; n: number };
/** vtFn: overrides of a virtual declaration (default: game overrides from the callgraph library). */
export type VtFn = (decl: number) => number[];
const realVt: VtFn = (d) => virtualTargets(d).ea;
export function buildGraph(ix: Index, dlg = true, vtFn: VtFn = realVt): Graph {
  const N = ix.methods.length, byKey = new Map<string, number>();
  ix.methods.forEach((r, i) => byKey.set(r.k, i));
  const ics = new Map<string, string>();
  const isYield = new Uint8Array(N), isUnk = new Uint8Array(N);
  const virtOf = new Map<number, number[]>(); // virtual decl -> [decl, ...game overrides]
  const vt = (d: number) => { let v = virtOf.get(d); if (!v) { v = [d, ...vtFn(d)]; virtOf.set(d, v); } return v; };
  // edges: node ids 0..N-1 = methods; N+d = "virtual node of decl d" (edges to decl and every override)
  const src: number[] = [], dst: number[] = [];
  const add = (a: number, b: number) => { src.push(a); dst.push(b); };
  const vseen = new Set<number>();
  for (let n = 0; n < N; n++) {
    const r = ix.methods[n];
    if (ownTags(ix, n, ics).some(([t, d]) => t === 'YIELD' || YIELD_EXTRA.test(d)) || (r.ic && YIELD_EXTRA.test(r.ic))) isYield[n] = 1;
    if (r.a < 0 && !BCL_ID.test(r.k) && !/^(string|int|uint|float|double|byte|sbyte|short|ushort|long|ulong|bool|char|object)\b|\[/.test(r.k)) isUnk[n] = 1;
    const bcl = r.a >= 0 && BCL_ASM.test(ix.asms[r.a].name);
    for (let k = 0; k < r.c.length; k += 2) {
      const t = r.c[k], kind = ix.kinds[r.c[k + 1]];
      if (kind === 'dlg' && !dlg) continue;
      if (kind === 'dinv') { if (!bcl) isUnk[n] = 1; continue; }
      if (kind === 'virt' || kind === 'iface' || kind === 'ifaceN') { add(n, N + t); if (!vseen.has(t)) { vseen.add(t); for (const u of vt(t)) add(N + t, u); } } else add(n, t);
    }
  }
  const T = 2 * N, cnt = new Int32Array(T + 1);
  for (const b of dst) cnt[b + 1]++;
  for (let i = 0; i < T; i++) cnt[i + 1] += cnt[i];
  const pos = cnt.slice(0, T), radj = new Int32Array(dst.length);
  for (let i = 0; i < dst.length; i++) radj[pos[dst[i]]++] = src[i];
  const reach = (seed: Uint8Array, nxt: Int32Array) => {
    nxt.fill(-1); const seen = new Uint8Array(T), q: number[] = [];
    for (let i = 0; i < N; i++) if (seed[i]) { seen[i] = 1; q.push(i); nxt[i] = i; }
    for (let h = 0; h < q.length; h++) { const b = q[h]; for (let e = cnt[b]; e < cnt[b + 1]; e++) { const a = radj[e]; if (!seen[a]) { seen[a] = 1; nxt[a] = b; q.push(a); } } }
  };
  const yes = new Int32Array(T), unk = new Int32Array(T);
  reach(isYield, yes); reach(isUnk, unk);
  return { ix, byKey, yes, unk, n: N, vt };
}
function witness(g: Graph, start: number): string {
  const p: string[] = []; let n = start, guard = 0;
  while (guard++ < 60) { const nx = g.yes[n]; if (nx === n) { p.push(g.ix.methods[n].k.replace(/\(.*/, '')); break; } if (n < g.n) p.push(g.ix.methods[n].k.replace(/\(.*/, '').replace(/^.*\./, '')); n = nx; }
  return p.length > 5 ? [...p.slice(0, 2), '..' + (p.length - 4), ...p.slice(-2)].join(' > ') : p.join(' > ');
}
const stripRet = (t: string) => { const i = t.lastIndexOf(')'); return i >= 0 ? t.slice(0, i + 1) : t; };
const bodyOf = (a: Asm, m: Method) => {
  if (!m.rva || (m.flags & 0x400) || (m.impl & 0x1000) || (m.flags & 0x2000)) return undefined;
  const b = a.buf, p0 = rva(a, m.rva);
  return (b[p0] & 3) === 2 ? { b, start: p0 + 1, len: b[p0] >> 2 } : { b, start: p0 + (b.readUInt16LE(p0) >> 12) * 4, len: b.readUInt32LE(p0 + 4) };
};

/** hook type::stub name -> game method ids (every overload of the patched method), from the Fixes.Patch call sites. */
export function stubMap(a: Asm, g: Graph): Map<string, number[]> {
  const out = new Map<string, number[]>(); const byName = new Map<string, number[]>();
  g.ix.methods.forEach((r, i) => { const k = r.k.replace(/[(`].*/, ''); let l = byName.get(k); if (!l) byName.set(k, (l = [])); l.push(i); });
  for (const m of a.methods) {
    const d = bodyOf(a, m); if (!d) continue;
    const toks: string[] = [], strs: string[] = [];
    for (const x of decodeAll(d.b, d.start, d.len).ins) {
      if (x.op === 0xd0) toks.push(tokenText(a, x.tok)); else if (x.op === 0x72) { try { strs.push(JSON.parse(tokenText(a, x.tok))); } catch { strs.push(''); } }
      else if (x.op === 0x28 && /Fixes::Patch\(/.test(tokenText(a, x.tok))) {
        if (toks.length >= 2 && strs.length >= 3) {
          const target = toks[0], hook = toks[toks.length - 1], stub = strs[strs.length - 1], meth = strs[strs.length - 3];
          const ts = byName.get(target + '::' + meth) ?? [];
          const key = hook + '::' + stub; const cur = out.get(key) ?? [];
          out.set(key, [...cur, ...ts]);
        }
        toks.length = 0; strs.length = 0;
      }
    }
  }
  return out;
}

export function analyze(a: Asm, ix: Index, dlg = true, vtFn: VtFn = realVt) {
  const g = buildGraph(ix, dlg, vtFn), smap = stubMap(a, g);
  const own = new Map(a.methods.map((m) => [m.id, m]));
  const memo = new Map<string, { cls: Cls; why: string }>(); const busy = new Set<string>();
  const gameCls = (i: number, virt: boolean): { cls: Cls; why: string } => {
    const ids = [i]; if (virt && (ix.methods[i].f & 0x40)) ids.push(...g.vt(i)); // own code calls the declaration: every override too
    let u = false;
    for (const n of ids) { if (g.yes[n] >= 0) return { cls: 'yes', why: witness(g, n) }; if (g.unk[n] >= 0) u = true; }
    return u ? { cls: 'unknown', why: 'unresolved call below ' + ix.methods[i].k.replace(/\(.*/, '') } : { cls: 'no', why: '' };
  };
  const isOwnStub = (m: Method) => /Orig$|^O$/.test(m.name);
  const classifyCallee = (callee: string, name: string, virt: boolean): { cls: Cls; why: string } => {
    const id = stripRet(callee);
    const om = own.get(callee) ?? own.get(id);
    if (om && /^Ts3Fixes\./.test(om.type.full)) {
      if (isOwnStub(om)) {
        const ts = smap.get(om.type.full + '::' + om.name);
        if (!ts || !ts.length) return { cls: 'unknown', why: 'stub without a Patch site: ' + om.name };
        let r: { cls: Cls; why: string } = { cls: 'no', why: '' };
        for (const t of ts) { const c = gameCls(t, false); if (c.cls === 'yes') return c; if (c.cls === 'unknown') r = c; }
        return r;
      }
      return ownCls(om);
    }
    if (/^Ts3Fixes\./.test(id)) return { cls: 'unknown', why: 'own virtual/interface/unresolved: ' + id };
    if (BCL_ID.test(id)) return /::Invoke\(/.test(id) && /Func|Action|Predicate|Comparison|Delegate|Handler/.test(id) ? { cls: 'unknown', why: 'delegate invoke ' + id } : { cls: 'no', why: '' };
    const gi = g.byKey.get(id); if (gi === undefined) return { cls: 'unknown', why: 'not in callgraph: ' + id };
    return gameCls(gi, virt);
  };
  const ownCls = (m: Method): { cls: Cls; why: string } => {
    const hit = memo.get(m.id); if (hit) return hit; if (busy.has(m.id)) return { cls: 'no', why: '' };
    busy.add(m.id); let r: { cls: Cls; why: string } = { cls: 'no', why: '' };
    if (!bodyOf(a, m)) r = { cls: 'unknown', why: 'no body ' + m.id };
    else for (const s of callSites(a, m)) { const c = classifyCallee(s.callee, s.calleeName, true); if (c.cls === 'yes') { r = { cls: 'yes', why: m.name + ' > ' + c.why }; break; } if (c.cls === 'unknown' && r.cls === 'no') r = c; }
    busy.delete(m.id); memo.set(m.id, r); return r;
  };
  const set = discoverSet(a), sset = new Set(set); const results: MResult[] = [];
  for (const m of set) {
    const fs = inspect(a, m, sset); if (!fs.length) continue;
    const sites = callSites(a, m);
    const d = bodyOf(a, m)!; const ins = decodeAll(d.b, d.start, d.len).ins; const locals = methodLocals(m);
    const slotRange = (t: string): [number, number] => {
      let lo = 1e9, hi = -1;
      for (const x of ins) {
        let slot = -1; const op = x.op;
        if (op >= 0x06 && op <= 0x09) slot = op - 6; else if (op >= 0x0a && op <= 0x0d) slot = op - 0x0a; else if (op === 0x11 || op === 0x12 || op === 0x13 || op === 0xfe0c || op === 0xfe0d || op === 0xfe0e) slot = x.v;
        if (slot >= 0 && locals[slot] === t) { lo = Math.min(lo, x.at); hi = Math.max(hi, x.at); }
      }
      return [lo, hi];
    };
    const fr: FResult[] = []; const allCalls: string[] = [];
    for (const f of fs) {
      let ss = sites;
      if (f.kind === 'stack') ss = sites.filter((s) => s.at === f.at);
      else if (f.kind === 'local') { const [lo, hi] = slotRange(f.type); ss = hi < 0 ? sites : sites.filter((s) => s.at >= lo && s.at <= hi); }
      let cls: Cls = 'no', why = ss.length ? '' : 'no call in the live range'; const calls: string[] = [];
      for (const s of ss) {
        const c = classifyCallee(s.callee, s.calleeName, true); calls.push(stripRet(s.callee) + '=' + c.cls);
        if (c.cls === 'yes' && cls !== 'yes') why = c.why; else if (c.cls === 'unknown' && cls === 'no') why = c.why;
        cls = worst(cls, c.cls);
      }
      if (cls === 'no' && !why) why = `${ss.length} call(s) closed and sleep-free`;
      fr.push({ f, cls, why, calls }); allCalls.push(...calls);
    }
    const hash = createHash('sha1').update([...new Set(allCalls)].sort().join('\n')).digest('hex').slice(0, 10);
    results.push({ id: m.id, cls: fr.reduce<Cls>((c, x) => worst(c, x.cls), 'no'), findings: fr, hash });
  }
  return { results, smap, g, ownCls };
}
const loadIx = (): Index => JSON.parse(readFileSync(INDEX, 'utf8'));
export const allowLine = (r: MResult, f: FResult) => `allow ${r.id} ${f.f.type} # no-sleep ${r.hash}: ${f.why}`;

if (process.argv[1]?.endsWith('waiting-hook-sleep.ts')) {
  const arg = (n: string, d = '') => { const i = process.argv.indexOf(n); return i > 0 ? process.argv[i + 1] : d; };
  const dll = process.argv[2];
  if (!dll || !existsSync(dll)) { console.error('usage: waiting-hook-sleep.ts <Ts3Fixes.dll> [--report f] [--emit-allow] [--csv-check]'); process.exit(2); }
  const a = loadStandalone(dll, 'Ts3Fixes'); const { results, smap, g } = analyze(a, loadIx(), !process.argv.includes('--no-dlg'));
  const cnt = (rs: Cls[]) => ({ yes: rs.filter((c) => c === 'yes').length, unknown: rs.filter((c) => c === 'unknown').length, no: rs.filter((c) => c === 'no').length });
  console.log('findings', JSON.stringify(cnt(results.flatMap((r) => r.findings.map((f) => f.cls)))), 'methods', JSON.stringify(cnt(results.map((r) => r.cls))), 'stubs mapped', smap.size);
  if (arg('--report')) writeFileSync(arg('--report'), JSON.stringify(results.map((r) => ({ id: r.id, cls: r.cls, hash: r.hash, findings: r.findings.map((f) => ({ kind: f.f.kind, type: f.f.type, cls: f.cls, why: f.why, calls: f.calls })) })), null, 1));
  if (process.argv.includes('--emit-allow')) { const seen = new Set<string>(); for (const r of results) if (r.cls === 'no') for (const f of r.findings) { const k = r.id + ' ' + f.f.type; if (!seen.has(k)) { seen.add(k); console.log(allowLine(r, f)); } } } // one line per (method, type): the check uses the first match
  if (process.argv.includes('--csv-check')) {
    const rows = readFileSync('docs/data/swap-stack-audit.csv', 'utf8').split(/\r?\n/).slice(1).map((l) => l.split(',')).filter((r) => r.length > 6);
    const keys = [...smap.keys()]; let agree = 0; const dis: string[] = []; let skipped = 0;
    for (const r of rows) {
      const [hook, , , , stub, yields] = r; const ht = hook.split('.')[0];
      const k = keys.find((x) => x.endsWith('+' + ht + '::' + stub) || x.endsWith('.' + ht + '::' + stub)); const ts = k ? smap.get(k)! : [];
      if (!k || !ts.length) { skipped++; continue; }
      let cls: Cls = 'no', w = ''; for (const t of ts) { if (g.yes[t] >= 0) { cls = 'yes'; w = witness(g, t); break; } if (g.unk[t] >= 0) cls = 'unknown'; }
      const y = yields === 'yes' ? 'yes' : yields === 'no' ? 'no' : '?';
      if (y === '?' || (cls === 'unknown') || y === cls) agree++; else dis.push(`${hook} ${stub}: csv ${y}, tool ${cls}${w ? ' via ' + w : ''}`);
    }
    console.log(`csv: ${rows.length} rows, ${skipped} unmapped, ${agree} agree (csv ? or tool unknown count as agree), ${dis.length} disagree`); dis.forEach((d) => console.log('DIS ' + d));
  }
}
// mutant: ["yield marker reached", "if (g.yes[n] >= 0) return", "if (g.yes[n] >= 99) return"]
// mutant: ["override expansion", "if (virt && (ix.methods[i].f & 0x40)) ids.push", "if (false && (ix.methods[i].f & 0x40)) ids.push"]
// mutant: ["unresolved is unknown", "return u ? { cls: 'unknown'", "return false ? { cls: 'unknown'"]
// mutant: ["own stub recognised", "/Orig$|^O$/.test(m.name)", "/OrigX$/.test(m.name)"]
