// docs/1014 item 4: shared helpers of `fold-queue.ts --apply` and `queue-merge.ts --apply`. The result is always a NEW queue file:
// a path that exists (a queued, running or finished queue) is never opened for writing; the name gets -2, -3, ... instead.
//   node tools/harness/apply-queue.ts --self-check [--mutants]
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';

// the first of <stem>.json, <stem>-2.json, ... that does not exist; stem has no extension
export function freshPath(stem: string, taken: (p: string) => boolean = existsSync): string {
  let p = `${stem}.json`;
  for (let i = 2; taken(p); i++) p = `${stem}-${i}.json`;
  return p;
}
// create-only write: throws EEXIST when the file is there (a race with another writer included)
export const writeNew = (path: string, text: string): void => writeFileSync(path, text, { flag: 'wx' });

// append the repros whose id is not in the file yet; an id that is there with other content is a refusal, an identical one is skipped
export function appendRepros(file: string, add: { id: string }[]): string[] {
  const list = JSON.parse(readFileSync(file, 'utf8')) as { id: string }[], added: string[] = [];
  for (const r of add) {
    const had = list.find(x => x.id === r.id);
    if (had) { if (JSON.stringify(had) !== JSON.stringify(r)) throw new Error(`repro ${r.id} is in ${file} with other content; rename the fold group or fix by hand`); continue; }
    list.push(r); added.push(r.id);
  }
  if (added.length) writeFileSync(file, JSON.stringify(list, null, 2) + '\n');
  return added;
}

// the dry-run of the new file (the only call of the queue runner an agent may make); run is injectable for the self-check
export type Run = (args: string[]) => { status: number | null; out: string };
// TS3_APPLY_NO_DRYRUN=1 (the self-check of the two tools only): skip the real dry-run
const real: Run = args => { if (process.env.TS3_APPLY_NO_DRYRUN) return { status: 0, out: 'dry-run skipped' }; const r = spawnSync(process.execPath, args, { encoding: 'utf8', windowsHide: true, timeout: 300000 }); return { status: r.status, out: (r.stdout ?? '') + (r.stderr ?? '') }; };
export function dryRun(path: string, run: Run = real): { ok: boolean; tail: string } {
  const r = run([join(import.meta.dirname, 'queue.ts'), resolve(path), '--dry-run']);
  return { ok: r.status === 0, tail: r.out.trim().split('\n').slice(-6).join('\n') };
}
// one reporting step for both tools: dry-run the new file, print its path, exit code 0 only when the dry-run passed
export function finish(path: string, log: (s: string) => void = console.log, run: Run = real): number {
  const d = dryRun(path, run);
  log(`dry-run ${d.ok ? 'ok' : 'FAILED'}: ${d.tail.split('\n').slice(-3).join(' | ')}`);
  log(`new queue file: ${resolve(path)}${d.ok ? '' : ' (kept for inspection; nothing was run)'}`);
  return d.ok ? 0 : 1;
}

