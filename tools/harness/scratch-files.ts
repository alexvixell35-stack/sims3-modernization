// Harness scratch files a repro wrote and must remove (repro.ts local step "delete_scratch"): a scratch save
// <user>\Saves\<name>.sims3 (+ .backup) whose name starts with "Repro-" (never a Baseline save), and the Boundless Atlas
// placement sidecars <user>\ts3native\atlas\*.place.jsonl(.tmp). Nothing else can be named.
//   node tools/harness/scratch-files.ts --self-test
import { createHash } from 'node:crypto';
import { cpSync, existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

export function scratchTargets(user: string, args: { saves?: string[]; placement?: boolean }, list: (dir: string) => string[] = d => existsSync(d) ? readdirSync(d) : []): string[] {
  const out: string[] = [];
  for (const n of args.saves ?? []) {
    if (!/^Repro-[A-Za-z0-9-]+$/.test(n)) throw new Error(`delete_scratch: ${n} is no Repro-* scratch save name`);
    for (const f of [`${n}.sims3`, `${n}.sims3.backup`]) out.push(join(user, 'Saves', f));
    // the save guard's full copies (savewrite.cpp SwKeepCopy): <name>.sims3.keep-<date>-<time>, of this name only
    for (const f of list(join(user, 'Saves'))) if (f.startsWith(`${n}.sims3.keep-`) && /\.keep-\d{8}-\d{6}$/.test(f)) out.push(join(user, 'Saves', f));
  }
  if (args.placement) {
    const dir = join(user, 'ts3native', 'atlas');
    for (const f of list(dir)) if (/^[0-9a-f]{16}(-[0-9a-f]{8})?\.place\.jsonl(\.tmp)?$/.test(f)) out.push(join(dir, f));
  }
  return out;
}

// removes what exists; the line lists what went
export function deleteScratch(user: string, args: { saves?: string[]; placement?: boolean }): string {
  const gone: string[] = [];
  for (const p of scratchTargets(user, args)) if (existsSync(p)) { rmSync(p, { recursive: true, force: true }); gone.push(p.slice(user.length + 1)); }
  return `deleted ${gone.length}${gone.length ? ': ' + gone.join(', ') : ''}`;
}

// "no_save" {save}: a first step of a job that must never write over an earlier file of this Repro-* name
export function noSave(user: string, args: { save?: string }): string {
  if (scratchTargets(user, { saves: [args.save ?? ''] }).some(p => existsSync(p))) throw new Error(`no_save: ${args.save}.sims3 already exists in Saves, move it away first`);
  return `free: ${args.save}`;
}

// Saves a run claimed (its no_save passed, so nothing of that name existed): a run that fails or is killed leaves none in Saves.
// The claim list is a file, so a killed runner (no exit handler) is covered by the sweep at the next repro / queue start and end.
const claimsFile = (user: string) => join(user, 'ts3native', 'repro-claimed-saves.json');
const claims = (user: string): { save: string; pid: number }[] => { try { return JSON.parse(readFileSync(claimsFile(user), 'utf8')); } catch { return []; } };
function writeClaims(user: string, list: { save: string; pid: number }[]): void {
  mkdirSync(join(user, 'ts3native'), { recursive: true });
  writeFileSync(claimsFile(user), JSON.stringify(list));
}
export function claimSave(user: string, save: string, pid = process.pid): void {
  scratchTargets(user, { saves: [save] }); // Repro-* only
  writeClaims(user, [...claims(user).filter(c => c.save !== save), { save, pid }]);
}
// this run's exit: 0 = its own steps decided what stays; else delete, and keep the claim (the game may still be writing the save)
export function exitClaimed(user: string, code: number, pid = process.pid): string {
  const list = claims(user), mine = list.filter(c => c.pid === pid);
  if (!mine.length) return '';
  if (code) return deleteScratch(user, { saves: mine.map(c => c.save) });
  writeClaims(user, list.filter(c => c.pid !== pid));
  return '';
}
const alivePid = (pid: number) => { try { process.kill(pid, 0); return true; } catch (e: any) { return e.code === 'EPERM'; } };
// claims of runs that are gone
export function sweepClaimed(user: string, alive: (pid: number) => boolean = alivePid, del = deleteScratch): string {
  const list = claims(user), dead = list.filter(c => !alive(c.pid));
  if (!dead.length) return '';
  let line: string; // a locked save folder must not end the caller's finish steps; the claim stays for the next sweep
  try { line = del(user, { saves: dead.map(c => c.save) }); } catch (e) { return `claimed saves not deleted, the next start retries: ${e}`; }
  writeClaims(user, list.filter(c => !dead.includes(c)));
  return `claimed saves of an earlier run: ${line}`;
}

// "stage_save" {from, save}: a kept save folder under game-copy copied to Saves/<save>.sims3 (a Repro-* name); never over an existing one
export function stageSave(user: string, gameCopy: string, args: { from?: string; save?: string }): string {
  if (!/^evidence-[\w-]+\/[\w-]+\.sims3$/.test(args.from ?? '')) throw new Error(`stage_save: ${args.from} is no game-copy evidence save`);
  const to = scratchTargets(user, { saves: [args.save ?? ''] })[0], from = join(gameCopy, args.from!);
  if (!existsSync(from)) throw new Error(`stage_save: ${args.from} missing`);
  if (existsSync(to)) throw new Error(`stage_save: ${args.save} already exists`);
  cpSync(from, to, { recursive: true });
  return `staged ${args.save}`;
}

// "keep_save" {save}: the save just asked for was really written (EA refuses a save while a dialog is up, the agent still answers
// "saving"): a Repro-* folder with an .nhd over 1 MB, written after sinceMs; then a copy with sha256.txt under outDir. Throws = hollow.
// mutant: ["a save folder that was not written counts", "if (!existsSync(dir)) throw new Error(`hollow: keep_save", "if (false) throw new Error(`hollow: keep_save"]
// mutant: ["a small .nhd counts", "x.st.size > 1e6 && x.st.mtimeMs >= sinceMs", "x.st.size > 0 && x.st.mtimeMs >= sinceMs"]
// mutant: ["an .nhd of an older save counts", "x.st.size > 1e6 && x.st.mtimeMs >= sinceMs", "x.st.size > 1e6"]
// mutant: ["a save without an .nhd counts", "if (!nhd.length) throw", "if (false) throw"]
// mutant: ["the checksums are not written", "writeFileSync(join(to, 'sha256.txt')", "writeFileSync(join(to, 'sha256.tx')"]
export function keepSave(user: string, outDir: string, args: { save?: string }, sinceMs: number, now = new Date()): string {
  const [dir, backup] = scratchTargets(user, { saves: [args.save ?? ''] });
  if (!existsSync(dir)) throw new Error(`hollow: keep_save: ${args.save}.sims3 was not written`);
  const files = readdirSync(dir).map(f => ({ f, st: statSync(join(dir, f)) })).filter(x => x.st.isFile());
  const nhd = files.filter(x => /\.nhd$/i.test(x.f) && x.st.size > 1e6 && x.st.mtimeMs >= sinceMs);
  if (!nhd.length) throw new Error(`hollow: keep_save: ${args.save}.sims3 has no new .nhd over 1 MB (${files.length} files)`);
  const to = join(outDir, `${now.toISOString().replace(/[-:]/g, '').slice(0, 15)}-${args.save}`);
  mkdirSync(to, { recursive: true });
  cpSync(dir, join(to, `${args.save}.sims3`), { recursive: true });
  if (existsSync(backup)) cpSync(backup, join(to, `${args.save}.sims3.backup`), { recursive: true });
  const sums = files.map(x => `${createHash('sha256').update(readFileSync(join(to, `${args.save}.sims3`, x.f))).digest('hex')}  ${x.st.size}  ${x.st.mtime.toISOString()}  ${x.f}`);
  writeFileSync(join(to, 'sha256.txt'), sums.join('\n') + '\n');
  return `kept ${args.save}.sims3 files=${files.length} bytes=${files.reduce((n, x) => n + x.st.size, 0)} nhd=${nhd.map(x => x.f).join(',')}`;
}

if (process.argv[2] === '--self-test') {
  const assert = await import('node:assert/strict');
  const U = 'U';
  const ls = () => ['0123456789abcdef-89abcdef.place.jsonl', '0123456789abcdef.place.jsonl.tmp', '0123456789abcdef.seed.jsonl', 'x.place.jsonl'];
  assert.deepEqual(scratchTargets(U, { saves: ['Repro-AtlasPark-1126'] }, ls), [join(U, 'Saves', 'Repro-AtlasPark-1126.sims3'), join(U, 'Saves', 'Repro-AtlasPark-1126.sims3.backup')]);
  const keep = 'Repro-A.sims3.keep-20261222-101112';
  assert.deepEqual(scratchTargets(U, { saves: ['Repro-A'] }, () => [keep, 'Repro-AB.sims3.keep-20261222-101112', 'Baseline-SV.sims3.keep-20261222-101112', 'Repro-A.sims3.keep-mine']).slice(2), [join(U, 'Saves', keep)]);
  assert.deepEqual(scratchTargets(U, { placement: true }, ls), [join(U, 'ts3native', 'atlas', '0123456789abcdef-89abcdef.place.jsonl'), join(U, 'ts3native', 'atlas', '0123456789abcdef.place.jsonl.tmp')]);
  assert.throws(() => scratchTargets(U, { saves: ['Baseline-SV'] }, ls), /no Repro-\*/);
  assert.equal(noSave(U, { save: 'Repro-Nope-1226' }), 'free: Repro-Nope-1226');
  assert.throws(() => noSave(U, {}), /no Repro-\*/);
  const t = mkdtempSync(join(tmpdir(), 'nosave-')); mkdirSync(join(t, 'Saves', 'Repro-Old.sims3'), { recursive: true });
  assert.throws(() => noSave(t, { save: 'Repro-Old' }), /already exists/); rmSync(t, { recursive: true, force: true });
  assert.throws(() => scratchTargets(U, { saves: ['Repro-..\\x'] }, ls), /no Repro-\*/);
  for (const a of [{ from: '../x.sims3', save: 'Repro-x' }, { from: 'evidence-1/x.sims3', save: 'Baseline-x' }, { from: 'evidence-1/x.sims3', save: 'Repro-x' }]) assert.throws(() => stageSave(U, U, a), /no game-copy|no Repro|missing/);
  const T = mkdtempSync(join(tmpdir(), 'keep-save-')), sv = join(T, 'Saves', 'Repro-k.sims3'), t0 = Date.now() - 5000;
  try {
    assert.throws(() => keepSave(T, join(T, 'out'), { save: 'Repro-k' }, t0), /hollow: .*not written/);
    mkdirSync(sv, { recursive: true }); writeFileSync(join(sv, 'a.nhd'), 'x');
    assert.throws(() => keepSave(T, join(T, 'out'), { save: 'Repro-k' }, t0), /hollow: .*no new/, 'too small');
    writeFileSync(join(sv, 'a.nhd'), Buffer.alloc(1000001));
    assert.throws(() => keepSave(T, join(T, 'out'), { save: 'Repro-k' }, Date.now() + 60000), /hollow: .*no new/, 'old file');
    assert.match(keepSave(T, join(T, 'out'), { save: 'Repro-k' }, t0), /^kept Repro-k\.sims3 files=1 bytes=1000001 nhd=a\.nhd$/);
    const k = readdirSync(join(T, 'out'))[0];
    assert.ok(existsSync(join(T, 'out', k, 'Repro-k.sims3', 'a.nhd'))); assert.match(readFileSync(join(T, 'out', k, 'sha256.txt'), 'utf8'), /^[0-9a-f]{64}  1000001  .*  a\.nhd\n$/);
    assert.throws(() => keepSave(T, join(T, 'out'), { save: 'Baseline-SV' }, t0), /no Repro-\*/);
  } finally { rmSync(T, { recursive: true, force: true }); }
  const C = mkdtempSync(join(tmpdir(), 'claim-')), at = (n: string) => join(C, 'Saves', n);
  const make = (n: string) => mkdirSync(at(n), { recursive: true });
  try {
    make('Repro-Old.sims3.backup');
    assert.throws(() => noSave(C, { save: 'Repro-Old' }), /already exists/, 'a lone backup is an earlier save too');
    make('Repro-Theirs.sims3');
    // step failure: the runner's exit deletes what it claimed, nothing else
    claimSave(C, 'Repro-Mine', 1); make('Repro-Mine.sims3'); make('Repro-Mine.sims3.backup');
    assert.match(exitClaimed(C, 1, 1), /^deleted 2: /);
    assert.ok(!existsSync(at('Repro-Mine.sims3')) && existsSync(at('Repro-Theirs.sims3')) && existsSync(at('Repro-Old.sims3.backup')));
    // timeout / kill: no exit handler; the save that lands later goes at the next sweep, once the runner is gone
    make('Repro-Mine.sims3');
    const locked = () => { throw new Error('EPERM'); };
    assert.match(sweepClaimed(C, () => false, locked), /not deleted.*EPERM/, 'a locked save folder is logged, not thrown');
    assert.equal(sweepClaimed(C, () => true), '', 'a running runner keeps its saves');
    assert.match(sweepClaimed(C, () => false), /deleted 1: /);
    assert.ok(!existsSync(at('Repro-Mine.sims3')) && existsSync(at('Repro-Theirs.sims3')));
    // success drops the claim
    claimSave(C, 'Repro-Kept', 2); make('Repro-Kept.sims3');
    assert.equal(exitClaimed(C, 0, 2), '');
    assert.equal(sweepClaimed(C, () => false), '');
    assert.ok(existsSync(at('Repro-Kept.sims3')));
    assert.throws(() => claimSave(C, 'Baseline-SV', 1), /no Repro-\*/);
    // the wiring in the runners, by text: they cannot run without a game
    const src = (f: string) => readFileSync(join(import.meta.dirname, f), 'utf8').replace(/\r\n/g, '\n');
    const q = src('queue.ts'), r = src('repro.ts');
    assert.match(q, /\n  \{ const l = sweepClaimed\(USER\); if \(l\) log\(l\); \}/, 'queue start sweeps');
    assert.match(q, /\nif \(!values\['dry-run'\] && !gameRunning\(\)\) \{ const l = sweepClaimed\(USER\);/, 'queue end sweeps only with no game running, and closes none');
    assert.match(r, /const swept = sweepClaimed\(USER\);/, 'repro start sweeps');
    assert.match(r, /process\.on\('exit', code => \{ try \{ const l = exitClaimed\(USER, code\);/, 'repro exit deletes its claims');
    assert.match(r, /noSave\(USER, args \?\? \{\}\); claimSave\(USER, /, 'a save is claimed only after its no_save passed');
  } finally { rmSync(C, { recursive: true, force: true }); }
  console.log('scratch-files selftest: PASS');
}
