#!/usr/bin/env node
// Independent reader for the offline save page merge (docs/1060): read only, shares no code with the merge tool.
// Format source: native/savemerge/verify.cpp. Usage: node tools/save-merge-reader.ts <save.nhd> <pages dir> <out dir> | --self-check
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

export const T_OBJS = 0x06b981ed, T_LOT = 0x4d1a5589, T_KEYS = 0x05ed1226, G_LOTKEYS = 0xf0b54d, T_ROUTING = 0x046a7235;
export const need = (ok: unknown, what: string): void => { if (!ok) throw new Error(what); };

function refpack(b: Buffer): Buffer {
  need(b[1] === 0xfb, 'refpack mark');
  const w = b[0]! >> 7 ? 4 : 3;
  let p = 2 + (b[0]! & 1 ? w : 0), size = 0, o = 0;
  for (let i = 0; i < w; i++) size = size * 256 + b[p++]!;
  need(size <= 1 << 28, 'refpack size');
  const out = Buffer.alloc(size);
  for (;;) {
    need(p < b.length, 'refpack input ends early');
    const a = b[p++]!;
    let lit: number, n = 0, back = 0, stop = false;
    if (a >= 0xfc) { lit = a & 3; stop = true; }
    else if (a >= 0xe0) lit = (a - 0xdf) * 4;
    else if (a >= 0xc0) { const x = b[p++]!, y = b[p++]!, z = b[p++]!; lit = a % 4; n = ((a >> 2) & 3) * 256 + z + 5; back = ((a >> 4) & 1) * 65536 + x * 256 + y + 1; }
    else if (a >= 0x80) { const x = b[p++]!, y = b[p++]!; lit = x >> 6; n = (a % 64) + 4; back = (x % 64) * 256 + y + 1; }
    else { const x = b[p++]!; lit = a % 4; n = ((a >> 2) & 7) + 3; back = ((a >> 5) & 3) * 256 + x + 1; }
    need(p + lit <= b.length && o + lit + n <= size, 'refpack overrun');
    o += b.copy(out, o, p, p + lit); p += lit;
    need(!n || back <= o, 'refpack looks back too far');
    for (; n; n--, o++) out[o] = out[o - back]!;
    if (stop) break;
  }
  need(o === size, 'refpack length');
  return out;
}

export interface Res { type: number; group: number; inst: bigint; mem: number; packed: number; raw: () => Buffer; read: () => Buffer }
export function openPackage(file: string): Res[] {
  const b = fs.readFileSync(file);
  need(b.length >= 96 && b.toString('latin1', 0, 4) === 'DBPF', 'not a DBPF: ' + path.basename(file));
  const count = b.readUInt32LE(36), at = b.readUInt32LE(64);
  let p = at;
  const flags = b.readUInt32LE(p); p += 4;
  const fixed: (number | null)[] = [null, null, null];
  for (let i = 0; i < 3; i++) if (flags & (1 << i)) { fixed[i] = b.readUInt32LE(p); p += 4; }
  const out: Res[] = [];
  for (let i = 0; i < count; i++) {
    const head = fixed.map(f => { if (f !== null) return f; const v = b.readUInt32LE(p); p += 4; return v; });
    const lo = b.readUInt32LE(p), off = b.readUInt32LE(p + 4), len = b.readUInt32LE(p + 8) & 0x7fffffff, mem = b.readUInt32LE(p + 12), packed = b.readUInt16LE(p + 16);
    p += 20;
    need(off + len <= b.length, 'resource outside the file');
    out.push({ type: head[0]!, group: head[1]!, inst: (BigInt(head[2]!) << 32n) | BigInt(lo), mem, packed, raw: () => b.subarray(off, off + len), read: () => { const s = b.subarray(off, off + len); const r = packed ? refpack(s) : s; need(r.length === mem, 'resource size'); return r; } });
  }
  return out;
}

export interface Cls { name: string; args: string[]; codes: string; fields: string[]; raw: string }
export interface State { b: Buffer; nc: number; n: number; ct: number; ot: number; kt: number; nk: number; cls: Cls[]; off: (i: number) => number }
export function openState(b: Buffer): State {
  need(b.length >= 32 && b.readUInt32LE(0) === 1280 && b.readUInt32LE(4) === 0x534a424f, 'script state header');
  const [nc, n, ct, ot, kt] = [8, 12, 16, 20, 24].map(i => b.readUInt32LE(i)) as [number, number, number, number, number];
  need(ot >= 28 && ot + 4 * n === ct && ct <= kt && kt + 4 <= b.length, 'script state tables');
  const nk = b.readUInt32LE(kt);
  need(kt + 4 + 16 * nk === b.length, 'key table length');
  let p = ct;
  const byte = (): number => { need(p < kt, 'class table'); return b[p++]!; };
  const text = (): string => { let v = 0, c: number, s = 0; do { c = byte(); v |= (c & 127) << s; s += 7; } while (c & 128 && s < 28); need(p + v <= kt, 'class text'); p += v; return b.toString('latin1', p - v, p); };
  const type = (c: Cls | null, depth: number): string => {
    need(depth < 20, 'class depth');
    const s = p, k = byte();
    if (k === 0 || k === 4) { const t = text(); if (c) c.name = t; }
    else if ((k >= 1 && k <= 3) || k >> 4 === 1) { if (c) c.name = '[]'; type(null, depth + 1); }
    else { need(k >> 4 === 2, 'class type'); type(c, depth + 1); for (let i = 0; i <= (k & 15); i++) { const a = type(null, depth + 1); c?.args.push(a); } }
    return b.toString('latin1', s, p);
  };
  const cls: Cls[] = [];
  need(nc <= kt - ct, 'class count');
  for (let i = 0; i < nc; i++) {
    const c: Cls = { name: '', args: [], codes: '', fields: [], raw: '' }, s = p;
    type(c, 0);
    let nf = 0, x: number;
    do { x = byte(); nf = nf * 128 + (x & 127); } while (x & 128);
    if (nf !== 127) for (; nf; nf--) { c.fields.push(text()); c.codes += String.fromCharCode(byte()); }
    c.raw = b.toString('latin1', s, p);
    cls.push(c);
  }
  need(p === kt, 'class table size');
  const off = (i: number): number => (i === n ? ot : b.readUInt32LE(ot + 4 * i));
  let prev = 28;
  need(!n || off(0) === 28, 'first record offset');
  for (let i = 0; i < n; i++) { const e = off(i + 1); need(off(i) === prev && e > prev && e <= ot, 'record offset table at ' + i); prev = e; }
  return { b, nc, n, ct, ot, kt, nk, cls, off };
}

