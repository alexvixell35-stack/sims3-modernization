// Repro-step lint of docs/1011 §2.1, moment write/start, for the repros a queue runs: 21 a repro that needs Sims sets them up with
// `setup_sims` and never waits for them (WARN = proposal), 22 every long `until` wait carries a progress guard (violation);
// 97 no `save: "menu"` repro under run.profile in a job that loads a save (violation), 98 no run.profile window that cuts an until /
// waitUntil step (violation; only fixed waits cut = proposal), 99 no dialog_expect over 900 s (the agent caps it; ratchet as below),
// 100 no two jobs of a queue saving under one save name (violation: the later check can pass on the earlier file);
// 101 no log_match gate that the answer "log_match: none" passes (violation; absence is said with mustMatch "^log_match: none$").
// The repro library is old: only repros that are new or changed against the base ref are judged (ratchet); without a readable
// base ref everything is a proposal. Pure over repros.json; prints nothing.
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import type { AuditCtx, Finding } from './types.ts';
// mutant: ["audit() dead (docs/1014 #9; check: node tools/harness/test-audit.ts --self-check)","return l ? ctx.queues.flatMap","return l && false ? ctx.queues.flatMap"]
import { git, jobsOf, reproIds } from './lint-util.ts';
import { untilAll } from '../repro-loop.ts';
import { envFor, finding, type Env } from './env.ts';

export const rules = [
  { id: 'repro-sim-wait', n: 21, moments: 'write,start', source: 'AGENTS.md (Repro Sim setup)' },
  { id: 'wait-progress', n: 22, moments: 'write,start', source: 'memory fail-fast-tests' },
  { id: 'profile-menu', n: 97, moments: 'write,start', source: 'grave-save-1231 audit' },
  { id: 'profile-window', n: 98, moments: 'write,start', source: 'grave-save-1231 audit' },
  { id: 'dialog-window', n: 99, moments: 'write,start', source: 'AutopilotHandlers.cs dialog_expect cap' },
  { id: 'save-name', n: 100, moments: 'write,start', source: 'grave-save-1231 audit' },
  { id: 'log-match-none', n: 101, moments: 'write,start', source: 'proof-j6-1231 audit' },
];

// mutant: ["rule 21 removed","if (s.length) out.push(","if (false) out.push("]
// mutant: ["60 s limit off by one","Number(u.maxS) > 60","Number(u.maxS) >= 60"]
// mutant: ["guard keys ignored","!GUARD_KEYS.some(k => u[k] !== undefined) && ",""]
// mutant: ["loading screens judged","&& !LOADING.test(String(s.cmd))",""]
// mutant: ["changed repro stays proposal","base && changed ? 'violation'","false ? 'violation'"]
// mutant: ["setup_sims ignored","setup = true; else","setup = false; else"]
// mutant: ["sim path condition dropped","|| (u?.all ?? []).some(","|| [].some("]
type Repro = { id: string; save?: string; steps?: any[] };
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

// mutant: ["menu repro allowed","r.save === 'menu' && j.save","false && j.save"]
// mutant: ["menu job refused too","j.save !== 'menu'","true"]
// mutant: ["short window allowed","if (lost.length)","if (false)"]
// mutant: ["waitS counted on waitUntil","s?.waitUntil ? s.minS : s?.waitS","s?.waitS ?? s?.minS"]
// mutant: ["until past the end allowed","start >= win || ",""]
// mutant: ["wait reaching the end allowed","(t >= win && i","(false && i"]
// mutant: ["last step judged as followed"," && i < steps.length - 1",""]
// mutant: ["cut waits refused","the last waits are cut`, 'proposal'","the last waits are cut`, 'violation'"]
// mutant: ["exact fit reported","else if (t > win)","else if (t >= win)"]
// mutant: ["per-repro minutes ignored","x?.minutes ?? p.minutes","p.minutes"]
export function profileWindows(queue: string, json: any, repros: Map<string, Repro>): Finding[] {
  return jobsOf(json).flatMap(j => {
    const p = j?.run?.profile; if (!p) return [];
    return [p.repro, ...(p.repros ?? [])].filter(Boolean).flatMap((x: any) => {
      const id = typeof x === 'string' ? x : x.id, r = repros.get(id), min = x?.minutes ?? p.minutes, out: Finding[] = [];
      if (!r) return out;
      const say = (rule: string, m: string, kind: Finding['kind'] = 'violation') => out.push({ rule, kind, queue, msg: `job ${j.id}: repro ${id} ${m}; use "run": { "repro": "${id}" }` });
      if (r.save === 'menu' && j.save && j.save !== 'menu') say('profile-menu', `starts at the menu (save "menu") but runs under run.profile in a job that loads save ${j.save}`);
      const steps = r.steps ?? [], win = min * 60; let t = 0;
      // runSteps still runs fixed-wait steps after the window (without their waits), but an until / waitUntil there is lost
      const lost = steps.filter((s, i) => {
        const start = t; t += Number(s?.waitUntil ? s.minS : s?.waitS) || 0;
        return (s?.until || s?.waitUntil) && (start >= win || (t >= win && i < steps.length - 1));
      });
      if (lost.length) say('profile-window', `waits ${t} s, the run.profile window is ${win} s: a step with until / waitUntil is cut`);
      else if (t > win) say('profile-window', `waits ${t} s, the run.profile window is ${win} s: the last waits are cut`, 'proposal');
      return out;
    });
  });
}

