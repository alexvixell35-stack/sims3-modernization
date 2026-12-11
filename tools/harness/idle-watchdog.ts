// Chain backlog + idle watchdog (docs/409; Rodney 2026-12-11): the game machine idled overnight twice (12-08, 12-10) because the
// next chain was written "don't start" or waited on a question. Fold/lane agents drop chain scripts into the backlog instead;
// a scheduled task ticks every 10 min and starts the head of the backlog when the machine is idle.
//   probe-out/queue/backlog/<NN>-<name>.sh   NN = priority (lowest first); optional sidecar <NN>-<name>.json:
//     { "after": "<END line>", "afterPid": <pid>, "needs": ["<path relative to the main checkout>", ...], "snap": {...} }
//     after: met only when the line shows up in probe-out/queue *.out/*.markers/*.log text written AFTER the item was queued
//       (snap = queue time + sizes of those files then; only bytes past the recorded size, or new files, count; an old .out never
//       matches). Use `queue` to drop with a snapshot; a hand drop gets one at its first tick (queued = script mtime).
//     afterPid: met when that process (and start time, afterPidStart, recorded by `queue`) is gone.
//     needs: every path exists (a build output, a save).
//   node tools/harness/idle-watchdog.ts queue <script.sh> --nn <NN> [--name <n>] [--after "<END line>"] [--after-pid <pid>] [--needs <path>]...
//   node tools/harness/idle-watchdog.ts tick        one pass (the scheduled task); never from inside a chain (TS3_CHAIN set: refused)
//   node tools/harness/idle-watchdog.ts status      backlog (ready / why not) and the last ticks
//   node tools/harness/idle-watchdog.ts install     Windows scheduled task "TS3 Idle Watchdog": tick every 10 min (schtasks, conhost --headless)
//   node tools/harness/idle-watchdog.ts uninstall   remove it
//   node tools/harness/idle-watchdog.ts --self-check
// tick: busy (chain, queue.ts, game, live job-running, live chain-run.lock, main.lock < 30 min, or a start < 3 min ago) -> nothing.
// Idle -> the first ready backlog item is moved to backlog/started/<UTC stamp>-<file> and started detached like `track.ts switch`
// (out: probe-out/queue/<name>.out, TS3_CHAIN=<name>). Windows: through Win32_Process.Create (WMI), so the chain is no child of
// the scheduled task's process tree or job and outlives it (self-check: parent tree killed, chain lives on); elsewhere spawn detached. A running build (cl, link, csc, msbuild, dotnet build) defers the start,
// at most 30 min, then it starts anyway (logged). Idle > 20 min with nothing started: probe-out/queue/IDLE-ALERT.md (main reads
// and deletes it at session start). A lock dir (watchdog.lock, stale after 10 min or a dead pid) keeps ticks from overlapping.
// Log: probe-out/watchdog/<date>.log; state: probe-out/watchdog/state.json.
import { strict as assert } from 'node:assert';
import { execFileSync, spawn } from 'node:child_process';
import { appendFileSync, copyFileSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, renameSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join } from 'node:path';
import { pathToFileURL } from 'node:url';
import { MAIN_ROOT, QUEUE_DIR } from './hold.ts';
import { classify, realProcs, startChain, type Proc } from './track.ts';

const MIN = 60000, BUILD_WAIT = 30 * MIN, IDLE_ALERT = 20 * MIN, JUST_STARTED = 3 * MIN, LOCK_STALE = 10 * MIN, MAIN_LOCK = 30 * MIN;
export const TASK = 'TS3 Idle Watchdog';
export type Env = { dir: string; logDir: string; root: string; procs: () => Proc[]; now: () => number; start: (script: string, out: string, name: string) => number | undefined; self?: number };
type State = { idleSince?: number; buildSince?: number; lastStart?: { at: number; script: string; pid?: number }; ticks?: string[] };
export type Snap = { queued: number; sizes: Record<string, number> };
export type Item = { file: string; nn: number; name: string; after?: string; afterPid?: number; afterPidStart?: string; needs?: string[]; snap?: Snap; bad?: string };
const LOGS = /\.(out|markers|log)$/;

