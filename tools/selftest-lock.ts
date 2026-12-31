// Helpers of tools/selftest-all.ts: machine-wide lock, --changed selection, per-sha result stamp (2026-12-10).
//   node tools/selftest-lock.ts --self-check
// Lock: <main checkout>/probe-out/selftest/lock (JSON: pid, worktree, start). A holder whose pid is dead is stale and is taken over.
// Stamp: <main checkout>/probe-out/selftest/<sha>.json (the gate-check lane had no stamp format yet; reuse this one).
import { execFileSync, spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, realpathSync, renameSync, rmSync, statSync, unlinkSync, writeFileSync, openSync, closeSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, dirname, join, matchesGlob, posix, resolve } from 'node:path';
import { cleanGitEnv } from './git-env.ts';

// `check` set = per-check holder (2026-12-11); absent = an old-style run holding it for its whole TIMING phase.
export type LockInfo = { pid: number; worktree: string; start: string; check?: string };
export const pidAlive = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e: any) { return e.code === 'EPERM'; } };
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
export async function pool<T, R>(items: T[], n: number, fn: (t: T) => Promise<R>): Promise<R[]> {
  const out: R[] = new Array(items.length); let i = 0;
  await Promise.all(Array.from({ length: n }, async () => { while (i < items.length) { const k = i++; out[k] = await fn(items[k]); } }));
  return out;
}
// every lock, slot and ticket this process holds or waits with: released on exit / Ctrl+C
const held = new Set<() => void>();
export const releaseAll = () => { for (const r of [...held]) r(); };

// shared dir in the MAIN checkout (git common dir's parent), so every worktree sees the same lock
export function sharedDir(root: string): string {
  if (process.env.SELFTEST_SHARED_DIR) return process.env.SELFTEST_SHARED_DIR; // tests only: a private lock dir
  let d = join(root, 'probe-out');
  try {
    const common = execFileSync('git', ['-C', root, 'rev-parse', '--path-format=absolute', '--git-common-dir'], { encoding: 'utf8', windowsHide: true }).trim();
    d = join(dirname(common), 'probe-out');
  } catch { /* not a git checkout: local dir */ }
  return join(d, 'selftest');
}

const readLock = (f: string): LockInfo | undefined => { try { return JSON.parse(readFileSync(f, 'utf8')); } catch { return undefined; } };

export type AcquireOpts = { file: string; worktree: string; timeoutMs: number; pollMs?: number; notifyMs?: number; maxAgeMs?: number; alive?: (pid: number) => boolean; log?: (s: string) => void; pid?: number;
  check?: string; queueDir?: string; priority?: boolean; openWx?: (f: string) => number };
let seq = 0;
// Exclusive lock, one TIMING check per hold (selftest-all). With queueDir, waiters take a FIFO ticket (<ms>-<pid>-<n> files): only the
// oldest live ticket may take the lock, so a run that just released queues behind the others and runs interleave check by check.
// Old-style holders (no `check`, whole TIMING phase, ticketless) still exclude us; waiting behind one does not count toward timeoutMs.
// priority: the ticket sorts ahead of every normal one (explicit, logged; ordered FIFO among priority tickets); never preempts a holder. Returns a release function; throws on timeout.
export const acquireLock = (o: AcquireOpts) => take(o, [o.file], o.queueDir);
// Counting semaphore: n slot files <dir>/slot-<i>, same holder JSON and stale recovery as the lock (SLOW checks, cores/4 per machine).
// shortcut: no FIFO among slot waiters (a slot frees every few s); add tickets if a run is ever seen starving.
export const acquireSlot = (o: AcquireOpts & { n: number }) => take(o, Array.from({ length: o.n }, (_, i) => join(o.file, `slot-${i}`)));

// Worktree-in-use marker (2026-12-12): a node process whose cwd (not its command line) is a worktree is invisible to cleanup.ts, which
// removed auto-repin's worktree under a running selftest. selftest-all writes <shared>/running/<worktree>-<pid>.json {pid, root, start}
// for its whole run; cleanup.ts / agent-merge finish keep a worktree while a marker's pid lives. Older than 24 h = recycled pid, stale.
// mutant: ["dead pid counts as running", "if (m && alive(m.pid) && now", "if (m && now"]
// mutant: ["other worktree's marker matches", "low(m.root) === low(resolve(wt))", "true"]
const low = (p: string) => resolve(p).replaceAll('\\', '/').toLowerCase();
export function markRunning(dir: string, root: string, pid = process.pid): () => void {
  const f = join(dir, 'running', `${basename(root)}-${pid}.json`);
  mkdirSync(dirname(f), { recursive: true }); writeFileSync(f, JSON.stringify({ pid, root: resolve(root), start: new Date().toISOString() }));
  const rel = () => { held.delete(rel); rmSync(f, { force: true }); };
  held.add(rel); return rel;
}
// A worktree dir whose .git is gone (removed under a running check, or never registered) is not its own checkout: every git -C <dir>
// call then falls through to the enclosing MAIN checkout (its changed files, HEAD, tree stamp), so a run there reported and stamped
// another tree's checks (12-12, chain-resume-1212). '' = own checkout (or no git at all), else the toplevel git resolves to.
// mutant: ["foreign toplevel accepted", "low(top) === low(root) ? '' : top", "''"]
export function foreignCheckout(root: string): string {
  const r = spawnSync('git', ['-C', root, 'rev-parse', '--show-toplevel'], { encoding: 'utf8', windowsHide: true });
  const top = r.status === 0 ? r.stdout.trim() : '';
  return !top || low(top) === low(root) ? '' : top;
}
// '' = no live selftest run in worktree wt, else "pid N since <start>"
export function runningIn(dir: string, wt: string, alive = pidAlive, now = Date.now()): string {
  let names: string[] = []; try { names = readdirSync(join(dir, 'running')); } catch { return ''; }
  for (const n of names.filter(n => n.startsWith(`${basename(wt)}-`))) {
    const m = readLock(join(dir, 'running', n)) as (LockInfo & { root: string }) | undefined;
    if (m && alive(m.pid) && now - Date.parse(m.start) < 86_400_000 && low(m.root) === low(resolve(wt))) return `pid ${m.pid} since ${m.start}`;
  }
  return '';
}

// One live run per name (gate-check per branch; 2026-12-17: 3 gate-checks of one branch ran at once and queued 3x the dry-runs). File
// <dir>/single/<name>.json {pid,start,cmd}; created with 'wx'. A holder is live when its pid lives AND its start is younger than maxAgeMs
// (a recycled pid is older than the run's own --max-hours); a dead or too old holder is taken over. null = claimed (released by releaseAll).
// shortcut: no OS process start-time compare, the age bound covers pid reuse; upgrade if runs may outlive maxAgeMs.
// mutant: ["dead holder blocks", "if (h && h.pid !== pid && alive(h.pid) && now", "if (h && h.pid !== pid && now"]
// mutant: ["stale holder never expires", "now - Date.parse(h.start) < maxAgeMs", "true"]
export function claimSingle(dir: string, name: string, o: { maxAgeMs?: number; alive?: (pid: number) => boolean; now?: number; pid?: number; cmd?: string } = {}): { holder: { pid: number; start: string; cmd?: string } } | null {
  const f = join(dir, 'single', `${name.replace(/[^\w.-]+/g, '__')}.json`), pid = o.pid ?? process.pid, alive = o.alive ?? pidAlive, now = o.now ?? Date.now(), maxAgeMs = o.maxAgeMs ?? 86_400_000;
  mkdirSync(dirname(f), { recursive: true });
  for (let i = 0; i < 3; i++) {
    try { writeFileSync(f, JSON.stringify({ pid, start: new Date(now).toISOString(), cmd: o.cmd ?? process.argv.slice(1).join(' ') }), { flag: 'wx' }); }
    catch (e: any) {
      if (e.code !== 'EEXIST' && e.code !== 'EPERM' && e.code !== 'EBUSY') throw e;
      const h = readLock(f) as any;
      if (h && h.pid !== pid && alive(h.pid) && now - Date.parse(h.start) < maxAgeMs) return { holder: h };
      rmSync(f, { force: true }); continue;   // stale (dead pid, recycled pid, unreadable): take over
    }
    const rel = () => { held.delete(rel); try { if (readLock(f)?.pid === pid) rmSync(f, { force: true }); } catch { /* gone */ } };
    held.add(rel); return null;
  }
  return null;
}

// Machine-wide cap on heavy workers (gate-check dry-run workers of every gate-check at once; 2026-12-12): at most TS3_HEAVY_SLOTS (default 4)
// hold a slot in <shared dir>/heavy; a waiter is one sleeping process polling once a second. Dead holders' slots are reclaimed (take).
export const HEAVY_SLOTS = Math.max(1, Math.floor(Number(process.env.TS3_HEAVY_SLOTS)) || 4);
export const acquireHeavy = (root: string, worktree: string, timeoutMs = 3_600_000, extra: Partial<AcquireOpts & { n: number }> = {}) =>
  acquireSlot({ file: join(sharedDir(root), 'heavy'), n: HEAVY_SLOTS, worktree, timeoutMs, notifyMs: 300_000, check: 'heavy', log: s => console.error(s), ...extra });

