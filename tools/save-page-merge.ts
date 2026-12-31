// Merges lot pages into a COPY of a save's script stream (docs/1060 sections 11.4, 11.8-11.11). Offline; the inputs are only read.
//   node tools/save-page-merge.ts <save.nhd> <page.pkg...> --out <dir> [--package <new.nhd> [--no-routing]]
//      writes objs.bin and lot-<id>.bin (with --package also a whole save, never over a file; --no-routing leaves
//      the paged lots' routing cache 046A7235 out of it), or refuses and writes nothing
//   node tools/save-page-merge.ts --self-check
import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join, resolve } from 'node:path';
import { readIndex, refpack } from './extract-assemblies.ts';
import { refpackPack, replaceResources, resourceKey, writePackage, type Stored } from './dbpf.ts';
import { readLot } from './save-lot-records.ts';
import { openObjs, parseRecord, T_OBJS, TAG, type Objs, type Site, type Task, type TscLayout } from './save-objs.ts';

const TSC = 'ScriptCore.TaskStateCollection', GROUP = 'ScriptCore.ScriptObjectGroup';
const T_LOT = 0x4d1a5589, T_KEYS = 0x05ed1226, G_LOTKEYS = 0xf0b54d, T_ROUTING = 0x046a7235;
// one object of these per world: a page's own would be read instead of, or beside, the save's
const ONCE = /^ScriptCore\.Simulator$|^Sims3\.SimIFace\.PersistStatic|AlarmManager|SimClockUtils|CASLogic/;
export class Refuse extends Error {}
const no = (why: string): never => { throw new Refuse(why); };

const i32 = (...v: number[]) => { const b = Buffer.alloc(4 * v.length); v.forEach((x, k) => b.writeInt32LE(x | 0, 4 * k)); return b; };
// EA reads some compressed ints sign-extended (bit 0x40 of the first byte), so a positive value never starts with that bit set
const vint = (v: number) => { const b = [v % 128]; for (v = Math.floor(v / 128); v; v = Math.floor(v / 128)) b.unshift(128 | v % 128); if (b[0] & 64) b.unshift(128); return Buffer.from(b); };
const vlen = (o: Buffer, at: number) => { let n = 1; while (o[at + n - 1] & 128) n++; return n; };

// 'num' = a method number inside a task body; the rest are parseRecord's sites
type Edit = { at: number; kind: Site['kind'] | 'num'; v: number; big?: true };
type Map_ = (s: Edit) => number; // the new value of a site
// o[from, to) with every site rewritten, from the back, so that a 'len' site sees how much the bytes inside its range grew
function rewrite(o: Buffer, from: number, to: number, edits: Edit[], map: Map_): Buffer {
  const out: Buffer[] = [], grown: [number, number][] = [];
  let end = to;
  for (const s of edits.filter(x => x.at >= from && x.at < to).sort((a, b) => b.at - a.at)) {
    const fixed = s.kind === 'ref' || s.kind === 'cls' || s.kind === 'key' || s.kind === 'native';
    const old = fixed ? 4 : vlen(o, s.at);
    // a value that does not move keeps its bytes, whatever their width
    const v = s.kind !== 'len' ? map(s) : s.v > 0x7fffffff ? s.v : s.v + grown.reduce((n, [at, d]) => at >= s.at + old && at < s.at + old + s.v ? n + d : n, 0);
    const now = v === s.v ? o.subarray(s.at, s.at + old) : fixed ? i32(v) : vint(v + (s.big ? 1 : 0));
    grown.push([s.at, now.length - old]);
    out.push(o.subarray(s.at + old, end), now); end = s.at;
  }
  out.push(o.subarray(from, end));
  return Buffer.concat(out.reverse());
}

type Coll = { o: Buffer; sites: Site[]; tasks: Task[]; at: TscLayout; map: Map_ };
function readColl(S: Objs, i: number, map: Map_): Coll {
  const tasks: Task[] = [], at: TscLayout = { bodies: [], methodAt: [], table: 0, methods: 0 };
  const sites = parseRecord(S, i, tasks, at);
  for (const t of tasks) if (t.state === 'asleep' && t.native !== -1) no(`native yield number ${t.native} (only -1 can be moved)`);
  return { o: S.o, sites, tasks, at, map };
}
// one collection payload out of several, the save's first: its task and method numbers stay
function mergeColls(parts: Coll[]): { payload: Buffer; tasks: number; methods: number; dups: number } {
  const methods: [number, number][] = [], known = new Map<string, number>(), bodies: (Buffer | number)[] = [];
  let dups = 0;
  parts.forEach((c, x) => {
    const num: number[] = [];
    for (let k = 0; k < c.at.methods; k++) {
      const at = c.at.table + 8 * k, ref = c.map({ at, kind: 'ref', v: c.o.readInt32LE(at) }), sum = c.o.readInt32LE(at + 4), id = `${ref}:${sum}`;
      const had = x ? known.get(id) : undefined;
      if (had !== undefined) { num.push(had); dups++; continue; }
      num.push(methods.length); if (!known.has(id)) known.set(id, methods.length); methods.push([ref, sum]);
    }
    c.at.bodies.forEach((b, t) => {
      if (typeof b === 'number') { bodies.push(b); return; }
      const nums: Edit[] = c.at.methodAt[t].map(at => { let v = 0, p = at; do v = v * 128 + (c.o[p] & 127); while (c.o[p++] & 128); return { at, kind: 'num', v }; });
      bodies.push(rewrite(c.o, b[0], b[1], [...c.sites, ...nums], s => s.kind === 'num' ? num[s.v] : c.map(s)));
    });
  });
  let at = 20 + 4 * bodies.length;
  const offs = bodies.map(b => typeof b === 'number' ? b : (at += b.length) - b.length);
  const payload = Buffer.concat([i32(257, bodies.length, 20, methods.length, at), i32(...offs), ...bodies.filter(b => typeof b !== 'number'), ...methods.map(m => i32(...m))]);
  return { payload, tasks: bodies.length, methods: methods.length, dups };
}

