// Lead queue (docs/915): the log-issues.ts census rolled up into bug FAMILIES, with a lead state file, so a new agent starts
// from the ranked family table and never from a lead somebody already closed. Reads only; never talks to the game.
//   node tools/harness/lead-queue.ts [--runs ~/dev/ts3-runs] [--user-dir <The Sims 3 user folder>] [--top 8] [--family <id>] [--json out.json] [--doc out.md]
//   node tools/harness/lead-queue.ts --self-check
// Family = the first FAMILIES rule that matches a census issue (kind first, then the interaction / target / holder names in its
// key). A family groups issues that share game code, so one shared fix or one shared helper can close many keys.
// Per issue: events and runs per run mode (fixes-on / default / player logs). Lead score = (on runs + default runs + 3 x player
// runs) x log10(10 + events): breadth first, the player's own sessions count three times. Family score = sum of its open leads.
// Flags: `on-only` = seen in >= 10 fixes-on runs and in no default or player run (a line only our switches write, or a side
// effect of a fix: check before building on it); `player` = seen in a player log.
// State (tools/harness/lead-state.json, {"<kind>|<key>": {"state": "...", "ref": "...", "why": "..."}}): built, proven, no-gain,
// by-design, not-ours, claimed. Any state takes the lead out of the open list; `claimed` rows are listed apart. A lead without a
// state row whose token is a word in docs/*.md or the ts3fixes source is `mentioned` (weak: read the doc before reopening it).
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync, statSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { join, resolve } from 'node:path';
import { parseArgs } from 'node:util';
import { fileURLToPath } from 'node:url';
import { stillByDesign } from './stuck-rule.ts';
import { Census, loadRuns, scanErrorTrap, scanLog, scanSnaps, type Issue, type Run } from './log-issues.ts';

const ROOT = resolve(import.meta.dirname, '..', '..');
export const STATE = join(import.meta.dirname, 'lead-state.json');

