// docs/1015 gap 10, rule 86: a job's save must exist when its queue is written and when a chain starts (Baseline-Rivervue.sims3
// vanished; only the full dry run said so, and the job ended N/A). Looked up in Saves and in the harness store that
// player-baseline.ts stages from. Jobs the spec leaves out (--only / --from, AuditQueue.skip) are not checked; a save that an
// earlier job of the chain writes counts as there. baselineGone(): the Baseline-* list that cleanup.ts gate checks.
//   node tools/harness/audit/input-exists.ts --self-check
import assert from 'node:assert/strict';
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { MAIN_ROOT } from '../hold.ts';
import { SAVE_STORE, USER } from '../player-baseline.ts';
import { envFor, finding, reproIds } from './env.ts';
import type { AuditCtx, AuditQueue, Finding } from './types.ts';
// mutant: ["missing save not reported", "if (has(save)", "if (true || has(save)"]
// mutant: ["--only ignored", "if (q.skip?.includes(j.id)) continue;", ""]
// mutant: ["earlier writer ignored", "|| wrote.some(w => w(save))", ""]
// mutant: ["repro save not read", "?? R.get(j.run?.repro)?.save", ""]
// mutant: ["queue worktree repros ignored", "own = reprosOf(q);", "own = repros;"]
// mutant: ["broken lane repros silent", "out.push(finding('input-exists', 'violation', q.name, own, { now }))", "void own"]
// mutant: ["menu looked up", "s === undefined || /^menu$|\\.world$/i.test(s)", "s === undefined"]
// mutant: ["vanished baseline not reported", "known.filter(n => !now.includes(n))", "[]"]
// mutant: ["vanished baseline forgotten", "[...new Set([...known, ...now])]", "now"]
// mutant: ["audit() dead", "if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];", "return [];"]
// mutant: ["chain start not checked", "ctx.moment !== 'write' && ctx.moment !== 'start'", "ctx.moment !== 'write'"]

export const rules = [{ id: 'input-exists', n: 86, moments: 'write,start', source: 'docs/1015 gap 10' }];
type Repros = Map<string, { id: string; steps: any[]; save?: string }>;
export const saveDirs = () => process.env.TS3_AUDIT_SAVES ? [process.env.TS3_AUDIT_SAVES] : [join(USER, 'Saves'), SAVE_STORE]; // env: test-only
const bare = (s: string) => s.replace(/\.sims3$/i, '');

// the saves a job may write: names in its run block (age, saveReload, matrix and script args) and its repros' save_game steps
const writes = (j: any, repros: Repros) => {
  const text = JSON.stringify([j.run, reproIds(j).flatMap(id => repros.get(id)?.steps ?? []).filter(s => s?.cmd === 'save_game')]), age = j.run?.age ? String(j.run.age.save ?? j.id) : undefined;
  return (save: string) => text.includes(bare(save)) || (!!age && save.startsWith(age));
};
export function check(queues: AuditQueue[], repros: Repros, has: (save: string) => boolean, now: Date, reprosOf: (q: AuditQueue) => Repros | string = () => repros): Finding[] {
  const out: Finding[] = [], wrote: ((s: string) => boolean)[] = [];
  for (const q of queues) {
    const miss = new Map<string, string[]>(), own = reprosOf(q); // the queue's own worktree; a string: why its repros.json cannot be read
    if (typeof own === 'string') out.push(finding('input-exists', 'violation', q.name, own, { now }));
    const R: Repros = typeof own === 'string' ? new Map() : own;
    for (const j of (Array.isArray(q.json) ? q.json : q.json?.jobs ?? []) as any[]) {
      if (q.skip?.includes(j.id)) continue;
      const s: string | undefined = j.save ?? R.get(j.run?.repro)?.save, save = s ?? '';
      if (!(s === undefined || /^menu$|\.world$/i.test(s)))
        if (has(save) || wrote.some(w => w(save))) { /* there, or written before this job runs */ } else miss.set(bare(save), [...(miss.get(bare(save)) ?? []), j.id]);
      wrote.push(writes(j, R));
    }
    for (const [save, ids] of miss) out.push(finding('input-exists', 'violation', q.name, `save ${save} of job(s) ${ids.join(', ')} is in neither Saves nor game-copy/harness-saves | do: copy ${save}.sims3 into game-copy/harness-saves, or leave the job(s) out: ${q.name}.json?--only=<the other ids>`, { now }));
  }
  return out;
}
// only repros.json is read from a lane worktree (--repo= in the spec): builds.json and the ledger stay ctx.repo's for every rule
export function laneRepros(repo: string): Repros | string {
  const f = join(repo, 'tools', 'harness', 'repros.json');
  try { return new Map((JSON.parse(readFileSync(f, 'utf8')) as any[]).map(r => [r.id, r])); }
  catch (e) { return `cannot read ${f}, saves of this queue are not checked: ${String(e).slice(0, 120)}`; }
}
export function audit(ctx: AuditCtx): Finding[] {
  if (ctx.moment !== 'write' && ctx.moment !== 'start') return [];
  const dirs = saveDirs().filter(d => existsSync(d));
  if (!dirs.length) return []; // no game saves on this machine (CI)
  const env = envFor(ctx);
  return check(ctx.queues, env.repros, s => dirs.some(d => existsSync(join(d, `${bare(s)}.sims3`))), env.now, q => q.repo ? laneRepros(q.repo) : env.repros);
}

