// A household walk that surely starts (docs/handoff/save-stack-map-1214.md part 1e), for repro.ts:
//  - local step "walk_target": the @madelot way of duet/own-waits-core-repro (a random routable point on the lot that make_household
//    reported) with commands the pinned agent already has. Draws: reflect_call <lot>.GetRandomPosition(true, true), the game's own
//    random lot point (terrain or floor); the Sim's position from sim_where. The draws are sorted farthest from the Sim first; each
//    candidate (at most 5) gets the route test, sim_route_to {sim, x, z} (the game's planner with the Sim's own route), and its
//    length, route_points (the planned path). The first candidate whose plan is Succeeded* and whose route is at least minM metres
//    long gets the player's Go Here (go_here {sim, x, y, z, exact: true}: that very point, no swap). One log line per candidate.
//      args: {sim, lot: "@household.LotHome", lotId?: what make_household reported (checked against <lot>.LotId first),
//             minM, tries?: 5 (1..5), draws?: 24, deadlineS?: 45}
//    Fails with "hollow: ..." when no candidate passes, the lot is not the made one, or the deadline passed.
//  - until key "moves": {times?: 2, minM?: 0.05, x?: "x", z?: "z"}: the until is met only when, besides its `all`, the position at
//    x/z of the polled answer changed by at least minM on `times` polls in a row ("really walking", not only a route flag).
//   node tools/harness/walk-target.ts --self-check
import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';

export type Ag = (cmd: string, args?: object, timeoutS?: number) => Promise<any>;
export type WalkArgs = { sim: string; lot: string; lotId?: string; minM: number; tries?: number; draws?: number; deadlineS?: number };
export type WalkIO = { ag: Ag; log: (line: string) => void; now: () => number };
type Pt = { x: number; y: number; z: number };

export const MAX_TRIES = 5;
// the agent commands walk_target sends; reach-check.ts (queue.ts --dry-run) requires them in the pinned agent's source
export const WALK_OPS = ['reflect_call', 'sim_where', 'sim_route_to', 'route_points', 'go_here'];
// the line of the chosen candidate; save-stackmap-verdict.ts reads it from the job log of each make job
export const CHOSEN = /walk_target: candidate (\d+)\/\d+ at -?[\d.]+,-?[\d.]+: straight [\d.]+ m, plan Succeeded\w*, route ([\d.]+) m -> chosen$/m;

const num = (v: unknown) => typeof v === 'number' && Number.isFinite(v) ? v : NaN;
// EA's Vector3.Invalid and a failed reflect answer are no point (a world is a few km wide)
export function point(r: any): Pt | null {
  const p = { x: num(r?.x), y: num(r?.y), z: num(r?.z) };
  return [p.x, p.y, p.z].every(v => Number.isFinite(v) && Math.abs(v) < 1e5) ? p : null;
}
const flat = (a: { x: number; z: number }, b: { x: number; z: number }) => Math.hypot(a.x - b.x, a.z - b.z);
const f2 = (v: number) => v.toFixed(2), f1 = (v: number) => v.toFixed(1);

