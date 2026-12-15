// repro.ts step "festival_read": prints one "festival:" line with EA's own data of the festival lot (opening and closing hour, wanted crowd
// now and for every hour, live count) and fails as hollow when no festival is up. Read-only, ts3agent only, so it runs without our mod too.
//   {"cmd": "festival_read", "args": {"type": "FallFestival", "lot": "0x<lot>", "sampleHours"?: 1}}
//   node tools/harness/festival-read.ts --self-check
// sampleHours (smoke): first visits the lot with live_tour for that many hours from the opening hour the game gives. Without it the step
// stands after the live_tour of the repro and checks that the event place there opens at the game's hour (openInRepro, filled by repro.ts).
import assert from 'node:assert/strict';
import { liveTour, lotArg } from './live-tour.ts';

type Ag = (cmd: string, args?: any) => Promise<any>;
type Io = Parameters<typeof liveTour>[2];
const MAM = 'Sims3.Gameplay.Autonomy.MetaAutonomyManager', MARKER = '@type:SeasonalLotMarker';

export async function festivalRead(args: any, ag: Ag, io: Io, openInRepro?: unknown): Promise<{ ok: boolean; result?: string; error?: string }> {
  try {
    const { type, lot, sampleHours } = args, want = String(type).replace('Festival', '');
    const ask = async (cmd: string, a: any) => { const r = await ag(cmd, a); if (!r?.ok) throw new Error(`${cmd} ${a.path ?? ''}: ${r?.error}`); return r.result; };
    const tuning = await ask('reflect_call', { path: `${MAM}.GetTuning`, args: [type] });
    if (!tuning) throw new Error(`FAIL: hollow: no ${type} tuning in this world`);
    const open = tuning.HourOpen, close = tuning.HourClose;
    io.out(`festival-hours: type=${type} open=${open} close=${close}`); // before anything that can fail: the hours are what the smoke is for
    if (sampleHours) {
      const t = await liveTour({ everyS: 10, places: [{ name: 'festival', kind: 'venue', visit: lot, event: true, from: open, hours: sampleHours }] }, ag, io);
      if (!t.ok) return { ok: false, error: t.error };
    } else if (openInRepro !== open) throw new Error(`FAIL: hollow: the repro opens at ${openInRepro}, the game at ${open}`);
    // the tuning as an argument: its place in EA's table, found by name and by the same content (a type can have one tuning per world)
    // the index from the game, not from Object.keys: JavaScript moves keys that are numbers (types without a name) to the front
    const same = JSON.stringify(tuning), n = Object.keys(await ask('reflect_get', { path: `${MAM}.sTunings` })).length;
    let at = 0;
    while (at < n && (await ask('reflect_get', { path: `${MAM}.sTunings[${at}].Key` })) !== type) at++;
    const k = (await ask('reflect_get', { path: `${MAM}.sTunings[${at}].Value`, depth: 2 })).findIndex((x: any) => JSON.stringify(x) === same);
    if (k < 0) throw new Error(`${type} tuning not found in sTunings[${at}] of ${n}`);
    const crowd = async (h: number) => Number(await ask('reflect_call', { path: 'Sims3.Gameplay.Autonomy.Autonomy.GetDesiredNumSimsForMetaObject', args: [`${MARKER}.LotCurrent`, `${MAM}.sTunings[${at}].Value[${k}]`, h] })).toFixed(1);
    const census = await ask('live_census', { lot: lotArg(lot) }), hour = Math.floor(census.hour), targets: string[] = [];
    for (let h = 0; h < 24; h++) targets.push(await crowd(h));
    const season = await ask('reflect_get', { path: 'Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason' }), marker = await ask('reflect_get', { path: `${MARKER}.mLotSeason` });
    const days = Number(await ask('reflect_get', { path: 'Sims3.Gameplay.Seasons.SeasonsManager.DaysElapsed' }));
    const line = `festival: type=${type} open=${open} close=${close} hour=${hour} target=${targets[hour]} live=${census.venue} season=${season} set=${marker} days=${days.toFixed(2)} targets=${targets.join(',')}`;
    io.out(line);
    if (season !== want || marker !== want || !(days > 1)) throw new Error(`FAIL: hollow: no ${type} on the lot: ${line}`); // EA sends nobody in the first day of a season
    return { ok: true, result: line };
  } catch (e) { return { ok: false, error: e instanceof Error ? e.message : String(e) }; }
}

