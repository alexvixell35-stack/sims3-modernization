// Helpers of tools/selftest-all.ts: machine-wide lock, --changed selection, per-sha result stamp (2026-12-10).
//   node tools/selftest-lock.ts --self-check
// Lock: <main checkout>/probe-out/selftest/lock (JSON: pid, worktree, start). A holder whose pid is dead is stale and is taken over.
// Stamp: <main checkout>/probe-out/selftest/<sha>.json (the gate-check lane had no stamp format yet; reuse this one).
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, renameSync, rmSync, statSync, unlinkSync, writeFileSync, openSync, closeSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, resolve } from 'node:path';

export type LockInfo = { pid: number; worktree: string; start: string };
export const pidAlive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e: any) { return e.code === 'EPERM'; } };
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));

// shared dir in the MAIN checkout (git common dir's parent), so every worktree sees the same lock
export function sharedDir(root: string): string {
  let d = join(root, 'probe-out');
  try {
    const common = execFileSync('git', ['-C', root, 'rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8' }).trim();
    d = join(dirname(common), 'probe-out');
  } catch { /* not a git checkout: local dir */ }
  return join(d, 'selftest');
}

const readLock = (f: string): LockInfo | undefined => { try { return JSON.parse(readFileSync(f, 'utf8')); } catch { return undefined; } };

export type AcquireOpts = { file: string; worktree: string; timeoutMs: number; pollMs?: number; notifyMs?: number; maxAgeMs?: number; alive?: (pid: number) => boolean; log?: (s: string) => void; pid?: number };
// Returns a release function; throws on timeout.
export async function acquireLock(o: AcquireOpts): Promise<() => void> {
  const alive = o.alive ?? pidAlive, log = o.log ?? console.log, poll = o.pollMs ?? 1000, notify = o.notifyMs ?? 60_000, pid = o.pid ?? process.pid;
  mkdirSync(dirname(o.file), { recursive: true });
  const t0 = Date.now(); let lastNote = -Infinity;
  const mine: LockInfo = { pid, worktree: o.worktree, start: new Date().toISOString() };
  for (;;) {
    try {
      const fd = openSync(o.file, 'wx'); writeFileSync(fd, JSON.stringify(mine)); closeSync(fd);
      return () => { if (readLock(o.file)?.pid === pid) try { unlinkSync(o.file); } catch { /* gone */ } };
    } catch (e: any) { if (e.code !== 'EEXIST') throw e; }
    const h = readLock(o.file);
    // unreadable lock = another process mid-write: treat as held for now, unless the file is old
    // a live pid older than maxAge (default 2 h; a full run is ~15 min) is a recycled pid or a hung holder: not a real run
    const age = h ? Date.now() - Date.parse(h.start) : 0;
    const stale = h ? (!alive(h.pid) || age > (o.maxAgeMs ?? 7_200_000)) : (existsSync(o.file) && Date.now() - statSync(o.file).mtimeMs > 10_000);
    if (stale) {
      // rename is atomic: of several takeovers only one moves the stale file
      const side = `${o.file}.stale.${pid}.${Date.now()}`;
      try { if (JSON.stringify(readLock(o.file)) === JSON.stringify(h)) { renameSync(o.file, side); rmSync(side, { force: true }); log(`selftest lock: took over stale lock of pid ${h?.pid} (${h?.worktree}, started ${h?.start})`); } } catch { /* lost the race */ }
      continue;
    }
    if (Date.now() - t0 >= o.timeoutMs) throw new Error(`selftest lock timeout after ${Math.round(o.timeoutMs / 1000)} s (held by ${h?.worktree} pid ${h?.pid} since ${h?.start})`);
    if (Date.now() - lastNote >= notify) { log(`waiting for selftest lock held by ${h?.worktree ?? '?'} since ${h?.start ?? '?'} (pid ${h?.pid ?? '?'})`); lastNote = Date.now(); }
    await sleep(poll);
  }
}

const git = (root: string, args: string[]) => execFileSync('git', ['-C', root, ...args], { encoding: 'utf8', maxBuffer: 64 << 20 }).split(/\r?\n/).filter(Boolean);
export function changedFiles(root: string, base: string): string[] {
  return [...new Set([...git(root, ['diff', '--name-only', `${base}...HEAD`]), ...git(root, ['diff', '--name-only', 'HEAD']), ...git(root, ['ls-files', '-o', '--exclude-standard'])])];
}

