// Fix propagation (docs/377): every queued test line gets every triage fix, by script; an agent only for a merge conflict.
//   node tools/harness/propagate.ts add <branch> --kind game|harness|setup --scope <all|token[,token]> [--commit <c>] [--base <c>] [--note <text>]
//        one row in docs/data/fix-ledger.jsonl (main checkout); triage agents call this instead of hand-propagating
//   node tools/harness/propagate.ts run [--dry-run] [--line <queue-spec|name>] [--no-agent]
//        every waiting queue of a live chain (never a running one, never the main checkout): merge each in-scope ledger fix that
//        is not an ancestor yet, rebuild what the merges touched (native / ts3fixes / ts3agent), register set <line>-p<n> in that
//        worktree's builds.json, repin.ts <set> --queues <line>, queue.ts --dry-run, commit, push to remote dev
//        --line <worktree>:<queue.json> also takes a line whose chain is stopped or not armed (refused while a queue.ts runs in that worktree)
//   node tools/harness/propagate.ts status        line x fix table: merged / pending / conflict / blocked / - (out of scope)
//   node tools/harness/propagate.ts unblock <line> <commit>
//   node tools/harness/propagate.ts --self-test
// Base: a row's `base` (add: fixStart, or --base; refused when it cannot tell) = where the fix was cut. A line that contains it gets a merge; any other line
// gets only base..commit cherry-picked (-x), so a fix cut from master never drags master into a lane. A conflict aborts only that fix; fixes merged
// before it are still built, repinned and committed. A queue whose jobs all carry a pinReason is repinned by text (repin.ts skips it).
// Scope: a fix applies to a line when scope is "all" or a token is part of the queue name or the worktree's branch.
// A release/* branch is the tested product: a fix reaches it only when a token is that branch's full name.
// Conflicts: tools/agent-merge.cjs first, then builds.json (union by name), docs/index.md + *.jsonl (keep both), the
// TS3NATIVE_VERSION define (ours; the rebuild sets it again). Still conflicted: merge --abort, ticket probe-out/propagate/<line>-<fix>.md,
// one headless `claude -p --model sonnet` (PROPAGATE_AGENT_CMD=<script.js> replaces it: node <script> <worktree> <commit> <ticket>),
// skipped above PROPAGATE_USAGE_MAX % (default usageCap(90)) of ~/.claude/usage-latest.json. Two failures on one line x fix = blocked
// (status, chain status line); the queue keeps its pin. chain.ts runs `run --line <spec>` before each waiting queue (TS3_PROPAGATE=0: off).
import assert from 'node:assert/strict';
import { execFileSync, spawnSync } from 'node:child_process';
import { appendFileSync, copyFileSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { basename, dirname, join, relative, resolve } from 'node:path';
import { QUEUE_DIR, readOwners } from './hold.ts';
import { readUsageFile, usageCap } from '../usage-latest.ts';
import { makeSig, type FailSig } from './skip-fixed.ts';
import { dryRunWhy, launchFlags, setOf } from './repin.ts';
import { asiVersion, loadDb, packageTuning, saveDb, sha256, tuningMap, tuningXmlOf, type Build } from '../builds.ts';
import { cleanGitEnv } from '../git-env.ts';

const HERE = import.meta.dirname, ROOT = resolve(HERE, '..', '..');
const MAIN_ROOT = (() => { try { return dirname(execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { windowsHide: true, cwd: ROOT, encoding: 'utf8', timeout: 15000 }).trim()); } catch { return ROOT; } })();
const LEDGER = process.env.PROPAGATE_LEDGER ?? join(MAIN_ROOT, 'docs', 'data', 'fix-ledger.jsonl'); // PROPAGATE_LEDGER: another ledger (dry runs from a branch)
const PDIR = join(dirname(QUEUE_DIR), 'propagate');
const stamp = () => new Date().toISOString().slice(0, 19);

export type Fix = { at: string; branch: string; commit: string; kind: 'game' | 'harness' | 'setup'; scope: string; note?: string; dead?: boolean; base?: string; fixed?: FailSig[] };
export type Line = { key: string; name: string; cwd: string; queue: string; spec: string; chain: string };
export type LineState = { lastGood?: string; set?: string; building?: boolean; fails: Record<string, number>; blocked: Record<string, string>; last?: string };
export type PState = { lines: Record<string, LineState> };
export type Needs = { native: boolean; ini: boolean; fixes: boolean; agent: boolean };
export type Opts = { pdir: string; dryRun?: boolean; noAgent?: boolean; log: (m: string) => void;
  build?: (l: Line, needs: Needs, pins: Record<string, string[]>) => { set: string; built: string[] } | undefined; repin?: (l: Line, set: string) => void; push?: (l: Line, branch: string) => string };

const git = (cwd: string, ...a: string[]) => execFileSync('git', a, { cwd, encoding: 'utf8', windowsHide: true, timeout: 300000, stdio: ['ignore', 'pipe', 'pipe'] }).trim();
const tryGit = (cwd: string, ...a: string[]) => { const r = spawnSync('git', a, { cwd, encoding: 'utf8', windowsHide: true, timeout: 300000 }); return { ok: r.status === 0, out: `${r.stdout ?? ''}${r.stderr ?? ''}`.trim() }; };
const isAncestor = (cwd: string, c: string) => tryGit(cwd, 'merge-base', '--is-ancestor', c, 'HEAD').ok;
const gitDir = (cwd: string) => git(cwd, 'rev-parse', '--absolute-git-dir');
const merging = (cwd: string) => existsSync(join(gitDir(cwd), 'MERGE_HEAD')) || existsSync(join(gitDir(cwd), 'CHERRY_PICK_HEAD')); // a merge or a cherry-pick stopped on a conflict
const abortOp = (cwd: string) => { if (existsSync(join(gitDir(cwd), 'CHERRY_PICK_HEAD'))) tryGit(cwd, 'cherry-pick', '--abort'); else if (existsSync(join(gitDir(cwd), 'MERGE_HEAD'))) tryGit(cwd, 'merge', '--abort'); };
const conflicted = (cwd: string) => git(cwd, 'diff', '--name-only', '--diff-filter=U').split('\n').filter(Boolean);
const alive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e: any) { return e.code === 'EPERM'; } };
const short = (c: string) => c.slice(0, 9);
const trailers = () => 'Assisted with AI';   // no tool trailers in commit messages (Rodney 2026-12-16)

export const readLedger = (f = LEDGER): Fix[] => existsSync(f) ? readFileSync(f, 'utf8').split('\n').filter(l => l.trim()).map(l => JSON.parse(l)) : [];
// mutant: ["a release line takes every fix", "branch.startsWith('release/') ? s === branch : ", ""]
// scope grammar: "all" or comma tokens [A-Za-z0-9._/-]+; text after a ";" is a comment ("all; tools and hooks only" = all, it used to match nothing)
// hand-written triage rows have no scope (many no commit either): no tokens = in no line's scope, so never merged
export const scopeTokens = (scope = '') => scope.split(';')[0].split(',').map(s => s.trim()).filter(Boolean);
export const scopeError = (scope: string): string => { const t = scopeTokens(scope); return !t.length ? 'scope is empty' : t.every(x => /^[A-Za-z0-9._\/-]+$/.test(x)) ? '' : `scope "${scope}": tokens must be "all" or [A-Za-z0-9._/-]+ separated by commas (free text goes after a ";")`; };
export const isSha = (c: string) => /^[0-9a-f]{7,40}$/i.test(c);
// ledger rows whose commit is not a sha (the old "pending"): they can never propagate; test-audit.ts warns while one is older than `hours`; `dead: true` rows are skipped
export const pendingRows = (fixes: Fix[], now = Date.now(), hours = 2) => fixes.filter(f => !f.dead && !isSha(f.commit) && now - Date.parse(f.at) > hours * 3600e3);
export const inScope = (fix: Fix, l: { name: string }, branch = '') => scopeTokens(fix.scope).map(s => s.trim()).filter(Boolean).some(s => branch.startsWith('release/') ? s === branch : s === 'all' || l.name.includes(s) || branch.includes(s));
const loadState = (pdir: string): PState => { try { return JSON.parse(readFileSync(join(pdir, 'state.json'), 'utf8')); } catch { return { lines: {} }; } };
const saveState = (pdir: string, s: PState) => { mkdirSync(pdir, { recursive: true }); writeFileSync(join(pdir, 'state.json'), JSON.stringify(s, null, 1)); };
const lineState = (s: PState, key: string) => (s.lines[key] ??= { fails: {}, blocked: {} });

// a line's queue is relative to its worktree (git paths, join): a chain spec may give it as a full path
const relQueue = (cwd: string, queue: string) => relative(cwd, resolve(cwd, queue)).replace(/\\/g, '/');

// waiting queues of live chains; a line sharing a worktree with a running queue, or living in the main checkout, is never touched
export function listLines(queueDir: string, mainRoot: string, isAlive = alive, owners = readOwners(queueDir)): { lines: Line[]; skipped: string[]; running: Set<string> } {
  const lines = new Map<string, Line>(), running = new Set<string>(), skipped: string[] = [];
  const chains = existsSync(queueDir) ? readdirSync(queueDir).filter(f => /^chain-.+\.json$/.test(f)) : [];
  const states = chains.map(f => { try { return JSON.parse(readFileSync(join(queueDir, f), 'utf8')); } catch { return null; } }).filter(s => s && !s.ended && !s.stopped && isAlive(s.pid));
  for (const s of states) for (const q of s.queues) if (q.status === 'run') running.add(resolve(q.cwd).toLowerCase());
  for (const [pid, owner] of owners) if (isAlive(pid)) running.add(resolve(owner).toLowerCase()); // queue.ts outside any chain too
  for (const s of states) for (const q of s.queues) {
    if (q.status !== 'wait') continue;
    const cwd = resolve(q.cwd), queue = relQueue(cwd, q.queue), name = basename(queue).replace(/\.json$/i, ''), key = `${cwd}|${queue}`;
    if (cwd.toLowerCase() === resolve(mainRoot).toLowerCase()) { skipped.push(`${name}: runs from the main checkout (propagate by hand)`); continue; }
    if (running.has(cwd.toLowerCase())) { skipped.push(`${name}: a queue runs in ${cwd} now`); continue; }
    lines.set(key, { key, name, cwd, queue, spec: q.spec, chain: s.name });
  }
  return { lines: [...lines.values()], skipped, running };
}