// mutant: ["save-name rule dead","if (dup.size)","if (false)"]
// mutant: ["same job refused","first !== j.id","first !== null"]
// mutant: ["second save name ignored","s.args?.second","undefined"]
// mutant: ["save name case kept",".toLowerCase()",""]
export function saveNames(queue: string, json: any, repros: Map<string, Repro>): Finding[] {
  const by = new Map<string, unknown>(), dup = new Map<string, string>();
  for (const j of jobsOf(json)) for (const id of reproIds(j)) for (const s of repros.get(id)?.steps ?? []) {
    if (s?.cmd !== 'save_game') continue; // the names queue.ts savesWrittenBy reads
    for (const n of [s.args?.name, s.args?.second].filter(Boolean).map(String)) {
      const k = n.toLowerCase(), first = by.get(k);
      if (first === undefined) by.set(k, j.id); else if (first !== j.id) dup.set(k, `${n} (jobs ${first}, ${j.id})`);
    }
  }
  if (dup.size) return [{ rule: 'save-name', kind: 'violation', queue, msg: `two jobs save under one name: ${[...dup.values()].slice(0, 3).join('; ')}; give each job's repro its own save name` }];
  return [];
}

// a log_match step answers "log_match: <line>" or "log_match: none" and is ok either way (repro.ts), so only a mustMatch or a
// log_match until that rejects "none" makes a missing line fail. Only the literal "^log_match: none$" says absence is wanted; a soft "ok" step only reports.
const NONE = 'log_match: none';
const absence = (re: string) => /^\^?log_match: none\$?$/.test(re);
const vacuous = (re: string) => new RegExp(re).test(NONE) && !absence(re);
const untilTakesNone = (u: any) => !(u.all ?? []).some((c: any) => typeof c.matches === 'string' && absence(c.matches))
  && untilAll(u.all ?? [], {}, p => p ? undefined : NONE);
// every step at any depth (loop bodies too); cleanup answers are checked by no runner
export function logMatchHoles(node: unknown, path = ''): { at: string; why: string }[] {
  if (!node || typeof node !== 'object') return [];
  const s = node as any, u = s.until?.cmd === 'log_match' ? s.until : null, mm = typeof s.mustMatch === 'string' ? s.mustMatch : null;
  const kids = Object.entries(s).filter(([k]) => !['regexCases', 'cleanup', 'until'].includes(k)).flatMap(([k, v]) => logMatchHoles(v, path ? `${path}.${k}` : k));
  let why = '';
  if (s.cmd === 'log_match' && s.soft === 'ok') return kids;
  if (s.cmd === 'log_match') {
    const waits = u && JSON.stringify(u.args ?? {}) === JSON.stringify(s.args ?? {}) && !untilTakesNone(u);
    if (mm && vacuous(mm) && !waits) why = `mustMatch /${mm}/ matches "${NONE}"`;
    else if (!(mm && !vacuous(mm)) && !waits) why = u && !untilTakesNone(u) ? 'its until waits for other args and it has no mustMatch' : u ? `its until is met by "${NONE}"` : 'no mustMatch and no until: it cannot fail';
  } else if (u && untilTakesNone(u)) why = `its log_match until is met by "${NONE}"`;
  return why ? [{ at: path, why }, ...kids] : kids;
}

