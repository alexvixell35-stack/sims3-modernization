// Local repro step "fire_watch" (docs/1055, fire-clip rounds proof, test tooling only, no game change). Self-check: no args or `node tools/harness/fire-watch.ts` runs the offline self-test cases.
// One call = one round's watch: every everyS seconds it reads the household (list_sims), each in-world Sim (sim_where: interaction,
// routing, standing, x, z), the fire status (start_room_fire status) and the fireclip counters (patches), and every detailsEvery
// ticks each Sim's moodlets and queue (sim_details). The answer carries all ticks, so the full result lands in <pre>-repro.jsonl;
// fire-round-report.ts reads that file. phase "start": one tick with details, no waiting (the roster at the round start).
// phase "watch": ticks until the fires are out for settleS seconds, or maxS (outAt = first tick with burning 0 that stayed 0).
// Reads only; never changes a Sim, never a switch. Agent commands it sends: FW_OPS (reach-check.ts requires them).
export const FW_OPS = ['list_sims', 'sim_where', 'sim_details', 'start_room_fire', 'patches'];
export type FwIO = { ag: (c: string, a?: object, ms?: number) => Promise<any>; sleep: (ms: number) => Promise<unknown>; now: () => number };
export type FwArgs = { round: number; arm: 'on' | 'off'; phase?: 'start' | 'watch'; everyS?: number; maxS?: number; settleS?: number; detailsEvery?: number };
const COUNTERS = ['cases', 'would', 'near_walks', 'normal_place', 'clip_room', 'clip_any', 'snaps', 'snaps_faded', 'put_out', 'errors', 'react_repaired', 'react_would', 'react_kept', 'react_flee', 'react_ring', 'react_stay'];
export const FIRE_WORDS = /fire|burn|singe|scorch|smoke|panic|death|dying/i;

// Pure: the tick where the fires went out and stayed out (settleS), or null.
export function outAt(ticks: { t: number; fires: number | null }[], settleS: number): number | null {
  for (let i = 0; i < ticks.length; i++) {
    if (ticks[i].fires !== 0) continue;
    if (ticks.slice(i).every(x => x.fires === 0) && ticks[ticks.length - 1].t - ticks[i].t >= settleS) return ticks[i].t;
  }
  return null;
}

// Pure: distance (m, flat) from a Sim to the nearest burning fire, 1 decimal.
export const nearest = (x: number, z: number, fires: number[][]) => Math.round(Math.min(...fires.map(f => Math.hypot(f[0] - x, f[1] - z))) * 10) / 10;

export async function fireWatch(a: FwArgs, io: FwIO): Promise<{ ok: true; result: any } | { ok: false; error: string }> {
  if (!Number.isFinite(a?.round) || (a.arm !== 'on' && a.arm !== 'off')) return { ok: false, error: 'fire_watch: round (number) and arm (on|off) are required' };
  const every = (a.everyS ?? 2) * 1000, maxMs = (a.phase === 'start' ? 0 : a.maxS ?? 45) * 1000, settle = a.settleS ?? 6, dEvery = a.detailsEvery ?? 3;
  const t0 = io.now(), ticks: any[] = [];
  let last: any = null, n = 0;
  for (;;) {
    const t = (io.now() - t0) / 1000, tk: any = { t: Math.round(t * 10) / 10 };
    const fs = await io.ag('start_room_fire', { status: true }).catch(() => null);
    tk.fires = fs?.ok ? fs.result?.burning ?? null : null; tk.inRoom = fs?.ok ? fs.result?.burning_in_room ?? null : null; tk.putOut = fs?.ok ? fs.result?.put_out_by_sims ?? null : null;
    const fpos: number[][] = fs?.ok && Array.isArray(fs.result?.fire_pos) ? fs.result.fire_pos : [];
    if (fpos.length) tk.fp = fpos.length;
    const pc = await io.ag('patches').catch(() => null);
    if (pc?.ok) { const c: Record<string, number> = {}; for (const k of COUNTERS) c[k] = Number(pc.result?.[`fireclip_${k}`] ?? 0); /* flee, ring, stay exist only in the stuck-fix build: 0 before */ if (JSON.stringify(c) !== JSON.stringify(last)) { tk.c = c; last = c; } }
    const ls = await io.ag('list_sims', { scope: 'household' }).catch(() => null);
    tk.sims = [];
    for (const s of (ls?.ok ? ls.result : []) as any[]) {
      const row: any = { n: s.name, id: s.id, in: !!s.in_world, sel: s.selectable === true, ghost: s.ghost === true };
      if (row.in) {
        const w = await io.ag('sim_where', { sim: String(s.id) }).catch(() => null);
        if (w?.ok) { Object.assign(row, { i: w.result.interaction, r: w.result.routing, st: w.result.standing, x: w.result.x, z: w.result.z }); if (fpos.length && Number.isFinite(row.x) && Number.isFinite(row.z)) row.d = nearest(row.x, row.z, fpos); } else row.err = String(w?.error ?? 'no answer').slice(0, 80);
        if (a.phase === 'start' || n % dEvery === 0) {
          const d = await io.ag('sim_details', { sim: String(s.id) }, 15000).catch(() => null);
          if (d?.ok) { row.b = (d.result.moodlets ?? []).map((m: any) => m.name).filter((x: string) => FIRE_WORDS.test(x)); row.q = (d.result.queue ?? []).map((q: any) => q.name).slice(0, 4); }
        }
      }
      tk.sims.push(row);
    }
    ticks.push(tk); n++;
    if (io.now() - t0 >= maxMs) break;
    if (outAt(ticks, settle) !== null) break;
    await io.sleep(every); // selftest-pure-ok: injected io.sleep, not the clock
  }
  return { ok: true, result: { round: a.round, arm: a.arm, phase: a.phase ?? 'watch', outAt: outAt(ticks, settle), capped: outAt(ticks, settle) === null && a.phase !== 'start', ticks } };
}

