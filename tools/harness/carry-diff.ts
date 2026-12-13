// Test-only repro step run by the harness, not the game (repro.ts, clouded carry-save queue (a), docs/1001 §5 byte-diff gate):
//   carry_diff {name, minLots?}   every lot ts3native logged "OK   clouded: carry write lot=0x..." for is read back from the new
//   save <user>\Saves\<name>.sims3 and compared with the page-out cache (<user>\ts3native\lw\clouded\saveload-source.nhd, the held
//   copy the carry read from) resource by resource:
//     0x4D1A5589 lot record   byte-equal except the patched index fields (group index, each scripted object's script and stack index), found
//                             the way native ClCarryBuild finds them (clouded-carry.inl, ported below); every stack index of
//                             the save must hold the same number (the carry's shared "not sleeping" entry)
//     0x05ED1226 key table    byte-equal (the replay redoes the same local=1 inserts, I-827-4)
//     0xB125533A lot+0x2D0    byte-equal (EA writes it from the live lot before our call, V-827-1), or absent in both
// Read-only. Answer: "carrydiff <name> lots=N rec=a/N keys=b/N lotdata=c/N patched=W" (W = differing 4-byte index fields);
// any mismatch, a FAIL carry write line or fewer than minLots (default 1) carried lots is an error naming the lot.
//   node tools/harness/carry-diff.ts --self-test
// mutant: ["byte outside the index fields passes","if (cached[p] !== saved[p]) return","if (false) return"]
// mutant: ["negative group index passes","if (rd(saved, f.groupOff) < 0) return","if (false) return"]
// mutant: ["stack index not shared passes","if (st < 0 || st !== w.stack) return","if (st < 0) return"]
// mutant: ["negative script index passes","if (rd(saved, o) < 0) return","if (false) return"]
// mutant: ["bytes after the tail accepted","if (e !== n) return 'tail';",""]
// mutant: ["hollow save passes","if (lots.length < minLots) return","if (false) return"]
// mutant: ["FAIL carry line ignored","if (fail) return { ok: false","if (false) return { ok: false"]
// mutant: ["key table not compared","if (ck && sk && ck.equals(sk)) keys++","if (ck && sk) keys++"]
// mutant: ["lot data not compared","(cd && sd && cd.equals(sd))","(cd && sd)"]
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { readIndex, refpack } from '../extract-assemblies.ts';
const SAVE_NAME = /^[A-Za-z0-9][A-Za-z0-9._-]*$/;  // = save-hash.ts (importing it would run its --self-test too)

export const T_REC = 0x4d1a5589, T_KEYS = 0x05ed1226, T_LOTDATA = 0xb125533a;
export const CARRY_OK = /OK {3}clouded: carry write lot=0x([0-9A-F]{16})/g;
export const CARRY_FAIL = /FAIL clouded: carry write lot=0x([0-9A-F]{16})/;
const SCRIPT_TYPE = 0x23177498;

const rd = (b: Buffer, p: number) => b.readInt32LE(p), ru = (b: Buffer, p: number) => b.readUInt32LE(p);

// every component type seen in real lot records (docs/51 V-827-11, native kClCarryTypes)
const TYPES = new Set([0x54cb7ebb, 0x2954e734, 0xee17c6ad, SCRIPT_TYPE, 0x1a8feb14, 0x2ef1e401, 0xda6c50fd, 0x50b3d17c,
  0xc807312a, 0x3fc40859, 0x461922c8, 0x3ae9a8e7, 0x22706efa, 0x61bd317c, 0xc602cd31, 0x80d91e9e]);

