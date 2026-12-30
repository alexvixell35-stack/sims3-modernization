// repro.ts step "live_tour" (docs/handoff/liveness-release-gate-1212.md): sends the selected Sim and the camera to fixed places at
// fixed hours and prints one "livesample:" line every everyS from ts3agent's read-only live_census, then one "livetour:" line per
// place. The same in every arm, also without our mod. tools/harness/liveness-ratio.ts reads the lines ("Census line" in the handoff).
//   {"cmd": "live_tour", "args": {"everyS": 20, "places": [{"name", "kind": "street"|"venue"|"home", "visit": "0x<lot>"|"home", "at"?: [x,y,z], "type"?, "from", "to"}]}}
//   node tools/harness/live-tour.ts --self-check
// An event place (festival, party) gives "event": true, "from" = its opening hour and "hours" instead of "to"; its samples start one hour before "from".
// visit = the lot the selected Sim must stand on (a street spot: the lot beside it); at = camera target (default: that lot).
// visit "pick:<words>" (PR #3 question 3, Rodney 2026-12-18: the tester picks the lot): chosen when the tour starts, the community lot
// with the lowest id whose ts3agent list_lots line (name, address, "community:<venue type>") holds <words>, e.g. "pick:community:kpool"
// for a public pool; none in the world = the place is left out with a "livetour: skip" line (the result counts the places it kept).
// The selected Sim is put on that lot (place_sim, autonomy off) and put back when a job or errand takes him away: a walk took longer than the hours of a place
// (2026-12-13, 6 hollow jobs, with and without our mod), and a visit to a festival is refused before it opens. Only the test's viewer; the counted Sims are not touched.
import assert from 'node:assert/strict';

type Ag = (cmd: string, args?: any) => Promise<any>;
export type Place = { name: string; kind: 'street' | 'venue' | 'home'; visit: string; at?: number[]; type?: string; from: number; to: number; event?: boolean; hours?: number };
export const EVENT_LEAD = 1; // hours before the opening
type Io = { sleep: (ms: number) => Promise<unknown>; now: () => number; out: (l: string) => void };
const SPEED = { normal: 'Normal', ultra: 'Triple' }, CAM_M = 30, ARRIVE_MAX_H = 2, STALL_S = 180, RESEND_S = 10;

export const lotArg = (v: string) => v === 'home' ? 'home' : `lot:${BigInt(v)}`; // ts3agent FindLot reads decimal ids only
export const PICK = 'pick:';

// the "pick:" places resolved against the world's lots (list_lots rows {id, type}); places without a match are left out
export async function pickPlaces(places: Place[], ag: Ag, out: (l: string) => void): Promise<Place[]> {
  const kept: Place[] = [];
  for (const p of places) {
    if (!p.visit.startsWith(PICK)) { kept.push(p); continue; }
    const words = p.visit.slice(PICK.length).toLowerCase(), res = await ag('list_lots', { query: words });
    if (!res?.ok) throw new Error(`list_lots for ${p.name}: ${res?.error}`);
    // mutant: ["a residential lot picked", "String(l.type).startsWith('community:')", "true"]
    const ids = (Array.isArray(res.result) ? res.result as any[] : []).filter(l => String(l.type).startsWith('community:')).map(l => BigInt(l.id)).sort((a, b) => a < b ? -1 : a > b ? 1 : 0);
    if (!ids.length) { out(`livetour: skip place=${p.name} pick=${words} why=no-lot`); continue; }
    out(`livetour: pick place=${p.name} pick=${words} lot=0x${ids[0].toString(16).toUpperCase().padStart(16, '0')} of=${ids.length}`);
    kept.push({ ...p, visit: `0x${ids[0].toString(16)}` });
  }
  return kept;
}

// why a sample does not count ('' = it counts): the household and the camera must be at the place
export function sampleBad(p: Place, c: any, cam: { x: number; z: number }): string {
  if (!c?.ok || !c.result) return 'no-answer';
  const r = c.result;
  if (r.errors) return 'errors';
  if (!r.sel_lot || r.sel_lot !== r.place_lot) return 'household';
  if (Math.hypot(r.cam_x - cam.x, r.cam_z - cam.z) > CAM_M) return 'camera';
  if (p.type && r.place_type !== p.type) return 'type';
  return '';
}

