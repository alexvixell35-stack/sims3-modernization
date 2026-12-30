// Process-tree hygiene for test tooling (2026-12-12): a Windows child.kill() ends only that pid, its children survive and pile up
// (orphaned workers, rewind-toy.exe). Use:  const c = track(spawn(..., { windowsHide: true })); guardExit();  ... killTree(pid) for a timeout.
//   killTree(pid)       whole tree, synchronous (taskkill /T /F; Linux/macOS: the pid and its descendants from ps, SIGKILL)
//   track(child)        remembered until it closes; guardExit() kills every tracked tree on process exit and on SIGINT/SIGTERM/SIGHUP/SIGBREAK
//   killUnder(dir)      every process whose executable or command line is under dir (a temp build folder), nothing else
// A hard kill (taskkill /F of the parent) skips every handler: the reaper (tools/harness/reap-watchers.ts leakedTools) kills those orphans
// (Node has no Job Object API without a native module, so kill-on-close is not available).
//   node tools/proctree.ts --self-check
import { execFileSync, spawn, spawnSync, type ChildProcess } from 'node:child_process';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

// mutant: ["killTree does nothing", "if (!pid || MUT === 'tree') return false;", "if (pid) return false;"]
// mutant: ["kill-site switch ignored", "if (!pid || MUT === 'tree') return false;", "if (!pid) return false;"]
// mutant: ["posix: grandchildren missed", "grew = true; }", "}"]
// mutant: ["posix: other trees killed", "p !== ps.pid && tree.has(pp)", "p !== ps.pid"]
// mutant: ["posix: we stop ourselves", "if (p !== process.pid) sig(p, 'SIGSTOP');", "sig(p, 'SIGSTOP');"]
// mutant: ["posix: not stopped before the scan", "if (p !== process.pid) sig(p, 'SIGSTOP');", ""]
// mutant: ["posix: nothing killed", "for (const p of tree) sig(p, 'SIGKILL');", ""]
// mutant: ["spawnSyncTree timeout not reported", "tree killed`); process.exit(124);", "tree killed`); process.exit(0);"]
// mutant: ["spawnSyncTree exit code lost", "process.exit(code ?? 1)", "process.exit(0)"]
const WIN = process.platform === 'win32';
const MUT = process.env.PROCTREE_MUTANT ?? '';   // self-check mutants only: a kill site is switched off
export const MUTANTS = ['tree', 'exit-handler', 'signal-handler'];

// true when the tree was ended (taskkill exit 0); a caller that reports "not running" keeps that answer
export function killTree(pid: number): boolean {
  if (!pid || MUT === 'tree') return false;
  if (WIN) return spawnSync('taskkill', ['/T', '/F', '/PID', String(pid)], { windowsHide: true, stdio: 'ignore', timeout: 15000 }).status === 0;
  killPosix(pid); return true;
}

// Linux/macOS have no tree kill. Every process is stopped before its children are listed, so none can fork behind the scan; then all are killed.
// shortcut: a descendant whose own parent already ended belongs to init and is not found; use a process group if a caller needs that.
const listPs = () => { const r = spawnSync('ps', ['-A', '-o', 'pid=,ppid='], { windowsHide: true, encoding: 'utf8', timeout: 15000 }); return { pid: r.pid, stdout: r.stdout }; };
const signal = (p: number, s: NodeJS.Signals) => { try { process.kill(p, s); } catch { /* gone */ } };
function killPosix(root: number, list: () => { pid: number; stdout: string } = listPs, sig: (p: number, s: NodeJS.Signals) => void = signal): void {   // list, sig: the self-check's process table
  const tree = new Set<number>();
  const add = (p: number) => { if (p !== process.pid) sig(p, 'SIGSTOP'); tree.add(p); };   // never stop ourselves
  add(root);
  for (let grew = true; grew;) {
    grew = false;
    const ps = list();
    for (const l of (ps.stdout ?? '').split('\n')) {
      const [p, pp] = l.trim().split(/\s+/).map(Number);
      if (p && p !== ps.pid && tree.has(pp) && !tree.has(p)) { add(p); grew = true; }
    }
  }
  for (const p of tree) sig(p, 'SIGKILL');
}