function selfCheck() {
  const dir = mkdtempSync(join(tmpdir(), 'applyq-'));
  try {
    const stem = join(dir, 'q-fold');
    assert.equal(freshPath(stem), `${stem}.json`, 'free name kept');
    writeNew(`${stem}.json`, 'old');
    assert.equal(freshPath(stem), `${stem}-2.json`, 'existing name -> -2');
    writeNew(`${stem}-2.json`, 'x'); assert.equal(freshPath(stem), `${stem}-3.json`, '-2 taken -> -3');
    assert.throws(() => writeNew(`${stem}.json`, 'new'), /EEXIST/, 'create-only');
    assert.equal(readFileSync(`${stem}.json`, 'utf8'), 'old', 'existing file untouched');
    const rf = join(dir, 'repros.json'); writeFileSync(rf, JSON.stringify([{ id: 'a', steps: [1] }]));
    assert.deepEqual(appendRepros(rf, [{ id: 'a', steps: [1] } as any, { id: 'b', steps: [] } as any]), ['b'], 'identical skipped, new added');
    assert.deepEqual(JSON.parse(readFileSync(rf, 'utf8')).map((r: any) => r.id), ['a', 'b']);
    assert.throws(() => appendRepros(rf, [{ id: 'a', steps: [2] } as any]), /other content/, 'conflict refused');
    assert.deepEqual(JSON.parse(readFileSync(rf, 'utf8')).map((r: any) => r.id), ['a', 'b'], 'refusal writes nothing');
    const seen: string[][] = [], ok: Run = a => (seen.push(a), { status: 0, out: 'l1\nDRY RUN OK' }), bad: Run = () => ({ status: 3, out: 'boom' });
    const lines: string[] = [];
    assert.equal(finish(`${stem}.json`, s => lines.push(s), ok), 0); assert.ok(seen[0].includes('--dry-run') && /queue\.ts$/.test(seen[0][0]), 'queue runner <path> --dry-run');
    assert.match(lines[0], /^dry-run ok: .*DRY RUN OK$/); assert.match(lines[1], /^new queue file: .*q-fold\.json$/);
    const l2: string[] = []; assert.equal(finish(`${stem}.json`, s => l2.push(s), bad), 1); assert.match(l2[0], /^dry-run FAILED: boom/); assert.match(l2[1], /nothing was run/);
    // the two tools end to end: new file, existing queue untouched, second apply -2, input files unchanged
    const env = { ...process.env, TS3_APPLY_NO_DRYRUN: '1' }, H = import.meta.dirname, sha = (p: string) => readFileSync(p, 'utf8');
    const job = (id: string, r: string) => ({ id, asi: 'x', save: 'menu', run: { profile: { repro: r, minutes: 5 } } });
    const qa = join(dir, 'qa.json'), qb = join(dir, 'qb.json');
    writeFileSync(qa, JSON.stringify({ rewind: 'auto', jobs: [job('a', 'ra'), job('b', 'rb')] })); writeFileSync(qb, JSON.stringify({ rewind: 'auto', jobs: [job('c', 'rc')] }));
    const m1 = spawnSync(process.execPath, [join(H, 'queue-merge.ts'), qa, qb, '--apply'], { encoding: 'utf8', env, windowsHide: true });
    assert.equal(m1.status, 0, m1.stdout + m1.stderr); assert.match(m1.stdout, /new queue file: .*qa-merged\.json/);
    const first = sha(join(dir, 'qa-merged.json')); assert.ok(JSON.parse(first).jobs.length >= 1);
    const m2 = spawnSync(process.execPath, [join(H, 'queue-merge.ts'), qa, qb, '--apply'], { encoding: 'utf8', env, windowsHide: true });
    assert.match(m2.stdout, /qa-merged-2\.json/); assert.equal(sha(join(dir, 'qa-merged.json')), first, 'the first result was not touched'); assert.ok(sha(qa).includes('"a"') && !sha(qa).includes('merged'), 'input untouched');
    const reproFile = join(dir, 'repros2.json'), step = (f: string) => [{ cmd: 'load_world', args: { file: f } }, { cmd: 'picker_play' }, { cmd: 'reflect_call', args: { path: 'C', args: ['status'] } }, { cmd: 'main_menu' }, { cmd: 'load_world', args: { file: f } }, { cmd: 'picker_play' }, { cmd: 'reflect_call', args: { path: 'C', args: [`own-${f}`] } }];
    writeFileSync(reproFile, JSON.stringify([{ id: 'ra', save: 'menu', steps: step('IP.world') }, { id: 'rb', save: 'menu', steps: step('IP.world') }]));
    const qf = join(dir, 'qf.json'); const fjob = (id: string, r: string) => ({ id, asi: 'x', save: 'menu', run: { repro: r }, logRequire: [`need ${id}`], timeoutMin: 20 });   // fold reads run.repro: two jobs of one world really fold into one group
    writeFileSync(qf, JSON.stringify({ rewind: 'auto', jobs: [fjob('a', 'ra'), fjob('b', 'rb')] }));
    const before = sha(reproFile);
    const f1 = spawnSync(process.execPath, [join(H, 'fold-queue.ts'), qf, '--repros', reproFile, '--apply'], { encoding: 'utf8', env, windowsHide: true });
    assert.equal(f1.status, 0, f1.stdout + f1.stderr); assert.match(f1.stdout, /new queue file: .*qf-fold\.json/);
    const f2 = spawnSync(process.execPath, [join(H, 'fold-queue.ts'), qf, '--repros', reproFile, '--apply'], { encoding: 'utf8', env, windowsHide: true });
    { const fq = JSON.parse(sha(join(dir, 'qf-fold.json'))), rl = JSON.parse(sha(reproFile)).map((r: any) => r.id); assert.ok(fq.jobs.some((j: any) => j.foldGroup), 'the two jobs of one world fold into a group'); assert.ok(rl.length > JSON.parse(before).length && fq.jobs.every((j: any) => rl.includes(j.run.repro)), `the folded repros are appended to the repros file: ${rl}`); }
    assert.match(f2.stdout, /qf-fold-2\.json/); assert.ok(JSON.parse(sha(reproFile)).length >= JSON.parse(before).length, 'repros only grow');
    assert.ok(sha(qf).includes('"a"') && !sha(qf).includes('foldGroup'), 'input queue untouched');
    console.log('apply-queue self-check ok');
  } finally { rmSync(dir, { recursive: true, force: true }); }
}
// markers for gate-check --run-mutants (same as MUTANTS below; keep both in step)
// mutant: ["no suffix when the file exists","for (let i = 2; taken(p); i++)","for (let i = 2; false; i++)"]
// mutant: ["write overwrites","{ flag: 'wx' }","{ flag: 'w' }"]
// mutant: ["conflicting repro overwritten","if (JSON.stringify(had) !== JSON.stringify(r)) throw","if (false) throw"]
// mutant: ["repro appended twice","if (had) {","if (false) {"]
// mutant: ["failed dry-run exits 0","return d.ok ? 0 : 1;","return 0;"]
// mutant: ["dry-run flag dropped","resolve(path), '--dry-run'","resolve(path)"]
// ---- mutants ----
const MUTANTS: [string, string, string][] = [
  ['no suffix when the file exists', 'for (let i = 2; taken(p); i++)', 'for (let i = 2; false; i++)'],
  ['write overwrites', "{ flag: 'wx' }", "{ flag: 'w' }"],
  ['conflicting repro overwritten', 'if (JSON.stringify(had) !== JSON.stringify(r)) throw', 'if (false) throw'],
  ['repro appended twice', 'if (had) {', 'if (false) {'],
  ['failed dry-run exits 0', 'return d.ok ? 0 : 1;', 'return 0;'],
  ['dry-run flag dropped', "resolve(path), '--dry-run'", 'resolve(path)'],
];
function mutants() {
  const me = import.meta.filename, text = readFileSync(me, 'utf8'), cut = text.indexOf('\n// ---- mutants ----'), head = text.slice(0, cut);
  let bad = 0;
  MUTANTS.forEach(([name, from, to], i) => {
    if (!head.includes(from)) { console.log(`MUTANT ${i + 1} NOT APPLIED (text moved): ${name}`); bad++; return; }
    const f = join(import.meta.dirname, `.mut-applyq-${i + 1}.ts`);
    writeFileSync(f, head.replace(from, () => to) + text.slice(cut));
    const r = spawnSync(process.execPath, [f, '--self-check'], { stdio: 'pipe', windowsHide: true }); rmSync(f, { force: true });
    if (r.status === 0) { console.log(`mutant ${i + 1} (${name}) SURVIVED`); bad++; }
  });
  console.log(`apply-queue mutants: ${MUTANTS.length - bad} of ${MUTANTS.length} killed`); if (bad) process.exit(1);
}
if (import.meta.main) {
  const a = process.argv.slice(2);
  if (a.includes('--self-check')) { selfCheck(); if (a.includes('--mutants')) mutants(); } else console.error('usage: apply-queue.ts --self-check [--mutants]');
}
