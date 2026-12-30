// queue.ts module-level rewind wiring (docs/370 §220.3a, docs/270 §61), which queue.ts --self-check does not reach: queue.ts --dry-run passes.
//   (1) the fold smoke queue as committed: its rewindAt "Final" jobs load a save, so they run outside rewind groups ("rewind": false);
//       the two careers jobs share one group (1 of 4 jobs start from a rewind), no "not grouped" line
//   (2) the same queue without "rewind": false: rewindBlock still keeps the Final jobs out ("the repro loads a save in-session": a held
//       snapshot keeps the save's file handles, bp-desimsave-save 2026-12-11). Safety wins over the shared Final reload (Rodney 2026-12-12):
//       a snapshot is never reused across a load_save, rewindAt "Final" or not (kills: dropping the load_save rule)
//   (3) a menu group whose third member goes to the menu after the cut: the reload guard prints "not grouped" for it (kills: removing the guard)
// A Final marker never has a reload after it (the reloading load_save step carries it): asserted over repros.json below.
//   node tools/harness/queue-wiring-selftest.ts --self-check
import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { promisify } from 'node:util';
// mutant: ["rule copy keeps rewind:false", "for (const j of ruleQ.jobs) delete j.rewind;", ""]
// mutant: ["audit exit never 2", "assert.equal(await exitOf({ TS3_AUDIT_EXIT: undefined }), 2", "assert.equal(await exitOf({ TS3_AUDIT_EXIT: undefined }), 0"]
// mutant: ["lone group kept", "j.id !== 'sv-careers-settle-keep'", "true"]
// mutant: ["third member stays in the world", "'clouded-native-defer-sv']", "'nraas-roles-sv-control']"]