// sizes of the queue logs changed in the last 7 days (an older log appended to later is ignored, see notReady)
export function snapshot(dir: string, queued = Date.now()): Snap {
  const sizes: Record<string, number> = {};
  for (const f of readdirSync(dir)) if (LOGS.test(f)) { try { const s = statSync(join(dir, f)); if (queued - s.mtimeMs < 7 * 24 * 60 * MIN) sizes[f] = s.size; } catch { /* gone */ } }
  return { queued, sizes };
}

// copy a chain script into the backlog with its sidecar (snapshot taken now)
export function enqueue(dir: string, script: string, o: { nn: number; name?: string; after?: string; afterPid?: number; afterPidStart?: string; needs?: string[] }) {
  const name = o.name ?? basename(script).replace(/\.sh$/, '').replace(/^\d+-/, ''), f = `${String(o.nn).padStart(2, '0')}-${name}.sh`, b = join(dir, 'backlog');
  if (!/^[\w.-]+$/.test(name)) throw new Error(`bad name ${name}`);
  mkdirSync(b, { recursive: true });
  const side = { after: o.after, afterPid: o.afterPid, afterPidStart: o.afterPidStart, needs: o.needs?.length ? o.needs : undefined, snap: o.after ? snapshot(dir) : undefined };
  writeFileSync(join(b, f.replace(/\.sh$/, '.json')), JSON.stringify(side));
  copyFileSync(script, join(b, f));   // script last: a tick never sees it without its sidecar
  return join(b, f);
}

const read = (f: string) => { try { return readFileSync(f, 'utf8').trim(); } catch { return null; } };
const iso = (t: number) => new Date(t).toISOString().slice(0, 19) + 'Z';

// what keeps the machine busy; empty = idle. Also used by .claude/hooks/night-ask-guard.ts.
export function busyReasons(dir: string, all: Proc[], now = Date.now(), self = process.pid): string[] {
  const c = classify(all, self), r: string[] = [];
  const job = read(join(dir, 'job-running'));
  if (job && c.alive(Number(job.split(' ')[1]))) r.push(`job ${job.split(' ')[0]}`);
  const crl = read(join(dir, 'chain-run.lock', 'pid'));
  if (crl && c.alive(Number(crl))) r.push(`chain-run.lock pid ${crl}`);
  try { if (now - statSync(join(dir, 'main.lock')).mtimeMs < MAIN_LOCK) r.push('main.lock'); } catch { /* none */ }
  for (const ch of c.chains) r.push(`chain ${ch.script}`);
  for (const q of c.queues) r.push(`queue.ts ${q.queue}`);
  for (const g of c.game) r.push(`game pid ${g.pid}`);
  return r;
}
export const buildsRunning = (all: Proc[]) => all.filter(p => /^(cl|link|csc|msbuild)\.exe$/i.test(p.name) || (/^dotnet(\.exe)?$/i.test(p.name) && /\s(build|msbuild|publish)\b/i.test(p.cmd)));

export function backlog(dir: string): Item[] {
  const b = join(dir, 'backlog');
  if (!existsSync(b)) return [];
  const items: Item[] = [];
  for (const f of readdirSync(b)) {
    const m = /^(\d+)-([\w.-]+)\.sh$/.exec(f);
    if (!m) continue;
    const it: Item = { file: f, nn: Number(m[1]), name: m[2] }, side = join(b, f.replace(/\.sh$/, '.json'));
    if (existsSync(side)) {
      try { const j = JSON.parse(readFileSync(side, 'utf8')); it.after = j.after || undefined; it.afterPid = Number(j.afterPid) || undefined; it.afterPidStart = j.afterPidStart || undefined; it.needs = Array.isArray(j.needs) ? j.needs : undefined; it.snap = j.snap; }
      catch (e) { it.bad = `bad sidecar: ${(e as Error).message}`; }
    }
    items.push(it);
  }
  return items.sort((a, b) => a.nn - b.nn || a.name.localeCompare(b.name));
}