export type Family = { id: string; title: string; kinds?: RegExp; key?: RegExp; shared: string };
// Order matters: the first match wins. Kind-only families first (their keys name holders and counters, not interactions).
export const FAMILIES: Family[] = [
  { id: 'engine-lock', title: 'Engine lock waits (sim thread behind the route worker or main)', kinds: /^lock$/, shared: 'RO clones / snapshot reads of the routing data (docs/918 readers)' },
  { id: 'native-exception', title: 'Native exceptions', kinds: /^exception$/, key: /^native /, shared: 'crash-ledger signature buckets + [EaCrashFixes] guards' },
  { id: 'script-exception', title: 'Managed exceptions and resets', kinds: /^(exception|reset|errortrap)$/, shared: 'known-script-errors signatures + one forced repro per signature' },
  { id: 'dead-ref', title: 'Dead references and census growth (leaks)', kinds: /^(etderef|growth)$/, shared: 'deadrefsweep phases + leak_census slots; fix at the holder, not per object type' },
  { id: 'pets', title: 'Pets and animals', key: /Pet|Dog|Cat(?!ch)|Horse|Puppy|Kitten|Stray|Litter|Scratch|Hunt|Saddle|HorseStall|Unicorn|Deer|Raccoon|Bird|Lizard|Rodent|Snake|Turtle|Minor|Critter|Herd/, shared: 'one species-aware reachability answer (petfloor / petlock / petrelax) used by every pet route' },
  { id: 'water', title: 'Boats, houseboats, swimming, shoreline', key: /Boat|Houseboat|Swim|Pool|Ocean|ScubaDive|DiveLot|Scuba|Shore|Mermaid|Gangway|Surf|Wade|Snorkel|WaterTaxi|Windsurf|Sail|Kelp|Fish/, shared: 'water reachability memo (boattaximemo / houseboatlegmemo / WaterScanTable) + land-first rule' },
  { id: 'vertical', title: 'Stairs, ladders, elevators, subways', key: /Stair|Elevator|Ladder|Subway|Spiral|Lane|LLama|Teleport/, shared: 'lane share + crowdport / elevskip; one lane-wait helper' },
  { id: 'door-privacy', title: 'Doors, privacy and locked portals', key: /PortalLocked|Door|Privacy|Gate|Arch|Shoo/, shared: 'reachcache (rooms a Sim cannot reach) + privacyroom; manual locks never bypassed' },
  { id: 'lot-entry', title: 'Lot entry, visits, rabbit holes, venues', key: /RabbitHole|GoInside|VisitLot|VisitCommunity|GoToLot|GoToCommunity|AttendShow|Bookstore|Grocery|Spa|Theatre|Stadium|School|Work|Career|Mausoleum|Bistro|Diner|Hospital|CityHall|Science|Military|Police(?!Car)|Hideout|Business|Subroute|Bouncer|Rope|Venue|Festival|GoHome|Leave/, shared: 'arrival without a route plan (visitarrive / rabbitholedirect) + no-path memo keyed by lot' },
  { id: 'facility', title: 'Household facilities: bed, bath, toilet, sink, fridge, seats, food', key: /Bed|Sleep|Nap|Bath|Shower|Toilet|Sink|Fridge|Eat|Cook|Dish|Serve|Meal|Chair|Seat|Sit|Sofa|Stool|Counter|Table|Microwave|Stove|Trash|Mop|Puddle|Clean|Laundry|Crib|HighChair|Potty|Mirror|Dresser|Brush/, shared: 'nextplan claims + facilityplan busy/ETA + blockeduse / slotretry (docs/770 shared helpers)' },
  { id: 'emergency-service', title: 'Emergencies and service NPCs', key: /Fire|Burglar|Repo|Thief|Alarm|Maid|Babysit|Pizza|Mail|Paper|Repair|Service|Gardener|Butler|Social ?Worker|Reaper|Grim|Extinguish|Rescue|Arrest|Emergency|Ambulance/, shared: 'service situation end rule: a task nobody can do ends the situation (fireleftover pattern)' },
  { id: 'vehicle', title: 'Vehicles, taxis and trips', key: /Car|Taxi|Bike|Broom|Vehicle|Drive|Park|Travel|Limo|Carpool|Bus|Scooter|Motor|Jetpack|TimeMachine|Trip/, shared: 'unseen trip legs end at the leg end (cartrip / unseenlegsnap) + vehicle_census' },
  { id: 'social-sync', title: 'Socials, sync waits and paired activities', kinds: /^(syncwait|synclock)$/, key: /Social|Chat|Tag|Catch|Pillow|WooHoo|Convers|Greet|Kiss|Hug|Dance|Play(With|Game)|Game|Chess|Foosball|Darts|Juice|Toast|Party|Wedding|Date|Meet|Follow|Talk|Flirt|Fight|Spar|Tutor|Train|Read(To|ing)|Carry|Tuck|Feed|PickUp|PutDown|Hold/, shared: 'syncwait deadline + socialreach / pairsnap; one partner-wait helper with the shared 2.5 s grace' },
  { id: 'stuck', title: 'Stuck Sims, holds and failure spam', kinds: /^(stuck|held|rfspam|reserved)$/, shared: 'autonomyfailcooldown + watchdog; invariant checks name the Sim before a soak ends' },
  { id: 'other', title: 'Everything else', shared: '-' },
];
export const familyOf = (i: { kind: string; key: string }): Family => FAMILIES.find(f => (f.kinds?.test(i.kind) ?? false) && (!f.key || !f.kinds || f.key.test(i.key) || !/^exception$/.test(i.kind))
  || (!f.kinds || /syncwait|synclock/.test(String(f.kinds))) && !!f.key && !/^(lock|exception|reset|errortrap|etderef|growth|rising)$/.test(i.kind) && f.key.test(i.key)) ?? FAMILIES[FAMILIES.length - 1];

// Bucket hygiene before the rollup (the "bucket spray" rule of crash bucketing: volatile text in a key splits one bug into many).
// null = not a lead: our own fix counters rising, and interactions that hold a Sim for hours by design (stuck-rule.ts).
export function canon(kind: string, key: string): string | null {
  if (kind === 'growth' && /^leak\.fix_counters\./.test(key)) return null;
  if (kind === 'held') { const m = /^interaction running > 120 sim-min: (.+)$/.exec(key); if (m && stillByDesign(m[1], false)) return null; }
  if (kind === 'reset') { const m = /^ts3fixes: owreset: (\w+) /.exec(key); if (m) return `ts3fixes: owreset: ${m[1]}`; }
  return key.replace(/ \(\d+:\d+ [AP]M\)/, '').replace(/^(interaction running > 120 sim-min: Visit) .+$/, '$1 <lot>');
}

export type Lead = { id: string; kind: string; key: string; token: string; family: string; events: [number, number, number]; runs: [number, number, number]; ms: number; example: string; score: number; flags: string[]; state?: string; ref?: string };
export type StateRow = { state: 'built' | 'proven' | 'no-gain' | 'by-design' | 'not-ours' | 'claimed'; ref?: string; why?: string };

// One census per run mode, so events are known per mode (log-issues keeps runs per mode but one event total).
export function census(runs: Run[]): Census[] {
  const cs = [new Census(), new Census(), new Census()];
  for (const r of runs) { const c = cs[r.mode === 'on' ? 0 : r.mode === 'off' ? 1 : 2]; scanLog(c, r); scanSnaps(c, r); r.log = ''; }
  return cs;
}