// Core set: always run in --changed mode.
export const CORE = ['tools/selftest-all.ts', 'tools/selftest-lock.ts', 'tools/registry.ts', 'tools/hook-sites.ts', 'tools/check-docs-code.ts', 'tools/dbpf.ts', 'tools/harness/queue.ts'];

// Pure: which scanned scripts to run. `src(f)` returns the text of a script (for selftest dirs: of its whole dir) to find
// changed sources/targets it mentions. A changed script runs itself; tools/selftest/<n>/* runs <n>/run.ts; a script whose
// text names a changed path (or the basename of a changed file, >= 8 chars) runs too.
export function selectChanged(files: string[], changed: string[], src: (f: string) => string, core = CORE): string[] {
  const set = new Set(files), out = new Set(core.filter(c => set.has(c)));
  const names = changed.map(c => ({ p: c, b: basename(c) })).filter(c => c.b.length >= 8 || c.p.includes('/'));
  for (const c of changed) {
    if (set.has(c)) out.add(c);
    const m = /^tools\/selftest\/([^/]+)\//.exec(c);
    if (m && set.has(`tools/selftest/${m[1]}/run.ts`)) out.add(`tools/selftest/${m[1]}/run.ts`);
  }
  for (const f of files) {
    if (out.has(f)) continue;
    const s = src(f);
    if (names.some(n => s.includes(n.p) || (n.b.length >= 8 && s.includes(n.b)))) out.add(f);
  }
  return [...out].sort();
}

export type Stamp = { sha: string; branch: string; worktree: string; mode: 'full' | 'changed' | 'only'; base?: string; dirty: boolean; ci: boolean; pass: number; fail: number; timeout: number; skip: number; failed: string[]; durationS: number; at: string; selected: number };
export function writeStamp(dir: string, s: Stamp) { mkdirSync(dir, { recursive: true }); writeFileSync(join(dir, `${s.sha}.json`), JSON.stringify(s, null, 1)); }

