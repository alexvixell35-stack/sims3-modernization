// docs/1011 §4 package 5: the run history index and the rules built on it (test-audit.ts plugin, tools/harness/audit/types.ts).
//   rule 32  redundant: a job whose identical inputs already PASSed (same job, run, save, asi sha, fixes sha, ini, repro text) = proposal to drop
//            it. Never for timing / measuring jobs, `repeat`, release validation queues. Rule 83: a job whose note names a crash fix needs
//            two PASS rows (the second clean run is never proposed for a drop).
//   rule 34  wall time: estimate per job = median minutes of the job id in history, else of its run kind + save, else queue-merge estMin
//            (`[est N min]` / profile minutes + load / timeoutMin). Sum over the budget = proposal with the cheapest cuts first. At chain
//            start it is a violation only when the history-backed part alone is over: timeout-only estimates never refuse a chain
//            (docs/1014 §6 #1). Budget: minutes to the night cutoff (--cutoff HH:MM / TS3_AUDIT_CUTOFF, night-plan.ts), else
//            TS3_AUDIT_BUDGET_MIN (default 240). Waiver for the chain finding: "auditWaive": { "chain:34": "<reason>" } in any queue.
//            A queue whose own estimate (queue-merge) is off history by more than 15% = proposal.
//   rule 38  a rerun queue runs its smallest job first.
//   rule 44  the index keeps no killed row, no row without `end`, no VOID row (cancel, noise, refused before the game) and no N/A row that
//            never launched (under 0.5 min: SKIPPED-FIXED, save missing): they are no data.
// Index: probe-out/queue/*.jsonl of this checkout and the main checkout (job rows), plus docs/data/results/*-queue-*.md for runs whose jsonl
// is not on this machine (job, minutes, result only: never counts for rule 32). Cached in <repo>/probe-out/audit/history.json by file size
// and mtime. Proposals only: nothing here changes a queue.
//   node tools/harness/audit/history.ts --self-check [--mutants]   fixtures; --mutants: every MUTANTS entry must fail the self-check
//   node tools/harness/audit/history.ts --stats                    index size, per-kind counts (reads the real history)
// mutant: ["timeout estimates make V", "hard = ctx.moment === 'start' && histMin > live.budgetMin", "hard = ctx.moment === 'start'"]
// mutant: ["history part never V", "hard = ctx.moment === 'start' && histMin > live.budgetMin", "hard = false"]
// mutant: ["night hint never", "cutoff || (h >= 6 && h < 20)", "true"]
// mutant: ["night hint by day", "cutoff || (h >= 6 && h < 20)", "cutoff"]
// mutant: ["left-out jobs in the budget", ".filter((j: any) => !q.skip?.includes(j.id))", ""]
// mutant: ["cutoff ignored", "if (!m) return { min: Number(env.TS3_AUDIT_BUDGET_MIN) || BUDGET_MIN };", "return { min: Number(env.TS3_AUDIT_BUDGET_MIN) || BUDGET_MIN };"]
// mutant: ["cutoff today when past", "if (d <= now) d.setDate(d.getDate() + 1);", ""]
// mutant: ["kind median not history", "histMin += est.filter(e => e.from !== 'queue')", "histMin += est.filter(e => e.from === 'job')"]
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { basename, dirname, join } from 'node:path';
import { judge } from '../verdict.ts';
import { estMin } from '../queue-merge.ts';
import type { AuditCtx, AuditQueue, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","return check(ctx, loadHistory(ctx.repo), liveOf(ctx.repo));","return [];"]
import { finding } from './env.ts';

export const BUDGET_MIN = 240;        // docs/1011 §3.1: a day chain's budget unless TS3_AUDIT_BUDGET_MIN says otherwise
export const DRIFT = 0.15;            // estimate vs history: the package-5 target is "within 15%"
export const DRIFT_MIN = 5;           // and at least 5 min off, so short queues do not nag
export const NO_DATA_MIN = 0.5;       // an N/A row under half a minute never launched the game (SKIPPED-FIXED, save missing)
// keys queue.ts adds to every row's ini on its own (lightIni / callSitesIni / rewind): not part of what the job asked for
const HARNESS_INI = /^(CrashReport\.Enabled|CrashForensics\.Light|Startup\.DxDiagCache|PkgLock\.(Mode|Detect)|ProbeSnap\.CallSites|Rewind\.\w+)$/;

// a verdict line that says the repro's condition never happened (rule 40 counts these with HOLLOW and N/A)
export const UNREACHED = /hollow|never reached|not reached|rule not met|\b0 events\b|\b0 of \d+ events/i;
export type Kind = 'PASS' | 'FAIL' | 'HOLLOW' | 'MISMATCH' | 'N/A';
export type HRow = {
  src: 'jsonl' | 'md'; queue: string; job: string; repros: string[]; kind: Kind; minutes: number; end: string;
  unreached?: boolean; run?: string; save?: string; asi?: string; asiSha?: string; fixesSha?: string; ini?: Record<string, unknown>; build?: string;
};

const stable = (v: unknown): string => JSON.stringify(v, (_k, x) => x && typeof x === 'object' && !Array.isArray(x) ? Object.fromEntries(Object.keys(x).sort().map(k => [k, x[k]])) : x);
export const reproIds = (run: any): string[] => [run?.repro, run?.profile?.repro, ...(run?.profile?.repros ?? []).map((r: any) => typeof r === 'string' ? r : r?.id)].filter((x): x is string => typeof x === 'string' && !!x);
const median = (xs: number[]) => { const s = [...xs].sort((a, b) => a - b), m = s.length >> 1; return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2; };
const r1 = (n: number) => Math.round(n * 10) / 10;

// one queue.ts job row -> index row, or undefined when it is no data (rule 44)
export function rowOf(o: any): HRow | undefined {
  if (!o?.job || !o.end || o.killed) return undefined;
  const minutes = Number(o.minutes) || 0;
  const v0 = String(o.verdict?.[0] ?? ''), unreached = (o.verdict ?? []).some((l: unknown) => UNREACHED.test(String(l)));
  let kind: Kind;
  if (o.na === true || /^N\/A/.test(v0)) { if (minutes < NO_DATA_MIN) return undefined; kind = 'N/A'; }
  else { const k = judge(String(o.queue ?? ''), o).kind; if (k === 'VOID') return undefined; kind = k; }
  return { src: 'jsonl', queue: String(o.queue ?? ''), job: String(o.job), repros: reproIds(o.run), kind, minutes, end: String(o.end), ...(unreached ? { unreached } : {}), run: stable(o.run ?? {}),
    save: o.save, asi: o.asi, asiSha: o.buildCheck?.asiSha ?? o.asiSha, fixesSha: o.buildCheck?.fixesSha, ini: o.ini ?? {}, build: o.build };
}

// docs/data/results/<date>-queue-<name>.md: job, minutes, result (no shas, so never a rule-32 match)
export function mdRows(text: string, file: string): { jsonl?: string; rows: HRow[] } {
  const jsonl = /Rows: `probe-out\/queue\/([^`]+\.jsonl)`/.exec(text)?.[1];
  const date = /^(\d{4}-\d\d-\d\d)/.exec(basename(file))?.[1] ?? '', queue = /-queue-([\w-]+?)\.md$/.exec(basename(file))?.[1] ?? '';
  const rows: HRow[] = [];
  for (const l of text.split('\n')) {
    const c = l.split('|').map(s => s.trim());
    if (c.length < 7 || !/^\d+(\.\d+)?$/.test(c[3]) || !/^\d\d:\d\d/.test(c[2])) continue;
    const minutes = +c[3], res = c[4].replace(/\*/g, '');
    if (minutes < NO_DATA_MIN && res === 'N/A') continue;
    const kind: Kind | undefined = /hollow/i.test(c[5]) ? 'HOLLOW' : res === 'PASS' ? 'PASS' : res === 'FAIL' ? 'FAIL' : res === 'N/A' ? 'N/A' : undefined;
    if (kind) rows.push({ src: 'md', queue, job: c[1], repros: [], kind, ...(UNREACHED.test(c[5]) ? { unreached: true } : {}), minutes, end: `${date}T${c[2].slice(0, 5)}` });
  }
  return { jsonl, rows };
}

// ---- estimates (rule 34, 38)
export function estimate(job: any, rows: HRow[]): { min: number; from: 'job' | 'kind' | 'queue' } {
  const done = rows.filter(r => r.kind !== 'N/A');
  const own = done.filter(r => r.job === job.id).map(r => r.minutes);
  if (own.length) return { min: r1(median(own)), from: 'job' };
  const kind = Object.keys(job.run ?? {})[0];
  const like = done.filter(r => r.src === 'jsonl' && r.save === job.save && r.run && Object.keys(JSON.parse(r.run))[0] === kind && kind).map(r => r.minutes);
  if (like.length) return { min: r1(median(like)), from: 'kind' };
  return { min: estMin(job), from: 'queue' };
}

// ---- rule 32 / 83
export type Live = {
  sha: (path: string) => string | undefined;                       // sha256 of a repo file, undefined when missing
  newerThan: (path: string, iso: string) => boolean;               // file changed after a row ended (agent package, ini base)
  reproHash: (id: string, build?: string) => string | undefined;   // repros.json entry now (no build) or at a harness commit
  budgetMin: number;
  cutoff?: string;                                                 // night chain: the HH:MM the budget runs to
  now?: Date;                                                      // promotion clock (env.ts finding)
};
export const rules = [
  { id: '32', n: 32, moments: 'write,start (P)', source: 'docs/1011 §4 package 5' },
  { id: '34', n: 34, moments: 'write(P),start(V history only)', source: 'docs/1011, docs/1014' },
  { id: '38', n: 38, moments: 'write,start (P)', source: 'docs/1011 §4 package 5' },
];
// next local HH:MM after now (same as night-plan.ts nextAt; not imported: night-plan.ts runs git at load)
// docs/1015 gap 9: a chain armed at night (20:00-06:00 PHT) without --cutoff is measured against the day budget; say so and give the flag
export const nightHint = (now: Date | undefined, cutoff?: string) => { // selftest-pure-ok: now comes from the caller
  const h = now ? (now.getUTCHours() + 8) % 24 : 12;
  return cutoff || (h >= 6 && h < 20) ? '' : 'night chain armed without --cutoff: add --cutoff 07:45 (or your own HH:MM) to chain.ts start, the budget then runs to it; else ';
};
export function budgetOf(env: Record<string, string | undefined>, now: Date): { min: number; cutoff?: string } {
  const m = /^(\d\d):(\d\d)$/.exec(env.TS3_AUDIT_CUTOFF ?? '');
  if (!m) return { min: Number(env.TS3_AUDIT_BUDGET_MIN) || BUDGET_MIN };
  const d = new Date(now); d.setHours(Number(m[1]), Number(m[2]), 0, 0); if (d <= now) d.setDate(d.getDate() + 1);
  return { min: Math.round((d.getTime() - now.getTime()) / 60000), cutoff: m[0] };
}
const exempt = (q: AuditQueue, j: any): string => j.repeat || j.times ? 'repeat'
  : /release|validat|verify/i.test(q.name) ? 'release validation'
  : /timing|abba/i.test(q.name) || q.json?.timing || j.timing || j.run?.profile?.ab || (j.run?.profile && !reproIds(j.run).length) || /profile/.test(j.id) ? 'timing or measuring' : '';
const iniSame = (want: Record<string, unknown> = {}, had: Record<string, unknown> = {}) =>
  Object.entries(want).every(([k, v]) => k in had && String(had[k]) === String(v)) && Object.keys(had).every(k => k in want || HARNESS_INI.test(k));
export function samePass(q: AuditQueue, j: any, rows: HRow[], live: Live): HRow[] {
  if (exempt(q, j) || typeof j.asi !== 'string' || j.asi === 'tested' || !j.save) return [];
  const asi = live.sha(j.asi), fixes = j.fixesPackage ? live.sha(j.fixesPackage) : undefined, ids = reproIds(j.run);
  if (!asi || (j.fixesPackage && !fixes)) return [];
  const now = ids.map(id => live.reproHash(id));
  if (now.some(h => !h)) return [];
  // shortcut: rows hold no agent package sha, so a package rebuilt after the PASS (mtime) stands in; upgrade when queue.ts records agentSha
  return rows.filter(r => r.src === 'jsonl' && r.kind === 'PASS' && r.job === j.id && r.run === stable(j.run ?? {}) && r.save === j.save
    && !!r.asiSha && asi.startsWith(r.asiSha) && (j.fixesPackage ? r.fixesSha === fixes : !r.fixesSha) && iniSame(j.ini, r.ini)
    && !(j.agentPackage && live.newerThan(j.agentPackage, r.end)) && !(j.iniBase && live.newerThan(j.iniBase, r.end))
    && ids.every((id, i) => live.reproHash(id, r.build) === now[i]));
}

export function check(ctx: AuditCtx, rows: HRow[], live: Live): Finding[] {
  if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];
  const out: Finding[] = [];
  let total = 0, histMin = 0, fromHist = 0, njobs = 0, cut = 0;
  const cuts: string[] = [];
  for (const q of ctx.queues) {
    const jobs: any[] = (Array.isArray(q.json) ? q.json : q.json?.jobs ?? []).filter((j: any) => !q.skip?.includes(j.id));
    const est = jobs.map(j => estimate(j, rows));
    total += est.reduce((s, e) => s + e.min, 0); fromHist += est.filter(e => e.from !== 'queue').length; njobs += jobs.length;
    histMin += est.filter(e => e.from !== 'queue').reduce((s, e) => s + e.min, 0);
    // rule 32 (+83: a crash fix needs a second clean run)
    const drops: string[] = [];
    jobs.forEach((j, i) => {
      const hits = samePass(q, j, rows, live), need = /crash/i.test(j.note ?? '') ? 2 : 1;
      if (hits.length < need) return;
      const last = hits[hits.length - 1];
      drops.push(j.id); cut += est[i].min;
      out.push({ rule: '32', kind: 'proposal', queue: q.name, msg: `redundant ${j.id}: PASS ${last.end.slice(0, 10)} (${last.queue}) on the same asi, fixes, save, ini and repro${need === 2 ? ' (crash fix: 2 clean runs)' : ''} (saves ~${Math.round(est[i].min)} min)` });
    });
    if (drops.length) {
      const keep = jobs.map(j => j.id).filter(id => !drops.includes(id));
      cuts.push(`${q.name}: drop ${drops.join(', ')}`);
      out.push({ rule: '32', kind: 'proposal', queue: q.name, msg: `${drops.length} redundant job(s) | do: ${keep.length ? `node tools/harness/queue.ts ${q.path} --only ${keep.join(',')}` : 'skip the queue'}` });
    }
    // rule 34: the queue's own estimate vs history, for the jobs that have one
    const withHist = jobs.map((j, i) => ({ j, e: est[i] })).filter(x => x.e.from === 'job');
    if (withHist.length) {
      const said = withHist.reduce((s, x) => s + estMin(x.j), 0), had = withHist.reduce((s, x) => s + x.e.min, 0);
      if (Math.abs(said - had) >= DRIFT_MIN && Math.abs(said - had) > DRIFT * had)
        out.push({ rule: '34', kind: 'proposal', queue: q.name, msg: `estimate drift: queue-merge says ${Math.round(said)} min, history median ${Math.round(had)} min for the ${withHist.length} job(s) with runs | do: put [est ${Math.round(had)} min] in their notes or trust the history estimate` });
    }
    // rule 38: a rerun queue starts with its smallest job
    if (/rerun|triage/i.test(q.name) || jobs.some(j => j.rerunOf)) {
      const order = jobs.map((j, i) => ({ id: j.id, m: est[i].min })).sort((a, b) => a.m - b.m);
      if (order.some((o, i) => o.id !== jobs[i].id))
        out.push({ rule: '38', kind: 'proposal', queue: q.name, msg: `rerun order: smallest first ${order.map(o => `${o.id} ~${Math.round(o.m)}`).join(', ')} min | do: reorder jobs (or --only in that order)` });
    }
  }
  if (total > live.budgetMin) {
    const subj = ctx.queues.length === 1 ? ctx.queues[0].name : 'chain', hard = ctx.moment === 'start' && histMin > live.budgetMin;
    const why = `${live.cutoff ? `to the ${live.cutoff} cutoff` : 'day'}${hard ? '' : `; ${Math.round(histMin)} min of it from history, the rest timeout-only (never a violation)`}`;
    const msg = `budget ${subj}: ~${Math.round(total)} min expected (${fromHist} of ${njobs} jobs from history), budget ${live.budgetMin} min (${why}), over by ${Math.round(total - live.budgetMin)} | do: ${ctx.moment === 'start' ? nightHint(live.now, live.cutoff) : ''}${cuts.length ? `${cuts.join('; ')} (-${Math.round(cut)} min), then ` : ''}fold / trim (rules 28-31), then split onto the second laptop`;
    out.push(finding('34', hard ? 'violation' : 'proposal', subj, msg, { now: live.now ?? new Date() })); // selftest-pure-ok: fixtures without now only test P lines
  }
  return out;
}

// ---- the real index (file system)
const mainRoot = (repo: string) => { try { return dirname(execFileSync('git', ['rev-parse', '--path-format=absolute', '--git-common-dir'], { cwd: repo, encoding: 'utf8', windowsHide: true, timeout: 15000 }).trim()); } catch { return repo; } }; // selftest-pure-ok: git timeout, live index only (not the fixture path)
const loaded = new Map<string, HRow[]>(); // one index per process: history.ts and hollow.ts share it
export function loadHistory(repo: string): HRow[] {
  const had = loaded.get(repo);
  if (had) return had;
  const cacheF = join(repo, 'probe-out', 'audit', 'history.json');
  const v = createHash('sha1').update(readFileSync(import.meta.filename)).update(readFileSync(join(import.meta.dirname, '..', 'verdict.ts'))).digest('hex'); // a parser or judge change rebuilds the index
  let cache: { v: string; files: Record<string, { size: number; mtimeMs: number; rows: HRow[]; jsonl?: string }> } = { v, files: {} };
  try { const c = JSON.parse(readFileSync(cacheF, 'utf8')); if (c.v === v) cache = c; } catch { /* first run */ }
  const next: typeof cache = { v, files: {} };
  const read = (f: string, parse: (t: string) => { rows: HRow[]; jsonl?: string }) => {
    const st = statSync(f), c = cache.files[f];
    next.files[f] = c && c.size === st.size && c.mtimeMs === st.mtimeMs ? c : { size: st.size, mtimeMs: st.mtimeMs, ...parse(readFileSync(f, 'utf8')) };
    return next.files[f];
  };
  const seen = new Set<string>(), rows: HRow[] = [];
  for (const root of [...new Set([repo, mainRoot(repo)])]) {
    const d = join(root, 'probe-out', 'queue');
    if (!existsSync(d)) continue;
    for (const n of readdirSync(d).filter(x => x.endsWith('.jsonl'))) {
      if (seen.has(n)) continue;
      seen.add(n);
      rows.push(...read(join(d, n), t => ({ rows: t.split('\n').filter(l => l.includes('"end"')).flatMap(l => { try { const r = rowOf(JSON.parse(l)); return r ? [r] : []; } catch { return []; } }) })).rows);
    }
  }
  const md = join(repo, 'docs', 'data', 'results');
  if (existsSync(md)) for (const n of readdirSync(md).filter(x => /-queue-.*\.md$/.test(x))) {
    const e = read(join(md, n), t => mdRows(t, n));
    if (!e.jsonl || !seen.has(e.jsonl)) rows.push(...e.rows);
  }
  try { mkdirSync(dirname(cacheF), { recursive: true }); writeFileSync(cacheF, JSON.stringify(next)); } catch { /* a read-only checkout still audits */ }
  loaded.set(repo, rows.sort((a, b) => a.end.localeCompare(b.end)));
  return rows;
}
export function liveOf(repo: string): Live {
  const now = new Date(Number(process.env.TS3_AUDIT_NOW_MS) || Date.now()); // selftest-pure-ok: live budget clock, fixtures pass now
  const shas = new Map<string, string | undefined>(), at = new Map<string, any[] | undefined>();
  const reproAt = (build?: string) => {
    const k = build ?? '';
    if (!at.has(k)) try { at.set(k, JSON.parse(build ? execFileSync('git', ['show', `${build}:tools/harness/repros.json`], { cwd: repo, encoding: 'utf8', windowsHide: true, timeout: 15000, maxBuffer: 64 << 20, stdio: ['ignore', 'pipe', 'ignore'] }) : readFileSync(join(repo, 'tools', 'harness', 'repros.json'), 'utf8'))); } catch { at.set(k, undefined); } // selftest-pure-ok: git timeout, live index only
    return at.get(k);
  };
  const main = mainRoot(repo), at2 = (p: string) => [join(repo, p), join(main, p)].find(existsSync); // game-copy lives in the main checkout
  return {
    sha: p => { if (!shas.has(p)) { const f = at2(p); shas.set(p, f ? createHash('sha256').update(readFileSync(f)).digest('hex') : undefined); } return shas.get(p); },
    newerThan: (p, iso) => { const f = at2(p); return !f || statSync(f).mtimeMs > Date.parse(iso); },
    reproHash: (id, build) => { const e = reproAt(build)?.find((r: any) => r.id === id); return e ? createHash('sha256').update(stable(e)).digest('hex') : undefined; },
    ...(({ min, cutoff }) => ({ budgetMin: min, cutoff }))(budgetOf(process.env, now)), now,
  };
}
export function audit(ctx: AuditCtx): Finding[] {
  if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];
  return check(ctx, loadHistory(ctx.repo), liveOf(ctx.repo));
}

// run-mutants markers (gate-check.ts --run-mutants; same set as MUTANTS below)
// mutant: ["killed row kept","if (!o?.job || !o.end || o.killed) return undefined;","if (!o?.job || !o.end) return undefined;"]
// mutant: ["never-launched N/A kept","{ if (minutes < NO_DATA_MIN) return undefined; kind = 'N/A'; }","kind = 'N/A';"]
// mutant: ["VOID row kept","if (k === 'VOID') return undefined; kind = k;","kind = k as Kind;"]
// mutant: ["md rows count for rule 32","rows.filter(r => r.src === 'jsonl' && r.kind === 'PASS'","rows.filter(r => r.kind === 'PASS'"]
// mutant: ["FAIL rows count as PASS","r.kind === 'PASS' && r.job === j.id","r.job === j.id"]
// mutant: ["save not compared"," && r.save === j.save",""]
// mutant: ["ini extra keys ignored","&& Object.keys(had).every(k => k in want || HARNESS_INI.test(k))",""]
// mutant: ["repro text not compared","&& ids.every((id, i) => live.reproHash(id, r.build) === now[i])",""]
// mutant: ["fixes sha not compared","(j.fixesPackage ? r.fixesSha === fixes : !r.fixesSha)","true"]
// mutant: ["crash fix needs one run","/crash/i.test(j.note ?? '') ? 2 : 1","1"]
// mutant: ["repeat not exempt","j.repeat || j.times ? 'repeat'","j.times ? 'repeat'"]
// mutant: ["budget ignored","if (total > live.budgetMin) {","if (false) {"]
// mutant: ["drift threshold off","&& Math.abs(said - had) > DRIFT * had",""]
// mutant: ["rerun order not checked","if (order.some((o, i) => o.id !== jobs[i].id))","if (false)"]
// mutant: ["median wrong","return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2;","return s[0];"]
// ---- self-check (PURE: fixtures only, no clock, no files)
const J = (o: any) => ({ queue: 'q1', job: 'a', end: '2026-12-10T01:00:00.000Z', minutes: 12, save: 'S', asi: 'game-copy/x.asi', run: { repro: 'r1' },
  verdict: ['PASS: repro events fired'], pass: true, ini: { 'CrashReport.Enabled': 1, 'X.On': 1 }, buildCheck: { asiSha: 'aa11', fixesSha: 'ff22' }, build: 'b1', ...o });
const live = (o: Partial<Live> = {}): Live => ({ sha: p => p.endsWith('.asi') ? 'aa11zz' : p.endsWith('.package') ? 'ff22' : undefined, newerThan: () => false,
  reproHash: () => 'h1', budgetMin: 240, ...o });
const LATE = new Date('2026-12-16T00:00:00Z'); // after env.ts PROMOTE_AT
const Q = (jobs: any[], name = 'q-1212'): AuditQueue => ({ name, path: `tools/harness/queues/${name}.json`, json: { jobs } });
const JOB = { id: 'a', asi: 'game-copy/x.asi', fixesPackage: 'game-copy/x.package', save: 'S', ini: { 'X.On': 1 }, run: { repro: 'r1' }, timeoutMin: 60 };
const ctx = (queues: AuditQueue[], moment: AuditCtx['moment'] = 'write'): AuditCtx => ({ moment, queues, repo: '.', base: 'master' });
function selfCheck() {
  // rule 44: no data rows
  assert.equal(rowOf(J({ killed: 'self check: hook failed' })), undefined, 'killed row is no data');
  assert.equal(rowOf(J({ end: undefined })), undefined, 'row without end is no data');
  assert.equal(rowOf(J({ minutes: 0.2, na: true, verdict: ['N/A: SKIPPED-FIXED x'] })), undefined, 'N/A that never launched is no data');
  assert.equal(rowOf(J({ minutes: 0.3 }))?.kind, 'PASS', 'a short PASS (grouped or rewound job) is data');
  assert.equal(rowOf(J({ pass: false, verdict: ['VOID: cancelled'], error: 'cancelled (noisy machine)' })), undefined, 'VOID row is no data');
  assert.equal(rowOf(J({ killed: '' }))?.kind, 'PASS', 'empty killed is a normal row');
  assert.equal(rowOf(J({ na: true, verdict: ['N/A: save x missing'] }))?.kind, 'N/A');
  assert.equal(rowOf(J({ pass: false, verdict: ['FAIL: hollow repro: x'] }))?.kind, 'HOLLOW');
  assert.equal(rowOf(J({ pass: false, verdict: ['FAIL: step x: household Sim never reached a GetOut window'] }))?.unreached, true, 'never reached line');
  assert.equal(rowOf(J({}))?.unreached, undefined);
  assert.deepEqual(rowOf(J({ run: { profile: { repros: ['p', { id: 'q' }] } } }))?.repros, ['p', 'q']);
  // md fallback
  const md = '# Queue z 2026-12-01\n\nRows: `probe-out/queue/z-2026-12-01.jsonl`.\n\n| job | start | min | result | verdict | exit | c | d | e |\n|---|---|---|---|---|---|---|---|---|\n'
    + '| a | 00:37 (08:37) | 14.4 | PASS | ok | 0 | | | |\n| b | 00:52 (08:52) | 0.3 | N/A | N/A: SKIPPED | 0 | | | |\n| c | 01:00 (09:00) | 9 | **FAIL** | FAIL: hollow repro: y | 1 | | | |\n| d | 01:10 (09:10) | 3 | **N/A** | N/A: x | 1 | | | |\n';
  const m = mdRows(md, '2026-12-01-queue-z.md');
  assert.equal(m.jsonl, 'z-2026-12-01.jsonl');
  assert.deepEqual(m.rows.map(r => [r.job, r.kind, r.minutes, r.queue, r.end, !!r.unreached]), [['a', 'PASS', 14.4, 'z', '2026-12-01T00:37', false], ['c', 'HOLLOW', 9, 'z', '2026-12-01T01:00', true], ['d', 'N/A', 3, 'z', '2026-12-01T01:10', false]]);
  // estimates
  const rows = [rowOf(J({}))!, rowOf(J({ minutes: 14 }))!, rowOf(J({ minutes: 20 }))!];
  assert.deepEqual(estimate(JOB, rows), { min: 14, from: 'job' }, 'median of the job id');
  assert.deepEqual(estimate({ ...JOB, id: 'other' }, rows), { min: 14, from: 'kind' }, 'same run kind + save');
  assert.deepEqual(estimate({ ...JOB, id: 'other', save: 'T' }, rows), { min: 60, from: 'queue' }, 'falls back to queue-merge estMin (timeoutMin)');
  assert.equal(estimate(JOB, [rowOf(J({ na: true, verdict: ['N/A: x'], minutes: 3 }))!]).from, 'queue', 'N/A rows do not estimate');
  // rule 32
  const one = [rowOf(J({}))!];
  const f32 = (jobs: any[], rs = one, l = live(), name?: string) => check(ctx([Q(jobs, name)]), rs, l).filter(f => f.rule === '32');
  assert.equal(f32([JOB]).length, 2, 'same inputs PASS = redundant + the --only line');
  assert.match(f32([JOB, { ...JOB, id: 'b' }])[1].msg, /--only b$/);
  assert.match(f32([JOB])[1].msg, /skip the queue/);
  assert.equal(f32([{ ...JOB, ini: { 'X.On': 0 } }]).length, 0, 'ini value differs');
  assert.equal(f32([{ ...JOB, ini: {} }]).length, 0, 'row had an ini key the job no longer sets');
  assert.equal(f32([{ ...JOB, save: 'T' }]).length, 0, 'save differs');
  assert.equal(f32([{ ...JOB, run: { repro: 'r2' } }]).length, 0, 'run differs');
  assert.equal(f32([JOB], one, live({ sha: p => p.endsWith('.asi') ? 'bb' : 'ff22' })).length, 0, 'asi sha differs');
  assert.equal(f32([JOB], one, live({ sha: p => p.endsWith('.asi') ? 'aa11' : 'ff99' })).length, 0, 'fixes sha differs');
  assert.equal(f32([{ ...JOB, fixesPackage: undefined }]).length, 0, 'row had fixes, job has none');
  assert.equal(f32([JOB], one, live({ reproHash: (_id, b) => b ? 'old' : 'new' })).length, 0, 'repro text changed since the PASS');
  assert.equal(f32([JOB], one, live({ reproHash: () => undefined })).length, 0, 'repro unknown = no proposal');
  assert.equal(f32([{ ...JOB, agentPackage: 'a.package' }], one, live({ newerThan: p => p === 'a.package' })).length, 0, 'agent package rebuilt after the PASS');
  assert.equal(f32([{ ...JOB, iniBase: 'i.ini' }], one, live({ newerThan: p => p === 'i.ini' })).length, 0, 'ini base changed after the PASS');
  assert.equal(f32([{ ...JOB, repeat: 3 }]).length, 0, 'repeat exempt');
  assert.equal(f32([JOB], one, live(), 'release-verify-1212').length, 0, 'release validation exempt');
  assert.equal(f32([{ ...JOB, run: { profile: { minutes: 10, ab: 'x', repro: 'r1' } } }]).length, 0, 'A/B arm exempt');
  assert.equal(f32([{ ...JOB, asi: 'tested' }]).length, 0, 'tested asi has no pinned sha');
  assert.equal(f32([JOB], [rowOf(J({ pass: false, verdict: ['FAIL: x'] }))!]).length, 0, 'FAIL row is not a PASS');
  assert.equal(f32([JOB], [rowOf(J({ job: 'z' }))!]).length, 0, 'other job id');
  assert.equal(f32([JOB], [{ ...rowOf(J({}))!, src: 'md' }]).length, 0, 'md rows never count');
  assert.equal(f32([{ ...JOB, note: 'crash fix second run' }]).length, 0, 'rule 83: one PASS of a crash fix is not enough');
  assert.equal(f32([{ ...JOB, note: 'crash fix' }], [rowOf(J({}))!, rowOf(J({ end: '2026-12-11T01:00:00Z' }))!]).length, 2, 'rule 83: two clean runs');
  assert.equal(check(ctx([Q([JOB])], 'gate'), one, live()).length, 0, 'gate moment: nothing');
  // rule 34 budget + drift
  const big = Array.from({ length: 5 }, (_, i) => ({ ...JOB, id: `x${i}`, save: `S${i}`, timeoutMin: 60 }));
  const b = check(ctx([Q(big)]), [], live()).filter(f => f.rule === '34');
  assert.equal(b.length, 1); assert.match(b[0].msg, /~300 min expected \(0 of 5 jobs from history\), budget 240 min \(day; 0 min of it from history, the rest timeout-only \(never a violation\)\), over by 60/);
  assert.equal(check(ctx([Q(big.slice(0, 4))]), [], live()).filter(f => f.rule === '34').length, 0, '240 min fits');
  const c2 = check(ctx([Q(big.slice(0, 3), 'qa'), Q(big.slice(3), 'qb')], 'start'), [], live()).filter(f => f.rule === '34');
  assert.equal(c2.length, 1, 'chain sums its queues'); assert.equal(c2[0].queue, 'chain'); assert.match(c2[0].msg, /^budget chain/);
  assert.equal(c2[0].kind, 'proposal', 'timeout-only estimates never make a violation');
  // docs/1014 §6 #1: the three-queue chain of 12-12 ("7.7 h against 4.0 h"), mostly timeoutMin; the history-backed part is small
  const tq = (n: string, k: number) => Q(Array.from({ length: k }, (_, i) => ({ ...JOB, id: `${n}-${i}`, save: `${n}${i}`, timeoutMin: 160 })), n);
  const hrow = rowOf(J({ job: 'fold-smoke-1211-0', minutes: 15 }))!;
  const c3 = check(ctx([tq('fold-smoke-1211', 1), tq('qx', 1), tq('qy', 1)], 'start'), [hrow], live({ now: LATE })).filter(f => f.rule === '34' && /budget/.test(f.msg));
  assert.equal(c3.length, 1); assert.equal(c3[0].kind, 'proposal', '7.7 h of timeouts vs 4.0 h is a P, not a V: ' + c3[0].msg); assert.match(c3[0].msg, /15 min of it from history/);
  const hist = Array.from({ length: 5 }, (_, i) => rowOf(J({ job: `x${i}`, minutes: 60 }))!);
  const hv = check(ctx([Q(big.slice(0, 3), 'qa'), Q(big.slice(3), 'qb')], 'start'), hist, live({ now: LATE })).filter(f => f.rule === '34');
  assert.equal(hv[0].kind, 'violation', 'history medians over the budget refuse the chain');
  assert.equal(check(ctx([Q(big.slice(0, 1), 'qa'), Q(big.slice(1, 2), 'qb')], 'start'), [rowOf(J({ job: 'zz', save: 'S0', minutes: 300 }))!], live({ now: LATE })).find(f => f.rule === '34')!.kind, 'violation', 'a run-kind median is history too'); assert.equal(hv[0].queue, 'chain');
  assert.equal(check(ctx([Q(big.slice(0, 3), 'qa'), Q(big.slice(3), 'qb')], 'write'), hist, live({ now: LATE })).find(f => f.rule === '34')!.kind, 'proposal', 'write moment: always P');
  assert.equal(check(ctx([Q(big.slice(0, 3), 'qa'), Q(big.slice(3), 'qb')], 'start'), hist, live({ now: LATE, budgetMin: 300 })).filter(f => f.rule === '34').length, 0, '300 min fits a 300 min budget');
  // budget: night cutoff vs day
  for (const [iso, night] of [['2026-12-12T12:00:00Z', true], ['2026-12-12T21:59:00Z', true], ['2026-12-12T11:59:00Z', false], ['2026-12-12T22:00:00Z', false]] as const) assert.equal(/--cutoff 07:45/.test(nightHint(new Date(iso))), night, iso);
  assert.equal(nightHint(new Date('2026-12-12T15:00:00Z'), '07:45'), '', 'cutoff given'); assert.equal(nightHint(undefined), '');
  assert.equal(check({ ...ctx([{ ...Q(big), skip: big.map((j: any) => j.id) }], 'start') }, [], live({ budgetMin: 1 })).length, 0, 'left-out jobs cost nothing');
  const at = new Date(2026, 11, 12, 23, 45);
  assert.deepEqual(budgetOf({ TS3_AUDIT_CUTOFF: '07:45' }, at), { min: 480, cutoff: '07:45' }, 'night: minutes to the next cutoff');
  assert.deepEqual(budgetOf({ TS3_AUDIT_CUTOFF: '07:45', TS3_AUDIT_BUDGET_MIN: '100' }, at).min, 480, 'cutoff wins over the day budget');
  assert.deepEqual(budgetOf({ TS3_AUDIT_BUDGET_MIN: '300' }, at), { min: 300 }); assert.deepEqual(budgetOf({}, at), { min: 240 });
  assert.deepEqual(budgetOf({ TS3_AUDIT_CUTOFF: '7:45' }, at), { min: 240 }, 'bad cutoff falls back to the day budget');
  assert.match(check(ctx([Q(big)], 'start'), [], live({ budgetMin: 200, cutoff: '07:45' }))[0]?.msg ?? '', /to the 07:45 cutoff/);
  assert.match(check(ctx([Q([...big, JOB])]), one, live()).find(f => f.rule === '34' && /budget/.test(f.msg))!.msg, /q-1212: drop a \(-12 min\)/, 'cheapest cut first');
  const drift = check(ctx([Q([JOB])]), [rowOf(J({ minutes: 20 }))!], live({ reproHash: () => undefined })).filter(f => f.rule === '34');
  assert.match(drift[0].msg, /queue-merge says 60 min, history median 20 min/);
  assert.equal(check(ctx([Q([JOB])]), [rowOf(J({ minutes: 55 }))!], live({ reproHash: () => undefined })).filter(f => f.rule === '34').length, 0, 'within 15%');
  assert.equal(check(ctx([Q([{ ...JOB, timeoutMin: 22 }])]), [rowOf(J({ minutes: 18 }))!], live({ reproHash: () => undefined })).filter(f => f.rule === '34').length, 0, 'under 5 min off');
  // rule 38
  const rr = [{ ...JOB, id: 'big', save: 'B', timeoutMin: 50 }, { ...JOB, id: 'small', save: 'C', timeoutMin: 10 }];
  assert.match(check(ctx([Q(rr, 'x-rerun1-1212')]), [], live()).find(f => f.rule === '38')!.msg, /smallest first small ~10, big ~50 min/);
  assert.equal(check(ctx([Q([...rr].reverse(), 'x-rerun1-1212')]), [], live()).filter(f => f.rule === '38').length, 0, 'already ordered');
  assert.equal(check(ctx([Q(rr, 'x-1212')]), [], live()).filter(f => f.rule === '38').length, 0, 'not a rerun queue');
  assert.equal(check(ctx([Q([{ ...rr[0], rerunOf: 'y' }, rr[1]], 'x-1212')]), [], live()).filter(f => f.rule === '38').length, 1, 'rerunOf marks a rerun');
  console.log('history self-check ok');
}

// ---- mutants ----
// each must make the self-check fail (gate-check --record-mutation after `--self-check --mutants`)
const MUTANTS: [string, string, string][] = [
  ['killed row kept', "if (!o?.job || !o.end || o.killed) return undefined;", "if (!o?.job || !o.end) return undefined;"],
  ['never-launched N/A kept', "{ if (minutes < NO_DATA_MIN) return undefined; kind = 'N/A'; }", "kind = 'N/A';"],
  ['VOID row kept', "if (k === 'VOID') return undefined; kind = k;", 'kind = k as Kind;'],
  ['md rows count for rule 32', "rows.filter(r => r.src === 'jsonl' && r.kind === 'PASS'", "rows.filter(r => r.kind === 'PASS'"],
  ['FAIL rows count as PASS', "r.kind === 'PASS' && r.job === j.id", 'r.job === j.id'],
  ['save not compared', '&& r.save === j.save\n', '\n'],
  ['ini extra keys ignored', '&& Object.keys(had).every(k => k in want || HARNESS_INI.test(k))', ''],
  ['repro text not compared', '&& ids.every((id, i) => live.reproHash(id, r.build) === now[i])', ''],
  ['fixes sha not compared', '(j.fixesPackage ? r.fixesSha === fixes : !r.fixesSha)', 'true'],
  ['crash fix needs one run', "/crash/i.test(j.note ?? '') ? 2 : 1", '1'],
  ['repeat not exempt', 'j.repeat || j.times ? \'repeat\'', 'j.times ? \'repeat\''],
  ['budget ignored', 'if (total > live.budgetMin) {', 'if (false) {'],
  ['timeout estimates make V', "hard = ctx.moment === 'start' && histMin > live.budgetMin", "hard = ctx.moment === 'start'"],
  ['history part never V', "hard = ctx.moment === 'start' && histMin > live.budgetMin", 'hard = false'],
  ['V at write too', "hard = ctx.moment === 'start' && histMin", 'hard = true && histMin'],
  ['cutoff ignored', "if (!m) return { min: Number(env.TS3_AUDIT_BUDGET_MIN) || BUDGET_MIN };", "return { min: Number(env.TS3_AUDIT_BUDGET_MIN) || BUDGET_MIN };"],
  ['cutoff today when past', 'if (d <= now) d.setDate(d.getDate() + 1);', ''],
  ['kind median not history', "histMin += est.filter(e => e.from !== 'queue')", "histMin += est.filter(e => e.from === 'job')"],
  ['drift threshold off', '&& Math.abs(said - had) > DRIFT * had', ''],
  ['rerun order not checked', "if (order.some((o, i) => o.id !== jobs[i].id))", 'if (false)'],
  ['median wrong', 'return s.length % 2 ? s[m] : (s[m - 1] + s[m]) / 2;', 'return s[0];'],
];
function mutants() {
  const me = import.meta.filename, text = readFileSync(me, 'utf8').replace(/\r\n/g, '\n'), cut = text.indexOf('\n// ---- mutants ----'), head = text.slice(0, cut).replace(/^\/\/ mutant:.*\n/gm, ''); // run-mutants.ts marker lines hold the same from-text
  let bad = 0;
  MUTANTS.forEach(([name, from, to], i) => {
    if (!head.includes(from)) { console.log(`MUTANT ${i + 1} NOT APPLIED (text moved): ${name}`); bad++; return; }
    const f = join(dirname(me), `.mut-history-${i + 1}.ts`); // same folder: the relative imports must resolve
    writeFileSync(f, head.replace(from, () => to) + text.slice(cut));
    let failed = false;
    try { execFileSync(process.execPath, [f, '--self-check'], { stdio: 'pipe', windowsHide: true }); } catch { failed = true; } finally { rmSync(f, { force: true }); }
    if (!failed) { console.log(`mutant ${i + 1} (${name}) SURVIVED`); bad++; }
  });
  console.log(`history mutants: ${MUTANTS.length - bad} of ${MUTANTS.length} killed`);
  if (bad) process.exit(1);
}

if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) { selfCheck(); if (a.includes('--mutants')) mutants(); }
  else if (a.includes('--stats')) {
    const rows = loadHistory(join(import.meta.dirname, '..', '..', '..')), by: Record<string, number> = {};
    for (const r of rows) by[`${r.src} ${r.kind}`] = (by[`${r.src} ${r.kind}`] ?? 0) + 1;
    console.log(`history: ${rows.length} rows`, JSON.stringify(by));
  } else { console.error('usage: history.ts --self-check [--mutants] | --stats (library for test-audit.ts)'); process.exit(2); }
}