const KIDS = new Set<number>(), releases: (() => void)[] = [];
export function track<T extends ChildProcess>(c: T): T {
  const pid = c.pid; if (pid) { KIDS.add(pid); c.once('close', () => KIDS.delete(pid)); c.once('error', () => KIDS.delete(pid)); }
  return c;
}
export const killTracked = () => { for (const pid of [...KIDS]) killTree(pid); KIDS.clear(); };
// extra: more cleanup to run first (release locks and slots)
let armed = false;
export function guardExit(extra?: () => void): void {
  if (extra) releases.push(extra);
  if (armed) return; armed = true;
  const stop = () => { for (const r of releases) try { r(); } catch { /* best effort */ } killTracked(); };
  if (MUT !== 'exit-handler') process.on('exit', stop);
  if (MUT !== 'signal-handler') for (const s of ['SIGINT', 'SIGTERM', 'SIGHUP', 'SIGBREAK'] as const) try { process.on(s, () => { stop(); process.exit(130); }); } catch { /* not on this platform */ }
}

// Synchronous run with a timeout that ends the whole tree (spawnSync's own timeout ends only the child: a .bat's java, a build's compiler survive).
// A small watchdog node process does the waiting; the request goes in the env (no argument re-quoting), stdout/stderr are inherited so the
// caller's pipes capture them. Exit 124 + a stderr line when the timeout hit. Same result shape as spawnSync (status, stdout, stderr, error).
export function spawnSyncTree(cmd: string, args: string[], o: { cwd?: string; env?: NodeJS.ProcessEnv; timeout?: number; maxBuffer?: number; verbatim?: boolean; encoding?: 'utf8' } = {}) {
  const req = JSON.stringify({ cmd, args, cwd: o.cwd, timeout: o.timeout, verbatim: o.verbatim });
  const r = spawnSync(process.execPath, [fileURLToPath(import.meta.url), '--run-tree'], { env: { ...process.env, ...o.env, PROCTREE_RUN: req }, encoding: 'utf8', windowsHide: true, maxBuffer: o.maxBuffer ?? 64 << 20 });
  return { status: r.status, stdout: r.stdout, stderr: r.stderr, error: r.error ?? (r.status === 124 ? new Error(`${cmd}: timed out after ${o.timeout} ms, process tree killed`) : undefined) };
}
function runTreeMain() {
  const q = JSON.parse(process.env.PROCTREE_RUN!); delete process.env.PROCTREE_RUN; guardExit();
  const c = track(spawn(q.cmd, q.args, { cwd: q.cwd, windowsHide: true, stdio: 'inherit', windowsVerbatimArguments: !!q.verbatim }));
  const t = q.timeout ? setTimeout(() => { killTree(c.pid!); console.error(`proctree: timed out after ${q.timeout} ms, tree killed`); process.exit(124); }, q.timeout) : null;
  c.on('error', e => { console.error(String(e.message)); process.exit(127); });
  c.on('close', code => { if (t) clearTimeout(t); process.exit(code ?? 1); });
}

// Processes started from a folder we are about to delete (a temp build): path match on the executable or the command line.
// Windows only: a running exe locks its folder there; Linux/macOS delete it anyway, and the only caller (rewind-smoke.ts) runs Windows exes.
export function killUnder(dir: string): number {
  if (!WIN || !dir) return 0;
  const d = resolve(dir).replaceAll("'", "''");
  const ps = `$d='${d}'; $n=0; Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and ($_.ExecutablePath -like ($d + '*') -or $_.CommandLine -like ('*' + $d + '*')) } | ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue; $n++ }; $n`;
  try { return +execFileSync('powershell', ['-NoProfile', '-Command', ps], { windowsHide: true, encoding: 'utf8', timeout: 30000 }).trim() || 0; } catch { return 0; }
}

// ---------------------------------------------------------------- self-check
export const alive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e: any) { return e.code === 'EPERM'; } };
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
async function gone(pids: number[], ms = 8000) { for (let t = 0; t < ms; t += 100) { if (!pids.some(alive)) return true; await sleep(100); } return false; }