// --line <worktree>:<queue.json> of a stopped or never-armed chain: the line by its spec, unless a queue runs in that worktree (string = refusal)
export function standaloneLine(spec: string, mainRoot: string, running: Set<string>): Line | string {
  const m = /^(.+):([^:]+\.json)$/i.exec(spec);
  if (!m) return 'not a <worktree>:<queue.json> spec';
  const cwd = resolve(m[1]), queue = relQueue(cwd, m[2]), name = basename(queue).replace(/\.json$/i, '');
  if (cwd.toLowerCase() === resolve(mainRoot).toLowerCase()) return `${name}: runs from the main checkout (propagate by hand)`;
  if (running.has(cwd.toLowerCase())) return `${name}: a queue runs in ${cwd} now`;
  if (!existsSync(join(cwd, queue))) return `${name}: no ${queue} in ${cwd}`;
  return { key: `${cwd}|${queue}`, name, cwd, queue, spec, chain: '(no live chain)' };
}

// one conflicted text: every hunk resolved by `pick` (ours, theirs lines) -> lines, or null when one hunk is not
export function resolveHunks(text: string, pick: (a: string[], b: string[]) => string[] | null): string | null {
  const eol = text.includes('\r\n') ? '\r\n' : '\n', L = text.split(/\r?\n/), out: string[] = [];
  for (let i = 0; i < L.length; i++) {
    if (!L[i].startsWith('<<<<<<< ')) { out.push(L[i]); continue; }
    const a: string[] = [], b: string[] = []; let side = a;
    for (i++; i < L.length && !L[i].startsWith('>>>>>>> '); i++) {
      if (L[i].startsWith('||||||| ')) side = [] as string[]; else if (L[i] === '=======') side = b; else side.push(L[i]);
    }
    const r = pick(a, b); if (!r) return null; out.push(...r);
  }
  return out.join(eol);
}
export const unionPick = (a: string[], b: string[]) => [...a, ...b.filter(l => !a.includes(l))];
const VER_LINE = /TS3NATIVE_VERSION|^\s*\/\/ was "|^\s*$/;
export const versionPick = (a: string[], b: string[]) => [...a, ...b].every(l => VER_LINE.test(l)) ? a : null;

// the known conflict kinds after agent-merge.cjs; returns the files still conflicted
export function autoResolve(cwd: string, log: (m: string) => void): string[] {
  const am = spawnSync(process.execPath, [join(ROOT, 'tools', 'agent-merge.cjs')], { cwd, encoding: 'utf8', windowsHide: true, timeout: 300000 });
  if (am.status !== 0) log(`agent-merge.cjs exit ${am.status}: ${String(am.stderr).trim().split('\n').pop()}`);
  for (const f of conflicted(cwd)) {
    const p = join(cwd, f);
    if (f === 'docs/data/builds.json') {
      try {
        const side = (n: number): Build[] => JSON.parse(git(cwd, 'show', `:${n}:${f}`)).builds, ours = side(2), names = new Set(ours.map(b => b.name));
        saveDb([...ours, ...side(3).filter(b => !names.has(b.name))], p); git(cwd, 'add', '--', f); log(`resolved ${f}: union by name`);
      } catch (e) { log(`${f}: ${(e as Error).message}`); }
      continue;
    }
    const pick = /(^|\/)index\.md$|\.jsonl$/.test(f) ? unionPick : f === 'native/ts3native/ts3native.cpp' ? versionPick : null;
    if (!pick || !existsSync(p)) continue;
    const t = resolveHunks(readFileSync(p, 'utf8'), pick);
    if (t !== null) { writeFileSync(p, t); git(cwd, 'add', '--', f); log(`resolved ${f}: ${pick === versionPick ? 'version define, ours' : 'keep both'}`); }
  }
  return conflicted(cwd);
}

function usagePct(): number | undefined {
  const { u } = readUsageFile(); // tools/usage-latest.ts, shared reader
  return u ? Math.max(u.percent, u.fiveHour ?? 0) : undefined;
}

