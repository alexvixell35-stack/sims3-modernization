// Managed waits (Rodney 2026-12-12, docs/1009): one node process per wait instead of `until ...; do sleep N; done` shell loops,
// whose sleep.exe children ran on to full length when the wrapper died (26 orphans killed 12-12, ~45 live loops at once).
//   node tools/harness/waitfor.ts <kind> <args> [--timeout 3h] [--owner <pid>] [--label x] [--poll <s>]
//     log <file> <re> [--fail <re>]     a line matching <re> is in the file (whole file); --fail <re> matches first = exit 4
//     pid-exit <pid>                    that pid is gone
//     no-proc <substr> [--image]        no process whose command line contains <substr> (--image: whose image name equals it),
//                                       never counting this wait, its ancestors or other waitfor.ts processes
//     git-ancestor <rev> <branch> [--remote dev] [--no-fetch] [--repo <dir>]   <rev> is an ancestor of <remote>/<branch> after a
//                                       fetch (credential helper reads $PERSONAL_GITHUB_TOKEN from env; the token is never printed)
//     selftest-done <log>               selftest-all.ts printed its `total ... s` line (exit 4 when it printed `run stopped`)
//     chain-end <name>                  chain.ts state chain-<name>.json says ended/stopped (exit 4: its pid died without ending)
//     job-end                           no queue.ts job running (hold.ts job-running marker; a dead pid's marker is dropped)
//     file <path>                       the path exists
//     stamp <tree-sha>                  <main checkout>/probe-out/selftest/<tree-sha>.json exists (prefix allowed, >= 7 chars)
//   node tools/harness/waitfor.ts list           registry table: label, kind, age, time left, wait pid / owner alive
//   node tools/harness/waitfor.ts reap [--dry-run]   kills waits whose owner is dead or deadline passed (tree kill), drops dead
//                                       entries, then the legacy reaper (reap-watchers.ts: dead-parent sleep/tail/grep, leaked tools)
//                                       plus dead-parent bash/sh `until|while ... sleep` loops. Run by the idle-watchdog tick.
//   node tools/harness/waitfor.ts --self-check | --mutants
// Exit: 0 met, 1 timeout, 2 owner gone / cancelled (signal), 3 bad args, 4 condition failed (fail regex, stopped run, dead chain).
// Registry: <main checkout>/probe-out/waits/<id>.json (TS3_WAITS_DIR overrides), written atomically, removed on exit; owner default
// = parent pid. The wait checks owner and deadline every second, so a dead caller leaves no wait behind. Polls inside node, no sleeps.
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { killTree } from '../proctree.ts';
import { dropStaleJob, MAIN_ROOT, QUEUE_DIR, runningJob } from './hold.ts';
import { listProcs, reap as reapLegacy, type P } from './reap-watchers.ts';
import { runsQueue, runsScript } from './proc-role.ts';
import { cleanGitEnv } from '../git-env.ts';

const MUT = process.env.WAITFOR_MUTANT ?? '';   // self-check mutants only
// mutant: ["partial stamp counted", "n.endsWith('.json') && !n.endsWith('.partial.json') && n.startsWith(a[0])", "n.endsWith('.json') && n.startsWith(a[0])"]
export const MUTANTS = ['log', 'fail-re', 'pid-exit', 'no-proc', 'git-ancestor', 'selftest-done', 'chain-end', 'job-end', 'file', 'stamp', 'owner', 'deadline', 'cleanup', 'reap', 'legacy'];
export const WAITS_DIR = process.env.TS3_WAITS_DIR ? resolve(process.env.TS3_WAITS_DIR) : join(MAIN_ROOT, 'probe-out', 'waits');
const KINDS: Record<string, { n: number; poll: number }> = {
  log: { n: 2, poll: 5 }, 'pid-exit': { n: 1, poll: 2 }, 'no-proc': { n: 1, poll: 30 }, 'git-ancestor': { n: 2, poll: 60 },
  'selftest-done': { n: 1, poll: 10 }, 'chain-end': { n: 1, poll: 15 }, 'job-end': { n: 0, poll: 10 }, file: { n: 1, poll: 5 }, stamp: { n: 1, poll: 10 } };
export type Entry = { id: string; pid: number; owner: number; kind: string; args: string[]; label: string; started: string; deadline: string; cwd: string };
type R = { met: boolean; fail?: string; note?: string };

