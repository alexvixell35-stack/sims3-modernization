// Reads the script state (OBJS, type 0x06B981ED) of a save COPY record by record (docs/1005 section 8) and reports how many lots parse.
//   node tools/save-objs.ts <folder-or-.nhd> [...]      reads only
// A record parses when its bytes are consumed exactly up to the next record's start and every index in it is in range.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync, statSync } from 'node:fs';
import { join } from 'node:path';
import { readIndex, refpack } from './extract-assemblies.ts';

export const T_OBJS = 0x06b981ed;
export const TAG = { Null: 0, Ref: 1, Bool: 2, Byte: 3, Char: 4, DateTime: 5, Decimal: 6, Double: 7, I16: 8, I32: 9, I64: 10, I8: 11, Single: 12, U16: 13, U32: 14, U64: 15,
  Object: 16, Array: 17, Type0: 18, Broken: 19, External: 20, BrokenEnum: 21, Protected: 22, Enum: 23, Method: 24, Key: 25, Type1: 26 };
const SIZE: Record<number, number> = { 0: 0, 2: 1, 3: 1, 5: 8, 6: 16, 7: 8, 8: 2, 9: 4, 10: 8, 11: 1, 12: 4, 13: 2, 14: 4, 15: 8 };
const PRIM: Record<string, number> = { Boolean: 2, Byte: 3, Char: 4, DateTime: 5, Decimal: 6, Double: 7, Int16: 8, Int32: 9, Int64: 10, SByte: 11, Single: 12, UInt16: 13, UInt32: 14, UInt64: 15 };

export type Type = { name: string; args: Type[] };
export type Cls = { name: string; type: Type; fields: { name: string; code: number }[] | null };
export type Objs = { o: Buffer; classes: Cls[]; n: number; off: (i: number) => number; offTab: number; keys: number };
export const show = (t: Type): string => t.args.length ? `${t.name}<${t.args.map(show).join(',')}>` : t.name;

export function openObjs(o: Buffer): Objs {
  if (o.readInt32LE(0) !== 1280 || o.readInt32LE(4) !== 0x534a424f + 0 && o.toString('latin1', 4, 8) !== 'OBJS') throw new Error('not OBJS 1280');
  const nc = o.readInt32LE(8), n = o.readInt32LE(12), ct = o.readInt32LE(16), offTab = o.readInt32LE(20), kt = o.readInt32LE(24);
  let p = ct;
  const vu = () => { let v = 0, b; do { b = o[p++]; v = v * 128 + (b & 127); } while (b & 128); return v; };
  const str = () => { let v = 0, s = 0, b; do { b = o[p++]; v |= (b & 127) << s; s += 7; } while (b & 128); p += v; return o.toString('utf8', p - v, p); };
  const type = (): Type => {
    const b = o[p++];
    if (b === 0 || b === 4) { const s = str(); return { name: b ? s + '+<>' : s, args: [] }; }
    if (b === 1 || b === 2 || b === 3 || (b & 0xf0) === 16) return { name: '[]', args: [type()] };
    if ((b & 0xf0) === 32) { const d = type(); return { name: d.name, args: Array.from({ length: (b & 15) + 1 }, type) }; }
    throw new Error(`type byte ${b} at ${p}`);
  };
  const classes: Cls[] = [];
  for (let i = 0; i < nc; i++) {
    const t = type(); let nf = vu(); if (nf === 127) nf = -1;
    classes.push({ name: show(t), type: t, fields: nf < 0 ? null : Array.from({ length: nf }, () => ({ name: str(), code: o[p++] })) });
  }
  if (p !== kt) throw new Error(`class table ends at ${p}, key table at ${kt}`);
  const keys = o.readInt32LE(kt);
  if (kt + 4 + keys * 16 !== o.length) throw new Error(`key table ends at ${kt + 4 + keys * 16} of ${o.length}`);
  return { o, classes, n, off: i => i === n ? offTab : o.readInt32LE(offTab + 4 * i), offTab, keys };
}

export type Site = { at: number; kind: 'ref' | 'cls' | 'vcls' | 'key' | 'native' | 'len'; v: number; big?: true };
class Bad extends Error {}

