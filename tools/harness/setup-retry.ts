// Forced repros without luck: what repro.ts does when a *_force step cannot work yet (docs/TESTING.md "Forced repros"). Three weaknesses of the
// 2026-12-22 runs, handled for every repro at once:
//   clockSteps     clock_hour goes one hour per call. A 23-hour jump in one call made EA's lighting code hang.
//   retryStep      a step that answers "no idle adult NPC on a lot", "nobody awake at home" ...: the agent's repro_ready makes them, the step is asked
//                  again (at most 90 s). A step that answers "... yet" / "still ..." is asked again (at most 60 s). Script errors, missing packs and
//                  missing members are never retried. "retryS": N on a step changes the limit, 0 = off.
//   rereadVerdict  a read whose verdict is NOBUG while nothing has been counted at all: the case has not happened yet; read again (at most 45 s).
//   saveRefused    save_game while EA would ask first (a death, a move ...) is asked again (at most 180 s), and never counts as done with its
//                  until poll alone: save_in_progress is false too when nothing was written. notWritten: EA sets load_file once the file is there.
// A retry changes when a step runs, never what it must answer.
import assert from 'node:assert/strict';
import { mustMatchFail } from './fixes-require.ts';

type Res = { ok?: boolean; result?: any; error?: unknown };
type Step = { cmd: string; args?: any; mustMatch?: string; hollow?: string; until?: unknown; expectError?: string; retryS?: number };
type Deps = { redo: () => Promise<Res>; ready: () => Promise<Res>; sleep: (ms: number) => Promise<unknown>; now: () => number; log: (l: string) => void };

const HARD = /Exception\b|not found|not installed|counters missing|older package|unknown command|run op|run it again/i;
const PEOPLE = /\bno (?:other |second |free |plain )?(?:idle|awake|adult|teen|active (?:Sim|household)|NPC|household (?:Sim|human)|selectable|Sim (?:in|on|at|of|near|with)\b)|\bnobody\b|\bno two (?:plain |idle )?(?:NPC|adult)/i;
const WAIT = /\byet\b|\bstill\b|\bhas not started\b/i;

export const saveRefused = (s: Step, r: Res): boolean => s.cmd === 'save_game' && !!r && !r.ok && /^save_game: /.test(String(r.error).replace(/^\w*Exception: /, ''));

// after the until of a save_game step with a name: was the file written? (state: the answer of game_state)
export function notWritten(s: Step, state: Res): string | null {
  const name = s.cmd === 'save_game' ? s.args?.name : null, now = state?.result?.load_file;
  if (!name || !state?.ok || typeof now !== 'string' || state.result.save_in_progress) return null;
  return now.toLowerCase() === `${String(name).toLowerCase().replace(/\.sims3$/, '')}.sims3` ? null : `save_game: ${name} was not written (the last file is "${now}"): EA refused, or its question was answered with Cancel`;
}

export function retryKind(s: Step, r: Res): 'people' | 'wait' | null {
  if (saveRefused(s, r) && s.retryS !== 0) return /\byet\b/.test(String(r.error)) ? 'wait' : null;
  if (r?.ok || !/_force$/.test(s.cmd) || s.expectError || s.retryS === 0) return null;
  const e = String(r?.error ?? '').split('\n')[0];
  return HARD.test(e) ? null : PEOPLE.test(e) ? 'people' : WAIT.test(e) && !s.until ? 'wait' : null; // an until poll is its own wait
}

export async function retryStep(s: Step, r: Res, d: Deps): Promise<Res> {
  const t0 = d.now();
  let cur = r, kind = retryKind(s, cur), n = 0;
  if (kind) d.log(`  not ready: ${String(cur.error).split('\n')[0].slice(0, 200)}`);
  while (kind && d.now() - t0 < (s.retryS ?? (s.cmd === 'save_game' ? 180 : kind === 'people' ? 90 : 60)) * 1000) {
    if (kind === 'people') {
      const p = await d.ready();
      d.log(`  repro_ready: ${p?.ok ? JSON.stringify(p.result).slice(0, 300) : 'ERROR ' + String(p?.error).slice(0, 120)}`);
    }
    await d.sleep(3000);  // selftest-pure-ok: the caller's sleep, a fake one in the self-check
    cur = await d.redo(); n++;
    kind = retryKind(s, cur);
  }
  if (n) d.log(`  asked again ${n} time(s) in ${((d.now() - t0) / 1000).toFixed(0)} s: ${cur.ok ? 'ok' : 'ERROR ' + String(cur.error).split('\n')[0].slice(0, 200)}`);
  return cur;
}