// {low_autonomy: 5, rabbit_hole: 2} -> "low_autonomy:5,rabbit_hole:2" (one token, sorted); no reasons: "none"; not sent: undefined
export const whyText = (w: any) => w && typeof w === 'object' ? Object.keys(w).sort().map(k => `${k}:${w[k]}`).join(',') || 'none' : undefined;

// signs that mean nothing at this place, and every sign of a sample that does not count, print "-", never 0
export function sampleLine(p: Place, c: any, bad: string, arrivals: number): string {
  const r = c?.result ?? {}, v = (x: any) => x ?? '-', n = (x: any, on = true) => bad || !on ? '-' : v(x), ven = p.kind === 'venue';
  return `livesample: place=${p.name} kind=${p.kind} ok=${bad ? 0 : 1} why=${bad || '-'} day=${v(r.day)} hour=${v(r.hour)} min=${v(r.minutes_total)} speed=${v(r.speed)}`
    + ` venue=${n(r.venue, p.kind === 'venue')} street=${n(r.street, p.kind === 'street')} near=${n(r.near)} guests=${n(r.guests, p.kind === 'home')} arrivals=${n(arrivals, p.kind === 'home')}`
    + ` live=${n(r.total)} hidden=${n(r.hidden)} animals=${n(r.animals)} errors=${v(r.errors)} type=${v(r.place_type)} lot=${v(r.place_lot)} sel=${v(r.sel_lot)} cam=${v(r.cam_x)},${v(r.cam_z)}`
    // far-park-crowd-1213, diagnostics (live_census detail; "-" from an agent package without it): the venue as EA counts it against what a player sees
    + ` onlot=${n(r.lot_sims, ven)} lotplayer=${n(r.lot_player, ven)} lothidden=${n(r.lot_hidden, ven)} lotwhy=${n(whyText(r.lot_hidden_why), ven)} ea=${n(r.ea_count, ven)} going=${n(r.going, ven)}`
    + ` want=${n(r.want, ven)} wantnow=${n(r.want_scaled, ven)} vtype=${n(r.venue_type, ven)} hiddenwhy=${n(whyText(r.hidden_why))}`;
}

