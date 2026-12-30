// Counter-slot collisions across git refs, read with `git grep` / `git show` (no checkout, no network): is a slot block
// free on main, on the other local and remote branches and on fetched PR heads before a branch takes it?
//   node tools/counter-slots.ts [<ref or glob> ...] [--base origin/main] [--list]
//     refs: a branch, remote branch or sha, or a glob over local branches, remote branches and fetched refs/pull/*
//     ('fork/feature/*', 'pull/*/head'); the base is always read first; no ref = the current branch against the base.
//     --list also prints each ref's used ts3fixes slots as ranges.
//   node tools/counter-slots.ts --self-check
// Per ref it reads:
//   ts3fixes slots   index uses in mods/ts3fixes/src: PatchCounters()[N], c[N], pc[N], ctr[N], k[N] with a number or a
//                    `const int kName = N` constant; kCounterSlots (the array size); the slot rows of docs/registry.md
//   ts3native        Ts3nCounters fields that carry their `// +0xNNNN` offset comment; the version rows of docs/registry.md
// FLAG (exit 1):
//   kCounterSlots at or below the highest used slot of a ref (the array would be too short);
//   overlap between two refs: a slot, native offset or registry row that their merge-base does not have and that both
//   use for different things (another constant name or file, another field name, another row text). The same commit on
//   both refs (a stacked branch, a cherry-pick) is not an overlap.
// pr-preflight.ts checks a branch's registry rows against its base; this tool reads the code and any number of refs.
// shortcut: `c[kBase + i]` counts as kBase only, a slot used only through a computed index is not seen, and native fields
// without an offset comment (the oldest ones) are not compared. Extend the two patterns in read() if a miss shows up.
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, matchesGlob, resolve } from 'node:path';
import { registryRows } from './pr-preflight.ts';
import { cleanGitEnv } from './git-env.ts';

const FIXES = 'mods/ts3fixes/src', NATIVE = 'native/ts3native/ts3native.cpp', REGISTRY = 'docs/registry.md';
export interface Usage {
  slots: Map<number, Set<string>>;      // ts3fixes slot -> who uses it: "kName@File.cs" (where the constant is declared) or "lit@File.cs"
  size: number | null;                  // kCounterSlots
  fields: Map<number, string>;          // ts3native counters offset -> field name
  rows: Map<string, [number, number]>;  // docs/registry.md ts3fixes rows: line -> slots
  versions: Map<string, number>;        // docs/registry.md ts3native rows: line -> counters version
}

const git = (cwd: string, args: string[]) => execFileSync('git', args, { cwd, windowsHide: true, encoding: 'utf8', maxBuffer: 256 << 20, stdio: ['ignore', 'pipe', 'pipe'] });
// git grep -o on a ref: [path, match] pairs ([] when nothing matches or the path is not there)
function grep(cwd: string, ref: string, re: string, path: string): [string, string][] {
  const r = spawnSync('git', ['grep', '-o', '-E', re, ref, '--', path], { cwd, windowsHide: true, encoding: 'utf8', maxBuffer: 256 << 20 });
  if (r.status !== 0 && r.status !== 1) throw new Error(`git grep on ${ref} failed: ${r.stderr.trim()}`);
  return r.stdout.split('\n').filter(Boolean).map(l => { const rest = l.slice(ref.length + 1), i = rest.indexOf(':'); return [rest.slice(0, i), rest.slice(i + 1)]; });
}