// a hand-dropped item with `after` and no snapshot gets one now (queued = script mtime), written back to its sidecar
function ensureSnap(dir: string, it: Item) {
  if (!it.after || it.snap || it.bad) return;
  const b = join(dir, 'backlog'), side = join(b, it.file.replace(/\.sh$/, '.json'));
  it.snap = snapshot(dir, statSync(join(b, it.file)).mtimeMs);
  writeFileSync(side, JSON.stringify({ ...JSON.parse(readFileSync(side, 'utf8')), snap: it.snap }));
}

// null = ready, else why not
export function notReady(dir: string, root: string, it: Item, all: Proc[]): string | null {
  if (it.bad) return it.bad;
  // a live bash already runs/waits as this very script (a waiter started by hand from backlog/): never a second copy
  const live = all.find(p => /^(bash|sh)(\.exe)?$/i.test(p.name) && !/\bwait-chain\b/.test(p.cmd) && new RegExp(`backlog[\\\\/]${it.file.replace(/\./g, '\\.')}(?![\\w.-])`).test(p.cmd));
  if (live) return `already running as pid ${live.pid}`;
  const miss = (it.needs ?? []).filter(p => !existsSync(join(root, p)));
  if (miss.length) return `needs missing: ${miss.join(', ')}`;
  if (it.afterPid && all.some(p => p.pid === it.afterPid && (!it.afterPidStart || p.start === it.afterPidStart))) return `after pid ${it.afterPid} still running`;
  const a = it.after;
  if (!a) return null;
  if (!it.snap) return `after "${a}": no snapshot yet`;
  for (const f of readdirSync(dir)) {
    if (!LOGS.test(f)) continue;
    const p = join(dir, f);
    try {
      const st = statSync(p);
      if (st.mtimeMs < it.snap.queued - 2000) continue;   // unchanged since queued: nothing new in it (2 s: coarse file times)
      let off = it.snap.sizes[f];
      // shortcut: a log that existed at queue time but was older than 7 days is not in the snapshot; its new text is ignored (stale-safe), record all sizes if that ever matters
      if (off === undefined) { if (st.birthtimeMs < it.snap.queued - 2000) continue; off = 0; }
      const buf = readFileSync(p);
      if (buf.length < off) off = 0;   // truncated / rewritten since
      if (buf.subarray(off).toString('utf8').includes(a)) return null;
    } catch { /* gone */ }
  }
  return `after "${a}" not seen since queued`;
}

// Start a chain that outlives our process tree. Windows: Win32_Process.Create (WMI host is the parent, not us, and the process
// is outside the scheduled task's job); bash opens the .out itself (track.ts startChain note), TS3_CHAIN set in the command.
export function startDetached(script: string, outF: string, cwd: string, name: string): number | undefined {
  if (process.platform !== 'win32') { const c = startChain(script, outF, cwd, name); c.unref(); return c.pid; }
  const git = 'C:\\Program Files\\Git\\bin\\bash.exe', fwd = (p: string) => p.replace(/\\/g, '/'), q = (v: string) => `'${v.replace(/'/g, "''")}'`;
  if (!/^[\w.-]+$/.test(name)) throw new Error(`bad chain name ${name}`);
  const cmd = `"${existsSync(git) ? git : 'bash.exe'}" -c "export TS3_CHAIN=${name}; exec >>\\"$0\\" 2>&1 </dev/null; exec bash \\"$1\\"" "${fwd(outF)}" "${fwd(script)}"`;
  const ps = `$ProgressPreference = 'SilentlyContinue'; $si = New-CimInstance -ClassName Win32_ProcessStartup -ClientOnly -Property @{ShowWindow=[uint16]0}; ` +
    `$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{CommandLine=${q(cmd)}; CurrentDirectory=${q(cwd)}; ProcessStartupInformation=$si}; ` +
    `if ($r.ReturnValue -ne 0) { throw "Win32_Process.Create returned $($r.ReturnValue)" }; $r.ProcessId`;
  const out = execFileSync('powershell', ['-NoProfile', '-NonInteractive', '-EncodedCommand', Buffer.from(ps, 'utf16le').toString('base64')], { windowsHide: true, timeout: 60000, stdio: ['ignore', 'pipe', 'pipe'] }).toString().trim();
  return Number(out.split(/\s+/).pop()) || undefined;
}

