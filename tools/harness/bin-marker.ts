// The Bin files a queue swaps, restored by the NEXT start when the queue was killed before its own end restore.
// The marker lives in Bin (shared by every checkout); the originals go to a folder of this run alone, so no later run
// (a smoke child included, it shares bin-before) can overwrite the only copy.
import { createHash } from 'node:crypto';
import fs from 'node:fs';
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, renameSync, rmSync, writeFileSync } from 'node:fs';
import { syncBuiltinESMExports } from 'node:module';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';

export const BIN_FILES = ['ts3native.asi', 'ts3native.ini', 'Sims3Performance.ini', 'dxvk.conf']; // Default.ini has its own .queue-bak
const MARKER = 'bin-restore.queue.json';
type Proc = { pid: number; start?: unknown };
type Mark = { pid: number; start: string; dir: string; orig: Record<string, string>; test: Record<string, string[]> };

// Windows: a scanner or indexer can hold a file for a moment; one failed call must not lose a restore
function retry<T>(f: () => T): T {
  for (let i = 1; ; i++) {
    try { return f(); } catch (e) {
      if (i === 6 || !['EPERM', 'EBUSY', 'EACCES'].includes((e as NodeJS.ErrnoException).code ?? '')) throw e;
      Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, 50 * i);
    }
  }
}
const sha = (d: Buffer | string) => createHash('sha256').update(d).digest('hex');
const shaOf = (p: string) => (existsSync(p) ? sha(retry(() => readFileSync(p))) : '');
const read = (bin: string): Mark | null => (existsSync(join(bin, MARKER)) ? JSON.parse(retry(() => readFileSync(join(bin, MARKER), 'utf8'))) : null);
function save(bin: string, m: Mark) { writeFileSync(join(bin, MARKER + '.tmp'), JSON.stringify(m)); retry(() => renameSync(join(bin, MARKER + '.tmp'), join(bin, MARKER))); }
// pid AND process start time: a reused pid is not the owner
const alive = (m: Mark, procs: Proc[]) => procs.some(p => p.pid === m.pid && String(p.start) === m.start);

/** a marker whose queue is gone: recover() will act on it */
export function binStale(bin: string, procs: Proc[]): boolean {
  if (!existsSync(join(bin, MARKER))) return false;
  try { return !alive(read(bin)!, procs); } catch { return true; }
}

/** Put a dead queue's originals back. false = a copy failed: marker kept, the caller must not go on. */
export function binRecover(bin: string, procs: Proc[], log: (s: string) => void): boolean {
  if (!binStale(bin, procs)) return true;
  let m: Mark;
  const setAside = () => retry(() => renameSync(join(bin, MARKER), join(bin, `${MARKER}.unrestored-${Date.now()}`)));
  try { m = read(bin)!; } catch (e) {
    if (!(e instanceof SyntaxError)) { log(`RESTORE FAILED: cannot read Bin/${MARKER}, kept for the next start: ${e}`); return false; } // locked is not damaged
    log(`WARNING: unreadable Bin/${MARKER} set aside, nothing restored: ${e}`); setAside(); return true;
  }
  let left = 0;
  for (const [f, want] of Object.entries(m.orig)) {
    const to = join(bin, f), from = join(m.dir, f), now = shaOf(to);
    if (now === want) continue;
    if (now && !m.test[f]?.includes(now)) { log(`WARNING: Bin/${f} is neither the killed queue's test file nor the original (changed by hand?): left as is; original in ${from}`); left++; continue; }
    if (shaOf(from) !== want) { log(`WARNING: Bin/${f} not restored: backup ${from} is missing or changed; check Bin/${f} by hand`); left++; continue; }
    try {
      retry(() => copyFileSync(from, to + '.restore-tmp')); retry(() => renameSync(to + '.restore-tmp', to)); // never a half file in place
      if (shaOf(to) !== want) throw new Error('read-back differs');
    } catch (e) { log(`RESTORE FAILED: Bin/${f} from ${from}: ${e}`); return false; }
    log(`restored Bin/${f} from ${from} (an earlier queue did not finish its restore)`);
  }
  if (left) setAside(); else { rmSync(join(bin, MARKER)); rmSync(m.dir, { recursive: true, force: true }); }
  return true;
}