export const alive = (pid: number) => { if (!(pid > 0)) return false; try { process.kill(pid, 0); return true; } catch (e: any) { return e?.code === 'EPERM'; } };
// 3h / 90m / 45s / bare seconds; undefined when malformed
export function dur(s: string | undefined): number | undefined {
  const m = /^(\d+(?:\.\d+)?)(h|m|s)?$/.exec(s ?? '');
  return m ? Math.round(+m[1] * (m[2] === 'h' ? 3600 : m[2] === 'm' ? 60 : 1) * 1000) : undefined;
}

// ---- probes: one check each, no waiting
export const SELFTEST_DONE = /^total \d+(\.\d+)? s\b/m, SELFTEST_STOPPED = /\(run stopped, no stamp\)/;
export function logProbe(text: string, re: RegExp, fail?: RegExp): R {
  if (MUT === 'log') return { met: false };
  const lines = text.split(/\r?\n/);
  for (const l of lines) {
    if (fail && MUT !== 'fail-re' && fail.test(l)) return { met: false, fail: l.slice(0, 200) };
    if (re.test(l)) return { met: true, note: l.slice(0, 200) };
  }
  return { met: false };
}
export function selftestProbe(text: string): R {
  if (MUT === 'selftest-done') return { met: false };
  if (SELFTEST_STOPPED.test(text)) return { met: false, fail: 'selftest-all stopped before the end (no stamp)' };
  return SELFTEST_DONE.test(text) ? { met: true, note: /^self-checks: .*$/m.exec(text)?.[0] ?? 'done' } : { met: false };
}
export function chainProbe(state: { pid?: number; ended?: string; stopped?: string } | undefined, isAlive = alive): R {
  if (MUT === 'chain-end' || !state) return { met: false };
  if (state.ended) return { met: true, note: `ended ${state.ended}` };
  if (state.stopped) return { met: true, note: `stopped ${state.stopped}` };
  return state.pid && !isAlive(state.pid) ? { met: false, fail: `chain pid ${state.pid} gone without ending` } : { met: false };
}
// pids matching a no-proc pattern, never `self`, its ancestors or other waits. A pattern that is a script (harness/queue.ts) asks what a node process
// really runs: a mutant run that only names it is no hit (12-13: a chain waited 4 minutes on one), nor is queue.ts --self-check / --dry-run
// mutant: ["script named in another command line hits", "!script || !/^node(\\.exe)?$/i.test(p.name) || ", "true || "]
// mutant: ["backslash path missed", "replace(/\\\\/g, '/')", "trim()"]
export function procHits(ps: P[], pat: string, image: boolean, self = process.pid): number[] {
  const by = new Map(ps.map(p => [p.pid, p])), mine = new Set<number>();
  for (let q = by.get(self); q && !mine.has(q.pid); q = by.get(q.ppid)) mine.add(q.pid);
  const norm = (s: string) => s.toLowerCase().replace(/\\/g, '/'), lc = pat.toLowerCase(), script = /(?:^|[\\/])([\w-]+)\.ts$/.exec(pat)?.[1];
  const runs = (p: P) => !script || !/^node(\.exe)?$/i.test(p.name) || (script === 'queue' ? runsQueue(p.cmd) : runsScript(p.cmd, script));
  return ps.filter(p => !mine.has(p.pid) && !/waitfor\.ts/.test(p.cmd) && (image ? p.name.toLowerCase() === lc : norm(p.cmd).includes(norm(pat)) && runs(p))).map(p => p.pid);
}

