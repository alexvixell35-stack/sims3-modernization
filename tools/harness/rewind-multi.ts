// Several snapshots of one world on the RTX Remix bridge (docs/270 §49). queue.ts run.script job, game in world, Bin with a
// rewind-mode bridge pair: snapshot a, play --run-s, snapshot b, then rewinds to a, b and a again, --run-s of play before each.
// Every op goes through queue-rewind.ts rewindSession (settle, park, probe out, steady thread set), as a queue rewind group's does.
// PASS: both snapshots taken, every rewind verified by the tool (memory hash equal) with the sim clock read after it within
// --clock-min of the clock read after its snapshot, the points at least 2 x --clock-min apart, and the game answers at the end.
// The bridge pair needs slots (Apex patch 0017, cooperation block version 2): with an older pair the tool keeps one bridge
// state, drops a at snapshot b (bridgeSlotsDropped), and the rewind to a is refused.
// --world2 <save>: before snapshot b the game goes to the main menu and loads that save in the same process, so the rewinds
// cross worlds (B -> A -> B -> A); each rewind must also bring back its snapshot's save (game_state load_file).
//   node tools/harness/rewind-multi.ts [--run-s 90] [--clock-min 10] [--world2 Baseline-SV-Spring.sims3] [--port 47891] [--tag t]
//   node tools/harness/rewind-multi.ts --self-check
import assert from 'node:assert/strict';
import { appendFileSync, copyFileSync, existsSync, mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { dumpHungGame } from './game-alive.ts';
import { BIN } from './game-exe.ts';
import { sameSave } from './load-split.ts';
import { COMBASE_KEPT, rewindSession, SETTLE_S, type Op } from './queue-rewind.ts';
import { untilMenuSettled } from './repro-loop.ts';
import { EXE, pidOf, REWIND_ON } from './rewind-smoke.ts';

const ROOT = resolve(import.meta.dirname, '..', '..');
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
export const STEPS = ['snapshot a', 'snapshot b', 'rewind a', 'rewind b', 'rewind a'] as const;

// Where the game is right after an op: sim minutes (agent time) and the loaded save (game_state load_file).
export type Point = { clock?: number; world?: string };

// One step's problem, '' when it is fine. now = read right after the op; at = what was read right after each snapshot.
export function judge(step: string, op: Op, now: Point, at: Record<string, Point>, tol: number): string {
  const [c, p] = step.split(' ');
  if (op.code) return `code ${op.code}: ${op.why.join('; ').slice(0, 300)}`;
  if (typeof now.clock !== 'number') return 'no sim clock from the agent';
  if (c === 'snapshot') {
    const a = at.a ?? {};
    return p === 'b' && a.world === now.world && Math.abs(now.clock - (a.clock ?? now.clock)) < 2 * tol ? `points too close: a ${a.clock}, b ${now.clock} sim minutes` : '';
  }
  const want = at[p] ?? {};
  if (want.world !== now.world) return `world ${now.world}, ${want.world} at snapshot ${p}`;
  return typeof want.clock !== 'number' ? `no clock for snapshot ${p}` : Math.abs(now.clock - want.clock) > tol ? `sim clock ${now.clock}, ${want.clock} at snapshot ${p}` : '';
}

function selfCheck() {
  const ok: Op = { code: 0, why: [], ms: 1 }, BP = 'Baseline-BP-Spring.sims3', SV = 'Baseline-SV-Spring.sims3';
  const at = { a: { clock: 480, world: BP }, b: { clock: 600, world: BP } };
  assert.equal(judge('snapshot a', ok, { clock: 480, world: BP }, {}, 10), '');
  assert.equal(judge('snapshot b', ok, { clock: 600, world: BP }, { a: at.a }, 10), '');
  assert.match(judge('snapshot b', ok, { clock: 495, world: BP }, { a: at.a }, 10), /too close/);
  assert.equal(judge('snapshot b', ok, { clock: 485, world: SV }, { a: at.a }, 10), '', 'another world: its clock may be anywhere');
  assert.equal(judge('rewind a', ok, { clock: 484.5, world: BP }, at, 10), '', 'a few seconds of play after the op');
  assert.match(judge('rewind a', ok, { clock: 700, world: BP }, at, 10), /sim clock 700, 480 at snapshot a/, 'the clock did not go back');
  assert.match(judge('rewind b', ok, { clock: 482, world: BP }, at, 10), /600 at snapshot b/, 'went back to the wrong point');
  const two = { a: at.a, b: { clock: 481, world: SV } };
  assert.match(judge('rewind a', ok, { clock: 481, world: SV }, two, 10), /world Baseline-SV-Spring.sims3, Baseline-BP-Spring.sims3 at snapshot a/, 'still in the other world');
  assert.equal(judge('rewind b', ok, { clock: 483, world: SV }, two, 10), '');
  assert.match(judge('rewind a', { code: 2, why: ['no snapshot a is held'], ms: 1 }, { clock: 700, world: BP }, at, 10), /^code 2: no snapshot a/);
  assert.match(judge('rewind a', ok, { world: BP }, at, 10), /no sim clock/);
  assert.equal(STEPS.filter(s => s.startsWith('rewind')).map(s => s.split(' ')[1]).join(''), 'aba', 'both orders');
  console.log('rewind-multi self-check: ok');
}

async function main() {
  const { values } = parseArgs({ options: { 'run-s': { type: 'string', default: '90' }, 'clock-min': { type: 'string', default: '10' },
    port: { type: 'string', default: '47891' }, tag: { type: 'string' }, world2: { type: 'string' }, 'self-check': { type: 'boolean' } } });
  if (values['self-check']) return selfCheck();
  if (!existsSync(EXE)) throw new Error(`${EXE} missing: run tools/harness/rewind/build.cmd first`);
  const tag = values.tag ?? new Date().toISOString().slice(0, 16).replace(/[-:T]/g, ''), out = join(ROOT, 'probe-out', 'rewind');
  mkdirSync(out, { recursive: true });
  const file = join(out, `${tag}-multi.jsonl`), tol = Number(values['clock-min']);
  const get = async (p: string, timeoutMs = 20000) => {
    try { return await (await fetch(`http://127.0.0.1:${values.port}/${p}`, { signal: AbortSignal.timeout(timeoutMs) })).json() as any; } catch { return null; }
  };
  const agent = (cmd: string, args?: object) => { const q = new URLSearchParams({ cmd, timeout: '8000' }); if (args) q.set('args', JSON.stringify(args)); return get(`agent?${q}`); };
  const say = (m: string) => console.log(`rewind-multi: ${m}`);
  const conf = join(BIN, 'bridge.conf');
  if (!existsSync(conf) || !REWIND_ON.test(readFileSync(conf, 'utf8'))) { say(`FAIL (no rewindMode = True in ${conf}: wrong Bin state)`); process.exit(1); }
  const log = join(BIN, 'ts3native.log'), kept = existsSync(log) && COMBASE_KEPT.test(readFileSync(log, 'latin1'));
  const rw = rewindSession(pidOf('TS3W.exe'), { agent, get, log: say, settleS: kept ? 0 : SETTLE_S, settleBusy: kept, later: 3,
    flags: ['--game-folder'] }); // a world load empties EA's CurrentGame.sims3: each snapshot keeps it (docs/270 §49.2)
  const point = async (): Promise<Point> => {
    const t = await agent('time'), g = await agent('game_state'), f = g?.result?.load_file;
    return { clock: t?.result?.minutes_total, world: typeof f === 'string' ? f.split(/[\\/]/).pop() : undefined };
  };
  // --world2: the second snapshot is of another save, loaded in this game process from the main menu (docs/270 §49.5 item 1)
  const toWorld = async (save: string): Promise<string> => {
    const m = await agent('main_menu');
    if (!m?.ok) return `main_menu: ${m?.error ?? 'no answer'}`;
    // out of the world, then EA's own settle (repro.ts does the same). Not load-split's atMenu: the agent keeps load_file after
    // a world quit, so its empty load_file (a first launch) never comes here (two-world runs 1 and 2, 12-06: the game was at the
    // menu, answering, main thread idle, and the wait ran out). A real hang still gets the last answer and the game's stacks
    let g: any;
    for (let t = Date.now(); !((g = await agent('game_state'))?.ok && g.result?.in_world === false && !g.result?.shutting_down); await sleep(2000))
      if (Date.now() - t > 300000) return `not out of the world 300 s after main_menu (last game_state ${JSON.stringify(g?.result ?? g?.error ?? null).slice(0, 200)}); ${dumpHungGame('rewind-multi world switch')}`;
    const settle = await untilMenuSettled(agent, { sleep, now: Date.now, log: say });
    if (settle) return settle;
    const l = await agent('load_save', { file: save });
    if (!l?.ok) return `load_save ${save}: ${l?.error ?? 'no answer'}`;
    for (let t = Date.now(); ; await sleep(5000)) {
      const g = await agent('game_state');
      if (g?.ok && g.result?.in_world && sameSave(save, g.result.load_file) && !g.result.modal) break;
      if (Date.now() - t > 900000) return `${save} not in world 900 s after load_save (${JSON.stringify(g?.result ?? g?.error ?? null).slice(0, 200)})`;
    }
    const sp = await agent('set_speed', { speed: 'normal' });
    say(`in world ${save} (this process's second load)${sp?.ok ? '' : `; set_speed normal: ${sp?.error}`}`);
    return '';
  };
  const at: Record<string, Point> = {}, bad: string[] = [];
  let ended = false;
  // the queue hands the world over paused: without play the points are one sim minute (first run 12-06: both 20873.4)
  const sp = await agent('set_speed', { speed: 'normal' });
  if (!sp?.ok) say(`set_speed normal: ${sp?.error ?? 'no answer'}`);
  for (const step of STEPS) {
    if (step === 'snapshot b' && values.world2) { const w = await toWorld(values.world2); if (w) { bad.push(`world switch: ${w}`); break; } }
    if (step !== STEPS[0]) await sleep(Number(values['run-s']) * 1000);
    const [c, p] = step.split(' '), before = await point();
    const op = c === 'snapshot' ? await rw.snapshot(p) : await rw.rewind(p);
    const now = op.code === 3 ? {} : await point();
    if (c === 'snapshot') at[p] = now;
    const why = judge(step, op, now, at, tol);
    appendFileSync(file, JSON.stringify({ utc: new Date().toISOString(), step, code: op.code, ms: op.ms, why: op.why, before, now, stats: op.row?.stats ?? {}, notes: op.row?.notes ?? [] }) + '\n');
    say(`${step}: code ${op.code} in ${op.ms} ms, ${before.world} ${before.clock} -> ${now.world} ${now.clock}${c === 'rewind' ? ` (snapshot ${p}: ${at[p]?.world} ${at[p]?.clock})` : ''}; stats ${JSON.stringify(op.row?.stats ?? {})}`);
    ended = op.code === 3;
    if (why) { bad.push(`${step}: ${why}`); break; }
  }
  if (!ended) { const l = await rw.list(); for (const n of l.notes ?? []) say(`held: ${n}`); }
  const exit = await rw.quit();
  let alive = !ended;
  if (alive) {
    await sleep(20000);
    const st = await agent('game_state');
    alive = !!st?.ok;  // answers; out of a world is its own failure, not "does not answer" (two-world run 1 said that at the menu)
    if (alive && !st.result?.in_world && !bad.length) bad.push('not in a world at the end');
  }
  // the bridge's [Rewind] lines with the slot of each Op; the Bin copy goes when the job puts Bin back
  for (const b of ['bridge32.log', 'bridge64.log']) {
    const src = join(BIN, 'rtx-remix', 'logs', b);
    if (existsSync(src)) copyFileSync(src, join(out, `${tag}-multi-${b}`));
  }
  const pass = alive && exit !== 3 && !bad.length;
  say(`${pass ? 'PASS' : 'FAIL'} (tool exit ${exit}, game ${alive ? 'answers' : ended ? 'ended by the tool' : 'does not answer'}${bad.length ? `; ${bad.join('; ')}` : ''}); rows in ${file}`);
  process.exit(pass ? 0 : 1);
}

if (import.meta.filename === resolve(process.argv[1] ?? '')) await main();