// mutant: ["any array named c counted", "/^(PatchCounters\\(\\)|c|pc|ctr|k)\\[", "/(PatchCounters\\(\\)|c|pc|ctr|k)\\["]
// mutant: ["literal slot dropped", "if (/^\\d/.test(x[2])) add(", "if (/^\\d/.test(x[2])) void ("]
// mutant: ["array size not read", "decl.get('kCounterSlots')?.n ?? null", "null"]
// mutant: ["native offset read as decimal", "parseInt(x[2], 16)", "parseInt(x[2], 10)"]
// mutant: ["no runs in ranges", "while (s[j + 1] === s[j] + 1) j++;", "void j;"]
// mutant: ["array equal to the top slot accepted", "top >= u.size", "top > u.size"]
// mutant: ["merge-base slot is an overlap", "if (ub && !mb.slots.has(n) && !same(ua, ub))", "if (ub && !same(ua, ub))"]
// mutant: ["same users are an overlap", "!mb.slots.has(n) && !same(ua, ub)", "!mb.slots.has(n)"]
// mutant: ["same field name is an overlap", "if (fb && fb !== fa && !mb.fields.has(o))", "if (fb && !mb.fields.has(o))"]
// mutant: ["touching rows not an overlap", "a0 <= b1 && b0 <= a1", "a0 < b0 && b1 < a1"]
// mutant: ["version twice missed", "if (vb === va && !mb.versions.has(lb)", "if (vb !== va && !mb.versions.has(lb)"]
// mutant: ["glob taken as a name", "/[*?[]/.test(a)", "false"]
// mutant: ["ref listed twice", "if (!out.includes(r)) out.push(r);", "out.push(r);"]
// mutant: ["size flag dropped", "if (f && shas.indexOf(shas[i]) === i)", "if (false)"]
// uses: [file, 'c[kName' | 'PatchCounters()[12' | ...], consts: [file, 'kName = 12']
export function fixesSlots(uses: [string, string][], consts: [string, string][]): { slots: Map<number, Set<string>>; size: number | null } {
  const decl = new Map<string, { n: number; file: string }>(), base = (p: string) => p.slice(p.lastIndexOf('/') + 1);
  for (const [file, m] of consts) { const x = /^(k\w+) = (\d+)$/.exec(m); if (x && !decl.has(x[1])) decl.set(x[1], { n: +x[2], file: base(file) }); }
  const slots = new Map<number, Set<string>>(), add = (n: number, who: string) => { const s = slots.get(n) ?? new Set<string>(); s.add(who); slots.set(n, s); };
  for (const [file, m] of uses) {
    const x = /^(PatchCounters\(\)|c|pc|ctr|k)\[(k\w+|\d+)$/.exec(m); // an array named otherwise (int[kN], names[kX]) is no counters array
    if (!x) continue;
    if (/^\d/.test(x[2])) add(+x[2], `lit@${base(file)}`);
    else { const d = decl.get(x[2]); if (d) add(d.n, `${x[2]}@${d.file}`); }
  }
  return { slots, size: decl.get('kCounterSlots')?.n ?? null };
}
// 'volatile LONG yrRefusals;               // +0x6BCC' -> 0x6BCC: yrRefusals
export function nativeFields(lines: string[]): Map<number, string> {
  const out = new Map<number, string>();
  for (const l of lines) { const x = /LONG (\w+)(?:\[[^\]]*\])?;\s*\/\/ \+0x([0-9A-Fa-f]+)$/.exec(l); if (x) out.set(parseInt(x[2], 16), x[1]); }
  return out;
}

const cache = new Map<string, Usage>();
export function read(cwd: string, ref: string): Usage {
  const sha = git(cwd, ['rev-parse', '--verify', `${ref}^{commit}`]).trim();
  if (!cache.has(`${cwd}|${sha}`)) {
    const f = fixesSlots(grep(cwd, sha, '(PatchCounters\\(\\)|[A-Za-z_][A-Za-z_0-9.]*)\\[(k[A-Z][A-Za-z0-9_]*|[0-9]+)', FIXES), grep(cwd, sha, 'k[A-Z][A-Za-z0-9_]* = [0-9]+', FIXES));
    let reg: string | null = null;
    try { reg = git(cwd, ['show', `${sha}:${REGISTRY}`]); } catch { /* no registry on this ref */ }
    const r = registryRows(reg);
    cache.set(`${cwd}|${sha}`, { ...f, fields: nativeFields(grep(cwd, sha, '(volatile )?LONG [A-Za-z_0-9]+(\\[[^]]*\\])?; *// \\+0x[0-9A-Fa-f]+', NATIVE).map(x => x[1])), rows: r.fixes, versions: r.native });
  }
  return cache.get(`${cwd}|${sha}`)!;
}