// native ClCarryObjAt: an object header at p: where its component bodies start and its script components; null = none
function objAt(r: Buffer, p: number, end: number): { body: number; scripts: number } | null {
  if (p + 16 > end || rd(r, p + 8) !== 0xa) return null;
  const nc = ru(r, p + 12);
  if (nc < 1 || nc > 16 || p + 16 + 4 * nc + 6 > end) return null;
  let scripts = 0;
  for (let i = 0; i < nc; i++) {
    const ty = ru(r, p + 16 + 4 * i);
    if (!TYPES.has(ty)) return null;
    if (ty === SCRIPT_TYPE) scripts++;
  }
  return { body: p + 16 + 4 * nc + 6, scripts };
}
// native ClCarryScriptAt: class name length of the script part at q (0 only with both indexes -1), -1 = none
function scriptAt(r: Buffer, q: number, end: number): number {
  if (q + 17 > end || rd(r, q) !== 6) return -1;
  const len = ru(r, q + 4);
  if (q + 17 + len > end) return -1;
  for (let i = 0; i < len; i++) if (r[q + 8 + i] < 0x21 || r[q + 8 + i] > 0x7e) return -1;
  return len || (rd(r, q + 9) === -1 && rd(r, q + 13) === -1) ? len : -1;
}
// native ClCarryBuild: offsets of the group index and of each scripted object's script index (its stack index follows), class name
// lengths, and the headers of objects whose script part is empty (no entry); string = refused
export function patchFields(r: Buffer): { groupOff: number; offs: number[]; lens: number[]; empty: number[] } | string {
  const n = r.length;
  if (n < 8 || rd(r, 0) !== 20) return 'head';
  let p = 4;
  for (let k = 0; k < 2; k++) {
    if (p + 4 > n) return 'head';
    let c = ru(r, p);
    for (p += 4; c; c--) {
      if (p + 8 > n) return 'head';
      p += 8 + 12 * ru(r, p + 4);
    }
  }
  p += 16;
  if (p + 20 > n || rd(r, p) || rd(r, p + 4)) return 'head';
  const groupOff = p + 8, end = p + 16 + ru(r, p + 12), want = ru(r, p + 16), sec = p + 20;
  if (end < sec || end + 4 > n) return 'head';
  if (r.readUInt16LE(end) !== 0x101) return 'tail';
  let e = end + 4;
  for (let k = r.readUInt16LE(end + 2); k; k--) {
    if (e + 8 > n) return 'tail';
    e += 8 + ru(r, e + 4);
  }
  if (e !== n) return 'tail';
  const offs: number[] = [], lens: number[] = [], empty: number[] = [];
  let seen = 0;
  for (let at = sec; at < end;) {
    const h = objAt(r, at, end);
    if (!h || ++seen > want) return 'object count';
    let next = h.body, hits = 0;
    while (next < end && !objAt(r, next, end)) next++;
    for (let q = h.body; h.scripts && q + 17 <= next; q++) {
      const len = scriptAt(r, q, next);
      if (len < 0) continue;
      hits++;
      if (len) offs.push(q + 9 + len), lens.push(len); else empty.push(at);
    }
    if (h.scripts > 1 || hits !== h.scripts) return `object ${seen - 1} has ${hits} script parts`;
    if (offs.length > 4096) return 'object count';
    at = next;
  }
  if (seen !== want) return 'object count';
  return offs.length ? { groupOff, offs, lens, empty } : 'nothing scripted';
}

// cached vs saved record: null = equal outside the patched fields (count of differing fields in w), else why not. w.stack = the
// stack index every carried object of this save must hold (set by the first one)
export function recDiff(cached: Buffer, saved: Buffer, w: { patched: number; stack?: number }): string | null {
  if (cached.length !== saved.length) return `size ${saved.length} != cached ${cached.length}`;
  const f = patchFields(cached);
  if (typeof f === 'string') return `cached record refused: ${f}`;
  const allowed = new Set([f.groupOff, ...f.offs.flatMap(o => [o, o + 4])]);
  for (let p = 0; p < cached.length;) {
    if (allowed.has(p)) { if (rd(cached, p) !== rd(saved, p)) w.patched++; p += 4; continue; }
    if (cached[p] !== saved[p]) return `byte 0x${p.toString(16)} differs outside the index fields`;
    p++;
  }
  if (rd(saved, f.groupOff) < 0) return 'group index below 0';
  for (const o of f.offs) {
    if (rd(saved, o) < 0) return `script index at 0x${o.toString(16)} below 0`;
    const st = rd(saved, o + 4);
    w.stack ??= st;
    if (st < 0 || st !== w.stack) return `stack index ${st} at 0x${(o + 4).toString(16)}, not the shared ${w.stack}`;
  }
  return null;
}