// ---- records. Items: plain bytes (string), {r: record index, -1 = null}, {c: class entry}, {k: resource key}
export type Item = string | { r: number } | { c: string } | { k: string };
const WIDTH = [0, -1, 1, 1, -1, 8, 16, 8, 2, 4, 8, 1, 4, 2, 4, 8];
const ARGS = ['', '', 'System.Boolean', 'System.Byte', 'System.Char', 'System.DateTime', 'System.Decimal', 'System.Double', 'System.Int16', 'System.Int32', 'System.Int64', 'System.SByte', 'System.Single', 'System.UInt16', 'System.UInt32', 'System.UInt64'];
const GEN = 'System.Collections.Generic.', CAS = 'Sims3.Gameplay.CAS.CAS';
class Misread extends Error {}
const got = (ok: boolean): void => { if (!ok) throw new Misread(); };

export function parse(S: State, i: number, names?: Map<number, string>): Item[] {
  const rec = S.b.subarray(S.off(i), S.off(i + 1));
  let at = 1, out: Item[] = [String.fromCharCode(rec[0]!)];
  const bytes = (k: number): void => { got(k >= 0 && at + k <= rec.length); out.push(rec.toString('latin1', at, at + k)); at += k; };
  const u4 = (): number => { got(at + 4 <= rec.length); at += 4; return rec.readUInt32LE(at - 4); };
  const byte = (): number => { got(at < rec.length); return rec[at++]!; };
  const big = (): number => { let v = 0; for (let j = 0; j < 5; j++) { const b = byte(); v = v * 128 + (b & 127); if (b < 128) return v >>> 0; } throw new Misread(); };
  const count = (v: number): number => { out.push('n' + v); return v; };
  const link = (): number => { const v = u4(); got(v <= S.n); out.push({ r: v - 1 }); return v; };
  const klass = (v: number): Cls => { got(v < S.nc); out.push({ c: S.cls[v]!.raw }); return S.cls[v]!; };
  const words = (): void => { let v = 0; const s0 = at; for (let s = 0; s < 28; s += 7) { const b = byte(); v |= (b & 127) << s; if (b < 128) break; } got(at + v <= rec.length); at += v; out.push(rec.toString('latin1', s0, at)); };
  const number = (): Cls => { got(at < rec.length && !(rec[at]! & 0x40)); return klass(big()); };
  const element = (): number => {
    const c = byte(); out.push('e' + c);
    if (c === 16) klass(u4()); else if (c === 23) number(); else if (c === 17) element(); else got(c <= 26 && c !== 21);
    return c;
  };
  const argument = (raw: string): number => {
    if (raw.length < 3 || raw.charCodeAt(0)) return 1;
    const t = raw.slice(2);
    if (raw.charCodeAt(1) !== t.length) return 1;
    const x = ARGS.indexOf(t, 2);
    return x >= 0 ? x : t === 'Sims3.SimIFace.ResourceKey' ? 25 : t === 'System.Type' ? 26 : 1;
  };
  const value = (code: number, depth: number): void => {
    got(depth <= 60 && code >= 0 && code <= 26);
    if (code < 16 && WIDTH[code]! >= 0) bytes(WIDTH[code]!);
    else if (code === 1) link();
    else if (code === 4) bytes(rec[at]! < 0x80 ? 1 : rec[at]! < 0xe0 ? 2 : 3);
    else if (code === 16) body(depth + 1);
    else if (code === 17) { let k = count(u4()); let e = element(); if (e >= 16 && e <= 17) e = 1; got(k <= (e ? rec.length - at : 1 << 20)); while (k--) value(e, depth + 1); }
    else if (code === 18) klass(big());
    else if (code === 20) { klass(big()); bytes(rec.length - at); } // external: class, then a payload of its own
    else if (code === 22) { const k = big(); out.push('s' + (k >>> 31)); if (k >>> 31) return; const to = at + k; got(to <= rec.length); body(depth + 1); got(at === to); }
    else if (code === 23) { number(); const c = byte(); out.push('u' + c); got(c === 3 || (c >= 8 && c <= 15 && c !== 12)); value(c, depth + 1); }
    else if (code === 24) { if (link()) { link(); link(); link(); } }
    else if (code === 25) { const v = u4(); got(v < S.nk); out.push({ k: S.b.toString('latin1', S.kt + 4 + 16 * v, S.kt + 20 + 16 * v) }); }
    else if (code === 26) { const v = big(); out.push('t' + (v ? 1 : 0)); if (v) klass(v - 1); }
    else throw new Misread();
  };
  const pairs = (c: Cls, depth: number): void => {
    got(c.args.length === 2);
    const s = at, mark = out.length;
    for (let way = 0; way < 4; way++) {
      try {
        at = s; out.length = mark;
        for (let k = count(big()); k; k--) for (let x = 0; x < 2; x++) {
          let code = argument(c.args[x]!);
          if ((way >> x) & 1) { got(code === 1); const q = at, m = out.length; got(number().raw.startsWith(c.args[x]!)); at = q; out.length = m; code = 23; }
          value(code, depth + 1);
        }
        got(at === rec.length);
        return;
      } catch (e) { if (!(e instanceof Misread)) throw e; }
    }
    throw new Misread();
  };
  const body = (depth: number): void => {
    const c = klass(u4()), t = c.name;
    if (t === GEN + 'List`1' || t === GEN + 'Stack`1' || t === GEN + 'Queue`1' || t === 'System.Collections.ArrayList') link();
    else if (t === GEN + 'Dictionary`2' || t === GEN + 'SortedList`2') pairs(c, depth);
    else if (t === 'System.Collections.Hashtable') { for (let k = count(big()); k; k--) { link(); link(); } }
    else if (t === 'System.String') words();
    else if (t === 'ScriptCore.Simulator' || t === 'ScriptCore.SACS' || t === 'Sims3.Gameplay.Core.Terrain') { /* empty */ }
    else if (t === 'Sims3.Gameplay.Core.Lot' || t === 'Sims3.Gameplay.Core.WorldLot' || t === CAS + 'SupernaturalData') bytes(8);
    else if (t === 'Sims3.SimIFace.StateMachineClient+DriverHandleWrapper' || t === 'ScriptCore.RouteHandleWrapper') { bytes(t.startsWith('Si') ? 4 : 2); bytes(4); }
    else if (t === 'Sims3.Gameplay.Socializing.SocialRule') { bytes(2); words(); words(); bytes(5); words(); }
    else if (['FairyData', 'GhostData', 'MermaidData', 'PlantSimData', 'RobotData'].some(x => t === CAS + x)) bytes(rec.length - at);
    else if (t === 'Sims3.Gameplay.CAS.OutfitCategoryMap') { const k = count(u4()); got(k <= rec.length / 20); bytes(20 * k); }
    else if (c.codes) for (let j = 0; j < c.codes.length; j++) names?.set(out.length, c.fields[j]!), value(c.codes.charCodeAt(j), depth + 1);
    else if (at !== rec.length) { // a delegate
      let k = count(big()); got(k > 0);
      while (k--) { link(); const m = link(); got(!m || S.b[S.off(m - 1)] === 24); }
    }
  };
  try {
    value(rec[0]!, 0);
    got(at === rec.length);
  } catch (e) { if (e instanceof Misread || e instanceof RangeError) throw new Error(`record ${i} does not read (tag ${rec[0]}, ${rec.length} bytes)`); throw e; }
  return out;
}

