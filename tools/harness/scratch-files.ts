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
  console.log('scratch-files selftest: PASS');
}