export function leads(cs: Census[], words: Set<string>, state: Record<string, StateRow>): Lead[] {
  const out = new Map<string, Lead>();
  cs.forEach((c, mode) => {
    for (const i of (c.issues as Map<string, Issue>).values()) {
      const key = canon(i.kind, i.key);
      if (key === null) continue;
      const id = i.kind + '|' + key;
      let l = out.get(id);
      if (!l) out.set(id, l = { id, kind: i.kind, key, token: i.token, family: familyOf({ kind: i.kind, key }).id, events: [0, 0, 0], runs: [0, 0, 0], ms: 0, example: i.example, score: 0, flags: [] });
      l.events[mode] += i.count; l.ms += i.ms;
      l.runs[0] += i.runsOn.size; l.runs[1] += i.runsOff.size; l.runs[2] += i.runsUser.size;
    }
  });
  for (const l of out.values()) {
    l.score = (l.runs[0] + l.runs[1] + 3 * l.runs[2]) * Math.log10(10 + l.events[0] + l.events[1] + l.events[2]);
    if (l.runs[0] >= 10 && !l.runs[1] && !l.runs[2]) l.flags.push('on-only');
    if (l.runs[2]) l.flags.push('player');
    const s = state[l.id];
    const t = l.token.replace(/[^A-Za-z0-9_]/g, '');
    if (s) { l.state = s.state; l.ref = s.ref; } else if (t.length >= 6 && words.has(t)) l.state = 'mentioned';
  }
  return [...out.values()].sort((a, b) => b.score - a.score);
}

export type FamilyRow = { family: Family; keys: number; open: number; mentioned: number; closed: number; events: number; playerRuns: number; score: number; top: Lead[] };
export function rollup(all: Lead[], top: number): FamilyRow[] {
  return FAMILIES.map(family => {
    const ls = all.filter(l => l.family === family.id), open = ls.filter(l => !l.state);
    return { family, keys: ls.length, open: open.length, mentioned: ls.filter(l => l.state === 'mentioned').length, closed: ls.filter(l => l.state && l.state !== 'mentioned').length,
      events: ls.reduce((s, l) => s + l.events[0] + l.events[1] + l.events[2], 0), playerRuns: Math.max(0, ...ls.map(l => l.runs[2])), score: Math.round(open.reduce((s, l) => s + l.score, 0)), top: open.slice(0, top) };
  }).filter(r => r.keys).sort((a, b) => b.score - a.score);
}