/** Before the first swap. `test` = hashes a job may leave that no binNote() sees (cycle.ts installs the source build). */
export function binHold(bin: string, store: string, pid: number, procs: Proc[], test: string[] = []): void {
  if (existsSync(join(bin, MARKER))) return; // a live owner's (smoke child): its originals stay the originals
  const start = String(procs.find(p => p.pid === pid)?.start);
  const m: Mark = { pid, start, dir: join(store, `${pid}-${Date.now()}`), orig: {}, test: {} };
  mkdirSync(m.dir, { recursive: true });
  for (const f of BIN_FILES) if (existsSync(join(bin, f))) {
    copyFileSync(join(bin, f), join(m.dir, f)); m.orig[f] = shaOf(join(m.dir, f)); m.test[f] = f === 'ts3native.asi' ? test.map(shaOf).filter(Boolean) : [];
  }
  save(bin, m);
}

/** Write-ahead: the hash of what is about to go into Bin, so a kill mid-job still knows it as ours. */
export function binNote(bin: string, f: string, data: Buffer | string): void {
  const m = read(bin); if (!m?.test[f]) return;
  const h = sha(data); if (!m.test[f].includes(h)) { m.test[f].push(h); save(bin, m); }
}

/** After the end restore: drop the marker and its copies only when every file is the original again. */
export function binDone(bin: string, pid: number): void {
  const m = read(bin);
  if (!m || m.pid !== pid || Object.entries(m.orig).some(([f, h]) => shaOf(join(bin, f)) !== h)) return;
  rmSync(join(bin, MARKER)); rmSync(m.dir, { recursive: true, force: true });
}

