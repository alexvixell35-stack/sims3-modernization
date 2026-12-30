// docs/396: [MonoJit] CloudWarm. The managed methods on the clouding paths (page-in / page-out, born and re-cloud, sliced
// page-in, census, de-sim, catch-up, the rabbit-hole and careers gates) classified against the game compiler's admit rules
// (monojit.cpp JitOne / JitCompile), and the warm rows the game admits with [MonoJit] CloudWarm=1.
//   node tools/jit-cloudwarm.ts census --index <cg>/index.json --mods <dir with Ts3Fixes.dll> [--asm game-copy/assemblies]
//        [--src mods/ts3fixes/src] [--ea-depth 2] [--csv docs/data/jit-cloudwarm.csv [--csv-all]] [--emit native/ts3native/monojit-cloudwarm.h]
//        [--norm-tool native/ts3native/out/selftest.exe]
//        [--refresh]: new IL hashes for the rows already in --emit (ids from --csv); never adds or removes a row
//      <cg> = `node tools/managed-callgraph.ts build --mods <dir> --out <cg>` (the index must be built with the same --asm/--mods)
//   node tools/jit-cloudwarm.ts --self-check
// Static only: reads the game's script DLLs (game-copy, never committed) and our own Ts3Fixes.dll. Rows are names, sizes and hashes.
import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { decodeAll, icVerdicts, methodAt, ownTags, rva, virtualTargets, type Index } from './managed-callgraph.ts';
import { binderSigs, hasClauses, ilCode, ilRuns } from './jit-hot.ts';

const ROOT = resolve(import.meta.dirname, '..');
const argv = process.argv.slice(2);
const arg = (k: string, d = '') => { const i = argv.indexOf(k); return i >= 0 ? argv[i + 1] : d; };