// base drag (docs/377): a fix branched off master carries all of master in a merge. The fix's own commits are base..commit, where base is
// the merge-base with master (ledger row `base`). A line that contains base gets a merge; any other line gets those commits cherry-picked.
export function fixBase(fix: Fix, cwd: string): string | undefined {
  if (fix.base) return fix.base;
  for (const m of ['master', 'main']) { const r = tryGit(cwd, 'merge-base', fix.commit, m); if (r.ok && r.out) return r.out === fix.commit ? undefined : r.out; }
  return undefined;
}
// add: where the fix really starts. merge-base with master alone drags a stacked lane's parent files into the fix (false SKIPPED-FIXED).
// Nearest of: the branch's creation point (reflog), merge-base with master (rebased lane), an earlier row of the same branch.
// A reflog that shows the branch moved after creation (reset, rebase, fast-forward), or created from its own remote branch, is refused.
export function fixStart(cwd: string, branch: string, commit: string, rows: Fix[]): string {
  const no = (why: string): never => { throw new Error(`cannot tell where the fix on ${branch} starts: ${why}; pass --base <commit before the fix's first own commit>`); };
  const before = (x: string, y: string) => tryGit(cwd, 'merge-base', '--is-ancestor', x, y).ok;
  const log = tryGit(cwd, 'reflog', 'show', '--format=%H %gs', `refs/heads/${branch}`), lines = log.ok ? log.out.split('\n') : [], [, born, from] = lines.at(-1)?.match(/^(\w+) branch: Created from (.*)$/) ?? [];
  if (!born) no('no reflog entry for the creation of a local branch of that name');
  if (from!.replace(/^refs\/remotes\//, '').replace(/^[^/]+\//, '') === branch) no(`it was created from ${from}, so the fix may start before that`);
  const moved = lines.map(l => l.slice(l.indexOf(' ') + 1)).find(s => !s.startsWith('commit') && /^(reset:|rebase\b|pull\b.* \(finish\): |branch: Reset to )|: fast-forward$/i.test(s));
  if (moved) no(`the branch moved after its creation (${moved})`);
  if (born === commit || !before(born!, commit)) no(`it was created at ${short(born!)}, which is not an earlier commit of ${short(commit)}`);
  let base = born!;
  const m = ['master', 'main'].map(x => tryGit(cwd, 'merge-base', commit, x)).find(r => r.ok && r.out)?.out;
  for (const c of [m, ...rows.filter(f => !f.dead && f.branch === branch && isSha(f.commit)).map(f => f.commit)])
    if (c && c !== commit && before(c, commit) && before(base, c)) base = git(cwd, 'rev-parse', c);
  const merges = tryGit(cwd, 'rev-list', '--merges', `${base}..${commit}`);
  if (!merges.ok || merges.out) no(`merge commit(s) after ${short(base)} bring in other work`);
  return base;
}
// 'merge' | 'pick' + the commits still to apply (oldest first; already-applied patches are filtered by patch-id)
export function planFix(cwd: string, fix: Fix): { mode: 'merge' } | { mode: 'pick'; commits: string[] } {
  const base = fixBase(fix, cwd);
  if (!base || isAncestor(cwd, base)) return { mode: 'merge' };
  const r = tryGit(cwd, 'rev-list', '--reverse', '--no-merges', '--right-only', '--cherry-pick', `HEAD...${fix.commit}`, `^${base}`);
  if (!r.ok) throw new Error(`rev-list ${short(base)}..${short(fix.commit)}: ${r.out}`);
  return { mode: 'pick', commits: r.out.split('\n').filter(Boolean) };
}
// cherry-pick -x each commit; true when all are in, otherwise the stopped pick stays open for autoResolve (caller resets)
function pickAll(cwd: string, commits: string[], log: (m: string) => void): boolean {
  for (const c of commits) {
    let ok = tryGit(cwd, 'cherry-pick', '-x', c).ok;
    if (!ok && merging(cwd)) { const left = autoResolve(cwd, log); if (!left.length) ok = spawnSync('git', ['cherry-pick', '--continue'], { cwd, env: { ...process.env, GIT_EDITOR: 'true' }, windowsHide: true, timeout: 120000 }).status === 0; }
    if (!ok) return false;
  }
  return true;
}
const applied = (cwd: string, fix: Fix) => isAncestor(cwd, fix.commit) || (() => { try { const p = planFix(cwd, fix); return p.mode === 'pick' && !p.commits.length; } catch { return false; } })();

// one headless agent resolves the merge; true when the fix is in HEAD and no merge is left open
function runAgent(l: Line, fix: Fix, ticket: string, o: Opts, picks?: string[]): boolean {
  const max = Number(process.env.PROPAGATE_USAGE_MAX ?? usageCap(90)), pct = usagePct();
  if (pct !== undefined && pct >= max) { o.log(`agent skipped: usage ${Math.round(pct)}% >= ${max}% (ticket only)`); return false; }
  const prompt = `Resolve one git merge in the worktree ${l.cwd} (test line ${l.name}). Run: ${picks ? `git cherry-pick -x ${picks.join(' ')}  (only the fix's own commits, NOT a merge: the line lacks the fix's base)` : `git merge --no-edit ${fix.commit}`}  (fix ${fix.branch}: ${fix.note ?? ''}). ` +
    `Conflict ticket: ${ticket}. Keep both behaviours: the line's own changes and the fix. First run node tools/agent-merge.cjs, then resolve what is left by hand. ` +
    `Run the --self-test or --self-check of each script you touched. Commit with git commit --no-edit (the message must end with the line "Assisted with AI"). ` +
    `Never push, never start chains, queues or the game, never touch another worktree or the main checkout. If you cannot resolve it: git merge --abort (or git cherry-pick --abort), then stop.`;
  const stub = process.env.PROPAGATE_AGENT_CMD, turns = process.env.PROPAGATE_AGENT_TURNS ?? '30';
  const [cmd, args] = stub ? [process.execPath, [stub, l.cwd, fix.commit, ticket]]
    : ['claude', ['-p', prompt, '--model', 'sonnet', '--max-turns', turns, '--permission-mode', 'acceptEdits', '--allowedTools', 'Read,Edit,Write,Grep,Glob,Bash(git:*),Bash(node:*)']];
  o.log(`agent: ${stub ? `stub ${basename(stub)}` : `claude -p --model sonnet --max-turns ${turns}`} in ${l.cwd}`);
  const r = spawnSync(cmd, args, { cwd: l.cwd, encoding: 'utf8', windowsHide: true, timeout: Number(process.env.PROPAGATE_AGENT_MIN ?? 20) * 60000, maxBuffer: 64 << 20 });
  writeFileSync(ticket.replace(/\.md$/, '.agent.log'), `exit ${r.status} ${r.error?.message ?? ''}\n${r.stdout ?? ''}\n${r.stderr ?? ''}`);
  if (merging(l.cwd)) { abortOp(l.cwd); o.log('agent left a merge open: aborted'); return false; }
  return applied(l.cwd, fix);
}

// pins of the live (not pinReason) parts of a queue: key -> distinct values
// a queue whose jobs ALL carry a pinReason (a consolidated line, not baseline arms) has no live jobs: all its pins count, or nothing would ever rebuild
export function queuePins(text: string, withReasons = false): Record<string, string[]> {
  const out: Record<string, Set<string>> = {};
  const walk = (o: any) => { if (!o || typeof o !== 'object' || (o.pinReason && !withReasons)) return;
    for (const [k, v] of Object.entries(o)) if (typeof v === 'string' && ['asi', 'iniBase', 'fixesPackage', 'agentPackage'].includes(k)) (out[k] ??= new Set()).add(v); else walk(v); };
  walk(JSON.parse(text));
  // no live job (every job pinReason'd): a top-level agentPackage alone must not hide the job pins (clouded-integ-1205c: no rebuild)
  const jobs = JSON.parse(text).jobs;
  if (!withReasons && (!Object.keys(out).length || (Array.isArray(jobs) && jobs.length && jobs.every((j: any) => j?.pinReason)))) return queuePins(text, true);
  return Object.fromEntries(Object.entries(out).map(([k, v]) => [k, [...v]]));
}
export function needsOf(changed: string[], pins: Record<string, string[]>): Needs {
  const has = (k: string) => !!pins[k]?.length && !(k === 'asi' && pins.asi.every(v => v === 'tested'));
  return { native: has('asi') && changed.some(f => f.startsWith('native/ts3native/') && !/\.(ini|md)$/.test(f)),
    ini: has('iniBase') && changed.includes('native/ts3native/ts3native.ini'),
    fixes: has('fixesPackage') && changed.some(f => f.startsWith('mods/ts3fixes/') || f === 'tools/setup/build-fixes.ts'),
    agent: has('agentPackage') && changed.some(f => f.startsWith('mods/ts3agent/') || f === 'tools/harness/build-agent.ts') };
}
export const versionSlug = (name: string, n: number) => { const s = `${name}p${n}`.toLowerCase().replace(/[^a-z0-9]/g, ''); return /^[a-z]/.test(s) ? s : `p${s}`; };

// the asi row of a set: lane agents register it as ts3native.asi.<set> or, in some lines' builds.json, as native.<set> / asi.<set>
export const findAsiRow = (db: Build[], set: string) => db.find(b => b.kind === 'asi' && [`ts3native.asi.${set}`, `native.${set}`, `asi.${set}`].includes(b.name));

// lineage of a rebuilt component = that of the row it replaces; a replaced row without one: the nearest row of the same kind and edition on the
// first-parent history of its commit (a merged-in master never counts as nearer). Not found or two answers = throw: a guessed lineage makes
// rule 7 (audit/pins.ts) call other queues superseded. builds.ts lineageFor is no source here: it goes by set name, not by component.
// mutant: ["ancestor of the other edition taken", " && ea(b) === isEa", ""]
const PIN_KIND = { asi: 'asi', iniBase: 'ini', fixesPackage: 'ts3fixes', agentPackage: 'ts3agent' } as const;
type LBuild = Build & { lineage?: string; commit?: string };
export function replacedLineage(db: LBuild[], key: keyof typeof PIN_KIND, pins: Record<string, string[]>, history: (commit: string) => string[]): string {
  const kind = PIN_KIND[key], ea = (b: { name: string; lineage?: string }) => /-ea(169)?\b/.test(`${b.name} ${b.lineage ?? ''}`);
  const rowOf = (pin: string, k: string) => { const name = basename(pin), set = setOf(name); return k === 'asi' && set ? findAsiRow(db, set) as LBuild | undefined : db.find(b => b.kind === k && (b.name === name || b.name === set)); };
  // a -p<n> name does not say its edition, the other pins of the queue do
  const isEa = Object.entries(PIN_KIND).some(([p, k]) => (pins[p] ?? []).some(v => ea({ name: v }) || ea(rowOf(v, k) ?? { name: '' })));
  const found = (pins[key] ?? []).flatMap(pin => {
    const old = rowOf(pin, kind);
    if (old?.lineage) return [old.lineage];
    const line = old?.commit ? history(old.commit) : [];
    const near = db.filter(b => b.kind === kind && b.lineage && b.commit && ea(b) === isEa).map(b => ({ lin: b.lineage!, at: line.findIndex(c => c.startsWith(b.commit!)) })).filter(x => x.at >= 0);
    const at = Math.min(...near.map(x => x.at)), lins = near.filter(x => x.at === at).map(x => x.lin);
    return lins.length ? lins : [''];
  });
  const lins = [...new Set(found)];
  if (lins.length !== 1 || !lins[0]) throw new Error(`no lineage for the new ${kind} row (${(pins[key] ?? []).map(p => basename(p)).join(', ') || 'no pin'}: ${lins.filter(Boolean).join(' or ') || 'none on the replaced row or an ancestor'}): builds.ts register <replaced set> --lineage <l> --no-repin, then run again`);
  return lins[0];
}

// build what the merges touched into set <line>-p<n>, register it in the worktree's builds.json; throws on any failure
function buildSet(l: Line, needs: Needs, pins: Record<string, string[]>, log: (m: string) => void): { set: string; built: string[] } | undefined {
  if (!needs.native && !needs.ini && !needs.fixes && !needs.agent) return undefined;
  const gc = join(l.cwd, 'game-copy'), dbPath = join(l.cwd, 'docs', 'data', 'builds.json'), db = loadDb(dbPath), built: string[] = [];
  // the worktree's own queue.ts preflight heals the game-copy junction and build/ (bugfix/worktree-heal-1205)
  spawnSync(process.execPath, ['tools/harness/queue.ts', l.queue, '--dry-run'], { cwd: l.cwd, windowsHide: true, timeout: 300000, stdio: 'ignore' });
  if (!existsSync(join(gc, 'assemblies')) && (needs.fixes || needs.agent) || !existsSync(gc)) throw new Error(`game-copy not reachable in ${l.cwd} after queue.ts heal`);
  let n = 1; while (db.some(b => b.name.endsWith(`.${l.name}-p${n}`)) || ['ts3native.asi', 'ts3fixes.package'].some(k => existsSync(join(gc, `${k}.${l.name}-p${n}`)))) n++;
  const set = `${l.name}-p${n}`, out = join(l.cwd, 'build', 'propagate', set), commit = git(l.cwd, 'rev-parse', '--short=9', 'HEAD'), created = stamp();
  const lin = (k: keyof typeof PIN_KIND) => ({ lineage: replacedLineage(db, k, pins, c => { const r = tryGit(l.cwd, 'rev-list', '--first-parent', c); return r.ok ? r.out.split('\n') : []; }) });
  // before any build: a missing lineage costs no build and leaves no file
  const lins = { asi: lin('asi'), ini: needs.ini ? lin('iniBase') : {}, fixes: needs.fixes ? lin('fixesPackage') : {}, agent: needs.agent ? lin('agentPackage') : {} };
  mkdirSync(out, { recursive: true });
  const one = (k: string) => { const v = pins[k] ?? []; if (v.length !== 1) throw new Error(`${k}: ${v.length} different pins in the queue (${v.join(', ')}): repin by hand`); return v[0]; };
  const run = (what: string, cmd: string, args: string[], min = 20) => { const r = spawnSync(cmd, args, { cwd: l.cwd, encoding: 'utf8', windowsHide: true, timeout: min * 60000, env: { ...process.env, TS3_BUILD_DIR: out }, maxBuffer: 64 << 20 });
    if (r.status !== 0) throw new Error(`${what} failed (exit ${r.status ?? r.error?.message}): ${`${r.stdout}${r.stderr}`.trim().split('\n').slice(-3).join(' | ')}`); };
  if (needs.native) {
    const src = join(l.cwd, 'native', 'ts3native', 'ts3native.cpp'), t = readFileSync(src, 'utf8'), re = /(#else\r?\n#define TS3NATIVE_VERSION ")(\d+\.\d+\.\d+)[^"]*(")/;
    if (!re.test(t)) throw new Error('no #else TS3NATIVE_VERSION define in ts3native.cpp');
    const ver = `${re.exec(t)![2]}-${versionSlug(l.name, n)}`;
    writeFileSync(src, t.replace(re, `$1${ver}$3`));
    run('native build.cmd', 'cmd.exe', ['/d', '/c', join(l.cwd, 'native', 'ts3native', 'build.cmd'), out], 30);
    const buf = readFileSync(join(out, 'ts3native.asi'));
    if (asiVersion(buf) !== ver) throw new Error(`built asi reads version ${asiVersion(buf)}, expected ${ver}`);
    copyFileSync(join(out, 'ts3native.asi'), join(gc, `ts3native.asi.${set}`));
    db.push({ name: `ts3native.asi.${set}`, kind: 'asi', sha256: sha256(buf), version: ver, commit, created, note: `propagate.ts: ${l.name} at ${commit}`, ...lins.asi }); built.push(`asi ${ver}`);
  } else { // a set needs its asi entry (repin.ts): the current one under the new name
    const old = basename(one('asi')).replace(/^ts3native\.asi\./, ''), e = findAsiRow(db, old);
    if (!e || !existsSync(join(gc, `ts3native.asi.${old}`))) throw new Error(`asi ${old}: not in builds.json or not in game-copy`);
    copyFileSync(join(gc, `ts3native.asi.${old}`), join(gc, `ts3native.asi.${set}`));
    db.push({ ...e, name: `ts3native.asi.${set}`, created, note: `propagate.ts: same file as ts3native.asi.${old} (native unchanged)`, ...lins.asi } as Build);
  }
  if (needs.ini) {
    const f = join(l.cwd, 'native', 'ts3native', 'ts3native.ini'); copyFileSync(f, join(gc, `ts3native.ini.${set}`));
    db.push({ name: `ts3native.ini.${set}`, kind: 'ini', sha256: sha256(readFileSync(f)), created, note: `propagate.ts: ${l.name} at ${commit}`, ...lins.ini }); built.push('ini');
  }
  if (needs.fixes) { // the old package's tunings are carried over as --on k=value where the new defaults differ
    const old = packageTuning(readFileSync(join(gc, basename(one('fixesPackage'))))).tuning, defs = tuningMap(tuningXmlOf(readFileSync(join(l.cwd, 'tools', 'setup', 'build-fixes.ts'), 'utf8')));
    const fmt = (v: unknown) => v === true ? 'True' : v === false ? 'False' : String(v);
    const on = Object.keys(old).filter(k => k in defs && defs[k] !== old[k]).map(k => `${k}=${fmt(old[k])}`), gone = Object.keys(old).filter(k => !(k in defs));
    if (gone.length) log(`ts3fixes: tunings gone from build-fixes.ts: ${gone.join(', ')}`);
    run('build-fixes.ts', process.execPath, ['tools/setup/build-fixes.ts', '--tag', set, ...(on.length ? ['--on', on.join(',')] : [])]);
    const pkg = on.length ? readdirSync(out).find(f => f.startsWith('ts3fixes-on-') && f.endsWith('.package')) : 'ts3fixes.package';
    if (!pkg) throw new Error('build-fixes.ts wrote no ts3fixes-on-*.package');
    const buf = readFileSync(join(out, pkg)), t = packageTuning(buf), diff = Object.keys(old).filter(k => k in t.tuning && t.tuning[k] !== old[k]);
    if (diff.length) throw new Error(`ts3fixes tuning not carried over: ${diff.join(', ')}`);
    copyFileSync(join(out, pkg), join(gc, `ts3fixes.package.${set}`));
    db.push({ name: `ts3fixes.package.${set}`, kind: 'ts3fixes', sha256: sha256(buf), tuningDigest: t.digest, commit, created, note: `propagate.ts: ${l.name} at ${commit}${on.length ? ` --on ${on.join(',')}` : ''}`, tuning: t.tuning, ...lins.fixes }); built.push(`ts3fixes${on.length ? ` (+${on.length} tunings kept)` : ''}`);
  }
  if (needs.agent) {
    run('build-agent.ts', process.execPath, ['tools/harness/build-agent.ts']);
    const f = join(out, 'ts3agent.package'); copyFileSync(f, join(gc, `ts3agent.package.${set}`));
    db.push({ name: `ts3agent.package.${set}`, kind: 'ts3agent', sha256: sha256(readFileSync(f)), commit, created, note: `propagate.ts: ${l.name} at ${commit}`, ...lins.agent }); built.push('ts3agent');
  }
  saveDb(db, dbPath);
  return { set, built };
}

function repinLine(l: Line, set: string) {
  const qf = join(l.cwd, l.queue), qj = JSON.parse(readFileSync(qf, 'utf8')), qjobs: any[] = Array.isArray(qj) ? qj : qj.jobs ?? [];
  if (qjobs.length && qjobs.every(x => x.pinReason)) { // repin.ts skips such queues: swap the pinned file names for the set's by text
    let txt = readFileSync(qf, 'utf8');
    for (const vs of Object.values(queuePins(txt))) for (const v of vs) { const m = /^(.*\/)?([a-z0-9]+\.[a-z0-9]+)\.[^/]+$/.exec(v); if (m && existsSync(join(l.cwd, 'game-copy', `${m[2]}.${set}`))) txt = txt.split(v).join(`${m[1] ?? ''}${m[2]}.${set}`); }
    writeFileSync(qf, txt);
  } else repinByScript(l, set);
  lineDryRun(l, launchFlags(qf, l.cwd, QUEUE_DIR));
}
const oneLine = (s: string) => s.trim().replace(/\s*\n\s*/g, ' | ');   // the chain log keeps one RESULT line per queue
// the line's queue as its chain starts it (--only / --from), one dry-run per flag set; the error keeps the whole stderr
// mutant: ["line dry-run ignores --only", "'--dry-run', ...fl]", "'--dry-run']"]
export function lineDryRun(l: Line, sets: string[][], run = (args: string[]): { status: number | null; stdout: string; stderr: string } => spawnSync(process.execPath, args, { cwd: l.cwd, encoding: 'utf8', windowsHide: true, timeout: 300000, maxBuffer: 64 << 20 })) {
  for (const fl of sets) { const d = run(['tools/harness/queue.ts', l.queue, '--dry-run', ...fl]); if (d.status !== 0) throw new Error(oneLine(dryRunWhy(d, fl))); }
}
function repinByScript(l: Line, set: string) {
  const r = spawnSync(process.execPath, ['tools/harness/repin.ts', set, '--queues', l.name], { cwd: l.cwd, encoding: 'utf8', windowsHide: true, timeout: 600000 });
  if (r.status !== 0) throw new Error(`repin.ts failed: ${oneLine(`${r.stdout}${r.stderr}`)}`);
  if (!readFileSync(join(l.cwd, l.queue), 'utf8').includes(`.${set}"`)) throw new Error(`repin.ts did not pin ${set}: ${String(r.stdout).trim().split('\n').slice(-2).join(' | ')}`);
}

function pushDev(l: Line, branch: string): string {
  if (!branch || branch === 'HEAD') return 'push skipped: detached HEAD';
  const tok = process.env.PERSONAL_GITHUB_TOKEN, env = { ...process.env, ...(tok ? { GIT_CONFIG_COUNT: '1', GIT_CONFIG_KEY_0: 'http.https://github.com/.extraheader', GIT_CONFIG_VALUE_0: `AUTHORIZATION: basic ${Buffer.from(`x-access-token:${tok}`).toString('base64')}` } : {}) };
  const r = spawnSync('git', ['push', 'dev', `HEAD:refs/heads/${branch}`], { cwd: l.cwd, encoding: 'utf8', windowsHide: true, timeout: 180000, env }); // never pub
  return r.status === 0 ? `pushed dev/${branch}` : `PUSH FAILED dev/${branch}: ${String(r.stderr).trim().split('\n').pop()}`;
}

const OWN_EDITS = (l: Line) => ['native/ts3native/ts3native.cpp', 'docs/data/builds.json', l.queue.replace(/\\/g, '/')];

// one line: merges, then build + repin + commit + push; never leaves a merge open or pins to a half-built set
export function propagateLine(l: Line, fixes: Fix[], st: LineState, o: Opts): string {
  const branch = tryGit(l.cwd, 'rev-parse', '--abbrev-ref', 'HEAD').out;
  // a gated queue starts only on the set its gate stamp covers (gate-stamp.ts): merging or rebuilding here would get it refused, so nothing is touched.
  // The words must not match chain.ts STALE_PROP / verdict.ts STALE_RE, so no branch names, only ids.
  const q = JSON.parse(readFileSync(join(l.cwd, l.queue), 'utf8'));
  if (typeof q.gateBranch === 'string' && !(typeof q.gateWaived === 'string' && q.gateWaived.trim())) {
    const left = fixes.filter(f => inScope(f, l, branch) && isSha(f.commit) && !applied(l.cwd, f)).map(f => short(f.commit));
    return `${l.name}: gated queue, left as is; ${left.length ? `fixes not taken: ${left.join(', ')}` : 'no fix to take'}`;
  }
  if (merging(l.cwd)) return `${l.name}: skip: a merge is already in progress in ${l.cwd}`;
  let dirty = git(l.cwd, 'status', '--porcelain', '--untracked-files=no').split('\n').filter(Boolean).map(s => s.slice(3));
  if (st.building && dirty.length && dirty.every(f => OWN_EDITS(l).includes(f))) { git(l.cwd, 'checkout', '--', ...dirty); dirty = []; o.log(`${l.name}: restored edits of an interrupted build`); }
  st.building = false;
  if (dirty.length) return `${l.name}: skip: uncommitted tracked changes (${dirty.slice(0, 3).join(', ')})`;
  const head0 = git(l.cwd, 'rev-parse', 'HEAD'); st.lastGood ??= head0;
  const mine = fixes.filter(f => inScope(f, l, branch)), merged: string[] = [], notes: string[] = [];
  for (const fix of mine) {
    const id = short(fix.commit);
    if (st.blocked[fix.commit]) { notes.push(`blocked ${id}`); continue; }
    if (!isSha(fix.commit)) { notes.push(`NOTE pending ledger row ${fix.branch} has no sha, it never propagates (propagate.ts fix-pending)`); continue; }
    if (!tryGit(l.cwd, 'cat-file', '-e', `${fix.commit}^{commit}`).ok) { notes.push(`missing ${id}`); continue; }
    if (isAncestor(l.cwd, fix.commit)) continue;
    const plan = planFix(l.cwd, fix);
    if (plan.mode === 'pick' && !plan.commits.length) continue;
    if (o.dryRun) { notes.push(`would ${plan.mode === 'pick' ? `cherry-pick ${plan.commits.length} commit(s) of` : 'merge'} ${id} (${fix.branch})`); continue; }
    const pre = git(l.cwd, 'rev-parse', 'HEAD');
    const msg = [`🔀 propagate ${fix.branch} (${id}) into ${l.name}`, `fix-ledger: ${fix.kind}, scope ${fix.scope}${fix.note ? `: ${fix.note}` : ''}. Merged by tools/harness/propagate.ts.`, trailers()];
    let ok: boolean;
    if (plan.mode === 'pick') ok = pickAll(l.cwd, plan.commits, o.log);
    else { ok = tryGit(l.cwd, 'merge', '--no-edit', ...msg.flatMap(m => ['-m', m]), fix.commit).ok;
      if (!ok && merging(l.cwd)) { const left = autoResolve(l.cwd, o.log); if (!left.length) ok = tryGit(l.cwd, 'commit', '--no-edit').ok; } }
    if (ok) { merged.push(id); delete st.fails[fix.commit]; continue; }
    // unresolved: ticket, abort, maybe one agent; two failures on the pair = blocked
    mkdirSync(o.pdir, { recursive: true });
    const ticket = join(o.pdir, `${l.name}-${id}.md`), files = merging(l.cwd) ? conflicted(l.cwd) : [];
    const diff = merging(l.cwd) ? tryGit(l.cwd, 'diff', '--diff-filter=U').out.split('\n').slice(0, 200).join('\n') : '(merge did not start)';
    writeFileSync(ticket, `# Propagation conflict: ${fix.branch} (${id}) into ${l.name}\n\n${stamp()} worktree ${l.cwd}, branch ${branch}, chain ${l.chain}\n\nConflicting files: ${files.join(', ') || '-'}\n\n\`\`\`diff\n${diff}\n\`\`\`\n`);
    abortOp(l.cwd); if (plan.mode === 'pick') git(l.cwd, 'reset', '--hard', pre); // abort only this fix; earlier merges stay
    st.fails[fix.commit] = (st.fails[fix.commit] ?? 0) + 1;
    if (st.fails[fix.commit] < 2 && !o.noAgent && runAgent(l, fix, ticket, o, plan.mode === 'pick' ? plan.commits : undefined)) { merged.push(`${id} (agent)`); delete st.fails[fix.commit]; continue; }
    if (!o.noAgent && st.fails[fix.commit] < 2) st.fails[fix.commit]++;
    if (st.fails[fix.commit] >= 2) { st.blocked[fix.commit] = `conflict: ${files.join(', ') || 'see ticket'} (${ticket})`; notes.push(`BLOCKED ${id}: conflict, ticket ${ticket}`); }
    else notes.push(`conflict ${id}: ticket ${ticket}`);
  }
  if (o.dryRun) return `${l.name}: ${notes.join('; ') || 'nothing to merge'}`;
  const head = git(l.cwd, 'rev-parse', 'HEAD');
  if (head === st.lastGood) return `${l.name}: up to date${notes.length ? `; ${notes.join('; ')}` : ''}`;
  const changed = git(l.cwd, 'diff', '--name-only', st.lastGood, head).split('\n').filter(Boolean);
  const needs = needsOf(changed, queuePins(readFileSync(join(l.cwd, l.queue), 'utf8')));
  let built = '';
  try {
    st.building = true;
    const b = Object.values(needs).some(Boolean) ? (o.build ?? ((x, n, p) => buildSet(x, n, p, o.log)))(l, needs, queuePins(readFileSync(join(l.cwd, l.queue), 'utf8'))) : undefined;
    if (b) {
      (o.repin ?? repinLine)(l, b.set);
      git(l.cwd, 'add', '--', ...OWN_EDITS(l).filter(f => existsSync(join(l.cwd, f))));
      git(l.cwd, 'commit', '-m', `🔧 propagate: ${l.name} set ${b.set} (${b.built.join(', ') || 'repin'})`, '-m', `Rebuilt after merging ${merged.join(', ') || 'earlier merges'}; registered in builds.json, repinned by repin.ts, queue.ts --dry-run OK.`, '-m', trailers());
      st.set = b.set; built = `; set ${b.set} (${b.built.join(', ') || 'asi alias'})`;
    }
    st.building = false; st.lastGood = git(l.cwd, 'rev-parse', 'HEAD');
  } catch (e) {
    st.building = false; const own = OWN_EDITS(l).filter(f => existsSync(join(l.cwd, f)));
    tryGit(l.cwd, 'checkout', '--', ...own); // our build-time edits only; merges stay, the queue keeps its pin
    notes.push(`WARNING build failed, queue runs on its existing pin: ${(e as Error).message}`);
  }
  const push = git(l.cwd, 'rev-parse', 'HEAD') !== head0 ? (o.push ?? pushDev)(l, branch) : '';
  return `${l.name}: merged ${merged.join(', ') || '-'}${built}${push ? `; ${push}` : ''}${notes.length ? `; ${notes.join('; ')}` : ''}`;
}

function withLock<T>(pdir: string, f: () => T): T {
  const lock = join(pdir, 'run.lock'); mkdirSync(pdir, { recursive: true });
  try { mkdirSync(lock); } catch {
    const pid = Number(readFileSync(join(lock, 'pid'), 'utf8').trim() || 0);
    if (pid && alive(pid)) throw new Error(`another propagate.ts runs (pid ${pid})`);
    rmSync(lock, { recursive: true, force: true }); mkdirSync(lock);
  }
  writeFileSync(join(lock, 'pid'), String(process.pid));
  try { return f(); } finally { rmSync(lock, { recursive: true, force: true }); }
}

const arg = (a: string[], k: string) => { const i = a.indexOf(k); return i >= 0 ? a[i + 1] : undefined; };

function main(argv: string[]) {
  const [cmd, ...a] = argv;
  if (cmd === 'add') {
    const repo = process.env.PROPAGATE_REPO ?? MAIN_ROOT; // PROPAGATE_REPO: self-test repo
    const branch = a[0], kind = arg(a, '--kind'), scope = arg(a, '--scope');
    if (!branch || branch.startsWith('--') || !['game', 'harness', 'setup'].includes(kind ?? '') || !scope) { console.error('usage: propagate.ts add <branch> --kind game|harness|setup --scope <all|token[,token]> [--commit <c>] [--base <c>] [--note <text>]'); process.exit(2); }
    const want = arg(a, '--commit') ?? branch, se = scopeError(scope);
    if (/^pending$/i.test(want)) { console.error('add: "pending" is refused; the row takes the real commit (default: the branch tip)'); process.exit(2); }
    if (se) { console.error(`add: ${se}`); process.exit(2); }
    const commit = git(repo, 'rev-parse', '--verify', `${want}^{commit}`);
    let sig: FailSig | undefined; const q = arg(a, '--queue'), jb = arg(a, '--job'), fl = arg(a, '--fail');
    if (q || jb || fl) { if (!q || !jb || !fl) { console.error('--queue, --job and --fail go together'); process.exit(2); }
      try { sig = makeSig(resolve(q), jb, fl, a.includes('--any-world')); } catch (e) { console.error(`--fail: ${(e as Error).message}`); process.exit(2); } }
    const old = readLedger().find(f => f.commit === commit);
    if (old) { if (sig && !(old.fixed ?? []).some(s => JSON.stringify(s) === JSON.stringify(sig))) { old.fixed = [...(old.fixed ?? []), sig];
        writeFileSync(LEDGER, readLedger().map(f => JSON.stringify(f.commit === commit ? old : f)).join('\n') + '\n'); console.log(`fix-ledger: ${short(commit)} signature added (${sig.job} ${sig.world})`); return; }
      console.log(`already in the ledger: ${short(commit)}`); return; }
    let base: string;
    try { base = arg(a, '--base') ? git(repo, 'rev-parse', '--verify', `${arg(a, '--base')}^{commit}`) : fixStart(repo, branch, commit, readLedger()); }
    catch (e) { console.error(`add: ${(e as Error).message}`); process.exit(2); }
    const row: Fix = { at: stamp(), branch, commit, kind: kind as Fix['kind'], scope, base, ...(arg(a, '--note') ? { note: arg(a, '--note') } : {}), ...(sig ? { fixed: [sig] } : {}) };
    appendFileSync(LEDGER, JSON.stringify(row) + '\n'); console.log(`fix-ledger: ${branch} ${short(commit)} ${kind} scope ${scope}${sig ? ` fixed ${sig.job} ${sig.world}` : ''}`);
    if (kind === 'harness') console.log('note: a chain that runs from the main checkout gets this harness fix only through a merge to master (propagate.ts never touches the main checkout)');
    return;
  }
  if (cmd === 'fix-pending') { // rewrite rows with a non-sha commit to the branch tip (local or dev remote); rows whose branch is gone are listed
    const rows = readLedger(), left: string[] = []; let n = 0;
    const out = rows.map(f => { if (f.dead || !f.scope || isSha(f.commit)) return f; const r = ['', 'dev/'].map(p => tryGit(MAIN_ROOT, 'rev-parse', '--verify', `${p}${f.branch}^{commit}`)).find(x => x.ok);
      if (!r) { left.push(f.branch); return f; } n++; console.log(`  ${f.branch} -> ${r.out.slice(0, 10)} ${tryGit(MAIN_ROOT, 'log', '-1', '--format=%s', r.out).out}`); return { ...f, commit: r.out }; });
    if (n && !a.includes('--dry-run')) writeFileSync(LEDGER, out.map(f => JSON.stringify(f)).join('\n') + '\n');
    console.log(`fix-pending: ${n} row(s) resolved${a.includes('--dry-run') ? ' (dry run)' : ''}; unresolved (branch gone): ${left.join(', ') || 'none'}`); return; }
  if (cmd === 'unblock') { const s = loadState(PDIR), k = Object.keys(s.lines).find(x => x.endsWith(`${a[0]}.json`) || basename(x.split('|')[1] ?? '', '.json') === a[0]);
    if (!k) { console.error(`no line ${a[0]} in ${PDIR}/state.json`); process.exit(2); }
    const ls = s.lines[k]; for (const c of Object.keys(ls.blocked)) if (c.startsWith(a[1] ?? '')) { delete ls.blocked[c]; delete ls.fails[c]; console.log(`unblocked ${short(c)}`); } saveState(PDIR, s); return; }
  const fixes = readLedger().filter(f => f.commit), { lines, skipped, running } = listLines(QUEUE_DIR, MAIN_ROOT);   // a row without a commit has nothing to merge
  if (cmd === 'status') {
    const s = loadState(PDIR), rows = lines.map(l => { const st = s.lines[l.key], br = tryGit(l.cwd, 'rev-parse', '--abbrev-ref', 'HEAD').out;
      return [l.name, ...fixes.map(f => !inScope(f, l, br) ? '-' : st?.blocked[f.commit] ? 'blocked' : applied(l.cwd, f) ? 'merged' : st?.fails[f.commit] ? 'conflict' : 'pending')]; });
    const head = ['line', ...fixes.map(f => short(f.commit))], w = head.map((h, i) => Math.max(h.length, ...rows.map(r => r[i].length)));
    for (const r of [head, ...rows]) console.log(r.map((c, i) => c.padEnd(w[i])).join('  '));
    fixes.forEach(f => console.log(`${short(f.commit)} ${f.branch} (${f.kind}, ${f.scope})`)); skipped.forEach(x => console.log(`skipped: ${x}`)); return;
  }
  if (cmd !== 'run') { console.error('usage: propagate.ts add | fix-pending [--dry-run] | run [--dry-run] [--line <spec|name>] [--no-agent] [--session <url>] | status | unblock <line> <commit> | --self-test'); process.exit(2); }
  const want = arg(a, '--line'), dryRun = a.includes('--dry-run');
  const pick = lines.filter(l => !want || l.spec === want || l.name === want || l.name === basename(want).replace(/\.json$/i, ''));
  const alone = want && !pick.length ? standaloneLine(want, MAIN_ROOT, running) : null; // a stopped / not armed chain's line
  if (alone && typeof alone !== 'string') pick.push(alone); else if (alone && / runs /.test(alone)) skipped.unshift(alone);
  if (want && !pick.length) console.log(`RESULT ${want}: not a waiting line (${skipped.find(x => x.startsWith(basename(want).replace(/\.json$/i, ''))) ?? 'no live chain waits on it'})`);
  const log = (m: string) => console.log(`${stamp()} propagate: ${m}`);
  withLock(PDIR, () => {
    const s = loadState(PDIR);
    for (const l of pick) {
      let r: string;
      try { r = propagateLine(l, fixes, lineState(s, l.key), { pdir: PDIR, dryRun, noAgent: a.includes('--no-agent'), log }); }
      catch (e) { r = `${l.name}: WARNING propagate error, queue runs on its existing pin: ${(e as Error).message}`; if (merging(l.cwd)) tryGit(l.cwd, 'merge', '--abort'); }
      lineState(s, l.key).last = `${stamp()} ${r}`; if (!dryRun) saveState(PDIR, s);
      console.log(`RESULT ${r}`);
    }
  });
  if (!want) skipped.forEach(x => console.log(`skipped: ${x}`));
}

function selfTest() {
  cleanGitEnv();
  // pure helpers
  assert.equal(resolveHunks('a\n<<<<<<< HEAD\n#define TS3NATIVE_VERSION "1-x"\n=======\n#define TS3NATIVE_VERSION "1-y"\n// was "1-x"\n>>>>>>> f\nb', versionPick), 'a\n#define TS3NATIVE_VERSION "1-x"\nb');
  assert.equal(resolveHunks('<<<<<<< HEAD\nx\n||||||| base\no\n=======\ny\nx\n>>>>>>> f\n', unionPick), 'x\ny\n', 'diff3 base dropped, union keeps order');
  assert.equal(resolveHunks('<<<<<<< HEAD\nint a;\n=======\nint b;\n>>>>>>> f', versionPick), null);
  assert.ok(inScope({ scope: 'clouded' } as Fix, { name: 'clouded-integ-1205b' }) && inScope({ scope: 'all' } as Fix, { name: 'x' }) && !inScope({ scope: 'clouded' } as Fix, { name: 'world-census' }) && inScope({ scope: 'x,npchome' } as Fix, { name: 'q' }, 'bugfix/clouded-npchome-row'));
  // free-text scope: the part after ";" is a comment; a real ledger row had "all; tools and hooks only, no Sim code" and matched nothing
  assert.ok(inScope({ scope: 'all; tools and hooks only, no Sim code' } as Fix, { name: 'x' }), 'all; comment = all');
  assert.ok(!inScope({ scope: 'clouded; not walls' } as Fix, { name: 'walls' }), 'comment tokens never match');
  assert.deepEqual(scopeTokens(' a , b ;c'), ['a', 'b']);
  assert.ok(!inScope({ commit: 'abcdef1' } as Fix, { name: 'x' }, 'release/v035'), 'a row without scope is in no line');
  assert.equal(scopeError('all; x y z'), ''); assert.equal(scopeError('a,b/c.d'), ''); assert.match(scopeError(''), /empty/); assert.match(scopeError('tools and hooks only'), /tokens must be/); assert.match(scopeError('all, ,'), /^$/);
  assert.ok(isSha('abc1234') && isSha('a'.repeat(40)) && !isSha('pending') && !isSha('abc12') && !isSha(''));
  { const now = Date.parse('2026-12-21T12:00:00'), row = (commit: string, at: string) => ({ at, branch: 'b', commit } as Fix);
    assert.equal(pendingRows([row('pending', '2026-12-21T09:00:00'), row('abc1234', '2026-12-01T00:00:00'), row('pending', '2026-12-21T11:00:00')], now).length, 1, 'pending older than 2 h only'); }
  for (const [scope, want] of [['all', false], ['v035', false], ['release', false], ['all,release/v035', true]] as const) assert.equal(inScope({ scope } as Fix, { name: 'release-verify-v035' }, 'release/v035'), want, `release line, scope ${scope}`);
  { const row = (name: string, kind = 'asi') => ({ name, kind, sha256: '0', created: 'x' }) as unknown as Build, d = [row('ts3native.ini.s', 'ini'), row('native.s'), row('ts3native.asi.t')];
    assert.equal(findAsiRow(d, 's')?.name, 'native.s', 'short-named asi row found'); assert.equal(findAsiRow(d, 't')?.name, 'ts3native.asi.t'); assert.equal(findAsiRow(d, 'u'), undefined); }
  { // lineage per component of a -p<n> set
    const row = (name: string, kind: string, lineage?: string, commit?: string) => ({ name, kind, sha256: '0', created: 'x', lineage, commit }) as unknown as LBuild, P = 'game-copy/ts3fixes.package.', asi = ['game-copy/ts3native.asi.n-ea169'];
    const d = [row('ts3native.asi.n-ea169', 'asi', 'integration-ea', 'c1'), row('ts3fixes.package.has-ea169', 'ts3fixes', 'lane-ea169', 'c3'), row('ts3fixes.package.steam', 'ts3fixes', 'lane', 'c4'), row('ts3agent.package.a-ea169', 'ts3agent', 'agent-ea169', 'c4'),
      row('ts3fixes.package.far-ea169', 'ts3fixes', 'old-ea169', 'c1'), row('bare-ea169', 'ts3fixes', undefined, 'c5'), row('ts3fixes.package.line-p1', 'ts3fixes', undefined, 'c5'), row('ts3fixes.package.orphan-ea169', 'ts3fixes', undefined, 'zz')];
    const lin = (set: string) => replacedLineage(d, 'fixesPackage', { asi, fixesPackage: [P + set] }, c => c === 'c5' ? ['c5', 'c4', 'c3', 'c2', 'c1'] : []);
    assert.equal(lin('has-ea169'), 'lane-ea169', 'the replaced row, not the native row of the set');
    assert.equal(replacedLineage(d, 'asi', { asi, fixesPackage: [P + 'has-ea169'] }, () => []), 'integration-ea', 'native keeps its own');
    assert.equal(lin('bare-ea169'), 'lane-ea169', 'nearest ancestor of the same kind and edition; short row name found');
    assert.equal(lin('line-p1'), 'lane-ea169', 'edition of a -p<n> row read from the native pin');
    assert.throws(() => lin('orphan-ea169'), /no lineage for the new ts3fixes row \(ts3fixes\.package\.orphan-ea169/); assert.throws(() => lin('unregistered-ea169'), /no lineage/);
    d.push(row('ts3fixes.package.tie-ea169', 'ts3fixes', 'other-ea169', 'c3')); assert.throws(() => lin('bare-ea169'), /lane-ea169 or other-ea169/, 'a tie is no answer'); }
  assert.equal(versionSlug('clouded-integ-1205b', 2), 'cloudedinteg1205bp2'); assert.equal(versionSlug('1205-x', 1), 'p1205xp1');
  assert.match(`ts3native 0.36.311-${versionSlug('clouded-integ-1205b', 2)} %04d`, /ts3native (\d+\.\d+\.\d+[a-z]?(?:-[a-z][a-z0-9]*)?) %04d/, 'slug passes builds.ts asiVersion');
  const pins = queuePins(JSON.stringify({ agentPackage: 'game-copy/ts3agent.package.a', jobs: [{ asi: 'game-copy/ts3native.asi.s', fixesPackage: 'game-copy/ts3fixes.package.f' }, { asi: 'game-copy/ts3native.asi.old', pinReason: 'baseline' }] }));
  assert.deepEqual(pins, { agentPackage: ['game-copy/ts3agent.package.a'], asi: ['game-copy/ts3native.asi.s'], fixesPackage: ['game-copy/ts3fixes.package.f'] }, 'pinReason jobs ignored');
  assert.deepEqual(needsOf(['native/ts3native/x.cpp', 'tools/harness/repro.ts'], pins), { native: true, ini: false, fixes: false, agent: false });
  assert.deepEqual(needsOf(['mods/ts3fixes/src/A.cs', 'mods/ts3agent/src/B.cs', 'native/ts3native/ts3native.ini'], pins), { native: false, ini: false, fixes: true, agent: true });

  const d = mkdtempSync(join(tmpdir(), 'propagate-test-')), repo = join(d, 'repo'), wt = join(d, 'wt'), pdir = join(d, 'pd'), main = join(d, 'main');
  const env0 = { ...process.env };
  try {
    mkdirSync(repo);
    const g = (cwd: string, ...x: string[]) => execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@example.invalid', ...x], { cwd, encoding: 'utf8', windowsHide: true, stdio: ['ignore', 'pipe', 'pipe'] }).trim();
    process.env.GIT_AUTHOR_NAME = process.env.GIT_COMMITTER_NAME = 't'; process.env.GIT_AUTHOR_EMAIL = process.env.GIT_COMMITTER_EMAIL = 't@example.invalid';
    process.env.PROPAGATE_USAGE_MAX = '1000';
    const w = (root: string, f: string, t: string) => { mkdirSync(dirname(join(root, f)), { recursive: true }); writeFileSync(join(root, f), t); };
    const db = (...n: string[]) => `{ "builds": [\n${n.map(x => `  {"name":"${x}","kind":"ini","sha256":"0","created":"x"}`).join(',\n')}\n] }\n`;
    g(repo, 'init', '-q', '-b', 'master'); g(repo, 'config', 'core.autocrlf', 'false');
    w(repo, 'native/ts3native/a.cpp', 'int a;\n'); w(repo, 'docs/index.md', '# Index\n- 1\n'); w(repo, 'docs/data/builds.json', db('base')); w(repo, 'other.txt', 'base\n');
    w(repo, 'q/line.json', JSON.stringify({ jobs: [{ asi: 'game-copy/ts3native.asi.s' }] }));
    g(repo, 'add', '-A'); g(repo, 'commit', '-qm', 'base');
    const fix = (b: string, files: Record<string, string>): Fix => { g(repo, 'checkout', '-qb', b, 'master'); for (const [f, t] of Object.entries(files)) w(repo, f, t); g(repo, 'add', '-A'); g(repo, 'commit', '-qm', b);
      const c = g(repo, 'rev-parse', 'HEAD'); g(repo, 'checkout', '-q', 'master'); return { at: 'x', branch: b, commit: c, kind: 'game', scope: 'line' }; };
    const f1 = fix('f1', { 'native/ts3native/a.cpp': 'int a;\nint fix1;\n' });
    const f2 = fix('f2', { 'docs/data/builds.json': db('base', 'f2'), 'docs/index.md': '# Index\n- 1\n- f2\n' });
    const f3 = fix('f3', { 'other.txt': 'fix3\n' }), f4 = fix('f4', { 'other.txt': 'fix4\n' });
    const fOut = { ...fix('f5', { 'x.txt': 'x\n' }), scope: 'elsewhere' };
    g(repo, 'worktree', 'add', '-q', '-b', 'lane', wt, 'master');
    w(wt, 'docs/data/builds.json', db('base', 'lane')); w(wt, 'docs/index.md', '# Index\n- 1\n- lane\n'); w(wt, 'other.txt', 'lane\n');
    g(wt, 'add', '-A'); g(wt, 'commit', '-qm', 'lane work');
    const l: Line = { key: 'k', name: 'line', cwd: wt, queue: 'q/line.json', spec: `${wt}:q/line.json`, chain: 'c' };
    const builds: Needs[] = [], logs: string[] = [], asked: string[] = [];
    lineDryRun(l, [['--only', 'a'], ['--only', 'b']], a => { asked.push(a.slice(2).join(' ')); return { status: 0, stdout: '', stderr: '' }; });
    assert.deepEqual(asked, ['--dry-run --only a', '--dry-run --only b']);
    assert.throws(() => lineDryRun(l, [['--only', 'a']], () => ({ status: 1, stdout: 'plan\n', stderr: 'Error: bad key\n  at f\n  at g\n  at h\n  at i\n' })), /^Error: queue\.ts --dry-run --only a: exit 1 \| Error: bad key \| at f \| at g \| at h \| at i$/);
    const o: Opts = { pdir, log: m => logs.push(m), build: (_l, n) => { builds.push(n); return n.native ? { set: `line-p${builds.length}`, built: ['asi'] } : undefined; },
      repin: (x, set) => w(x.cwd, x.queue, JSON.stringify({ jobs: [{ asi: `game-copy/ts3native.asi.${set}` }] })), push: () => 'pushed (stub)' };
    const st: LineState = { fails: {}, blocked: {} };
    // clean merge -> build of what it touched -> repin commit
    let r = propagateLine(l, [f1, fOut], st, o);
    assert.match(r, /merged \w{9}; set line-p1 \(asi\); pushed/, r); assert.equal(builds[0].native, true);
    assert.ok(isAncestor(wt, f1.commit) && !isAncestor(wt, fOut.commit), 'out-of-scope fix not merged');
    assert.match(readFileSync(join(wt, 'q/line.json'), 'utf8'), /line-p1/); assert.equal(st.lastGood, g(wt, 'rev-parse', 'HEAD'));
    assert.match(g(wt, 'log', '-1', '--format=%B'), /Assisted with AI\s*$/, 'trailers last');
    // ancestor skip: nothing merged, no build
    r = propagateLine(l, [f1], st, o); assert.match(r, /up to date/); assert.equal(builds.length, 1);
    // known conflicts: builds.json union by name, index.md keep both
    r = propagateLine(l, [f1, f2], st, o); assert.match(r, /merged \w{9}[;,]/, r); assert.equal(builds.length, 1, 'no native change: no build');
    const B = JSON.parse(readFileSync(join(wt, 'docs/data/builds.json'), 'utf8')).builds.map((b: Build) => b.name);
    assert.deepEqual(B, ['base', 'lane', 'f2']); assert.equal(readFileSync(join(wt, 'docs/index.md'), 'utf8'), '# Index\n- 1\n- lane\n- f2\n');
    // real conflict -> ticket -> agent stub resolves it
    const stub = join(d, 'agent-ok.js');
    writeFileSync(stub, `const {execFileSync:x}=require('child_process'),fs=require('fs');const [wt,c]=process.argv.slice(2);try{x('git',['merge','--no-edit',c],{cwd:wt,stdio:'ignore'})}catch{}fs.writeFileSync(wt+'/other.txt','lane+fix3\\n');x('git',['add','-A'],{cwd:wt});x('git',['commit','--no-edit'],{cwd:wt,stdio:'ignore'});`);
    process.env.PROPAGATE_AGENT_CMD = stub;
    r = propagateLine(l, [f3], st, o); assert.match(r, /merged \w{9} \(agent\)/, r);
    assert.equal(readFileSync(join(wt, 'other.txt'), 'utf8'), 'lane+fix3\n'); assert.ok(existsSync(join(pdir, `line-${short(f3.commit)}.md`)), 'ticket written');
    assert.match(readFileSync(join(pdir, `line-${short(f3.commit)}.md`), 'utf8'), /Conflicting files: other\.txt/);
    // agent fails -> second failure -> blocked, no merge left open, later runs skip it
    const bad = join(d, 'agent-bad.js'); writeFileSync(bad, 'process.exit(1)'); process.env.PROPAGATE_AGENT_CMD = bad;
    const head = g(wt, 'rev-parse', 'HEAD');
    r = propagateLine(l, [f4], st, o); assert.match(r, /BLOCKED \w{9}: conflict/, r); assert.ok(st.blocked[f4.commit] && !merging(wt) && g(wt, 'rev-parse', 'HEAD') === head);
    r = propagateLine(l, [f4], st, o); assert.match(r, /up to date; blocked \w{9}/, r);
    // --no-agent: first failure is a ticket only, the second run blocks
    const st2: LineState = { ...st, fails: {}, blocked: {} };
    r = propagateLine(l, [f4], st2, { ...o, noAgent: true }); assert.match(r, /conflict \w{9}: ticket/); assert.ok(!st2.blocked[f4.commit]);
    r = propagateLine(l, [f4], st2, { ...o, noAgent: true }); assert.match(r, /BLOCKED/);
    // build failure: merges stay, own edits restored, queue pin unchanged, lastGood kept so the next run retries the build
    const f6 = fix('f6', { 'native/ts3native/b.cpp': 'int b;\n' }), pinBefore = readFileSync(join(wt, 'q/line.json'), 'utf8'), lg = st.lastGood;
    r = propagateLine(l, [f6], st, { ...o, build: x => { w(x.cwd, 'docs/data/builds.json', '{}'); throw new Error('cl failed'); } });
    assert.match(r, /WARNING build failed, queue runs on its existing pin: cl failed/); assert.equal(readFileSync(join(wt, 'q/line.json'), 'utf8'), pinBefore);
    assert.equal(g(wt, 'status', '--porcelain', '--untracked-files=no'), '', 'own edits restored'); assert.equal(st.lastGood, lg); assert.ok(isAncestor(wt, f6.commit));
    r = propagateLine(l, [f6], st, o); assert.match(r, /set line-p\d/, 'next run rebuilds');
    // base drag: master moved on after the line was cut; a fix cut from the newer master brings only its own commit
    w(repo, 'm.txt', 'm\n'); g(repo, 'add', '-A'); g(repo, 'commit', '-qm', 'master moves on'); const M = g(repo, 'rev-parse', 'HEAD');
    const f7 = fix('f7', { 'f7.txt': '7\n' });
    assert.equal(fixBase(f7, wt), M, 'base = merge-base with master');
    r = propagateLine(l, [f7], st, o); assert.match(r, /merged \w{9}/, r);
    assert.ok(existsSync(join(wt, 'f7.txt')) && !existsSync(join(wt, 'm.txt')) && !isAncestor(wt, M), 'only the fix commits, not master');
    assert.match(g(wt, 'log', '-1', '--format=%B', '--', 'f7.txt'), /cherry picked from commit/);
    assert.match(propagateLine(l, [f7], st, o), /up to date/, 'applied by patch: not picked twice');
    // stacked lanes: the fix starts where its branch was cut from the parent lane, not at master
    g(repo, 'branch', 'parent', 'HEAD'); g(repo, 'checkout', '-q', 'parent'); w(repo, 'parent.txt', 'p\n'); g(repo, 'add', '-A'); g(repo, 'commit', '-qm', 'parent lane');
    g(repo, 'checkout', '-qb', 'child'); w(repo, 'child.txt', 'c\n'); g(repo, 'add', '-A'); g(repo, 'commit', '-qm', 'child fix');
    const child = g(repo, 'rev-parse', 'HEAD'), start = fixStart(repo, 'child', child, []);
    assert.equal(g(repo, 'diff', '--name-only', `${start}..${child}`), 'child.txt', 'only its own files');
    w(repo, 'child2.txt', 'd\n'); g(repo, 'add', '-A'); g(repo, 'commit', '-qm', 'second fix');
    assert.equal(fixStart(repo, 'child', g(repo, 'rev-parse', 'HEAD'), [{ branch: 'child', commit: child } as Fix]), child, 'a later fix starts after the earlier row');
    g(repo, 'branch', 'late', 'HEAD');
    assert.throws(() => fixStart(repo, 'late', g(repo, 'rev-parse', 'late'), []), /pass --base/, 'branch made on the finished fix: refuse');
    assert.throws(() => fixStart(repo, 'dev/gone', child, []), /pass --base/, 'no local branch: refuse');
    // CLI add without --base: the row gets fixStart's base (not the merge-base with master); a refusal writes nothing
    { const led = join(d, 'ledger-add.jsonl'); writeFileSync(led, '');
      const add = (b: string) => spawnSync(process.execPath, [import.meta.filename, 'add', b, '--kind', 'harness', '--scope', 'all'], { encoding: 'utf8', windowsHide: true, env: { ...process.env, PROPAGATE_LEDGER: led, PROPAGATE_REPO: repo } });
      let c = add('child'); assert.equal(c.status, 0, c.stderr); assert.equal(JSON.parse(readFileSync(led, 'utf8').trim()).base, g(repo, 'rev-parse', 'parent'), 'row.base = creation point');
      writeFileSync(led, ''); c = add('late'); assert.equal(c.status, 2); assert.match(c.stderr, /pass --base/); assert.equal(readFileSync(led, 'utf8'), '', 'refused add writes nothing'); }
    // the creation point is not where the fix starts: refused
    { const step = (f: string) => { w(repo, f, f); g(repo, 'add', '-A'); g(repo, 'commit', '-qm', f); return g(repo, 'rev-parse', 'HEAD'); };
      const refused = (b: string, why: string) => assert.throws(() => fixStart(repo, b, g(repo, 'rev-parse', b), []), /pass --base/, why);
      g(repo, 'checkout', '-q', 'parent'); g(repo, 'checkout', '-qb', 'seed'); step('pushed1.txt'); g(repo, 'update-ref', 'refs/remotes/dev/pushed', 'HEAD');
      g(repo, 'checkout', '-qb', 'pushed', 'dev/pushed'); step('pushed2.txt'); refused('pushed', 'checked out from its own remote branch');
      for (const b of ['reset', 'rebased', 'ffed', 'pulled']) g(repo, 'branch', b, 'parent');
      g(repo, 'checkout', '-q', 'parent'); step('parent2.txt');
      g(repo, 'checkout', '-q', 'reset'); g(repo, 'reset', '-q', '--hard', 'parent'); step('r.txt'); refused('reset', 'reset onto the moved parent');
      g(repo, 'checkout', '-q', 'rebased'); step('b.txt'); g(repo, 'rebase', '-q', 'parent'); refused('rebased', 'rebased onto the moved parent');
      g(repo, 'checkout', '-q', 'ffed'); g(repo, 'merge', '-q', '--ff-only', 'parent'); step('m.txt'); refused('ffed', 'fast-forward merge of the parent');
      g(repo, 'checkout', '-q', 'pulled'); step('u.txt'); g(repo, 'pull', '-q', '--rebase', '.', 'parent'); refused('pulled', 'pull --rebase onto the moved parent'); }
    g(repo, 'checkout', '-q', 'master');
    // a line that has the base gets a real merge
    const f7b = { ...f7, commit: f7.commit, base: g(wt, 'rev-parse', 'HEAD~0') }; assert.deepEqual(planFix(wt, f7b), { mode: 'merge' });
    // partial progress: clean fix, then a cherry-pick conflict: the clean one is still built, repinned, committed; the conflict is only aborted
    const f9 = fix('f9', { 'native/ts3native/c.cpp': 'int c;\n' }), f10 = fix('f10', { 'other.txt': 'fix10\n' }), nb = builds.length;
    r = propagateLine(l, [f9, f10], st, { ...o, noAgent: true });
    assert.match(r, /merged \w{9}; set line-p\d+ \(asi\).*conflict \w{9}: ticket/, r); assert.equal(builds.length, nb + 1);
    assert.ok(!merging(wt) && existsSync(join(wt, 'native/ts3native/c.cpp')) && !isAncestor(wt, f10.commit) && g(wt, 'status', '--porcelain', '--untracked-files=no') === '', 'f10 rolled back, f9 kept');
    assert.match(readFileSync(join(wt, 'q/line.json'), 'utf8'), new RegExp('line-p' + (nb + 1) + '"'));
    // a queue whose jobs all carry a pinReason: its pins still count and repin swaps them by text
    const allPinned = JSON.stringify({ jobs: [{ asi: 'game-copy/ts3native.asi.old', fixesPackage: 'game-copy/ts3fixes.package.old', pinReason: 'consolidated' }] });
    assert.deepEqual(queuePins(allPinned), { asi: ['game-copy/ts3native.asi.old'], fixesPackage: ['game-copy/ts3fixes.package.old'] });
    assert.deepEqual(queuePins(JSON.stringify({ jobs: [{ asi: 'a' }, { asi: 'b', pinReason: 'x' }] })), { asi: ['a'] }, 'baseline arms still ignored beside live jobs');
    assert.deepEqual(queuePins(JSON.stringify({ agentPackage: 'g', jobs: [{ fixesPackage: 'f', pinReason: 'x' }] })), { agentPackage: ['g'], fixesPackage: ['f'] }, 'top-level agentPackage does not hide all-pinReason job pins');
    // a pending ledger row never propagates and says so loudly (it used to log "missing")
    r = propagateLine(l, [{ at: 'x', branch: 'bugfix/p', commit: 'pending', kind: 'harness', scope: 'all; tools only' }], st, o); assert.match(r, /NOTE pending ledger row bugfix\/p has no sha/, r); assert.ok(!/BLOCKED|WARNING|conflict|missing/.test(r), 'a pending note must not match STALE_PROP / STALE_RE');
    // CLI on a temp ledger: add refuses pending, a free-text scope and a missing branch; fix-pending resolves a row to the branch tip
    // (needs a local master or main with a parent: a shallow CI checkout has none)
    const own = ['master', 'main'].find(b => spawnSync('git', ['rev-parse', '--verify', '-q', `${b}~1`], { cwd: MAIN_ROOT, windowsHide: true }).status === 0);
    if (!own) console.log('propagate self-test: CLI part skipped, no local master or main with a parent');
    else { const led = join(d, 'ledger.jsonl'), cli = (...x: string[]) => spawnSync(process.execPath, [import.meta.filename, ...x], { encoding: 'utf8', windowsHide: true, env: { ...process.env, PROPAGATE_LEDGER: led } });
      writeFileSync(led, '');
      let c = cli('add', own, '--kind', 'harness', '--scope', 'all', '--commit', 'pending'); assert.equal(c.status, 2); assert.match(c.stderr, /"pending" is refused/);
      c = cli('add', own, '--kind', 'harness', '--scope', 'tools and hooks only'); assert.equal(c.status, 2); assert.match(c.stderr, /tokens must be/);
      assert.equal(readFileSync(led, 'utf8'), '', 'refused adds write nothing');
      c = cli('add', own, '--kind', 'harness', '--scope', 'all; tools only', '--base', `${own}~1`); assert.equal(c.status, 0, c.stderr); assert.match(c.stdout, /main checkout gets this harness fix only through a merge/);
      assert.ok(isSha(JSON.parse(readFileSync(led, 'utf8').trim()).commit), 'row carries a real sha');
      writeFileSync(led, JSON.stringify({ at: '2026-12-01T00:00:00', branch: own, commit: 'pending', kind: 'harness', scope: 'all' }) + '\n' + JSON.stringify({ at: 'x', branch: 'bugfix/no-such-branch-zz', commit: 'pending', kind: 'harness', scope: 'all' }) + '\n');
      c = cli('fix-pending', '--dry-run'); assert.match(c.stdout, /1 row\(s\) resolved \(dry run\); unresolved \(branch gone\): bugfix\/no-such-branch-zz/, c.stdout + c.stderr); assert.match(readFileSync(led, 'utf8'), /"pending"/, 'dry run writes nothing');
      c = cli('fix-pending'); const rows = readFileSync(led, 'utf8').trim().split('\n').map(x => JSON.parse(x)); assert.ok(isSha(rows[0].commit) && rows[1].commit === 'pending', c.stdout + c.stderr); }
    // dirty worktree is left alone
    w(wt, 'other.txt', 'dirty\n'); assert.match(propagateLine(l, [f1], st, o), /skip: uncommitted/); g(wt, 'checkout', '--', 'other.txt');
    // gated queue: nothing merged, built or repinned, one line names it and the fixes; a waived gate propagates as before
    { const f11 = fix('f11', { 'native/ts3native/d.cpp': 'int d;\n' }), n = builds.length;
      const gate = (extra: object) => { w(wt, 'q/line.json', JSON.stringify({ ...JSON.parse(readFileSync(join(wt, 'q/line.json'), 'utf8')), ...extra })); g(wt, 'commit', '-qam', 'gate'); };
      gate({ gateBranch: 'bugfix/missing-conflict-1208' }); // words of STALE_PROP / STALE_RE in the branch name must not reach the line
      const at = g(wt, 'rev-parse', 'HEAD'), pin = readFileSync(join(wt, 'q/line.json'), 'utf8'), rows = readFileSync(join(wt, 'docs/data/builds.json'), 'utf8'), lg2 = st.lastGood;
      r = propagateLine(l, [f1, f11], st, o); assert.equal(r, `line: gated queue, left as is; fixes not taken: ${short(f11.commit)}`); assert.doesNotMatch(r, /BLOCKED|WARNING|conflict|missing/);
      assert.equal(g(wt, 'rev-parse', 'HEAD'), at); assert.equal(readFileSync(join(wt, 'q/line.json'), 'utf8'), pin); assert.equal(readFileSync(join(wt, 'docs/data/builds.json'), 'utf8'), rows);
      assert.ok(builds.length === n && st.lastGood === lg2 && g(wt, 'status', '--porcelain', '--untracked-files=no') === '');
      gate({ gateWaived: 'test-only change' });
      r = propagateLine(l, [f11], st, o); assert.match(r, /merged \w{9}; set line-p\d+ \(asi\)/, r); assert.ok(existsSync(join(wt, 'native/ts3native/d.cpp'))); }
    // lines: waiting queues of live chains only; a worktree with a running queue and the main checkout are skipped
    const qd = join(d, 'queue'); mkdirSync(qd);
    const ch = (n: string, pid: number, qs: [string, string][], extra = {}) => writeFileSync(join(qd, `chain-${n}.json`), JSON.stringify({ name: n, pid, queues: qs.map(([cwd, s]) => ({ spec: `${cwd}:q/${n}.json`, cwd, queue: `q/${n}-${s}.json`, status: s })), ...extra }));
    ch('a', 1, [[join(d, 'A'), 'run'], [join(d, 'A'), 'wait']]); ch('b', 2, [[join(d, 'B'), 'done'], [join(d, 'B'), 'wait']]); ch('c', 3, [[main, 'wait']]); ch('dead', 4, [[join(d, 'C'), 'wait']]); ch('e', 5, [[join(d, 'E'), 'wait']], { ended: 'x' });
    const ls = listLines(qd, main, pid => pid !== 4);
    assert.deepEqual(ls.lines.map(x => x.name), ['b-wait']); assert.equal(ls.skipped.length, 2, ls.skipped.join(' | '));
    assert.ok(ls.skipped.some(x => /a queue runs in/.test(x)) && ls.skipped.some(x => /main checkout/.test(x)));
    ch('f', 6, [[join(d, 'F'), 'wait']]); { const p = join(qd, 'chain-f.json'), s = JSON.parse(readFileSync(p, 'utf8')); s.queues[0].queue = join(d, 'F', 'q', 'f.json'); writeFileSync(p, JSON.stringify(s)); }
    assert.equal(listLines(qd, main, pid => pid === 6).lines[0].queue, 'q/f.json', 'full queue path: relative, not joined twice onto the worktree');
    // --line of a stopped / never-armed chain: taken by spec; refused while a queue.ts (chain or owner registry) runs there
    mkdirSync(join(d, 'S', 'q'), { recursive: true }); writeFileSync(join(d, 'S', 'q', 's.json'), '{}');
    const sl = standaloneLine(`${join(d, 'S')}:q/s.json`, main, listLines(qd, main, pid => pid !== 4, new Map()).running);
    assert.ok(typeof sl !== 'string' && sl.cwd === resolve(join(d, 'S')) && sl.queue === 'q/s.json' && sl.name === 's', String(sl));
    assert.match(standaloneLine(`${join(d, 'S')}:q/s.json`, main, listLines(qd, main, () => true, new Map([[7, join(d, 'S')]])).running) as string, /a queue runs in/);
    assert.match(standaloneLine(`${join(d, 'A')}:q/a.json`, main, ls.running) as string, /a queue runs in/, 'chain run status refuses too');
    assert.match(standaloneLine(`${main}:q/s.json`, main, new Set()) as string, /main checkout/);
    assert.match(standaloneLine(`${join(d, 'S')}:q/none.json`, main, new Set()) as string, /no q\/none\.json/);
  } finally {
    for (const k of ['PROPAGATE_AGENT_CMD', 'PROPAGATE_USAGE_MAX', 'GIT_AUTHOR_NAME', 'GIT_COMMITTER_NAME', 'GIT_AUTHOR_EMAIL', 'GIT_COMMITTER_EMAIL']) if (env0[k] === undefined) delete process.env[k]; else process.env[k] = env0[k];
    rmSync(d, { recursive: true, force: true });
  }
  console.log('propagate self-test ok');
}

if (process.argv[1] && resolve(process.argv[1]) === resolve(import.meta.filename)) { if (process.argv.includes('--self-test')) selfTest(); else main(process.argv.slice(2)); }