// Windows: creating a slot/lock file another process is deleting (delete-pending, or a scanner handle) fails EPERM/EACCES/EBUSY,
// not EEXIST; 2026-12-11 such an EPERM on probe-out/selftest/slow/slot-0 aborted a whole run. That file is busy: try the next one, then wait.
// mutant: ["EPERM aborts the run", "new Set(['EPERM', 'EACCES', 'EBUSY'])", "new Set(['EACCES', 'EBUSY'])"]
const BUSY = new Set(['EPERM', 'EACCES', 'EBUSY']);
async function take(o: AcquireOpts, files: string[], queueDir?: string): Promise<() => void> {
  const alive = o.alive ?? pidAlive, log = o.log ?? console.log, poll = o.pollMs ?? 1000, notify = o.notifyMs ?? 60_000, pid = o.pid ?? process.pid, maxAge = o.maxAgeMs ?? 7_200_000;
  mkdirSync(dirname(files[0]), { recursive: true });
  let t0 = Date.now(), lastNote = -Infinity;
  const mine: LockInfo = { pid, worktree: o.worktree, start: new Date().toISOString(), ...(o.check ? { check: o.check } : {}) };
  // a live pid older than maxAge (default 2 h) is a recycled pid or a hung holder: not a real run
  const stale = (h: LockInfo | undefined, f: string) => h ? (!alive(h.pid) || Date.now() - Date.parse(h.start) > maxAge) : (existsSync(f) && Date.now() - statSync(f).mtimeMs > 10_000);
  let ticket = '', ahead: LockInfo | undefined; // ahead: the live ticket we queue behind (named in the note and the timeout)
  const drop = () => { if (ticket) rmSync(ticket, { force: true }); held.delete(drop); };
  if (queueDir) { mkdirSync(queueDir, { recursive: true }); ticket = join(queueDir, `${o.priority ? '-' : ''}${String(Date.now()).padStart(15, '0')}-${pid}-${++seq}`); writeFileSync(ticket, JSON.stringify(mine)); held.add(drop); if (o.priority) log(`selftest lock: PRIORITY ticket for ${o.worktree} (${o.check ?? ''}): takes the lock ahead of waiters, the current holder is not touched`); }
  const atHead = () => {
    if (!queueDir) return true;
    for (const n of readdirSync(queueDir).sort()) {
      const p = join(queueDir, n);
      if (p === ticket) return true;
      const t = readLock(p);
      if (t ? !stale(t, p) : !stale(undefined, p)) { ahead = t; return false; }
      rmSync(p, { force: true }); log(`selftest lock: dropped stale ticket ${n}`);
    }
    return true; // own ticket gone: go
  };
  try {
    for (;;) {
      let h: LockInfo | undefined, retry = false;
      if (atHead()) for (const f of files) {
        try {
          const fd = (o.openWx ?? (p => openSync(p, 'wx')))(f); writeFileSync(fd, JSON.stringify(mine)); closeSync(fd);
          const rel = () => { held.delete(rel); const c = readLock(f); if (c?.pid === pid && c.start === mine.start) try { unlinkSync(f); } catch { /* gone */ } };
          held.add(rel); return rel;
        } catch (e: any) { if (BUSY.has(e.code)) continue; if (e.code !== 'EEXIST') throw e; }
        const c = readLock(f);
        // unreadable lock = another process mid-write: treat as held for now, unless the file is old
        if (stale(c, f)) {
          // rename is atomic: of several takeovers only one moves the stale file
          const side = `${f}.stale.${pid}.${Date.now()}`;
          try { if (JSON.stringify(readLock(f)) === JSON.stringify(c)) { renameSync(f, side); rmSync(side, { force: true }); log(`selftest lock: took over stale lock of pid ${c?.pid} (${c?.worktree}, started ${c?.start})`); } } catch { /* lost the race */ }
          retry = true; break;
        }
        h = c;
      } else h = readLock(files[0]) ?? ahead;
      if (retry) continue; // taken over: retry at once
      if (h && !h.check) t0 = Date.now(); // old-style holder: wait it out
      if (Date.now() - t0 >= o.timeoutMs) throw new Error(`selftest lock timeout after ${Math.round(o.timeoutMs / 1000)} s (held by ${h?.worktree} pid ${h?.pid} since ${h?.start})`);
      if (Date.now() - lastNote >= notify) { log(`waiting for selftest lock held by ${h?.worktree ?? '?'} since ${h?.start ?? '?'} (pid ${h?.pid ?? '?'}${h?.check ? `, ${h.check}` : ''})`); lastNote = Date.now(); }
      await sleep(poll);
    }
  } finally { drop(); }
}

const git = (root: string, args: string[]) => execFileSync('git', ['-C', root, ...args], { encoding: 'utf8', maxBuffer: 64 << 20, windowsHide: true }).split(/\r?\n/).filter(Boolean);
export function changedFiles(root: string, base: string): string[] {
  return [...new Set([...git(root, ['diff', '--no-renames', '--name-only', `${base}...HEAD`]), ...git(root, ['diff', '--no-renames', '--name-only', 'HEAD']), ...git(root, ['ls-files', '-o', '--exclude-standard'])])];
}

// Core set: always run in --changed mode.
export const CORE = ['tools/selftest-all.ts', 'tools/selftest-lock.ts', 'tools/registry.ts', 'tools/hook-sites.ts', 'tools/check-docs-code.ts', 'tools/dbpf.ts', 'tools/harness/queue.ts'];

