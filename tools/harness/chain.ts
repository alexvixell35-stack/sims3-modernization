// A chain of game test queues run one at a time, outside any AI session (replaces the hand-written probe-out/queue/chain-*.sh).
//   node tools/harness/chain.ts start <name> [--stop-on-fail] [--after <chain>[,<chain>]] [--cutoff HH:MM] <queue-spec>[?--only=a,b]...   detach, print PID and log path
//     --after: wait until each named chain has ended, stopped or died before the first queue (Phase B after Phase A lanes)
//   node tools/harness/chain.ts status <name>                                   current queue, done / left, exit codes
//   node tools/harness/chain.ts stop <name>                                     kill the chain and its queue child, by PID only
//   node tools/harness/chain.ts resume <name>                                   a DEAD chain (pid gone, no end line) again from its first
//     not-done queue; the running one reruns from its running job (chain-resume.ts; the idle-watchdog tick does this once per day)
//   node tools/harness/chain.ts --self-test
// queue-spec: `path/to/queue.json` (relative to this checkout's repo root) or `<worktree-dir>:<queue.json path>` (the queue lives in
// that worktree; it runs with cwd = the worktree, so its own queue.ts, game-copy junction and pinned builds are used). A relative
// worktree-dir is resolved from the repo root.
// queue.ts flags: a spec may end in `?--only=a,b&--from=<job id>`, passed to queue.ts after the queue path, so
// `<worktree>:<queue.json>?--only=a,b` resumes part of a queue without a hand-filtered queue JSON. Allowed: --only, --from, --no-smoke, --stop-on-fail.
// Before each queue the chain waits (poll 30 s) until `track.ts status` shows no job, no game and no queue, then runs
// `node tools/harness/queue.ts <q> < /dev/null`. A FAIL (non-zero exit) goes on to the next queue unless --stop-on-fail.
// State probe-out/queue/chain-<name>.json, log chain-<name>.log (hold.ts QUEUE_DIR: shared by all worktrees). track.ts lists the
// running chain in "chains:" as chain-<name>.ts and `track.ts stop|switch` kills it like a chain script. Two chains never start
// a queue at the same moment: chain-run.lock (mkdir, holder pid) is held while a queue runs.
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import { reapLine } from './reap-watchers.ts';
import { closeSync, existsSync, mkdirSync, openSync, readdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { basename, isAbsolute, join, resolve } from 'node:path';
import { QUEUE_DIR } from './hold.ts';
import { readDeferred } from './skip-fixed.ts';
import { failed, preflight, PREFLIGHT_EXIT, report as preflightReport } from './preflight.ts';
import { GAME_EXE, gameRunning } from './game-exe.ts';
import { checkLine, guardStart, restore as playerRestore } from './player-baseline.ts';
import { pendingNext } from './repin.ts';
import { guardNow, jobIdsOf, markStopped, prepare, resumeQueued } from './chain-resume.ts';
import { guardExit, killTree, track } from '../proctree.ts';
import { hideEnv } from './hide-spawns.ts';
import { addAttention, type Att } from './attention.ts';

const HERE = import.meta.dirname, ROOT = resolve(HERE, '..', '..');
const stamp = () => new Date().toISOString().replace('T', ' ').slice(0, 19);
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));

export type Q = { spec: string; cwd: string; queue: string; status: 'wait' | 'run' | 'done'; flags?: string[]; preflight?: string; propagate?: string; stale?: boolean; start?: string; end?: string; exit?: number };
export type State = { name: string; pid: number; child?: number; stopOnFail: boolean; after?: string[]; started: string; ended?: string; stopped?: string; resumes?: string[]; queues: Q[] };