function lock(e: Env): boolean {
  const l = join(e.dir, 'watchdog.lock');
  try { mkdirSync(l); } catch {
    const pid = Number(read(join(l, 'pid'))), age = (() => { try { return Date.now() - statSync(l).mtimeMs; } catch { return 0; } })();
    let alive = false; try { process.kill(pid, 0); alive = true; } catch { /* dead */ }
    if (alive && age < LOCK_STALE) return false;
    rmSync(l, { recursive: true, force: true });
    try { mkdirSync(l); } catch { return false; }
  }
  writeFileSync(join(l, 'pid'), String(process.pid));
  return true;
}

export function tick(e: Env): string {
  if (!lock(e)) return 'locked: another tick runs';
  try {
    mkdirSync(e.logDir, { recursive: true });
    const sf = join(e.logDir, 'state.json'), now = e.now();
    let st: State = {}; try { st = JSON.parse(readFileSync(sf, 'utf8')); } catch { /* fresh */ }
    const all = e.procs(), busy = busyReasons(e.dir, all, now, e.self);
    if (st.lastStart && now - st.lastStart.at < JUST_STARTED) busy.push(`just started ${st.lastStart.script}`);
    let res: string;
    if (busy.length) { st.idleSince = st.buildSince = undefined; res = `busy: ${busy.join(', ')}`; }
    else {
      const items = backlog(e.dir); for (const it of items) ensureSnap(e.dir, it);
      const why = items.map(it => ({ it, no: notReady(e.dir, e.root, it, all) })), ready = why.find(w => !w.no)?.it;
      if (!ready) {
        st.idleSince ??= now;
        res = items.length ? `idle, nothing ready: ${why.map(w => `${w.it.file} (${w.no})`).join('; ')}` : 'idle, backlog empty';
        if (now - st.idleSince >= IDLE_ALERT) {
          const min = Math.round((now - st.idleSince) / MIN);
          writeFileSync(join(e.dir, 'IDLE-ALERT.md'), `# IDLE ALERT\n\nGame machine idle ${min} min since ${iso(st.idleSince)} (last tick ${iso(now)}): ${res}.\n\nQueue the next chain into probe-out/queue/backlog/<NN>-<name>.sh (docs/409), then delete this file.\n`);
          res += `; IDLE-ALERT (${min} min idle)`;
        }
      } else {
        const builds = buildsRunning(all);
        if (builds.length) st.buildSince ??= now;
        if (builds.length && now - st.buildSince! < BUILD_WAIT) res = `deferred ${ready.file}: build running (${[...new Set(builds.map(b => b.name))].join(', ')}) since ${iso(st.buildSince!)}`;
        else {
          const sdir = join(e.dir, 'backlog', 'started'), stamp = iso(now).replace(/[-:]/g, ''), moved = join(sdir, `${stamp}-${ready.file}`);
          mkdirSync(sdir, { recursive: true });
          renameSync(join(e.dir, 'backlog', ready.file), moved);
          const side = join(e.dir, 'backlog', ready.file.replace(/\.sh$/, '.json'));
          if (existsSync(side)) renameSync(side, moved.replace(/\.sh$/, '.json'));
          const out = join(e.dir, `${ready.name}.out`), pid = e.start(moved, out, ready.name);
          st.lastStart = { at: now, script: ready.file, pid };
          st.idleSince = st.buildSince = undefined;
          res = `started ${ready.file} pid ${pid} out ${out}${builds.length ? ' (build still running after 30 min: started anyway)' : ''}`;
        }
      }
    }
    st.ticks = [...(st.ticks ?? []), `${iso(now)} ${res}`].slice(-20);
    writeFileSync(sf, JSON.stringify(st, null, 1));
    appendFileSync(join(e.logDir, `${iso(now).slice(0, 10)}.log`), `${iso(now)} ${res}\n`);
    return res;
  } finally { rmSync(join(e.dir, 'watchdog.lock'), { recursive: true, force: true }); }
}