export const notYet = (s: Step, r: Res): boolean => /_force$/.test(s.cmd) && s.retryS !== 0 && !!r?.ok
  && /would 0\b.*(?:fixed|hidden) 0\b.*errors 0\b.*verdict: NOBUG/.test(typeof r.result === 'string' ? r.result : String(r.result?.line ?? ''));

export async function rereadVerdict<R extends Res>(s: Step, x: { r: R; fail: string | null }, redo: () => Promise<R>, sleep: (ms: number) => Promise<unknown>,
  now: () => number = Date.now): Promise<{ r: R; fail: string | null }> {
  const t0 = now();
  let { r, fail } = x;
  while (fail && notYet(s, r) && now() - t0 < (s.retryS ?? 45) * 1000) { await sleep(3000); r = await redo(); fail = mustMatchFail(s, r); if (!r?.ok) return x; }  // selftest-pure-ok: as above
  return { r, fail };
}

export async function clockSteps(args: any, call: (a: object) => Promise<Res>, sleep: (ms: number) => Promise<unknown>): Promise<Res> {
  let r = await call({ ...args, step: 1 }), steps = r?.result?.steps ?? 0;
  for (let i = 0; i < 24 && r?.ok && r.result?.left > 0; i++) { await sleep(400); r = await call({ ...args, step: 1 }); steps += r?.result?.steps ?? 0; }  // selftest-pure-ok: as above
  if (r?.ok && r.result?.left > 0) return { ok: false, error: `clock_hour: still hour ${r.result.hour} after ${steps} steps` };
  return r?.ok ? { ...r, result: { ...r.result, steps } } : r;
}