// `spec?--only=a,b&--from=x`: split off queue.ts flags (`--k=v` becomes `--k v`, a bare `--k` stays); only FLAGS_OK pass
const FLAGS_OK = new Set(['--only', '--from', '--no-smoke', '--stop-on-fail']);
// --cutoff HH:MM of chain.ts start (night chain: the rule-34 audit budget runs to the cutoff); removes the pair from rest
// mutant: ["cutoff not validated", "!/^\\d\\d:\\d\\d$/.test(v ?? '')", "false"]
// mutant: ["cutoff pair kept in rest", "rest.splice(i, 2)[1]", "rest[i + 1]"]
export function cutoffArg(rest: string[]): { cutoff?: string; error?: string } {
  const i = rest.indexOf('--cutoff'); if (i < 0) return {};
  const v = rest.splice(i, 2)[1];
  return !/^\d\d:\d\d$/.test(v ?? '') ? { error: '--cutoff needs HH:MM' } : { cutoff: v };
}
// test-audit.ts exits 0 (clean) or 2 (V line, usage); null (timeout, signal, spawn error) and a crash (1) mean unaudited: refuse
// mutant: ["unaudited chain armed", "status === 0 ? ''", "status !== 2 ? ''"]
export function auditRefusal(status: number | null): string {
  return status === 0 ? '' : status === 2 ? 'test-audit V line(s) above (fix them, or a queue-level "auditWaive": { "<rule>": "<reason>" }; a chain line: "chain:<rule>")'
    : `test-audit did not finish (exit ${status}), the chain is not audited`;
}
// the queue as test-audit.ts takes it: absolute path plus the spec's --only / --from and its worktree, so jobs the chain leaves out never block it
// mutant: ["audit sees every job", "f.length ? `?${f.join('&')}` : ''", "''"]
export function auditSpec(q: { cwd: string; queue: string; flags?: string[] }, root = ROOT): string {
  const f = (q.flags ?? []).flatMap((k, i, a) => k === '--only' || k === '--from' ? [`${k}=${a[i + 1]}`] : []);
  if (resolve(q.cwd) !== resolve(root)) f.push(`--repo=${resolve(q.cwd)}`); // test-audit reads that worktree's repros.json, not main's
  return resolve(q.cwd, q.queue) + (f.length ? `?${f.join('&')}` : '');
}
// the whole arm-time audit of `start`, in one function so the self-test runs what start runs; '' = armable
// mutant: ["map index passed as root", "queues.map(q => auditSpec(q))", "queues.map(auditSpec)"]
// mutant: ["same name accepted", "if (twin) return", "if (false) return"]
export function auditChain(queues: { cwd: string; queue: string; flags?: string[] }[], cutoff?: string, run: typeof spawnSync = spawnSync): string {
  // test-audit.ts matches findings and auditWaive by queue name: two files of one name would share a waiver
  const files = new Map<string, string>(), twin = queues.find(q => { const f = resolve(q.cwd, q.queue), n = basename(f, '.json'), had = files.get(n); files.set(n, f); return had !== undefined && had !== f; });
  if (twin) return `two different queue files are named ${basename(twin.queue)}, rename one`;
  const au = run(process.execPath, [join(HERE, 'test-audit.ts'), '--at', 'start', '--repo', ROOT, ...(cutoff ? ['--cutoff', cutoff] : []), ...queues.map(q => auditSpec(q))], { stdio: 'inherit', windowsHide: true, timeout: 300000 });
  return auditRefusal(au.status);
}
export function splitFlags(spec: string): { base: string; flags: string[] } {
  const i = spec.indexOf('?'); if (i < 0) return { base: spec, flags: [] };
  const flags = spec.slice(i + 1).split('&').filter(Boolean).flatMap(kv => {
    const [k, ...v] = kv.split('='), val = v.join('=');
    if (!FLAGS_OK.has(k)) throw new Error(`queue spec "${spec}": flag ${k} not allowed (${[...FLAGS_OK].join(' ')})`);
    if (v.length && !val) throw new Error(`queue spec "${spec}": ${k}= is empty`);
    return v.length ? [k, val] : [k];
  });
  return { base: spec.slice(0, i), flags };
}
// `C:\x\wt:tools/..json` has a drive colon: split at the last colon that is not a drive letter prefix
export function parseSpec(spec: string, root = ROOT): { cwd: string; queue: string } {
  if (!/\.json$/i.test(spec)) throw new Error(`queue spec "${spec}": expected path/to/queue.json or <worktree-dir>:<queue.json>`);
  const m = /^((?:[A-Za-z]:)?[^:]+?):(?![\\/])(.+)$/.exec(spec); // an optional drive colon (C:\) is not the separator
  if (!m) return { cwd: root, queue: spec };
  return { cwd: isAbsolute(m[1]) ? resolve(m[1]) : resolve(root, m[1]), queue: m[2] };
}

// track.ts status text -> what is busy ('' = idle)
export function busyFrom(statusText: string): string {
  const busy: string[] = [];
  for (const k of ['job', 'game', 'queues']) { const m = new RegExp(`^${k}:\\s+(.*)$`, 'm').exec(statusText); if (!m) return `no "${k}:" line in track.ts status`; if (m[1].trim() !== '-') busy.push(`${k} ${m[1].trim()}`); }
  return busy.join('; ');
}

const paths = (name: string, dir = QUEUE_DIR) => ({ state: join(dir, `chain-${name}.json`), log: join(dir, `chain-${name}.log`), lock: join(dir, 'chain-run.lock') });
const readState = (f: string): State | null => { try { return JSON.parse(readFileSync(f, 'utf8')); } catch { return null; } };
const writeState = (f: string, s: State) => { writeFileSync(f + '.tmp', JSON.stringify(s, null, 1)); renameSync(f + '.tmp', f); };
const alive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e: any) { return e.code === 'EPERM'; } };

// every release of chain-run.lock goes through here: only the holder's own pid removes it (a dead holder's lock is taken over in lock())
export function releaseLock(lock: string, pid: number) {
  let holder = 0; try { holder = Number(readFileSync(join(lock, 'pid'), 'utf8').trim()); } catch { return; }
  if (pid && holder === pid) rmSync(lock, { recursive: true, force: true });
}

