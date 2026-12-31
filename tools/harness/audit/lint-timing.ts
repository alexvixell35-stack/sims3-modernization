// Timing-job lint of docs/1011 §2.1, moment write/start: 17 timing jobs run light crash forensics only, 19 perf A/B profiles are
// 10 min, 23 slot spool (`pack`) only for short independent repro checks. Pure over the queue json; prints nothing.
import assert from 'node:assert/strict';
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","{ return ctx.queues.flatMap(q => check(q.name, q.json)); }","{ return []; }"]
import { isTiming, jobsOf } from './lint-util.ts';

export const rules = [
  { id: 'timing-heavy-guard', n: 17, moments: 'write,start', source: 'AGENTS.md (Light crash forensics)' },
  { id: 'ab-minutes', n: 19, moments: 'write,start', source: 'memory profile-run-length' },
  { id: 'pack-scope', n: 23, moments: 'write,start', source: 'memory slot-spool-small-repros-only' },
];

// mutant: ["crash hunt guarded","isTiming(j) && !j.crashHunt","isTiming(j)"]
// mutant: ["10 min boundary","Number(p.minutes) < 10","Number(p.minutes) <= 10"]
// mutant: ["repro cap counted","p.repro || p.repros?.length || ",""]
// mutant: ["pack rewind ignored","if (j.rewind !== undefined && j.rewind !== false) why.push('rewind');",""]
// mutant: ["guards default off","['Guards', 1]","['Guards', 0]"]
// guard switches that count as heavy (hitch-ab.ts toolsOn): [ini key, default when CrashForensics.Enabled=1]
const GUARDS: [string, number][] = [['Guards', 1], ['DrawGuards', 0], ['EffectLog', 0], ['ObjResLog', 0], ['DbIndexLog', 0], ['SceneTreeGuard', 0]];
export const heavyGuards = (ini: Record<string, unknown> | undefined): string[] => {
  const n = (k: string, d = 0) => Number(ini?.[k] ?? d);
  return n('CrashForensics.Enabled') ? GUARDS.filter(([k, d]) => n(`CrashForensics.${k}`, d)).map(([k]) => `CrashForensics.${k}`) : [];
};
const SHORT_OK = /smoke|crash|switch|route-?cost/i; // the run kinds that may be 5 min (memory profile-run-length)
// natural-play A/B profile (no repro loop: those end on an event count, minutes are only a cap)
export const abShort = (j: any): number | null => {
  const p = j?.run?.profile;
  if (!p || !p.ab || p.repro || p.repros?.length || j.crashHunt || SHORT_OK.test(`${j.id ?? ''} ${j.note ?? ''}`)) return null;
  return Number(p.minutes) < 10 ? Number(p.minutes) : null;
};
// why a job must not sit in a slot spool; '' = fine
export const packProblem = (j: any): string => {
  if (!j?.pack) return '';
  const r = j.run ?? {}, why: string[] = [];
  if (isTiming(j)) why.push('timing/A-B profile');
  if (r.profile?.loadWorld || r.profile?.fixedwork || j.ini?.['LoadProf.Enabled']) why.push('load-profile');
  if (j.atlasSet || j.atlasRequires || /atlas/i.test(j.id ?? '')) why.push('Atlas');
  if (/clou/i.test(`${j.id ?? ''} ${j.note ?? ''}`)) why.push('clouded');
  if (r.saveReload || r.matrix || j.saveMatrix || r.worldimage) why.push('save/reload');
  if (j.rewind !== undefined && j.rewind !== false) why.push('rewind');
  return why.join(', ');
};