async function selfCheck() {
  const ok = (c: boolean, w: string) => { if (!c) { console.error(`self-check FAILED: ${w}`); process.exit(1); } };
  const tmp = mkdtempSync(join(tmpdir(), 'proctree-sc-'));
  const me = fileURLToPath(import.meta.url);
  // killPosix on a made-up process table (runs on Windows too): child 11 forks 13 until it is stopped, 12 is a grandchild, 40 is another tree, 99 is ps itself
  {
    const sent: string[] = [], has = (s: string) => sent.includes(s);
    const table = () => ({ pid: 99, stdout: [' 1 0', '10 1', '11 10', '12 11', `${process.pid} 10`, '40 1', '41 40', '99 10', ...(has('SIGSTOP 11') ? ['13 11'] : []), ''].join('\n') });
    killPosix(10, table, (p, s) => { sent.push(`${s} ${p}`); });
    const of = (s: string) => sent.filter(x => x.startsWith(s)).map(x => +x.split(' ')[1]).sort((a, b) => a - b);
    const tree = [10, 11, 12, 13];
    ok(of('SIGSTOP').join() === tree.join(), `posix: the tree is stopped, we are not: ${sent}`);
    ok(of('SIGKILL').join() === [...tree, process.pid].sort((a, b) => a - b).join(), `posix: the whole tree is killed, nothing else: ${sent}`);
    ok(sent.findIndex(x => x.startsWith('SIGKILL')) > sent.findLastIndex(x => x.startsWith('SIGSTOP')), 'posix: every stop comes before the first kill');
  }
  // spawnSyncTree: result passes through; a timeout kills the grandchild too
  {
    const ok1 = spawnSyncTree(process.execPath, ['-e', "console.log('hi'); process.exit(3)"]);
    ok(ok1.status === 3 && /hi/.test(ok1.stdout), `spawnSyncTree: status and stdout pass through: ${ok1.status}`);
    const gcf = join(tmp, 'sg.js'), pf = join(tmp, 'sg.pid');
    writeFileSync(gcf, `require('fs').writeFileSync(${JSON.stringify(pf)}, String(process.pid)); setInterval(()=>{},1000);`);
    const r = spawnSyncTree(process.execPath, ['-e', `require('child_process').spawn(process.execPath,[${JSON.stringify(gcf)}],{stdio:'ignore'}); setInterval(()=>{},1000);`], { timeout: 2500 });
    ok(r.status === 124 && r.error, `spawnSyncTree: timeout reported: ${r.status}`);
    let gp = 0; try { gp = +readFileSync(pf, 'utf8'); } catch { /* not started */ }
    ok(gp > 0 && await gone([gp], 5000), 'spawnSyncTree: grandchild gone after the timeout');
    if (gp) try { process.kill(gp, 'SIGKILL'); } catch { /* gone */ }
  }
  try {
    mkdirSync(join(tmp, 'tools', 'harness'), { recursive: true });
    const gc = join(tmp, 'tools', 'harness', 'leak-gc.ts'), mid = join(tmp, 'tools', 'harness', 'leak-mid.ts'), par = join(tmp, 'par.ts');
    writeFileSync(gc, 'setInterval(() => {}, 1000);\n');   // grandchild: lives until killed
    writeFileSync(mid, `import { spawn } from 'node:child_process';\nconst g = spawn(process.execPath, [${JSON.stringify(gc)}, '--self-check'], { stdio: 'ignore', windowsHide: true });\nconsole.log('GC ' + g.pid);\nsetInterval(() => {}, 1000);\n`);
    // parent: tracked child with a grandchild, then ends the way the argument says
    writeFileSync(par, `import { spawn } from 'node:child_process';\nimport { guardExit, killTree, track } from ${JSON.stringify(pathToFileURL(me).href)};\nguardExit();\n` +
      `const c = track(spawn(process.execPath, [${JSON.stringify(mid)}, '--self-check'], { stdio: ['ignore', 'pipe', 'inherit'], windowsHide: true }));\n` +
      `c.stdout.on('data', d => { const m = /GC (\\d+)/.exec(String(d)); if (!m) return; console.log('PIDS ' + c.pid + ' ' + m[1]);\n` +
      `  const how = process.argv[2]; if (how === 'exit') process.exit(0); if (how === 'signal') process.emit('SIGINT'); if (how === 'timeout') killTree(c.pid); });\nsetInterval(() => {}, 1000);\n`);
    const scenario = (how: string, mut = '') => new Promise<{ pids: number[]; parent: number }>((res, rej) => {
      const p = spawn(process.execPath, [par, how], { windowsHide: true, stdio: ['ignore', 'pipe', 'inherit'], env: { ...process.env, PROCTREE_MUTANT: mut, NODE_NO_WARNINGS: '1' } });
      let buf = ''; const t = setTimeout(() => { killTree(p.pid!); rej(new Error(`scenario ${how} timed out: ${buf}`)); }, 20000);
      p.stdout.on('data', d => { buf += d; const m = /PIDS (\d+) (\d+)/.exec(buf); if (m) { clearTimeout(t); res({ pids: [+m[1], +m[2]], parent: p.pid! }); } });
    });
    const cleanup = (r: { pids: number[]; parent: number }) => { for (const p of [...r.pids, r.parent]) try { process.kill(p, 'SIGKILL'); } catch { /* gone */ } };
    const run = async (how: string, mut = '') => { const r = await scenario(how, mut); const g = await gone(r.pids, mut ? 2500 : 8000); cleanup(r); return g; };
    // timeout while the parent lives (it never ends on its own: its exit would take the tree along on Windows and hide a killTree that does nothing): killTree takes the grandchild too (child.kill() alone would not: that was the gate-check leak)
    ok(await run('timeout'), 'timeout: grandchild must be gone after killTree of the child');
    ok(!await run('timeout', 'tree'), 'mutant tree: grandchild must survive (mutant not killed)');
    // the parent ends (exit / signal handler): everything it tracked is gone
    for (const how of ['exit', 'signal']) ok(await run(how), `${how}: child and grandchild must be gone after the parent ended`);
    // On Windows libuv puts every child in a kill-on-close job object: a parent that ends (any way, also taskkill /F) takes its descendants along,
    // so the two handler mutants are equivalent there; elsewhere they must leave orphans behind.
    if (!WIN) { ok(!await run('exit', 'exit-handler'), 'mutant exit-handler survives'); ok(!await run('signal', 'signal-handler'), 'mutant signal-handler survives'); }
    // hard kill of the parent: handlers cannot run; whatever survives is an orphan the reaper finds (reap-watchers.ts leakedTools)
    const h = await scenario('hold'); spawnSync(WIN ? 'taskkill' : 'kill', WIN ? ['/F', '/PID', String(h.parent)] : ['-9', String(h.parent)], { windowsHide: true, stdio: 'ignore' });
    if (!await gone(h.pids, 3000)) {
      const { leakedTools, listProcs } = await import('./harness/reap-watchers.ts');
      const l = leakedTools(listProcs(), Date.now(), 0).filter(p => h.pids.includes(p)); l.forEach(killTree);
      const clean = l.length >= 1 && await gone(h.pids); cleanup(h);   // a failed check leaves no orphan that keeps the caller's pipe open
      ok(clean, 'hard kill: the reaper finds and kills the orphan tree');
    }
    console.log(`proctree: hard kill of the parent leaves no process behind (${WIN ? 'libuv job object' : 'reaper'})`);
  } finally { if (WIN) killUnder(tmp); try { rmSync(tmp, { recursive: true, force: true, maxRetries: 5, retryDelay: 300 }); } catch { /* AV */ } }
  console.log('proctree self-check ok');
}
// not awaited: the check imports reap-watchers.ts, which imports this file and would wait for it forever; a rejection still exits 1
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url) && process.argv.includes('--self-check')) void selfCheck();
if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url) && process.argv.includes('--run-tree') && process.env.PROCTREE_RUN) runTreeMain();