// the index sites of record i; throws Bad with the reason
export function parseRecord(S: Objs, i: number): Site[] {
  const { o, classes } = S; const end = S.off(i + 1); let p = S.off(i); const sites: Site[] = [];
  const need = (k: number) => { if (k < 0 || p + k > end) throw new Bad('overrun'); };
  const i32 = () => { need(4); p += 4; return o.readInt32LE(p - 4); };
  const ref = () => { const v = i32(); if (v < 0 || v > S.n) throw new Bad('ref range'); sites.push({ at: p - 4, kind: 'ref', v }); return v; };
  const vu = () => { let v = 0, b; do { need(1); b = o[p++]; v = v * 128 + (b & 127); } while (b & 128); return v; };
  const str = () => { let v = 0, s = 0, b; do { need(1); b = o[p++]; v |= (b & 127) << s; s += 7; } while (b & 128 && s < 28); need(v); p += v; };
  const cls = (v: number) => { const c = classes[v]; if (!c) throw new Bad('class range'); return c; };
  const vcls = () => { const at = p, v = vu(); cls(v); sites.push({ at, kind: 'vcls', v }); return v; };
  // static type of a List / Dictionary argument: the field code WriteField used
  const argCode = (t: Type): number => {
    const s = t.name.replace(/^System\./, '');
    if (s !== t.name && PRIM[s]) return PRIM[s];
    if (t.name === 'Sims3.SimIFace.ResourceKey') return TAG.Key;
    if (t.name === 'System.Type') return TAG.Type1;
    return TAG.Ref; // or Enum, see dict
  };
  const field = (code: number, depth: number): void => {
    if (depth > 40) throw new Bad('depth');
    if (SIZE[code] !== undefined) { need(SIZE[code]); p += SIZE[code]; return; }
    switch (code) {
      case TAG.Char: { need(1); const b = o[p]; p += b < 0x80 ? 1 : b < 0xe0 ? 2 : 3; need(0); return; }
      case TAG.Ref: ref(); return;
      case TAG.Object: object(depth); return;
      case TAG.Array: {
        const k = i32(); let c = elem();
        if (c === TAG.Array || c === TAG.Object) c = TAG.Ref;
        if (k < 0 || k > end - p && c !== 0) throw new Bad('array length');
        for (let j = 0; j < k; j++) field(c, depth + 1);
        return;
      }
      case TAG.Type0: vcls(); return;
      case TAG.Type1: { const at = p, v = vu(); if (v) { cls(v - 1); sites.push({ at, kind: 'vcls', v: v - 1, big: true }); } return; }
      case TAG.Protected: { const at = p, k = vu(); sites.push({ at, kind: 'len', v: k }); if (k === 0xffffffff || k > 0x7fffffff) return; const q = p + k; need(k); const from = sites.length; object(depth + 1); if (p !== q) throw new Bad('protected length ' + (sites[from] ? classes[sites[from].v].name : '')); return; }
      case TAG.Enum: { vcls(); need(1); const c = o[p++]; if (!(c === 3 || c >= 8 && c <= 11 || c >= 13 && c <= 15)) throw new Bad('enum code'); field(c, depth + 1); return; }
      case TAG.Method: { if (ref()) { ref(); ref(); ref(); } return; }
      case TAG.Key: { const v = i32(); if (v < 0 || v >= S.keys) throw new Bad('key range'); sites.push({ at: p - 4, kind: 'key', v }); return; }
      default: throw new Bad(`code ${code}`);
    }
  };
  const elem = (): number => {
    need(1); const c = o[p++];
    if (c === TAG.Object) { const v = i32(); cls(v); sites.push({ at: p - 4, kind: 'cls', v }); }
    else if (c === TAG.Enum) vcls();
    else if (c === TAG.Array) elem();
    else if (c > 26 || c === TAG.BrokenEnum) throw new Bad(`element code ${c}`);
    return c;
  };
  const mapOf = (c: Cls, depth: number) => {
    // An enum argument is written as {class index, code, value}, a class or struct argument as a reference; the table does not say
    // which, so every reading is tried and exactly one must consume the record.
    const start = p, mark = sites.length, args = c.type.args.map(argCode); let hit = -1;
    const read = (m: number) => {
      p = start; sites.length = mark;
      const k = vu();
      for (let j = 0; j < k; j++) args.forEach((code, x) => {
        const en = m >> x & 1, at = sites.length;
        field(en ? TAG.Enum : code, depth + 1);
        if (en && classes[sites[at].v].name !== show(c.type.args[x])) throw new Bad('enum class');
      });
      if (p !== end) throw new Bad('map length');
      return k;
    };
    let err: unknown;
    for (let m = 0; m < 4; m++) {
      if (args.some((code, x) => m >> x & 1 && code !== TAG.Ref)) continue;
      try { const k = read(m); if (hit >= 0) throw new Error('map read two ways'); hit = m; if (!k) return; }
      catch (e) { if (!(e instanceof Bad)) throw new Bad(e.message); err = e; }
    }
    if (hit < 0) throw err;
    read(hit);
  };
  const object = (depth: number): void => {
    const v = i32(), c = cls(v); sites.push({ at: p - 4, kind: 'cls', v });
    const g = c.type.args.length ? c.type.name : c.name;
    switch (g) {
      case 'System.Collections.Generic.List`1': case 'System.Collections.Generic.Stack`1': case 'System.Collections.Generic.Queue`1': case 'System.Collections.ArrayList': ref(); return;
      case 'System.Collections.Generic.Dictionary`2': case 'System.Collections.Generic.SortedList`2': mapOf(c, depth); return;
      case 'System.Collections.Hashtable': { const k = vu(); for (let j = 0; j < k; j++) { ref(); ref(); } return; }
      case 'System.String': str(); return;
      case 'ScriptCore.ScriptObjectGroup': need(8); p += 8; ref(); return;
      case 'ScriptCore.Simulator': case 'ScriptCore.SACS': case 'Sims3.Gameplay.Core.Terrain': case 'Sims3.Gameplay.CAS.CASLogic': return;
      case 'Sims3.SimIFace.PersistStatic': ref(); return;
      case 'Sims3.SimIFace.PersistStatic+PersistVariable': ref(); str(); ref(); return;
      case 'Sims3.Gameplay.Core.Lot': case 'Sims3.Gameplay.Core.WorldLot': need(8); p += 8; return;
      case 'Sims3.Gameplay.Utilities.SimClockUtils': need(8); p += 8; return;
      case 'Sims3.Gameplay.Utilities.AlarmManager': if (i32() < 3) throw new Bad('alarm version'); p += 4; need(0); ref(); return;
      case 'Sims3.SimIFace.StateMachineClient+DriverHandleWrapper': p += 4; sites.push({ at: p, kind: 'native', v: i32() }); return;
      case 'ScriptCore.RouteHandleWrapper': p += 2; sites.push({ at: p, kind: 'native', v: i32() }); return;
      case 'Sims3.Gameplay.Socializing.SocialRule': p += 2; str(); str(); p += 5; str(); return;
      case 'Sims3.Gameplay.CAS.CASSupernaturalData': p += 8; need(0); return;
      // CASSupernaturalData subclasses write numbers and strings only
      case 'Sims3.Gameplay.CAS.CASFairyData': case 'Sims3.Gameplay.CAS.CASGhostData': case 'Sims3.Gameplay.CAS.CASMermaidData': case 'Sims3.Gameplay.CAS.CASPlantSimData': case 'Sims3.Gameplay.CAS.CASRobotData': p = end; return;
      case 'Sims3.Gameplay.CAS.OutfitCategoryMap': { const k = i32(); need(20 * k); p += 20 * k; return; }
      case 'ScriptCore.TaskStateCollection': p = end; return; // last record, never moved
    }
    if (c.fields?.length) { for (const f of c.fields) field(f.code, depth + 1); return; }
    if (p === end) return;
    // no fields but bytes follow: a delegate = count, then {target, method} pairs whose method must be a method record
    const k = vu();
    if (end - p < 8 * k || k < 1) throw new Bad('formatter ' + c.name);
    for (let j = 0; j < k; j++) { ref(); const m = ref(); if (m && o[S.off(m - 1)] !== TAG.Method) throw new Bad('formatter ' + c.name); }
  };
  need(1); const tag = o[p++];
  if (tag === TAG.External) { const c = cls(vcls()); if (!/RcToken$/.test(c.name)) throw new Bad('external ' + c.name); need(12); p += 12; str(); str(); str(); }
  else field(tag, 0);
  if (p !== end) { const c = tag === TAG.Object ? classes[o.readInt32LE(S.off(i) + 1)]?.name : `tag ${tag}`; throw new Bad(`length ${c} ${p - end}`); }
  return sites;
}

