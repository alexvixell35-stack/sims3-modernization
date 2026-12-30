// Checks that TS3W.exe's registered native-call table pairs each name with the right function: compares the stack slots a
// body reads (stackargs.py) with the slots the managed extern declares, with the table as is and shifted by one row.
// Usage: node tools/ghidra/names/pairing.ts <TS3W.exe> <decompiled/ScriptCore dir> <slots.tsv> [out.csv]
//        node tools/ghidra/names/pairing.ts --self-check
// out.csv gets one line per table row: address,name,run,shared (1 = the address serves several names), then the checks of
// that row: args (match, more = body reads more than declared, fewer; empty = not countable) and body (match = body read).
import assert from 'node:assert/strict';
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { bindingRows } from '../../internal-calls-map.ts';

// Stack slots per by-value type; a type missing here makes the declaration unusable (unknown size).
const SLOTS: Record<string, number> = {
  bool: 1, byte: 1, sbyte: 1, char: 1, short: 1, ushort: 1, int: 1, uint: 1, float: 1, IntPtr: 1, string: 1, object: 1,
  Delegate: 1, Type: 1, Array: 1, long: 2, ulong: 2, double: 2,
  ObjectGuid: 2, Vector2: 2, Vector3: 3, LotLocation: 3, ResourceKey: 4, PackageId: 4, Quaternion: 4, RouteAnimationSpec: 4,
  Rect: 4, Matrix44: 16, eRoomDefinition: 1, FloorFeatureFlags: 1, ThumbnailTechnique: 1, ThumbnailCamera: 1, ThumbnailSize: 1,
};
// Results over 8 bytes come back through a hidden first pointer.
const HIDDEN = new Set(['Vector3', 'ResourceKey', 'Quaternion', 'Matrix44', 'Rect', 'PackageId']);

// Bodies read against their name: handoff fn-names-anchors-1224.md, "Pairing check result".
const BODY_READ = new Set([0x73cf00, 0x73cee0, 0x73d730, 0x740fd0, 0x741820, 0x744940, 0x7449c0, 0x7749d0, 0x774c70, 0x774e90,
  0x775ba0, 0x784430, 0x7846e0, 0x796190, 0xc95d40, 0xd82b10, 0xec4b20, 0x75da40, 0x7426a0, 0x742540]);

/** name -> declared slots; null when a type size is unknown or overloads disagree. */
// mutant: ["instance call has no this","m[1] ? 0 : 1","0"]
// mutant: ["no hidden result pointer","if (HIDDEN.has(m[2])) add(1);","if (false) add(1);"]
// mutant: ["ref passed by value","/^(ref|out) |\\[\\]$/.test(t) ? 1 :",""]
// mutant: ["overloads not merged","out.has(m[3]) && out.get(m[3]) !== n ? null : n","n"]
export function declared(source: string): Map<string, number | null> {
  const out = new Map<string, number | null>();
  let s = source, before: string;
  do { before = s; s = s.replace(/\[(?:DllImport|MarshalAs|MethodImpl|In|Out)\b[^\[\]]*\]/g, ''); } while (s !== before);
  for (const m of s.matchAll(/(static\s+)?extern\s+(?:unsafe\s+)?([\w.<>]+(?:\[\])*)\s+(\w+)\s*\(([^()]*)\)\s*;/g)) {
    let n: number | null = m[1] ? 0 : 1; // an instance call passes `this`
    const add = (k: number | undefined) => { n = n === null || k === undefined ? null : n + k; };
    if (HIDDEN.has(m[2])) add(1);
    else if (m[2] !== 'void' && !/\[\]$/.test(m[2]) && !((SLOTS[m[2]] ?? 9) <= 2)) add(undefined);
    for (const p of m[4].split(',').map(p => p.trim()).filter(Boolean)) {
      const t = p.replace(/\s*=.*$/, '').replace(/\s+\w+$/, '');
      add(/^(ref|out) |\[\]$/.test(t) ? 1 : SLOTS[t.replace(/^params /, '')]);
    }
    out.set(m[3], out.has(m[3]) && out.get(m[3]) !== n ? null : n);
  }
  return out;
}