if (import.meta.main) {
  const err = (error: string): Res => ({ ok: false, error });
  const st = (o: object = {}): Step => ({ cmd: 'x_force', args: { op: 'setup' }, ...o });
  for (const e of ['no idle adult NPC on a lot', 'no active Sim', 'x_force: no awake teen or adult of the player household inside at home', 'no adult NPC with a home for the test', 'nobody stands in a room',
    'no household Sim with an inventory', 'no Sim on a lot', 'no two plain NPCs']) assert.equal(retryKind(st(), err(e)), 'people', e);
  for (const e of ['the bot has not shut down yet, trigger again', 'boardwatch_force: the watcher is still walking', 'arenatipowner_force: the ride has not started (rider )']) assert.equal(retryKind(st(), err(e)), 'wait', e);
  for (const e of ['NullReferenceException: A null value', 'no SimBot (Ambitions is not installed)', 'no free easel in the world', 'x: Autonomy.mFoo not found', 'the NPC is alone, run it again', 'run op setup first', 'no room for the test object',
    'NullReferenceException: x\n#0 no idle adult NPC']) assert.equal(retryKind(st(), err(e)), null, e);
  assert.equal(retryKind({ cmd: 'buy_object' }, err('no active Sim')), null); assert.equal(retryKind(st({ expectError: 'no active Sim' }), err('no active Sim')), null);
  assert.equal(retryKind(st({ retryS: 0 }), err('no active Sim')), null); assert.equal(retryKind(st(), { ok: true, result: {} }), null);
  const run = async (answers: Res[], s = st()) => { let t = 0, i = 0, readies = 0;
    const r = await retryStep(s, answers[0], { redo: async () => answers[Math.min(++i, answers.length - 1)], ready: async () => { readies++; return { ok: true, result: {} }; }, sleep: async ms => { t += ms; }, now: () => t, log: () => {} });
    return { r, t, readies }; };
  let o = await run([err('no active Sim'), err('no idle adult NPC on a lot'), { ok: true, result: 1 }]); assert.ok(o.r.ok); assert.equal(o.readies, 2);
  o = await run([err('no active Sim')]); assert.ok(!o.r.ok); assert.equal(o.t, 90_000, 'people: 90 s');
  o = await run([err('not there yet')]); assert.ok(!o.r.ok); assert.equal(o.t, 60_000, 'wait: 60 s'); assert.equal(o.readies, 0);
  o = await run([err('not there yet'), err('NullReferenceException: x')]); assert.equal(o.t, 3000, 'a script error ends the wait');
  const line = (w: number, f: number, v: string, e = 0) => ({ ok: true, result: { line: `x force (switch off): y; would ${w}, fixed ${f}, errors ${e}; verdict: ${v}` } });
  assert.ok(notYet(st(), line(0, 0, 'NOBUG'))); assert.ok(!notYet(st(), line(1, 0, 'NOBUG'))); assert.ok(!notYet(st(), line(0, 0, 'NOBUG', 1))); assert.ok(!notYet(st(), line(0, 0, 'BROKEN')));
  { const s = st({ mustMatch: 'verdict: BROKEN' }); let t = 0, i = 0; const seq = [line(0, 0, 'NOBUG'), line(0, 0, 'NOBUG'), line(1, 0, 'BROKEN')];
    const first = { r: seq[0] as Res, fail: mustMatchFail(s, seq[0]) };
    assert.equal((await rereadVerdict(s, first, async () => seq[++i] as Res, async ms => { t += ms; }, () => t)).fail, null); assert.equal(t, 6000);
    t = 0; assert.ok((await rereadVerdict(s, first, async () => seq[0] as Res, async ms => { t += ms; }, () => t)).fail); assert.equal(t, 45_000);
    t = 0; const real = { r: line(1, 1, 'NOBUG') as Res, fail: 'x' }; assert.equal(await rereadVerdict(s, real, async () => seq[2] as Res, async ms => { t += ms; }, () => t).then(x => x.fail), 'x'); assert.equal(t, 0, 'a counted NOBUG stays'); }
  { let h = 7; const c = await clockSteps({ hour: 10 }, async (a: any) => { assert.equal(a.step, 1); if (h !== 10) h++; return { ok: true, result: { hour: h, steps: 1, left: 10 - h } }; }, async () => {}); assert.equal(c.result.hour, 10); assert.equal(c.result.steps, 3);
    assert.equal((await clockSteps({ hour: 10 }, async () => ({ ok: true, result: { hour: 10, steps: 23 } }), async () => { throw new Error('an older agent jumps at once'); })).result.steps, 23);
    assert.ok(!(await clockSteps({ hour: 10 }, async () => ({ ok: true, result: { hour: 3, steps: 1, left: 7 } }), async () => {})).ok); }
  { const sv: Step = { cmd: 'save_game', args: { name: 'X' }, until: {} }, no = err('save_game: EA would ask before a save (Death in the household), not safe yet');
    assert.equal(retryKind(sv, no), 'wait'); assert.ok(saveRefused(sv, no)); assert.equal(retryKind(sv, err('a save is already in progress')), null);
    o = await run([no], sv); assert.ok(!o.r.ok); assert.equal(o.t, 180_000); o = await run([no, { ok: true, result: { saving: 'X' } }], sv); assert.ok(o.r.ok);
    const at = (load_file: string, save_in_progress = false) => ({ ok: true, result: { load_file, save_in_progress } });
    assert.equal(notWritten(sv, at('X.sims3')), null); assert.match(String(notWritten(sv, at('X'))), /not written/); assert.equal(notWritten(sv, at('X', true)), null);
    assert.equal(notWritten({ cmd: 'load_save', args: { name: 'X' } }, at('Y')), null); assert.equal(notWritten({ cmd: 'save_game' }, at('Y')), null); }
  console.log('setup-retry selftest: PASS');
}
