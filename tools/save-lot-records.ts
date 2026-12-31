// Reads every per-lot object record (0x4D1A5589) of a save COPY and checks the layout in docs/handoff/save-merge-core-1211.md.
//   node tools/save-lot-records.ts <copy.nhd> [...]      reads only; exit 1 when a lot does not fit
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { readIndex, refpack } from './extract-assemblies.ts';
import { openObjs, T_OBJS, TAG } from './save-objs.ts';

const HEADS = new Set([0x54cb7ebb, 0x2954e734, 0xee17c6ad, 0x23177498, 0x1a8feb14, 0x2ef1e401, 0xda6c50fd, 0x50b3d17c, 0xc807312a, 0x3fc40859, 0x461922c8, 0x3ae9a8e7, 0x22706efa, 0x61bd317c, 0xc602cd31, 0x80d91e9e]);
const SCRIPT = 0x23177498;
export type Lot = { group: number; groupAt: number; end: number; objs: { at: number; id: bigint; script: { name: string; at: number; v: number; stack: number } | null }[] };
// nObjs = record count of the save's OBJS; className(i) = class of OBJS record i
export function readLot(r: Buffer, className: (i: number) => string): Lot {
  let p = 0; const u = () => { p += 4; return r.readUInt32LE(p - 4); };
  if (u() !== 20) throw new Error('version');
  for (let t = 0; t < 2; t++) for (let k = u(); k; k--) { u(); const c = u(); p += 12 * c; }
  p += 16; // position and turn
  if (u() || u()) throw new Error('embedded script stream');
  const groupAt = p, group = u(), span = u(), end = p + span, count = (p += 4, r.readUInt32LE(p - 4)), objs: Lot['objs'] = [], at: number[] = [];
  const head = (q: number) => { if (q + 22 > end || r.readUInt32LE(q + 8) !== 10) return 0; const k = r.readUInt32LE(q + 12); if (k < 1 || k > 16 || q + 22 + 4 * k > end) return 0; for (let i = 0; i < k; i++) if (!HEADS.has(r.readUInt32LE(q + 16 + 4 * i))) return 0; return q + 22 + 4 * k; };
  for (let q = p; q < end; q++) if (head(q)) at.push(q);
  if (at.length !== count || (count ? at[0] !== p : p !== end)) throw new Error(`${at.length} objects of ${count}`);
  at.forEach((q, i) => {
    const to = at[i + 1] ?? end; let has = false; const b = head(q); for (let x = q + 16; x < b - 6; x += 4) has ||= r.readUInt32LE(x) === SCRIPT;
    const hit: { name: string; at: number; v: number; stack: number }[] = [];
    if (has) for (let x = b; x + 17 <= to; x++) {
      if (r.readUInt32LE(x) !== 6) continue; const n = r.readUInt32LE(x + 4); if (x + 17 + n > to) continue;
      const name = r.toString('latin1', x + 8, x + 8 + n);
      if (n ? !/^[A-Za-z_][\w.+`]*$/.test(name) : r.readInt32LE(x + 9) !== -1 || r.readInt32LE(x + 13) !== -1) continue;  // some world-lot objects have a script part without a name, then both numbers are -1
      hit.push({ name, at: x + 9 + n, v: r.readInt32LE(x + 9 + n), stack: r.readInt32LE(x + 13 + n) });
    }
    if (hit.length !== +has) throw new Error(`object ${i}: ${hit.length} script parts`);
    const s = hit[0] ?? null; if (s && s.v >= 0 && className(s.v) !== s.name) throw new Error(`object ${i}: ${s.name} but record ${s.v} is ${className(s.v)}`);
    objs.push({ at: q, id: r.readBigUInt64LE(q), script: s });
  });
  let e = end; if (r.readUInt16LE(e) !== 0x101) throw new Error('shared sections'); let n = r.readUInt16LE(e + 2); e += 4; for (; n; n--) e += 8 + r.readUInt32LE(e + 4);
  if (e !== r.length) throw new Error('bytes after the shared sections');
  return { group, groupAt, end, objs };
}
// a lot record with one object that has no script part
function selfCheck(): void {
  const rec = (count: number) => {
    const b = Buffer.alloc(78);
    b.writeUInt32LE(20, 0); b.writeUInt32LE(9, 36); b.writeUInt32LE(30, 40); b.writeUInt32LE(count, 44); // version, group, span, count
    b.writeBigUInt64LE(5n, 48); b.writeUInt32LE(10, 56); b.writeUInt32LE(1, 60); b.writeUInt32LE(0x54cb7ebb, 64); // object at 48
    b.writeUInt16LE(0x101, 74); // no shared sections
    return b;
  };
  const L = readLot(rec(1), () => '');
  assert.equal(L.group, 9); assert.equal(L.groupAt, 36); assert.equal(L.end, 74); assert.equal(L.objs.length, 1); assert.equal(L.objs[0].at, 48); assert.equal(L.objs[0].script, null);
  assert.throws(() => readLot(rec(2), () => ''), /1 objects of 2/);
  assert.throws(() => readLot(Buffer.concat([rec(1), Buffer.alloc(1)]), () => ''), /bytes after/);
  // a script part without a name: only with -1 for both numbers
  const bare = (v: number, stack: number) => {
    const b = Buffer.alloc(95); rec(1).copy(b, 0, 0, 74);
    b.writeUInt32LE(47, 40); b.writeUInt32LE(0x23177498, 64); // span to 91, the object has a script part
    b.writeUInt32LE(6, 74); b.writeInt32LE(v, 83); b.writeInt32LE(stack, 87); b.writeUInt16LE(0x101, 91);
    return b;
  };
  assert.deepEqual(readLot(bare(-1, -1), () => '').objs[0].script, { name: '', at: 83, v: -1, stack: -1 });
  for (const [v, k] of [[5, -1], [-1, 5]]) assert.throws(() => readLot(bare(v, k), () => ''), /0 script parts/);
  const old = rec(1); old.writeUInt32LE(19, 0);
  assert.throws(() => readLot(old, () => ''), /version/);
  // a corrupt lot is reported, never counted: embedded script stream, shared-section marker, script class that does not match its record
  for (const at of [28, 32]) { const e = rec(1); e.writeUInt32LE(1, at); assert.throws(() => readLot(e, () => ''), /embedded script stream/); }
  const sh = rec(1); sh.writeUInt16LE(0x100, 74);
  assert.throws(() => readLot(sh, () => ''), /shared sections/);
  const named = Buffer.alloc(96); rec(1).copy(named, 0, 0, 74);
  named.writeUInt32LE(48, 40); named.writeUInt32LE(0x23177498, 64); named.writeUInt32LE(6, 74); named.writeUInt32LE(1, 78); named.write('A', 82, 'latin1'); named.writeInt32LE(3, 84); named.writeInt32LE(0, 88); named.writeUInt16LE(0x101, 92);
  assert.equal(readLot(named, () => 'A').objs[0].script?.name, 'A');
  assert.throws(() => readLot(named, () => 'B'), /but record 3 is B/);
  console.log('save-lot-records self-check ok');
}
if (process.argv.includes('--self-check') && process.argv[1]?.endsWith('save-lot-records.ts')) selfCheck();
else if (process.argv[1]?.endsWith('save-lot-records.ts')) {
  let bad = 0;
  for (const f of process.argv.slice(2)) {
    const pkg = readFileSync(f), ix = readIndex(pkg), get = (e: (typeof ix)[number]) => { const raw = pkg.subarray(e.offset, e.offset + e.fileSize); return Buffer.from(e.compressed ? refpack(raw) : raw); };
    const O = openObjs(get(ix.find(e => e.type === T_OBJS)!)), cls = (i: number) => i < O.n && O.o[O.off(i)] === TAG.Object ? O.classes[O.o.readInt32LE(O.off(i) + 1)].name : '';
    let ok = 0, objs = 0, none = 0, unbound = 0, scripts = 0; const why = new Map<string, number>();
    for (const e of ix.filter(x => x.type === 0x4d1a5589)) try {
      const L = readLot(get(e), cls); if (cls(L.group) !== 'ScriptCore.ScriptObjectGroup' || O.o.readBigUInt64LE(O.off(L.group) + 5) !== e.inst) throw new Error('group');
      ok++; for (const x of L.objs) { objs++; if (!x.script) none++; else if (x.script.v < 0) unbound++; else scripts++; }
    } catch (x) { bad++; const m = (x as Error).message; why.set(m, (why.get(m) ?? 0) + 1); }
    console.log(`${f.split(/[\\/]/).pop()}: lots ok ${ok}, objects ${objs} (script ${scripts}, no number ${unbound}, no script part ${none})`, [...why].slice(0, 8));
  }
  process.exit(bad ? 1 : 0);
}
// mutant: ["wrong lot version accepted","if (u() !== 20) throw new Error('version');","if (false) throw new Error('version');"]
// mutant: ["embedded script stream not reported","if (u() || u()) throw new Error('embedded script stream');","if (u() && u()) throw new Error('embedded script stream');"]
// mutant: ["object count mismatch not reported","if (at.length !== count ||","if (false ||"]
// mutant: ["script part count not checked","if (hit.length !== +has) throw","if (hit.length > 1) throw"]
// mutant: ["unnamed script part needs only one -1","r.readInt32LE(x + 9) !== -1 || r.readInt32LE(x + 13) !== -1)","r.readInt32LE(x + 9) !== -1)"]
// mutant: ["script class mismatch not reported","className(s.v) !== s.name)","false)"]
// mutant: ["shared sections marker not checked","if (r.readUInt16LE(e) !== 0x101) throw","if (false) throw"]
// mutant: ["bytes after the lot not reported","if (e !== r.length) throw","if (e > r.length) throw"]