export const ranges = (ns: number[]): string => {
  const s = [...new Set(ns)].sort((a, b) => a - b), out: string[] = [];
  for (let i = 0; i < s.length; i++) { let j = i; while (s[j + 1] === s[j] + 1) j++; out.push(j > i ? `${s[i]}-${s[j]}` : `${s[i]}`); i = j; }
  return out.join(', ');
};
export function summary(u: Usage): string {
  const used = [...u.slots.keys()], offs = [...u.fields.keys()];
  return `ts3fixes ${used.length} slots, highest ${used.length ? Math.max(...used) : '-'}, kCounterSlots ${u.size ?? '?'}; registry ${u.rows.size} slot rows to ${Math.max(-1, ...[...u.rows.values()].map(r => r[1]))}; `
    + `native ${offs.length} fields with an offset to +0x${(offs.length ? Math.max(...offs) : 0).toString(16).toUpperCase()}, registry v${Math.max(0, ...u.versions.values())}`;
}
export function sizeFlag(u: Usage): string {
  const top = Math.max(-1, ...u.slots.keys());
  return u.size !== null && top >= u.size ? `kCounterSlots ${u.size} is not above the highest used slot ${top} (${[...u.slots.get(top)!].join(', ')}): the counters array is too short` : '';
}
// what a and b both took since their merge-base mb, for different things
export function overlaps(a: Usage, b: Usage, mb: Usage): string[] {
  const out: string[] = [], same = (x: Set<string>, y: Set<string>) => x.size === y.size && [...x].every(v => y.has(v));
  const hit = new Map<string, number[]>();
  for (const [n, ua] of a.slots) { const ub = b.slots.get(n); if (ub && !mb.slots.has(n) && !same(ua, ub)) { const k = `${[...ua].sort().slice(0, 3).join(', ')} | ${[...ub].sort().slice(0, 3).join(', ')}`; hit.set(k, [...(hit.get(k) ?? []), n]); } }
  const byUsers = new Map<string, number[]>(); // one line per pair of files, not per constant
  for (const [k, ns] of hit) { const fk = k.replace(/\b\w+@/g, '').split(' | ').map(s => [...new Set(s.split(', '))].join(', ')).join(' | '); byUsers.set(fk, [...(byUsers.get(fk) ?? []), ...ns]); }
  for (const [k, ns] of byUsers) out.push(`ts3fixes slots ${ranges(ns)}: ${k.replace(' | ', ' here, ')} there`);
  const offs: string[] = [];
  for (const [o, fa] of a.fields) { const fb = b.fields.get(o); if (fb && fb !== fa && !mb.fields.has(o)) offs.push(`+0x${o.toString(16).toUpperCase()} ${fa} / ${fb}`); }
  if (offs.length) out.push(`ts3native counters offsets: ${offs.slice(0, 6).join(', ')}${offs.length > 6 ? `, ... (${offs.length})` : ''}`);
  for (const [la, [a0, a1]] of a.rows) if (!mb.rows.has(la) && !b.rows.has(la)) for (const [lb, [b0, b1]] of b.rows)
    if (!mb.rows.has(lb) && !a.rows.has(lb) && a0 <= b1 && b0 <= a1) out.push(`registry slot rows ${a0}-${a1} and ${b0}-${b1}: "${la.slice(0, 70)}" / "${lb.slice(0, 70)}"`);
  for (const [la, va] of a.versions) if (!mb.versions.has(la) && !b.versions.has(la)) for (const [lb, vb] of b.versions)
    if (vb === va && !mb.versions.has(lb) && !a.versions.has(lb)) out.push(`registry ts3native counters v${va} twice: "${la.slice(0, 70)}" / "${lb.slice(0, 70)}"`);
  return out;
}

