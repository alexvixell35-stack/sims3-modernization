// Repin every not-started queue to a registered build set (AGENTS.md "Token discipline" (4): a script, not an agent).
//   node tools/harness/repin.ts <build-set> [--queues <glob>] [--dry-run] [--include-pinned]
//   node tools/harness/repin.ts --self-test
// A build set is the tag <set> of docs/data/builds.json entries ts3native.asi.<set>, ts3native.ini.<set>, ts3fixes.package.<set>
// (or a lane's ts3fixes.<set>) and ts3agent.package.<set>; each key is only repinned when its entry exists, at least one must.
// --include-pinned: a fold takes lane pins over (lane jobs carry a pinReason because their asi is older): every pinReason is
// dropped and those jobs repinned too (far-rh-l1-1210 12-10: plain repin skipped them, "repinned" by hand).
// Per job it sets asi / iniBase / fixesPackage / fixesBuild / agentPackage (game-copy/ts3... paths; "tested" stays) and moves the
// ts3native version read-back: logRequire / logForbid / regexCases keys `^ts3native <ver> ` and their match lines.
// Skipped: queues with results (jsonl rows or a results md: started), a queue-level "repin": false, and jobs with a "pinReason"
// (deliberate release / baseline / old-build pins, queue.ts pinWarnings). All checks of queue.ts parse (regexCases, version
// pin) run as `queue.ts <file> --dry-run` on the new text first; a failing queue is left untouched.
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { appendFileSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, relative, resolve } from 'node:path';

const ROOT = join(import.meta.dirname, '..', '..');
const mainRoot = (() => { try { return dirname(execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { windowsHide: true, cwd: ROOT, encoding: 'utf8', timeout: 15000 }).trim()); } catch { return ROOT; } })();

export type Build = { name: string; kind?: string; version?: string; tuning?: Record<string, unknown> };
const KEYS: Record<string, string> = { asi: 'native.asi', iniBase: 'native.ini', fixesPackage: 'fixes.package', fixesBuild: 'fixes.package', agentPackage: 'agent.package' };
const VAL = /^((?:game-copy\/)?ts3(?:native\.asi|native\.ini|fixes\.package|agent\.package)\.)(.+)$/;
const reEsc = (v: string) => v.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const jsonFrag = (s: string) => JSON.stringify(s).slice(1, -1);
const tag = (v: string) => { const m = VAL.exec(v); return m ? m[2] : undefined; };
// a pinned unit keeps its build: pinReason (release / old-build pin, queue.ts pinWarnings) or keepPin (a baseline arm; --include-pinned keeps it too)
const pinned = (o: any) => !!(o.pinReason || o.keepPin);
// mutant: ["variant of other kind stamped", "&& /^ts3fixes\\./.test(b.name))", ")"]
// mutant: ["keepPin not a pin", "!!(o.pinReason || o.keepPin)", "!!o.pinReason"]
// mutant: ["dead chain still runs", "s.ended || s.stopped || !live(s)", "s.ended || s.stopped"]
// mutant: ["done queue still a candidate", "q.status !== 'done') {", "true) {"]
// mutant: ["repin false still pins", "if (json.repin === false) return [];", ""]
// mutant: ["pending taken twice", "|| m.remaining) return undefined", ") return undefined"]
// mutant: ["started queue repinned", "if (st) { rows.push", "if (false) { rows.push"]
// mutant: ["inline read-back left alone", "of [' ', ',', ')', ';', '\"']) out", "of [' ']) out"]

// glob (* and ?) over the queue file base name, without .json
export const globRe = (g: string) => new RegExp('^' + g.replace(/\.json$/, '').split('*').map(p => p.split('?').map(reEsc).join('.')).join('.*') + '$');

type Plan = { pairs: [string, string][]; oldTags: string[]; notes: string[]; refuse: string[] };
// A fixes package is often a tuning variant of its set (<set>-arrive: kCloudedVenues + kCloudedVenueRouteHook off for the lever-off
// arrive job). Repinning it to the plain <set> silently drops the job's premise (bp-clouded-arrive 1209 ran with the lever on), so the
// new name is the <set> or <set>-* fixes package whose builds.json tuning differs from the old one in the fewest switches (tie: the
// shorter name, so the plain <set> first). An old package without a tuning record keeps the plain <set>.
const tuneDiff = (a: Record<string, unknown>, b: Record<string, unknown>) =>
  [...new Set([...Object.keys(a), ...Object.keys(b)])].filter(k => JSON.stringify(a[k] ?? false) !== JSON.stringify(b[k] ?? false)).length;
