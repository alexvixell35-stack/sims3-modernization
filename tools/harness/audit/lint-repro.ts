// Repro-step lint of docs/1011 §2.1, moment write/start, for the repros a queue runs: 21 a repro that needs Sims sets them up with
// `setup_sims` and never waits for them (WARN = proposal), 22 every long `until` wait carries a progress guard (violation).
// The repro library is old: only repros that are new or changed against the base ref are judged (ratchet); without a readable
// base ref everything is a proposal. Pure over repros.json; prints nothing.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","return l ? ctx.queues.flatMap","return l && false ? ctx.queues.flatMap"]
import { git, jobsOf, reproIds } from './lint-util.ts';
import { envFor, finding, type Env } from './env.ts';

export const rules = [
  { id: 'repro-sim-wait', n: 21, moments: 'write,start', source: 'AGENTS.md (Repro Sim setup)' },
  { id: 'wait-progress', n: 22, moments: 'write,start', source: 'memory fail-fast-tests' },
];

// mutant: ["rule 21 removed","if (s.length) out.push(","if (false) out.push("]
// mutant: ["60 s limit off by one","Number(u.maxS) > 60","Number(u.maxS) >= 60"]
// mutant: ["guard keys ignored","!GUARD_KEYS.some(k => u[k] !== undefined) && ",""]
// mutant: ["loading screens judged","&& !LOADING.test(String(s.cmd))",""]
// mutant: ["changed repro stays proposal","base && changed ? 'violation'","false ? 'violation'"]
// mutant: ["setup_sims ignored","setup = true; else","setup = false; else"]
// mutant: ["sim path condition dropped","|| (u?.all ?? []).some(","|| [].some("]
type Repro = { id: string; steps?: any[] };
// a long wait on loading screens / travel / menus is covered by game-alive.ts (heartbeat + 2 misses); every other cmd needs its own guard
const LOADING = /^(load_world|load_save|fresh_world|save_game|main_menu|travel_\w+|uni_move_in|enter_live_mode|enter_play_flow|picker_play|picker_nav|picker_lot|picker_cas|cas_\w+|buy_\w+|build_\w+|et_\w+|\w+_cc_cycle|\w+_cc_check)$/;
const GUARD_KEYS = ['progress', 'sameMaxS'];
export const unguardedWaits = (r: Repro): string[] => (r.steps ?? []).flatMap((s, i) => {
  const u = s?.until;
  return u && Number(u.maxS) > 60 && !GUARD_KEYS.some(k => u[k] !== undefined) && !LOADING.test(String(s.cmd)) ? [`#${i + 1} ${s.cmd} (maxS ${u.maxS})`] : [];
});
const simCond = (u: any) => /^(list_sims|sim_|sims_|household_)/.test(String(u?.cmd ?? '')) || (u?.all ?? []).some((a: any) => /^sims?\b|\.sims\b|sim_?count/i.test(String(a?.path ?? '')));
export const simWaitsBeforeSetup = (r: Repro): string[] => {
  let setup = false; const out: string[] = [];
  (r.steps ?? []).forEach((s, i) => { if (s?.cmd === 'setup_sims') setup = true; else if (s?.until && simCond(s.until) && !setup) out.push(`#${i + 1} ${s.cmd}`); });
  return out;
};

export function check(queue: string, json: any, repros: Map<string, Repro>, base: Map<string, string> | null, e: Pick<Env, 'now'>): Finding[] {
  const out: Finding[] = [];
  for (const id of new Set(jobsOf(json).flatMap(reproIds))) {
    const r = repros.get(id); if (!r) continue;
    const changed = base ? base.get(id) !== JSON.stringify(r) : true;
    const w = unguardedWaits(r), s = simWaitsBeforeSetup(r);
    // rule 22 through finding(): a violation is a P line until PROMOTE_AT like every promoted rule
    // mutant: ["wait-progress skips PROMOTE_AT", "out.push(finding('wait-progress'", "out.push(((r: string, k: Finding['kind'], q: string, m: string, _e: unknown) => ({ rule: r, kind: k, queue: q, msg: m }))('wait-progress'"]
    if (w.length) out.push(finding('wait-progress', base && changed ? 'violation' : 'proposal', queue, `repro ${id}: wait without a progress guard (until.progress or sameMaxS) over 60 s: ${w.slice(0, 3).join('; ')}${w.length > 3 ? ` (+${w.length - 3})` : ''}${changed ? '' : ' [unchanged since base]'}`, e));
    if (s.length) out.push({ rule: 'repro-sim-wait', kind: 'proposal', queue, msg: `repro ${id}: waits on Sims with no setup_sims before: ${s.slice(0, 3).join('; ')}; use setup_sims unless the walk is what is tested` });
  }
  return out;
}
const cache = new Map<string, { repros: Map<string, Repro>; base: Map<string, string> | null } | null>();
function load(ctx: AuditCtx) {
  const k = `${ctx.repo}|${ctx.base}`; if (cache.has(k)) return cache.get(k)!;
  const f = join(ctx.repo, 'tools/harness/repros.json'); let v = null;
  if (existsSync(f)) {
    const repros = new Map<string, Repro>((JSON.parse(readFileSync(f, 'utf8')) as Repro[]).map(r => [r.id, r]));
    const txt = git(ctx.repo, ['show', `${ctx.base}:tools/harness/repros.json`]);
    v = { repros, base: txt ? new Map<string, string>((JSON.parse(txt) as Repro[]).map(r => [r.id, JSON.stringify(r)])) : null };
  }
  cache.set(k, v); return v;
}
export function audit(ctx: AuditCtx): Finding[] { const l = load(ctx); return l ? ctx.queues.flatMap(q => check(q.name, q.json, l.repros, l.base, envFor(ctx))) : []; }

