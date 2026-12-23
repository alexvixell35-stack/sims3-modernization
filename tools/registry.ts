// Atomic reservations for the shared numbers in docs/registry.md: ts3native counters versions + offsets and
// ts3fixes counter slots, plus docs/51 inference-ledger section numbers. Parallel worktrees see each other through docs/data/registry-reservations.json in the
// MAIN checkout (found via `git rev-parse --git-common-dir`), guarded by an O_EXCL lock file next to its registry.md.
//   node tools/registry.ts reserve native <n-int32> --by <who> --what <text>
//   node tools/registry.ts reserve fixes <n-slots> --by <who> --what <text> [--at <from>]   --at: that exact block (past the full
//        registry blocks), refused when a reservation, a registry.md row or any worktree's ts3fixes source holds a slot of it
//   node tools/registry.ts reserve ledger --for <topic> [--by <who>]      next free docs/51 `## N.` section (max of the
//        headings in this worktree's and the main checkout's docs/51 and of every ledger reservation, + 1); docs/51 not touched
//        --n <N>: that exact section (one already written, e.g. renumbered at a merge); refused if a reservation holds it
//   node tools/registry.ts reserve doc --for <topic> [--by <who>]      next free docs/NNN number (docs/ files + reservations)
//   Add --contributor to any reserve: numbers come from the contributor ranges (CONTRIB below, docs/registry.md "Contributor
//        ranges"); without it, the contributor ranges are skipped. reserve doc --contributor --author <login>: that author's
//        own doc blocks (AUTHOR_DOC: alexvixell35-stack -> 900-999, then 2000-2999).
//   node tools/registry.ts list | check [--worktrees] | release <id> [--by <who>] | fix-next <file> | --self-check
//        check: slots used in the ts3fixes source but in no doc row/reservation, overlapping reservations and doc rows; exit 1 on a problem
// Options: --root <dir> uses <dir> as both worktree and main checkout (tests).
import { execFileSync, spawn } from 'node:child_process';
import { closeSync, existsSync, mkdirSync, mkdtempSync, openSync, readdirSync, readFileSync, rmSync, statSync, unlinkSync, writeFileSync, writeSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';

type Kind = 'fixes' | 'native' | 'ledger' | 'doc';
// A reservation's stored worktree must not name the machine's user (AGENTS.md: no personal paths in commits).
// Temp/scratchpad paths embed the user name in a folder name too (C--Users-<name>-...): stored as '<scratchpad>'.
export const shownPath = (p: string): string => /\\AppData\\Local\\Temp\\|^\/tmp\//i.test(p) ? '<scratchpad>' :
  p.replace(/^\/home\/[^/]+(?=\/|$)/, '/home/<user>').replace(/^([A-Za-z]:\\Users\\)[^\\]+/, '$1<user>');
interface Res { id: string; kind: Kind; from: number; to: number; version?: number; by: string; what: string; at: string; worktree: string }
interface Used { fixesMax: number; nativeVer: number; nativeEnd: number; cFixesMax: number; cNativeVer: number }

// Contributor ranges (docs/registry.md "Contributor ranges"); maintainer numbers never enter them.
// Each kind is a list of blocks, handed out in order. fixes: 2000-2199 (full since the PR #368 import, 2026-11-12), 2200-2799
// (2400-2799 added 2026-11-14, PR #405), 2800-3999 (added 2026-11-17 for ~150 more fixes), 4000-4089 (added 2026-11-19, PR autonomy quality: 2800-3999 full; ts3fixes kCounterSlots = 4200; 4090-4199 hold fork-local test counters);
// docs 600-899 and ledger §1000-1499 added 2026-11-17 too.
type Ranges = readonly (readonly [number, number])[];
export const CONTRIB = {
  doc: [[500, 599], [600, 899]], ledger: [[900, 999], [1000, 1499]], fixes: [[2000, 2199], [2200, 2799], [2800, 3999], [4000, 4089]], nativeV: 900,
} as const satisfies { doc: Ranges; ledger: Ranges; fixes: Ranges; nativeV: number };
// Per-author doc blocks (Rodney 2026-12-03): Dalexlol's PRs (alexvixell35-stack) take docs 900-999; every other author stays below 900.
// Dalexlol: 900-999, then 2000-2999 (added 2026-12-12: 900-999 was nearly full and maintainer docs run 1000-1999). One more block = one more pair here.
export const AUTHOR_DOC: Record<string, Ranges> = { 'alexvixell35-stack': [[900, 999], [2000, 2999]] };
export const docRanges = (author?: string): Ranges => (author && AUTHOR_DOC[author.toLowerCase()]) || CONTRIB.doc;
const ALL_DOC: Ranges = [...CONTRIB.doc, ...Object.values(AUTHOR_DOC).flat()];
export const inRanges = (n: number, rs: Ranges) => rs.some(([a, b]) => n >= a && n <= b);
export const rangesText = (rs: Ranges) => rs.map(([a, b]) => `${a}-${b}`).join(', ');
// First number of a run of n past max that fits inside one block (a run never straddles a block end such as 2199/2200
// or 2799/2800: it starts at the next block); -1 when no block has room.
export function contribFrom(rs: Ranges, max: number, n = 1): number {
  for (const [a, b] of rs) { const from = Math.max(a, max + 1); if (from + n - 1 <= b) return from; }
  return -1;
}
export const contribFixFrom = (max: number, n: number) => contribFrom(CONTRIB.fixes, max, n);
// Maintainer ts3fixes blocks (Rodney 2026-12-05): 0-1999 full, then 6000-6999 (kCounterSlots must reach 7000 in a build that uses them).
// Everything else above 1999 (contributor blocks and the fork-local 4090-5320 area) counts as contributor side and is never handed to maintainers.
export const MAINT_FIXES: Ranges = [[0, 1999], [6000, 6999]];
export const isMaintFix = (a: number) => inRanges(a, MAINT_FIXES);
export const isContribFix = (a: number) => !isMaintFix(a);
export const isContribVer = (v: number) => v >= CONTRIB.nativeV;

export const FIX_HEAD = '## ts3fixes counters';
export const NAT_HEAD = '## ts3native counters (';
export const UD_HEAD = '## ts3native UserDiag ops';
// UserDiag ops (ts3fixes DiagSend -> userdiag.cpp UdTextMsg): every `case N:` in UdTextMsg needs a row in the UD_HEAD table,
// and no op may have two rows. Returns the problems found.
export const udRow = (l: string) => { const m = l.match(/^\| (\d+)(?:-(\d+))? \|/); return m ? [+m[1], +(m[2] ?? m[1])] : null; };
export function udCheck(doc: string, cpp: string | null): string[] {
  const L = doc.split(/\r?\n/), [s, e] = section(L, UD_HEAD), out: string[] = [], seen = new Map<number, number>();
  if (s < 0) return cpp == null ? [] : ['docs/registry.md has no UserDiag ops table'];
  for (let i = s; i < e; i++) { const r = udRow(L[i]); if (r) for (let op = r[0]; op <= r[1]; op++) seen.set(op, (seen.get(op) ?? 0) + 1); }
  for (const [op, n] of seen) if (n > 1) out.push(`UserDiag op ${op} has ${n} rows`);
  if (cpp != null) {
    const b = cpp.indexOf('static u8 UdTextMsg('), body = b < 0 ? '' : cpp.slice(b, cpp.indexOf('\n}', b));
    for (const m of body.matchAll(/case (\d+):/g)) if (!seen.has(+m[1])) out.push(`UserDiag op ${m[1]} (userdiag.cpp) has no row in docs/registry.md`);
  }
  return out;
}
const LEDGER = join('docs', '51-inference-ledger.md');
export const ledgerMax = (text: string, contrib = false) => Math.max(contrib ? CONTRIB.ledger[0][0] - 1 : 0, ...[...text.matchAll(/^## (\d+)\./gm)].map(m => +m[1]).filter(n => inRanges(n, CONTRIB.ledger) === contrib));
// contrib: highest in rs (one author's blocks); maintainer: highest outside every contributor block
export const docMax = (names: string[], contrib = false, rs: Ranges = CONTRIB.doc) => Math.max(contrib ? rs[0][0] - 1 : 0, ...names.map(f => +(f.match(/^(\d+)-.*\.md$/)?.[1] ?? -1)).filter(n => n >= 0 && (contrib ? inRanges(n, rs) : !inRanges(n, ALL_DOC))));
const hex = (n: number) => '0x' + n.toString(16).toUpperCase().padStart(4, '0');

// Lines of a `## ` section that starts with head: [start, end) indices.
export function section(L: string[], head: string): [number, number] {
  const s = L.findIndex(l => l.startsWith(head));
  if (s < 0) return [-1, -1];
  let e = L.findIndex((l, i) => i > s && l.startsWith('## '));
  return [s, e < 0 ? L.length : e];
}
export const fixRow = (l: string) => { const m = l.match(/^\| (\d+)(?:-(\d+))? \|/); return m ? [+m[1], +(m[2] ?? m[1])] : null; };
export const natRow = (l: string) => {
  const m = l.match(/^\| v(\d+) \|[^|]*\|([^|]*)\|/);
  if (!m) return null;
  const o = m[2].match(/0x([0-9A-Fa-f]+)-0x([0-9A-Fa-f]+)/);
  return { v: +m[1], from: o ? parseInt(o[1], 16) : -1, to: o ? parseInt(o[2], 16) : -1 };
};
const isNext = (l: string) => /^\| \*\*/.test(l);

export function scanDoc(text: string): Used & { collisions: string[] } {
  const L = text.split(/\r?\n/), col: string[] = [];
  let fixesMax = -1, nativeVer = 0, nativeEnd = -1, cFixesMax = CONTRIB.fixes[0][0] - 1, cNativeVer = CONTRIB.nativeV - 1;
  const [fs, fe] = section(L, FIX_HEAD), slots: number[][] = [];
  for (let i = fs; i >= 0 && i < fe; i++) { const r = fixRow(L[i]); if (r) { slots.push(r); if (isContribFix(r[0])) cFixesMax = Math.max(cFixesMax, r[1]); else fixesMax = Math.max(fixesMax, r[1]); } }
  const [ns, ne] = section(L, NAT_HEAD), vers = new Map<number, number>(), offs: number[][] = [];
  for (let i = ns; i >= 0 && i < ne; i++) {
    const r = natRow(L[i]); if (!r) continue;
    vers.set(r.v, (vers.get(r.v) ?? 0) + 1); if (isContribVer(r.v)) cNativeVer = Math.max(cNativeVer, r.v); else nativeVer = Math.max(nativeVer, r.v);
    if (r.from >= 0) { offs.push([r.from, r.to, r.v]); nativeEnd = Math.max(nativeEnd, r.to); }
  }
  slots.sort((a, b) => a[0] - b[0]);
  for (let i = 1; i < slots.length; i++) if (slots[i][0] <= slots[i - 1][1]) col.push(`ts3fixes slots ${slots[i - 1].join('-')} and ${slots[i].join('-')} overlap`);
  for (const [v, n] of vers) if (n > 1) col.push(`ts3native v${v} taken ${n} times`);
  offs.sort((a, b) => a[0] - b[0]);
  for (let i = 1; i < offs.length; i++) if (offs[i][0] <= offs[i - 1][1]) col.push(`ts3native offsets of v${offs[i - 1][2]} and v${offs[i][2]} overlap at ${hex(offs[i][0])}`);
  return { fixesMax, nativeVer, nativeEnd, cFixesMax, cNativeVer, collisions: col };
}

// Rebuilds both "next free" rows from the highest row in each table.
export function fixNext(text: string): string {
  const eol = text.includes('\r\n') ? '\r\n' : '\n';
  let L = text.split(/\r?\n/);
  const u = scanDoc(text);
  const put = (head: string, isRow: (l: string) => unknown, row: string) => {
    const [s, e] = section(L, head); if (s < 0) return;
    const keep = L.slice(s, e).filter(l => !isNext(l));
    let last = -1; keep.forEach((l, i) => { if (isRow(l)) last = i; });
    if (last >= 0) keep.splice(last + 1, 0, row);
    L = [...L.slice(0, s), ...keep, ...L.slice(e)];
  };
  put(FIX_HEAD, fixRow, `| **${u.fixesMax + 1}+** | next free | reserve here  |`);
  put(NAT_HEAD, natRow, `| **v${u.nativeVer + 1}** | next | after v${u.nativeVer} (+${hex(u.nativeEnd + 1)}) | reserve here |`);
  return L.join(eol);
}


// Slots the C# source really uses: `const int kX = 1981` / `kY = kX + 3` constants resolved across the files, then the ones
// indexed as counters (`c[kX]`, `c[kX + 2]`, `Count(kX)`, `c[1234]`). Heuristic: an unrelated array indexed by a k-constant
// shows up as a false positive in `check`; it never lowers what the allocator treats as taken.
export function srcSlots(texts: string[]): Set<number> {
  const defs = new Map<string, string>(), val = new Map<string, number>();
  for (const t of texts) for (const m of t.matchAll(/\b(k[A-Z]\w*)\s*=\s*(\d+|k[A-Z]\w*(?:\s*[+-]\s*\d+)?)\s*(?=[,;])/g)) if (!defs.has(m[1])) defs.set(m[1], m[2].replace(/\s+/g, ''));
  const get = (n: string, d = 0): number | undefined => {
    if (val.has(n)) return val.get(n);
    const e = defs.get(n); if (e == null || d > 8) return undefined;
    const m = e.match(/^(?:(\d+)|(k\w+?)(?:([+-])(\d+))?)$/); if (!m) return undefined;
    const v = m[1] != null ? +m[1] : (get(m[2], d + 1) ?? NaN) + (m[3] === '-' ? -1 : 1) * +(m[4] ?? 0);
    if (Number.isFinite(v)) { val.set(n, v); return v; }
    return undefined;
  };
  const out = new Set<number>();
  for (const t of texts) {
    for (const m of t.matchAll(/(?:(?<!\bnew\s+[\w.<>]+)\[|\bCount\()\s*(k[A-Z]\w*)(?:\s*([+-])\s*(\d+))?\s*[\])]/g)) {
      const b = get(m[1]); if (b != null) out.add(b + (m[2] === '-' ? -1 : 1) * +(m[3] ?? 0));
    }
    for (const m of t.matchAll(/\bc\[(\d{2,5})\]/g)) out.add(+m[1]);
    for (const m of t.matchAll(/\bc\[[^\]?]+\?\s*(\d{2,5})\s*:\s*(\d{2,5})\]/g)) { out.add(+m[1]); out.add(+m[2]); }  // c[hh ? 8191 : 8190]
  }
  return out;
}
const csFiles = (root: string): string[] => { const d = join(root, 'mods', 'ts3fixes', 'src'); return existsSync(d) ? readdirSync(d).filter(f => f.endsWith('.cs')).map(f => join(d, f)) : []; };
const srcOf = (roots: string[]) => srcSlots(roots.flatMap(csFiles).map(f => readFileSync(f, 'utf8')));
const inRuns = (rs: number[][], n: number) => rs.some(([a, b]) => n >= a && n <= b);
const runsText = (ns: number[]) => { const s = [...ns].sort((a, b) => a - b), o: string[] = []; for (let i = 0; i < s.length;) { let j = i; while (s[j + 1] === s[j] + 1) j++; o.push(j > i ? `${s[i]}-${s[j]}` : `${s[i]}`); i = j + 1; } return o.join(', '); };
// Problems: slots used in source but in no doc row and no reservation; doc rows or reservations that overlap each other.
export function checkSlots(doc: string, res: Res[], used: Set<number>): string[] {
  const L = doc.split(/\r?\n/), [s, e] = section(L, FIX_HEAD), rows: { r: number[]; line: string }[] = [], out: string[] = [];
  for (let i = s; s >= 0 && i < e; i++) { const r = fixRow(L[i]); if (r) rows.push({ r, line: L[i] });
    const cell = L[i].match(/^\| ([\d, -]+) \|/)?.[1]; // `| 4170-4180, 4196-4198 |` covers every listed range
    if (cell?.includes(',')) for (const m of cell.matchAll(/(\d+)(?:-(\d+))?/g)) rows.push({ r: [+m[1], +(m[2] ?? m[1])], line: L[i] }); }
  const fr = res.filter(x => x.kind === 'fixes');
  const covered = [...rows.map(x => x.r), ...fr.map(x => [x.from, x.to])];
  const unres = [...used].filter(n => !inRuns(covered, n));
  if (unres.length) out.push(`slots used in source but in no doc row and no reservation: ${runsText(unres)}`);
  for (let i = 0; i < fr.length; i++) for (let j = i + 1; j < fr.length; j++) if (fr[i].from <= fr[j].to && fr[j].from <= fr[i].to) out.push(`reservations ${fr[i].id} (${fr[i].by}, ${fr[i].from}-${fr[i].to}) and ${fr[j].id} (${fr[j].by}, ${fr[j].from}-${fr[j].to}) overlap`);
  for (const c of scanDoc(doc).collisions) out.push(c);
  return out;
}
// Slots the source indexes at or past ts3fixes' kCounterSlots (Fixes.cs): PatchCounters() is that long, so such an index throws
// IndexOutOfRange inside the hook that counts it (post/ourhitch-1207: jobyieldgate's 8190-8192 with kCounterSlots 7000 threw out of
// every gated plan). No kCounterSlots in the texts: nothing to check.
export function overCap(texts: string[], used: Set<number>): number[] {
  const m = texts.map(t => t.match(/\bkCounterSlots\s*=\s*(\d+)\s*;/)).find(x => x);
  return m ? [...used].filter(n => n >= +m[1]).sort((a, b) => a - b) : [];
}
// A doc row that holds reservation `id` (not another owner's row that merely names the id).
export const isResRow = (l: string, id: string) => /^\|[^|]*\|\s*reserved \(/.test(l) && l.includes('`' + id + '`');

const sleep = (ms: number) => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms);
function withLock<T>(lock: string, fn: () => T): T {
  const t0 = Date.now();
  for (;;) {
    try { const fd = openSync(lock, 'wx'); writeSync(fd, `${process.pid} ${new Date().toISOString()}\n`); closeSync(fd); break; }
    catch (e: any) {
      // EPERM/EACCES/EBUSY: on Windows the lock another reserve just deleted is still delete-pending (or held by a scanner)
      if (!['EEXIST', 'EPERM', 'EACCES', 'EBUSY'].includes(e.code)) throw e;
      try { if (Date.now() - statSync(lock).mtimeMs > 120_000) { unlinkSync(lock); continue; } } catch { continue; } // stale lock from a killed run
      if (Date.now() - t0 > 20_000) throw new Error(`registry lock busy for 20 s: ${lock} (delete it if no reserve is running)`);
      sleep(25 + Math.random() * 50);
    }
  }
  try { return fn(); } finally { try { unlinkSync(lock); } catch { /* already gone */ } }
}

function roots(args: string[]) {
  const i = args.indexOf('--root');
  if (i >= 0) { const r = resolve(args[i + 1]); return { wt: r, main: r }; }
  const git = (...a: string[]) => execFileSync('git', a, { windowsHide: true, encoding: 'utf8' }).trim();
  const wt = resolve(git('rev-parse', '--show-toplevel'));
  const common = resolve(wt, git('rev-parse', '--git-common-dir'));
  return { wt, main: common.endsWith('.git') ? dirname(common) : wt };
}
const jsonPath = (main: string) => join(main, 'docs', 'data', 'registry-reservations.json');
const loadRes = (main: string): Res[] => existsSync(jsonPath(main)) ? JSON.parse(readFileSync(jsonPath(main), 'utf8')).reservations : [];
function saveRes(main: string, r: Res[]) {
  mkdirSync(dirname(jsonPath(main)), { recursive: true });
  writeFileSync(jsonPath(main), JSON.stringify({ note: 'written by tools/registry.ts; see docs/registry.md', reservations: r }, null, 2) + '\n');
}
const opt = (args: string[], k: string) => { const i = args.indexOf(k); return i >= 0 ? args[i + 1] : undefined; };

function reserveLedger(args: string[], c: boolean) {
  const what = opt(args, '--for'), { wt, main } = roots(args), by = opt(args, '--by') ?? basename(wt);
  if (!what) throw new Error('usage: reserve ledger --for <topic> [--by <who>]');
  return withLock(join(main, 'docs', 'registry.md.lock'), () => {
    const res = loadRes(main), docs = [...new Set([join(wt, LEDGER), join(main, LEDGER)])].filter(existsSync);
    const max = Math.max(c ? CONTRIB.ledger[0][0] - 1 : 0, ...docs.map(d => ledgerMax(readFileSync(d, 'utf8'), c)), ...res.filter(r => r.kind === 'ledger' && inRanges(r.to, CONTRIB.ledger) === c).map(r => r.to));
    const fixed = opt(args, '--n'), n = fixed ? Number(fixed) : c ? contribFrom(CONTRIB.ledger, max) : max + 1;
    if (fixed && !(Number.isInteger(n) && n > 0)) throw new Error(`--n ${fixed}: not a section number`);
    const held = fixed ? res.find(r => r.kind === 'ledger' && r.from <= n && n <= r.to) : undefined;
    if (held) throw new Error(`docs/51 §${n} already reserved: ${held.id} by ${held.by}`);
    if (n < 0) throw new Error(`contributor ledger ranges ${rangesText(CONTRIB.ledger)} are full`);
    const r: Res = { id: `ledger-${n}`, kind: 'ledger', from: n, to: n, by, what, at: new Date().toISOString(), worktree: shownPath(wt) };
    saveRes(main, [...res, r]);
    console.log(`reserved docs/51 §${n} id=${r.id}: write it as "## ${n}. ..." (unused: node tools/registry.ts release ${r.id})`);
    return r;
  });
}

function reserveDoc(args: string[], c: boolean) {
  const what = opt(args, '--for'), { wt, main } = roots(args), by = opt(args, '--by') ?? basename(wt);
  if (!what) throw new Error('usage: reserve doc --for <topic> [--by <who>] [--author <login>]');
  const rs = docRanges(opt(args, '--author'));
  return withLock(join(main, 'docs', 'registry.md.lock'), () => {
    const res = loadRes(main), dirs = [...new Set([join(wt, 'docs'), join(main, 'docs')])].filter(existsSync);
    const max = Math.max(c ? rs[0][0] - 1 : 0, ...dirs.map(d => docMax(readdirSync(d), c, rs)), ...res.filter(r => r.kind === 'doc').map(r => r.to ?? r.from).filter(n => Number.isFinite(n) && (c ? inRanges(n, rs) : !inRanges(n, ALL_DOC))));
    const n = c ? contribFrom(rs, max) : max + 1;
    if (n < 0) throw new Error(`contributor doc ranges ${rangesText(rs)} are full`);
    const r: Res = { id: `doc-${n}`, kind: 'doc', from: n, to: n, by, what, at: new Date().toISOString(), worktree: shownPath(wt) };
    saveRes(main, [...res, r]);
    console.log(`reserved docs/${n}-*.md id=${r.id} (unused: node tools/registry.ts release ${r.id})`);
    return r;
  });
}

function reserve(args: string[], c: boolean) {
  if (args[1] === 'ledger') return reserveLedger(args, c);
  if (args[1] === 'doc') return reserveDoc(args, c);
  const kind = args[1] as Kind, n = Number(args[2]), by = opt(args, '--by'), what = opt(args, '--what');
  if (!['fixes', 'native'].includes(kind) || !(n >= 1 && Number.isInteger(n)) || !by || !what) throw new Error('usage: reserve fixes|native <n> --by <who> --what <text>');
  const { wt, main } = roots(args);
  const docs = [...new Set([join(wt, 'docs', 'registry.md'), join(main, 'docs', 'registry.md')])].filter(existsSync);
  if (!docs.length) throw new Error('docs/registry.md not found');
  return withLock(join(main, 'docs', 'registry.md.lock'), () => {
    const res = loadRes(main);
    const u = docs.map(d => scanDoc(readFileSync(d, 'utf8')));
    let fixesMax = Math.max(...u.map(x => c ? x.cFixesMax : x.fixesMax)), nativeVer = Math.max(...u.map(x => c ? x.cNativeVer : x.nativeVer)), nativeEnd = Math.max(...u.map(x => x.nativeEnd));
    for (const r of res) if (r.kind === 'fixes') { if (isContribFix(r.from) === c) fixesMax = Math.max(fixesMax, r.to); } else if (r.kind === 'native') { if (isContribVer(r.version!) === c) nativeVer = Math.max(nativeVer, r.version!); nativeEnd = Math.max(nativeEnd, r.to); }
    const atText = opt(args, '--at');
    if (atText != null) {
      // --at <from>: a block past the full registry blocks (the 9200+ area every branch took by hand before). Refused when
      // any slot is reserved, in a docs/registry.md row, or used by ts3fixes source in any worktree of this checkout.
      const from = Number(atText);
      if (kind !== 'fixes' || !(Number.isInteger(from) && from >= 0)) throw new Error('--at <from>: reserve fixes only, a slot number');
      const roots3 = [wt, main];
      try { for (const m of execFileSync('git', ['-C', main, 'worktree', 'list', '--porcelain'], { encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'ignore'] }).matchAll(/^worktree (.+)$/gm)) roots3.push(m[1]); } catch { /* no git */ }
      const hit = (a: number, b: number) => a <= from + n - 1 && from <= b;
      const busy: string[] = res.filter(x => x.kind === 'fixes' && hit(x.from, x.to)).map(x => `${x.id} (${x.by})`);
      for (const d of docs) { const L = readFileSync(d, 'utf8').split(/\r?\n/), [s, e] = section(L, FIX_HEAD); for (let i = s; s >= 0 && i < e; i++) { const r2 = fixRow(L[i]); if (r2 && hit(r2[0], r2[1])) busy.push(`registry.md row ${r2[0]}-${r2[1]}`); } }
      for (const n2 of srcOf([...new Set(roots3)].filter(existsSync))) if (hit(n2, n2)) busy.push(`slot ${n2} in source`);
      // mutant: ["taken block handed out", "if (busy.length) throw", "if (false) throw"]
      if (busy.length) throw new Error(`--at ${from}: ${from}-${from + n - 1} is taken: ${[...new Set(busy)].join(', ')}`);
      fixesMax = from - 1;
    } else if (kind === 'fixes') {
      for (const n2 of srcOf([wt, main])) if (c ? isContribFix(n2) && n2 < 4200 : isMaintFix(n2)) fixesMax = Math.max(fixesMax, n2);
      if (!c) {
        const from = contribFrom(MAINT_FIXES, fixesMax, n);
        if (from < 0) throw new Error(`maintainer ts3fixes blocks ${rangesText(MAINT_FIXES)} are full (highest taken ${fixesMax}, ${n} asked): everything else belongs to contributors (docs/registry.md "Contributor ranges"); ask Rodney for a new maintainer block`);
        fixesMax = from - 1;
      }
    }
    if (c && kind === 'fixes') {
      const from = contribFixFrom(fixesMax, n);
      if (from < 0) throw new Error(`contributor slot ranges ${rangesText(CONTRIB.fixes)}: no block has ${n} free slots in a row past ${fixesMax}`);
      fixesMax = from - 1;
    }
    const at = new Date().toISOString();
    let r: Res, row: string;
    if (kind === 'fixes') {
      r = { id: `fixes-${fixesMax + 1}`, kind, from: fixesMax + 1, to: fixesMax + n, by, what, at, worktree: shownPath(wt) };
      row = `| ${r.from === r.to ? r.from : `${r.from}-${r.to}`} | reserved (${by}, \`${r.id}\`) | ${what} |`;
    } else {
      const from = (nativeEnd + 4) & ~3;
      r = { id: `native-v${nativeVer + 1}`, kind, version: nativeVer + 1, from, to: from + 4 * n - 1, by, what, at, worktree: shownPath(wt) };
      row = `| v${r.version} | reserved (${by}, \`${r.id}\`) | ${hex(r.from)}-${hex(r.to)} | ${what} |`;
    }
    saveRes(main, [...res, r]);
    const doc = join(wt, 'docs', 'registry.md');
    if (existsSync(doc)) {
      const L = readFileSync(doc, 'utf8').split(/\r?\n/);
      const [s, e] = section(L, kind === 'fixes' ? FIX_HEAD : NAT_HEAD);
      let at2 = -1; for (let i = s; i < e; i++) if (isNext(L[i]) || (kind === 'fixes' ? fixRow(L[i]) : natRow(L[i]))) at2 = i;
      if (s >= 0) { L.splice(at2 + 1, 0, row); writeFileSync(doc, fixNext(L.join('\n'))); }
    }
    const range = kind === 'fixes' ? `slots ${r.from}-${r.to} (int[${r.to + 1}])` : `v${r.version} ${hex(r.from)}-${hex(r.to)} (${n} int32)`;
    console.log(`reserved ${kind} ${range} id=${r.id}`);
    return r;
  });
}

function release(args: string[]) {
  const id = args[1], { wt, main } = roots(args), by = opt(args, '--by');
  withLock(join(main, 'docs', 'registry.md.lock'), () => {
    const res = loadRes(main), hits = res.filter(x => x.id === id), r = hits[0];
    if (!r) throw new Error(`no reservation ${id}`);
    if (hits.length > 1) throw new Error(`reservation id ${id} is held ${hits.length} times (${hits.map(h => h.by).join(', ')}): fix the duplicate by hand`);
    if (by && r.by !== by) throw new Error(`reservation ${id} belongs to ${r.by}, not ${by}: not released`);
    saveRes(main, res.filter(x => x !== r));
    const doc = join(wt, 'docs', 'registry.md');
    if (existsSync(doc)) writeFileSync(doc, fixNext(readFileSync(doc, 'utf8').split(/\r?\n/).filter(l => !isResRow(l, id)).join('\n')));
    console.log(`released ${id}`);
  });
}

function check(args: string[]) {
  const { wt, main } = roots(args), roots2 = [wt, main];
  if (args.includes('--worktrees')) try { for (const m of execFileSync('git', ['worktree', 'list', '--porcelain'], { encoding: 'utf8', windowsHide: true }).matchAll(/^worktree (.+)$/gm)) roots2.push(m[1]); } catch { /* no git */ }
  const used = srcOf([...new Set(roots2)]), probs = checkSlots(readFileSync(join(wt, 'docs', 'registry.md'), 'utf8'), loadRes(main), used);
  const over = overCap(csFiles(wt).map(f => readFileSync(f, 'utf8')), srcOf([wt]));
  if (over.length) probs.push(`slots used at or past kCounterSlots (Fixes.cs; the index throws): ${runsText(over)}`);
  for (const p of probs) console.log('PROBLEM: ' + p);
  console.log(`${used.size} source slots scanned in ${new Set(roots2).size} checkout(s), ${probs.length} problem(s)`);
  if (probs.length) process.exitCode = 1;
}

function list(args: string[]) {
  const { wt, main } = roots(args), u = scanDoc(readFileSync(join(wt, 'docs', 'registry.md'), 'utf8'));
  console.log(`doc: ts3fixes highest slot ${u.fixesMax}, ts3native v${u.nativeVer} ends ${hex(u.nativeEnd)}`);
  for (const r of loadRes(main)) console.log(`${r.id}\t${r.kind === 'fixes' ? `${r.from}-${r.to}` : r.kind === 'ledger' ? `docs/51 §${r.from}` : r.kind === 'doc' ? `docs/${r.from}` : `v${r.version} ${hex(r.from)}-${hex(r.to)}`}\t${r.by}\t${r.at}\t${r.what}`);
  for (const c of u.collisions) console.log(`COLLISION: ${c}`);
}

async function selfCheck() {
  const d = mkdtempSync(join(tmpdir(), 'registry-check-'));
  const ok = (c: unknown, m: string) => { if (!c) { console.error('FAIL', m); process.exitCode = 1; } else console.log('ok  ', m); };
  ok(shownPath('C:\\Users\\<user>\\AppData\\Local\\Temp\\claude\\C--Users-bob-x\\s') === '<scratchpad>', 'shownPath: temp path stored as <scratchpad>');
  ok(shownPath('C:\\Users\\<user>\\IdeaProjects\\x') === 'C:\\Users\\<user>\\IdeaProjects\\x', 'shownPath: home path keeps the rest, user masked');
  try {
    mkdirSync(join(d, 'docs'));
    writeFileSync(join(d, 'docs', 'registry.md'), [
      '# Registry', '', `${FIX_HEAD} (\`int[255]\`)`, '', '| Slots | Owner | Meaning |', '|---|---|---|',
      '| 0-3 | a | b |', '| 19-20 | free | never used |', '| 248-254 | x | y |', '| **255+** | next free | reserve here  |', '',
      `${NAT_HEAD}\`Ts3nCounters\`)`, '', '| Version | ts3native | Offsets | Fields |', '|---|---|---|---|',
      '| v1 | 0.2.0 | 0x00-0x1C | a |', '| v110 | 0.36.39 | 0x4628-0x4647 | b |', '| **v111** | next | after v110 (+0x4648) | reserve here |', '',
      '## ts3native `ts3native_mtprobe` export', '', '| a | b |', ''].join('\n'));
    // today's collisions: another worktree already took v111 at +0x4648 and slots 255-259, not merged into this doc
    saveRes(d, [
      { id: 'native-v111', kind: 'native', version: 111, from: 0x4648, to: 0x465F, by: 'other', what: 'other branch', at: '', worktree: 'w2' },
      { id: 'fixes-255', kind: 'fixes', from: 255, to: 259, by: 'other', what: 'other branch', at: '', worktree: 'w2' },
      { id: 'ledger-316', kind: 'ledger', from: 316, to: 316, by: 'other', what: 'other branch', at: '', worktree: 'w2' }]);
    const ledgerText = '# 51. Ledger\n\n## 314. a\n\n## 315. b, see ledger §9\n\ntext ## 400. not a heading\n';
    writeFileSync(join(d, LEDGER), ledgerText);
    const self = import.meta.filename;
    const run = (a: string[]) => new Promise<number>(res => spawn(process.execPath, [self, ...a, '--root', d], { windowsHide: true, stdio: ['ignore', 'ignore', 'inherit'] }).on('exit', c => res(c ?? 1)));
    const codes = await Promise.all([...Array(6)].flatMap((_, i) => [
      run(['reserve', 'native', '6', '--by', `n${i}`, '--what', `native ${i}`]), run(['reserve', 'fixes', '5', '--by', `f${i}`, '--what', `fixes ${i}`]),
      run(['reserve', 'ledger', '--for', `topic ${i}`])]));
    ok(codes.every(c => c === 0), '18 concurrent reserves all exit 0');
    const lg = loadRes(d).filter(r => r.kind === 'ledger').map(r => r.from).sort((a, b) => a - b);
    ok(lg.join() === '316,317,318,319,320,321,322', `ledger sections 317-322 handed out once each after the reserved 316 (${lg.join()})`);
    ok(readFileSync(join(d, LEDGER), 'utf8') === ledgerText, 'docs/51 itself untouched');
    const fx1 = await run(['reserve', 'ledger', '--n', '314', '--for', 'fixed']), fx2 = await run(['reserve', 'ledger', '--n', '316', '--for', 'held']);
    ok(fx1 === 0 && fx2 !== 0 && loadRes(d).some(r => r.id === 'ledger-314' && r.what === 'fixed') && !loadRes(d).some(r => r.what === 'held'), '--n: exact §314 reserved, held §316 refused');
    const res = loadRes(d), fx = res.filter(r => r.kind === 'fixes').sort((a, b) => a.from - b.from), nt = res.filter(r => r.kind === 'native').sort((a, b) => a.from - b.from);
    ok(fx.length === 7 && nt.length === 7, '7 + 7 reservations in the machine file');
    ok(fx.every((r, i) => !i || r.from > fx[i - 1].to) && fx[1].from === 260, `fixes ranges disjoint, first new one 260 (${fx.map(r => r.from + '-' + r.to).join(' ')})`);
    ok(nt.every((r, i) => !i || (r.from > nt[i - 1].to && r.version! > nt[i - 1].version!)) && nt[1].version === 112 && nt[1].from === 0x4660, `native versions unique, offsets disjoint, first new one v112 at 0x4660`);
    const doc = readFileSync(join(d, 'docs', 'registry.md'), 'utf8'), sc = scanDoc(doc);
    ok(sc.collisions.length === 0, 'doc has no collisions');
    ok(doc.includes('| **290+** | next free |') && doc.includes('| **v118** | next | after v117 (+0x46F0) |'), 'next rows recomputed (290+, v118 at 0x46F0)');
    ok(doc.split('\n').filter(isNext).length === 2 && doc.includes('## ts3native `ts3native_mtprobe` export'), 'one next row per table, later sections kept');
    await new Promise<void>(r => spawn(process.execPath, [self, 'release', 'fixes-285', '--root', d], { windowsHide: true, stdio: 'ignore' }).on('exit', () => r()));
    ok(!loadRes(d).some(r => r.id === 'fixes-285') && readFileSync(join(d, 'docs', 'registry.md'), 'utf8').includes('| **285+** | next free |'), 'release of the top fixes range frees it');
    const at1 = await run(['reserve', 'fixes', '3', '--at', '99900', '--by', 'at', '--what', 'exact']), at2 = await run(['reserve', 'fixes', '2', '--at', '99902', '--by', 'at', '--what', 'overlap']);
    ok(at1 === 0 && at2 !== 0 && loadRes(d).some(r => r.id === 'fixes-99900' && r.to === 99902) && !loadRes(d).some(r => r.what === 'overlap'), '--at: free block 99900-99902 reserved, a block that overlaps it refused');
    await run(['release', 'fixes-99900']);
    const dup = fixNext(doc.replace('| v113 |', '| v112 |'));
    ok(scanDoc(dup).collisions.some(c => c.includes('v112 taken 2')), 'fix-next reports a version taken twice');
    // contributor ranges: own numbers, maintainer numbers unaffected (and the other way round)
    writeFileSync(join(d, 'docs', '12-a.md'), 'x'); writeFileSync(join(d, 'docs', '501-b.md'), 'x');
    const r1 = (a: string[]) => run(a);
    await r1(['reserve', '--contributor', 'fixes', '5', '--by', 'c', '--what', 'c1']); await r1(['reserve', 'fixes', '2', '--contributor', '--by', 'c', '--what', 'c2']);
    await r1(['reserve', 'native', '2', '--contributor', '--by', 'c', '--what', 'cn']); await r1(['reserve', 'native', '--range', 'contributor', '2', '--by', 'c', '--what', 'cn2']);
    await r1(['reserve', 'ledger', '--contributor', '--for', 'c']); await r1(['reserve', 'doc', '--contributor', '--for', 'c']); await r1(['reserve', 'doc', '--for', 'm']);
    const cr = loadRes(d), cf = cr.filter(r => r.kind === 'fixes' && r.from >= 2000), cn = cr.filter(r => r.kind === 'native' && r.version! >= 900);
    ok(cf.map(r => r.from + '-' + r.to).join() === '2000-2004,2005-2006', `contributor fixes 2000-2004, 2005-2006 (${cf.map(r => r.from + '-' + r.to)})`);
    ok(cn.map(r => r.version).join() === '900,901' && cn[0].from >= 0x46F0, 'contributor native v900, v901, offsets past the maintainer ones');
    ok(cr.some(r => r.id === 'ledger-900') && cr.some(r => r.id === 'doc-502') && cr.some(r => r.id === 'doc-52'), 'contributor ledger 900, doc 502 (501 exists); maintainer doc 52 (after docs/51)');
    await r1(['reserve', 'fixes', '1', '--by', 'm', '--what', 'm']); await r1(['reserve', 'native', '1', '--by', 'm', '--what', 'm']); await r1(['reserve', 'ledger', '--for', 'm']);
    const mr = loadRes(d);
    ok(mr.some(r => r.kind === 'fixes' && r.from === 285) && mr.some(r => r.kind === 'native' && r.version === 118) && mr.some(r => r.id === 'ledger-323'), 'maintainer reserves skip the contributor ranges (fixes 285, native v118, ledger 323)');
    ok(scanDoc(readFileSync(join(d, 'docs', 'registry.md'), 'utf8')).collisions.length === 0, 'doc has no collisions with contributor rows');
    ok(!existsSync(join(d, 'docs', 'registry.md.lock')), 'lock file removed');
    // contributor blocks: a run that would cross a block end starts at the next block; past the last block = full
    ok(contribFixFrom(2006, 5) === 2007 && contribFixFrom(2195, 5) === 2200 && contribFixFrom(2195, 4) === 2196 && contribFixFrom(2303, 3) === 2304, 'contributor fixes: blocks stay inside 2000-2199 or start at 2200');
    ok(contribFixFrom(2796, 3) === 2797 && contribFixFrom(2796, 4) === 2800 && contribFixFrom(2799, 1) === 2800, 'contributor fixes: 2799/2800 never straddled (2797-2799 fits, 4 slots start at 2800)');
    ok(contribFixFrom(3997, 2) === 3998 && contribFixFrom(3997, 3) === 4000 && contribFixFrom(3999, 1) === 4000, 'contributor fixes: 3999/4000 never straddled (3998-3999 fits, 3 slots start at 4000)');
    ok(contribFixFrom(4087, 2) === 4088 && contribFixFrom(4087, 3) === -1 && contribFixFrom(4089, 1) === -1, 'contributor fixes: 4089 is the end, a run past it is full (-1)');
    ok(contribFrom(CONTRIB.doc, 585) === 586 && contribFrom(CONTRIB.doc, 598) === 599 && contribFrom(CONTRIB.doc, 599) === 600 && contribFrom(CONTRIB.doc, 899) === -1, 'contributor docs: 586, then 599, then 600; full after 899');
    ok(contribFrom(CONTRIB.ledger, 947) === 948 && contribFrom(CONTRIB.ledger, 999) === 1000 && contribFrom(CONTRIB.ledger, 1499) === -1, 'contributor ledger: §999 -> §1000; full after §1499');
    ok(contribFrom(docRanges('alexvixell35-stack'), 890) === 900 && contribFrom(docRanges('Alexvixell35-stack'), 999) === 2000 && contribFrom(docRanges('alexvixell35-stack'), 2999) === -1 && docRanges('someone') === CONTRIB.doc && docRanges() === CONTRIB.doc, 'author docs: alexvixell35-stack 900-999 then 2000-2999 (full after 2999), others the shared blocks');
    ok(docMax(['950-a.md', '600-b.md', '400-c.md']) === 400 && docMax(['950-a.md', '600-b.md'], true) === 600 && docMax(['950-a.md', '600-b.md'], true, docRanges('alexvixell35-stack')) === 950, 'docMax: maintainer skips 900-999 too; contributor max per author block');
    ok(inRanges(650, CONTRIB.doc) && !inRanges(499, CONTRIB.doc) && !inRanges(900, CONTRIB.doc) && inRanges(1200, CONTRIB.ledger) && !inRanges(899, CONTRIB.ledger), 'inRanges: block bounds');
    // through the CLI: doc 599 exists -> next contributor doc 600; ledger §999 exists -> §1000; a run that fits no block fails
    writeFileSync(join(d, 'docs', '599-z.md'), 'x'); writeFileSync(join(d, LEDGER), ledgerText + '\n## 999. z\n');
    await r1(['reserve', 'doc', '--contributor', '--for', 'c2']); await r1(['reserve', 'ledger', '--contributor', '--for', 'c2']);
    const big = await r1(['reserve', 'fixes', '1201', '--contributor', '--by', 'c', '--what', 'too big']);
    const br = loadRes(d);
    ok(br.some(r => r.id === 'doc-600') && br.some(r => r.id === 'ledger-1000'), 'CLI: contributor doc 600 after 599, ledger §1000 after §999');
    await r1(['reserve', 'doc', '--contributor', '--author', 'alexvixell35-stack', '--for', 'c3']); await r1(['reserve', 'doc', '--for', 'm3']);
    const ar = loadRes(d);
    ok(ar.some(r => r.id === 'doc-900' && r.what === 'c3') && ar.some(r => r.kind === 'doc' && r.what === 'm3' && r.from < 500), 'CLI: --author alexvixell35-stack gets doc 900; a maintainer doc after it stays below 500');
    ok(big !== 0 && !br.some(r => r.what === 'too big'), 'CLI: a fixes run larger than any free block is refused, nothing reserved');
    // bug 1 (2026-12-05): slots used in source but unreserved were handed out again; maintainers never get 2000+ (contributor range)
    ok([...srcSlots(['const int kOd = 1981;\nconst int kA = kOd, kB = kOd + 3;\nc[kA]++; c[kB]++; Count(kOd + 18);'])].sort((a, b) => a - b).join() === '1981,1984,1999', 'srcSlots: constants resolved through kX + n, c[..] and Count(..)');
    ok(srcSlots(['const int kN = 8192;\nvar a = new int[kN]; var b = new Foo<int>[kN]; c[kN]++;']).size === 1 && srcSlots(['const int kN = 8192;\nvar a = new int[kN];']).size === 0, 'srcSlots: `new T[kN]` allocation sizes are not counter slots');
    ok(checkSlots('## ts3fixes counters\n\n| Slots | Owner | Meaning |\n|---|---|---|\n| 10-12, 20-21 | a | b |\n', [], new Set([11, 20, 21])).length === 0, 'check: a comma-list row covers every listed range');
    const mk = (src: string, docRows: string[], resv: Res[]) => {
      const r = mkdtempSync(join(tmpdir(), 'registry-src-'));
      mkdirSync(join(r, 'docs')); mkdirSync(join(r, 'mods', 'ts3fixes', 'src'), { recursive: true });
      writeFileSync(join(r, 'docs', 'registry.md'), ['# R', '', `${FIX_HEAD} (\`int[2100]\`)`, '', '| Slots | Owner | Meaning |', '|---|---|---|', ...docRows, ''].join('\n'));
      writeFileSync(join(r, 'mods', 'ts3fixes', 'src', 'X.cs'), src); saveRes(r, resv); return r;
    };
    const runIn = (r: string, a: string[]) => new Promise<number>(res => spawn(process.execPath, [self, ...a, '--root', r], { windowsHide: true, stdio: 'ignore' }).on('exit', c => res(c ?? 1)));
    const R = (id: string, from: number, to: number, by: string): Res => ({ id, kind: 'fixes', from, to, by, what: 'w', at: '', worktree: 'w' });
    let t1 = mk('const int kOd = 1981;\nc[kOd]++; c[kOd + 18]++;', ['| 0-1980 | a | b |', '| **1981+** | next free | reserve here  |'], []);
    const ex1 = await runIn(t1, ['reserve', 'fixes', '1', '--by', 'u', '--what', 'x']);
    ok(ex1 === 0 && loadRes(t1).map(r => r.from + '-' + r.to).join() === '6000-6000', 'reserve: slots 1981-1999 used in source + 0-1999 full -> maintainer lands at 6000, not 2000+');
    await runIn(t1, ['reserve', 'fixes', '3', '--by', 'u', '--what', 'y']);
    ok(loadRes(t1).map(r => r.from + '-' + r.to).join() === '6000-6000,6001-6003', 'reserve: maintainer run continues past the highest taken in 6000-6999');
    ok(!isMaintFix(2000) && !isMaintFix(4090) && !isMaintFix(5320) && !isMaintFix(7000) && isMaintFix(1999) && isMaintFix(6000) && isMaintFix(6999) && contribFrom(MAINT_FIXES, 1998, 3) === 6000 && contribFrom(MAINT_FIXES, 6998, 2) === -1, 'maintainer blocks: 0-1999 and 6000-6999 only, a run never straddles or leaves them');
    ok(!CONTRIB.fixes.some(([a, b]) => MAINT_FIXES.some(([c, d]) => a <= d && c <= b)), 'maintainer blocks never overlap a contributor block');
    const rc = await runIn(t1, ['reserve', 'fixes', '2', '--contributor', '--by', 'c', '--what', 'z']);
    ok(rc === 0 && loadRes(t1).some(r => r.by === 'c' && r.from === 2000) && !loadRes(t1).some(r => r.by === 'c' && r.from >= 6000), 'reserve --contributor stays in the contributor blocks while 6000+ rows exist');
    ok(checkSlots(readFileSync(join(t1, 'docs', 'registry.md'), 'utf8'), loadRes(t1), new Set([6000, 6002])).length === 0, 'check: slots 6000-6003 used in source and reserved pass');
    ok(checkSlots('', [], new Set([6500])).some(p => p.includes('6500')), 'check: a slot used in 6000-6999 with no row is reported');
    ok(overCap(['const int kCounterSlots = 7000;'], srcSlots(['c[household ? 8191 : 8190]++; c[8192]++; c[6999]++;'])).join() === '8190,8191,8192', 'check: slots at or past kCounterSlots are reported (ternary index too)');
    ok(overCap(['const int kCounterSlots = 8200;'], new Set([8190, 8199])).length === 0 && overCap(['no constant'], new Set([9000])).length === 0, 'check: slots under kCounterSlots, or no kCounterSlots, pass');
    rmSync(t1, { recursive: true, force: true });
    t1 = mk('const int kOd = 1981;\nc[kOd]++; c[kOd + 5]++;', ['| 0-1980 | a | b |', '| **1981+** | next free | reserve here  |'], []);
    await runIn(t1, ['reserve', 'fixes', '2', '--by', 'u', '--what', 'x']);
    ok(loadRes(t1).map(r => r.from + '-' + r.to).join() === '1987-1988', 'reserve: skips slots 1981-1986 used in source (first free 1987)');
    ok(checkSlots(readFileSync(join(t1, 'docs', 'registry.md'), 'utf8'), [], new Set([1981, 1982, 1990])).some(p => p.includes('1981-1982, 1990')), 'check: slots used in source but unreserved are reported');
    ok(checkSlots('', [R('a', 5, 9, 'x'), R('b', 9, 12, 'y')], new Set()).some(p => p.includes('overlap')), 'check: overlapping reservations are reported');
    rmSync(t1, { recursive: true, force: true });
    // bug 2: release removed another owner's doc row that merely names the same id (MenuMaven.cs row naming `fixes-2000`)
    const t2 = mk('', ['| 2000-2001 | `MenuMaven.cs` (`fixes-2000`, contributor range 2000-2199), `menumaven` | built |', '| 2000-2005 | reserved (a, `fixes-2000`) | mine |'], [R('fixes-2000', 2000, 2005, 'a')]);
    const bad = await runIn(t2, ['release', 'fixes-2000', '--by', 'someone-else']);
    ok(bad !== 0 && loadRes(t2).length === 1, 'release: --by of another owner refused, reservation kept');
    await runIn(t2, ['release', 'fixes-2000', '--by', 'a']);
    const d2 = readFileSync(join(t2, 'docs', 'registry.md'), 'utf8');
    ok(d2.includes('MenuMaven.cs') && !d2.includes('reserved (a,') && loadRes(t2).length === 0, 'release: only the releasing owner\'s reserved row goes, the other owner\'s row stays');
    saveRes(t2, [R('fixes-2000', 2000, 2001, 'dalex'), R('fixes-2000', 2000, 2005, 'a')]);
    ok(await runIn(t2, ['release', 'fixes-2000']) !== 0 && loadRes(t2).length === 2, 'release: a duplicated id is refused');
    rmSync(t2, { recursive: true, force: true });
    const udDoc = [UD_HEAD, '', '| Op | Owner | Meaning |', '|---|---|---|', '| 0-2 | a | b |', '| 36 | c | d |', '| **37+** | next free | x |', ''].join('\n');
    ok(udCheck(udDoc, 'static u8 UdTextMsg(DWORD lo) {\n case 0: case 36: return 1;\n}').length === 0, 'UserDiag ops: every case has a row');
    ok(udCheck(udDoc, 'static u8 UdTextMsg(DWORD lo) {\n case 37: return 1;\n}')[0]?.includes('op 37'), 'UserDiag ops: a case without a row is reported');
    ok(udCheck(udDoc + '| 36 | e | f |\n', null)[0]?.includes('op 36 has 2 rows'), 'UserDiag ops: a doubled op is reported');
    // this checkout: userdiag.cpp against docs/registry.md
    const here = resolve(import.meta.dirname, '..'), cpp = join(here, 'native', 'ts3native', 'userdiag.cpp');
    const udReal = udCheck(readFileSync(join(here, 'docs', 'registry.md'), 'utf8'), existsSync(cpp) ? readFileSync(cpp, 'utf8') : null);
    ok(udReal.length === 0, `UserDiag ops in this checkout${udReal.length ? ': ' + udReal.join('; ') : ''}`);
  } finally { rmSync(d, { recursive: true, force: true }); }
}

const contributor = process.argv.includes('--contributor') || opt(process.argv, '--range') === 'contributor';
const args = process.argv.slice(2).filter((a, i, v) => a !== '--contributor' && a !== '--range' && v[i - 1] !== '--range');
if (process.argv[1]?.endsWith('registry.ts')) try {  // importable (tools/pr-preflight.ts)
  if (args[0] === '--self-check') await selfCheck();
  else if (args[0] === 'reserve') reserve(args, contributor);
  else if (args[0] === 'release') release(args);
  else if (args[0] === 'list') list(args);
  else if (args[0] === 'check') check(args);
  else if (args[0] === 'fix-next') {
    const t = readFileSync(args[1], 'utf8'), out = fixNext(t);
    if (out !== t) writeFileSync(args[1], out);
    for (const c of scanDoc(out).collisions) console.log(`COLLISION: ${c}`);
  } else { console.error('usage: node tools/registry.ts [--contributor] reserve fixes|native <n> --by <who> --what <text> | reserve doc|ledger --for <topic> [--by <who>] | list | check [--worktrees] | release <id> [--by <who>] | fix-next <file> | --self-check'); process.exit(2); }
} catch (e: any) { console.error(e.message); process.exit(1); }