export function check(queue: string, json: any): Finding[] {
  const out: Finding[] = [];
  for (const j of jobsOf(json)) {
    const id = j?.id ?? '?';
    if (isTiming(j) && !j.crashHunt) {
      const g = heavyGuards(j.ini);
      if (g.length) out.push({ rule: 'timing-heavy-guard', kind: 'violation', queue, msg: `${id}: timing job with heavy crash guard(s) ${g.join(', ')}; timing runs keep CrashForensics.Light=1, heavy guards only in crash reruns and correctness runs (docs/67 §18)` });
    }
    const m = abShort(j);
    if (m !== null) out.push({ rule: 'ab-minutes', kind: 'violation', queue, msg: `${id}: perf A/B profile of ${m} min; perf A/B stays 10 min, 5 min only for smoke, crash, switch and route-cost runs (put smoke|crash|switch|route-cost in the id/note if that is what this is)` });
    const p = packProblem(j);
    if (p) out.push({ rule: 'pack-scope', kind: 'violation', queue, msg: `${id}: pack on a ${p} job; the slot spool is only for short independent repro checks` });
  }
  return out;
}
export function audit(ctx: AuditCtx): Finding[] { return ctx.queues.flatMap(q => check(q.name, q.json)); }

if (process.argv.includes('--self-check') && /lint-timing\.ts$/.test(process.argv[1] ?? '')) {
  const prof = (o: any = {}) => ({ id: 'x', run: { profile: { minutes: 10, ab: 'a', ...o } } });
  assert.deepEqual(heavyGuards({ 'CrashForensics.Enabled': 1 }), ['CrashForensics.Guards']);
  assert.deepEqual(heavyGuards({ 'CrashForensics.Enabled': 1, 'CrashForensics.Guards': 0, 'CrashForensics.DbIndexLog': 1 }), ['CrashForensics.DbIndexLog']);
  assert.deepEqual(heavyGuards({ 'CrashForensics.Light': 1 }), []); assert.deepEqual(heavyGuards(undefined), []);
  assert.equal(check('q', [{ ...prof(), ini: { 'CrashForensics.Enabled': 1 } }]).filter(f => f.rule === 'timing-heavy-guard').length, 1);
  assert.equal(check('q', [{ ...prof(), crashHunt: true, ini: { 'CrashForensics.Enabled': 1 } }]).length, 0, 'crash rerun may use guards');
  assert.equal(check('q', [{ id: 'c', ini: { 'CrashForensics.Enabled': 1 }, run: { repro: 'r' } }]).length, 0, 'correctness job may use guards');
  assert.equal(check('q', [prof({ minutes: 5 })]).map(f => f.rule).join(), 'ab-minutes');
  assert.equal(check('q', [prof({ minutes: 10 })]).length, 0);
  assert.equal(check('q', [{ ...prof({ minutes: 5 }), id: 'route-cost-ab' }]).length, 0, 'route-cost may be 5 min');
  assert.equal(check('q', [prof({ minutes: 5, repro: 'r' })]).length, 0, 'repro loop minutes are a cap');
  assert.equal(check('q', [{ ...prof({ minutes: 5 }), crashHunt: true }]).length, 0, 'crash hunt may be 5 min');
  assert.equal(abShort({ id: 'a', run: { profile: { minutes: 9, ab: 'x' } } }), 9);
  assert.equal(check('q', [{ id: 'p', pack: 'g', run: { repro: 'r' } }]).length, 0, 'plain repro may pack');
  assert.match(check('q', [{ id: 'p', pack: 'g', run: { profile: { minutes: 10 } } }])[0].msg, /timing\/A-B/);
  assert.match(packProblem({ id: 'atlas-slide', pack: 1, run: { repro: 'r' } }), /Atlas/);
  assert.match(packProblem({ id: 'p', pack: 1, run: { saveReload: {} } }), /save\/reload/);
  assert.match(packProblem({ id: 'p', pack: 1, rewind: 'auto', run: { repro: 'r' } }), /rewind/);
  assert.equal(packProblem({ id: 'p', run: { profile: {} } }), '', 'no pack key, no problem');
  assert.equal(audit({ moment: 'write', repo: '.', base: 'master', queues: [{ name: 'a', path: 'a', json: { jobs: [prof({ minutes: 5 })] } }] }).length, 1);
  console.log('lint-timing self-check ok');
}