const readText = (f: string) => { try { return readFileSync(f, 'utf8'); } catch { return undefined; } };
function git(repo: string, args: string[], ms: number) {
  return spawnSync('git', ['-C', repo, ...args], { windowsHide: true, timeout: ms, stdio: 'ignore' }).status;
}
type Opts = { fail?: RegExp; image: boolean; remote: string; fetch: boolean; repo: string };
export function probe(kind: string, a: string[], o: Opts): R {
  switch (kind) {
    case 'log': { const t = readText(a[0]); return t === undefined ? { met: false } : logProbe(t, new RegExp(a[1]), o.fail); }
    case 'pid-exit': return { met: MUT !== 'pid-exit' && !alive(Number(a[0])) };
    case 'no-proc': return { met: MUT !== 'no-proc' && procHits(listProcs(), a[0], o.image).length === 0 };
    case 'git-ancestor': {
      if (MUT === 'git-ancestor') return { met: false };
      let ref = a[1];
      if (o.fetch) {
        // the helper reads the token from env inside git: never on a command line, never printed
        const cred = process.env.PERSONAL_GITHUB_TOKEN ? ['-c', 'credential.helper=', '-c', 'credential.helper=!f(){ echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f'] : [];
        const rc = git(o.repo, [...cred, 'fetch', '-q', o.remote, a[1]], 55_000);
        if (rc !== 0) return { met: false, note: `fetch ${o.remote} ${a[1]} failed (exit ${rc})` };
        ref = 'FETCH_HEAD';
      }
      return { met: git(o.repo, ['merge-base', '--is-ancestor', a[0], ref], 30_000) === 0 };
    }
    case 'selftest-done': { const t = readText(a[0]); return t === undefined ? { met: false } : selftestProbe(t); }
    case 'chain-end': { const t = readText(join(QUEUE_DIR, `chain-${a[0]}.json`)); return chainProbe(t ? JSON.parse(t) : undefined); }
    case 'job-end': { dropStaleJob(); return { met: MUT !== 'job-end' && !runningJob() }; }
    case 'file': return { met: MUT !== 'file' && existsSync(a[0]) };
    case 'stamp': {
      if (MUT === 'stamp') return { met: false };
      const dir = join(MAIN_ROOT, 'probe-out', 'selftest');
      const f = existsSync(dir) ? readdirSync(dir).find(n => n.endsWith('.json') && !n.endsWith('.partial.json') && n.startsWith(a[0])) : undefined;
      return f ? { met: true, note: (readText(join(dir, f)) ?? '').slice(0, 200) } : { met: false };
    }
  }
  return { met: false };
}

