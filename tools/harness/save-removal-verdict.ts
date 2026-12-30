// Mod-removal save test: compares the save_census answers of one arm with the unmodded reference arm (docs/handoff/save-removal-1214.md).
//   node tools/harness/save-removal-verdict.ts <van make log> <van day log> <arm make log> <arm day log> [--expect-lost] [--timers]
//   node tools/harness/save-removal-verdict.ts --self-check
// The logs are the queue's job logs (probe-out/queue/<queue>-<date>-<job>.log). Alarms are compared by the game's callback name:
// LOST = the count goes to 0, or the household's count falls, between the census before the save and the one right after the load,
// and the reference arm does not lose the same name. Names the reference never had are judged only when the household had them.
// --expect-lost (the released v0.3.4): PASS only when a household plant lost its growth alarm and the reference lost none.
// The judged load must have the counter for Sims that start over armed (queue job key "agentArm": "sim_gone_load"), else no verdict.
// --timers (queue 3, repros save-removal-timers-*): the food and the pregnancy must be in the save with their alarm, in both arms, and the
// food going bad, pregnancy hour 71 and the birth must come as long after the making as in the reference arm (TOLERANCE, docs/1017).
// The meal must be the same one before and after the wait for it to go bad (platter ids of the home lot and the object the IsSpoiled reads use).
// An event counts only when its value was read back as true; its time is the next `time` answer. With --expect-lost a missing or late
// event is printed, not judged; a save without the food or the pregnancy fails there too.
// Exit: 0 PASS, 1 FAIL, 2 no verdict (a census is missing or cut, or that counter was not armed).
import { condMet, type UntilCond } from './repro-loop.ts';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
// mutant: ["plants stopped growing not judged","if (xs > vs) bad.push('plants stopped growing');",""]
// mutant: ["lost names not judged","if (lost.length) bad.push(`${lost.length} alarm names lost`);",""]
// mutant: ["household plants without alarm not judged","if (noAlarm) bad.push('household plants without a growth alarm');",""]
// mutant: ["expect-lost needs no loss","if (noAlarm < 1) bad.push('the loss does not show');",""]
// mutant: ["reference loss not subtracted","known(n) ? !fell(van, n)","known(n) ? true"]
// mutant: ["partial household loss ignored","|| l[1] < b[1]",""]
// mutant: ["household reset not judged","if (x.loaded.reset_household)","if (false)"]
// mutant: ["unarmed reset count accepted","if (!x.loaded.resets_armed)","if (false)"]
// mutant: ["pregnancy without alarm not judged","if (x.loaded.household_pregnant_no_alarm) bad.push","if (false) bad.push"]
// mutant: ["double plants not judged","if (x.loaded.plants_double || x.day.plants_double)","if (false)"]
// mutant: ["gone plants not judged","if (x.loaded.household_plants < x.before.household_plants)","if (false)"]
// mutant: ["bad reference passes","if (van.before.household_plants < 1 ||","if (false ||"]
// mutant: ["still reference passes","if (vs >= van.loaded.plants.filter(p => p.household).length)","if (false)"]
// mutant: ["cut census accepted","return [JSON.parse(m[1]) as Census];","return [];"]
// mutant: ["kind missing before the save passes","if (!h.kinds[k]) bad.push","if (false) bad.push"]
// mutant: ["missing event passes","if (a === undefined) late.push","if (false) late.push"]
// mutant: ["reference without the event passes","if (r === undefined) bad.push","if (false) bad.push"]
// mutant: ["late event passes","Math.abs(a - r) > TOLERANCE[e]","false"]
// mutant: ["early event passes","Math.abs(a - r) > TOLERANCE[e]","a - r > TOLERANCE[e]"]
// mutant: ["fresh food counts as bad","IsSpoiled\"[^}]*\\}: true$","IsSpoiled\"[^}]*\\}: "]
// mutant: ["another meal passes","new Set(v).size !== 1","false"]
// mutant: ["meal read only once passes","v.length !== 2 ||",""]
// mutant: ["other meal not judged","if (!x.sameMeal) late.push","if (false) late.push"]
// mutant: ["late events not judged","if (!expectLost) bad.push(...late)","if (!expectLost) void 0"]

