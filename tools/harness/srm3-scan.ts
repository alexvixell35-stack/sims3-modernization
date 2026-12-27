// Offline scan of saves for script tasks the game marked failed at save time (ScriptCore TaskStateCollection.WriteTask Failed
// writes offset 0; the load turns it into InvalidSavedTaskContext and resets the Sim). Read only, except --clean.
//   node tools/harness/srm3-scan.ts [--saves <Saves dir>] [--prefix SvFail-] [--clean]
// Prints one row per save and a rate per arm (the name's second part: SvFail-<arm>-NN). --clean deletes only <prefix>* saves.
// docs/handoff/srm3-savefail-1220.md. The RefPack reader is the one from that handoff.
import { readdirSync, readFileSync, rmSync } from 'node:fs';
import { homedir } from 'node:os';
import { join } from 'node:path';

export function unref(b: Buffer): Buffer {
  const f = b[0]!; let p = 2, n: number;
  if (f & 0x80) { n = b.readUInt32BE(2); p = 6 } else { n = b.readUIntBE(2, 3); p = 5 }
  if (f & 1) p += (f & 0x80) ? 4 : 3;
  const o = Buffer.alloc(n); let q = 0;
  while (p < b.length) {
    const c = b[p++]!; let l: number, k = 0, d = 0;
    if (c < 0x80) { const a = b[p++]!; l = c & 3; k = ((c & 0x1c) >> 2) + 3; d = ((c & 0x60) << 3) + a + 1 }
    else if (c < 0xc0) { const a = b[p++]!, e = b[p++]!; l = a >> 6; k = (c & 0x3f) + 4; d = ((a & 0x3f) << 8) + e + 1 }
    else if (c < 0xe0) { const a = b[p++]!, e = b[p++]!, g = b[p++]!; l = c & 3; k = ((c & 0xc) << 6) + g + 5; d = ((c & 0x10) << 12) + (a << 8) + e + 1 }
    else if (c < 0xfc) l = ((c & 0x1f) << 2) + 4;
    else l = c & 3;
    b.copy(o, q, p, p + l); p += l; q += l;
    for (let i = 0; i < k; i++, q++) o[q] = o[q - d]!;
    if (c >= 0xfc) break;
  }
  return o;
}

export interface Table { tasks: number; methods: number; saved: number; notSleeping: number; failed: number[] }

/** Task tables of one resource buffer (already unpacked): signature 01 01 00 00, header 20, 1000..50000 tasks. */
export function tables(r: Buffer): Table[] {
  const res: Table[] = []; const sig = Buffer.from([1, 1, 0, 0]); let q = -1;
  while ((q = r.indexOf(sig, q + 1)) >= 0) {
    if (q + 20 > r.length) break;
    const n = r.readUInt32LE(q + 4), h = r.readUInt32LE(q + 8), mm = r.readUInt32LE(q + 12);
    if (h !== 20 || n < 1000 || n > 50000 || mm > 2000 || q + 20 + 4 * n > r.length) continue;
    const failed: number[] = []; let neg = 0, pos = 0;
    for (let k = 0; k < n; k++) { const v = r.readInt32LE(q + 20 + 4 * k); if (v === 0) failed.push(k); else if (v < 0) neg++; else pos++ }
    res.push({ tasks: n, methods: mm, saved: pos, notSleeping: neg, failed });
  }
  return res;
}

export function scanSave(dir: string): Table[] {
  const out: Table[] = [];
  for (const f of readdirSync(dir).filter(x => /nhd$/.test(x))) {
    const b = readFileSync(join(dir, f)); const cnt = b.readUInt32LE(36);
    let p = b.readUInt32LE(64); const fl = b.readUInt32LE(p); p += 4; const c: number[] = [];
    for (let i = 0; i < 8; i++) if (fl & (1 << i)) { c[i] = b.readUInt32LE(p); p += 4 }
    for (let i = 0; i < cnt; i++) {
      const e: number[] = [];
      for (let j = 0; j < 8; j++) { if (fl & (1 << j)) e[j] = c[j]!; else { e[j] = b.readUInt32LE(p); p += 4 } }
      const o = e[4]!, z = e[5]! & 0x7fffffff, m = e[6]!; if (m < 200000) continue;
      try { out.push(...tables((e[7]! & 0xffff) ? unref(b.subarray(o, o + z)) : b.subarray(o, o + z))) } catch { /* unreadable resource: skipped */ }
    }
  }
  return out;
}

function selfCheck(): void {
  const r = Buffer.alloc(20 + 4 * 1000); r.set([1, 1, 0, 0]); r.writeUInt32LE(1000, 4); r.writeUInt32LE(20, 8); r.writeUInt32LE(3, 12);
  for (let k = 0; k < 1000; k++) r.writeInt32LE(k === 5 ? 0 : k % 2 ? 7 : -1, 20 + 4 * k);
  const t = tables(r);
  if (t.length !== 1 || t[0]!.failed.join() !== "5" || t[0]!.saved !== 499 || t[0]!.notSleeping !== 500) throw new Error("tables: " + JSON.stringify(t));
  if (tables(Buffer.alloc(100)).length !== 0) throw new Error("tables: empty buffer found a table");
  console.log("srm3-scan self-check ok");
}

function main(): void {
  const args = process.argv.slice(2);
  if (args.includes("--self-check")) return selfCheck();
  const arg = (k: string, d: string) => { const i = args.indexOf(k); return i >= 0 ? args[i + 1]! : d };
  const saves = arg('--saves', join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3', 'Saves'));
  const prefix = arg('--prefix', 'SvFail-');
  const names = readdirSync(saves).filter(n => n.startsWith(prefix) && n.endsWith('.sims3')).sort();
  if (!names.length) { console.log(`no ${prefix}* saves in ${saves}`); process.exit(1) }
  const arms = new Map<string, { saves: number; failedSaves: number; failedTasks: number }>();
  for (const n of names) {
    const t = scanSave(join(saves, n)); const arm = n.slice(prefix.length).split('-')[0]!;
    const failed = t.reduce((s, x) => s + x.failed.length, 0);
    const a = arms.get(arm) ?? { saves: 0, failedSaves: 0, failedTasks: 0 }; a.saves++; if (failed) a.failedSaves++; a.failedTasks += failed; arms.set(arm, a);
    console.log(`${n.replace('.sims3', '')}\ttables ${t.length}\ttasks ${t.map(x => x.tasks).join(',')}\tsaved ${t.map(x => x.saved).join(',')}\tFAILED ${failed}${failed ? '\tidx ' + t.flatMap(x => x.failed).slice(0, 10).join(',') : ''}`);
  }
  for (const [arm, a] of arms) console.log(`ARM ${arm}: ${a.failedSaves}/${a.saves} saves hold a failed task (${a.failedTasks} tasks)`);
  if (args.includes('--clean')) for (const n of names) { rmSync(join(saves, n), { recursive: true, force: true }); console.log('deleted', n) }
}

if (import.meta.main) main();
// mutant: ["failed task value changed", "if (v === 0) failed.push(k)", "if (v === 1) failed.push(k)"]
// mutant: ["negative counted as saved", "else if (v < 0) neg++", "else if (v < 0) pos++"]