// mutant: ["lot of another household accepted", "if (a.lotId !== undefined && String(id?.result) !== String(a.lotId))", "if (false)"]
// mutant: ["more than 5 candidates", "Math.min(MAX_TRIES, Math.max(1, a.tries ?? MAX_TRIES))", "Math.max(1, a.tries ?? MAX_TRIES)"]
// mutant: ["nearest draw first", "usable.sort((p, q) => flat(q, from) - flat(p, from))", "usable.sort((p, q) => flat(p, from) - flat(q, from))"]
// mutant: ["a failed plan accepted", "const routed = /^Succeeded/.test(plan)", "const routed = plan !== ''"]
// mutant: ["a short route accepted", "len >= a.minM ?", "len >= 0 ?"]
// mutant: ["the order goes elsewhere", "{ sim: a.sim, x: c.x, y: c.y, z: c.z, exact: true }", "{ sim: a.sim, x: c.x + 5, y: c.y, z: c.z, exact: true }"]
// mutant: ["the order may swap the point", ", exact: true }", " }"]
// mutant: ["the three-argument call no overload takes", "args: [true, true] }", "args: [true, true, 'LotTerrain'] }"]
// mutant: ["deadline ignored", "if (io.now() > end)", "if (false)"]
// mutant: ["a draw at the Sim's feet", "flat(p, from) > 3", "flat(p, from) >= 0"]
export async function walkTarget(a: WalkArgs, io: WalkIO): Promise<{ ok: true; result: any } | { ok: false; error: string }> {
  const fail = (why: string) => { io.log(`walk_target: hollow: ${why}`); return { ok: false as const, error: `hollow: ${why}` }; };
  if (!a?.sim || !a.lot?.startsWith('@') || !(a.minM > 0)) return fail('walk_target needs sim, lot (an @ path) and minM > 0');
  const tries = Math.min(MAX_TRIES, Math.max(1, a.tries ?? MAX_TRIES)), draws = Math.max(tries, a.draws ?? 24), end = io.now() + (a.deadlineS ?? 45) * 1000;
  if (a.lotId !== undefined) {
    const id = await io.ag('reflect_call', { path: `${a.lot}.LotId.ToString` });
    if (a.lotId !== undefined && String(id?.result) !== String(a.lotId)) return fail(`${a.lot} is lot ${id?.ok ? id.result : `? (${id?.error})`}, make_household reported ${a.lotId}`);
  }
  const at = await io.ag('sim_where', { sim: a.sim }), from = point({ ...at?.result, y: 0 });
  if (!at?.ok || !from) return fail(`${a.sim}: no position (${at?.error ?? JSON.stringify(at?.result)})`);
  const usable: Pt[] = [];
  let firstErr = '';
  for (let i = 0; i < draws; i++) {
    if (io.now() > end) return fail(`deadline of ${a.deadlineS ?? 45} s passed while drawing points (${usable.length} usable)`);
    // the two-argument overload: reflect_call wants every parameter, and the others end in a params sbyte[]
    const r = await io.ag('reflect_call', { path: `${a.lot}.GetRandomPosition`, args: [true, true] });
    const p = r?.ok ? point(r.result) : null;
    if (!r?.ok && !firstErr) firstErr = String(r?.error);
    if (p && flat(p, from) > 3) usable.push(p);
  }
  usable.sort((p, q) => flat(q, from) - flat(p, from));
  const picked: Pt[] = [];
  for (const p of usable) if (picked.length < tries && picked.every(q => flat(p, q) >= 2)) picked.push(p);
  io.log(`walk_target: ${a.sim} stands at ${f2(from.x)},${f2(from.z)}; ${draws} draws on ${a.lot}, ${usable.length} usable, farthest ${usable.length ? f1(flat(usable[0], from)) : '-'} m; route at least ${a.minM} m wanted`);
  if (!picked.length) return fail(`no usable point drawn on ${a.lot} (${draws} draws${firstErr ? `, first error: ${firstErr}` : ''})`);
  const seen: string[] = [];
  for (const [i, c] of picked.entries()) {
    if (io.now() > end) return fail(`deadline of ${a.deadlineS ?? 45} s passed after ${i} candidates: ${seen.join('; ')}`);
    const head = `candidate ${i + 1}/${picked.length} at ${f2(c.x)},${f2(c.z)}: straight ${f1(flat(c, from))} m`;
    const r = await io.ag('sim_route_to', { sim: a.sim, x: c.x, z: c.z });
    const plan = r?.ok ? String(r.result?.plan ?? '') : '';
    const routed = /^Succeeded/.test(plan);
    let len = NaN, verdict = '';
    if (!r?.ok) verdict = `route test error (${r?.error})`;
    else if (!routed) verdict = `no route (${plan})`;
    else {
      const pts = await io.ag('route_points', { step: 50 });
      len = pts?.ok ? num(pts.result?.length) : NaN;
      verdict = !Number.isFinite(len) ? `no route length (${pts?.error ?? JSON.stringify(pts?.result)})` : len >= a.minM ? 'chosen' : `too short (under ${a.minM} m)`;
    }
    const line = `${head}, plan ${plan || '?'}, route ${Number.isFinite(len) ? f1(len) : '?'} m -> ${verdict}`;
    io.log(`walk_target: ${line}`);
    seen.push(line);
    if (verdict !== 'chosen') continue;
    const q = await io.ag('go_here', { sim: a.sim, x: c.x, y: c.y, z: c.z, exact: true });
    if (!q?.ok) return fail(`Go Here to candidate ${i + 1} refused: ${q?.error}`);
    return { ok: true, result: { candidate: i + 1, of: picked.length, x: +f2(c.x), z: +f2(c.z), straight_m: +f1(flat(c, from)), route_m: +f1(len), plan, queue: q.result } };
  }
  return fail(`no candidate of ${picked.length} on ${a.lot} has a route of at least ${a.minM} m for ${a.sim}: ${seen.join('; ')}`);
}