const here = dirname(fileURLToPath(import.meta.url));
const smoke = join(here, 'queues', 'archive', 'fold-smoke-1211.json');
// --no-preflight: the builds a queue pins (game-copy/) exist only on a test machine; this checks the wiring, not the pins
const dry = async (file: string): Promise<string[]> => {
  const { stdout } = await promisify(execFile)(process.execPath, [join(here, 'queue.ts'), file, '--dry-run', '--no-preflight'], { maxBuffer: 64 << 20, timeout: 200000, env: { ...process.env, TS3_AUDIT_EXIT: '0' } });
  return stdout.split('\n').filter(l => /rewind: not grouped|rewind auto: |start: fresh \(no rewind: /.test(l));
};
if (process.argv[2] !== '--self-check') { console.error('usage: node tools/harness/queue-wiring-selftest.ts --self-check'); process.exit(2); }
const repros = JSON.parse(readFileSync(join(here, 'repros.json'), 'utf8')) as { id: string; steps?: any[] }[];
const RELOAD = /^(main_menu|load_world|load_save|picker_play|travel_\w+)$/;
for (const r of repros) {
  const m = (r.steps ?? []).findIndex(s => s?.snapshot === 'Final');
  if (m >= 0) assert.equal((r.steps ?? []).slice(m + 1).some(s => RELOAD.test(s?.cmd ?? '') && !s.soft), false, `${r.id}: a reload after the Final marker needs the rewindAt exemption tested`);
}
const q = JSON.parse(readFileSync(smoke, 'utf8'));
const finals = q.jobs.filter((j: any) => j.rewindAt === 'Final');
assert.ok(finals.length >= 2, 'the smoke queue has rewindAt Final jobs');
assert.ok(finals.every((j: any) => j.rewind === false), 'the Final jobs load a save: committed with "rewind": false (outside rewind groups)');
const loadsSave = (j: any) => (repros.find(r => r.id === j.run.repro)?.steps ?? []).some(s => s?.cmd === 'load_save');
assert.ok(finals.every(loadsSave), 'every Final job loads a save in-session');
const ruleQ = JSON.parse(JSON.stringify(q));
for (const j of ruleQ.jobs) delete j.rewind;
const base = q.jobs.find((j: any) => j.id === 'sv-careers-park-all');
const reloadQ = { ...q, jobs: ['rewind-s1-smoke-sv', 'rewind-s2-smoke-sv', 'clouded-native-defer-sv'].map(r => ({ ...base, id: `g-${r}`, run: { repro: r }, foldGroup: undefined, soloRepro: undefined })) };
const dir = mkdtempSync(join(tmpdir(), 'qwire-'));
try {
  const w = (n: string, o: unknown) => { const f = join(dir, n); writeFileSync(f, JSON.stringify(o)); return f; };
  const [asIs, rule, reload] = await Promise.all([dry(smoke), dry(w('rule.json', ruleQ)), dry(w('reload.json', reloadQ))]);
  assert.deepEqual(asIs.filter(l => l.includes('not grouped')), [], 'committed: no job reloads with a snapshot held');
  assert.ok(asIs.some(l => /rewind auto: 1 of 4 jobs start from a rewind \(1 groups\)/.test(l)), 'committed: only the careers pair shares a group');
  assert.equal(asIs.filter(l => /no rewind: rewind: false/.test(l)).length, finals.length, 'committed: the Final jobs start fresh by "rewind": false');
  assert.ok(rule.some(l => /rewind auto: 1 of 4 jobs start from a rewind \(1 groups\)/.test(l)), 'mutation: without "rewind": false the Final jobs still never join a group');
  assert.equal(rule.filter(l => /no rewind: the repro loads a save in-session/.test(l)).length, finals.length, 'mutation: rewindBlock keeps every load_save repro out of rewind groups (rewindAt "Final" too)');
  assert.deepEqual(reload.filter(l => l.includes('not grouped')).map(l => l.split(':')[0].replace(/^[\d:]+ /, '')), ['g-clouded-native-defer-sv'], 'mutation: a grouped job that reloads with a snapshot held runs fresh (not grouped)');
  assert.ok(reload.some(l => /rewind auto: 1 of 3 jobs start from a rewind \(1 groups\)/.test(l)), 'mutation: the two members that stay in the world keep their group');
  // a group left with one member is dropped: no "1 groups" left over
  const lone = w('lone.json', { ...q, jobs: q.jobs.filter((j: any) => j.id !== 'sv-careers-settle-keep') });
  assert.ok((await dry(lone)).some(l => /rewind auto: 0 of 3 jobs start from a rewind \(0 groups\)/.test(l)), 'mutation: a group left with a single member is dropped');
  // the dry-run's audit exit (queue.ts, test-audit.ts at write): a queue without "rewind" is a violation (after the rule promotion date) = exit 2, unless TS3_AUDIT_EXIT=0
  const { rewind: _r, ...noRewind } = q; const bad = w('bad-pin.json', noRewind);
  const exitOf = (env: Record<string, string | undefined>) => promisify(execFile)(process.execPath, [join(here, 'queue.ts'), bad, '--dry-run', '--no-preflight'], { maxBuffer: 64 << 20, timeout: 200000, env: { ...process.env, TS3_AUDIT_NOW_MS: String(Date.parse('2027-01-01')), ...env } }).then(() => 0, (e: any) => e.code as number);
  assert.equal(await exitOf({ TS3_AUDIT_EXIT: undefined }), 2, 'mutation: an audit violation fails the dry-run');
  assert.equal(await exitOf({ TS3_AUDIT_EXIT: '0' }), 0, 'mutation: TS3_AUDIT_EXIT=0 keeps the dry-run exit 0');
  // a pin that is not there: only --dry-run --no-preflight goes on (CI has no game-copy); --only reaches the audit, so a left-out job's missing save is not reported
  const noPin = join(dir, 'no-pin.json'); writeFileSync(noPin, JSON.stringify({ ...q, jobs: q.jobs.map((j: any, i: number) => i ? j : { ...j, asi: 'game-copy/no-such.asi' }) }));
  const noSave = join(dir, 'no-save.json'); writeFileSync(noSave, JSON.stringify({ ...q, jobs: q.jobs.map((j: any, i: number) => i ? j : { ...j, save: 'Gone-wiring' }) }));
  const plan = (f: string, ...a: string[]) => promisify(execFile)(process.execPath, [join(here, 'queue.ts'), f, '--dry-run', ...a], { maxBuffer: 64 << 20, timeout: 200000, env: { ...process.env, TS3_AUDIT_EXIT: '0', TS3_AUDIT_SAVES: dir } }).then(r => ({ code: 0, out: r.stdout + r.stderr }), (e: any) => ({ code: e.code as number, out: `${e.stdout}${e.stderr}` }));
  const [waived, refused, left] = await Promise.all([plan(noPin, '--no-preflight'), plan(noPin), plan(noSave, '--no-preflight', '--only', q.jobs[1].id)]);
  assert.equal(waived.code, 0, 'mutation: --dry-run --no-preflight plans without the pin'); assert.match(waived.out, /asi missing: game-copy\/no-such\.asi/);
  assert.equal(refused.code, 2, 'mutation: --dry-run alone refuses a missing pin'); assert.match(refused.out, /queue refused before touching the game/);
  assert.equal(left.code, 0, left.out.slice(-500)); assert.ok(!left.out.includes('save Gone-wiring'), 'mutation: the audit skips the jobs --only leaves out');
} finally { rmSync(dir, { recursive: true, force: true }); }
console.log('queue-wiring-selftest ok (load_save repros never group, reload guard fires)');