export function selfCheck(): void {
  const logs: string[] = [];
  const ok = (c: unknown, s: string) => { if (!c) throw new Error(`bin-marker self-check: ${s} ${logs.join(" | ")}`); };
  const root = mkdtempSync(join(tmpdir(), 'bin-marker-')), owner = [{ pid: 7, start: 'a' }];
  try {
    let n = 0;
    const fresh = () => { // a queue that held Bin and installed its test pair
      const bin = join(root, `${++n}`, 'Bin'), store = join(dirname(bin), 'orig');
      mkdirSync(bin, { recursive: true });
      for (const f of ['ts3native.asi', 'ts3native.ini']) writeFileSync(join(bin, f), `orig ${f}`);
      binHold(bin, store, 7, owner);
      for (const f of ['ts3native.asi', 'ts3native.ini']) { binNote(bin, f, `test ${f}`); writeFileSync(join(bin, f), `test ${f}`); }
      return { bin, dir: read(bin)!.dir };
    };
    const get = (bin: string, f: string) => readFileSync(join(bin, f), 'utf8');
    const log = (s: string) => { logs.push(s); };
    const restored = (bin: string) => get(bin, 'ts3native.asi') === 'orig ts3native.asi' && get(bin, 'ts3native.ini') === 'orig ts3native.ini';

    const none = join(root, 'none');
    mkdirSync(none);
    ok(!read(none) && !binStale(none, []) && binRecover(none, [], log) && !logs.length, 'no marker');
    binDone(none, 7); binNote(none, 'ts3native.ini', 'x'); ok(!existsSync(join(none, MARKER)), 'no marker stays none');
    const w = fresh(), mark = read(w.bin)!;
    ok(mark.pid === 7 && mark.start === 'a' && mark.orig['ts3native.ini'] === sha('orig ts3native.ini') && mark.test['ts3native.ini'].includes(sha('test ts3native.ini')), 'marker read back');
    writeFileSync(join(w.bin, MARKER), '{"pid":'); ok(binStale(w.bin, owner) && binRecover(w.bin, owner, log), 'damaged marker goes on');
    ok(!existsSync(join(w.bin, MARKER)) && readdirSync(w.bin).some(f => f.startsWith(`${MARKER}.unrestored-`)) && get(w.bin, 'ts3native.ini') === 'test ts3native.ini' && existsSync(w.dir) && /unreadable/.test(logs.join()), 'damaged marker set aside, nothing restored');
    let t = fresh(); binRecover(t.bin, [], log); ok(restored(t.bin) && !read(t.bin) && !existsSync(t.dir), 'killed after swap');
    t = fresh(); writeFileSync(join(t.bin, 'ts3native.asi'), 'orig ts3native.asi'); binRecover(t.bin, [], log); ok(restored(t.bin), 'killed during restore');
    t = fresh(); binRecover(t.bin, owner, log); binHold(t.bin, root, 8, owner); binDone(t.bin, 8);
    ok(get(t.bin, 'ts3native.asi') === 'test ts3native.asi' && read(t.bin)?.pid === 7, 'live owner untouched');
    binRecover(t.bin, [{ pid: 7, start: 'b' }], log); ok(restored(t.bin), 'reused pid is not the owner');
    t = fresh(); writeFileSync(join(t.bin, 'ts3native.asi'), 'hand'); logs.length = 0; ok(binRecover(t.bin, [], log), 'by hand goes on');
    ok(get(t.bin, 'ts3native.asi') === 'hand' && get(t.bin, 'ts3native.ini') === 'orig ts3native.ini' && existsSync(t.dir) && !read(t.bin) && /WARNING.*by hand/.test(logs.join()), 'changed by hand');
    t = fresh(); rmSync(join(t.dir, 'ts3native.asi')); logs.length = 0; ok(binRecover(t.bin, [], log), 'missing backup goes on');
    ok(get(t.bin, 'ts3native.asi') === 'test ts3native.asi' && /missing or changed/.test(logs.join()), 'missing backup');
    t = fresh(); mkdirSync(join(t.bin, 'ts3native.asi.restore-tmp')); ok(!binRecover(t.bin, [], log) && read(t.bin) && existsSync(t.dir), 'failed copy keeps marker');
    t = fresh(); binDone(t.bin, 7); ok(read(t.bin), 'unrestored end keeps marker');
    for (const f of ['ts3native.asi', 'ts3native.ini']) writeFileSync(join(t.bin, f), `orig ${f}`);
    binDone(t.bin, 7); ok(!read(t.bin) && !existsSync(t.dir), 'complete end clears');

    // a locked file: `times` calls of fs[name] on a path ending in `end` throw EBUSY
    const locked = (name: 'copyFileSync' | 'renameSync' | 'readFileSync', end: string, times: number, run: () => void) => {
      const real = fs[name] as (...a: unknown[]) => unknown;
      const set = (f: unknown) => { (fs as unknown as Record<string, unknown>)[name] = f; syncBuiltinESMExports(); };
      set((...a: unknown[]) => { if (String(a[0]).endsWith(end) && times-- > 0) throw Object.assign(new Error(`EBUSY ${name} ${end}`), { code: 'EBUSY' }); return real(...a); });
      try { run(); } finally { set(real); }
    };
    for (const [name, end] of [['copyFileSync', 'ts3native.asi'], ['renameSync', '.restore-tmp'], ['readFileSync', 'ts3native.asi'], ['readFileSync', MARKER]] as const) {
      t = fresh(); locked(name, end, 2, () => ok(binRecover(t.bin, [], log), `short lock ${name} ${end}`));
      ok(restored(t.bin) && !read(t.bin), `short lock restored ${name} ${end}`);
    }
    for (const [name, end] of [['copyFileSync', 'ts3native.asi'], ['readFileSync', MARKER]] as const) {
      t = fresh(); locked(name, end, Infinity, () => ok(!binRecover(t.bin, [], log), `long lock ${name} stops`));
      ok(read(t.bin) && existsSync(t.dir), `long lock ${name} keeps marker`);
      ok(binRecover(t.bin, [], log) && restored(t.bin), `next start restores after ${name}`);
    }
  } finally { rmSync(root, { recursive: true, force: true }); }
}

if (process.argv.includes('--self-check') && import.meta.filename === resolve(process.argv[1] ?? '')) {
  selfCheck();
  console.log('bin-marker self-check ok');
}