// until.moves: positions of consecutive polls; a silent or failed answer starts over
export type Moves = { times?: number; minM?: number; x?: string; z?: string };
export type MoveState = { last?: { x: number; z: number; t: number }; first?: { x: number; z: number; t: number }; run: number; line: string };
export const newMoves = (): MoveState => ({ run: 0, line: '' });
const at = (o: any, p: string) => p.split('.').reduce((v, k) => v?.[k], o);
// mutant: ["one move is enough", "return s.run >= (m.times ?? 2);", "return s.run >= 1;"]
// mutant: ["standing still counts as a move", "if (d >= (m.minM ?? 0.05))", "if (d >= 0)"]
// mutant: ["a stop does not restart the count", "else { s.run = 0; s.first = p; }", "else { }"]
// mutant: ["silence keeps the count", "if (!res?.ok || !Number.isFinite(p.x) || !Number.isFinite(p.z)) { s.run = 0; s.last = undefined; return false; }", "if (!res?.ok || !Number.isFinite(p.x) || !Number.isFinite(p.z)) { return false; }"]
export function movesSeen(s: MoveState, m: Moves, res: any, now: number): boolean {
  const p = { x: num(at(res?.result, m.x ?? 'x')), z: num(at(res?.result, m.z ?? 'z')), t: now };
  if (!res?.ok || !Number.isFinite(p.x) || !Number.isFinite(p.z)) { s.run = 0; s.last = undefined; return false; }
  if (s.last) {
    const d = flat(p, s.last);
    if (d >= (m.minM ?? 0.05)) s.run++;
    else { s.run = 0; s.first = p; }
  } else s.first = p;
  s.last = p;
  if (s.first && s.run > 0) {
    const dist = flat(p, s.first), sec = (p.t - s.first.t) / 1000;
    s.line = `moved on ${s.run} polls in a row: ${f2(dist)} m in ${sec.toFixed(1)} s${sec > 0 ? ` (${f2(dist / sec)} m/s)` : ''}`;
  }
  return s.run >= (m.times ?? 2);
}