// mutant: ["dialog limit off by one","Number(s.args?.seconds) > 900","Number(s.args?.seconds) >= 900"]
// mutant: ["unchanged long dialog refused","rule: 'dialog-window', kind: fresh","rule: 'dialog-window', kind: 'violation'"]
export function check(queue: string, json: any, repros: Map<string, Repro>, base: Map<string, string> | null, e: Pick<Env, 'now'>): Finding[] {
  const out: Finding[] = [...profileWindows(queue, json, repros), ...saveNames(queue, json, repros)];
  for (const id of new Set(jobsOf(json).flatMap(reproIds))) {
    const r = repros.get(id); if (!r) continue;
    const changed = base ? base.get(id) !== JSON.stringify(r) : true;
    const w = unguardedWaits(r), s = simWaitsBeforeSetup(r), fresh: Finding['kind'] = base && changed ? 'violation' : 'proposal';
    const holes = logMatchHoles(r.steps ?? []);
    // mutant: ["rule 101 removed", "if (holes.length) out.push(", "if (false) out.push("]
    // mutant: ["vacuous mustMatch passes", "new RegExp(re).test(NONE) && !absence(re)", "false"]
    // mutant: ["absence intent refused", "/^\\^?log_match: none\\$?$/.test(re)", "false"]
    // mutant: ["until not judged", "else if (u && untilTakesNone(u))", "else if (false)"]
    if (holes.length) out.push({ rule: 'log-match-none', kind: fresh, queue, msg: `repro ${id}: log_match passes with the line missing: ${holes.slice(0, 3).map(h => `#${Number(h.at) + 1 || h.at} ${h.why}`).join('; ')}${holes.length > 3 ? ` (+${holes.length - 3})` : ''}; use "mustMatch": "^log_match: (?!none$)", or "^log_match: none$" when absence is wanted${changed ? '' : ' [unchanged since base]'}` });
    const long = (r.steps ?? []).filter(s => s?.cmd === 'dialog_expect' && Number(s.args?.seconds) > 900);
    if (long.length) out.push({ rule: 'dialog-window', kind: fresh, queue, msg: `repro ${id}: dialog_expect seconds ${long[0].args.seconds}, the agent caps the window at 900 s${changed ? '' : ' [unchanged since base]'}` });
    // rule 22 through finding(): a violation is a P line until PROMOTE_AT like every promoted rule
    // mutant: ["wait-progress skips PROMOTE_AT", "out.push(finding('wait-progress'", "out.push(((r: string, k: Finding['kind'], q: string, m: string, _e: unknown) => ({ rule: r, kind: k, queue: q, msg: m }))('wait-progress'"]
    if (w.length) out.push(finding('wait-progress', fresh, queue, `repro ${id}: wait without a progress guard (until.progress or sameMaxS) over 60 s: ${w.slice(0, 3).join('; ')}${w.length > 3 ? ` (+${w.length - 3})` : ''}${changed ? '' : ' [unchanged since base]'}`, e));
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
  const pw = (job: any, repro: any = {}) => profileWindows('q', [{ id: 'j', save: 'BP', ...job }], new Map([['r', { id: 'r', steps: [{ waitS: 100 }, { waitUntil: {}, minS: 20, waitS: 500 }], ...repro }]])).map(f => `${f.kind}:${f.rule}`);
  const prof = (minutes: number, extra: any = {}) => ({ run: { profile: { minutes, repro: 'r', ...extra } } });
  assert.deepEqual(pw(prof(2)), [], '120 s of waits fit 2 min exactly');
  const V = ['violation:profile-window'], P = ['proposal:profile-window'], u = { until: {} };
  assert.deepEqual(pw(prof(1)), V, 'waitUntil starts past the end');
  const steps = (...s: any[]) => pw(prof(1), { steps: s });
  assert.deepEqual(steps({ waitS: 90 }, u), V, 'last until starts past the end');
  assert.deepEqual(steps({ waitS: 60, ...u }, {}), V, 'until wait reaches the end, a step follows');
  assert.deepEqual(steps({ waitS: 60, ...u }), [], 'until wait ends with the window, nothing follows');
  assert.deepEqual(steps({ waitS: 90, ...u }), P, 'only the last wait is cut');
  assert.deepEqual(steps({ waitS: 50 }, { waitS: 50 }, {}), P, 'fixed waits only');
  assert.deepEqual(pw(prof(5), { save: 'menu' }), ['violation:profile-menu']);
  assert.deepEqual(pw({ ...prof(5), save: 'menu' }, { save: 'menu' }), [], 'a job that starts at the menu');
  assert.deepEqual(pw({ run: { repro: 'r' } }, { save: 'menu' }), [], 'run.repro has no window');
  assert.deepEqual(pw({ run: { profile: { minutes: 5, repros: [{ id: 'r', minutes: 1 }] } } }), V);
  assert.deepEqual(pw({ run: { profile: { minutes: 1, repros: ['r'] } } }), V);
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
  const kinds = (fs: Finding[]) => fs.map(f => `${f.kind}:${f.rule}`);
  const dlg = (seconds: number) => ({ id: 'r', steps: [{ cmd: 'dialog_expect', args: { seconds } }] });
  const long = new Map([['r', dlg(901)]]);
  assert.deepEqual(kinds(check('q', q, new Map([['r', dlg(900)]]), new Map(), A)), []);
  assert.deepEqual(kinds(check('q', q, long, new Map(), A)), ['violation:dialog-window']);
  assert.deepEqual(kinds(check('q', q, long, new Map([['r', JSON.stringify(dlg(901))]]), A)), ['proposal:dialog-window']);
  const save = (args: any) => ({ id: 'r', steps: [{ cmd: 'save_game', args }] });
  const sn = (b: any, jb = 'b') => kinds(saveNames('q', [{ id: 'a', run: { repro: 'x' } }, { id: jb, run: { repro: 'y' } }], new Map([['x', save({ name: 'Scratch' })], ['y', save(b)]])));
  assert.deepEqual(sn({ name: 'scratch' }), ['violation:save-name']);
  assert.deepEqual(sn({ name: 'O', second: 'Scratch' }), ['violation:save-name']);
  assert.deepEqual(sn({ name: 'Other' }), []);
  assert.deepEqual(sn({ name: 'Scratch' }, 'a'), [], 'one job may save one name again');
  const lm = (mustMatch?: string, extra: any = {}) => ({ cmd: 'log_match', args: { match: 'a' }, ...(mustMatch ? { mustMatch } : {}), ...extra });
  const till = (matches: string, args: any = { match: 'a' }) => ({ until: { cmd: 'log_match', args, all: [{ path: '', matches }] } });
  const holes = (...s: any[]) => logMatchHoles(s).map(h => h.at);
  assert.deepEqual(holes(lm('^log_match: '), lm(), lm(undefined, till('^log_match: ')), { cmd: 'x', ...till('log_match') }, { loop: [lm('none|a')] }), ['0', '1', '2', '3', '4.loop.0'], 'bad');
  assert.deepEqual(holes(lm('^log_match: (?!none$)'), lm(undefined, till('^log_match: a')), lm('^log_match: ', till('^log_match: a')), { cmd: 'x', ...till('^log_match: a') }), [], 'good');
  assert.deepEqual(holes(lm('^log_match: none$'), lm(undefined, till('^log_match: none$')), { cmd: 'x', ...till('^log_match: none$') }), [], 'absence wanted, said by the regex');
  assert.deepEqual(holes(lm('^log_match: (none|ok a)$'), lm('none'), lm(undefined, till('^log_match: (none|ok a)$'))), ['0', '1', '2'], '"none" among other answers is no absence check');
  assert.deepEqual(holes(lm(undefined, { soft: 'ok' }), lm('none', { soft: 'ok' })), [], 'report-only steps');
  assert.deepEqual(holes(lm(undefined, { soft: true })), ['0'], 'a soft true step still counts');
  assert.deepEqual(holes(lm(undefined, till('^log_match: a', { match: 'b' }))), ['0'], 'an until on another line does not check this step');
  assert.deepEqual(holes({ cmd: 'x', cleanup: [lm()] }), [], 'cleanup answers are not checked');
  const blind = new Map([['r', { id: 'r', steps: [lm('^log_match: ')] }]]);
  assert.deepEqual(kinds(check('q', q, blind, new Map(), A)), ['violation:log-match-none']);
  assert.deepEqual(kinds(check('q', q, blind, new Map([['r', JSON.stringify(blind.get('r'))]]), A)), ['proposal:log-match-none'], 'unchanged old repro');
  console.log('lint-repro self-check ok');
}
