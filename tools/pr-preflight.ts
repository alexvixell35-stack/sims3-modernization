// What a branch or PR clashes with on the base, before anyone reviews it (CONTRIBUTING.md "Before opening a PR"):
// new docs/NNN numbers the base already has, docs/51 ledger sections, counter slots and versions (docs/registry.md and
// docs/data/registry-reservations.json), ts3native version strings, files both sides changed (git merge-tree), index
// lines in CLAUDE.md / PLAN.md that name a clashing doc, regexCases no run checks (changed repros.json / queues), then
// check-docs-code and the changed scripts' self-checks.
//   node tools/pr-preflight.ts [--base origin/main] [--pr <n>] [--repo <owner/name>] [--all] [--json] [--no-checks] [--no-prs] [--maintainer] [--author <login>]
// Contributor ranges are checked by default (new doc / docs/51 § / ts3fixes slot / ts3native counters version outside them,
// and a changed TS3NATIVE_VERSION, are problems); --maintainer turns that off. A new doc must sit in the author's own block when it has one
// (registry.ts AUTHOR_DOC: alexvixell35-stack -> 900-999, then 2000-2999); author = --author, else the --pr author, else the gh user.
//   node tools/pr-preflight.ts --self-check
// Default output: one summary line, the problems, and "needs review: ..." last. --all adds what is fine, --json all of it.
// --pr <n> fetches the PR head (gh) from the base's remote; checks then run in a temporary worktree. --no-prs skips the
// open-PR doc numbers (gh). Read-only on the repo: nothing is committed, and the temporary worktree is removed.
import { execFileSync, spawnSync } from 'node:child_process';
import { ghDev } from './harness/gh-dev.ts';
import { mkdtempSync, rmSync, writeFileSync, mkdirSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { CONTRIB, FIX_HEAD, NAT_HEAD, contribFrom, docRanges, fixRow, inRanges, natRow, section } from './registry.ts';
import { queueRegexGaps, reproRegexErrors } from './harness/fixes-require.ts';
import { cleanGitEnv } from './git-env.ts';

type Kind = 'range' | 'doc' | 'ledger' | 'registry' | 'version' | 'conflict' | 'index' | 'check' | 'note';
export interface Finding { kind: Kind; problem: boolean; text: string; show?: boolean } // show: printed without --all too (report-only numbers)
// One side of the comparison: file text at a ref (null = missing) and the docs/ listing.
export interface Tree { read(path: string): string | null; docs: string[] }
export interface Input {
  mb: Tree; base: Tree; head: Tree;
  headAdded: string[];               // paths the branch adds (renames count as added)
  headDiff: Map<string, string[]>;   // path -> lines the branch adds (merge-base..head)
  conflicts: string[];               // git merge-tree: files that do not merge
  bothChanged: string[];             // files both sides changed since the merge-base
  openClaims: Map<number, number[]>; // new doc numbers other open PRs add -> PR numbers
  baseName: string;
  ranges?: boolean;                  // contributor mode: new numbers must sit in the CONTRIB ranges (docs/registry.md "Contributor ranges")
  author?: string;                   // PR author / gh user: picks the per-author doc block (registry.ts AUTHOR_DOC)
}

const LEDGER = 'docs/51-inference-ledger.md', REGISTRY = 'docs/registry.md', RES = 'docs/data/registry-reservations.json';
const NATIVE_CPP = 'native/ts3native/ts3native.cpp';
const isQueue = (p: string) => /^tools\/harness\/queues\/[^/]+\.json$/.test(p);
const isCaseFile = (p: string) => isQueue(p) || p === 'tools/harness/repros.json';
const docNum = (p: string) => { const m = p.match(/^docs\/(\d+)-[^/]*\.md$/); return m ? +m[1] : null; };
const ledgerHeads = (t: string | null) => new Map([...(t ?? '').matchAll(/^## (\d+)\.\s*(.*)$/gm)].map(m => [+m[1], m[2].trim()] as [number, string]));
const nativeVersion = (t: string | null) => t?.match(/#define TS3NATIVE_VERSION "(\d+)\.(\d+)\.(\d+)"/)?.slice(1).map(Number) ?? null;
const cmpVer = (a: number[], b: number[]) => a[0] - b[0] || a[1] - b[1] || a[2] - b[2];
const vstr = (v: number[]) => v.join('.');
const reservations = (t: string | null): { id: string; kind: string; from: number; to: number; version?: number; what: string; at?: string }[] => {
  try { return t ? JSON.parse(t).reservations ?? [] : []; } catch { return []; }
};

// Registry rows of one table: [from, to] slot ranges (fixes) or versions (native), keyed by the row's line text.
export function registryRows(t: string | null) {
  const L = (t ?? '').split(/\r?\n/), fixes = new Map<string, [number, number]>(), native = new Map<string, number>();
  const [fs, fe] = section(L, FIX_HEAD), [ns, ne] = section(L, NAT_HEAD);
  for (let i = fs; i >= 0 && i < fe; i++) { const r = fixRow(L[i]); if (r && !/^\| \*\*/.test(L[i])) fixes.set(L[i].trim(), r as [number, number]); }
  for (let i = ns; i >= 0 && i < ne; i++) { const r = natRow(L[i]); if (r) native.set(L[i].trim(), r.v); }
  return { fixes, native };
}

// mutant: ["doc on the base not a clash", "if (on || twice) {", "if (twice) {"]
// mutant: ["open PR number given as free", "while (taken.has(next) || x.openClaims.has(next)) next++;", "while (taken.has(next)) next++;"]
// mutant: ["index line not flagged", "bad('index',", "ok('index',"]
// mutant: ["slot overlap missed", "a <= d && c <= b", "a < c && d < b"]
// mutant: ["moved row still a clash", "&& !moved(k)), baseNat", "), baseNat"]
// mutant: ["status edit is a claim", "mbR.fixes.has(line) || mbSlots.has(`${a}-${b}`)", "mbR.fixes.has(line)"]
// mutant: ["native version clash missed", "baseNat.find(([, w]) => w === v)", "baseNat.find(([, w]) => w !== w)"]
// mutant: ["version behind accepted", "if (bumped && cmpVer(vHead, vBase) <= 0 && !x.ranges)", "if (false)"]
// mutant: ["behind-base rule on in contributor mode", "&& !x.ranges) bad('version'", "&& true) bad('version'"]
// mutant: ["contributor doc range off", "if (!inRanges(n, dr)) { nd = contribFrom", "if (false) { nd = contribFrom"]
// mutant: ["straddling slots in a block", "a >= x0 && b <= x1", "a >= x0 || b <= x1"]
// mutant: ["author block ignored", "dr = docRanges(x.author)", "dr = docRanges(undefined)"]
// mutant: ["conflicts not reported", "if (x.conflicts.length) bad('conflict'", "if (false) bad('conflict'"]
// mutant: ["merge-tree exit read wrong", "mt.status === 1 ? mt.stdout", "mt.status === 0 ? mt.stdout"]
// mutant: ["regexCases not checked", "bad('check', `regexCases: ${e}`)", "void e"]
// mutant: ["remote of the base ignored", "return remotes.includes(remote) ? remote :", "return false ? remote :"]
export function analyze(x: Input): Finding[] {
  const out: Finding[] = [], bad = (kind: Kind, text: string) => out.push({ kind, problem: true, text }), ok = (kind: Kind, text: string) => out.push({ kind, problem: false, text });
  // docs/NNN numbers
  const baseNums = new Map<number, string>(), clash = new Map<number, number>();
  for (const d of x.base.docs) { const n = docNum(d); if (n !== null) baseNums.set(n, d); }
  const newDocs = x.headAdded.filter(p => docNum(p) !== null && !x.base.docs.includes(p));
  const taken = new Set([...baseNums.keys(), ...newDocs.map(p => docNum(p)!)]);
  let next = Math.max(0, ...baseNums.keys()) + 1;
  const free = () => { while (taken.has(next) || x.openClaims.has(next)) next++; taken.add(next); return next; };
  const seen = new Map<number, string>();
  for (const p of newDocs.sort()) {
    const n = docNum(p)!, on = baseNums.get(n), twice = seen.get(n);
    seen.set(n, p);
    if (on || twice) { const to = free(); clash.set(n, to); bad('doc', `${p}: ${n} is taken ${on ? `on ${x.baseName} by ${on}` : `by this branch's ${twice}`}; next free: ${to}`); }
    else if (x.openClaims.has(n)) bad('doc', `${p}: open PR ${x.openClaims.get(n)!.map(k => '#' + k).join(', ')} also adds docs/${n}; whichever merges second renumbers`);
    else ok('doc', `${p}: ${n} is free on ${x.baseName}`);
  }
  // CLAUDE.md / PLAN.md lines this branch adds that name a clashing doc number
  for (const f of ['CLAUDE.md', 'PLAN.md', 'docs/index.md']) for (const l of x.headDiff.get(f) ?? []) for (const [n, to] of clash)
    if (new RegExp(`docs/${n}\\b`).test(l)) bad('index', `${f}: an added line names docs/${n}; make it docs/${to}: ${l.trim().slice(0, 90)}`);
  // docs/51 ledger sections the branch adds
  const mbL = ledgerHeads(x.mb.read(LEDGER)), baseL = ledgerHeads(x.base.read(LEDGER)), headL = ledgerHeads(x.head.read(LEDGER));
  const baseRes = reservations(x.base.read(RES)), headRes = reservations(x.head.read(RES)), headIds = new Set(headRes.map(r => r.id));
  const baseIds = new Set(baseRes.map(r => r.id));
  // a reservation the branch moved: a new id with the same timestamp, text and block size (two reservations can share a timestamp)
  const otherRes = baseRes.filter(r => !headIds.has(r.id) && !headRes.some(h => !baseIds.has(h.id) && h.kind === r.kind && h.at !== undefined && h.at === r.at && h.what === r.what && h.to - h.from === r.to - r.from));
  let nextL = Math.max(0, ...baseL.keys(), ...headL.keys(), ...baseRes.filter(r => r.kind === 'ledger').map(r => r.to)) + 1;
  for (const [n, title] of headL) {
    if (mbL.has(n)) continue;
    const on = baseL.get(n), res = otherRes.find(r => r.kind === 'ledger' && r.from <= n && n <= r.to);
    if (on !== undefined && on !== title) bad('ledger', `docs/51 §${n} "${title.slice(0, 50)}": ${x.baseName} has §${n} "${on.slice(0, 50)}"; next free: §${nextL++}`);
    else if (res) bad('ledger', `docs/51 §${n}: reserved on ${x.baseName} by ${res.id} (${res.what.slice(0, 50)}); next free: §${nextL++}`);
    else ok('ledger', `docs/51 §${n} is free`);
  }
  // counter slots and versions: rows the branch adds against rows and reservations the base has and the branch does not
  const mbR = registryRows(x.mb.read(REGISTRY)), baseR = registryRows(x.base.read(REGISTRY)), headR = registryRows(x.head.read(REGISTRY));
  // a merge-base row the branch moved (same text, other numbers) is not the base's claim on the old slots
  const shape = (l: string) => l.replace(/\d+/g, '#'), headShapes = new Set([...headR.fixes.keys()].map(shape));
  const moved = (k: string) => mbR.fixes.has(k) && headShapes.has(shape(k));
  const baseFix = [...baseR.fixes].filter(([k]) => !headR.fixes.has(k) && !moved(k)), baseNat = [...baseR.native].filter(([k]) => !headR.native.has(k));
  // a row whose slots or version the merge base already had is an edit of that row (status text), not a new claim
  const mbSlots = new Set([...mbR.fixes.values()].map(([a, b]) => `${a}-${b}`)), mbVers = new Set(mbR.native.values());
  const oldFix = (line: string, a: number, b: number) => mbR.fixes.has(line) || mbSlots.has(`${a}-${b}`);
  const oldNat = (line: string, v: number) => mbR.native.has(line) || mbVers.has(v);
  for (const [line, [a, b]] of headR.fixes) {
    if (oldFix(line, a, b)) continue;
    const hit = baseFix.find(([, [c, d]]) => a <= d && c <= b)?.[0] ?? otherRes.find(r => r.kind === 'fixes' && a <= r.to && r.from <= b)?.id;
    if (hit) bad('registry', `ts3fixes slots ${a}-${b}: ${x.baseName} already uses them (${hit.slice(0, 70)}); reserve again with tools/registry.ts`);
    else ok('registry', `ts3fixes slots ${a}-${b} are free`);
  }
  for (const [line, v] of headR.native) {
    if (oldNat(line, v)) continue;
    const hit = baseNat.find(([, w]) => w === v)?.[0] ?? otherRes.find(r => r.kind === 'native' && r.version === v)?.id;
    if (hit) bad('registry', `ts3native counters v${v}: ${x.baseName} already has it (${hit.slice(0, 70)}); reserve again with tools/registry.ts`);
    else ok('registry', `ts3native counters v${v} is free`);
  }
  // ts3native version string: a bump that the base already passed, and versions the branch's added lines name
  const vMb = nativeVersion(x.mb.read(NATIVE_CPP)), vBase = nativeVersion(x.base.read(NATIVE_CPP)), vHead = nativeVersion(x.head.read(NATIVE_CPP));
  if (vMb && vBase && vHead) {
    const bumped = cmpVer(vHead, vMb) !== 0;
    if (bumped && cmpVer(vHead, vBase) <= 0 && !x.ranges) bad('version', `TS3NATIVE_VERSION ${vstr(vHead)}: ${x.baseName} is already at ${vstr(vBase)}; use ${vBase[0]}.${vBase[1]}.${vBase[2] + 1}`);
    else if (bumped) ok('version', `TS3NATIVE_VERSION ${vstr(vHead)} is past ${x.baseName}'s ${vstr(vBase)}`);
    const named = new Map<string, string>();
    for (const [f, lines] of x.headDiff) for (const l of lines) for (const m of l.matchAll(/\b(\d+)\.(\d+)\.(\d+)\b/g)) {
      const v = [+m[1], +m[2], +m[3]];
      if (v[0] === vBase[0] && v[1] === vBase[1] && cmpVer(v, vMb) > 0 && cmpVer(v, vBase) <= 0 && !named.has(vstr(v))) named.set(vstr(v), f);
    }
    for (const [v, f] of named) bad('version', `${f} names ts3native ${v}, which ${x.baseName} has used since this branch started (now ${vstr(vBase)})`);
  }
  if (x.ranges) {
    // each kind is a list of blocks (CONTRIB); "next free" is past the highest number in them, a run never straddles a block end
    const { ledger: lr, fixes: fxr, nativeV: v0 } = CONTRIB, dr = docRanges(x.author), byAuthor = dr !== CONTRIB.doc ? ` --author ${x.author}` : '';
    const note = (k: string) => `outside the contributor range (docs/registry.md "Contributor ranges"); ${k}`;
    const free = (n: number, s: string) => n < 0 ? 'none left (ranges full; ask the maintainers)' : s;
    // docs
    let nd = Math.max(dr[0][0] - 1, ...[...baseNums.keys(), ...newDocs.map(p => docNum(p)!), ...x.openClaims.keys()].filter(n => inRanges(n, dr)));
    for (const p of newDocs.sort()) { const n = docNum(p)!; if (!inRanges(n, dr)) { nd = contribFrom(dr, nd); bad('range', `${p}: ${n} is ${note(`next free: ${free(nd, `${nd} (node tools/registry.ts reserve --contributor doc${byAuthor} --for <topic>)`)}`)}`); } }
    // docs/51
    let nl = Math.max(lr[0][0] - 1, ...[...baseL.keys(), ...headL.keys(), ...baseRes.filter(r => r.kind === 'ledger').map(r => r.to)].filter(n => inRanges(n, lr)));
    for (const [n, title] of headL) if (!mbL.has(n) && !inRanges(n, lr)) { nl = contribFrom(lr, nl); bad('range', `docs/51 §${n} "${title.slice(0, 40)}": ${note(`next free: ${free(nl, `§${nl} (reserve --contributor ledger --for <topic>)`)}`)}`); }
    // ts3fixes slots and ts3native counters versions
    const inBlock = ([a, b]: readonly number[]) => fxr.some(([x0, x1]) => a >= x0 && b <= x1); // rows that will move (outside or straddling) do not count
    let lf = Math.max(fxr[0][0] - 1, ...[...baseR.fixes.values(), ...headR.fixes.values(), ...baseRes.filter(r => r.kind === 'fixes').map(r => [r.from, r.to] as [number, number])].filter(inBlock).map(([, b]) => b));
    for (const [line, [a, b]] of headR.fixes) if (!oldFix(line, a, b) && !inBlock([a, b])) {
      const nf = contribFrom(fxr, lf, b - a + 1);
      bad('range', `ts3fixes slots ${a}-${b}: ${note(`next free: ${free(nf, `${nf}-${nf + b - a} (reserve --contributor fixes <n> --by <who> --what <text>)`)}`)}`);
      if (nf >= 0) lf = nf + b - a;
    }
    let nv = Math.max(v0, ...[...baseR.native.values(), ...headR.native.values(), ...baseRes.filter(r => r.kind === 'native').map(r => r.version!)].filter(v => v >= v0).map(v => v + 1));
    for (const [line, v] of headR.native) if (!oldNat(line, v) && v < v0) bad('range', `ts3native counters v${v}: ${note(`next free: v${nv++} (reserve --contributor native <n> --by <who> --what <text>)`)}`);
    // ts3native version string: maintainers assign it at merge
    const a = nativeVersion(x.mb.read(NATIVE_CPP)), b = nativeVersion(x.head.read(NATIVE_CPP));
    if (a && b && cmpVer(a, b) !== 0) bad('range', `TS3NATIVE_VERSION changed (${vstr(a)} -> ${vstr(b)}): maintainers assign ts3native versions at merge; keep the define as on ${x.baseName} and write "next version" in docs and changelog`);
  }
  // files
  if (x.conflicts.length) bad('conflict', `rebase conflicts with ${x.baseName}: ${x.conflicts.join(', ')}`);
  const clean = x.bothChanged.filter(f => !x.conflicts.includes(f));
  if (clean.length) ok('conflict', `both sides changed, merges cleanly: ${clean.join(', ')}`);
  // regexCases no run checks (fixes-require.ts), in repros.json and the queues the branch changes: old queues keep unused
  // queue-level cases (docs/handoff/regexcases-gap-1204.md), so only changed ones are held to the rule
  for (const p of x.headDiff.keys()) {
    if (!isCaseFile(p)) continue;
    const queue = isQueue(p);
    let j: unknown;
    try { j = JSON.parse(x.head.read(p) ?? ''); } catch { continue; } // deleted, or bad JSON: queue.ts and the self-checks say so
    for (const e of queue ? queueRegexGaps(p.split('/').pop()!, j) : reproRegexErrors(j as any[])) bad('check', `regexCases: ${e}`);
  }
  return out;
}

// --- git plumbing ---
// 512 MiB: a diff against a base with another history is ~360 MB (spawnSync ENOBUFS); V8 strings end just above this
const MAX_OUT = 1 << 29;
const run = (cmd: string, args: string[], cwd: string) => execFileSync(cmd, args, { windowsHide: true, cwd, encoding: 'utf8', maxBuffer: MAX_OUT, stdio: ['ignore', 'pipe', 'pipe'] });
// File texts at ref from one `git cat-file --batch` (null = missing): one `git show` per file is ~200 ms on Windows.
export function batchRead(cwd: string, ref: string, paths: string[]): (string | null)[] {
  if (!paths.length) return [];
  const b = execFileSync('git', ['cat-file', '--batch'], { windowsHide: true, cwd, input: paths.map(p => `${ref}:${p}\n`).join(''), maxBuffer: MAX_OUT, stdio: ['pipe', 'pipe', 'pipe'] });
  let at = 0;
  return paths.map(() => {
    const nl = b.indexOf(10, at), head = b.toString('utf8', at, nl);
    at = nl + 1;
    if (head.endsWith(' missing')) return null;
    const [, type, size] = head.split(' '), text = type === 'blob' ? b.toString('utf8', at, at + +size) : null;
    at += +size + 1;
    return text;
  });
}
function tree(cwd: string, ref: string, preload: string[] = []): Tree {
  const texts = batchRead(cwd, ref, preload), cache = new Map(preload.map((p, i) => [p, texts[i]]));
  return {
    read: p => { if (!cache.has(p)) cache.set(p, batchRead(cwd, ref, [p])[0]); return cache.get(p)!; },
    docs: run('git', ['ls-tree', '--name-only', ref, 'docs/'], cwd).split('\n').filter(Boolean),
  };
}
function addedLines(diff: string) {
  const m = new Map<string, string[]>();
  let file = '';
  for (const l of diff.split('\n')) {
    if (l.startsWith('+++ ')) { file = l.slice(4).replace(/^b\//, ''); m.set(file, []); }
    else if (l.startsWith('+') && file) m.get(file)!.push(l.slice(1));
  }
  return m;
}
export function gather(cwd: string, baseRef: string, headRef: string, claims: Map<number, number[]>): Input {
  const mbRef = run('git', ['merge-base', baseRef, headRef], cwd).trim();
  const status = run('git', ['diff', '--name-status', '-M', mbRef, headRef], cwd).split('\n').filter(Boolean).map(l => l.split('\t'));
  const headAdded = status.filter(s => s[0] === 'A' || s[0].startsWith('R')).map(s => s[s.length - 1]);
  const headFiles = new Set(status.map(s => s[s.length - 1]));
  const baseFiles = run('git', ['diff', '--name-only', mbRef, baseRef], cwd).split('\n').filter(Boolean);
  const mt = spawnSync('git', ['merge-tree', '--write-tree', '--name-only', '--no-messages', baseRef, headRef], { windowsHide: true, cwd, encoding: 'utf8', maxBuffer: MAX_OUT });
  const conflicts = mt.status === 1 ? mt.stdout.split('\n').slice(1).filter(Boolean) : [];
  if (mt.status !== 0 && mt.status !== 1) throw new Error(`git merge-tree failed (needs git 2.38+): ${mt.stderr.trim()}`);
  const headDiff = addedLines(run('git', ['diff', '-U0', mbRef, headRef], cwd));
  const fixed = [LEDGER, RES, REGISTRY, NATIVE_CPP]; // what analyze() reads on every side; head also its changed queues
  return {
    mb: tree(cwd, mbRef, fixed), base: tree(cwd, baseRef, fixed), head: tree(cwd, headRef, [...fixed, ...[...headDiff.keys()].filter(isCaseFile)]), headAdded,
    headDiff,
    conflicts, bothChanged: baseFiles.filter(f => headFiles.has(f)), openClaims: claims, baseName: baseRef,
  };
}

// New doc numbers other open PRs add (gh): number -> PR numbers. null when gh is not there.
// --author, else the PR's author (--pr), else the gh user; undefined without gh (shared contributor blocks then)
function author(cwd: string, repo: string | undefined, pr: number | undefined): string | undefined {
  try { return ghDev(pr ? ['pr', 'view', String(pr), '--json', 'author', '-q', '.author.login', ...(repo ? ['-R', repo] : [])] : ['api', 'user', '-q', '.login'], { cwd, stdio: ['ignore', 'pipe', 'pipe'] }).trim() || undefined; } catch { return undefined; }
}

function openClaims(cwd: string, repo: string | undefined, self: number | undefined, baseDocs: string[]) {
  try {
    const prs = JSON.parse(ghDev(['pr', 'list', '--state', 'open', '--limit', '200', '--json', 'number,files', ...(repo ? ['-R', repo] : [])], { cwd, maxBuffer: 256 << 20, stdio: ['ignore', 'pipe', 'pipe'] }));
    const m = new Map<number, number[]>();
    for (const p of prs) if (p.number !== self) for (const f of p.files ?? []) {
      const n = docNum(f.path);
      if (n !== null && !baseDocs.includes(f.path)) m.set(n, [...new Set([...(m.get(n) ?? []), p.number])]);
    }
    return m;
  } catch { return null; }
}

// check-docs-code, the self-checks of changed scripts (selftest-all.ts --only) and the log-sink check of changed queues
// (harness/log-sinks.ts: a logRequire rule on a line that never reaches ts3native.log; its count over all queues is report only), in dir
function checks(dir: string, changed: string[]): Finding[] {
  const out: Finding[] = [];
  const node = (args: string[]) => spawnSync(process.execPath, args, { windowsHide: true, cwd: dir, encoding: 'utf8', timeout: 600_000 });
  const d = node(['tools/check-docs-code.ts']);
  out.push({ kind: 'check', problem: d.status !== 0, text: `check-docs-code: ${d.status === 0 ? 'ok' : 'FAILED: ' + (d.stdout + d.stderr).trim().split('\n').slice(-3).join(' | ')}` });
  const scripts = changed.filter(f => /^(tools|mods)\/.*\.(ts|mts|cts|js|mjs|cjs)$/.test(f));
  if (scripts.length) {
    const s = node(['tools/selftest-all.ts', ...scripts.flatMap(f => ['--only', f])]);
    const fails = (s.stdout + s.stderr).split('\n').filter(l => /\b(FAIL|TIMEOUT|UNLISTED|compile error|no self-check)\b/i.test(l) && !/^self-checks: \d+ PASS/.test(l));
    out.push({ kind: 'check', problem: s.status !== 0, text: `self-checks of ${scripts.length} changed script(s): ${s.status === 0 ? 'ok' : 'FAILED: ' + (fails.slice(0, 3).join(' | ') || (s.stdout + s.stderr).trim().split('\n').slice(-2).join(' | '))}` });
  }
  const queues = changed.filter(isQueue);
  const ls = node(['tools/harness/log-sinks.ts', ...queues]), lsOut = (ls.stdout + ls.stderr).trim().split('\n');
  out.push({ kind: 'check', problem: ls.status !== 0, text: `log sinks of ${queues.length} changed queue(s): ${ls.status === 0 ? 'ok' : 'FAILED: ' + (lsOut.filter(l => l.startsWith('PROBLEM')).slice(0, 3).join(' | ') || lsOut.slice(-2).join(' | '))}` });
  const allQ = lsOut.filter(l => /all queues/.test(l)).pop();
  if (allQ) out.push({ kind: 'note', problem: false, show: true, text: allQ });
  return out;
}

function report(head: string, x: Input | null, f: Finding[], all: boolean) {
  const probs = f.filter(i => i.problem);
  console.log(`pr-preflight: ${head} vs ${x?.baseName ?? '?'}: ${probs.length ? `${probs.length} problem${probs.length > 1 ? 's' : ''}` : 'no problems'}`);
  for (const i of f) if (i.problem || all || i.show) console.log(`  ${i.problem ? '' : 'ok: '}${i.kind}: ${i.text}`);
  const kinds = [...new Set(probs.map(i => i.kind))];
  console.log(`needs review: ${probs.length ? `${probs.length} item${probs.length > 1 ? 's' : ''} (${kinds.join(', ')})` : 'none'}`);
}

// the remote named by --base; a base like refs/public/main names none, so fall back to GitHub's URL (a checkout can have no remotes)
function fetchSource(base: string, remotes: string[], repo = 'rodneypantonial/sims3-modernization') {
  const remote = base.includes('/') ? base.split('/')[0] : 'origin';
  return remotes.includes(remote) ? remote : `https://github.com/${repo}.git`;
}

async function selfCheck() {
  cleanGitEnv();
  let n = 0;
  const t = (c: unknown, m: string) => { console.assert(c, m); if (!c) process.exitCode = 1; n++; };
  t(fetchSource('origin/main', ['origin']) === 'origin', 'remote named by the base');
  t(fetchSource('main', ['origin']) === 'origin', 'bare base uses origin');
  t(fetchSource('refs/public/main', [''], 'o/r') === 'https://github.com/o/r.git', 'no such remote: fetch from the repo URL');
  // a throwaway repo: base and branch both start at mb
  const dir = mkdtempSync(join(tmpdir(), 'pr-preflight-'));
  const g = (...a: string[]) => run('git', a, dir);
  const put = (files: Record<string, string>) => { for (const [p, s] of Object.entries(files)) { mkdirSync(dirname(join(dir, p)), { recursive: true }); writeFileSync(join(dir, p), s); } };
  const reg = (fix: string[], nat: string[]) => `# Registry\n\n${FIX_HEAD} (x)\n\n| Slots | Owner | Meaning |\n|---|---|---|\n${fix.join('\n')}\n\n${NAT_HEAD}x)\n\n| Version | Owner | Fields | Meaning |\n|---|---|---|---|\n${nat.join('\n')}\n`;
  try {
    g('init', '-q', '-b', 'main'); g('config', 'user.email', 't@example.invalid'); g('config', 'user.name', 't'); g('config', 'core.autocrlf', 'false');
    put({
      'docs/10-a.md': '# a\n', 'docs/11-b.md': '# b\n', [LEDGER]: '# L\n\n## 1. one\n\n## 2. two\n',
      [REGISTRY]: reg(['| 0-3 | a | x |'], ['| v1 | a | 0x0000-0x0010 | x |']), [RES]: '{"reservations":[]}\n',
      [NATIVE_CPP]: '#define TS3NATIVE_VERSION "0.36.10"\n', 'CLAUDE.md': '- docs/10\n', 'shared.txt': 'one\ntwo\nthree\n',
    });
    g('add', '-A'); g('commit', '-qm', 'mb');
    g('checkout', '-qb', 'branch');
    put({
      'docs/12-mine.md': '# mine\n', 'docs/13-other.md': '# other\n', [LEDGER]: '# L\n\n## 1. one\n\n## 2. two\n\n## 3. mine\n',
      [REGISTRY]: reg(['| 0-3 | a | x |', '| 4-5 | me | y |'], ['| v1 | a | 0x0000-0x0010 | x |', '| v2 | me | 0x0014-0x0020 | y |']),
      [NATIVE_CPP]: '#define TS3NATIVE_VERSION "0.36.11"\n', 'CLAUDE.md': '- docs/10\n- docs/12 mine (ts3native 0.36.11)\n', 'shared.txt': 'one\nMINE\nthree\n',
    });
    g('add', '-A'); g('commit', '-qm', 'branch');
    g('checkout', '-q', 'main');
    put({
      'docs/12-theirs.md': '# theirs\n', [LEDGER]: '# L\n\n## 1. one\n\n## 2. two\n\n## 3. theirs\n',
      [REGISTRY]: reg(['| 0-3 | a | x |', '| 4-6 | them | z |'], ['| v1 | a | 0x0000-0x0010 | x |', '| v2 | them | 0x0014-0x0030 | z |']),
      [NATIVE_CPP]: '#define TS3NATIVE_VERSION "0.36.12"\n', 'shared.txt': 'one\nTHEIRS\nthree\n',
    });
    g('add', '-A'); g('commit', '-qm', 'base');
    put({ 'b/u.txt': 'é✨\nno newline', 'b/e.txt': '' }); g('add', '-A'); g('commit', '-qm', 'batch');
    t(JSON.stringify(batchRead(dir, 'HEAD', ['b/u.txt', 'b/none', 'b/e.txt', 'b', 'shared.txt'])) === JSON.stringify(['é✨\nno newline', null, '', null, 'one\nTHEIRS\nthree\n']), 'batch reader: multibyte, missing, empty, directory, order');
    t(batchRead(dir, 'HEAD', []).length === 0 && batchRead(dir, 'nope', ['shared.txt'])[0] === null, 'batch reader: no paths, unknown ref');
    g('reset', '-q', '--hard', 'HEAD~1');
    const x = gather(dir, 'main', 'branch', new Map([[52, [99]]]));
    const f = analyze(x), has = (k: Kind, s: string) => f.some(i => i.problem && i.kind === k && i.text.includes(s));
    t(has('doc', 'docs/12-mine.md: 12 is taken on main by docs/12-theirs.md; next free: 53'), 'doc 12 clash, next free past the base max (51) skips 52 (open PR)');
    t(f.some(i => !i.problem && i.text.startsWith('docs/13-other.md')), 'doc 13 free');
    t(has('index', 'CLAUDE.md: an added line names docs/12; make it docs/53'), 'index line');
    t(has('ledger', '§3 "mine": main has §3 "theirs"; next free: §4'), 'ledger clash');
    t(has('registry', 'ts3fixes slots 4-5: main already uses them'), 'fixes slots');
    t(has('registry', 'ts3native counters v2: main already has it'), 'native version');
    const rows = (...r: string[]) => ({ read: (p: string) => (p === REGISTRY ? reg(r, []) : null), docs: [] });
    const lane = rows('| 8-9 | lane `fixes-8` | walks |'), mvd = analyze({ ...x, mb: lane, base: lane, head: rows('| 8-10 | far | takes |', '| 20-21 | lane `fixes-20` | walks |') });
    t(!mvd.some(i => i.problem && i.kind === 'registry'), 'moved row frees its old slots');
    // reservations: ledger 3 (the branch's new section) held on the base; `twin` shares its timestamp
    const rv = (id: string, from: number, what: string, to = from) => ({ id, kind: 'ledger', from, to, what, at: 'T' }), three = rv('ledger-3', 3, 'three'), twin = rv('ledger-7', 7, 'seven');
    const held = (b: object[], h: object[]) => { const w = (s: Side, r: object[]): Side => ({ ...s, read: p => (p === RES ? JSON.stringify({ reservations: r }) : p === LEDGER && s === x.base ? x.mb.read(p) : s.read(p)) });
      return analyze({ ...x, base: w(x.base, b), head: w(x.head, h) }).some(i => i.problem && i.kind === 'ledger' && i.text.includes('§3: reserved on main by ledger-3')); };
    t(held([three, twin], [twin]), 'reservation: a base reservation with the same timestamp is not the moved one');
    t(!held([three, twin], [twin, rv('ledger-8', 8, 'three')]), 'reservation: moved to a new id frees the old number');
    t(held([three], [rv('ledger-8', 8, 'other')]) && held([three], [rv('ledger-8', 8, 'three', 9)]), 'reservation: other text or block size is not a move');
    t(has('version', 'TS3NATIVE_VERSION 0.36.11: main is already at 0.36.12; use 0.36.13'), 'version bump behind');
    t(has('version', 'CLAUDE.md names ts3native 0.36.11'), 'version named in docs');
    t(has('conflict', 'shared.txt') && has('conflict', LEDGER), 'merge-tree conflicts');
    t(x.headAdded.includes('docs/12-mine.md') && x.bothChanged.includes(NATIVE_CPP), 'gather lists');
    // contributor ranges: branch adds doc 12, ledger 3, slots 4-5, v2 and bumps the version: all outside; `clean` below stays free
    const fr = analyze({ ...x, ranges: true }), hr = (s: string) => fr.some(i => i.problem && i.kind === 'range' && i.text.includes(s));
    t(hr('docs/12-mine.md: 12 is outside the contributor range') && hr('next free: 500 ('), 'range: doc 12 outside, next free 500');
    t(hr('docs/51 §3 "mine"') && hr('next free: §900'), 'range: ledger 3 outside, next free 900');
    t(hr('ts3fixes slots 4-5') && hr('next free: 2000-2001'), 'range: slots 4-5 outside, next free 2000-2001');
    t(hr('ts3native counters v2') && hr('next free: v900'), 'range: counters v2 outside, next free v900');
    t(hr('TS3NATIVE_VERSION changed (0.36.10 -> 0.36.11): maintainers assign') && !fr.some(i => i.kind === 'version' && i.text.includes('is already at')), 'range: version change flagged, behind-base rule off');
    // same numbers inside the ranges: no range problem, and the next free skips what the base already uses in range
    g('checkout', '-qb', 'inrange', 'main');
    put({ 'docs/500-x.md': '# x\n', 'docs/501-y.md': '# y\n', [LEDGER]: '# L\n\n## 1. one\n\n## 2. two\n\n## 3. theirs\n\n## 900. c\n', [REGISTRY]: reg(['| 0-3 | a | x |', '| 4-6 | them | z |', '| 2000-2004 | c | c |'], ['| v1 | a | 0x0000-0x0010 | x |', '| v2 | them | 0x0014-0x0030 | z |', '| v900 | c | 0x0034-0x0040 | c |']) });
    g('add', '-A'); g('commit', '-qm', 'inrange');
    const ir = analyze({ ...gather(dir, 'main', 'inrange', new Map()), ranges: true });
    t(!ir.some(i => i.problem && i.kind === 'range'), 'range: numbers inside the contributor ranges are fine');
    g('checkout', '-qb', 'outrange', 'inrange'); put({ 'docs/20-z.md': '# z\n' }); g('add', '-A'); g('commit', '-qm', 'out');
    const orr = analyze({ ...gather(dir, 'main', 'outrange', new Map()), ranges: true });
    t(orr.some(i => i.problem && i.text.includes('docs/20-z.md: 20 is outside') && i.text.includes('next free: 502')), 'range: next free doc skips 500-501 the branch uses');
    // second/third blocks: doc 700 is in range; slots 2798-2801 straddle 2799/2800 and are flagged; next free 2005-2008 (past the highest in-block row 2004)
    g('checkout', '-qb', 'blocks', 'inrange');
    put({ 'docs/700-w.md': '# w\n', [REGISTRY]: reg(['| 0-3 | a | x |', '| 4-6 | them | z |', '| 2000-2004 | c | c |', '| 2798-2801 | c | s |'], ['| v1 | a | 0x0000-0x0010 | x |', '| v2 | them | 0x0014-0x0030 | z |', '| v900 | c | 0x0034-0x0040 | c |']) });
    g('add', '-A'); g('commit', '-qm', 'blocks');
    const br = analyze({ ...gather(dir, 'main', 'blocks', new Map()), ranges: true }), brr = br.filter(i => i.problem && i.kind === 'range');
    t(!brr.some(i => i.text.includes('docs/700')) && brr.some(i => i.text.includes('ts3fixes slots 2798-2801') && i.text.includes('next free: 2005-2008')), 'range: doc 700 fine, slots straddling 2799/2800 flagged, next free 2005-2008');
    // per-author block: alexvixell35-stack takes docs 900-999 and 2000-2999 only, so 500/501/700 are outside for him
    const ar = analyze({ ...gather(dir, 'main', 'blocks', new Map()), ranges: true, author: 'alexvixell35-stack' });
    t(ar.some(i => i.problem && i.kind === 'range' && i.text.includes('docs/500-x.md: 500 is outside') && i.text.includes('next free: 900 (') && i.text.includes('--author alexvixell35-stack')), 'range: author alexvixell35-stack, doc 500 outside, next free 900');
    // no clash: the branch rebased on main
    g('checkout', '-qb', 'clean', 'main'); put({ 'docs/13-ok.md': '# ok\n' }); g('add', '-A'); g('commit', '-qm', 'ok');
    const clean = gather(dir, 'main', 'clean', new Map()), f2 = analyze(clean);
    t(!f2.some(i => i.problem) && f2.some(i => i.text.startsWith('docs/13-ok.md: 13 is free')), 'clean branch has no problems');
    const f4 = analyze({ ...clean, openClaims: new Map([[13, [77]]]) });
    t(f4.some(i => i.problem && i.text.includes('open PR #77 also adds docs/13')), 'open PR claim on the same number');
    // a status edit of rows main already has (same slots, same version) is not a claim, in or out of the ranges
    g('checkout', '-qb', 'edit', 'main');
    put({ [REGISTRY]: reg(['| 0-3 | a | x, now run |', '| 4-6 | them | z |'], ['| v1 | a | 0x0000-0x0010 | x, now run |', '| v2 | them | 0x0014-0x0030 | z |']) });
    g('add', '-A'); g('commit', '-qm', 'edit');
    const fe = analyze({ ...gather(dir, 'main', 'edit', new Map()), ranges: true });
    t(!fe.some(i => i.problem && (i.kind === 'registry' || i.kind === 'range')), 'registry row status edit is not a new claim');
    // two new docs with one number in the same branch
    const f3 = analyze({ ...clean, headAdded: ['docs/13-x.md', 'docs/13-y.md'] });
    t(f3.some(i => i.problem && i.text.includes("taken by this branch's docs/13-x.md")), 'same number twice in a branch');
    // regexCases no run checks, in a changed queue and repros.json; an unchanged queue is not read
    const ab = { match: ['a'], noMatch: ['b'] }, files: Record<string, string> = {
      'tools/harness/queues/q.json': JSON.stringify({ regexCases: { a: ab, z: ab }, jobs: [{ id: 'j', logRequire: { a: 1 } }] }),
      'tools/harness/repros.json': JSON.stringify([{ id: 'r', regexCases: { a: ab }, steps: [], cleanup: [{ cmd: 'c', mustMatch: 'a' }] }]),
      'tools/harness/queues/old.json': JSON.stringify({ regexCases: { z: ab }, jobs: [] }),
    };
    const xr = clean;
    const rc = analyze({ ...xr, headDiff: new Map(Object.keys(files).slice(0, 2).map(p => [p, ['x']])), head: { ...xr.head, read: p => files[p] ?? xr.head.read(p) } })
      .filter(i => i.problem && i.kind === 'check').map(i => i.text);
    t(rc.length === 2 && rc[0] === 'regexCases: q.json: queue regexCases /z/ is no log rule of any job' && rc[1].startsWith('regexCases: r: regexCases /a/ is no mustMatch'), 'regexCases gaps in changed queue / repros.json only');
  } finally { rmSync(dir, { recursive: true, force: true }); }
  console.log(`pr-preflight self-check: ${n} checks${process.exitCode ? ', FAILED' : ', ok'}`);
}

if (process.argv[1]?.endsWith('pr-preflight.ts')) {
  const { values: v } = parseArgs({ options: {
    base: { type: 'string', default: 'origin/main' }, pr: { type: 'string' }, repo: { type: 'string' }, all: { type: 'boolean' }, json: { type: 'boolean' },
    'no-checks': { type: 'boolean' }, 'no-prs': { type: 'boolean' }, maintainer: { type: 'boolean' }, 'self-check': { type: 'boolean' }, author: { type: 'string' },
  } });
  if (v['self-check']) await selfCheck();
  else {
    const cwd = run('git', ['rev-parse', '--show-toplevel'], process.cwd()).trim();
    let headRef = 'HEAD', label = run('git', ['rev-parse', '--abbrev-ref', 'HEAD'], cwd).trim();
    const self = v.pr ? +v.pr : undefined;
    if (v.pr) {  // the PR head from the base's remote (works for forks: GitHub serves pull/<n>/head there)
      const source = fetchSource(v.base!, run('git', ['remote'], cwd).split(/s+/), v.repo);
      run('git', ['fetch', '-q', source, `pull/${v.pr}/head`], cwd);
      headRef = run('git', ['rev-parse', 'FETCH_HEAD'], cwd).trim();
      label = `PR #${v.pr}`;
    }
    label += ` (${run('git', ['rev-parse', '--short', headRef], cwd).trim()})`;
    const baseDocs = tree(cwd, v.base!).docs;
    const claims = v['no-prs'] ? null : openClaims(cwd, v.repo, self, baseDocs);
    const x = { ...gather(cwd, v.base!, headRef, claims ?? new Map()), ranges: !v.maintainer, author: v.author ?? (v.maintainer ? undefined : author(cwd, v.repo, self)) };
    const f = analyze(x);
    if (!v['no-prs'] && !claims) f.push({ kind: 'note', problem: false, text: 'open PRs not checked (gh not available or not logged in)' });
    if (!v.pr && run('git', ['status', '--porcelain'], cwd).trim()) f.push({ kind: 'note', problem: false, text: 'uncommitted changes are not part of this check' });
    if (!v['no-checks']) {
      const changed = [...x.headDiff.keys()];
      let dir = cwd, tmp = '';
      if (headRef !== 'HEAD') { tmp = mkdtempSync(join(tmpdir(), 'pr-preflight-wt-')); run('git', ['worktree', 'add', '-q', '--detach', tmp, headRef], cwd); dir = tmp; }
      try { f.push(...checks(dir, changed)); } finally { if (tmp) run('git', ['worktree', 'remove', '--force', tmp], cwd); }
    }
    if (v.json) console.log(JSON.stringify({ head: label, base: x.baseName, conflicts: x.conflicts, bothChanged: x.bothChanged, findings: f }, null, 2));
    else report(label, x, f, !!v.all);
    if (f.some(i => i.problem)) process.exitCode = 1;
  }
}
