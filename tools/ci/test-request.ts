// Game test requests from CI-built branches (docs/1022 §10; Rodney 2026-12-17). Redemptor writes a queue, we only run it, on the
// real game (not the Sandbox), and ONLY after Rodney's explicit OK per request. Nothing here ever enqueues by itself.
//   the poller (mod-poller.ts, after a PASS build): stageRequest() reads ci/test-request.json of that commit, validates it, writes
//     <ciDir>\test-requests\pending\<branch-slug>-<sha12>.json (or rejected\ with reasons), returns a PR #3 note + a desktop toast text
//   node tools/ci/test-request.ts list                      pending requests (id, branch, est min, age)
//   node tools/ci/test-request.ts approve <id> [--dry-run]  build the pinned sha's ts3fixes.package (and ts3native.asi for asi "branch" jobs), write the queue, drop a backlog chain
//   node tools/ci/test-request.ts reject <id> [reason...]   move to rejected\, post a PR note
//   node tools/ci/test-request.ts notify-selfcheck | --self-check
// TS3_CI_DIR and TS3_QUEUE_DIR as for mod-poller.ts. The CI Sandbox does not keep its package (only its sha256 goes into result.json),
// so approve rebuilds ts3fixes.package from the pinned sha with tools/setup/build-fixes.ts against the Steam reference assemblies.
// mutant: ["unknown run kind accepted", "if (!run.length || run.length > 1", "if (false || run.length > 1"]
// mutant: ["time cap ignored", "if (est > ctx.capMin)", "if (false)"]
// mutant: ["unknown repro accepted", "!ctx.repros.has(id2)", "false"]
// mutant: ["pinned file keys accepted", "for (const k of PIN_KEYS) if (j[k] !== undefined)", "for (const k of []) if (j[k] !== undefined)"]
// mutant: ["reject bad id accepted", "if (!ID.test(id)) throw new Error('bad id');", "if (false) throw new Error('bad id');"]
// mutant: ["approve ignores pending", "if (!e.fs.exists(pend))", "if (false)"]
// mutant: ["branch asi not pinned", "{ asi: relAsi, iniBase: relIni }", "{}"]
// mutant: ["native not built for branch asi", "wantAsi = queue.jobs.some", "wantAsi = false && queue.jobs.some"]
// mutant: ["asi branch refused", "j.asi !== 'none' && j.asi !== 'branch')", "j.asi !== 'none')"]
// mutant: ["personal token fallback lost", "['TS3_CI_TOKEN', 'PERSONAL_GITHUB_TOKEN']", "['TS3_CI_TOKEN']"]
// mutant: ["asi sha256 not recorded", "'ts3native.asi': e.hash(asi), ", ""]
// mutant: ["unknown job key accepted", "if (!JOB_KEYS.includes(k) && !PIN_KEYS.includes(k))", "if (false)"]
// mutant: ["unknown queue key accepted", "if (!QUEUE_KEYS.includes(k) && !PIN_KEYS.includes(k))", "if (false)"]
// mutant: ["env not scrubbed", "SECRET|PASSWORD|KEY|CRED", "SECRETX|PASSWORDX|KEYX|CREDX"]
// mutant: ["build-fixes not scrubbed", "{ cwd: src, scrub: true, env: { TS3_REF_DIR", "{ cwd: src, env: { TS3_REF_DIR"]
// mutant: ["native build not scrubbed", "{ cwd: src, scrub: true, timeoutMs: 900000 }", "{ cwd: src, timeoutMs: 900000 }"]
// mutant: ["backlog skips verify", "node tools/ci/test-request.ts verify", "true tools/ci/test-request.ts verify"]
// mutant: ["verify ignores mismatch", "if (got !== want)", "if (false)"]
// mutant: ["branch asi not rewritten for dry-run", "asi: j?.asi === 'branch' ? 'tested' : j?.asi", "asi: j?.asi"]
// mutant: ["approve lock not taken", "e.fs.move(pend, lock)", "e.fs.write(lock, '')"]
// mutant: ["host of another name staged", "target !== 'any' && HOST.test(target) && target !== e.host) return null;", "false) return null;"]
// mutant: ["lost claim still stages", "if (c === 'lost') return null;", ""]
// mutant: ["claim error still stages", "if (c === 'error') return 'retry';", ""]
// mutant: ["host key kept in the stored queue", "q = rest; }", "}"]
// mutant: ["bad host value accepted", "(q.host === 'any' || HOST.test(q.host))", "true"]
// mutant: ["timeout moves without release", "if (!await e.release(r.id)) continue;", "await e.release(r.id);"]
// mutant: ["timeout ignores age", "> hours * 3600e3", "> 0"]
// mutant: ["failed approve keeps the claim", "try { await e.release?.(id); }", "try { 0; }"]
// mutant: ["reject keeps the claim", "await e.release(id) ? 'posted'", "await Promise.resolve(true) ? 'posted'"]
// mutant: ["approve not rolled back", "e.fs.move(lock, pend)", "void 0"]
// mutant: ["ci build mismatch not warned", "if (ciBuildMatch === false) say(", "if (false) say("]
// mutant: ["sha not pinned in queue", "pinReason: `CI build ${r.branch}", "pinReason: `CI built ${r.branch}"]
import assert from 'node:assert/strict';
import { join, relative, sep } from 'node:path';
import { fileURLToPath } from 'node:url';
import { HOST, SHA, TOKEN, safeLine } from './ci-common.ts';
import { createHash } from 'node:crypto';

export const REQ_MAX_BYTES = 262144, MAX_JOBS = 20;
export const ID = /^[a-z0-9][a-z0-9-]{0,70}-[0-9a-f]{12}$/;
export const slug = (b: string) => b.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, '').slice(0, 60) || 'branch';
export const requestId = (branch: string, sha: string) => `${slug(branch)}-${sha.slice(0, 12)}`;
// job keys that name a file or a build: the request may not bring its own (approve pins the CI-built package itself)
// WHITELIST of what a request may say (queue.ts keys that name a path, binary, user dir, ini, mod set, content or exit behaviour are OUT: extraAsi, ini,
// modSet, clearUserDirs, content, quitsGame, preflightGone, ccSet, gameArgs, launch ... ; asi "branch" and the pins are the only way to a binary)
export const JOB_KEYS = ['id', 'asi', 'save', 'run', 'timeoutMin', 'note', 'regexCases', 'logRequire', 'logForbid', 'scriptErrorsMax', 'minCounters', 'nativeRequire', 'stopQueueOnFail', 'routingFailFast'];
export const QUEUE_KEYS = ['jobs', 'note', 'host'];   // host: "<name>" or "any" (which laptop runs it, docs/1022 §11); stripped before the queue is stored
// run.profile keys a request may use: numbers, switch names, rules and repro ids only. Refused: profOpts, story, loadWorld, travel, js, noEnv, envGuard,
// quitJobs, cameraPan, noFrames, svcSplit, loopRule, inroom/f4b/vres/vresDry/livereads2/watchstalk (frida scripts, own paths) and anything unknown.
export const PROFILE_KEYS = ['minutes', 'seed', 'repro', 'repros', 'ab', 'abOnFirst', 'slice', 'fixedwork', 'fixesOn', 'fixesOff', 'fixesReport', 'fixesRequire', 'hitchTasks', 'frameLead', 'untilCompares', 'mainstack', 'noSamplers', 'noProf', 'taskstall'];
const REPRO_ITEM_KEYS = ['id', 'minutes', 'fixesRequire', 'hitchTasks', 'nativeRequire', 'frameLead'];
const PIN_KEYS = ['fixesBuild', 'fixesPackage', 'iniBase', 'agentPackage', 'd3d9Dll', 'defaultIni', 'optionsIni', 's3ppIni'];

// same estimator as tools/harness/queue-merge.ts estMin (kept as a copy: queue-merge is a public file and must not import tools/ci, which the public strip removes)
export const estMinOf = (j: any): number => {
  const m = /\[est (\d+(?:\.\d+)?) min\]/.exec(j?.note ?? ''), p = j?.run?.profile;
  if (m) return +m[1];
  if (p) return (p.repros ? p.repros.reduce((s: number, r: any) => s + Number((typeof r === 'object' && r.minutes) || p.minutes), 0) : Number(p.minutes)) + 3;
  return Number(j?.timeoutMin ?? 60);
};
export type Fs = { move: (from: string, to: string) => void; exists: (p: string) => boolean; read: (p: string) => string | null; write: (p: string, t: string) => void; list: (p: string) => string[];
  mkdir: (p: string) => void; rm: (p: string) => void };
export type Run = (cmd: string, args: string[], o?: { cwd?: string; env?: Record<string, string>; timeoutMs?: number; scrub?: boolean }) => { code: number; out: string };