// names and globs -> refs, the base first; a glob runs over local branches, remote branches and fetched refs/pull/*
export function expand(cwd: string, base: string, args: string[]): string[] {
  const all = git(cwd, ['for-each-ref', '--format=%(refname)', 'refs/heads', 'refs/remotes', 'refs/pull']).split('\n').filter(Boolean)
    .map(r => r.replace(/^refs\/(heads|remotes)\//, '').replace(/^refs\//, '')).filter(r => !/(^|\/)HEAD$/.test(r));
  const out = [base];
  for (const a of args.length ? args : ['HEAD']) for (const r of /[*?[]/.test(a) ? all.filter(x => matchesGlob(x, a)) : [a]) if (!out.includes(r)) out.push(r);
  return out;
}
export function run(cwd: string, base: string, args: string[], list = false): { lines: string[]; flags: string[] } {
  const refs = expand(cwd, base, args), lines: string[] = [], flags: string[] = [], shas = refs.map(r => git(cwd, ['rev-parse', '--verify', `${r}^{commit}`]).trim());
  refs.forEach((r, i) => {
    const u = read(cwd, r), f = sizeFlag(u);
    lines.push(`  ${r}: ${summary(u)}`); if (list) lines.push(`    slots ${ranges([...u.slots.keys()])}`);
    if (f && shas.indexOf(shas[i]) === i) flags.push(`${r}: ${f}`);
  });
  for (let i = 0; i < refs.length; i++) for (let j = i + 1; j < refs.length; j++) {
    if (shas[i] === shas[j]) continue;
    let mb: string;
    try { mb = git(cwd, ['merge-base', shas[i], shas[j]]).trim(); } catch { flags.push(`${refs[i]} x ${refs[j]}: no common history, not compared`); continue; }
    for (const o of overlaps(read(cwd, refs[i]), read(cwd, refs[j]), read(cwd, mb))) flags.push(`overlap ${refs[i]} x ${refs[j]}: ${o}`);
  }
  return { lines, flags };
}

function selfCheck(): void {
  cleanGitEnv();
  // index uses and constants as git grep -o prints them (shapes from ActDelay.cs, FridgeShare.cs, HitchCause.cs)
  const consts: [string, string][] = [['mods/ts3fixes/src/FridgeShare.cs', 'kFrsUses = 5040'], ['mods/ts3fixes/src/FridgeShare.cs', 'kFrsAtOnce = 5041'], ['mods/ts3fixes/src/Fixes.cs', 'kCounterSlots = 5320'], ['mods/ts3fixes/src/HitchCause.cs', 'kHcLinesPerMin = 30']];
  const uses: [string, string][] = [['mods/ts3fixes/src/FridgeShare.cs', 'c[kFrsUses'], ['mods/ts3fixes/src/Other.cs', 'PatchCounters()[kFrsAtOnce'], ['mods/ts3fixes/src/HitchCause.cs', 'PatchCounters()[833'], ['mods/ts3fixes/src/X.cs', 'c[833'],
    ['mods/ts3fixes/src/X.cs', 'int[kCounterSlots'], ['mods/ts3fixes/src/X.cs', 'names[kFrsUses'], ['mods/ts3fixes/src/X.cs', 'sb.c[7'], ['mods/ts3fixes/src/X.cs', 'c[kUnknown']];
  const f = fixesSlots(uses, consts);
  assert.deepEqual([...f.slots].map(([n, s]) => [n, [...s].join()]), [[5040, 'kFrsUses@FridgeShare.cs'], [5041, 'kFrsAtOnce@FridgeShare.cs'], [833, 'lit@HitchCause.cs,lit@X.cs']], 'counter arrays only; a constant is named by where it is declared');
  assert.equal(f.size, 5320);
  assert.deepEqual([...nativeFields(['LONG yrOn;                              // +0x6BC8', 'volatile LONG yrRefusals;               // +0x6BCC', 'LONG vfIdOffSimRet[8];        // +0x494', 'LONG noOffset;'])], [[0x6BC8, 'yrOn'], [0x6BCC, 'yrRefusals'], [0x494, 'vfIdOffSimRet']]);
  assert.equal(ranges([5, 3, 4, 9, 11, 10, 4]), '3-5, 9-11'); assert.equal(ranges([]), '');
  const U = (slots: [number, string][], size: number | null = 100, fields: [number, string][] = [], rows: [string, [number, number]][] = [], versions: [string, number][] = []): Usage =>
    ({ slots: new Map(slots.map(([n, w]) => [n, new Set(w.split(','))])), size, fields: new Map(fields), rows: new Map(rows), versions: new Map(versions) });
  assert.equal(sizeFlag(U([[99, 'kA@A.cs']])), ''); assert.match(sizeFlag(U([[100, 'kA@A.cs']])), /^kCounterSlots 100 is not above the highest used slot 100 \(kA@A\.cs\)/); assert.equal(sizeFlag(U([[5, 'x']], null)), '');
  const mbU = U([[1, 'kOld@Old.cs']], 100, [[0x10, 'old']], [['| 0-1 | old |', [0, 1]]], [['| v1 | old |', 1]]);
  const aU = U([[1, 'kOld@Old.cs'], [10, 'kA0@A.cs'], [11, 'kA1@A.cs'], [20, 'kS@Shared.cs']], 100, [[0x10, 'old'], [0x14, 'aField'], [0x18, 'shared']], [['| 0-1 | old |', [0, 1]], ['| 10-11 | a |', [10, 11]]], [['| v1 | old |', 1], ['| v2 | a |', 2]]);
  const bU = U([[1, 'kOld@Old.cs,lit@B.cs'], [10, 'kB0@B.cs'], [11, 'kB1@B.cs'], [12, 'kB2@B.cs'], [20, 'kS@Shared.cs']], 100, [[0x10, 'old'], [0x14, 'bField'], [0x18, 'shared']], [['| 0-1 | old |', [0, 1]], ['| 11-12 | b |', [11, 12]]], [['| v1 | old |', 1], ['| v2 | b |', 2]]);
  assert.deepEqual(overlaps(aU, bU, mbU), ['ts3fixes slots 10-11: A.cs here, B.cs there', 'ts3native counters offsets: +0x14 aField / bField', 'registry slot rows 10-11 and 11-12: "| 10-11 | a |" / "| 11-12 | b |"', 'registry ts3native counters v2 twice: "| v2 | a |" / "| v2 | b |"'],
    'new on both sides for different things; slot 1 (in the merge-base) and slot 20 / +0x18 (same commit on both) are not overlaps');
  assert.deepEqual(overlaps(aU, aU, mbU), []); assert.deepEqual(overlaps(aU, mbU, mbU), [], 'a ref against its own base');
  // a throwaway repo: main, two branches that both take slots 10-11, a third that takes 12 (mutation: no overlap) with the array too short
  const dir = mkdtempSync(join(tmpdir(), 'counter-slots-')), g = (...a: string[]) => git(dir, a);
  const put = (files: Record<string, string>) => { for (const [p, s] of Object.entries(files)) { mkdirSync(dirname(join(dir, p)), { recursive: true }); writeFileSync(join(dir, p), s); } };
  const fixes = (size: number, body = '') => `class Fixes {\n  const int kCounterSlots = ${size};\n  const int kOld = 1;\n  static void A() { int[] c = PatchCounters(); c[kOld]++; PatchCounters()[2]++; }\n${body}}\n`;
  const reg = (rows: string[], nat: string[]) => `# Registry\n\n## ts3fixes counters (x)\n\n| Slots | Owner | Meaning |\n|---|---|---|\n${rows.join('\n')}\n\n## ts3native counters (x)\n\n| Version | ts3native | Offsets | Fields |\n|---|---|---|---|\n${nat.join('\n')}\n`;
  const cpp = (extra = '') => `struct Ts3nCounters {\n    LONG version;\n    LONG old;                 // +0x10\n${extra}};\n`;
  try {
    g('init', '-q', '-b', 'main'); g('config', 'user.email', 't@example.invalid'); g('config', 'user.name', 't'); g('config', 'core.autocrlf', 'false');
    put({ [`${FIXES}/Fixes.cs`]: fixes(20), [NATIVE]: cpp(), [REGISTRY]: reg(['| 0-2 | old | x |'], ['| v1 | 0.1 | 0x00-0x10 | old |']) }); g('add', '-A'); g('commit', '-qm', 'base');
    g('checkout', '-qb', 'feat/a'); put({ [`${FIXES}/A.cs`]: 'class Fixes {\n  const int kA0 = 10, kA1 = 11;\n  static void X() { PatchCounters()[kA0]++; c[kA1 + i]++; }\n}\n', [NATIVE]: cpp('    volatile LONG aField;     // +0x14\n'), [REGISTRY]: reg(['| 0-2 | old | x |', '| 10-11 | a | x |'], ['| v1 | 0.1 | 0x00-0x10 | old |', '| v2 | next | 0x14-0x14 | aField |']) }); g('add', '-A'); g('commit', '-qm', 'a');
    g('checkout', '-qb', 'feat/a-stacked'); put({ [`${FIXES}/A2.cs`]: 'class Fixes {\n  const int kA2 = 13;\n  static void Y() { PatchCounters()[kA2]++; }\n}\n' }); g('add', '-A'); g('commit', '-qm', 'a2');
    g('checkout', '-q', 'main'); g('checkout', '-qb', 'feat/b'); put({ [`${FIXES}/B.cs`]: 'class Fixes {\n  const int kB0 = 10;\n  static void X() { c[kB0]++; c[11]++; }\n}\n', [NATIVE]: cpp('    LONG bField[2];           // +0x14\n'), [REGISTRY]: reg(['| 0-2 | old | x |', '| 10-11 | b | x |'], ['| v1 | 0.1 | 0x00-0x10 | old |', '| v2 | next | 0x14-0x1B | bField |']) }); g('add', '-A'); g('commit', '-qm', 'b');
    g('checkout', '-q', 'main'); g('checkout', '-qb', 'other/c'); put({ [`${FIXES}/C.cs`]: 'class Fixes {\n  const int kC0 = 20;\n  static void X() { c[kC0]++; }\n}\n' }); g('add', '-A'); g('commit', '-qm', 'c');
    g('checkout', '-q', 'main');
    assert.deepEqual(expand(dir, 'main', ['feat/*']), ['main', 'feat/a', 'feat/a-stacked', 'feat/b']); assert.deepEqual(expand(dir, 'main', []), ['main', 'HEAD']); assert.deepEqual(expand(dir, 'main', ['other/c', 'main']), ['main', 'other/c']);
    assert.deepEqual([...read(dir, 'feat/a').slots.keys()].sort((x, y) => x - y), [1, 2, 10, 11]); assert.equal(read(dir, 'feat/a').size, 20); assert.equal(read(dir, 'feat/b').fields.get(0x14), 'bField');
    const r = run(dir, 'main', ['feat/*', 'other/c']);
    assert.equal(r.lines.length, 5); assert.match(r.lines[0], /^  main: ts3fixes 2 slots, highest 2, kCounterSlots 20; registry 1 slot rows to 2; native 1 fields with an offset to \+0x10, registry v1$/);
    const ov = r.flags.filter(x => x.startsWith('overlap'));
    assert.deepEqual(ov.map(x => x.split(': ')[0]), ['overlap feat/a x feat/b', 'overlap feat/a x feat/b', 'overlap feat/a x feat/b', 'overlap feat/a x feat/b', 'overlap feat/a-stacked x feat/b', 'overlap feat/a-stacked x feat/b', 'overlap feat/a-stacked x feat/b', 'overlap feat/a-stacked x feat/b'],
      'a and b overlap (slots, offset, row, version); a-stacked holds a\'s commit: no overlap with a; c took other slots: none');
    assert.match(ov[0], /ts3fixes slots 10-11: A\.cs here, B\.cs there$/); assert.match(ov[1], /offsets: \+0x14 aField \/ bField$/); assert.match(ov[2], /registry slot rows 10-11 and 10-11/); assert.match(ov[3], /counters v2 twice/);
    assert.deepEqual(r.flags.filter(x => !x.startsWith('overlap')), ['other/c: kCounterSlots 20 is not above the highest used slot 20 (kC0@C.cs): the counters array is too short']);
    assert.deepEqual(run(dir, 'main', ['feat/a', 'feat/a-stacked']).flags, [], 'mutation: without b nothing overlaps');
    assert.match(run(dir, 'main', ['feat/a'], true).lines[3], /^    slots 1-2, 10-11$/);
  } finally { rmSync(dir, { recursive: true, force: true }); }
  console.log('counter-slots self-check ok');
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) {
  const argv = process.argv.slice(2);
  if (argv.includes('--self-check')) selfCheck();
  else {
    const bi = argv.indexOf('--base'), base = bi >= 0 ? argv[bi + 1] : 'origin/main', refs = argv.filter((a, i) => !a.startsWith('--') && (bi < 0 || i !== bi + 1));
    const cwd = git(process.cwd(), ['rev-parse', '--show-toplevel']).trim(), r = run(cwd, base, refs, argv.includes('--list'));
    console.log(`counter-slots: ${r.lines.filter(l => !l.startsWith('    ')).length} refs (base ${base})`);
    for (const l of r.lines) console.log(l);
    for (const f of r.flags) console.log(`FLAG ${f}`);
    console.log(r.flags.length ? `${r.flags.length} flag(s)` : 'no overlap, every kCounterSlots is above its highest used slot');
    process.exitCode = r.flags.length ? 1 : 0;
  }
}