// our clouding source files (by file name prefix); the methods and nested classes they declare are the roots on our side
export const OUR_FILES = /^(Clouded|Recloud|UnloadDesim|SliceQueue|RabbitHole|ComboRabbitHole)\w*\.cs$/;
// EA's side reached by EA's own page-in path, not from our code: object init and startup, LotManager, Lot load paths, footprint
// and routing registration called from script
export const EA_ROOTS = /^Sims3\.Gameplay\.Core\.LotManager::|^Sims3\.Gameplay\.Core\.Lot::(\w*Load\w*|OnStartup|OnCreation|\w*Footprint\w*|\w*Rout\w*|\w*Portal\w*|AddToWorld|RemoveFromWorld)\(|::(OnStartup|OnCreation|OnLoad|PostLoad|OnWorldLoadFinished)\(/;
export const SHIP_ROWS = 'native/ts3native/monojit-list.h';  // the built-in tables (kJitRows, kJitYRows, kJitYbRows, kJitYbcRows, kJitLrvRows)
// the ship settings: [MonoJit] of the repo's ts3native.ini (what a release installs); the rules below read Wide and LazyRetVt from it
export type Ship = { wide: boolean; lrv: boolean; tables: string[] };
export function shipOf(ini: string): Ship {
  const sec = /^\[MonoJit\]\r?\n([\s\S]*?)(?=^\[|(?![\s\S]))/m.exec(ini)?.[1] ?? '', v = (k: string) => Number(new RegExp(`^${k}=(\\d+)`, 'm').exec(sec)?.[1] ?? 0);
  const lrv = !!(v('LazyRetVt') && v('Direct') && v('NewVt') && v('VtOps')), yb = !!v('YieldBodies');
  return { wide: !!v('Wide'), lrv, tables: ['kJitRow', ...(v('YRows') ? ['kJitYRow'] : []), ...(yb ? ['kJitYbRow'] : []), ...(yb && v('YieldBodiesClauses') ? ['kJitYbcRow'] : []), ...(lrv ? ['kJitLrvRow'] : [])] };
}

// The game's rules, in JitOne / JitCompile order, plus the warm list's own (docs/396 §2):
//   binder-bound overloads run EA's native body (+0x24), never mint; clauses need Wide=1 (a ship setting since 2026-11-29); a body that can reach a
//   yield (class Y) or a delegate Invoke (class D: target unknown) may sit suspended across a tick, and CloudWarm compiles deferred
//   bodies at a tick; JIT_MAX_POS 4000 mint positions; a body whose every IL run between calls is short is call-bound: each call is
//   an exit to EA's handler, so compiled it costs about what the interpreter does (docs/537 §15.3) [inferred]
//   mscorlib / System bodies (closed generics game-wide) and rows another [MonoJit] switch owns stay the general list's call; a
//   value-type return exits at ret.vt with LazyRetVt=0 (docs/537 §35: slower than EA's call)
export type Body = { ins: number; splits: number; longest: number; clauses: boolean; cls: string; binder: boolean; cctor: boolean; bcl?: boolean; owned?: boolean; retVt?: boolean };
export const BCL = new Set(['mscorlib', 'System', 'System.Xml']);
export const KNOWN_VT = /^(Sims3\.SimIFace\.(Vector[234]|Quaternion|ObjectGuid|ResourceKey|Matrix44|BoundingBox)|.*Enumerator(<.*>)?|System\.Collections\.Generic\.KeyValuePair.*)$/;
// mutant: ["BCL body warmed", "if (b.bcl) return", "if (false) return"]
// mutant: ["another switch's row warmed", "if (b.owned) return", "if (false) return"]
// mutant: ["EA native body warmed", "if (b.binder) return", "if (false) return"]
// mutant: [".cctor warmed", "if (b.cctor) return", "if (false) return"]
// mutant: ["clauses warmed with Wide=0", "b.clauses && !ship.wide", "false"]
// mutant: ["yielding body warmed", "if (b.cls === 'Y')", "if (false)"]
// mutant: ["delegate Invoke body warmed", "if (b.cls === 'D')", "if (false)"]
// mutant: ["over-size body warmed", "b.ins > 3000", "b.ins > 3001"]
// mutant: ["ret.vt body warmed with LazyRetVt=0", "b.retVt && !ship.lrv", "false"]
// mutant: ["call-bound body warmed", "if (b.longest < 8", "if (false"]
// mutant: ["op count ignored for call-bound", " && b.ins < 4 * (b.splits + 1))", ")"]
// mutant: ["settings read outside [MonoJit]", ".exec(ini)?.[1] ?? ''", ".exec(ini)?.input ?? ''"]
// mutant: ["LazyRetVt without Direct", " && v('Direct')", ""]
// mutant: ["LazyRetVt without NewVt", " && v('NewVt')", ""]
// mutant: ["LazyRetVt without VtOps", " && v('VtOps')", ""]
// mutant: ["nested type keyed by its outer type", "t.split('+').pop()!", "t.split('+')[0]"]
// mutant: ["generic method keeps its arity", ".replace(/`\\d+$/, '')", ""]
// mutant: ["unknown row kept without its reason", "!found.length ? 'no signature in the csv'", "false ? ''"]
// mutant: ["bad signature refreshed", "bad.length ? bad.map", "false ? bad.map"]
// mutant: ["overload count mismatch refreshed", "next.length !== g.length ?", "false ?"]
// mutant: ["kept rows deleted", "rows.push(...g); kept.push", "kept.push"]
export function warmVerdict(b: Body, ship: Ship = { wide: true, lrv: true, tables: [] }): string {
  if (b.bcl) return 'never: BCL body (the general list decides, docs/537)';
  if (b.owned) return 'never: owned by another [MonoJit] switch';
  if (b.binder) return 'never: an EA native body (+0x24)';
  if (b.cctor) return 'never: .cctor (runs once)';
  if (b.clauses && !ship.wide) return 'never: exception clauses (Wide=0)';
  if (b.cls === 'Y') return 'never: may yield (class Y)';
  if (b.cls === 'D') return 'never: delegate Invoke, may yield (class D)';
  if (b.ins > 3000) return 'never: too many positions';
  if (b.retVt && !ship.lrv) return 'interpreted: ret.vt exit (LazyRetVt=0)';
  if (b.longest < 8 && b.ins < 4 * (b.splits + 1)) return 'interpreted: call-bound (runs < 8 IL ops)';
  return 'warm';
}
// JitCompile's bound for one body (Direct=1, Count=0): 768 bytes a position + 2 a mint word + 512; positions ~ IL instructions,
// mint words ~ 2.5 a position [inferred from the region figures of docs/537 §30: ~1.7 KB a method on average, bound >> real]
export const boundBytes = (ins: number) => 768 * ins + 2 * Math.ceil(2.5 * ins) + 512;

type Row = { key: string; size: number; sha: string; at: number; dll: string };
export function rowLine(r: { key: string; size: number; sha: string }) { return `    {"${r.key}", ${r.size}, {${r.sha.match(/../g)!.map(h => '0x' + h).join(', ')}}},`; }
export function header(exact: Row[], norm: { key: string; size: number; sha: string }[], note: string): string {
  const table = (name: string, rs: { key: string; size: number; sha: string }[]) => [`static const JitRow ${name}s[] = {`, ...(rs.length ? rs.map(rowLine) : ['    {"", 0, {0}},']), '};',
    `static const int ${name}N = ${rs.length ? `(int)(sizeof(${name}s) / sizeof(${name}s[0]))` : '0'};`];
  return [`// Generated by node tools/jit-cloudwarm.ts census --emit (docs/396): ${note}. Names, sizes and hashes only.`,
    '// [MonoJit] CloudWarm=1: the clouding-path rows, exact IL SHA-256 (EA bodies and ours as built)', ...table('kJitCwRow', exact),
    '// the token-normalized hashes (monojit-norm.h, form jn1) of the same bodies: a Ts3Fixes rebuild renumbers tokens, an unchanged body still matches', ...table('kJitCwNormRow', norm), ''].join('\r\n');
}
// "Ns.Type+Nested::Name(params)" -> the game's JitMethodName key "Type.Name" (a nested type: its own name only)
export function keyOf(id: string): string {
  const [t, rest] = id.split('::');
  const cls = t.split('+').pop()!.split('.').pop()!;
  return `${cls}.${rest.split('(')[0].replace(/`\d+$/, '')}`;
}
// method and nested-class names a C# file declares (good enough for roots: a name declared in a clouding file)
export function declared(src: string): { methods: Set<string>; classes: Set<string> } {
  const methods = new Set<string>(), classes = new Set<string>();
  for (const m of src.matchAll(/\b(?:class|struct)\s+(\w+)/g)) classes.add(m[1]);
  for (const m of src.matchAll(/^\s*(?:(?:public|private|internal|protected|static|override|virtual|sealed|unsafe|extern|new)\s+)+[\w<>\[\],. ]+?\s(\w+)\s*(?:<[^>]*>)?\s*\(/gm)) methods.add(m[1]);
  return { methods, classes };
}
function shipRows(table = 'kJitRow'): Map<string, Set<string>> {  // key -> sha set of one monojit-list.h table (kJitRows: the ship list)
  const h = readFileSync(join(ROOT, SHIP_ROWS), 'utf8'), out = new Map<string, Set<string>>();
  const t = h.slice(h.indexOf(`${table}s[]`), h.indexOf(`${table}N`));
  for (const m of t.matchAll(/\{"([^"]+)", (\d+), \{([^}]+)\}\}/g)) {
    const sha = m[3].split(',').map(s => s.trim().slice(2)).join('');
    out.set(m[1], (out.get(m[1]) ?? new Set()).add(sha));
  }
  return out;
}

// --refresh. A row carries only Type.Name, size and hash, so the signatures come from the last census csv (key + IL bytes).
// A (key, size) group is refreshed only when every signature behind it resolves and yields as many distinct bodies as it had rows.
export type Old = { key: string; size: number; sha: string };
export function refreshRows<T extends Old>(old: Old[], ids: (key: string, size: number) => string[], now: (id: string) => T | string) {
  const groups = new Map<string, Old[]>(), rows: Old[] = [], kept: string[] = [], done = new Map<string, T>();
  for (const r of old) groups.set(`${r.key} ${r.size}`, [...(groups.get(`${r.key} ${r.size}`) ?? []), r]);
  let fresh = 0, same = 0;
  for (const g of groups.values()) {
    const found = ids(g[0].key, g[0].size).map(id => [id, now(id)] as const), bad = found.filter(([, n]) => typeof n === 'string');
    const next = found.map(([, n]) => n as T).filter((n, i, a) => a.findIndex(x => x.sha === n.sha && x.size === n.size) === i);
    const why = !found.length ? 'no signature in the csv' : bad.length ? bad.map(([id, n]) => `${id}: ${n}`).join('; ') : next.length !== g.length ? `${g.length} row(s), ${next.length} bodies now` : '';
    if (why) { rows.push(...g); kept.push(`${g[0].key} ${g[0].size} x${g.length}: ${why}`); continue; }
    for (const n of next) { rows.push(n); if (g.some(r => r.sha === n.sha && r.size === n.size)) same++; else fresh++; }
    for (const [id, n] of found) done.set(id, n as T);
  }
  return { rows, kept, done, fresh, same };
}
export function tableRows(h: string, table: string): Old[] {
  const t = h.slice(h.indexOf(`${table}s[]`), h.indexOf(`${table}N`));
  return [...t.matchAll(/\{"([^"]+)", (\d+), \{([^}]+)\}\}/g)].map(m => ({ key: m[1], size: Number(m[2]), sha: m[3].split(',').map(x => x.trim().slice(2)).join('') }));
}

const csvLine = (r: any) => [r.side, r.key, r.id, r.ins, r.size, r.clauses ? 1 : 0, r.cls, r.today, r.warm, r.longest, r.splits, r.edges].map(x => JSON.stringify(String(x))).join(',');
function normOf(exact: Row[]) {
  const tool = resolve(ROOT, arg('--norm-tool', 'native/ts3native/out/selftest.exe')), norm: Row[] = [];
  const dllPath = (n: string) => n === 'Ts3Fixes' ? join(resolve(arg('--mods')), 'Ts3Fixes.dll') : join(resolve(ROOT, arg('--asm', 'game-copy/assemblies')), `${n}.dll`);
  let noNorm = 0;
  for (const dll of [...new Set(exact.map(r => r.dll))]) {
    const mine = exact.filter(r => r.dll === dll), byAt = new Map(mine.map(r => [r.at, r]));
    for (let s = 0; s < mine.length; s += 200) {
      const o = execFileSync(tool, ['--jitnorm', dllPath(dll), ...mine.slice(s, s + 200).map(r => r.at.toString(16))], { windowsHide: true, encoding: 'utf8', timeout: 120000 });
      for (const l of o.split(/\r?\n/)) {
        const m = /^([0-9a-f]+) (\d+) ([0-9a-f]{64}|-)$/.exec(l.trim()), r = m ? byAt.get(parseInt(m[1], 16)) : undefined;
        if (!m || !r) continue;
        if (+m[2] !== r.size) throw new Error(`--jitnorm: ${r.key}: size ${m[2]}, the IL has ${r.size}`);
        if (m[3] === '-') noNorm++; else norm.push({ key: r.key, size: r.size, sha: m[3], at: r.at, dll: r.dll });
      }
    }
  }
  return { norm, noNorm };
}

function refresh(rowOf: (i: number) => any, ix: Index) {
  const out = resolve(ROOT, arg('--emit')), csvPath = resolve(ROOT, arg('--csv', 'docs/data/jit-cloudwarm.csv')), h = readFileSync(out, 'utf8');
  const csv = readFileSync(csvPath, 'utf8').split(/\r?\n/), cells = (l: string) => JSON.parse(`[${l}]`) as string[];
  const old = csv.slice(1).filter(Boolean).map(cells);
  const ids = (key: string, size: number) => [...new Set(old.filter(c => c[8] === 'warm' && c[1] === key && Number(c[4]) === size).map(c => c[2]))];
  const at = new Map<string, number[]>();
  ix.methods.forEach((m, i) => { if (m.a >= 0) at.set(m.k, [...(at.get(m.k) ?? []), i]); });
  const now = (id: string) => {
    const rs = (at.get(id) ?? []).map(rowOf).filter(Boolean);
    if (!rs.length) return 'method gone';
    if (new Set(rs.map(r => r.sha)).size > 1) return 'two different bodies under one id';
    return rs[0].warm === 'warm' || rs[0].warm === 'listed already' ? rs[0] : `no longer admitted (${rs[0].warm})`;
  };
  const exact = refreshRows(tableRows(h, 'kJitCwRow'), ids, now);
  const byKey = new Map<string, any>();
  const hashed = new Map(normOf([...exact.done.values()]).norm.map(n => [`${n.dll} ${n.at}`, n]));
  for (const [id, r] of exact.done) byKey.set(id, hashed.get(`${r.dll} ${r.at}`));
  const oldNorm = tableRows(h, 'kJitCwNormRow');
  const nr = refreshRows(oldNorm, ids, id => {
    if (!exact.done.has(id)) return 'exact row not refreshed';
    return byKey.get(id) ?? 'no normalized hash';
  });
  const note = /census --emit \(docs\/396\): (.*?)\. Names/.exec(h)![1];
  writeFileSync(out, header(exact.rows as Row[], nr.rows, note));
  writeFileSync(csvPath, csv.map(l => { const r = l && l !== csv[0] ? exact.done.get(cells(l)[2]) : undefined; return r ? csvLine({ ...r, today: cells(l)[7], warm: cells(l)[8] }) : l; }).join('\n'));
  console.log(`refresh exact: ${exact.rows.length} rows: ${exact.fresh} new hash, ${exact.same} same, ${exact.rows.length - exact.fresh - exact.same} left unchanged`);
  for (const k of exact.kept) console.log('  kept ' + k);
  console.log(`refresh normalized: ${nr.rows.length} rows: ${nr.fresh} new hash, ${nr.same} same, ${nr.rows.length - nr.fresh - nr.same} left unchanged`);
  for (const k of nr.kept) console.log('  kept norm ' + k);
}

function census() {
  const ix: Index = JSON.parse(readFileSync(arg('--index'), 'utf8'));
  const srcDir = resolve(ROOT, arg('--src', 'mods/ts3fixes/src')), eaDepth = Number(arg('--ea-depth', '2'));
  const ourAsm = ix.asms.findIndex(a => a.name === 'Ts3Fixes');
  if (ourAsm < 0) throw new Error('the index has no Ts3Fixes: build it with --mods <dir with Ts3Fixes.dll>');
  const decl = { methods: new Set<string>(), classes: new Set<string>() };
  const files = readdirSync(srcDir).filter(f => OUR_FILES.test(f));
  for (const f of files) { const d = declared(readFileSync(join(srcDir, f), 'utf8')); d.methods.forEach(x => decl.methods.add(x)); d.classes.forEach(x => decl.classes.add(x)); }
  const N = ix.methods.length, ics = icVerdicts();
  // yield classes over the whole index, as tools/compile-candidates.ts (reverse flood from own YIELD tags; delegate Invoke = D)
  const seedY = new Set<number>(), seedD = new Set<number>(), rev: number[][] = Array.from({ length: N }, () => []);
  for (let i = 0; i < N; i++) {
    const r = ix.methods[i];
    if (ownTags(ix, i, ics).some(([t]) => t === 'YIELD')) seedY.add(i);
    for (let k = 0; k < r.c.length; k += 2) {
      const t = r.c[k], kind = ix.kinds[r.c[k + 1]];
      if (kind === 'dlg') continue;
      if (kind === 'dinv') seedD.add(i);
      rev[t].push(i);
      if (kind === 'virt' || kind === 'iface' || kind === 'cons') for (const o of virtualTargets(t).ea) rev[o].push(i);
    }
  }
  const flood = (seed: Set<number>, skip: Set<number>) => { const out = new Set<number>(), q = [...seed].filter(x => !skip.has(x)); q.forEach(x => out.add(x)); while (q.length) for (const p of rev[q.pop()!]) if (!out.has(p) && !skip.has(p)) out.add(p), q.push(p); return out; };
  const Y = flood(seedY, new Set()), D = flood(seedD, Y);
  // roots and the path: every Ts3Fixes method reached from our roots, EA methods up to eaDepth calls past our code or an EA root
  const isOurs = (i: number) => ix.methods[i].a === ourAsm;
  const ourRoot = (k: string) => { const [t, rest] = k.split('::'); const name = rest.split('(')[0]; const segs = t.split(/[.+]/); return segs.some(s => decl.classes.has(s) && s !== 'Fixes') || (segs.at(-1) === 'Fixes' && decl.methods.has(name)); };
  const dist = new Map<number, number>(); let q: number[] = [];
  ix.methods.forEach((r, i) => { if (r.a >= 0 && ((isOurs(i) && ourRoot(r.k)) || (!isOurs(i) && EA_ROOTS.test(r.k)))) dist.set(i, isOurs(i) ? 0 : 1), q.push(i); });
  const roots = { ours: q.filter(isOurs).length, ea: q.filter(i => !isOurs(i)).length };
  const follow = new Set(['call', 'cv', 'newobj', 'ifaceN', 'cons', 'virt', 'iface']);
  const edgesIn = new Map<number, number>();  // static call edges from a path method into this method
  while (q.length) {
    const next: number[] = [];
    for (const n of q) {
      const c = ix.methods[n].c, dn = dist.get(n)!;
      for (let k = 0; k < c.length; k += 2) {
        if (!follow.has(ix.kinds[c[k + 1]])) continue;
        const t = c[k];
        edgesIn.set(t, (edgesIn.get(t) ?? 0) + 1);
        const dt = isOurs(t) ? 0 : dn + 1;
        if (ix.methods[t].a < 0 || dist.has(t) || dt > eaDepth) continue;
        dist.set(t, dt), next.push(t);
      }
    }
    q = next;
  }
  const bound = binderSigs(readFileSync(join(ROOT, 'docs/data/binder-bodies.csv'), 'utf8')), sh = shipOf(readFileSync(join(ROOT, 'native/ts3native/ts3native.ini'), 'utf8'));
  const ship = new Map<string, Set<string>>();
  for (const t of sh.tables) for (const [k, v] of shipRows(t)) ship.set(k, new Set([...(ship.get(k) ?? []), ...v]));
  const owned = new Set(['kJitRow', 'kJitYRow', 'kJitYbRow', 'kJitYbcRow', 'kJitLrvRow'].flatMap(t => [...shipRows(t).keys()]));  // a key on any table: the game's key check is by name, so a warm overload would reroute that table's bodies
  type Out = { side: string; key: string; id: string; ins: number; size: number; sha: string; clauses: boolean; cls: string; today: string; warm: string; longest: number; splits: number; edges: number; at: number; dll: string };
  const rows: Out[] = []; let noBody = 0;
  const rowOf = (i: number): Out | undefined => {
    const m = methodAt(i);
    if (!m || m.id !== ix.methods[i].k) throw new Error(`index and assemblies disagree at ${i}: rebuild the index with the same --asm / --mods`);
    if (!m.rva || ix.methods[i].ic) return;
    const p = rva(m.asm, m.rva), il = ilCode(m.asm.buf, p), r = ilRuns(il), sha = createHash('sha256').update(il).digest('hex'), key = keyOf(m.id);
    const b: Body = { ins: decodeAll(il, 0, il.length).ins.length, splits: r.splits, longest: r.longest, clauses: hasClauses(m.asm.buf, p), cls: Y.has(i) ? 'Y' : D.has(i) ? 'D' : 'N', binder: bound.has(m.id), cctor: m.name === '.cctor',
      bcl: BCL.has(m.asm.name), owned: owned.has(key), retVt: KNOWN_VT.test(m.ret) };
    const listed = ship.get(key);
    const today = listed?.has(sha) ? 'first call (listed)' : listed ? 'never: IL hash not known' : 'never: not listed';
    return { side: isOurs(i) ? 'ours' : 'ea', key, id: m.id, ins: b.ins, size: il.length, sha, clauses: b.clauses, cls: b.cls, today, warm: today.startsWith('first') ? 'listed already' : warmVerdict(b, sh), longest: r.longest, splits: r.splits, edges: edgesIn.get(i) ?? 0, at: p, dll: m.asm.name };
  };
  for (const [i] of dist) { const r = rowOf(i); if (r) rows.push(r); else noBody++; }
  if (argv.includes('--refresh')) return refresh(rowOf, ix);
  rows.sort((a, b) => a.side.localeCompare(b.side) || a.id.localeCompare(b.id));
  const csv = ['side,key,id,il_ins,il_bytes,clauses,class,today,warm,longest_run,splits,path_edges_in', ...rows.filter(r => argv.includes('--csv-all') || r.warm === 'warm' || r.warm === 'listed already').map(csvLine)];
  writeFileSync(resolve(ROOT, arg('--csv', 'docs/data/jit-cloudwarm.csv')), csv.join('\n') + '\n');
  // summary
  const by = (f: (r: Out) => string) => { const m = new Map<string, number>(); for (const r of rows) m.set(f(r), (m.get(f(r)) ?? 0) + 1); return [...m].sort((a, b) => b[1] - a[1]).map(([k, v]) => `  ${String(v).padStart(6)}  ${k}`).join('\n'); };
  const warm = rows.filter(r => r.warm === 'warm'), listed = rows.filter(r => r.today.startsWith('first'));
  const sum = (rs: Out[], f: (r: Out) => number) => rs.reduce((s, r) => s + f(r), 0);
  console.log(`roots: ${roots.ours} ours (${files.length} files), ${roots.ea} EA; path methods with IL ${rows.length} (${rows.filter(r => r.side === 'ours').length} ours, ${rows.filter(r => r.side === 'ea').length} EA), ${noBody} without IL (icall, abstract)`);
  console.log(`ship settings: Wide=${+sh.wide}, LazyRetVt rows ${+sh.lrv}, tables ${sh.tables.join(' ')}`);
  console.log(`today (ship settings):\n${by(r => `${r.side} ${r.today}`)}`);
  console.log(`CloudWarm=1:\n${by(r => `${r.side} ${r.warm}`)}`);
  console.log(`warm rows ${warm.length} (${warm.filter(r => r.side === 'ours').length} ours), IL ins ${sum(warm, r => r.ins)}, path call edges into them ${sum(warm, r => r.edges)} (listed today: ${listed.length} methods, ${sum(listed, r => r.edges)} edges); compile bound ${(sum(warm, r => boundBytes(r.ins)) / 1024).toFixed(0)} KB (largest body ${(Math.max(0, ...warm.map(r => boundBytes(r.ins))) / 1024).toFixed(0)} KB)`);
  const out = arg('--emit');
  if (!out) return;
  const exact: Row[] = warm.map(r => ({ key: r.key, size: r.size, sha: r.sha, at: r.at, dll: r.dll })).filter((r, i, a) => a.findIndex(x => x.key === r.key && x.sha === r.sha) === i);
  const { norm, noNorm } = normOf(exact);
  const normU = norm.filter((r, i, a) => a.findIndex(x => x.key === r.key && x.sha === r.sha) === i);
  writeFileSync(resolve(ROOT, out), header(exact, normU, `${exact.length} bodies (${exact.filter(r => r.dll === 'Ts3Fixes').length} Ts3Fixes), ${normU.length} normalized (${noNorm} without one)`));
  console.log(`wrote ${out}: ${exact.length} exact rows, ${normU.length} normalized rows, ${noNorm} bodies without a normalized hash`);
}

function selfCheck() {
  let fails = 0; const ok = (c: boolean, m: string) => { if (!c) { fails++; console.log('FAIL ' + m); } };
  const b: Body = { ins: 40, splits: 3, longest: 12, clauses: false, cls: 'N', binder: false, cctor: false };
  ok(warmVerdict(b) === 'warm', 'a plain N body is warm');
  const w0: Ship = { wide: false, lrv: false, tables: [] };
  ok(warmVerdict({ ...b, clauses: true }, w0).includes('clauses') && warmVerdict({ ...b, clauses: true }) === 'warm', 'clauses: refused with Wide=0 only');
  ok(warmVerdict({ ...b, cls: 'Y' }).includes('class Y'), 'Y refused');
  ok(warmVerdict({ ...b, cls: 'D' }).includes('class D'), 'D refused');
  ok(warmVerdict({ ...b, binder: true }).includes('native body'), 'binder refused');
  ok(warmVerdict({ ...b, ins: 3001 }).includes('positions'), 'size refused');
  ok(warmVerdict({ ...b, longest: 3, ins: 10, splits: 4 }).includes('call-bound'), 'call-bound stays interpreted');
  ok(warmVerdict({ ...b, longest: 3, ins: 30, splits: 4 }) === 'warm', 'short runs but many ops between few calls: warm');
  ok(warmVerdict({ ...b, name: 1, cctor: true } as Body).includes('.cctor'), '.cctor refused');
  ok(warmVerdict({ ...b, bcl: true }).includes('BCL'), 'BCL left to the general list');
  ok(warmVerdict({ ...b, owned: true }).includes('another'), 'rows of other switches left alone');
  ok(warmVerdict({ ...b, retVt: true }, w0).includes('ret.vt') && warmVerdict({ ...b, retVt: true }) === 'warm', 'ret.vt: interpreted with LazyRetVt=0 only');
  const s1 = shipOf('[A]\nx=1\n[MonoJit]\nWide=1\nDirect=1\nNewVt=1\nVtOps=1\nLazyRetVt=1\nYieldBodies=1\nYieldBodiesClauses=0\nYRows=0\n[B]\nWide=0\n');
  ok(s1.wide && s1.lrv && s1.tables.join() === 'kJitRow,kJitYbRow,kJitLrvRow', 'shipOf: the [MonoJit] section only');
  const s0 = shipOf('[MonoJit]\r\nWide=0\r\nLazyRetVt=1\r\nDirect=0\r\n');
  ok(!s0.wide && !s0.lrv && s0.tables.join() === 'kJitRow', 'shipOf: LazyRetVt needs Direct, NewVt, VtOps; CRLF; last section');
  ok(!shipOf('[A]\nWide=1\n[MonoJit]\nDirect=1\n').wide, 'shipOf: Wide of another section');
  for (const k of ['Direct', 'NewVt', 'VtOps']) ok(!shipOf('[MonoJit]\n' + ['LazyRetVt', 'Direct', 'NewVt', 'VtOps'].filter(x => x !== k).map(x => x + '=1\n').join('')).lrv, 'shipOf: LazyRetVt needs ' + k);
  ok(KNOWN_VT.test('Sims3.SimIFace.Vector3') && KNOWN_VT.test('System.Collections.Generic.List`1+Enumerator<T>') && !KNOWN_VT.test('Sims3.SimIFace.Vector3[]') && !KNOWN_VT.test('System.String'), 'KNOWN_VT');
  ok(keyOf('Ts3Fixes.Fixes::CloudedFoo(int)') === 'Fixes.CloudedFoo', 'key of a Fixes method');
  ok(keyOf('Ts3Fixes.Fixes+SpiWant::.ctor()') === 'SpiWant..ctor', 'key of a nested type: its own name');
  ok(keyOf('System.Collections.Generic.List`1::get_Count()') === 'List`1.get_Count', 'generic type keeps its arity');
  ok(keyOf('A.B::M`1(int)') === 'B.M', 'generic method drops its arity');
  const d = declared('public static partial class Fixes {\n  class SpiWant { }\n  static bool CloudedPageIn(ulong id) {\n  internal static List<int> Pick<T>(T x) {\n  if (Foo(1)) return;\n');
  ok(d.classes.has('SpiWant') && d.classes.has('Fixes') && d.methods.has('CloudedPageIn') && d.methods.has('Pick') && !d.methods.has('Foo'), 'declared: classes and methods, not calls');
  ok(OUR_FILES.test('CloudedSliced.cs') && OUR_FILES.test('UnloadDesimCore.cs') && !OUR_FILES.test('Fixes.cs'), 'OUR_FILES');
  ok(EA_ROOTS.test('Sims3.Gameplay.Core.LotManager::GetLot(ulong)') && EA_ROOTS.test('Sims3.Gameplay.Objects.Foo::OnStartup()') && EA_ROOTS.test('Sims3.Gameplay.Core.Lot::OnLoad()')
    && !EA_ROOTS.test('Sims3.Gameplay.Core.Lot::GetSims()') && !EA_ROOTS.test('Sims3.Gameplay.Objects.Foo::OnStartupHelper()'), 'EA_ROOTS');
  const h = header([{ key: 'Fixes.A', size: 2, sha: 'ab'.repeat(32), at: 0, dll: 'x' }], [], 'n');
  ok(h.includes('kJitCwRows[] = {\r\n    {"Fixes.A", 2, {0xab,') && h.includes('kJitCwNormRows[] = {\r\n    {"", 0, {0}},') && h.includes('kJitCwNormRowN = 0;'), 'header: rows and an empty table');
  ok(boundBytes(10) === 768 * 10 + 50 + 512, 'bound');
  const old = [{ key: 'A.a', size: 2, sha: 'o1' }, { key: 'A.b', size: 4, sha: 'o2' }, { key: 'A.c', size: 6, sha: 'o3' }];
  const rf = refreshRows(old, k => k === 'A.c' ? [] : k === 'A.b' ? ['b(int)', 'b(long)'] : ['a()'], id => id === 'a()' ? { key: 'A.a', size: 3, sha: 'n1' } : { key: 'A.b', size: 4, sha: id });
  ok(rf.rows.map(r => r.sha).join() === 'n1,o2,o3' && rf.fresh === 1 && rf.kept.length === 2, 'refresh: new hash; an ambiguous overload and an unknown row stay; no row added');
  ok(/A\.c 6 x1: no signature in the csv/.test(rf.kept.join('|')), 'refresh: the unknown row says why');
  const rb = refreshRows([old[0]], () => ['a()'], () => 'method gone');
  ok(rb.rows.map(r => r.sha).join() === 'o1' && rb.kept[0].endsWith('a(): method gone') && !rb.done.size, 'refresh: a bad signature keeps the old row');
  console.log(fails ? `${fails} FAIL` : 'jit-cloudwarm self-check: all passed');
  process.exitCode = fails ? 1 : 0;
}

if (process.argv[1] && /jit-cloudwarm\.ts$/.test(process.argv[1])) {
  if (argv.includes('--self-check')) selfCheck();
  else if (argv[0] === 'census') census();
  else { console.log('usage: node tools/jit-cloudwarm.ts census --index <cg>/index.json --mods <dir> [...] | --self-check'); process.exitCode = 2; }
}
