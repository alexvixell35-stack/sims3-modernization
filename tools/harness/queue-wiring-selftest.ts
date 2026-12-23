// queue.ts module-level rewind wiring (docs/370 §220.3a), which queue.ts --self-check does not reach: two --dry-run passes over the fold smoke queue.
//   (1) as committed: its rewindAt "Final" jobs reload on purpose, so no "not grouped" line
//   (2) with rewindAt dropped: the same grouped jobs reload with a snapshot held, so both print "not grouped" (kills: removing the reload guard)
// The `rewindAt !== 'Final'` exemption is equivalent for every repro in repros.json: the Final marker sits on the reloading load_save step, so no reload
// follows its cut. The invariant is asserted below; the exemption only guards a future Final repro that reloads after its marker.
//   node tools/harness/queue-wiring-selftest.ts --self-check
import assert from 'node:assert/strict';
import { execFile } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { promisify } from 'node:util';
// mutant: ["Final jobs keep rewindAt", "for (const j of q.jobs) delete j.rewindAt;", ""]
// mutant: ["audit exit never 2", "assert.equal(await exitOf({ TS3_AUDIT_EXIT: undefined }), 2", "assert.equal(await exitOf({ TS3_AUDIT_EXIT: undefined }), 0"]
// mutant: ["lone group kept", "j.id !== 'sv-careers-settle-keep'", "true"]

const here = dirname(fileURLToPath(import.meta.url));
const smoke = join(here, 'queues', 'fold-smoke-1211.json');
// --no-preflight: the builds a queue pins (game-copy/) exist only on a test machine; this checks the wiring, not the pins
const dry = async (file: string): Promise<string[]> => {
  const { stdout } = await promisify(execFile)(process.execPath, [join(here, 'queue.ts'), file, '--dry-run', '--no-preflight'], { maxBuffer: 64 << 20, timeout: 200000, env: { ...process.env, TS3_AUDIT_EXIT: '0' } });
  return stdout.split('\n').filter(l => /rewind: not grouped|rewind auto: /.test(l));
};
if (process.argv[2] !== '--self-check') { console.error('usage: node tools/harness/queue-wiring-selftest.ts --self-check'); process.exit(2); }
const repros = JSON.parse(readFileSync(join(here, 'repros.json'), 'utf8')) as { id: string; steps?: any[] }[];
const RELOAD = /^(main_menu|load_world|load_save|picker_play|travel_\w+)$/;
for (const r of repros) {
  const m = (r.steps ?? []).findIndex(s => s?.snapshot === 'Final');
  if (m >= 0) assert.equal((r.steps ?? []).slice(m + 1).some(s => RELOAD.test(s?.cmd ?? '') && !s.soft), false, `${r.id}: a reload after the Final marker needs the rewindAt exemption tested`);
}
const q = JSON.parse(readFileSync(smoke, 'utf8'));
const finals = q.jobs.filter((j: any) => j.rewindAt === 'Final').map((j: any) => j.id);
assert.ok(finals.length >= 2, 'the smoke queue has rewindAt Final jobs');
for (const j of q.jobs) delete j.rewindAt;
const dir = mkdtempSync(join(tmpdir(), 'qwire-'));
try {
  const plain = join(dir, 'no-final.json');
  writeFileSync(plain, JSON.stringify(q));
  const [asIs, dropped] = await Promise.all([dry(smoke), dry(plain)]);
  assert.deepEqual(asIs.filter(l => l.includes('not grouped')), [], 'mutation: rewindAt Final jobs are exempt from the reload guard');
  assert.ok(dropped.some(l => /rewind auto: 1 of 4 jobs/.test(l)), 'mutation: the jobs that reload leave their group (1 of 4 start from a rewind)');
  // a group left with one member (the others reload and leave) is dropped: no "1 groups" left over
  const lone = join(dir, 'lone.json'); writeFileSync(lone, JSON.stringify({ ...q, jobs: q.jobs.filter((j: any) => j.id !== 'sv-careers-settle-keep') }));
  assert.ok((await dry(lone)).some(l => /rewind auto: 0 of 3 jobs start from a rewind \(0 groups\)/.test(l)), 'mutation: a group left with a single member is dropped');
  // the dry-run's audit exit (queue.ts, test-audit.ts at write): a queue without "rewind" is a violation (after the rule promotion date) = exit 2, unless TS3_AUDIT_EXIT=0
  const bad = join(dir, 'bad-pin.json'); { const { rewind: _r, ...noRewind } = q; writeFileSync(bad, JSON.stringify(noRewind)); }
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
  assert.deepEqual(dropped.filter(l => l.includes('not grouped')).map(l => l.split(':')[0].replace(/^[\d:]+ /, '')).sort(), [...finals].sort(), 'mutation: grouped jobs that reload with a snapshot held run fresh (not grouped)');
} finally { rmSync(dir, { recursive: true, force: true }); }
console.log('queue-wiring-selftest ok (Final exempt, reload guard fires)');