// type + instance -> unpacked bytes, over every DBPF file given (first hit wins; group ignored as native ClDbpf does)
export function resIn(pkgs: Buffer[], type: number, inst: bigint): Buffer | null {
  for (const pkg of pkgs) {
    if (pkg.length < 96 || pkg.toString('latin1', 0, 4) !== 'DBPF') continue;
    for (const e of readIndex(pkg))
      if (e.type >>> 0 === type && e.inst === inst) {
        const raw = pkg.subarray(e.offset, e.offset + e.fileSize);
        return e.compressed === 0xffff ? refpack(raw) : Buffer.from(raw);
      }
  }
  return null;
}

export function carryDiff(cachePkg: Buffer | null, savePkgs: Buffer[], log: string, name: string, minLots = 1): { ok: boolean; result?: string; error?: string } {
  const fail = CARRY_FAIL.exec(log);
  if (fail) return { ok: false, error: `carrydiff ${name}: FAIL carry write lot=0x${fail[1]} in the log` };
  const lots = [...new Set([...log.matchAll(CARRY_OK)].map(m => m[1]))];
  if (lots.length < minLots) return { ok: false, error: `carrydiff ${name}: ${lots.length} carried lots < ${minLots} (hollow)` };
  if (!cachePkg) return { ok: false, error: `carrydiff ${name}: page-out cache saveload-source.nhd missing` };
  if (!savePkgs.length) return { ok: false, error: `carrydiff ${name}: no save package` };
  let rec = 0, keys = 0, lotdata = 0;
  const w: { patched: number; stack?: number } = { patched: 0 }, bad: string[] = [];
  for (const hex of lots) {
    const inst = BigInt('0x' + hex);
    const c = resIn([cachePkg], T_REC, inst), s = resIn(savePkgs, T_REC, inst);
    const why = !c ? 'record not in the cache' : !s ? 'record not in the save' : recDiff(c, s, w);
    if (why) bad.push(`lot=0x${hex} rec: ${why}`); else rec++;
    const ck = resIn([cachePkg], T_KEYS, inst), sk = resIn(savePkgs, T_KEYS, inst);
    if (ck && sk && ck.equals(sk)) keys++; else bad.push(`lot=0x${hex} keys: ${!ck ? 'not in the cache' : !sk ? 'not in the save' : 'differ'}`);
    const cd = resIn([cachePkg], T_LOTDATA, inst), sd = resIn(savePkgs, T_LOTDATA, inst);
    if ((!cd && !sd) || (cd && sd && cd.equals(sd))) lotdata++; else bad.push(`lot=0x${hex} lotdata: ${!cd ? 'not in the cache' : !sd ? 'not in the save' : 'differ'}`);
  }
  const line = `carrydiff ${name} lots=${lots.length} rec=${rec}/${lots.length} keys=${keys}/${lots.length} lotdata=${lotdata}/${lots.length} patched=${w.patched}`;
  return bad.length ? { ok: false, error: `${line}: ${bad.slice(0, 5).join('; ')}` } : { ok: true, result: line };
}