export type Deps = { afterBusy?: (names: string[]) => string; idle: () => string; runQueue: (q: Q, onPid: (pid: number) => void) => Promise<number>; sleep: (ms: number) => Promise<void>; log: (m: string) => void; save: (s: State) => void; lock: () => boolean; unlock: () => void; pollMs: number; preflight?: (q: Q) => string; propagate?: (q: Q) => string; triage?: (q: Q) => string; attend?: (chain: string, queue: string, kind: Att['kind'], why: string) => void; repinNext?: (q: Q) => Q | undefined };
// a failed propagation = the queue runs on its old pin (STALE-PIN: verdict.ts labels its jobs, the attention file lists it)
export const STALE_PROP = /BLOCKED|WARNING|conflict/;
export async function runChain(s: State, d: Deps): Promise<State> {
  if (process.env.TS3_PROPAGATE === '0') { d.log('WARNING TS3_PROPAGATE=0: no fix is propagated into this chain, every queue runs on its old pin (STALE-PIN)'); d.attend?.(s.name, '*', 'STALE-PIN', 'TS3_PROPAGATE=0 at chain start'); }
  for (let n = 0; s.after?.length && d.afterBusy; n++) {
    const why = d.afterBusy(s.after); if (!why) break;
    if (n % 20 === 0) d.log(`waiting for chain(s) to end: ${why}`);
    await d.sleep(d.pollMs);
  }
  for (const q of s.queues) {
    if (q.status === 'done') continue; // a resumed chain (chain-resume.ts)
    for (let n = 0; ; n++) {
      const why = d.idle();
      if (!why && d.lock()) break;
      if (n % 20 === 0) d.log(`waiting before ${q.queue}: ${why || 'another chain starts a queue'}`);
      await d.sleep(d.pollMs);
    }
    // fix propagation (propagate.ts, docs/377) with the lock held, so no game runs while it merges and builds; a failure keeps the queue's pin
    const pr = d.propagate?.(q) ?? '';
    if (pr) { q.propagate = pr; d.log(`propagate ${q.queue}: ${pr}`); if (STALE_PROP.test(pr)) { q.stale = true; d.attend?.(s.name, q.queue, 'STALE-PIN', pr); } }
    q.status = 'run'; q.start = stamp(); d.save(s);
    // preflight.ts with this chain's copy (the queue's own worktree may predate it): FAIL = FAIL-preflight, the queue never starts
    const pf = d.preflight?.(q) ?? '';
    if (pf) { q.exit = PREFLIGHT_EXIT; q.preflight = pf; d.unlock(); d.log(`FAIL-preflight ${q.queue}: ${pf}`); }
    else {
      d.log(`start ${q.queue} (cwd ${q.cwd})`);
      try { q.exit = await d.runQueue(q, pid => { s.child = pid; d.save(s); }); } finally { d.unlock(); }
    }
    q.status = 'done'; q.end = stamp(); s.child = undefined; d.save(s);
    d.log(`end ${q.queue} exit=${q.exit}`);
    if (q.exit !== 0) d.attend?.(s.name, q.queue, 'FAIL', `exit ${q.exit}${q.preflight ? ` preflight: ${q.preflight}` : ''}`);
    // docs/378: a FAILed queue (not a preflight FAIL) gets its triage-diff notes + one triage pack per failed job before anyone looks
    if (q.exit !== 0 && q.exit !== PREFLIGHT_EXIT && !q.preflight) { const t = d.triage?.(q) ?? ''; if (t) d.log(`triage ${q.queue}: ${t}`); }
    // auto-repin (repin.ts --auto): the queue stopped at a job boundary for a newer build; its remaining jobs run next from the repinned copy
    const rp = d.repinNext?.(q);
    if (rp) { s.queues.splice(s.queues.indexOf(q) + 1, 0, rp); d.save(s); d.log(`repin: ${rp.flags?.[1]} from ${rp.queue} next`); }
    if (q.exit !== 0 && s.stopOnFail) { d.log(`stop: ${q.queue} failed and --stop-on-fail`); break; }
  }
  s.ended = stamp(); s.child = undefined; d.save(s); d.log('chain done');
  return s;
}

export const summary = (s: State) => {
  const cur = s.queues.find(q => q.status === 'run'), left = s.queues.filter(q => q.status === 'wait'), done = s.queues.filter(q => q.status === 'done');
  const up = !s.ended && !s.stopped && alive(s.pid);
  return [`chain ${s.name}: ${s.ended ? `ended ${s.ended}` : s.stopped ? `stopped ${s.stopped}` : up ? `running (pid ${s.pid}${s.child ? `, queue pid ${s.child}` : ''})` : 'DEAD (process gone without ending)'}`,
    `current:  ${cur ? `${cur.queue} since ${cur.start}` : '-'}`, `done:     ${done.length}${done.length ? ` ${done.map(q => `${q.queue.replace(/^.*[\\/]/, '').replace(/\.json$/, '')}=${q.exit}`).join(' ')}` : ''}`,
    `left:     ${left.length}${left.length ? ` ${left.map(q => q.queue.replace(/^.*[\\/]/, '').replace(/\.json$/, '')).join(' ')}` : ''}`,
    ...(s.resumes?.length ? [`resumed:  ${s.resumes.join(', ')} (after an unexpected end; automatic at most once per day)`] : []),
    ...s.queues.filter(q => q.propagate && /BLOCKED|WARNING|conflict/.test(q.propagate)).map(q => `propagate: ${q.propagate}`),
    ...(n => n ? [`deferred: ${n} job(s) skipped as already fixed (skip-fixed.ts deferred ${s.name})`] : [])(readDeferred(QUEUE_DIR, s.name).jobs.length)];
};

// detach `chain.ts run <name>` (state already written) and record its pid; returns it
function launch(name: string) {
  const p = paths(name), out = openSync(p.log, 'a');
  const c = spawn(process.execPath, [join(HERE, 'chain.ts'), 'run', name], { detached: true, stdio: ['ignore', out, out], cwd: ROOT, windowsHide: true, env: hideEnv() });
  c.unref(); closeSync(out);
  const s = readState(p.state)!; s.pid = c.pid ?? 0; writeState(p.state, s);
  return c.pid;
}
// restart guard (chain-resume.ts): warn on stderr and in the chain log; never holds, never changes a Windows setting
function restartGuard(log: string) {
  let w: string[]; try { w = guardNow(); } catch (e) { w = [`restart guard failed: ${(e as Error).message}`]; }
  for (const l of w) { console.error(l); writeFileSync(log, `${stamp()} ${l}\n`, { flag: 'a' }); }
}
function killPid(pid: number) { // by PID only, with its children
  try { return killTree(pid); } catch { return false; }
}