export type Report = { records: number; bad: number; lots: number; badLots: number; badGroups: number; reasons: Map<string, number>; nativeLots: number };
export function coverage(S: Objs): Report {
  const sites: (Site[] | null)[] = []; const reasons = new Map<string, number>(); let bad = 0; const groups: number[] = [];
  const gc = S.classes.findIndex(c => c.name === 'ScriptCore.ScriptObjectGroup');
  for (let i = 0; i < S.n; i++) {
    const a = S.off(i); if (S.off(i + 1) < a) throw new Error(`record ${i} goes backwards`);
    if (S.o[a] === TAG.Object && S.o.readInt32LE(a + 1) === gc) groups.push(i);
    try { sites.push(parseRecord(S, i)); }
    catch (e) { const c = S.o[a] === TAG.Object ? S.classes[S.o.readInt32LE(a + 1)]?.name : `tag ${S.o[a]}`; const m = `${(e as Error).message.replace(/ -?\d+$/, '')} | ${c}`; reasons.set(m, (reasons.get(m) ?? 0) + 1); bad++; sites.push(null); }
  }
  // owner of a record = the lot whose group or objects reach it first (the writer's own breadth-first order)
  const owner = new Int32Array(S.n).fill(-1); let g = -1;
  const lastRoot = groups.length ? groups[groups.length - 1] : -1;
  for (let i = groups[0] ?? S.n, k = 0; i <= lastRoot; i++) { if (groups[k] === i) g = k++; owner[i] = g; }
  for (let i = 0; i < S.n; i++) if (owner[i] >= 0) for (const s of sites[i] ?? []) if (s.kind === 'ref' && s.v && owner[s.v - 1] < 0) owner[s.v - 1] = owner[i];
  const badSet = new Set<number>(), native = new Set<number>(), badG = new Set<number>();
  for (let i = 0; i < S.n; i++) { if (owner[i] < 0) continue; if (!sites[i]) { badSet.add(owner[i]); if (groups.includes(i)) badG.add(owner[i]); } else if (sites[i]!.some(s => s.kind === 'native' && s.v >= 0)) native.add(owner[i]); }
  return { records: S.n, bad, lots: groups.length, badLots: badSet.size, badGroups: badG.size, reasons, nativeLots: native.size };
}
export function nhdObjs(path: string): Buffer {
  const pkg = readFileSync(path), e = readIndex(pkg).find(x => x.type === T_OBJS); if (!e) throw new Error('no OBJS');
  const raw = pkg.subarray(e.offset, e.offset + e.fileSize); return e.compressed === 0xffff ? refpack(raw) : raw;
}
// one class A { f : code } and one record of it, its 4-byte field = v
function selfCheck(): void {
  const objs = (code: number, v: number) => {
    const b = Buffer.alloc(56); // header 28, record 28..37, offset table 37, class table 41, key table 52
    [1280, 0x534a424f, 1, 1, 41, 37, 52].forEach((x, i) => b.writeInt32LE(x, 4 * i));
    b[28] = TAG.Object; b.writeInt32LE(0, 29); b.writeInt32LE(v, 33); b.writeInt32LE(28, 37);
    b.set([0, 4, 65, 65, 65, 65, 1, 2, 102, 102, code], 41); // type byte, name, field count, field name, code
    return openObjs(b);
  };
  const S = objs(TAG.I32, 7);
  assert.equal(S.classes[0].name, 'AAAA');
  assert.deepEqual(parseRecord(S, 0), [{ at: 29, kind: 'cls', v: 0 }]);
  assert.deepEqual(parseRecord(objs(TAG.Ref, 1), 0), [{ at: 29, kind: 'cls', v: 0 }, { at: 33, kind: 'ref', v: 1 }]);
  assert.throws(() => parseRecord(objs(TAG.Ref, 2), 0), /ref range/);
  assert.throws(() => parseRecord(objs(TAG.Double, 7), 0), /overrun/);
  assert.throws(() => parseRecord(objs(TAG.Bool, 7), 0), /length/);
  assert.throws(() => openObjs(Buffer.alloc(56)), /not OBJS/);
  console.log('save-objs self-check ok');
}
if (process.argv.includes('--self-check') && process.argv[1]?.endsWith('save-objs.ts')) selfCheck();
else if (process.argv[1]?.endsWith('save-objs.ts')) {
  let lots = 0, badLots = 0, fails = 0; const all = new Map<string, number>();
  for (const a of process.argv.slice(2)) for (const f of statSync(a).isDirectory() ? readdirSync(a).filter(x => x.endsWith('.nhd')).map(x => join(a, x)) : [a]) try {
    const r = coverage(openObjs(nhdObjs(f))); lots += r.lots; badLots += r.badLots;
    for (const [k, v] of r.reasons) all.set(k, (all.get(k) ?? 0) + v);
    console.log(`${f.split(/[\\/]/).slice(-2)[0]}: records ${r.records} bad ${r.bad} | lots ${r.lots} bad ${r.badLots} with live native handles ${r.nativeLots}`);
  } catch (e) { fails++; console.log(`${f.split(/[\\/]/).slice(-2)[0]}: ${(e as Error).message}`); }
  console.log(`total: lots ${lots} unparsable ${badLots} (${(100 * badLots / (lots || 1)).toFixed(1)}%), files not opened ${fails}`);
  for (const [k, v] of [...all].sort((x, y) => y[1] - x[1]).slice(0, +(process.env.TOP ?? 25))) console.log(`  ${v}  ${k.slice(0, 160)}`);
}