// ---- registry
export function writeEntry(e: Entry, dir = WAITS_DIR) {
  mkdirSync(dir, { recursive: true });
  const f = join(dir, `${e.id}.json`), tmp = `${f}.${process.pid}.tmp`;
  writeFileSync(tmp, JSON.stringify(e, null, 1)); renameSync(tmp, f);
}
export function readEntries(dir = WAITS_DIR): Entry[] {
  if (!existsSync(dir)) return [];
  return readdirSync(dir).filter(n => n.endsWith('.json')).flatMap(n => { try { return [JSON.parse(readFileSync(join(dir, n), 'utf8')) as Entry]; } catch { return []; } });
}
// what reap does with each entry: drop = wait pid gone (file only), kill = owner dead or deadline passed + 60 s grace
export function reapPlan(es: Entry[], isAlive = alive, now = Date.now()): { e: Entry; act: 'drop' | 'kill'; why: string }[] {
  return es.flatMap(e => {
    if (!isAlive(e.pid)) return [{ e, act: 'drop' as const, why: 'wait process gone' }];
    if (MUT === 'reap') return [];
    if (!isAlive(e.owner)) return [{ e, act: 'kill' as const, why: `owner ${e.owner} gone` }];
    if (now > Date.parse(e.deadline) + 60_000) return [{ e, act: 'kill' as const, why: 'deadline passed' }];
    return [];
  });
}
// legacy shell wait loops (bash/sh running `until|while ... sleep`, nothing after the final `done`) whose parent is gone (or a reused,
// younger pid). A loop with a follow-up command (a detached follower: `...; done; node tools/harness/chain.ts start x`) is never one.
export function legacyLoops(ps: P[], self = process.pid): number[] {
  if (MUT === 'legacy') return [];
  const by = new Map(ps.map(p => [p.pid, p])), mine = new Set<number>();
  for (let q = by.get(self); q && !mine.has(q.pid); q = by.get(q.ppid)) mine.add(q.pid);
  const ms = (p: P) => (p.start ? Date.parse(p.start) : NaN);
  const parent = (p: P) => { const q = by.get(p.ppid); return q && !(ms(q) > ms(p)) ? q : undefined; };
  return ps.filter(p => !mine.has(p.pid) && /^(bash|sh)(\.exe)?$/i.test(p.name) && /\b(until|while)\b[\s\S]*\bsleep\b/.test(p.cmd) && /\bdone\s*;?\s*["']?\s*$/.test(p.cmd)
    && (!parent(p) || (process.platform !== 'win32' && p.ppid === 1))).map(p => p.pid);
}

function reapCmd(dry: boolean) {
  const plan = reapPlan(readEntries());
  for (const { e, act, why } of plan) {
    console.log(`  ${act} ${e.label} (${e.kind}, pid ${e.pid}): ${why}`);
    if (dry) continue;
    if (act === 'kill') killTree(e.pid);
    rmSync(join(WAITS_DIR, `${e.id}.json`), { force: true });
  }
  let loops: number[] = [];
  try { loops = legacyLoops(listProcs()); } catch { /* no process list: registry only */ }
  if (!dry) loops.forEach(p => killTree(p));
  const leg = reapLegacy(!dry);
  console.log(`waitfor reap: ${plan.filter(p => p.act === 'kill').length} wait(s) ${dry ? 'to kill' : 'killed'}, ${plan.filter(p => p.act === 'drop').length} dead entr(ies) ${dry ? 'to drop' : 'dropped'}, ` +
    `${loops.length} orphan shell loop(s), ${dry ? leg.found : leg.killed} legacy watcher(s)${dry ? ' (dry-run)' : ''}`);
}

function listCmd() {
  const es = readEntries(), now = Date.now(), m = (ms: number) => `${Math.round(ms / 60000)}m`;
  if (!es.length) { console.log('waitfor: no waits'); return; }
  console.log('label                kind           age    left   pid alive  owner alive');
  for (const e of es) console.log(`${e.label.padEnd(20).slice(0, 20)} ${e.kind.padEnd(14)} ${m(now - Date.parse(e.started)).padStart(5)} ${m(Date.parse(e.deadline) - now).padStart(6)}   ${String(e.pid).padStart(6)} ${alive(e.pid) ? 'y' : 'N'}  ${String(e.owner).padStart(6)} ${alive(e.owner) ? 'y' : 'N'}`);
}

// ---- the wait
function usage(msg: string): never { console.error(`waitfor: ${msg}\nusage: node tools/harness/waitfor.ts <${Object.keys(KINDS).join('|')}> <args> [--timeout 3h] [--owner <pid>] [--label x] [--poll <s>] | list | reap [--dry-run] | --self-check`); process.exit(3); }
async function waitCmd(argv: string[]) {
  const kind = argv[0], spec = KINDS[kind];
  if (!spec) usage(`unknown kind ${kind ?? '(none)'}`);
  const pos: string[] = [], fl: Record<string, string> = {}, BOOL = new Set(['--image', '--no-fetch']);
  for (let i = 1; i < argv.length; i++) {
    if (!argv[i].startsWith('--')) pos.push(argv[i]);
    else if (BOOL.has(argv[i])) fl[argv[i]] = '1';
    else { if (argv[i + 1] === undefined) usage(`${argv[i]} needs a value`); fl[argv[i]] = argv[++i]; }
  }
  if (pos.length !== spec.n) usage(`${kind} takes ${spec.n} argument(s), got ${pos.length}`);
  const timeout = dur(fl['--timeout'] ?? '3h'), poll = fl['--poll'] ? dur(fl['--poll']) : spec.poll * 1000;
  if (!timeout || timeout > 24 * 3600_000) usage('--timeout must be like 3h / 90m / 45s, at most 24h');
  if (!poll || poll > 60_000) usage('--poll must be at most 60 s');
  const owner = fl['--owner'] ? Number(fl['--owner']) : process.ppid;
  if (!(owner > 0) || !alive(owner)) usage(`owner pid ${fl['--owner'] ?? owner} is not running`);
  if (kind === 'pid-exit' && !(Number(pos[0]) > 0)) usage('pid-exit needs a pid');
  if (kind === 'stamp' && !/^[0-9a-f]{7,40}$/i.test(pos[0])) usage('stamp needs a tree sha (7-40 hex)');
  let fail: RegExp | undefined;
  try { if (kind === 'log') new RegExp(pos[1]); fail = fl['--fail'] ? new RegExp(fl['--fail']) : undefined; } catch (e) { usage(`bad regex: ${(e as Error).message}`); }
  const o: Opts = { fail, image: !!fl['--image'], remote: fl['--remote'] ?? 'dev', fetch: !fl['--no-fetch'], repo: resolve(fl['--repo'] ?? process.cwd()) };
  const label = fl['--label'] ?? `${kind}-${process.pid}`, t0 = Date.now();
  const e: Entry = { id: `${label.replace(/[^\w.-]/g, '_')}-${process.pid}`, pid: process.pid, owner, kind, args: pos, label, started: new Date(t0).toISOString(), deadline: new Date(t0 + timeout).toISOString(), cwd: process.cwd() };
  writeEntry(e);
  const done = (code: number, why: string) => {
    if (MUT !== 'cleanup') rmSync(join(WAITS_DIR, `${e.id}.json`), { force: true });
    console.log(`waitfor ${label}: ${why} after ${Math.round((Date.now() - t0) / 1000)} s`);
    process.exit(code);
  };
  for (const s of ['SIGINT', 'SIGTERM', 'SIGHUP', 'SIGBREAK'] as const) process.on(s, () => done(2, `cancelled (${s})`));
  let next = 0, last = '';
  for (;;) {
    const now = Date.now();
    if (MUT !== 'owner' && !alive(owner)) done(2, `owner ${owner} gone`);
    if (MUT !== 'deadline' && now >= t0 + timeout) done(1, `timeout${last ? ` (${last})` : ''}`);
    if (now >= next) {
      next = now + poll;
      let r: R;
      try { r = probe(kind, pos, o); } catch (x) { r = { met: false, note: (x as Error).message.split('\n')[0] }; }
      if (r.fail) done(4, `failed: ${r.fail}`);
      if (r.met) done(0, `met${r.note ? `: ${r.note}` : ''}`);
      last = r.note ?? '';
    }
    await new Promise(res => setTimeout(res, 1000));
  }
}

// ---- self-check (temp dirs and own fixtures only)
async function selfCheck() {
  cleanGitEnv();
  const assert = (await import('node:assert/strict')).default;
  // pure parts
  assert.equal(dur('3h'), 10_800_000); assert.equal(dur('90m'), 5_400_000); assert.equal(dur('45'), 45_000); assert.equal(dur('3x'), undefined);
  // real lines: selftest-all.ts summary + the stopped line (format strings in tools/selftest-all.ts)
  assert.ok(selftestProbe('self-checks: 513 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP\ntotal 1021.3 s (own run 981.3 s)\n').met, 'selftest total line');
  assert.ok(!selftestProbe('self-checks: 513 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP\n  UNLISTED tools/x.ts\n').met, 'no total line yet');
  assert.ok(!selftestProbe('subtotal 3 s\n').met, 'total must start the line');
  assert.ok(selftestProbe('self-checks so far: 3 PASS, 0 FAIL, 0 TIMEOUT, 9 did not run (run stopped, no stamp)\n').fail, 'stopped run fails');
  assert.ok(logProbe('a\n12:01 queue: q1: PASS in 9 min\n', /queue: \S+: PASS in/).met, 'log match');
  assert.ok(logProbe('12:01 queue: q1: FAIL in 9 min\nlater PASS in\n', /PASS in/, /: FAIL in/).fail, 'fail regex first');
  assert.ok(!logProbe('nothing\n', /PASS in/).met, 'log no match');
  assert.ok(chainProbe({ ended: 'x' }).met && chainProbe({ stopped: 'y' }).met && !chainProbe({ pid: process.pid }).met, 'chain ended/stopped/running');
  assert.ok(chainProbe({ pid: 999999 }, () => false).fail, 'chain dead without end');
  const ps: P[] = [{ pid: 1, ppid: 0, name: 'node.exe', cmd: 'node x' }, { pid: 2, ppid: 1, name: 'TS3W.exe', cmd: '"C:/G/TS3W.exe" -w' },
    { pid: 3, ppid: 1, name: 'node.exe', cmd: 'node tools/harness/waitfor.ts no-proc TS3W.exe' }, { pid: 4, ppid: 9, name: 'bash.exe', cmd: 'bash -c "grep TS3W.exe"' }];
  assert.deepEqual(procHits(ps, 'TS3W.exe', true, 3), [2], 'image: exact name only');
  assert.deepEqual(procHits(ps, 'ts3w.exe', false, 4), [2], 'cmdline: not self, not other waits');
  const qs: P[] = ['tools/harness/queue.ts a.json', 'tools\\harness\\queue.ts b.json', 'tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts', 'tools/harness/queue.ts --self-check', 'tools/harness/queue.ts a.json --dry-run', 'tools/harness/chain.ts run n'].map((c, i) => ({ pid: 21 + i, ppid: 1, name: 'node.exe', cmd: `node ${c}` }));
  assert.deepEqual(procHits(qs, 'harness/queue.ts', false, 3), [21, 22], 'script pattern: the script that runs, not one that names it'); assert.deepEqual(procHits(qs, 'harness/chain.ts', false, 3), [26]); assert.deepEqual(procHits(qs, 'run-mutants', false, 3), [23], 'any other text as before');
  const T = '2026-12-12T00:00:00', loops: P[] = [{ pid: 10, ppid: 77, name: 'bash.exe', cmd: 'bash -c "until grep -q x l; do sleep 5; done"', start: T },
    { pid: 11, ppid: 12, name: 'bash.exe', cmd: 'bash -c "while true; do sleep 9; done"', start: T }, { pid: 12, ppid: 0, name: 'node.exe', cmd: 'claude', start: '2026-12-11T00:00:00' },
    { pid: 13, ppid: 77, name: 'bash.exe', cmd: 'bash x.sh', start: T }, { pid: 16, ppid: 77, name: 'bash.exe', cmd: 'bash -c "until node tools/harness/waitfor.ts x; do sleep 60; done; node tools/harness/chain.ts start c"', start: T }, { pid: 14, ppid: 15, name: 'sh', cmd: 'sh -c "while :; do sleep 1; done"', start: T },
    { pid: 15, ppid: 0, name: 'node', cmd: 'reused', start: '2026-12-13T00:00:00' }];
  assert.deepEqual(legacyLoops(loops, 999), [10, 14], 'dead-parent loops and a reused parent pid; live parent, non-loops and a follower with a command after done kept');
  const now = Date.parse('2026-12-12T10:00:00Z'), en = (pid: number, owner: number, dl: string): Entry => ({ id: `w${pid}`, pid, owner, kind: 'file', args: [], label: `w${pid}`, started: '', deadline: dl, cwd: '' });
  const live = new Set([1, 2, 3, 5]);
  const plan = reapPlan([en(1, 2, '2026-12-12T11:00:00Z'), en(3, 4, '2026-12-12T11:00:00Z'), en(5, 2, '2026-12-12T09:58:00Z'), en(6, 2, '2026-12-12T11:00:00Z'), en(2, 1, '2026-12-12T09:59:30Z')], p => live.has(p), now);
  assert.deepEqual(plan.map(p => `${p.e.pid}:${p.act}`), ['3:kill', '5:kill', '6:drop'], 'reap plan: dead owner, deadline + grace, dead wait; healthy and in-grace kept');

  // live: child waits in a temp registry / queue dir, own fixtures only
  const d = mkdtempSync(join(tmpdir(), 'waitfor-')), self = import.meta.filename;
  const env = { ...process.env, TS3_WAITS_DIR: join(d, 'waits'), TS3_QUEUE_DIR: join(d, 'q') };
  mkdirSync(join(d, 'q'), { recursive: true });
  const kids: number[] = [];
  const fixture = (tag: string) => { const c = spawn(process.execPath, ['-e', 'setInterval(()=>{},1000)', `waitfor-fixture-${tag}-${resolve(d)}`], { stdio: 'ignore', windowsHide: true }); kids.push(c.pid!); return c.pid!; };
  const run = (args: string[], act?: () => void, actAfterMs = 1500) => new Promise<{ code: number; out: string; regSeen: boolean }>(res => {
    const c = spawn(process.execPath, [self, ...args], { env, stdio: ['ignore', 'pipe', 'pipe'], windowsHide: true });
    let out = '', regSeen = false;
    c.stdout.on('data', b => out += b); c.stderr.on('data', b => out += b);
    // act once the child has registered (a slow node start took over the fixed 1.5 s on 12-12), at the earliest after actAfterMs, at the latest after 15 s more
    const t0 = Date.now(), step = () => {
      regSeen ||= readEntries(join(d, 'waits')).some(e => e.pid === c.pid);
      if (!regSeen && Date.now() - t0 < actAfterMs + 15_000) t = setTimeout(step, 100); else act?.();
    };
    let t = setTimeout(step, actAfterMs);
    c.on('close', code => { clearTimeout(t); res({ code: code ?? -1, out, regSeen }); });
  });
  try {
    const f = join(d, 'a.log'); writeFileSync(f, 'start\n');
    let r = await run(['log', f, 'queue: \\S+: PASS in', '--poll', '1', '--timeout', '20s', '--label', 'lg'], () => writeFileSync(f, 'start\n12:01 queue: q1: PASS in 9 min\n'));
    assert.equal(r.code, 0, `log met: ${r.out}`); assert.ok(r.regSeen, 'registry entry while waiting');
    assert.equal(readEntries(join(d, 'waits')).length, 0, 'registry entry removed on exit');
    r = await run(['log', f, 'never-here', '--fail', ': FAIL in', '--poll', '1', '--timeout', '20s'], () => writeFileSync(f, '12:02 queue: q2: FAIL in 3 min\n'));
    assert.equal(r.code, 4, `fail regex: ${r.out}`);
    r = await run(['file', join(d, 'nope'), '--timeout', '2s', '--poll', '1']);
    assert.equal(r.code, 1, `deadline exit: ${r.out}`); assert.equal(readEntries(join(d, 'waits')).length, 0, 'removed after timeout');
    r = await run(['file', join(d, 'made'), '--poll', '1', '--timeout', '20s'], () => writeFileSync(join(d, 'made'), ''));
    assert.equal(r.code, 0, `file: ${r.out}`);
    let p = fixture('pid');
    r = await run(['pid-exit', String(p), '--poll', '1', '--timeout', '20s'], () => killTree(p));
    assert.equal(r.code, 0, `pid-exit: ${r.out}`);
    p = fixture('noproc');
    r = await run(['no-proc', `waitfor-fixture-noproc-${resolve(d)}`, '--poll', '2', '--timeout', '60s'], () => killTree(p), 6000);
    assert.equal(r.code, 0, `no-proc: ${r.out}`);
    // owner death: owner = a fixture; killing it ends the wait with 2 and removes the entry
    p = fixture('owner');
    r = await run(['file', join(d, 'never'), '--owner', String(p), '--timeout', '30s'], () => killTree(p));
    assert.equal(r.code, 2, `owner gone: ${r.out}`); assert.equal(readEntries(join(d, 'waits')).length, 0, 'removed after owner death');
    // job-end / chain-end via the temp queue dir
    writeFileSync(join(d, 'q', 'job-running'), `j1 ${process.pid} owner=x`);
    r = await run(['job-end', '--poll', '1', '--timeout', '20s'], () => rmSync(join(d, 'q', 'job-running')));
    assert.equal(r.code, 0, `job-end: ${r.out}`);
    writeFileSync(join(d, 'q', 'chain-c1.json'), JSON.stringify({ name: 'c1', pid: process.pid }));
    r = await run(['chain-end', 'c1', '--poll', '1', '--timeout', '20s'], () => writeFileSync(join(d, 'q', 'chain-c1.json'), JSON.stringify({ name: 'c1', pid: process.pid, ended: 'now' })));
    assert.equal(r.code, 0, `chain-end: ${r.out}`);
    // selftest-done on a log that gains its summary
    const sl = join(d, 'st.log'); writeFileSync(sl, 'phases: 3 PURE\n');
    r = await run(['selftest-done', sl, '--poll', '1', '--timeout', '20s'], () => writeFileSync(sl, 'self-checks: 3 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP\ntotal 9.1 s (own run 9.0 s)\n'));
    assert.equal(r.code, 0, `selftest-done: ${r.out}`);
    // git-ancestor on a local temp repo, no fetch
    const g = join(d, 'g'), gi = (...a: string[]) => execFileSync('git', ['-C', g, '-c', 'user.name=t', '-c', 'user.email=t@t', ...a], { stdio: 'ignore', windowsHide: true });
    mkdirSync(g); gi('init', '-q', '-b', 'main'); gi('commit', '-q', '--allow-empty', '-m', 'a'); gi('branch', 'side'); gi('commit', '-q', '--allow-empty', '-m', 'b');
    r = await run(['git-ancestor', 'side', 'main', '--no-fetch', '--repo', g, '--poll', '1', '--timeout', '20s']);
    assert.equal(r.code, 0, `git-ancestor met: ${r.out}`);
    r = await run(['git-ancestor', 'main', 'side', '--no-fetch', '--repo', g, '--poll', '1', '--timeout', '3s']);
    assert.equal(r.code, 1, `git-ancestor not met: ${r.out}`);
    // stamp: probes the main checkout's selftest dir; a sha that cannot exist times out, a present one is met
    const sd = join(MAIN_ROOT, 'probe-out', 'selftest'), have = existsSync(sd) ? readdirSync(sd).find(n => /^[0-9a-f]{40}\.json$/.test(n)) : undefined;
    if (have) { r = await run(['stamp', have.slice(0, 12), '--poll', '1', '--timeout', '10s']); assert.equal(r.code, 0, `stamp met: ${r.out}`); }
    r = await run(['stamp', 'fffffff0000000', '--poll', '1', '--timeout', '2s']);
    assert.equal(r.code, 1, `stamp absent: ${r.out}`);
    // a partial stamp (<tree>.partial.json, --changed/--only runs) is not a stamp: the wait goes on
    const pre = `fffffff1${process.pid.toString(16).padStart(8, '0')}`, pf = join(sd, `${pre}.partial.json`);
    mkdirSync(sd, { recursive: true }); writeFileSync(pf, '{}');
    try { r = await run(['stamp', pre, '--poll', '1', '--timeout', '2s']); assert.equal(r.code, 1, `partial stamp not met: ${r.out}`); } finally { rmSync(pf, { force: true }); }
    r = await run(['log', f]); assert.equal(r.code, 3, 'bad args = 3');
    r = await run(['stamp', 'xyz']); assert.equal(r.code, 3, 'bad sha = 3');
    // reap (registry part): a hung "wait" (own fixture) whose owner is dead is killed and its entry dropped; a dead wait's entry dropped
    const hung = fixture('hung');
    writeEntry({ id: 'hung', pid: hung, owner: 999999, kind: 'file', args: [], label: 'hung', started: new Date().toISOString(), deadline: new Date(Date.now() + 3600_000).toISOString(), cwd: d }, join(d, 'waits'));
    writeEntry({ id: 'dead', pid: 999998, owner: process.pid, kind: 'file', args: [], label: 'dead', started: new Date().toISOString(), deadline: new Date(Date.now() + 3600_000).toISOString(), cwd: d }, join(d, 'waits'));
    const rp = spawnSync(process.execPath, [self, 'reap', '--registry-only'], { env, encoding: 'utf8', windowsHide: true, timeout: 60_000 });
    assert.equal(rp.status, 0, rp.stderr);
    for (let t = 0; t < 50 && alive(hung); t++) await new Promise(res => setTimeout(res, 100));
    assert.ok(!alive(hung), `reap killed the hung wait: ${rp.stdout}`);
    assert.equal(readEntries(join(d, 'waits')).length, 0, 'reap dropped both entries');
  } finally { kids.forEach(k => alive(k) && killTree(k)); rmSync(d, { recursive: true, force: true }); }
  console.log('self-check ok');
}

// runs --self-check once per mutant; every mutant must fail it
function mutants() {
  let killed = 0; const survived: string[] = [];
  for (const m of MUTANTS) {
    const r = spawnSync(process.execPath, [import.meta.filename, '--self-check'], { env: { ...process.env, WAITFOR_MUTANT: m }, encoding: 'utf8', windowsHide: true, timeout: 300_000 });
    if (r.status === 0) survived.push(m); else killed++;
    console.log(`mutant ${m}: ${r.status === 0 ? 'SURVIVED' : 'killed'}`);
  }
  console.log(`mutants: ${killed} killed, ${survived.length} survived${survived.length ? ` (${survived.join(', ')})` : ''}`);
  if (survived.length) process.exit(1);
}

if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a[0] === '--self-check') await selfCheck();
  else if (a[0] === '--mutants') mutants();
  else if (a[0] === 'list') listCmd();
  else if (a[0] === 'reap') {
    if (a.includes('--registry-only')) {   // self-check: registry part only, never the machine-wide legacy reaper
      for (const { e, act } of reapPlan(readEntries())) { if (act === 'kill') killTree(e.pid); rmSync(join(WAITS_DIR, `${e.id}.json`), { force: true }); }
    } else reapCmd(a.includes('--dry-run'));
  }
  else await waitCmd(a);
}