function realDeps(name: string, dir?: string): Deps {
  const p = paths(name, dir);
  return {
    afterBusy: names => names.filter(n => { const o = readState(paths(n).state); return o && !o.ended && !o.stopped && alive(o.pid); }).join(' '),
    pollMs: 30000, sleep, save: s => writeState(p.state, s), log: m => console.log(`${stamp()} chain ${name}: ${m}`),
    idle: () => { const r = spawnSync(process.execPath, [join(HERE, 'track.ts'), 'status'], { windowsHide: true, encoding: 'utf8', timeout: 90000, stdio: ['ignore', 'pipe', 'pipe'] }); return r.error || r.status !== 0 ? `track.ts status failed (${r.error?.message ?? `exit ${r.status}`})` : busyFrom(r.stdout); },
    lock: () => {
      try { mkdirSync(p.lock); } catch (e: any) {
        if (e.code !== 'EEXIST') throw e;
        const pid = Number(readFileSync(join(p.lock, 'pid'), 'utf8').trim());
        if (pid && alive(pid)) return false;
        rmSync(p.lock, { recursive: true, force: true }); try { mkdirSync(p.lock); } catch { return false; }
      }
      writeFileSync(join(p.lock, 'pid'), String(process.pid)); return true;
    },
    unlock: () => releaseLock(p.lock, process.pid),
    propagate: q => propagateHook(q),
    attend: (chain, queue, kind, why) => { try { addAttention(chain, queue, kind, why); } catch { /* attention is a hint, never stops a chain */ } },
    triage: q => triageHook(q),
    repinNext: q => pendingNext(QUEUE_DIR, q.cwd, q.queue),
    preflight: q => { try { const rows = preflight(resolve(q.cwd, q.queue), { cwd: q.cwd }); return preflightFails(rows); } catch (e) { return `preflight error: ${e}`; } },
    // player baseline (docs/handoff/player-baseline-1205.md): this checkout's guard around every queue, whatever the worktree's queue.ts;
    // the queue's own guard is off (TS3_PLAYER_GUARD=0). A refused start (a killed run's record not restorable) = exit 4, queue not run
    runQueue: (q, onPid) => new Promise(res => {
      const say = (m: string) => console.log(`${stamp()} chain ${name}: ${m}`);
      try { for (const l of guardStart(resolve(q.cwd, q.queue), q.cwd)) say(l); } catch (e) { say(`player baseline refused ${q.queue}: ${(e as Error).message}`); res(4); return; }
      const end = (code: number) => {
        if (gameRunning()) { say(`player record kept: ${GAME_EXE} still runs (the next queue start or node tools/harness/player-baseline.ts restore puts it back)`); res(code || 1); return; }
        try { const r = playerRestore(); say(r.line); say(checkLine()); res(r.problems.length || r.diffs.length ? code || 1 : code); } catch (e) { say(`PLAYER RESTORE FAILED: ${(e as Error).message} (node tools/harness/player-baseline.ts restore)`); res(code || 1); }
      };
      const c = track(spawn(process.execPath, ['tools/harness/queue.ts', q.queue, ...(q.flags ?? [])], { windowsHide: true, cwd: q.cwd, stdio: ['ignore', 'inherit', 'inherit'], env: { ...process.env, TS3_PLAYER_GUARD: '0' } }));
      if (c.pid) onPid(c.pid);
      c.on('error', e => { say(`spawn failed: ${e.message}`); end(127); });
      c.on('exit', (code, sig) => end(code ?? (sig ? 128 : 1)));
    }),
  };
}

// propagate.ts run --line <spec>, time-boxed (TS3_PROPAGATE_MIN, default 45; TS3_PROPAGATE=0 off); returns its RESULT line or a loud warning
export function propagateHook(q: Q, run = (args: string[], ms: number) => spawnSync(process.execPath, args, { cwd: ROOT, windowsHide: true, encoding: 'utf8', timeout: ms, stdio: ['ignore', 'pipe', 'pipe'] })): string {
  if (process.env.TS3_PROPAGATE === '0' || !existsSync(join(HERE, 'propagate.ts'))) return '';
  const r = run([join(HERE, 'propagate.ts'), 'run', '--line', q.spec], Number(process.env.TS3_PROPAGATE_MIN ?? 45) * 60000);
  const res = String(r.stdout ?? '').split('\n').filter(l => l.startsWith('RESULT ')).map(l => l.slice(7).trim()).join(' | ');
  if (r.status === 0) return res;
  // killed mid-merge (timeout): never leave the worktree in a merge
  try { const gd = execFileSync('git', ['rev-parse', '--absolute-git-dir'], { cwd: q.cwd, encoding: 'utf8', windowsHide: true, timeout: 15000 }).trim(); if (existsSync(join(gd, 'MERGE_HEAD'))) execFileSync('git', ['merge', '--abort'], { cwd: q.cwd, windowsHide: true, timeout: 60000, stdio: 'ignore' }); } catch { /* reported below */ }
  return `WARNING propagate.ts failed (${r.error?.message ?? `exit ${r.status}`}): queue runs on its existing pin${res ? `; ${res}` : ''}`;
}

// No console windows: the windowsHide lint and the preload that hides every child of a detached tree live in hide-spawns.ts.
// triage-diff --append (probe-out/queue/triage-<queue>.md) then triage-pack.ts for the queue's failed rows since its start; TS3_TRIAGE=0 off.
// Returns one line: `<job> <class> <pack path>` per pack, or a warning. Never throws: a failed triage must not stop the chain.
export function triageHook(q: Q, run = (args: string[]) => spawnSync(process.execPath, args, { cwd: ROOT, windowsHide: true, encoding: 'utf8', timeout: 180000, stdio: ['ignore', 'pipe', 'pipe'] })): string {
  if (process.env.TS3_TRIAGE === '0' || !existsSync(join(HERE, 'triage-pack.ts'))) return '';
  const name = q.queue.split('/').pop()!.split(String.fromCharCode(92)).pop()!.replace('.json', ''), since = (q.start ?? '').replace(' ', 'T'), keep = process.env.TS3_REPO;
  try {
    process.env.TS3_REPO = q.cwd;   // triage-diff finds the queue's results in the queue's own worktree
    if (existsSync(join(HERE, 'triage-diff.ts'))) run([join(HERE, 'triage-diff.ts'), name, '--since', since, '--append']);
    const r = run([join(HERE, 'triage-pack.ts'), name, '--root', q.cwd, '--since', since]);
    const lines = String(r.stdout ?? '').split('\n').map(l => l.trim()).filter(Boolean).map(l => l.replace(/ [0-9]+ B /, ' '));
    return r.status === 0 || r.status === 2 ? `${r.status === 0 ? 'no agent needed' : 'AGENT for UNKNOWN'}: ${lines.join(' | ')}`.slice(0, 1500) : `WARNING triage-pack.ts exit ${r.status}${r.error ? ' ' + r.error.message : ''}`;
  } catch (e) { return `WARNING triage failed: ${(e as Error).message}`; }
  finally { if (keep === undefined) delete process.env.TS3_REPO; else process.env.TS3_REPO = keep; }
}