// the repro step: files from the user folder, log text from the caller
export function carryDiffStep(user: string, log: string, args: { name?: string; minLots?: number } | undefined): { ok: boolean; result?: string; error?: string } {
  const a = args ?? {};
  if (!a.name || !SAVE_NAME.test(a.name)) return { ok: false, error: `carry_diff: bad save name ${JSON.stringify(a.name)}` };
  const cache = join(user, 'ts3native', 'lw', 'clouded', 'saveload-source.nhd'), dir = join(user, 'Saves', `${a.name}.sims3`);
  const pkgs = existsSync(dir) && statSync(dir).isDirectory() ? readdirSync(dir).map(f => join(dir, f)).filter(p => statSync(p).isFile()).map(p => readFileSync(p)) : [];
  return carryDiff(existsSync(cache) ? readFileSync(cache) : null, pkgs, log, a.name, a.minLots ?? 1);
}

if (process.argv[2] === '--self-test') {
  const assert = await import('node:assert/strict');
  const { writePackage } = await import('../dbpf.ts');
  const u32 = (v: number) => { const b = Buffer.alloc(4); b.writeUInt32LE(v >>> 0); return b; };
  const u64 = (v: bigint) => { const b = Buffer.alloc(8); b.writeBigUInt64LE(v); return b; };
  // record in the real layout (docs/51 V-827-11): head, two key tables, 16 bytes, two 0, group, span, count, objects, shared sections
  const part = (script: number, stack: number, name = 'abc') => Buffer.concat([u32(6), u32(name.length), Buffer.from(name), Buffer.from([1]), u32(script), u32(stack)]);
  const head = (id: bigint, ...types: number[]) => Buffer.concat([u64(id), u32(0xa), u32(types.length), ...types.map(u32), Buffer.alloc(6)]);
  const obj = (id: bigint, body: Buffer, ...types: number[]) => Buffer.concat([head(id, ...types), Buffer.alloc(3, 0x11), body, Buffer.alloc(5, 0x22)]);
  const PLAIN = 0x54cb7ebb, none = Buffer.alloc(0);
  const wrap = (group: number, count: number, objs: Buffer) => Buffer.concat([u32(20), u32(1), u32(0x55), u32(1), Buffer.alloc(12, 0x33), u32(0), Buffer.alloc(16, 0x44), u32(0), u32(0),
    u32(group), u32(objs.length + 4), u32(count), objs, Buffer.from([1, 1, 2, 0]), u32(0x77), u32(3), Buffer.alloc(3, 0x66), u32(0x78), u32(0)]);
  // object 3 has no script component, object 4's script was gone at the save: neither has an entry
  const mkRec = (group: number, s1: number, s2: number, st1 = 3, st2 = st1, body2 = part(s2, st2)) => wrap(group, 4, Buffer.concat([
    obj(0x1001n, part(s1, st1), PLAIN, SCRIPT_TYPE), obj(0x1002n, body2, SCRIPT_TYPE), obj(0x1003n, none, PLAIN), obj(0x1004n, part(-1, -1, ''), SCRIPT_TYPE)]));
  const keyTab = Buffer.from([3, 0, 1, 0, 0, 0, 0]);
  const LOT = 0x00000000ABCD0001n;
  const pkg = (rec: Buffer, keys = keyTab, lotdata: Buffer | null = Buffer.from('lotdata')) => writePackage([
    { type: T_REC, group: 0, instance: LOT, data: rec }, { type: T_KEYS, group: 0x00f0b54d, instance: LOT, data: keys },
    ...(lotdata ? [{ type: T_LOTDATA, group: 0, instance: LOT, data: lotdata }] : [])]);
  const log = 'x\n[t] OK   clouded: carry write lot=0x00000000ABCD0001 objects=2 keys=1 bytes=99\n';
  const cache = pkg(mkRec(7, 10, 11));

  const f = patchFields(mkRec(7, 10, 11));
  assert.ok(typeof f !== 'string');
  assert.equal((f as any).offs.length, 2);
  assert.equal(mkRec(7, 10, 11).readInt32LE((f as any).groupOff), 7, 'group field found');
  assert.equal(mkRec(7, 10, 11).readInt32LE((f as any).offs[1]), 11, 'second script index found');

  const ok = carryDiff(cache, [pkg(mkRec(3, 40, 41))], log, 'S');
  assert.equal(ok.result, 'carrydiff S lots=1 rec=1/1 keys=1/1 lotdata=1/1 patched=3', ok.error);
  assert.match(carryDiff(cache, [cache], log, 'S').result!, /patched=0$/, 'unchanged indexes are fine');
  // a byte outside the index fields
  const r2 = mkRec(3, 40, 41); r2[2] ^= 1;
  assert.match(carryDiff(cache, [pkg(r2)], log, 'S').error!, /rec=0\/1 .*byte 0x2 differs/);
  // the stack index (after the script index) is not an allowed field
  const r3 = mkRec(3, 40, 41, 3, 5);
  assert.match(carryDiff(cache, [pkg(r3)], log, 'S').error!, /stack index 5 .* not the shared 3/, 'one wrong stack index');
  assert.match(carryDiff(cache, [pkg(mkRec(3, 40, 41, -1))], log, 'S').error!, /stack index -1/);
  assert.match(carryDiff(cache, [pkg(mkRec(3, -1, 41))], log, 'S').error!, /script index .* below 0/);
  assert.match(carryDiff(cache, [pkg(mkRec(-1, 40, 41))], log, 'S').error!, /group index below 0/);
  assert.equal(recDiff(mkRec(7, 10, 11), mkRec(3, 40, 41), { patched: 0, stack: 3 }), null);
  assert.match(recDiff(mkRec(7, 10, 11), mkRec(3, 40, 41), { patched: 0, stack: 9 })!, /not the shared 9/, 'one stack index for the whole save');
  assert.match(carryDiff(pkg(mkRec(7, 10, 11, 1, 2)), [pkg(mkRec(3, 40, 41, 8))], log, 'S').result!, /patched=5$/, 'both stack indexes are patched fields');
  // the empty script part keeps its -1s
  const r4 = mkRec(3, 40, 41); r4.writeInt32LE(4, r4.lastIndexOf(Buffer.concat([u32(-1), u32(-1)])));
  assert.match(carryDiff(cache, [pkg(r4)], log, 'S').error!, /outside the index fields/);
  // size differs, key table differs, lot data differs / missing, both missing ok
  assert.match(carryDiff(cache, [pkg(Buffer.concat([mkRec(7, 10, 11), Buffer.alloc(1)]))], log, 'S').error!, /size/);
  assert.match(carryDiff(cache, [pkg(mkRec(7, 10, 11), Buffer.from([3, 0, 1, 1, 0, 0, 0]))], log, 'S').error!, /keys=0\/1 .*keys: differ/);
  assert.match(carryDiff(cache, [pkg(mkRec(7, 10, 11), keyTab, Buffer.from('lotdatX'))], log, 'S').error!, /lotdata: differ/);
  assert.match(carryDiff(cache, [pkg(mkRec(7, 10, 11), keyTab, null)], log, 'S').error!, /lotdata: not in the save/);
  assert.equal(carryDiff(pkg(mkRec(7, 10, 11), keyTab, null), [pkg(mkRec(7, 10, 11), keyTab, null)], log, 'S').ok, true, 'absent in both');
  // record missing in the save, cache missing, hollow, FAIL line, no save package
  assert.match(carryDiff(cache, [writePackage([{ type: 1, group: 0, instance: 1n, data: Buffer.alloc(4) }])], log, 'S').error!, /record not in the save/);
  assert.match(carryDiff(null, [cache], log, 'S').error!, /cache .* missing/);
  assert.match(carryDiff(cache, [cache], 'nothing carried', 'S').error!, /0 carried lots < 1 \(hollow\)/);
  assert.match(carryDiff(cache, [cache], log + 'FAIL clouded: carry write lot=0x00000000ABCD0001 emit=0 patch=-5: x\n', 'S').error!, /FAIL carry write/);
  assert.match(carryDiff(cache, [], log, 'S').error!, /no save package/);
  // records native refuses, never compared loosely
  const bad = (r: Buffer, why: RegExp) => assert.match(String(patchFields(r)), why);
  bad(mkRec(7, 10, 11, 3, 3, Buffer.concat([part(11, 3), part(12, 3)])), /object 1 has 2 script parts/);
  bad(mkRec(7, 10, 11, 3, 3, none), /object 1 has 0 script parts/);
  bad(mkRec(7, 10, 11, 3, 3, part(11, 3, '')), /object 1 has 0 script parts/);
  bad(mkRec(7, 10, 11, 3, 3, part(11, 3, 'a c')), /object 1 has 0 script parts/);
  bad(wrap(7, 1, obj(1n, part(1, 1), SCRIPT_TYPE, SCRIPT_TYPE)), /script parts/);
  bad(wrap(7, 2, obj(1n, part(1, 1), SCRIPT_TYPE)), /object count/);
  bad(wrap(7, 1, Buffer.concat([obj(1n, part(1, 1), SCRIPT_TYPE), obj(2n, none, PLAIN)])), /object count/);
  bad(wrap(7, 1, obj(1n, part(1, 1), SCRIPT_TYPE, 0x12345678)), /object count/);
  bad(wrap(7, 0, none), /nothing scripted/);
  const whole = mkRec(7, 10, 11);
  for (let n = 0; n < whole.length; n++) assert.equal(typeof patchFields(whole.subarray(0, n)), 'string', `cut to ${n} bytes`);
  bad(Buffer.concat([whole, Buffer.alloc(1)]), /tail/);
  const at = (p: number, v: number) => { const b = Buffer.from(whole); b.writeInt32LE(v, p); return b; };
  bad(at(0, 19), /head/); bad(at(48, 1), /head/); bad(at(52, 1), /head/); bad(at(60, 3), /head/);
  assert.match(carryDiff(pkg(at(0, 19)), [pkg(at(0, 19))], log, 'S').error!, /cached record refused/);
  // log regexes
  assert.equal([...'OK   clouded: carry write lot=0x00000000ABCD0001 a\nOK  clouded: carry write lot=0x00000000ABCD0002'.matchAll(CARRY_OK)].length, 1);
  assert.equal(CARRY_FAIL.test('FAIL clouded: carry write lot=0x00000000ABCD0001 emit=1 patch=0'), true);
  assert.equal(CARRY_FAIL.test('OK   clouded: carry write lot=0x00000000ABCD0001'), false);
  // the step: name check, files from a temp user folder
  const u = mkdtempSync(join(tmpdir(), 'carrydiff-'));
  try {
    assert.equal(carryDiffStep(u, log, { name: '..\\x' }).ok, false, 'path traversal refused');
    mkdirSync(join(u, 'ts3native', 'lw', 'clouded'), { recursive: true }); mkdirSync(join(u, 'Saves', 'S.sims3'), { recursive: true });
    writeFileSync(join(u, 'ts3native', 'lw', 'clouded', 'saveload-source.nhd'), cache);
    writeFileSync(join(u, 'Saves', 'S.sims3', 'world.nhd'), pkg(mkRec(3, 40, 41)));
    writeFileSync(join(u, 'Saves', 'S.sims3', 'Meta.data'), Buffer.from('not dbpf'));
    assert.equal(carryDiffStep(u, log, { name: 'S' }).result, 'carrydiff S lots=1 rec=1/1 keys=1/1 lotdata=1/1 patched=3');
    assert.match(carryDiffStep(u, log, { name: 'S', minLots: 2 }).error!, /< 2/);
  } finally { rmSync(u, { recursive: true, force: true }); }
  console.log('carry-diff selftest: PASS');
}