// ---- folder scans (selftest-select-1230): a suite that reads a folder by scan never names the files in it, so the name rule below misses
// them (Batch588Logic.cs did not select waitinglocals). SCANS declares, per file with a scan call, the repo globs it reads ([] = none);
// a suite inherits the globs of every module it imports; the self-test fails on a scan call with no entry. A new scan in a file that
// already has an entry is not noticed: widen the entry with it.
export const SCAN_CALL = /\b(readdirSync|readdir|opendirSync|opendir|globSync|glob|cpSync)\(|\breaddir(Sync)?\s+as\s|['"`](ls-tree|ls-files|grep)['"`]|\bgit grep\b/;
const SCAN_GLOBS: Record<string, string[]> = {
  'tools/selftest/cloudeddeeds/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/cloudedhousehold/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/cloudednativeguard/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/desimrefs/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/farobj/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/hookbodies/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/householdexempt/sweep.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/icguard/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/savebarrier/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/saveguard/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/swapinvoke/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/switchcache/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/waitinglocals/run.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/setup/tuning-defaults.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/selftest/cloudedini/run.ts': ['native/ts3native/**/*.{cpp,h,inl}'],
  'tools/hook-sites.ts': ['native/ts3native/**/*.{cpp,h,inl}'],
  'tools/selftest/cloudwarm/covmut.ts': ['native/ts3native/**'],
  'tools/compat-scan.ts': ['mods/ts3fixes/src/**/*.cs', 'native/ts3native/**/*.{cpp,h,inl}'],
  'tools/old-frames.ts': ['mods/ts3fixes/src/**/*.cs'], // no scan of its own: builds the working tree with build-fixes.ts (spawn)
  'tools/builds.ts': ['mods/ts3fixes/src/**'],
  'tools/harness/reach-check.ts': ['mods/ts3agent/src/**/*.cs'],
  'tools/harness/realism.ts': ['mods/ts3agent/src/**/*.cs'],
  'tools/harness/hide-spawns.ts': ['tools/**/*.{ts,cjs,mjs,js}', '.claude/hooks/**/*.{ts,cjs,mjs,js}'],
  'tools/harness/game-exe.ts': ['tools/harness/*.{ts,mjs,js}'],
  'tools/harness/repin.ts': ['tools/harness/queues/**/*.json'],
  'tools/harness/world-coverage.ts': ['tools/harness/queues/**/*.json'],
  'tools/harness/story-households.ts': ['tools/harness/stories/**/*.json'],
  'tools/harness/story-fuzzer.ts': ['tools/harness/stories/**/*.json'],

  'tools/apply-tuning-gate.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/harness/lead-queue.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/hh-lint.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/jit-cloudwarm.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/native-reentry-audit.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/port-report.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/probe-swap-order.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/registry.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/saved-hook-names.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/static/check-live-map.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/static/household-sleep-hooks.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/static/reflect-members-check.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/swap-stack-audit.ts': ['mods/ts3fixes/src/**/*.cs', 'mods/ts3agent/src/**/*.cs'],
  'tools/harness/verdict.ts': ['tools/harness/fixtures/verdict/*.json'],
  'tools/tuned-gate-check.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/uselist-writers.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/addr-codemod.ts': ['native/ts3native/**/*.{cpp,h,inl}'],
  'tools/ea-ini.ts': ['native/ts3native/**/*.{cpp,h,inl}'],
  'tools/exe-addr-map.ts': ['native/ts3native/**/*.{cpp,h,inl}'],
  'tools/ghidra/names/anchors.ts': ['native/ts3native/**/*.{cpp,h,inl}'],
  'tools/patch-bytes-check.ts': ['native/ts3native/**/*.{cpp,h,inl}'],
  'tools/sigmap.ts': ['native/ts3native/**/*.{cpp,h,inl}'],
  'tools/ts3a-raw-addr-check.ts': ['native/ts3native/**/*.{cpp,h,inl}'],
  'tools/apex-address-map.ts': ['native/ts3native/**/*.{cpp,h,inl}'],
  'tools/static/refs-resolve-check.ts': ['mods/ts3fixes/src/**/*.cs', 'mods/ts3agent/src/**/*.cs'],
  'tools/harness/log-sinks.ts': ['mods/ts3fixes/src/**/*.cs', 'mods/ts3agent/src/**/*.cs', 'native/ts3native/**/*.{cpp,h,inl}'],
  'tools/harness/audit/regex-freshness.ts': ['mods/ts3fixes/**/*.cs', 'native/ts3native/**/*.{cpp,cc,h,hpp}'],
  'tools/harness/build-agent.ts': ['mods/ts3agent/src/**/*.cs'],
  'tools/harness/select-guard.ts': ['mods/ts3agent/src/**/*.cs', 'tools/harness/queues/**/*.json'],
  'tools/harness/fix-repro-check.ts': ['mods/ts3fixes/src/**/*.cs', 'tools/harness/queues/**/*.json'],
  'tools/harness/repro-wiring-selftest.ts': ['tools/harness/*.ts', 'mods/ts3fixes/src/**', 'mods/ts3agent/src/**'],
  'tools/harness/test-audit.ts': ['tools/harness/audit/*.ts', 'tools/harness/queues/**/*.json'],
  'tools/harness/gate-check.ts': ['tools/harness/queues/**/*.json'],
  'tools/gh-token-lint.ts': ['tools/**/*.{ts,mjs,cjs,js}'],
  'tools/mutate-clouding.ts': ['tools/selftest/**'],
  'tools/mts-helper/build.ts': ['tools/mts-helper/ext/*.{json,html}', 'tools/mts-helper/ext/src/**/*.ts'],
  'tools/harness/queue-wiring-selftest.ts': ['native/ts3native/**', 'mods/ts3agent/src/**/*.cs', 'mods/ts3fixes/**/*.cs', 'tools/harness/audit/**', 'docs/data/results/**'],
  'tools/ilpatch-convert.ts': ['mods/ilpatch/specs/*.json'],
  'tools/export-plugins.ts': ['tools/plugin-claude-autoclear/**'],
  'tools/docs-find.ts': ['docs/*.md'],
  'tools/harness/log-issues.ts': ['docs/*.md'],
  'tools/harness/main-profile.ts': ['docs/*.md'],
  'tools/pr-preflight.ts': ['docs/*.md'],
  'tools/open-items.ts': ['docs/handoff/*.md'],
  'tools/crash-symbolize.ts': ['docs/data/*.csv'],
  'tools/release-check.ts': ['docs/data/results/*'],
  'tools/setup/build-fixes.ts': ['mods/ts3fixes/src/**/*.cs'],
  'tools/check-docs-code.ts': ['docs/**/*.md'],
  'tools/check-log-paths.ts': ['native/ts3native/**/*.{cpp,h}'],
  'tools/harness/meteor-target-core.ts': ['**', '.claude/**'], // git grep over the whole repo
  'tools/local-re/prep.ts': ['docs/*.md'],
  'tools/selftest/oldframes/run.ts': ['mods/ts3fixes/src/*.cs'],
  'tools/selftest/cloudedcache/native-mutate.ts': ['native/ts3native/**'],
  'tools/selftest/rhcloud/native-mutate.ts': ['native/ts3native/**'],
  'tools/claude-clear-probe/driver/drive.ts': ['.claude/hooks/*.ts', '.claude/skills/**'],
};
// files with a scan call that reads no repo source, grouped by why (docs/1015): every empty entry needs its group
export const NO_SCAN: Record<string, string[]> = {
  'reads run output, logs or queue state under probe-out': [
    'tools/cc-count-report.ts', 'tools/harness/addr-budget.ts', 'tools/harness/arm-ms.ts', 'tools/harness/audit/history.ts', 'tools/harness/audit/lint-flake.ts', 'tools/harness/camera-sweep-report.ts', 'tools/harness/chain-resume.ts', 'tools/harness/clouded-digest.ts', 'tools/harness/clouded-objdiff.ts', 'tools/harness/dryrun-memo.ts', 'tools/harness/dump-stacks.ts', 'tools/harness/frame-lead.ts', 'tools/harness/freeze-report.ts', 'tools/harness/gate2-report.ts', 'tools/harness/hitch-ab.ts', 'tools/harness/hitch-attr-report.ts', 'tools/harness/hold.ts', 'tools/harness/hw-align.ts', 'tools/harness/idle-watch.ts', 'tools/harness/idle-watchdog.ts', 'tools/harness/known-script-errors.ts', 'tools/harness/liveness-ratio.ts', 'tools/harness/log-lines.ts', 'tools/harness/log-request.ts', 'tools/harness/lot-use-report.ts', 'tools/harness/mem-at-load-report.ts', 'tools/harness/milestone.ts', 'tools/harness/mint-pairs.ts', 'tools/harness/mono-cost-report.ts', 'tools/harness/night-plan.ts', 'tools/harness/night-run.ts', 'tools/harness/nonsim-split-report.ts', 'tools/harness/nostart-report.ts', 'tools/harness/page-files.ts', 'tools/harness/pagein-cost.ts', 'tools/harness/propagate.ts', 'tools/harness/queue.ts', 'tools/harness/quiet-window.ts', 'tools/harness/quit-cycle.ts', 'tools/harness/repro-gif.ts', 'tools/harness/repro-loop.ts', 'tools/harness/rewind-refusals.ts', 'tools/harness/rng-compare.ts', 'tools/harness/routing-failfast.ts', 'tools/harness/run-mutants.ts', 'tools/harness/run-verdict.ts', 'tools/harness/sample-split.ts', 'tools/harness/satb-giveups.ts', 'tools/harness/save-reload-report.ts', 'tools/harness/send-to-lenovo.ts', 'tools/harness/shadow-compare-report.ts', 'tools/harness/sim-budget-report.ts', 'tools/harness/sim-gone-diff.ts', 'tools/harness/skip-fixed.ts', 'tools/harness/spool.ts', 'tools/harness/stall-split.ts', 'tools/harness/status.ts', 'tools/harness/tests-be.ts', 'tools/harness/track.ts', 'tools/harness/triage-diff.ts', 'tools/harness/triage-pack.ts', 'tools/harness/unseen-band-report.ts', 'tools/harness/unseen-cost-report.ts', 'tools/harness/unseen-report.ts', 'tools/harness/waitfor.ts', 'tools/harness/wake-report.ts', 'tools/harness/worst-hitches.ts', 'tools/p5-mismatch-report.ts', 'tools/release-vs-baseline-report.ts', 'tools/release/natural-hits.ts',
    'tools/harness/cycle.ts', 'tools/harness/run-check.mjs', 'tools/probe/profile-compare.mjs', 'tools/local-re/buildB.ts',
  ],
  'reads the game, user, Mods or backup folders': [
    'tools/cc-lot-gen.ts', 'tools/clouded-world-scan.ts', 'tools/harness/apex-run.ts', 'tools/harness/atlas-set.ts', 'tools/harness/backup-docs.ts', 'tools/harness/carry-diff.ts', 'tools/harness/cleanup.ts', 'tools/harness/crash-buckets.ts', 'tools/harness/crash-ledger.ts', 'tools/harness/extra-asi.ts', 'tools/harness/game-alive.ts', 'tools/harness/lot-check.ts', 'tools/harness/player-baseline.ts', 'tools/harness/save-hash.ts', 'tools/harness/save-lock.ts', 'tools/harness/save-matrix.ts', 'tools/harness/save-names.ts', 'tools/harness/save-stats.ts', 'tools/harness/save-written.ts', 'tools/harness/scratch-files.ts', 'tools/harness/srm3-scan.ts', 'tools/harness/vanilla.ts', 'tools/imposter-count.ts', 'tools/install-lot.ts', 'tools/mod-set.ts', 'tools/offload-override-scan.ts', 'tools/pet-idle-clips.ts', 'tools/product-names.ts', 'tools/report-crash.ts', 'tools/script-leak-scan.ts', 'tools/setup/content-health.ts', 'tools/static/game-data-check.ts', 'tools/turbo-compat.ts', 'tools/usb-backup.ts',
    'tools/harness/repro.ts', 'tools/harness/save-diff.ts', 'tools/harness/save-sources.ts', 'tools/harness/warm-cache.ts', 'tools/harness/hhcleanup-check.ts', 'tools/setup/check-conflicts.ts', 'tools/setup/install-fixes.ts',
  ],
  'reads only paths the caller gives (decompiled code, dumps, other checkouts)': [
    'tools/autonomy-entry-list.ts', 'tools/cc-mesh-scan.ts', 'tools/clouded-asm-behaviour.ts', 'tools/save-has-class.ts', 'tools/clouded-mutation-census.ts', 'tools/clouded-static-coverage.ts', 'tools/ghidra/names/pairing.ts', 'tools/harness/audit/input-exists.ts', 'tools/mod-method-diff.ts', 'tools/mts-helper/cli/mts.ts', 'tools/nraas-source-map.ts', 'tools/save-objs.ts', 'tools/static/ui-subscription-scan.ts', 'tools/world-query-census.ts',
    'tools/ic-safety-classify.ts', 'tools/static/desc-writer-scan.ts', 'tools/ci/sandbox-run.ts',
  ],
  'reads Claude session, hook state or worktree folders': [
    '.claude/hooks/agent-procs.ts', '.claude/hooks/auto-handoff.ts', '.claude/hooks/pr3-news.ts', '.claude/hooks/questions.ts', 'tools/release/experimental.ts', 'tools/usage-meter.ts', 'tools/worktree-clean.ts',
    'tools/ai-usage.ts', 'tools/claude-clear-probe/driver/hard.ts', 'tools/claude-handoff-lab/live.ts', 'tools/claude-handoff-lab/smoke.ts', 'tools/plugin-claude-autoclear/tools/cache-cold-backtest.ts',
  ],
  'reads toolchain or EA assembly folders': [
    'tools/autshadow-il-hashes.ts', 'tools/cc-gen-script.ts', 'tools/jit-coverage.ts', 'tools/managed-callgraph.ts', 'tools/port-fingerprints.ts', 'tools/selftest/csc-shim.ts', 'tools/srm3-match.ts',
  ],
  'scans its own temp, cache or clone folder': [
    'tools/cc-gen.ts', 'tools/harness/bin-marker.ts', 'tools/local-re/run.ts', 'tools/publish-public.ts', 'tools/selftest-cache.ts', 'tools/selftest-trace.ts',
  ],
  'lists git trees of another clone or remote, not working files': [
    'tools/ci/mod-poller.ts', 'tools/ci/preflight.ts', 'tools/ci/rea-runner.ts', 'tools/ci/test-request.ts', 'tools/release/pre-gate.ts',
    'tools/counter-slots.ts',
  ],
  'CORE, always selected, and its walk is the check itself': [
    'tools/selftest-all.ts', 'tools/selftest-lock.ts',
  ],
  'grep is only a word in its command tables or test data, no scan': [
    '.claude/hooks/log-read-guard.ts', '.claude/hooks/orchestrator-guard.ts', 'tools/selftest-scan-trap.mjs',
  ],
};
export const SCANS: Record<string, string[]> = { ...SCAN_GLOBS, ...Object.fromEntries(Object.values(NO_SCAN).flat().map(p => [p, [] as string[]])) };
const IMPORT = /(?:\bfrom\s*|\bimport\s*\(?\s*|\brequire\s*\(\s*)['"](\.{1,2}\/[^'"]+\.(?:ts|mjs|cjs))['"]/g;
// repo paths of f and every module it imports by a relative path, transitively
// mutant: ["imports of imports not followed", "for (const p of queue)", "for (const p of queue.slice(0, 1))"]
export function importClosure(f: string, read: (p: string) => string): string[] {
  const queue = [f], seen = new Set(queue);
  for (const p of queue) for (const m of read(p).matchAll(IMPORT)) {
    const q = posix.join(posix.dirname(p), m[1]);
    if (!seen.has(q)) { seen.add(q); queue.push(q); }
  }
  return queue;
}
// the files a dir suite or script owns and imports
// mutant: ["helper declarations dropped", "own.flatMap(o => importClosure(o, read))", "own"]
export const scanGlobs = (own: string[], read: (p: string) => string, table = SCANS): string[] =>
  [...new Set(own.flatMap(o => importClosure(o, read)).flatMap(p => table[p] ?? []))];
// files of the suites (their own modules and imports) that scan a folder and have no SCANS entry
// mutant: ["undeclared scan accepted", "!table[p] && SCAN_CALL.test(read(p))", "false"]
export const undeclaredScans = (suites: string[], read: (p: string) => string, table = SCANS): string[] =>
  [...new Set(suites.flatMap(f => importClosure(f, read)))].filter(p => !table[p] && SCAN_CALL.test(read(p))).sort();

// Pure: which scanned scripts to run. `src(f)` returns the text of a script (for selftest dirs: of its whole dir) to find
// changed sources/targets it mentions. A changed script runs itself; tools/selftest/<n>/* runs <n>/run.ts; a script whose
// text names a changed path (or the basename of a changed file, >= 8 chars) runs too, and so does a script one of whose `scans(f)`
// globs (scanGlobs) matches a changed path.
// mutant: ["scan globs ignored", "|| scans(f).some(g => changed.some(c => matchesGlob(c, g)))", ""]
export function selectChanged(files: string[], changed: string[], src: (f: string) => string, core = CORE, scans: (f: string) => string[] = () => []): string[] {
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
    if (names.some(n => s.includes(n.p) || (n.b.length >= 8 && s.includes(n.b))) || scans(f).some(g => changed.some(c => matchesGlob(c, g)))) out.add(f);
  }
  return [...out].sort();
}

export type Stamp = { sha: string; branch: string; worktree: string; mode: 'full' | 'changed' | 'only' | 'carried'; scope?: 'incremental'; baseSha?: string; carriedFrom?: string; base?: string; dirty: boolean; ci: boolean; pass: number; fail: number; timeout: number; skip: number; failed: string[]; durationS: number; at: string; selected: number; pureViolations?: number; pureN?: number; slowN?: number; timingN?: number; timing?: 'run' | 'deferred'; deferred?: string[] };
export function writeStamp(dir: string, s: Stamp) { mkdirSync(dir, { recursive: true }); writeFileSync(join(dir, `${s.sha}.json`), JSON.stringify(s, null, 1)); }

// ---- TIMING deferral (2026-12-12, Rodney): lane stamps skip TIMING checks; a full stamp (TIMING run) is still required for folds /
// merges to master, release gates and before any timing queue. A deferred stamp has timing: 'deferred' and the deferred list.
export const TIMING_CMD = 'node tools/selftest-all.ts --timing';
// branches whose stamp must include TIMING: master/main, release/*, fold*, merge*, a detached HEAD; every other branch is a lane
export const needsFullTiming = (branch: string) => /^(master|main|HEAD|release\/.+|(fold|merge)([-/].*)?)$/.test(branch);
// true = this run skips TIMING: --timing forces them, --defer-timing skips them, else a lane branch skips them
export const deferTiming = (branch: string, o: { timing?: boolean; defer?: boolean }) => !o.timing && (!!o.defer || !needsFullTiming(branch));
// a run of a subset (--only, --changed, --ci skips local-only checks, or fewer scripts selected than exist) is partial: gate-check refuses its stamp
export const isPartial = (o: { only?: string[]; changed?: boolean; failed?: boolean; ci?: boolean }, selected: number, total: number) => !!o.only?.length || !!o.changed || !!o.failed || !!o.ci || selected < total;
// the problem a stamp has for a gate that needs the full set ('' = none)
export const timingDeferredProblem = (s: { timing?: string; deferred?: string[] } | undefined) =>
  s?.timing === 'deferred' ? `selftest stamp has TIMING deferred (${s.deferred?.length ?? '?'} checks): run ${TIMING_CMD} on this tree first` : '';
// the tree of a working copy (tracked + staged files with their working-copy content, via a copy of the index) and the main checkout:
// stamps live at <main>/probe-out/selftest/<tree>.json. docs/1015 N1: untracked files no longer enter the tree (add -A did: a log or
// scratch file gave a stamp for a tree that is never committed); they are listed instead (stamp field 'untracked').
// mutant: ["untracked enter the tree", "g(['add', '-u'], { GIT_INDEX_FILE: idx })", "g(['add', '-A'], { GIT_INDEX_FILE: idx })"]
export function workTree(root: string): { tree: string; main: string; untracked: string[] } {
  const g = (a: string[], env?: Record<string, string>) => execFileSync('git', ['-C', root, ...a], { encoding: 'utf8', env: { ...process.env, ...env }, windowsHide: true, maxBuffer: 64 << 20 }).trim();
  const idx = join(tmpdir(), `selftest-idx-${process.pid}-${Math.random().toString(36).slice(2)}`);
  try {
    copyFileSync(resolve(root, g(['rev-parse', '--git-path', 'index'])), idx);
    g(['add', '-u'], { GIT_INDEX_FILE: idx });
    return { tree: g(['write-tree'], { GIT_INDEX_FILE: idx }), main: dirname(resolve(root, g(['rev-parse', '--git-common-dir']))), untracked: g(['ls-files', '-o', '--exclude-standard']).split(/\r?\n/).filter(Boolean) };
  } finally { rmSync(idx, { force: true }); rmSync(idx + '.lock', { force: true }); }
}

// ---- stamp carry (docs/1015 F1): a new tree reuses the full PASS stamp of its nearest ancestor and reruns only what the diff can reach.
// The selftest machinery itself never carries: a change there can change what PASS means.
// docs/1015 N0: a stamp names the tree hashed at the START of the run; a different tree at the end (an edit or commit mid-run) = no stamp
// mutant: ["mid-run change stamped", "!!start && start !== end", "false"]
export const treeMoved = (start: string, end: string) => !!start && start !== end;
// tools/selftest-inputs.json is not machinery (docs/1015 §12): each entry validates itself against the tree (unit + code-read hashes), so
// a retrace (selftest-trace.ts --stale) does not force a full TIMING run
export const CARRY_MACHINERY = ['tools/selftest-all.ts', 'tools/selftest-lock.ts', 'tools/harness/gate-check.ts', 'tools/selftest-pure.txt', 'tools/selftest-cache.ts'];
export const carryRefusal = (changed: string[]) => changed.filter(c => CARRY_MACHINERY.includes(c));
// a stamp a carry may start from: green, full (not partial), with TIMING run when this run runs TIMING, and at most CARRY_DEPTH-1 carries
// deep (docs/1015 §6: a chain of carries ends in a fresh full run)
export const CARRY_DEPTH = 3;
// mutant: ["carry depth unbounded", "(s.carryDepth ?? 0) < CARRY_DEPTH", "true"]
// mutant: ["partial ancestor carried", "!s.partial && !s.pureViolations", "!s.pureViolations"]
// mutant: ["deferred ancestor for a timing run", "(!needTiming || s.timing === 'run')", "true"]
export const carryable = (s: any, needTiming: boolean) => !!s && s.pass > 0 && !s.fail && !s.timeout && !s.unlisted && !s.partial && !s.pureViolations && (!needTiming || s.timing === 'run') && (s.carryDepth ?? 0) < CARRY_DEPTH;
// nearest ancestor of HEAD (newest first, at most `max`) whose commit tree has a carryable stamp in dir
export function findCarryBase(root: string, dir: string, needTiming: boolean, max = 400): { sha: string; tree: string; stamp: any } | undefined {
  for (const l of git(root, ['log', `-n${max}`, '--format=%H %T', 'HEAD'])) {
    const [sha, tree] = l.split(' ');
    let s: any; try { s = JSON.parse(readFileSync(join(dir, `${tree}.json`), 'utf8')); } catch { continue; }
    if (carryable(s, needTiming)) return { sha, tree, stamp: s };
  }
  return undefined;
}
// Which checks rerun on a carry: the --changed selection (selectChanged) plus every check whose import graph / named repo paths
// (selftest-cache.ts planInputs) reach a changed path, plus every check whose inputs cannot be listed (bare or computed import, a
// path on disk but not in git). A traced check (docs/1015 §12: inputs = its read trace) is picked only by a changed read or CORE, not by
// a changed path its source names. Clock / machine-state / known-flaky checks carry when their inputs are unchanged: the diff cannot
// reach them, and their last PASS ran on this machine.
// mutant: ["input dir not matched", "c === p || c.startsWith(p + '/')", "c === p"]
// mutant: ["unlistable inputs carried", "if (pl.never && !CARRY_OK_NEVER.test(pl.never)) return true;", ""]
export const CARRY_OK_NEVER = /^(known flaky|machine state in|clock in)/;
// mutant: ["traced check picked by name", "!plan(f).traced || CORE.includes(f)", "true"]
export function carrySelect(files: string[], changed: string[], src: (f: string) => string, planOf: (f: string) => { never?: string; inputs: string[]; traced?: boolean }, scans?: (f: string) => string[]): string[] {
  const memo = new Map<string, ReturnType<typeof planOf>>(), plan = (f: string) => { let p = memo.get(f); if (!p) memo.set(f, p = planOf(f)); return p; };
  const out = new Set(selectChanged(files, changed, src, CORE, scans).filter(f => !plan(f).traced || CORE.includes(f)));
  const hit = (f: string) => {
    const pl = plan(f);
    if (pl.never && !CARRY_OK_NEVER.test(pl.never)) return true;
    return pl.inputs.some(p => changed.some(c => c === p || c.startsWith(p + '/')));
  };
  for (const f of files) if (!out.has(f) && hit(f)) out.add(f);
  return [...out].sort();
}
// docs/1015 §11 scoped TIMING (2026-12-17): a run that runs TIMING (full-timing branch or --timing) reruns only the TIMING checks the
// diff since the nearest ancestor stamp with TIMING run reaches (pick = carrySelect); the rest carry their PASS from that stamp. undefined =
// run every TIMING check: no such ancestor, or the diff touches the selftest machinery (selftest-all.ts --full-timing skips this call).
// mutant: ["machinery diff scoped", "!anc || carryRefusal(changed).length", "!anc"]
// mutant: ["changed timing check carried", "timing.filter(f => !run.has(f))", "timing"]
export function timingCarry(timing: string[], anc: { sha: string } | undefined, changed: string[], pick: (fs: string[]) => string[]): { from: string; carried: string[] } | undefined {
  if (!anc || carryRefusal(changed).length) return undefined;
  const run = new Set(pick(timing));
  return { from: anc.sha, carried: timing.filter(f => !run.has(f)) };
}
export function treeStamp(root: string): { tree: string; stamp?: { timing?: string; deferred?: string[] } } {
  const { tree, main } = workTree(root);
  try { return { tree, stamp: JSON.parse(readFileSync(join(main, 'probe-out', 'selftest', `${tree}.json`), 'utf8')) }; } catch { return { tree }; }
}

// ---- TIMING / PURE classification (2026-12-11) ----
// Only TIMING self-checks take the machine-wide lock. A script is PURE only when listed in tools/selftest-pure.txt AND verified:
// static scan of its sources for clock APIs (clockHits) and a runtime trap (tools/selftest-clock-trap.mjs) for node tests.
// Unlisted = TIMING, so a missing line costs speed, never a flake.
export const CLOCK: [string, RegExp][] = [
  ['Date.now', /\bDate\.now\s*\(/], ['performance.now', /\bperformance\.now\s*\(/], ['hrtime', /\bhrtime\b/],
  ['sleep', /\bsleep\s*\(|Thread\.Sleep|\bsleepSync\b/i], ['Atomics.wait', /\bAtomics\.wait/], ['Stopwatch', /\bStopwatch\b/],
  ['DateTime.Now', /\bDateTime\.(Utc)?Now\b/], ['Environment.TickCount', /\bEnvironment\.TickCount/], ['Task.Delay', /\bTask\.Delay/],
  ['timeout option', /\btimeout\s*:\s*[^\s,}]/],
];
// shortcut: setTimeout/setInterval are judged per line (a call split over lines with the delay on the next one is missed; the runtime trap catches it for node tests)
export function clockHits(text: string): { line: number; api: string }[] {
  const out: { line: number; api: string }[] = [];
  text.split(/\r?\n/).forEach((l, i) => {
    if (/selftest-pure-ok:\s*\S/.test(l) || /^\s*(\/\/|\*|\/\*)/.test(l)) return;
    for (const [api, re] of CLOCK) if (re.test(l)) out.push({ line: i + 1, api });
    if (/\b(setTimeout|setInterval)\s*\(/.test(l) && !/,\s*0\s*\)/.test(l)) out.push({ line: i + 1, api: 'setTimeout/setInterval' });
  });
  return out;
}
// ---- SLOW class (2026-12-11): checks whose clock use does not decide PASS run without the exclusive lock, cores/4 per machine ----
// One rule on top of clockHits: a hit is timeout-only when the clock read only feeds a timeout or deadline (a spawn `timeout:` option,
// or deadline/timeout/kill/stale/guard words on the line), is a bare start stamp (`t0 = Date.now()` measures nothing until a second
// read, which is judged on its own line), is the sleep helper's definition, is a bounded poll (sleep in a for/while head), only feeds
// a log line, or carries `// selftest-slow-ok: <why>`. Everything else (bare sleeps, spin waits, Stopwatch, Date.now() - t0 against a
// ms budget) is timing: the check stays TIMING. Unsure = TIMING.
const TIMEOUT_WORDS = /deadline|time-?out|timedOut|expir|stale|guard|\bkill|\bdue\b|give-?up|stall|\bmax(Min|Ms|S|Sec|Age|Wait)\b/i;
export function timeoutOnly(line: string, api: string): boolean {
  if (api === 'timeout option' || /selftest-slow-ok:\s*\S/.test(line)) return true;
  if (/^\s*(const\s+|let\s+|var\s+)?[\w$.]+\s*=\s*(Date\.now|performance\.now)\(\)\s*[;,]/.test(line)) return true; // start stamp
  if (/\bsleep\b[^=]*=\s*\(?[\w$]*(\s*:\s*number)?\)?\s*=>/.test(line)) return true; // the sleep helper's definition
  if (/^\s*(for|while)\s*\(/.test(line) && /sleep|setTimeout/.test(line)) return true; // bounded poll
  if (/^\s*(console\.(log|error|warn)|log|say|note)\(/.test(line) && !/assert|\bok\(|expect/.test(line)) return true; // log only
  return api !== 'sleep' && api !== 'Atomics.wait' && TIMEOUT_WORDS.test(line);
}
export function timingHits(text: string): { line: number; api: string }[] {
  const lines = text.split(/\r?\n/);
  return clockHits(text).filter(h => !timeoutOnly(lines[h.line - 1], h.api));
}
// Static verification of one SLOW claim: hits that are not timeout-only (empty = ok; else the check runs as TIMING)
export const slowViolations = (root: string, f: string) => pureSources(root, f, true).flatMap(s => timingHits(s.text).map(h => `${s.file}:${h.line} ${h.api}`));

// tools/selftest-pure.txt: `<path> PURE|SLOW|TIMING` per line (a bare path = PURE, the pre-2026-12-11 format). Unlisted = TIMING.
export type Cls = 'PURE' | 'SLOW' | 'TIMING';
export function loadClasses(file: string): Map<string, Cls> {
  const m = new Map<string, Cls>();
  try { for (const l of readFileSync(file, 'utf8').split(/\r?\n/)) { const [p, c0] = l.trim().split(/\s+/), c = c0?.replace(/-TRAP$/, ''); if (p && !p.startsWith('#')) m.set(p, c === 'SLOW' || c === 'TIMING' ? c : 'PURE'); } } catch { /* none */ }
  return m;
}
// `<path> PURE-TRAP|SLOW-TRAP` (2026-12-12): the runtime clock trap is the proof (it ran clean on the self-check path, node children
// included); the static scan then covers only the .cs sources the trap cannot see, and the check runs under the trap (a hit is RED)
export function loadTrapOnly(file: string): Set<string> {
  try { return new Set(readFileSync(file, 'utf8').split(/\r?\n/).map(l => l.trim().split(/\s+/)).filter(([p, c]) => p && !p.startsWith('#') && /-TRAP$/.test(c ?? '')).map(([p]) => p)); } catch { return new Set(); }
}
export const trapOnlyViolations = (v: string[]) => v.filter(x => /\.cs:\d+ /.test(x));
export const loadPure = (file: string): Set<string> => new Set([...loadClasses(file)].filter(([, c]) => c === 'PURE').map(([p]) => p));
// Fail-fast class rule (docs/1011 rule 47): a self-check in no class (PURE / SLOW / TIMING) fails the run at once; the default used to be
// TIMING, which misfiled 102 checks. The suggestion is static: PURE when the clock scan is clean, SLOW when only timeout uses remain, else TIMING.
// mutant: ["unclassified inverted", "!classes.has(f)", "classes.has(f)"]
// mutant: ["suggest PURE as SLOW", "pureHits === 0 ? 'PURE'", "pureHits === 0 ? 'SLOW'"]
// mutant: ["oldest stamp wins", "s.at > best.at", "s.at < best.at"]
// mutant: ["other worktree's stamp", "s.worktree === worktree", "s.worktree !== worktree"]
// mutant: ["status word kept in names", "x.replace(/^\\w+ /, '')", "x"]
// mutant: ["tree stamps read", "/^[0-9a-f]{40}\\.json$/.test(n)", "true"]
// mutant: ["failed run not partial", "|| !!o.changed || !!o.failed ||", "|| !!o.changed ||"]
export const unclassified = (checks: string[], classes: Map<string, Cls>) => checks.filter(f => !classes.has(f));
export const suggestClass = (pureHits: number, timingHits: number): string => pureHits === 0 ? 'PURE' : timingHits === 0 ? 'SLOW' : 'TIMING';
// `--failed`: the names that FAILed or timed out in the newest stamp of this worktree (stamp.failed = ['FAIL <path>', 'TIMEOUT <path>']); undefined = no such stamp.
export function lastFailed(dir: string, worktree: string): { names: string[]; stamp: string } | undefined {
  let best: { at: string; names: string[]; stamp: string } | undefined;
  try {
    for (const n of readdirSync(dir)) {
      if (!/^[0-9a-f]{40}\.json$/.test(n)) continue;   // the per-commit stamps (writeStamp); tree stamps carry no worktree
      try { const s = JSON.parse(readFileSync(join(dir, n), 'utf8')); if (s.worktree === worktree && Array.isArray(s.failed) && (!best || s.at > best.at)) best = { at: s.at, names: s.failed.map((x: string) => x.replace(/^\w+ /, '')), stamp: n }; } catch { /* unreadable stamp */ }
    }
  } catch { /* no dir */ }
  return best;
}

// The class a check runs as: its listed class when verified, else TIMING (a heavy TIMEOUT_S script is never PURE).
export function classOf(f: string, classes: Map<string, Cls>, o: { heavy?: boolean; pureBad?: boolean; slowBad?: boolean }): Cls {
  const c = classes.get(f) ?? 'TIMING';
  if (c === 'PURE' && !o.heavy && !o.pureBad) return 'PURE';
  if (c === 'SLOW' && !o.slowBad) return 'SLOW';
  return 'TIMING';
}

// sources a PURE claim covers: the script, or for tools/selftest/<n>/run.ts its whole dir, plus every .cs path the text names that exists
// deep (SLOW claims): also the relative .ts imports of every file found, one level
export function pureSources(root: string, f: string, deep = false): { file: string; text: string }[] {
  const rd = (p: string) => { try { return readFileSync(join(root, p), 'utf8'); } catch { return undefined; } };
  const m = /^(tools\/selftest\/[^/]+)\/run\.ts$/.exec(f), seen = new Map<string, string>();
  const add = (p: string) => { const t = seen.has(p) ? undefined : rd(p); if (t !== undefined) seen.set(p, t); };
  if (m) { try { for (const n of readdirSync(join(root, m[1]))) add(`${m[1]}/${n}`); } catch { /* none */ } } else add(f);
  // PURE (deep = false) names only .cs: a named .ts runs in node, in process or as a child, and the runtime trap reaches both (NODE_OPTIONS)
  for (const t of [...seen.values()]) for (const r of t.matchAll(deep ? /[\w./-]+\.(?:cs|ts)\b/g : /[\w./-]+\.cs\b/g)) if (/^(native|mods|tools)\//.test(r[0])) add(r[0]);
  if (deep) for (const [p, t] of [...seen]) for (const r of t.matchAll(/from\s+['"](\.\.?\/[^'"]+\.ts)['"]/g)) add(join(dirname(p), r[1]).replaceAll('\\', '/'));
  return [...seen].map(([file, text]) => ({ file, text }));
}
// Static verification of one PURE claim: the hits (empty = ok)
export const pureViolations = (root: string, f: string) => pureSources(root, f).flatMap(s => clockHits(s.text).map(h => `${s.file}:${h.line} ${h.api}`));

// PURE pool first (no lock), then SLOW (a semaphore slot per check; heavy TIMEOUT_S ones one at a time per run) beside TIMING (the
// exclusive lock per check, FIFO tickets), so runs interleave check by check instead of one run holding the lock for its whole phase.
export async function runPhases(o: { files: string[]; classOf: (f: string) => Cls; runPure: (fs: string[]) => Promise<void>; check: (f: string) => Promise<void>; heavy: (f: string) => boolean; lock: AcquireOpts; slowN: number; noLock?: boolean }) {
  const by = (c: Cls) => o.files.filter(f => o.classOf(f) === c), dir = dirname(o.lock.file);
  await o.runPure(by('PURE'));
  const guard = (get: (f: string) => Promise<() => void>) => async (f: string) => { const rel = o.noLock ? () => {} : await get(f); try { await o.check(f); } finally { rel(); } };
  const slow = guard(f => acquireSlot({ ...o.lock, file: join(dir, 'slow'), n: o.slowN, check: f }));
  const timing = guard(f => acquireLock({ ...o.lock, queueDir: join(dir, 'queue'), check: f }));
  const s = by('SLOW');
  await Promise.all([pool(s.filter(o.heavy), 1, slow), pool(s.filter(f => !o.heavy(f)), Math.max(1, o.slowN - 1), slow), pool(by('TIMING'), 1, timing)]);
}

// Wall-clock guard for a long run (selftest-all, gate-check): runs outliving their agents burned CPU for hours (2026-12-11). hours 0 = off.
// On expiry: a clear TIMEOUT line, locks released, the whole process tree killed (Windows taskkill /T; elsewhere our children die with the exit), exit 3.
export function armMaxHours(label: string, hours: number, o: { ms?: number; exit?: (code: number) => void; log?: (s: string) => void } = {}): NodeJS.Timeout | undefined {
  if (!(hours > 0)) return undefined;
  const t = setTimeout(() => {
    (o.log ?? console.error)(`TIMEOUT: ${label} ran longer than --max-hours ${hours} (${new Date().toISOString().slice(0, 19)}Z); stopping, exit 3`);
    if (o.exit) return o.exit(3);
    releaseAll();
    if (process.platform === 'win32') try { execFileSync('taskkill', ['/T', '/F', '/PID', String(process.pid)], { windowsHide: true, stdio: 'ignore' }); } catch { /* fall through */ }
    process.exit(3);
  }, o.ms ?? hours * 3600_000);
  t.unref();
  return t;
}
export const parseMaxHours = (v: string | undefined, def = 3) => { const n = v === undefined ? def : Number(v); return Number.isFinite(n) && n >= 0 ? n : def; };

function selfCheck() {
  cleanGitEnv();
  const ok = (c: boolean, what: string) => { if (!c) { console.error(`self-check FAILED: ${what}`); process.exit(1); } };
  const tmp = mkdtempSync(join(tmpdir(), 'selftest-lock-')), tmp2 = mkdtempSync(join(tmpdir(), 'selftest-lock2-'));
  const run = async () => {
    const f = join(tmp, 'sub', 'lock'), none = () => {};
    // claimSingle: one live holder per name
    {
      const d = join(tmp, 'single'), t0 = Date.now(), live = () => true, dead = () => false;
      ok(claimSingle(d, 'b/x', { pid: 1001, alive: live, now: t0 }) === null, 'first claim wins');
      ok(claimSingle(d, 'b/x', { pid: 1002, alive: live, now: t0 + 1000 })?.holder.pid === 1001, 'second claim is refused with the holder');
      ok(claimSingle(d, 'b/y', { pid: 1002, alive: live, now: t0 }) === null, 'another name is free');
      ok(claimSingle(d, 'b/x', { pid: 1003, alive: dead, now: t0 + 1000 }) === null, 'dead holder is taken over');
      ok(claimSingle(d, 'b/x', { pid: 1004, alive: live, now: t0 + 2000 })?.holder.pid === 1003, 'the takeover is the holder now');
      ok(claimSingle(d, 'b/x', { pid: 1005, alive: live, now: t0 + 2000 + 86_400_001, maxAgeMs: 86_400_000 }) === null, 'a holder older than maxAgeMs (recycled pid) is taken over');
      writeFileSync(join(d, 'single', 'b__x.json'), '{bad'); ok(claimSingle(d, 'b/x', { pid: 1006, alive: live, now: t0 }) === null, 'unreadable holder is taken over');
      rmSync(d, { recursive: true, force: true });
    }
    // acquire + release
    const rel = await acquireLock({ file: f, worktree: 'a', timeoutMs: 1000, log: none });
    ok(readLock(f)?.pid === process.pid && readLock(f)?.worktree === 'a', 'lock written');
    // wait: second acquirer blocks until release, and prints the waiting note
    const notes: string[] = [];
    const p = acquireLock({ file: f, worktree: 'b', check: 'c1', timeoutMs: 5000, pollMs: 20, notifyMs: 0, pid: 999991, alive: () => true, log: s => notes.push(s) });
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
    // per-check FIFO: two runs of 3 TIMING checks each interleave A B A B A B, one inside at a time (mutant: atHead always true -> AAABBB)
    const qf = join(tmp, 'q', 'lock'), qd = join(tmp, 'q', 'queue'), order: string[] = []; let inside = 0, maxInside = 0;
    const runChecks = (pid: number, tag: string) => pool([1, 2, 3], 1, async n => {
      const r = await acquireLock({ file: qf, queueDir: qd, worktree: tag, check: `${tag}${n}`, timeoutMs: 5000, pollMs: 5, pid, alive: () => true, log: none });
      inside++; maxInside = Math.max(maxInside, inside); order.push(tag); await sleep(30); inside--; r();
    });
    await Promise.all([runChecks(801, 'A'), (async () => { await sleep(10); await runChecks(802, 'B'); })()]);
    ok(order.join('') === 'ABABAB', `interleave: ${order.join('')}`);
    ok(maxInside === 1, 'exclusive');
    ok(readdirSync(qd).length === 0 && !existsSync(qf), 'tickets and lock cleaned');
    // a dead pid's ticket at the head is dropped, not waited on
    writeFileSync(join(qd, '000000000000001-4242-1'), JSON.stringify({ pid: 4242, worktree: 'dead', start: new Date().toISOString() }));
    const lg: string[] = [];
    const rq = await acquireLock({ file: qf, queueDir: qd, worktree: 'h', check: 'x', timeoutMs: 1000, pollMs: 5, pid: 803, alive: p => p !== 4242, log: s => lg.push(s) });
    ok(/dropped stale ticket 000000000000001-4242-1/.test(lg.join()), `stale ticket dropped: ${lg}`); rq();
    // priority ticket jumps a live normal ticket (logged); a normal one does not
    writeFileSync(join(qd, '000000000000003-4444-1'), JSON.stringify({ pid: 4444, worktree: 'norm', start: new Date().toISOString(), check: 'k' }));
    const lp: string[] = []; const rp = await acquireLock({ file: qf, queueDir: qd, worktree: 'vip', check: 'p', timeoutMs: 500, pollMs: 5, pid: 806, alive: () => true, log: s => lp.push(s), priority: true });
    ok(/PRIORITY ticket for vip/.test(lp.join()), `priority logged: ${lp}`); rp(); rmSync(join(qd, '000000000000003-4444-1'));
    // a live ticket ahead and no lock file (that run is between checks): the timeout names the ticket's run, not "undefined"
    writeFileSync(join(qd, '000000000000002-4343-1'), JSON.stringify({ pid: 4343, worktree: 'ahead', start: 's', check: 'k' })); err = '';
    try { await acquireLock({ file: qf, queueDir: qd, worktree: 'i', check: 'y', timeoutMs: 60, pollMs: 5, pid: 805, alive: () => true, log: none }); } catch (e: any) { err = e.message; }
    ok(/held by ahead pid 4343/.test(err), `timeout names the ticket ahead: ${err}`); rmSync(join(qd, '000000000000002-4343-1'));
    // old-style holder (no check: a pre-12-11 run holding the lock for its whole TIMING phase) excludes us, and waiting it out does not time out
    writeFileSync(qf, JSON.stringify({ pid: 804, worktree: 'oldrun', start: new Date().toISOString() }));
    setTimeout(() => rmSync(qf), 150);
    const ro = await acquireLock({ file: qf, queueDir: qd, worktree: 'i', check: 'y', timeoutMs: 50, pollMs: 10, pid: 805, alive: () => true, log: none });
    ok(readLock(qf)?.pid === 805 && readLock(qf)?.check === 'y', 'waited out old-style holder past timeoutMs'); ro();
    // SLOW semaphore: 6 checks of 3 runs on 2 slots: never more than 2 inside (mutant: n + 1 slots -> 3)
    const fsd = join(tmp, 'slow'); let sIn = 0, sMax = 0;
    await pool([1, 2, 3, 4, 5, 6], 6, async n => {
      const r = await acquireSlot({ file: fsd, n: 2, worktree: 'w', check: `s${n}`, timeoutMs: 5000, pollMs: 5, pid: 900 + n % 3, alive: () => true, log: none });
      sIn++; sMax = Math.max(sMax, sIn); await sleep(20); sIn--; r();
    });
    ok(sMax === 2, `slot cap: ${sMax}`);
    // a dead holder's slot is recovered
    writeFileSync(join(fsd, 'slot-0'), JSON.stringify({ pid: 4243, worktree: 'dead', start: new Date().toISOString(), check: 'z' }));
    writeFileSync(join(fsd, 'slot-1'), JSON.stringify({ pid: 906, worktree: 'live', start: new Date().toISOString(), check: 'z' }));
    const lg2: string[] = [];
    const rs = await acquireSlot({ file: fsd, n: 2, worktree: 'j', check: 'k', timeoutMs: 1000, pollMs: 5, pid: 907, alive: p => p !== 4243, log: s => lg2.push(s) });
    ok(readLock(join(fsd, 'slot-0'))?.pid === 907 && /took over stale lock of pid 4243/.test(lg2.join()), 'dead slot recovered'); rs();
    // running marker: live pid in this worktree = running; dead pid, other worktree of the same name, released = not
    const rd = join(tmp, 'rm'), wtA = join(tmp, 'a', 'wt1'), wtB = join(tmp, 'b', 'wt1');
    const relM = markRunning(rd, wtA);
    ok(/^pid \d+ since /.test(runningIn(rd, wtA)) && runningIn(rd, wtB) === '' && runningIn(rd, wtA, () => false) === '', 'marker: live / other root / dead pid');
    relM(); ok(runningIn(rd, wtA) === '' && readdirSync(join(rd, 'running')).length === 0, 'marker removed on release');
    // a plain dir inside a repo is a foreign checkout; the repo itself is not
    const fr = realpathSync.native(mkdtempSync(join(tmpdir(), 'selftest-lock-fr-'))); mkdirSync(join(fr, 'sub'), { recursive: true }); execFileSync('git', ['init', '-q', fr], { windowsHide: true });
    const frSub = foreignCheckout(join(fr, 'sub')), frTop = foreignCheckout(fr); rmSync(fr, { recursive: true, force: true });
    ok(frTop === '' && low(frSub) === low(fr), `foreign checkout: ${frSub}`);
    // a slot file mid-delete by another run (Windows EPERM on create) is busy, not fatal: the next open succeeds
    const fsb = join(tmp, 'slowbusy'); let busy = 2;
    const rb = await acquireSlot({ file: fsb, n: 1, worktree: 'b', check: 'b', timeoutMs: 2000, pollMs: 5, log: none,
      openWx: p => { if (busy-- > 0) throw Object.assign(new Error('EPERM: operation not permitted'), { code: 'EPERM' }); return openSync(p, 'wx'); } }).catch(e => String(e));
    ok(typeof rb === 'function' && busy < 0, `EPERM on slot create waits, not throws: ${typeof rb === 'function' ? 'acquired' : rb}`); if (typeof rb === 'function') rb();
    // runPhases: TIMING checks run inside the exclusive lock, SLOW inside a slot, PURE first
    const seen: string[] = [], rpd = join(tmp, 'rp');
    await runPhases({ files: ['p', 's', 't'], classOf: f => f === 'p' ? 'PURE' : f === 's' ? 'SLOW' : 'TIMING', heavy: () => false, slowN: 1,
      lock: { file: join(rpd, 'lock'), worktree: 'rp', timeoutMs: 1000, pollMs: 5, log: none },
      runPure: async fs => { seen.push(...fs.map(f => `pure:${f}`)); },
      check: async f => { seen.push(`${f}:${readLock(join(rpd, 'lock'))?.check ?? '-'}:${readLock(join(rpd, 'slow', 'slot-0'))?.check ?? '-'}`); } });
    ok(seen[0] === 'pure:p' && seen.some(x => /^t:t:/.test(x)) && seen.some(x => /^s:.*:s$/.test(x)), `runPhases: ${seen}`);
    // the per-check clock (selftest-all run()) starts inside check(), i.e. after the slot is held: with 1 slot, 3 SLOW checks never overlap,
    // so a check's own timer never includes the wait for another (mutant: check() called before the slot is taken -> overlap)
    const win: [number, number][] = [];
    await runPhases({ files: ['a', 'b', 'c'], classOf: () => 'SLOW', heavy: () => false, slowN: 1, lock: { file: join(tmp, 'rp2', 'lock'), worktree: 'rp2', timeoutMs: 5000, pollMs: 5, log: none },
      runPure: async () => {}, check: async () => { const t = Date.now(); await sleep(40); win.push([t, Date.now()]); } });
    win.sort((x, y) => x[0] - y[0]);
    ok(win.length === 3 && win[1][0] >= win[0][1] && win[2][0] >= win[1][1], `timeout clock starts after the slot: ${JSON.stringify(win)}`);
    // max-hours: 0 = off; a positive value fires once with a TIMEOUT line and exit 3; junk falls back to the default
    ok(armMaxHours('x', 0) === undefined && parseMaxHours(undefined) === 3 && parseMaxHours('0') === 0 && parseMaxHours('1.5') === 1.5 && parseMaxHours('abc') === 3 && parseMaxHours('-1') === 3, 'max-hours parse');
    const got: string[] = []; let code = -1;
    armMaxHours('selftest-all', 3, { ms: 20, exit: c => { code = c; }, log: l => got.push(l) });
    await sleep(120);
    ok(code === 3 && /^TIMEOUT: selftest-all ran longer than --max-hours 3 /.test(got[0] ?? ''), `max-hours fires: ${got}`);
    // TIMING deferral: lanes defer, master/main/release/fold/merge/detached run them; --timing wins over --defer-timing
    for (const b of ['master', 'main', 'HEAD', 'release/1.2', 'fold', 'fold/by-world-1212', 'merge-1212']) ok(needsFullTiming(b) && !deferTiming(b, {}), `full branch ${b}`);
    for (const b of ['bugfix/selftest-timing-reclass-1212', 'feature/x-1212', 'masterx', 'folder/x', 'my-release/x']) ok(!needsFullTiming(b) && deferTiming(b, {}), `lane branch ${b}`);
    ok(deferTiming('master', { defer: true }) && !deferTiming('feature/x', { timing: true }) && !deferTiming('feature/x', { timing: true, defer: true }), 'defer flags');
    ok(timingDeferredProblem({ timing: 'deferred', deferred: ['a', 'b'] }).includes('(2 checks)') && timingDeferredProblem({ timing: 'deferred' }).includes(TIMING_CMD), 'deferred stamp named');
    ok(isPartial({ changed: true }, 5, 5) && isPartial({ only: ['a'] }, 5, 5) && isPartial({ ci: true }, 5, 5) && isPartial({ failed: true }, 5, 5) && isPartial({}, 4, 5) && !isPartial({}, 5, 5) && !isPartial({ only: [] }, 5, 5), 'partial: only / changed / failed / ci / fewer selected');
    ok(timingDeferredProblem({ timing: 'run' }) === '' && timingDeferredProblem({}) === '' && timingDeferredProblem(undefined) === '', 'full / old / no stamp: no deferral problem');
    // PURE static scan names .cs only (a named .ts runs under the runtime trap); the SLOW (deep) scan still names .ts
    mkdirSync(join(tmp2, 'tools'), { recursive: true });
    writeFileSync(join(tmp2, 'tools', 'p.ts'), "spawn('tools/q.ts'); read('tools/r.cs');\n"); writeFileSync(join(tmp2, 'tools', 'q.ts'), 'Date.now();\n'); writeFileSync(join(tmp2, 'tools', 'r.cs'), 'x\n'); // hide-ok: fixture text for the source scan
    const names = (deep: boolean) => pureSources(tmp2, 'tools/p.ts', deep).map(x => x.file).sort().join();
    ok(names(false) === 'tools/p.ts,tools/r.cs' && names(true) === 'tools/p.ts,tools/q.ts,tools/r.cs', `pure sources: ${names(false)} | ${names(true)}`);
    // classes: listed, bare = PURE, unlisted = TIMING, unverified claims = TIMING
    writeFileSync(join(tmp2, 'cls.txt'), '# c\ntools/a.ts\ntools/b.ts SLOW\ntools/c.ts TIMING\ntools/d.ts PURE\ntools/e.ts PURE-TRAP\ntools/f.ts SLOW-TRAP\n');
    { const t = loadTrapOnly(join(tmp2, 'cls.txt')), c = loadClasses(join(tmp2, 'cls.txt'));
      ok([...t].join() === 'tools/e.ts,tools/f.ts' && c.get('tools/e.ts') === 'PURE' && c.get('tools/f.ts') === 'SLOW', `-TRAP lines: ${[...t]}`);
      ok(trapOnlyViolations(['tools/x.ts:3 Date.now', 'mods/a/B.cs:9 Stopwatch']).join() === 'mods/a/B.cs:9 Stopwatch', 'trap-only: .cs hits stay'); }
    const cm = loadClasses(join(tmp2, 'cls.txt'));
    ok(classOf('tools/a.ts', cm, {}) === 'PURE' && classOf('tools/b.ts', cm, {}) === 'SLOW' && classOf('tools/c.ts', cm, {}) === 'TIMING', 'listed classes');
    ok(classOf('tools/unlisted.ts', cm, {}) === 'TIMING', 'unclassified = TIMING');
    ok(classOf('tools/b.ts', cm, { slowBad: true }) === 'TIMING' && classOf('tools/a.ts', cm, { heavy: true }) === 'TIMING' && classOf('tools/d.ts', cm, { pureBad: true }) === 'TIMING', 'unverified claims = TIMING');
    ok(loadPure(join(tmp2, 'cls.txt')).size === 3, 'loadPure: bare + PURE + PURE-TRAP');
    // the SLOW rule: timeout-only lines vs timing lines
    const T: [string, string, boolean][] = [
      ["execFileSync('git', a, { timeout: 5000 })", 'timeout option', true], ['if (Date.now() > deadline) throw x;', 'Date.now', true], // hide-ok: fixture text for the timeout-only rule
      ['const t0 = Date.now();', 'Date.now', true], ['const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));', 'setTimeout/setInterval', true],
      ['for (let i = 0; i < 50 && !up(); i++) await sleep(100);', 'sleep', true], ['console.log(`took ${Date.now() - t0} ms`);', 'Date.now', true],
      ['x(Date.now()); // selftest-slow-ok: deadline only', 'Date.now', true], ['if (Date.now() - t0 > maxMs) kill();', 'Date.now', true],
      ['await sleep(100);', 'sleep', false], ['ok(Date.now() - t0 < 50, "fast");', 'Date.now', false], ['var ms = sw.ElapsedMilliseconds; // Stopwatch', 'Stopwatch', false],
      ['await sleep(timeoutMs);', 'sleep', false], ['console.log(ok(Date.now() - t0 < 5));', 'Date.now', false],
    ];
    for (const [l, a, want] of T) ok(timeoutOnly(l, a) === want, `timeoutOnly(${l}) should be ${want}`);
    // SLOW verification follows relative imports one level
    mkdirSync(join(tmp2, 'r', 'tools'), { recursive: true });
    writeFileSync(join(tmp2, 'r', 'tools', 'x.ts'), "import { y } from './y.ts';\nexecFileSync('g', [], { timeout: 5 });\n");
    writeFileSync(join(tmp2, 'r', 'tools', 'y.ts'), 'export const y = async () => { await sleep(5); };\n');
    ok(slowViolations(join(tmp2, 'r'), 'tools/x.ts').join() === 'tools/y.ts:1 sleep', `deep: ${slowViolations(join(tmp2, 'r'), 'tools/x.ts')}`);
    ok(pureViolations(join(tmp2, 'r'), 'tools/x.ts').join() === 'tools/x.ts:2 timeout option', 'PURE scan stays shallow');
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
    // folder scans (selftest-select-1230): the real case, a helper module, an unrelated change
    const repo = join(import.meta.dirname, '..');
    const rdr = (p: string) => { try { return readFileSync(join(repo, p), 'utf8'); } catch { return ''; } };
    const suites = readdirSync(join(repo, 'tools', 'selftest'), { withFileTypes: true }).flatMap(e => e.isDirectory() ? readdirSync(join(repo, 'tools', 'selftest', e.name)).filter(n => n.endsWith('.ts')).map(n => `tools/selftest/${e.name}/${n}`) : e.name.endsWith('.ts') ? [`tools/selftest/${e.name}`] : []);
    // scans alone (no text): the name rule must not be what selects them
    const real = (ch: string) => selectChanged(suites, [ch], () => '', [], f => scanGlobs([f], rdr));
    for (const n of ['waitinglocals', 'hookbodies', 'oldframes']) ok(real('mods/ts3fixes/src/Batch588Logic.cs').includes(`tools/selftest/${n}/run.ts`), `Batch588Logic.cs selects ${n}`);
    ok(!real('docs/unrelated-note.md').includes('tools/selftest/waitinglocals/run.ts'), 'unrelated change does not select waitinglocals');
    // every script under the folders selftest-all runs (SCAN there), not only tools/selftest
    const scripts = (d: string): string[] => readdirSync(join(repo, d), { withFileTypes: true }).flatMap(e => e.isDirectory() ? (/^(node_modules|bin|obj|build|out)$|^\./.test(e.name) ? [] : scripts(`${d}/${e.name}`)) : /\.[mc]?[jt]s$/.test(e.name) ? [`${d}/${e.name}`] : []);
    const everything = ['tools', 'mods', '.claude/hooks'].flatMap(scripts);
    const undeclared = undeclaredScans(everything, rdr);
    ok(undeclared.length === 0, `folder scan without a SCANS entry: ${undeclared}`);
    const bare = Object.keys(SCANS).filter(p => !SCANS[p].length && !Object.values(NO_SCAN).some(v => v.includes(p)));
    ok(bare.length === 0, `empty SCANS entry outside a NO_SCAN group: ${bare}`);
    const own = (f: string, ch: string) => selectChanged([f], [ch], () => '', [], x => scanGlobs([x], rdr)).includes(f);
    for (const [f, ch] of [['select-guard', 'mods/ts3agent/src/ZzNew.cs'], ['fix-repro-check', 'mods/ts3fixes/src/ZzNew.cs'], ['repro-wiring-selftest', 'tools/harness/zz-new.ts'], ['verdict', 'tools/harness/fixtures/verdict/zz-new.json']]) ok(own(`tools/harness/${f}.ts`, ch), `${ch} selects ${f}`);
    ok(own('tools/swap-stack-audit.ts', 'mods/ts3agent/src/ZzNew.cs'), 'swap-stack-audit selected by a ts3agent file');
    for (const call of ['readdirSync as ls }', 'await opendir(d)', 'cpSync(a, b)', "git(['grep', 'x'])", 'sh(`git grep x`)']) ok(SCAN_CALL.test(call), `scan call seen: ${call}`);
    const cjs: Record<string, string> = { 'a.ts': "import x from './b.cjs';", 'b.cjs': "const y = require('./c.mjs');", 'c.mjs': '' };
    ok(importClosure('a.ts', p => cjs[p] ?? '').join() === 'a.ts,b.cjs,c.mjs', `cjs/mjs imports: ${importClosure('a.ts', p => cjs[p] ?? '')}`);
    const stale = Object.keys(SCANS).filter(p => !rdr(p) && !p.startsWith('tools/mts-helper/')); // a moved or removed file (mts-helper is not published: INTERNAL in selftest-all.ts)
    ok(stale.length === 0, `SCANS entry for a missing file: ${stale}`);
    const mem: Record<string, string> = { 's.ts': "import { a } from './h.ts';", 'h.ts': "import { b } from './deep/i.ts';", 'deep/i.ts': 'readdirSync(d)', 'u.ts': "await import('./v.ts')", 'v.ts': "git(['ls-tree', ref])" };
    const mr = (p: string) => mem[p] ?? '', tab = { 'deep/i.ts': ['x/src/*.cs'] };
    const msel = (ch: string) => selectChanged(['s.ts', 'u.ts'], [ch], () => '', [], f => scanGlobs([f], mr, tab)).join();
    ok(msel('x/src/New.cs') === 's.ts', `scan through two helpers: ${msel('x/src/New.cs')}`);
    ok(msel('x/src/sub/New.cs') === '' && msel('x/src/New.txt') === '', 'other depth or extension not selected by a scan');
    ok(undeclaredScans(['s.ts', 'u.ts'], mr, tab).join() === 'v.ts', `undeclared: ${undeclaredScans(['s.ts', 'u.ts'], mr, tab)}`);
    // git-based changedFiles in a temp repo
    const g = (...a: string[]) => execFileSync('git', ['-C', tmp, '-c', 'user.email=a@b', '-c', 'user.name=t', ...a], { encoding: 'utf8', windowsHide: true });
    g('init', '-q', '-b', 'main'); writeFileSync(join(tmp, 'a.txt'), '1'); g('add', '.'); g('commit', '-q', '-m', 'one');
    g('checkout', '-q', '-b', 'f'); writeFileSync(join(tmp, 'b.txt'), '2'); g('add', '.'); g('commit', '-q', '-m', 'two');
    writeFileSync(join(tmp, 'a.txt'), '11'); writeFileSync(join(tmp, 'c.txt'), '3');
    const ch = changedFiles(tmp, 'main').sort();
    ok(ch.includes('b.txt') && ch.includes('a.txt') && ch.includes('c.txt'), `changedFiles: ${ch}`);
    g('mv', 'b.txt', 'moved.txt'); g('commit', '-q', '-m', 'mv', '--', 'b.txt', 'moved.txt');
    g('checkout', '--', 'a.txt'); g('mv', 'a.txt', 'a2.txt'); // staged only: the diff against HEAD
    const mv = changedFiles(tmp, 'f~1');
    ok(mv.includes('b.txt') && mv.includes('a.txt'), `a rename lists the old path: ${mv}`);
    ok(sharedDir(tmp) === join(resolve(tmp), 'probe-out', 'selftest') || /probe-out.selftest$/.test(sharedDir(tmp)), `sharedDir ${sharedDir(tmp)}`);
    // two worktrees of one repo (and the main checkout) resolve to the SAME lock dir: lock, heavy slots and single/<name>.json live under it
    g('worktree', 'add', '-q', join(tmp, 'wt1'), '-b', 'w1'); g('worktree', 'add', '-q', join(tmp, 'wt2'), '-b', 'w2');
    const sd = [tmp, join(tmp, 'wt1'), join(tmp, 'wt2')].map(r => resolve(sharedDir(r)).toLowerCase());
    ok(new Set(sd).size === 1, `sharedDir is one path for main + 2 worktrees: ${sd.join(' | ')}`);
    // stamp
    writeStamp(join(tmp, 'st'), { sha: 'abc', branch: 'f', worktree: 'w', mode: 'full', dirty: false, ci: false, pass: 1, fail: 0, timeout: 0, skip: 0, failed: [], durationS: 1, at: 't', selected: 1 });
    ok(JSON.parse(readFileSync(join(tmp, 'st', 'abc.json'), 'utf8')).pass === 1, 'stamp');
    // fail-fast classes + --failed
    ok(unclassified(['tools/a.ts', 'tools/unlisted.ts'], cm).join() === 'tools/unlisted.ts', 'unclassified names the unlisted check');
    ok(unclassified(['tools/a.ts'], cm).length === 0, 'a listed check is not unclassified');
    ok(suggestClass(0, 0) === 'PURE' && suggestClass(2, 0) === 'SLOW' && suggestClass(2, 1) === 'TIMING', 'suggestClass');
    const fz = join(tmp, 'fzd'), h40 = (c: string) => c.repeat(40);
    writeStamp(fz, { sha: h40('a'), branch: 'f', worktree: 'wt1', mode: 'full', dirty: false, ci: false, pass: 1, fail: 2, timeout: 0, skip: 0, failed: ['FAIL tools/x.ts', 'TIMEOUT tools/y.ts'], durationS: 1, at: '2026-12-12T01:00:00Z', selected: 3 });
    writeStamp(fz, { sha: h40('b'), branch: 'f', worktree: 'wt1', mode: 'changed', dirty: false, ci: false, pass: 3, fail: 1, timeout: 0, skip: 0, failed: ['FAIL tools/z.ts'], durationS: 1, at: '2026-12-12T02:00:00Z', selected: 3 });
    writeStamp(fz, { sha: h40('c'), branch: 'f', worktree: 'wt2', mode: 'full', dirty: false, ci: false, pass: 3, fail: 1, timeout: 0, skip: 0, failed: ['FAIL tools/other.ts'], durationS: 1, at: '2026-12-12T03:00:00Z', selected: 3 });
    writeFileSync(join(fz, 'not-a-stamp.json'), '{}');
    writeFileSync(join(fz, 'tree.json'), JSON.stringify({ worktree: 'wt1', failed: ['FAIL tools/tree.ts'], at: '2026-12-12T09:00:00Z' }));   // a tree stamp (name is not a commit sha) is never read
    ok(lastFailed(fz, 'wt1')?.names.join() === 'tools/z.ts', `newest stamp of this worktree wins: ${lastFailed(fz, 'wt1')?.names}`);
    writeStamp(fz, { sha: h40('d'), branch: 'f', worktree: 'wt1', mode: 'changed', dirty: false, ci: false, pass: 1, fail: 0, timeout: 0, skip: 0, failed: [], durationS: 1, at: '2026-12-12T04:00:00Z', selected: 1 });
    ok(lastFailed(fz, 'wt1')?.names.length === 0 && lastFailed(fz, 'nowhere') === undefined && lastFailed(join(tmp, 'none'), 'wt1') === undefined, 'a later clean stamp = nothing failed; no stamp = undefined');
    // docs/1015 N1 + F1 on a real git fixture: the stamp tree ignores untracked files, keeps staged and modified ones; carry base search
    {
      const gr = mkdtempSync(join(tmpdir(), 'selftest-lock-carry-')), G = (...a: string[]) => execFileSync('git', ['-C', gr, '-c', 'user.name=t', '-c', 'user.email=t@t', '-c', 'commit.gpgsign=false', ...a], { encoding: 'utf8', windowsHide: true }).trim();
      try {
        G('init', '-q'); writeFileSync(join(gr, 'a.txt'), 'a1'); G('add', 'a.txt'); G('commit', '-qm', 'c1');
        const t1 = G('rev-parse', 'HEAD^{tree}'), c1 = G('rev-parse', 'HEAD');
        ok(workTree(gr).tree === t1, 'clean working copy: stamp tree = HEAD tree');
        writeFileSync(join(gr, 'scratch.log'), 'x');
        const wu = workTree(gr);
        ok(wu.tree === t1 && wu.untracked.join() === 'scratch.log', `an untracked file stays out of the tree and is listed: ${wu.untracked}`);
        writeFileSync(join(gr, 'b.txt'), 'b'); G('add', 'b.txt'); writeFileSync(join(gr, 'a.txt'), 'a2');
        const ws = workTree(gr); G('commit', '-qam', 'c2');
        ok(ws.tree === G('rev-parse', 'HEAD^{tree}'), 'staged new file + modified tracked file = the tree that gets committed');
        const sd = join(gr, 'stamps'); mkdirSync(sd);
        ok(findCarryBase(gr, sd, false) === undefined, 'no stamp: no carry base');
        writeFileSync(join(sd, `${t1}.json`), JSON.stringify({ pass: 5, fail: 0, timing: 'deferred' }));
        ok(findCarryBase(gr, sd, false)?.sha === c1 && findCarryBase(gr, sd, true) === undefined, 'nearest stamped ancestor; a deferred stamp cannot seed a TIMING run');
        writeFileSync(join(sd, `${t1}.json`), JSON.stringify({ pass: 5, fail: 1, timing: 'run' }));
        ok(findCarryBase(gr, sd, false) === undefined, 'a red stamp is no carry base');
      } finally { rmSync(gr, { recursive: true, force: true }); }
    }
    ok(treeMoved('t1', 't2') && !treeMoved('t1', 't1') && !treeMoved('', 't2'), 'treeMoved: a different end tree voids the stamp; no start tree (no git) = not checked');
    ok(carryable({ pass: 3, fail: 0, timing: 'run' }, true) && carryable({ pass: 3, timing: 'deferred' }, false), 'carryable: green full stamps');
    ok(![{ pass: 3, partial: true }, { pass: 3, timeout: 1 }, { pass: 3, unlisted: 1 }, { pass: 3, pureViolations: 1 }, { pass: 0 }, undefined].some(s => carryable(s, false)), 'carryable: partial / timeout / unlisted / pure violation / empty refused');
    ok(carryable({ pass: 3, carryDepth: 2 }, false) && !carryable({ pass: 3, carryDepth: 3 }, false), 'carryable: a third carry in a row is the last one');
    ok(carryRefusal(['tools/selftest-inputs.json']).length === 0, 'carryRefusal: a retraced tools/selftest-inputs.json does not force full TIMING (entries validate themselves)');
    ok(carryRefusal(['docs/x.md', 'tools/selftest-pure.txt', 'tools/harness/gate-check.ts']).join() === 'tools/selftest-pure.txt,tools/harness/gate-check.ts' && carryRefusal(['tools/a.ts']).length === 0, 'carry refused only on the selftest machinery');
    ok(carrySelect(['tools/t.ts', 'tools/u.ts'], ['docs/named-in-src.md'], () => "'docs/named-in-src.md'", f => ({ inputs: [f], traced: f === 'tools/t.ts' })).join() === 'tools/u.ts', 'carrySelect: a traced check is not picked by a path its source names, an untraced one is');
    {
      const plans: Record<string, { never?: string; inputs: string[] }> = {
        'tools/a.ts': { inputs: ['tools/a.ts', 'docs'] }, 'tools/b.ts': { inputs: ['tools/b.ts', 'tools/lib.ts'] },
        'tools/c.ts': { never: 'bare import x in tools/c.ts', inputs: [] }, 'tools/d.ts': { never: 'clock in tools/d.ts:3 Date.now', inputs: ['tools/d.ts'] } };
      const files = Object.keys(plans), sel = (ch: string[]) => carrySelect(files, ch, () => '', f => plans[f]).join();
      ok(sel(['docs/x.md']) === 'tools/a.ts,tools/c.ts', `docs change: the check naming docs/ and the unlistable one rerun: ${sel(['docs/x.md'])}`);
      ok(sel(['tools/lib.ts']) === 'tools/b.ts,tools/c.ts', `an import changed: its importer reruns: ${sel(['tools/lib.ts'])}`);
      ok(sel(['tools/d.ts']) === 'tools/c.ts,tools/d.ts' && sel(['README.md']) === 'tools/c.ts', 'a clock check reruns when its own input changed, carries otherwise');
      // scoped TIMING: a changed file's TIMING check runs, an unreached one carries; no ancestor or a machinery diff = every TIMING check runs
      const pick = (ch: string[]) => (fs: string[]) => carrySelect(fs, ch, () => '', f => plans[f]), tc = timingCarry(['tools/b.ts', 'tools/d.ts'], { sha: 'c0ffee' }, ['tools/d.ts'], pick(['tools/d.ts']));
      ok(tc?.from === 'c0ffee' && tc.carried.join() === 'tools/b.ts', `scoped TIMING: changed d runs, b carried: ${JSON.stringify(tc)}`);
      ok(timingCarry(['tools/b.ts'], undefined, ['tools/b.ts'], pick([])) === undefined, 'scoped TIMING: no ancestor with TIMING run = full TIMING');
      ok(timingCarry(['tools/b.ts'], { sha: 'c0ffee' }, ['tools/selftest-lock.ts'], pick(['tools/selftest-lock.ts'])) === undefined, 'scoped TIMING: machinery diff = full TIMING');
    }
  };
  run().then(() => { for (const d of [tmp, tmp2]) rmSync(d, { recursive: true, force: true }); console.log('selftest-lock self-check ok'); }, e => { console.error(e); process.exit(1); });
}
if (process.argv[1] && import.meta.filename === resolve(process.argv[1]) && process.argv.includes('--self-check')) selfCheck();