// the FAIL rows of a preflight report as one line ('' = no FAIL): the lines are indented, `  FAIL <what>`
export const preflightFails = (rows: Parameters<typeof preflightReport>[0]): string => (failed(rows) ? preflightReport(rows).filter(l => /^\s+FAIL/.test(l)).map(l => l.trim()).join(' | ') : '');

// No console windows: the windowsHide lint and the preload that hides every child of a detached tree live in hide-spawns.ts.

const [cmd, ...rest] = process.argv.slice(2);
if (cmd === '--self-test') {
  const assert = (await import('node:assert')).strict;
  assert.deepEqual(parseSpec('tools/harness/queues/a.json', '/r'), { cwd: '/r', queue: 'tools/harness/queues/a.json' });
  assert.deepEqual(parseSpec('/x/wt:tools/harness/queues/a.json', '/r'), { cwd: resolve('/x/wt'), queue: 'tools/harness/queues/a.json' });
  if (process.platform === 'win32') assert.deepEqual(parseSpec('C:\\x\\wt:tools/q/a.json', 'C:\\r'), { cwd: resolve('C:\\x\\wt'), queue: 'tools/q/a.json' });
  assert.deepEqual(parseSpec('C:\\r\\q\\a.json', 'C:\\r'), { cwd: 'C:\\r', queue: 'C:\\r\\q\\a.json' });
  assert.deepEqual(parseSpec('.claude/worktrees/w:q/a.json', '/r'), { cwd: resolve('/r', '.claude/worktrees/w'), queue: 'q/a.json' });
  assert.throws(() => parseSpec('/x/wt:q/a.txt', '/r'), /\.json/); assert.throws(() => parseSpec('nope', '/r'), /expected/);
  { const row = (level: 'OK' | 'FAIL', what: string) => ({ job: 'j', level, what }) as any; // a lost backslash in the filter (/^\s+FAIL/) made a preflight FAIL read as clean
    assert.equal(preflightFails([row('OK', 'a'), row('FAIL', 'stale regex')]), 'FAIL stale regex'); assert.equal(preflightFails([row('OK', 'a')]), ''); }
  assert.deepEqual(splitFlags('a/b.json'), { base: 'a/b.json', flags: [] });
  assert.deepEqual(splitFlags('/wt:q/a.json?--only=a,b&--from=x&--no-smoke'), { base: '/wt:q/a.json', flags: ['--only', 'a,b', '--from', 'x', '--no-smoke'] });
  assert.throws(() => splitFlags('q.json?--dry-run'), /not allowed/); assert.throws(() => splitFlags('q.json?--only='), /empty/);
  const st = (j: string, g: string, q: string) => `hold:        -\njob:         ${j}\ngame:        ${g}\nchains:      -\nqueues:      ${q}\nmain.lock:   -\n`;
  assert.equal(busyFrom(st('-', '-', '-')), '');
  assert.equal(busyFrom(st('x pid 5 alive', '-', 'a.json pid 9')), 'job x pid 5 alive; queues a.json pid 9');
  assert.equal(busyFrom(st('-', 'TS3W.exe 4', '-')), 'game TS3W.exe 4'); assert.match(busyFrom('garbage'), /no "job:" line/);
  const mkS = (stop: boolean): State => ({ name: 't', pid: process.pid, stopOnFail: stop, started: stamp(), queues: ['a', 'b', 'c'].map(n => ({ spec: n, cwd: '/r', queue: `${n}.json`, status: 'wait' as const })) });
  let pfBad = '';
  const mkD = (exits: number[], busyFor = 0) => { const ev: string[] = []; let b = busyFor, locked = false, saves = 0;
    const d: Deps = { pollMs: 0, sleep: async () => { ev.push('sleep'); }, log: m => ev.push(m), save: () => { saves++; }, idle: () => (b-- > 0 ? 'job x' : ''), lock: () => { assert.equal(locked, false); locked = true; return true; }, unlock: () => { locked = false; },
      runQueue: async (q, onPid) => { onPid(77); return exits.shift()!; } };
    d.preflight = q => (q.queue === pfBad ? 'atlas.log require /x/ matches no format' : '');
    return { d, ev, saves: () => saves, locked: () => locked }; };
  { const m = mkD([0, 3, 0]), seen: string[] = []; m.d.triage = q => { seen.push(q.queue); return 'j UNKNOWN p.md'; }; await runChain(mkS(false), m.d);
    assert.deepEqual(seen, ['b.json'], 'triage runs only after a failed queue'); assert.ok(m.ev.includes('triage b.json: j UNKNOWN p.md')); }
  { const q: Q = { spec: 's', cwd: ROOT, queue: 'tools/harness/queues/x.json', status: 'done', start: '2026-12-09 01:00:00' }, calls: string[][] = [];
    assert.match(triageHook(q, a => { calls.push(a); return { status: 2, stdout: 'j UNKNOWN 100 B p.md\n' } as any; }), /^AGENT for UNKNOWN: j UNKNOWN p\.md$/);
    assert.ok(calls[1].includes('x') && calls[1].includes('2026-12-09T01:00:00')); assert.match(triageHook(q, () => ({ status: 1, stdout: '' }) as any), /^WARNING triage-pack\.ts exit 1/); }
  { const m = mkD([0, 3, 0], 2), r = await runChain(mkS(false), m.d);
    assert.deepEqual(r.queues.map(q => q.exit), [0, 3, 0], 'FAIL does not stop the chain'); assert.ok(r.ended && !r.child && !m.locked());
    assert.equal(m.ev.filter(e => e === 'sleep').length, 2, 'waited 2 polls while busy'); assert.ok(m.saves() >= 7); assert.deepEqual(summary(r)[3], 'left:     0'); }
  { const m = mkD([0, 3, 0]), r = await runChain(mkS(true), m.d);
    assert.deepEqual(r.queues.map(q => q.status), ['done', 'done', 'wait'], '--stop-on-fail stops after the failure'); assert.match(summary(r)[3], /^left:     1 c$/); assert.match(summary(r)[2], /^done:     2 a=0 b=3$/); }
  { pfBad = 'b.json'; const m = mkD([0, 0]), r = await runChain(mkS(false), m.d); pfBad = '';
    assert.deepEqual(r.queues.map(q => q.exit), [0, PREFLIGHT_EXIT, 0], 'preflight FAIL: queue skipped, chain goes on'); assert.ok(m.ev.some(e => /^FAIL-preflight b.json/.test(e)) && !m.locked()); }
  { const m = mkD([0, 0, 0]), seen: string[] = []; m.d.propagate = q => { seen.push(q.status); return q.queue === 'b.json' ? 'b: BLOCKED abc: conflict' : ''; }; const r = await runChain(mkS(false), m.d);
    assert.deepEqual(seen, ['wait', 'wait', 'wait'], 'propagate runs before the queue is marked run'); assert.equal(r.queues[1].propagate, 'b: BLOCKED abc: conflict');
    assert.equal(summary(r).at(-1), 'propagate: b: BLOCKED abc: conflict'); }
  { // STALE-PIN + attention: a failed propagation and a FAIL end are reported once each; a clean propagate and a PASS are not
    const m = mkD([0, 3, 0]), att: string[] = []; m.d.attend = (c, q, k, w) => { att.push(`${c}|${q}|${k}|${w}`); };
    m.d.propagate = q => q.queue === 'b.json' ? 'WARNING propagate.ts failed (exit 1): queue runs on its existing pin' : q.queue === 'c.json' ? 'c: merged abc' : '';
    const r = await runChain(mkS(false), m.d), n = r.queues.map(q => !!q.stale);
    assert.deepEqual(n, [false, true, false], 'only the failed propagation marks the queue stale');
    assert.deepEqual(att.map(x => x.split('|').slice(1, 3).join('|')), ['b.json|STALE-PIN', 'b.json|FAIL'], att.join(' ;; '));
    const old = process.env.TS3_PROPAGATE; process.env.TS3_PROPAGATE = '0';
    try { const m2 = mkD([0, 0, 0]), a2: string[] = []; m2.d.attend = (c, q, k) => { a2.push(`${q}|${k}`); }; await runChain(mkS(false), m2.d);
      assert.deepEqual(a2, ['*|STALE-PIN'], 'TS3_PROPAGATE=0 is loud at chain start'); assert.ok(m2.ev.some(e => /WARNING TS3_PROPAGATE=0/.test(e))); }
    finally { if (old === undefined) delete process.env.TS3_PROPAGATE; else process.env.TS3_PROPAGATE = old; } }
  { const q: Q = { spec: 's', cwd: join(ROOT, 'no-such-dir-chain-selftest'), queue: 'x.json', status: 'wait' }; // never ROOT: the failure path runs git merge --abort in cwd (aborted a live merge 12-12)
    // mutant: ["self-test cwd is ROOT", "cwd: join(ROOT, 'no-such-dir-chain-selftest')", "cwd: ROOT"]
    assert.notEqual(spawnSync('git', ['rev-parse', '--git-dir'], { cwd: q.cwd, windowsHide: true }).status, 0, 'propagate failure path self-test cwd is in no git checkout (its merge --abort must never hit ROOT)');
    assert.equal(propagateHook(q, () => ({ status: 0, stdout: 'log\nRESULT x: merged abc\n' }) as any), 'x: merged abc');
    assert.match(propagateHook(q, () => ({ status: null, stdout: '', error: new Error('spawnSync node ETIMEDOUT') }) as any), /^WARNING propagate\.ts failed \(spawnSync node ETIMEDOUT\): queue runs on its existing pin$/); }
  { // auto-repin: a queue that stopped at a job boundary hands its remaining jobs to the repinned copy, run right after it
    const m = mkD([0, 0, 0, 0]), ran: string[] = []; const run0 = m.d.runQueue; m.d.runQueue = (q, p) => { ran.push(`${q.queue}${q.flags ? ' ' + q.flags.join(' ') : ''}`); return run0(q, p); };
    m.d.repinNext = q => q.queue === 'a.json' ? { spec: '/r:a-rp-n.json?--only=x,y', cwd: '/r', queue: 'a-rp-n.json', status: 'wait', flags: ['--only', 'x,y'] } : undefined;
    const r = await runChain(mkS(false), m.d);
    assert.deepEqual(ran, ['a.json', 'a-rp-n.json --only x,y', 'b.json', 'c.json'], 'repinned remainder runs next, then the rest');
    assert.ok(r.queues.every(q => q.status === 'done')); assert.ok(m.ev.some(e => /^repin: x,y from a-rp-n\.json next$/.test(e))); }
  { const m = mkD([5, 0]), s = mkS(false); s.queues[0].status = 'done'; s.queues[0].exit = 0; const r = await runChain(s, m.d);
    assert.deepEqual(r.queues.map(q => q.exit), [0, 5, 0], 'resumed chain: done queues are not run again'); assert.equal(m.ev.filter(e => /^start /.test(e)).length, 2);
    r.resumes = ['2026-12-12 06:00:00']; assert.ok(summary(r).includes('resumed:  2026-12-12 06:00:00 (after an unexpected end; automatic at most once per day)')); }
  { pfBad = 'a.json'; const m = mkD([]), r = await runChain(mkS(true), m.d); pfBad = '';
    assert.deepEqual(r.queues.map(q => q.status), ['done', 'wait', 'wait'], 'preflight FAIL + --stop-on-fail stops'); }
  { const m = mkD([0, 0, 0]); let w = 2; m.d.afterBusy = n => (w-- > 0 ? n.join(' ') : ''); const s = mkS(false); s.after = ['p']; await runChain(s, m.d);
    assert.equal(m.ev.filter(e => e === 'sleep').length, 2, '--after waits until the named chain ends'); assert.match(m.ev[0], /waiting for chain\(s\) to end: p/); }
  { // state file + lock round trip in a temp queue dir
    const d = join(QUEUE_DIR, '..', `chain-selftest-${process.pid}`); mkdirSync(d, { recursive: true });
    try { const p = paths('t', d); writeState(p.state, mkS(false)); assert.equal(readState(p.state)!.queues.length, 3); assert.equal(readState(join(d, 'none.json')), null);
      mkdirSync(p.lock); writeFileSync(join(p.lock, 'pid'), String(process.pid)); assert.ok(existsSync(p.lock));
      releaseLock(p.lock, process.pid + 1); releaseLock(p.lock, 0); assert.ok(existsSync(p.lock), 'stop of a waiting chain keeps a foreign lock');
      releaseLock(p.lock, process.pid); assert.ok(!existsSync(p.lock), 'the owner releases its lock');
      const dead = spawnSync(process.execPath, ['-e', ''], { windowsHide: true }).pid!;
      mkdirSync(p.lock); writeFileSync(join(p.lock, 'pid'), String(dead));
      assert.ok(realDeps('t', d).lock(), 'a dead holder is taken over'); assert.equal(readFileSync(join(p.lock, 'pid'), 'utf8'), String(process.pid));
      releaseLock(p.lock, process.pid); mkdirSync(p.lock); writeFileSync(join(p.lock, 'pid'), String(dead));
      releaseLock(p.lock, dead); assert.ok(!existsSync(p.lock), 'stop of a dead chain releases its own lock'); } finally { rmSync(d, { recursive: true, force: true }); } }
  assert.equal(auditSpec({ cwd: '/r', queue: 'q.json', flags: ['--only', 'a,b', '--no-smoke', '--from', 'a'] }, '/r'), `${resolve('/r', 'q.json')}?--only=a,b&--from=a`);
  assert.equal(auditSpec({ cwd: '/r', queue: 'q.json' }, '/r'), resolve('/r', 'q.json'));
  assert.equal(auditSpec({ cwd: '/w', queue: 'q.json' }, '/r'), `${resolve('/w', 'q.json')}?--repo=${resolve('/w')}`, 'a lane queue names its worktree');
  { let argv: string[] = []; const fake = ((_: string, a: string[]) => { argv = a; return { status: 0 }; }) as any;
    assert.equal(auditChain([{ cwd: ROOT, queue: 'a.json' }, { cwd: '/w', queue: 'b.json' }], '07:00', fake), '');
    assert.deepEqual(argv.slice(1), ['--at', 'start', '--repo', ROOT, '--cutoff', '07:00', resolve(ROOT, 'a.json'), `${resolve('/w', 'b.json')}?--repo=${resolve('/w')}`], 'the argv start runs');
    assert.match(auditChain([{ cwd: ROOT, queue: 'a.json' }, { cwd: '/w', queue: 'a.json' }], undefined, fake), /named a\.json/);
    assert.equal(auditChain([{ cwd: ROOT, queue: 'a.json' }, { cwd: ROOT, queue: 'a.json', flags: ['--only', 'x'] }], undefined, fake), '', 'one file twice is fine'); }
  assert.equal(auditRefusal(0), ''); for (const s of [2, 1, null]) assert.ok(auditRefusal(s), `exit ${s} refuses to arm`);
  { const r = ['x', '--cutoff', '07:45', 'q.json']; assert.deepEqual(cutoffArg(r), { cutoff: '07:45' }); assert.deepEqual(r, ['x', 'q.json'], 'pair removed');
    assert.ok(cutoffArg(['x', '--cutoff', '7:45']).error, 'HH:MM only'); assert.ok(cutoffArg(['x', '--cutoff']).error, 'value missing'); assert.deepEqual(cutoffArg(['x']), {}); }
  console.log('chain self-test ok');
} else if (cmd === 'run') { // internal: the detached process
  const name = rest[0], p = paths(name), s = readState(p.state);
  if (!s) { console.error(`no state ${p.state}`); process.exit(2); }
  s.pid = process.pid; writeState(p.state, s);
  guardExit();   // the queue child (and its game helpers) die with the chain: exit, SIGINT/SIGTERM
  await runChain(s, realDeps(name));
} else if (cmd === 'start') {
  const ai = rest.indexOf('--after'), after = ai >= 0 ? rest.splice(ai, 2)[1]?.split(',').filter(Boolean) ?? [] : [];
  if (ai >= 0 && !after.length) { console.error('--after needs <chain>[,<chain>]'); process.exit(2); }
  for (const a of after) if (!readState(paths(a).state)) { console.error(`--after: no chain "${a}" (${paths(a).state})`); process.exit(2); }
  // --cutoff HH:MM: a night chain, the audit budget (rule 34) runs to the cutoff instead of the day budget
  const { cutoff, error: cutErr } = cutoffArg(rest);
  if (cutErr) { console.error(cutErr); process.exit(2); }
  const stopOnFail = rest.includes('--stop-on-fail'), noPreflight = rest.includes('--no-preflight'), [name, ...specs] = rest.filter(a => a !== '--stop-on-fail' && a !== '--no-preflight');
  if (!name || !/^[\w.-]+$/.test(name) || !specs.length) { console.error('usage: node tools/harness/chain.ts start <name> [--stop-on-fail] [--after <chain>[,<chain>]] [--cutoff HH:MM] <queue-spec>[?--only=a,b]...'); process.exit(2); }
  const p = paths(name), old = readState(p.state);
  if (old && !old.ended && !old.stopped && alive(old.pid)) { console.error(`chain ${name} already runs (pid ${old.pid})`); process.exit(2); }
  const queues: Q[] = specs.map(spec => { const { base, flags } = splitFlags(spec), { cwd, queue } = parseSpec(base); const f = resolve(cwd, queue); if (!existsSync(f)) { console.error(`queue not found: ${f}`); process.exit(2); } return { spec: base, cwd, queue, status: 'wait' as const, ...(flags.length ? { flags } : {}) }; });
  // preflight.ts at arm time: a FAIL refuses to arm the chain (--no-preflight skips; the run still checks each queue before it starts)
  if (!noPreflight) for (const q of queues) { const rows = preflight(resolve(q.cwd, q.queue), { cwd: q.cwd }); if (failed(rows)) { console.error(`refusing to arm ${name}: preflight FAIL in ${q.queue}`); for (const l of preflightReport(rows)) console.error(`  ${l}`); process.exit(2); } }
  // test-audit.ts at arm time (docs/1011 §3.2, chain-start rules over all queues in order): a V line refuses to arm; no flag skips it
  { const why = auditChain(queues, cutoff); if (why) { console.error(`refusing to arm ${name}: ${why}`); process.exit(2); } }
  mkdirSync(QUEUE_DIR, { recursive: true });
  { const l = reapLine(); if (l) console.log(l); }
  writeState(p.state, { name, pid: 0, stopOnFail, ...(after.length ? { after } : {}), started: stamp(), queues });
  restartGuard(p.log);
  console.log(`chain ${name}: pid ${launch(name)}, ${queues.length} queue(s), log ${p.log}`);
} else if (cmd === 'resume') {
  const name = rest[0] ?? '', p = paths(name), s = readState(p.state);
  if (!s) { console.error(`no chain "${name}" (${p.state})`); process.exit(2); }
  const go = () => {
    let jr: string | null = null; try { jr = readFileSync(join(QUEUE_DIR, 'job-running'), 'utf8'); } catch { /* none */ }
    const line = prepare(s, jr, q => jobIdsOf(resolve(q.cwd, q.queue)), stamp());
    if (!rest.includes('--queued')) s.resumes = [...(s.resumes ?? []), stamp()]; // --queued: the idle-watchdog tick already recorded it
    writeState(p.state, s);
    writeFileSync(p.log, `${stamp()} chain ${name}: ${line}\n`, { flag: 'a' }); console.log(line);
    restartGuard(p.log);
    console.log(`chain ${name}: pid ${launch(name)}, log ${p.log}`);
  };
  if (rest.includes('--queued')) { // the item sat in the backlog (now in backlog/started/): drop it if the chain may no longer resume
    const why = resumeQueued(QUEUE_DIR, name, { now: Date.now(), alive }, go);
    if (why) { const line = `queued resume dropped, nothing started: ${why}`; writeFileSync(p.log, `${stamp()} chain ${name}: ${line}\n`, { flag: 'a' }); console.log(`chain ${name}: ${line}`); }
  } else {
    if (s.ended || s.stopped || (s.pid && alive(s.pid)) || (s.child && alive(s.child))) { console.error(`chain ${name} is not dead (${summary(s)[0]}): start it again instead`); process.exit(2); }
    go();
  }
} else if (cmd === 'status') {
  const s = readState(paths(rest[0] ?? '').state); if (!s) { console.error(`no chain "${rest[0]}" (${paths(rest[0] ?? '').state})`); process.exit(2); }
  for (const l of summary(s)) console.log(l);
} else if (cmd === 'stop') {
  const p = paths(rest[0] ?? ''), s = readState(p.state); if (!s) { console.error(`no chain "${rest[0]}"`); process.exit(2); }
  const did = [s.child ? `queue ${s.child}: ${killPid(s.child) ? 'killed' : 'not running'}` : '', s.pid ? `chain ${s.pid}: ${killPid(s.pid) ? 'killed' : 'not running'}` : ''].filter(Boolean);
  markStopped(s, stamp()); writeState(p.state, s); releaseLock(p.lock, s.pid);
  { const l = reapLine(); if (l) did.push(l); }
  console.log(did.join('; ') || 'nothing running'); console.log('a running game is not closed here: node tools/harness/track.ts stop --after-job is the clean stop');
} else { console.error('usage: node tools/harness/chain.ts start <name> [--stop-on-fail] [--after <chain>[,<chain>]] [--cutoff HH:MM] <queue-spec>[?--only=a,b]... | status <name> | stop <name> | resume <name> | --self-test'); process.exit(2); }
