// Test pre-check (docs/400, Rodney 2026-12-10): a game job that cannot test anything on its world fails in minutes, not after a full
// hollow run. Job key `needs: ["wbData", "deferrableHomes>=1", ...]` (a bare name means >=1). Two kinds of checker per need:
//   offline  a world fact already recorded in the repo (docs/data/precheck-world-facts.json + the clouded world scan csv):
//            queue.ts at the job start (N/A row "HOLLOW-PRE", job not launched), preflight.ts and --dry-run (WARN row) say
//            "PRECHECK-FAIL <need> <world>: <fact>"
//   in-game  a fact only the running game knows: a repro step prints "precheck: <need>=<n>" or ts3native.log has the line below;
//            queue.ts stops the child at once with "FAIL: HOLLOW-PRE <need>: got <n> (...)"; verdict.ts / triage-pack.ts class it
//            hollow (harness, no agent), failStop never stops the queue for it.
//   node tools/harness/precheck.ts --self-check
import assert from 'node:assert/strict';
import { existsSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

// mutant: ["need met one below the limit","v >= n.n","v >= n.n - 1"]
// mutant: ["= read as >=","n.op === '=' ? v === n.n","n.op === '=' ? v >= n.n"]
// mutant: ["in-game need never aborts","if (n.name === name && !holds(n, v)) return `HOLLOW-PRE","if (false) return `HOLLOW-PRE"]
// mutant: ["fact of another need aborts","n.name === name && !holds","!holds"]
// mutant: ["unknown world fails the job","if (!world) return [];","if (!world) return ['x'];"]
// mutant: ["save-step need not known","  lossShown: { where: 'ingame'","  lossShownX: { where: 'ingame'"]
const REPO = resolve(import.meta.dirname, '..', '..');
export const FACTS_FILE = join(REPO, 'docs', 'data', 'precheck-world-facts.json');

export const NEEDS: Record<string, { where: 'offline+ingame' | 'ingame'; why: string }> = {
  cloudableLots: { where: 'offline+ingame', why: 'lots the born-clouded load can leave clouded' },
  npcHomes: { where: 'offline+ingame', why: 'residential lots in the world (NPC homes, upper bound offline)' },
  wbData: { where: 'offline+ingame', why: 'the world has world-builder data the job reads' },
  deferrableHomes: { where: 'ingame', why: 'lots a save-load can defer (mark source=save lots=N)' },
  listedLotsClouded: { where: 'ingame', why: 'listed (onlyLots) lots still clouded when the sweep starts' },
  targetLotVacant: { where: 'ingame', why: 'the home under test has no household at the step' },
  targetLotIn: { where: 'ingame', why: 'the lot under test is loaded at the step (false = not out)' },
  jobSlotFree: { where: 'ingame', why: 'no re-cloud job runs at the step' },
  lossShown: { where: 'ingame', why: 'control: without the guard the save lost the lot' },
  homesBornAtArrival: { where: 'ingame', why: 'homes still born (clouded) when the first arrival hook of kCloudedHomesAtLoad meets candidates (arrival line born=N)' },
  targetLotClouded: { where: 'ingame', why: 'the picked lot is still clouded at the step (1 = yes)' },
  quitMidSlice: { where: 'ingame', why: 'the world quit cancelled a sliced page-in that had already made objects' },
  deathMade: { where: 'ingame', why: 'the test driver made a death on a far lot while other lots are clouded' },
};
export type Need = { name: string; op: '>=' | '='; n: number; raw: string };
export function parseNeed(raw: unknown): Need {
  const m = typeof raw === 'string' ? /^(\w+)(?:(>=|=)(\d+))?$/.exec(raw) : null;
  if (!m) throw new Error(`need ${JSON.stringify(raw)}: use "<name>" or "<name>>=<n>" or "<name>=<n>"`);
  if (!NEEDS[m[1]]) throw new Error(`need ${m[1]}: unknown (known: ${Object.keys(NEEDS).join(', ')})`);
  return { name: m[1], op: (m[2] as '>=' | '=') ?? '>=', n: m[3] === undefined ? 1 : Number(m[3]), raw: String(raw) };
}
export const holds = (n: Need, v: number) => (n.op === '=' ? v === n.n : v >= n.n);
export const parseNeeds = (a: unknown): Need[] => { if (!Array.isArray(a) || !a.length) throw new Error('needs must be a non-empty list'); return a.map(parseNeed); };

// ---- offline
export type Facts = { suffixWorld: Record<string, string>; scanCsv: string; wbData: Record<string, { value: boolean; source: string }> };
export const loadFacts = (f = FACTS_FILE): Facts => JSON.parse(readFileSync(f, 'utf8'));
// world of a job: the first token of its repro id that is a world suffix (clouded-sweep-sv, clouded-rhaway-sv-prosports)
export const worldOf = (job: { run?: { repro?: unknown } }, facts: Facts): string | null => {
  const r = job.run?.repro;
  return typeof r === 'string' ? (r.split('-').map(t => facts.suffixWorld[t]).find(Boolean) ?? null) : null;
};
// per world: lots any would_born* column says yes to (the levers scan = every switch on), residential lots
export function scanCounts(csv: string): Map<string, { cloudable: number; residential: number }> {
  const [head, ...rows] = csv.split(/\r?\n/), cols = head.split(','), wb = cols.map((c, i) => (/^would_born/.test(c) ? i : -1)).filter(i => i >= 0), kind = cols.indexOf('kind');
  const m = new Map<string, { cloudable: number; residential: number }>();
  for (const l of rows) {
    if (!l) continue;
    const c = l.split(','), w = m.get(c[0]) ?? { cloudable: 0, residential: 0 };
    if (wb.some(i => c[i] === 'yes')) w.cloudable++;
    if (c[kind] === 'residential') w.residential++;
    m.set(c[0], w);
  }
  return m;
}
export function offlineFails(job: { needs?: unknown; run?: { repro?: unknown } }, o: { facts?: Facts; scan?: Map<string, { cloudable: number; residential: number }> } = {}): string[] {
  if (!Array.isArray(job.needs) || !job.needs.length) return [];
  const facts = o.facts ?? loadFacts(), world = worldOf(job, facts);
  if (!world) return [];   // world not derivable: the in-game checker decides
  const csv = join(REPO, facts.scanCsv), scan = o.scan ?? (existsSync(csv) ? scanCounts(readFileSync(csv, 'utf8')) : new Map());
  const out: string[] = [];
  for (const n of parseNeeds(job.needs)) {
    const w = scan.get(world);
    if (n.name === 'cloudableLots' && w && !holds(n, w.cloudable)) out.push(`PRECHECK-FAIL ${n.raw} ${world}: ${w.cloudable} cloudable lots in the world scan`);
    if (n.name === 'npcHomes' && w && !holds(n, w.residential)) out.push(`PRECHECK-FAIL ${n.raw} ${world}: ${w.residential} residential lots in the world scan`);
    const wbf = facts.wbData[world];
    if (n.name === 'wbData' && wbf && !holds(n, wbf.value ? 1 : 0)) out.push(`PRECHECK-FAIL ${n.raw} ${world}: no world-builder data (${wbf.source})`);
  }
  return out;
}

// ---- in-game
// one line (a child output line or a ts3native.log line) -> the facts it states
export function factsOf(line: string): [string, number, string][] {
  let m: RegExpExecArray | null;
  if ((m = /(?:^|\s)precheck: (\w+)=(-?\d+)\s*$/.exec(line))) return [[m[1], Number(m[2]), line.trim()]];
  if ((m = /cloudedsaveload: mark source=save lots=(\d+) vacant=(\d+)/.exec(line))) return [['deferrableHomes', Number(m[1]), m[0]]];
  if ((m = /cloudedborn: mark replays world-builder data (yes|none in world)/.exec(line))) return [['wbData', m[1] === 'yes' ? 1 : 0, m[0]]];
  if ((m = /cloudedborn: homes-at-load arrival why=[\w -]+ candidates=([1-9]\d*) born=(\d+) left=\d+$/.exec(line))) return [['homesBornAtArrival', Number(m[2]), m[0]]];   // candidates=0 (first visit, no mark yet) is no fact
  if ((m = /clouded: born mark-written lots=(\d+)/.exec(line))) return [['cloudableLots', Number(m[1]), m[0]]];
  return [];
}
export const PRE_RE = /\bHOLLOW-PRE\b/;
export const isPre = (verdict?: string[]) => !!verdict?.some(l => PRE_RE.test(l));
export class PreGuard {
  private needs: Need[];
  constructor(needs: Need[]) { this.needs = needs; }
  // '' = fine / not seen yet, else the abort reason. shortcut: the first value seen decides (mark lines are written once per load), upgrade if a
  // need's source line repeats with growing values
  feed(line: string): string {
    for (const [name, v, src] of factsOf(line)) for (const n of this.needs) if (n.name === name && !holds(n, v)) return `HOLLOW-PRE ${n.raw}: got ${v} (${src.slice(0, 120)})`;
    return '';
  }
}

if (process.argv.includes('--self-check') && /precheck.ts$/.test(process.argv[1] ?? '')) {
  assert.deepEqual(parseNeed('wbData'), { name: 'wbData', op: '>=', n: 1, raw: 'wbData' });
  assert.equal(parseNeed('deferrableHomes>=3').n, 3);
  assert.equal(parseNeed('cloudableLots=0').op, '=');
  for (const bad of ['', 'nope', 'wbData>=', 'wbData>1', 5, 'cloudableLots>=x']) assert.throws(() => parseNeed(bad), /need/, String(bad));
  assert.throws(() => parseNeeds([]), /non-empty/);
  assert.ok(holds(parseNeed('wbData'), 1) && !holds(parseNeed('wbData'), 0) && holds(parseNeed('cloudableLots=0'), 0) && !holds(parseNeed('cloudableLots=0'), 1));
  const facts: Facts = { suffixWorld: { sv: 'Sunset Valley.world', bp: 'Bridgeport.world', ol: 'Oasis Landing.world' }, scanCsv: 'x.csv', wbData: { 'Sunset Valley.world': { value: false, source: 'test' } } };
  const scan = scanCounts('world,lot,kind,would_born,would_born_hooks\nSunset Valley.world,0x1,residential,no,yes\nSunset Valley.world,0x2,community,no,no\nOasis Landing.world,0x3,community,no,no\n');
  assert.deepEqual(scan.get('Sunset Valley.world'), { cloudable: 1, residential: 1 });
  const job = (repro: string, needs: unknown) => ({ needs, run: { repro } });
  assert.equal(worldOf(job('clouded-rhaway-sv-prosports', 1), facts), 'Sunset Valley.world');
  assert.equal(worldOf(job('clouded-sweep-zz', 1), facts), null);
  assert.deepEqual(offlineFails(job('careers-park-all-sv', ['wbData']), { facts, scan }), ['PRECHECK-FAIL wbData Sunset Valley.world: no world-builder data (test)']);
  assert.deepEqual(offlineFails(job('careers-park-all-bp', ['wbData']), { facts, scan }), [], 'no fact for BP: the game decides');
  assert.equal(offlineFails(job('clouded-sweep-ol', ['cloudableLots']), { facts, scan })[0], 'PRECHECK-FAIL cloudableLots Oasis Landing.world: 0 cloudable lots in the world scan');
  assert.deepEqual(offlineFails(job('clouded-sweep-sv', ['cloudableLots>=1', 'npcHomes']), { facts, scan }), []);
  assert.deepEqual(offlineFails(job('clouded-sweep-zz', ['cloudableLots']), { facts, scan }), [], 'unknown world: pass');
  assert.deepEqual(offlineFails({ run: { repro: 'clouded-sweep-sv' } }, { facts, scan }), []);
  // in-game: real line shapes (CloudedSaveLoad.cs, clouded.cpp, the sweep step)
  const g = (needs: string[]) => new PreGuard(needs.map(parseNeed));
  assert.match(g(['deferrableHomes>=1']).feed('cloudedsaveload: mark source=save lots=0 vacant=0 refused none'), /^HOLLOW-PRE deferrableHomes>=1: got 0 \(cloudedsaveload: mark source=save lots=0 vacant=0\)$/);
  assert.equal(g(['deferrableHomes>=1']).feed('cloudedsaveload: mark source=save lots=12 vacant=3 refused none'), '');
  assert.match(g(['wbData']).feed('ts3fixes: cloudedborn: mark replays world-builder data none in world, spawner quiet'), /^HOLLOW-PRE wbData: got 0/);
  assert.equal(g(['wbData']).feed('ts3fixes: cloudedborn: mark replays world-builder data yes, spawner quiet'), '');
  assert.equal(g(['wbData']).feed('ts3fixes: cloudedborn: mark replays world-builder data unknown (pin kept), spawner quiet'), '', 'unknown is not a fact');
  assert.match(g(['cloudableLots']).feed('12:00:01 precheck: cloudableLots=0'), /^HOLLOW-PRE cloudableLots: got 0/);
  assert.equal(g(['cloudableLots']).feed('12:00:01 precheck: cloudableLots=4'), '');
  for (const n of ['targetLotVacant', 'targetLotIn', 'jobSlotFree', 'lossShown']) { assert.match(g([n]).feed(`12:00:01 precheck: ${n}=0`), /got 0/); assert.equal(g([n]).feed(`12:00:01 precheck: ${n}=1`), ''); }
  assert.match(g(['listedLotsClouded>=1']).feed('12:00:01 precheck: listedLotsClouded=0'), /got 0/);
  assert.equal(g(['wbData']).feed('12:00:01 precheck: cloudableLots=0'), '', 'a fact the job does not need');
  assert.match(g(['homesBornAtArrival']).feed('ts3fixes: cloudedborn: homes-at-load arrival why=arrival world-start candidates=3 born=0 left=0'), /^HOLLOW-PRE homesBornAtArrival: got 0/);
  assert.equal(g(['homesBornAtArrival']).feed('ts3fixes: cloudedborn: homes-at-load arrival why=arrival world-start candidates=3 born=2 left=0'), '');
  assert.equal(g(['homesBornAtArrival']).feed('ts3fixes: cloudedborn: homes-at-load arrival why=arrival world-start candidates=0 born=0 left=0'), '', 'first visit: nothing marked, no fact');
  assert.equal(g(['cloudableLots']).feed('clouded: born mark-written lots=7 world X'), '');
  assert.match(g(['cloudableLots']).feed('clouded: born mark-written lots=0'), /got 0/);
  assert.ok(isPre(['FAIL: HOLLOW-PRE wbData: got 0 (x); child stopped']) && !isPre(['FAIL: hollow repro: x', 'PASS']) && !isPre(undefined));
  // the shipped facts file parses and every suffix maps to a world of the scan
  const real = loadFacts(), sc = scanCounts(readFileSync(join(REPO, real.scanCsv), 'utf8'));
  for (const [s, w] of Object.entries(real.suffixWorld)) assert.ok(sc.has(w), `suffix ${s}: ${w} not in ${real.scanCsv}`);
  console.log('precheck self-check ok');
}
