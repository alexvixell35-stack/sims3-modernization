// docs/410 §4: static reachability of a queue job's repro, for queue.ts --dry-run. No game, no network.
//   ERROR = the job cannot get where it is going (world, save, agent op missing); WARN = hollow-repro risk.
//   node tools/harness/reach-check.ts --self-check
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { WALK_OPS } from './walk-target.ts';
import { FW_OPS } from './fire-watch.ts';

// mutant: ["missing save passes","save !== 'menu' && !ctx.saveOk(save)","save !== 'menu' && false"]
// mutant: ["missing world passes","if (!ctx.worldOk(w))","if (false)"]
// mutant: ["unknown op passes","!ctx.agentOps.has(c) && !LOCAL_OPS.has(c)","false"]
// mutant: ["harness ops of the save tests not known",", 'page_files', 'lot_census', 'save_lot'",""]
// mutant: ["hollow warn ignores the until-wait","CHECK_OPS.has(n.cmd) && !n.until","CHECK_OPS.has(n.cmd)"]
// Ops the harness (repro.ts) or ts3native answer itself, so no ts3agent Register("...") exists for them (counted 2026-12-11).
// mutant: ["value steps not local", "'value_mark', 'value_check', ", ""]
// mutant: ["missing save passes", "&& !ctx.saveOk(save)", "&& false"]
export const LOCAL_OPS = new Set(['camera_away', 'recloud_all', 'recloud_free', 'window_minimize', 'window_restore', 'native_set', 'native_mark', 'native_check', 'save_classes', 'route_save', 'value_mark', 'value_check', 'power_cells', 'screenshot', 'delete_scratch', 'keep_save', 'clouded_sweep', 'fire_watch', 'walk_target', 'npc_ledger', 'live_tour', 'festival_read', 'stage_save', 'save_hash', 'save_check', 'carry_diff', 'log_match', 'native_log', 'alarmcarry_check', 'page_files', 'lot_census', 'save_lot', 'hh_damage', 'hh_check', 'hh_forget']);
// steps whose answer is a check of in-world state; right after picker_play the world may still be settling
export const CHECK_OPS = new Set(['reflect_call', 'reflect_get', 'native_check', 'list_sims', 'list_objects', 'lot_info', 'sim_where', 'clock_state', 'household_where']);

export type Reach = { level: 'ERROR' | 'WARN'; msg: string };
export type ReachCtx = {
  agentOps: Set<string>;
  worldOk: (file: string) => boolean;        // installed (incl. the EP that ships it), staged or generated
  saveOk: (save: string) => boolean;
  rewindSave?: string;                       // job's save when it is not 'menu'
};