export async function liveTour(args: any, ag: Ag, io: Io): Promise<{ ok: boolean; result?: any; error?: string }> {
  try {
    const asked: Place[] = (args?.places ?? []).map((p: Place) => p.hours ? { ...p, to: Math.min(24, p.from + p.hours) } : p), everyS = args?.everyS ?? 20;
    if (!asked.length) throw new Error('live_tour needs places');
    const places = await pickPlaces(asked, ag, io.out);
    if (!places.length) throw new Error('live_tour: every place was a pick with no lot');
    for (const p of places) if (typeof p.from !== 'number') throw new Error(`live_tour: the hour of ${p.name} is not filled in (${p.from})`);
    const start = (p: Place) => p.from - (p.event ? EVENT_LEAD : 0);
    places.forEach((p, i) => { if (!(p.from < p.to && start(p) >= (places[i - 1]?.to ?? 0) && p.to <= 24)) throw new Error(`live_tour: hours of ${p.name} overlap or run past midnight`); });
    const first = await ag('time');
    if (!first?.ok) throw new Error(`time: ${first?.error}`);
    const midnight = first.result.minutes_total - first.result.hour * 60; // all hours are of the day the tour starts on
    if (first.result.hour >= start(places[0])) return { ok: false, error: `FAIL: hollow: the tour starts at hour ${first.result.hour}, after ${places[0].name} opens (${start(places[0])})` };
    const still = await ag('autonomy', { enabled: false, sim: 'active' });
    if (!still?.ok) throw new Error(`autonomy: ${still?.error}`);
    let samples = 0, detail = 0;
    for (const p of places) {
      const lot = lotArg(p.visit), at = p.at;
      const setCam = () => ag('camera', at ? { pos: { x: at[0], y: at[1] + 30, z: at[2] - 30 }, target: { x: at[0], y: at[1], z: at[2] } } : { lot });
      const atLot = await ag('camera', { lot }), spot = atLot?.result?.lot_centre, cam = at ? await setCam() : atLot;
      if (!spot || !cam?.ok) throw new Error(`camera ${p.name}: ${atLot?.error ?? cam?.error ?? 'no lot centre'}`);
      const want = at ? { x: at[0], z: at[2] } : cam.result.lot_centre;
      const bads: Record<string, number> = {}, hours: Record<string, number> = {}, sum: Record<string, number> = {};
      const seen = new Set<string>();
      let ok = 0, n = 0, base = true, sentAt = -Infinity, min = -1, minAt = io.now();
      for (;;) {
        const c = await ag('live_census', { lot, detail: true, ...(at ? { x: at[0], z: at[2] } : {}) }), r = c?.ok ? c.result : null;
        if (r && r.minutes_total !== min) { min = r.minutes_total; minAt = io.now(); }
        if (io.now() - minAt > STALL_S * 1000) return { ok: false, error: `FAIL: the game clock stood still for ${STALL_S} s at ${p.name} (${c?.ok ? `speed ${r.speed}` : c?.error})` };
        const h = r ? (r.minutes_total - midnight) / 60 : -1;
        if (h >= p.to) break;
        const bad = sampleBad(p, c, want), there = !!r?.sel_lot && r.sel_lot === r.place_lot, open = h >= start(p);
        // an event place is sent to only once it is open (nothing is there before), and the Sim must arrive within ARRIVE_MAX_H
        if (p.event && open && !there && h - start(p) > ARRIVE_MAX_H) return { ok: false, error: `FAIL: hollow: the Sim did not arrive at ${p.name} within ${ARRIVE_MAX_H} h of its start (hour ${r?.hour})` };
        if (r && !there && (!p.event || open) && io.now() - sentAt >= RESEND_S * 1000) {
          const go = await ag('place_sim', { sim: 'active', x: spot.x, z: spot.z });
          sentAt = io.now();
          io.out(`livetour: send place=${p.name} hour=${r.hour} ${go?.ok ? JSON.stringify(go.result).slice(0, 200) : 'ERROR ' + go?.error}`);
        }
        if (bad === 'camera') await setCam();
        if (there && p.kind === 'home') { // the Sims already there when the household arrives are guests, not arrivals
          if (base) r.guest_ids.forEach((g: string) => seen.add('0' + g)); else r.guest_ids.forEach((g: string) => { if (!seen.has('0' + g)) seen.add('+' + g); });
          base = false;
        }
        if (open) {
          const arrivals = [...seen].filter(x => x[0] === '+').length;
          io.out(sampleLine(p, c, bad, arrivals));
          n++;
          if (bad) bads[bad] = (bads[bad] ?? 0) + 1;
          else {
            ok++; if (r.ea_count !== undefined) detail++; hours[Math.floor(h)] = (hours[Math.floor(h)] ?? 0) + 1;
            for (const k of ['venue', 'street', 'near', 'guests', 'total']) sum[k] = (sum[k] ?? 0) + r[k];
            sum.arrivals = arrivals;
          }
        }
        const goal = open ? 'normal' : 'ultra'; // the hours of a place never run off at ultra while the Sim is away
        if (r && r.speed !== SPEED[goal]) await ag('set_speed', { speed: goal }); // refused while a dialog is up: asked again at the next poll
        await ag('keep_alive', {}); // household needs: the selected Sim stays at the place
        await io.sleep((open && there ? everyS : 5) * 1000);
      }
      const mean = (k: string, on = true) => ok && on ? (sum[k] / ok).toFixed(2) : '-';
      io.out(`livetour: place=${p.name} kind=${p.kind} samples=${n} ok=${ok} bad=${Object.entries(bads).map(([k, v]) => `${k}:${v}`).join(',') || '-'} hours=${Object.entries(hours).map(([k, v]) => `${k}:${v}`).join(',') || '-'}`
        + ` venue=${mean('venue', p.kind === 'venue')} street=${mean('street', p.kind === 'street')} near=${mean('near')} guests=${mean('guests', p.kind === 'home')} arrivals=${ok && p.kind === 'home' ? sum.arrivals : '-'} live=${mean('total')}`);
      if (!ok) return { ok: false, error: `FAIL: hollow: no sample counts at ${p.name}: ${n ? Object.entries(bads).map(([k, v]) => `${k} ${v}`).join(', ') : 'none taken'}` };
      samples += ok;
    }
    return { ok: true, result: `live_tour: ${places.length} of ${places.length} places sampled, ${samples} samples, venue detail ${detail}` }; // detail: samples with EA's count (a queue that needs them asks in mustMatch)
  } catch (e) { return { ok: false, error: String(e) }; }
}

