// Tests the offline save merge (native/savemerge, docs/1005 section 8) on COPIES of real saves. Never give it the Saves folder: it
// refuses one, and writes only next to the copy.
//   node tools/save-merge-real.ts <savemerge-test.exe> <copy.nhd> [lots]
//   node tools/save-merge-real.ts --self-check   the pure helpers (index write/read, resource compare, class table walk) on synthetic buffers; no save, no exe
// 1. zero lots: every resource of the output equals the original's. 2. Up to [lots] lots: takes a lot's records out of the copy,
// writes them as a page, merges the page back and compares with the original, with tools/save-objs.ts as the reader.
import { execFileSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { openObjs, parseRecord, T_OBJS, TAG, type Objs, type Site } from './save-objs.ts';
import { readIndex, refpack } from './extract-assemblies.ts';
import { readLot, type Lot } from './save-lot-records.ts';

const T_LOT = 0x4d1a5589, T_KEYS = 0x05ed1226, KG = 0x00f0b54d;
const NEVER = new Set(['Sims3.Gameplay.Actors.Sim', 'Sims3.Gameplay.CAS.SimDescription', 'Sims3.Gameplay.CAS.MiniSimDescription', 'Sims3.Gameplay.CAS.Household', 'ScriptCore.ScriptObjectGroup', 'Sims3.Gameplay.Utilities.AlarmManager', 'Sims3.Gameplay.Utilities.SimClockUtils', 'Sims3.SimIFace.PersistStatic', 'Sims3.SimIFace.PersistStatic+PersistVariable', 'Sims3.Gameplay.CAS.CASLogic', 'ScriptCore.TaskStateCollection']);
const [exe, file, count = '8'] = process.argv.slice(2);
if (/[\\/]saves[\\/].*\.sims3/i.test(file)) throw new Error('give it a copy, not a save in a Saves folder');
type Res = { type: number; group: number; inst: bigint; raw: Buffer; mem: number; comp: number };
const id = (r: { type: number; group: number; inst: bigint }) => `${r.type.toString(16)}:${r.group.toString(16)}:${r.inst.toString(16)}`;
const load = (p: string): { head: Buffer; res: Res[] } => { const b = readFileSync(p); return { head: b.subarray(0, 96), res: readIndex(b).map(e => ({ type: e.type, group: e.group, inst: e.inst, raw: b.subarray(e.offset, e.offset + e.fileSize), mem: e.memSize, comp: e.compressed })) }; };
const bytes = (r: Res) => r.comp ? refpack(r.raw) : r.raw;
const u32s = (v: number[]) => { const b = Buffer.alloc(4 * v.length); v.forEach((x, i) => b.writeUInt32LE(x >>> 0, 4 * i)); return b; }, u32 = (...v: number[]) => u32s(v);
function save(p: string, head: Buffer, res: Res[]) {
  const idx = [u32(0)], body = [Buffer.alloc(96)]; let at = 96;
  for (const r of res) { idx.push(u32(r.type, r.group, Number(r.inst >> 32n), Number(r.inst & 0xffffffffn), at, r.raw.length | 0x80000000, r.mem, 0x10000 | r.comp)); body.push(r.raw); at += r.raw.length; }
  const ix = Buffer.concat(idx), h = Buffer.from(head); h.writeUInt32LE(res.length, 36); h.writeUInt32LE(ix.length, 44); h.writeUInt32LE(at, 64); body[0] = h;
  writeFileSync(p, Buffer.concat([...body, ix]));
}
const plain = (r: { type: number; group: number; inst: bigint }, raw: Buffer): Res => ({ type: r.type, group: r.group, inst: r.inst, raw, mem: raw.length, comp: 0 });
const tmp = (file ?? '').replace(/\.nhd$/, ''), work = `${tmp}-work.nhd`, page = `${tmp}-page.bin`, jobFile = `${tmp}-job.txt`, out = `${work}.merge`;
function run(lines: string[]) {
  rmSync(out, { force: true }); writeFileSync(jobFile, ['savemerge 2', `work ${work}`, `out ${out}`, ...lines, 'end', ''].join('\n'));
  const t = Date.now(); let s: string; try { s = execFileSync(exe, ['job', jobFile], { encoding: 'utf8', windowsHide: true }); } catch (e) { s = String((e as { stdout?: string }).stdout) + ((e as { status?: number }).status ?? 'killed'); } // selftest-pure-ok: job time for the manual run's log; the self-check never calls run()
  // the writer's offset table spill (<out>.offs) is deleted by the system when the writer closes it or dies
  if (existsSync(`${out}.offs`)) { rmSync(`${out}.offs`, { force: true }); finding('the writer left its spill file'); }
  return `${s.trim()} (${((Date.now() - t) / 1000).toFixed(1)} s)`; // selftest-pure-ok: printed only
}
let findings = 0; const finding = (s: string) => { findings++; console.log(`  FINDING ${s}`); };
// the class table's raw entries: [start, end of type, end]
function classRaw(o: Buffer) {
  let p = o.readInt32LE(16); const nc = o.readInt32LE(8); const r: { at: number; t: number; end: number }[] = [];
  const str = () => { let v = 0, s = 0, b; do { b = o[p++]; v |= (b & 127) << s; s += 7; } while (b & 128); p += v; };
  const type = () => { const b = o[p++]; if (b === 0 || b === 4) str(); else if (b < 4 || (b & 0xf0) === 16) type(); else { type(); for (let i = 0; i <= (b & 15); i++) type(); } };
  for (let i = 0; i < nc; i++) { const at = p; type(); const t = p; let nf = 0, b; do { b = o[p++]; nf = nf * 128 + (b & 127); } while (b & 128); if (nf !== 127) for (; nf; nf--) { str(); p++; } r.push({ at, t, end: p }); }
  return r;
}
const same = (a: Res[], b: Res[], skip: Set<string>) => {
  const m = new Map(b.map(r => [id(r), r])); let bad = a.length === b.length ? 0 : 1;
  for (const r of a) { const x = m.get(id(r)); if (!x || (!skip.has(id(r)) && !bytes(x).equals(bytes(r)))) { bad++; if (bad < 4) finding(`resource ${id(r)} ${x ? 'differs' : 'missing'}`); } }
  return bad;
};

// --self-check: the pure helpers above on synthetic buffers (no save file, no savemerge exe); run() and the lot pass need a real save copy
// mutant: ["negative u32 not wrapped", "x >>> 0", "x"]
// mutant: ["inst halves swapped", "Number(r.inst >> 32n), Number(r.inst & 0xffffffffn)", "Number(r.inst & 0xffffffffn), Number(r.inst >> 32n)"]
// mutant: ["size without the extended-entry bit", "r.raw.length | 0x80000000", "r.raw.length"]
// mutant: ["entry without the committed flag", "0x10000 | r.comp", "r.comp"]
// mutant: ["index count not written", "h.writeUInt32LE(res.length, 36);", "void 36;"]
// mutant: ["index size not written", "h.writeUInt32LE(ix.length, 44);", "void 44;"]
// mutant: ["index offset not written", "h.writeUInt32LE(at, 64);", "void 64;"]
// mutant: ["compressed body not unpacked", "r.comp ? refpack(r.raw) : r.raw", "r.raw"]
// mutant: ["plain keeps no memory size", "mem: raw.length, comp: 0", "mem: 0, comp: 0"]
// mutant: ["count mismatch ignored", "a.length === b.length ? 0 : 1", "0"]
// mutant: ["skip list ignored", "(!skip.has(id(r)) && !bytes(x)", "(!bytes(x)"]
// mutant: ["name length one byte", "s += 7; } while (b & 128); p += v;", "s += 8; } while (b & 128); p += v;"]
// mutant: ["0x1N type not one nested type", "(b & 0xf0) === 16", "(b & 0xf0) === 32"]
// mutant: ["generic arity off by one", "i <= (b & 15)", "i < (b & 15)"]
// mutant: ["field count base", "nf = nf * 128 + (b & 127)", "nf = nf * 2 + (b & 127)"]
// mutant: ["no-field marker read as a count", "if (nf !== 127)", "if (true)"]
// mutant: ["field type byte not skipped", "for (; nf; nf--) { str(); p++; }", "for (; nf; nf--) { str(); }"]
function selfCheck() {
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`save-merge-real self-check FAILED: ${w}`); process.exit(1); } };
  ok(u32(1, -1, 0x80000000).equals(Buffer.from([1, 0, 0, 0, 255, 255, 255, 255, 0, 0, 0, 128])), 'u32: little-endian, negatives wrapped');
  ok(id({ type: T_LOT, group: 0, inst: 0x1000000abn }) === '4d1a5589:0:1000000ab', 'id: hex type:group:inst');
  const pl = plain({ type: 1, group: 2, inst: 3n }, Buffer.from('abcd'));
  ok(pl.mem === 4 && pl.comp === 0 && pl.raw.toString() === 'abcd', 'plain: memory size = body size, not compressed');
  // RefPack of "abc": flags, magic, 3-byte size, stop command with 3 literals
  const packed = Buffer.from([0x10, 0xfb, 0, 0, 3, 0xff, 0x61, 0x62, 0x63]);
  ok(bytes({ ...pl, raw: packed, comp: 0x5a42 }).toString() === 'abc' && bytes(pl).toString() === 'abcd', 'bytes: a compressed body is unpacked, a plain one kept');
  const d = mkdtempSync(join(tmpdir(), 'save-merge-real-'));
  try {
    const head = Buffer.alloc(96); head.write('DBPF', 0, 'latin1');
    const a = plain({ type: 0x0333406c, group: 2, inst: 0x123456789abcdefn }, Buffer.from('hello')), b = { ...plain({ type: T_LOT, group: 0, inst: 7n }, packed), mem: 3, comp: 0x5a42 };
    const f = join(d, 'x.nhd'); save(f, head, [a, b]);
    const raw = readFileSync(f), L = load(f), ix = L.head.readUInt32LE(64);
    ok(L.res.length === 2 && L.res.map(id).join() === [a, b].map(id).join(), 'save + load: both resources, ids kept (inst high half first)');
    ok(L.res[0].raw.equals(a.raw) && L.res[1].raw.equals(b.raw) && L.res[1].mem === 3 && L.res[1].comp === 0x5a42 && bytes(L.res[1]).toString() === 'abc', 'save + load: bodies, memory size and compression kept');
    ok(L.head.readUInt32LE(36) === 2 && L.head.readUInt32LE(44) === 4 + 32 * 2 && ix === 96 + 5 + 9 && raw.length === ix + 4 + 64, 'header: count, index size, index offset');
    ok(raw.readUInt32LE(ix) === 0 && raw.readUInt32LE(ix + 4 + 20) >>> 31 === 1 && raw.readUInt16LE(ix + 4 + 30) === 1, 'index entry: no shared fields, size with its high bit, committed flag');
    findings = 0; const log = console.log; console.log = () => {}; // same() reports each bad resource as a FINDING line
    try {
    ok(same(L.res, [a, b], new Set()) === 0, 'same: equal sets');
    ok(same([a, b], [a], new Set()) === 2, 'same: a missing resource and the count both count');
    ok(same([a, b], [a, { ...b, raw: Buffer.from([0x10, 0xfb, 0, 0, 3, 0xff, 0x61, 0x62, 0x64]) }], new Set()) === 1, 'same: unpacked bytes compared');
    ok(same([a, b], [a, { ...b, raw: Buffer.from([0x10, 0xfb, 0, 0, 3, 0xff, 0x61, 0x62, 0x64]) }], new Set([id(b)])) === 0, 'same: a skipped resource is only looked up');
    ok(findings === 2, `same: a missing and a differing resource are findings, a skipped one is not (${findings})`);
    } finally { console.log = log; findings = 0; }
  } finally { rmSync(d, { recursive: true, force: true }); }
  // class table: nc at 8, table start at 16; a name is a LE varint length + bytes, a field count a BE varint (127 = no field list)
  const nameA = Buffer.alloc(130, 0x46), parts = [
    Buffer.from([0, 0x82, 0x01]), nameA, Buffer.from([2, 1, 0x61, 7, 1, 0x62, 7]),          // A: name of 130 bytes, 2 fields
    Buffer.from([1, 4, 2, 0x48, 0x69, 127]),                                                  // B: one nested type, no field list
    Buffer.from([0x22, 0, 1, 0x41, 0, 1, 0x42, 0, 1, 0x43, 0, 1, 0x44, 0x81, 0]), Buffer.alloc(256).map((_, i) => i % 2 ? 7 : 0), // C: generic of 3 args, 128 fields
    Buffer.from([0x10, 0, 0, 0]),                                                             // D: 0x1N wraps one type, 0 fields
  ], hdr = Buffer.alloc(20); hdr.writeInt32LE(4, 8); hdr.writeInt32LE(20, 16);
  const cr = classRaw(Buffer.concat([hdr, ...parts, Buffer.alloc(8)]));
  ok(JSON.stringify(cr) === JSON.stringify([{ at: 20, t: 153, end: 160 }, { at: 160, t: 165, end: 166 }, { at: 166, t: 179, end: 437 }, { at: 437, t: 440, end: 441 }]), `classRaw: ${JSON.stringify(cr)}`);
  console.log('save-merge-real self-check ok');
}
if (process.argv.includes('--self-check')) { selfCheck(); process.exit(0); }

