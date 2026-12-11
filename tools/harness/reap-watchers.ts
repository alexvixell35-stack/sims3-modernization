// Reaps leaked log watchers: tail/grep/sleep processes left behind when a Monitor or an agent's `tail -f log | grep` wait ends
// (Git Bash does not kill the pipeline children; 7 pairs piled up in a few hours, 2026-12-06). Dry-run by default, prints counts only.
//   node tools/harness/reap-watchers.ts [--kill]     found/killed counts; --kill acts
//   node tools/harness/reap-watchers.ts --self-check
// Orphan = tail/grep/egrep/sleep whose parent process is gone (Windows: parent pid absent or started after the child = reused pid;
// Linux/macOS: parent absent or pid 1), or a tail on probe-out/queue/*.log or a Claude task-output file older than 35 min with no
// queue.ts/chain.ts node among its ancestors, plus the grep next to such a tail (same parent). Never other names, never our own ancestors.
// Used by queue.ts (start + each job), chain.ts (start/stop) and track.ts clean/stop. Linux/macOS: ps -eo ... lstart.
import { execFileSync, spawn } from 'node:child_process';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join } from 'node:path';

export type P = { pid: number; ppid: number; name: string; cmd: string; start?: string };
const WIN = process.platform === 'win32';
export const OLD_MIN = 35;
const WATCHER = /^(tail|grep|egrep|sleep)(\.exe)?$/i, TAIL = /^tail(\.exe)?$/i, GREP = /^e?grep(\.exe)?$/i;
const LOG = /probe-out[\\/]queue[\\/][^\s"']*\.log|[\\/]tasks[\\/][^\s"']+\.output/;
const LIVE_PARENT = /harness[\\/](queue|chain)\.ts/;

export function listProcs(): P[] {
  if (WIN) {
    const ps = `Get-CimInstance Win32_Process | Select-Object ProcessId,ParentProcessId,Name,CommandLine,@{n='S';e={$_.CreationDate.ToString('s')}} | ConvertTo-Json -Compress`;
    const out = execFileSync('powershell', ['-NoProfile', '-Command', ps], { windowsHide: true, timeout: 30000, maxBuffer: 64 << 20 }).toString();
    return (JSON.parse(out) as any[]).map(p => ({ pid: p.ProcessId, ppid: p.ParentProcessId, name: p.Name ?? '', cmd: p.CommandLine ?? '', start: p.S }));
  }
  const out = execFileSync('ps', ['-eo', 'pid=,ppid=,lstart=,args='], { windowsHide: true, timeout: 30000, maxBuffer: 64 << 20 }).toString();
  return out.split('\n').flatMap(l => {
    const m = /^\s*(\d+)\s+(\d+)\s+(\w{3} \w{3}\s+\d+ [\d:]{8} \d{4})\s+(.*)$/.exec(l);
    if (!m) return [];
    const cmd = m[4], name = (cmd.split(/\s+/)[0] ?? '').replace(/^.*\//, '');
    return [{ pid: +m[1], ppid: +m[2], name, cmd, start: new Date(m[3]).toISOString() }];
  });
}

// pids of orphaned watchers in `ps`; never `self` or its ancestors
export function findOrphans(ps: P[], now = Date.now(), self = process.pid): number[] {
  const by = new Map(ps.map(p => [p.pid, p]));
  const mine = new Set<number>();
  for (let q = by.get(self); q && !mine.has(q.pid); q = by.get(q.ppid)) mine.add(q.pid);
  const ms = (p: P) => (p.start ? Date.parse(p.start) : NaN);
  const parent = (p: P) => { const q = by.get(p.ppid); return q && !(ms(q) > ms(p)) ? q : undefined; };   // a parent younger than its child is a reused pid
  const liveQueue = (p: P) => { for (let q = parent(p), n = 0; q && n < 30; q = parent(q), n++) if (LIVE_PARENT.test(q.cmd)) return true; return false; };
  // a live Monitor's tail has a live bash parent: old age alone never kills it. Only a shell that holds nothing but this pipeline and whose own parent is gone
  const abandoned = (sh: P, all: P[]) => /^(bash|sh)(.exe)?$/i.test(sh.name) && !parent(sh) && all.filter(c => c.ppid === sh.pid).every(c => WATCHER.test(c.name));
  const hit = new Set<number>();
  const cand = ps.filter(p => WATCHER.test(p.name) && !mine.has(p.pid));
  for (const p of cand) {
    const par = parent(p);
    if (!par || (!WIN && p.ppid === 1)) hit.add(p.pid);
    else if (TAIL.test(p.name) && LOG.test(p.cmd) && now - ms(p) > OLD_MIN * 60000 && !liveQueue(p) && abandoned(par, ps)) hit.add(p.pid);
  }
  for (const p of cand) if (GREP.test(p.name) && ps.some(t => hit.has(t.pid) && TAIL.test(t.name) && t.ppid === p.ppid)) hit.add(p.pid);
  return [...hit];
}

const killPid = (pid: number) => {
  try { if (WIN) execFileSync('taskkill', ['/F', '/PID', String(pid)], { windowsHide: true, stdio: 'ignore', timeout: 15000 }); else process.kill(pid, 'SIGKILL'); return true; } catch { return false; }
};
// found/killed counts; never throws
export function reap(kill = false, ps?: P[], kf = killPid): { found: number; killed: number } {
  try {
    const f = findOrphans(ps ?? listProcs());
    return { found: f.length, killed: kill ? f.filter(p => kf(p)).length : 0 };
  } catch { return { found: 0, killed: 0 }; }
}
// one log line for callers: undefined when nothing was killed
export const reapLine = (): string | undefined => { const r = reap(true); return r.killed > 0 ? `reap: ${r.killed} watcher(s)` : undefined; };

async function selfCheck() {
  const assert = await import('node:assert/strict');
  const T = '2026-12-06T10:00:00', OLD = '2026-12-06T08:00:00', now = Date.parse('2026-12-06T10:10:00');
  const ps: P[] = [
    { pid: 1, ppid: 0, name: 'node.exe', cmd: 'node self-check' },
    { pid: 10, ppid: 1, name: 'node.exe', cmd: 'node tools/harness/queue.ts q.json', start: OLD },
    { pid: 11, ppid: 10, name: 'bash.exe', cmd: 'bash', start: OLD },
    { pid: 12, ppid: 11, name: 'tail.exe', cmd: 'tail -F probe-out/queue/a.log', start: OLD },      // under live queue: keep
    { pid: 20, ppid: 999, name: 'tail.exe', cmd: 'tail -n 0 -F x.log', start: T },                    // parent gone: orphan
    { pid: 21, ppid: 999, name: 'grep.exe', cmd: 'grep --line-buffered x', start: T },
    { pid: 22, ppid: 999, name: 'sleep.exe', cmd: 'sleep 5', start: T },
    { pid: 23, ppid: 999, name: 'node.exe', cmd: 'node watch.ts', start: T },                        // not a watcher name
    { pid: 30, ppid: 31, name: 'bash.exe', cmd: 'bash', start: OLD },                                  // Claude monitor shell, alive
    { pid: 31, ppid: 1, name: 'claude.exe', cmd: 'claude', start: OLD },
    { pid: 32, ppid: 50, name: 'tail.exe', cmd: 'tail -n 0 -F C:/x/probe-out/queue/b.log', start: OLD }, // old, shell alone, its parent gone
    { pid: 33, ppid: 50, name: 'grep.exe', cmd: 'grep --line-buffered y', start: OLD },              // its pipeline grep
    { pid: 50, ppid: 777, name: 'bash.exe', cmd: 'bash', start: OLD },
    { pid: 37, ppid: 30, name: 'tail.exe', cmd: 'tail -n 0 -F C:/x/probe-out/queue/m.log', start: OLD }, // live Monitor: bash alive, old: keep
    { pid: 34, ppid: 30, name: 'tail.exe', cmd: 'tail -F probe-out/queue/c.log', start: T },          // young: keep
    { pid: 35, ppid: 30, name: 'tail.exe', cmd: 'tail -F other.txt', start: OLD },                    // old but not a watched log: keep
    { pid: 36, ppid: 40, name: 'sleep.exe', cmd: 'sleep 9', start: T },                               // parent pid reused (younger): orphan
    { pid: 40, ppid: 1, name: 'bash.exe', cmd: 'bash', start: '2026-12-06T10:05:00' },
  ];
  const got = findOrphans(ps, now, 1).sort((a, b) => a - b);
  if (WIN) assert.deepEqual(got, [20, 21, 22, 32, 33, 36]);
  assert.deepEqual(reap(false, ps), { found: findOrphans(ps).length, killed: 0 });
  assert.equal(reap(true, [], () => true).killed, 0);
  // real orphan: a detached shell starts tail then dies; tail must be found and killed, a live child of this process must not
  const d = mkdtempSync(join(tmpdir(), 'reap-')), f = join(d, 'x.log'), mark = basename(d);   // mark: unique per run, so other self-checks and queue/monitor tails never match
  const d2 = mkdtempSync(join(tmpdir(), 'reap-foreign-')), f2 = join(d2, 'x.log');   // foreign orphan tail: a different file, must be ignored and survive
  writeFileSync(f2, 'x\n');
  writeFileSync(f, 'x\n');
  const live = spawn('tail', ['-f', f], { stdio: 'ignore', windowsHide: true });   // parent = this node: stays
  const sh = spawn('sh', ['-c', `tail -f "${f.replace(/\\/g, '/')}" & exec sleep 1`], { detached: true, stdio: 'ignore', windowsHide: true });
  const sh2 = spawn('sh', ['-c', `tail -f "${f2.replace(/\\/g, '/')}" & exec sleep 1`], { detached: true, stdio: 'ignore', windowsHide: true });
  await Promise.all([sh, sh2].map(s => new Promise(r => s.on('exit', r))));
  // poll: under load (selftest-all runs ~450 checks in parallel) the shell's process record outlives its exit event by seconds
  let all = listProcs(), mine: number[] = [], found: number[] = [], orphans: number[] = [];
  for (let i = 0; i < 20 && !orphans.length; i++) {
    await new Promise(r => setTimeout(r, 750));
    all = listProcs(); mine = all.filter(p => p.name.replace(/\.exe$/i, '') === 'tail' && p.cmd.includes(mark)).map(p => p.pid);
    found = findOrphans(all); orphans = mine.filter(p => found.includes(p));
  }
  assert.ok(orphans.length >= 1, `orphan tail found (tails on temp log ${mine.length}, orphans ${found.length})`);
  assert.ok(!found.includes(live.pid!), 'live child left alone');
  assert.ok(reap(true, all.filter(p => orphans.includes(p.pid))).killed >= 1);   // only the tails this check spawned, never a system-wide kill
  await new Promise(r => setTimeout(r, 500));
  const left = listProcs().filter(p => orphans.includes(p.pid));
  assert.equal(left.length, 0, 'orphan killed');
  assert.ok(listProcs().some(p => p.pid === live.pid), 'live tail survives the reap');
  // foreign tail (orphaned too, other file): never in our set, never reaped
  const foreign = listProcs().filter(p => TAIL.test(p.name) && p.cmd.includes(basename(d2)));
  assert.ok(foreign.length >= 1 && !foreign.some(p => mine.includes(p.pid)), 'foreign tail ignored');
  foreign.forEach(p => killPid(p.pid)); rmSync(d2, { recursive: true, force: true });
  live.kill(); rmSync(d, { recursive: true, force: true });
  console.log('self-check ok');
}

if (import.meta.main) {
  if (process.argv.includes('--self-check')) await selfCheck();
  else { const k = process.argv.includes('--kill'), r = reap(k); console.log(`reap-watchers: ${r.found} orphan watcher(s)${k ? `, ${r.killed} killed` : ' (dry-run; --kill acts)'}`); }
}