// repro.ts step key "keep": {name: path} keeps a value of the step's answer (a string); a later step names it as {{name}} in any
// string of its args, until or mustMatch (make_household's lot id for walk_target, its lot name for sim_where; a repro cannot
// carry an id between steps otherwise). An unknown name, or no value at the path, fails the step.
// A path written /regex/ keeps group 1 of the answer text instead (a count inside a reflect_call string).
// mutant: ["a regex that does not match is kept", "?.[1] : path", "?.[1] ?? '' : path"]
// mutant: ["a missing value is kept as empty", "if (v === undefined || v === null || typeof v === 'object') throw", "if (false) throw"]
// mutant: ["an unknown name is left as it is", "if (!(k in vars)) throw new Error", "if (false) throw new Error"]
export function keepVars(keep: Record<string, string>, result: unknown, vars: Record<string, string>): string {
  const got: string[] = [];
  for (const [name, path] of Object.entries(keep ?? {})) {
    const re = /^\/(.*)\/(#dec)?$/.exec(path); // #dec: a 0x lot id from a reflect answer, as the decimal id lot_info takes
    let v: any = re ? new RegExp(re[1]).exec(String(result))?.[1] : path ? at(result, path) : result;
    if (re?.[2] && v !== undefined) v = BigInt(v).toString();
    if (v === undefined || v === null || typeof v === 'object') throw new Error(`keep ${name}: no value at ${path || '(answer)'}`);
    vars[name] = String(v);
    got.push(`${name}=${vars[name]}`);
  }
  return got.join(' ');
}
// "cameraFarFrom": {x, z, minM} on a camera step: eye and target read back must be at least minM metres (ground plane) from the point; unknown fails.
export function farFail(far: { x: unknown; z: unknown; minM: number }, result: any): string | null {
  for (const k of ['pos', 'target']) {
    const d = Math.hypot(Number(result?.[k]?.x ?? NaN) - Number(far.x), Number(result?.[k]?.z ?? NaN) - Number(far.z));
    if (!Number.isFinite(d)) return `camera ${k} distance to the lot unknown`;
    if (d < far.minM) return `camera ${k} is ${Math.round(d)} m from the lot, under ${far.minM} m`;
  }
  return null;
}
// Kept values for the next game process (docs/512 §7: the Sim id of an age-up saved by one job, judged by the next; a save must not carry it).
// Repro key "keepTo": <name> writes probe-out/repro-keep/<name>.json after each kept value and drops an older file at the start;
// "keepFrom": <name> reads it. No file: the job that keeps the values did not run or did not get that far, so the repro is hollow.
// mutant: ["an old side file survives the start", "void { rmSync(file, { force: true }); }", "void {}"]
export function keepOpen(file: string): void { rmSync(file, { force: true }); }
export function keepStore(file: string, vars: Record<string, string>): void { mkdirSync(dirname(file), { recursive: true }); writeFileSync(file, JSON.stringify(vars)); }
// mutant: ["a missing side file is no values", "throw new Error(`hollow repro: no kept values", "return {}; new Error(`hollow repro: no kept values"]
export function keepLoad(file: string): Record<string, string> {
  try { return JSON.parse(readFileSync(file, 'utf8')); } catch { throw new Error(`hollow repro: no kept values at ${file} (the repro with this keepTo has to run first)`); }
}
// a step: only args, until and mustMatch are filled (a note may name {{name}} in its text)
// mutant: ["the note is filled too", "for (const k of ['args', 'until', 'mustMatch', 'cameraFarFrom', 'farFrom'])", "for (const k of Object.keys(s))"]
export function fillStep<T extends Record<string, any>>(s: T, vars: Record<string, string>): T {
  const out: Record<string, any> = { ...s };
  for (const k of ['args', 'until', 'mustMatch', 'cameraFarFrom', 'farFrom']) if (k in s) out[k] = fillVars(s[k], vars);
  return out as T;
}
export function fillVars<T>(o: T, vars: Record<string, string>): T {
  const one = (v: any): any => typeof v === 'string' ? v.replace(/\{\{(hex(?:16)?:)?(\w+)\}\}/g, (_, hex: string, k: string) => { if (!(k in vars)) throw new Error(`{{${k}}} was not kept by an earlier step`); return hex ? `0x${BigInt(vars[k]).toString(16).toUpperCase().padStart(hex === 'hex16:' ? 16 : 0, '0')}` : vars[k]; })
    : Array.isArray(v) ? v.map(one) : v && typeof v === 'object' ? Object.fromEntries(Object.entries(v).map(([k, x]) => [k, one(x)])) : v;
  return one(o);
}

async function selfCheck() {
  // a fake agent: a lot of draws, the Sim at 0,0, routes from a table (length = straight x 1.1 unless given)
  const game = (o: { draws?: any[]; plans?: Record<string, string>; lens?: Record<string, number>; lotId?: string; where?: any; goFails?: boolean; slow?: number } = {}) => {
    const calls: { cmd: string; args: any }[] = [], lines: string[] = [];
    let t = 0, d = 0, last = '';
    const io: WalkIO = {
      now: () => t, log: l => lines.push(l),
      ag: async (cmd, args: any = {}) => {
        calls.push({ cmd, args }); t += o.slow ?? 100;
        if (cmd === 'reflect_call' && args.path.endsWith('.LotId.ToString')) return { ok: true, result: o.lotId ?? '77' };
        // the agent's binder on the game's overloads (2, 4, 5 and 6 parameters; from 4 on the last is a params array); the fake takes only the first
        if (cmd === 'reflect_call' && !(args.args?.length === 2 && args.args.every((v: unknown) => typeof v === 'boolean')))
          return { ok: false, error: `no overload of Sims3.Gameplay.Core.Lot.GetRandomPosition takes ${args.args?.length ?? 0} convertible argument(s)` };
        if (cmd === 'reflect_call') { const p = (o.draws ?? [])[d++ % Math.max(1, (o.draws ?? []).length)]; return p instanceof Error ? { ok: false, error: p.message } : { ok: true, result: p === undefined ? null : { $type: 'Sims3.SimIFace.Vector3', ...p } }; }
        if (cmd === 'sim_where') return o.where ?? { ok: true, result: { x: 0, z: 0, routing: false } };
        if (cmd === 'sim_route_to') { last = `${args.x},${args.z}`; return { ok: true, result: { plan: o.plans?.[last] ?? 'Succeeded' } }; }
        if (cmd === 'route_points') return { ok: true, result: { length: o.lens?.[last] ?? Math.hypot(+last.split(',')[0], +last.split(',')[1]) * 1.1, points: [] } };
        if (cmd === 'go_here') return o.goFails ? { ok: false, error: 'could not queue Go Here' } : { ok: true, result: [{ name: 'Go Here' }] };
        return { ok: false, error: `unknown ${cmd}` };
      } };
    return { io, calls, lines };
  };
  const P = (x: number, z: number, y = 5) => ({ x, y, z });
  const A: WalkArgs = { sim: 'Bo SaveSm', lot: '@household.LotHome', lotId: '77', minM: 12 };
  { // the farthest draw is planned first and ordered at that very point
    const g = game({ draws: [P(5, 0), P(20, 0), P(1, 1), P(0, 15)] });
    const r = await walkTarget(A, g.io);
    assert.ok(r.ok); assert.equal((r as any).result.candidate, 1); assert.equal((r as any).result.x, 20);
    const go = g.calls.find(c => c.cmd === 'go_here')!;
    assert.deepEqual(go.args, { sim: 'Bo SaveSm', x: 20, y: 5, z: 0, exact: true }, 'the tested point, exact');
    const route = g.calls.filter(c => c.cmd === 'sim_route_to');
    assert.deepEqual(route.map(c => [c.args.x, c.args.z]), [[20, 0]], 'one route test');
    assert.equal(g.calls.filter(c => c.cmd === 'reflect_call').length, 25, 'lot id + 24 draws');
    assert.match(g.lines.join('\n'), CHOSEN); assert.equal(CHOSEN.exec(g.lines.join('\n'))![1], '1');
    assert.match(g.lines[0], /^walk_target: Bo SaveSm stands at 0\.00,0\.00; 24 draws on @household\.LotHome, \d+ usable, farthest 20\.0 m/);
    assert.ok(g.calls.findIndex(c => c.cmd === 'sim_route_to') < g.calls.findIndex(c => c.cmd === 'go_here'), 'route test before the order');
  }
  { // the old call shape (run ssm4, 2026-12-15): the fake binds like the agent, three arguments fit no overload
    const g = game({ draws: [P(20, 0)] }), call = (args: unknown[]) => g.io.ag('reflect_call', { path: '@household.LotHome.GetRandomPosition', args });
    assert.match((await call([true, true, 'LotTerrain'])).error, /takes 3 convertible/); assert.ok((await call([true, true])).ok);
  }
  { // failed plans and short routes are logged and skipped; at most 5 candidates, each 2 m apart
    const draws = [P(30, 0), P(29.5, 0), P(0, 29), P(-28, 0), P(0, -27), P(20, 20), P(-20, 20)];
    const g = game({ draws, plans: { '30,0': 'FailedBecauseNoDestinationSpecified', '0,29': 'Succeeded' }, lens: { '0,29': 8, '-28,0': 11.9 } });
    const r = await walkTarget({ ...A, tries: 9 }, g.io);
    assert.ok(r.ok);
    const tested = g.calls.filter(c => c.cmd === 'sim_route_to').map(c => `${c.args.x},${c.args.z}`);
    assert.deepEqual(tested, ['30,0', '0,29', '20,20'], 'farthest first, the twin 0.5 m away skipped');
    assert.match(g.lines[1], /candidate 1\/5 at 30\.00,0\.00: straight 30\.0 m, plan FailedBecauseNoDestinationSpecified, route \? m -> no route/);
    assert.match(g.lines[2], /candidate 2\/5 .* route 8\.0 m -> too short \(under 12 m\)/);
    assert.equal((r as any).result.candidate, 3, 'the third one');
    const r2 = await walkTarget({ ...A, tries: 9 }, game({ draws, plans: Object.fromEntries(draws.map(p => [`${p.x},${p.z}`, 'FailedNoPath'])) }).io);
    assert.ok(!r2.ok); assert.match((r2 as any).error, /^hollow: no candidate of 5 on @household\.LotHome has a route of at least 12 m for Bo SaveSm: candidate 1\/5/);
  }
  { // no usable draw: Invalid, at the Sim's feet, a failed reflect
    const r = await walkTarget(A, game({ draws: [P(3e38, 3e38), P(1, 1), new Error('no overload')] }).io);
    assert.ok(!r.ok); assert.match((r as any).error, /^hollow: no usable point drawn on @household\.LotHome \(24 draws, first error: no overload\)/);
  }
  { // another lot, no position, a refused order, a bad call, the deadline
    assert.match(((await walkTarget(A, game({ lotId: '78', draws: [P(20, 0)] }).io)) as any).error, /is lot 78, make_household reported 77/);
    assert.ok((await walkTarget({ ...A, lotId: undefined }, game({ lotId: '78', draws: [P(20, 0)] }).io)).ok, 'no lotId: no check');
    assert.match(((await walkTarget(A, game({ where: { ok: false, error: 'no Sim' }, draws: [P(20, 0)] }).io)) as any).error, /no position \(no Sim\)/);
    assert.match(((await walkTarget(A, game({ goFails: true, draws: [P(20, 0)] }).io)) as any).error, /Go Here to candidate 1 refused/);
    assert.match(((await walkTarget({ ...A, minM: 0 }, game().io)) as any).error, /needs sim, lot/);
    assert.match(((await walkTarget(A, game({ slow: 5000, draws: [P(20, 0)] }).io)) as any).error, /deadline of 45 s passed while drawing/);
    assert.match(((await walkTarget({ ...A, draws: 5 }, game({ slow: 5000, draws: [P(20, 0), P(0, 20), P(-20, 0), P(0, -20), P(14, 14)], plans: { '20,0': 'Fail' , '0,20': 'Fail', '-20,0': 'Fail', '0,-20': 'Fail', '14,14': 'Fail' } }).io)) as any).error, /deadline of 45 s passed after \d candidates/);
  }
  { // moves: two changes in a row, a stop starts over, silence starts over, the speed line
    const s = newMoves(), m = { times: 2, minM: 0.05 }, w = (x: number, z = 0) => ({ ok: true, result: { x, z, routing: true } });
    assert.equal(movesSeen(s, m, w(0), 0), false); assert.equal(movesSeen(s, m, w(1), 500), false); assert.equal(movesSeen(s, m, w(1.02), 1000), false, 'a stop');
    assert.equal(movesSeen(s, m, w(2), 1500), false); assert.equal(movesSeen(s, m, { ok: false, error: 'silent' }, 2000), false, 'silence');
    assert.equal(movesSeen(s, m, w(3), 2500), false); assert.equal(movesSeen(s, m, w(4), 3000), false); assert.equal(movesSeen(s, m, w(5), 3500), true);
    assert.equal(s.line, 'moved on 2 polls in a row: 2.00 m in 1.0 s (2.00 m/s)');
    const one = newMoves(); movesSeen(one, { times: 1 }, w(0), 0); assert.equal(movesSeen(one, { times: 1 }, w(0, 1), 1000), true);
    assert.equal(movesSeen(newMoves(), m, { ok: true, result: { routing: true } }, 0), false, 'no position');
    const nested = newMoves(), n = (x: number) => ({ ok: true, result: { pos: { a: x, b: 0 } } }), mm = { x: 'pos.a', z: 'pos.b' };
    movesSeen(nested, mm, n(0), 0); movesSeen(nested, mm, n(1), 1); assert.equal(movesSeen(nested, mm, n(2), 2), true, 'nested paths');
  }
  { // keep and {{name}}
    const vars: Record<string, string> = {};
    assert.equal(keepVars({ lot: 'lot_id', name: 'lot' }, { lot_id: '123456789012345678', lot: '5 Main St' }, vars), 'lot=123456789012345678 name=5 Main St');
    assert.deepEqual(fillVars({ cmd: 'x', args: { lotId: '{{lot}}', n: 3, l: ['a{{name}}'] }, until: { all: [{ path: 'lot', equals: '{{name}}' }] }, mustMatch: '"lot":"{{lot}}"' }, vars),
      { cmd: 'x', args: { lotId: '123456789012345678', n: 3, l: ['a5 Main St'] }, until: { all: [{ path: 'lot', equals: '5 Main St' }] }, mustMatch: '"lot":"123456789012345678"' });
    assert.equal(fillVars('{{hex:id}}', { id: '255' }), '0xFF');
    assert.equal(fillVars('{{hex16:id}}', { id: '255' }), '0x00000000000000FF'); // recloud lines print lot ids as X16
    assert.throws(() => fillVars({ a: '{{nope}}' }, vars), /\{\{nope\}\} was not kept/);
    assert.throws(() => keepVars({ x: 'missing' }, { lot: 1 }, vars), /keep x: no value at missing/);
    assert.throws(() => keepVars({ x: 'o' }, { o: { a: 1 } }, vars), /no value at o/);
    assert.equal(keepVars({ n: '/ urns (\\d+) /' }, 'lost 0 urns 12 ghost 12', vars), 'n=12');
    assert.throws(() => keepVars({ n: '/ urns (\\d+) /' }, 'lost 0', vars), /keep n: no value/);
    const st = { cmd: 'make', note: 'keeps {{nope}}', args: { a: '{{lot}}' }, until: { all: [{ equals: '{{lot}}' }] }, mustMatch: '{{lot}}' };
    assert.deepEqual(fillStep(st, vars), { cmd: 'make', note: 'keeps {{nope}}', args: { a: '123456789012345678' }, until: { all: [{ equals: '123456789012345678' }] }, mustMatch: '123456789012345678' }, 'the note stays as written');
    assert.deepEqual(fillStep({ cmd: 'x', cameraFarFrom: { x: '{{a}}', z: 0, minM: 1 } }, { a: '9' }).cameraFarFrom, { x: '9', z: 0, minM: 1 });
    assert.deepEqual(Object.keys(fillStep({ cmd: 'x' }, vars)), ['cmd'], 'no keys added'); assert.throws(() => fillStep({ cmd: 'x', args: { a: '{{nope}}' } }, vars), /nope/);
    assert.equal(keepVars({ whole: '' }, 'abc', vars), 'whole=abc'); assert.deepEqual(fillVars({ a: 'plain {x}' }, {}), { a: 'plain {x}' });
  }
  { // keepTo / keepFrom
    const d = mkdtempSync(join(tmpdir(), 'keep-')), f = join(d, 'sub', 'a.json');
    try {
      assert.throws(() => keepLoad(f), /^Error: hollow repro: no kept values/);
      keepStore(f, { fix: 'fix:18446744073709551615:16' }); assert.deepEqual(keepLoad(f), { fix: 'fix:18446744073709551615:16' });
      keepOpen(f); assert.throws(() => keepLoad(f), /hollow repro/, 'an older file is dropped'); keepOpen(f);
    } finally { rmSync(d, { recursive: true, force: true }); }
  }
  { // every command the fake agent got is one reach-check.ts looks for
    const g = game({ draws: [P(20, 0)] }); await walkTarget(A, g.io);
    assert.deepEqual([...new Set(g.calls.map(c => c.cmd))].sort(), [...WALK_OPS].sort());
  }
  assert.equal(farFail({ x: '1000', z: '0', minM: 700 }, { pos: { x: 0, z: 0 }, target: { x: -200, z: 0 } }), null);
  assert.match(farFail({ x: '500', z: '0', minM: 700 }, { pos: { x: 0, z: 0 }, target: { x: -200, z: 0 } })!, /pos is 500 m/);
  assert.match(farFail({ x: '1000', z: '0', minM: 700 }, { pos: { x: 0, z: 0 } })!, /target distance to the lot unknown/);
  { const v: Record<string, string> = {}; keepVars({ lot: '/lot=(0x[0-9A-F]+)/#dec' }, 'lot=0xB0000000000000F1', v); assert.equal(v.lot, '12682136550675316977'); }
  console.log('walk-target self-check ok');
}

if (process.argv.includes('--self-check') && /walk-target\.ts$/.test(process.argv[1] ?? '')) await selfCheck();
