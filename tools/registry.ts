// Atomic reservations for the shared numbers in docs/registry.md: ts3native counters versions + offsets and
// ts3fixes counter slots, plus docs/51 inference-ledger section numbers. Parallel worktrees see each other through docs/data/registry-reservations.json in the
// MAIN checkout (found via `git rev-parse --git-common-dir`), guarded by an O_EXCL lock file next to its registry.md.
//   node tools/registry.ts reserve native <n-int32> --by <who> --what <text>
//   node tools/registry.ts reserve fixes <n-slots> --by <who> --what <text> [--at <from> [--own-branch <b>]]   --at: that exact block (past the full
//        registry blocks), refused when a reservation, a registry.md row or ts3fixes source (every branch/remote tip and every
//        worktree's uncommitted files; --own-branch <b> leaves the asking branch out) holds a slot of it or a variable index can reach it. Without --at: the next such free block, same scan (~180 s)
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
import { execFile, execFileSync, spawn, spawnSync } from 'node:child_process';
import { closeSync, existsSync, mkdirSync, mkdtempSync, openSync, readdirSync, readFileSync, rmSync, statSync, unlinkSync, writeFileSync, writeSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { promisify } from 'node:util';

type Kind = 'fixes' | 'native' | 'ledger' | 'doc';
// A reservation's stored worktree must not name the machine's user (AGENTS.md: no personal paths in commits).
// Temp/scratchpad paths embed the user name in a folder name too (C--Users-<name>-...): stored as '<scratchpad>'.
export const shownPath = (p: string): string => /\\AppData\\Local\\Temp\\|^\/tmp\//i.test(p) ? '<scratchpad>' :
  p.replace(/^\/home\/[^/]+(?=\/|$)/, '/home/<user>').replace(/^([A-Za-z]:\\Users\\)[^\\]+/, '$1<user>');
interface Res { id: string; kind: Kind; from: number; to: number; version?: number; by: string; what: string; at: string; worktree: string }
interface Used { fixesMax: number; nativeVer: number; nativeEnd: number; cFixesMax: number; cNativeVer: number }
// Mutants of the free-slot decision (busyCheck), the four places scanSlots reads (branch and remote tips, stashes, index,
// worktrees) and the refusals (PR #3 8088862692); run: run-mutants.ts tools/registry.ts --check "node tools/registry.ts --self-check".
// mutant: ["tips: branch refs not listed", "'refs/heads', 'refs/remotes', 'refs/stash'", "'refs/remotes', 'refs/stash'"]
// mutant: ["tips: remote refs not listed", "'refs/heads', 'refs/remotes', 'refs/stash'", "'refs/heads', 'refs/stash'"]
// mutant: ["stash: not listed", "'refs/heads', 'refs/remotes', 'refs/stash'", "'refs/heads', 'refs/remotes'"]
// mutant: ["tips: a broken ref only warned about", "if (refs.status !== 0 || /^(warning|error|fatal):/m.test(refs.stderr)) throw", "if (refs.status !== 0) throw"]
// mutant: ["own branch: its own tip counted", "if (ownBranch && ref === `refs/heads/${ownBranch}`) continue;", "if (false) continue;"]
// mutant: ["own branch: its remote copy counted", "if (r.status === 0) continue;", "if (false) continue;"]
// mutant: ["own branch: a diverged remote copy skipped", "if (r.status === 0) continue;", "continue;"]
// mutant: ["own branch: merge-base error taken as diverged", "if (r.status !== 1) throw new Error(`git merge-base", "if (false) throw new Error(`git merge-base"]
// mutant: ["stash: only the newest", "git('log', '-g', '--format=%H %P', 'refs/stash')", "git('log', '-1', '--format=%H %P', 'refs/stash')"]
// mutant: ["stash: index and untracked parents left out", "for (const x of [c, ...ps]) hold(x, 'a stash')", "for (const x of [c]) hold(x, 'a stash')"]
// mutant: ["worktree: HEAD commit not held", "hold(w.head, shownPath(w.dir));", "void 0;"]
// mutant: ["worktree: own branch's worktree counted", ".filter(w => !(ownBranch && w.branch === ownBranch))", ".filter(w => true)"]
// mutant: ["worktree: a gone folder fails", "if (w.prunable && !there) {", "if (false) {"]
// mutant: ["worktree: prunable folder present passed over", "if (w.prunable || !there) throw", "if (false) throw"]
// mutant: ["tips: an unresolvable commit passed over", "if (type !== 'tree') throw new Error(`commit", "if (false) throw new Error(`commit"]
// mutant: ["tips: registry rows of other tips not read", "docOf = new Map([[REG, await find(REG)], [RES, await find(RES)]])", "docOf = new Map([[RES, await find(RES)], [REG, new Map<string, string>()]])"]
// mutant: ["tips: reservations of other tips not read", "docOf = new Map([[REG, await find(REG)], [RES, await find(RES)]])", "docOf = new Map([[REG, await find(REG)], [RES, new Map<string, string>()]])"]
// mutant: ["docs: an unreadable registry file passed", "} catch (e: any) { throw new Error(`${path} of ${who}: ${e.message}`); }", "} catch (e: any) { return []; }"]
// mutant: ["index: a staged source version not read", "if (staged.length) take(", "if (false) take("]
// mutant: ["index: a staged registry file not read", "...index.filter(e => isDoc(e.path) && docOf.get(e.path)!.get(w.head) !== e.sha)]", "]"]
// mutant: ["index: assume-unchanged and skip-worktree not read", "for (const e of index) if (/[a-z]|S/.test(e.tag)) changed.set(e.path, e.tag);", ""]
// mutant: ["worktree: ignored files not listed", "'-uall', '--ignored=matching', ", "'-uall', "]
// mutant: ["worktree: untracked files not listed", "'-uall', '--ignored=matching', ", "'-uno', '--ignored=matching', "]
// mutant: ["worktree: uncommitted registry files not read", "addBlocks(p, text, `${me} (uncommitted)`);", "void text;"]
// mutant: ["worktree: dirty source not read", "if (disk.size) take(", "if (false) take("]
// mutant: ["free: rows and reservations not checked", "const busy: string[] = named.filter(x => hit(x.from, x.to))", "const busy: string[] = named.filter(x => false)"]
// mutant: ["free: numbers the parser cannot tie not checked", "for (const [n2, who] of scanned.named) if (hit(n2, n2) && !scanned.has(n2))", "for (const [n2, who] of scanned.named) if (false)"]
// mutant: ["free: variable reach not checked", "for (const x of reach) if (hit(x.base, x.end))", "for (const x of reach) if (false)"]
// mutant: ["free: source slots not checked", "for (const [n2, who] of scanned) if (hit(n2, n2))", "for (const [n2, who] of scanned) if (false)"]
// mutant: ["free: the last slot of the block not checked", "const hit = (a: number, b: number) => a <= from + n - 1 && from <= b;", "const hit = (a: number, b: number) => a < from + n - 1 && from <= b;"]
// mutant: ["free: the first slot of the block not checked", "const hit = (a: number, b: number) => a <= from + n - 1 && from <= b;", "const hit = (a: number, b: number) => a <= from + n - 1 && from < b;"]
// mutant: ["reach: a base without a block reaches everything", "base + OPEN_REACH - 1", "base + 1e9"]
// mutant: ["reach: a base in a block reaches 100 slots", "own.length ? Math.max(...own) :", "false ? Math.max(...own) :"]
// mutant: ["refuse: --at with a bad number accepted", "if (!(Number.isInteger(from) && from >= 0)) throw", "if (false) throw"]
// mutant: ["refuse: --at without a value accepted", "if (args.includes('--at') && !opt(args, '--at')) throw", "if (false) throw"]
// mutant: ["refuse: --own-branch of another branch accepted", "if (!own || own !== cur) throw", "if (false) throw"]
// mutant: ["plain reserve: a busy candidate handed out", "if (!busyAt(from).length) { fixesMax = from - 1; break; }", "{ fixesMax = from - 1; break; }"]
// mutant: ["plain reserve: fills gaps below the highest source slot", "for (const n2 of scanned!.keys()) if (c ? isContribFix(n2) && n2 < 4200 : isMaintFix(n2)) fixesMax = Math.max(fixesMax, n2);", "void 0;"]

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
// Maintainer ts3fixes blocks (Rodney 2026-12-05): 0-1999 full, then 6000-6999 (kCounterSlots must reach 7000 in a build that uses them);
// 9200-9999 added 2026-12-11 (main's decision on feature/world-liveness-g-1211, 6000-6999 full; the Dalexlol import uses up to 9145; kCounterSlots 10000).
// Everything else above 1999 (contributor blocks and the fork-local 4090-5320 area) counts as contributor side and is never handed to maintainers.
export const MAINT_FIXES: Ranges = [[0, 1999], [6000, 6999], [9200, 9999]];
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


// Slots the C# source really uses: every index into the counter array (c[..], k[..], a name set from PatchCounters(),
// Count(..)) is evaluated from the integer constants. A k-constant indexing any other array counts as used too (a false
// positive there never lowers what the allocator treats as taken). Text matching, not a C# compiler: see docs/1015 §14.
interface Use { e: string; line: number; counter: boolean }
interface Parsed { d: [string, string, string][]; u: Use[]; n: number[] } // d: name, expression, class; n: integer literals
const blank = (s: string) => s.replace(/[^\n]/g, ' ');
// Top-level split on one of the separator characters (brackets kept whole).
const splits = new Map<string, string[]>();
function split(s: string, seps: string): string[] {
  const hit = splits.get(seps + s); if (hit) return hit;
  const out: string[] = []; let depth = 0, at = 0;
  for (let i = 0; i < s.length; i++) {
    if ('([{'.includes(s[i])) depth++; else if (')]}'.includes(s[i])) depth--;
    else if (!depth && seps.includes(s[i])) { out.push(s.slice(at, i)); at = i + 1; }
  }
  out.push(s.slice(at)); splits.set(seps + s, out);
  return out;
}
function parseSrc(t: string): Parsed {
  const token = /\/\/[^\n]*|\/\*[\s\S]*?\*\/|@"(?:[^"]|"")*"|"(?:\\.|[^"\\\n])*"|'(?:\\.|[^'\\\n])+'/g;
  const code = t.replace(token, m => m[0] === '/' ? blank(m) : m), bare = t.replace(token, blank);
  const classes: [number, string][] = [], stack: string[] = []; let pending = '';
  for (const m of bare.matchAll(/\b(?:class|struct)\s+(\w+)|[{}]/g)) {
    if (m[1]) { pending = m[1]; continue; }
    if (m[0] === '{') { stack.push(pending || stack.at(-1) || ''); pending = ''; } else stack.pop();
    classes.push([m.index, stack.at(-1) ?? '']);
  }
  const cls = (at: number) => classes.findLast(c => c[0] < at)?.[1] ?? '';
  const p: Parsed = { d: [], u: [], n: [...new Set([...bare.matchAll(/(?<![\w.])(0x[\da-f_]+|\d[\d_]*)[ul]*(?![\w.])/gi)].map(m => Number(m[1].replaceAll('_', ''))))] };
  for (const m of bare.matchAll(/\bconst\s+(?:int|uint|long|short|ushort|byte)\s+([^;]*);/g))
    for (const part of split(m[1], ',')) { const d = part.match(/^\s*(\w+)\s*=([\s\S]*)$/); if (d) p.d.push([d[1], d[2].trim(), cls(m.index)]); }
  for (const m of bare.matchAll(/\b(k[A-Z]\w*)\s*=\s*(\d+|k[A-Z]\w*(?:\s*[+-]\s*\d+)?)\s*(?=[,;])/g)) if (!p.d.some(d => d[0] === m[1])) p.d.push([m[1], m[2], cls(m.index)]);
  const counters = new Set(['c', 'k', 'PatchCounters()', ...[...code.matchAll(/\b(\w+)\s*=\s*PatchCounters\(\)/g)].map(m => m[1])]);
  let line = 1, seen = 0;
  // A one-line helper indexing by its argument, with or without a base (void F(int i) { c[kX + i]++; }): its calls name the slots.
  const helpers = new Map([...code.matchAll(/\bvoid\s+(\w+)\s*\(\s*int\s+(\w+)\s*\)\s*(?:\{|=>)\s*(?:PatchCounters\(\)|c|k)\[\s*(?:(k\w+)\s*\+\s*)?\2\s*\]/g)].map(m => [m[1], m[3]]));
  for (const m of code.matchAll(new RegExp(`\\[|(?<![\\w.])(?:${['Count', ...helpers.keys()].join('|')})\\(`, 'g'))) {
    const open = m.index + m[0].length - 1, count = m[0] !== '[';
    const before = count ? null : code.slice(Math.max(0, m.index - 80), m.index).match(/(\bnew\s+)?(PatchCounters\(\)|[\w.<>]+)?\s*$/)!;
    if (before?.[1]) continue; // new T[n]: a size
    let end = open + 1;
    for (let depth = 0; end < code.length; end++) {
      if ('(['.includes(code[end])) depth++;
      else if (')]'.includes(code[end])) { if (!depth) break; depth--; }
    }
    let e = code.slice(open + 1, end).trim();
    const counter = count || counters.has(before![2] ?? '');
    if (!e || /^(?:int|string)\s/.test(e) || (!counter && !/^(?:\w+\.)*k[A-Z]/.test(e))) continue;
    for (; seen < open; seen++) if (code[seen] === '\n') line++;
    const base = count ? helpers.get(m[0].slice(0, -1)) : undefined;
    if (base) e = `${base} + (${e})`;
    p.u.push({ e, line, counter });
  }
  return p;
}
// A bare name means the file's own constant; otherwise (and for Class.kX of an unknown class) every definition counts.
// open: the known base of an index with a variable part, so how far it reaches is unknown. warns: file + index -> line.
// named: every integer literal and constant value, whatever it is for; a slot named in a shape the parser does not know is still refused.
interface Slots { used: Set<number>; named: Set<number>; open: Set<number>; warns: Map<string, number> }
function resolveSlots(files: [string, Parsed][]): Slots {
  type Def = [number, string, string]; // file, expression, class
  interface Val { v: number[]; var: boolean }
  const all = new Map<string, Def[]>(), local = files.map(() => new Map<string, Def[]>()), memo = new Map<string, Val>();
  files.forEach(([, f], i) => { for (const [k, e, c] of f.d) { const d: Def = [i, e, c]; (all.get(k) ?? all.set(k, []).get(k)!).push(d); (local[i].get(k) ?? local[i].set(k, []).get(k)!).push(d); } });
  const uniq = (v: number[]) => [...new Set(v)];
  const name = (i: number, q: string, n: string, depth: number): Val => {
    const key = i + ' ' + q + '.' + n, hit = memo.get(key);
    if (hit) return hit;
    let defs = q ? all.get(n)?.filter(d => d[2] === q) : local[i].get(n);
    if (!defs?.length) defs = all.get(n) ?? [];
    if (!defs.length || depth > 8) return { v: [], var: true };
    const got = defs.map(d => value(d[0], d[1], depth + 1));
    const out = { v: uniq(got.flatMap(g => g.v)), var: got.some(g => g.var) };
    memo.set(key, out);
    return out;
  };
  // v: the constant part's possible values. A sum with a variable term keeps the sum of its constant terms.
  const value = (i: number, e: string, depth = 0): Val => {
    e = e.trim();
    const test = split(e.replace(/\?\?|\?(?=[.[])/g, '  '), '?')[0].length; // top-level ternary, not ?. or ??
    if (test < e.length) {
      const rest = e.slice(test + 1), first = split(rest, ':')[0];
      const a = value(i, first, depth), b = value(i, rest.slice(first.length + 1), depth);
      return { v: uniq([...a.v, ...b.v]), var: a.var || b.var };
    }
    const terms = split(e, '+-');
    if (terms.length > 1) {
      let sum = [0], vary = false, at = -1, known = false;
      for (const term of terms) {
        const sign = at >= 0 && e[at] === '-' ? -1 : 1, x = value(i, term, depth);
        at += term.length + 1;
        if (x.var) vary = true;
        if (x.v.length) { known = true; sum = uniq(sum.flatMap(s => x.v.map(v => s + sign * v))); }
      }
      return { v: known ? sum : [], var: vary };
    }
    if (e.startsWith('(') && e.endsWith(')')) return value(i, e.slice(1, -1), depth);
    if (/^(?:\d+|0x[0-9a-fA-F]+)$/.test(e)) return { v: [Number(e)], var: false };
    const n = e.match(/^(?:(?:\w+\.)*?(\w+)\.)?([A-Za-z_]\w*)$/);
    return n ? name(i, n[1] ?? '', n[2], depth) : { v: [], var: true };
  };
  const out: Slots = { used: new Set(), named: new Set(files.flatMap(([, f]) => f.n)), open: new Set(), warns: new Map() };
  files.forEach(([file, f], i) => {
    for (const [, e] of f.d) if (!/^\d+$/.test(e)) for (const n of value(i, e).v) out.named.add(n);
    for (const u of f.u) {
      const x = value(i, u.e), v = /^\d+$/.test(u.e) ? x.v.filter(n => n >= 10) : x.v;
      for (const n of v) if (!x.var || n >= 10) out.used.add(n); // a constant part under 10 is an offset, not a base
      if (!u.counter) continue;
      if (x.var) for (const n of v) if (n >= 10) out.open.add(n);
      if (x.var || !x.v.length) out.warns.set(file + ': c[' + u.e.replace(/\s+/g, ' ') + ']', u.line);
    }
  });
  return out;
}
export const srcSlots = (texts: string[]): Set<number> => resolveSlots(texts.map((t, i) => [`${i}.cs`, parseSrc(t)])).used;
const csFiles = (root: string): string[] => { const d = join(root, 'mods', 'ts3fixes', 'src'); return existsSync(d) ? readdirSync(d).filter(f => f.endsWith('.cs')).map(f => join(d, f)) : []; };
// One checkout at a time: a k-constant with another value on another branch must count with both values.
const srcOf = (roots: string[]): Slots => {
  const all = roots.map(r => resolveSlots(csFiles(r).map(f => [basename(f), parseSrc(readFileSync(f, 'utf8'))])));
  return { used: new Set(all.flatMap(a => [...a.used])), named: new Set(all.flatMap(a => [...a.named])), open: new Set(all.flatMap(a => [...a.open])), warns: new Map(all.flatMap(a => [...a.warns])) };
};
const warnText = (w: Map<string, number>) => [...w].map(([k, line]) => `warning: slot index not fully resolved: ${k.replace(': ', `:${line}: `)}`).join('\n');
// `git cat-file <mode>` over many names in one process; each answer goes to `on` as it arrives, nothing is kept here.
function catFile(main: string, mode: '--batch' | '--batch-check', names: string[], on: (i: number, type: string, sha: string, body: Buffer) => void): Promise<void> {
  return new Promise((res, rej) => {
    if (!names.length) return res();
    const p = spawn('git', ['-C', main, 'cat-file', mode], { windowsHide: true, stdio: ['pipe', 'pipe', 'inherit'] });
    let buf = Buffer.alloc(0), i = 0, head: string[] | null = null;
    p.stdout.on('data', (c: Buffer) => {
      try {
        buf = buf.length ? Buffer.concat([buf, c]) : c;
        for (;;) {
          if (!head) {
            const nl = buf.indexOf(10); if (nl < 0) break;
            const line = buf.toString('utf8', 0, nl); buf = buf.subarray(nl + 1);
            if (line.endsWith(' missing')) { on(i++, 'missing', '', Buffer.alloc(0)); continue; }
            head = line.split(' ');
            if (mode === '--batch-check') { on(i++, head[1], head[0], Buffer.alloc(0)); head = null; continue; }
          }
          const n = +head[2]; if (buf.length < n + 1) break;
          on(i++, head[1], head[0], buf.subarray(0, n)); buf = buf.subarray(n + 1); head = null;
        }
      } catch (e) { p.kill(); rej(e); }
    });
    p.on('error', rej);
    p.on('close', code => code === 0 && i === names.length ? res() : rej(new Error(`git cat-file ${mode}: exit ${code}, ${i} of ${names.length} answers`)));
    p.stdin.on('error', rej);
    p.stdin.end(names.join('\n') + '\n');
  });
}

const SRC = 'mods/ts3fixes/src';
// Every ts3fixes slot in use, with who holds it: each branch/remote tip and worktree HEAD (distinct trees and blobs read once
// from the shared object store) plus each worktree's dirty, untracked and ignored source files. ownBranch: that branch's
// refs and worktree are left out (its own source is why it asks). Anything unreadable throws; a prunable worktree whose
// folder is gone is named and passed over (its branch tip and HEAD are still counted).
export type Scan = Map<number, string[]> & { open: Map<number, string[]>; warns: Map<string, number>; named: Map<number, string>; blocks: Map<string, Block> };
interface Block { from: number; to: number; text: string; who: string }
const REG = 'docs/registry.md', RES = 'docs/data/registry-reservations.json';
// Slot blocks a registry.md or reservations file names. A file that is there but cannot be understood throws.
function docBlocks(path: string, text: string, who: string): Block[] {
  try {
    if (path === REG) {
      if (section(text.split(/\r?\n/), FIX_HEAD)[0] < 0) throw new Error(`no "${FIX_HEAD}" section`);
      return fixRanges(text).map(([from, to]) => ({ from, to, text: `registry.md row ${from}-${to}`, who }));
    }
    return (JSON.parse(text).reservations as Res[]).filter(r => r.kind === 'fixes').map(({ id, by, from, to }) => {
      if (!Number.isInteger(from) || !Number.isInteger(to)) throw new Error(`reservation ${id} has no slot range`);
      return { from, to, text: `${id} (${by})`, who };
    });
  } catch (e: any) { throw new Error(`${path} of ${who}: ${e.message}`); }
}
const OPEN_REACH = 100;
export async function scanSlots(main: string, ownBranch?: string): Promise<Scan> {
  const git = (...a: string[]) => execFileSync('git', ['-C', main, ...a], { windowsHide: true, encoding: 'utf8', maxBuffer: 1 << 28 });
  let phase = 'listing', done = 0, total = 0;
  const t0 = Date.now(), tick = setInterval(() => console.error(`scan ${Math.round((Date.now() - t0) / 1000)} s: ${phase} ${done}/${total}`), 10_000);
  try {
    const commits = new Map<string, string[]>(); // commit -> holder names
    const hold = (sha: string, who: string) => { if (!/^0+$/.test(sha)) (commits.get(sha) ?? commits.set(sha, []).get(sha)!).push(who); };
    const refs = spawnSync('git', ['-C', main, 'for-each-ref', '--format=%(objectname) %(refname)', 'refs/heads', 'refs/remotes', 'refs/stash'], { windowsHide: true, encoding: 'utf8', maxBuffer: 1 << 28 });
    if (refs.status !== 0 || /^(warning|error|fatal):/m.test(refs.stderr)) throw new Error(`git for-each-ref: ${refs.stderr.trim()}`); // git skips a broken ref with only a warning
    for (const l of refs.stdout.split('\n').filter(Boolean)) {
      const [sha, ref] = l.split(' '), short = ref.replace(/^refs\/(heads|remotes)\//, '');
      if (ownBranch && ref === `refs/heads/${ownBranch}`) continue;
      if (ownBranch && ref.startsWith('refs/remotes/') && short.slice(short.indexOf('/') + 1) === ownBranch) { // a diverged remote copy is somebody else's work
        const r = spawnSync('git', ['-C', main, 'merge-base', '--is-ancestor', sha, `refs/heads/${ownBranch}`], { windowsHide: true, encoding: 'utf8' });
        if (r.status === 0) continue;
        if (r.status !== 1) throw new Error(`git merge-base ${short}: ${r.stderr}`);
      }
      if (ref !== 'refs/stash') { hold(sha, short); continue; }
      // Every stash: the commit is its files, parent 2 its index, parent 3 its untracked files.
      for (const s of git('log', '-g', '--format=%H %P', 'refs/stash').split('\n').filter(Boolean)) { const [c, , ...ps] = s.split(' '); for (const x of [c, ...ps]) hold(x, 'a stash'); }
    }
    const trees = git('worktree', 'list', '--porcelain').split(/\r?\n\r?\n/).filter(b => b.startsWith('worktree ') && !/^bare$/m.test(b))
      .map(b => ({ dir: b.match(/^worktree (.+?)\r?$/m)![1], head: b.match(/^HEAD (\w+)/m)?.[1] ?? '', branch: b.match(/^branch refs\/heads\/(.+?)\r?$/m)?.[1], prunable: /^prunable\b/m.test(b) }))
      .filter(w => !(ownBranch && w.branch === ownBranch))
      .filter(w => {
        hold(w.head, shownPath(w.dir));
        const there = existsSync(w.dir);
        if (w.prunable && !there) { console.error(`scan: worktree folder gone, uncommitted files not read: ${shownPath(w.dir)}`); return false; }
        if (w.prunable || !there) throw new Error(`worktree cannot be read: ${w.dir} (git worktree repair, or prune if it is gone)`);
        return true;
      });

    // Paths are walked tree by tree: a name missing from a tree that was read is absent, an object git cannot give throws.
    const shas = [...commits.keys()], rootOf = new Map<string, string>(), trees_ = new Map<string, Map<string, { sha: string; file: boolean }>>();
    phase = 'resolving tips'; total = shas.length; done = 0;
    await catFile(main, '--batch-check', shas.map(s => `${s}^{tree}`), (i, type, sha) => {
      if (type !== 'tree') throw new Error(`commit ${shas[i]} (${commits.get(shas[i])!.join(', ')}) cannot be resolved`);
      rootOf.set(shas[i], sha); done++;
    });
    const load = async (want: Iterable<string>) => {
      const ids = [...new Set(want)].filter(s => !trees_.has(s));
      phase = 'reading trees'; total = ids.length; done = 0;
      await catFile(main, '--batch', ids, (i, type, _s, body) => {
        if (type !== 'tree') throw new Error(`tree ${ids[i]} unreadable`);
        const m = new Map<string, { sha: string; file: boolean }>(), id = ids[i].length / 2;
        for (let at = 0; at < body.length;) {
          const sp = body.indexOf(32, at), nul = body.indexOf(0, sp);
          m.set(body.toString('utf8', sp + 1, nul), { sha: body.toString('hex', nul + 1, nul + 1 + id), file: body[at] === 49 }); // mode 1xxxxx: a file
          at = nul + 1 + id;
        }
        trees_.set(ids[i], m); done++;
      });
    };
    const find = async (path: string) => { // commit -> object at path, commits without it left out
      let cur = rootOf;
      for (const part of path.split('/')) { await load(cur.values()); cur = new Map([...cur].flatMap(([c, s]) => { const e = trees_.get(s)!.get(part); return e ? [[c, e.sha] as [string, string]] : []; })); }
      return cur;
    };
    const holders = (of: Map<string, string>) => { const m = new Map<string, string[]>(); for (const [c, o] of of) (m.get(o) ?? m.set(o, []).get(o)!).push(...commits.get(c)!); return m; };
    const treeOf = await find(SRC), docOf = new Map([[REG, await find(REG)], [RES, await find(RES)]]);
    await load(treeOf.values());
    const treeHolders = holders(treeOf), files = new Map<string, Map<string, string>>(); // tree -> name -> blob
    for (const t of treeHolders.keys()) files.set(t, new Map([...trees_.get(t)!].filter(([n, e]) => e.file && n.endsWith('.cs')).map(([n, e]) => [n, e.sha])));
    const blobs = [...new Set([...files.values()].flatMap(m => [...m.values()]))], parsed = new Map<string, Parsed>();
    phase = 'reading blobs'; total = blobs.length; done = 0;
    await catFile(main, '--batch', blobs, (i, type, _s, body) => {
      if (type !== 'blob') throw new Error(`blob ${blobs[i]} unreadable`);
      parsed.set(blobs[i], parseSrc(body.toString('utf8'))); done++;
    });
    const out: Scan = Object.assign(new Map<number, string[]>(), { open: new Map<number, string[]>(), warns: new Map<string, number>(), named: new Map<number, string>(), blocks: new Map<string, Block>() });
    const addBlocks = (path: string, text: string, who: string) => { for (const b of docBlocks(path, text, who)) { const k = `${b.from}-${b.to} ${b.text}`; if (!out.blocks.has(k)) out.blocks.set(k, b); } };
    phase = 'reading registry files';
    for (const [path, of] of docOf) {
      const byBlob = holders(of), ids = [...byBlob.keys()]; total = ids.length; done = 0;
      await catFile(main, '--batch', ids, (i, type, _s, body) => {
        if (type !== 'blob') throw new Error(`${path} of ${byBlob.get(ids[i])!.join(', ')} unreadable`);
        addBlocks(path, body.toString('utf8'), byBlob.get(ids[i])![0]); done++;
      });
    }
    const add = (to: Map<number, string[]>, slots: Set<number>, who: string[]) => { for (const n of slots) (to.get(n) ?? to.set(n, []).get(n)!).push(...who); };
    const take = (s: Slots, who: string[]) => { add(out, s.used, who); add(out.open, s.open, who); for (const n of s.named) if (!out.named.has(n)) out.named.set(n, who[0]); for (const [k, line] of s.warns) out.warns.set(k, line); };
    for (const [tree, m] of files) take(resolveSlots([...m].map(([n, b]) => [n, parsed.get(b)!])), treeHolders.get(tree)!);

    phase = 'dirty files'; total = trees.length; done = 0;
    const run = promisify(execFile), big = { windowsHide: true, maxBuffer: 1 << 26 };
    let next = 0;
    await Promise.all(Array.from({ length: 8 }, async () => {
      for (let w = trees[next++]; w; w = trees[next++]) {
        const [st, ls] = await Promise.all([
          run('git', ['--no-optional-locks', '-C', w.dir, 'status', '--porcelain', '-z', '--no-renames', '-uall', '--ignored=matching', '--', SRC, REG, RES], big),
          run('git', ['-C', w.dir, 'ls-files', '-v', '-s', '-z', '--', SRC, REG, RES], big)]);
        if (/could not |unable to /i.test(st.stderr)) throw new Error(`git status in ${w.dir}: ${st.stderr.trim()}`);
        const changed = new Map<string, string>(); // path -> status code, or the ls-files tag of a file status never shows
        const index = ls.stdout.split('\0').filter(Boolean).map(l => { const m = l.match(/^(\S) \d+ (\w+) \d\t([\s\S]+)$/); if (!m) throw new Error(`git ls-files in ${w.dir}: ${l}`); return { tag: m[1], sha: m[2], path: m[3] }; });
        for (const e of index) if (/[a-z]|S/.test(e.tag)) changed.set(e.path, e.tag); // assume-unchanged, skip-worktree
        for (const l of st.stdout.split('\0').filter(Boolean)) changed.set(l.slice(3), l.slice(0, 2));
        const isDoc = (p: string) => p === REG || p === RES, isSrc = (p: string) => p.endsWith('.cs') && dirname(p) === SRC, me = shownPath(w.dir);
        // The index can hold a version that is neither HEAD's nor the disk's (and up to three of a conflicted file).
        const headSrc = files.get(treeOf.get(w.head) ?? ''), src = index.filter(e => isSrc(e.path));
        const staged = src.some(e => headSrc?.get(basename(e.path)) !== e.sha) ? src : [];
        const want = [...staged.filter(e => !parsed.has(e.sha)), ...index.filter(e => isDoc(e.path) && docOf.get(e.path)!.get(w.head) !== e.sha)];
        await catFile(main, '--batch', want.map(e => e.sha), (i, type, _s, body) => {
          if (type !== 'blob') throw new Error(`staged ${want[i].path} in ${w.dir} unreadable`);
          if (isDoc(want[i].path)) addBlocks(want[i].path, body.toString('utf8'), `${me} (staged)`); else parsed.set(want[i].sha, parseSrc(body.toString('utf8')));
        });
        if (staged.length) take(resolveSlots(staged.map(e => [basename(e.path), parsed.get(e.sha)!])), [`${me} (staged)`]);
        for (const p of [REG, RES]) if ([...changed.keys()].some(k => k === p || (k.endsWith('/') && p.startsWith(k)))) {
          let text: string;
          try { text = readFileSync(join(w.dir, p), 'utf8'); }
          catch (e: any) { if (e.code === 'ENOENT') continue; throw e; } // gone from disk: HEAD's and the index's are counted
          addBlocks(p, text, `${me} (uncommitted)`);
        }
        if (changed.size) {
          const view = new Map<string, Parsed>();
          for (const [n, b] of files.get(treeOf.get(w.head) ?? '') ?? []) view.set(n, parsed.get(b)!);
          const disk = new Set([...changed.keys()].filter(isSrc));
          if ([...changed.keys()].some(p => p.endsWith('/'))) for (const f of csFiles(w.dir)) disk.add(`${SRC}/${basename(f)}`);
          for (const p of disk) {
            try { view.set(basename(p), parseSrc(readFileSync(join(w.dir, p), 'utf8'))); }
            catch (e: any) {
              const code = changed.get(p) ?? '';
              if (e.code !== 'ENOENT' || !(code.includes('D') || /^(?:[a-z]|S)$/.test(code))) throw e;
              // Gone: its constants must stop shadowing other files' (HEAD's slots are counted already). skip-worktree: absent on purpose, kept.
              if (code.toUpperCase() !== 'S') view.delete(basename(p));
            }
          }
          if (disk.size) take(resolveSlots([...view.keys()].sort().map(n => [n, view.get(n)!])), [`${me} (uncommitted)`]);
        }
        done++;
      }
    }));
    console.error(`scan done in ${((Date.now() - t0) / 1000).toFixed(1)} s: ${shas.length} commits, ${files.size} trees, ${blobs.length} blobs, ${trees.length} worktrees`);
    return out;
  } finally { clearInterval(tick); }
}
const inRuns = (rs: number[][], n: number) => rs.some(([a, b]) => n >= a && n <= b);
// Every range and single number in a fix row's first cell (`9256-9282 and 9290-9299`, `4170-4180, 4196`), whatever is around
// it; only the generated next-free row (`**9300+**`) is not a claim.
export const rowRanges = (l: string): [number, number][] => [...(l.match(/^\s*\|(?!\s*\*\*\d+\+\*\*)([^|]*)\|/)?.[1] ?? '').matchAll(/(\d+)(?:\s*-\s*(\d+))?/g)].map(m => [+m[1], +(m[2] ?? m[1])]);
const fixRanges = (doc: string) => { const L = doc.split(/\r?\n/), [s, e] = section(L, FIX_HEAD); return s < 0 ? [] : L.slice(s, e).flatMap(rowRanges); };
const runsText = (ns: number[]) => { const s = [...ns].sort((a, b) => a - b), o: string[] = []; for (let i = 0; i < s.length;) { let j = i; while (s[j + 1] === s[j] + 1) j++; o.push(j > i ? `${s[i]}-${s[j]}` : `${s[i]}`); i = j + 1; } return o.join(', '); };
// Problems: slots used in source but in no doc row and no reservation; doc rows or reservations that overlap each other.
export function checkSlots(doc: string, res: Res[], used: Set<number>): string[] {
  const out: string[] = [];
  const fr = res.filter(x => x.kind === 'fixes');
  const covered = [...fixRanges(doc), ...fr.map(x => [x.from, x.to])];
  const unres = [...used].filter(n => !inRuns(covered, n));
  if (unres.length) out.push(`slots used in source but in no doc row and no reservation: ${runsText(unres)}`);
  for (let i = 0; i < fr.length; i++) for (let j = i + 1; j < fr.length; j++) if (fr[i].from <= fr[j].to && fr[j].from <= fr[i].to) out.push(`reservations ${fr[i].id} (${fr[i].by}, ${fr[i].from}-${fr[i].to}) and ${fr[j].id} (${fr[j].by}, ${fr[j].from}-${fr[j].to}) overlap`);
  for (const c of scanDoc(doc).collisions) out.push(c);
  return out;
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

// Who holds any of the n slots from `from` on; empty: free. named: every row and reservation.
export function busyCheck(scanned: Scan, named: Block[], n: number): (from: number) => string[] {
  const blocks = named.map(x => [x.from, x.to]);
  // Reach of c[kX + i] (docs/1015 §14): up to the next block (row or reservation) that starts above the base; with none
  // above, to the end of the block holding the base; without one either, OPEN_REACH slots, warned.
  const reach = [...scanned.open].map(([base, who]) => {
    const next = Math.min(...blocks.filter(x => x[0] > base).map(x => x[0]));
    const own = blocks.filter(x => x[0] <= base && base <= x[1]).map(x => x[1]);
    const src = [...new Set(who)].slice(0, 2).join(' + ');
    const end = next < Infinity ? next - 1 : own.length ? Math.max(...own) : base + OPEN_REACH - 1;
    if (next === Infinity && !own.length) console.error(`warning: index ${base} + variable in source of ${src} has no registry block: reach ASSUMED ${base}-${end}; add its row to docs/registry.md`);
    return { base, end, src };
  });
  return (from: number) => {
    const hit = (a: number, b: number) => a <= from + n - 1 && from <= b;
    const busy: string[] = named.filter(x => hit(x.from, x.to)).map(x => `${x.text} in ${x.who}`);
    for (const [n2, who] of scanned.named) if (hit(n2, n2) && !scanned.has(n2)) busy.push(`number ${n2} in source of ${who}`);
    for (const x of reach) if (hit(x.base, x.end)) busy.push(`index ${x.base} + variable in source of ${x.src} can reach it`);
    for (const [n2, who] of scanned) if (hit(n2, n2)) busy.push(`slot ${n2} in source of ${[...new Set(who)].slice(0, 4).join(' + ')}${new Set(who).size > 4 ? ` + ${new Set(who).size - 4} more` : ''}`);
    return [...new Set(busy)];
  };
}

async function reserve(args: string[], c: boolean) {
  if (args[1] === 'ledger') return reserveLedger(args, c);
  if (args[1] === 'doc') return reserveDoc(args, c);
  const kind = args[1] as Kind, n = Number(args[2]), by = opt(args, '--by'), what = opt(args, '--what');
  if (!['fixes', 'native'].includes(kind) || !(n >= 1 && Number.isInteger(n)) || !by || !what) throw new Error('usage: reserve fixes|native <n> --by <who> --what <text>');
  const { wt, main } = roots(args);
  const docs = [...new Set([join(wt, 'docs', 'registry.md'), join(main, 'docs', 'registry.md')])].filter(existsSync);
  if (!docs.length) throw new Error('docs/registry.md not found');
  // Scanned before the lock: a lock older than 120 s counts as stale. A root without git (tests) is read from disk.
  const own = opt(args, '--own-branch');
  if (args.includes('--own-branch')) { // another branch's name would hide its slots, a misspelt one would do nothing
    const cur = spawnSync('git', ['-C', wt, 'symbolic-ref', '-q', '--short', 'HEAD'], { windowsHide: true, encoding: 'utf8' }).stdout?.trim();
    if (!own || own !== cur) throw new Error(`--own-branch ${own ?? ''}: not the branch of ${wt} (${cur || 'detached or no git'})`);
  }
  if (args.includes('--at') && !opt(args, '--at')) throw new Error('--at <from>: no slot given');
  const scanned = kind !== 'fixes' ? null : existsSync(join(main, '.git')) ? await scanSlots(main, own) : (s => Object.assign(new Map([...s.used].map(n => [n, ['source']])), { open: new Map([...s.open].map(n => [n, ['source']])), warns: s.warns, named: new Map([...s.named].map(n => [n, 'source'])), blocks: new Map<string, Block>() }))(srcOf([wt, main]));
  return withLock(join(main, 'docs', 'registry.md.lock'), () => {
    const res = loadRes(main);
    const u = docs.map(d => scanDoc(readFileSync(d, 'utf8')));
    let fixesMax = Math.max(...u.map(x => c ? x.cFixesMax : x.fixesMax)), nativeVer = Math.max(...u.map(x => c ? x.cNativeVer : x.nativeVer)), nativeEnd = Math.max(...u.map(x => x.nativeEnd));
    for (const r of res) if (r.kind === 'fixes') { if (isContribFix(r.from) === c) fixesMax = Math.max(fixesMax, r.to); } else if (r.kind === 'native') { if (isContribVer(r.version!) === c) nativeVer = Math.max(nativeVer, r.version!); nativeEnd = Math.max(nativeEnd, r.to); }
    const atText = opt(args, '--at');
    if (atText != null && kind !== 'fixes') throw new Error('--at <from>: reserve fixes only, a slot number');
    if (kind === 'fixes') {
      // One rule for --at and for the next free block: a slot is free only if no registry row, reservation or ts3fixes source
      // of any tip, stash, index or worktree (scanSlots) names it and no variable index can reach it. --own-branch <b>: the asking branch's own source does not count.
      const named = [...scanned!.blocks.values(), ...docs.flatMap(d => docBlocks(REG, readFileSync(d, 'utf8'), shownPath(d))), ...docBlocks(RES, JSON.stringify({ reservations: res }), 'this checkout')];
      const busyAt = busyCheck(scanned!, named, n);
      if (scanned!.warns.size) console.error(warnText(scanned!.warns));
      if (atText != null) {
        // --at <from>: a block past the full registry blocks (the 9200+ area every branch took by hand before).
        const from = Number(atText);
        if (!(Number.isInteger(from) && from >= 0)) throw new Error('--at <from>: reserve fixes only, a slot number');
        const busy = busyAt(from);
        // mutant: ["taken block handed out", "if (busy.length) throw", "if (false) throw"]
        if (busy.length) throw new Error(`--at ${from}: ${from}-${from + n - 1} is taken: ${busy.join(', ')}`);
        fixesMax = from - 1;
      } else {
        for (const x of named) if (isContribFix(x.from) === c) fixesMax = Math.max(fixesMax, x.to);
        for (const n2 of scanned!.keys()) if (c ? isContribFix(n2) && n2 < 4200 : isMaintFix(n2)) fixesMax = Math.max(fixesMax, n2);
        for (;;) {
          const from = c ? contribFixFrom(fixesMax, n) : contribFrom(MAINT_FIXES, fixesMax, n);
          if (from < 0) throw new Error(c ? `contributor slot ranges ${rangesText(CONTRIB.fixes)}: no block has ${n} free slots in a row past ${fixesMax}`
            : `maintainer ts3fixes blocks ${rangesText(MAINT_FIXES)} are full (highest taken ${fixesMax}, ${n} asked): everything else belongs to contributors (docs/registry.md "Contributor ranges"); ask Rodney for a new maintainer block`);
          if (!busyAt(from).length) { fixesMax = from - 1; break; }
          fixesMax = from;
        }
      }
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

async function check(args: string[]) {
  const { wt, main } = roots(args);
  const all = args.includes('--worktrees') && existsSync(join(main, '.git'));
  const s = all ? await scanSlots(main) : srcOf([...new Set([wt, main])]);
  const used = s instanceof Map ? new Set(s.keys()) : s.used;
  if (s.warns.size) console.error(warnText(s.warns));
  const probs = checkSlots(readFileSync(join(wt, 'docs', 'registry.md'), 'utf8'), loadRes(main), used);
  for (const p of probs) console.log('PROBLEM: ' + p);
  console.log(`${used.size} source slots scanned in ${all ? 'all tips and worktrees' : `${new Set([wt, main]).size} checkout(s)`}, ${probs.length} problem(s)`);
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
  // TEMP may sit inside a checkout: without this the --at runs scan every real worktree of it
  delete process.env.GIT_DIR; delete process.env.GIT_WORK_TREE;
  process.env.GIT_CEILING_DIRECTORIES = dirname(d);
  const ok = (c: unknown, m: string) => { if (!c) { console.error('FAIL', m); process.exitCode = 1; } else console.log('ok  ', m); };
  ok(shownPath('C:\\Users\\bob\\AppData\\Local\\Temp\\claude\\C--Users-bob-x\\s') === '<scratchpad>', 'shownPath: temp path stored as <scratchpad>');
  ok(shownPath('C:\\Users\\bob\\IdeaProjects\\x') === 'C:\\Users\\<user>\\IdeaProjects\\x', 'shownPath: home path keeps the rest, user masked');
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
    ok([...srcSlots(['const int kQ = 9256, A = 0, B = 1;\nstatic void Q(int i) { PatchCounters()[kQ + i]++; }\nvoid F() { Q(A); Q(x ? B : 4); }'])].sort().join() === '9256,9257,9260', 'srcSlots: the calls of a one-line base + argument helper name its slots');
    ok(['static class Fq { internal const int kA = 915; }\nstatic class Z { internal const int kA = 5000; }', 'c[Fq.kA]++;'].length === 2 && [...srcSlots(['static class Fq { internal const int kA = 915; }\nstatic class Z { internal const int kA = 5000; }', 'c[Fq.kA]++;'])].join() === '915' && [...srcSlots(['const int kQ = 9256, kB = 9292, Hh = 1;\nvoid F(int i) { c[kQ + i]++; x = k[kB + (i > 0 ? Hh : 6)]; }'])].sort().join() === '9256,9293,9298', 'srcSlots: Class.kX, kX + variable, k[..] reads and a ternary offset');
    {
      const r = mkdtempSync(join(tmpdir(), 'registry-reach-'));
      mkdirSync(join(r, 'docs')); mkdirSync(join(r, 'mods', 'ts3fixes', 'src'), { recursive: true });
      writeFileSync(join(r, 'docs', 'registry.md'), [FIX_HEAD, '', '| Slots | Owner | Meaning |', '|---|---|---|', '| 100-101 and 110-112 | a | b |', '| 9500, 9600 | a | b |', ''].join('\n'));
      writeFileSync(join(r, 'mods', 'ts3fixes', 'src', 'X.cs'), 'const int kQ = 9400, kN = 9700;\nvoid F(int i) { c[kQ + i]++; var a = new int[9]; a[kN + i]++; }');
      const at = (from: number) => new Promise<number>(res => spawn(process.execPath, [self, 'reserve', 'fixes', '1', '--at', String(from), '--by', 'u', '--what', 'x', '--root', r], { windowsHide: true, stdio: 'ignore' }).on('exit', c => res(c ?? 1)));
      ok(await at(9450) !== 0 && await at(9701) === 0, '--at: a slot a variable index can reach is refused, a plain array is not');
      ok(await at(110) !== 0 && await at(9600) !== 0 && checkSlots(readFileSync(join(r, 'docs', 'registry.md'), 'utf8'), [], new Set([101, 111, 9600])).length === 0, 'rows: every range and number in the first cell is taken, for --at and check');
      const before = loadRes(r).length;
      const bare = await new Promise<number>(res => spawn(process.execPath, [self, 'reserve', 'fixes', '1', '--by', 'u', '--what', 'x', '--root', r, '--at'], { windowsHide: true, stdio: 'ignore' }).on('exit', c => res(c ?? 1)));
      ok(bare !== 0 && loadRes(r).length === before, '--at without a value is refused');
      rmSync(r, { recursive: true, force: true });
    }
    {
      const mkR = (row: string, src: string) => {
        const r = mkdtempSync(join(tmpdir(), 'registry-plain-'));
        mkdirSync(join(r, 'docs')); mkdirSync(join(r, 'mods', 'ts3fixes', 'src'), { recursive: true });
        writeFileSync(join(r, 'docs', 'registry.md'), [FIX_HEAD, '', '| Slots | Owner | Meaning |', '|---|---|---|', row, ''].join('\n'));
        writeFileSync(join(r, 'mods', 'ts3fixes', 'src', 'X.cs'), src); return r;
      };
      const go = (r: string, ...a: string[]) => new Promise<number>(res => spawn(process.execPath, [self, 'reserve', 'fixes', '1', '--by', 'u', '--what', 'x', '--root', r, ...a], { windowsHide: true, stdio: 'ignore' }).on('exit', c => res(c ?? 1)));
      const p = mkR('| 0-10 and 20-30 | a | b |', ''), q = mkR('| 0-1999 | a | b |', 'const int kQ = 6000;\nvoid F(int i) { c[kQ + i]++; }');
      ok(await go(p) === 0 && await go(q) === 0 && loadRes(p)[0]?.from === 31 && loadRes(q)[0]?.from === 6100, 'plain reserve: skips an "and" row and the reach of a variable index');
      const o = mkR('| 0-1 | a | b |', 'const int kQ = 9400;\nvoid F(int i) { c[kQ + i]++; }');
      ok(await go(o, '--at', '9499') !== 0 && await go(o, '--at', '9500') === 0, '--at: a variable base with no block above or around it reaches 100 slots, not everything');
      const ob = mkR('| 9400-9409 | a | b |', 'const int kQ = 9400;\nvoid F(int i) { c[kQ + i]++; }');
      ok(await go(ob, '--at', '9409') !== 0 && await go(ob, '--at', '9410') === 0, '--at: a variable base inside its own block with none above reaches that block\'s end');
      ok(await go(ob, '--at', 'x') !== 0 && await go(ob, '--at', '-1') !== 0 && await go(ob, '--at', '9411.5') !== 0 && loadRes(ob).length === 1, '--at: a value that is not a slot number is refused, nothing reserved');
      for (const r of [p, q, o]) rmSync(r, { recursive: true, force: true });
    }
    const sl = (...f: string[]) => [...srcSlots(f)].sort((a, b) => a - b).join();
    ok(rowRanges('| `9500` / ~9510-9512 | a |').join('|') === '9500,9500|9510,9512' && !rowRanges('| **9513+** | next free |').length, 'rows: a decorated first cell still claims its numbers, the next-free row does not');
    ok(sl('const int kM = 9604;\nvoid LsfCount(int slot) { PatchCounters()[slot]++; }\nvoid F() { LsfCount(kM); }') === '9604', 'srcSlots: the calls of a helper without a base name their slots');
    ok(sl('const int kA = 10;', 'const int kA = 20, kB = kA + 1;\nc[kA]++; c[kB]++;') === '20,21', 'srcSlots: a file\'s own constant wins over another file\'s same name');
    ok(sl('const int kA = 10;', 'const int kA = 20;', 'const int kB = kA + 1;\nc[kA]++; c[kB]++;') === '10,11,20,21', 'srcSlots: a name defined only elsewhere with different values counts every value');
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
    ok(!isMaintFix(2000) && !isMaintFix(4090) && !isMaintFix(5320) && !isMaintFix(7000) && isMaintFix(1999) && isMaintFix(6000) && isMaintFix(6999) && contribFrom(MAINT_FIXES, 1998, 3) === 6000 && contribFrom(MAINT_FIXES, 6998, 2) === 9200 && !isMaintFix(9199) && isMaintFix(9200) && contribFrom(MAINT_FIXES, 9998, 2) === -1, 'maintainer blocks: 0-1999, 6000-6999 and 9200-9999 only, a run never straddles or leaves them');
    ok(!CONTRIB.fixes.some(([a, b]) => MAINT_FIXES.some(([c, d]) => a <= d && c <= b)), 'maintainer blocks never overlap a contributor block');
    const rc = await runIn(t1, ['reserve', 'fixes', '2', '--contributor', '--by', 'c', '--what', 'z']);
    ok(rc === 0 && loadRes(t1).some(r => r.by === 'c' && r.from === 2000) && !loadRes(t1).some(r => r.by === 'c' && r.from >= 6000), 'reserve --contributor stays in the contributor blocks while 6000+ rows exist');
    ok(checkSlots(readFileSync(join(t1, 'docs', 'registry.md'), 'utf8'), loadRes(t1), new Set([6000, 6002])).length === 0, 'check: slots 6000-6003 used in source and reserved pass');
    ok(checkSlots('', [], new Set([6500])).some(p => p.includes('6500')), 'check: a slot used in 6000-6999 with no row is reported');
    rmSync(t1, { recursive: true, force: true });
    t1 = mk('const int kOd = 1981;\nc[kOd]++; c[kOd + 5]++;', ['| 0-1980 | a | b |', '| **1981+** | next free | reserve here  |'], []);
    await runIn(t1, ['reserve', 'fixes', '2', '--by', 'u', '--what', 'x']);
    ok(loadRes(t1).map(r => r.from + '-' + r.to).join() === '1987-1988', 'reserve: skips slots 1981-1986 used in source (first free 1987)');
    ok(checkSlots(readFileSync(join(t1, 'docs', 'registry.md'), 'utf8'), [], new Set([1981, 1982, 1990])).some(p => p.includes('1981-1982, 1990')), 'check: slots used in source but unreserved are reported');
    ok(checkSlots('', [R('a', 5, 9, 'x'), R('b', 9, 12, 'y')], new Set()).some(p => p.includes('overlap')), 'check: overlapping reservations are reported');
    rmSync(t1, { recursive: true, force: true });
    // --at against a real repo: branch tip, dirty file and reservation each hold a slot
    {
      const g = join(d, 'g'), src = join(g, SRC), git = (...a: string[]) => execFileSync('git', ['-C', g, '-c', 'user.name=t', '-c', 'user.email=t@t', ...a], { windowsHide: true, stdio: 'ignore' });
      mkdirSync(src, { recursive: true }); mkdirSync(join(g, 'docs', 'data'), { recursive: true });
      writeFileSync(join(g, 'docs', 'registry.md'), readFileSync(join(d, 'docs', 'registry.md')));
      writeFileSync(join(src, 'A.cs'), 'const int kA = 90000;\nc[kA]++;\n');
      git('init', '-q', '-b', 'main'); git('add', '-A'); git('commit', '-qm', 'a');
      git('checkout', '-qb', 'side'); writeFileSync(join(src, 'B.cs'), 'c[kA + 10]++;\n'); git('add', '-A'); git('commit', '-qm', 'b'); git('checkout', '-q', 'main');
      git('worktree', 'add', '-q', '-b', 'dirty', join(d, 'w'));
      writeFileSync(join(d, 'w', SRC, 'New.cs'), 'const int kN = kA + 20;\nCount(kN);\n');
      saveRes(g, [{ id: 'fixes-90030', kind: 'fixes', from: 90030, to: 90030, by: 'other', what: 'w', at: '', worktree: 'w' }]);
      const at = (from: number, ...x: string[]) => runIn(g, ['reserve', 'fixes', '1', '--at', String(from), '--by', 'g', '--what', 'g', ...x]);
      const held = await scanSlots(g);
      ok(held.get(90010)?.join() === 'side' && held.get(90020)?.[0].endsWith('(uncommitted)') === true, 'scan: a slot on a branch tip and one in a dirty worktree are found, with the holder');
      ok(await at(90010) !== 0 && await at(90020) !== 0 && await at(90030) !== 0, '--at: branch tip, dirty file and reservation each refuse the slot');
      ok(await at(90040) === 0 && loadRes(g).some(r => r.id === 'fixes-90040'), '--at: a free block is accepted');
      ok(await at(90010, '--own-branch', 'side') !== 0 && await at(90041, '--own-branch', 'nope') !== 0, '--at --own-branch: a name other than the current branch is refused');
      git('update-ref', 'refs/remotes/dev/side', 'side'); git('checkout', '-q', 'side');
      ok(await at(90010, '--own-branch', 'side') === 0, '--at --own-branch: the asking branch\'s own source and its remote copy do not block it');
      git('checkout', '-q', 'main');
      // remote-only tip, detached HEAD commit, ignored file
      const tree = (name: string, ...a: string[]) => { git('worktree', 'add', '-q', ...a, join(d, name), 'main'); return join(d, name); };
      const wg = (w: string, ...a: string[]) => execFileSync('git', ['-C', w, '-c', 'user.name=t', '-c', 'user.email=t@t', ...a], { windowsHide: true, stdio: 'ignore' });
      const put = (w: string, f: string, text: string) => writeFileSync(join(w, SRC, f), text);
      const det = tree('det', '--detach'); put(det, 'Det.cs', 'c[90200]++;\n'); wg(det, 'add', '-A'); wg(det, 'commit', '-qm', 'det');
      const rem = tree('rem', '--detach'); put(rem, 'Rem.cs', 'c[90100]++;\n'); wg(rem, 'add', '-A'); wg(rem, 'commit', '-qm', 'rem'); wg(rem, 'update-ref', 'refs/remotes/dev/far', 'HEAD'); wg(rem, 'checkout', '-q', '--detach', 'main');
      writeFileSync(join(g, '.git', 'info', 'exclude'), 'Ig.cs\n'); put(det, 'Ig.cs', 'c[90300]++;\n');
      // rename and delete: the gone file's constant must not shadow the one on disk
      const ren = tree('ren', '-b', 'ren'); rmSync(join(ren, SRC, 'A.cs')); put(ren, 'Z.cs', 'const int kA = 91000;\nc[kA]++;\n');
      const del = tree('del', '-b', 'del'); put(del, 'D1.cs', 'const int kD = 92000;\n'); put(del, 'D2.cs', 'const int kD = 92100;\nc[kD]++;\n'); wg(del, 'add', '-A'); wg(del, 'commit', '-qm', 'del'); rmSync(join(del, SRC, 'D1.cs'));
      const asu = tree('asu', '-b', 'asu'); wg(asu, 'update-index', '--assume-unchanged', `${SRC}/A.cs`); put(asu, 'A.cs', 'c[93000]++;\n');
      const skw = tree('skw', '-b', 'skw'); wg(skw, 'update-index', '--skip-worktree', `${SRC}/A.cs`); put(skw, 'A.cs', 'c[94000]++;\n');
      const s2 = await scanSlots(g);
      ok(s2.has(90100), 'scan: remote-only tip'); ok(s2.has(90200), 'scan: detached HEAD commit'); ok(s2.has(90300), 'scan: ignored file');
      ok(s2.has(91000), 'scan: uncommitted rename, the new file\'s constant wins'); ok(s2.has(92100), 'scan: uncommitted delete alone');
      ok(s2.has(93000), 'scan: assume-unchanged edit'); ok(s2.has(94000), 'scan: skip-worktree edit');
      // Named only on a side branch, with no source: a registry row; a reservation (on a branch without registry.md)
      const head = readFileSync(join(g, REG), 'utf8').split('\n').filter(l => !/9\d{4}/.test(l)).join('\n');
      const row = tree('row', '-b', 'row'); writeFileSync(join(row, REG), head.replace(/(\n\|---[^\n]*)/, '$1\n| 90400-90401 | a | b |')); wg(row, 'commit', '-qam', 'row'); wg(row, 'checkout', '-q', '--detach', 'main');
      const rsv = tree('rsv', '-b', 'rsv'); wg(rsv, 'rm', '-q', REG); saveRes(rsv, [R('fixes-90410', 90410, 90411, 'a')]); wg(rsv, 'add', '-A'); wg(rsv, 'commit', '-qm', 'rsv'); wg(rsv, 'checkout', '-q', '--detach', 'main');
      ok(await at(90401) !== 0, '--at: a row only on a side branch refuses the slot');
      ok(await at(90411) !== 0, '--at: a reservation only on a side branch refuses the slot; a branch without registry.md is no error');
      const idx = tree('idx', '--detach'), a0 = readFileSync(join(idx, SRC, 'A.cs')); put(idx, 'A.cs', 'c[90430]++;\n'); wg(idx, 'add', '-A'); writeFileSync(join(idx, SRC, 'A.cs'), a0);
      saveRes(idx, [R('fixes-90440', 90440, 90440, 'a')]); wg(idx, 'add', RES); rmSync(join(idx, RES));
      ok(await at(90430) !== 0 && await at(90440) !== 0, '--at: a slot or reservation only in the index refuses the slot');
      const sts = tree('sts', '--detach'); put(sts, 'A.cs', 'c[90450]++;\n'); wg(sts, 'stash'); put(sts, 'A.cs', 'c[90451]++;\n'); wg(sts, 'stash');
      ok(await at(90450) !== 0 && await at(90451) !== 0, '--at: a slot in any stash refuses it');
      put(sts, 'Odd.cs', 'Odd(90460);\n');
      ok(await at(90460) !== 0, '--at: a number the parser cannot tie to the counter array still refuses the slot');
      const div = tree('div', '--detach'); put(div, 'Div.cs', 'c[90420]++;\n'); wg(div, 'add', '-A'); wg(div, 'commit', '-qm', 'div'); wg(div, 'update-ref', 'refs/remotes/dev/asker', 'HEAD'); wg(div, 'checkout', '-q', '--detach', 'main');
      git('checkout', '-q', '-b', 'asker');
      ok(await at(90420, '--own-branch', 'asker') !== 0, '--at --own-branch: a diverged remote copy still refuses the slot');
      git('checkout', '-q', 'main');
      const badDoc = tree('bad', '--detach'); mkdirSync(join(badDoc, 'docs', 'data'), { recursive: true }); writeFileSync(join(badDoc, RES), '{ <<<<<<<');
      ok(await at(90470) !== 0, '--at: an unreadable reservations file fails'); rmSync(join(badDoc, RES));
      ok(await at(90470) === 0, '--at: and passes once it is gone');
      rmSync(join(d, 'w'), { recursive: true, force: true });
      ok(await at(90050) === 0, '--at: a prunable worktree whose folder is gone is passed over');
      rmSync(join(del, '.git'));
      ok(await at(90060) !== 0 && !loadRes(g).some(r => r.id === 'fixes-90060'), '--at: a prunable worktree with its folder present fails, nothing reserved');
      wg(g, 'worktree', 'prune'); writeFileSync(join(g, '.git', 'refs', 'heads', 'broken'), `${'1'.repeat(40)}\n`);
      ok(await at(90060) !== 0, '--at: a ref whose commit is missing fails');
    }
    // what the 12-26 mutation run of the scan left alive (PR #3 8088862692): each case alone, in a fresh repo
    {
      const h = mkdtempSync(join(tmpdir(), 'registry-scan-')), hs = join(h, SRC);
      const hg = (...a: string[]) => execFileSync('git', ['-C', h, '-c', 'user.name=t', '-c', 'user.email=t@t', ...a], { windowsHide: true, encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim();
      mkdirSync(hs, { recursive: true }); mkdirSync(join(h, 'docs')); writeFileSync(join(h, REG), [FIX_HEAD, '', '| Slots | Owner | Meaning |', '|---|---|---|', '| 0-1 | a | b |', ''].join('\n'));
      writeFileSync(join(hs, 'A.cs'), 'c[95000]++;\n'); hg('init', '-q', '-b', 'main'); hg('add', '-A'); hg('commit', '-qm', 'a');
      const hat = (from: number, ...x: string[]) => runIn(h, ['reserve', 'fixes', '1', '--at', String(from), '--by', 'h', '--what', 'h', ...x]);
      const none = () => loadRes(h).length === 0;
      const hwhy = (from: number) => new Promise<string>(res => { // exit code and stderr: the refusal must name what it could not read
        const p = spawn(process.execPath, [self, 'reserve', 'fixes', '1', '--at', String(from), '--by', 'h', '--what', 'h', '--root', h], { windowsHide: true, stdio: ['ignore', 'ignore', 'pipe'] });
        let e = ''; p.stderr!.on('data', d => e += d); p.on('exit', c => res(`${c ?? 1} ${e}`));
      });
      writeFileSync(join(h, '.git', 'refs', 'heads', 'junk'), 'not a sha\n');
      ok(await hat(95100) !== 0 && none(), '--at: a ref git only warns about (and leaves out) fails');
      rmSync(join(h, '.git', 'refs', 'heads', 'junk'));
      hg('update-ref', 'refs/remotes/dev/blob', hg('hash-object', '-w', REG));
      const why = await hwhy(95101);
      ok(!why.startsWith('0 ') && /\(dev\/blob\) cannot be resolved/.test(why) && none(), `--at: a ref whose object is no commit fails and names that ref (${why.slice(0, 120).trim()})`);
      hg('update-ref', '-d', 'refs/remotes/dev/blob'); hg('update-ref', 'refs/remotes/dev/main', hg('rev-parse', 'HEAD^{tree}'));
      ok(await hat(95102, '--own-branch', 'main') !== 0 && none(), '--at --own-branch: a remote copy git cannot compare fails');
      hg('update-ref', '-d', 'refs/remotes/dev/main');
      writeFileSync(join(hs, 'B.cs'), 'c[95200]++;\n'); hg('add', '-A'); writeFileSync(join(hs, 'B.cs'), 'c[95201]++;\n'); hg('stash', '-q');
      writeFileSync(join(hs, 'U.cs'), 'c[95210]++;\n'); hg('stash', '-q', '-u');
      ok(await hat(95200) !== 0 && await hat(95210) !== 0 && none(), '--at: a stash\'s staged and its untracked files refuse their slots');
      hg('stash', 'clear'); hg('checkout', '-q', '--detach');
      writeFileSync(join(hs, 'Hd.cs'), 'c[95300]++;\n'); hg('add', '-A'); hg('commit', '-qm', 'hd'); hg('rm', '-q', `${SRC}/Hd.cs`);
      ok(await hat(95300) !== 0 && none(), '--at: a detached HEAD commit refuses its slots after its file is removed from the index');
      hg('reset', '-q', '--hard'); hg('checkout', '-q', 'main');
      hg('worktree', 'add', '-q', '--detach', join(h, 'inner')); rmSync(join(h, 'inner', '.git'));
      ok(await hat(95400) !== 0 && none(), '--at: a prunable worktree inside the repo fails, though git status runs there');
      rmSync(join(h, 'inner'), { recursive: true, force: true }); hg('worktree', 'prune');
      ok(await hat(95500) === 0 && loadRes(h).some(r => r.id === 'fixes-95500'), '--at: the repo back in order, a free slot is reserved');
      rmSync(h, { recursive: true, force: true });
    }
    const o1 = mk('const int kX = 10;\nc[kX]++;', [], []), o2 = mk('const int kX = 20;\nc[kX]++;', [], []);
    ok([...srcOf([o1, o2]).used].sort((x, y) => x - y).join() === '10,20', 'srcOf: each checkout resolves its own constants (never one merged read of every worktree)');
    for (const o of [o1, o2]) rmSync(o, { recursive: true, force: true });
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
  else if (args[0] === 'reserve') await reserve(args, contributor);
  else if (args[0] === 'release') release(args);
  else if (args[0] === 'list') list(args);
  else if (args[0] === 'check') await check(args);
  else if (args[0] === 'fix-next') {
    const t = readFileSync(args[1], 'utf8'), out = fixNext(t);
    if (out !== t) writeFileSync(args[1], out);
    for (const c of scanDoc(out).collisions) console.log(`COLLISION: ${c}`);
  } else { console.error('usage: node tools/registry.ts [--contributor] reserve fixes|native <n> --by <who> --what <text> | reserve doc|ledger --for <topic> [--by <who>] | list | check [--worktrees] | release <id> [--by <who>] | fix-next <file> | --self-check'); process.exit(2); }
} catch (e: any) { console.error(e.message); process.exit(1); }
