// A chain of game test queues run one at a time, outside any AI session (replaces the hand-written probe-out/queue/chain-*.sh).
//   node tools/harness/chain.ts start <name> [--stop-on-fail] [--after <chain>[,<chain>]] <queue-spec>...   detach, print PID and log path
//     --after: wait until each named chain has ended, stopped or died before the first queue (Phase B after Phase A lanes)
//   node tools/harness/chain.ts status <name>                                   current queue, done / left, exit codes
//   node tools/harness/chain.ts stop <name>                                     kill the chain and its queue child, by PID only
//   node tools/harness/chain.ts --self-test
// queue-spec: `path/to/queue.json` (relative to this checkout's repo root) or `<worktree-dir>:<queue.json path>` (the queue lives in
// that worktree; it runs with cwd = the worktree, so its own queue.ts, game-copy junction and pinned builds are used). A relative
// worktree-dir is resolved from the repo root.
// Before each queue the chain waits (poll 30 s) until `track.ts status` shows no job, no game and no queue, then runs
// `node tools/harness/queue.ts <q> < /dev/null`. A FAIL (non-zero exit) goes on to the next queue unless --stop-on-fail.
// State probe-out/queue/chain-<name>.json, log chain-<name>.log (hold.ts QUEUE_DIR: shared by all worktrees). track.ts lists the
// running chain in "chains:" as chain-<name>.ts and `track.ts stop|switch` kills it like a chain script. Two chains never start
// a queue at the same moment: chain-run.lock (mkdir, holder pid) is held while a queue runs.
import { execFileSync, spawn, spawnSync } from 'node:child_process';
import { reapLine } from './reap-watchers.ts';
import { closeSync, existsSync, mkdirSync, openSync, readdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { isAbsolute, join, resolve } from 'node:path';
import { QUEUE_DIR } from './hold.ts';
import { failed, preflight, PREFLIGHT_EXIT, report as preflightReport } from './preflight.ts';
import { GAME_EXE, gameRunning } from './game-exe.ts';
import { checkLine, guardStart, restore as playerRestore } from './player-baseline.ts';

const HERE = import.meta.dirname, ROOT = resolve(HERE, '..', '..');
const stamp = () => new Date().toISOString().replace('T', ' ').slice(0, 19);
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));

export type Q = { spec: string; cwd: string; queue: string; status: 'wait' | 'run' | 'done'; preflight?: string; propagate?: string; start?: string; end?: string; exit?: number };
export type State = { name: string; pid: number; child?: number; stopOnFail: boolean; after?: string[]; started: string; ended?: string; stopped?: string; queues: Q[] };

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

export type Deps = { triage?: (q: Q) => string; afterBusy?: (names: string[]) => string; idle: () => string; runQueue: (q: Q, onPid: (pid: number) => void) => Promise<number>; sleep: (ms: number) => Promise<void>; log: (m: string) => void; save: (s: State) => void; lock: () => boolean; unlock: () => void; pollMs: number; preflight?: (q: Q) => string; propagate?: (q: Q) => string };
export async function runChain(s: State, d: Deps): Promise<State> {
  for (let n = 0; s.after?.length && d.afterBusy; n++) {
    const why = d.afterBusy(s.after); if (!why) break;
    if (n % 20 === 0) d.log(`waiting for chain(s) to end: ${why}`);
    await d.sleep(d.pollMs);
  }
  for (const q of s.queues) {
    for (let n = 0; ; n++) {
      const why = d.idle();
      if (!why && d.lock()) break;
      if (n % 20 === 0) d.log(`waiting before ${q.queue}: ${why || 'another chain starts a queue'}`);
      await d.sleep(d.pollMs);
    }
    // fix propagation (propagate.ts, docs/377) with the lock held, so no game runs while it merges and builds; a failure keeps the queue's pin
    const pr = d.propagate?.(q) ?? '';
    if (pr) { q.propagate = pr; d.log(`propagate ${q.queue}: ${pr}`); }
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
    // no-AI triage of the failed rows (triage-diff.ts, docs/378): the main session reads probe-out/queue/triage-<queue>.md, an agent only for UNKNOWN
    if (q.exit !== 0 && !q.preflight && d.triage) d.log(`triage ${q.queue}: ${d.triage(q)}`);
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
    ...s.queues.filter(q => q.propagate && /BLOCKED|WARNING|conflict/.test(q.propagate)).map(q => `propagate: ${q.propagate}`)];
};