export function fixesTarget(oldName: string, set: string, byName: Map<string, Build>): string {
  const base = `ts3fixes.package.${set}`, old = byName.get(oldName)?.tuning;
  if (!old) return base;
  const cands = [...byName.values()].filter(b => b.tuning && (b.name === base || b.name.startsWith(base + '-')));
  return cands.map(b => ({ n: b.name, d: tuneDiff(old, b.tuning!) }))
    .sort((x, y) => x.d - y.d || x.n.length - y.n.length || x.n.localeCompare(y.n))[0]?.n ?? base;
}
// N12: a variant of the old set (<oldset>-x) differs from its plain package in some switches; the target must carry the same values for
// them, else the premise is lost. Returns the missing-variant text, or undefined when fine (not a variant, or no tuning records).
// A nested variant (<oldset>-s2-mrp) is compared with every '-' prefix that has a tuning record (<oldset>-s2 and <oldset>): against the
// nearest one only, the switches -s2 itself set would go unnoticed.
// mutant: ["variant gap never found", "return bad.size ? ", "return false ? "]
// mutant: ["gap ignored in repinText", "if (gap) { plan.refuse.push(gap); continue; }", ""]
// mutant: ["nearest plain package only", "if (!plain) continue;", "if (!plain || i < parts.length - 1) continue;"]
// mutant: ["outermost plain package only", "if (!plain) continue;", "if (!plain || i > 1) continue;"]
export function variantGap(oldName: string, to: string, byName: Map<string, Build>): string | undefined {
  const old = byName.get(oldName)?.tuning, tgt = byName.get(`ts3fixes.package.${to}`)?.tuning;
  if (!old) return undefined;
  const parts = oldName.split('-'), bad = new Set<string>();
  for (let i = parts.length - 1; i >= 1; i--) {
    const plain = byName.get(parts.slice(0, i).join('-'))?.tuning;
    if (!plain) continue;
    for (const k of new Set([...Object.keys(old), ...Object.keys(plain)])) {
      const v = JSON.stringify(old[k] ?? false);
      if (v !== JSON.stringify(plain[k] ?? false) && v !== JSON.stringify(tgt?.[k] ?? false)) bad.add(k);
    }
  }
  return bad.size ? `${oldName} sets ${[...bad].join(', ')} but ts3fixes.package.${to} does not: build the variant, builds.ts add, register again` : undefined;
}
// what one unit (job object or the queue's non-job keys) changes: [old, new] string pairs on JSON text fragments
function unitPairs(u: any, set: string, byName: Map<string, Build>, plan: Plan, skipTags: Set<string>) {
  const walk = (o: any) => {
    if (!o || typeof o !== 'object' || pinned(o)) return; // nested pinned objects (a smoke job) stay
    for (const [k, v] of Object.entries(o)) {
      if (typeof v === 'string' && KEYS[k]) {
        const m = VAL.exec(v);
        if (!m || !v.replace(/^game-copy\//, '').startsWith(`ts3${KEYS[k]}.`)) continue;
        if (!byName.has(`ts3${KEYS[k]}.${set}`)) { plan.notes.push(`${k}: no ts3${KEYS[k]}.${set}`); continue; }
        const to = KEYS[k] === 'fixes.package' ? fixesTarget(`ts3fixes.package.${m[2]}`, set, byName).slice('ts3fixes.package.'.length) : set;
        if (m[2] === to) continue;
        if (KEYS[k] === 'fixes.package') { const gap = variantGap(`ts3fixes.package.${m[2]}`, to, byName); if (gap) { plan.refuse.push(gap); continue; } }
        if (to !== set) plan.notes.push(`${k}: variant ${to} (tuning closest to ${m[2]})`);
        plan.pairs.push([JSON.stringify(v), JSON.stringify(m[1] + to)]);
        if (k === 'asi') { skipTags.add(m[2]); plan.oldTags.push(m[2]); }
      } else if (v && typeof v === 'object') walk(v);
    }
  };
  walk(u);
}
// version read-back pairs (regex-escaped form inside keys, plain form in `ts3native <ver> ` lines)
function versionPairs(oldVers: string[], newVer: string): [string, string][] {
  const out: [string, string][] = [];
  for (const o of oldVers) if (o !== newVer) {
    out.push([jsonFrag(reEsc(o)), jsonFrag(reEsc(newVer))]);
    out.push([jsonFrag(o.replace(/\./g, '[.]')), jsonFrag(newVer.replace(/\./g, '[.]'))]); // `[.]` form (modplaced queues)
    // plain read-back anywhere in a line (`diag: world load #1, ... ts3native <ver>, mods ...`); the delimiter keeps <ver>2 untouched
    for (const d of [' ', ',', ')', ';', '"']) out.push([`ts3native ${jsonFrag(o)}${d}`, `ts3native ${jsonFrag(newVer)}${d}`]); // d is JSON text: `"` ends the string
  }
  return out;
}
const apply = (t: string, pairs: [string, string][]) => pairs.reduce((s, [a, b]) => s.split(a).join(b), t);
const deepMap = (x: any, f: (s: string) => string): any =>
  x && typeof x === 'object' && pinned(x) ? x : typeof x === 'string' ? JSON.parse(f(JSON.stringify(x))) : Array.isArray(x) ? x.map(y => deepMap(y, f))
    : x && typeof x === 'object' ? Object.fromEntries(Object.entries(x).map(([k, v]) => [JSON.parse(f(JSON.stringify(k))), deepMap(v, f)])) : x;

export type Result = { status: 'ok' | 'same' | 'skip' | 'fail'; why: string; text?: string; oldBuild: string };
// new queue text for build set `set`; pure (no file access)
export function repinText(text: string, set: string, builds: Build[], includePinned = false): Result {
  // lane ts3fixes builds are registered as ts3fixes.<tag> for the file game-copy/ts3fixes.package.<tag>
  const byName = new Map(builds.map(b => /^ts3fixes\.(?!package\.)/.test(b.name) ? { ...b, name: b.name.replace(/^ts3fixes\./, 'ts3fixes.package.') } : b).map(b => [b.name, b]));
  const asiNew = byName.get(`ts3native.asi.${set}`);
  if (!Object.values(KEYS).some(k => byName.has(`ts3${k}.${set}`))) return { status: 'fail', why: `no ts3native.asi / ini / fixes / agent .${set} in builds.json`, oldBuild: '-' };
  if (includePinned && text.includes('"pinReason"')) {
    const nl = text.includes('\r\n') ? '\r\n' : '\n', j0 = JSON.parse(text);
    const fmt = [2, 1, 4, '\t'].find(ind => { const s = JSON.stringify(j0, null, ind).replace(/\n/g, nl); return s === text || s + nl === text; });
    if (fmt === undefined) return { status: 'skip', why: '--include-pinned needs a JSON.stringify-formatted file: repin by hand', oldBuild: '-' };
    return repinText(JSON.stringify(j0, (k, v) => k === 'pinReason' ? undefined : v, fmt).replace(/\n/g, nl) + (text.endsWith(nl) ? nl : ''), set, builds);
  }
  const json = JSON.parse(text);
  if (json.repin === false) return { status: 'skip', why: 'repin: false', oldBuild: '-' };
  const jobs: any[] = Array.isArray(json) ? json : json.jobs;
  const rest = Array.isArray(json) ? {} : { ...json, jobs: undefined };
  const live = jobs.filter(j => !pinned(j)), pinnedJobs = jobs.filter(j => pinned(j));
  const plan: Plan = { pairs: [], oldTags: [], notes: [], refuse: [] };
  const oldTags = new Set<string>();
  for (const u of [...live, rest]) unitPairs(u, set, byName, plan, oldTags);
  if (plan.refuse.length) return { status: 'skip', why: `missing tuning variant, queue stays on its old set: ${[...new Set(plan.refuse)].join('; ')}`, oldBuild: [...oldTags].join(',') || '-' };
  if (!live.length && !plan.pairs.length) return { status: 'skip', why: 'all jobs have pinReason', oldBuild: [...new Set(jobs.map(j => tag(j.asi)))].join(',') };
  const oldVers = [...oldTags].map(t => byName.get(`ts3native.asi.${t}`)?.version).filter((v): v is string => !!v);
  const pairs = [...new Map([...plan.pairs, ...(asiNew?.version ? versionPairs(oldVers, asiNew.version) : [])]).entries()];
  const oldBuild = [...oldTags].join(',') || '-';
  if (!pairs.length) return { status: 'same', why: `already on ${set}${plan.notes.length ? ` (${plan.notes.join('; ')})` : ''}`, oldBuild: set };
  const nested: any[] = [];
  JSON.stringify(rest, (_k, v) => { if (v && pinned(v)) nested.push(v); return v; });
  const pinnedText = JSON.stringify(pinnedJobs) + JSON.stringify(nested);
  const mixed = pairs.some(([a]) => pinnedText.includes(a));
  let out: string;
  if (!mixed) out = apply(text, pairs);
  else { // a pinned job shares a string: rewrite the live jobs only, needs a format JSON.stringify reproduces
    const nl = text.includes('\r\n') ? '\r\n' : '\n';
    const fmt = [2, 1, 4, '\t'].find(ind => { const s = JSON.stringify(json, null, ind).replace(/\n/g, nl); return s === text || s + nl === text; });
    if (fmt === undefined) return { status: 'skip', why: 'a pinned job shares the old build and the file is not JSON.stringify-formatted: repin by hand', oldBuild };
    const f = (s: string) => apply(s, pairs);
    const j2 = Array.isArray(json) ? json.map(j => pinned(j) ? j : deepMap(j, f))
      : { ...deepMap(rest, f), jobs: json.jobs.map((j: any) => pinned(j) ? j : deepMap(j, f)) };
    if (!Array.isArray(json)) for (const k of Object.keys(json)) if (j2[k] === undefined) delete j2[k];
    out = JSON.stringify(Array.isArray(json) ? j2 : Object.fromEntries(Object.keys(json).map(k => [k, j2[k]])), null, fmt).replace(/\n/g, nl) + (text.endsWith(nl) ? nl : '');
  }
  JSON.parse(out);
  return out === text ? { status: 'same', why: 'no change', oldBuild } : { status: 'ok', why: plan.notes.join('; ') || 'repinned', text: out, oldBuild };
}

// a queue is started when it has results rows or a results md (queue.ts: probe-out/queue/<name>-<date>.jsonl, docs/data/results/<date>-queue-<name>[.machine].md)
export function started(name: string, roots: string[]): string | undefined {
  const j = new RegExp(`^${reEsc(name)}-\\d{4}-\\d\\d-\\d\\d\\.jsonl$`), m = new RegExp(`^\\d{4}-\\d\\d-\\d\\d-queue-${reEsc(name)}(\\.[\\w-]+)?\\.md$`);
  for (const r of roots) {
    for (const [d, re] of [[join(r, 'probe-out', 'queue'), j], [join(r, 'docs', 'data', 'results'), m]] as [string, RegExp][]) {
      if (!existsSync(d)) continue;
      const hit = readdirSync(d).find(f => re.test(f) && (d.endsWith('queue') ? readFileSync(join(d, f), 'utf8').trim() !== '' : true));
      if (hit) return hit;
    }
  }
  return undefined;
}

// queue.ts parse checks (regexCases, version pin, missing files) on a queue file, for the jobs `flags` (--only / --from) select: '' or the reason it fails
export function queueDryRun(file: string, flags: string[] = []): string {
  try { execFileSync(process.execPath, [join(ROOT, 'tools', 'harness', 'queue.ts'), file, '--dry-run', ...flags], { windowsHide: true, cwd: ROOT, stdio: 'pipe', timeout: 600000, maxBuffer: 64 << 20, env: { ...process.env, TS3_AUDIT_EXIT: '0' } }); return ''; } // audit V lines print, they do not fail a repin
  catch (e) { return dryRunWhy(e, flags); }
}
// The whole stderr (the 3 last lines were only stack frames, 2026-12-12), plus the problem lines of stdout: queue.ts prints its
// `reach: ERROR` lines there and leaves stderr empty (an empty Buffer is truthy, so `stderr || stdout` gave no reason at all).
// mutant: ["stdout problems lost", "/\\bERROR\\b|\\bFAIL|refus|MISSING|^preflight/.test(l)", "false"]
// mutant: ["stderr cut", "[...err, ", "[...err.slice(-3), "]
export function dryRunWhy(e: any, flags: string[] = []): string {
  const lines = (b: unknown) => String(b ?? '').split(/\r?\n/).map(l => l.trimEnd()).filter(Boolean);
  const err = lines(e.stderr), out = lines(e.stdout), hits = out.filter(l => /\bERROR\b|\bFAIL|refus|MISSING|^preflight/.test(l));
  const text = [...err, ...(hits.length || err.length ? hits : out.slice(-20))];
  return `${['queue.ts --dry-run', ...flags].join(' ')}: ${e.code === 'ETIMEDOUT' ? 'timeout 600 s' : `exit ${e.status ?? e.code}`}\n${(text.length ? text : [String(e.message)]).map(l => '    ' + l).join('\n')}`;
}
// The flag sets this queue file is started with: `?--only=..` of its entries in live chains and of the backlog scripts (<NN>-x.sh,
// .sh.hold) that name it. A job no launcher runs must not refuse a repin (rv-saveload without its save, 2026-12-12). Every launcher
// narrows = one dry-run per set; no launcher, or one that runs the whole queue = the whole queue ([[]]).
// mutant: ["whole-queue launcher ignored", "out.some(f => !narrow(f))", "false"]
// mutant: ["script of another worktree used", "wts.length ? wts.includes(basename(cwd)) : !/worktrees[\\\\/]/.test(cwd)", "true"]
export function launchFlags(file: string, cwd: string, queueDir: string, live: (s: { name: string; pid?: number }) => boolean = s => !s.pid || alive(s.pid)): string[][] {
  const out: string[][] = [], narrow = (f: string[]) => f.includes('--only') || f.includes('--from');
  for (const s of liveChains(queueDir, live)) for (const q of s.queues) if (q.status !== 'done' && norm(resolve(q.cwd, q.queue)) === norm(file)) out.push(q.flags ?? []);
  const b = join(queueDir, 'backlog'), re = new RegExp(`(?<![\\w.-])${reEsc(basename(file, '.json'))}(?:\\.json)?(?:\\?(--[^\\s"'\`)]+))?(?![\\w.-])`, 'g');
  for (const f of existsSync(b) ? readdirSync(b).filter(f => /\.sh(\.hold)?$/.test(f)).sort() : []) {
    const text = readFileSync(join(b, f), 'utf8').replace(/^\s*#.*$/gm, ''), wts = [...text.matchAll(/worktrees[\\/]([\w.-]+)/g)].map(m => m[1]);
    if (!(wts.length ? wts.includes(basename(cwd)) : !/worktrees[\\/]/.test(cwd))) continue; // same queue name in another checkout
    for (const m of text.matchAll(re)) out.push((m[1] ?? '').split('&').filter(Boolean).flatMap(kv => { const i = kv.indexOf('='); return i < 0 ? [kv] : [kv.slice(0, i), kv.slice(i + 1)]; })); // chain.ts splitFlags
  }
  return !out.length || out.some(f => !narrow(f)) ? [[]] : [...new Map(out.map(f => [f.join(' '), f])).values()];
}
const dryRuns = (t: string, sets: string[][], check: (file: string, flags: string[]) => string) => sets.map(f => check(t, f)).filter(Boolean).join('\n');
const checkedNote = (sets: string[][]) => sets[0].length ? ` (checked ${sets.map(f => f.join(' ')).join('; ')})` : '';

// ---- lineage auto-repin (docs/1010): `builds.ts register <set> --lineage <l>` runs `repin.ts --auto <set>` ----
// A set's entries carry `lineage` (integration, a lane name); a newer set supersedes every set of its lineage registered before it
// (builds.json order). --auto repins each not-started queue whose live (not pinReason / keepPin) jobs pin a superseded set:
// tools/harness/queues/*.json and probe-out/queue/backlog/*.json without results, and every waiting queue of a live chain
// (chain-<name>.json, its worktree's file). All dry-runs first: one failure = nothing written. The running queue of a chain is never
// rewritten: its repinned copy <name>-rp-<set>.json goes beside it with a marker repin-pending-<name>.json; queue.ts stops at the
// next job boundary and writes the remaining job ids into the marker (takePending), chain.ts runs them from the copy next (pendingNext).
type LBuild = Build & { lineage?: string };
const SET_RE = /^ts3(?:native\.asi|native\.ini|fixes\.package|fixes|agent\.package)\.(.+)$/;
export const setOf = (name: string) => SET_RE.exec(name)?.[1];
// the entries `register <set>` stamps: the set itself and its ts3fixes tuning variants <set>-* (fixesTarget)
export const setEntries = (builds: LBuild[], set: string) =>
  builds.filter(b => { const s = setOf(b.name); return s === set || (!!s && s.startsWith(set + '-') && /^ts3fixes\./.test(b.name)); });
export function superseded(builds: LBuild[], set: string): string[] {
  const own = setEntries(builds, set), lin = own.find(b => b.lineage)?.lineage;
  if (!lin) return [];
  const first = builds.indexOf(own[0]);
  return [...new Set(builds.slice(0, first).filter(b => b.lineage === lin).map(b => setOf(b.name)).filter((s): s is string => !!s && s !== set))];
}
// set tags pinned by a queue's live units (pinned jobs, nested pinned objects and repin: false queues pin nothing)
export function livePins(text: string): string[] {
  const json = JSON.parse(text), out = new Set<string>();
  if (json.repin === false) return [];
  const walk = (o: any) => {
    if (!o || typeof o !== 'object' || pinned(o)) return;
    for (const [k, v] of Object.entries(o)) { if (typeof v === 'string' && KEYS[k]) { const t = tag(v); if (t) out.add(t); } else if (v && typeof v === 'object') walk(v); }
  };
  walk(json);
  return [...out];
}
const alive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e: any) { return e.code === 'EPERM'; } };
export type Cand = { file: string; cwd: string; chain?: string; running?: boolean };
const norm = (p: string) => resolve(p).toLowerCase();
// states of the chains that still run; a dead chain runs nothing more
function liveChains(queueDir: string, live: (s: { name: string; pid?: number }) => boolean): any[] {
  const out: any[] = [];
  for (const f of existsSync(queueDir) ? readdirSync(queueDir).filter(f => /^chain-.+\.json$/.test(f)).sort() : []) {
    let s: any; try { s = JSON.parse(readFileSync(join(queueDir, f), 'utf8')); } catch { continue; }
    if (!s?.queues || s.ended || s.stopped || !live(s)) continue;
    out.push(s);
  }
  return out;
}
// every queue file that may still run: running / waiting chain queues first (chain state decides), then queue and backlog files
export function candidates(root: string, queueDir: string, live: (s: { name: string; pid?: number }) => boolean = s => !s.pid || alive(s.pid)): Cand[] {
  const out = new Map<string, Cand>();
  for (const s of liveChains(queueDir, live)) {
    for (const q of s.queues) if (q.status !== 'done') { const file = resolve(q.cwd, q.queue); if (!out.has(norm(file))) out.set(norm(file), { file, cwd: q.cwd, chain: s.name, running: q.status === 'run' }); }
  }
  for (const d of [join(root, 'tools', 'harness', 'queues'), join(queueDir, 'backlog')])
    for (const f of existsSync(d) ? readdirSync(d).filter(f => f.endsWith('.json')).sort() : []) { const file = join(d, f); if (!out.has(norm(file))) out.set(norm(file), { file, cwd: root }); }
  return [...out.values()];
}
export const pendingPath = (queueDir: string, name: string) => join(queueDir, `repin-pending-${name}.json`);
export type Pending = { queue: string; repinned: string; cwd: string; set: string; chain?: string; at: string; remaining?: string[] };
export type AutoOpts = { root: string; queueDir: string; builds: LBuild[]; dryRun?: boolean; startedRoots?: string[]; check?: (file: string, flags: string[]) => string; now?: string; live?: (s: { name: string; pid?: number }) => boolean };
export type AutoRow = { file: string; old: string; result: string };
export function autoRepin(set: string, o: AutoOpts): { rows: AutoRow[]; fails: number; wrote: string[] } {
  const sup = superseded(o.builds, set), rows: AutoRow[] = [], wrote: string[] = [];
  if (!sup.length) return { rows: [{ file: '-', old: '-', result: `nothing to do: ${set} has no lineage or supersedes no set` }], fails: 0, wrote };
  const plans: { c: Cand; text: string; old: string }[] = [], mineTags = new Set([set, ...setEntries(o.builds, set).map(b => setOf(b.name))]);
  for (const c of candidates(o.root, o.queueDir, o.live)) {
    let text: string, pins: string[];
    try { text = readFileSync(c.file, 'utf8'); pins = livePins(text); } catch (e) { if (c.chain) rows.push({ file: c.file, old: '-', result: `skip: unreadable (${(e as Error).message.slice(0, 120)})` }); continue; }
    const old = pins.filter(p => sup.includes(p));
    if (!old.length) continue; // pins another lineage, a newer set, or only pinned jobs
    // repinText moves every live job: a queue that also pins a set of another lineage (or a newer one) is left to a hand repin
    const other = pins.filter(p => !mineTags.has(p) && !sup.includes(p) && setEntries(o.builds, p).some(b => b.lineage));
    if (other.length) { rows.push({ file: c.file, old: old.join(','), result: `skip: also pins ${other.join(',')} (another lineage or newer): repin by hand` }); continue; }
    if (!c.chain) { const st = started(basename(c.file, '.json'), o.startedRoots ?? [o.root]); if (st) { rows.push({ file: c.file, old: old.join(','), result: `skip: started (${st})` }); continue; } }
    let r: Result;
    try { r = repinText(text, set, o.builds); } catch (e) { r = { status: 'fail', why: `parse: ${(e as Error).message}`, oldBuild: '-' }; }
    if (r.status !== 'ok') { rows.push({ file: c.file, old: old.join(','), result: `${r.status}: ${r.why}` }); continue; }
    plans.push({ c, text: r.text!, old: old.join(',') });
  }
  const tmp = mkdtempSync(join(tmpdir(), 'repin-auto-'));
  try {
    for (const p of plans) {
      const t = join(tmp, basename(p.c.file)); writeFileSync(t, p.text);
      // mutant: ["auto dry-run ignores --only", "dryRuns(t, sets, o.check", "dryRuns(t, [[]], o.check"]
      const sets = launchFlags(p.c.file, p.c.cwd, o.queueDir, o.live), why = dryRuns(t, sets, o.check ?? queueDryRun);
      rows.push({ file: p.c.file, old: p.old, result: why ? `fail: ${why}` : p.c.running ? `pending: running in chain ${p.c.chain}, remaining jobs move at the next job boundary` : `OK${checkedNote(sets)}` });
    }
  } finally { rmSync(tmp, { recursive: true, force: true }); }
  const fails = rows.filter(r => r.result.startsWith('fail')).length;
  if (fails || o.dryRun) { if (fails) rows.push({ file: '-', old: '-', result: `REFUSED: ${fails} failure(s), no queue written` }); return { rows, fails, wrote }; }
  const mine = setEntries(o.builds, set);
  for (const p of plans) {
    const name = basename(p.c.file, '.json');
    if (p.c.running) {
      const repinned = join(dirname(p.c.file), `${name}-rp-${set}.json`);
      writeFileSync(repinned, p.text); wrote.push(repinned);
      const m: Pending = { queue: p.c.file, repinned, cwd: p.c.cwd, set, chain: p.c.chain, at: o.now ?? new Date().toISOString().slice(0, 19) };
      writeFileSync(pendingPath(o.queueDir, name), JSON.stringify(m, null, 1)); wrote.push(pendingPath(o.queueDir, name));
    } else { writeFileSync(p.c.file, p.text); wrote.push(p.c.file); }
    // a worktree line checks its pins against its own builds.json: give it the new set's entries
    const db = join(p.c.cwd, 'docs', 'data', 'builds.json');
    if (norm(p.c.cwd) !== norm(o.root) && existsSync(db)) {
      const have: LBuild[] = JSON.parse(readFileSync(db, 'utf8')).builds, add = mine.filter(b => !have.some(h => h.name === b.name));
      if (add.length) { writeFileSync(db, `{ "builds": [\n${[...have, ...add].map(b => `  ${JSON.stringify(b)}`).join(',\n')}\n] }\n`); wrote.push(db); }
    }
  }
  return { rows, fails, wrote };
}
// queue.ts, after a job, before the next: a marker for this queue file and not taken yet = stop here; the remaining ids go into it
export function takePending(queueDir: string, file: string, remaining: string[]): Pending | undefined {
  const p = pendingPath(queueDir, basename(file).replace(/\.json$/i, ''));
  let m: Pending; try { m = JSON.parse(readFileSync(p, 'utf8')); } catch { return undefined; }
  if (norm(m.queue) !== norm(file) || m.remaining) return undefined;
  m.remaining = remaining; writeFileSync(p, JSON.stringify(m, null, 1));
  return m;
}
// queue.ts after job n of ids (its selected jobs): a next job exists and this is a real run = take the marker with ids after n
export const repinBoundary = (queueDir: string, file: string, ids: string[], n: number, dry: boolean) =>
  !dry && n + 1 < ids.length ? takePending(queueDir, file, ids.slice(n + 1)) : undefined;
// chain.ts, after a queue exits: its marker is closed (.done); remaining ids = a waiting queue entry on the repinned copy
export function pendingNext(queueDir: string, cwd: string, queue: string): { spec: string; cwd: string; queue: string; status: 'wait'; flags: string[] } | undefined {
  const file = resolve(cwd, queue), p = pendingPath(queueDir, basename(file).replace(/\.json$/i, ''));
  let m: Pending; try { m = JSON.parse(readFileSync(p, 'utf8')); } catch { return undefined; }
  if (norm(m.queue) !== norm(file)) return undefined;
  renameSync(p, p + '.done'); // the queue ended: a marker it never took (last job, STOP) has nothing to move
  if (!m.remaining?.length) return undefined;
  const ids = m.remaining.join(',');
  return { spec: `${m.cwd}:${m.repinned}?--only=${ids}`, cwd: m.cwd, queue: m.repinned, status: 'wait', flags: ['--only', ids] };
}

async function autoMain(argv: string[]) {
  const set = argv[argv.indexOf('--auto') + 1];
  if (!set || set.startsWith('--')) { console.error('usage: node tools/harness/repin.ts --auto <build-set> [--dry-run]'); process.exit(2); }
  const queueDir = join(mainRoot, 'probe-out', 'queue');
  const builds: LBuild[] = JSON.parse(readFileSync(join(ROOT, 'docs', 'data', 'builds.json'), 'utf8')).builds;
  // a chain state's pid can be reused after a reboot (stale chain-*.json): live = that pid is a chain.ts of that name
  let live: ((s: { name: string; pid?: number }) => boolean) | undefined;
  try { const ps = (await import('./track.ts')).realProcs(); live = s => ps.some(p => p.pid === s.pid && /chain\.ts/.test(p.cmd) && p.cmd.includes(s.name)); } catch { /* pid-alive fallback */ }
  const r = autoRepin(set, { root: ROOT, queueDir, builds, dryRun: argv.includes('--dry-run'), startedRoots: [...new Set([ROOT, mainRoot])], live });
  const lines = r.rows.map(x => `${x.file === '-' ? '-' : relative(mainRoot, x.file) || x.file}  ${x.old}  ${x.result}`);
  for (const l of lines) console.log(l);
  console.log(`auto-repin ${set}: superseded ${superseded(builds, set).join(',') || '-'}; ${r.rows.filter(x => x.result.startsWith('OK')).length} OK, ${r.rows.filter(x => x.result.startsWith('pending')).length} pending, ${r.fails} fail${argv.includes('--dry-run') ? ' (dry-run)' : ''}`);
  if (!argv.includes('--dry-run')) { mkdirSync(queueDir, { recursive: true }); appendFileSync(join(queueDir, 'repin-auto.log'), lines.map(l => `${new Date().toISOString().slice(0, 19)} ${set} ${l}\n`).join('') + r.wrote.map(w => `${new Date().toISOString().slice(0, 19)} ${set} wrote ${w}\n`).join('')); }
  process.exit(r.fails ? 1 : 0);
}

function main(argv: string[]) {
  const set = argv.find(a => !a.startsWith('--') && argv[argv.indexOf(a) - 1] !== '--queues');
  const gi = argv.indexOf('--queues'), glob = gi >= 0 ? argv[gi + 1] : '*', dry = argv.includes('--dry-run');
  if (!set) { console.error('usage: node tools/harness/repin.ts <build-set> [--queues <glob>] [--dry-run]'); process.exit(2); }
  const builds: Build[] = JSON.parse(readFileSync(join(ROOT, 'docs', 'data', 'builds.json'), 'utf8')).builds;
  const re = globRe(glob), dir = join(ROOT, 'tools', 'harness', 'queues');
  const tmp = mkdtempSync(join(tmpdir(), 'repin-'));
  const rows: string[][] = []; let fails = 0;
  try {
    for (const f of readdirSync(dir).filter(f => f.endsWith('.json') && re.test(basename(f, '.json'))).sort()) {
      const name = basename(f, '.json'), p = join(dir, f), text = readFileSync(p, 'utf8');
      const st = started(name, [...new Set([ROOT, mainRoot])]);
      if (st) { rows.push([name, '-', '-', `skip: started (${st})`]); continue; }
      let r: Result, note = '';
      try { r = repinText(text, set, builds, argv.includes('--include-pinned')); } catch (e) { r = { status: 'fail', why: `parse: ${(e as Error).message}`, oldBuild: '-' }; }
      if (r.status === 'ok') { // queue.ts parse checks (regexCases, version pin, missing files) on a copy first
        const t = join(tmp, f); writeFileSync(t, r.text!);
        const sets = launchFlags(p, ROOT, join(mainRoot, 'probe-out', 'queue')), why = dryRuns(t, sets, queueDryRun); note = checkedNote(sets);
        if (why) r = { status: 'fail', why, oldBuild: r.oldBuild };
      }
      if (r.status === 'ok' && !dry) writeFileSync(p, r.text!);
      if (r.status === 'fail') fails++;
      if (r.status === 'same' && r.why === `already on ${set}`) continue; // nothing to say
      rows.push([name, r.oldBuild, r.status === 'skip' || r.status === 'fail' ? '-' : set, r.status === 'ok' ? (dry ? 'OK (dry-run, not written)' : 'OK') + note : `${r.status === 'fail' ? 'fail' : r.status}: ${r.why}`]);
    }
  } finally { rmSync(tmp, { recursive: true, force: true }); }
  const w = [0, 1, 2].map(i => Math.max(['queue', 'old build', 'new build'][i].length, ...rows.map(r => r[i].length)));
  console.log(['queue', 'old build', 'new build', 'result'].map((h, i) => i < 3 ? h.padEnd(w[i]) : h).join('  '));
  for (const r of rows) console.log(r.map((c, i) => i < 3 ? c.padEnd(w[i]) : c).join('  '));
  console.log(`${rows.filter(r => r[3].startsWith('OK')).length} OK, ${rows.filter(r => r[3].startsWith('skip')).length} skip, ${fails} fail${dry ? ' (dry-run)' : ''}`);
  process.exit(fails ? 1 : 0);
}

function selfTest() {
  // a failed dry-run keeps the whole stderr and the problem lines of stdout (stderr alone can be empty)
  const st = ['Error: regexCases bad key', ...Array.from({ length: 9 }, (_, i) => `    at f${i}`)].join('\n');
  const w1 = dryRunWhy({ status: 1, stderr: Buffer.from(st), stdout: Buffer.from('plan\n') }), w2 = dryRunWhy({ status: 2, stderr: Buffer.from(''), stdout: Buffer.from('plan\nreach: ERROR rv-saveload: save missing\nreach: 1 error(s)\n') }, ['--only', 'a']);
  assert.ok(w1.includes('Error: regexCases bad key') && w1.includes('at f8') && !w1.includes('plan'), w1);
  assert.equal(w2, 'queue.ts --dry-run --only a: exit 2\n    reach: ERROR rv-saveload: save missing');
  assert.match(dryRunWhy({ status: 3, stderr: '', stdout: 'last words\n' }), /exit 3\n    last words$/); assert.match(dryRunWhy({ code: 'ETIMEDOUT', stderr: '', stdout: '' , message: 'm' }), /timeout 600 s/);
  const builds: Build[] = [
    { name: 'ts3native.asi.old1', version: '0.36.300-old1' }, { name: 'ts3native.asi.new1', version: '0.36.308-new1' },
    { name: 'ts3native.ini.new1' }, { name: 'ts3fixes.package.new1' },
  ];
  const q = (jobs: any[], extra: any = {}) => JSON.stringify({ note: 'n', ...extra, jobs }, null, 2) + '\n';
  const vre = '^ts3native 0\\.36\\.300-old1 ';
  const job = (id: string, extra: any = {}) => ({
    id, asi: 'game-copy/ts3native.asi.old1', iniBase: 'game-copy/ts3native.ini.old1', fixesPackage: 'game-copy/ts3fixes.package.old1',
    logRequire: { [vre]: 1 }, regexCases: { [vre]: { match: ['ts3native 0.36.300-old1 2026-01-01 00:00:00'], noMatch: ['ts3native 0.36.200-x 2026-01-01 00:00:00'] } }, ...extra,
  });
  // text path: both jobs repinned, keys, paths, match lines
  let r = repinText(q([job('a'), job('b')]), 'new1', builds);
  assert.equal(r.status, 'ok'); assert.equal(r.oldBuild, 'old1');
  let j = JSON.parse(r.text!);
  assert.equal(j.jobs[1].asi, 'game-copy/ts3native.asi.new1'); assert.equal(j.jobs[0].iniBase, 'game-copy/ts3native.ini.new1'); assert.equal(j.jobs[0].fixesPackage, 'game-copy/ts3fixes.package.new1');
  const [k] = Object.keys(j.jobs[0].regexCases), line = 'ts3native 0.36.308-new1 2026-11-18 23:10:00';
  assert.ok(new RegExp(k).test(line)); assert.ok(!new RegExp(k).test('ts3native 0.36.300-old1 2026-01-01 00:00:00')); assert.ok(new RegExp(k).test(j.jobs[0].regexCases[k].match[0]));
  assert.ok(!new RegExp(k).test(j.jobs[0].regexCases[k].noMatch[0])); assert.ok(Object.keys(j.jobs[0].logRequire).includes(k));
  assert.ok(!r.text!.includes('old1'));
  // read-back inside a line (comma / end of string after the version), not at line start
  const inl = 'diag: world load #1, uptime 4 min, ts3native 0.36.300-old1, mods 5', ikey = '^diag: world load #1, .* ts3native 0\\.36\\.300-old1,';
  const ri = repinText(q([job('a', { regexCases: { [ikey]: { match: [inl, 'x ts3native 0.36.300-old1'], noMatch: ['ts3native 0.36.300-old12, mods'] } } })]), 'new1', builds);
  const ji = JSON.parse(ri.text!), [ik] = Object.keys(ji.jobs[0].regexCases);
  assert.deepEqual(ji.jobs[0].regexCases[ik].match, [inl.replace('300-old1', '308-new1'), 'x ts3native 0.36.308-new1']); assert.ok(new RegExp(ik).test(ji.jobs[0].regexCases[ik].match[0]));
  assert.deepEqual(ji.jobs[0].regexCases[ik].noMatch, ['ts3native 0.36.300-old12, mods']);
  // same set again: nothing to do; missing set: fail; no agent entry: key left alone
  assert.equal(repinText(r.text!, 'new1', builds).status, 'same');
  assert.equal(repinText(q([job('a')]), 'nope', builds).status, 'fail');
  r = repinText(q([job('a', { agentPackage: 'game-copy/ts3agent.package.old1' })]), 'new1', builds);
  assert.equal(JSON.parse(r.text!).jobs[0].agentPackage, 'game-copy/ts3agent.package.old1'); assert.match(r.why, /agentPackage: no ts3agent\.package\.new1/);
  // opt-outs: queue-level repin false; all jobs pinReason; one pinned job (hand-formatted file, text path) keeps its build
  assert.equal(repinText(q([job('a')], { repin: false }), 'new1', builds).status, 'skip');
  assert.equal(repinText(q([job('a', { pinReason: 'baseline' })]), 'new1', builds).status, 'skip');
  const pinnedOther = job('p', { pinReason: 'baseline arm', asi: 'game-copy/ts3native.asi.zzz', iniBase: 'game-copy/ts3native.ini.zzz' });
  r = repinText(q([job('a'), pinnedOther]), 'new1', builds); j = JSON.parse(r.text!);
  assert.equal(j.jobs[0].asi, 'game-copy/ts3native.asi.new1'); assert.equal(j.jobs[1].asi, 'game-copy/ts3native.asi.zzz');
  // a pinned job sharing the old build: JSON path keeps it, repins the live one
  r = repinText(q([job('a'), job('p', { pinReason: 'baseline arm' })]), 'new1', builds); j = JSON.parse(r.text!);
  assert.equal(j.jobs[0].asi, 'game-copy/ts3native.asi.new1'); assert.equal(j.jobs[1].asi, 'game-copy/ts3native.asi.old1');
  assert.ok(Object.keys(j.jobs[1].logRequire)[0].includes('old1')); assert.ok(Object.keys(j.jobs[0].logRequire)[0].includes('new1'));
  // ... but a hand-formatted file with a shared pinned build is refused, not mangled
  r = repinText(q([job('a'), job('p', { pinReason: 'x' })]).replace('"note": "n"', '"note":   "n"'), 'new1', builds);
  assert.equal(r.status, 'skip'); assert.match(r.why, /by hand/);
  // "tested" stays; bare array queues work
  r = repinText(JSON.stringify([{ id: 'a', asi: 'tested' }, job('b')]), 'new1', builds);
  assert.equal(JSON.parse(r.text!)[0].asi, 'tested'); assert.equal(JSON.parse(r.text!)[1].asi, 'game-copy/ts3native.asi.new1');
  // a nested pinned object (smoke job) stays put
  r = repinText(q([job('a')], { smoke: job('s', { pinReason: 'base' }) }), 'new1', builds); j = JSON.parse(r.text!);
  assert.equal(j.smoke.asi, 'game-copy/ts3native.asi.old1'); assert.equal(j.jobs[0].asi, 'game-copy/ts3native.asi.new1');
  // glob
  assert.ok(globRe('jit-*-1129').test('jit-yb-time-1129')); assert.ok(!globRe('jit-*-1129').test('xjit-yb-1129')); assert.ok(globRe('a?c.json').test('abc')); assert.ok(!globRe('a.c').test('abc'));
  // started: jsonl rows or results md count, an empty jsonl and other queue names do not
  const t = mkdtempSync(join(tmpdir(), 'repin-st-'));
  try {
    for (const d of ['probe-out/queue', 'docs/data/results']) { rmSync(join(t, d), { recursive: true, force: true }); mkdirSync(join(t, d), { recursive: true }); }
    writeFileSync(join(t, 'probe-out/queue/q1-2026-11-29.jsonl'), '{"job":"a"}\n');
    writeFileSync(join(t, 'probe-out/queue/q2-2026-11-29.jsonl'), '');
    writeFileSync(join(t, 'docs/data/results/2026-11-29-queue-q3.md'), '# x');
    writeFileSync(join(t, 'probe-out/queue/q4-x-2026-11-29.jsonl'), '{"job":"a"}\n');
    assert.ok(started('q1', [t])); assert.equal(started('q2', [t]), undefined); assert.ok(started('q3', [t])); assert.equal(started('q4', [t]), undefined);
  } finally { rmSync(t, { recursive: true, force: true }); }
  // a tuning variant keeps its variant (bp-clouded-arrive 1209: old1-arrive -> new1-arrive, not new1); a plain package stays plain;
  // an old package without tuning, or no variant in the new set, gets the plain set
  const tb: Build[] = [...builds, { name: 'ts3fixes.package.old1', tuning: { kA: true, kV: true, kN: 0 } }, { name: 'ts3fixes.package.old1-arrive', tuning: { kA: true, kV: false, kN: 0 } },
    { name: 'ts3fixes.package.new1', tuning: { kA: true, kV: true, kN: 0, kNew: true } }, { name: 'ts3fixes.package.new1-arrive', tuning: { kA: true, kV: false, kN: 0, kNew: true } },
    { name: 'ts3fixes.package.new1-pc', tuning: { kA: true, kV: true, kN: 5, kNew: true } }, { name: 'ts3fixes.package.new12', tuning: { kA: true, kV: false, kN: 0 } },
    { name: 'ts3fixes.package.new1-copy', tuning: { kA: true, kV: true, kN: 0, kNew: true } }]; // a tie: the plain set wins
  const tm = new Map(tb.map(b => [b.name, b]));
  assert.equal(fixesTarget('ts3fixes.package.old1-arrive', 'new1', tm), 'ts3fixes.package.new1-arrive');
  assert.equal(fixesTarget('ts3fixes.package.old1', 'new1', tm), 'ts3fixes.package.new1');
  assert.equal(fixesTarget('ts3fixes.package.unknown-x', 'new1', tm), 'ts3fixes.package.new1');
  assert.equal(fixesTarget('ts3fixes.package.old1-arrive', 'new2', tm), 'ts3fixes.package.new2'); // new12 is another set, not a variant
  // N12: no matching variant in the new set: variantGap names it, repinText skips instead of pinning the plain set
  const tb3 = [...tb, { name: 'ts3fixes.package.new3', tuning: { kA: true, kV: true, kN: 0 } }], tm3 = new Map(tb3.map(b => [b.name, b]));
  assert.match(variantGap('ts3fixes.package.old1-arrive', 'new3', tm3)!, /kV/); assert.equal(variantGap('ts3fixes.package.old1-arrive', 'new1-arrive', tm3), undefined);
  assert.equal(variantGap('ts3fixes.package.old1', 'new3', tm3), undefined); assert.equal(variantGap('ts3fixes.package.unknown-x', 'new3', tm3), undefined);
  // nested variant: -s2 sets kV, -mrp on top sets kN. A target with only kN lost kV, one with only kV lost kN; both named for the plain set
  const tn = (name: string, kV: boolean, kN: number): Build => ({ name: `ts3fixes.package.${name}`, tuning: { kA: true, kV, kN } });
  const tmN = (...b: Build[]) => new Map([tn('old1', true, 0), tn('old1-s2', false, 0), tn('old1-s2-mrp', false, 7), ...b].map(x => [x.name, x]));
  const nested = 'ts3fixes.package.old1-s2-mrp';
  assert.match(variantGap(nested, 'new4-mrp', tmN(tn('new4-mrp', true, 7)))!, /sets kV but/);
  assert.match(variantGap(nested, 'new4-s2', tmN(tn('new4-s2', false, 0)))!, /sets kN but/);
  assert.match(variantGap(nested, 'new4', tmN(tn('new4', true, 0)))!, /sets kN, kV but/);
  assert.equal(variantGap(nested, 'new4-s2-mrp', tmN(tn('new4-s2-mrp', false, 7))), undefined);
  // -mrp turns a switch of -s2 back to the plain value: only the nearest package shows it as part of the premise
  assert.match(variantGap('ts3fixes.package.old1-s2-back', 'new4', tmN(tn('old1-s2-back', true, 7), tn('new4', false, 7)))!, /sets kV but/);
  r = repinText(q([job('a', { fixesPackage: 'game-copy/ts3fixes.package.old1-arrive' })]), 'new3', tb3);
  assert.equal(r.status, 'skip'); assert.match(r.why, /missing tuning variant.*build the variant/); assert.equal(r.text, undefined);
  r = repinText(q([job('a', { fixesPackage: 'game-copy/ts3fixes.package.old1-arrive' }), job('b')]), 'new1', tb); j = JSON.parse(r.text!);
  assert.equal(j.jobs[0].fixesPackage, 'game-copy/ts3fixes.package.new1-arrive'); assert.equal(j.jobs[1].fixesPackage, 'game-copy/ts3fixes.package.new1');
  assert.match(r.why, /fixesPackage: variant new1-arrive/);
  // a lane set (fixes only, registered ts3fixes.<tag>): fixes repinned, asi stays; no entry of any kind: fail
  r = repinText(q([job('a')]), 'lane1', [...builds, { name: 'ts3fixes.lane1' }]); j = JSON.parse(r.text!);
  assert.equal(j.jobs[0].fixesPackage, 'game-copy/ts3fixes.package.lane1'); assert.equal(j.jobs[0].asi, 'game-copy/ts3native.asi.old1');
  assert.match(repinText(q([job('a')]), 'none1', builds).why, /no ts3native\.asi \/ ini/);
  // --include-pinned: lane-pinned jobs (old asi + pinReason) are taken over, pinReason dropped; without it they stay
  const lane = q([job('a', { pinReason: 'lane x', fixesPackage: 'game-copy/ts3fixes.package.lane1' })]);
  assert.equal(repinText(lane, 'new1', builds).status, 'skip');
  r = repinText(lane, 'new1', builds, true); j = JSON.parse(r.text!);
  assert.equal(r.status, 'ok'); assert.equal(j.jobs[0].pinReason, undefined); assert.equal(j.jobs[0].asi, 'game-copy/ts3native.asi.new1');
  assert.equal(j.jobs[0].fixesPackage, 'game-copy/ts3fixes.package.new1'); assert.ok(Object.keys(j.jobs[0].logRequire)[0].includes('new1'));
  autoSelfTest(q, job);
  console.log('repin self-test: ok');
}

function autoSelfTest(q: (jobs: any[], extra?: any) => string, job: (id: string, extra?: any) => any) {
  const I = 'integration';
  const B: LBuild[] = [{ name: 'ts3native.asi.old0', version: '0.36.290-old0', lineage: I }, { name: 'ts3native.asi.old1', version: '0.36.300-old1', lineage: I },
    { name: 'ts3native.ini.old1', lineage: I }, { name: 'ts3fixes.package.old1', lineage: I }, { name: 'ts3native.asi.lanex', version: '0.36.301-lanex', lineage: 'lanex' },
    { name: 'ts3native.asi.free1', version: '0.36.302-free1' }, { name: 'ts3native.asi.new1', version: '0.36.308-new1', lineage: I },
    { name: 'ts3native.ini.new1', lineage: I }, { name: 'ts3fixes.package.new1', lineage: I }, { name: 'ts3fixes.package.new1-arrive', lineage: I }];
  // superseded: same lineage, registered earlier; another lineage, an unstamped set and the set itself never; no lineage = nothing
  assert.deepEqual(superseded(B, 'new1'), ['old0', 'old1']); assert.deepEqual(superseded(B, 'old1'), ['old0']);
  assert.deepEqual(superseded(B, 'free1'), []); assert.deepEqual(superseded(B, 'lanex'), []);
  assert.deepEqual(setEntries(B, 'new1').map(b => b.name), ['ts3native.asi.new1', 'ts3native.ini.new1', 'ts3fixes.package.new1', 'ts3fixes.package.new1-arrive']);
  assert.deepEqual(setEntries([{ name: 'ts3native.asi.new1' }, { name: 'ts3native.asi.new1-x' }, { name: 'ts3agent.package.new1-y' }, { name: 'ts3fixes.package.new1-z' }], 'new1').map(b => b.name), ['ts3native.asi.new1', 'ts3fixes.package.new1-z'], 'only ts3fixes variants <set>-* are stamped with the set');
  assert.equal(setOf('ts3fixes.lane2'), 'lane2'); assert.equal(setOf('ts3fixes.package.a-b'), 'a-b'); assert.equal(setOf('apex.x'), undefined);
  // livePins: pinReason / keepPin jobs and repin:false queues pin nothing
  assert.deepEqual(livePins(q([job('a'), job('k', { keepPin: true, asi: 'game-copy/ts3native.asi.old0' })])), ['old1']);
  assert.deepEqual(livePins(q([job('a')], { repin: false })), []);
  const t = mkdtempSync(join(tmpdir(), 'repin-auto-st-'));
  try {
    const root = join(t, 'main'), wt = join(t, 'wt'), qd = join(root, 'probe-out', 'queue'), qq = join(root, 'tools', 'harness', 'queues'), wq = join(wt, 'tools', 'harness', 'queues');
    for (const d of [qd, join(qd, 'backlog'), qq, wq, join(wt, 'docs', 'data'), join(root, 'docs', 'data', 'results')]) mkdirSync(d, { recursive: true });
    writeFileSync(join(wt, 'docs', 'data', 'builds.json'), `{ "builds": [\n  ${JSON.stringify(B[1])}\n] }\n`);
    const files: Record<string, string> = {
      [join(qq, 'plain.json')]: q([job('a'), job('b')]),
      [join(qq, 'keep.json')]: q([job('a'), job('base', { keepPin: true })]),
      [join(qq, 'lane.json')]: q([job('a', { asi: 'game-copy/ts3native.asi.lanex', iniBase: undefined, fixesPackage: undefined, logRequire: undefined, regexCases: undefined })]),
      [join(qq, 'mixed.json')]: q([job('a'), job('b', { asi: 'game-copy/ts3native.asi.lanex' })]),
      [join(qq, 'done.json')]: q([job('a')]),
      [join(qq, 'free.json')]: q([job('a', { asi: 'game-copy/ts3native.asi.free1', iniBase: undefined, fixesPackage: undefined, logRequire: undefined, regexCases: undefined })]),
      [join(qd, 'backlog', 'bk.json')]: q([job('a')]),
      [join(wq, 'wait.json')]: q([job('a')]),
      [join(wq, 'run.json')]: q([job('r1'), job('r2'), job('r3')]),
    };
    for (const [f, s] of Object.entries(files)) writeFileSync(f, s);
    writeFileSync(join(root, 'docs', 'data', 'results', '2026-12-12-queue-done.md'), '# started');
    writeFileSync(join(qd, 'chain-c1.json'), JSON.stringify({ name: 'c1', pid: process.pid, queues: [{ cwd: wt, queue: 'tools/harness/queues/old.json', status: 'done' },
      { cwd: wt, queue: 'tools/harness/queues/run.json', status: 'run' }, { cwd: wt, queue: 'tools/harness/queues/wait.json', status: 'wait' }] }));
    writeFileSync(join(qd, 'chain-old.json'), JSON.stringify({ name: 'old', ended: 'x', queues: [{ cwd: wt, queue: 'tools/harness/queues/gone.json', status: 'wait' }] }));
    writeFileSync(join(qd, 'chain-dead.json'), JSON.stringify({ name: 'dead', pid: 2147483646, queues: [{ cwd: wt, queue: 'tools/harness/queues/gone2.json', status: 'wait' }] }));
    const same = () => Object.entries(files).every(([f, s]) => readFileSync(f, 'utf8') === s);
    const cs = candidates(root, qd);
    assert.deepEqual(cs.filter(c => c.chain).map(c => [basename(c.file), !!c.running]), [['run.json', true], ['wait.json', false]], 'live chain only, done queue out');
    assert.equal(cs.length, 9);
    // dry-run failure on one queue: refused, nothing written, no marker
    let checked: string[] = [];
    let r = autoRepin('new1', { root, queueDir: qd, builds: B, check: f => { checked.push(basename(f)); return basename(f) === 'bk.json' ? 'boom' : ''; } });
    assert.equal(r.fails, 1); assert.deepEqual(r.wrote, []); assert.ok(same(), 'dry-run failure: no queue changed'); assert.ok(!existsSync(pendingPath(qd, 'run')));
    assert.ok(r.rows.some(x => /REFUSED/.test(x.result)));
    assert.deepEqual(checked.sort(), ['bk.json', 'keep.json', 'plain.json', 'run.json', 'wait.json']);
    // the dry-run covers the jobs the launchers run: chain flags for a chain queue, backlog script flags for the rest; a script of another
    // worktree does not count, a launcher of the whole queue does
    const cf = join(qd, 'chain-c1.json'), cs0 = readFileSync(cf, 'utf8'), c1 = JSON.parse(cs0), seen: Record<string, string[]> = {}, bl = (n: string, s: string) => writeFileSync(join(qd, 'backlog', n), s);
    c1.queues[2].flags = ['--only', 'a', '--no-smoke']; writeFileSync(cf, JSON.stringify(c1));
    bl('10-x.sh.hold', '# old: plain\nQS="keep plain?--only=a,b&--from=a"\n'); bl('11-y.sh', 'W=.claude/worktrees/other\nQS="plain plain-2 keep?--only=base"\n'); bl('12-z.sh.done', 'QS="plain"\n');
    const spy = (f: string, fl: string[]) => { (seen[basename(f)] ??= []).push(fl.join(' ')); return ''; };
    const sr = autoRepin('new1', { root, queueDir: qd, builds: B, check: spy, dryRun: true });
    assert.deepEqual(seen, { 'run.json': [''], 'wait.json': ['--only a --no-smoke'], 'keep.json': [''], 'plain.json': ['--only a,b --from a'], 'bk.json': [''] }, 'dry-run flags per launcher');
    assert.ok(sr.rows.some(x => x.file.endsWith('plain.json') && x.result === 'OK (checked --only a,b --from a)'), 'the row says what was checked');
    bl('13-w.sh', 'QS="plain?--only=b"\n'); assert.deepEqual(launchFlags(join(qq, 'plain.json'), root, qd), [['--only', 'a,b', '--from', 'a'], ['--only', 'b']], 'one check per flag set');
    bl('13-w.sh', 'node tools/harness/chain.ts start c tools/harness/queues/plain.json\n'); assert.deepEqual(launchFlags(join(qq, 'plain.json'), root, qd), [[]], 'a whole-queue launcher wins');
    assert.deepEqual(launchFlags(join(qq, 'plain.json'), join(t, 'worktrees', 'other'), qd), [[]]); assert.deepEqual(launchFlags(join(qq, 'keep.json'), join(t, 'worktrees', 'other'), qd), [['--only', 'base']], 'its own worktree script');
    for (const n of ['10-x.sh.hold', '11-y.sh', '12-z.sh.done', '13-w.sh']) rmSync(join(qd, 'backlog', n)); writeFileSync(cf, cs0);
    // --dry-run: checks, writes nothing
    r = autoRepin('new1', { root, queueDir: qd, builds: B, check: () => '', dryRun: true }); assert.equal(r.fails, 0); assert.ok(same());
    // no lineage: nothing
    r = autoRepin('free1', { root, queueDir: qd, builds: B, check: () => '' }); assert.deepEqual(r.wrote, []); assert.match(r.rows[0].result, /nothing to do/);
    // the real run
    r = autoRepin('new1', { root, queueDir: qd, builds: B, check: () => '', now: 'T' });
    assert.equal(r.fails, 0);
    const rd = (f: string) => JSON.parse(readFileSync(f, 'utf8'));
    let j = rd(join(qq, 'plain.json'));
    assert.equal(j.jobs[1].asi, 'game-copy/ts3native.asi.new1'); assert.equal(j.jobs[0].iniBase, 'game-copy/ts3native.ini.new1');
    const [k] = Object.keys(j.jobs[0].regexCases); assert.match(k, /new1/); assert.ok(new RegExp(k).test(j.jobs[0].regexCases[k].match[0]), 'regexCases match line moved with the key');
    j = rd(join(qq, 'keep.json')); assert.equal(j.jobs[0].asi, 'game-copy/ts3native.asi.new1'); assert.equal(j.jobs[1].asi, 'game-copy/ts3native.asi.old1', 'keepPin stays');
    assert.equal(readFileSync(join(qq, 'lane.json'), 'utf8'), files[join(qq, 'lane.json')], 'another lineage untouched');
    assert.equal(readFileSync(join(qq, 'mixed.json'), 'utf8'), files[join(qq, 'mixed.json')]); assert.ok(r.rows.some(x => x.file.endsWith('mixed.json') && /also pins lanex/.test(x.result)));
    assert.equal(readFileSync(join(qq, 'done.json'), 'utf8'), files[join(qq, 'done.json')], 'started queue untouched');
    assert.equal(readFileSync(join(qq, 'free.json'), 'utf8'), files[join(qq, 'free.json')], 'a set without lineage is not superseded');
    assert.equal(rd(join(qd, 'backlog', 'bk.json')).jobs[0].asi, 'game-copy/ts3native.asi.new1');
    assert.equal(rd(join(wq, 'wait.json')).jobs[0].asi, 'game-copy/ts3native.asi.new1', 'chain wait queue in its worktree');
    // running queue: its file untouched, repinned copy beside it, marker
    assert.equal(readFileSync(join(wq, 'run.json'), 'utf8'), files[join(wq, 'run.json')], 'running queue never rewritten');
    assert.equal(rd(join(wq, 'run-rp-new1.json')).jobs[2].asi, 'game-copy/ts3native.asi.new1');
    const m: Pending = rd(pendingPath(qd, 'run')); assert.equal(m.set, 'new1'); assert.equal(m.remaining, undefined);
    // worktree builds.json got the new set's entries (old entry kept)
    assert.deepEqual(rd(join(wt, 'docs', 'data', 'builds.json')).builds.map((b: any) => b.name), ['ts3native.asi.old1', ...setEntries(B, 'new1').map(b => b.name)]);
    // queue.ts takes the marker at the job boundary once; another queue file of the same name does not
    assert.equal(takePending(qd, join(qq, 'run.json'), ['x']), undefined);
    assert.equal(repinBoundary(qd, join(wq, 'run.json'), ['r1', 'r2', 'r3'], 2, false), undefined, 'last job');
    assert.equal(repinBoundary(qd, join(wq, 'run.json'), ['r1', 'r2', 'r3'], 0, true), undefined, 'dry run');
    assert.deepEqual(repinBoundary(qd, join(wq, 'run.json'), ['r1', 'r2', 'r3'], 0, false)?.remaining, ['r2', 'r3']);
    assert.equal(takePending(qd, join(wq, 'run.json'), ['r3']), undefined, 'taken once');
    // queue.ts wiring: last job or a dry run never takes it; the remainder after job n; queue.ts breaks its job loop on it after the STOP check
    const qsrc = readFileSync(join(import.meta.dirname, 'queue.ts'), 'utf8'), hook = qsrc.indexOf('const rp = repinBoundary(QUEUE_DIR, resolve(file), jobs.map(x => x.id), n, !!values[\'dry-run\']);');
    assert.ok(hook > qsrc.indexOf('for (const [n, j] of jobs.entries()) {') && hook > qsrc.indexOf('STOP: ${stopWhy}') && hook < qsrc.indexOf('// AI budget (best effort)'), 'queue.ts hook in the job loop after the STOP check');
    assert.match(qsrc.slice(hook, hook + 600), /\n\s*if \(rp\) \{ log\(`REPIN: [^\n]*break; \}/);
    // chain.ts after the queue exits: the remaining jobs from the copy, marker closed
    const nx = pendingNext(qd, wt, 'tools/harness/queues/run.json')!;
    assert.equal(nx.queue, join(wq, 'run-rp-new1.json')); assert.deepEqual(nx.flags, ['--only', 'r2,r3']); assert.equal(nx.status, 'wait'); assert.equal(nx.cwd, wt);
    assert.ok(!existsSync(pendingPath(qd, 'run')) && existsSync(pendingPath(qd, 'run') + '.done'));
    assert.equal(pendingNext(qd, wt, 'tools/harness/queues/run.json'), undefined);
    // a marker never taken (the queue ended on its last job): closed, nothing moves
    writeFileSync(pendingPath(qd, 'wait'), JSON.stringify({ ...m, queue: join(wq, 'wait.json') }));
    assert.equal(pendingNext(qd, wt, 'tools/harness/queues/wait.json'), undefined); assert.ok(!existsSync(pendingPath(qd, 'wait')));
    // second run: everything already on new1, nothing written
    r = autoRepin('new1', { root, queueDir: qd, builds: B, check: () => '' }); assert.ok(r.wrote.every(w => !/queues/.test(w) || /run/.test(w)));
  } finally { rmSync(t, { recursive: true, force: true }); }
}

if (import.meta.main) {
  if (process.argv.includes('--self-test')) selfTest(); else if (process.argv.includes('--auto')) autoMain(process.argv.slice(2)); else main(process.argv.slice(2));
}
