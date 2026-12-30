// Lead queue (docs/901 §4.1, v2 §8): the log-issues.ts census rolled up into bug FAMILIES, with a lead state file, so a new
// agent starts from the ranked lead list and never from a lead somebody already closed. Reads only; never talks to the game.
//   node tools/harness/lead-queue.ts [--runs ~/dev/ts3-runs] [--user-dir <The Sims 3 user folder>] [--top 8] [--leads 30]
//        [--family <id>] [--json out.json] [--doc out.md]
//   node tools/harness/lead-queue.ts --seed [--prs prs.json] [--write]   (propose state rows from docs/registry.md + our PRs)
//   node tools/harness/lead-queue.ts --outcome '{"lead":"<kind>|<key>","verdict":"no-repro","tokens":0,"game_min":0}'
//   node tools/harness/lead-queue.ts --self-check
// Sources (kinds): the log-issues census of <runs>/phase-*/ts3native.log + userlogs + ErrorTrap reports; play hitches from
// <runs>/s*-report.md per-hitch rows (kind `hitch`, key = cause: caller; one row per log and time, load-screen frames dropped:
// log-issues.ts loadPhases); <runs>/scan-queue.txt static hits, joined onto the leads whose interaction or holder names the
// hit's class (exact token), a joined hit is `hot`.
// Family = the first FAMILIES rule that matches (kind first, then the interaction / target / holder names in the key). A family
// groups issues that share game code, so one shared fix or one shared helper can close many keys.
// Per lead: events, runs and events per run, per run mode (fixes-on / default / player logs). Score = (on runs + default runs
// + 3 x player runs) x log10(10 + events). Family score = sum of its open leads.
// Flags: `on-only` = seen in >= 10 fixes-on runs and in no default or player run; `player` = seen in a player log.
// Switch hints (docs/901 §4.2, over the fixes-on + default runs, switches from each run's earlyfix.txt; switches that were on
// in exactly the same runs count as one, shown as `name (+n same runs)`): `fixed-by` = runs with the switch on show the lead
// 5x less often than runs without it and >= 3 fewer runs than that rate predicts; `suspect` = the reverse (5x more often,
// >= 5 runs with it, >= 3 more than predicted; listed first when its fixes-on rate per run is also >= 3x the default rate, or
// when it is `on-only`): a regression candidate. Diagnostic switches (DIAG_SWITCH) are left out. Both are correlations, not proof:
// confirm with one repro run.
// State (tools/harness/lead-state.json, {"<kind>|<key>": {"state", "ref", "why"}}): built, proven, no-gain, by-design, not-ours,
// claimed, difficult. Any state takes the lead out of the open list; `claimed` rows are listed apart. A lead without a state
// row whose token is a word in docs/*.md or the ts3fixes source is `mentioned` (weak: read the doc before reopening it).
// Outcome log (docs/data/lead-outcomes.jsonl, docs/901 §4.8): one row per lead worked; a verdict other than no-repro sets the
// lead's state; a second no-repro sets `difficult` (the agent stops there).
import assert from 'node:assert/strict';
import { appendFileSync, existsSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { ghDev } from './gh-dev.ts';
import { homedir } from 'node:os';
import { basename, join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { fileURLToPath } from 'node:url';
import { stillByDesign } from './stuck-rule.ts';
import { Census, loadPhases, loadRuns, scanErrorTrap, scanLog, scanSnaps, type Issue, type Run } from './log-issues.ts';

const ROOT = resolve(import.meta.dirname, '..', '..');
export const STATE = join(import.meta.dirname, 'lead-state.json');
export const OUTCOMES = join(ROOT, 'docs', 'data', 'lead-outcomes.jsonl');
const UPSTREAM = 'rodneypantonial/sims3-modernization';

export type Family = { id: string; title: string; kinds?: RegExp; key?: RegExp; shared: string };
// Order matters: the first match wins. Kind-only families first (their keys name holders and counters, not interactions).
export const FAMILIES: Family[] = [
  { id: 'hitch', title: 'Play hitches by caller (sim-thread CPU, sync plans, job and lock waits)', kinds: /^hitch$/, shared: 'exact memos and lot-scoped lists (docs/872 AP items, spatialcache); caller census first (docs/901 B4)' },
  { id: 'engine-lock', title: 'Engine lock waits (sim thread behind the route worker or main)', kinds: /^lock$/, shared: 'RO clones / snapshot reads of the routing data (docs/918 readers)' },
  { id: 'native-exception', title: 'Native exceptions', kinds: /^exception$/, key: /^native /, shared: 'crash-ledger signature buckets + [EaCrashFixes] guards' },
  { id: 'script-exception', title: 'Managed exceptions and resets', kinds: /^(exception|reset|errortrap)$/, shared: 'known-script-errors signatures + one forced repro per signature' },
  { id: 'dead-ref', title: 'Dead references and census growth (leaks)', kinds: /^(etderef|growth)$/, shared: 'deadrefsweep phases + leak_census slots; fix at the holder, not per object type' },
  { id: 'rising', title: 'Log lines that rise over a run (loops, leaks or spreading state)', kinds: /^rising$/, shared: 'run-end invariant rider (docs/901 §4.4) names the owner; then the family of that owner' },
  { id: 'pets', title: 'Pets and animals', key: /Pet|Dog|Cat(?!ch)|Horse|Puppy|Kitten|Stray|Litter|Scratch|Hunt|Saddle|HorseStall|BoxStall|Gallop|Dismount|Unicorn|Deer|Raccoon|Bird|Lizard|Rodent|Snake|Turtle|Minor|Critter|Herd|Animal/, shared: 'one species-aware reachability answer (petfloor / petlock / petrelax) used by every pet route' },
  { id: 'water', title: 'Boats, houseboats, swimming, shoreline', key: /Boat|Houseboat|Swim|Pool|Ocean|ScubaDive|DiveLot|Scuba|Shore|Mermaid|Gangway|Surf|Wade|Snorkel|WaterTaxi|Windsurf|Sail|Kelp|Fish(?!Bowl)/, shared: 'water reachability memo (boattaximemo / houseboatlegmemo / WaterScanTable) + land-first rule' },
  { id: 'vertical', title: 'Stairs, ladders, elevators, subways', key: /Stair|Elevator|Ladder|Subway|Spiral|Lane|LLama|Teleport/, shared: 'lane share + crowdport / elevskip; one lane-wait helper' },
  { id: 'door-privacy', title: 'Doors, privacy and locked portals', key: /PortalLocked|Door|Privacy|Gate|Arch|Shoo/, shared: 'reachcache (rooms a Sim cannot reach) + privacyroom; manual locks never bypassed' },
  { id: 'lot-entry', title: 'Lot entry, visits, rabbit holes, venues', key: /RabbitHole|GoInside|VisitLot|VisitCommunity|GoToLot|GoToCommunity|AttendShow|Bookstore|Grocery|Spa|Theatre|Stadium|School|Work|Career|Mausoleum|Bistro|Diner|Hospital|CityHall|Science|Military|Police(?!Car)|Hideout|Business|Subroute|Bouncer|Rope|Venue|Festival|GoHome|Leave|VirtualHome|Protest|Mascot|WelcomeKit|HaveBabyHome/, shared: 'arrival without a route plan (visitarrive / rabbitholedirect) + no-path memo keyed by lot' },
  { id: 'facility', title: 'Household facilities: bed, bath, toilet, sink, fridge, seats, food', key: /Bed|Sleep|Nap|Bath|Shower|Toilet|Urinal|Sink|Fridge|Eat|Cook|Dish|Serve|Serving|Meal|Food|Drink|Leftover|Tray|Prepare|Snack|Coffee|Espresso|Platter|Cake|Plate|Chair|Seat|Sit|Sofa|Stool|Counter|Table|Microwave|Stove|Trash|Mop|Puddle|Clean|Laundry|Washing|Dryer|Clothes|Crib|HighChair|Potty|Mirror|Dresser|Brush|ThrowUp/, shared: 'nextplan claims + facilityplan busy/ETA + blockeduse / slotretry (docs/770 shared helpers)' },
  { id: 'emergency-service', title: 'Emergencies and service NPCs', key: /Fire|Burglar|Repo|Thief|Alarm|Maid|Babysit|Pizza|Mail|Paper|Repair|Service|Gardener|Butler|Social ?Worker|Reaper|Grim|Extinguish|Rescue|Arrest|Emergency|Ambulance/, shared: 'service situation end rule: a task nobody can do ends the situation (fireleftover pattern)' },
  { id: 'vehicle', title: 'Vehicles, taxis and trips', key: /Car|Taxi|Bike|Broom|Vehicle|Drive|Park|Travel|Limo|Carpool|Bus|Scooter|Motor|Jetpack|TimeMachine|Trip/, shared: 'unseen trip legs end at the leg end (cartrip / unseenlegsnap) + vehicle_census' },
  { id: 'social-sync', title: 'Socials, sync waits and paired activities', kinds: /^(syncwait|synclock)$/, key: /Social|Chat|Tag|Catch|Pillow|WooHoo|Convers|Greet|Kiss|Hug|Dance|Play(With|Game)|Game|Chess|Foosball|Darts|Juice|Toast|Party|Wedding|Date|Meet|Follow|Talk|Flirt|Fight|Spar|Tutor|Train|Read(To|ing)|Carry|Tuck|Feed|PickUp|PutDown|Hold|Push|GiveFlowers|Autograph|Harass|Birthday|ShowVideos|TimeOut|Abduct/, shared: 'syncwait deadline + socialreach / pairsnap; one partner-wait helper with the shared 2.5 s grace' },
  { id: 'object-use', title: 'Using an object: view, read, watch, play, tend, turn on (route to an object)', key: /View|Read|Book|Watch|Jam|Play|Window|Critique|TurnOn|TurnOff|Tend|Garden|Rake|Telescope|Stars|Piano|Guitar|Instrument|Perform|Laptop|Computer|Phone|Photo|Paint|Easel|Homework|Newspaper|Recycle|Ghost|Story|HangOut|Sculpt|(?<![a-z])Art|Plant|Harvest|Collect|Toy|TV|Stereo|Radio|Music|Listen|Bonfire|Fireplace|Aquarium|HotTub|Hottub|Trampoline|Swing|Workout|Treadmill|Yoga|Meditat|Shop|Browse|Tinker|Invent|Write|Study|Experiment|Contemplate|Snowman|Dumpster|KickOver|Inspect|Shuffleboard|Dartboard|Robot|Use[A-Z]|Adjust/, shared: 'the F1 reach answer (reachcache + NoPathMemo + autonomyfailcooldown, docs/901 §5) asked before the route plan' },
  { id: 'npc-roam', title: 'Walk-abouts and reactions (go here, wander, react, haunt)', key: /GoHere|RouteAway|RouteToSim|Wander|Haunt|Scare|React|ComeAndSee|Streak|Leader|GoOutside|NPC|Walk|Jog|Stroll|Patrol|Flee|RunAround|Explore|Loiter|Heckle|Cheer|LayDown|PassOut|Joyride|Costume|Wait$|Join|Exit|PutAway/, shared: 'one goal check for free-form walks (camsafe snap off screen, no re-plan to the same failed spot)' },
  { id: 'stuck', title: 'Stuck Sims, holds and failure spam', kinds: /^(stuck|held|rfspam|reserved)$/, shared: 'autonomyfailcooldown + watchdog; invariant checks name the Sim before a soak ends' },
  { id: 'other', title: 'Everything else', shared: '-' },
];
const KIND_ONLY = /^(hitch|lock|exception|reset|errortrap|etderef|growth|rising)$/;
export const familyOf = (i: { kind: string; key: string }): Family => FAMILIES.find(f => (f.kinds?.test(i.kind) ?? false) && (!f.key || f.key.test(i.key) || !/^exception$/.test(i.kind))
  || (!f.kinds || /syncwait|synclock/.test(String(f.kinds))) && !!f.key && !KIND_ONLY.test(i.kind) && f.key.test(i.key)) ?? FAMILIES[FAMILIES.length - 1];

// Bucket hygiene before the rollup (the "bucket spray" rule of crash bucketing: volatile text in a key splits one bug into many).
// null = not a lead: our own fix counters rising, and interactions that hold a Sim for hours by design (stuck-rule.ts).
export function canon(kind: string, key: string): string | null {
  if (kind === 'growth' && /^leak\.fix_counters\./.test(key)) return null;
  if (kind === 'held') { const m = /^interaction running > 120 sim-min: (.+)$/.exec(key); if (m && stillByDesign(m[1], false)) return null; }
  if (kind === 'reset') { const m = /^ts3fixes: owreset: (\w+) /.exec(key); if (m) return `ts3fixes: owreset: ${m[1]}`; }
  return key.replace(/ \(\d+:\d+ [AP]M\)/, '').replace(/^(interaction running > 120 sim-min: Visit) .+$/, '$1 <lot>');
}

export const STATES = ['built', 'proven', 'no-gain', 'by-design', 'not-ours', 'claimed', 'difficult'] as const;
export type StateRow = { state: typeof STATES[number]; ref?: string; why?: string };
export type Lead = {
  id: string; kind: string; key: string; token: string; family: string;
  events: [number, number, number]; runs: [number, number, number]; rate: [number, number, number]; ms: number; example: string; score: number; flags: string[];
  state?: string; ref?: string; primary: string | null; runNames: string[]; fixedBy?: string[]; suspect?: string[]; statics?: StaticHit[];
};
type Mode3 = [number, number, number];
const modeIx = (m: Run['mode']) => m === 'on' ? 0 : m === 'off' ? 1 : 2;

// The one name a fix would name: the interaction of a route / sync / hold key, the holder field of a dead reference.
export function primaryOf(kind: string, key: string): string | null {
  let m: RegExpExecArray | null = null;
  if (kind === 'routefail' || kind === 'routejob') m = /^(\S+) target /.exec(key);
  else if (kind === 'rfspam') m = /^(\S+?): /.exec(key);
  else if (kind === 'reserved') m = /\((\S+) target |^\w+: (\S+) target /.exec(key);
  else if (kind === 'syncwait') m = /^(\S+) \/ partner/.exec(key);
  else if (kind === 'held') m = /: (\S+?)(?: <lot>)?$/.exec(key);
  else if (kind === 'etderef') m = /held by (\S+?)(?:\+\S*)?$/.exec(key);
  const p = m ? m[1] ?? m[2] : null;
  return p && /^[A-Za-z_][\w.]*$/.test(p) && !/^(none|unknown|interaction)$/.test(p) ? p : null;
}

// One census per run mode, so events are known per mode (log-issues keeps runs per mode but one event total).
// `loadHitches` gets "<run>|<at ms>" of every native hitch frame inside a load screen (log-issues.ts loadPhases).
export function census(runs: Run[], loadHitches?: Set<string>): Census[] {
  const cs = [new Census(), new Census(), new Census()];
  for (const r of runs) {
    const c = cs[modeIx(r.mode)];
    scanLog(c, r); scanSnaps(c, r);
    if (loadHitches && r.log.includes('hitch: frame')) {
      const L = r.log.split(/\r?\n/), at = loadPhases(L);
      L.forEach((l, i) => { const m = /^hitch: frame .*, at (\d+) ms$/.exec(l); if (m && at(i)) loadHitches.add(r.name + '|' + m[1]); });
    }
    r.log = '';
  }
  return cs;
}

export function leads(cs: Census[], words: Set<string>, state: Record<string, StateRow>, nRuns: Mode3 = [1, 1, 1], extra: Lead[] = []): Lead[] {
  const out = new Map<string, Lead>();
  // runs are counted once per lead: several raw keys (e.g. one per Sim name) fold into one canonical id
  const sets = new Map<string, [Set<string>, Set<string>, Set<string>]>();
  cs.forEach((c, mode) => {
    for (const i of (c.issues as Map<string, Issue>).values()) {
      const key = canon(i.kind, i.key);
      if (key === null) continue;
      const id = i.kind + '|' + key;
      let l = out.get(id);
      if (!l) out.set(id, l = newLead(i.kind, key, i.token, i.example));
      l.events[mode] += i.count; l.ms += i.ms;
      let rs = sets.get(id);
      if (!rs) sets.set(id, rs = [new Set(), new Set(), new Set()]);
      [i.runsOn, i.runsOff, i.runsUser].forEach((s, m) => { for (const r of s) rs![m].add(r); });
    }
  });
  for (const [id, rs] of sets) {
    const l = out.get(id)!;
    l.runs = rs.map(s => s.size) as Mode3;
    l.runNames = [...rs[0], ...rs[1]];
  }
  for (const x of extra) out.set(x.id, x);
  for (const l of out.values()) {
    l.score = (l.runs[0] + l.runs[1] + 3 * l.runs[2]) * Math.log10(10 + l.events[0] + l.events[1] + l.events[2]);
    l.rate = l.events.map((e, m) => nRuns[m] ? +(e / nRuns[m]).toFixed(3) : 0) as Mode3;
    // hitch reports exist almost only for fixes-on runs: `on-only` would say nothing there
    if (l.runs[0] >= 10 && !l.runs[1] && !l.runs[2] && l.kind !== 'hitch') l.flags.push('on-only');
    if (l.runs[2]) l.flags.push('player');
    const s = state[l.id];
    const t = l.token.replace(/[^A-Za-z0-9_]/g, '');
    if (s) { l.state = s.state; l.ref = s.ref; } else if (t.length >= 6 && words.has(t)) l.state = 'mentioned';
  }
  return [...out.values()].sort((a, b) => b.score - a.score);
}
const newLead = (kind: string, key: string, token: string, example: string): Lead => ({ id: kind + '|' + key, kind, key, token, family: familyOf({ kind, key }).id,
  events: [0, 0, 0], runs: [0, 0, 0], rate: [0, 0, 0], ms: 0, example, score: 0, flags: [], primary: primaryOf(kind, key), runNames: [] });

// ---- switch hints (docs/901 §4.2) ----
export function runSwitches(runsDir: string, runs: Run[]): Map<string, Set<string>> {
  const out = new Map<string, Set<string>>();
  for (const r of runs) {
    if (r.mode === 'user') continue;
    const f = join(runsDir, r.name, 'earlyfix.txt');
    out.set(r.name, new Set(existsSync(f) ? [...readFileSync(f, 'utf8').matchAll(/"([a-z0-9_]+)":true/g)].map(m => m[1]) : []));
  }
  return out;
}

export const DIAG_SWITCH = /(log|time|probe|census|diag|trace|stats|count)$/;
export function switchHints(all: Lead[], sw: Map<string, Set<string>>, minRuns = 10): void {
  const names = [...sw.keys()], ix = new Map(names.map((n, i) => [n, i])), N = names.length;
  // switches that were on in exactly the same runs are one column
  const runsOf = new Map<string, number[]>();
  names.forEach((n, i) => { for (const s of sw.get(n)!) { let a = runsOf.get(s); if (!a) runsOf.set(s, a = []); a.push(i); } });
  const groups = new Map<string, string[]>();
  for (const [s, a] of runsOf) { const k = a.join(','); let g = groups.get(k); if (!g) groups.set(k, g = []); g.push(s); }
  // diagnostic switches (…log, …time, …probe, …census) change no behaviour: never a fix, and their own lines make them look like suspects
  for (const [k, g] of groups) { const keep = g.filter(x => !DIAG_SWITCH.test(x)); if (keep.length) groups.set(k, keep); else groups.delete(k); }
  const cols = [...groups.values()].map(g => g.sort()).map(g => ({ name: g[0] + (g.length > 1 ? ` (+${g.length - 1} same runs)` : ''), runs: new Set(runsOf.get(g[0])!) }))
    .filter(c => c.runs.size >= minRuns && N - c.runs.size >= minRuns);
  for (const l of all) {
    const lr = [...new Set(l.runNames)].map(n => ix.get(n)).filter((i): i is number => i !== undefined), k = lr.length;
    if (k < 3) continue;
    const fix: [string, number][] = [], sus: [string, number][] = [];
    for (const c of cols) {
      let kS = 0; for (const i of lr) if (c.runs.has(i)) kS++;
      const nS = c.runs.size, w = kS / nS, wo = (k - kS) / (N - nS);
      if (wo >= 5 * w && wo * nS - kS >= 3) fix.push([c.name, wo * nS - kS]);
      else if (w >= 5 * wo && kS >= 5 && kS - wo * nS >= 3) sus.push([c.name, kS - wo * nS]);
    }
    const top = (a: [string, number][]) => a.sort((x, y) => y[1] - x[1]).slice(0, 3).map(([n, g]) => `${n} ${g.toFixed(0)}`);
    if (fix.length) l.fixedBy = top(fix);
    if (sus.length) l.suspect = top(sus);
  }
}

// ---- play hitches from the sNNN-report.md per-hitch rows ----
export function hitchLeads(runsDir: string, modeOf: Map<string, Run['mode']>, loadHitches: Set<string>): { leads: Lead[]; rows: number; load: number; unknown: number } {
  const seen = new Map<string, [string, number, string]>();   // "<run>|<at>" -> cause: caller, ms, run
  for (const f of existsSync(runsDir) ? readdirSync(runsDir).filter(x => /^s\w+-report\.md$/.test(x)) : []) {
    for (const ln of readFileSync(join(runsDir, f), 'utf8').split('\n')) {
      const c = ln.split('|').map(x => x.trim());
      if (c.length < 8 || !/^phase-[\d-]+\//.test(c[1]) || !/^\d+$/.test(c[2]) || !/^\d+$/.test(c[3])) continue;
      const run = c[1].split('/')[0];
      seen.set(run + '|' + c[2], [`${c[5]}: ${c[6]}`, +c[3], run]);
    }
  }
  const out = new Map<string, Lead>(); let load = 0, unknown = 0;
  for (const [rk, [key, ms, run]] of seen) {
    if (loadHitches.has(rk) || /^load screen/.test(key)) { load++; continue; }
    const mode = modeOf.get(run);
    if (!mode) unknown++;
    const m = modeIx(mode ?? 'on'), id = 'hitch|' + key;
    let l = out.get(id);
    if (!l) out.set(id, l = newLead('hitch', key, key.replace(/^.*?: (script )?/, '').split(' < ')[0].split('.').pop()!, `${run} at ${rk.split('|')[1]} ms: ${ms} ms`));
    l.events[m]++; l.ms += ms;
    if (!l.runNames.includes(run)) { l.runNames.push(run); l.runs[m]++; }
  }
  return { leads: [...out.values()], rows: seen.size, load, unknown };
}

// ---- static queue join (~/dev/ts3-runs/scan-queue.txt: tool|rule|file|method TAB score ...) ----
export type StaticHit = { key: string; rule: string; cls: string; method: string; score: number; hot?: boolean };
export function readStatic(file: string): StaticHit[] {
  if (!existsSync(file)) return [];
  return readFileSync(file, 'utf8').split('\n').filter(l => l && !l.startsWith('#')).map(l => {
    const [key, score] = l.split('\t'), [tool, rule, path, method] = key.split('|');
    return { key, rule: `${tool}/${rule}`, cls: basename(path ?? '', '.cs'), method: method ?? '-', score: +score || 0 };
  });
}
// A lead's names: its primary name split at `_` and `.`, a hitch caller's frames as Class and Method.
export function leadNames(l: Lead): string[] {
  if (l.kind === 'hitch') return l.key.replace(/^.*?: (script )?/, '').split(' < ').flatMap(f => f.split('.').slice(-2)).filter(x => x.length >= 4);
  return l.primary ? [...new Set([l.primary, ...l.primary.split(/[._]/)])].filter(x => x.length >= 4) : [];
}
const GENERIC = new Set(['Sim', 'Lot', 'Object', 'GameObject', 'Interaction', 'Terrain', 'Run', 'Test', 'Wait', 'Join', 'Exit', 'GoHere', 'Play', 'Watch', 'Prepare', 'Clean', 'Inspect', 'Use', 'System', 'Sims3', 'Gameplay', 'Generic', 'Collections', 'Dictionary', 'List', 'ScriptCore', 'Autonomy']);
export function joinStatic(all: Lead[], hits: StaticHit[]): number {
  const byName = new Map<string, StaticHit[]>();
  const put = (k: string, h: StaticHit) => { let a = byName.get(k); if (!a) byName.set(k, a = []); a.push(h); };
  for (const h of hits) { if (!GENERIC.has(h.cls)) put(h.cls, h); if (h.method.length >= 8 && !GENERIC.has(h.method)) put(h.method, h); }
  for (const l of all) {
    const got = new Set<StaticHit>();
    for (const n of leadNames(l)) if (!GENERIC.has(n)) for (const h of byName.get(n) ?? []) got.add(h);
    if (got.size) { l.statics = [...got].sort((a, b) => b.score - a.score); for (const h of got) h.hot = true; }
  }
  return hits.filter(h => h.hot).length;
}

// ---- seed state rows from docs/registry.md and our PR titles (exact name matches only) ----
export type SeedSource = { ref: string; state: 'proven' | 'built'; names: Set<string>; switches: string[]; text: string };
const IDENT = /[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)*/g;
const namesIn = (t: string) => { const s = new Set<string>(); for (const m of t.matchAll(IDENT)) { s.add(m[0]); for (const p of m[0].split('.')) s.add(p); } return s; };
export function registrySources(md: string): SeedSource[] {
  return md.split('\n').filter(l => l.startsWith('| ') && !/^\|[-| ]+\|$/.test(l)).map(l => {
    const sw = [...l.matchAll(/`([a-z][a-z0-9_]{3,})`/g)].map(m => m[1]).filter(s => !/^fixes-\d/.test(s));
    const proven = /proven in game/i.test(l) && !/not proven|unproven|not yet proven/i.test(l);
    return { ref: `registry ${sw.length ? '`' + sw[0] + '`' : l.split('|')[1].trim()}${proven ? ' (proven in game)' : ''}`, state: proven ? 'proven' : 'built', names: namesIn(l.replace(/`[^`]*\.cs`/g, '')), switches: sw, text: l.toLowerCase() } as SeedSource;
  }).filter(s => s.switches.length);
}
export type Pr = { number: number; title: string; state: string };
export function prSources(prs: Pr[]): SeedSource[] {
  return prs.map(p => ({ ref: `PR #${p.number} (${p.state.toLowerCase()})`, state: 'built' as const, names: namesIn(p.title), text: p.title.toLowerCase(), switches: [...p.title.matchAll(/\b[a-z][a-z0-9]{5,}\b/g)].map(m => m[0]) }));
}
export function seed(all: Lead[], sources: SeedSource[], state: Record<string, StateRow>, maxSources = 3, maxKeys = 12): Record<string, StateRow> {
  // a PR whose title names a registry row's switch adds its number to that row's ref
  const prOf = new Map<string, string[]>();
  for (const s of sources) if (s.ref.startsWith('PR ')) for (const w of s.switches) { let a = prOf.get(w); if (!a) prOf.set(w, a = []); a.push(s.ref.split(' (')[0]); }
  // a hub interaction (SocialInteractionA/B, GoHome) has keys from many causes: one fix naming it closes none of them
  const keysOf = new Map<string, number>();
  for (const l of all) if (l.primary) keysOf.set(l.primary, (keysOf.get(l.primary) ?? 0) + 1);
  const out: Record<string, StateRow> = {};
  for (const l of all) {
    const p = l.primary;
    if (!p || state[l.id] || p.length < 6 || GENERIC.has(p) || keysOf.get(p)! > maxKeys) continue;
    // a route lead also needs its target type named, or (target Sim / Lot / Terrain) the fix to be about routing:
    // a fix for one effect of SocialInteractionA does not close its route fails
    const tm = /^(?:routefail|routejob|reserved)$/.test(l.kind) ? / target (\w+)/.exec(l.key) : null;
    const tgt = tm && !GENERIC.has(tm[1]) ? tm[1] : null;
    const hit = sources.filter(s => s.names.has(p) && (!tm || (tgt ? s.names.has(tgt) : /route|path|plan|unreach|stuck|re-?tr/.test(s.text))));
    if (!hit.length || hit.length > maxSources) continue;   // none, or too common a name to be the fix's subject
    const best = hit.find(s => s.state === 'proven') ?? hit[0];
    const prs = [...new Set(best.switches.flatMap(w => prOf.get(w) ?? []))].slice(0, 2);
    out[l.id] = { state: best.state, ref: best.ref + (prs.length && !best.ref.startsWith('PR ') ? ', ' + prs.join(', ') : ''), why: `seed: exact name ${p}` };
  }
  return out;
}

// ---- outcome log (docs/901 §4.8) ----
export type Outcome = { date?: string; lead: string; family?: string; score?: number; tokens?: number; game_min?: number; verdict: string; ref?: string; note?: string };
export const VERDICTS = ['proven', 'built', 'no-gain', 'by-design', 'not-ours', 'no-repro'] as const;
export function applyOutcome(o: Outcome, prior: Outcome[], state: Record<string, StateRow>): StateRow | null {
  assert.ok(o.lead.includes('|'), 'outcome: lead is "<kind>|<key>"');
  assert.ok((VERDICTS as readonly string[]).includes(o.verdict), `outcome: verdict one of ${VERDICTS.join(', ')}`);
  if (o.verdict !== 'no-repro') return state[o.lead] = { state: o.verdict as StateRow['state'], ref: o.ref, why: `outcome ${o.date ?? ''}`.trim() };
  if (prior.filter(p => p.lead === o.lead && p.verdict === 'no-repro').length >= 1) return state[o.lead] = { state: 'difficult', ref: o.ref, why: 'two repro attempts without a reproduction' };
  return null;
}

// ---- rollup and render ----
export type FamilyRow = { family: Family; keys: number; open: number; mentioned: number; closed: number; events: number; playerRuns: number; score: number; top: Lead[] };
export function rollup(all: Lead[], top: number): FamilyRow[] {
  return FAMILIES.map(family => {
    const ls = all.filter(l => l.family === family.id), open = ls.filter(l => !l.state);
    return { family, keys: ls.length, open: open.length, mentioned: ls.filter(l => l.state === 'mentioned').length, closed: ls.filter(l => l.state && l.state !== 'mentioned').length,
      events: ls.reduce((s, l) => s + l.events[0] + l.events[1] + l.events[2], 0), playerRuns: Math.max(0, ...ls.map(l => l.runs[2])), score: Math.round(open.reduce((s, l) => s + l.score, 0)), top: open.slice(0, top) };
  }).filter(r => r.keys).sort((a, b) => b.score - a.score);
}

const md = (s: string) => s.replace(/\|/g, '/').replace(/`/g, "'");
const leadLine = (l: Lead) => `  - \`${l.kind}|${l.key}\` events ${l.events.join(' / ')}, runs ${l.runs.join(' / ')} (on / default / player)${l.ms ? `, ${Math.round(l.ms)} ms` : ''}${l.flags.length ? ` [${l.flags.join(', ')}]` : ''}`;
const evidence = (l: Lead) => [`events ${l.events.join('/')}`, `per run ${l.rate.join('/')}`, `runs ${l.runs.join('/')}`, l.ms ? `${(l.ms / 1000).toFixed(1)} s` : '', l.flags.join(', '),
  l.fixedBy ? `fixed-by? ${l.fixedBy.join('; ')}` : '', l.suspect ? `suspect: ${l.suspect.join('; ')}` : '',
  l.statics ? `static ${l.statics.length} (${[...new Set(l.statics.map(h => h.rule))].slice(0, 2).join(', ')})` : ''].filter(Boolean).join('; ');
export function renderLeads(all: Lead[], n: number): string {
  const open = all.filter(l => !l.state);
  const reg = open.filter(l => l.flags.includes('on-only') || l.suspect && l.rate[0] >= 3 * l.rate[1]).slice(0, 10);
  const row = (l: Lead, i: number) => `| ${i + 1} | \`${md(l.kind + '|' + l.key).slice(0, 110)}\` | ${l.family} | ${Math.round(l.score)} | ${md(evidence(l))} |`;
  const head = '| # | lead | family | score | evidence (on / default / player) |\n|---|---|---|---|---|';
  return `## Regression candidates (open leads seen only or mostly with a switch on)\n\n${reg.length ? head + '\n' + reg.map(row).join('\n') : 'none'}\n\n`
    + `## Top ${n} open leads\n\n${head}\n${open.slice(0, n).map(row).join('\n')}\n`;
}
export function render(rows: FamilyRow[], head: string, claimed: Lead[], leadsMd = ''): string {
  const t = ['| # | family | keys | open | mentioned | closed | events | max player runs | open score |', '|---|---|---|---|---|---|---|---|---|',
    ...rows.map((r, n) => `| ${n + 1} | ${r.family.id} | ${r.keys} | ${r.open} | ${r.mentioned} | ${r.closed} | ${r.events} | ${r.playerRuns} | ${r.score} |`)];
  const body = rows.filter(r => r.top.length).map(r => `### ${r.family.id}: ${r.family.title}\n\nShared fix surface: ${r.family.shared}\n\n${r.top.map(leadLine).join('\n')}`);
  return `${head}\n\n## Families\n\n${t.join('\n')}\n\n${leadsMd}${leadsMd ? '\n' : ''}## Open leads per family\n\n${body.join('\n\n')}\n${claimed.length ? `\n## Claimed\n\n${claimed.map(leadLine).join('\n')}\n` : ''}`;
}

// Every word of docs/*.md and the ts3fixes source: a lead whose token is one of them was at least looked at once.
export function knownWords(root: string): Set<string> {
  const w = new Set<string>();
  const eat = (f: string) => { for (const m of readFileSync(f, 'utf8').matchAll(/[A-Za-z_][A-Za-z0-9_]{5,}/g)) w.add(m[0]); };
  const docs = join(root, 'docs');
  if (existsSync(docs)) for (const f of readdirSync(docs)) if (f.endsWith('.md')) eat(join(docs, f));
  const src = join(root, 'mods', 'ts3fixes', 'src');
  if (existsSync(src)) for (const f of readdirSync(src)) if (f.endsWith('.cs') && statSync(join(src, f)).isFile()) eat(join(src, f));
  return w;
}

const readState = (): Record<string, StateRow> => existsSync(STATE) ? JSON.parse(readFileSync(STATE, 'utf8')) : {};
const writeState = (s: Record<string, StateRow>) => writeFileSync(STATE, JSON.stringify(Object.fromEntries(Object.entries(s).sort(([a], [b]) => a.localeCompare(b))), null, 1) + '\n');
const readOutcomes = (): Outcome[] => existsSync(OUTCOMES) ? readFileSync(OUTCOMES, 'utf8').split('\n').filter(Boolean).map(l => JSON.parse(l)) : [];

function selfCheck() {
  const fam = (kind: string, key: string) => familyOf({ kind, key }).id;
  assert.equal(fam('lock', 'routing-snapshot lock during PetStartle'), 'engine-lock');
  assert.equal(fam('exception', 'native C0000005 in d3d9.dll'), 'native-exception');
  assert.equal(fam('exception', 'ts3fixes: x threw NullReferenceException'), 'script-exception');
  assert.equal(fam('etderef', 'Fish held by FishBowl.mFishInBowl'), 'dead-ref');
  assert.equal(fam('routejob', 'PetStartle target Lot: result 10'), 'pets');
  assert.equal(fam('routefail', 'PlayCatchInteraction target Football: NoPathToDestination'), 'social-sync');
  assert.equal(fam('routejob', 'BoardBoat target Houseboat: result 16'), 'water');
  assert.equal(fam('routefail', 'UseElevator target ElevatorDoors: NoPathToDestination'), 'vertical');
  assert.equal(fam('routefail', 'ReadBook target BookGeneral: DestinationPortalLocked'), 'door-privacy');
  assert.equal(fam('routejob', 'GoInsideLotAndSocialize target Sim: result 16'), 'lot-entry');
  assert.equal(fam('routefail', 'Bed_ReadToSleep target Sim: NoPathToDestination'), 'facility');
  assert.equal(fam('routejob', 'ExtinguishFire target Lot: result 16'), 'emergency-service');
  assert.equal(fam('routejob', 'CallTaxi target Lot: result 16'), 'vehicle');
  assert.equal(fam('syncwait', 'ShowVideos / partner X: timeout'), 'social-sync');
  assert.equal(fam('rfspam', 'ViewObjects: NoPathToDestination'), 'object-use');  // same interaction as its route fails
  assert.equal(fam('rfspam', 'Frobnicate: NoPathToDestination'), 'stuck');
  assert.equal(fam('routefail', 'ViewObjects target Sculpture: NoPathToDestination'), 'object-use');
  assert.equal(fam('routejob', 'GhostWander target Lot: result 16'), 'object-use');   // Ghost (stories, haunts) first
  assert.equal(fam('routejob', 'RouteAway target Sim: result 16'), 'npc-roam');
  assert.equal(fam('routejob', 'StartImprovedProtest target Lot: result 16'), 'lot-entry');
  assert.equal(fam('rising', 'ts3fixes: doorgen:'), 'rising');
  assert.equal(fam('hitch', 'frame: sim-cpu: script ScriptCore.World.World_FindGoodLocation < Sims3.Gameplay.Abstracts.GameObject.PlaceAt'), 'hitch');
  assert.equal(fam('routefail', 'Frobnicate target Widget: NoPathToDestination'), 'other');
  assert.equal(canon('growth', 'leak.fix_counters.2067'), null);
  assert.equal(canon('held', 'interaction running > 120 sim-min: Work Until End of Shift (7:00 PM)'), null);
  assert.equal(canon('reset', 'ts3fixes: owreset: Perform Carrie Purser, N ms with sleeps'), 'ts3fixes: owreset: Perform');
  assert.equal(canon('routejob', 'PetStartle target Lot: result 10'), 'PetStartle target Lot: result 10');
  assert.equal(fam('reserved', 'blocked by BarstoolDive (ServingContainer_CleanUp target Plate)'), 'facility');
  assert.equal(primaryOf('reserved', 'blocked by BarstoolDive (ServingContainer_CleanUp target Plate)'), 'ServingContainer_CleanUp');
  assert.equal(primaryOf('reserved', 'DestinationPortalLocked: Book_PutAway target BookGeneral'), 'Book_PutAway');
  assert.equal(primaryOf('etderef', 'Fish held by FishBowl.mFishInBowl'), 'FishBowl.mFishInBowl');
  assert.equal(primaryOf('held', 'interaction running > 120 sim-min: Work Until End of Shift'), null);
  assert.equal(primaryOf('syncwait', 'none / partner SocialInteractionB: failed'), null);
  // census, modes, rates, flags, states
  const mk = (name: string, mode: Run['mode'], log: string[]): Run => ({ name, mode, log: log.join('\n'), snaps: [] });
  const rj = 'routefail job: route 25AC338F, PetStartle target Lot, job seq 163 1 ms result 10, uncut, kind own Plan deadline 220 ms, follower 48EE00355D3C2740';
  const gi = 'routefail job: route 25AC338F, GoInsideLotAndSocialize target Sim, job seq 163 1 ms result 16, uncut, kind own Plan deadline 220 ms, follower 48EE00355D3C2740';
  const lw = 'ts3fixes: play: ui tasks 0 -> 1 by OneShotFunctionTask..ctor < Handlers.RunAsync < Handlers.LoadWorld';
  const hf = (at: number) => `hitch: frame 9000 ms (#1), cause sim-cpu: sync 0 (n=0), gc 0 (+0), at ${at} ms`;
  const ow = (who: string) => `ts3fixes: owreset: Perform ${who}, 50 ms with sleeps, selected False, tail 3 ms (select 0 0, skills 0, role 0, ui 0, rest 3), home True fade True result True, create 1 12 ms null 0, retry 0 0 ms, safe 1 2 ms, restore 2 ms, day 2 hour 3.26`;
  const runs = [...Array.from({ length: 10 }, (_, n) => mk('on' + n, 'on', [gi, gi])), mk('off1', 'off', [lw, hf(500), 'routesnap world event 7 #3', hf(900), rj, ow('Ann Ash'), ow('Bo Birch'), ow('Cy Cole')]), mk('u1', 'user', [rj, rj, rj])];
  const lh = new Set<string>();
  const cs = census(runs, lh);
  assert.deepEqual([...lh], ['off1|500']);
  const all = leads(cs, new Set(['GoInsideLotAndSocialize']), { 'routejob|PetStartle target Lot: result 10': { state: 'claimed', ref: 'docs/915' } }, [10, 1, 1]);
  const pet = all.find(l => l.key.startsWith('PetStartle'))!, go = all.find(l => l.key.startsWith('GoInside'))!;
  assert.deepEqual(pet.events, [0, 1, 3]); assert.deepEqual(pet.runs, [0, 1, 1]); assert.deepEqual(pet.flags, ['player']); assert.equal(pet.state, 'claimed');
  const owl = all.find(l => l.key === 'ts3fixes: owreset: Perform');
  assert.ok(owl, 'owreset lead'); assert.deepEqual(owl!.runs, [0, 1, 0], 'one run with three Sims reset is one run');
  assert.deepEqual(go.events, [20, 0, 0]); assert.deepEqual(go.rate, [2, 0, 0]); assert.deepEqual(go.flags, ['on-only']); assert.equal(go.state, 'mentioned');
  assert.ok(Math.abs(pet.score - 4 * Math.log10(14)) < 1e-9, 'player runs count three times');
  const rows = rollup(all, 3);
  assert.equal(rows.find(r => r.family.id === 'pets')!.closed, 1); assert.equal(rows.find(r => r.family.id === 'lot-entry')!.mentioned, 1);
  assert.ok(render(rows, 'h', all.filter(l => l.state === 'claimed'), renderLeads(all, 5)).includes('## Claimed'));
  assert.equal(new Set(FAMILIES.map(f => f.id)).size, FAMILIES.length);
  // switch hints: key K in 12 of 20 runs without `fixk`, in 0 of 20 with it -> fixed-by; key R only with `regr` -> suspect
  const sw = new Map<string, Set<string>>(), K = newLead('routefail', 'K target X: NoPathToDestination', 'K', ''), R = newLead('routefail', 'R target X: NoPathToDestination', 'R', '');
  for (let i = 0; i < 40; i++) { sw.set('r' + i, new Set(i < 20 ? ['fixk', 'twin', 'fixklog'] : i < 30 ? ['regr'] : [])); if (i >= 20 && i < 32) K.runNames.push('r' + i); if (i >= 20 && i < 28) R.runNames.push('r' + i); }
  switchHints([K, R], sw);
  assert.ok(K.fixedBy?.[0].startsWith('fixk (+1 same runs)'), String(K.fixedBy)); assert.ok(R.suspect?.[0].startsWith('regr'), String(R.suspect)); assert.ok(!R.fixedBy?.some(x => x.startsWith('regr')));
  // static join and hitch names
  const hits = [{ key: 'semgrep|r|S/A/Bookshelf.cs|ReadSomething', rule: 'semgrep/r', cls: 'Bookshelf', method: 'ReadSomething', score: 1 }, { key: 'x|y|S/A/Sim.cs|Run', rule: 'x/y', cls: 'Sim', method: 'Run', score: 1 }];
  const bk = newLead('routejob', 'Bookshelf_ReadSomething target Bookshelf: result 16', 'Bookshelf_ReadSomething', '');
  assert.equal(joinStatic([bk, newLead('routejob', 'GoHere target Sim: result 16', 'GoHere', '')], hits), 1); assert.equal(bk.statics?.length, 1);
  assert.deepEqual(leadNames(newLead('hitch', 'frame: sim-cpu: script ScriptCore.World.World_FindGoodLocation < Sims3.Gameplay.Abstracts.GameObject.PlaceAt', 'x', '')),
    ['World', 'World_FindGoodLocation', 'GameObject', 'PlaceAt']);
  // seeding: exact name only; proven registry row wins; the PR naming its switch is added to the ref; common names are skipped
  const reg = registrySources('| 2766-2771 | `MopUnreachable.cs` (`fixes-2766`), `mopunreachable` | built, proven in game (off BROKEN / on FIXED): Mop_Clean puddles, FishBowl.mFishInBowl |\n|---|---|');
  const pr = prSources([{ number: 523, title: 'ts3fixes: mopunreachable default on', state: 'MERGED' }, { number: 9, title: 'velvetropewatch: VelvetRopes.WatchDoor re-plans', state: 'CLOSED' }]);
  const fish = newLead('etderef', 'Fish held by FishBowl.mFishInBowl', 'mFishInBowl', ''), vr = newLead('routejob', 'WatchDoor target VelvetRopes: result 16', 'WatchDoor', '');
  const sd = seed([fish, vr, newLead('routejob', 'Mop_Clean target Puddle: result 16', 'Mop_Clean', '')], [...reg, ...pr], {});
  assert.deepEqual(sd[fish.id], { state: 'proven', ref: 'registry `mopunreachable` (proven in game), PR #523', why: 'seed: exact name FishBowl.mFishInBowl' });
  assert.equal(sd[vr.id].state, 'built'); assert.equal(sd[vr.id].ref, 'PR #9 (closed)');
  assert.equal(Object.keys(seed([fish], [...reg, ...reg, ...reg, ...reg], {})).length, 0, 'a name in > 3 sources is too common');
  // outcomes: a verdict sets the state, the second no-repro sets difficult
  const st: Record<string, StateRow> = {}, o1 = { lead: 'routefail|X', verdict: 'no-repro' };
  assert.equal(applyOutcome(o1, [], st), null); assert.equal(applyOutcome(o1, [o1], st)!.state, 'difficult');
  assert.equal(applyOutcome({ lead: 'routefail|Y', verdict: 'no-gain', ref: 'docs/9xx' }, [], st)!.state, 'no-gain');
  assert.throws(() => applyOutcome({ lead: 'routefail|Y', verdict: 'maybe' }, [], st));
  if (existsSync(STATE)) for (const [k, v] of Object.entries(readState()))
    assert.ok(k.includes('|') && (STATES as readonly string[]).includes(v.state), `lead-state.json row ${k}`);
  for (const o of readOutcomes()) assert.ok(o.lead.includes('|') && (VERDICTS as readonly string[]).includes(o.verdict), `lead-outcomes.jsonl row ${o.lead}`);
  console.log('lead-queue self-check: ok');
}

function outcome(json: string) {
  const o: Outcome = { date: new Date().toISOString().slice(0, 10), ...JSON.parse(json) };
  o.family ??= familyOf({ kind: o.lead.split('|')[0], key: o.lead.slice(o.lead.indexOf('|') + 1) }).id;
  const state = readState(), row = applyOutcome(o, readOutcomes(), state);
  appendFileSync(OUTCOMES, JSON.stringify(o) + '\n');
  if (row) writeState(state);
  console.log(`outcome logged${row ? `; ${o.lead} -> ${row.state}` : ''}`);
}

const isMain = !!process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (!isMain) { /* imported */ } else if (process.argv.includes('--self-check')) selfCheck();
else if (process.argv.includes('--outcome')) outcome(process.argv[process.argv.indexOf('--outcome') + 1]);
else {
  const { values } = parseArgs({ options: { runs: { type: 'string' }, 'user-dir': { type: 'string' }, top: { type: 'string' }, leads: { type: 'string' }, family: { type: 'string' }, json: { type: 'string' }, doc: { type: 'string' },
    seed: { type: 'boolean' }, prs: { type: 'string' }, write: { type: 'boolean' } } });
  const runsDir = values.runs ?? join(homedir(), 'dev', 'ts3-runs');
  const userDir = values['user-dir'] ?? join(homedir(), 'Documents', 'The Sims 3 Collection', 'game', 'prefix', 'drive_c', 'users', 'Public', 'Documents', 'Electronic Arts', 'The Sims 3');
  const runs = loadRuns(runsDir);
  const n: Mode3 = [runs.filter(r => r.mode === 'on').length, runs.filter(r => r.mode === 'off').length, runs.filter(r => r.mode === 'user').length];
  const sw = runSwitches(runsDir, runs), modeOf = new Map(runs.map(r => [r.name, r.mode]));
  const lh = new Set<string>(), cs = census(runs, lh);
  let xml = 0;
  if (existsSync(userDir)) for (const f of readdirSync(userDir).filter(x => /^ScriptError_.*\.xml$/.test(x))) { scanErrorTrap(cs[2], f, readFileSync(join(userDir, f), 'utf8')); xml++; }
  const hl = hitchLeads(runsDir, modeOf, lh);
  const state = readState();
  const all = leads(cs, knownWords(ROOT), state, n, hl.leads);
  if (values.seed) {
    const prs: Pr[] = JSON.parse(values.prs ? readFileSync(values.prs, 'utf8')
      : ghDev(['pr', 'list', '-R', UPSTREAM, '--author', 'alexvixell35-stack', '--state', 'all', '--limit', '1000', '--json', 'number,title,state'], { encoding: 'utf8', windowsHide: true }));
    const rows = seed(all, [...registrySources(readFileSync(join(ROOT, 'docs', 'registry.md'), 'utf8')), ...prSources(prs)], state);
    for (const [k, v] of Object.entries(rows)) console.log(`${v.state.padEnd(7)} ${k}  <- ${v.ref} (${v.why})`);
    console.log(`${Object.keys(rows).length} proposed state rows from ${prs.length} PRs + docs/registry.md${values.write ? ', written to ' + STATE : ' (--write to keep them)'}`);
    if (values.write) writeState({ ...state, ...rows });
  } else {
    switchHints(all.filter(l => !l.state), sw);
    const hot = joinStatic(all, readStatic(join(runsDir, 'scan-queue.txt')));
    const rows = rollup(values.family ? all.filter(l => l.family === values.family) : all, Number(values.top ?? (values.family ? 40 : 8)));
    const shown = values.family ? all.filter(l => l.family === values.family) : all;
    const head = `${runs.length} logs (${n[0]} fixes-on, ${n[1]} default, ${n[2]} player) + ${xml} ErrorTrap reports + ${hl.rows} hitch rows (${hl.load} load-screen frames dropped, ${hl.unknown} from logs no longer on disk); `
      + `${all.length} issue keys: ${all.filter(l => !l.state).length} open, ${all.filter(l => l.state === 'mentioned').length} mentioned, ${all.filter(l => l.state && l.state !== 'mentioned').length} with a state row; `
      + `${all.filter(l => l.fixedBy).length} with a fixed-by hint, ${all.filter(l => l.suspect).length} suspects; ${hot} hot static hits`;
    const body = render(rows, head, all.filter(l => l.state === 'claimed'), renderLeads(shown, Number(values.leads ?? 30)));
    const strip = (l: Lead) => ({ ...l, runNames: undefined, statics: l.statics?.slice(0, 5) });
    if (values.json) writeFileSync(values.json, JSON.stringify({ head, families: rows.map(r => ({ ...r, family: r.family.id, title: r.family.title, shared: r.family.shared, top: r.top.map(strip) })),
      leads: shown.filter(l => !l.state).slice(0, Number(values.leads ?? 30)).map(strip) }, null, 1));
    if (values.doc) writeFileSync(values.doc, body);
    console.log(body);
  }
}