// ---- 1. zero lots
const orig = load(file); writeFileSync(work, readFileSync(file));
console.log(`${file.split(/[\\/]/).pop()}: ${orig.res.length} resources\n zero lots: ${run([])}`);
if (existsSync(out)) console.log(`  resources that differ: ${same(orig.res, load(out).res, new Set())}`); else finding('zero-lot merge wrote nothing');

// ---- 2. lots
const objsRes = orig.res.find(r => r.type === T_OBJS)!, O: Objs = openObjs(Buffer.from(bytes(objsRes))), o = O.o, cr = classRaw(o), kt = o.readInt32LE(24);
const sites: (Site[] | null)[] = []; let unread = 0;
for (let i = 0; i < O.n; i++) try { sites.push(parseRecord(O, i)); } catch { sites.push(null); unread++; }
const clsOf = (S: Objs, i: number) => S.o[S.off(i)] === TAG.Object ? S.classes[S.o.readInt32LE(S.off(i) + 1)]?.name : `tag ${S.o[S.off(i)]}`;
const refs = sites.map(s => [...new Set((s ?? []).filter(x => x.kind === 'ref' && x.v).map(x => x.v - 1))]);
const back: number[][] = Array.from({ length: O.n }, () => []); refs.forEach((r, i) => r.forEach(v => back[v].push(i)));
// the save's task list (ScriptCore.TaskStateCollection: u32 257, count, list offset, methods, method offset; list: -1 = free)
const tscRec = Array.from({ length: O.n }, (_, i) => i).filter(i => clsOf(O, i) === 'ScriptCore.TaskStateCollection');
if (tscRec.length !== 1) throw new Error(`${tscRec.length} task lists`);
const tb = O.off(tscRec[0]) + 5, tasks = Array.from({ length: o.readUInt32LE(tb + 4) }, (_, k) => o.readInt32LE(tb + o.readUInt32LE(tb + 8) + 4 * k));
type LotRec = { r: Buffer; L: Lot; scripts: { at: number; v: number; stack: number }[] };
const lots = orig.res.filter(r => r.type === T_LOT && !r.group), reasons = new Map<string, number>(), usable: { l: Res; x: LotRec }[] = [];
for (const l of lots) {
  const r = Buffer.from(bytes(l)); let why = '', L: Lot | null = null;
  try { L = readLot(r, i => clsOf(O, i) ?? ''); } catch (e) { why = (e as Error).message.replace(/\d+/g, 'N'); }
  const scripts = L ? L.objs.filter(b => b.script?.name).map(b => b.script!) : [];
  if (!L) {} else if (!L.objs.length) why = 'no objects';
  else if (clsOf(O, L.group) !== 'ScriptCore.ScriptObjectGroup' || o.readBigUInt64LE(O.off(L.group) + 5) !== l.inst) why = 'group';
  else if (scripts.some(s => s.v < 0 || s.v >= O.n)) why = 'script number out of range';
  else if (scripts.some(s => s.stack !== -1 && tasks[s.stack] !== -1)) why = 'an object with a sleeping task';
  else if (!orig.res.some(k => k.type === T_KEYS && k.group === KG && k.inst === l.inst)) why = 'no key table';
  else usable.push({ l, x: { r, L, scripts } }), why = 'usable';
  reasons.set(why, (reasons.get(why) ?? 0) + 1);
}
console.log(` OBJS ${o.length} bytes, records ${O.n} (unread ${unread}), classes ${O.classes.length}; lots ${lots.length}: ${[...reasons].map(([k, v]) => `${v} ${k}`).join(', ')}`);
usable.sort((a, b) => a.x.scripts.length - b.x.scripts.length); const pick = Array.from({ length: Math.min(+count, usable.length) }, (_, i) => usable[Math.floor(i * (usable.length - 1) / Math.max(1, Math.min(+count, usable.length) - 1))]);
let pass = 0;
for (const { l, x } of pick) {
  // the lot's own records: reached from its objects, and from nothing that stays but the group's object list
  const roots = new Set(x.scripts.map(s => s.v)), own = new Set<number>(), todo = [...roots];
  const live = (i: number) => !sites[i] || sites[i]!.some(s => s.kind === 'native' && s.v !== -1) || [TAG.External, TAG.Null].includes(o[O.off(i)]) || NEVER.has(clsOf(O, i));
  while (todo.length) { const i = todo.pop()!; if (own.has(i) || (live(i) && !roots.has(i))) continue; own.add(i); todo.push(...refs[i]); }
  for (let again = true; again;) { again = false; for (const i of own) if (!roots.has(i) && back[i].some(b => !own.has(b))) { own.delete(i); again = true; } }
  const name = `lot ${l.inst.toString(16)} (${roots.size} objects, ${own.size} records)`; if ([...roots].some(live)) { console.log(` ${name}: skipped, an object is a live record`); continue; }
  // a page brings its own method records (a delegate's method must be one); shared ones are copied, the save keeps its own
  const inPage = new Set(own); for (const i of own) for (const v of refs[i]) if (!own.has(v) && o[O.off(v)] === TAG.Method) inPage.add(v);
  const list = [...inPage].sort((a, b) => a - b), dangling = new Map<string, number>(); for (const i of roots) for (const b of back[i]) if (!own.has(b)) { const c = clsOf(O, b); dangling.set(c, (dangling.get(c) ?? 0) + 1); }
  // page numbers: tokens first, so every number differs from the save's; classes and keys in another order too
  const ext = [...new Set(list.flatMap(i => refs[i]).filter(v => !inPage.has(v)))], num = new Map<number, number>(); [...ext, ...list].forEach((v, i) => num.set(v, i));
  // a token's map line names its live record's class (job format 2, docs/1005 §10.1 step 4); the core takes only object records
  const notObj = ext.filter(v => o[O.off(v)] !== TAG.Object || / /.test(clsOf(O, v) ?? ' '));
  if (notObj.length) { console.log(` ${name}: skipped, ${notObj.length} outside record(s) the lot points at are not object records (${clsOf(O, notObj[0])})`); continue; }
  const nc = cr.length, nk = O.keys, usedC = new Set<number>(), usedK = new Set<number>(), keepC = new Set<number>(), keepK = new Set<number>();
  sites.forEach((s, i) => s?.forEach(y => { const mine = own.has(i); if (y.kind === 'cls' || y.kind === 'vcls') (mine ? usedC : keepC).add(y.v); if (y.kind === 'key') (mine ? usedK : keepK).add(y.v); }));
  const band = (c: number) => c < 63 ? 0 : c > 64 && c < 126 ? 1 : c > 128 && c < 8190 ? 2 : -1; // a number's width must not change
  const order = Array.from({ length: nc }, (_, i) => i); for (const b of [0, 1, 2]) { const m = order.filter(c => band(c) === b), rv = [...m].reverse(); const snap = m.map(() => 0); m.forEach((_, i) => snap[i] = rv[i]); m.forEach((c, i) => order[c] = snap[i]); }
  const clsNum: number[] = []; order.forEach((c, i) => clsNum[c] = i);
  const rec = (i: number) => { const a = O.off(i), b = Buffer.from(o.subarray(a, O.off(i + 1))); for (const s of sites[i]!) { const p = s.at - a;
    if (s.kind === 'ref' && s.v) b.writeUInt32LE(num.get(s.v - 1)! + 1, p); else if (s.kind === 'cls') b.writeUInt32LE(clsNum[s.v], p); else if (s.kind === 'key') b.writeUInt32LE(nk - 1 - s.v, p);
    else if (s.kind === 'vcls') { let v = clsNum[s.v] + (s.big ? 1 : 0), e = p; while (b[e] & 128) e++; for (let q = e; q >= p; q--) { b[q] = b[q] & 128 | v & 127; v >>= 7; } if (v) throw new Error('width'); } } return b; }, u32 = (...v: number[]) => u32s(v);
  const tokCls = nc, tok = Buffer.concat([Buffer.from([20, 128 | tokCls >> 7, tokCls & 127]), Buffer.alloc(15)]), tsc = O.classes.findIndex(c => c.name === 'ScriptCore.TaskStateCollection');
  const recs = [...ext.map(() => tok), ...list.map(rec)]; const nt = Math.max(0, ...x.scripts.map(s => s.stack + 1)); recs.push(Buffer.concat([Buffer.from([16]), u32(clsNum[tsc], 257, nt, 20, 0, 20 + 4 * nt, ...Array(nt).fill(-1))]));
  const tokName = 'X.RcToken', clsTab = Buffer.concat([...order.map(c => o.subarray(cr[c].at, cr[c].end)), Buffer.from([0, tokName.length]), Buffer.from(tokName), Buffer.from([0])]);
  const keyTab = Buffer.concat([u32(nk), ...Array.from({ length: nk }, (_, i) => o.subarray(kt + 4 + 16 * (nk - 1 - i), kt + 20 + 16 * (nk - 1 - i)))]);
  let at = 28; const offs = recs.map(r => (at += r.length) - r.length); const ph = Buffer.concat([u32(1280), Buffer.from('OBJS'), u32(nc + 1, recs.length, at + 4 * recs.length, at, at + 4 * recs.length + clsTab.length)]);
  const pr = Buffer.from(x.r); pr.writeUInt32LE(0, x.L.groupAt); for (const s of x.scripts) pr.writeUInt32LE(num.get(s.v)!, s.at);
  const keys = orig.res.find(k => k.type === T_KEYS && k.group === KG && k.inst === l.inst)!;
  save(page, orig.head, [plain(objsRes, Buffer.concat([ph, ...recs, u32(...offs), clsTab, keyTab])), plain(l, pr), keys]);
  // the save without the lot: its records become one null byte (numbers stay), classes and keys only it used become unknown ones
  const w: Buffer[] = [], wo: number[] = []; at = 28; for (let i = 0; i < O.n; i++) { const b = own.has(i) ? Buffer.from([0]) : o.subarray(O.off(i), O.off(i + 1)); wo.push(at); w.push(b); at += b.length; }
  const wc = Buffer.from(o.subarray(o.readInt32LE(16), kt)), wk = Buffer.from(o.subarray(kt)); let newC = 0, newK = 0;
  for (const c of usedC) if (!keepC.has(c)) { wc[cr[c].t - 1 - cr[0].at] ^= 0x15; newC++; }
  for (const k of usedK) if (!keepK.has(k)) { wk[4 + 16 * k + 15] ^= 0x55; newK++; }
  const wh = Buffer.concat([u32(1280), Buffer.from('OBJS'), u32(nc, O.n, at + 4 * O.n, at, at + 4 * O.n + wc.length)]), wObjs = Buffer.concat([wh, ...w, u32s(wo), wc, wk]);
  const empty = Buffer.concat([x.r.subarray(0, x.L.groupAt + 4), u32(4, 0), x.r.subarray(x.L.end)]);
  save(work, orig.head, orig.res.map(r => r === objsRes ? plain(r, wObjs) : r === l ? plain(r, empty) : r));
  const said = run([`lot ${l.inst.toString(16)} npc ${page}`, ...ext.map((v, i) => `map ${i} ${v} ${clsOf(O, v)}`)]); console.log(` ${name}: new classes ${newC}, new keys ${newK}, tokens ${ext.length}: ${said}`);
  console.log(`   records that stay but point at the lot's objects, left on an empty record: ${[...dangling].sort((a, b) => b[1] - a[1]).slice(0, 4).map(([k, v]) => `${v} ${k}`).join(', ') || 'none'}`);
  if (!existsSync(out)) { finding(`${name}: refused`); continue; }
  const m = load(out), before = findings; same(orig.res, m.res, new Set([id(objsRes), id(l)]));
  const mo = bytes(m.res.find(r => r.type === T_OBJS)!), M = openObjs(mo), mr = classRaw(mo), mkt = mo.readInt32LE(24), to = (v: number) => own.has(v) ? O.n + list.indexOf(v) : v;
  if (M.n !== O.n + list.length) finding(`${name}: ${M.n} records`);
  for (let i = 0; i < O.n; i++) if (!own.has(i) && !mo.subarray(M.off(i), M.off(i + 1)).equals(o.subarray(O.off(i), O.off(i + 1)))) { finding(`${name}: kept record ${i} differs`); break; }
  // a moved record: same bytes between the numbers, and each number stands for the same thing
  let bad = 0; const toMap = new Map(list.map((v, i) => [v, O.n + i]));
  for (const i of list) { const j = toMap.get(i)!; let why = ''; try { const ms = parseRecord(M, j), os = sites[i]!; let p = O.off(i), q = M.off(j); if (ms.length !== os.length) why = 'other numbers';
    for (let k = 0; !why && k <= os.length; k++) { const a = os[k], b = ms[k]; if (!mo.subarray(q, b?.at ?? M.off(j + 1)).equals(o.subarray(p, a?.at ?? O.off(i + 1)))) { why = 'plain bytes'; break; } if (!a) break;
      const wide = (z: Buffer, s: Site) => { let e = s.at; if (s.kind === 'vcls' || s.kind === 'len') { while (z[e] & 128) e++; return e + 1; } return e + 4; }; p = wide(o, a); q = wide(mo, b);
      if (a.kind !== b.kind || (a.kind === 'ref' && b.v !== (a.v ? (toMap.get(a.v - 1) ?? a.v - 1) + 1 : 0)) || (/cls/.test(a.kind) && !o.subarray(cr[a.v].at, cr[a.v].end).equals(mo.subarray(mr[b.v].at, mr[b.v].end))) || (a.kind === 'key' && !o.subarray(kt + 4 + 16 * a.v, kt + 20 + 16 * a.v).equals(mo.subarray(mkt + 4 + 16 * b.v, mkt + 20 + 16 * b.v)))) why = `${a.kind} at ${a.at - O.off(i)}`; }
    } catch (e) { why = `save-objs: ${(e as Error).message}`; } if (why && bad++ < 3) finding(`${name}: record ${i} (${clsOf(O, i)}): ${why}`); }
  const ml = Buffer.from(bytes(m.res.find(r => id(r) === id(l))!)); for (const s of x.scripts) {
    if (ml.readUInt32LE(s.at) !== to(s.v)) { finding(`${name}: script number at ${s.at}`); break; } ml.writeUInt32LE(s.v, s.at);
    const t = ml.readInt32LE(s.at + 4); if (s.stack === -1 ? t !== -1 : tasks[t] !== -1) { finding(`${name}: task entry ${t} at ${s.at + 4}`); break; } ml.writeInt32LE(s.stack, s.at + 4);
  }
  if (!ml.equals(x.r)) finding(`${name}: lot record differs`);
  if (findings === before) pass++;
}
for (const f of [work, page, jobFile, out]) rmSync(f, { force: true });
console.log(` lots equal to the original after the merge: ${pass} of ${pick.length}; findings ${findings}`); process.exit(findings ? 1 : 0);