// selftest: node tools/harness/fire-watch.ts
if (process.argv[1]?.endsWith('fire-watch.ts')) {
  const { strict: assert } = await import('node:assert');
  const T = (...f: (number | null)[]) => f.map((fires, i) => ({ t: i * 2, fires }));
  // mutant: ["settle needs the full window","ticks[ticks.length - 1].t - ticks[i].t >= settleS","ticks[ticks.length - 1].t - ticks[i].t > settleS"]
  // mutant: ["nearest takes the farthest","Math.min(...fires.map","Math.max(...fires.map"]
  // mutant: ["dead Sim is sampled","if (row.in) {","if (true) {"]
  // mutant: ["details never after start","n % dEvery === 0","false"]
  // mutant: ["start phase keeps watching","a.phase === 'start' ? 0 : a.maxS ?? 45","a.maxS ?? 45"]
  // mutant: ["bad round accepted","if (!Number.isFinite(a?.round) ||","if (false ||"]
  // mutant: ["counters every tick","JSON.stringify(c) !== JSON.stringify(last)","true"]
  // mutant: ["watch ignores out","if (outAt(ticks, settle) !== null) break;","if (false) break;"]
  // mutant: ["a burst that relit counts as out", "ticks.slice(i).every(x => x.fires === 0)", "true"]
  assert.equal(outAt(T(5, 3, 0, 0, 0, 0), 6), 4, 'out at t 4, stayed 0 for 6 s');
  assert.equal(outAt(T(5, 0, 2, 0, 0, 0, 0, 0), 6), 6, 'a relit fire resets');
  assert.equal(outAt(T(5, 3, 0, 0), 6), null, 'not settled yet');
  assert.equal(outAt(T(5, null, 0, 0, 0, 0), 6), 4, 'unreadable tick is not out');
  assert.equal(nearest(0, 0, [[3, 4], [30, 40]]), 5);
  const calls: string[] = []; let clock = 0, fires = 3;
  const io: FwIO = { now: () => clock, sleep: async ms => { clock += ms; if (clock >= 6000) fires = 0; }, ag: async (c, a: any) => { calls.push(c);
    if (c === 'start_room_fire') return { ok: true, result: { burning: fires, burning_in_room: fires, put_out_by_sims: 0, fire_pos: [[4, 2]] } };
    if (c === 'patches') return { ok: true, result: { fireclip_react_repaired: 2 } };
    if (c === 'list_sims') return { ok: true, result: [{ name: 'A', id: '1', in_world: true, selectable: true }, { name: 'B', id: '2', in_world: false, ghost: true }] };
    if (c === 'sim_where') return { ok: true, result: { interaction: 'Fire!!!', routing: false, standing: true, x: 2, z: 2 } };
    return { ok: true, result: { moodlets: [{ name: 'On Fire' }, { name: 'Happy' }], queue: [{ name: 'Fire!!!' }] } }; } };
  const r: any = await fireWatch({ round: 1, arm: 'on' }, io);
  assert.ok(r.ok && r.result.outAt === 6 && !r.result.capped, JSON.stringify(r.result.outAt)); assert.equal(r.result.ticks.length, 7, 'stops once the fires stayed out');
  assert.equal(r.result.ticks[0].sims[0].d, 2); assert.deepEqual(r.result.ticks[0].sims[0].b, ['On Fire']); assert.equal(r.result.ticks[0].sims[1].in, false); assert.equal(r.result.ticks[0].c.react_repaired, 2); assert.equal(r.result.ticks[1].c, undefined, 'counters only on change');
  assert.ok(!calls.includes('sim_where') || calls.filter(c => c === 'sim_where').length === r.result.ticks.length, 'dead Sim is not sampled');
  clock = 0; fires = 3; const s0: any = await fireWatch({ round: 2, arm: 'off', phase: 'start' }, io); assert.equal(s0.result.ticks.length, 1);
  clock = 0; fires = 9; const cap: any = await fireWatch({ round: 3, arm: 'off', maxS: 4 }, { ...io, sleep: async ms => { clock += ms; } }); assert.ok(cap.result.capped && cap.result.outAt === null);
  assert.equal((await fireWatch({ round: NaN, arm: 'on' }, io) as any).ok, false);
  console.log('fire-watch selftest OK');
}