const classOf = (S: Objs, i: number) => S.o[S.off(i)] === TAG.Object ? S.classes[S.o.readInt32LE(S.off(i) + 1)]?.name ?? '' : '';
const extName = (S: Objs, i: number) => { let q = S.off(i) + 1, v = 0, x; do { x = S.o[q++]; v = v * 128 + (x & 127); } while (x & 128); return S.classes[v]?.name ?? ''; };
// our own record for an object outside the page: kind, id, then type, field and key as text; it may never reach a save
type Token = { kind: number; id: bigint; text: string; type: string; field: string };
function tokenAt(S: Objs, i: number): Token | null {
  if (S.o[S.off(i)] !== TAG.External || !/(^|\.)RcToken$/.test(extName(S, i))) return null;
  let q = S.off(i) + 1; q += vlen(S.o, q);
  const kind = S.o.readInt32LE(q), id = S.o.readBigUInt64LE(q + 4), t: string[] = []; q += 12;
  while (q < S.off(i + 1)) { let n = 0, sh = 0, b; do { b = S.o[q++]; n |= (b & 127) << sh; sh += 7; } while (b & 128); t.push(S.o.toString('utf8', q, q += n)); }
  if (q !== S.off(i + 1) || t.length !== 3) no(`token record ${i} not consumed exactly`);
  return { kind, id, text: t.filter(Boolean).join(' '), type: t[0], field: t[1] };
}
const STATIC = new Set([2, 3, 8]); // a type, field and key of the running game
// The save has no token for a static, but EA wrote the object it names as an ordinary record, shared by every live holder.
// So: from the page's owners of the declaring type, note the field path to the site, walk the same path from the save's records
// of the owner's own class, and accept only one distinct target. Kind 2 (type, field) only.
// shortcut: the save stream has no class hierarchy, so a subclass is one whose short name starts with the declaring type's
// (ChairDiningPatioPlastic for ChairDining); other subclasses refuse. Read the hierarchy from the assemblies if that costs lots.
// shortcut: needs a live instance of the declaring type elsewhere in the save; else the page writer must store the static's bytes.
function staticResolver(save: Objs, P: Objs, all: Site[][]): (v: number, t: Token) => { hits: number[]; paths: number } {
  const byClass = new Map<string, number[]>(), saved = new Map<number, Site[]>(), back = new Map<number, { i: number; f: string }[]>();
  for (let i = 0; i < save.n; i++) { const c = classOf(save, i); if (!c) continue; const a = byClass.get(c); if (a) a.push(i); else byClass.set(c, [i]); }
  all.forEach((s, i) => { for (const x of s) if (x.kind === 'ref' && x.v) { const a = back.get(x.v - 1), e = { i, f: x.f ?? '' }; if (a) a.push(e); else back.set(x.v - 1, [e]); } });
  const refsIn = (i: number, f: string) => { let s = saved.get(i); if (!s) saved.set(i, s = parse(save, i, 'save')); return s.filter(x => x.kind === 'ref' && x.v && (x.f ?? '') === f).map(x => x.v - 1); };
  const short = (c: string) => c.slice(c.lastIndexOf('.') + 1);
  return (v, t) => {
    const hits = new Set<number>(); let paths = 0;
    for (const site of back.get(v) ?? []) {
      // shortest field paths, holder back to an owner of the declaring type
      let level = [{ i: site.i, steps: [site.f] }]; const seen = new Set([site.i]); let found: typeof level = [];
      for (let depth = 0; depth < 6 && level.length && !found.length; depth++) {
        found = level.filter(n => short(classOf(P, n.i)).startsWith(short(t.type)));
        if (!found.length) level = level.flatMap(n => (back.get(n.i) ?? []).filter(b => !seen.has(b.i) && seen.add(b.i)).map(b => ({ i: b.i, steps: [b.f, ...n.steps] })));
      }
      if (!found.length) return { hits: [], paths: 0 };
      for (const { cls, steps } of new Map(found.map(n => { const cls = classOf(P, n.i); return [`${cls}/${n.steps.join('/')}`, { cls, steps: n.steps }]; })).values()) {
        let at = new Set(byClass.get(cls));
        for (const f of steps) at = new Set([...at].flatMap(i => refsIn(i, f)));
        if (!at.size) return { hits: [], paths: 0 }; // every path must be answered, or the site is unknown
        for (const i of at) hits.add(i);
        paths++;
      }
    }
    return { hits: [...hits], paths };
  };
}
// what a token's id can name in the save: objects through the lot records, lots through their own record (tag, class, id)
function targets(save: Objs, saveLots: LotRes[]): { objects: Map<bigint, number[]>; lots: Map<bigint, number[]> } {
  const objects = new Map<bigint, number[]>(), lots = new Map<bigint, number[]>();
  const add = (m: Map<bigint, number[]>, id: bigint, v: number) => { const a = m.get(id); if (a) a.push(v); else m.set(id, [v]); };
  for (const l of saveLots) for (const x of parseLot(l.data, lotCls(save), `save lot ${l.inst}`).objs) add(objects, x.id, x.script?.v ?? -1);
  for (let i = 0; i < save.n; i++) if (/^Sims3\.Gameplay\.Core\.(World)?Lot$/.test(classOf(save, i)) && save.off(i + 1) - save.off(i) === 13) add(lots, save.o.readBigUInt64LE(save.off(i) + 5), i);
  return { objects, lots };
}
const INV = 'Sims3.Gameplay.Inventory', CONTAINER = /^$|^System\.Collections\.|^Sims3\.Gameplay\.Utilities\.ListSorted`1<|^Sims3\.Gameplay\.Inventory(Stack|Item)$/; // '' = an array
// the InventoryParent field of each object's item component
function itemParents(save: Objs): Map<number, { at: number; v: number }[]> {
  const m = new Map<number, { at: number; v: number }[]>(), cls = new Set(save.classes.flatMap((c, i) => c.fields?.some(f => f.name === 'InventoryParent') ? [i] : []));
  for (let i = 0; i < save.n; i++) {
    if (save.o[save.off(i)] !== TAG.Object || !cls.has(save.o.readInt32LE(save.off(i) + 1))) continue;
    const s = parse(save, i, 'save'), p = s.find(x => x.f === 'InventoryParent'), obj = s.find(x => x.f === 'mScriptObject')?.v;
    if (p && obj) (m.get(obj - 1) ?? m.set(obj - 1, []).get(obj - 1)!).push({ at: p.at, v: p.v });
  }
  return m;
}
// the objects outside the page that its inventories list
function pageItems(P: Objs, all: Site[][], tokens: (Token | null)[], who: string): { inv: number; item: number }[] {
  const r: { inv: number; item: number }[] = [], listed = new Set<number>(), isItem = (i: number) => classOf(P, i) === `${INV}Item`;
  for (let inv = 0; inv < P.n; inv++) {
    if (classOf(P, inv) !== INV) continue;
    const seen = new Set<number>(), items = new Set<number>(), q = all[inv].flatMap(s => s.v && (s.f === 'mItems' || s.f === 'mInventoryItems') ? [s.v - 1] : []);
    for (let i; (i = q.pop()) !== undefined;) {
      if (seen.has(i) || tokens[i] || !CONTAINER.test(classOf(P, i))) continue; seen.add(i);
      if (!isItem(i)) { for (const s of all[i]) if (s.kind === 'ref' && s.v) q.push(s.v - 1); continue; }
      const o = all[i].find(s => s.f === 'mObject')?.v; if (!o) no(`${who}: inventory item ${i} has no object`);
      listed.add(i); if (tokens[o! - 1]) items.add(o! - 1);
    }
    for (const item of items) { if (tokens[item]!.kind !== 1) no(`${who}: inventory item is a token of kind ${tokens[item]!.kind}`); r.push({ inv, item }); }
  }
  for (let i = 0; i < P.n; i++) if (isItem(i) && !listed.has(i) && all[i].some(s => s.v && tokens[s.v - 1])) no(`${who}: inventory item ${i} is in no inventory of the page`);
  return r;
}
const tscAt = (S: Objs) => { const at: number[] = []; for (let i = 0; i < S.n; i++) if (classOf(S, i) === TSC) at.push(i); return at; };
function parse(S: Objs, i: number, who: string): Site[] {
  try { return parseRecord(S, i); } catch (e) { return no(`${who}: record ${i} (${classOf(S, i)}) not consumed exactly: ${(e as Error).message}`); }
}
const keysOf = (S: Objs) => Array.from({ length: S.keys }, (_, k) => S.o.subarray(S.o.length - 16 * (S.keys - k), S.o.length - 16 * (S.keys - k - 1)));
export type Moved = { ref: (v: number) => number; tasksBefore: number; tasks: number };
export type Merged = { objs: Buffer; moved: Moved[]; records: number; refs: number; tasks: number; methods: number; fixed: Map<number, { was: number; now: number }>; statics: number }; // fixed = reference sites of the save's stream that now name a page record

// the pages' records after the save's; the save's records keep their bytes except its task collection
export function mergeStreams(save: Objs, pages: Objs[], saveLots: LotRes[] = []): Merged {
  if (save.off(0) !== 28) no('save: records do not start at 28');
  groupIds([save, ...pages]);
  const names = targets(save, saveLots);
  const own = tscAt(save); if (own.length !== 1) no(`save: ${own.length} task collections`);
  const classes = save.classes.map(c => c.raw!), clsId = new Map(classes.map((r, i) => [r.toString('hex'), i] as const));
  const keys = keysOf(save), keyId = new Map(keys.map((k, i) => [k.toString('hex'), i] as const));
  const intern = (list: Buffer[], ids: Map<string, number>, b: Buffer) => { const h = b.toString('hex'); let i = ids.get(h); if (i === undefined) { ids.set(h, i = list.length); list.push(b); } return i; };
  let refs = 0, n = save.n, statics = 0;
  const count = (s: Site[]) => { for (const x of s) if (x.kind === 'ref') refs++; };
  for (let i = 0; i < save.n; i++) count(parse(save, i, 'save'));
  const colls = [readColl(save, own[0], s => s.v)];
  const out: Buffer[] = [], moved: Moved[] = [], fixed: Merged['fixed'] = new Map(), parents = itemParents(save), live = new Set([...names.objects.values()].flat());
  let tasks = colls[0].tasks.length;
  pages.forEach((P, x) => {
    const who = `page ${x}`, tsc = tscAt(P); if (tsc.length > 1) no(`${who}: ${tsc.length} task collections`);
    const base = n, cls = P.classes.map(c => /(^|\.)RcToken$/.test(c.name) ? -1 : intern(classes, clsId, c.raw!)), // our own class stays out of the save
      key = keysOf(P).map(k => intern(keys, keyId, k));
    const oldInv = new Map<number, number>(), newInv = new Map<number, number>();
    const tokens = Array.from({ length: P.n }, (_, i) => tokenAt(P, i)), to = new Int32Array(P.n); // to = new number + 1
    let next = base; for (let i = 0; i < P.n; i++) if (i === tsc[0]) to[i] = own[0] + 1; else if (!tokens[i]) to[i] = ++next;
    const ref = (v: number) => !v ? 0 : to[v - 1] || no(`${who}: something refers to token record ${v - 1}, which has no record in the save`);
    const map: Map_ = s => s.kind === 'ref' ? ref(s.v) : s.kind === 'cls' || s.kind === 'vcls' ? cls[s.v] : s.kind === 'key' ? key[s.v] : s.v;
    const all = Array.from({ length: P.n }, (_, i) => {
      if (tokens[i]) return [];
      if (P.o[P.off(i)] === TAG.External) no(`${who}: record ${i} is an external ${extName(P, i)}`);
      if (ONCE.test(classOf(P, i))) no(`${who}: record ${i} is a ${classOf(P, i)}, one per world`);
      const sites = parse(P, i, who); count(sites);
      const h = sites.find(s => s.kind === 'native' && s.v !== -1); if (h) no(`${who}: record ${i} holds a live native handle ${h.v}`);
      return sites;
    });
    // the page-out writes a token for everything outside the page, used or not: only the ones a record names matter
    let resolve: ReturnType<typeof staticResolver> | undefined;
    for (const v of new Set(all.flatMap(s => s.flatMap(x => x.kind === 'ref' && x.v ? [x.v - 1] : [])))) {
      const t = tokens[v]; if (!t) continue;
      if (STATIC.has(t.kind)) {
        const r = t.kind === 2 ? (resolve ??= staticResolver(save, P, all))(v, t) : { hits: [], paths: 0 };
        if (r.hits.length !== 1) no(`${who}: record ${v} stands for the static ${t.text}: ${r.hits.length} candidate records in the save, 1 expected`);
        to[v] = r.hits[0] + 1; statics++; continue;
      }
      const named = t.kind === 1 ? names.objects : t.kind === 7 ? names.lots : no(`${who}: record ${v} is a stand-in token of kind ${t.kind}, id ${t.id.toString(16)}: not supported`);
      const hits = named.get(t.id) ?? [];
      if (hits.length !== 1 || hits[0] < 0) no(`${who}: ${t.kind === 1 ? 'object' : 'lot'} ${t.id.toString(16)} has ${hits.length} records in the save${hits[0] < 0 ? ', none with a script' : ''}, 1 expected`);
      to[v] = hits[0] + 1;
    }
    // the page-out left the old, emptied inventory behind: a kept item must name the page's
    for (const { inv, item } of pageItems(P, all, tokens, who)) {
      const obj = to[item] - 1, name = `item ${tokens[item]!.id.toString(16)}`, sites = parents.get(obj) ?? [];
      if (sites.length !== 1) no(`${who}: ${name} has ${sites.length} InventoryParent fields in the save, 1 expected`);
      const { at, v } = sites[0]; if (fixed.has(at)) no(`${who}: ${name} is in two inventories`);
      if (v) {
        const ownerIn = (S: Objs, s: Site[]) => { const x = s.find(x => x.f === 'Owner')?.v; return x ? { i: x - 1, cls: classOf(S, x - 1) } : null; };
        const was = classOf(save, v - 1) === INV ? ownerIn(save, parse(save, v - 1, 'save')) : no(`${who}: ${name} has a parent that is no inventory`), is = ownerIn(P, all[inv]);
        if (was && live.has(was.i)) no(`${who}: ${name} is in the inventory of another object, a ${was.cls} still in the save`);
        if (was && was.cls !== is?.cls) no(`${who}: ${name} was in the inventory of a ${was.cls}, the page has it in that of a ${is?.cls}`);
        if ((oldInv.get(v) ?? inv) !== inv || (newInv.get(inv) ?? v) !== v) no(`${who}: the items of page inventory ${inv} do not share one old inventory`);
        oldInv.set(v, inv); newInv.set(inv, v);
      }
      fixed.set(at, { was: v, now: to[inv] });
    }
    const c = tsc.length ? readColl(P, tsc[0], map) : null; if (c) colls.push(c);
    const o = moveGroupTasks(P, all, tasks, c?.tasks.length ?? 0, who);
    for (let i = 0; i < P.n; i++) if (i !== tsc[0] && !tokens[i]) { out.push(rewrite(o, P.off(i), P.off(i + 1), all[i], map)); n++; }
    moved.push({ ref, tasksBefore: tasks, tasks: c?.tasks.length ?? 0 }); tasks += c?.tasks.length ?? 0;
  });
  const col = mergeColls(colls);
  const recs = Array.from({ length: save.n }, (_, i) => save.o.subarray(save.off(i), save.off(i + 1)));
  if (fixed.size) {
    const o = Buffer.from(save.o); for (const [at, x] of fixed) o.writeInt32LE(x.now, at);
    for (let i = 0; i < save.n; i++) recs[i] = o.subarray(save.off(i), save.off(i + 1));
  }
  recs[own[0]] = Buffer.concat([recs[own[0]].subarray(0, 5), col.payload]);
  for (const r of out) recs.push(r);
  let at = 28; const offs = recs.map(r => (at += r.length) - r.length);
  const tab = Buffer.alloc(4 * offs.length); offs.forEach((v, k) => tab.writeUInt32LE(v, 4 * k));
  const ct = Buffer.concat(classes), head = Buffer.concat([i32(1280), Buffer.from('OBJS'), i32(classes.length, recs.length, at + tab.length, at, at + tab.length + ct.length)]);
  const objs = Buffer.concat([head, ...recs, tab, ct, i32(keys.length), ...keys]);
  return { objs, moved, records: n, refs: refs - col.dups, tasks: col.tasks, methods: col.methods, fixed, statics };
}
// the output read back: every record consumed exactly, and the counts add up
export function verify(m: Merged): void {
  const S = openObjs(m.objs);
  if (S.n !== m.records) no(`output: ${S.n} records, expected ${m.records}`);
  let refs = 0; const at = tscAt(S);
  for (let i = 0; i < S.n; i++) for (const s of parse(S, i, 'output')) if (s.kind === 'ref') refs++;
  if (refs !== m.refs) no(`output: ${refs} references, expected ${m.refs}`);
  const tasks: Task[] = []; if (at.length === 1) parseRecord(S, at[0], tasks);
  if (at.length !== 1 || tasks.length !== m.tasks) no(`output: ${at.length} task collections with ${tasks.length} tasks, expected 1 with ${m.tasks}`);
}

// the task numbers a page's object groups hold (ScriptObjectGroup > ScriptObjectGroupData.mTaskIndices > List<Int32> > array),
// moved by the save's task count, in a copy of the page's stream
function moveGroupTasks(P: Objs, sites: Site[][], by: number, tasks: number, who: string): Buffer {
  const uses = new Map<number, number>(); for (const r of sites) for (const s of r) if (s.kind === 'ref' && s.v) uses.set(s.v, (uses.get(s.v) ?? 0) + 1);
  const o = Buffer.from(P.o);
  const refsOf = (i: number) => sites[i].filter(s => s.kind === 'ref');
  const own = (v: number) => uses.get(v) === 1 ? v - 1 : no(`${who}: a task number list is shared by ${uses.get(v)} references`);
  const add = (at: number) => { const v = o.readInt32LE(at); if (v >= tasks) no(`${who}: group task number ${v} of ${tasks}`); if (v >= 0) o.writeInt32LE(v + by, at); };
  for (let i = 0; i < P.n; i++) {
    if (classOf(P, i) !== GROUP) continue;
    const data = refsOf(i)[0]?.v; if (!data) continue;
    const k = P.classes[o.readInt32LE(P.off(data - 1) + 1)]?.fields?.findIndex(f => f.name === 'mTaskIndices') ?? -1;
    if (k < 0 || refsOf(data - 1).length !== 3) no(`${who}: record ${data - 1} is not the group data with mTaskIndices`);
    const list = refsOf(data - 1)[k].v; if (!list) continue;
    const items = refsOf(own(list))[0]?.v; if (!items) continue;
    const a = P.off(own(items)), count = o.readInt32LE(a + 1), code = o[a + 5];
    if (o[a] !== TAG.Array || code !== TAG.I32 && code !== TAG.Ref) no(`${who}: task number list of an unknown type`);
    for (let j = 0; j < count; j++) {
      if (code === TAG.I32) { add(a + 6 + 4 * j); continue; }
      const v = o.readInt32LE(a + 6 + 4 * j); if (!v) continue;
      const b = P.off(own(v)); if (o[b] !== TAG.I32) no(`${who}: task number of an unknown type`);
      add(b + 1);
    }
  }
  return o;
}

export type LotRes = { inst: bigint; data: Buffer };
// the one empty section seen: 257, 0 entries, then offsets 28, 0, 28, 28
export const EMPTY_NOBJ = Buffer.concat([Buffer.from('NOBJ'), i32(257, 0, 28, 0, 28, 28)]);
// cuts the empty NOBJ section for parsing only: a page lot record holds its offset and length where a save has 0, 0
function parseLot(data: Buffer, cls: (i: number) => string, who: string) {
  let p = 4; for (let t = 0; t < 2; t++) { let k = data.readUInt32LE(p); for (p += 4; k; k--) p += 8 + 12 * data.readUInt32LE(p + 4); } p += 16;
  const off = data.readUInt32LE(p), len = data.readUInt32LE(p + 4); let work = data;
  if (off || len) {
    if (off + len !== data.length || data.toString('latin1', off, off + 4) !== 'NOBJ') no(`${who}: unknown trailing section`);
    if (!data.subarray(off).equals(EMPTY_NOBJ)) no(`${who}: non-empty NOBJ (${len} bytes)`);
    work = Buffer.from(data.subarray(0, off)); work.writeUInt32LE(0, p); work.writeUInt32LE(0, p + 4);
  }
  try { return readLot(work, cls); } catch (e) { return no(`${who}: ${(e as Error).message}`); }
}
// Objects of a lot that is out are in no lot record. If something live still refers to one, the save holds a dead copy of it and nothing says which page
// object it was. The dead copy is known by class only, so a page is refused when it has an object of that class.
// shortcut: a dead object of the same class that never was on this lot refuses it too; narrow it once a save written with a lot out was read
type Outside = { cls: string; text: string };
function outsideRefs(save: Objs, saveLots: LotRes[], pages: { S: Objs; lots: LotRes[] }[], m: Merged): Outside[] {
  const live = new Set<number>(), scripts = new Set<string>();
  for (const l of saveLots) for (const x of parseLot(l.data, lotCls(save), `save lot ${l.inst}`).objs) if (x.script && x.script.v >= 0) live.add(x.script.v);
  for (const [k, P] of pages.entries()) for (const l of P.lots) for (const x of parseLot(l.data, lotCls(P.S), `page ${k} lot ${l.inst}`).objs) if (x.script) scripts.add(x.script.name);
  const dead = new Uint8Array(save.n), indeg = new Uint32Array(save.n), old: number[] = [], refs: { v: number; f?: string }[][] = [];
  for (let i = 0; i < save.n; i++) {
    if (!live.has(i) && scripts.has(classOf(save, i))) dead[i] = 1;
    refs.push(parse(save, i, 'save').flatMap(s => {
      if (s.kind !== 'ref' || !s.v || s.v - 1 === i) return [];
      if (m.fixed.has(s.at)) { old.push(s.v - 1); return []; }
      indeg[s.v - 1]++; return [{ v: s.v - 1, f: s.f }];
    }));
  }
  const walk = (from: number[], seen: Uint8Array, hit?: (i: number, r: { v: number; f?: string }, up: Int32Array) => void) => {
    const q = from.filter(i => !seen[i]), up = new Int32Array(save.n).fill(-1); for (const i of q) seen[i] = 1;
    for (let h = 0; h < q.length; h++) for (const r of refs[q[h]]) { if (hit && dead[r.v]) hit(q[h], r, up); else if (!seen[r.v]) { seen[r.v] = 1; up[r.v] = q[h]; q.push(r.v); } }
    return seen;
  };
  const all = Array.from({ length: save.n }, (_, i) => i), found: Outside[] = [], short = (i: number) => classOf(save, i).split('.').pop() || 'array';
  const gone = walk([...old, ...all.filter(i => dead[i])], new Uint8Array(save.n)); // what only the dead side may hold
  const hit = (i: number, r: { v: number; f?: string }, up: Int32Array) => {
    const path = [`${short(i)}${r.f ? `.${r.f}` : ''}`]; for (let a = up[i]; a >= 0 && path.length < 4; a = up[a]) path.unshift(short(a));
    found.push({ cls: classOf(save, r.v), text: `save record ${i} (${path.join(' > ')}) refers to a ${short(r.v)} that is in no lot record, and nothing says which page object it was` });
  };
  // old inventories lost their last reference by the repair, so they are no starting points
  const isOld = new Set(old), seen = walk(all.filter(i => live.has(i) || !indeg[i] && !dead[i] && !isOld.has(i)), new Uint8Array(save.n), hit);
  walk(all.filter(i => !gone[i]), seen, hit); // a live ring without a starting point
  return found;
}
const lotCls = (S: Objs) => (i: number) => i < S.n ? classOf(S, i) : '';
// page lot records in the output's record and task numbers; matched = the save has a lot record with the same id
export function moveLots(save: Objs, saveLots: LotRes[], pages: { S: Objs; lots: LotRes[] }[], m: Merged): { inst: bigint; page: number; data: Buffer; matched: boolean }[] {
  const ids = new Set<bigint>(), groups = new Map<bigint, number>(), paged = new Set<bigint>();
  const claim = (id: bigint, who: string) => { if (ids.has(id)) no(`${who}: object id ${id} twice`); ids.add(id); };
  const held = new Map<bigint, number>(); // objects the save's own record of a lot still holds
  for (const l of saveLots) { const L = parseLot(l.data, lotCls(save), `save lot ${l.inst}`); groups.set(l.inst, L.group); held.set(l.inst, L.objs.length); for (const x of L.objs) claim(x.id, 'save'); }
  const outside = outsideRefs(save, saveLots, pages, m);
  return pages.flatMap((P, page) => P.lots.map(l => {
    if (paged.has(l.inst)) no(`page ${page}: a second page for lot ${l.inst}`);
    paged.add(l.inst);
    // the page's record replaces the save's: whatever the save still holds there would be gone
    if (held.get(l.inst)) no(`page ${page}: lot ${l.inst} still has ${held.get(l.inst)} objects in the save`);
    const who = `page ${page} lot ${l.inst}`, L = parseLot(l.data, lotCls(P.S), who), M = m.moved[page], data = Buffer.from(l.data);
    const rec = (v: number) => v >= 0 && v < P.S.n ? M.ref(v + 1) - 1 : no(`${who}: record number ${v} of ${P.S.n}`);
    const lost = outside.find(r => L.objs.some(x => x.script?.name === r.cls)); if (lost) no(`${who}: ${lost.text}`);
    for (const x of L.objs) {
      claim(x.id, who); const s = x.script; if (!s) continue;
      if (s.v !== -1) data.writeInt32LE(rec(s.v), s.at);
      if (s.stack !== -1) { if (s.stack < 0 || s.stack >= M.tasks) no(`${who}: stack ${s.stack} of ${M.tasks} tasks`); data.writeInt32LE(s.stack + M.tasksBefore, s.at + 4); }
    }
    const to = groups.get(l.inst);
    if (to !== undefined) data.writeUInt32LE(to, L.groupAt); else if (L.group !== 0xffffffff) data.writeUInt32LE(rec(L.group), L.groupAt);
    return { inst: l.inst, page, data, matched: to !== undefined };
  }));
}
// group ids are unique over the save and the pages
function groupIds(streams: Objs[]): void {
  const ids = new Set<bigint>();
  for (const S of streams) for (let i = 0; i < S.n; i++) if (classOf(S, i) === GROUP) { const id = S.o.readBigUInt64LE(S.off(i) + 5); if (ids.has(id)) no(`object group id ${id} twice`); ids.add(id); }
}

// synthetic stream: classes are named, without fields; a record is [class, payload] (object) or a raw Buffer
export function synth(names: string[], recs: ([string, Buffer] | Buffer)[], keys: Buffer[] = [], fields: Record<string, string[]> = {}): Objs {
  const body = recs.map(r => Buffer.isBuffer(r) ? r : Buffer.concat([Buffer.from([TAG.Object]), i32(names.indexOf(r[0])), r[1]]));
  let at = 28; const offs = body.map(r => (at += r.length) - r.length), tab = i32(...offs);
  const ct = Buffer.concat(names.map(s => Buffer.concat([Buffer.from([0, s.length]), Buffer.from(s),
    fields[s] ? Buffer.concat([Buffer.from([fields[s].length]), ...fields[s].map(f => Buffer.from([f.length, ...Buffer.from(f), TAG.Ref]))]) : Buffer.from([127])])));
  const head = Buffer.concat([i32(1280), Buffer.from('OBJS'), i32(names.length, body.length, at + tab.length, at, at + tab.length + ct.length)]);
  return openObjs(Buffer.concat([head, ...body, tab, ct, i32(keys.length), ...keys]));
}
// a collection with one asleep task (callback and yielded method = ref m, one frame whose `this` is ref m) and one task not asleep
export function synthColl(m: number, native = 127): Buffer {
  const body = Buffer.concat([Buffer.from([127]), i32(m), Buffer.from([native]), i32(m), Buffer.from([1, 0, 1, 2, 3, 4, 5, TAG.Ref]), i32(m), Buffer.from([0, 0])]);
  return Buffer.concat([i32(257, 2, 20, 1, 28 + body.length, 28, -1), body, i32(m, 77)]);
}
function selfCheck(): void {
  const S = 'System.String', str = (t: string): [string, Buffer] => [S, Buffer.from([t.length, ...Buffer.from(t)])];
  const save = synth([TSC, S], [[TSC, synthColl(2)], str('a')]);
  // page: its own class order, a string, its collection, a list (stand-in: one ref) pointing at the collection
  const L = 'System.Collections.ArrayList', page = () => synth([S, L, TSC], [str('b'), [TSC, synthColl(1)], [L, i32(2)]]);
  const m = mergeStreams(save, [page()]); verify(m);
  const O = openObjs(m.objs);
  assert.deepEqual([m.records, m.tasks, m.methods, m.refs], [4, 4, 2, 4 + 4 + 1]);
  assert.deepEqual(O.classes.map(c => c.name), [TSC, S, L]);
  assert.deepEqual([classOf(O, 2), classOf(O, 3)], [S, L]);
  assert.equal(O.o.readInt32LE(O.off(3) + 5), 1); // the ref to the page's collection is now the save's
  const tasks: Task[] = [], sites = parseRecord(O, 0, tasks);
  assert.deepEqual(sites.filter(s => s.kind === 'ref').map(s => s.v), [2, 2, 2, 3, 3, 3, 2, 3]);
  assert.deepEqual(tasks.map(t => t.state === 'asleep' ? t.method : t.state), [2, 'awake', 3, 'awake']);
  assert.deepEqual(m.moved[0], { ref: m.moved[0].ref, tasksBefore: 2, tasks: 2 });
  // same method (same new ref and checksum) is listed once, another checksum is not; method numbers follow
  const c = readColl(save, 0, s => s.v);
  assert.equal(mergeColls([c, c]).methods, 1);
  const other = Buffer.from(synthColl(2)); other.writeInt32LE(78, other.length - 4);
  const two = mergeColls([c, readColl(synth([TSC, S], [[TSC, other], str('a')]), 0, s => s.v)]);
  assert.equal(two.methods, 2); assert.equal(two.payload[two.payload.readInt32LE(28) + 11], 1);
  // a Protected block around a type number that grows to two bytes: the block length grows with it
  const w = Buffer.from([2, 2, 0, 0]);
  assert.deepEqual([...rewrite(w, 0, 4, [{ at: 0, kind: 'len', v: 2 }, { at: 1, kind: 'vcls', v: 2 }], () => 200)], [3, 129, 72, 0, 0]);
  // a number that stays keeps its bytes (80 53 is class 83, 53 alone reads negative); a moved one never starts signed
  const wide = Buffer.from([0x80, 0x53, 0x80, 0x01, 5]), cv = (at: number, v: number): Edit => ({ at, kind: 'vcls', v });
  assert.deepEqual([...rewrite(wide, 0, 5, [cv(0, 83), cv(2, 1), cv(4, 5)], s => s.v)], [...wide]);
  assert.deepEqual([...rewrite(wide, 0, 5, [cv(4, 5)], () => 83)], [0x80, 0x53, 0x80, 0x01, 0x80, 0x53]);
  // group task numbers, inline and boxed; lot record script, stack, group
  const G = 'ScriptCore.ScriptObjectGroup', D = 'ScriptCore.ScriptObjectGroupData', LI = 'System.Collections.Generic.List`1';
  const id = (v: number) => { const b = Buffer.alloc(8); b.writeBigUInt64LE(BigInt(v)); return b; };
  const arr = (code: number, ...v: number[]) => Buffer.concat([Buffer.from([TAG.Array]), i32(v.length), Buffer.from([code]), i32(...v)]);
  const grouped = (gid: number, items: Buffer, more: Buffer[] = []) => synth([TSC, G, D, LI], [[TSC, synthColl(0, 127)], [G, Buffer.concat([id(gid), i32(3)])],
    [D, i32(0, 0, 4)], [LI, i32(5)], items, ...more], [], { [D]: ['mObjects', 'mObjectGuids', 'mTaskIndices'] });
  const gsave = grouped(1, arr(TAG.I32, 0));
  const taskNo = (items: Buffer, more: Buffer[] = []) => { const r = mergeStreams(gsave, [grouped(2, items, more)]); verify(r); const O2 = openObjs(r.objs); return { O2, at: O2.off(gsave.n + 3) }; };
  const inline = taskNo(arr(TAG.I32, 1, -1));
  assert.deepEqual([inline.O2.o.readInt32LE(inline.at + 6), inline.O2.o.readInt32LE(inline.at + 10)], [3, -1]);
  const boxed = taskNo(arr(TAG.Ref, 6), [Buffer.concat([Buffer.from([TAG.I32]), i32(0)])]);
  assert.equal(boxed.O2.o.readInt32LE(boxed.O2.off(gsave.n + 4) + 1), 2);
  assert.equal(gsave.o.readInt32LE(gsave.off(4) + 6), 0); // the save's numbers stay

  const lot = (oid: number, v: number, stack: number, group = -1, nobj = 0) => {
    const b = Buffer.alloc(96);
    [[20, 0], [group, 36], [48, 40], [1, 44], [10, 56], [1, 60], [0x23177498, 64], [6, 74], [1, 78], [v, 84], [stack, 88]].forEach(([x, at]) => b.writeInt32LE(x, at));
    b.writeBigUInt64LE(BigInt(oid), 48); b.write('A', 82); b.writeUInt16LE(0x101, 92);
    if (!nobj) return b;
    const tail = Buffer.alloc(nobj); EMPTY_NOBJ.copy(tail);
    b.writeUInt32LE(96, 28); b.writeUInt32LE(nobj, 32);
    return Buffer.concat([b, tail]);
  };
  const lsave = synth([TSC, 'A', S], [[TSC, synthColl(3)], ['A', Buffer.alloc(0)], str('a')]);
  const lpage = () => synth([S, 'A', TSC], [str('b'), ['A', Buffer.alloc(0)], [TSC, synthColl(1)]]);
  const run = (saveLot: Buffer, pageLot: Buffer, at = 7n) => { const pg = { S: lpage(), lots: [{ inst: 7n, data: pageLot }] }; const r = mergeStreams(lsave, [pg.S]); return moveLots(lsave, [{ inst: at, data: saveLot }], [pg], r)[0]; };
  const emptied = (group: number) => { const b = Buffer.alloc(52); [[20, 0], [group, 36], [4, 40]].forEach(([x, at]) => b.writeInt32LE(x, at)); b.writeUInt16LE(0x101, 48); return b; };
  const got2 = run(emptied(2), lot(101, 1, 0, -1, 28));
  assert.deepEqual([got2.data.readInt32LE(84), got2.data.readInt32LE(88), got2.data.readInt32LE(36), got2.matched, got2.data.length], [4, 2, 2, true, 124]);
  assert.equal(run(emptied(2), lot(101, 1, -1)).data.readInt32LE(88), -1);

  // refusals
  const not = (f: () => unknown, why: RegExp) => assert.throws(f, (e: Error) => e instanceof Refuse && why.test(e.message));
  not(() => mergeStreams(synth([TSC, S], [[TSC, synthColl(2, 5)], str('a')]), []), /native yield number 5/);
  not(() => mergeStreams(save, [synth([S, TSC], [str('b'), [TSC, synthColl(1, 0)]])]), /native yield number 0/);
  not(() => mergeStreams(save, [synth([S], [['System.String', Buffer.from([1, 98, 0])]])]), /not consumed exactly: length/);
  not(() => mergeStreams(save, [synth([S], [Buffer.from([99])])]), /not consumed exactly: code 99/);
  not(() => run(lot(100, 1, 0), lot(100, 1, 0), 8n), /object id 100 twice/);
  not(() => run(lot(100, 1, 0), lot(101, 1, 0)), /lot 7 still has 1 objects in the save/);
  const both = [101, 102].map(oid => ({ S: lpage(), lots: [{ inst: 9n, data: lot(oid, 1, 0) }] }));
  not(() => moveLots(lsave, [], both, mergeStreams(lsave, both.map(p => p.S))), /second page for lot 9/);
  not(() => mergeStreams(gsave, [grouped(1, arr(TAG.I32))]), /object group id 1 twice/);
  not(() => run(emptied(2), lot(101, 1, 0, -1, 40)), /non-empty NOBJ/);
  not(() => run(emptied(2), lot(101, 1, 2)), /stack 2 of 2/);
  const H = 'ScriptCore.RouteHandleWrapper';
  not(() => mergeStreams(save, [synth([H], [[H, Buffer.concat([Buffer.alloc(2), i32(3)])]])]), /live native handle 3/);
  // a token nothing refers to is dropped and the numbers after it close up; a referenced one, and any other external record, is refused
  const TK = 'Ts3Fixes.RcToken', token = (kind: number, oid = 0, ...t: string[]) => Buffer.concat([Buffer.from([TAG.External, 0]), i32(kind), id(oid), ...[0, 1, 2].map(k => Buffer.from([(t[k] ?? '').length, ...Buffer.from(t[k] ?? '')]))]);
  const tpage = (to: number, name = TK) => synth([name, S, L], [token(2, 0, 'T', 'kX'), str('b'), [L, i32(to)]]);
  const dropped = mergeStreams(save, [tpage(2)]); verify(dropped);
  const D1 = openObjs(dropped.objs); assert.ok(!D1.classes.some(c => c.name === TK)); assert.deepEqual([D1.n, classOf(D1, 2), D1.o.readInt32LE(D1.off(3) + 5)], [4, S, 3]);
  not(() => mergeStreams(save, [tpage(1)]), /static T kX: 0 candidate records/);
  not(() => mergeStreams(save, [tpage(2, 'NRaas.Other')]), /external NRaas.Other/);
  // a static is answered by the one record live owners of the declaring type hold under the same field path
  const own2 = { O: ['h'], C: ['tun'] }, rf = (n: number) => Buffer.concat([Buffer.from([]), i32(n)]);
  const withOwners = (...tun: number[]) => synth([TSC, S, 'O', 'C'], [[TSC, synthColl(2)], str('a'), str('z'), ...tun.flatMap((v, k): [string, Buffer][] => [['O', rf(5 + 2 * k)], ['C', rf(v)]])], [], own2);
  const spage = () => synth([TK, 'O', 'C'], [token(2, 0, 'O', 'kTun'), ['O', rf(3)], ['C', rf(1)]], [], own2);
  const one = mergeStreams(withOwners(2, 2), [spage()]); verify(one);
  const Q = openObjs(one.objs); assert.deepEqual([one.statics, Q.o.readInt32LE(Q.off(Q.n - 1) + 5)], [1, 2]);
  not(() => mergeStreams(withOwners(2, 3), [spage()]), /2 candidate records/);
  not(() => dropped.moved[0].ref(1), /refers to token record 0/);
  // object and lot tokens become the one save record with that id; none, two, a scriptless one and an untested kind are refused
  const LT = 'Sims3.Gameplay.Core.Lot', named = (ids: number[]) => synth([TSC, 'A', LT], [[TSC, synthColl(0)], ['A', Buffer.alloc(0)], ...ids.map((x): [string, Buffer] => [LT, id(x)])]);
  const resolved = (kind: number, oid: number, lots: LotRes[], ids = [9]) => { const r = mergeStreams(named(ids), [synth([TK, S, L], [token(kind, oid), str('b'), [L, i32(1)]])], lots); verify(r); const R = openObjs(r.objs); return R.o.readInt32LE(R.off(R.n - 1) + 5) - 1; };
  const at = (inst: bigint, oid: number, v = 1): LotRes => ({ inst, data: lot(oid, v, -1) });
  assert.deepEqual([resolved(1, 100, [at(1n, 100), at(2n, 102)]), resolved(7, 9, [])], [1, 2]);
  not(() => resolved(1, 101, [at(1n, 100)]), /object 65 has 0 records/);
  not(() => resolved(1, 100, [at(1n, 100), at(2n, 100)]), /object 64 has 2 records/);
  not(() => resolved(1, 100, [at(1n, 100, -1)]), /none with a script/);
  not(() => resolved(7, 8, []), /lot 8 has 0 records/);
  not(() => resolved(7, 9, [], [9, 9]), /lot 9 has 2 records/);
  not(() => resolved(6, 9, []), /kind 6, id 9: not supported/);
  // a kept item names the page's inventory: item 100 (record 1) has component 2, whose parent is the old inventory 3 of the gone shelf 4
  const IC = 'X.ItemComponent', SH = 'X.Shelf', II = `${INV}Item`, F = { [IC]: ['InventoryParent', 'mScriptObject'], [INV]: ['Owner', 'mItems'], [II]: ['mObject'] };
  const kept = (parent = 4, more: [string, Buffer][] = [], owner = 5) => synth([TSC, 'A', IC, INV, SH, 'X.Other'], [[TSC, synthColl(0)], ['A', Buffer.alloc(0)], [IC, i32(parent, 2)], [INV, i32(owner, 0)], [SH, Buffer.alloc(0)], ...more], [], F);
  const LS = `Sims3.Gameplay.Utilities.ListSorted\`1<${II}>`, FL = { ...F, [LS]: ['mList'] }, holds = (...invs: number[]) => synth([TK, SH, INV, II, LS], [token(1, 100), [SH, Buffer.alloc(0)], [II, i32(1)], [LS, i32(3)], ...invs.map((x): [string, Buffer] => [INV, i32(2, x)])], [], FL);
  const adopt = (s: Objs, p: Objs, lots = [at(1n, 100)]) => { const r = mergeStreams(s, [p], lots); verify(r); return r; };
  for (const parent of [4, 0]) { const r = adopt(kept(parent), holds(4)), R = openObjs(r.objs), v = R.o.readInt32LE(R.off(2) + 5); assert.deepEqual([classOf(R, v - 1), v > 5, r.fixed.size, R.o.readInt32LE(R.off(2) + 9)], [INV, true, 1, 2]); }
  not(() => adopt(kept(), holds(4, 4)), /item 64 is in two inventories/);
  not(() => adopt(kept(), holds()), /inventory item 2 is in no inventory/);
  not(() => adopt(kept(4, [[IC, i32(4, 2)]]), holds(4)), /item 64 has 2 InventoryParent/);
  not(() => adopt(synth([TSC, 'A'], [[TSC, synthColl(0)], ['A', Buffer.alloc(0)]]), holds(4)), /item 64 has 0 InventoryParent/);
  // items 100 and 101 in two page inventories, both still naming the one old inventory
  const twoItems = synth([TK, SH, INV, II, L], [token(1, 100), token(1, 101), [SH, Buffer.alloc(0)], [II, i32(1)], [II, i32(2)], [INV, i32(3, 4)], [INV, i32(3, 5)]], [], F);
  not(() => adopt(kept(4, [['A', Buffer.alloc(0)], [IC, i32(4, 6)]]), twoItems, [at(1n, 100), at(2n, 101, 5)]), /do not share one old inventory/);
  not(() => adopt(kept(5), holds(4)), /parent that is no inventory/);
  not(() => adopt(kept(4, [], 2), holds(4)), /inventory of another object, a A still/);
  not(() => adopt(kept(4, [['X.Other', Buffer.alloc(0)]], 6), holds(4)), /inventory of a X.Other, the page has it in that of a X.Shelf/);
  not(() => mergeStreams(save, [synth([TSC], [[TSC, synthColl(0)], [TSC, synthColl(0)]])]), /2 task collections/);
  not(() => mergeStreams(save, [synth(['Sims3.SimIFace.PersistStatic'], [['Sims3.SimIFace.PersistStatic', i32(0)]])]), /one per world/);
  // a live record that still names an object of the gone lot, straight, through the old inventory, or from a ring nothing starts; a dead one nobody names is fine
  const gone = (recs: [string, Buffer][], items = false) => {
    const f = { ...F, 'X.Sim': ['ReservedVehicle'] }, s = synth([TSC, 'A', IC, INV, SH, 'X.Sim'], [[TSC, synthColl(0)], ['A', Buffer.alloc(0)], [IC, i32(items ? 4 : 0, 2)], [INV, i32(items ? 5 : 0, 0)], [SH, Buffer.alloc(0)], ...recs], [], f);
    const S1 = items ? holds(4) : synth([SH], [[SH, Buffer.alloc(0)]]), l = lot(101, items ? 1 : 0, -1), g = Buffer.alloc(l.length + SH.length - 1);
    l.copy(g, 0, 0, 82); g.writeInt32LE(SH.length, 78); g.write(SH, 82); l.copy(g, 82 + SH.length, 83); g.writeInt32LE(47 + SH.length, 40); // the lot record names the shelf's class
    const lots = [at(1n, 100), { inst: 7n, data: emptied(2) }], pg = { S: S1, lots: [{ inst: 7n, data: g }] };
    return moveLots(s, lots, [pg], mergeStreams(s, [S1], lots)).length;
  };
  assert.deepEqual([gone([['X.Sim', i32(0)]], true), gone([], true)], [1, 1]);
  not(() => gone([['X.Sim', i32(5)]]), /save record 5 \(Sim.ReservedVehicle\) refers to a Shelf that is in no lot record/);
  not(() => gone([['X.Sim', i32(4)]], true), /Sim > Inventory.Owner\) refers to a Shelf/);
  not(() => gone([['X.Sim', i32(7)], [INV, i32(5, 6)]], true), /refers to a Shelf/);
  // the whole save: the paged lot's record and key table come from the page; --no-routing drops its routing cache and no other
  const res = (l: [number, number, bigint, string][]) => writePackage(l.map(([type, group, instance, d]) => ({ type, group, instance, data: Buffer.from(d) })));
  const whole = res([[T_OBJS, 0, 1n, 'objs'], [T_LOT, 0, 7n, 'lot'], [T_KEYS, G_LOTKEYS, 7n, 'old'], [T_ROUTING, 0, 7n, 'route'], [T_ROUTING, 0, 8n, 'route8']]);
  const written = (noRouting: boolean, inst = 7n) => readIndex(writeSave(whole, [res([[T_KEYS, G_LOTKEYS, inst, 'new']])], Buffer.from('x'), [{ inst, page: 0, data: Buffer.from('y') }], noRouting)).map(e => [e.type, e.inst]);
  assert.deepEqual(written(true), written(false).filter(([t, i]) => t !== T_ROUTING || i !== 7n));
  assert.equal(written(false).length, 5);
  assert.throws(() => writeSave(res([[T_OBJS, 0, 1n, 'o'], [T_LOT, 0, 7n, 'l'], [T_KEYS, G_LOTKEYS, 7n, 'k']]), [res([[T_KEYS, G_LOTKEYS, 7n, 'new']])], Buffer.from('x'), [{ inst: 7n, page: 0, data: Buffer.from('y') }], true), /no resource 46a7235-0-7/);
  // a page cut short on disk is refused with its name, not a stack trace
  const tmp = mkdtempSync(join(tmpdir(), 'save-page-merge-'));
  try {
    const bad = join(tmp, 'cut.pkg'), full = res([[T_OBJS, 0, 1n, 'not a script stream']]);
    for (const cut of [full.subarray(0, 100), full]) { writeFileSync(bad, cut); not(() => load(bad), /cut\.pkg: damaged package: /); }
  } finally { rmSync(tmp, { recursive: true, force: true }); }
  console.log('save-page-merge self-check ok');
}
export function load(f: string): { S: Objs; lots: LotRes[] } {
  const pkg = readFileSync(f);
  try {
  const ix = readIndex(pkg);
  const get = (e: (typeof ix)[number]) => { const raw = pkg.subarray(e.offset, e.offset + e.fileSize); return Buffer.from(e.compressed === 0xffff ? refpack(raw) : raw); };
  const scripts = ix.filter(e => e.type === T_OBJS); if (scripts.length !== 1) no(`${basename(f)}: ${scripts.length} script streams`);
  return { S: openObjs(get(scripts[0])), lots: ix.filter(e => e.type === T_LOT).map(e => ({ inst: e.inst, data: get(e) })) };
  } catch (e) { if (e instanceof Refuse) throw e; return no(`${basename(f)}: damaged package: ${(e as Error).message}`); }
}
// the save with the merged script stream, lot records and each page's lot key table; every other stored byte as it was
export function writeSave(save: Buffer, pages: Buffer[], objs: Buffer, lots: { inst: bigint; page: number; data: Buffer }[], noRouting = false): Buffer {
  const pack = (b: Buffer): Stored => ({ data: refpackPack(b), memSize: b.length, packed: 0xffff });
  const script = readIndex(save).find(e => e.type === T_OBJS)!, replace = new Map<string, Stored | null>([[resourceKey(T_OBJS, script.group, script.inst), pack(objs)]]);
  for (const l of lots) {
    const keys = readIndex(pages[l.page]).find(e => e.type === T_KEYS && e.group === G_LOTKEYS && e.inst === l.inst) ?? no(`page ${l.page}: no key table for lot ${l.inst}`);
    replace.set(resourceKey(T_LOT, 0, l.inst), pack(l.data));
    // EA takes an absent routing cache and builds the lot's routing itself while loading; a lot with none in the save is refused
    if (noRouting) replace.set(resourceKey(T_ROUTING, 0, l.inst), null);
    replace.set(resourceKey(T_KEYS, G_LOTKEYS, l.inst), { data: pages[l.page].subarray(keys.offset, keys.offset + keys.fileSize), memSize: keys.memSize, packed: keys.compressed });
  }
  return replaceResources(save, replace);
}
export function main(args: string[]): void {
  const out = args[args.indexOf('--out') + 1], pkg = args.includes('--package') ? args[args.indexOf('--package') + 1] : '';
  const files = args.filter((a, i) => !a.startsWith('--') && args[i - 1] !== '--out' && args[i - 1] !== '--package');
  if (!args.includes('--out') || !out || files.length < 2) no('usage: <save.nhd> <page.pkg...> --out <dir>');
  if ([out, pkg].some(f => f && /Electronic Arts/i.test(resolve(f)))) no('--out inside the game\'s user folder');
  const save = load(files[0]), pages = files.slice(1).map(load);
  const m = mergeStreams(save.S, pages.map(p => p.S), save.lots); verify(m);
  const lots = moveLots(save.S, save.lots, pages, m);
  mkdirSync(out, { recursive: true });
  writeFileSync(join(out, 'objs.bin'), m.objs);
  for (const l of lots) writeFileSync(join(out, `lot-${l.page}-${l.inst.toString(16)}.bin`), l.data);
  console.log(`save: records ${save.S.n}, lot records ${save.lots.length}; pages ${pages.length}: records ${pages.reduce((n, p) => n + p.S.n, 0)}`);
  console.log(`out: records ${m.records}, references ${m.refs}, tasks ${m.tasks}, methods ${m.methods}, ${m.objs.length} bytes; reparsed, all consumed, counts match`);
  console.log(`lot records ${lots.length}: group from the save ${lots.filter(l => l.matched).length}, save has no lot with that id (group unknown) ${lots.filter(l => !l.matched).length}`);
  console.log(`statics answered from the save's own records: ${m.statics}`);
  if (pkg) { writeFileSync(pkg, writeSave(readFileSync(files[0]), files.slice(1).map(f => readFileSync(f)), m.objs, lots, args.includes('--no-routing')), { flag: 'wx' }); console.log(`package: ${basename(pkg)}`); }
  console.log('not relocated: the save groups\' own object and task lists, key table resource 0x05ED1226, NOBJ');
}
if (process.argv[1]?.endsWith('save-page-merge.ts')) {
  if (process.argv.includes('--self-check')) selfCheck();
  else try { main(process.argv.slice(2)); } catch (e) { if (!(e instanceof Refuse)) throw e; console.error(`refused: ${e.message}`); process.exit(1); }
}