if (process.argv.includes('--self-check') && /lint-repro\.ts$/.test(process.argv[1] ?? '')) {
  const U = (u: any, cmd = 'reflect_call') => ({ cmd, until: u });
  const R = (...steps: any[]): Repro => ({ id: 'r', steps });
  assert.equal(unguardedWaits(R(U({ cmd: 'x', maxS: 60 }))).length, 0, 'exactly 60 s is fine');
  assert.equal(unguardedWaits(R(U({ cmd: 'x', maxS: 61 }))).length, 1);
  assert.equal(unguardedWaits(R(U({ cmd: 'x', maxS: 600, progress: 'sims' }))).length, 0);
  assert.equal(unguardedWaits(R(U({ cmd: 'x', maxS: 600, sameMaxS: 30 }))).length, 0);
  assert.equal(unguardedWaits(R(U({ cmd: 'game_state', maxS: 900 }, 'load_world'))).length, 0, 'loading screen is guarded by game-alive');
  assert.equal(unguardedWaits(R({ cmd: 'x' })).length, 0);
  assert.match(unguardedWaits(R({ cmd: 'a' }, U({ maxS: 120 }, 'go_here')))[0], /^#2 go_here/);
  const simWait = U({ cmd: 'list_sims', all: [], maxS: 30 });
  assert.equal(simWaitsBeforeSetup(R(simWait)).length, 1);
  assert.equal(simWaitsBeforeSetup(R(U({ cmd: 'sim_where', maxS: 30 }))).length, 1, 'sim_ prefix');
  assert.equal(simWaitsBeforeSetup(R({ cmd: 'setup_sims' }, simWait)).length, 0);
  assert.equal(simWaitsBeforeSetup(R(U({ cmd: 'game_state', all: [{ path: 'sims.count', gt: 0 }] }))).length, 1);
  assert.equal(simWaitsBeforeSetup(R(U({ cmd: 'game_state', all: [{ path: 'in_world', equals: true }] }))).length, 0);
  const bad = { id: 'r', steps: [U({ cmd: 'x', maxS: 300 })] }, q = [{ id: 'j', run: { repro: 'r' } }];
  const repros = new Map([['r', bad]]), A = { now: new Date('2027-01-01T00:00:00Z') }, B = { now: new Date('2026-12-01T00:00:00Z') };
  assert.equal(check('q', q, repros, new Map(), A)[0].kind, 'violation', 'new repro');
  assert.equal(check('q', q, repros, new Map([['r', JSON.stringify(bad)]]), A)[0].kind, 'proposal', 'unchanged old repro stays a proposal');
  assert.equal(check('q', q, repros, null, A)[0].kind, 'proposal', 'no base ref');
  assert.equal(check('q', [{ id: 'j', run: { repro: 'missing' } }], repros, null, A).length, 0);
  assert.equal(check('q', q, repros, new Map(), B)[0].kind, 'proposal', 'before PROMOTE_AT a new-repro violation is a proposal (via finding())');
  assert.match(check('q', q, repros, new Map(), B)[0].msg, /\(violation from /);
  assert.deepEqual(check('q', [{ id: 'j', run: { repro: 's' } }], new Map([['s', { id: 's', steps: [simWait] }]]), null, A).map(f => `${f.kind}:${f.rule}`), ['proposal:repro-sim-wait'], 'rule 21 reported (docs/1014 rule 21)');
  console.log('lint-repro self-check ok');
}