// every Register("op" ... in the ts3agent source (the built package is a compressed dll: the source is what it was built from)
export function agentOpsFrom(dir: string): Set<string> {
  const ops = new Set<string>();
  const walk = (d: string) => { for (const e of readdirSync(d, { withFileTypes: true })) { const f = join(d, e.name); if (e.isDirectory()) walk(f); else if (/\.cs$/.test(e.name)) for (const m of readFileSync(f, 'utf8').matchAll(/\bRegister\w*\(\s*"([a-z_0-9]+)"/g)) ops.add(m[1]); } };
  walk(dir);
  return ops;
}

export function reachProblems(save: string | undefined, steps: any[] | undefined, ctx: ReachCtx): Reach[] {
  const out: Reach[] = [];
  if (save && save !== 'menu' && !ctx.saveOk(save)) out.push({ level: 'ERROR', msg: `save ${save} missing in Saves/` });
  if (!steps) return out;
  const worlds = new Set<string>();
  for (const s of steps) {
    if (s?.cmd === 'load_world' && s.args?.file) worlds.add(String(s.args.file));
  }
  for (const w of worlds) if (!ctx.worldOk(w)) out.push({ level: 'ERROR', msg: `world ${w} not installed (key does not resolve, or the EP that ships it is missing)` });
  const bad = [...new Set(steps.map(s => s?.cmd).filter((c): c is string => !!c && !ctx.agentOps.has(c) && !LOCAL_OPS.has(c)))];
  for (const c of bad) out.push({ level: 'ERROR', msg: `agent op ${c} not registered in ts3agent` });
  // walk_target (repro.ts, walk-target.ts) is local but sends these agent commands itself
  // mutant: ["walk_target's own commands not checked", "if (steps.some(s => s?.cmd === 'walk_target'))", "if (false)"]
  if (steps.some(s => s?.cmd === 'fire_watch')) for (const c of FW_OPS) if (!ctx.agentOps.has(c)) out.push({ level: 'ERROR', msg: `fire_watch needs agent op ${c}, not registered in ts3agent` });
  if (steps.some(s => s?.cmd === 'walk_target')) for (const c of WALK_OPS) if (!ctx.agentOps.has(c)) out.push({ level: 'ERROR', msg: `walk_target needs agent op ${c}, not registered in ts3agent` });
  // an agent answer lists its keys in hash order (2026-12-19: three tests failed on it): a mustMatch that names two JSON keys without a lookahead only fits one order
  // mutant: ["key order not warned", "k.size >= 2 && !/\\(\\?=/.test(m)", "false"]
  steps.forEach((s, i) => {
    const m = s?.mustMatch;
    if (typeof m !== 'string') return;
    const k = new Set([...m.matchAll(/"(\w+)"\s*:/g)].map(x => x[1]));
    if (k.size >= 2 && !/\(\?=/.test(m)) out.push({ level: 'WARN', msg: `step ${i + 1} ${s.cmd} mustMatch names JSON keys ${[...k].join(', ')} in one fixed order (answers come in hash order): use a lookahead per key` });
  });
  // hollow risk: the step right after a (non-soft) picker_play is a check with no until-wait and not soft
  steps.forEach((s, i) => {
    if (s?.cmd !== 'picker_play' || s.soft) return;
    const n = steps[i + 1];
    if (n && CHECK_OPS.has(n.cmd) && !n.until && !n.soft && !n.optional) out.push({ level: 'WARN', msg: `step ${i + 2} ${n.cmd} checks right after picker_play with no until-wait (hollow risk)` });
  });
  return out;
}

function selfCheck() {
  const ctx: ReachCtx = { agentOps: new Set(['load_world', 'picker_play', 'reflect_call', 'set_speed']), worldOk: f => f === 'A.world', saveOk: s => s === 'Have' };
  const ok = [{ cmd: 'load_world', args: { file: 'A.world' } }, { cmd: 'picker_play' }, { cmd: 'set_speed' }, { cmd: 'reflect_call', until: { all: [] } }, { cmd: 'clouded_sweep' }];
  assert.deepEqual(reachProblems('menu', ok, ctx), [], 'clean repro');
  assert.deepEqual(reachProblems('Have', ok, ctx), []);
  assert.deepEqual(reachProblems('Gone', ok, ctx).map(r => r.level), ['ERROR'], 'save missing');
  assert.match(reachProblems('menu', [{ cmd: 'load_world', args: { file: 'B.world' } }], ctx)[0].msg, /world B\.world not installed/);
  assert.match(reachProblems('menu', [{ cmd: 'nope_op' }], ctx)[0].msg, /nope_op not registered/);
  assert.equal(reachProblems('menu', [{ cmd: 'screenshot' }, { cmd: 'value_mark' }, { cmd: 'value_check' }], ctx).length, 0, 'harness-local op is fine');
  assert.equal(reachProblems('menu', ['page_files', 'lot_census', 'save_lot'].map(cmd => ({ cmd })), ctx).length, 0, 'save-test ops are fine');
  const hollow = reachProblems('menu', [{ cmd: 'picker_play' }, { cmd: 'reflect_call' }], ctx);
  assert.deepEqual(hollow.map(r => r.level), ['WARN'], 'check right after play, no until');
  assert.equal(reachProblems('menu', [{ cmd: 'picker_play' }, { cmd: 'reflect_call', until: {} }], ctx).length, 0, 'until-wait: no warn');
  assert.equal(reachProblems('menu', [{ cmd: 'picker_play' }, { cmd: 'set_speed' }, { cmd: 'reflect_call' }], ctx).length, 0, 'a step between: no warn');
  assert.equal(reachProblems('menu', [{ cmd: 'picker_play', soft: true }, { cmd: 'reflect_call' }], ctx).length, 0, 'soft play is not a cut');
  assert.equal(reachProblems('menu', undefined, ctx).length, 0);
  assert.deepEqual(reachProblems('menu', [{ cmd: 'walk_target' }], ctx).map(r => r.msg), ['sim_where', 'sim_route_to', 'route_points', 'go_here'].map(c => `walk_target needs agent op ${c}, not registered in ts3agent`));
  assert.equal(reachProblems('menu', [{ cmd: 'walk_target' }], { ...ctx, agentOps: new Set([...ctx.agentOps, 'sim_where', 'sim_route_to', 'route_points', 'go_here']) }).length, 0, 'walk_target with its commands');
  const km = (m: string) => reachProblems('menu', [{ cmd: 'reflect_call', mustMatch: m }], ctx).filter(r => /fixed order/.test(r.msg)).length;
  assert.equal(km('"armed":\\s*false[^}]*"why":"x"'), 1, 'two keys in fixed order: warn');
  assert.equal(km('(?=[^]*"armed":\\s*false)(?=[^]*"why":"x)'), 0, 'lookaheads: no warn');
  assert.equal(km('"armed":\\s*true'), 0, 'one key: no warn');
  console.log('reach-check self-check ok');
}
if (import.meta.main) { if (process.argv.includes('--self-check')) selfCheck(); else { console.error('usage: reach-check.ts --self-check (library for queue.ts --dry-run)'); process.exit(2); } }