// newest <queue>-<date>.jsonl in the queue's worktree, rows since the queue started; never throws (a triage error must not stop the chain)
export function triageHook(q: Q, run: typeof spawnSync = spawnSync): string {
  const name = q.queue.replace(/^.*[\\/]/, '').replace(/\.json$/, ''), dir = join(q.cwd, 'probe-out', 'queue');
  const re = new RegExp(`^${name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}-\\d{4}-\\d\\d-\\d\\d\\.jsonl$`);
  const f = existsSync(dir) ? readdirSync(dir).filter(x => re.test(x)).sort().at(-1) : undefined;
  if (!f) return `no ${name}-<date>.jsonl in ${dir}`;
  const r = run(process.execPath, [join(HERE, 'triage-diff.ts'), join(dir, f), '--append', ...(q.start ? ['--since', q.start] : [])], { windowsHide: true, encoding: 'utf8', timeout: 120000, stdio: ['ignore', 'pipe', 'pipe'] });
  return r.error ? `triage-diff failed: ${r.error.message}` : `${r.status === 0 ? 'all KNOWN/EXPECTED' : r.status === 2 ? 'UNKNOWN present (agent)' : `error exit ${r.status}`} -> ${join(dir, `triage-${name}.md`)}`;
}

function killPid(pid: number) { // by PID only, with its children
  try { if (process.platform === 'win32') execFileSync('taskkill', ['/T', '/F', '/PID', String(pid)], { windowsHide: true, stdio: 'ignore', timeout: 15000 }); else process.kill(pid, 'SIGTERM'); return true; } catch { return false; }
}

