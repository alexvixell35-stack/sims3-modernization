// Reaps leaked log watchers: tail/grep/sleep processes left behind when a Monitor or an agent's `tail -f log | grep` wait ends
// (Git Bash does not kill the pipeline children; 7 pairs piled up in a few hours, 2026-12-06). Dry-run by default, prints counts only.
//   node tools/harness/reap-watchers.ts [--kill]     found/killed counts; --kill acts
//   node tools/harness/reap-watchers.ts --self-check
// Orphan = tail/grep/egrep/sleep whose parent process is gone (Windows: parent pid absent or started after the child = reused pid;
// Linux/macOS: parent absent, pid 1 or a session's init, see parsePs), or a tail on probe-out/queue/*.log or a Claude task-output file older than 35 min with no
// queue.ts/chain.ts node among its ancestors, plus the grep next to such a tail (same parent). Never other names, never our own ancestors.
// Used by queue.ts (start + each job), chain.ts (start/stop) and track.ts clean/stop. Linux/macOS: ps -eo ... lstart.
import { execFileSync, spawn } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';
import { killTree as killWholeTree } from '../proctree.ts';
import { dropStaleJob, QUEUE_DIR } from './hold.ts';

export type P = { pid: number; ppid: number; name: string; cmd: string; start?: string; cpu?: number /* CPU seconds, Windows only */ };
const WIN = process.platform === 'win32';
export const OLD_MIN = 35;
const WATCHER = /^(tail|grep|egrep|sleep)(\.exe)?$/i, TAIL = /^tail(\.exe)?$/i, GREP = /^e?grep(\.exe)?$/i;
const LOG = /probe-out[\\/]queue[\\/][^\s"']*\.log|[\\/]tasks[\\/][^\s"']+\.output/;
const LIVE_PARENT = /harness[\\/](queue|chain)\.ts/;

export function listProcs(): P[] {
  if (WIN) {
    const ps = `Get-CimInstance Win32_Process | Select-Object ProcessId,ParentProcessId,Name,CommandLine,@{n='S';e={$_.CreationDate.ToString('s')}},@{n='C';e={($_.KernelModeTime+$_.UserModeTime)/1e7}} | ConvertTo-Json -Compress`;
    const out = execFileSync('powershell', ['-NoProfile', '-Command', ps], { windowsHide: true, timeout: 30000, maxBuffer: 64 << 20 }).toString();
    return (JSON.parse(out) as any[]).map(p => ({ pid: p.ProcessId, ppid: p.ParentProcessId, name: p.Name ?? '', cmd: p.CommandLine ?? '', start: p.S, cpu: p.C }));
  }
  return parsePs(execFileSync('ps', ['-eo', 'pid=,ppid=,lstart=,args='], { windowsHide: true, timeout: 30000, maxBuffer: 64 << 20, env: { ...process.env, LC_ALL: 'C' } }).toString());
}
// Linux/macOS rows. An orphan is not always adopted by pid 1: a desktop session's `systemd --user` and WSL's /init relay adopt too. Their
// children are reported with ppid 1, so they count as orphans exactly like children of pid 1.
// mutant: ["adopted orphan missed","adopter.has(p.ppid) ? 1 : p.ppid","p.ppid"]
export function parsePs(out: string): P[] {
  const rows = out.split('\n').flatMap(l => {
    const m = /^\s*(\d+)\s+(\d+)\s+(\w{3} \w{3}\s+\d+ [\d:]{8} \d{4})\s+(.*)$/.exec(l);
    if (!m) return [];
    const cmd = m[4], name = (cmd.split(/\s+/)[0] ?? '').replace(/^.*\//, '');
    return [{ pid: +m[1], ppid: +m[2], name, cmd, start: new Date(m[3]).toISOString() }];
  });
  const adopter = new Set(rows.filter(p => /^(systemd|init)$/.test(p.name)).map(p => p.pid));
  return rows.map(p => ({ ...p, ppid: adopter.has(p.ppid) ? 1 : p.ppid }));
}

// pids of orphaned watchers in `ps`; never `self` or its ancestors
// mutant: ["reap kills nothing","kill ? f.filter(p => kf(p)).length + l.length : 0","0"]
// mutant: ["reused pid parent trusted","q && !(ms(q) > ms(p)) ? q : undefined","q"]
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


// Leaked test workers (2026-12-12): a hard kill (taskkill /F, no /T) of gate-check / selftest-all / a queue dry-run skips every handler, and
// Windows kills no children. Roots of such trees: node running tools/**/*.ts with --dry-run or --self-check, or a rewind-spike/rewind-toy exe,
// whose parent is gone (or a reused pid) for longer than graceMs. Killed with their whole tree. Real chains/queues/game never match.
const LEAK_NODE = /^node(\.exe)?$/i, LEAK_CMD = /tools[\\/](?:[\w.-]+[\\/])*[\w.-]+\.ts"?(?:\s.*)?\s--(?:dry-run|self-check)\b/, LEAK_EXE = /^rewind-(spike|toy)(\.exe)?$/i;
export function leakedTools(ps: P[], now = Date.now(), graceMs = 120_000, self = process.pid): number[] {
  const by = new Map(ps.map(p => [p.pid, p])), mine = new Set<number>();
  for (let q = by.get(self); q && !mine.has(q.pid); q = by.get(q.ppid)) mine.add(q.pid);
  const ms = (p: P) => (p.start ? Date.parse(p.start) : NaN);
  const parent = (p: P) => { const q = by.get(p.ppid); return q && !(ms(q) > ms(p)) ? q : undefined; };   // younger parent = reused pid
  return ps.filter(p => !mine.has(p.pid) && ((LEAK_NODE.test(p.name) && LEAK_CMD.test(p.cmd)) || LEAK_EXE.test(p.name))
    && (!parent(p) || (!WIN && p.ppid === 1)) && now - ms(p) >= graceMs).map(p => p.pid);
}

const killPid = (pid: number) => {
  try { if (WIN) execFileSync('taskkill', ['/F', '/PID', String(pid)], { windowsHide: true, stdio: 'ignore', timeout: 15000 }); else process.kill(pid, 'SIGKILL'); return true; } catch { return false; }
};
// found/killed counts; never throws
export function reap(kill = false, ps?: P[], kf = killPid, kt: (pid: number) => void = killWholeTree, jobDir = QUEUE_DIR): { found: number; killed: number; stale?: string } {
  try {
    const all = ps ?? listProcs(), f = findOrphans(all), l = leakedTools(all);
    const stale = kill ? dropStaleJob(jobDir) : undefined;   // a job-running marker of a dead pid is not a job
    if (stale) console.log(`reap: removed stale job-running (${stale}: pid dead)`);
    if (kill) l.forEach(p => kt(p));
    return { found: f.length + l.length, killed: kill ? f.filter(p => kf(p)).length + l.length : 0, ...(stale ? { stale } : {}) };
  } catch { return { found: 0, killed: 0 }; }
}
// one log line for callers: undefined when nothing was killed
export const reapLine = (): string | undefined => { const r = reap(true); return r.killed > 0 ? `reap: ${r.killed} orphan(s)` : undefined; };

// ---- stale agent runs (--runs). Pure classifier over process rows + a context; the impure layer (runsContext) reads git, files and the lock.
// Flags the ROOT of a run tree (kill by pid tree). Never: chain/queue/track/night-run/apex-run, nohup chain scripts, the game, a tree holding a live
// selftest-lock pid, an ancestor of this process, anything in the main checkout except monitor loops. Unattributed (no worktree path) one-liners and
// hooks are flagged only by their own age/CPU rules (e, f); a one-liner with no repo path anywhere in its ancestry is listed as 'unattributed' (not killed).
export type RunKind = 'selftest-all' | 'gate-check' | 'build-fixes' | 'oneliner' | 'hook' | 'monitor';
export type Wt = { path: string; branch?: string; merged: boolean };   // merged: branch merged into master, or its dev upstream is gone
export type RunCtx = { now: number; main: string; wts: Wt[]; exists: (p: string) => boolean; mtime: (p: string) => number | undefined; lockPid?: number; self?: number };
export type Flag = { pid: number; kind: RunKind; rule: 'a' | 'b' | 'c' | 'd' | 'e' | 'f'; why: string; wt?: string };
const H = 3600e3, STALE_LOG_H = 2, ONELINER_CPU_S = 3600, ONELINER_MAX_H = 3, HOOK_MAX_H = 1;
const PROTECT = /harness[\\/](queue|chain|track|night-run|apex-run|cycle)\.ts|chain[-\w.]*\.sh|\bnohup\b|TS3W|Sims3Launcher|TS3Launcher/i;
const HOOK = /[\\/]hooks[\\/](pre-commit|commit-msg|prepare-commit-msg|pre-push|post-commit|post-merge|pre-rebase|pre-merge-commit)\b/;
const SHELLS = /^(bash|sh|cmd|powershell|pwsh)(\.exe)?$/i, NODE = /^node(\.exe)?$/i;
export const norm = (s: string) => s.replaceAll('\\', '/').replace(/(^|[\s"'=(;])\/([a-zA-Z])\//g, '$1$2:/').toLowerCase();
export function kindOf(p: P): RunKind | undefined {
  if (!SHELLS.test(p.name) && !NODE.test(p.name)) return undefined;
  if (HOOK.test(p.cmd)) return 'hook';
  if (/selftest-all\.ts/.test(p.cmd)) return 'selftest-all';
  if (/gate-check\.ts/.test(p.cmd)) return 'gate-check';
  if (/build-fixes/.test(p.cmd)) return 'build-fixes';
  if (NODE.test(p.name) && /\s(-e|--eval|-p|--print)\s/.test(p.cmd)) return 'oneliner';
  if (/^(bash|sh)(\.exe)?$/i.test(p.name) && /\b(until|while)\b/.test(p.cmd) && /\bsleep\b/.test(p.cmd)) return 'monitor';
  return undefined;
}
// log files a run writes: redirect targets and *.log/*.output/*.out tokens; absolute (drive or /) only unless a worktree path resolves a relative one
export function logsOf(cmd: string, wt?: string): string[] {
  const out = new Set<string>();
  for (const m of cmd.matchAll(/(?:>>?|\btee(?:\s+-a)?)\s*("[^"]+"|'[^']+'|[^\s;|&)<>]+)/g)) out.add(m[1].replace(/^["']|["']$/g, ''));
  for (const m of cmd.matchAll(/["'\s=]([^\s"';|&<>]+\.(?:log|output|out))\b/g)) out.add(m[1]);
  return [...out].filter(f => !/^(&|\/dev\/|nul$)/i.test(f)).map(f => /^([a-zA-Z]:)?[\\/]/.test(f) ? f : wt ? wt + '/' + f : '').filter(Boolean);
}
export function classifyRuns(ps: P[], c: RunCtx): Flag[] {
  const by = new Map(ps.map(p => [p.pid, p]));
  const ms = (p: P) => (p.start ? Date.parse(p.start) : NaN);
  const parent = (p: P) => { const q = by.get(p.ppid); return q && !(ms(q) > ms(p)) ? q : undefined; };
  const kids = new Map<number, P[]>(); for (const p of ps) if (parent(p)) (kids.get(p.ppid) ?? kids.set(p.ppid, []).get(p.ppid)!).push(p);
  const tree = (p: P) => { const o: P[] = [], st = [p]; while (st.length) { const q = st.pop()!; o.push(q); st.push(...(kids.get(q.pid) ?? [])); } return o; };
  const anc = (p: P) => { const o: P[] = []; for (let q = parent(p), n = 0; q && n < 40; q = parent(q), n++) o.push(q); return o; };
  const selfAnc = new Set<number>(); if (c.self) { const s = by.get(c.self); if (s) for (const q of [s, ...anc(s)]) selfAnc.add(q.pid); }
  const main = norm(c.main), wts = c.wts.map(w => ({ ...w, n: norm(w.path) })).sort((a, b) => b.n.length - a.n.length);
  const wtOf = (cmd: string) => { const n = norm(cmd); const w = wts.find(x => n.includes(x.n)); return { n, w, inMain: !w && n.includes(main) }; };
  const goneOf = (n: string) => {
    const pre = main + '/.claude/worktrees/';
    for (let at = n.indexOf(pre); at >= 0; at = n.indexOf(pre, at + 1)) {
      const d = pre + /^[^/\s"']+/.exec(n.slice(at + pre.length))?.[0];
      const w = wts.find(x => x.n === d);
      if (d !== pre && (!w || !c.exists(w.path))) return d;
    }
    return undefined;
  };
  const age = (p: P) => (c.now - ms(p)) / H;
  const kind = new Map<number, RunKind>(); for (const p of ps) { const k = kindOf(p); if (k) kind.set(p.pid, k); }
  const isProt = (p: P) => PROTECT.test(p.cmd) || p.pid === c.lockPid;
  const roots = ps.filter(p => kind.has(p.pid) && !anc(p).some(q => kind.has(q.pid) && kind.get(q.pid) === kind.get(p.pid)));
  const ok = roots.filter(p => !selfAnc.has(p.pid) && !tree(p).some(isProt) && !anc(p).some(isProt));
  const flags: Flag[] = [], done = new Set<number>();
  const add = (p: P, rule: Flag['rule'], why: string, wt?: string) => { if (!done.has(p.pid)) { done.add(p.pid); flags.push({ pid: p.pid, kind: kind.get(p.pid)!, rule, why, wt }); } };
  // (b) duplicates: newest of the same kind in the same worktree stays
  const grp = new Map<string, P[]>();
  for (const p of ok) { const k = kind.get(p.pid)!, w = wtOf(p.cmd).w; if (w && /^(selftest-all|gate-check|build-fixes)$/.test(k)) (grp.get(k + '|' + w.n) ?? grp.set(k + '|' + w.n, []).get(k + '|' + w.n)!).push(p); }
  const dup = new Set<number>();
  for (const g of grp.values()) if (g.length > 1) { g.sort((a, b) => ms(b) - ms(a) || b.pid - a.pid); for (const p of g.slice(1)) dup.add(p.pid); }
  for (const p of ok) {
    const k = kind.get(p.pid)!, { n, w, inMain } = wtOf(p.cmd), a = age(p);
    const gone = goneOf(n);
    if (inMain && k !== 'monitor' && k !== 'hook' && !gone) continue;   // main checkout: monitor loops only (a path under a vanished worktree is not the main checkout)
    const logs = logsOf(p.cmd, w?.path).filter(f => c.mtime(f) !== undefined || c.exists(f.replace(/[\\/][^\\/]*$/, '')));
    const newest = Math.max(0, ...logs.map(f => c.mtime(f) ?? 0)), anyLog = logs.length > 0, missing = anyLog && newest === 0;
    if (gone && k !== 'hook') add(p, 'a', `worktree gone: ${gone}`);
    else if (dup.has(p.pid)) add(p, 'b', `newer duplicate ${k} in ${w!.path}`, w?.path);
    else if (w?.merged && k !== 'hook') add(p, 'c', `branch ${w.branch ?? '?'} is merged or gone on dev`, w.path);
    else if (anyLog && a > STALE_LOG_H && (newest > 0 ? (c.now - newest) / H > STALE_LOG_H : k === 'monitor')) add(p, 'd', missing ? 'log is gone' : `log silent ${((c.now - newest) / H).toFixed(1)} h`, w?.path);
    else if (k === 'oneliner' && ((p.cpu ?? 0) > ONELINER_CPU_S || a > ONELINER_MAX_H)) {
      if (w || anc(p).some(q => norm(q.cmd).includes(main))) add(p, 'e', `one-liner ${Math.round(p.cpu ?? 0)} s CPU, ${a.toFixed(1)} h old`, w?.path);
    } else if (k === 'hook' && a > HOOK_MAX_H) add(p, 'f', `git hook ${a.toFixed(1)} h old`, w?.path);
  }
  return flags;
}
export function runsContext(root = process.cwd()): RunCtx {
  const git = (...a: string[]) => { try { return execFileSync('git', ['-C', root, ...a], { encoding: 'utf8', windowsHide: true, timeout: 20000 }).trim(); } catch { return ''; } };
  const main = dirname(resolve(root, git('rev-parse', '--git-common-dir') || '.git'));
  const lst = git('worktree', 'list', '--porcelain').split(/\r?\n\r?\n/).map(b => ({ path: /^worktree (.*)$/m.exec(b)?.[1] ?? '', branch: /^branch refs\/heads\/(.*)$/m.exec(b)?.[1] })).filter(w => w.path);
  const seconds = new Set(git('rev-list', '--merges', '--parents', '-n', '3000', 'master').split(/\r?\n/).map(l => l.split(' ')[2]).filter(Boolean));
  const wts: Wt[] = lst.filter(w => resolve(w.path) !== resolve(main)).map(w => {
    let merged = false;
    if (w.branch && w.branch !== 'master') {
      const tip = git('rev-parse', w.branch);
      const anc = tip && git('merge-base', '--is-ancestor', tip, 'master') === '' && spawnOk(root, ['merge-base', '--is-ancestor', tip, 'master']);
      const gone = git('config', `branch.${w.branch}.remote`) === 'dev' && !git('for-each-ref', `refs/remotes/dev/${w.branch}`);   // pushed once, deleted on dev
      merged = !!(anc && seconds.has(tip)) || gone;
    }
    return { path: w.path, branch: w.branch, merged };
  });
  let lockPid: number | undefined;
  try { const l = JSON.parse(readFileSync(join(main, 'probe-out', 'selftest', 'lock'), 'utf8')); if (l.pid && pidAlive(l.pid)) lockPid = l.pid; } catch { /* no lock */ }
  return { now: Date.now(), main, wts, exists: existsSync, mtime: f => { try { return statSync(f).mtimeMs; } catch { return undefined; } }, lockPid, self: process.pid };
}
const spawnOk = (root: string, a: string[]) => { try { execFileSync('git', ['-C', root, ...a], { windowsHide: true, stdio: 'ignore', timeout: 20000 }); return true; } catch { return false; } };
const pidAlive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e: any) { return e.code === 'EPERM'; } };
// kill a run by pid tree: taskkill /T /F (Windows), else leaves-first SIGKILL over the snapshot
export function killTree(pid: number, ps: P[]): boolean {
  if (WIN) { try { execFileSync('taskkill', ['/T', '/F', '/PID', String(pid)], { windowsHide: true, stdio: 'ignore', timeout: 20000 }); return true; } catch { return false; } }
  const order: number[] = [], st = [pid]; while (st.length) { const q = st.pop()!; order.unshift(q); st.push(...ps.filter(p => p.ppid === q).map(p => p.pid)); }
  let ok = true; for (const q of order) { try { process.kill(q, 'SIGKILL'); } catch { ok = false; } } return ok;
}
export function reapRuns(kill = false, ps?: P[], ctx?: RunCtx, kf = killTree): { flags: Flag[]; killed: number } {
  try {
    const all = ps ?? listProcs(), flags = classifyRuns(all, ctx ?? runsContext());
    return { flags, killed: kill ? flags.filter(f => kf(f.pid, all)).length : 0 };
  } catch { return { flags: [], killed: 0 }; }
}
export const reapRunsLine = (): string | undefined => { const r = reapRuns(true); return r.killed > 0 ? `reap: ${r.killed} stale run(s): ${r.flags.map(f => `${f.pid} ${f.kind}/${f.rule}`).join(', ')}` : undefined; };

function runsSelfCheck() {
  const ok = (c: boolean, what: string) => { if (!c) { console.error(`runs self-check FAILED: ${what}`); process.exit(1); } };
  const M = 'C:/r', W1 = 'C:/r/.claude/worktrees/w1', W2 = 'C:/r/.claude/worktrees/w2', GONE = 'C:/r/.claude/worktrees/gone';
  const now = Date.parse('2026-12-11T20:00:00'), t = (h: number) => new Date(now - h * H).toISOString().slice(0, 19);   // local-time strings like CIM 's'
  const iso = (h: number) => new Date(now - h * H).toISOString();
  const mt: Record<string, number> = { 'C:/r/log/fresh.log': now - 0.1 * H, 'C:/r/log/old.log': now - 3 * H };
  const wts: Wt[] = [{ path: W1, branch: 'feature/a', merged: false }, { path: W2, branch: 'feature/m', merged: true }];
  const ctx: RunCtx = { now, main: M, wts, exists: p => [M, W1, W2, 'C:/r/log'].includes(p) || p in mt, mtime: f => mt[f], self: 1 };
  const row = (pid: number, ppid: number, name: string, cmd: string, h: number, cpu = 0): P => ({ pid, ppid, name, cmd, start: iso(h), cpu });
  const fl = (ps: P[], c = ctx) => classifyRuns([row(1, 0, 'node.exe', 'node reap-watchers.ts --runs', 0), ...ps], c).map(f => `${f.pid}${f.rule}`).sort().join(' ');
  void t;
  const st = (w: string) => `node ${w}/tools/selftest-all.ts --changed`;
  ok(fl([row(10, 0, 'node.exe', st(W1), 0.2)]) === '', 'healthy run kept');
  ok(fl([row(10, 0, 'node.exe', st(GONE), 0.2)]) === '10a', 'a: worktree gone (dir missing)');
  ok(fl([row(10, 0, 'node.exe', st('C:/r/.claude/worktrees/w1'.replace('w1', 'w9')), 0.2)]) === '10a', 'a: not in worktree list');
  ok(fl([row(10, 0, 'node.exe', st(W1), 2), row(11, 0, 'node.exe', st(W1), 1)]) === '10b', 'b: older duplicate flagged, newest kept');
  ok(fl([row(10, 0, 'node.exe', st(W1), 2), row(11, 0, 'node.exe', `node ${W1}/tools/harness/gate-check.ts`, 1)]) === '', 'b: different kinds are not duplicates');
  ok(fl([row(10, 0, 'node.exe', st(W1), 2), row(11, 0, 'node.exe', st(W2), 1)]) === '11c', 'b: other worktree not a duplicate; c: merged branch');
  ok(fl([row(10, 0, 'node.exe', st(W2), 1)]) === '10c', 'c: merged branch');
  ok(fl([row(10, 0, 'bash.exe', `bash -c "node ${W1}/tools/selftest-all.ts > C:/r/log/old.log 2>&1"`, 3)]) === '10d', 'd: log silent 3 h (redirect)');
  ok(fl([row(10, 0, 'bash.exe', `bash -c "node ${W1}/tools/selftest-all.ts > C:/r/log/fresh.log 2>&1"`, 3)]) === '', 'd: log growing: kept');
  ok(fl([row(10, 0, 'bash.exe', `bash -c "node ${W1}/tools/selftest-all.ts > C:/r/log/old.log 2>&1"`, 1)]) === '', 'd: young run on an old log: kept');
  ok(fl([row(10, 0, 'bash.exe', `bash -c "node ${W1}/tools/selftest-all.ts > C:/r/nolog/x.log"`, 3)]) === '', 'd: unresolvable log (dir missing): kept');
  ok(fl([row(10, 0, 'node.exe', `node -e "for(;;){}" ${W1}`, 0.5, 4000)]) === '10e', 'e: one-liner over 1 h CPU');
  ok(fl([row(10, 0, 'node.exe', `node -e "setTimeout(()=>{},9e9)" ${W1}`, 3.5, 1)]) === '10e', 'e: one-liner over 3 h');
  ok(fl([row(10, 0, 'node.exe', `node -e "x" ${W1}`, 2.5, 100)]) === '', 'e: young cheap one-liner kept');
  ok(fl([row(10, 0, 'node.exe', 'node -e "for(;;){}"', 0.5, 4000)]) === '', 'e: no repo path anywhere: not ours');
  ok(fl([row(9, 0, 'bash.exe', `bash ${W1}`, 5), row(10, 9, 'node.exe', 'node -e "for(;;){}"', 0.5, 4000)]) === '10e', 'e: attributed through the parent');
  ok(fl([row(10, 0, 'sh.exe', 'sh C:/r/.git/hooks/pre-commit', 1.5)]) === '10f', 'f: hook over 1 h');
  ok(fl([row(10, 0, 'sh.exe', 'sh C:/r/.git/hooks/pre-commit', 0.5)]) === '', 'f: young hook kept');
  ok(fl([row(10, 0, 'bash.exe', 'bash -c "until grep -q done C:/r/log/old.log; do sleep 5; done"', 3)]) === '10d', 'monitor loop on a silent log, main checkout');
  ok(fl([row(10, 0, 'bash.exe', 'bash -c "until grep -q done C:/r/log/gone.log; do sleep 5; done"', 3)]) === '10d', 'monitor loop on a missing log');
  ok(fl([row(10, 0, 'node.exe', st(M), 5)]) === '', 'main checkout: only monitors');
  ok(fl([row(10, 0, 'bash.exe', 'bash -c "node C:/r/tools/selftest-all.ts > C:/r/log/old.log"', 5)]) === '', 'main checkout: a silent-log selftest there is not touched');
  ok(fl([row(10, 0, 'node.exe', 'node C:/r/tools/harness/queue.ts q.json', 9), row(11, 10, 'node.exe', st(W2), 9)]) === '', 'never under queue.ts');
  ok(fl([row(10, 0, 'node.exe', st(W2), 9), row(11, 10, 'node.exe', 'node C:/r/tools/harness/chain.ts', 9)]) === '', 'never a tree holding chain.ts');
  ok(fl([row(10, 0, 'node.exe', st(W2), 9), row(11, 10, 'TS3W.exe', 'TS3W.exe', 9)]) === '', 'never a tree holding the game');
  ok(fl([row(10, 0, 'bash.exe', `nohup bash ${W2}/chain-x.sh`, 9)]) === '', 'never a nohup chain script');
  ok(fl([row(10, 0, 'node.exe', st(W2), 9)], { ...ctx, lockPid: 10 }) === '', 'lock holder kept');
  ok(fl([row(10, 0, 'node.exe', st(W2), 9), row(11, 10, 'node.exe', st(W2), 9)]) === '10c', 'child of the same kind is not a second root');
  ok(classifyRuns([row(1, 0, 'node.exe', st(W2) + ' reap', 9)], ctx).length === 0, 'own ancestors never flagged');
  ok(fl([row(10, 0, 'node.exe', st(GONE), 0.2)], { ...ctx, wts: [] }) === '10a', 'a without any worktree list');
  const r = reapRuns(true, [row(10, 0, 'node.exe', st(GONE), 1)], ctx, () => true);
  ok(r.killed === 1 && reapRuns(false, [row(10, 0, 'node.exe', st(GONE), 1)], ctx).killed === 0, 'dry-run kills nothing');
  ok(kindOf(row(1, 0, 'node.exe', 'node x.ts', 0)) === undefined && kindOf(row(1, 0, 'tail.exe', 'tail selftest-all.ts', 0)) === undefined, 'kinds');
  ok(logsOf('node a.ts > "C:/x/a b.log" 2>&1').includes('C:/x/a b.log') && !logsOf('x 2>&1 > /dev/null').length && logsOf('x | tee out.log', 'C:/w')[0] === 'C:/w/out.log', 'logsOf');
  ok(norm('/c/Users/Someone\\y') === 'c:/users/someone/y', 'norm msys');
  console.log('runs self-check ok');
}

async function selfCheck() {
  runsSelfCheck();
  const assert = await import('node:assert/strict');
  // ps rows: pid 1 and a user-session adopter's children read as ppid 1; a normal child keeps its parent
  {
    const D = 'Sat Dec 12 10:00:00 2026', T = '/home/someone/tools/x.ts --self-check';
    const r = parsePs([`    1     0 ${D} /sbin/init splash`, `  900     1 ${D} /lib/systemd/systemd --user`, `  901   900 ${D} node ${T}`,
      `  903   901 ${D} /usr/bin/node ${T}`, `  904     1 ${D} sleep 5`, 'garbage', ''].join('\n'));
    assert.deepEqual(r.map(p => [p.pid, p.ppid, p.name]), [[1, 0, 'init'], [900, 1, 'systemd'], [901, 1, 'node'], [903, 901, 'node'], [904, 1, 'sleep']], 'ps rows');
    assert.equal(r[2].cmd, `node ${T}`); assert.equal(r[2].start, new Date(D).toISOString());
  }
  // leaked test workers: orphan roots only, after the grace; never live trees, chains, real queues or ourselves
  {
    const b0 = Date.now() - 3600e3, t0 = new Date(b0).toISOString(), n0 = b0 + 600e3;
    const lp: P[] = [
      { pid: 10, ppid: 0, name: 'node.exe', cmd: 'node tools/harness/reap-watchers.ts --self-check', start: t0 },
      { pid: 20, ppid: 999, name: 'node.exe', cmd: 'node tools/harness/queue.ts tools/harness/queues/a.json --dry-run', start: t0 },   // orphan root
      { pid: 21, ppid: 20, name: 'node.exe', cmd: 'node tools/x.ts --self-check', start: t0 },   // child of the root: goes with the tree
      { pid: 22, ppid: 998, name: 'rewind-toy.exe', cmd: 'rewind-toy.exe', start: t0 },
      { pid: 23, ppid: 997, name: 'node.exe', cmd: 'node tools/harness/chain.ts run x', start: t0 },   // a chain: never
      { pid: 24, ppid: 996, name: 'node.exe', cmd: 'node tools/harness/queue.ts q.json', start: t0 },   // a real queue: never
      { pid: 25, ppid: 10, name: 'node.exe', cmd: 'node tools/y.ts --self-check', start: t0 },   // live parent
      { pid: 26, ppid: 995, name: 'node.exe', cmd: 'node tools/z.ts --self-check', start: new Date(b0 + 570e3).toISOString() },   // inside the grace
    ];
    assert.deepEqual(leakedTools(lp, n0, 120_000, 10), [20, 22], 'orphan roots only');
    assert.deepEqual(leakedTools(lp, n0, 0, 20), [10, 22, 26], 'self is spared; grace 0 takes the young one');
    const killed: number[] = [], dir = mkdtempSync(join(tmpdir(), 'reap-job-'));
    try {
      writeFileSync(join(dir, 'job-running'), 'j1 999999999');
      const r = reap(true, lp, () => true, p => killed.push(p), dir);
      assert.ok(r.stale?.startsWith('j1') && !existsSync(join(dir, 'job-running')), 'reap removes a dead-pid job-running marker');
      assert.deepEqual(killed, [10, 20, 22, 26], 'reap kills leaked roots by tree (at the real clock the young one is past its grace)');
    } finally { rmSync(dir, { recursive: true, force: true }); }
  }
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
  assert.equal(reap(true, [], () => true, undefined, join(tmpdir(), 'reap-no-such-queue-dir')).killed, 0);
  // real orphan: a launcher node starts a detached node child and exits; the child must be found and killed, a live child of this
  // process must not, and a second orphan (another "agent's") must survive our reap. Node, not tail + sh (2026-12-12): other reapers on
  // the machine (queue.ts, waitfor.ts, cleanup) kill orphan tails at any moment, and a scheduled task has no Git Bash tools on PATH;
  // nothing reaps a plain `node -e`. Our rows are renamed tail.exe so the real parent detection and kill path run on them.
  const tag = () => `reap-sc-${process.pid}-${Math.random().toString(36).slice(2)}`, mark = tag(), other = tag();
  const idle = (m: string) => ['-e', 'setTimeout(() => {}, 120000)', m];   // ends by itself: never a leak
  const orphan = (m: string) => spawn(process.execPath, ['-e', `require('node:child_process').spawn(process.execPath, ${JSON.stringify(idle(m))}, { detached: true, stdio: 'ignore', windowsHide: true }).unref()`], { stdio: 'ignore', windowsHide: true });
  const live = spawn(process.execPath, idle(mark), { stdio: 'ignore', windowsHide: true });   // parent = this node: stays
  await Promise.all([orphan(mark), orphan(other)].map(s => new Promise(r => s.on('exit', r))));
  const tagged = () => listProcs().filter(p => !p.cmd.includes('child_process')).map(p => (p.cmd.includes(mark) || p.cmd.includes(other) ? { ...p, name: 'tail.exe' } : p));
  // poll: under load (selftest-all runs ~450 checks in parallel) the launcher's process record outlives its exit event by seconds
  let all: P[] = [], mine: number[] = [], theirs: number[] = [], found: number[] = [], orphans: number[] = [];
  for (let i = 0; i < 20 && !(orphans.length && theirs.some(p => found.includes(p))); i++) {
    if (i) await new Promise(r => setTimeout(r, 750));
    all = tagged(); mine = all.filter(p => p.cmd.includes(mark)).map(p => p.pid); theirs = all.filter(p => p.cmd.includes(other)).map(p => p.pid);
    found = findOrphans(all); orphans = mine.filter(p => found.includes(p));
  }
  assert.ok(orphans.length >= 1, `orphan found (marked ${mine.length}, orphans ${found.length})`);
  assert.ok(theirs.some(p => found.includes(p)), 'foreign orphan seen');
  assert.ok(!found.includes(live.pid!), 'live child left alone');
  assert.ok(reap(true, all.filter(p => orphans.includes(p.pid))).killed >= 1);   // only the orphans this check spawned, never a system-wide kill
  await new Promise(r => setTimeout(r, 500));
  const after = listProcs();
  assert.equal(after.filter(p => orphans.includes(p.pid)).length, 0, 'orphan killed');
  assert.ok(after.some(p => p.pid === live.pid), 'live child survives the reap');
  assert.ok(after.some(p => theirs.includes(p.pid)), 'foreign orphan survives our reap');
  theirs.forEach(p => killPid(p)); live.kill();
  console.log('self-check ok');
}

if (import.meta.main) {
  if (process.argv.includes('--self-check')) await selfCheck();
  else if (process.argv.includes('--runs')) {
    const k = process.argv.includes('--kill'), r = reapRuns(k);
    for (const f of r.flags) console.log(`  ${f.pid} ${f.kind} rule ${f.rule}: ${f.why}${f.wt ? ` [${basename(f.wt)}]` : ''}`);
    console.log(`reap-watchers --runs: ${r.flags.length} stale run(s)${k ? `, ${r.killed} killed` : ' (dry-run; --kill acts)'}`);
  }
  else { const k = process.argv.includes('--kill'), r = reap(k); console.log(`reap-watchers: ${r.found} orphan watcher(s)${k ? `, ${r.killed} killed` : ' (dry-run; --kill acts)'}`); }
}