export const className = (S: State, i: number): string => {
  const o = S.off(i);
  return S.b[o] === 16 && S.off(i + 1) >= o + 5 ? S.cls[S.b.readUInt32LE(o + 1)]?.name ?? '' : '';
};

// ScriptCore.TaskStateCollection payload (docs/1060 11.8): u32 257, count, offsets at, methods, method table at
export function tasks(S: State, i: number): { bodies: (string | number)[]; methods: { r: number; sum: number }[] } {
  const p = S.b.subarray(S.off(i) + 5, S.off(i + 1));
  need(p.length >= 20 && p.readUInt32LE(0) === 257, 'task list header');
  const [k, lo, nm, mo] = [4, 8, 12, 16].map(a => p.readUInt32LE(a)) as [number, number, number, number];
  need(lo + 4 * k <= p.length && mo + 8 * nm <= p.length, 'task list tables');
  const at = Array.from({ length: k }, (_, j) => p.readInt32LE(lo + 4 * j));
  const ends = [...at.filter(a => a > 0), mo, lo, p.length];
  const bodies = at.map(a => (a <= 0 ? a : p.toString('latin1', a, Math.min(...ends.filter(e => e > a)))));
  return { bodies, methods: Array.from({ length: nm }, (_, j) => ({ r: p.readUInt32LE(mo + 8 * j) - 1, sum: p.readUInt32LE(mo + 8 * j + 4) })) };
}