// every Baseline-* save ever seen on this machine, kept in `file`; returns the ones that are gone (and adds the new ones)
export const BASELINE_LIST = join(MAIN_ROOT, 'game-copy', 'baseline-saves.json');
export function baselineGone(dirs = saveDirs(), file = BASELINE_LIST): string[] {
  const now = [...new Set(dirs.flatMap(d => existsSync(d) ? readdirSync(d) : []).filter(n => /^Baseline-.*\.sims3$/i.test(n)))].sort();
  const known: string[] = existsSync(file) ? JSON.parse(readFileSync(file, 'utf8')) : [];
  const all = [...new Set([...known, ...now])].sort();
  if (all.length > known.length) writeFileSync(file, JSON.stringify(all, null, 1) + '\n');
  return known.filter(n => !now.includes(n));
}

if (process.argv.includes('--self-check') && /input-exists\.ts$/.test(process.argv[1] ?? '')) {
  const at = new Date('2027-01-01T00:00:00Z'), R: Repros = new Map([['rs', { id: 'rs', save: 'Gone', steps: [] }], ['mk', { id: 'mk', steps: [{ cmd: 'save_game', args: { name: 'Made' } }] }]]);
  const Q = (jobs: any[], skip?: string[]): AuditQueue => ({ name: 'q', path: 'q.json', json: { jobs }, skip });
  const C = (...qs: AuditQueue[]) => check(qs, R, s => bare(s) === 'Have', at);
  const gone = { id: 'rv', save: 'Gone', run: { repro: 'x' } }, have = { id: 'ok', save: 'Have.sims3', run: { repro: 'x' } };
  assert.deepEqual(C(Q([have])), []);
  const f = C(Q([have, gone, { ...gone, id: 'rv2' }]));
  assert.equal(f.length, 1, 'one line per save'); assert.equal(f[0].kind, 'violation'); assert.match(f[0].msg, /^save Gone of job\(s\) rv, rv2 is in neither .* \| do: copy Gone\.sims3 .*--only=/);
  assert.deepEqual(C(Q([have, gone], ['rv'])), [], 'a job the spec leaves out never blocks');
  assert.equal(C(Q([{ id: 'a', run: { repro: 'rs' } }])).length, 1, 'save of the repro');
  assert.deepEqual(C(Q([{ id: 'm', save: 'menu', run: { repro: 'x' } }, { id: 'w', save: 'A.world', run: {} }, { id: 'n', run: { menuMemory: true } }])), [], 'menu, .world, no save');
  const made = { id: 'l', save: 'Made', run: { repro: 'x' } }, aged = { id: 'l2', save: 'old-day3', run: { repro: 'x' } };
  assert.deepEqual(C(Q([{ id: 'mk1', save: 'menu', run: { repro: 'mk' } }]), Q([made])), [], 'an earlier queue of the chain saves it');
  assert.equal(C(Q([made, { id: 'mk1', save: 'menu', run: { repro: 'mk' } }])).length, 1, 'a later job does not help');
  assert.equal(C(Q([{ id: 'mk1', save: 'menu', run: { repro: 'mk' } }, made], ['mk1'])).length, 1, 'a left-out job writes nothing');
  assert.deepEqual(C(Q([{ id: 'old', save: 'Have', run: { age: { days: 3 } } }, aged])), [], 'age checkpoint of an earlier job');
  const d = mkdtempSync(join(tmpdir(), 'input-exists-'));
  try {
    const a = join(d, 'a'), b = join(d, 'b'), file = join(d, 'l.json');
    for (const n of ['Baseline-BP.sims3', 'Baseline-BP.sims3.backup', 'Mine.sims3']) mkdirSync(join(a, n), { recursive: true });
    mkdirSync(join(b, 'Baseline-RV.sims3'), { recursive: true });
    assert.deepEqual(baselineGone([a, b], file), []); assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), ['Baseline-BP.sims3', 'Baseline-RV.sims3']);
    rmSync(join(b, 'Baseline-RV.sims3'), { recursive: true }); for (const n of ['Baseline-New.sims3', 'Baseline-New2.sims3']) mkdirSync(join(a, n)); // two new for one gone: the list is written again and must keep the gone one
    assert.deepEqual(baselineGone([a, b], file), ['Baseline-RV.sims3']); assert.deepEqual(baselineGone([a, b], file), ['Baseline-RV.sims3'], 'said until it is back or taken off the list');
    process.env.TS3_AUDIT_SAVES = a;
    mkdirSync(join(d, 'docs', 'data'), { recursive: true }); writeFileSync(join(d, 'docs', 'data', 'builds.json'), '{}');
    for (const moment of ['write', 'start'] as const) assert.deepEqual(audit({ moment, repo: d, base: 'master', queues: [Q([gone, { id: 'bp', save: 'Baseline-BP', run: {} }])] }).map(x => /of job\(s\) (.*?) is in/.exec(x.msg)?.[1]), ['rv'], `audit() at ${moment} looks in the save folders`);
    assert.equal(audit({ moment: 'gate', repo: d, base: 'master', queues: [Q([gone])] }).length, 0, 'write and start only');
    // a chain queue of a lane worktree: its save_game repro is only in that tree's repros.json
    const lane = join(d, 'lane'), bad = join(d, 'bad'), { queueOf } = await import('../test-audit.ts');
    for (const t of [lane, bad]) mkdirSync(join(t, 'tools', 'harness'), { recursive: true });
    writeFileSync(join(lane, 'tools', 'harness', 'repros.json'), JSON.stringify([...R.values()])); writeFileSync(join(bad, 'tools', 'harness', 'repros.json'), '<<<<<<< conflict');
    const laneQ = (name: string, tree: string, jobs: any[]) => { writeFileSync(join(d, `${name}.json`), JSON.stringify({ jobs })); return queueOf(`${join(d, `${name}.json`)}?--repo=${tree}`); };
    const made2 = [{ id: 'mk1', save: 'menu', run: { repro: 'mk' } }, { id: 'l', save: 'Made', run: {} }, gone];
    const got = (...queues: AuditQueue[]) => audit({ moment: 'start', repo: d, base: 'master', queues }).map(x => `${x.queue} ${/^save (\S+) of/.exec(x.msg)?.[1] ?? x.msg.split(' ').slice(0, 2).join(' ')}`);
    assert.deepEqual(got(laneQ('lq', lane, made2)), ['lq Gone'], 'lane repros count, a really missing save is still refused');
    for (const t of [bad, join(d, 'nope')]) assert.deepEqual(got(laneQ('bq', t, [{ id: 'bp', save: 'Baseline-BP', run: {} }]), laneQ('lq', lane, made2)), ['bq cannot read', 'lq Gone'], 'an unreadable lane repros.json refuses its queue only');
    // builds.json and the ledger are never the lane's: a fix row only on main still flags a lane queue
    const m = join(d, 'main'), { run } = await import('../test-audit.ts'), pins = await import('./pins.ts');
    for (const t of [m, lane]) mkdirSync(join(t, 'docs', 'data'), { recursive: true });
    const g = (...a: string[]) => execFileSync('git', ['-c', 'user.name=t', '-c', 'user.email=t@t', '-c', 'core.hooksPath=none', '-c', 'commit.gpgsign=false', ...a], { cwd: m, encoding: 'utf8', windowsHide: true }).trim();
    g('init', '-q'); g('commit', '-q', '--allow-empty', '-m', 'build'); const built = g('rev-parse', 'HEAD'); g('commit', '-q', '--allow-empty', '-m', 'fix'); const fix = g('rev-parse', 'HEAD');
    for (const t of [m, lane]) writeFileSync(join(t, 'docs', 'data', 'builds.json'), JSON.stringify({ builds: [{ name: 'ts3fixes.package.s1', commit: built }] }));
    writeFileSync(join(m, 'docs', 'data', 'fix-ledger.jsonl'), JSON.stringify({ at: '2026-12-01T00:00:00', branch: 'b', commit: fix, kind: 'fix', scope: 'all' }) + '\n');
    const pinned = await run({ moment: 'start', repo: m, base: 'HEAD', queues: [laneQ('pq', lane, [{ id: 'a', fixesPackage: 'game-copy/ts3fixes.package.s1' }])] }, [{ file: 'pins.ts', audit: pins.audit, rules: pins.rules }]);
    assert.ok(pinned.some(x => x.rule === 'fix-missing' && x.queue === 'pq'), 'a fix row only on main flags a lane queue');
    delete process.env.TS3_AUDIT_SAVES;
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('input-exists self-check ok');
}
