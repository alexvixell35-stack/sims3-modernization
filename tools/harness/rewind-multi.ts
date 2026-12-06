// Several snapshots of one world on the RTX Remix bridge (docs/270 §48). queue.ts run.script job, game in world, Bin with a
// rewind-mode bridge pair: snapshot a, play --run-s, snapshot b, then rewinds to a, b and a again, --run-s of play before each.
// Every op goes through queue-rewind.ts rewindSession (settle, park, probe out, steady thread set), as a queue rewind group's does.
// PASS: both snapshots taken, every rewind verified by the tool (memory hash equal) with the sim clock read after it within
// --clock-min of the clock read after its snapshot, the points at least 2 x --clock-min apart, and the game answers at the end.
// The bridge pair needs slots (Apex patch 0017, cooperation block version 2): with an older pair the tool keeps one bridge
// state, drops a at snapshot b (bridgeSlotsDropped), and the rewind to a is refused.
//   node tools/harness/rewind-multi.ts [--run-s 90] [--clock-min 10] [--port 47891] [--tag t]
//   node tools/harness/rewind-multi.ts --self-check
import assert from 'node:assert/strict';
import { appendFileSync, copyFileSync, existsSync, mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { BIN } from './game-exe.ts';
import { COMBASE_KEPT, rewindSession, SETTLE_S, type Op } from './queue-rewind.ts';
import { EXE, pidOf, REWIND_ON } from './rewind-smoke.ts';

const ROOT = resolve(import.meta.dirname, '..', '..');
const sleep = (ms: number) => new Promise(r => setTimeout(r, ms));
export const STEPS = ['snapshot a', 'snapshot b', 'rewind a', 'rewind b', 'rewind a'] as const;

// One step's problem, '' when it is fine. clock = sim minutes read right after the op; at = the clocks read after the snapshots.
export function judge(step: string, op: Op, clock: number | undefined, at: Record<string, number | undefined>, tol: number): string {
  const [c, p] = step.split(' ');
  if (op.code) return `code ${op.code}: ${op.why.join('; ').slice(0, 300)}`;
  if (typeof clock !== 'number') return 'no sim clock from the agent';
  if (c === 'snapshot') return p === 'b' && Math.abs(clock - (at.a ?? clock)) < 2 * tol ? `points too close: a ${at.a}, b ${clock} sim minutes` : '';
  const want = at[p];
  return typeof want !== 'number' ? `no clock for snapshot ${p}` : Math.abs(clock - want) > tol ? `sim clock ${clock}, ${want} at snapshot ${p}` : '';
}

function selfCheck() {
  const ok: Op = { code: 0, why: [], ms: 1 }, at = { a: 480, b: 600 };
  assert.equal(judge('snapshot a', ok, 480, {}, 10), '');
  assert.equal(judge('snapshot b', ok, 600, { a: 480 }, 10), '');
  assert.match(judge('snapshot b', ok, 495, { a: 480 }, 10), /too close/);
  assert.equal(judge('rewind a', ok, 484.5, at, 10), '', 'a few seconds of play after the op');
  assert.match(judge('rewind a', ok, 700, at, 10), /sim clock 700, 480 at snapshot a/, 'the clock did not go back');
  assert.match(judge('rewind b', ok, 482, at, 10), /600 at snapshot b/, 'went back to the wrong point');
  assert.match(judge('rewind a', { code: 2, why: ['no snapshot a is held'], ms: 1 }, 700, at, 10), /^code 2: no snapshot a/);
  assert.match(judge('rewind a', ok, undefined, at, 10), /no sim clock/);
  assert.equal(STEPS.filter(s => s.startsWith('rewind')).map(s => s.split(' ')[1]).join(''), 'aba', 'both orders');
  console.log('rewind-multi self-check: ok');
}

async function main() {
  const { values } = parseArgs({ options: { 'run-s': { type: 'string', default: '90' }, 'clock-min': { type: 'string', default: '10' },
    port: { type: 'string', default: '47891' }, tag: { type: 'string' }, 'self-check': { type: 'boolean' } } });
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
  const rw = rewindSession(pidOf('TS3W.exe'), { agent, get, log: say, settleS: kept ? 0 : SETTLE_S, settleBusy: kept, later: 3 });
  const clock = async () => (await agent('time'))?.result?.minutes_total as number | undefined;
  const at: Record<string, number | undefined> = {}, bad: string[] = [];
  let ended = false;
  for (const step of STEPS) {
    if (step !== STEPS[0]) await sleep(Number(values['run-s']) * 1000);
    const [c, p] = step.split(' '), before = await clock();
    const op = c === 'snapshot' ? await rw.snapshot(p) : await rw.rewind(p);
    const now = op.code === 3 ? undefined : await clock();
    if (c === 'snapshot') at[p] = now;
    const why = judge(step, op, now, at, tol);
    appendFileSync(file, JSON.stringify({ utc: new Date().toISOString(), step, code: op.code, ms: op.ms, why: op.why, clockBefore: before, clock: now, stats: op.row?.stats ?? {} }) + '\n');
    say(`${step}: code ${op.code} in ${op.ms} ms, sim clock ${before} -> ${now}${c === 'rewind' ? ` (snapshot ${p}: ${at[p]})` : ''}; stats ${JSON.stringify(op.row?.stats ?? {})}`);
    ended = op.code === 3;
    if (why) { bad.push(`${step}: ${why}`); break; }
  }
  if (!ended) { const l = await rw.list(); for (const n of l.notes ?? []) say(`held: ${n}`); }
  const exit = await rw.quit();
  let alive = !ended;
  if (alive) {
    await sleep(20000);
    const st = await agent('game_state');
    alive = !!st?.ok && !!st.result?.in_world;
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