function selfCheck() {
  const ok = (c: boolean, what: string) => { if (!c) { console.error(`self-check FAILED: ${what}`); process.exit(1); } };
  const tmp = mkdtempSync(join(tmpdir(), 'selftest-lock-'));
  const run = async () => {
    const f = join(tmp, 'sub', 'lock'), none = () => {};
    // acquire + release
    const rel = await acquireLock({ file: f, worktree: 'a', timeoutMs: 1000, log: none });
    ok(readLock(f)?.pid === process.pid && readLock(f)?.worktree === 'a', 'lock written');
    // wait: second acquirer blocks until release, and prints the waiting note
    const notes: string[] = [];
    const p = acquireLock({ file: f, worktree: 'b', timeoutMs: 5000, pollMs: 20, notifyMs: 0, pid: 999991, alive: () => true, log: s => notes.push(s) });
    await sleep(120); rel();
    const rel2 = await p;
    ok(notes.length > 0 && /waiting for selftest lock held by a since /.test(notes[0]), `wait note: ${notes[0]}`);
    ok(readLock(f)?.pid === 999991, 'second holder after release');
    // timeout while held by a live pid
    let err = '';
    try { await acquireLock({ file: f, worktree: 'c', timeoutMs: 100, pollMs: 20, pid: 999992, alive: () => true, log: none }); } catch (e: any) { err = e.message; }
    ok(/lock timeout after 0 s \(held by b pid 999991/.test(err), `timeout: ${err}`);
    ok(readLock(f)?.pid === 999991, 'timeout leaves holder');
    // release of a lock we no longer own does nothing
    const relC = rel2; rmSync(f); writeFileSync(f, JSON.stringify({ pid: 5, worktree: 'x', start: 't' })); relC();
    ok(readLock(f)?.pid === 5, 'release only own lock');
    // live pid but lock older than maxAge: taken over (recycled pid)
    writeFileSync(f, JSON.stringify({ pid: 7, worktree: 'old', start: new Date(Date.now() - 3 * 3600_000).toISOString() }));
    const logs0: string[] = [];
    const relOld = await acquireLock({ file: f, worktree: 'g', timeoutMs: 1000, pollMs: 20, pid: 999994, alive: () => true, log: s => logs0.push(s) });
    ok(readLock(f)?.pid === 999994 && /took over stale lock of pid 7/.test(logs0[0]), 'old live-pid lock taken over');
    relOld(); writeFileSync(f, JSON.stringify({ pid: 5, worktree: 'x', start: new Date().toISOString() }));
    // stale takeover (dead pid), and unreadable fresh file is not stale
    const logs: string[] = [];
    const rel3 = await acquireLock({ file: f, worktree: 'd', timeoutMs: 1000, pollMs: 20, pid: 999993, alive: pid => pid !== 5, log: s => logs.push(s) });
    ok(readLock(f)?.pid === 999993 && /took over stale lock of pid 5/.test(logs[0]), 'stale takeover');
    rel3(); ok(!existsSync(f), 'released');
    writeFileSync(f, '{'); err = '';
    try { await acquireLock({ file: f, worktree: 'e', timeoutMs: 80, pollMs: 20, log: none }); } catch (e: any) { err = e.message; }
    ok(/timeout/.test(err), 'half-written lock treated as held');
    ok(!readdirSync(join(tmp, 'sub')).some(n => n.includes('.stale.')), 'no stale leftovers');
    // pidAlive
    ok(pidAlive(process.pid) && !pidAlive(2 ** 30), 'pidAlive');
    // changed selection
    const files = ['tools/selftest-all.ts', 'tools/registry.ts', 'tools/a-long-tool.ts', 'tools/user-of-a.ts', 'tools/other.ts', 'tools/selftest/foo/run.ts', 'tools/selftest/foo/Foo.cs'.replace('Foo.cs', 'run2.ts'), 'tools/selftest/bar/run.ts', 'tools/harness/queue.ts'];
    const srcs: Record<string, string> = { 'tools/user-of-a.ts': "import './a-long-tool.ts'", 'tools/selftest/bar/run.ts': "read('native/ts3native/foo.cpp')", 'tools/other.ts': 'nothing', 'tools/selftest/foo/run.ts': '' };
    const sel = (ch: string[]) => selectChanged(files, ch, f => srcs[f] ?? '');
    const core = sel([]);
    ok(core.join() === 'tools/harness/queue.ts,tools/registry.ts,tools/selftest-all.ts', `core only: ${core}`);
    ok(sel(['tools/a-long-tool.ts']).includes('tools/a-long-tool.ts') && sel(['tools/a-long-tool.ts']).includes('tools/user-of-a.ts'), 'changed script + importer');
    ok(!sel(['tools/a-long-tool.ts']).includes('tools/other.ts'), 'unrelated not selected');
    ok(sel(['tools/selftest/foo/Foo.cs']).includes('tools/selftest/foo/run.ts'), 'selftest dir file -> its run.ts');
    ok(sel(['native/ts3native/foo.cpp']).includes('tools/selftest/bar/run.ts') && !sel(['native/ts3native/foo.cpp']).includes('tools/selftest/foo/run.ts'), 'target path mentioned by selftest');
    ok(!sel(['docs/x.md']).includes('tools/other.ts'), 'doc change selects only core');
    // git-based changedFiles in a temp repo
    const g = (...a: string[]) => execFileSync('git', ['-C', tmp, '-c', 'user.email=a@b', '-c', 'user.name=t', ...a], { encoding: 'utf8' });
    g('init', '-q', '-b', 'main'); writeFileSync(join(tmp, 'a.txt'), '1'); g('add', '.'); g('commit', '-q', '-m', 'one');
    g('checkout', '-q', '-b', 'f'); writeFileSync(join(tmp, 'b.txt'), '2'); g('add', '.'); g('commit', '-q', '-m', 'two');
    writeFileSync(join(tmp, 'a.txt'), '11'); writeFileSync(join(tmp, 'c.txt'), '3');
    const ch = changedFiles(tmp, 'main').sort();
    ok(ch.includes('b.txt') && ch.includes('a.txt') && ch.includes('c.txt'), `changedFiles: ${ch}`);
    ok(sharedDir(tmp) === join(resolve(tmp), 'probe-out', 'selftest') || /probe-out.selftest$/.test(sharedDir(tmp)), `sharedDir ${sharedDir(tmp)}`);
    // stamp
    writeStamp(join(tmp, 'st'), { sha: 'abc', branch: 'f', worktree: 'w', mode: 'full', dirty: false, ci: false, pass: 1, fail: 0, timeout: 0, skip: 0, failed: [], durationS: 1, at: 't', selected: 1 });
    ok(JSON.parse(readFileSync(join(tmp, 'st', 'abc.json'), 'utf8')).pass === 1, 'stamp');
  };
  run().then(() => { rmSync(tmp, { recursive: true, force: true }); console.log('selftest-lock self-check ok'); }, e => { console.error(e); process.exit(1); });
}
if (process.argv[1] && import.meta.filename === resolve(process.argv[1]) && process.argv.includes('--self-check')) selfCheck();
