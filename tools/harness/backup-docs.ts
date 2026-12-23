// The one backup of the user folder before a test (CLAUDE.md "Hard constraints", docs/283 §7). Agents made ad-hoc copies
// (22 GB full copies, duplicate 15 GB Saves copies on C:) and filled the disk on 2026-11-29; queue.ts and apex-run.ts call this.
//   node tools/harness/backup-docs.ts [--full] [--tag <name>] [--root <dir>] [--dry-run]
//   node tools/harness/backup-docs.ts --self-check
// Scoped (default): from Documents\Electronic Arts\The Sims 3 (TS3_USER) only Saves, Mods, CurrentGame.sims3 and the top-level
//   .ini/.xml files. --full: the whole folder (only before a save-path patch test: queue.ts passes it for save-matrix jobs).
// Root: --root, else TS3_BACKUP_ROOT, else D:\Sims3-backup when D: exists, else Documents\Electronic Arts\ts3-save-backups.
// Target: <root>\docs-<yyyymmdd-hhmmss>[-<tag>][-full], written as partial-docs-* and renamed when complete; backup-docs.json in it
//   lists every file (path, size, mtime) and is what cleanup.ts backups/saves read.
// Skip: the newest backup of the same kind has the same file list, sizes and mtimes -> nothing copied ("identical to ...").
// Space: a file unchanged since the newest backup (same path, size, mtime) is a hard link to that backup's copy (no space;
//   same volume as the root by construction); everything else is copied. Never a hard link to a live file: the game rewrites
//   Options.ini and saves in place [inferred], which would change the backup through the link.
// Exit 0 done or skipped, 1 a file could not be read (partial removed), 4 not enough free space on the root's volume.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, linkSync, lstatSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, renameSync, rmSync, statfsSync, statSync, utimesSync, writeFileSync } from 'node:fs';
import { homedir, tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { parseArgs } from 'node:util';

const GB = 1024 ** 3;
const gb = (b: number) => `${(b / GB).toFixed(1)} GB`;
export const MANIFEST = 'backup-docs.json';
export const BACKUP_NAME = /^docs-\d{8}-\d{6}(-[\w.-]+)?$/;
// baseline sets made by hand (D:\Sims3-backup, ts3-save-backups): never rotated
// player-setup: the 12-05 player baseline move-out (moved-20261205-player-setup) and its full backup before it (docs-...-pre-player-setup-1205)
export const BASELINE_BACKUP = /spring-|baseline|pre-fixes|2026-10-11|saves-2026-10-14|test-saves|player-setup/i;
export type Entry = [rel: string, size: number, mtime: number];
export type Manifest = { kind: 'scoped' | 'full'; src: string; created: string; files: Entry[] };

export const userDir = () => process.env.TS3_USER ?? join(homedir(), 'Documents', 'Electronic Arts', 'The Sims 3');
export function defaultRoot(user = userDir()): string {
  if (process.env.TS3_BACKUP_ROOT) return process.env.TS3_BACKUP_ROOT;
  return process.platform === 'win32' && existsSync('D:\\') ? 'D:\\Sims3-backup' : join(dirname(user), 'ts3-save-backups');
}
// every place a backup of ours or a hand-made baseline set lives (rotation and the saves "held by a backup" check read all)
export function backupRoots(user = userDir()): string[] {
  const r = [defaultRoot(user), join(dirname(user), 'ts3-save-backups')];
  if (process.platform === 'win32') r.push('D:\\Sims3-backup');
  return [...new Set(r.map(p => p.replace(/[\\/]+$/, '')))].filter(p => existsSync(p));
}
export function readManifest(dir: string): Manifest | null { try { return JSON.parse(readFileSync(join(dir, MANIFEST), 'utf8')); } catch { return null; } }
// complete backups of ours in a root, newest first
export function listBackups(root: string): { dir: string; m: Manifest }[] {
  let ns: string[] = []; try { ns = readdirSync(root).filter(n => BACKUP_NAME.test(n)); } catch { return []; }
  return ns.map(n => ({ dir: join(root, n), m: readManifest(join(root, n)) })).filter((b): b is { dir: string; m: Manifest } => !!b.m)
    .sort((a, b) => b.m.created.localeCompare(a.m.created));
}

export const scopedTop = (n: string, dir: boolean) => dir ? ['saves', 'mods', 'currentgame.sims3'].includes(n.toLowerCase()) : /\.(ini|xml)$/i.test(n);
// files under the user folder (rel with '/'); junctions/symlinks are not followed and not copied
export function collect(user: string, full: boolean, skipped: string[] = []): Entry[] {
  const out: Entry[] = [];
  const walk = (rel: string) => {
    let es; try { es = readdirSync(join(user, rel), { withFileTypes: true }); } catch { skipped.push(`${rel || '.'} (unreadable dir)`); return; }
    for (const e of es) {
      const r = rel ? `${rel}/${e.name}` : e.name;
      if (!rel && !full && !scopedTop(e.name, e.isDirectory())) continue;
      if (e.isSymbolicLink()) { skipped.push(`${r} (link)`); continue; }
      let st; try { st = lstatSync(join(user, r)); } catch { skipped.push(`${r} (unreadable)`); continue; }
      if (st.isSymbolicLink()) { skipped.push(`${r} (link)`); continue; } // a junction reads as a dir in Dirent on some Node versions
      if (st.isDirectory()) walk(r); else if (st.isFile()) out.push([r, st.size, Math.floor(st.mtimeMs)]);
    }
  };
  walk('');
  return out.sort((a, b) => a[0].localeCompare(b[0]));
}
export const sameFiles = (a: Entry[], b: Entry[]) => a.length === b.length && a.every((e, i) => e[0] === b[i][0] && e[1] === b[i][1] && e[2] === b[i][2]);
const stamp = (d: Date) => `${d.getFullYear()}${String(d.getMonth() + 1).padStart(2, '0')}${String(d.getDate()).padStart(2, '0')}-${[d.getHours(), d.getMinutes(), d.getSeconds()].map(n => String(n).padStart(2, '0')).join('')}`;

export function backup(o: { full: boolean; tag?: string; root: string; user: string; dryRun?: boolean; log: (m: string) => void; now?: Date }): number {
  const kind = o.full ? 'full' : 'scoped', skipped: string[] = [];
  if (!existsSync(o.user)) { o.log(`backup-docs: user folder ${o.user} missing: nothing to back up`); return 0; }
  const files = collect(o.user, o.full, skipped), total = files.reduce((s, e) => s + e[1], 0);
  const prev = listBackups(o.root), same = prev.find(b => b.m.kind === kind);
  if (same && sameFiles(same.m.files, files)) { o.log(`backup-docs: ${kind} skipped: identical to ${same.dir} (${files.length} files, ${gb(total)})`); return 0; }
  // link source: newest backup of any kind with the file unchanged
  const linkFrom = new Map<string, string>();
  for (const b of prev.slice().reverse()) for (const [r, s, m] of b.m.files) linkFrom.set(`${r}\0${s}\0${m}`, join(b.dir, r));
  const toCopy = files.filter(e => !linkFrom.has(e.join('\0'))).reduce((s, e) => s + e[1], 0);
  const tag = o.tag ? `-${o.tag.replace(/[^\w.-]+/g, '-').slice(0, 60)}` : '', name = `docs-${stamp(o.now ?? new Date())}${tag}${o.full ? '-full' : ''}`;
  if (o.dryRun) { o.log(`backup-docs: would back up ${kind} to ${join(o.root, name)}: ${files.length} files, ${gb(total)} (${gb(toCopy)} to copy, rest hard-linked)`); return 0; }
  mkdirSync(o.root, { recursive: true });
  for (const n of readdirSync(o.root)) if (n.startsWith('partial-docs-')) rmSync(join(o.root, n), { recursive: true, force: true }); // killed run
  const s = statfsSync(o.root), free = s.bavail * s.bsize;
  if (free < toCopy + 2 * GB) { o.log(`backup-docs: REFUSED: ${gb(toCopy)} to copy, ${gb(free)} free on ${o.root} (needs 2 GB spare); cleanup.ts backups --apply, or --root elsewhere`); return 4; }
  const part = join(o.root, `partial-${name}`), errs: string[] = [];
  let copied = 0, linked = 0, next = GB;
  for (const e of files) {
    const [r, size, mt] = e, src = join(o.user, r), dst = join(part, r), ls = linkFrom.get(e.join('\0'));
    mkdirSync(dirname(dst), { recursive: true });
    if (ls) try { linkSync(ls, dst); linked += size; continue; } catch { /* other volume or FS without links: copy */ }
    try { copyFileSync(src, dst); utimesSync(dst, new Date(), new Date(mt)); copied += size; } catch (err) { errs.push(`${r}: ${(err as Error).message}`); }
    if (copied >= next) { o.log(`backup-docs: ${gb(copied)} of ${gb(toCopy)} copied`); next += GB; }
  }
  if (errs.length) { rmSync(part, { recursive: true, force: true }); o.log(`backup-docs: FAILED: ${errs.length} file(s) not readable, first: ${errs[0]}; partial removed`); return 1; }
  writeFileSync(join(part, MANIFEST), JSON.stringify({ kind, src: o.user, created: (o.now ?? new Date()).toISOString(), files } satisfies Manifest));
  renameRetry(renameSync, part, join(o.root, name), ms => Atomics.wait(new Int32Array(new SharedArrayBuffer(4)), 0, 0, ms));
  o.log(`backup-docs: ${kind} -> ${join(o.root, name)}: ${files.length} files, ${gb(total)} (${gb(copied)} copied, ${gb(linked)} hard-linked to the previous backup)${skipped.length ? `; not followed: ${skipped.slice(0, 3).join(', ')}${skipped.length > 3 ? ` +${skipped.length - 3}` : ''}` : ''}`);
  return 0;
}

// queue.ts / apex-run.ts start: this script as a child (own PID, 2 h timeout); the last result line for their log
export function backupGate(full: boolean, tag: string): { ok: boolean; line: string } {
  const r = spawnSync(process.execPath, [join(import.meta.dirname, 'backup-docs.ts'), ...(full ? ['--full'] : []), '--tag', tag], { windowsHide: true, encoding: 'utf8', timeout: 7200e3 });
  const line = `${r.stdout ?? ''}${r.stderr ?? ''}`.trim().split(/\r?\n/).filter(l => /^backup-docs: /.test(l) && !/ copied$/.test(l)).pop() ?? `backup-docs exit ${r.status ?? r.signal}`;
  return { ok: r.status === 0, line };
}

// Windows: a scanner or indexer holding the fresh folder makes the rename fail with EPERM/EBUSY for a moment (selftest-all under load, 2026-12-14)
// mutant: ["retry dropped", "if (i >= 9 ||", "if (i >= 0 ||"]
// mutant: ["any error retried", "!/^(EPERM|EBUSY|EACCES)$/.test((err as NodeJS.ErrnoException).code ?? \"\")", "false"]
// mutant: ["never gives up", "if (i >= 9 ||", "if ("]
export function renameRetry(rename: (a: string, b: string) => void, from: string, to: string, sleep: (ms: number) => void): void {
  for (let i = 0; ; i++) { try { rename(from, to); return; } catch (err) { if (i >= 9 || !/^(EPERM|EBUSY|EACCES)$/.test((err as NodeJS.ErrnoException).code ?? "")) throw err; sleep(300); } }
}

function selfCheck(): number {
  const d = mkdtempSync(join(tmpdir(), 'ts3-backup-docs-')), user = join(d, 'The Sims 3'), root = join(d, 'bk'), lines: string[] = [];
  const put = (r: string, t: string) => { mkdirSync(dirname(join(user, r)), { recursive: true }); writeFileSync(join(user, r), t); };
  const run = (full: boolean, now: string) => backup({ full, root, user, log: m => lines.push(m), now: new Date(now) });
  try {
    put('Saves/A.sims3/Meta.data', 'save'); put('Mods/Packages/x.package', 'mod'); put('CurrentGame.sims3/w.nhd', 'cg'); put('Options.ini', 'o');
    put('Sims3Logs.xml', 'l'); put('Thumbnails/t.package', 'big'); put('simCompositorCache.package', 'cache'); put('DCCache/x', 'dc');
    assert.equal(run(false, '2026-11-29T10:00:00'), 0);
    const b1 = listBackups(root); assert.equal(b1.length, 1, 'one backup'); assert.match(b1[0].dir, /docs-20261129-100000$/);
    assert.deepEqual(b1[0].m.files.map(e => e[0]), ['CurrentGame.sims3/w.nhd', 'Mods/Packages/x.package', 'Options.ini', 'Saves/A.sims3/Meta.data', 'Sims3Logs.xml'], 'scoped set only');
    assert.equal(readFileSync(join(b1[0].dir, 'Saves/A.sims3/Meta.data'), 'utf8'), 'save');
    lines.length = 0; assert.equal(run(false, '2026-11-29T11:00:00'), 0); assert.ok(lines.some(l => /scoped skipped: identical to/.test(l)), 'identical -> skipped');
    assert.equal(listBackups(root).length, 1, 'no second copy');
    put('Saves/B.sims3/Meta.data', 'new'); lines.length = 0; assert.equal(run(false, '2026-11-29T12:00:00'), 0);
    const b2 = listBackups(root); assert.equal(b2.length, 2); assert.match(b2[0].dir, /120000$/, 'newest first');
    assert.ok(statSync(join(b2[0].dir, 'Mods/Packages/x.package')).nlink >= 2, 'unchanged file hard-linked to the previous backup');
    assert.equal(statSync(join(user, 'Options.ini')).nlink, 1, 'live file never linked');
    assert.equal(run(true, '2026-11-29T13:00:00'), 0);
    const f = listBackups(root)[0]; assert.equal(f.m.kind, 'full'); assert.match(f.dir, /-full$/); assert.ok(f.m.files.some(e => e[0] === 'Thumbnails/t.package'), 'full has caches');
    lines.length = 0; assert.equal(run(true, '2026-11-29T14:00:00'), 0); assert.ok(lines.some(l => /full skipped: identical/.test(l)), 'full compares with the newest full');
    assert.equal(backup({ full: false, root: join(d, 'nope'), user, dryRun: true, log: m => lines.push(m) }), 0); assert.ok(!existsSync(join(d, 'nope')), 'dry run writes nothing');
    mkdirSync(join(root, 'partial-docs-x')); assert.ok(BACKUP_NAME.test('docs-20261129-100000-q-1129') && !BACKUP_NAME.test('partial-docs-20261129-100000') && !BACKUP_NAME.test('docs-dalexlol-native-1129'));
    assert.ok(['spring-2026-10-17', 'Baseline-BP', 'pre-fixes-2026-10-11', '2026-10-11', 'saves-2026-10-14', 'test-saves', 'baseline-player-1205', 'moved-20261205-player-setup', 'docs-20261205-131323-pre-player-setup-1205'].every(n => BASELINE_BACKUP.test(n)) && !BASELINE_BACKUP.test('docs-20261129-100000'), 'baseline names');
    put('Saves/C.sims3/x', 'c'); assert.equal(run(false, '2026-11-29T15:00:00'), 0); assert.ok(!existsSync(join(root, 'partial-docs-x')), 'stale partial removed');
    assert.ok(scopedTop('saves', true) && scopedTop('Options.ini', false) && !scopedTop('Thumbnails', true) && !scopedTop('x.package', false));
    { const fail = (code: string, n: number) => { let k = 0; return () => { if (k++ < n) throw Object.assign(new Error(code), { code }); }; };
      let slept = 0; const sl = () => { slept++; };
      renameRetry(fail("EPERM", 2), "a", "b", sl); assert.equal(slept, 2, "EPERM twice, then the rename goes through");
      assert.throws(() => renameRetry(fail("ENOENT", 1), "a", "b", sl), /ENOENT/, "another error is not retried"); assert.equal(slept, 2);
      let calls = 0; assert.throws(() => renameRetry(() => { calls++; throw Object.assign(new Error("x"), { code: "EBUSY" }); }, "a", "b", sl), /x/, "gives up"); assert.equal(calls, 10, "ten tries"); }
    console.log('backup-docs self-check: ok');
    return 0;
  } finally { rmSync(d, { recursive: true, force: true }); }
}

if (import.meta.main) {
  const { values: v } = parseArgs({ options: { full: { type: 'boolean' }, tag: { type: 'string' }, root: { type: 'string' }, 'dry-run': { type: 'boolean' }, 'self-check': { type: 'boolean' } } });
  if (v['self-check']) process.exit(selfCheck());
  const user = userDir();
  process.exit(backup({ full: !!v.full, tag: v.tag, root: v.root ?? defaultRoot(user), user, dryRun: v['dry-run'], log: m => console.log(m) }));
}