type Plant = { id: string; household: boolean; state_n: number; progress: number };
type Census = { household_plants: number; household_plants_no_alarm: number; plants_double: number; household_food_spoil_alarms: number; pregnant: { household: boolean; alarms: string[] }[];
  household_pregnant_no_alarm: number; resets_armed: boolean; reset_household: number; reset_other: number; plants: Plant[]; alarms: { by: Record<string, [number, number]> } };
export type Arm = { before: Census; loaded: Census; day: Census };

export function censuses(log: string): Census[] {
  return log.split(/\r?\n/).flatMap(l => {
    const m = /\bstep save_census \{[^}]*\}: (.*)$/.exec(l);
    if (!m) return [];
    if (!m[1].startsWith('{')) throw new Error(`save_census failed: ${m[1].slice(0, 200)}`);
    return [JSON.parse(m[1]) as Census]; // a cut line throws: no verdict
  });
}
export function arm(make: string, day: string): Arm {
  const a = censuses(make), b = censuses(day);
  if (a.length !== 1 || b.length !== 2) throw new Error(`need 1 census in the make log and 2 in the day log, found ${a.length} and ${b.length}`);
  return { before: a[0], loaded: b[0], day: b[1] };
}
// Sim minutes between the making (make log) and the event (day log); tolerances fixed before the first run (docs/1017)
export const TOLERANCE = { 'food went bad': 15, 'pregnancy hour 71': 15, 'birth': 60 };
type Event = keyof typeof TOLERANCE;
const SEEN: [string, RegExp][] = [['food made', /\bstep add_platter \{.*?\}: \{/], ['pregnancy made', /\bstep pregnancy_advance \{.*?\}: \{/],
  ['food went bad', /\bstep reflect_get \{[^}]*IsSpoiled"[^}]*\}: true$/], ['pregnancy hour 71', /\buntil met after .*\{(?=[^{}]*"sim":"Gale SaveRm")(?=[^{}]*"household":true)[^{}]*"hours_left":[01][,}]/],
  ['birth', /\bstep reflect_get \{[^}]*NumMembers"[^}]*\}: ([3-9]|\d\d)$/]];
// name -> Sim minute of the first `time` answer after the line that shows it
export function seenAt(log: string): Record<string, number> {
  const at: Record<string, number> = {}; let open: string[] = [];
  for (const l of log.split(/\r?\n/)) {
    const m = /\bstep time \{[^}]*\}: .*"minutes_total":([\d.]+)/.exec(l);
    if (m) { for (const n of open) at[n] ??= Number(m[1]); open = []; }
    else open.push(...SEEN.filter(([, re]) => re.test(l)).map(([n]) => n));
  }
  return at;
}
// the answers before and after the wait for the meal to go bad: two of each, and equal
const MEAL = [/\bstep add_platter \{"census":true(?:,"home":true)?\}: \{.*"platters":(\[\{.*?\}\])/, /\bstep reflect_get \{[^}]*(?:ServingContainerGroup|@obj:\d+)\.ObjectId"[^}]*\}: (?!ERROR)(.+)$/];
export const sameMeal = (day: string) => MEAL.every(re => {
  const v = day.split(/\r?\n/).flatMap(l => { const m = re.exec(l); return m ? [(m[1].match(/"id":"\d+"/g) ?? [m[1]]).sort().join()] : []; });
  return !(v.length !== 2 || new Set(v).size !== 1);
});
export type Timers = { sameMeal: boolean; kinds: { food: boolean; pregnancy: boolean }; after: Partial<Record<Event, number>> };
export function timers(make: string, day: string): Timers {
  const [c] = censuses(make), m = seenAt(make), d = seenAt(day), after: Timers['after'] = {};
  if (!c) throw new Error('no census in the make log');
  for (const e of Object.keys(TOLERANCE) as Event[]) {
    const from = m[e === 'food went bad' ? 'food made' : 'pregnancy made'];
    if (from === undefined) throw new Error(`the make log has no start time for: ${e}`);
    if (d[e] !== undefined) after[e] = Math.round(d[e] - from);
  }
  return { sameMeal: sameMeal(day), kinds: { food: c.household_food_spoil_alarms > 0, pregnancy: c.pregnant.some(p => p.household && p.alarms.length > 0) }, after };
}
export function judgeTimers(van: Timers, x: Timers, expectLost = false): { bad: string[]; lines: string[] } {
  const bad: string[] = [], late: string[] = [], lines: string[] = [];
  for (const [who, h] of [['the reference', van], ['the judged arm', x]] as const) for (const k of ['food', 'pregnancy'] as const)
    if (!h.kinds[k]) bad.push(`no ${k} alarm before the save in ${who}`);
  for (const e of Object.keys(TOLERANCE) as Event[]) {
    const r = van.after[e], a = x.after[e];
    lines.push(`${e}: ${a ?? 'never'}${a === undefined ? '' : ' Sim minutes after the making'} (reference ${r ?? 'never'}, tolerance ${TOLERANCE[e]})`);
    if (r === undefined) bad.push(`the reference has no event '${e}'`);
    if (a === undefined) late.push(`'${e}' did not happen`);
    else if (r !== undefined && Math.abs(a - r) > TOLERANCE[e]) late.push(`'${e}' ${a - r} Sim minutes off`);
  }
  if (!van.sameMeal) bad.push('the reference does not show the same meal before and after the wait');
  if (!x.sameMeal) late.push('not the same meal before and after the wait');
  if (!expectLost) bad.push(...late);
  else if (late.length) lines.push(`reported, not judged: ${late.join('; ')}`);
  return { bad, lines };
}
const fell = (a: Arm, n: string) => {
  const b = a.before.alarms.by[n] ?? [0, 0], l = a.loaded.alarms.by[n] ?? [0, 0];
  return (b[0] > 0 && l[0] === 0) || l[1] < b[1];
};
export function lostNames(van: Arm, x: Arm) {
  const names = Object.keys(x.before.alarms.by).filter(n => fell(x, n)), known = (n: string) => van.before.alarms.by[n] !== undefined;
  return { lost: names.filter(n => known(n) ? !fell(van, n) : x.before.alarms.by[n][1] > 0), unjudged: names.filter(n => !known(n) && x.before.alarms.by[n][1] === 0) };
}
// household plants that did not grow at all over the day
export const stopped = (a: Arm) => a.loaded.plants.filter(p => p.household).filter(p => {
  const q = a.day.plants.find(y => y.id === p.id);
  return !q || (q.state_n === p.state_n && q.progress === p.progress);
}).length;

export function judge(van: Arm, x: Arm, expectLost = false, t?: { van: Timers; x: Timers }): { pass: boolean; lines: string[] } {
  if (!x.loaded.resets_armed) throw new Error('the counter for Sims that start over (ObjectStackLoadFailed) was not armed before the load');
  const bad: string[] = [], lines: string[] = [], vs = stopped(van), xs = stopped(x), { lost, unjudged } = lostNames(van, x);
  if (van.before.household_plants < 1 || van.loaded.household_plants_no_alarm > 0 || van.day.household_plants_no_alarm > 0) bad.push('the reference arm itself has no plants or lost plant alarms: no comparison possible');
  if (vs >= van.loaded.plants.filter(p => p.household).length) bad.push('no reference plant grew (dormant?): growth not comparable');
  const noAlarm = Math.max(x.loaded.household_plants_no_alarm, x.day.household_plants_no_alarm);
  lines.push(`household plants without a growth alarm: ${x.loaded.household_plants_no_alarm} of ${x.loaded.household_plants} after the load, ${x.day.household_plants_no_alarm} after a day`,
    `household plants that did not grow in a day: ${xs} (reference ${vs})`, `alarm names lost: ${lost.length}${lost.length ? ': ' + lost.join(', ') : ''}`);
  if (unjudged.length) lines.push(`not judged (the reference never had them, no household alarm): ${unjudged.join(', ')}`);
  if (expectLost) { if (noAlarm < 1) bad.push('the loss does not show'); }
  else {
    if (noAlarm) bad.push('household plants without a growth alarm');
    if (x.loaded.plants_double || x.day.plants_double) bad.push('plants with two growth alarms');
    if (x.loaded.household_plants < x.before.household_plants) bad.push('household plants gone after the load');
    if (lost.length) bad.push(`${lost.length} alarm names lost`);
    if (xs > vs) bad.push('plants stopped growing');
    if (x.loaded.household_pregnant_no_alarm) bad.push('a household pregnancy without an alarm');
    if (x.loaded.reset_household) bad.push(`${x.loaded.reset_household} household Sims reset by the load`);
  }
  const none: string[] = [];
  if (!x.before.household_food_spoil_alarms) none.push('food');
  if (!x.before.pregnant.some(p => p.household && p.alarms.length)) none.push('pregnancy');
  lines.push(`resets by the load: household ${x.loaded.reset_household}, others ${x.loaded.reset_other} (reference ${van.loaded.resets_armed ? `${van.loaded.reset_household}, ${van.loaded.reset_other}` : 'not counted'})`);
  if (t) { const j = judgeTimers(t.van, t.x, expectLost); lines.push(...j.lines); bad.push(...j.bad); }
  else if (none.length) lines.push(`not covered by this run: ${none.join(', ')}`);
  lines.push(bad.length ? `verdict: FAIL: ${bad.join('; ')}` : 'verdict: PASS');
  return { pass: !bad.length, lines };
}

function selfCheck() {
  const c = (o: any = {}): Census => ({ household_plants: 2, household_plants_no_alarm: 0, plants_double: 0, household_food_spoil_alarms: 1, pregnant: [{ household: true, alarms: ['Pregnancy.HourlyCallback'] }], household_pregnant_no_alarm: 0,
    resets_armed: true, reset_household: 0, reset_other: 0, plants: [1, 2].map(i => ({ id: `${i}`, household: true, state_n: 1, progress: 0.1 })), alarms: { by: { 'Plant.EvaluatePlantGrowth': [9, 2], 'Town.Once': [1, 0] } }, ...o });
  const grown = { plants: [1, 2].map(i => ({ id: `${i}`, household: true, state_n: 2, progress: 0 })) }, noOnce = { alarms: { by: { 'Plant.EvaluatePlantGrowth': [9, 2] } } };
  const line = (x: Census) => `12:00:00 step save_census {}: ${JSON.stringify(x)}\n`;
  const van = arm('x\n' + line(c()), line(c(noOnce)) + line(c(grown)));
  const ok = arm(line(c()), line(c(noOnce)) + line(c(grown)));
  assert.ok(judge(van, ok).pass, 'a one-time alarm that ends in both arms is no loss');
  const gone = arm(line(c()), line(c({ household_plants_no_alarm: 2, alarms: { by: { 'Town.Once': [1, 0] } } })) + line(c({ household_plants_no_alarm: 2 })));
  assert.ok(!judge(van, gone).pass); assert.ok(judge(van, gone, true).pass); assert.ok(!judge(van, ok, true).pass, '--expect-lost needs the loss');
  assert.deepEqual(lostNames(van, gone).lost, ['Plant.EvaluatePlantGrowth']); assert.equal(stopped(gone), 2);
  const part = { ...ok, loaded: c({ alarms: { by: { 'Plant.EvaluatePlantGrowth': [8, 1] } } }) };
  assert.deepEqual(lostNames(van, part).lost, ['Plant.EvaluatePlantGrowth'], 'one household alarm of two is a loss');
  const own = (h: number) => ({ ...ok, before: c({ alarms: { by: { 'X.New': [1, h] } } }), loaded: c({ alarms: { by: {} } }) });
  assert.deepEqual(lostNames(van, own(1)).lost, ['X.New']); assert.deepEqual(lostNames(van, own(0)), { lost: [], unjudged: ['X.New'] });
  assert.ok(!judge(van, { ...ok, loaded: c({ ...noOnce, reset_household: 1 }) }).pass, 'a household Sim that starts over');
  for (const lost of [false, true]) assert.throws(() => judge(van, { ...(lost ? gone : ok), loaded: c({ ...(lost ? { household_plants_no_alarm: 2 } : noOnce), resets_armed: false }) }, lost), /not armed/);
  assert.ok(!judge(gone, ok).pass, 'a reference with losses gives no pass');
  assert.throws(() => censuses('step save_census {}: {"household_plants":2,"al'), 'a cut line is no census');
  assert.throws(() => arm(line(c()), line(c())), /found 1 and 1/);
  assert.ok(!judge({ ...van, day: c(noOnce) }, ok).pass, 'a reference whose plants all stand still gives no pass');
  assert.ok(!judge(van, part).pass, 'a lost alarm name alone fails');
  const empty = arm(line(c({ household_plants: 0 })), line(c(noOnce)) + line(c(grown)));
  assert.ok(!judge(empty, ok).pass, 'a reference without plants gives no pass');
  assert.ok(!judge(van, { ...ok, day: c({ ...grown, plants_double: 1 }) }).pass, 'two growth alarms');
  assert.ok(!judge(van, { ...ok, loaded: c({ ...noOnce, household_pregnant_no_alarm: 1 }) }).pass, 'pregnancy without alarm');
  assert.ok(!judge(van, { ...ok, loaded: c({ ...noOnce, household_plants: 1 }) }).pass, 'plants gone');
  assert.ok(!judge(van, { ...ok, day: c(noOnce) }).pass, 'plants that did not grow');
  assert.ok(!judge(van, { ...ok, loaded: c({ household_plants_no_alarm: 1 }) }).pass, 'plant without alarm');
  // --timers: log lines as repro.ts writes them
  const clock = (n: number) => `12:00:00 step time {}: {"day":"Monday","clock":"11:00","hour":11,"day_number":3,"minutes_total":${n},"speed":"Normal"}\n`;
  const spoil = (v: boolean) => `12:00:00 step reflect_get {"path":"@type:ServingContainerGroup.CookingProcess.IsSpoiled"}: ${v}\n`;
  const size = (n: number) => `12:00:00 step reflect_get {"path":"@household.NumMembers"}: ${n}\n`;
  const left = (n: number) => `12:00:00   until met after 5 s: {"pregnant":[{"alarms":["Pregnancy.HourlyCallback"],"hours_left":1,"household":false,"sim":"Ann Town"},{"alarms":["Pregnancy.HourlyCallback"],"hours_left":${n},"household":true,"sim":"Gale SaveRm"}]}\n`;
  const mk = (o: any = {}) => `12:00:00 step add_platter {"near":"@sim"}: {"servings":8}\n${clock(100)}${spoil(false)}12:00:00 step pregnancy_advance {"to":"pregnant"}: {"hour":0}\n${clock(110)}${line(c(o))}`;
  const meal = (id = '18433797282654942336', obj = '<ObjectGuid> 0xffd1') => `12:00:00 step add_platter {"census":true}: {"plates":[],"plate_count":0,"platters":[{"in_use":false,"servings":8,"id":"${id}","line":0,"type":"BowlLarge"}]}\n12:00:00 step reflect_get {"path":"@type:ServingContainerGroup.ObjectId","depth":0}: "${obj}"\n`;
  const dy = (f = 580, h = 770, b = 900) => spoil(false) + meal() + clock(500) + spoil(true) + clock(f) + meal() + left(2) + left(1) + clock(h) + size(3) + clock(b) + clock(1500);
  const ref = timers(mk(), dy()), T = (x: Timers, lost = false, v = ref) => judge(van, lost ? gone : ok, lost, { van: v, x });
  assert.deepEqual(ref, { sameMeal: true, kinds: { food: true, pregnancy: true }, after: { 'food went bad': 480, 'pregnancy hour 71': 660, 'birth': 790 } });
  assert.ok(T(timers(mk(), dy(595, 755, 960))).pass, 'inside the tolerance on both sides');
  for (const [x, why] of [[dy(596), /'food went bad' 16 /], [dy(564), /'food went bad' -16 /], [dy(580, 786), /hour 71' 16 /], [dy(580, 770, 961), /'birth' 61 /],
    [dy().replace(spoil(true), spoil(false)), /'food went bad' did not happen/], [dy().replace(left(1), left(9)), /hour 71' did not happen/], [dy().replace(size(3), size(2)), /'birth' did not happen/]] as const) {
    const r = T(timers(mk(), x)); assert.ok(!r.pass); assert.match(r.lines.at(-1)!, why);
    assert.ok(T(timers(mk(), x), true).pass, '--expect-lost reports a late or missing event'); assert.match(T(timers(mk(), x), true).lines.join('\n'), /reported, not judged: /);
    if (/not happen/.test(String(why))) assert.match(T(ref, false, timers(mk(), x)).lines.at(-1)!, /the reference has no event/);
  }
  // the meal: another one, another object read, or seen only once
  const [m1, m2] = [dy().indexOf(meal()), dy().lastIndexOf(meal())], second = (s: string) => dy().slice(0, m2) + s + dy().slice(m2 + meal().length);
  assert.ok(m1 >= 0 && m2 > m1);
  for (const d of [second(meal('18433797282654942337')), second(meal(undefined, '<ObjectGuid> 0xffd2')), second('')]) {
    assert.match(T(timers(mk(), d)).lines.at(-1)!, /FAIL: not the same meal/); assert.ok(T(timers(mk(), d), true).pass, 'reported for --expect-lost'); assert.match(T(ref, false, timers(mk(), d)).lines.at(-1)!, /the reference does not show the same meal/);
  }
  // rerun4 12-19: the repro reads the home lot, {"census":true,"home":true}; a verdict that only knew the old form called every arm another meal
  const home = (s: string) => s.split('{"census":true}').join('{"census":true,"home":true}');
  assert.ok(sameMeal(home(dy())), 'the home form is the same meal');
  assert.ok(!sameMeal(home(second(meal('18433797282654942337')))), 'the home form with another id is not');
  // 2026-12-19 srm3 rerun5: the repro reads the meal by its id (@obj:<platter id>); the nearest-meal form (@type:) picked another meal after the wait
  const byId = (s: string) => s.split('@type:ServingContainerGroup.ObjectId').join('@obj:18433797282654942336.ObjectId');
  assert.ok(sameMeal(byId(home(dy()))), 'the @obj form is the same meal');
  assert.ok(!sameMeal(byId(home(second(meal(undefined, '<ObjectGuid> 0xffd2'))))), 'the @obj form with another object answer is not');
  // hour 71 inside the polls for the meal is timed by the next clock answer, not at their end
  assert.equal(timers(mk(), spoil(true) + clock(580) + left(1) + spoil(true) + clock(640) + left(0) + clock(700) + size(3) + clock(900)).after['pregnancy hour 71'], 530);
  for (const [o, why] of [[{ household_food_spoil_alarms: 0 }, /no food alarm before the save in /], [{ pregnant: [] }, /no pregnancy alarm before the save in /],
    [{ pregnant: [{ household: true, alarms: [] }] }, /no pregnancy alarm/], [{ pregnant: [{ household: false, alarms: ['a'] }] }, /no pregnancy alarm/]] as const) {
    const x = timers(mk(o), dy());
    for (const r of [T(x), T(x, true), T(ref, false, x)]) { assert.ok(!r.pass, 'a kind missing before the save fails'); assert.match(r.lines.at(-1)!, why); }
  }
  assert.throws(() => timers(line(c()), dy()), /no start time/);
  // the plant gates of the day repros (repros.json) against census rows as the game answered them (removal1-1214, 2026-12-14)
  const repro = (id: string) => (JSON.parse(readFileSync(new URL('repros.json', import.meta.url), 'utf8')) as { id: string; steps: any[] }[]).find(r => r.id === id)!;
  const row = (state_n: number, progress: number, household = true) => ({ dormant: false, progress, alarms: 1, evaluated: 347.272888, state_n, state: 'Planted', type: 'HarvestPlantFrostable', household, id: '18433797282633511792' });
  const gates = (id: string) => repro(id).steps.filter(s => s.cmd === 'save_census').map(s => s.until.all as UntilCond[]);
  const met = (g: UntilCond[], v: any) => g.every(x => condMet(x, v[x.path]));
  const census = (o: object) => ({ household_plants: 4, household_plants_no_alarm: 0, plants_double: 0, household_pregnant_no_alarm: 0, plants: [row(0, 0, false), row(1, 0), row(0, 0.25), row(2, 0.5), row(1, 0)], ...o });
  const [first, last] = gates('save-removal-timers-day'), young = { plants: [row(4, 0, false), row(0, 0), row(0, 0), row(0, 0), row(0, 0)] };
  assert.ok(met(first, census(young)), 'planted and not grown is right after the load'); assert.ok(met(last, census({})), 'all grown; a wild plant at 0 does not count');
  assert.ok(!met(last, census(young)), 'none grown'); assert.ok(!met(last, census({ plants: [row(1, 0), row(1, 0), row(1, 0), row(0, 0)] })), 'one of four not grown');
  assert.ok(!met(last, census({ plants: [Object.fromEntries(Object.entries(row(0, 0)).reverse())] })), 'keys in another order');
  for (const g of [first, last]) for (const o of [{ household_plants: 3 }, { household_plants: 5 }, { household_plants: 0 }, { household_plants_no_alarm: 1 }, { plants_double: 1 }]) assert.ok(!met(g, census({ ...o })), JSON.stringify(o));
  for (const g of gates('save-removal-timers-day-lost')) { assert.ok(met(g, census({ household_plants_no_alarm: 4 }))); assert.ok(!met(g, census({}))); assert.ok(!met(g, census({ household_plants: 3, household_plants_no_alarm: 3 }))); }
  // the meal goes bad 600 Sim minutes after it was made, 562 after the fast wait starts (run 2026-12-14): the fast wait ends before, the polls at least 30% after;
  // both day repros poll alike, so that an event seen late in one is seen as late in the other
  const polls = ['save-removal-timers-day', 'save-removal-timers-day-lost'].map(id => {
    const s = repro(id).steps, fast = s.find(x => x.waitUntil)!.waitUntil.simMinutes, p = s.filter(x => x.waitUntil?.simMinutes === 5);
    assert.ok(fast < 562 - 30 && (562 - fast) / (5 * p.length) <= 0.7, `${id}: ${fast} + ${p.length} x 5`);
    return JSON.stringify([fast, p]);
  });
  assert.equal(polls[0], polls[1]);
  assert.ok(gates('save-removal-timers-resave').length === 1 && !met(gates('save-removal-timers-resave')[0], census({ household_plants: 3 })));
  console.log('save-removal-verdict self-check ok');
}

if (import.meta.main) {
  const a = process.argv.slice(2), f = a.filter(x => !x.startsWith('--'));
  if (a.includes('--self-check')) selfCheck();
  else if (f.length !== 4) { console.error('usage: save-removal-verdict.ts <van make log> <van day log> <arm make log> <arm day log> [--expect-lost] [--timers] | --self-check'); process.exit(2); }
  else {
    try {
      const t = f.map(x => readFileSync(x, 'utf8')), r = judge(arm(t[0], t[1]), arm(t[2], t[3]), a.includes('--expect-lost'),
        a.includes('--timers') ? { van: timers(t[0], t[1]), x: timers(t[2], t[3]) } : undefined);
      console.log(r.lines.join('\n')); process.exit(r.pass ? 0 : 1);
    } catch (e: any) { console.error(`no verdict: ${e.message}`); process.exit(2); }
  }
}