// ---- lot record: version 20, two key tables, 16 bytes, two u32 (page: trailing section; save: 0), group record, object section, shared sections
const HEAD = new Set([0x54cb7ebb, 0x2954e734, 0xee17c6ad, 0x23177498, 0x1a8feb14, 0x2ef1e401, 0xda6c50fd, 0x50b3d17c, 0xc807312a, 0x3fc40859, 0x461922c8, 0x3ae9a8e7, 0x22706efa, 0x61bd317c, 0xc602cd31, 0x80d91e9e]);
export interface Obj { id: bigint; at: number; name: string; scriptAt: number; rec: number; task: number }
export interface Lot { trailAt: number; trail: number; trailLen: number; groupAt: number; group: number; objs: Obj[] }
export function readLot(b: Buffer): Lot {
  let p = 0;
  const u = (): number => { need(p + 4 <= b.length, 'lot record short'); p += 4; return b.readUInt32LE(p - 4); };
  need(u() === 20, 'lot record version');
  for (let t = 0; t < 2; t++) for (let k = u(); k; k--) { u(); const c = u(); need(c * 12 <= b.length - p, 'lot key table'); p += c * 12; }
  p += 16;
  const trailAt = p, trail = u(), trailLen = u();
  need(!trail ? !trailLen : trail + trailLen === b.length, 'lot trailing section');
  const size = trail || b.length;
  const groupAt = p, group = u(), span = u();
  need(span >= 4 && span <= size - p, 'lot object section');
  const end = p + span, count = u();
  const headOf = (q: number, e: number): number => {
    if (q + 22 > e || b.readUInt32LE(q + 8) !== 10) return 0;
    const k = b.readUInt32LE(q + 12);
    if (!k || k > 16 || q + 22 + 4 * k > e) return 0;
    for (let j = 0; j < k; j++) if (!HEAD.has(b.readUInt32LE(q + 16 + 4 * j))) return 0;
    return q + 22 + 4 * k;
  };
  const starts: number[] = [];
  for (let q = p; q < end; q++) if (headOf(q, end)) starts.push(q);
  need(starts.length === count && (count ? starts[0] === p : p === end), 'lot object count');
  const objs = starts.map((q, i): Obj => {
    const to = starts[i + 1] ?? end, head = headOf(q, to), k = b.readUInt32LE(q + 12);
    const o: Obj = { id: b.readBigUInt64LE(q), at: q, name: '', scriptAt: 0, rec: -1, task: -1 };
    let has = false, hits = 0;
    for (let j = 0; j < k; j++) has ||= b.readUInt32LE(q + 16 + 4 * j) === 0x23177498;
    if (has) for (let x = head; x + 17 <= to; x++) {
      if (b.readUInt32LE(x) !== 6) continue;
      const n = b.readUInt32LE(x + 4);
      if (n > to - x - 17 || n > 4096) continue;
      const name = b.toString('latin1', x + 8, x + 8 + n);
      if (n ? !/^[A-Za-z_][A-Za-z0-9_.+`]*$/.test(name) : b.readUInt32LE(x + 9) !== 0xffffffff || b.readUInt32LE(x + 13) !== 0xffffffff) continue;
      hits++; o.name = name; o.scriptAt = x + 9 + n; o.rec = b.readInt32LE(o.scriptAt); o.task = b.readInt32LE(o.scriptAt + 4);
    }
    need(hits === (has ? 1 : 0), 'object script part at ' + q);
    return o;
  });
  let e = end;
  need(e + 4 <= size && b.readUInt16LE(e) === 0x101, 'lot shared sections');
  let k = b.readUInt16LE(e + 2); e += 4;
  while (k--) { need(e + 8 <= size && b.readUInt32LE(e + 4) <= size - e - 8, 'lot shared section'); e += 8 + b.readUInt32LE(e + 4); }
  need(e === size, 'bytes after the lot record');
  return { trailAt, trail, trailLen, groupAt, group, objs };
}

// ---- the check
const TSC = 'ScriptCore.TaskStateCollection';
const hex = (id: bigint): string => id.toString(16).padStart(16, '0');
const EMPTY_NOBJ = Buffer.from([0x4e, 0x4f, 0x42, 0x4a, ...[257, 0, 28, 0, 28, 28].flatMap(v => [v & 255, v >> 8, 0, 0])]);
export interface Page { file: string; id: bigint }
export function listPages(dir: string): Page[] {
  return (fs.readdirSync(dir, { recursive: true }) as string[]).flatMap(f => {
    const m = /page\.([0-9a-f]{16})\..*\.pkg$/.exec(path.basename(f));
    return m ? [{ file: path.join(dir, f), id: BigInt('0x' + m[1]) }] : [];
  });
}
// the lot record with the numbers a merge may rewrite zeroed (group, script record, task entry)
function masked(b: Buffer, l: Lot): Buffer {
  const c = Buffer.from(b);
  c.writeUInt32LE(0, l.groupAt);
  for (const o of l.objs) if (o.name) c.fill(0, o.scriptAt, o.scriptAt + 8);
  return c;
}
const show = (x: Item | undefined): string => JSON.stringify(x)?.slice(0, 60) ?? 'nothing';

export interface Report { errors: string[]; counts: Record<string, number>; moved: Map<number, { P: State; i: number; to: Map<number, number> }> }
// The one change the merge may make to a save record: InventoryParent now names the appended (page) inventory
// whose item list holds the record's own game object. Every other byte stays.
const HOLDERS = ['System.Collections.Generic.Dictionary`2', 'System.Collections.Generic.List`1', 'Sims3.Gameplay.InventoryStack', 'Sims3.Gameplay.Utilities.ListSorted`1'];
export function parentMoved(S: State, M: State, i: number): boolean {
  const fields = (T: State, j: number): { names: Map<number, string>; items: Item[]; ref: (f: string) => number | undefined } => {
    const names = new Map<number, string>(), items = parse(T, j, names);
    return { names, items, ref: f => { for (const [k, n] of names) { const x = items[k]; if (n === f && typeof x === 'object' && 'r' in x) return x.r; } return undefined; } };
  };
  const a = S.b.subarray(S.off(i), S.off(i + 1)), b = M.b.subarray(M.off(i), M.off(i + 1));
  const at = a.length === b.length ? [...a.keys()].filter(k => a[k] !== b[k]) : [];
  if (!at.length || at.at(-1)! - at[0]! > 3) return false;
  try {
    const x = fields(S, i), y = fields(M, i);
    const diff = x.items.flatMap((v, k) => JSON.stringify(v) === JSON.stringify(y.items[k]) ? [] : [k]);
    if (x.items.length !== y.items.length || diff.length !== 1 || x.names.get(diff[0]!) !== 'InventoryParent') return false;
    const object = x.ref('mScriptObject'), inv = y.ref('InventoryParent');
    if (object === undefined || object < 0 || inv === undefined || inv < S.n || className(M, inv) !== 'Sims3.Gameplay.Inventory') return false;
    const todo = [fields(M, inv).ref('mItems') ?? -1], seen = new Set<number>();
    while (todo.length) {
      const r = todo.pop()!;
      if (r < S.n || seen.has(r)) continue;
      seen.add(r);
      const name = className(M, r);
      if (name === 'Sims3.Gameplay.InventoryItem') { if (fields(M, r).ref('mObject') === object) return true; }
      else if (M.b[M.off(r)] === 17 || HOLDERS.includes(name)) for (const v of parse(M, r)) if (typeof v === 'object' && 'r' in v) todo.push(v.r);
    }
  } catch { return false; } // unreadable: not accepted
  return false;
}

// Our hook classes in the input save are a known state (saved call stacks, docs/1016, docs/576). STOP only for what the merge
// adds: a class entry, or a use that the input's same record does not have at the same item (appended records have none).
const OWN = /Ts3Fixes\./;
export function ownClasses(S: State, M: State, bad: (kind: string, what: string) => void, count: (k: string) => void): void {
  M.cls.slice(S.nc).forEach(c => { if (OWN.test(c.raw)) bad('own class', 'class added: ' + c.name); });
  const uses = (T: State, i: number): string[] | undefined => { try { return parse(T, i).flatMap((x, k) => typeof x === 'object' && 'c' in x && OWN.test(x.c) ? [`${k} ${x.c}`] : []); } catch { return undefined; } };
  const names = (T: State, i: number): string[] => [...T.b.toString('latin1', T.off(i), T.off(i + 1)).match(/Ts3Fixes[\w.+`]*/g) ?? [], ...(OWN.test(className(T, i)) ? [className(T, i)] : [])];
  for (let i = 0; i < M.n; i++) {
    const now = uses(M, i), had = i < S.n ? uses(S, i) : [];
    if (now && had) {
      for (const u of now) if (had.includes(u)) count('own class uses already in the input save'); else bad('own class', `record ${i} item ${u.split(' ')[0]}: use not in the input save`);
    } else {
      count('records not readable for own classes (name search only)');
      const before = i < S.n ? names(S, i) : [];
      for (const n of names(M, i)) { const k = before.indexOf(n); if (k < 0) bad('own class', `unreadable record ${i} names ${n}`); else before.splice(k, 1); }
    }
  }
}

export function check(saveFile: string, pagesDir: string, outDir: string, keep = false, noRouting = false): Report {
  const errors: string[] = [], counts: Record<string, number> = {}, moved: Report['moved'] = new Map();
  const count = (k: string, v = 1): void => { counts[k] = (counts[k] ?? 0) + v; };
  const bad = (kind: string, what: string): void => { count('err ' + kind); if (counts['err ' + kind]! <= 3) errors.push(`${kind}: ${what}`); };
  const out = <T>(f: () => T): T => { try { return f(); } catch (e) { if ((e as NodeJS.ErrnoException).code !== 'ENOENT') bad('unreadable output', (e as Error).message); throw e; } };
  try {
    const save = openPackage(saveFile);
    const S = openState(save.find(r => r.type === T_OBJS)!.read()), asPackage = out(() => fs.statSync(outDir).isFile()), merged = asPackage ? openPackage(outDir) : [];
    const M = out(() => openState(asPackage ? merged.find(r => r.type === T_OBJS)!.read() : fs.readFileSync(path.join(outDir, 'objs.bin'))));
    counts.saveRecords = S.n; counts.mergedRecords = M.n;

    // save: class table and key table are a prefix, every record is byte equal except the task list
    need(M.n >= S.n && M.nc >= S.nc && M.nk >= S.nk, 'the save counts shrank');
    S.cls.forEach((c, i) => { if (M.cls[i]!.raw !== c.raw) bad('save class', 'class ' + i + ' ' + c.name); });
    for (let i = 0; i < 16 * S.nk; i++) if (M.b[M.kt + 4 + i] !== S.b[S.kt + 4 + i]) { bad('save key', 'key ' + (i >> 4)); break; }
    let st = -1;
    for (let i = 0; i < S.n; i++) {
      if (className(S, i) === TSC) { need(st < 0, 'two task lists in the save'); st = i; continue; }
      if (S.b.subarray(S.off(i), S.off(i + 1)).equals(M.b.subarray(M.off(i), M.off(i + 1)))) continue;
      if (parentMoved(S, M, i)) count('save records now in a page inventory'); else bad('save record', `record ${i} ${className(S, i)} changed`);
    }
    need(st >= 0 && className(M, st) === TSC, 'task list missing');
    const sT = tasks(S, st), mT = tasks(M, st);
    sT.bodies.forEach((b, j) => { if (mT.bodies[j] !== b) bad('save task', 'task ' + j); });
    sT.methods.forEach((m, j) => { if (mT.methods[j]?.r !== m.r || mT.methods[j]?.sum !== m.sum) bad('save method', 'method ' + j); });
    if (mT.methods.length !== sT.methods.length) bad('method count', `${mT.methods.length} != ${sT.methods.length}`);
    { const len = M.off(st + 1) - M.off(st) - 5, want = 20 + 4 * mT.bodies.length + 8 * mT.methods.length + mT.bodies.reduce<number>((a, b) => a + (typeof b === 'string' ? b.length : 0), 0);
      if (len !== want) bad('task list length', `${len} != ${want}`); }

    ownClasses(S, M, bad, count);
    let appendedTokens = false; // an error, but then they take record numbers, and the rest is still checked
    for (let i = S.n; i < M.n; i++) if (M.b[M.off(i)] === 20) { bad('appended external', 'record ' + i); appendedTokens = true; }

    // save lots and their objects
    const saveScript = new Map<bigint, number>(), saveLots = new Map<bigint, Lot>(), owner = new Map<bigint, string>();
    for (const r of save) if (r.type === T_LOT) {
      const l = readLot(r.read()); saveLots.set(r.inst, l);
      for (const o of l.objs) if (o.name && o.rec >= 0) saveScript.set(o.id, o.rec);
    }

    const pages = new Map<bigint, Page[]>();
    for (const p of listPages(pagesDir)) (pages.get(p.id) ?? pages.set(p.id, []).get(p.id)!).push(p);
    let lots: { f: string; n: number; id: bigint; data: () => Buffer }[];
    if (asPackage) {
      // the whole file: every resource as the save stores it, but the script state and the paged lots' records and key tables
      const own = (r: Res): boolean => r.type === T_OBJS || pages.has(r.inst) && (r.type === T_LOT || r.type === T_KEYS && r.group === G_LOTKEYS);
      const a = fs.readFileSync(saveFile), b = fs.readFileSync(outDir);
      // with noRouting the paged lots' routing cache must be gone, and only that; the header's count and index size follow
      const gone = (r: Res): boolean => noRouting && r.type === T_ROUTING && r.group === 0 && pages.has(r.inst);
      const want = save.filter(r => !gone(r));
      if (noRouting && save.length - want.length !== pages.size) bad('routing cache', `save has ${save.length - want.length} for ${pages.size} paged lots`);
      if (b.readUInt32LE(36) !== merged.length || b.readUInt32LE(44) !== 4 + 32 * merged.length) bad('package header', 'index count or size');
      for (let i = 0; i < 96; i += 4) if (i !== 64 && !(noRouting && (i === 36 || i === 44)) && a.readUInt32LE(i) !== b.readUInt32LE(i)) bad('package header', 'at ' + i);
      if (want.length !== merged.length) bad('resource count', `${want.length} != ${merged.length}`);
      want.forEach((r, i) => {
        const m = merged[i];
        if (!m || m.type !== r.type || m.group !== r.group || m.inst !== r.inst) return bad('resource order', 'entry ' + i);
        if (m.packed !== r.packed && !(own(r) && r.type === T_KEYS)) bad('compression', 'entry ' + i); // a key table is stored as the page has it
        if (own(r)) return count('resources replaced');
        if (m.mem !== r.mem || !m.raw().equals(r.raw())) bad('kept resource', `entry ${i} type ${r.type.toString(16)}`); else count('resources byte identical');
      });
      lots = [...pages.keys()].map(id => {
        const data = merged.find(r => r.type === T_LOT && r.inst === id)!.read(), at = readLot(data).objs.filter(o => o.name && o.rec >= 0).map(o => o.rec);
        const keys = (l: Res[]): Buffer | undefined => l.find(r => r.type === T_KEYS && r.group === G_LOTKEYS && r.inst === id)?.read();
        if (!pages.get(id)!.some(pg => keys(openPackage(pg.file))?.equals(keys(merged)!))) bad('lot key table', hex(id) + " is not the page's");
        return { f: 'lot ' + hex(id), n: Math.min(...at), id, data: () => data };
      }).sort((x, y) => x.n - y.n).map((l, n) => ({ ...l, n }));
    } else lots = fs.readdirSync(outDir).flatMap(f => { const m = /^lot-(\d+)-([0-9a-f]+)\.bin$/.exec(f); return m ? [{ f, n: +m[1]!, id: BigInt('0x' + m[2]), data: () => fs.readFileSync(path.join(outDir, f)) }] : []; }).sort((a, b) => a.n - b.n);
    counts.lotFiles = lots.length;
    lots.forEach((l, i) => { if (l.n !== i) bad('lot numbering', l.f); });
    const extra = asPackage ? 0 : fs.readdirSync(outDir).length - lots.length - 1;
    if (extra) bad('extra file', String(extra));

    let next = S.n, taskBase = sT.bodies.length;
    const scripts = new Set<number>(), used = new Set<string>(), newClasses = new Set<string>(), outIds = new Set<bigint>(), tokenTo = new Map<string, number>();
    for (const L of lots) {
      const ob = L.data(), o = out(() => readLot(ob)), om = masked(ob, o);
      if (outIds.has(L.id)) bad('lot id twice', L.f); outIds.add(L.id); // a package holds one record per id
      const sl = saveLots.get(L.id);
      if (sl?.objs.length) { count('files whose save lot is not empty'); const gone = sl.objs.filter(x => !o.objs.some(y => y.id === x.id)).length; if (gone) { count('save lot objects absent from that file', gone); bad('lot contents lost', `${L.f}: ${gone} of ${sl.objs.length} save objects`); } }
      if (!o.trail || !ob.subarray(o.trail).equals(EMPTY_NOBJ)) bad('NOBJ', L.f + ' trailing section is not the empty one');
      for (const x of o.objs) { if (owner.has(x.id)) bad('object id twice', `${hex(x.id)} in ${owner.get(x.id)} and ${L.f}`); else owner.set(x.id, L.f); }
      count('lotObjects', o.objs.length);

      // the page: same id, and the lot record equal outside the rewritten numbers; several left: the stream decides
      const fits = (pages.get(L.id) ?? []).flatMap(pg => {
        if (used.has(pg.file)) return [];
        const res = openPackage(pg.file), lb = res.find(r => r.type === T_LOT)!.read(), pl = readLot(lb);
        return lb.length === ob.length && masked(lb, pl).equals(om) ? [{ pg, res, pl }] : [];
      });
      if ((pages.get(L.id)?.length ?? 0) > 1) count('lot id has several pages');
      if (fits.length > 1) count('several pages with equal lot record');
      if (!fits.length) { bad('no page', L.f); continue; }
      const load = fits.map(c => {
        const P = openState(c.res.find(r => r.type === T_OBJS)!.read());
        const to = new Map<number, number>(); let n = next, tl = -1;
        for (let i = 0; i < P.n; i++) {
          if (P.b[P.off(i)] === 20 && !appendedTokens) continue;
          if (className(P, i) === TSC) { need(tl < 0, 'page has two task lists'); tl = i; } else to.set(i, n++);
        }
        let miss = 0;
        for (const x of c.pl.objs) if (x.name && to.has(x.rec) && (to.get(x.rec)! >= M.n || className(M, to.get(x.rec)!) !== x.name)) miss++;
        if (fits.length > 1) for (const [i, j] of to) { if (j >= M.n || M.off(j + 1) - M.off(j) !== P.off(i + 1) - P.off(i)) miss++; }
        return { ...c, P, to, end: n, tl, miss };
      }).sort((a, b) => a.miss - b.miss);
      const { pg, P, pl, to, end, tl } = load[0]!;
      used.add(pg.file);
      if (end > M.n) { bad('records missing', `${L.f}: merged ends at ${M.n}, page needs ${end}`); break; }
      count('pageRecords', P.n);

      const local = new Map<number, number>(); // token record -> save record
      const ref = (where: string, pr: number, mr: number): void => {
        count('refs');
        if (pr < 0) { if (mr >= 0) bad('reference', `${where}: null became ${mr}`); return; }
        if (P.b[P.off(pr)] !== 20 || to.has(pr)) { if (mr !== to.get(pr)) bad('reference', `${where}: page ${pr} is merged ${to.get(pr)}, got ${mr}`); return; }
        if (local.has(pr)) { if (local.get(pr) !== mr) bad('token', `${where}: token ${pr} gives ${mr} and ${local.get(pr)}`); return; }
        local.set(pr, mr); count('tokens referenced');
        if (mr < 0) { count('tokens that became null'); return; }
        if (mr >= S.n) { bad('token', `${where}: token ${pr} points at appended record ${mr}`); return; }
        const t = P.b.toString('hex', P.off(pr), P.off(pr + 1));
        const seen = tokenTo.get(t);
        if (seen === undefined) tokenTo.set(t, mr); else if (seen !== mr) bad('token', `${where}: equal tokens ${t} give ${seen} and ${mr}`);
        const id = t.length >= 28 ? P.b.readBigUInt64LE(P.off(pr) + 6) : 0n;
        const want = saveScript.get(id);
        if (want !== undefined) { if (want === mr) count('tokens confirmed by object id'); else bad('token', `${where}: token id ${hex(id)} is save record ${want}, got ${mr}`); }
      };
      for (const [i, j] of to) {
        const where = `merged record ${j} (${L.f} page record ${i} ${className(P, i)})`;
        let a: Item[], b: Item[];
        try { a = parse(P, i); b = parse(M, j); } catch (e) { bad('unreadable', `${where}: ${(e as Error).message}`); continue; }
        count('records compared');
        for (const c of a) if (typeof c === 'object' && 'c' in c) newClasses.add(c.c);
        if (a.length !== b.length) { bad('record shape', where); continue; }
        for (let k = 0; k < a.length; k++) {
          const x = a[k]!, y = b[k]!;
          if (typeof x === 'string') { if (x !== y) bad('value', `${where} item ${k}: ${show(x)} != ${show(y)}`); }
          else if (typeof y !== 'object') bad('record shape', `${where} item ${k}`);
          else if ('r' in x) { if ('r' in y) ref(where, x.r, y.r); else bad('record shape', `${where} item ${k}`); }
          else if ('c' in x) { if (!('c' in y) || x.c !== y.c) bad('class', `${where} item ${k}`); }
          else if (!('k' in y) || x.k !== y.k) bad('key', `${where} item ${k}`);
        }
        if (keep) moved.set(j, { P, i, to });
      }

      // lot record numbers
      const pT = tl < 0 ? { bodies: [], methods: [] } : tasks(P, tl);
      for (const [k, b] of pT.bodies.entries()) { count('page tasks'); if (b !== -1) bad('task body', `${L.f} page task ${k} is not -1`); if (mT.bodies[taskBase + k] !== b) bad('task entry', `merged task ${taskBase + k}`); }
      o.objs.forEach((x, k) => {
        const p = pl.objs[k]!, where = `${L.f} object ${hex(x.id)}`;
        if (!x.name) return;
        count('scripts');
        if (p.rec < 0 ? x.rec !== p.rec : !to.has(p.rec) || x.rec !== to.get(p.rec)) bad('lot script record', `${where}: page ${p.rec} is merged ${to.get(p.rec)}, got ${x.rec}`);
        else if (x.rec >= 0) { if (className(M, x.rec) !== x.name) bad('lot script class', where); if (scripts.has(x.rec)) bad('script shared', where); scripts.add(x.rec); }
        if (p.task === -1 ? x.task !== -1 : x.task !== taskBase + p.task || p.task >= pT.bodies.length) bad('lot task entry', `${where}: page ${p.task} base ${taskBase} got ${x.task}`);
      });
      if (o.group === 0xffffffff) { count('lots with group -1'); if (sl && sl.group !== 0xffffffff) bad('lot group', L.f + ' lost the save group'); }
      else if (o.group >= S.n || className(M, o.group) !== 'ScriptCore.ScriptObjectGroup' || M.b.readBigUInt64LE(M.off(o.group) + 5) !== L.id) bad('lot group', `${L.f} group ${o.group}`);
      else count('lots with a save group');
      next = end; taskBase += pT.bodies.length;
    }
    // nothing extra
    if (next !== M.n) bad('record count', `save + pages = ${next}, merged ${M.n}`);
    if (taskBase !== mT.bodies.length) bad('task count', `save + pages = ${taskBase}, merged ${mT.bodies.length}`);
    for (const [id, l] of saveLots) if (!outIds.has(id)) for (const x of l.objs) if (owner.has(x.id)) bad('object id twice', `${hex(x.id)} also in a save lot`);
    const added = new Set<string>();
    for (const c of M.cls.slice(S.nc)) { if (added.has(c.raw)) bad('class twice', c.name); added.add(c.raw); if (!newClasses.has(c.raw)) bad('extra class', c.name); }
    counts.newClasses = M.nc - S.nc; counts.newKeys = M.nk - S.nk;
    const keys = new Set<string>();
    for (let i = 0; i < M.nk; i++) { const k = M.b.toString('latin1', M.kt + 4 + 16 * i, M.kt + 20 + 16 * i); if (i >= S.nk && keys.has(k)) bad('key twice', String(i)); keys.add(k); }
    if (M.nk !== S.nk) bad('extra key', 'new keys are not traced to a page by this reader'); // shortcut: no page of the real set has a key; trace them when one does
  } catch (e) { errors.push('stopped: ' + (e as Error).message); }
  return { errors, counts, moved };
}

export const USAGE = `usage: node tools/save-merge-reader.ts <input save.nhd> <page files dir> <merged output dir | merged save.nhd> [--no-routing]
       node tools/save-merge-reader.ts --self-check
--no-routing: the merged save.nhd must lack 046A7235 of each paged lot, and nothing else.
The page dir is searched for page.<lot id>.*.pkg; the output dir holds objs.bin and lot-<n>-<lot id>.bin. Read only.
exit 0 = GO, 1 = STOP (a difference was found), 2 = could not check`;
export const verdict = (r: Report): number => Object.keys(r.counts).some(k => k.startsWith('err ')) ? 1 : r.errors.length || !r.counts.lotFiles ? 2 : 0;

// ---- self-check: a made-up save, one page and its merge; every planted error must end in STOP
const le = (...v: number[]): Buffer => { const b = Buffer.alloc(4 * v.length); v.forEach((x, i) => b.writeInt32LE(x | 0, 4 * i)); return b; };
const u64 = (v: bigint): Buffer => { const b = Buffer.alloc(8); b.writeBigUInt64LE(v); return b; };
const text = (t: string): Buffer => Buffer.from([t.length, ...Buffer.from(t)]);
const cls = (name: string, codes: number[] | null): Buffer => Buffer.concat([Buffer.from([0]), text(name), Buffer.from([codes ? codes.length : 127]), ...(codes ?? []).flatMap((c, i) => [text('f' + i), Buffer.from([c])])]);
const CLASSES = [cls(TSC, null), cls('Obj', [1, 9, 25]), cls('Ob2', [1, 9, 25]), cls('Ts3Fixes.RcToken', null)];
const obj = (c: number, ref: number, v: number, key: number): Buffer => Buffer.concat([Buffer.from([16]), le(c, ref + 1, v, key)]);
const taskList = (bodies: (string | number)[]): Buffer => {
  let at = 20 + 4 * bodies.length;
  const offs = bodies.map(b => { if (typeof b !== 'string') return b; at += b.length; return at - b.length; });
  return Buffer.concat([Buffer.from([16]), le(0, 257, bodies.length, 20, 0, at, ...offs), Buffer.from(bodies.filter(b => typeof b === 'string').join(''), 'latin1')]);
};
function state(recs: Buffer[], nc: number): Buffer {
  const offs: number[] = []; let at = 28;
  for (const r of recs) { offs.push(at); at += r.length; }
  const table = Buffer.concat(CLASSES.slice(0, nc)), ct = at + 4 * recs.length;
  return Buffer.concat([le(1280, 0x534a424f, nc, recs.length, ct, at, ct + table.length), ...recs, le(...offs), table, le(2), Buffer.alloc(16, 1), Buffer.alloc(16, 2)]);
}
const ID = 0xa1n, IDB = 0xb2n, IDT = 0xc3n;
function lot(objs: [bigint, number?, number?][], extraCount = 0): Buffer {
  const body = Buffer.concat(objs.map(([id, rec, task]) => Buffer.concat([u64(id), le(10, 1, rec === undefined ? 0x54cb7ebb : 0x23177498), Buffer.alloc(6),
    rec === undefined ? Buffer.alloc(0) : Buffer.concat([le(6, 3), Buffer.from('Obj\0'), le(rec, task!)])])));
  const shared = Buffer.from([1, 1, 0, 0]), at = 4 * 3 + 16 + 4 * 5 + body.length + shared.length;
  return Buffer.concat([le(20, 0, 0), Buffer.alloc(16), le(at, EMPTY_NOBJ.length, -1, 4 + body.length, objs.length + extraCount), body, shared, EMPTY_NOBJ]);
}
function pkg(res: [number, bigint, Buffer, number?][]): Buffer {
  const head = Buffer.alloc(96); head.write('DBPF'); let at = 96;
  const index = res.map(([type, inst, b, group = 0]) => { const e = Buffer.concat([le(type, group, Number(inst >> 32n), Number(inst & 0xffffffffn), at, b.length, b.length), Buffer.alloc(4)]); at += b.length; return e; });
  head.writeUInt32LE(res.length, 36); head.writeUInt32LE(4 + 32 * res.length, 44); head.writeUInt32LE(at, 64);
  return Buffer.concat([head, ...res.map(r => r[2]), le(0), ...index]);
}
export function selfCheck(root: string): { name: string; code: number; first: string }[] {
  const old = 'saved task', token = Buffer.concat([Buffer.from([20, 3]), le(1), u64(IDT), Buffer.alloc(3)]);
  const save = pkg([[T_OBJS, 1n, state([taskList([old]), obj(1, -1, 7, 0)], 3)], [T_LOT, 0x99n, lot([[IDT, 1, -1]])]]);
  // page: 0 -> 1 -> token; 2 has the class of 0 and 1; 3 is the page's task list
  const page = pkg([[T_OBJS, 1n, state([obj(1, 1, 11, 1), obj(1, 3, 22, 0), obj(1, -1, 33, 0), token, taskList([-1])], 4)], [T_LOT, 0x55n, lot([[ID, 0, 0], [IDB]])]]);
  const good = (): Buffer[] => [taskList([old, -1]), obj(1, -1, 7, 0), obj(1, 3, 11, 1), obj(1, 1, 22, 0), obj(1, -1, 33, 0)];
  const goodLot = lot([[ID, 2, 1], [IDB]]);
  const plant = (i: number, r: Buffer): Buffer => { const all = good(); all[i] = r; return state(all, 3); };
  const neighbour = state(good(), 3); neighbour.writeUInt32LE(neighbour.readUInt32LE(neighbour.readUInt32LE(20) + 12), neighbour.readUInt32LE(20) + 16);
  const cases: [string, Buffer, Buffer][] = [
    ['clean merge', state(good(), 3), goodLot],
    ['class number + 1', plant(2, obj(2, 3, 11, 1)), goodLot],
    ['key number + 1', plant(3, obj(1, 1, 22, 1)), goodLot],
    ['reference to another object of the same class', plant(2, obj(1, 4, 11, 1)), goodLot],
    ['offset table entry of the neighbour', neighbour, goodLot],
    ['number left at its page value', plant(2, obj(1, 1, 11, 1)), goodLot],
    ['dropped record', state(good().slice(0, 4), 3), goodLot],
    ['doubled object id', state(good(), 3), lot([[ID, 2, 1], [ID]])],
    ['wrong count (lot objects)', state(good(), 3), lot([[ID, 2, 1], [IDB]], 1)],
    ['wrong count (tasks)', plant(0, taskList([old, -1, -1])), goodLot],
    ['one changed value byte', plant(3, obj(1, 1, 23, 0)), goodLot],
    ['appended token record', state([...good(), token], 4), goodLot],
  ];
  fs.mkdirSync(path.join(root, 'pages'), { recursive: true });
  fs.writeFileSync(path.join(root, 'save.nhd'), save);
  fs.writeFileSync(path.join(root, 'pages', 'page.0000000000000055.00000001.pkg'), page);
  const results = cases.map(([name, objs, lb], n) => {
    const dir = path.join(root, 'out' + n);
    fs.mkdirSync(dir);
    fs.writeFileSync(path.join(dir, 'objs.bin'), objs);
    fs.writeFileSync(path.join(dir, 'lot-0-55.bin'), lb);
    const r = check(path.join(root, 'save.nhd'), path.join(root, 'pages'), dir);
    return { name, code: verdict(r), first: r.errors[0] ?? '' };
  });
  // a whole merged package instead of the output folder
  const keys = Buffer.from('lot keys'), kept = Buffer.from('kept');
  const whole = (script: Buffer, keep: Buffer, k: Buffer): Buffer => pkg([[T_OBJS, 1n, script], [T_LOT, 0x99n, lot([[IDT, 1, -1]])], [T_LOT, 0x55n, k === kept ? lot([]) : goodLot], [T_KEYS, 0x55n, k, G_LOTKEYS], [7, 1n, keep]]);
  fs.writeFileSync(path.join(root, 'full.nhd'), whole(state([taskList([old]), obj(1, -1, 7, 0)], 3), kept, kept));
  fs.writeFileSync(path.join(root, 'pages', 'page.0000000000000055.x.pkg'), pkg([[T_OBJS, 1n, state([obj(1, 1, 11, 1), obj(1, 3, 22, 0), obj(1, -1, 33, 0), token, taskList([-1])], 4)], [T_LOT, 0x55n, lot([[ID, 0, 0], [IDB]])], [T_KEYS, 0x55n, keys, G_LOTKEYS]]));
  const packages: [string, Buffer][] = [['package clean', whole(state(good(), 3), kept, keys)], ['package: kept resource changed', whole(state(good(), 3), Buffer.from('kepT'), keys)], ['package: wrong lot key table', whole(state(good(), 3), kept, Buffer.from('lot keyz'))]];
  return [...results, ...packages.map(([name, b], n) => {
    const file = path.join(root, `merged${n}.nhd`); fs.writeFileSync(file, b);
    const r = check(path.join(root, 'full.nhd'), path.join(root, 'pages'), file);
    return { name, code: verdict(r), first: r.errors[0] ?? '' };
  }), ...routing()];
  // the same, with the paged lot's routing cache in the input save and left out of the merged one
  function routing(): { name: string; code: number; first: string }[] {
    const clean = whole(state(good(), 3), kept, keys), before = whole(state([taskList([old]), obj(1, -1, 7, 0)], 3), kept, kept);
    const add = (b: Buffer, ...ids: bigint[]): Buffer => pkg([...openRes(b), ...ids.map((i): [number, bigint, Buffer] => [T_ROUTING, i, Buffer.from('routes')])]);
    const openRes = (b: Buffer): [number, bigint, Buffer, number][] => { const f = path.join(root, 'tmp.nhd'); fs.writeFileSync(f, b); return openPackage(f).map(r => [r.type, r.inst, r.read(), r.group]); };
    fs.writeFileSync(path.join(root, 'routed.nhd'), add(before, 0x55n, 0x99n));
    const list: [string, Buffer, boolean][] = [
      ['routing left out, clean', add(clean, 0x99n), true],
      ['routing left out without the option', add(clean, 0x99n), false],
      ['routing kept although asked out', add(clean, 0x55n, 0x99n), true],
      ['routing of another lot left out too', clean, true],
      ['routing left out and a kept resource changed', add(whole(state(good(), 3), Buffer.from('kepT'), keys), 0x99n), true],
    ];
    return list.map(([name, b, noRouting], n) => {
      const file = path.join(root, `routing${n}.nhd`); fs.writeFileSync(file, b);
      const r = check(path.join(root, 'routed.nhd'), path.join(root, 'pages'), file, false, noRouting);
      return { name, code: verdict(r), first: r.errors[0] ?? '' };
    });
  }
}

// one component (object 1) moved into the page inventory (record 2) that lists object 1
export function parentCheck(): [string, boolean][] {
  const kind = (name: string, fields: string[]): Buffer => Buffer.concat([Buffer.from([0]), text(name), Buffer.from([fields.length]), ...fields.flatMap(f => [text(f), Buffer.from([1])])]);
  const kinds = [kind('Comp', ['InventoryParent', 'mScriptObject']), kind('Obj', []), kind('Sims3.Gameplay.Inventory', ['mItems']), kind('Sims3.Gameplay.InventoryItem', ['mObject'])];
  const rec = (c: number, ...refs: number[]): Buffer => Buffer.concat([Buffer.from([16]), le(c, ...refs.map(r => r + 1))]);
  const make = (recs: Buffer[]): State => {
    const body = Buffer.concat(recs), ot = 28 + body.length, ct = ot + 4 * recs.length, names = Buffer.concat(kinds);
    let at = 28;
    const offs = recs.map(r => { const o = at; at += r.length; return o; });
    return openState(Buffer.concat([le(1280, 0x534a424f, kinds.length, recs.length, ct, ot, ct + names.length), body, le(...offs), names, le(0)]));
  };
  const S = make([rec(0, -1, 1), rec(1), rec(1)]);
  const merged = (parent: number, object = 1): State => make([rec(0, parent, object), rec(1), rec(1), rec(2, 4), rec(3, 1), rec(2, 6), rec(3, 2)]);
  return [['right inventory', parentMoved(S, merged(3), 0)], ['not an inventory', !parentMoved(S, merged(4), 0)],
    ['inventory without the object', !parentMoved(S, merged(5), 0)], ['object changed too', !parentMoved(S, merged(3, 2), 0)]];
}

export function ownCheck(): [string, boolean][] {
  const kinds = [cls('Obj', []), cls('Ts3Fixes.Hook', [])];
  const make = (classes: number[], extra: Buffer[] = []): State => {
    const recs = [...classes.map(c => Buffer.concat([Buffer.from([16]), le(c)])), ...extra], body = Buffer.concat(recs), ot = 28 + body.length, ct = ot + 4 * recs.length, table = Buffer.concat(kinds);
    let at = 28;
    const offs = recs.map(r => { const o = at; at += r.length; return o; });
    return openState(Buffer.concat([le(1280, 0x534a424f, kinds.length, recs.length, ct, ot, ct + table.length), body, le(...offs), table, le(0)]));
  };
  const S = make([1, 0]), run = (M: State): [number, number] => { let stop = 0, note = 0; ownClasses(S, M, () => stop++, k => { if (k.startsWith('own class uses')) note++; }); return [stop, note]; };
  const is = (M: State, stop: number, note: number): boolean => String(run(M)) === String([stop, note]);
  return [['unchanged input: note only', is(make([1, 0]), 0, 1)], ['use added in a normal record', is(make([1, 1]), 1, 1)], ['use moved to another record', is(make([0, 1]), 1, 0)],
    ['use in an appended record', is(make([1, 0, 1]), 1, 1)], ['unreadable appended record with the name', is(make([1, 0], [Buffer.from('\x63Ts3Fixes.Hook')]), 1, 1)]];
}

if (import.meta.main && process.argv[2] === '--self-check') {
  for (const [n, ok] of ownCheck()) { console.log(`${ok ? 'ok  ' : 'FAIL'} own class, ${n}`); if (!ok) process.exitCode = 1; }
  for (const [n, ok] of parentCheck()) { console.log(`${ok ? 'ok  ' : 'FAIL'} InventoryParent, ${n}`); if (!ok) process.exitCode = 1; }
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'save-merge-reader-'));
  try {
    for (const [n, c] of selfCheck(root).entries()) {
      const ok = c.code === (/clean/.test(c.name) ? 0 : 1);
      console.log(`${ok ? 'ok  ' : 'FAIL'} ${c.name}: exit ${c.code} ${c.first.slice(0, 110)}`);
      if (!ok) process.exitCode = 1;
    }
  } finally { fs.rmSync(root, { recursive: true, force: true }); }
} else if (import.meta.main) {
  const noRouting = process.argv.includes('--no-routing'), a = process.argv.slice(2).filter(x => x !== '--no-routing');
  if (a.length !== 3) { console.log(USAGE); process.exit(2); }
  const r = check(a[0]!, a[1]!, a[2]!, false, noRouting);
  console.log(r.counts);
  for (const e of r.errors) console.log(e);
  const known = r.counts['own class uses already in the input save'];
  if (known) console.log(`NOTE: ${known} own class uses, all in the input save at the same record and item`);
  console.log(['GO', 'STOP', 'COULD NOT CHECK'][verdict(r)]);
  process.exitCode = verdict(r);
}
