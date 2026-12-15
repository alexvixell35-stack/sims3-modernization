// Offline test of the carry-save record layout on real lot records (docs/1001): the native reader itself (carry-records.cpp, the pure
// part of clouded-carry.inl), the port in harness/carry-diff.ts and the independent reader save-lot-records.ts, lot by lot.
//   node tools/carry-records.ts [--reader <dir with save-lot-records.ts and save-objs.ts>] [--mutants] <copy.nhd> [...]
// Reads save COPIES only. Per record: same fields in all three readers; patched by native and compared by recDiff; restored at the
// independent reader's positions, byte-equal; damaged variants refused by all. Exit 1 on any finding. Needs the VC tools.
// --mutants: every entry of MUTANTS (one changed line of the native reader or of carry-diff.ts) must be caught.
import { execFileSync, spawnSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';
import { parseArgs } from 'node:util';
import { writePackage } from './dbpf.ts';
import { readIndex, refpack } from './extract-assemblies.ts';
import { patchFields, recDiff, T_REC } from './harness/carry-diff.ts';

const NATIVE = resolve(import.meta.dirname, '../native/ts3native'), INL = join(NATIVE, 'clouded-carry.inl');
const DIFF = join(import.meta.dirname, 'harness/carry-diff.ts');
const GROUP = 0x54321, STACK = 0x123457, SHIFT = 1000003;  // = carry-records.cpp
type Row = { inst: string; len: number; rc: number; groupOff: number; offs: number[]; lens: number[]; hashes: number[]; refuses: number; patch: number; undo: number };

const MUTANTS: { name: string; file: string; from: string; to: string }[] = [
  { name: 'native: stack number not written', file: INL, from: 'ClCarryWr(rec + t->off[i] + 4, newStack);', to: '' },
  { name: 'native: wrong stack number from the second object on', file: INL, from: 'ClCarryWr(rec + t->off[i] + 4, newStack);', to: 'ClCarryWr(rec + t->off[i] + 4, newStack + (i > 0));' },
  { name: 'native: stack number below 0 accepted', file: INL, from: ' || ClCarryRd(rec + o + 4) < 0) return -4;', to: ') return -4;' },
  { name: 'native: missing script part read as present', file: INL, from: 'if (hits != scripts) return -4;', to: 'if (hits > scripts) return -4;' },
  { name: 'native: record cut in its last section accepted', file: INL, from: 'if (e != size) return -5;', to: '' },
  { name: 'native: wrong object count accepted', file: INL, from: 'if (seen != want) return t->n = 0, -3;', to: '' },
  { name: 'native: class name one byte long', file: INL, from: 't->nameLen[t->n++] = len;', to: 't->nameLen[t->n++] = len + 1;' },
  { name: 'port: wrong stack number accepted', file: DIFF, from: 'if (st < 0 || st !== w.stack)', to: 'if (st < 0)' },
  { name: 'port: stack number below 0 accepted', file: DIFF, from: 'if (st < 0 || st !== w.stack)', to: 'if (st !== w.stack)' },
  { name: 'port: missing script part read as present', file: DIFF, from: '|| hits !== h.scripts)', to: '|| hits > h.scripts)' },
  { name: 'port: record cut in its last section accepted', file: DIFF, from: "if (e !== n) return 'tail';", to: '' },
  { name: 'port: wrong object count accepted', file: DIFF, from: "if (seen !== want) return 'object count';", to: '' },
];

const { values: opt, positionals: files } = parseArgs({ allowPositionals: true, options: { reader: { type: 'string', default: import.meta.dirname }, mutants: { type: 'boolean' } } });
if (!files.length) { console.error('usage: carry-records.ts [--reader <dir>] [--mutants] <copy.nhd> [...]'); process.exit(2); }
const load = (f: string) => import(pathToFileURL(resolve(opt.reader!, f)).href);
const { readLot } = await load('save-lot-records.ts'), { openObjs, T_OBJS } = await load('save-objs.ts');
const tmp = mkdtempSync(join(tmpdir(), 'carryrec-'));

function build(inl: string): string {
  const cut = (f: string, head: string) => {
    const s = readFileSync(join(NATIVE, f), 'utf8').replace(/\r\n/g, '\n'), i = s.indexOf(`\n${head}`), z = s.indexOf('\n}\n', i);
    if (i < 0 || z < 0) throw new Error(`${head} not found in ${f}`);
    return s.slice(i + 1, z + 3);
  };
  const deps = join(tmp, 'deps.h'), bat = join(tmp, 'build.cmd'), exe = join(tmp, 'carry-records.exe');
  writeFileSync(deps, cut('clouded.cpp', 'static int ClDbpf(') + cut('decompress.cpp', 'int __cdecl RefpackRef('));
  writeFileSync(bat, ['@echo off', 'setlocal',
    'for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\\Microsoft Visual Studio\\Installer\\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSDIR=%%i"',
    'call "%VSDIR%\\VC\\Auxiliary\\Build\\vcvars32.bat" >nul || exit /b 1',
    `cl /nologo /O2 /MT /W4 /WX /wd4505 "/DCARRY_DEPS=\\"deps.h\\"" "/DCARRY_INL=\\"${basename(inl)}\\"" /I"${tmp}" /I"${NATIVE}" /Fo"${tmp}\\\\" /Fe"${exe}" "${join(NATIVE, 'carry-records.cpp')}" || exit /b 1`].join('\r\n'));
  try { execFileSync('cmd.exe', ['/c', bat], { encoding: 'utf8', stdio: 'pipe', timeout: 120_000, windowsHide: true }); }
  catch (e) { throw new Error(`build: ${(e as { stdout: string }).stdout}`); }
  return exe;
}
function native(exe: string, pkg: string, insts: bigint[]): { rows: Row[]; patched: Buffer } {
  const list = join(tmp, 'insts.txt'), out = join(tmp, 'patched.bin');
  writeFileSync(list, insts.map(i => i.toString(16)).join('\n'));
  const s = execFileSync(exe, [pkg, list, out], { encoding: 'utf8', maxBuffer: 1 << 28, timeout: 120_000, windowsHide: true });
  return { rows: s.trim().split(/\r?\n/).map(l => JSON.parse(l)), patched: readFileSync(out) };
}
const fnv = (s: string) => { let h = 2166136261; for (const c of Buffer.from(s, 'latin1')) h = Math.imul(h ^ c, 16777619); return h | 0; };
const same = (a: number[], b: number[]) => a.length === b.length && a.every((x, i) => x === b[i]);
const put = (r: Buffer, p: number, v: number) => { const b = Buffer.from(r); b.writeInt32LE(v, p); return b; };
const add = (m: Map<string, number>, k: string, n = 1) => m.set(k, (m.get(k) ?? 0) + n);

// returns the findings
function run(exe: string, quiet = false): string[] {
  const bad: string[] = [], total = { lots: 0, layout: 0, carried: 0, agree: 0, damaged: 0 };
  for (const f of files) {
    const name = basename(f), pkg = readFileSync(f), ix = readIndex(pkg);
    const get = (e: (typeof ix)[number]) => { const raw = pkg.subarray(e.offset, e.offset + e.fileSize); return Buffer.from(e.compressed ? refpack(raw) : raw); };
    const recs = ix.filter(e => e.type >>> 0 === T_REC).map(e => ({ inst: e.inst, r: get(e) }));
    const O = openObjs(get(ix.find(e => e.type >>> 0 === T_OBJS)!));
    const cls = (i: number): string => i >= 0 && i < O.n && O.o[O.off(i)] === 16 ? O.classes[O.o.readInt32LE(O.off(i) + 1)].name : '';
    // the save's TaskStateCollection: {257, count, 20 = offset of the entries, k, offset of k x 8 bytes that end it}, count x i32 (-1 = not
    // sleeping, else 0 or an offset past the entries) [inferred from the bytes; a value that does not fit stops the run]
    const ti = Array.from({ length: O.n }, (_, i) => i).filter(i => cls(i) === 'ScriptCore.TaskStateCollection'), tp = ti.map(i => O.off(i) + 5);
    if (tp.length !== 1 || tp[0] + O.o.readUInt32LE(tp[0] + 16) + 8 * O.o.readUInt32LE(tp[0] + 12) !== O.off(ti[0] + 1) || O.o.readUInt32LE(tp[0]) !== 257 || O.o.readUInt32LE(tp[0] + 8) !== 20) throw new Error(`${name}: TaskStateCollection`);
    const nTask = O.o.readUInt32LE(tp[0] + 4), task = (i: number) => O.o.readInt32LE(tp[0] + 20 + 4 * i);
    let asleep = 0;
    for (let i = 0; i < nTask; i++) {
      const v = task(i);
      if (v !== -1) asleep++;
      if (v < -1 || (v > 0 && v < 20 + 4 * nTask) || v >= O.o.readUInt32LE(tp[0] + 16)) throw new Error(`${name}: task entry ${i} is ${v}`);
    }

    const { rows, patched } = native(exe, f, recs.map(x => x.inst));
    if (rows.length !== recs.length) bad.push(`${name}: ${rows.length} rows of ${recs.length}`);
    const why = new Map<string, number>(), w: { patched: number; stack?: number } = { patched: 0 };
    const broken: { what: string; r: Buffer }[] = [];
    let layout = 0, carried = 0, agree = 0, pos = 0, objs = 0, emptyLots = 0;
    rows.forEach((n, i) => {
      const { inst, r } = recs[i], at = `${name} lot ${inst.toString(16)}`, before = bad.length;
      const F = patchFields(r);
      let L: ReturnType<typeof readLot> | null = null, lerr = '';
      // the independent reader wants a script part per script component; objects without one (native: empty name, left as they are)
      // are shown to it as having another component
      const shown = Buffer.from(r);
      if (typeof F !== 'string') for (const h of F.empty)
        for (let k = 0; k < r.readUInt32LE(h + 12); k++) if (r.readUInt32LE(h + 16 + 4 * k) === 0x23177498) shown.writeUInt32LE(0x54cb7ebb, h + 16 + 4 * k);
      try { L = readLot(shown, cls); } catch (e) { lerr = (e as Error).message; }
      if (n.len !== r.length) bad.push(`${at}: native unpacked ${n.len} bytes, not ${r.length}`);
      if (n.rc < 0 || typeof F === 'string' || !L) {
        const scripts = L?.objs.filter((o: any) => o.script).length;
        if (n.rc === 0 || typeof F !== 'string' || (L && scripts)) bad.push(`${at}: native ${n.rc}, port ${typeof F === 'string' ? F : 'ok'}, reader ${lerr || 'ok'}`);
        else agree++;
        add(why, n.rc === -6 ? 'nothing scripted' : `layout ${n.rc} (${F})`);
        return;
      }
      layout++;
      if (F.empty.length) emptyLots++;
      const s = L.objs.map((o: any) => o.script).filter(Boolean) as { name: string; at: number; v: number; stack: number }[];
      objs += s.length;
      const groupAt = L.objs[0].at - 12;  // group, span, count, first object
      if (n.groupOff !== F.groupOff || !same(n.offs, F.offs) || !same(n.lens, F.lens)) bad.push(`${at}: native and the port differ`);
      if (n.groupOff !== groupAt || r.readUInt32LE(groupAt) !== L.group || !same(n.offs, s.map(x => x.at)) || !same(n.lens, s.map(x => x.name.length)) || !same(n.hashes, s.map(x => fnv(x.name))))
        bad.push(`${at}: native and the independent reader differ`);
      if (cls(L.group) !== 'ScriptCore.ScriptObjectGroup') bad.push(`${at}: group record is ${cls(L.group)}`);
      const twice = new Set(s.map(x => x.v)).size !== s.length;
      if (!n.refuses || n.patch || n.undo) bad.push(`${at}: refuses ${n.refuses}, patch ${n.patch}, undo ${n.undo}${twice ? ' (a script index twice)' : ''}`);
      // the bytes native wrote
      const p = Buffer.from(patched.subarray(pos, pos += n.len)), diff = recDiff(r, p, w);
      if (diff) bad.push(`${at}: patched record: ${diff}`);
      if (w.stack !== STACK || p.readInt32LE(groupAt) !== GROUP || s.some(x => p.readInt32LE(x.at) !== x.v + SHIFT || p.readInt32LE(x.at + 4) !== STACK)) bad.push(`${at}: patched numbers wrong`);
      p.writeInt32LE(L.group, groupAt);
      for (const x of s) p.writeInt32LE(x.v, x.at), p.writeInt32LE(x.stack, x.at + 4);
      if (!p.equals(r)) bad.push(`${at}: restored record differs`);
      if (bad.length === before) agree++;
      // would the save carry it: the managed checks that a file can answer
      const no = s.some(x => cls(x.v) !== x.name) ? 'class' : s.some(x => x.name === 'Sims3.Gameplay.Actors.Sim') ? 'Sim on the lot'
        : s.some(x => x.stack >= nTask) ? 'stack out of range' : s.some(x => task(x.stack) !== -1) ? 'sleeper' : '';
      if (no) add(why, no); else carried++;
      const end = groupAt + 8 + r.readUInt32LE(groupAt + 4);
      broken.push({ what: 'cut by 1', r: r.subarray(0, -1) }, { what: 'cut in half', r: r.subarray(0, r.length >> 1) }, { what: 'cut before the shared sections', r: r.subarray(0, end) },
        { what: 'one byte too long', r: Buffer.concat([r, Buffer.alloc(1)]) }, { what: 'script part gone', r: put(r, n.offs[0] - 9 - n.lens[0], 7) },
        { what: 'one object more', r: put(r, groupAt + 8, L.objs.length + 1) });
    });
    if (pos !== patched.length) bad.push(`${name}: ${patched.length} patched bytes, not ${pos}`);
    // damaged records: refused by all three
    const bf = join(tmp, 'broken.nhd');
    writeFileSync(bf, writePackage(broken.map((b, i) => ({ type: T_REC, group: 0, instance: BigInt(i + 1), data: b.r }))));
    const B = native(exe, bf, broken.map((_, i) => BigInt(i + 1))).rows;
    broken.forEach((b, i) => {
      let reader = true;
      try { readLot(b.r, cls); } catch { reader = false; }
      const port = typeof patchFields(b.r) !== 'string';
      if (B[i]?.rc === 0 || B[i]?.rc < -100 || !B[i] || port || reader) bad.push(`${name} damaged (${b.what}) accepted: native ${B[i]?.rc}, port ${port}, reader ${reader}`);
    });
    if (!quiet) console.log(`${name}: lots ${recs.length}, layout ok ${layout} (${emptyLots} with a script-less script object), all readers agree ${agree}, scripts ${objs}, would carry ${carried}, refused ${JSON.stringify(Object.fromEntries(why))}, asleep ${asleep} of ${nTask}, damaged refused ${broken.length}`);
    total.lots += recs.length, total.layout += layout, total.carried += carried, total.agree += agree, total.damaged += broken.length;
  }
  if (!quiet) console.log(`total ${JSON.stringify(total)}, findings ${bad.length}`);
  return bad;
}

let failed = 0;
try {
  const bad = run(build(INL));
  if (bad.length) { failed = 1; console.log(bad.slice(0, 20).join('\n')); }
  for (const m of opt.mutants ? MUTANTS : []) {
    const src = readFileSync(m.file, 'utf8').replace(/\r\n/g, '\n');
    if (src.split(m.from).length !== 2) throw new Error(`mutant "${m.name}" does not apply`);
    const mut = src.replace(m.from, () => m.to);
    let how = '';
    if (m.file === INL) {
      const f = join(tmp, 'mutant.inl');
      writeFileSync(f, mut);
      how = run(build(f), true)[0] ?? '';
    } else {
      const f = join(tmp, 'carry-diff.ts'), here = (p: string) => pathToFileURL(join(import.meta.dirname, p)).href;
      writeFileSync(f, mut.replaceAll("'../extract-assemblies.ts'", `'${here('extract-assemblies.ts')}'`).replaceAll("'../dbpf.ts'", `'${here('dbpf.ts')}'`));
      const x = spawnSync(process.execPath, [f, '--self-test'], { encoding: 'utf8', timeout: 60_000, windowsHide: true });
      if (x.status !== 0) how = /AssertionError.*/.exec(x.stderr)?.[0] ?? '';
    }
    console.log(`${how ? 'killed  ' : 'SURVIVED'} ${m.name}${how ? ': ' + how.slice(0, 140) : ''}`);
    if (!how) failed = 1;
  }
} finally { rmSync(tmp, { recursive: true, force: true }); }
process.exit(failed);