export async function selfCheck(): Promise<void> {
  assert.equal(lotArg('0x10'), 'lot:16'); assert.equal(lotArg('home'), 'home');
  const places: Place[] = [{ name: 'v', kind: 'venue', visit: '0x10', type: 'kBigPark', from: 10, to: 11 }, { name: 'h', kind: 'home', visit: 'home', from: 11, to: 13 }];
  // a fake game: 1 s wall = 1 sim minute (normal) or 5 (ultra); a trip takes 20 sim minutes
  const run = async (o: any = {}) => {
    let t = 0, min = 1440 + (o.start ?? 9) * 60, speed = 'Normal', sel = '0xH', goal = '', due = 0, camLot = '', still = false, left = false;
    const lines: string[] = [], sent: string[] = [];
    const ag: Ag = async (cmd, a) => {
      if (cmd === 'time') return { ok: true, result: { hour: min / 60 - 24, minutes_total: min } };
      if (cmd === 'camera') { if (a.lot) camLot = a.lot; return { ok: true, result: { lot_centre: { x: 5, z: 5 } } }; }
      if (cmd === 'set_speed') { speed = a.speed === 'ultra' ? 'Triple' : 'Normal'; return { ok: true }; }
      if (cmd === 'autonomy') { still = !a.enabled; return { ok: true, result: {} }; }
      if (cmd === 'place_sim') { assert.ok(still && a.x === 5 && a.z === 5); sent.push(camLot); if (!o.stay) { goal = camLot === 'home' ? '0xH' : '0xV'; due = min + 5; } return { ok: true, result: {} }; }
      if (cmd !== 'live_census') return { ok: true, result: {} };
      if (goal && min >= due) { sel = goal; goal = ''; }
      if (o.work && !left && min > 1440 + 625) { left = true; sel = '0xW'; } // his job takes him away once
      const home = a.lot === 'home';
      return { ok: true, result: { day: 'Monday', hour: min / 60 - 24, minutes_total: min, speed, venue: 4, street: 1, near: 3, guests: 2, guest_ids: min > 1440 + 710 ? ['1', '2'] : ['1'], total: 50, hidden: 6, animals: 1,
        hidden_why: { rabbit_hole: 4, low_autonomy: 2 }, ...(a.detail && !o.old ? { lot_sims: 12, lot_player: 1, lot_hidden: 9, lot_hidden_why: { low_autonomy: 9 }, ea_count: 14, going: 2, want: 15, want_scaled: 13.5, venue_type: 'SummerFestival' } : {}),
        errors: o.errors ?? 0, place_lot: home ? '0xH' : '0xV', place_type: home ? 'kNone' : o.type ?? 'kBigPark', sel_lot: sel, sel_trip: !!goal, cam_x: o.cam ?? 5, cam_z: 5 } };
    };
    const r = await liveTour({ places: o.places ?? places, everyS: 20 }, ag, { now: () => t, out: l => lines.push(l), sleep: async ms => { t += ms; if (!o.frozen) min += ms / 1000 * (speed === 'Triple' ? 5 : 1); } });
    return { r, lines, sent, of: (s: string) => lines.filter(l => l.startsWith(s)) };
  };
  const a = await run();
  assert.match(a.r.result!, /^live_tour: 2 of 2 places sampled, \d+ samples, venue detail [1-9]\d*$/, JSON.stringify(a.r));
  assert.match((await run({ old: true })).r.result!, / samples, venue detail 0$/, 'an agent package without the detail is seen in the result');
  assert.deepEqual(a.sent, ['lot:16', 'home'], 'a Sim who is there is not put there again');
  const w = await run({ work: true });
  assert.equal(w.r.ok, true, JSON.stringify(w.r)); assert.deepEqual(w.sent, ['lot:16', 'lot:16', 'home'], 'taken away by his job: put back in time');
  assert.match(a.of('livesample: place=v')[0], / ok=1 why=- day=Monday hour=10\S* min=\S+ speed=\S+ venue=4 street=- near=3 guests=- arrivals=- live=50 hidden=6 /);
  assert.match(a.of('livesample: place=h')[0], / ok=0 why=household .* venue=- street=- near=- guests=- arrivals=- live=- hidden=- /, 'still on the way: no count, not 0');
  assert.match(a.of('livetour: place=h kind=home')[0], / bad=household:\d+ hours=11:\d\S* .*guests=2\.00 arrivals=1 /, 'the guest found at the start is no arrival');
  // far-park-crowd-1213: the venue as EA counts it; a home has no such signs; an old agent package prints "-", never 0
  assert.match(a.of('livesample: place=v')[0], / onlot=12 lotplayer=1 lothidden=9 lotwhy=low_autonomy:9 ea=14 going=2 want=15 wantnow=13\.5 vtype=SummerFestival hiddenwhy=low_autonomy:2,rabbit_hole:4$/);
  assert.match(a.of('livesample: place=h').find(l => / ok=1 /.test(l))!, / onlot=- lotplayer=- lothidden=- lotwhy=- ea=- going=- want=- wantnow=- vtype=- hiddenwhy=low_autonomy:2,rabbit_hole:4$/);
  assert.match((await run({ old: true })).of('livesample: place=v')[0], / onlot=- lotplayer=- lothidden=- lotwhy=- ea=- going=- want=- wantnow=- vtype=- hiddenwhy=/);
  assert.equal(whyText({}), 'none'); assert.equal(whyText(undefined), undefined);
  const hollow = async (o: any, re: RegExp) => { const x = await run(o); assert.equal(x.r.ok, false); assert.match(x.r.error!, re); };
  await hollow({ stay: true }, /^FAIL: hollow: no sample counts at v: household \d+/);
  { const s = (await run({ stay: true })).of('livesample: place=v'); // the first sample still shows the speed of the way there
    assert.ok(s.length > 5 && s.slice(1).every(l => / speed=Normal /.test(l)), `the hours of a place run at Normal speed also while the Sim is away: ${s[1]}`); }
  await hollow({ cam: 99 }, /hollow: no sample counts at v: camera/);
  await hollow({ type: 'kGym' }, /hollow: no sample counts at v: type/);
  await hollow({ errors: 1 }, /hollow: no sample counts at v: errors/);
  await hollow({ start: 10.5 }, /hollow: the tour starts at hour 10\.5/);
  await hollow({ frozen: true }, /clock stood still/);
  // event: samples from one hour before the opening, "hours" from it; an hour that is not filled in is refused
  const ev = (from: any) => run({ places: [{ name: 'f', kind: 'venue', visit: '0x10', event: true, from, hours: 2 }] });
  assert.match((await ev(12)).of('livetour: place=f')[0], / hours=11:\d+,12:\d+,13:\d+ /);
  assert.match((await ev('PLACEHOLDER')).r.error!, /not filled in/);
  const early = await run({ start: 4, places: [{ name: 'f', kind: 'venue', visit: '0x10', event: true, from: 8, hours: 2 }] });
  assert.ok(early.r.ok && early.of('livetour: send place=f').every(l => Number(/hour=(\d+)/.exec(l)![1]) >= 7), 'an event place is sent to when open, not at 4:19');
  assert.match((await run({ stay: true, places: [{ name: 'f', kind: 'venue', visit: '0x10', event: true, from: 11, hours: 6 }] })).r.error!, /did not arrive at f within 2 h/);
  assert.match((await ev(10)).r.error!, /hollow: the tour starts at hour 9/);
  // "pick:" (PR #3 question 3): the community lot with the lowest id that matches, a residential match never, none = left out
  const lots = [{ id: '0x30', type: 'community:kPool' }, { id: '0x20', type: 'community:kPool' }, { id: '0x10', type: 'residential' }];
  const pickAg = (rows: any[]): Ag => async (cmd, x) => cmd === 'list_lots' ? { ok: true, result: rows.filter(l => `${l.name ?? ''} ${l.type}`.toLowerCase().includes(x.query)) } : { ok: true, result: {} };
  const pl: Place[] = [{ name: 'pool', kind: 'venue', visit: 'pick:community:kpool', from: 15, to: 16 }, { name: 'v', kind: 'venue', visit: '0x10', from: 16, to: 17 }], po: string[] = [];
  assert.deepEqual((await pickPlaces(pl, pickAg(lots), l => po.push(l))).map(p => p.visit), ['0x20', '0x10'], 'the lowest community id, other places as they are');
  assert.match(po[0], /^livetour: pick place=pool pick=community:kpool lot=0x0000000000000020 of=2$/);
  assert.deepEqual((await pickPlaces([{ ...pl[0], visit: 'pick:pool' }], pickAg([{ id: '5', name: 'Pool House', type: 'residential' }, ...lots]), l => po.push(l))).map(p => p.visit), ['0x20'], 'a home whose name holds the words is not picked');
  assert.deepEqual((await pickPlaces(pl, pickAg([{ id: '0x10', type: 'residential' }]), l => po.push(l))).map(p => p.name), ['v'], 'no community match: left out');
  assert.match(po.at(-1)!, /^livetour: skip place=pool pick=community:kpool why=no-lot$/);
  { const x = await run({ places: [{ name: 'pool', kind: 'venue', visit: 'pick:community:kpool', from: 10, to: 11 }, places[1]] });
    assert.ok(x.r.ok && /^live_tour: 1 of 1 places sampled/.test(x.r.result!) && x.of('livetour: skip place=pool').length === 1, 'the tour runs on without the place it could not pick'); }
  console.log('live-tour self-check ok');
}