function selftest() {
  const d = declared(`[DllImport("a.dll", CharSet = CharSet.Unicode)] private static extern void A(ulong id, [MarshalAs(UnmanagedType.SafeArray, SafeArraySubType = VarEnum.VT_UI8)] ulong[] r, float f);
    static extern ResourceKey B(ref Vector3 v, Vector3 w); extern double C(); static extern void D(Mystery m);
    static extern void E(int a); static extern void E(int a, int b);`);
  assert.deepEqual([...d], [['A', 4], ['B', 5], ['C', 1], ['D', null], ['E', null]]);
  console.log('pairing selftest PASS');
}

function main() {
  if (process.argv[2] === '--self-check') return selftest();
  const [exe, dir, slotsFile, csv] = process.argv.slice(2);
  if (!slotsFile) { console.error('usage: node pairing.ts <TS3W.exe> <decompiled/ScriptCore dir> <slots.tsv> [out.csv]'); process.exit(2); }
  const rows = bindingRows(readFileSync(exe));
  const names = new Map<number, number>();
  for (const r of rows) names.set(r.fn, (names.get(r.fn) ?? 0) + 1);
  const decl = declared(readdirSync(dir, { recursive: true, encoding: 'utf8' }).filter(f => f.endsWith('.cs')).map(f => readFileSync(join(dir, f), 'utf8')).join('\n'));
  const read = new Map(readFileSync(slotsFile, 'utf8').split(/\r?\n/).map(l => l.split('\t')).filter(c => /^\d+$/.test(c[1] ?? '')).map(c => [parseInt(c[0], 16), +c[1]]));
  const want = rows.map(r => decl.get(r.name.split('::')[1]));
  const got = rows.map(r => names.get(r.fn)! > 1 ? undefined : read.get(r.fn)); // a shared stub says nothing about its names
  const args = (g: number | undefined, w: number | null | undefined) => g === undefined || w == null ? '' : g === w ? 'match' : g > w ? 'more' : 'fewer';
  if (csv) writeFileSync(csv, 'address,name,run,shared,args,body\n' + rows.map((r, i) =>
    `0x${r.fn.toString(16)},${r.name},${r.run},${names.get(r.fn)! > 1 ? 1 : 0},${args(got[i], want[i])},${BODY_READ.has(r.fn) ? 'match' : ''}\n`).join(''));
  console.log(`rows ${rows.length}, declared ${want.filter(w => w !== undefined).length}, usable declaration ${want.filter(w => w != null).length}, readable unshared body ${got.filter(g => g !== undefined).length}`);
  const line = (label: string, keep: (i: number) => boolean) => {
    for (const s of [-1, 0, 1]) {
      let n = 0, eq = 0, over = 0;
      for (let i = 0; i < rows.length; i++) {
        const g = rows[i + s]?.run === rows[i].run ? got[i + s] : undefined, w = want[i];
        if (g === undefined || w == null || !keep(i)) continue;
        n++; if (g === w) eq++; if (g > w) over++;
      }
      console.log(`${label} shift ${s}: n ${n}, equal ${eq} (${(100 * eq / n).toFixed(1)}%), reads more than declared ${over} (${(100 * over / n).toFixed(1)}%)`);
    }
  };
  line('all', () => true);
  const full = (i: number) => [-1, 0, 1].every(s => rows[i + s]?.run === rows[i].run && got[i + s] !== undefined);
  line('same rows at every shift', full);
  line('same rows, slots differ from both neighbours', i => full(i) && want[i - 1] != null && want[i + 1] != null && want[i] !== want[i - 1] && want[i] !== want[i + 1]);
  const runs = Array.from({ length: rows.at(-1)!.run }, (_, k) => [-1, 0, 1].map(s => rows.filter((r, i) =>
    r.run === k + 1 && want[i] != null && rows[i + s]?.run === r.run && got[i + s] === want[i]).length));
  const best = (r: number[]) => r[1] > r[0] && r[1] > r[2];
  console.log(`runs where shift 0 has the most equal rows: ${runs.filter(best).length} of ${runs.length}; others (run: -1/0/+1): ${runs.map((r, k) => best(r) ? '' : `${k + 1}: ${r.join('/')}`).filter(Boolean).join(', ')}`);
  const bad = rows.map((r, i) => ({ r, g: got[i], w: want[i] })).filter(b => b.g !== undefined && b.w != null && b.g > b.w);
  for (const b of bad.slice(0, 20)) console.log(`reads more: 0x${b.r.fn.toString(16)} ${b.r.name} run ${b.r.run} read ${b.g} declared ${b.w}`);
}

main();
