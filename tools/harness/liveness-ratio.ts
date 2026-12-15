// 1. Visible world (docs/handoff/liveness-release-gate-1212.md): would a player notice that the world is emptier than in vanilla? READ-ONLY.
//   node tools/harness/liveness-ratio.ts --main <job log> [<2nd>] --vanilla <job log> [<2nd>] [--json <file>] [--repro <id>]
//   (one log per run, live_tour census lines; the places every run must have come from the live_tour step of the repro, default world-liveness-visible-bp)
//   --native <ts3native.log>... : the saved ts3native.log of each --main run, same order (the job log has no far-Sim lines). Judged BEFORE the places,
//   also with --stats: the far-Sim machine stood down = FAIL (most of that run had far-Sim off, whatever the places show); no far Sim in the whole
//   run, or no log for a --main run = HOLLOW (the run measured clouding alone). Vanilla runs are not checked. docs/handoff/far-standdown-1213.md
// Per place one vanilla run against one of ours: PASS, FAIL, CHECK (one more pair, at most once, then Rodney decides) or HOLLOW; limits: "noticeable" below.
// Guests at home are INFO. A tour place with "event": true (festival, party; docs/handoff/event-crowds-1212.md) has its own limits on peak and start. Exit 0 PASS, 1 FAIL, 2 usage, 3 CHECK or HOLLOW.
// 1b. The same logs with --stats: statistical proof of 90 % of vanilla; needs many runs, not used for the release.
// Judged: venue, street, guests, near; the live total is shown only. Same places, hours and weekday kind in every run, else "not comparable".
// Unit = one whole run, built from its place visits (samples 20 s apart show the same Sims). Spread = the larger one of "between runs" and
// "between visits of the same place", so places that cancel out cannot hide it. Student's t, not the normal 2.49: a spread guessed from 2-5 runs
// is itself uncertain; the range of the ratio is Fieller's (exact for a ratio of two means). Exit 0 PASS, 1 FAIL, 2 usage, 3 not proven.
// 2. Town counters of the older queues (docs/1002 sec. 4): ON/OFF ratio of the `livecensus` counters over an ABBA queue. READ-ONLY.
//   node tools/harness/liveness-ratio.ts --on <log|dir>... --off <log|dir>...   (ts3native.log copies; a dir = its *ts3native*.log files)
//   node tools/harness/liveness-ratio.ts --dir <result dir>   (files whose name has an -on-/-off- job id, e.g. lv-on-a-ts3native.log)
//   node tools/harness/liveness-ratio.ts --self-check
// Per job the LAST `livecensus (hour|end):` line is taken; per arm the values are averaged; gated metric PASS = ON/OFF >= 0.9
// (OFF 0 passes). Exit 1 on FAIL or when an arm has no line. Gated: near street arrivalsPerDay visitsPerDay venue. Info: nearPeak streetPeak actors.
import assert from 'node:assert/strict';
import { existsSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { basename, join } from 'node:path';

export const GATED = ['near', 'street', 'arrivalsPerDay', 'visitsPerDay', 'venue'];
export const INFO = ['nearPeak', 'streetPeak', 'actors'];
export const MIN_RATIO = 0.9;
// "ts3fixes: livecensus end: days 2.00 samples 3 near 4.00 ..." (the prefix is optional: a bare log line matches too)
export const LINE_RE = /livecensus (?:hour|end): (.*)$/;
const PAIR_RE = /(?:^| )([A-Za-z]+) (-?\d+(?:\.\d+)?)(?= |$)/g;
export const ARM_RE = /(?:^|[-_])(on|off)(?:[-_]|\d|$)/i; // job id in a result file name

export function lastLine(text: string): Record<string, number> | null {
  let last: string | null = null;
  for (const l of text.split(/\r?\n/)) { const m = LINE_RE.exec(l); if (m) last = m[1]; }
  if (last === null) return null;
  const o: Record<string, number> = {};
  for (const m of last.matchAll(PAIR_RE)) o[m[1]] = Number(m[2]);
  return o;
}
const mean = (a: number[]) => a.reduce((s, x) => s + x, 0) / a.length;

export function compare(on: Record<string, number>[], off: Record<string, number>[]) {
  const rows = [...GATED, ...INFO].map(k => {
    const a = on.filter(j => k in j).map(j => j[k]), b = off.filter(j => k in j).map(j => j[k]);
    const onV = a.length ? mean(a) : NaN, offV = b.length ? mean(b) : NaN;
    const ratio = offV === 0 ? Infinity : onV / offV;
    const gated = GATED.includes(k);
    const ok = !gated || (a.length > 0 && b.length > 0 && (offV === 0 || ratio >= MIN_RATIO));
    return { k, onV, offV, ratio, gated, ok };
  });
  return { rows, pass: rows.every(r => r.ok) };
}

function expand(p: string): string[] {
  if (!existsSync(p)) throw new Error('missing path ' + p);
  if (!statSync(p).isDirectory()) return [p];
  return readdirSync(p).filter(f => /ts3native.*\.log$/i.test(f)).map(f => join(p, f));
}
function load(paths: string[]) {
  const jobs: Record<string, number>[] = [];
  for (const f of paths.flatMap(expand)) { const j = lastLine(readFileSync(f, 'utf8')); if (j) jobs.push(j); else console.log(`  no livecensus line in ${f}`); }
  return jobs;
}
export function report(on: Record<string, number>[], off: Record<string, number>[]): { text: string; pass: boolean } {
  if (!on.length || !off.length) return { text: `FAIL: ON jobs ${on.length}, OFF jobs ${off.length} (each arm needs a livecensus line)`, pass: false };
  const c = compare(on, off);
  const f = (x: number) => Number.isNaN(x) ? 'n/a' : x.toFixed(2);
  const lines = c.rows.map(r => `${r.ok ? 'ok  ' : 'FAIL'} ${r.k.padEnd(15)} ON ${f(r.onV).padStart(8)} OFF ${f(r.offV).padStart(8)} ratio ${r.ratio === Infinity ? 'inf' : f(r.ratio)}${r.gated ? '' : ' (info)'}`);
  return { text: `jobs ON ${on.length} OFF ${off.length}, gate ratio >= ${MIN_RATIO}\n${lines.join('\n')}\n${c.pass ? 'PASS' : 'FAIL'}`, pass: c.pass };
}

// ---- visible world ----
export const SIGNS = { venue: 'venue', street: 'street', guests: 'home', near: '' } as const; // sign -> kind of place it is judged at ('' = all)
type Sign = keyof typeof SIGNS;
const SIGN_NAMES = Object.keys(SIGNS) as Sign[];
const COUNTS = [...SIGN_NAMES, 'total'] as const;
export type Sample = { place: string; kind: string; hour: number; min: number; day: string } & Record<(typeof COUNTS)[number], number>; // NaN = not measured at this kind of place
export const MAX_DROP = 0.2; // a PASS needs a run set that could show this drop
export const VANILLA_APART = 0.1;
export const MIN_HOUR_SAMPLES = 2;
const MIN_SD = 0.29; // Sims are whole numbers: two visits that agree exactly still hide this much spread (1/sqrt(12))
const MAX_PAIRS = 200;
// one-sided Student quantiles for 1..20 degrees of freedom; more degrees use the last one (slightly too careful)
const T95 = [6.314, 2.92, 2.353, 2.132, 2.015, 1.943, 1.895, 1.86, 1.833, 1.812, 1.796, 1.782, 1.771, 1.761, 1.753, 1.746, 1.74, 1.734, 1.729, 1.725];
const T80 = [1.376, 1.061, 0.978, 0.941, 0.92, 0.906, 0.896, 0.889, 0.883, 0.879, 0.876, 0.873, 0.87, 0.868, 0.866, 0.865, 0.863, 0.862, 0.861, 0.86];
const tq = (q: number[], df: number) => q[Math.min(df, q.length) - 1];

// THE ONLY PLACE that knows the census line (live-tour.ts; "Census line" in the handoff): name=value fields, new ones at the end
export const CENSUS_RE = /livesample: (.*)$/;
export function parseSample(line: string): Sample | null {
  const m = CENSUS_RE.exec(line); if (!m) return null;
  const f = Object.fromEntries([...m[1].matchAll(/(?:^| )([a-z]+)=(\S+)/g)].map(x => [x[1], x[2]]));
  if (f.ok !== '1' || !f.cam || !f.place || !f.day) return null; // ok=0: household or camera was not there; no cam: line cut off by a crash
  const s: Sample = { place: f.place, kind: f.kind, hour: Number(f.hour), min: Number(f.min), day: f.day, venue: Number(f.venue), street: Number(f.street), guests: Number(f.guests), near: Number(f.near), total: Number(f.live) };
  const need = ['hour', 'min', 'total', ...SIGN_NAMES.filter(k => !SIGNS[k] || SIGNS[k] === s.kind)] as const;
  return need.every(k => Number.isFinite(s[k as 'hour'])) ? s : null;
}

type Visit = { key: string; kind: string } & Record<(typeof COUNTS)[number], number>;
export type Run = { name: string; visits: Map<string, Visit>; samples: Sample[] };
export function readRun(name: string, text: string): Run {
  const by = new Map<string, Sample[]>();
  let samples: Sample[] = [];
  for (const l of text.split(/\r?\n/)) {
    const s = parseSample(l); if (!s) continue;
    by.set(s.place, [...(by.get(s.place) ?? []), s]);
    if (samples.length && s.min < samples.at(-1)!.min) samples = []; // queue.ts appends a rerun on the same date to the same log: the last run counts
    samples.push(s);
  }
  const visits = new Map<string, Visit>();
  for (const [place, all] of by) {
    const hours = Map.groupBy(all, s => Math.floor(s.hour));
    for (const [h, a] of hours) if (a.length < MIN_HOUR_SAMPLES) hours.delete(h);
    if (!hours.size) continue;
    const kinds = new Set([...hours.values()].flat().map(s => /^(sat|sun)/i.test(s.day) ? 'weekend' : 'weekday'));
    const key = `${[...hours.keys()].sort((a, b) => a - b).join(',')} h ${[...kinds].sort().join('+')}`;
    const v = { key, kind: all[0].kind } as Visit;
    for (const c of COUNTS) v[c] = mean([...hours.values()].map(a => mean(a.map(s => s[c]))));
    visits.set(place, v);
  }
  return { name, visits, samples };
}

const sumSq = (a: number[]) => { const m = mean(a); return a.reduce((s, x) => s + (x - m) ** 2, 0); };
// smallest number of pairs whose can-show is at most `drop`; null = more than MAX_PAIRS
export function pairsNeeded(c: number, drop: number): number | null {
  for (let n = 2; n <= MAX_PAIRS; n++) if ((tq(T95, 2 * n - 2) + tq(T80, 2 * n - 2)) * c * Math.sqrt(2 / n) <= drop) return n;
  return null;
}
export type Status = 'PASS' | 'FAIL' | 'CAN-ONLY-SHOW' | 'HOLLOW' | 'INCONCLUSIVE' | 'NOT-COMPARABLE';
export type Row = { sign: Sign; status: Status; places: string[]; main?: number; vanilla?: number; ratio?: number; vanillaApart?: number | null; range?: [number, number] | null; canShow?: number | null; morePairs?: number | null; why: string; next: string };

export type Tour = { name: string; kind: string; from?: number; event?: boolean }[];
export function judge(sign: Sign, tour: Tour, main: Run[], van: Run[]): Row {
  const runs = [...main, ...van];
  const places = [...new Set([...tour, ...runs.flatMap(r => [...r.visits].map(([name, v]) => ({ name, kind: v.kind })))].filter(p => !SIGNS[sign] || p.kind === SIGNS[sign]).map(p => p.name))].sort();
  const row = (status: Status, why: string, next: string, more: Partial<Row> = {}): Row => ({ sign, status, places, why, next, ...more });
  if (!main.length || !van.length) return row('HOLLOW', `no ${main.length ? 'vanilla' : 'main'} run`, 'run the missing arm');
  const gaps = places.length ? places.flatMap(p => { const no = runs.filter(r => !r.visits.has(p)); return no.length === runs.length ? [`every run: ${p}`] : no.map(r => `${r.name}: ${p}`); }) : [`the tour has no ${SIGNS[sign]} place`];
  if (gaps.length) return row('HOLLOW', `no samples: ${gaps.join('; ')}`, 'find out why the tour did not count there, then rerun those jobs');
  for (const p of places) {
    const keys = new Set(runs.map(r => r.visits.get(p)!.key));
    if (keys.size > 1) return row('NOT-COMPARABLE', `${p}: ${[...keys].join(' against ')}`, 'rerun the odd job at the same hours and weekday kind');
  }
  const of = (rs: Run[]) => rs.map(r => mean(places.map(p => r.visits.get(p)![sign])));
  const a = of(main), b = of(van), m = mean(a), v = mean(b), nm = a.length, nv = b.length, df = nm + nv - 2;
  if (v === 0) return row('HOLLOW', 'vanilla shows nobody', 'choose another place or hour', { main: m, vanilla: v });
  const ratio = m / v, vanillaApart = nv > 1 ? (Math.max(...b) - Math.min(...b)) / v : null, seen = { main: m, vanilla: v, ratio, vanillaApart };
  if (df === 0) return row('CAN-ONLY-SHOW', 'one run per arm gives no spread: it can show no drop yet', 'run at least 1 more pair', { ...seen, range: null, canShow: null, morePairs: 1 });
  const visitSq = places.reduce((s, p) => s + [main, van].reduce((q, rs) => q + sumSq(rs.map(r => r.visits.get(p)![sign])), 0), 0);
  const sd = Math.max(Math.sqrt((sumSq(a) + sumSq(b)) / df), Math.sqrt(visitSq / df) / places.length, MIN_SD / Math.sqrt(places.length));
  const canShow = (tq(T95, df) + tq(T80, df)) * sd * Math.sqrt(1 / nm + 1 / nv) / v;
  // Fieller, 5 % on each side; q <= 0: vanilla itself is not clearly above 0, so the ratio has no range
  const k = (tq(T95, df) * sd) ** 2, q = v * v - k / nv, root = Math.sqrt(Math.max(0, (m * v) ** 2 - q * (m * m - k / nm)));
  const range: [number, number] | null = q > 0 ? [Math.max(0, (m * v - root) / q), (m * v + root) / q] : null;
  const atLimit = ratio >= MIN_RATIO - 1e-9;
  const need = pairsNeeded(sd / v, canShow > MAX_DROP || atLimit ? MAX_DROP : MIN_RATIO - ratio);
  const morePairs = need === null ? null : Math.max(1, need - Math.min(nm, nv));
  const nums = { ...seen, range, canShow, morePairs };
  // from three vanilla runs on their spread is already in the range, so the range alone decides
  if (nv === 2 && vanillaApart! > VANILLA_APART) return row('INCONCLUSIVE', `the two vanilla runs are ${pct(vanillaApart!)} apart`, 'compare the vanilla logs, then run 1 more pair: from three vanilla runs on the range decides', nums);
  if (range && range[1] < MIN_RATIO) return row('FAIL', `clear drop: at most ${pct(range[1])} of vanilla`, 'find the cause, do not release', { ...nums, morePairs: 0 });
  if (atLimit && canShow <= MAX_DROP && nm > 1 && nv > 1) return row('PASS', `could show a drop of ${pct(canShow)}`, 'none', { ...nums, morePairs: 0 });
  return row('CAN-ONLY-SHOW', canShow >= 1 ? 'can show no drop yet' : `can only show a drop of ${pct(canShow)}`, morePairs === null ? `more than ${MAX_PAIRS} pairs: count longer per visit instead` : `run ${morePairs} more pair(s)`, nums);
}
const pct = (x: number) => `${Math.round(x * 100)}%`;

export function judgeAll(tour: Tour, main: Run[], van: Run[]) {
  const signs = SIGN_NAMES.map(s => judge(s, tour, main, van));
  const exit = signs.some(r => r.status === 'FAIL') ? 1 : signs.every(r => r.status === 'PASS') ? 0 : 3;
  const total = (rs: Run[]) => { const a = rs.flatMap(r => [...r.visits.values()].map(v => v.total)); return a.length ? mean(a) : null; };
  return { verdict: ['PASS', 'FAIL', '', 'NOT-PROVEN'][exit], exit, minRatio: MIN_RATIO, maxDrop: MAX_DROP, runs: { main: main.map(r => r.name), vanilla: van.map(r => r.name) }, signs, info: { liveTotal: { main: total(main), vanilla: total(van) } } };
}
export function table(j: ReturnType<typeof judgeAll>): string {
  const f = (x?: number | null) => x == null ? '-' : x.toFixed(1), p = (x?: number | null) => x == null ? '-' : pct(x);
  const line = (c: string[]) => [6, 14, 7, 7, 6, 9, 8, 9].map((w, i) => c[i].padEnd(w)).join(' ') + ' ' + c[8];
  return [`runs: main ${j.runs.main.length}, vanilla ${j.runs.vanilla.length}; limit ${pct(MIN_RATIO)} of vanilla`,
    line(['sign', 'result', 'main', 'vanilla', 'ratio', 'range', 'can show', 'van apart', 'why / next step']),
    ...j.signs.map(r => line([r.sign, r.status, f(r.main), f(r.vanilla), p(r.ratio), r.range ? `${pct(r.range[0])}-${pct(r.range[1])}` : '-', p(r.canShow), p(r.vanillaApart), `${r.why} / ${r.next}`])),
    `live total (not judged): main ${f(j.info.liveTotal.main)}, vanilla ${f(j.info.liveTotal.vanilla)}`, j.verdict].join('\n');
}

// ---- noticeable (default mode) ----
export const ENOUGH = 0.5; // half the crowd still looks like the same place
export const TOO_FEW = 1 / 3; // below a third a busy place looks deserted
export const NEARLY_EMPTY = 0.5; // on average half a Sim: mostly nobody in sight
export const ALMOST_NOBODY = 1; // vanilla averages below one Sim: too few to compare
export const EMPTY_EXTRA_MIN = 60; // sim minutes = 1 min real time at normal speed: long enough to notice, and a tour visit lasts only 2-4 min
export const SEVERAL_GUESTS = 2; // guests at the same time: one visitor can be chance
export const EVENT_PEAK = 0.75; // an event is there for its crowd, so it needs more than a normal place
export const EVENT_START = 0.5; // it may still fill up, but must not open deserted
export const EVENT_PEAK_SAMPLES = 3; // peak = best average of 3 samples in a row: one busy moment is chance
export const EVENT_START_SAMPLES = 2; // the first samples after opening; more would hide an empty start
export const EVENT_MIN_PEAK = 4; // vanilla's peak below this: there was no event to compare with
export const MAX_RUNS = 2; // one pair, and one more after a CHECK
export type Place = { place: string; status: 'PASS' | 'FAIL' | 'CHECK' | 'HOLLOW' | 'INFO'; vanilla: number[]; main: number[]; vanillaEmpty: number; mainEmpty: number; why: string };

// longest time without anybody, in sim minutes: from the first empty sample to the next one with somebody (or the last sample)
export function emptyStretch(a: { min: number; n: number }[]): number {
  let from: number | null = null, most = 0;
  for (const { min, n } of a) { if (n === 0) from ??= min; if (from !== null) most = Math.max(most, min - from); if (n > 0) from = null; }
  return most;
}
export function notice(place: Tour[number], main: Run[], van: Run[]): Place {
  const sign = place.kind === 'home' ? 'guests' : place.kind as 'venue' | 'street';
  const none = (why: string): Place => ({ place: place.name, status: 'HOLLOW', vanilla: [], main: [], vanillaEmpty: NaN, mainEmpty: NaN, why });
  if (!main.length || !van.length) return none(`no ${main.length ? 'vanilla' : 'main'} run`);
  const at = (r: Run) => r.samples.filter(s => s.place === place.name && !(place.event && s.hour < place.from!)), all = [...main, ...van];
  const gaps = all.filter(r => !at(r).length).map(r => r.name);
  if (gaps.length) return none(`no samples in ${gaps.join(', ')}`);
  if (new Set(all.flatMap(at).map(s => /^(sat|sun)/i.test(s.day))).size > 1) return none('weekend against weekday: rerun the odd job');
  // a Sim can arrive late: only the hours that every run has are compared
  const hours = [...new Set(at(all[0]).map(s => Math.floor(s.hour)))].filter(h => all.every(r => at(r).filter(s => Math.floor(s.hour) === h).length >= MIN_HOUR_SAMPLES));
  if (!hours.length) return none('no hour that every run has');
  const of = (r: Run) => at(r).filter(s => hours.includes(Math.floor(s.hour))).map(s => ({ min: s.min, n: s[sign] }));
  const avg = (rs: Run[]) => rs.map(r => mean(of(r).map(s => s.n))), empty = (rs: Run[]) => Math.max(...rs.map(r => emptyStretch(of(r))));
  const peak = (rs: Run[]) => Math.max(...rs.flatMap(of).map(s => s.n));
  const o = { place: place.name, vanilla: avg(van), main: avg(main), vanillaEmpty: empty(van), mainEmpty: empty(main) }, v = mean(o.vanilla), m = mean(o.main);
  const say = (status: Place['status'], why: string): Place => ({ ...o, status, why });
  const check = (why: string) => say('CHECK', `${why}; ${Math.min(main.length, van.length) < MAX_RUNS ? 'run one more pair' : 'Rodney decides'}`);
  if (place.event) {
    if (!hours.includes(Math.floor(place.from!))) return none('opening hour not sampled in every run');
    const n = (r: Run) => of(r).map(s => s.n), top = (a: number[]) => Math.max(...a.map((_, i) => mean(a.slice(i, i + EVENT_PEAK_SAMPLES))).slice(0, Math.max(1, a.length - EVENT_PEAK_SAMPLES + 1)));
    const pv = mean(van.map(r => top(n(r)))), pm = mean(main.map(r => top(n(r)))), start = (rs: Run[]) => mean(rs.map(r => mean(n(r).slice(0, EVENT_START_SAMPLES)))), sv = start(van), sm = start(main);
    const nums = `event peak ${pv.toFixed(1)} / ${pm.toFixed(1)}, start ${sv.toFixed(1)} / ${sm.toFixed(1)}`;
    if (pv < EVENT_MIN_PEAK) return say('HOLLOW', `${nums}: no crowd in vanilla`);
    if (sm === 0 && sv > 0) return say('FAIL', `${nums}: empty at opening`);
    if (pm < pv * TOO_FEW) return say('FAIL', `${nums}: peak below a third`);
    return pm >= pv * EVENT_PEAK && sm >= sv * EVENT_START ? say('PASS', nums) : check(nums);
  }
  if (place.kind === 'home') return peak(van) >= SEVERAL_GUESTS && peak(main) === 0 ? check('vanilla had several guests, ours none') : say('INFO', 'guests are rare');
  if (v < ALMOST_NOBODY) return check('vanilla has almost nobody here');
  if (m < NEARLY_EMPTY) return say('FAIL', 'empty or nearly empty');
  if (m < v * TOO_FEW) return say('FAIL', 'below a third of vanilla');
  if (m < v * ENOUGH) return check('below half of vanilla');
  if (o.mainEmpty > o.vanillaEmpty + EMPTY_EXTRA_MIN) return check('empty much longer than vanilla');
  return say('PASS', 'Sims in sight');
}
export function noticeAll(tour: Tour, main: Run[], van: Run[]) {
  const places = tour.map(p => notice(p, main, van)), has = (s: Place['status']) => places.some(p => p.status === s);
  const verdict = has('FAIL') ? 'FAIL' : has('HOLLOW') || !has('PASS') && !has('CHECK') ? 'HOLLOW' : has('CHECK') ? 'CHECK' : 'PASS';
  return { mode: 'noticeable', verdict, exit: verdict === 'PASS' ? 0 : verdict === 'FAIL' ? 1 : 3, runs: { main: main.map(r => r.name), vanilla: van.map(r => r.name) }, places };
}
// ---- the far arm's ts3native.log (docs/handoff/far-standdown-1213.md): was far-Sim on for the whole run, and did it hold a Sim? ----
// builds from bugfix/far-standdown-1213 on write "farsim: stood down reason=..." at every stand-down; older ones show it only as the far gate line
export const STOOD_RE = /farsim: stood down reason=|far gate closed \(first missing stood down\)|farsim: hour .* stood=1$/;
// a far Sim, taken or held: the hour line with a count above 0; in older builds a detached far career or a far Sim's go-live
export const FAR_SIM_RE = /farsim: hour .*\b(?:far|held|goFar|demotes|takes)=[1-9]|farcareer: detach sim=|farsimt4: golive sim=/;
export type FarCheck = { run: string; status: 'PASS' | 'FAIL' | 'HOLLOW'; why: string };
// text null = no ts3native.log was given for this --main run
export function farCheck(run: string, text: string | null): FarCheck {
  if (text === null) return { run, status: 'HOLLOW', why: 'no ts3native.log for this run (--native): far-Sim not shown' };
  const lines = text.split(/\r?\n/), down = lines.find(l => STOOD_RE.test(l));
  if (down) return { run, status: 'FAIL', why: `far-Sim stood down: ${down.trim().slice(0, 200)}` };
  const n = lines.filter(l => FAR_SIM_RE.test(l)).length;
  if (n === 0) return { run, status: 'HOLLOW', why: 'no far Sim in the whole run' };
  return { run, status: 'PASS', why: `far-Sim on, ${n} lines with a far Sim, no stand-down` };
}
// the far verdict comes first: FAIL, then HOLLOW, then whatever the places say
export function withFar<T extends { verdict?: string; exit: number }>(j: T, far: FarCheck[]): T & { far: FarCheck[] } {
  const bad = far.find(f => f.status === 'FAIL') ?? far.find(f => f.status === 'HOLLOW');
  if (!bad) return { ...j, far };
  return { ...j, far, verdict: bad.status, exit: bad.status === 'FAIL' ? 1 : 3 };
}
export const farTable = (far: FarCheck[]) => far.map(f => `far-Sim ${f.run}: ${f.status}: ${f.why}`).join('\n');
// mutant: ["far: stand-down is hollow", "if (down) return { run, status: 'FAIL'", "if (down) return { run, status: 'HOLLOW'"]
// mutant: ["far: stand-down not looked for", "down = lines.find(l => STOOD_RE.test(l));", "down = undefined as string | undefined;"]
// mutant: ["far: new stand-down line not read", "/farsim: stood down reason=|far gate", "/far gate"]
// mutant: ["far: old gate line not read", "|far gate closed \\(first missing stood down\\)|", "|"]
// mutant: ["far: stood=1 hour line not read", "|farsim: hour .* stood=1$/", "/"]
// mutant: ["far: any gate close is a stand-down", "far gate closed \\(first missing stood down\\)", "far gate closed"]
// mutant: ["far: no far Sim passes", "if (n === 0) return { run, status: 'HOLLOW'", "if (false) return { run, status: 'HOLLOW'"]
// mutant: ["far: a zero hour line is a far Sim", "(?:far|held|goFar|demotes|takes)=[1-9]", "(?:far|held|goFar|demotes|takes)=[0-9]"]
// mutant: ["far: takes not counted", "(?:far|held|goFar|demotes|takes)=", "(?:far|held|goFar|demotes)="]
// mutant: ["far: held not counted", "(?:far|held|goFar|demotes|takes)=", "(?:far|goFar|demotes|takes)="]
// mutant: ["far: old detach line not read", "|farcareer: detach sim=|", "|"]
// mutant: ["far: old go-live line not read", "|farsimt4: golive sim=/", "/"]
// mutant: ["far: missing log passes", "if (text === null) return { run, status: 'HOLLOW'", "if (text === null) return { run, status: 'PASS'"]
// mutant: ["far: FAIL does not reach the verdict", "far.find(f => f.status === 'FAIL') ?? far.find(f => f.status === 'HOLLOW')", "far.find(f => f.status === 'HOLLOW')"]
// mutant: ["far: HOLLOW does not reach the verdict", "far.find(f => f.status === 'FAIL') ?? far.find(f => f.status === 'HOLLOW')", "far.find(f => f.status === 'FAIL')"]
// mutant: ["far: FAIL exits as not proven", "exit: bad.status === 'FAIL' ? 1 : 3", "exit: 3"]
// mutant: ["far: HOLLOW exits as FAIL", "exit: bad.status === 'FAIL' ? 1 : 3", "exit: 1"]
// mutant: ["far: place FAIL wins over a hollow far arm", "if (!bad) return { ...j, far };", "if (!bad || j.exit === 1) return { ...j, far };"]
// mutant: ["far: only the first main run is checked", "arm['--main'].map((p, i) =>", "arm['--main'].slice(0, 1).map((p, i) =>"]
// mutant: ["far: a native log that is not there reads as an empty log", "nat[i] && existsSync(nat[i]) ? readFileSync(nat[i], 'utf8') : null", "nat[i] && existsSync(nat[i]) ? readFileSync(nat[i], 'utf8') : ''"]
// mutant: ["far: not applied to --stats", "const j = withFar(stats ? judgeAll(tour, m, v) : noticeAll(tour, m, v), far);", "const j0 = stats ? judgeAll(tour, m, v) : noticeAll(tour, m, v), j = stats ? { ...j0, far } : withFar(j0, far);"]
export function noticeTable(j: ReturnType<typeof noticeAll>): string {
  const f = (a: number[]) => a.map(x => x.toFixed(1)).join(' / ') || '-', e = (x: number) => Number.isNaN(x) ? '-' : (x / 60).toFixed(1);
  const line = (c: string[]) => [18, 11, 11, 29].map((w, i) => c[i].padEnd(w)).join(' ') + ' ' + c[4];
  return [line(['place', 'vanilla', 'ours', 'longest empty (van/ours, min)', 'result']), // real minutes at normal speed
    ...j.places.map(p => line([p.place, f(p.vanilla), f(p.main), `${e(p.vanillaEmpty)} / ${e(p.mainEmpty)}`, `${p.status}: ${p.why}`])), j.verdict].join('\n');
}

// mutant: ["noticeable: half lowered", "ENOUGH = 0.5", "ENOUGH = 0.4"]
// mutant: ["noticeable: third lowered", "TOO_FEW = 1 / 3", "TOO_FEW = 1 / 5"]
// mutant: ["noticeable: nearly empty passes", "if (m < NEARLY_EMPTY) return", "if (false) return"]
// mutant: ["noticeable: thin vanilla judged", "if (v < ALMOST_NOBODY) return", "if (false) return"]
// mutant: ["noticeable: empty stretch ignored", "if (o.mainEmpty > o.vanillaEmpty + EMPTY_EXTRA_MIN) return", "if (false) return"]
// mutant: ["noticeable: empty stretch of vanilla ignored", "o.vanillaEmpty + EMPTY_EXTRA_MIN", "EMPTY_EXTRA_MIN"]
// mutant: ["noticeable: empty stretch limit back to 5 min", "EMPTY_EXTRA_MIN = 60", "EMPTY_EXTRA_MIN = 300"]
// mutant: ["event: peak limit lowered", "EVENT_PEAK = 0.75", "EVENT_PEAK = 0.7"]
// mutant: ["event: start limit lowered", "EVENT_START = 0.5", "EVENT_START = 0.4"]
// mutant: ["event: start not judged", " && sm >= sv * EVENT_START", ""]
// mutant: ["event: one busy moment is the peak", "EVENT_PEAK_SAMPLES = 3", "EVENT_PEAK_SAMPLES = 1"]
// mutant: ["event: later samples hide the start", "EVENT_START_SAMPLES = 2", "EVENT_START_SAMPLES = 4"]
// mutant: ["event: empty opening only checked", "if (sm === 0 && sv > 0) return", "if (false) return"]
// mutant: ["event: empty opening of vanilla fails ours", "sm === 0 && sv > 0", "sm === 0"]
// mutant: ["event: no crowd in vanilla judged", "if (pv < EVENT_MIN_PEAK) return", "if (false) return"]
// mutant: ["event: tiny peak only checked", "if (pm < pv * TOO_FEW) return", "if (false) return"]
// mutant: ["event: opening not seen", "if (!hours.includes(Math.floor(place.from!))) return", "if (false) return"]
// mutant: ["event: the hour before the opening counts", " && !(place.event && s.hour < place.from!)", ""]
// mutant: ["event: judged as a normal place", "if (place.event) {", "if (false) {"]
// mutant: ["noticeable: stretch never ends", "if (n > 0) from = null;", ""]
// mutant: ["noticeable: missing place passes", "if (gaps.length) return none", "if (false) return none"]
// mutant: ["noticeable: weekend compared", ".size > 1) return none", ".size > 2) return none"]
// mutant: ["noticeable: hours of one run counted", "hours.includes(Math.floor(s.hour))", "true"]
// mutant: ["noticeable: no guests is fine", "peak(main) === 0 ? check", "false ? check"]
// mutant: ["noticeable: one guest is several", "SEVERAL_GUESTS = 2", "SEVERAL_GUESTS = 1"]
// mutant: ["noticeable: third pair asked", "< MAX_RUNS ?", "<= MAX_RUNS ?"]
// mutant: ["noticeable: more than two pairs taken", "some(k => arm[k].length > MAX_RUNS)", "some(k => false)"]
// mutant: ["noticeable: FAIL hidden", "has('FAIL') ? 'FAIL' : ", ""]
// mutant: ["noticeable: HOLLOW hidden", "has('HOLLOW') || ", ""]
// mutant: ["noticeable: home alone passes", " || !has('PASS') && !has('CHECK')", ""]
// mutant: ["noticeable: CHECK exits 0", "verdict === 'FAIL' ? 1 : 3", "verdict === 'FAIL' ? 1 : 0"]
// mutant: ["noticeable: first run of an appended log counted", "s.min < samples.at(-1)!.min", "false"]
// mutant: ["limit 90 % lowered", "export const MIN_RATIO = 0.9;", "export const MIN_RATIO = 0.6;"]
// mutant: ["PASS without enough power", "canShow <= MAX_DROP && nm > 1", "nm > 1"]
// mutant: ["PASS with one vanilla run", "nm > 1 && nv > 1", "nm > 1"]
// mutant: ["drop called clear by the ratio alone", "range[1] < MIN_RATIO", "ratio < MIN_RATIO"]
// mutant: ["vanilla spread not looked at", "vanillaApart! > VANILLA_APART", "vanillaApart! > 99"]
// mutant: ["two-run rule used for three vanilla runs", "nv === 2 && ", ""]
// mutant: ["place missing in every run not seen", "new Set([...tour, ", "new Set(["]
// mutant: ["missing place passes", "if (gaps.length) return", "if (false) return"]
// mutant: ["other window compared", "if (keys.size > 1) return", "if (false) return"]
// mutant: ["weekday kind ignored", "? 'weekend' : 'weekday'", "? 'weekday' : 'weekday'"]
// mutant: ["spread between runs ignored", "Math.max(Math.sqrt((sumSq(a) + sumSq(b)) / df), ", "Math.max("]
// mutant: ["spread between visits ignored", "Math.sqrt(visitSq / df) / places.length, ", ""]
// mutant: ["normal instead of Student", "q[Math.min(df, q.length) - 1]", "q[19]"]
// mutant: ["one sample makes an hour", "a.length < MIN_HOUR_SAMPLES", "a.length < 1"]
// mutant: ["uncounted sample used", "f.ok !== '1' || ", ""]
// mutant: ["cut-off line used", "!f.cam || ", ""]
// mutant: ["dash read as a number", "need.every(k =>", "need.some(k =>"]
// mutant: ["empty vanilla place passes", "if (v === 0) return", "if (false) return"]
// mutant: ["live total judged", "const SIGN_NAMES = Object.keys(SIGNS) as Sign[];", "const SIGN_NAMES = [...Object.keys(SIGNS), 'total'] as Sign[];"]
// mutant: ["exit 0 when not proven", "? 0 : 3;", "? 0 : 0;"]
// mutant: ["FAIL hidden by another sign", "signs.some(r => r.status === 'FAIL') ? 1", "signs.every(r => r.status === 'FAIL') ? 1"]

const TOUR: Tour = [{ name: 'street', kind: 'street' }, { name: 'venue-a', kind: 'venue' }, { name: 'home', kind: 'home' }, { name: 'venue-b', kind: 'venue' }];
type Fake = { venueB?: number; street?: number; day?: string; start?: number; skip?: string; total?: number; extra?: string };
const OK = { place: 'street', kind: 'street', hour: 10.5, day: 'Monday', venue: '-', street: 3, guests: '-', near: 4, live: 80 };
const L = (o: object) => 'livesample: ' + Object.entries({ ok: 1, why: '-', min: Math.round(('hour' in o ? Number(o.hour) : OK.hour) * 60), ...OK, ...o, errors: 0, cam: '600,1550' }).map(([k, v]) => `${k}=${v}`).join(' ');
// a made-up run: venue-a and venue-b, street and home, 2 hours each, 3 samples an hour
function fake(name: string, n: number, o: Fake = {}): Run {
  const out = ['2026-12-12T12:00:00Z some other line'];
  ['street', 'venue-a', 'home', 'venue-b'].forEach((place, i) => {
    if (place === o.skip) return;
    const c = { venue: i % 2 ? (place === 'venue-b' ? o.venueB ?? n : n) : '-', street: i === 0 ? o.street ?? n : '-', guests: i === 2 ? n : '-', near: n, live: o.total ?? 80 };
    for (let s = 0; s < 6; s++) out.push('12:00:00 ' + L({ place, kind: place.split('-')[0], hour: (o.start ?? 10) + 2 * i + s / 3, day: o.day ?? 'Tuesday', ...c }));
  });
  return readRun(name, out.join('\n') + (o.extra ?? ''));
}
function selfCheckVisible() {
  const st = (m: Run[], v: Run[]) => Object.fromEntries(judgeAll(TOUR, m, v).signs.map(r => [r.sign, r.status]));
  const all = (s: Status) => ({ venue: s, street: s, guests: s, near: s });
  const van = [fake('v1', 10), fake('v2', 10.2)];
  // the census line: match, no match, not counted, cut off
  const real = 'livesample: place=venue-a-park kind=venue ok=1 why=- day=Monday hour=12.35 min=741 speed=Normal venue=7 street=- near=9 guests=- arrivals=- live=83 hidden=12 animals=1 errors=0 type=kBigPark lot=0xF5900033BA9E8C60 sel=0xF5900033BA9E8C60 cam=600,1550';
  assert.deepEqual(parseSample('12:00:00 ' + real + ' later=1'), { place: 'venue-a-park', kind: 'venue', hour: 12.35, min: 741, day: 'Monday', venue: 7, street: NaN, guests: NaN, near: 9, total: 83 });
  for (const s of ['livetour: place=home kind=home samples=9 ok=8', 'livesamples: ' + real.slice(12), real.replace('ok=1', 'ok=0'), real.replace('venue=7', 'venue=-'), real.replace('near=9', 'near=-'), real.slice(0, real.indexOf('3 hidden'))]) assert.equal(parseSample(s), null, s);
  // equal; 10 % drop (the limit itself); 30 % drop; in between: no clear answer, and the step says how many pairs
  const eq = judgeAll(TOUR, [fake('m1', 10.2), fake('m2', 10)], van);
  assert.deepEqual(eq.signs.map(r => r.status), ['PASS', 'PASS', 'PASS', 'PASS']); assert.equal(eq.exit, 0);
  const flat = [fake('v1', 10), fake('v2', 10)];
  assert.deepEqual(st([fake('m1', 9), fake('m2', 9)], flat), all('PASS'));
  const bad = judgeAll(TOUR, [fake('m1', 7), fake('m2', 7.1)], van);
  assert.deepEqual(bad.signs.map(r => r.status), ['FAIL', 'FAIL', 'FAIL', 'FAIL']); assert.equal(bad.exit, 1);
  const mid = judge('street', TOUR, [fake('m1', 8.5), fake('m2', 8.5)], flat);
  assert.equal(mid.status, 'CAN-ONLY-SHOW'); assert.ok(mid.morePairs! > 1 && mid.next.includes(`${mid.morePairs} more`), mid.next);
  // one sign down: the others still pass, the whole verdict is FAIL
  const one = judgeAll(TOUR, [fake('m1', 10, { street: 5 }), fake('m2', 10, { street: 5 })], van);
  assert.deepEqual(one.signs.filter(r => r.status === 'FAIL').map(r => r.sign), ['street']); assert.equal(one.exit, 1);
  // the live total never counts
  assert.equal(judgeAll(TOUR, [fake('m1', 10, { total: 20 }), fake('m2', 10, { total: 20 })], van).exit, 0);
  // empty arm, a run without lines, a missing place, nobody in vanilla
  assert.deepEqual(st([], van), all('HOLLOW')); assert.deepEqual(st([fake('m1', 10), fake('m2', 10)], []), all('HOLLOW'));
  assert.deepEqual(st([fake('m1', 10), readRun('m2', 'nothing')], van), all('HOLLOW')); assert.equal(judgeAll(TOUR, [], []).exit, 3);
  const gone = [fake('m1', 10), fake('m2', 10, { skip: 'venue-b' })];
  assert.deepEqual(st(gone, van), { ...all('PASS'), venue: 'HOLLOW', near: 'HOLLOW' }); assert.match(judge('venue', TOUR, gone, van).why, /m2: venue-b/);
  // a tour place missing in every run is named; a tour without a home place cannot judge guests
  const none = (n: string) => fake(n, 10, { skip: 'venue-b' });
  assert.deepEqual(st([none('m1'), none('m2')], [none('v1'), none('v2')]), { ...all('PASS'), venue: 'HOLLOW', near: 'HOLLOW' });
  assert.match(judge('venue', TOUR, [none('m1')], [none('v1')]).why, /every run: venue-b/);
  assert.match(judge('guests', [TOUR[0]], [], []).why, /no main run/); assert.match(judge('guests', [TOUR[0]], [readRun('m', '')], [readRun('v', '')]).why, /no home place/);
  assert.equal(judge('street', TOUR, van, [fake('v1', 10, { street: 0 }), fake('v2', 10, { street: 0 })]).status, 'HOLLOW');
  // other hours or a weekend day are not compared; another weekday is fine; a lone sample does not open an hour
  assert.deepEqual(st([fake('m1', 10), fake('m2', 10, { start: 11 })], van), all('NOT-COMPARABLE'));
  assert.deepEqual(st([fake('m1', 10), fake('m2', 10, { day: 'Saturday' })], van), all('NOT-COMPARABLE'));
  assert.deepEqual(st([fake('m1', 10), fake('m2', 10, { day: 'Friday' })], van), all('PASS'));
  assert.deepEqual(st([fake('m1', 10), fake('m2', 10, { extra: '\n' + L({ hour: 12.1 }) })], van), all('PASS'));
  // vanilla far apart wins over PASS and over FAIL
  for (const n of [10, 5]) assert.deepEqual(st([fake('m1', n), fake('m2', n)], [fake('v1', 10), fake('v2', 11.5)]), all('INCONCLUSIVE'));
  // three vanilla runs: the range alone decides (12 % apart: PASS, FAIL; far apart: nothing shown), the distance is still reported
  const van3 = [fake('v1', 9.4), fake('v2', 10), fake('v3', 10.6)], main3 = (n: number) => [1, 2, 3].map(i => fake('m' + i, n));
  assert.deepEqual(st(main3(10), van3), all('PASS')); assert.deepEqual(st(main3(6), van3), all('FAIL'));
  assert.ok(Math.abs(judge('street', TOUR, main3(10), van3).vanillaApart! - 0.12) < 1e-9);
  assert.deepEqual(st(main3(10), [fake('v1', 5), fake('v2', 10), fake('v3', 15)]), all('CAN-ONLY-SHOW'));
  // one huge run lifts the mean over the limit: never a PASS; places that cancel out inside a run neither
  assert.deepEqual(st([fake('m1', 7), fake('m2', 100)], van), all('CAN-ONLY-SHOW'));
  assert.equal(judge('venue', TOUR, [fake('m1', 5, { venueB: 15 }), fake('m2', 15, { venueB: 5 })], flat).status, 'CAN-ONLY-SHOW');
  // both venues move together between runs: the visits alone would look precise enough (20 %), the runs say 28 %
  assert.equal(judge('venue', TOUR, [fake('m1', 9.3), fake('m2', 10.7)], flat).status, 'CAN-ONLY-SHOW');
  // two runs per arm need Student: this spread can show 17 % with the last table row, 25 % with the right one
  assert.equal(judge('street', TOUR, [fake('m1', 9.5), fake('m2', 10.5)], [fake('v1', 9.6), fake('v2', 10.4)]).status, 'CAN-ONLY-SHOW');
  // one run per arm, or one vanilla run: no PASS
  assert.equal(judge('street', TOUR, [fake('m1', 10)], [fake('v1', 10)]).canShow, null);
  assert.deepEqual(st([1, 2, 3, 4].map(i => fake('m' + i, 10)), [fake('v1', 10)]), all('CAN-ONLY-SHOW'));
  // pairs: the design's 310 x c^2 (c = 20 %: 13) plus the Student margin, and the cap
  assert.equal(pairsNeeded(0.2, 0.2), 14); assert.equal(pairsNeeded(5, 0.2), null);
  assert.match(table(bad), /venue +FAIL .*do not release/);
}

// default mode: a made-up run from one list of counts per place, a sample every 20 sim minutes from hour 10 (venue: 14, home: 23)
function selfCheckNotice() {
  const tour = TOUR.slice(0, 3);
  const run = (name: string, street: number[], venue: number[], home: number[] = [0, 0, 0], o: { day?: string; late?: number } = {}) => readRun(name, ([['street', 'street', street, 10], ['venue-a', 'venue', venue, 14], ['home', 'guests', home, 23]] as const)
    .flatMap(([place, sign, ns, h]) => ns.map((n, i) => L({ place, kind: place.split('-')[0], hour: h + (o.late ?? 0) + i / 3, day: o.day ?? 'Tuesday', [sign]: n }))).join('\n'));
  const k = (n: number, len = 6) => Array<number>(len).fill(n), van = run('v1', k(6), k(9));
  const st = (m: Run[], v = [van]) => { const j = noticeAll(tour, m, v); return [...j.places.map(p => p.status), j.verdict, j.exit].join(' '); };
  // PASS: equal, exactly half
  assert.equal(st([run('m', k(6), k(9))]), 'PASS PASS INFO PASS 0');
  assert.equal(st([run('m', k(3), [4, 5, 4, 5, 4, 5])]), 'PASS PASS INFO PASS 0');
  // FAIL: empty, nearly empty (0.33 of 1.2: not below a third), below a third; one bad place fails the whole verdict
  assert.equal(st([run('m', k(0), k(9))]), 'FAIL PASS INFO FAIL 1');
  assert.equal(st([run('m', [1, 0, 1, 0, 0, 0, 1, 0], k(9))], [run('v', [1, 1, 1, 1, 1, 1, 1, 1], k(9))]), 'FAIL PASS INFO FAIL 1');
  assert.equal(st([run('m', k(6), [2, 3, 3, 3, 3, 3])]), 'PASS FAIL INFO FAIL 1');
  // CHECK: exactly a third, between a third and half, vanilla itself almost empty (also when ours has nobody or more)
  assert.equal(st([run('m', k(2), [4, 4, 4, 4, 5, 4])]), 'CHECK CHECK INFO CHECK 3');
  for (const n of [0, 4]) assert.equal(st([run('m', k(n), k(9))], [run('v', [1, 0, 1, 0, 1, 0], k(9))]), 'CHECK PASS INFO CHECK 3');
  // empty stretch: 80 sim minutes against none is too long, 60 is the limit, vanilla's own stretch is allowed on top
  const gap = (zeros: number, n = 12) => [...k(0, zeros), ...k(n, 24 - zeros)], long = run('v', k(6), k(6, 24));
  assert.equal(emptyStretch([0, 0, 1, 0, 0, 0].map((n, i) => ({ min: i * 20, n }))), 40); assert.equal(emptyStretch([{ min: 5, n: 1 }]), 0);
  assert.equal(st([run('m', k(6), gap(3))], [long]), 'PASS PASS INFO PASS 0');
  assert.equal(st([run('m', k(6), gap(4))], [long]), 'PASS CHECK INFO CHECK 3');
  assert.equal(st([run('m', k(6), gap(4))], [run('v', k(6), gap(1, 6))]), 'PASS PASS INFO PASS 0');
  // guests: information, unless vanilla had several at once and ours none
  assert.equal(st([run('m', k(6), k(9), [0, 0, 0])], [run('v', k(6), k(9), [0, 1, 1])]), 'PASS PASS INFO PASS 0');
  assert.equal(st([run('m', k(6), k(9), [0, 0, 0])], [run('v', k(6), k(9), [0, 2, 1])]), 'PASS PASS CHECK CHECK 3');
  assert.equal(st([run('m', k(6), k(9), [0, 1, 0])], [run('v', k(6), k(9), [0, 3, 3])]), 'PASS PASS INFO PASS 0');
  // event (from hour 14): peak of three in a row and the first two samples; the same counts at home are the party guests
  const ev = (m: number[][], v: number[][] = [[4, 4, 8, 8, 8, 8]], from = 14) => ['venue', 'home'].map(kind => {
    const r = (a: number[][], x: string) => a.map((c, i) => readRun(x + i, c.map((n, s) => L({ place: 'event', kind, hour: 14 + s / 3, [kind === 'home' ? 'guests' : 'venue']: n })).join('\n')));
    return notice({ name: 'event', kind, event: true, from }, r(m, 'm'), r(v, 'v'));
  });
  const es = (s: Place['status'], ...a: Parameters<typeof ev>) => assert.deepEqual(ev(...a).map(p => p.status), [s, s], JSON.stringify(a));
  es('PASS', [[4, 4, 8, 8, 8, 8]]); es('PASS', [[2, 2, 6, 6, 6, 2]]); // exactly 0.75 and 0.5
  es('CHECK', [[4, 4, 5.8, 5.8, 5.8, 4]]); es('CHECK', [[2, 1.8, 8, 8, 8, 8]]); // just below one of the two limits (pooled runs can be fractions)
  es('CHECK', [[4, 4, 4, 8, 4, 4]]); // one busy moment is no peak
  es('FAIL', [[0, 0, 8, 8, 8, 8]]); es('CHECK', [[0, 1, 8, 8, 8, 8]]); es('FAIL', [[2, 2, 2, 2, 2, 2]]);
  es('PASS', [[0, 0, 8, 8, 8, 8]], [[0, 0, 8, 8, 8, 8]]); // vanilla opens empty too
  es('HOLLOW', [[3, 3, 3, 3, 3, 3]], [[3, 3, 3, 3, 3, 3]]); es('PASS', [[4, 4, 4, 4, 4, 4]], [[4, 4, 4, 4, 4, 4]]);
  es('HOLLOW', [[4, 4, 8, 8, 8, 8]], undefined, 13); // the opening hour itself was not sampled
  es('PASS', [[0, 0, 0, 4, 4, 8, 8, 8, 8]], [[0, 0, 0, 4, 4, 8, 8, 8, 8]], 15); es('FAIL', [[9, 9, 9, 0, 0, 8, 8, 8, 8]], [[0, 0, 0, 4, 4, 8, 8, 8, 8]], 15); // the hour before the opening does not count
  assert.match(ev([[4, 4, 4, 4, 4, 4]])[0].why, /^event peak 8\.0 \/ 4\.0, start 4\.0 \/ 4\.0; run one more pair$/);
  // the second pair is pooled: 4 and 8 of 8 = 0.75
  es('PASS', [[4, 4, 4, 4, 4, 4], [4, 4, 8, 8, 8, 8]], [[4, 4, 8, 8, 8, 8], [4, 4, 8, 8, 8, 8]]);
  // a good street does not hide an empty festival
  const fest = [{ ...tour[0] }, { ...tour[1], event: true, from: 14 }];
  assert.equal(noticeAll(fest, [run('m', k(9), [0, 0, 9, 9, 9, 9])], [van]).verdict, 'FAIL');
  // HOLLOW: no run, a place missing (named), other kind of day, no shared hour, only guests measured
  assert.equal(st([]), 'HOLLOW HOLLOW HOLLOW HOLLOW 3'); assert.equal(st([van], []), 'HOLLOW HOLLOW HOLLOW HOLLOW 3');
  assert.equal(st([run('m', k(6), [])]), 'PASS HOLLOW INFO HOLLOW 3'); assert.match(notice(tour[1], [run('m', k(6), [])], [van]).why, /no samples in m$/);
  assert.equal(st([run('m', k(6), k(9), k(0), { day: 'Saturday' })]), 'HOLLOW HOLLOW HOLLOW HOLLOW 3');
  assert.equal(st([run('m', k(6), k(9), k(0), { late: 2 })]), 'HOLLOW HOLLOW HOLLOW HOLLOW 3');
  assert.equal(noticeAll([tour[2]], [van], [van]).verdict, 'HOLLOW');
  // a late arrival: only the shared second hour counts, not the empty first hour of vanilla
  assert.deepEqual(notice(tour[0], [run('m', k(6, 3), k(9), k(0), { late: 1 })], [run('v', [0, 0, 0, 6, 6, 6], k(9))]).vanilla, [6]);
  // a rerun appended to the same log: only the last run counts
  const lines = (n: number) => k(n).map((x, i) => L({ place: 'street', kind: 'street', hour: 10 + i / 3, street: x })).join('\n');
  assert.deepEqual(readRun('m', lines(9) + '\n' + lines(1)).samples.map(s => s.street), k(1));
  // second pair: the averages are pooled, both numbers are shown, and an open case goes to Rodney instead of a third pair
  const low = run('m1', k(2), k(9));
  assert.match(notice(tour[0], [low], [van]).why, /run one more pair$/);
  assert.equal(st([low, run('m2', k(6), k(9))], [van, van]), 'PASS PASS INFO PASS 0');
  const two = noticeAll(tour, [low, run('m2', k(3), k(9))], [van, van]);
  assert.equal(two.verdict, 'CHECK'); assert.match(noticeTable(two), /street +6\.0 \/ 6\.0 +2\.0 \/ 3\.0 +0\.0 \/ 0\.0 +CHECK: below half of vanilla; Rodney decides\n/);
}

function selfCheckFar() {
  const hour = (far: number, held: number, go: number, dem: number, takes: number, stood: number) => `ts3fixes: farsim: hour far=${far} held=${held} goFar=${go} demotes=${dem} takes=${takes} stood=${stood}`;
  const head = 'ts3fixes: farsim: stood down reason=audit tick=108388 householdInFar=0 hhCaught=1 drift=0 ownerConflict=0 sims=1 more=0';
  const gate = 'ts3fixes: clouded-desim: far gate closed (first missing stood down)', open = 'ts3fixes: clouded-desim: far gate open';
  const detach = 'ts3fixes: farcareer: detach sim=Gunther Goth job=Business level=8 perf=40.0', golive = 'ts3fixes: farsimt4: golive sim=Katrina Pala kind=3 onscreen=False cam=227m household=227m rfar=450m';
  // regex cases: each stand-down form, each far-Sim form, and the lines that are neither (real lines of the 2026-12-13 EA runs and of the new build)
  for (const s of [head, gate, hour(0, 0, 3, 1, 0, 1), 'ts3fixes: farsim: stood down reason=clamp tick=5 householdInFar=0 hhCaught=0 drift=0 ownerConflict=0 sims=0 more=0']) assert.ok(STOOD_RE.test(s), s);
  for (const s of [open, 'ts3fixes: clouded-desim: far gate closed (first missing farsimoneinst)', hour(3, 1, 3, 1, 0, 0), hour(1, 0, 1, 0, 0, 10), detach,
    'ts3fixes: farsim: shadow household end: householdInFar 0 hhCaughtInFar 0 driftHousehold 0 ownerConflict 0 fViolations 0 illegal 0 stoodDown 0 hhBlockedAtGoFar 0 scopePromoted 0']) assert.ok(!STOOD_RE.test(s), s);
  for (const s of [hour(3, 0, 0, 0, 0, 0), hour(0, 2, 0, 0, 0, 0), hour(0, 0, 1, 0, 0, 0), hour(0, 0, 0, 1, 0, 0), hour(0, 0, 0, 0, 1, 0), detach, golive]) assert.ok(FAR_SIM_RE.test(s), s);
  for (const s of [hour(0, 0, 0, 0, 0, 0), hour(0, 0, 0, 0, 0, 1), open, 'ts3fixes: farsimt4: Gunther Goth rebuilt before due alarm', 'ts3fixes: liveness hour: checks 40 short 3 wakeT4 2 wakeT3 1',
    'ts3fixes: farsim: shadow on (docs/345), model v2']) assert.ok(!FAR_SIM_RE.test(s), s);
  const st = (t: string | null) => farCheck('m', t).status;
  // PASS: a far Sim and no stand-down (new build; old build = the two real runs lvv-sv-main-0414 and lvv-bp-main-0331: gate open, detach lines)
  assert.equal(st([open, hour(0, 0, 0, 0, 0, 0), hour(2, 1, 3, 1, 0, 0)].join('\r\n')), 'PASS'); assert.equal(st([open, detach, detach, open].join('\n')), 'PASS'); assert.equal(st(golive), 'PASS');
  // FAIL: a stand-down, also with far Sims before it (event-crowds ev-on 02:44: detach, then the gate line), in each of its three forms
  assert.equal(st([open, detach, gate, detach].join('\n')), 'FAIL'); assert.equal(st([hour(2, 1, 3, 1, 0, 0), head].join('\n')), 'FAIL'); assert.equal(st([hour(2, 1, 3, 1, 0, 0), hour(0, 0, 3, 1, 0, 1)].join('\n')), 'FAIL');
  assert.match(farCheck('m', [detach, gate].join('\n')).why, /stood down: ts3fixes: clouded-desim: far gate closed/);
  // HOLLOW: far-Sim on but nobody far, an empty log, no log
  assert.equal(st([open, hour(0, 0, 0, 0, 0, 0)].join('\n')), 'HOLLOW'); assert.equal(st(''), 'HOLLOW'); assert.equal(st(null), 'HOLLOW'); assert.match(farCheck('m', null).why, /--native/);
  // the far verdict comes before the places: FAIL beats everything, HOLLOW beats a place PASS and a place FAIL, PASS changes nothing
  const P = { verdict: 'PASS', exit: 0 }, F = { verdict: 'FAIL', exit: 1 }, f = (s: FarCheck['status']): FarCheck => ({ run: 'm', status: s, why: 'x' });
  assert.deepEqual(withFar(P, [f('PASS'), f('PASS')]), { ...P, far: [f('PASS'), f('PASS')] }); assert.deepEqual(withFar(F, [f('PASS')]), { ...F, far: [f('PASS')] });
  assert.deepEqual([withFar(P, [f('PASS'), f('FAIL')]).verdict, withFar(P, [f('PASS'), f('FAIL')]).exit], ['FAIL', 1]);
  assert.deepEqual([withFar(P, [f('HOLLOW'), f('FAIL')]).verdict, withFar(P, [f('HOLLOW'), f('FAIL')]).exit], ['FAIL', 1]);
  assert.deepEqual([withFar(P, [f('PASS'), f('HOLLOW')]).verdict, withFar(P, [f('PASS'), f('HOLLOW')]).exit], ['HOLLOW', 3]);
  assert.deepEqual([withFar(F, [f('HOLLOW')]).verdict, withFar(F, [f('HOLLOW')]).exit], ['HOLLOW', 3]);
  assert.deepEqual(withFar({ exit: 0 }, [f('FAIL')]).exit, 1);   // --stats has no verdict word
  assert.deepEqual(withFar(P, []), { ...P, far: [] });   // the town-counter mode and old calls: nothing to check
  // through the command line: logs from files, the second --main run without its log is HOLLOW, a stand-down in the second log is FAIL
  const d = mkdtempSync(join(tmpdir(), 'lvf-'));
  try {
    const job = join(d, 'job.log'), ok = join(d, 'ok-ts3native.log'), bad = join(d, 'bad-ts3native.log'), none = join(d, 'none-ts3native.log'), o = join(d, 'o.json');
    writeFileSync(job, 'nothing'); writeFileSync(ok, [open, detach].join('\n')); writeFileSync(bad, [detach, gate].join('\n')); writeFileSync(none, open);
    const far = (a: string[]) => { const rc = main(['--main', job, job, '--vanilla', job, '--json', o, ...a]); return [rc, ...JSON.parse(readFileSync(o, 'utf8')).far.map((x: FarCheck) => x.status)].join(' '); };
    assert.equal(far(['--native', ok, ok]), '3 PASS PASS');        // the places are hollow (no census lines), far-Sim is fine
    assert.equal(far(['--native', ok, bad]), '1 PASS FAIL'); assert.equal(far(['--native', bad, ok]), '1 FAIL PASS');
    assert.equal(far(['--native', ok]), '3 PASS HOLLOW'); assert.equal(far([]), '3 HOLLOW HOLLOW'); assert.equal(far(['--native', ok, none]), '3 PASS HOLLOW');
    assert.equal(far(['--native', ok, join(d, 'gone.log')]), '3 PASS HOLLOW'); assert.match(JSON.parse(readFileSync(o, 'utf8')).far[1].why, /no ts3native\.log for this run/);   // a path that is not there is "no log", not "nobody far"
    assert.equal(far(['--stats', '--native', ok, bad]), '1 PASS FAIL');
    assert.equal(JSON.parse(readFileSync(o, 'utf8')).far[1].status, 'FAIL');
    assert.equal(main(['--main', job, '--vanilla', job, '--native', ok, ok]), 2);   // more native logs than main runs
  } finally { rmSync(d, { recursive: true, force: true }); }
}

function selfCheck() {
  selfCheckVisible();
  selfCheckNotice();
  selfCheckFar();
  const end = (n: number, st: number) => `ts3fixes: livecensus end: days 2.00 samples 3 near ${n} nearPeak 6 street ${st} streetPeak 3 arrivals 5 arrivalsPerDay 2.50 visitStarts 1 visitsPerDay 0.50 venue 6.00 venueSamples 2 actors 32.00 farHeld 6.00 errors 0`;
  const hour = 'ts3fixes: livecensus hour: days 0.04 samples 1 near 9.00 street 9.00 arrivalsPerDay 9.00';
  // regex cases: LINE_RE matches hour/end (with or without prefix), not the "on" banner or other lines; ARM_RE picks the arm
  for (const s of [end(4, 1.33), hour, 'livecensus end: days 1']) assert.ok(LINE_RE.test(s), s);
  for (const s of ['ts3fixes: livecensus: on (docs/1002), radius 60 m, sample 10 min, poll 2 min; read-only', 'ts3fixes: livecensus hours: x', 'livecensus end days 1']) assert.ok(!LINE_RE.test(s), s);
  for (const [s, a] of [['lv-on-a-ts3native.log', 'on'], ['lv-off-b-ts3native.log', 'off'], ['on1', 'on'], ['x_OFF_y', 'off']] as const) assert.equal(ARM_RE.exec(s)?.[1].toLowerCase(), a, s);
  for (const s of ['lv-online-ts3native.log', 'lv-offset-a.log', 'monday']) assert.equal(ARM_RE.exec(s), null, s);
  // last line wins, hour then end
  assert.equal(lastLine(hour + '\nnoise\n' + end(4, 1.33) + '\n')?.near, 4);
  assert.equal(lastLine(end(4, 1.33) + '\n' + hour)?.near, 9);
  assert.equal(lastLine('nothing here'), null);
  assert.equal(lastLine(end(4, 1.33))?.arrivalsPerDay, 2.5);
  const J = (n: number, st: number) => lastLine(end(n, st))!;
  // equal passes, exactly 0.9 passes (boundary), below fails (mutant: > instead of >=, or wrong threshold)
  assert.ok(compare([J(4, 1)], [J(4, 1)]).pass);
  assert.ok(compare([J(3.6, 1)], [J(4, 1)]).pass);
  assert.ok(!compare([J(3.59, 1)], [J(4, 1)]).pass);
  assert.ok(compare([J(9, 2)], [J(4, 1)]).pass); // ON above OFF passes
  // averaging per arm (ABBA): ON 3+4.2 = 3.6 vs OFF 4
  assert.ok(compare([J(3, 1), J(4.2, 1)], [J(4, 1), J(4, 1)]).pass);
  // OFF 0 passes even with ON 0 (street 0 in vanilla)
  assert.ok(compare([J(4, 0)], [J(4, 0)]).pass);
  // a failing gated metric is named, an info metric never fails
  const bad = compare([J(4, 0.5)], [J(4, 1)]);
  assert.deepEqual(bad.rows.filter(r => !r.ok).map(r => r.k), ['street']);
  const info = { ...J(4, 1), actors: 1 };
  assert.ok(compare([info], [J(4, 1)]).pass);
  // empty arm FAILs
  assert.ok(!report([], [J(4, 1)]).pass && !report([J(4, 1)], []).pass);
  // files and dirs
  const d = mkdtempSync(join(tmpdir(), 'lvr-'));
  try {
    writeFileSync(join(d, 'lv-on-a-ts3native.log'), end(4, 1)); writeFileSync(join(d, 'lv-off-a-ts3native.log'), end(4, 1)); writeFileSync(join(d, 'other.txt'), end(1, 1));
    assert.equal(expand(d).length, 2);
    assert.equal(main(['--dir', d]), 0);
    writeFileSync(join(d, 'lv-on-a-ts3native.log'), end(1, 1));
    assert.equal(main(['--dir', d]), 1);
    // visible mode: logs in, JSON out, exit 3 without census lines; --json without a file is a usage error
    const o = join(d, 'o.json'), x = join(d, 'other.txt');
    assert.equal(main(['--main', x, '--vanilla', x, '--json', o]), 3);
    assert.equal(JSON.parse(readFileSync(o, 'utf8')).places[0].status, 'HOLLOW');
    assert.equal(main(['--main', x, x, x, '--vanilla', x]), 2); assert.equal(main(['--stats', '--main', x, x, x, '--vanilla', x]), 3);
    assert.equal(main(['--stats', '--main', x, '--vanilla', x, '--json', o]), 3);
    assert.equal(JSON.parse(readFileSync(o, 'utf8')).signs[0].status, 'HOLLOW');
    assert.equal(main(['--main', x, '--vanilla', x, '--json']), 2);
    assert.match(JSON.parse(readFileSync(o, 'utf8')).signs[2].why, /every run: home/);
    assert.equal(main(['--main', x, '--vanilla', x, '--repro', 'no-such-repro']), 2);
    assert.equal(main(['--main', join(d, 'gone.log'), '--vanilla', x]), 2);
  } finally { rmSync(d, { recursive: true, force: true }); }
  console.log('liveness-ratio self-check OK');
}

function mainVisible(argv: string[]): number {
  const stats = argv.includes('--stats'); argv = argv.filter(a => a !== '--stats');
  const arm: Record<string, string[]> = { '--main': [], '--vanilla': [], '--json': [], '--repro': [], '--native': [] };
  let cur = ''; for (const a of argv) if (a in arm) cur = a; else if (cur) arm[cur].push(a);
  if (['--json', '--repro'].some(k => argv.includes(k) && arm[k].length !== 1) || arm['--native'].length > arm['--main'].length) { console.log('usage: --main <job log>... --vanilla <job log>... [--native <ts3native.log of each --main run>...] [--json <file>] [--repro <id>] [--stats]'); return 2; }
  if (!stats && ['--main', '--vanilla'].some(k => arm[k].length > MAX_RUNS)) { console.log(`at most ${MAX_RUNS} runs per arm: after the second pair Rodney decides (more runs: --stats)`); return 2; }
  const id = arm['--repro'][0] ?? 'world-liveness-visible-bp';
  const repro = JSON.parse(readFileSync(join(import.meta.dirname, 'repros.json'), 'utf8')).find((r: any) => r.id === id);
  const tour: Tour | undefined = repro?.steps.find((s: any) => s.cmd === 'live_tour')?.args.places;
  if (!tour?.length) { console.log(`no live_tour places in repro ${id}`); return 2; }
  const lost = [...arm['--main'], ...arm['--vanilla']].filter(p => !existsSync(p));
  if (lost.length) { console.log('missing log: ' + lost.join(', ')); return 2; } // a crash would exit 1, which means FAIL
  const runs = (ps: string[]) => ps.map(p => readRun(basename(p), readFileSync(p, 'utf8')));
  const m = runs(arm['--main']), v = runs(arm['--vanilla']);
  const nat = arm['--native'];
  const far = arm['--main'].map((p, i) => farCheck(basename(p), nat[i] && existsSync(nat[i]) ? readFileSync(nat[i], 'utf8') : null));
  const j = withFar(stats ? judgeAll(tour, m, v) : noticeAll(tour, m, v), far);
  console.log(('signs' in j ? table(j as any) : noticeTable(j as any)) + (far.length ? '\n' + farTable(far) + '\nwith far-Sim: ' + (j.verdict ?? (j.exit === 0 ? 'PASS' : j.exit === 1 ? 'FAIL' : 'not proven')) : ''));
  if (arm['--json'][0]) writeFileSync(arm['--json'][0], JSON.stringify(j, null, 2) + '\n');
  return j.exit;
}

function main(argv: string[]): number {
  if (argv[0]?.match(/^--(main|vanilla|json|repro|stats|native)$/)) return mainVisible(argv);
  let mode: 'on' | 'off' | 'dir' | null = null; const on: string[] = [], off: string[] = [];
  for (const a of argv) {
    if (a === '--on') mode = 'on'; else if (a === '--off') mode = 'off'; else if (a === '--dir') mode = 'dir';
    else if (mode === 'on') on.push(a); else if (mode === 'off') off.push(a);
    else if (mode === 'dir') for (const f of expand(a)) { const m = ARM_RE.exec(f.split(/[\\/]/).pop()!); if (m) (m[1].toLowerCase() === 'on' ? on : off).push(f); }
    else { console.log('usage: liveness-ratio.ts --main <job log>... --vanilla <job log>... [--json <file>] [--repro <id>] [--stats] | --on <log|dir>... --off <log|dir>... | --dir <dir> | --self-check'); return 2; }
  }
  const r = report(load(on), load(off));
  console.log(r.text);
  return r.pass ? 0 : 1;
}

if (process.argv.includes('--self-check')) selfCheck();
else if (import.meta.main) process.exit(main(process.argv.slice(2)));