// contributor code runs on the host (build-fixes.ts, build.cmd): no secret of ours in its environment
export const scrubEnv = (env: Record<string, string | undefined>): Record<string, string> =>
  Object.fromEntries(Object.entries(env).filter(([k, v]) => v !== undefined && !/TOKEN|SECRET|PASSWORD|KEY|CRED/i.test(k) && !/^(GH_|GITHUB_|AWS_)/i.test(k))) as Record<string, string>;

// ---------- validation (pure: master's facts come in through ctx) ----------
export type Ctx = { repros: Set<string>; scriptExists: (rel: string) => boolean; saveKnown: (name: string) => boolean; estMin: (job: any) => number; capMin: number };
export type Verdict = { ok: boolean; reasons: string[]; estMin: number; queue?: any };
export function validateQueue(text: string, ctx: Ctx): Verdict {
  const why: string[] = [];
  let q: any; try { q = JSON.parse(text); } catch { return { ok: false, reasons: ['ci/test-request.json is not JSON'], estMin: 0 }; }
  const jobs = Array.isArray(q) ? q : q?.jobs;
  if (!Array.isArray(jobs) || !jobs.length) return { ok: false, reasons: ['expected a non-empty list of jobs (or { "jobs": [...] })'], estMin: 0 };
  if (jobs.length > MAX_JOBS) why.push(`${jobs.length} jobs (max ${MAX_JOBS})`);
  if (!Array.isArray(q)) for (const k of Object.keys(q)) {
    if (PIN_KEYS.includes(k)) why.push(`queue-level ${k} is not allowed`);
    else if (!QUEUE_KEYS.includes(k) && !PIN_KEYS.includes(k)) why.push(`queue-level key "${safeLine(k, 40)}" is not allowed (allowed: ${QUEUE_KEYS.join(', ')})`);
  }
  if (!Array.isArray(q) && q.host !== undefined && !(typeof q.host === 'string' && (q.host === 'any' || HOST.test(q.host)))) why.push('host must be "any" or a host name (a-z, 0-9, -)');
  const seen = new Set<string>();
  let est = 0;
  for (const [i, j] of jobs.entries()) {
    const id = String(j?.id ?? ''), at = `job ${i + 1} (${safeLine(id, 40)})`;
    if (!/^[\w.-]{1,60}$/.test(id)) { why.push(`${at}: id must be 1-60 of letters, digits, . _ -`); continue; }
    if (seen.has(id)) why.push(`${at}: duplicate id`); seen.add(id);
    for (const k of PIN_KEYS) if (j[k] !== undefined) why.push(`${at}: ${k} is not allowed (the approved CI build is pinned for you)`);
    for (const k of Object.keys(j)) if (!JOB_KEYS.includes(k) && !PIN_KEYS.includes(k)) why.push(`${at}: key "${safeLine(k, 40)}" is not allowed (allowed: ${JOB_KEYS.join(', ')})`);
    if (j.asi !== undefined && j.asi !== 'tested' && j.asi !== 'none' && j.asi !== 'branch') why.push(`${at}: asi must be "tested", "none" or "branch" (the ts3native.asi built from your commit on approve)`);
    const run = ['repro', 'script', 'profile'].filter(k => j.run?.[k] !== undefined);
    if (!run.length || run.length > 1 || Object.keys(j.run ?? {}).length !== 1) { why.push(`${at}: run needs exactly one of repro, script or profile`); continue; }
    const need: string[] = [];
    if (run[0] === 'repro') need.push(String(j.run.repro));
    else if (run[0] === 'profile') {
      const p = j.run.profile ?? {};
      for (const k of Object.keys(p)) if (!PROFILE_KEYS.includes(k)) why.push(`${at}: run.profile key "${safeLine(k, 40)}" is not allowed (allowed: ${PROFILE_KEYS.join(', ')})`);
      if (Array.isArray(p.repros)) for (const x of p.repros) if (x && typeof x === 'object') for (const k of Object.keys(x)) if (!REPRO_ITEM_KEYS.includes(k)) why.push(`${at}: run.profile.repros item key "${safeLine(k, 40)}" is not allowed`);
      if (p.repro !== undefined) need.push(String(p.repro));
      if (Array.isArray(p.repros)) need.push(...p.repros.map((x: any) => String(x?.id ?? '')));
      if (!need.length) why.push(`${at}: profile jobs need repro or repros (a plain profile run is not a repro)`);
    } else {
      const s = j.run.script;
      const f = Array.isArray(s) && typeof s[0] === 'string' ? s[0].replace(/^tools\/harness\//, '') : '';
      if (!/^[\w.-]+\.ts$/.test(f) || !ctx.scriptExists(f)) why.push(`${at}: script ${safeLine(String(s?.[0]), 60)} is not a tools/harness/*.ts file on master`);
      if (Array.isArray(s) && s.some((a: unknown) => typeof a !== 'string' || /\.\.[\\/]|^[A-Za-z]:|^[\\/]/.test(a))) why.push(`${at}: script args must be plain strings, no paths outside the repo`);
    }
    for (const id2 of need) if (!ctx.repros.has(id2)) why.push(`${at}: repro ${safeLine(id2, 60)} is not in master's repros.json`);
    if (j.save !== undefined && j.save !== 'menu' && !ctx.saveKnown(String(j.save))) why.push(`${at}: world ${safeLine(String(j.save), 60)} is not used by any queue on master`);
    est += Number.isFinite(ctx.estMin(j)) ? ctx.estMin(j) : 60;
  }
  est = Math.round(est);
  if (est > ctx.capMin) why.push(`estimated ${est} min is over the cap of ${ctx.capMin} min`);
  if (!why.length && !Array.isArray(q)) { const { host: _h, ...rest } = q; q = rest; }   // the harness queue parser knows no "host"
  return { ok: !why.length, reasons: why.slice(0, 30), estMin: est, queue: why.length ? undefined : q };
}

// master's facts from the main checkout (read-only): repro ids, harness scripts, worlds named by master queues
export function masterCtx(mainRoot: string, fs: Fs, estMin: (j: any) => number, capMin: number): Ctx {
  const repros = new Set<string>();
  try { for (const r of JSON.parse(fs.read(join(mainRoot, 'tools', 'harness', 'repros.json')) ?? '[]')) if (typeof r?.id === 'string') repros.add(r.id); } catch { /* none known: every repro refused */ }
  const qd = join(mainRoot, 'tools', 'harness', 'queues'), saves = new Set<string>();
  for (const f of fs.list(qd)) if (f.endsWith('.json')) for (const m of (fs.read(join(qd, f)) ?? '').matchAll(/"save"\s*:\s*"([^"]{1,80})"/g)) saves.add(m[1].replace(/\.sims3$/i, ''));
  return { repros, scriptExists: rel => fs.exists(join(mainRoot, 'tools', 'harness', rel)), saveKnown: n => saves.has(n.replace(/\.sims3$/i, '')), estMin, capMin };
}

// ---------- staging (the poller, after a PASS build) ----------
export type StageEnv = { cfg: { git: string; testRequestMaxMin?: number }; ciDir: string; mainRoot: string; fs: Fs; run: Run; now: () => number; estMin: (j: any) => number; node: string;
  host: string; claim?: (id: string, sha: string) => Promise<'won' | 'lost' | 'error'> };   // claim: the PR #3 claim (claims.ts); without it nothing is claimed (self-checks)
export type Staged = { id: string; state: 'pending' | 'rejected'; note: string; toast?: string };
const dirs = (ciDir: string) => { const b = join(ciDir, 'test-requests'); return { base: b, pending: join(b, 'pending'), approving: join(b, 'approving'), approved: join(b, 'approved'), rejected: join(b, 'rejected') }; };

// null = nothing to stage here (no file, already staged, aimed at another host, or another host holds the claim); 'retry' = the claim could not be posted or read (GitHub API): try again next tick
export async function stageRequest(e: StageEnv, h: { branch: string; sha: string }, built: { steam?: { sha256?: string }; ea?: { sha256?: string } }): Promise<Staged | null | 'retry'> {
  if (!SHA.test(h.sha)) return null;
  const mirror = join(e.ciDir, 'mirror.git'), spec = `${h.sha}:ci/test-request.json`, d = dirs(e.ciDir), id = requestId(h.branch, h.sha);
  const sz = e.run(e.cfg.git, ['-C', mirror, 'cat-file', '-s', spec]);
  if (sz.code || !/^\d+$/.test(sz.out.trim())) return null;                      // no ci/test-request.json in this commit
  if ([d.pending, d.approving, d.approved, d.rejected].some(x => e.fs.exists(join(x, `${id}.json`)))) return null;   // already staged once
  // target host: a name other than this host's is that host's request (it must build and serve the branch itself); "any" and no key = whoever built it
  const raw = e.run(e.cfg.git, ['-C', mirror, 'show', spec]);
  let target: unknown; try { target = JSON.parse(raw.out)?.host; } catch { /* validated below */ }
  if (!raw.code && typeof target === 'string' && target !== 'any' && HOST.test(target) && target !== e.host) return null;
  if (e.claim) { const c = await e.claim(id, h.sha); if (c === 'error') return 'retry'; if (c === 'lost') return null; }
  const who = e.run(e.cfg.git, ['-C', mirror, 'log', '-1', '--format=%an', h.sha]);
  const author = who.code ? 'unknown' : safeLine(who.out.trim(), 60);
  const cap = e.cfg.testRequestMaxMin ?? 180;
  let v: Verdict;
  if (Number(sz.out.trim()) > REQ_MAX_BYTES) v = { ok: false, reasons: [`ci/test-request.json is ${sz.out.trim()} bytes (cap ${REQ_MAX_BYTES})`], estMin: 0 };
  else {
    const show = e.run(e.cfg.git, ['-C', mirror, 'show', spec]);
    v = show.code ? { ok: false, reasons: ['git show of ci/test-request.json failed'], estMin: 0 } : validateQueue(show.out, masterCtx(e.mainRoot, e.fs, e.estMin, cap));
    if (v.ok) {
      // master's own parser and audit (tools/harness): the same refusals a hand-written queue gets
      const tmp = join(d.base, `check-${id}.json`);
      // asi "branch" has no file yet: master's parser and audit see a copy with it rewritten to the tested placeholder
      const parsed = JSON.parse(show.out), { host: _th, ...chk } = Array.isArray(parsed) ? { jobs: parsed } : parsed, cj = chk.jobs.map((j: any) => ({ ...j, asi: j?.asi === 'branch' ? 'tested' : j?.asi }));
      e.fs.mkdir(d.base); e.fs.write(tmp, JSON.stringify({ ...chk, jobs: cj }));
      try {
        const qr = e.run(e.node, [join(e.mainRoot, 'tools', 'harness', 'queue.ts'), tmp, '--dry-run'], { cwd: e.mainRoot });
        if (qr.code) v.reasons.push(`queue.ts --dry-run exit ${qr.code}: ${safeLine(qr.out.split(/\r?\n/).filter(l => /error|refus|must|unknown|V /i.test(l))[0] ?? qr.out.slice(-160), 160)}`);
        const au = e.run(e.node, [join(e.mainRoot, 'tools', 'harness', 'test-audit.ts'), '--at', 'write', tmp], { cwd: e.mainRoot });
        for (const l of au.out.split(/\r?\n/).filter(l => /^V /.test(l)).slice(0, 8)) v.reasons.push(`test-audit: ${safeLine(l, 200)}`);
        if (au.code === 2 && !au.out.includes('\nV ') && !/^V /m.test(au.out)) v.reasons.push('test-audit exit 2');
      } finally { e.fs.rm(tmp); }
      v.ok = !v.reasons.length; if (!v.ok) v.queue = undefined;
    }
  }
  const state = v.ok ? 'pending' : 'rejected';
  const req = {
    id, branch: h.branch, sha: h.sha, author, host: e.host, targetHost: typeof target === 'string' ? target : null,
    artifact: { kind: 'rebuild-on-approve', why: 'the Sandbox keeps no package; approve rebuilds ts3fixes.package (and ts3native.asi for asi "branch" jobs) from this sha', ciBuildSha256: { steam: built.steam?.sha256 ?? null, ea: built.ea?.sha256 ?? null } },
    queue: v.queue ?? null, validation: { ok: v.ok, reasons: v.reasons, capMin: cap }, estMin: v.estMin, createdAt: new Date(e.now()).toISOString(),
  };
  e.fs.mkdir(d[state]); e.fs.write(join(d[state], `${id}.json`), JSON.stringify(req, null, 1));
  const b = safeLine(h.branch, 80), s12 = h.sha.slice(0, 12);
  const note = v.ok
    ? `Test request staged on host \`${e.host}\` for \`${b}\` @ \`${s12}\`: ${v.queue.jobs?.length ?? v.queue.length} job(s), about ${v.estMin} min on the real game. Waiting for Rodney's OK (nothing runs before that).`
    : `Test request for \`${b}\` @ \`${s12}\` rejected on host \`${e.host}\`:\n${v.reasons.map(r => `- ${safeLine(r, 220)}`).join('\n')}`;
  return { id, state, note, toast: v.ok ? `TS3 CI (${e.host}): test request from ${b} @${h.sha.slice(0, 8)} waiting for your OK (${v.estMin} min)` : undefined };
}

// ---------- approve / reject / list (Rodney's side) ----------
export type AEnv = { ciDir: string; mainRoot: string; fs: Fs; run: Run; now: () => number; log: (s: string) => void; node: string; git: string; tar: string; steamRefDir: string; hash: (p: string) => string;
  treeOk: (lsTree: string) => { ok: boolean; why?: string }; post: (body: string) => Promise<string>; branchHead: (branch: string) => string | null; dry: boolean;
  host: string; release?: (id: string) => Promise<boolean> };   // release: posts the PR #3 release marker so another host may claim (claims.ts)
const read = (e: Pick<AEnv, 'fs'>, p: string) => { try { return JSON.parse(e.fs.read(p) ?? ''); } catch { return null; } };
export function list(e: Pick<AEnv, 'ciDir' | 'fs' | 'now'>): string[] {
  const d = dirs(e.ciDir);
  return e.fs.list(d.pending).filter(f => f.endsWith('.json')).map(f => {
    const r = read(e, join(d.pending, f));
    return r ? `${r.id}  ${r.branch}  ${r.estMin} min  ${r.queue?.jobs?.length ?? r.queue?.length ?? '?'} job(s)  ${Math.round((e.now() - Date.parse(r.createdAt)) / 60000)} min ago` : `${f}  (unreadable)`;
  });
}
// pending requests nobody approved within `hours`: the poller releases the claim first (so another host may take it), then moves the file to rejected
export async function expirePending(e: { ciDir: string; fs: Fs; now: () => number; host: string; release: (id: string) => Promise<boolean>; post: (body: string) => Promise<unknown> }, hours: number): Promise<string[]> {
  const d = dirs(e.ciDir), done: string[] = [];
  for (const f of e.fs.list(d.pending).filter(f => f.endsWith('.json'))) {
    const r = read(e, join(d.pending, f));
    if (!r || !ID.test(r.id ?? '') || !(e.now() - Date.parse(r.createdAt) > hours * 3600e3)) continue;
    if (!await e.release(r.id)) continue;                       // no release posted = keep it pending, retry next tick
    const reason = `no OK within ${hours} h on host ${e.host}; released for another host`;
    e.fs.mkdir(d.rejected); e.fs.write(join(d.rejected, f), JSON.stringify({ ...r, rejected: { at: new Date(e.now()).toISOString(), reason } }, null, 1)); e.fs.rm(join(d.pending, f));
    await e.post(`Test request \`${safeLine(r.branch, 80)}\` @ \`${String(r.sha).slice(0, 12)}\` timed out on host \`${e.host}\`: ${reason}.`).catch(() => undefined);
    done.push(r.id);
  }
  return done;
}
export async function reject(e: AEnv, id: string, reason: string): Promise<string> {
  if (!ID.test(id)) throw new Error('bad id');
  const d = dirs(e.ciDir), pend = join(d.pending, `${id}.json`), r = read(e, pend);
  if (!e.fs.exists(pend) || !r) throw new Error(`no pending request ${id}`);
  const out = { ...r, rejected: { at: new Date(e.now()).toISOString(), reason: safeLine(reason || 'rejected by Rodney', 200) } };
  if (!e.dry) { e.fs.mkdir(d.rejected); e.fs.write(join(d.rejected, `${id}.json`), JSON.stringify(out, null, 1)); e.fs.rm(pend); }
  const note = `Test request \`${safeLine(r.branch, 80)}\` @ \`${r.sha.slice(0, 12)}\` rejected by Rodney on host \`${e.host}\`: ${out.rejected.reason}`;
  const rel = !e.dry && e.release ? ` release marker: ${await e.release(id) ? 'posted' : 'NOT posted (post it by hand: another host cannot claim before)'};` : '';
  return `rejected ${id};${rel} PR note: ${e.dry ? 'not posted (dry run)' : await e.post(note)}`;
}
// lock: pending -> approving is one atomic rename, so a second approve of the same id finds no pending file and refuses; a failed approve moves it back
export async function approve(e: AEnv, id: string): Promise<string> {
  if (!ID.test(id)) throw new Error('bad id');
  const d = dirs(e.ciDir), pend = join(d.pending, `${id}.json`), lock = join(d.approving, `${id}.json`);
  if (!e.fs.exists(pend)) throw new Error(e.fs.exists(lock) ? `request ${id} is being approved right now` : e.fs.exists(join(d.approved, `${id}.json`)) ? `request ${id} is already approved` : `no pending request ${id} (see: node tools/ci/test-request.ts list)`);
  if (e.dry) return approveBody(e, id, pend);
  e.fs.mkdir(d.approving);
  try { e.fs.move(pend, lock); } catch { throw new Error(`request ${id} is being approved right now or no longer pending`); }
  try { const out = await approveBody(e, id, lock); e.fs.rm(lock); return out; }
  catch (x) { try { e.fs.move(lock, pend); } catch { /* keep the lock file: damaged state is visible */ } try { await e.release?.(id); } catch { /* the failure below is the news */ } throw x; }
}
async function approveBody(e: AEnv, id: string, pend: string): Promise<string> {
  const d = dirs(e.ciDir), say = (s: string) => e.log(`${e.dry ? '[dry] ' : ''}${s}`);
  const r = read(e, pend);
  if (!r || !SHA.test(r.sha) || !r.queue || requestId(r.branch, r.sha) !== id) throw new Error(`request ${id} is damaged`);
  const head = e.branchHead(r.branch);
  if (head && head !== r.sha) say(`WARN: ${r.branch} head is now ${head.slice(0, 12)}, this request stays pinned to ${r.sha.slice(0, 12)}`);
  const bdir = join(d.base, 'builds', id), src = join(bdir, 'src'), pkg = join(bdir, 'ts3fixes.package'), mirror = join(e.ciDir, 'mirror.git');
  const qdir = join(d.approved, 'queues'), qfile = join(qdir, `ci-${id}.json`), chain = `ci-${id}`.slice(0, 80);
  const rel = relative(e.mainRoot, pkg).replace(/\\/g, '/');
  if (rel.startsWith('..')) throw new Error('CI dir is not under the main checkout; the queue needs a path from the repo root');
  const queue = { ...(Array.isArray(r.queue) ? { jobs: r.queue } : r.queue) };
  const relAsi = rel.replace(/ts3fixes\.package$/, 'ts3native.asi'), relIni = rel.replace(/ts3fixes\.package$/, 'ts3native.ini'), wantAsi = queue.jobs.some((j: any) => j.asi === 'branch');
  // asi "branch": the asi and the ini built from the pinned sha, same as the package; other jobs keep tested/none
  queue.jobs = queue.jobs.map((j: any) => ({ ...j, ...(j.asi === 'branch' ? { asi: relAsi, iniBase: relIni } : {}), fixesPackage: rel, pinReason: `CI build ${r.branch} @${r.sha.slice(0, 8)}, approved by Rodney` }));
  say(`build ${r.sha.slice(0, 12)} -> ${rel} (build-fixes.ts, Steam reference assemblies, host, 600 s)`);
  if (wantAsi) say(`build ${r.sha.slice(0, 12)} native -> ${relAsi} (native/ts3native/build.cmd, host, 900 s)`);
  say(`queue -> ${qfile} (${queue.jobs.length} job(s), est ${r.estMin} min), chain ${chain} via probe-out/queue/backlog/90-${chain}.sh`);
  if (e.dry) return `dry run: nothing built, written or queued for ${id}`;
  const ls = e.run(e.git, ['-C', mirror, 'ls-tree', '-r', '-l', '-z', '--full-tree', r.sha]);
  const tc = ls.code ? { ok: false, why: 'git ls-tree failed' } : e.treeOk(ls.out);
  if (!tc.ok) throw new Error(`export refused: ${tc.why}`);
  e.fs.rm(bdir); e.fs.mkdir(src);
  const tar = join(bdir, 'src.tar');
  const a = e.run(e.git, ['-C', mirror, 'archive', '--format=tar', '-o', tar, r.sha]);
  const x = a.code ? a : e.run(e.tar, ['-xf', tar, '-C', src]);
  e.fs.rm(tar);
  if (x.code) throw new Error(`export failed: ${x.out.slice(0, 200)}`);
  const b = e.run(e.node, [join(src, 'tools', 'setup', 'build-fixes.ts')], { cwd: src, scrub: true, env: { TS3_REF_DIR: e.steamRefDir, TS3_BUILD_DIR: bdir } });
  if (b.code || !e.fs.exists(pkg)) throw new Error(`build-fixes failed (${b.code}): ${safeLine(b.out.slice(-300), 300)}`);
  let hashes: Record<string, string> = { 'ts3fixes.package': e.hash(pkg) };
  if (wantAsi) {
    const nout = join(bdir, 'native-out'), asi = join(bdir, 'ts3native.asi'), ini = join(bdir, 'ts3native.ini');
    if (/\s/.test(nout)) throw new Error('native build folder must not contain spaces');
    const n = e.run('cmd.exe', ['/c', 'call', join(src, 'native', 'ts3native', 'build.cmd'), nout], { cwd: src, scrub: true, timeoutMs: 900000 });
    if (n.code || !e.fs.exists(join(nout, 'ts3native.asi'))) throw new Error(`native build failed (${n.code}): ${safeLine(n.out.slice(-300), 300)}`);
    e.run('cmd.exe', ['/c', 'copy', '/y', join(nout, 'ts3native.asi'), asi]); e.run('cmd.exe', ['/c', 'copy', '/y', join(nout, 'ts3native.ini'), ini]);
    if (!e.fs.exists(asi) || !e.fs.exists(ini)) throw new Error('native build produced no asi or ini');
    e.fs.rm(nout); hashes = { ...hashes, 'ts3native.asi': e.hash(asi), 'ts3native.ini': e.hash(ini) };
  }
  e.fs.rm(src);
  // the package is not byte-reproducible (docs/TESTING.md), so a different sha256 than the CI build is normal: recorded and warned, never a refusal
  const ciSha = r.artifact?.ciBuildSha256?.steam ?? null, ciBuildMatch = ciSha ? ciSha === hashes['ts3fixes.package'] : null;
  if (ciBuildMatch === false) say(`WARN: rebuilt package sha256 differs from the CI build (${String(ciSha).slice(0, 12)}); builds are not byte-reproducible, only the commit is the pin`);
  e.fs.mkdir(qdir); const qtext = JSON.stringify(queue, null, 1); e.fs.write(qfile, qtext);
  const M = e.mainRoot.replace(/^([A-Za-z]):/, (_, c) => `/${c.toLowerCase()}`).replace(/\\/g, '/'), Q = qfile.replace(/^([A-Za-z]):/, (_, c) => `/${c.toLowerCase()}`).replace(/\\/g, '/');
  const sh = join(e.mainRoot, 'probe-out', 'queue', 'backlog', `90-${chain}.sh`);
  e.fs.mkdir(join(e.mainRoot, 'probe-out', 'queue', 'backlog'));
  const A = join(d.approved, `${id}.json`).replace(/^([A-Za-z]):/, (_, c) => `/${c.toLowerCase()}`).replace(/\\/g, '/');
  // the record first: the backlog script re-verifies the hashes against it before it starts the chain
  e.fs.mkdir(d.approved); e.fs.write(join(d.approved, `${id}.json`), JSON.stringify({ ...r, approved: { at: new Date(e.now()).toISOString(), queue: qfile, queueSha256: createHash('sha256').update(qtext).digest('hex'), chain, package: rel, ...(wantAsi ? { asi: relAsi, ini: relIni } : {}), sha256: hashes, ciBuildMatch, headAtApproval: head } }, null, 1));
  e.fs.write(sh, backlogScript({ M, Q, chain, A }));
  const wq = e.run(e.node, [join(e.mainRoot, 'tools', 'harness', 'idle-watchdog.ts'), 'queue', sh, '--nn', '90'], { cwd: e.mainRoot });
  if (wq.code) throw new Error(`backlog registration failed (${wq.code}): ${safeLine(wq.out.slice(-200), 200)}`);
  const posted = await e.post(`Test request \`${safeLine(r.branch, 80)}\` @ \`${r.sha.slice(0, 12)}\` approved by Rodney on host \`${e.host}\`: queued as chain \`${chain}\` after our own queued work (about ${r.estMin} min).`);
  return `approved ${id}: chain ${chain} in the backlog (idle watchdog starts it when the machine is idle); PR note: ${posted}`;
}
// sha256 of package, asi, ini and queue against approved/<id>.json, right before the chain starts (files may have been touched since approve)
export function verifyApproved(rec: any, root: string, hash: (p: string) => string, exists: (p: string) => boolean): { ok: boolean; problems: string[] } {
  const a = rec?.approved, problems: string[] = [];
  if (!a?.sha256) return { ok: false, problems: ['approved record has no sha256 map'] };
  const files: [string, string | undefined, string | undefined][] = [['ts3fixes.package', a.package, a.sha256['ts3fixes.package']], ['ts3native.asi', a.asi, a.sha256['ts3native.asi']], ['ts3native.ini', a.ini, a.sha256['ts3native.ini']], ['queue', a.queue, a.queueSha256]];
  for (const [name, p, want] of files) {
    if (!p && !want) { if (name === 'ts3fixes.package' || name === 'queue') problems.push(`${name}: not recorded`); continue; }
    const full = /^([A-Za-z]:|[\\/])/.test(p ?? '') ? p! : join(root, p ?? '');
    if (!p || !want || !exists(full)) { problems.push(`${name}: missing`); continue; }
    const got = hash(full);
    if (got !== want) problems.push(`${name}: sha256 ${got.slice(0, 12)} != approved ${want.slice(0, 12)}`);
  }
  return { ok: !problems.length, problems };
}
// a backlog chain: starts when the idle watchdog finds the machine free (it never starts over a running chain or game), Apex bin state
// like the other chains, restores it at the end
export function backlogScript(o: { M: string; Q: string; chain: string; A: string }): string {
  if (!/^[\w./:-]+$/.test(o.M + o.Q + o.A) || !/^[\w.-]+$/.test(o.chain)) throw new Error('unsafe path or chain name');
  return ['#!/bin/bash', `# CI test request ${o.chain}: approved by Rodney (tools/ci/test-request.ts approve). Own queue and a ts3fixes.package built from the pinned sha.`,
    `M=${o.M}`, 'cd $M || exit 1', 'export TS3_PROPAGATE=0', `C=${o.chain}`, 'O=$M/probe-out/queue', 'D=$M/probe-out/chain-$C-bin', 'L=$O/chain-$C-sh.log', 'TC="node tools/turbo-compat.ts"',
    'set -f', 'mk() { echo "$(date -u +%H:%MZ) $*" | tee -a $L; }', 'restore() { $TC restore $D >> $L 2>&1 </dev/null; mk "chain $C END"; }', 'trap restore EXIT',
    '[ "$(git rev-parse --abbrev-ref HEAD)" = master ] || { mk "STOP: main checkout is not on master"; exit 1; }',
    '$TC state $D apex >> $L 2>&1 </dev/null || { mk "STOP: Bin state apex failed"; exit 1; }',
    `node tools/ci/test-request.ts verify ${o.A} </dev/null >> $L 2>&1 || { mk "STOP: sha256 of package, asi, ini or queue differs from the approved record (see $L)"; exit 1; }`,
    `node tools/harness/chain.ts start $C ${o.Q} </dev/null >> $L 2>&1 || { mk "STOP: chain.ts start refused"; exit 1; }`,
    'sleep 30', 'while node tools/harness/chain.ts status $C </dev/null 2>&1 | grep -q running; do sleep 60; done',
    'mk "chain.ts $C finished: $(node tools/harness/chain.ts status $C </dev/null 2>&1 | head -1 | cut -c1-200)"', ''].join('\n');
}

// PR #3 notes: the CI token, else the personal token (never printed)
export const noteToken = (env: Record<string, string | undefined> = process.env): string => { for (const k of ['TS3_CI_TOKEN', 'PERSONAL_GITHUB_TOKEN']) { const t = (env[k] ?? '').trim(); if (TOKEN.test(t)) return t; } return ''; };

// ---------- desktop toast (text goes through an environment variable, never into the script) ----------
export const toastOk = (t: string) => /^[\x20-\x7e]{1,200}$/.test(t) && !/[`"$%\\^&|<>]/.test(t);
export function toastCommands(text: string): { cmd: string; args: string[]; env: Record<string, string> }[] {
  if (!toastOk(text)) throw new Error('toast text must be plain printable ASCII (no quotes, $, %, \\, &, |, <, >)');
  const ps = `$t=$env:TS3CI_TOAST;[void][Windows.UI.Notifications.ToastNotificationManager,Windows.UI.Notifications,ContentType=WindowsRuntime];` +
    `$x=[Windows.UI.Notifications.ToastNotificationManager]::GetTemplateContent('ToastText01');$x.GetElementsByTagName('text')[0].AppendChild($x.CreateTextNode($t))|Out-Null;` +
    `[Windows.UI.Notifications.ToastNotificationManager]::CreateToastNotifier('TS3 CI').Show([Windows.UI.Notifications.ToastNotification]::new($x))`;
  const SYS = 'C:\\Windows\\System32';
  return [{ cmd: `${SYS}\\WindowsPowerShell\\v1.0\\powershell.exe`, args: ['-NoProfile', '-NonInteractive', '-Command', ps], env: { TS3CI_TOAST: text } },
    { cmd: `${SYS}\\msg.exe`, args: ['*', text], env: {} }];   // fallback when the toast call fails
}
export function showToast(text: string, run: Run, dry: boolean): string {
  const c = toastCommands(text);
  if (dry) return `dry: would show toast "${text}" (powershell WinRT toast, fallback msg.exe *)`;
  for (const x of c) { const r = run(x.cmd, x.args, { env: x.env }); if (!r.code) return `toast shown via ${x.cmd.split('\\').pop()}`; }
  return 'toast failed (powershell and msg.exe)';
}

// ---------- self-check ----------
export async function selfCheck(): Promise<void> {
  const CI = 'C:\\ts3\\probe-out\\ci', R = 'C:\\ts3', sha = 'a'.repeat(40), branch = 'redemptor/Fix-Thing_1';
  const files = new Map<string, string>(), cmds: string[] = [];
  const dirOf = (p: string) => p.endsWith(sep) ? p : p + sep;
  const fs: Fs = { exists: p => files.has(p) || [...files.keys()].some(k => k.startsWith(dirOf(p))), read: p => files.get(p) ?? null, write: (p, t) => void files.set(p, t),
    list: p => [...new Set([...files.keys()].filter(k => k.startsWith(dirOf(p))).map(k => k.slice(dirOf(p).length).split(sep)[0]))], mkdir: () => {}, move: (a, b) => { if (!files.has(a)) throw new Error('ENOENT'); files.set(b, files.get(a)!); files.delete(a); }, rm: p => { for (const k of [...files.keys()]) if (k === p || k.startsWith(dirOf(p))) files.delete(k); } };
  files.set(join(R, 'tools', 'harness', 'repros.json'), JSON.stringify([{ id: 'r-one' }, { id: 'r-two' }]));
  files.set(join(R, 'tools', 'harness', 'queues', 'a.json'), '{"jobs":[{"id":"x","save":"Baseline-BP-Spring.sims3"}]}');
  files.set(join(R, 'tools', 'harness', 'check.ts'), '');
  const ctx = masterCtx(R, fs, j => j.timeoutMin ?? 30, 180);
  const J = (o: object = {}) => ({ id: 'j1', asi: 'tested', save: 'Baseline-BP-Spring', timeoutMin: 30, run: { repro: 'r-one' }, ...o });
  const v = (jobs: unknown[], c = ctx) => validateQueue(JSON.stringify({ jobs }), c);
  assert.deepEqual([v([J()]).ok, v([J()]).estMin], [true, 30]);
  assert.ok(validateQueue(JSON.stringify([J()]), ctx).ok, 'bare list');
  const bad: [unknown[], RegExp][] = [
    [[J({ run: { repro: 'nope' } })], /not in master's repros/], [[J({ save: 'Mystery' })], /not used by any queue/], [[J({ run: { matrix: ['x'] } })], /exactly one/],
    [[J({ run: { repro: 'r-one', script: ['check.ts'] } })], /exactly one/], [[J({ run: { script: ['evil.ts'] } })], /not a tools\/harness/], [[J({ run: { script: ['check.ts', '..\\x'] } })], /plain strings/],
    [[J({ run: { profile: { minutes: 5 } } })], /need repro/], [[J({ fixesPackage: 'x' })], /fixesPackage is not allowed/], [[J({ asi: 'game-copy/x.asi' })], /asi must be/], [[J({ asi: 'Branch' })], /asi must be/],
    [[J({ id: 'a b' })], /id must be/], [[J(), J()], /duplicate/], [[J({ timeoutMin: 100 }), J({ id: 'j2', timeoutMin: 100 })], /over the cap of 180/],
    [Array.from({ length: 21 }, (_, i) => J({ id: `j${i}`, timeoutMin: 1 })), /max 20/],
  ];
  for (const [jobs, re] of bad) { const r = v(jobs); assert.ok(!r.ok && r.reasons.some(x => re.test(x)), `${re} -> ${JSON.stringify(r.reasons)}`); }
  for (const k of ['extraAsi', 'ini', 'modSet', 'clearUserDirs', 'content', 'quitsGame', 'preflightGone', 'gameArgs']) { const r = v([J({ [k]: { asi: 'game-copy/evil.asi' } })]); assert.ok(!r.ok && r.reasons.some(x => x.includes(`key "${k}" is not allowed`)), k); }
  assert.ok(!validateQueue(JSON.stringify({ jobs: [J()], extraAsi: {} }), ctx).ok && validateQueue(JSON.stringify({ jobs: [J()], note: 'x' }), ctx).ok, 'queue-level whitelist');
  assert.ok(v([J({ logRequire: { '^x': 1 }, regexCases: {}, note: 'n' })]).ok, 'allowed optional keys');
  const sc = scrubEnv({ PATH: 'p', GITHUB_TOKEN: 'a', gh_x: 'a', AWS_REGION: 'r', MY_SECRET: 'a', DB_PASSWORD: 'a', API_KEY: 'a', Cred_Z: 'a', PERSONAL_GITHUB_TOKEN: 'a', SystemRoot: 'C:\\Windows', TS3_CI_TOKEN: 'a' });
  assert.deepEqual(Object.keys(sc), ['PATH', 'SystemRoot'], 'env scrubbed');
  for (const k of ['profOpts', 'story', 'loadWorld', 'js', 'noEnv', 'travel', 'bogus']) { const r = v([J({ run: { profile: { repro: 'r-two', [k]: 1 } } })]); assert.ok(!r.ok && r.reasons.some(x => /run\.profile key/.test(x)), `profile.${k} refused`); }
  assert.ok(!v([J({ run: { profile: { repros: [{ id: 'r-two', path: 'x' }] } } })]).ok, 'repros item key refused');
  assert.ok(v([J({ run: { profile: { repro: 'r-two', minutes: 5, seed: 3, ab: 'a,b', fixesOn: 'x', untilCompares: 4 } } })]).ok, 'safe profile keys accepted');
  assert.ok(v([J({ run: { profile: { repros: [{ id: 'r-two' }] } } })]).ok); assert.ok(v([J({ asi: 'branch' })]).ok, 'asi branch accepted');
  assert.ok(validateQueue('{', ctx).reasons[0].includes('not JSON') && !validateQueue('{"jobs":[]}', ctx).ok);
  assert.equal(requestId(branch, sha), 'redemptor-fix-thing-1-aaaaaaaaaaaa'); assert.ok(ID.test(requestId(branch, sha)) && !ID.test('../x-aaaaaaaaaaaa') && !ID.test('a\\b-aaaaaaaaaaaa'));
  // staging
  const body = JSON.stringify({ jobs: [J()] });
  const mkRun = (over: Partial<Record<string, { code: number; out: string }>> = {}): Run => (cmd, args) => {
    const k = args.includes('cat-file') ? 'cat' : args.includes('show') ? 'show' : args.includes('log') ? 'log' : args.includes('--dry-run') ? 'dry' : args.includes('--at') ? 'audit' : 'other';
    cmds.push(k); if (k === 'dry') dryText = files.get(args[1]) ?? ''; return over[k] ?? ({ cat: { code: 0, out: `${body.length}\n` }, show: { code: 0, out: body }, log: { code: 0, out: 'Redemptor\n' }, dry: { code: 0, out: '' }, audit: { code: 0, out: '' } } as any)[k] ?? { code: 0, out: '' };
  };
  const env = (run: Run, cap?: number): StageEnv => ({ cfg: { git: 'git', testRequestMaxMin: cap }, ciDir: CI, mainRoot: R, fs, run, now: () => 1e12, estMin: ctx.estMin, node: 'node', host: 'lenovo' });
  const built = { steam: { sha256: 'f'.repeat(64) } };
  let dryText = '';
  assert.equal(await stageRequest(env(mkRun({ cat: { code: 128, out: 'fatal' } })), { branch, sha }, built), null, 'no request file: nothing staged');
  const s = await stageRequest(env(mkRun()), { branch, sha }, built)!;
  const pf = join(CI, 'test-requests', 'pending', `${s.id}.json`);
  assert.equal(s.state, 'pending'); assert.match(s.toast!, /^TS3 CI \(lenovo\): test request from redemptor\/Fix-Thing_1 @aaaaaaaa waiting for your OK \(30 min\)$/); assert.ok(toastOk(s.toast!));
  const saved = JSON.parse(files.get(pf)!); assert.deepEqual([saved.branch, saved.sha, saved.author, saved.estMin, saved.queue.jobs.length], [branch, sha, 'Redemptor', 30, 1]);
  assert.ok(!files.has(join(CI, 'test-requests', `check-${s.id}.json`)), 'temp check file removed'); assert.match(s.note, /Waiting for Rodney's OK/);
  assert.equal(await stageRequest(env(mkRun()), { branch, sha }, built), null, 'staged once only');
  // multi-host (docs/1022 §11): claim before staging, host targeting, retry on API failure
  {
    const claims: string[] = []; const withClaim = (r: 'won' | 'lost' | 'error', run: Run = mkRun()): StageEnv => ({ ...env(run), claim: async (id2, s2) => (claims.push(`${id2}:${s2.slice(0, 12)}`), r) });
    const shaC = '1'.repeat(40), idC = requestId(branch, shaC), pfC = join(CI, 'test-requests', 'pending', `${idC}.json`);
    assert.equal(await stageRequest(withClaim('lost'), { branch, sha: shaC }, built), null, 'another host holds the claim'); assert.ok(!files.has(pfC), 'nothing written when the claim is lost');
    assert.equal(await stageRequest(withClaim('error'), { branch, sha: shaC }, built), 'retry', 'claim could not be posted or read: retry next tick'); assert.ok(!files.has(pfC), 'no claim, no staging');
    const won = await stageRequest(withClaim('won'), { branch, sha: shaC }, built) as Staged; assert.equal(won.state, 'pending'); assert.ok(won.note.includes('on host `lenovo`'), won.note);
    assert.deepEqual(claims, [`${idC}:111111111111`, `${idC}:111111111111`, `${idC}:111111111111`]); assert.equal(JSON.parse(files.get(pfC)!).host, 'lenovo');
    // targeting: a request aimed at another host is not staged here and not even claimed; "any" and our own name are
    const aimed = (h: unknown, run?: Run) => { const b = JSON.stringify({ host: h, jobs: [J()] }); return mkRun({ cat: { code: 0, out: `${b.length}\n` }, show: { code: 0, out: b } }); };
    claims.length = 0;
    assert.equal(await stageRequest(withClaim('won', aimed('alienware')), { branch, sha: '2'.repeat(40) }, built), null, 'host alienware: not ours'); assert.equal(claims.length, 0, 'no claim for another host\'s request');
    for (const [h, sh] of [['any', '3'], ['lenovo', '4']] as const) { const r = await stageRequest(withClaim('won', aimed(h)), { branch, sha: sh.repeat(40) }, built) as Staged; assert.equal(r.state, 'pending', String(h)); assert.equal(JSON.parse(files.get(join(CI, 'test-requests', 'pending', `${r.id}.json`))!).queue.host, undefined, 'host stripped from the stored queue'); }
    assert.equal(JSON.parse(files.get(join(CI, 'test-requests', 'pending', `${requestId(branch, '4'.repeat(40))}.json`))!).targetHost, 'lenovo');
    for (const [bad, bs] of [['Bad Host', '5'], [5, '6'], ['', '8']] as const) { const r = await stageRequest(withClaim('won', aimed(bad)), { branch, sha: bs.repeat(40) }, built) as Staged; assert.equal(r.state, 'rejected', String(bad) + JSON.stringify(r)); assert.match(r.note, /host must be "any" or a host name/); }
    assert.ok(validateQueue(JSON.stringify([J()]), ctx).ok, 'bare array still fine');
    // timed-out unapproved request: release first, then rejected; a failed release keeps it pending
    const rels: string[] = [], ex = (ok: boolean, now: number) => ({ ciDir: CI, fs, now: () => now, host: 'lenovo', release: async (i: string) => (rels.push(i), ok), post: async (b: string) => { posts2.push(b); return 'posted'; } }), posts2: string[] = [];
    assert.deepEqual(await expirePending(ex(true, 1e12 + 23 * 3600e3), 24), [], 'not yet 24 h'); assert.deepEqual(rels, []);
    assert.deepEqual(await expirePending(ex(false, 1e12 + 25 * 3600e3), 24), [], 'release failed: still pending'); assert.ok(files.has(pfC));
    const gone = await expirePending(ex(true, 1e12 + 25 * 3600e3), 24); assert.ok(gone.includes(idC) && !files.has(pfC) && files.has(join(CI, 'test-requests', 'rejected', `${idC}.json`)), 'timed out, released, moved');
    assert.ok(posts2[0].includes('timed out on host `lenovo`'));
  }
  // rejected: master's own parser or audit says no, a bad request, over the cap
  for (const [name, over, re] of [['dry', { dry: { code: 1, out: 'Error: job x: fixes must be list' } }, /queue.ts --dry-run exit 1/], ['audit', { audit: { code: 2, out: 'V rule-9 q: no smoke | fix: x\n' } }, /test-audit: V rule-9/]] as const) {
    files.clear(); files.set(join(R, 'tools', 'harness', 'repros.json'), '[{"id":"r-one"}]'); files.set(join(R, 'tools', 'harness', 'queues', 'a.json'), '{"save":"Baseline-BP-Spring"}');
    const r = await stageRequest(env(mkRun(over as any)), { branch, sha }, built)!;
    assert.equal(r.state, 'rejected', name); assert.match(r.note, re); assert.ok(!r.toast); assert.ok(files.has(join(CI, 'test-requests', 'rejected', `${r.id}.json`)));
  }
  assert.equal((await stageRequest(env(mkRun({ cat: { code: 0, out: '999999\n' } })), { branch, sha: 'b'.repeat(40) }, built) as Staged).state, 'rejected');
  assert.equal((await stageRequest(env(mkRun(), 10), { branch, sha: 'c'.repeat(40) }, built) as Staged).state, 'rejected', 'cap from config');
  // approve / reject
  files.clear(); files.set(join(R, 'tools', 'harness', 'repros.json'), '[{"id":"r-one"}]'); files.set(join(R, 'tools', 'harness', 'queues', 'a.json'), '{"save":"Baseline-BP-Spring"}');
  const st = await stageRequest(env(mkRun()), { branch, sha }, built)!, calls: string[][] = [], posts: string[] = [];
  const pkg = join(CI, 'test-requests', 'builds', st.id, 'ts3fixes.package');
  const ae = (o: Partial<AEnv> = {}): AEnv => ({ ciDir: CI, mainRoot: R, fs, now: () => 1e12, log: () => {}, node: 'node', git: 'git', tar: 'tar', steamRefDir: 'C:\\ref', hash: p => `h${p.length}`, treeOk: () => ({ ok: true }), branchHead: () => 'd'.repeat(40), dry: false, host: 'lenovo',
    post: async b => (posts.push(b), 'posted'), run: (cmd, args, o) => { calls.push([cmd, ...args]); if (String(args[0]).endsWith('build-fixes.ts')) fs.write(join(o!.env!.TS3_BUILD_DIR, 'ts3fixes.package'), 'pkg'); if (cmd === 'cmd.exe' && args[2]?.endsWith('build.cmd')) fs.write(join(args[3], 'ts3native.asi'), 'asi'), fs.write(join(args[3], 'ts3native.ini'), 'ini'); if (cmd === 'cmd.exe' && args[1] === 'copy') fs.write(args[4], fs.read(args[3]) ?? ''); return { code: 0, out: '' }; }, ...o });
  assert.deepEqual(list({ ciDir: CI, fs, now: () => 1e12 + 120000 }).map(l => l.replace(/\s+/g, ' ')), [`${st.id} ${branch} 30 min 1 job(s) 2 min ago`]);
  await assert.rejects(approve(ae(), '../etc-aaaaaaaaaaaa'), /bad id/); await assert.rejects(reject(ae(), '..\\x-aaaaaaaaaaaa', 'r'), /bad id/); await assert.rejects(approve(ae(), 'nothere-aaaaaaaaaaaa'), /no pending/);
  const before = calls.length; assert.match(await approve(ae({ dry: true }), st.id), /dry run/); assert.equal(calls.length, before); assert.ok(fs.exists(join(CI, 'test-requests', 'pending', `${st.id}.json`)), 'dry run keeps pending');
  assert.match(await approve(ae({ treeOk: () => ({ ok: false, why: 'symlink' }) }), st.id).catch(x => x.message), /export refused: symlink/);
  const sawScrub: boolean[] = [], ae0 = ae().run;
  const aeS = (o: Partial<AEnv> = {}) => ae({ run: (cmd, args, oo) => { if (String(args[0]).endsWith('build-fixes.ts') || args[2]?.endsWith('build.cmd')) sawScrub.push(oo?.scrub === true); return ae0(cmd, args, oo); }, ...o });
  // lock: a failing approve goes back to pending; a second approve of a finished id refuses
  const relF: string[] = [];
  const failing = ae({ release: async i => (relF.push(i), true), run: (cmd, args) => ({ code: String(args[0]).endsWith('build-fixes.ts') ? 1 : 0, out: 'boom' }) });
  await assert.rejects(approve(failing, st.id), /build-fixes failed/); assert.ok(files.has(pf) && !fs.exists(join(CI, 'test-requests', 'approving')), 'rolled back to pending'); assert.deepEqual(relF, [st.id], 'failed approve releases the claim');
  const racing = ae({ fs: { ...fs, move: () => { throw new Error('ENOENT'); } } }); await assert.rejects(approve(racing, st.id), /being approved right now/);
  const logs: string[] = [], msg = await approve(aeS({ log: l => logs.push(l) }), st.id);
  assert.ok(logs.some(l => /WARN: rebuilt package sha256 differs/.test(l)), 'mismatch warned');
  await assert.rejects(approve(ae(), st.id), /already approved/); assert.ok(!fs.exists(join(CI, 'test-requests', 'approving')), 'lock gone after approve');
  assert.deepEqual(sawScrub, [true], 'contributor build runs with a scrubbed env');
  const rec = JSON.parse(files.get(join(CI, 'test-requests', 'approved', `${st.id}.json`))!);
  assert.equal(rec.approved.ciBuildMatch, false, 'rebuilt sha256 differs from the CI build: recorded');
  // verify before chain start: hashes of package / queue against the record
  const root = R;
  const okv = verifyApproved(rec, root, p => p.endsWith('ts3fixes.package') ? rec.approved.sha256['ts3fixes.package'] : createHash('sha256').update(fs.read(p) ?? '').digest('hex'), p => fs.exists(p) || p === join(root, rec.approved.package));
  assert.deepEqual(okv, { ok: true, problems: [] });
  const badv = verifyApproved(rec, root, p => 'e'.repeat(64), () => true); assert.ok(!badv.ok && badv.problems.length >= 2, JSON.stringify(badv));
  assert.ok(!verifyApproved(rec, root, p => rec.approved.sha256['ts3fixes.package'], p => !p.endsWith('ts3fixes.package')).ok, 'missing file refused');
  assert.match(msg, /approved .* chain ci-redemptor-fix-thing-1-aaaaaaaaaaaa/); assert.ok(posts.at(-1)!.includes('approved by Rodney') && posts.at(-1)!.includes('aaaaaaaaaaaa'));
  const q = JSON.parse(files.get(join(CI, 'test-requests', 'approved', 'queues', `ci-${st.id}.json`))!);
  assert.equal(q.jobs[0].fixesPackage, `probe-out/ci/test-requests/builds/${st.id}/ts3fixes.package`); assert.match(q.jobs[0].pinReason, /^CI build redemptor\/Fix-Thing_1 @aaaaaaaa/);
  assert.ok(calls.some(c => c[1]?.endsWith('idle-watchdog.ts') && c.includes('90')), 'backlog registered');
  assert.ok(calls.some(c => c.includes('archive') && c.includes(sha)), 'export pinned to the request sha');
  assert.ok([...files.keys()].some(k => k.includes('backlog') && k.endsWith('90-ci-redemptor-fix-thing-1-aaaaaaaaaaaa.sh')) && !fs.exists(join(CI, 'test-requests', 'pending', `${st.id}.json`)));
  assert.ok(files.has(join(CI, 'test-requests', 'approved', `${st.id}.json`)));
  assert.ok(!calls.some(c => c[2]?.endsWith('build.cmd')), 'no native build without asi branch'); assert.deepEqual(Object.keys(JSON.parse(files.get(join(CI, 'test-requests', 'approved', `${st.id}.json`))!).approved.sha256), ['ts3fixes.package']);
  // asi branch: native built from the pinned sha, sha256 of every installed file recorded, asi + iniBase pinned
  files.clear(); files.set(join(R, 'tools', 'harness', 'repros.json'), '[{"id":"r-one"}]'); files.set(join(R, 'tools', 'harness', 'queues', 'a.json'), '{"save":"Baseline-BP-Spring"}');
  const bsha = 'f'.repeat(40), nb = JSON.stringify({ jobs: [J({ asi: 'branch' }), J({ id: 'j2', asi: 'tested' })] });
  const stb = await stageRequest(env(mkRun({ cat: { code: 0, out: `${nb.length}\n` }, show: { code: 0, out: nb } })), { branch, sha: bsha }, built)!; assert.equal(stb.state, 'pending', stb.note);
  assert.ok(dryText.includes('"tested"') && !dryText.includes('"branch"'), 'queue.ts dry-run saw asi branch rewritten to the placeholder');
  calls.length = 0; sawScrub.length = 0; await approve(aeS(), stb.id); assert.deepEqual(sawScrub, [true, true], 'build-fixes and native build both scrubbed');
  const qb = JSON.parse(files.get(join(CI, 'test-requests', 'approved', 'queues', `ci-${stb.id}.json`))!), bd = `probe-out/ci/test-requests/builds/${stb.id}`;
  assert.deepEqual([qb.jobs[0].asi, qb.jobs[0].iniBase, qb.jobs[1].asi, qb.jobs[1].iniBase], [`${bd}/ts3native.asi`, `${bd}/ts3native.ini`, 'tested', undefined]);
  assert.ok(calls.some(c => c[0] === 'cmd.exe' && c[3]?.endsWith('build.cmd')) && calls.some(c => c.includes('archive') && c.includes(bsha)), 'native built from the exported pinned sha');
  assert.deepEqual(Object.keys(JSON.parse(files.get(join(CI, 'test-requests', 'approved', `${stb.id}.json`))!).approved.sha256), ['ts3fixes.package', 'ts3native.asi', 'ts3native.ini']);
  const gh = 'ghp_' + 'x'.repeat(36), gp = 'ghp_' + 'y'.repeat(36);
  assert.deepEqual([noteToken({}), noteToken({ PERSONAL_GITHUB_TOKEN: gp }), noteToken({ TS3_CI_TOKEN: gh, PERSONAL_GITHUB_TOKEN: gp }), noteToken({ TS3_CI_TOKEN: 'bad', PERSONAL_GITHUB_TOKEN: gp })], ['', gp, gh, gp]);
  assert.equal(estMinOf({ run: { profile: { minutes: 5, repro: 'x' } } }), 8);
  // reject
  files.clear(); files.set(join(R, 'tools', 'harness', 'repros.json'), '[{"id":"r-one"}]'); files.set(join(R, 'tools', 'harness', 'queues', 'a.json'), '{"save":"Baseline-BP-Spring"}');
  const st2 = await stageRequest(env(mkRun()), { branch, sha: 'e'.repeat(40) }, built)!;
  const relR: string[] = [];
  assert.match(await reject(ae({ release: async i => (relR.push(i), true) }), st2.id, 'not now `@x`'), /rejected .*release marker: posted; PR note: posted/); assert.deepEqual(relR, [st2.id], 'reject releases the claim'); assert.ok(posts.at(-1)!.includes('on host `lenovo`')); assert.ok(!posts.at(-1)!.includes('`@x`') && posts.at(-1)!.includes('(at)x'));
  assert.ok(files.has(join(CI, 'test-requests', 'rejected', `${st2.id}.json`)));
  // backlog script and toast
  const bs = backlogScript({ M: '/c/ts3', Q: '/c/ts3/q.json', chain: 'ci-x', A: '/c/ts3/a.json' }); assert.match(bs, /chain\.ts start \$C \/c\/ts3\/q\.json/); assert.throws(() => backlogScript({ M: '/c/a b', Q: '/q', chain: 'x', A: '/a' }), /unsafe/);
  assert.ok(bs.indexOf('node tools/ci/test-request.ts verify /c/ts3/a.json') > 0 && bs.indexOf('node tools/ci/test-request.ts verify') < bs.indexOf('chain.ts start'), 'verify runs before chain start');
  assert.throws(() => toastCommands('say "hi"'), /plain printable/); assert.throws(() => toastCommands('a\nb'), /plain printable/);
  const tc = toastCommands('TS3 CI: x'); assert.equal(tc[0].env.TS3CI_TOAST, 'TS3 CI: x'); assert.ok(!tc[0].args.join(' ').includes('TS3 CI: x'), 'text only via the environment');
  assert.match(showToast('TS3 CI: x', () => { throw new Error('dry must not run'); }, true), /^dry: would show toast/);
  const tried: string[] = []; assert.match(showToast('TS3 CI: x', c => (tried.push(c), { code: tried.length === 1 ? 1 : 0, out: '' }), false), /msg\.exe/); assert.equal(tried.length, 2);
  console.log('test-request self-check ok');
}

// ---------- CLI ----------
if (process.argv[1] && fileURLToPath(import.meta.url) === process.argv[1]) void (async () => {   // not a top-level await: mod-poller.ts imports this file and the CLI imports mod-poller.ts, so a cycle would never settle
  const { parseArgs } = await import('node:util');
  const { values, positionals } = parseArgs({ allowPositionals: true, options: { 'self-check': { type: 'boolean' }, 'dry-run': { type: 'boolean' } } });
  if (values['self-check']) await selfCheck();
  else if (positionals[0] === 'verify') {   // run by the backlog script from the main checkout (cwd): exit 1 = do not start the chain
    const fsm = await import('node:fs'); let rec: any = null; try { rec = JSON.parse(fsm.readFileSync(positionals[1] ?? '', 'utf8')); } catch { /* unreadable: refuse below */ }
    const v = rec ? verifyApproved(rec, process.cwd(), p => createHash('sha256').update(fsm.readFileSync(p)).digest('hex'), fsm.existsSync) : { ok: false, problems: ['approved record unreadable'] };
    console.log(v.ok ? 'verify ok' : `REFUSED to start: ${v.problems.join('; ')}`); process.exitCode = v.ok ? 0 : 1;
  } else if (positionals[0] === 'notify-selfcheck') console.log(showToast('TS3 CI: test request from redemptor/x @aaaaaaaa waiting for your OK (30 min)', () => ({ code: 0, out: '' }), true));
  else if (['list', 'approve', 'reject'].includes(positionals[0] ?? '')) {
    const fsm = await import('node:fs'), cc = await import('./ci-common.ts'), mp = await import('./mod-poller.ts');
    const p = mp.realPaths(), cfg = cc.parseConfig(fsm.readFileSync(join(p.ciDir, 'config.json'), 'utf8'));
    const run: Run = (cmd, args, o) => mp.runReal(cmd, args, o);
    const rfs: Fs = { exists: fsm.existsSync, read: f => { try { return fsm.readFileSync(f, 'utf8'); } catch { return null; } }, write: (f, t) => fsm.writeFileSync(f, t), list: f => { try { return fsm.readdirSync(f); } catch { return []; } },
      mkdir: f => void fsm.mkdirSync(f, { recursive: true }), move: (a, b) => fsm.renameSync(a, b), rm: f => fsm.rmSync(f, { recursive: true, force: true }) };
    const tok = () => noteToken(), cl = await import('./claims.ts'), host = cc.hostOf(cfg);
    const e: AEnv = { ciDir: p.ciDir, mainRoot: p.mainRoot, fs: rfs, run, now: Date.now, log: s => console.log(s), node: process.execPath, git: cfg.git, tar: mp.TAR_EXE, steamRefDir: cfg.steamRefDir,
      hash: p => createHash('sha256').update(fsm.readFileSync(p)).digest('hex'), treeOk: ls => mp.treeCheck(ls), dry: !!values['dry-run'], host,
      release: async i => { const t = tok(); return t ? cl.release({ repo: cfg.repo, pr: cfg.pr, token: t, host, post: cc.postComment }, i).catch(() => false) : false; },
      post: async body => { const t = tok(); if (!t) return 'not posted (neither TS3_CI_TOKEN nor PERSONAL_GITHUB_TOKEN set in this shell; post by hand)'; const r = await cc.postComment(cfg.repo, cfg.pr, body, t).catch(() => ({ ok: false, status: 0 })); return r.ok ? 'posted' : `not posted (HTTP ${r.status})`; },
      branchHead: b => { const r = run(cfg.git, ['-C', join(p.ciDir, 'mirror.git'), 'rev-parse', `refs/heads/${b}`]); return r.code ? null : r.out.trim(); } };
    const id = positionals[1] ?? '';
    if (positionals[0] === 'list') console.log(list(e).join('\n') || 'no pending test requests');
    else if (!id) console.log('usage: approve <id> [--dry-run] | reject <id> [reason]');
    else console.log(positionals[0] === 'approve' ? await approve(e, id) : await reject(e, id, positionals.slice(2).join(' ')));
  } else console.log('usage: node tools/ci/test-request.ts list | approve <id> [--dry-run] | reject <id> [reason] | verify <approved.json> | notify-selfcheck | --self-check');
})();