function status(e: Env) {
  const items = backlog(e.dir);
  console.log(`backlog (${join(e.dir, 'backlog')}): ${items.length ? '' : 'empty'}`);
  const all = e.procs();
  for (const it of items) console.log(`  ${it.file}: ${notReady(e.dir, e.root, it, all) ?? 'ready'}`);
  let st: State = {}; try { st = JSON.parse(readFileSync(join(e.logDir, 'state.json'), 'utf8')); } catch { /* none */ }
  console.log(`last ticks:${st.ticks?.length ? '' : ' none'}`);
  for (const t of (st.ticks ?? []).slice(-5)) console.log(`  ${t}`);
  if (existsSync(join(e.dir, 'IDLE-ALERT.md'))) console.log(`IDLE-ALERT.md present: ${join(e.dir, 'IDLE-ALERT.md')}`);
}

// schtasks /TR: conhost --headless so no console window pops up every 10 min; always the MAIN checkout's script (a worktree is deletable)
export const taskArgs = (node: string, script: string, windir = 'C:\\Windows') =>
  ['/Create', '/TN', TASK, '/SC', 'MINUTE', '/MO', '10', '/F', '/TR', `"${windir}\\System32\\conhost.exe" --headless "${node}" --no-warnings "${script}" tick`];

async function selfCheck() {
  const d = mkdtempSync(join(tmpdir(), 'watchdog-')), q = join(d, 'queue'), root = join(d, 'root');
  try {
    mkdirSync(join(q, 'backlog'), { recursive: true }); mkdirSync(root);
    let now = Date.parse('2026-12-11T15:00:00Z'), ps: Proc[] = [];
    const started: string[] = [];
    const e: Env = { dir: q, logDir: join(d, 'wd'), root, procs: () => ps, now: () => now, self: 0, start: (s, _o, n) => { started.push(n); assert.ok(existsSync(s), 'starts the moved script'); return 4242; } };
    const drop = (f: string, side?: object) => { writeFileSync(join(q, 'backlog', f), 'echo hi\n'); if (side) writeFileSync(join(q, 'backlog', f.replace(/\.sh$/, '.json')), JSON.stringify(side)); };
    // empty backlog: no alert before 20 min, alert after
    assert.match(tick(e), /idle, backlog empty$/);
    now += 21 * MIN; assert.match(tick(e), /IDLE-ALERT \(21 min/); assert.ok(existsSync(join(q, 'IDLE-ALERT.md')));
    rmSync(join(q, 'IDLE-ALERT.md'));
    // busy: a chain runs -> nothing starts
    drop('20-b.sh'); drop('10-a.sh');
    ps = [{ pid: 10, ppid: 1, name: 'bash.exe', cmd: 'bash probe-out/queue/chain-x.sh' }];
    assert.match(tick(e), /^busy: chain chain-x\.sh/); assert.deepEqual(started, []);
    ps = [{ pid: 11, ppid: 1, name: 'TS3W.exe', cmd: 'TS3W.exe' }]; assert.match(tick(e), /^busy: game/);
    ps = [{ pid: 12, ppid: 1, name: 'node.exe', cmd: 'node tools/harness/queue.ts --queue q1.json' }]; assert.match(tick(e), /^busy: queue\.ts/);
    ps = [{ pid: 13, ppid: 1, name: 'node.exe', cmd: 'node x' }];
    writeFileSync(join(q, 'job-running'), 'job1 13'); assert.match(tick(e), /^busy: job job1/);
    writeFileSync(join(q, 'job-running'), 'job1 99'); // dead pid: stale marker is not busy
    // idle + build running: deferred until 30 min, then started anyway
    ps = [{ pid: 20, ppid: 1, name: 'cl.exe', cmd: 'cl /c x.cpp' }];
    assert.match(tick(e), /^deferred 10-a\.sh: build running \(cl\.exe\)/);
    now += 29 * MIN; assert.match(tick(e), /^deferred/);
    now += 2 * MIN; assert.match(tick(e), /^started 10-a\.sh pid 4242 .*started anyway/); assert.deepEqual(started, ['a']);
    assert.ok(!existsSync(join(q, 'backlog', '10-a.sh')) && readdirSync(join(q, 'backlog', 'started')).some(f => /^\d{8}T\d{6}Z-10-a\.sh$/.test(f)), 'moved to started/');
    // never two at once: right after a start the next tick is busy, even before the chain shows in the process list
    ps = []; now += MIN; assert.match(tick(e), /^busy: just started 10-a\.sh/); assert.deepEqual(started, ['a']);
    // lock held by a live process: the tick does nothing
    mkdirSync(join(q, 'watchdog.lock')); writeFileSync(join(q, 'watchdog.lock', 'pid'), String(process.pid));
    now += 5 * MIN; assert.equal(tick(e), 'locked: another tick runs'); assert.ok(existsSync(join(q, 'watchdog.lock')), 'a held lock stays');
    rmSync(join(q, 'watchdog.lock'), { recursive: true });
    // after: only an END line written after queueing counts; a stale .out of an older run with the same line never matches
    writeFileSync(join(q, 'chain-night1.out'), 'old run\n chain night1 END\n');
    rmSync(join(q, 'backlog', '20-b.sh')); writeFileSync(join(d, 'b.sh'), 'echo b\n');
    enqueue(q, join(d, 'b.sh'), { nn: 20, after: ' chain night1 END' });
    assert.match(tick(e), /^idle, nothing ready: 20-b\.sh \(after " chain night1 END" not seen since queued\)/); assert.deepEqual(started, ['a']);
    appendFileSync(join(q, 'chain-night1.out'), 'rerun start\n'); assert.match(tick(e), /not seen since queued/);   // a rerun appends to the same .out
    appendFileSync(join(q, 'chain-night1.out'), 'x\n chain night1 END\n'); assert.match(tick(e), /^started 20-b\.sh/);
    // hand drop: snapshot at its first tick (queued = script mtime), written back; a new .out with the line counts
    drop('30-c.sh', { after: 'END chain-zz done' }); now += 5 * MIN;
    assert.match(tick(e), /not seen since queued/); assert.ok(JSON.parse(readFileSync(join(q, 'backlog', '30-c.json'), 'utf8')).snap, 'snapshot written back');
    writeFileSync(join(q, 'chain-zz.out'), 'queue: a PASS\nEND chain-zz done 2026-12-11\n'); assert.match(tick(e), /^started 30-c\.sh/);
    // needs: a missing file blocks; NN order wins over name order
    drop('05-z.sh', { needs: ['build/x.dll'] }); drop('07-y.sh'); now += 5 * MIN;
    assert.match(tick(e), /^started 07-y\.sh/);
    now += 5 * MIN; assert.match(tick(e), /05-z\.sh \(needs missing: build\/x\.dll\)/);
    // bad sidecar is reported, not started
    drop('01-bad.sh'); writeFileSync(join(q, 'backlog', '01-bad.json'), '{oops'); assert.match(tick(e), /01-bad\.sh \(bad sidecar/);
    // afterPid: waits while that pid (same start time) runs; a reused pid (other start) is gone
    drop('40-p.sh', { afterPid: 77, afterPidStart: '2026-12-11T20:00:00' }); now += 5 * MIN;
    ps = [{ pid: 77, ppid: 1, name: 'node.exe', cmd: 'node x', start: '2026-12-11T20:00:00' }];
    assert.match(tick(e), /40-p\.sh \(after pid 77 still running\)/);
    ps = [{ pid: 77, ppid: 1, name: 'node.exe', cmd: 'node y', start: '2026-12-11T23:00:00' }]; assert.match(tick(e), /^started 40-p\.sh/); ps = [];
    // a hand-started waiter runs backlog/NN-x.sh in place: busy, and its item is never started a second time
    rmSync(join(q, 'job-running'), { force: true }); drop('50-w.sh'); now += 5 * MIN;
    const waiterPs: Proc[] = [{ pid: 55, ppid: 1, name: 'bash.exe', cmd: 'bash probe-out/queue/backlog/50-w.sh' }];
    ps = waiterPs; assert.match(tick(e), /^busy: chain 50-w\.sh/);
    assert.equal(notReady(q, root, { file: '50-w.sh', nn: 50, name: 'w' }, waiterPs), 'already running as pid 55');
    assert.equal(notReady(q, root, { file: '50-w.sh', nn: 50, name: 'w' }, [{ ...waiterPs[0], cmd: 'bash x.sh wait-chain backlog/50-w.sh' }]), null, 'a wait-chain shell is not the script');
    assert.equal(notReady(q, root, { file: '50-w.sh', nn: 50, name: 'w' }, [{ ...waiterPs[0], cmd: 'bash backlog/150-w.sh.txt' }]), null, 'other names do not match');
    ps = [];
    // chain-run.lock with a live pid and a fresh main.lock count as busy; dotnet build counts as a build
    mkdirSync(join(q, 'chain-run.lock')); writeFileSync(join(q, 'chain-run.lock', 'pid'), '13'); ps = [{ pid: 13, ppid: 1, name: 'node.exe', cmd: 'node chain.ts run n' }];
    assert.match(busyReasons(q, ps, now, 0).join(), /chain-run\.lock pid 13/);
    writeFileSync(join(q, 'main.lock'), ''); assert.ok(busyReasons(q, [], Date.now(), 0).includes('main.lock'));
    assert.equal(buildsRunning([{ pid: 1, ppid: 0, name: 'dotnet.exe', cmd: 'dotnet build x.csproj' }, { pid: 2, ppid: 0, name: 'dotnet.exe', cmd: 'dotnet x.dll' }]).length, 1);
    assert.ok(readFileSync(join(e.logDir, '2026-12-11.log'), 'utf8').includes('started 10-a.sh'), 'logged');
    const ta = taskArgs('C:\\node\\node.exe', 'C:\\r\\tools\\harness\\idle-watchdog.ts');
    assert.ok(ta.at(-1)!.length < 261 && /conhost\.exe" --headless "C:\\node\\node\.exe" --no-warnings ".*idle-watchdog\.ts" tick$/.test(ta.at(-1)!), 'schtasks /TR');
    if (process.platform === 'win32') await detachCheck(d); else console.log('detach check: Windows only, skipped');
    console.log('watchdog self-check ok');
  } finally { rmSync(d, { recursive: true, force: true, maxRetries: 10, retryDelay: 500 }); }
}

// a short-lived parent starts a dummy chain through startDetached; the parent's whole tree is killed (taskkill /T /F, as Task
// Scheduler ends a task); the chain must live on
async function detachCheck(d: string) {
  const sh = join(d, 'wdtest-dummy.sh'), out = join(d, 'wdtest.out'), tag = basename(d);
  writeFileSync(sh, 'echo "chain=$TS3_CHAIN"\nfor i in $(seq 60); do sleep 1; done\n');   // 1 s sleeps: a sleep.exe orphaned by the kill ends at once
  const code = `import { startDetached } from ${JSON.stringify(pathToFileURL(import.meta.filename).href)}; console.log('pid', startDetached(${JSON.stringify(sh)}, ${JSON.stringify(out)}, ${JSON.stringify(d)}, 'wdtest')); setInterval(() => {}, 1000);`;
  const parent = spawn(process.execPath, ['--no-warnings', '--input-type=module', '-e', code], { windowsHide: true, stdio: ['ignore', 'pipe', 'inherit'] });
  const line = await new Promise<string>((res, rej) => { let b = ''; parent.stdout!.on('data', c => { b += c; if (/pid \S+\n/.test(b)) res(b); }); parent.on('exit', c => rej(new Error(`parent exited ${c}: ${b}`))); setTimeout(() => rej(new Error('no pid in 45 s')), 45000).unref(); });
  assert.match(line, /pid \d+/, 'Win32_Process.Create gave a pid');
  execFileSync('taskkill', ['/T', '/F', '/PID', String(parent.pid)], { windowsHide: true, stdio: 'ignore' });
  await new Promise(r => setTimeout(r, 2000));
  const mine = realProcs().filter(p => p.cmd.includes(tag) && p.cmd.includes('wdtest-dummy.sh'));
  try {
    assert.ok(mine.length > 0, 'detached chain outlives its killed parent tree');
    assert.match(readFileSync(out, 'utf8'), /chain=wdtest/, 'chain writes its .out with TS3_CHAIN set');
  } finally { for (const p of mine) try { execFileSync('taskkill', ['/T', '/F', '/PID', String(p.pid)], { windowsHide: true, stdio: 'ignore' }); } catch { /* gone */ } }
}

if (import.meta.main) {
  const cmd = process.argv[2];
  const e: Env = { dir: QUEUE_DIR, logDir: join(MAIN_ROOT, 'probe-out', 'watchdog'), root: MAIN_ROOT, procs: realProcs, now: Date.now,
    start: (s, out, name) => startDetached(s, out, MAIN_ROOT, name) };
  if (cmd === '--self-check') await selfCheck();
  else if (cmd === 'tick') {
    // a tick inside a chain would not see that chain (classify skips ancestors) and could start a second one
    if (process.env.TS3_CHAIN) { console.log(`watchdog: refused inside chain ${process.env.TS3_CHAIN}`); process.exit(1); }
    console.log(`watchdog: ${tick(e)}`);
  } else if (cmd === 'status') status(e);
  else if (cmd === 'queue' && process.argv[3]) {
    const a = process.argv.slice(4), g = (f: string) => { const i = a.indexOf(f); return i >= 0 ? a[i + 1] : undefined; };
    const pid = Number(g('--after-pid')) || undefined, start = pid ? realProcs().find(p => p.pid === pid)?.start : undefined;
    if (!g('--nn')) { console.error('watchdog: queue needs --nn <NN>'); process.exit(2); }
    const f = enqueue(QUEUE_DIR, process.argv[3], { nn: Number(g('--nn')), name: g('--name'), after: g('--after'), afterPid: pid, afterPidStart: start,
      needs: a.flatMap((x, i) => x === '--needs' && a[i + 1] ? [a[i + 1]] : []) });
    console.log(`watchdog: queued ${f}${pid && !start ? ` (pid ${pid} not running: after-pid already met)` : ''}`);
  }
  else if (cmd === 'install' || cmd === 'uninstall') {
    if (process.platform !== 'win32') { console.log('watchdog: scheduled task is Windows-only; on Linux/macOS run `tick` from cron every 10 min'); process.exit(1); }
    const args = cmd === 'install' ? taskArgs(process.execPath, join(MAIN_ROOT, 'tools', 'harness', 'idle-watchdog.ts'), process.env.WINDIR) : ['/Delete', '/TN', TASK, '/F'];
    execFileSync('schtasks.exe', args, { windowsHide: true, stdio: 'inherit', timeout: 30000 });
    console.log(`watchdog: ${cmd === 'install' ? `"${TASK}" ticks every 10 min` : `"${TASK}" removed`}`);
  } else { console.error('usage: node tools/harness/idle-watchdog.ts queue <script.sh> --nn <NN> [--name n] [--after "<END line>"] [--after-pid N] [--needs p]... | tick | status | install | uninstall | --self-check'); process.exit(2); }
}