// mutant: ["festival set not checked", "marker !== want || ", ""]
// mutant: ["first season day not checked", "!(days > 1)", "false"]
// mutant: ["wrong opening hour in the repro accepted", "openInRepro !== open", "false"]
// mutant: ["first tuning taken for another world", "JSON.stringify(x) === same", "true"]
export async function selfCheck(): Promise<void> {
  const run = async (o: any = {}, args: any = {}, openInRepro: unknown = 10) => {
    const fall = { HourOpen: 10, HourClose: 22 }, asked: string[] = [], lines: string[] = [];
    let min = 4 * 60, t = 0, speed = 'Normal', sel = '0xH';
    const get: Record<string, any> = {
      [`${MAM}.sTunings`]: { BigPark: '<List>', FallFestival: '<List>', 77: '<List>' }, [`${MAM}.sTunings[0].Key`]: 'BigPark', [`${MAM}.sTunings[1].Key`]: 'FallFestival', [`${MAM}.sTunings[1].Value`]: [{ HourOpen: 1, HourClose: 2 }, fall],
      'Sims3.Gameplay.Seasons.SeasonsManager.CurrentSeason': 'Fall', 'Sims3.Gameplay.Seasons.SeasonsManager.DaysElapsed': o.days ?? 1.9, [`${MARKER}.mLotSeason`]: o.set ?? 'Fall' };
    const ag: Ag = async (cmd, a) => {
      if (cmd === 'reflect_get') return a.path in get ? { ok: true, result: get[a.path] } : { ok: false, error: 'no path' };
      if (cmd === 'reflect_call' && a.path.endsWith('GetTuning')) return { ok: true, result: fall };
      if (cmd === 'reflect_call') { asked.push(a.args[1]); return { ok: true, result: a.args[2] >= 10 ? 13 : 0 }; }
      if (cmd === 'time') return { ok: true, result: { hour: min / 60, minutes_total: min } };
      if (cmd === 'camera') return { ok: true, result: { lot_centre: { x: 5, z: 5 } } };
      if (cmd === 'set_speed') speed = a.speed === 'ultra' ? 'Triple' : 'Normal';
      if (cmd === 'place_sim') sel = '0xV';
      if (cmd !== 'live_census') return { ok: true, result: {} };
      return { ok: true, result: { day: 'Tuesday', hour: min / 60, minutes_total: min, speed, venue: 7, near: 3, guest_ids: [], total: 50, errors: 0, place_lot: '0xV', place_type: 'kEP8_Festival', sel_lot: sel, cam_x: 5, cam_z: 5 } };
    };
    if (!args.sampleHours) min = 14 * 60;
    const r = await festivalRead({ type: 'FallFestival', lot: '0x10', ...args }, ag, { now: () => t, out: l => lines.push(l), sleep: async ms => { t += ms; min += ms / 1000 * (speed === 'Triple' ? 5 : 1); } }, openInRepro);
    return { r, lines, asked };
  };
  const a = await run();
  assert.match(a.r.result ?? String(a.r.error), /^festival: type=FallFestival open=10 close=22 hour=14 target=13\.0 live=7 season=Fall set=Fall days=1\.90 targets=0\.0,/);
  assert.equal(a.asked[0], `${MAM}.sTunings[1].Value[1]`, 'the tuning of this world, not the first one');
  const s = await run({}, { sampleHours: 1 }, undefined);
  assert.equal(s.r.ok, true, s.r.error);
  assert.ok(s.lines.some(l => /^livetour: place=festival kind=venue .* hours=9:\d+,10:\d+ /.test(l)), s.lines.at(-1));
  for (const [o, x] of [[{ set: 'Construction' }, 10], [{ days: 0.8 }, 10], [{}, 11]] as [any, number][]) assert.match((await run(o, {}, x)).r.error ?? 'passed', /^FAIL: hollow: /);
  console.log('festival-read self-check ok');
}

if (process.argv[1]?.endsWith('festival-read.ts') && process.argv.includes('--self-check')) await selfCheck();