const leadLine = (l: Lead) => `  - \`${l.kind}|${l.key}\` events ${l.events.join(' / ')}, runs ${l.runs.join(' / ')} (on / default / player)${l.ms ? `, ${Math.round(l.ms)} ms` : ''}${l.flags.length ? ` [${l.flags.join(', ')}]` : ''}`;
export function render(rows: FamilyRow[], head: string, claimed: Lead[]): string {
  const t = ['| # | family | keys | open | mentioned | closed | events | max player runs | open score |', '|---|---|---|---|---|---|---|---|---|',
    ...rows.map((r, n) => `| ${n + 1} | ${r.family.id} | ${r.keys} | ${r.open} | ${r.mentioned} | ${r.closed} | ${r.events} | ${r.playerRuns} | ${r.score} |`)];
  const body = rows.filter(r => r.top.length).map(r => `### ${r.family.id}: ${r.family.title}\n\nShared fix surface: ${r.family.shared}\n\n${r.top.map(leadLine).join('\n')}`);
  return `${head}\n\n## Families\n\n${t.join('\n')}\n\n## Open leads per family\n\n${body.join('\n\n')}\n${claimed.length ? `\n## Claimed\n\n${claimed.map(leadLine).join('\n')}\n` : ''}`;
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
  assert.equal(fam('rfspam', 'ViewObjects: NoPathToDestination'), 'stuck');
  assert.equal(fam('routefail', 'ViewObjects target Sculpture: NoPathToDestination'), 'other');
  assert.equal(canon('growth', 'leak.fix_counters.2067'), null);
  assert.equal(canon('held', 'interaction running > 120 sim-min: Work Until End of Shift (7:00 PM)'), null);
  assert.equal(canon('reset', 'ts3fixes: owreset: Perform Carrie Purser, N ms with sleeps'), 'ts3fixes: owreset: Perform');
  assert.equal(canon('routejob', 'PetStartle target Lot: result 10'), 'PetStartle target Lot: result 10');
  assert.equal(fam('reserved', 'blocked by BarstoolDive (ServingContainer_CleanUp target Plate)'), 'facility');
  const mk = (name: string, mode: Run['mode'], log: string[]): Run => ({ name, mode, log: log.join('\n'), snaps: [] });
  const rj = 'routefail job: route 25AC338F, PetStartle target Lot, job seq 163 1 ms result 10, uncut, kind own Plan deadline 220 ms, follower 48EE00355D3C2740';
  const gi = 'routefail job: route 25AC338F, GoInsideLotAndSocialize target Sim, job seq 163 1 ms result 16, uncut, kind own Plan deadline 220 ms, follower 48EE00355D3C2740';
  const runs = [...Array.from({ length: 10 }, (_, n) => mk('on' + n, 'on', [gi, gi])), mk('off1', 'off', [rj]), mk('u1', 'user', [rj, rj, rj])];
  const all = leads(census(runs), new Set(['GoInsideLotAndSocialize']), { 'routejob|PetStartle target Lot: result 10': { state: 'claimed', ref: 'docs/915' } });
  const pet = all.find(l => l.key.startsWith('PetStartle'))!, go = all.find(l => l.key.startsWith('GoInside'))!;
  assert.deepEqual(pet.events, [0, 1, 3]); assert.deepEqual(pet.runs, [0, 1, 1]); assert.deepEqual(pet.flags, ['player']); assert.equal(pet.state, 'claimed');
  assert.deepEqual(go.events, [20, 0, 0]); assert.deepEqual(go.flags, ['on-only']); assert.equal(go.state, 'mentioned');
  assert.ok(Math.abs(pet.score - 4 * Math.log10(14)) < 1e-9, 'player runs count three times');
  const rows = rollup(all, 3);
  assert.equal(rows.find(r => r.family.id === 'pets')!.closed, 1); assert.equal(rows.find(r => r.family.id === 'lot-entry')!.mentioned, 1);
  assert.ok(render(rows, 'h', all.filter(l => l.state === 'claimed')).includes('## Claimed'));
  assert.equal(new Set(FAMILIES.map(f => f.id)).size, FAMILIES.length);
  if (existsSync(STATE)) for (const [k, v] of Object.entries(JSON.parse(readFileSync(STATE, 'utf8')) as Record<string, StateRow>))
    assert.ok(k.includes('|') && /^(built|proven|no-gain|by-design|not-ours|claimed)$/.test(v.state), `lead-state.json row ${k}`);
  console.log('lead-queue self-check: ok');
}

const isMain = !!process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (!isMain) { /* imported */ } else if (process.argv.includes('--self-check')) selfCheck();
else {
  const { values } = parseArgs({ options: { runs: { type: 'string' }, 'user-dir': { type: 'string' }, top: { type: 'string' }, family: { type: 'string' }, json: { type: 'string' }, doc: { type: 'string' } } });
  const runsDir = values.runs ?? join(homedir(), 'dev', 'ts3-runs');
  const userDir = values['user-dir'] ?? join(homedir(), 'Documents', 'The Sims 3 Collection', 'game', 'prefix', 'drive_c', 'users', 'Public', 'Documents', 'Electronic Arts', 'The Sims 3');
  const runs = loadRuns(runsDir);
  const n = [runs.filter(r => r.mode === 'on').length, runs.filter(r => r.mode === 'off').length, runs.filter(r => r.mode === 'user').length];
  const cs = census(runs);
  let xml = 0;
  if (existsSync(userDir)) for (const f of readdirSync(userDir).filter(x => /^ScriptError_.*\.xml$/.test(x))) { scanErrorTrap(cs[2], f, readFileSync(join(userDir, f), 'utf8')); xml++; }
  const state: Record<string, StateRow> = existsSync(STATE) ? JSON.parse(readFileSync(STATE, 'utf8')) : {};
  const all = leads(cs, knownWords(ROOT), state);
  const rows = rollup(values.family ? all.filter(l => l.family === values.family) : all, Number(values.top ?? (values.family ? 40 : 8)));
  const head = `${runs.length} logs (${n[0]} fixes-on, ${n[1]} default, ${n[2]} player) + ${xml} ErrorTrap reports; ${all.length} issue keys: ${all.filter(l => !l.state).length} open, ${all.filter(l => l.state === 'mentioned').length} mentioned, ${all.filter(l => l.state && l.state !== 'mentioned').length} with a state row`;
  const body = render(rows, head, all.filter(l => l.state === 'claimed'));
  if (values.json) writeFileSync(values.json, JSON.stringify({ head, families: rows.map(r => ({ ...r, family: r.family.id, title: r.family.title, shared: r.family.shared })) }, null, 1));
  if (values.doc) writeFileSync(values.doc, body);
  console.log(body);
}