function realDeps(name: string): Deps {
  const p = paths(name);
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
    unlock: () => rmSync(p.lock, { recursive: true, force: true }),
    propagate: q => propagateHook(q),
    triage: q => triageHook(q),
    preflight: q => { try { const rows = preflight(resolve(q.cwd, q.queue), { cwd: q.cwd }); return failed(rows) ? preflightReport(rows).filter(l => /^s+FAIL/.test(l)).map(l => l.trim()).join(' | ') : ''; } catch (e) { return `preflight error: ${e}`; } },
    // player baseline (docs/handoff/player-baseline-1205.md): this checkout's guard around every queue, whatever the worktree's queue.ts;
    // the queue's own guard is off (TS3_PLAYER_GUARD=0). A refused start (a killed run's record not restorable) = exit 4, queue not run
    runQueue: (q, onPid) => new Promise(res => {
      const say = (m: string) => console.log(`${stamp()} chain ${name}: ${m}`);
      try { for (const l of guardStart(resolve(q.cwd, q.queue), q.cwd)) say(l); } catch (e) { say(`player baseline refused ${q.queue}: ${(e as Error).message}`); res(4); return; }
      const end = (code: number) => {
        if (gameRunning()) { say(`player record kept: ${GAME_EXE} still runs (the next queue start or node tools/harness/player-baseline.ts restore puts it back)`); res(code || 1); return; }
        try { const r = playerRestore(); say(r.line); say(checkLine()); res(r.problems.length || r.diffs.length ? code || 1 : code); } catch (e) { say(`PLAYER RESTORE FAILED: ${(e as Error).message} (node tools/harness/player-baseline.ts restore)`); res(code || 1); }
      };
      const c = spawn(process.execPath, ['tools/harness/queue.ts', q.queue], { windowsHide: true, cwd: q.cwd, stdio: ['ignore', 'inherit', 'inherit'], env: { ...process.env, TS3_PLAYER_GUARD: '0' } });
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

// A detached chain has no console, so every child_process call without windowsHide flashes a new console window on Windows.
// Returns "file:line" for each spawn/exec call in `src` that lacks windowsHide, unless a `// visible: <reason>` comment sits on its first or last line.
export function lintHide(src: string, file = ''): string[] {
  const bad: string[] = [], lines = src.split('\n'), re = /(?<![\w.])(?:(?:cp|child_process)\.)?\b(?:spawn|spawnSync|execFile|execFileSync|exec|execSync)\(/g;
  for (let m: RegExpExecArray | null; (m = re.exec(src));) {
    let i = re.lastIndex, d = 1, q = '';
    for (; i < src.length && d > 0; i++) { const c = src[i]; // shortcut: quote-aware paren match, a regex literal with an unbalanced quote or paren would confuse it; the self-test scans the real files
      if (q) { if (c === '\\') i++; else if (c === q) q = ''; } else if (c === '\'' || c === '"' || c === '`') q = c; else if (c === '(') d++; else if (c === ')') d--; }
    if (/windowsHide/.test(src.slice(m.index, i))) continue;
    const a = src.slice(0, m.index).split('\n').length, b = a + src.slice(m.index, i).split('\n').length - 1;
    if (/\/\/ visible: \S/.test(lines[a - 1] + (lines[b - 1] ?? ''))) continue;
    bad.push(`${file}:${a}`);
  }
  return bad;
}

const [cmd, ...rest] = process.argv.slice(2);
if (cmd === '--self-test') {
  const assert = (await import('node:assert')).strict;
  const SP = 'spawn('; // built from parts so the lint does not flag its own test text
  assert.deepEqual(lintHide(`exec${'FileSync'}('a', [], { windowsHide: true });`), []);
  assert.deepEqual(lintHide(`x
${SP}'a', ['b'], {
  stdio: 'ignore' });`, 'f'), ['f:2']);
  assert.deepEqual(lintHide(`${SP}'a'); // visible: GUI app`), []); assert.deepEqual(lintHide(`${SP}'a'); // visible:`), [':1']);
  { const bad = readdirSync(HERE).filter(f => f.endsWith('.ts')).flatMap(f => lintHide(readFileSync(join(HERE, f), 'utf8'), `tools/harness/${f}`));
    assert.deepEqual(bad, [], `child_process calls without windowsHide (add it, or a "// visible: <reason>" comment for GUI launches): ${bad.join(' ')}`); }
  assert.deepEqual(parseSpec('tools/harness/queues/a.json', '/r'), { cwd: '/r', queue: 'tools/harness/queues/a.json' });
  assert.deepEqual(parseSpec('/x/wt:tools/harness/queues/a.json', '/r'), { cwd: resolve('/x/wt'), queue: 'tools/harness/queues/a.json' });
  if (process.platform === 'win32') assert.deepEqual(parseSpec('C:\\x\\wt:tools/q/a.json', 'C:\\r'), { cwd: resolve('C:\\x\\wt'), queue: 'tools/q/a.json' });
  assert.deepEqual(parseSpec('C:\\r\\q\\a.json', 'C:\\r'), { cwd: 'C:\\r', queue: 'C:\\r\\q\\a.json' });
  assert.deepEqual(parseSpec('.claude/worktrees/w:q/a.json', '/r'), { cwd: resolve('/r', '.claude/worktrees/w'), queue: 'q/a.json' });
  assert.throws(() => parseSpec('/x/wt:q/a.txt', '/r'), /\.json/); assert.throws(() => parseSpec('nope', '/r'), /expected/);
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
  { const m = mkD([0, 3, 0], 2), r = await runChain(mkS(false), m.d);
    assert.deepEqual(r.queues.map(q => q.exit), [0, 3, 0], 'FAIL does not stop the chain'); assert.ok(r.ended && !r.child && !m.locked());
    assert.equal(m.ev.filter(e => e === 'sleep').length, 2, 'waited 2 polls while busy'); assert.ok(m.saves() >= 7); assert.deepEqual(summary(r)[3], 'left:     0'); }
  { const m = mkD([0, 3, 0]), seen: string[] = []; m.d.triage = q => { seen.push(q.queue); return 'x'; }; await runChain(mkS(false), m.d);
    assert.deepEqual(seen, ['b.json'], 'triage runs only after a failed queue'); assert.ok(m.ev.includes('triage b.json: x'));
    assert.match(triageHook({ spec: 'z', cwd: '/no/such/dir', queue: 'q/z.json', status: 'done' }), /^no z-<date>\.jsonl in /, 'triage without results'); }
  { const m = mkD([0, 3, 0]), r = await runChain(mkS(true), m.d);
    assert.deepEqual(r.queues.map(q => q.status), ['done', 'done', 'wait'], '--stop-on-fail stops after the failure'); assert.match(summary(r)[3], /^left:     1 c$/); assert.match(summary(r)[2], /^done:     2 a=0 b=3$/); }
  { pfBad = 'b.json'; const m = mkD([0, 0]), r = await runChain(mkS(false), m.d); pfBad = '';
    assert.deepEqual(r.queues.map(q => q.exit), [0, PREFLIGHT_EXIT, 0], 'preflight FAIL: queue skipped, chain goes on'); assert.ok(m.ev.some(e => /^FAIL-preflight b.json/.test(e)) && !m.locked()); }
  { const m = mkD([0, 0, 0]), seen: string[] = []; m.d.propagate = q => { seen.push(q.status); return q.queue === 'b.json' ? 'b: BLOCKED abc: conflict' : ''; }; const r = await runChain(mkS(false), m.d);
    assert.deepEqual(seen, ['wait', 'wait', 'wait'], 'propagate runs before the queue is marked run'); assert.equal(r.queues[1].propagate, 'b: BLOCKED abc: conflict');
    assert.equal(summary(r).at(-1), 'propagate: b: BLOCKED abc: conflict'); }
  { const q: Q = { spec: 's', cwd: ROOT, queue: 'x.json', status: 'wait' };
    assert.equal(propagateHook(q, () => ({ status: 0, stdout: 'log\nRESULT x: merged abc\n' }) as any), 'x: merged abc');
    assert.match(propagateHook(q, () => ({ status: null, stdout: '', error: new Error('spawnSync node ETIMEDOUT') }) as any), /^WARNING propagate\.ts failed \(spawnSync node ETIMEDOUT\): queue runs on its existing pin$/); }
  { pfBad = 'a.json'; const m = mkD([]), r = await runChain(mkS(true), m.d); pfBad = '';
    assert.deepEqual(r.queues.map(q => q.status), ['done', 'wait', 'wait'], 'preflight FAIL + --stop-on-fail stops'); }
  { const m = mkD([0, 0, 0]); let w = 2; m.d.afterBusy = n => (w-- > 0 ? n.join(' ') : ''); const s = mkS(false); s.after = ['p']; await runChain(s, m.d);
    assert.equal(m.ev.filter(e => e === 'sleep').length, 2, '--after waits until the named chain ends'); assert.match(m.ev[0], /waiting for chain\(s\) to end: p/); }
  { // state file + lock round trip in a temp queue dir
    const d = join(QUEUE_DIR, '..', `chain-selftest-${process.pid}`); mkdirSync(d, { recursive: true });
    try { const p = paths('t', d); writeState(p.state, mkS(false)); assert.equal(readState(p.state)!.queues.length, 3); assert.equal(readState(join(d, 'none.json')), null);
      mkdirSync(p.lock); writeFileSync(join(p.lock, 'pid'), String(process.pid)); assert.ok(existsSync(p.lock)); } finally { rmSync(d, { recursive: true, force: true }); } }
  console.log('chain self-test ok');
} else if (cmd === 'run') { // internal: the detached process
  const name = rest[0], p = paths(name), s = readState(p.state);
  if (!s) { console.error(`no state ${p.state}`); process.exit(2); }
  s.pid = process.pid; writeState(p.state, s);
  await runChain(s, realDeps(name));
} else if (cmd === 'start') {
  const ai = rest.indexOf('--after'), after = ai >= 0 ? rest.splice(ai, 2)[1]?.split(',').filter(Boolean) ?? [] : [];
  if (ai >= 0 && !after.length) { console.error('--after needs <chain>[,<chain>]'); process.exit(2); }
  for (const a of after) if (!readState(paths(a).state)) { console.error(`--after: no chain "${a}" (${paths(a).state})`); process.exit(2); }
  const stopOnFail = rest.includes('--stop-on-fail'), noPreflight = rest.includes('--no-preflight'), [name, ...specs] = rest.filter(a => a !== '--stop-on-fail' && a !== '--no-preflight');
  if (!name || !/^[\w.-]+$/.test(name) || !specs.length) { console.error('usage: node tools/harness/chain.ts start <name> [--stop-on-fail] [--after <chain>[,<chain>]] <queue-spec>...'); process.exit(2); }
  const p = paths(name), old = readState(p.state);
  if (old && !old.ended && !old.stopped && alive(old.pid)) { console.error(`chain ${name} already runs (pid ${old.pid})`); process.exit(2); }
  const queues: Q[] = specs.map(spec => { const { cwd, queue } = parseSpec(spec); const f = resolve(cwd, queue); if (!existsSync(f)) { console.error(`queue not found: ${f}`); process.exit(2); } return { spec, cwd, queue, status: 'wait' as const }; });
  // preflight.ts at arm time: a FAIL refuses to arm the chain (--no-preflight skips; the run still checks each queue before it starts)
  if (!noPreflight) for (const q of queues) { const rows = preflight(resolve(q.cwd, q.queue), { cwd: q.cwd }); if (failed(rows)) { console.error(`refusing to arm ${name}: preflight FAIL in ${q.queue}`); for (const l of preflightReport(rows)) console.error(`  ${l}`); process.exit(2); } }
  mkdirSync(QUEUE_DIR, { recursive: true });
  { const l = reapLine(); if (l) console.log(l); }
  writeState(p.state, { name, pid: 0, stopOnFail, ...(after.length ? { after } : {}), started: stamp(), queues });
  const out = openSync(p.log, 'a');
  const c = spawn(process.execPath, [join(HERE, 'chain.ts'), 'run', name], { detached: true, stdio: ['ignore', out, out], cwd: ROOT, windowsHide: true });
  c.unref(); closeSync(out);
  const s = readState(p.state)!; s.pid = c.pid ?? 0; writeState(p.state, s);
  console.log(`chain ${name}: pid ${c.pid}, ${queues.length} queue(s), log ${p.log}`);
} else if (cmd === 'status') {
  const s = readState(paths(rest[0] ?? '').state); if (!s) { console.error(`no chain "${rest[0]}" (${paths(rest[0] ?? '').state})`); process.exit(2); }
  for (const l of summary(s)) console.log(l);
} else if (cmd === 'stop') {
  const p = paths(rest[0] ?? ''), s = readState(p.state); if (!s) { console.error(`no chain "${rest[0]}"`); process.exit(2); }
  const did = [s.child ? `queue ${s.child}: ${killPid(s.child) ? 'killed' : 'not running'}` : '', s.pid ? `chain ${s.pid}: ${killPid(s.pid) ? 'killed' : 'not running'}` : ''].filter(Boolean);
  s.stopped = stamp(); s.child = undefined; for (const q of s.queues) if (q.status === 'run') { q.status = 'done'; q.exit = 130; q.end = stamp(); }
  writeState(p.state, s); rmSync(p.lock, { recursive: true, force: true });
  { const l = reapLine(); if (l) did.push(l); }
  console.log(did.join('; ') || 'nothing running'); console.log('a running game is not closed here: node tools/harness/track.ts stop --after-job is the clean stop');
} else { console.error('usage: node tools/harness/chain.ts start <name> [--stop-on-fail] [--after <chain>[,<chain>]] <queue-spec>... | status <name> | stop <name> | --self-test'); process.exit(2); }