if (process.argv[1]?.endsWith('live-tour.ts') && process.argv.includes('--self-check')) await selfCheck();
// mutant: ["household elsewhere counts","if (!r.sel_lot || r.sel_lot !== r.place_lot) return 'household';",""]
// mutant: ["camera elsewhere counts","if (Math.hypot(r.cam_x - cam.x, r.cam_z - cam.z) > CAM_M) return 'camera';",""]
// mutant: ["bad sample prints 0","bad || !on ? '-' : v(x)","bad || !on ? 0 : v(x)"]
// mutant: ["guests at the start are arrivals","if (base) r.guest_ids","if (false) r.guest_ids"]
// mutant: ["place without a good sample passes","if (!ok) return { ok: false","if (false) return { ok: false"]
// mutant: ["event lead hour dropped","(p.event ? EVENT_LEAD : 0)","0"]
// mutant: ["hours run off at ultra while the Sim is away","const goal = open ? ","const goal = open && there ? "]
// mutant: ["put back too late","RESEND_S = 10","RESEND_S = 1200"]
// mutant: ["venue detail printed at a home","lot_sims, ven)","lot_sims)"]
// mutant: ["detail not asked for","{ lot, detail: true, ","{ lot, "]
// mutant: ["missing detail prints none","|| 'none' : undefined","|| 'none' : 'none'"]
// mutant: ["samples without EA's count counted as detail","if (r.ea_count !== undefined) detail++","detail++"]
// mutant: ["event place sent before it is open","(!p.event || open) && io.now()","true && io.now()"]
// mutant: ["no arrival bound for an event place","h - start(p) > ARRIVE_MAX_H","false"]
