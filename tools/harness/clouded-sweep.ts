// Per-world clouded sweep (docs/370 §81): one born-clouded world load, then every clouded lot in turn, in one session.
// repro.ts runs it as the local step cmd "clouded_sweep" (args below); this module holds the loop and the line parsers, with the
// agent, the ts3native.log reader and the clock injected, so the self-test runs without a game.
//   node tools/harness/clouded-sweep.ts --self-test
// Per lot (ascending lot id, the lots CbIndex says are clouded when the sweep starts):
//   1 page in   CloudedBornCheck "recloud-in:<hex>" (CbPageIn), wait for "cloudedborn: pagein lot=0x<id> ... census=equal"
//   2 re-cloud  "recloud:<hex>", poll "recloud-poll" until "recloud: recloud out lot=0x<id> ..." (a RecloudDecide refusal = SKIP)
//   3 back in   "recloud-in:<hex>", wait for "recloud in lot=0x<id> census=equal ... pose=equal" (no nulled=, Dangling=, problem:, ...)
//   Any ts3native.log line naming the lot between its start and end with a failure word (BAD_RE) also FAILs it (ids, map tags,
//   holders, catch-up and every other per-lot diag line). Household lots (active household's, or any household when the active
//   one cannot be read: unknown scope counts as household) are SKIPped before anything is asked; the native side refuses them
//   too (household-born, RecloudDecide).
// Lane hooks: args.laneSteps [{ name, at: clouded|in|out|back, gate?: {cmd, args, mustMatch}, cmd, args, mustMatch? }]; "{lot}" /
//   "{hex}" in string args become the lot id (decimal / 16-digit hex). A gate that does not match (switch off) makes the step N/A
//   for the world, never FAIL; an answer starting "N/A" is N/A too.
// Collect-all: a failing lot never stops the sweep. Each lot prints "sweep lot i/n 0x<hex> start" first and one result line
//   "sweep 0x<hex>: PASS|FAIL|SKIP <detail>" when done (crash-safe: the job log shows the last lot started); the end prints
//   "summary: clouded-sweep <world>: lots N PASS p FAIL f SKIP s N/A a budget ok|hit" (queue.ts keeps FAIL and summary lines).
// Time: pageInS / recloudS per stage (a stall FAILs that lot, the sweep goes on), budgetS for the world (lots not reached are
//   counted "not reached" and the summary says budget hit; the step's mustMatch then fails).
// Rewind isolation (docs/370 §81.2, Rodney 12-05: an error on one lot must not taint later lots): with a rewind session (Bin state
//   player-rewind or apex-rewind, ts3native [Rewind] Park/Offline on) a snapshot is taken after the born-clouded load; a dirty lot (FAIL,
//   script errors rose) is rewound to it and verified (code 0, switches read back equal) before the next lot; rewindEvery N also
//   rewinds after N clean lots (default off). A failed rewind: fresh load of the world (args.reload steps in-session, else the queue's
//   resume job) and the next lot; a second failure in the job: no more rewinds, later lots [tainted-possible]. No session: as before.
// Crash-safe progress (deps.progress, one JSON line per event): a resume job (args.resume, queue.ts <id>-resumeN) skips the lots done
//   and records the lot the game ended in as FAIL [crash]; its lots carry [resumed after crash] / [resumed after a failed rewind].
import assert from 'node:assert/strict';
import { switchDiff } from './queue-rewind.ts';
import { mayBeStuck } from './stuck-rule.ts';
import { venueMap, VENUE_CSV } from './sweep-venues.ts';
import { readFileSync } from 'node:fs';
import { planGroups, farEnough, centreOf, membersOf, needCheck, HH_MIN_M, NEED_RE } from './sweep-hhaway.ts';

export type AgRes = { ok: boolean; result?: any; error?: string };
export type Deps = {
  ag: (cmd: string, args?: object) => Promise<AgRes>;
  out: (line: string) => void;
  logEnd: () => number;                 // ts3native.log size now
  logSince: (from: number) => string;   // ts3native.log text from that offset
  sleep: (ms: number) => Promise<void>;
  now: () => number;
  // rewind isolation (all optional: without them the sweep runs as before, no rewind)
  rewind?: () => Rw | string;           // a rewind session on the running game, or why there is none (Bin state not player-rewind / apex-rewind)
  switches?: () => Promise<any>;        // session-reuse.ts readSwitches: read after the snapshot and after each rewind
  scriptErrors?: () => number;          // ScriptError_*.xml in the user folder now (a rise during a lot = dirt)
  progress?: { read: () => string; append: (rec: object) => void; reset: () => void };
  reload?: () => Promise<string>;       // in-session fresh load of the same world ('' = loaded)
  alive?: () => Promise<boolean>;       // the game answers
};
export type RwOp = { code: number; why: string[] };
export type Rw = { snapshot: () => Promise<RwOp>; rewind: () => Promise<RwOp>; quit: () => Promise<unknown> };
export type LaneStep = { name: string; at?: 'clouded' | 'in' | 'out' | 'back'; gate?: { cmd: string; args?: any; mustMatch?: string }; cmd: string; args?: any; mustMatch?: string };
export type SweepArgs = { world?: string; pageInS?: number; recloudS?: number; budgetS?: number; pollS?: number; maxLots?: number; onlyLots?: string[]; allLots?: boolean; forceVenues?: string[]; venueCsv?: string; laneSteps?: LaneStep[]; rewindEvery?: number; resume?: boolean; reload?: any[]; simCheck?: boolean; simSettleS?: number; hhAway?: boolean; hhAwayM?: number; minEqual?: number };
export type LotResult = { id: string; hex: string; kind: 'PASS' | 'FAIL' | 'SKIP'; detail: string; na: number; flags: string[]; refused?: string };

const CHECK = 'Ts3Fixes.Fixes.CloudedBornCheck';
export const hexOf = (id: string) => BigInt(id).toString(16).toUpperCase().padStart(16, '0');
// args.forceVenues (e.g. ["kGraveyard"]): lots of these venue types (args.venueCsv, else the scan CSV of sweep-venues.ts) that are NOT clouded at start join the sweep paged in, like a listed
// onlyLots lot (a graveyard is never born: 12-05 scan, born_all_levers n, reason purchasable venue type + urnstone pin), so requireVenues is not hollow for want of a born lot
export function forcedVenueLots(clouded: { id: string }[], vm: Map<string, string>, venues?: string[]): string[] {
  const have = new Set(clouded.map(c => hexOf(c.id)));
  return venues?.length ? [...vm].filter(([h, v]) => venues.includes(v) && !have.has(h.toUpperCase().padStart(16, '0'))).map(([h]) => h) : [];
}
// args.onlyLots (decimal or 0x hex ids): sweep only these of the lots clouded at start; listed lots not clouded then are named, not run
export function onlyFilter<T extends { id: string }>(clouded: T[], only?: string[]): { lots: T[]; missing: string[] } {
  if (!only) return { lots: clouded, missing: [] };
  const want = new Set(only.map(x => hexOf(x))), lots = clouded.filter(l => want.has(hexOf(l.id))), got = new Set(lots.map(l => hexOf(l.id)));
  return { lots, missing: [...want].filter(x => !got.has(x)).map(x => '0x' + x) };
}
// failure words on a log line that names the lot ("differs 0" / "unresolved 0" are fine)
export const BAD_RE = /census=differs|cloudedborn: differs lot=|\bFAIL\b|Dangling=|\bnulled=[1-9]|problem: |unresolved=[1-9]|walk-incomplete|\bthrew\b|pose=differs/;
export const pageInLine = (log: string, hex: string) => log.split(/\r?\n/).find(l => l.includes(`cloudedborn: pagein lot=0x${hex} `));
// [UserDiag] LinesPerPrefix (400) drops every later cloudedborn line: the page-in may have passed, the line is just not in the log
export const capNote = (log: string) => /ts3fixes: cloudedborn lines capped at \d+/.test(log) ? ' (log cut: cloudedborn lines capped, set UserDiag.LinesPerPrefix 8000)' : '';
// a first try that lags (rc=-7, census=none: preload or placeholders in flight, docs/370 sec. 58) is retried by the game on its backoff: judge the retry, not the lag
export const pageInLag = (l: string) => / rc=-7 /.test(l) && /census=none\b/.test(l);
export const pageInFinalLine = (log: string, hex: string) => log.split(/\r?\n/).find(l => l.includes(`cloudedborn: pagein lot=0x${hex} `) && !pageInLag(l));
// AW34 (ip-clouded-sweep-1215, Nautical Museum 0x08F30052956C2AB0 "no pagein line in 120 s"): a counted retry refusal ends a page-in
// too (no "pagein lot=" line follows it; the generic page-in FAIL below names it), and a first refusal read as a lag (rc=-7 census=none)
// is retried only when someone asks again: with the fill held (repro "hold") and the sliced one-shot recloud-in nobody did. The sweep
// asks again after the 5 s backoff, at most REASKS times; a stall then names the lot's page-in state (recloud-instate) and its last lines.
export const pageInRetryRefused = (log: string, hex: string) => log.split(/\r?\n/).find(l => l.includes(`cloudedborn: pagein-retry-refused lot=0x${hex} `));
export const pageInLagLine = (log: string, hex: string) => log.split(/\r?\n/).find(l => l.includes(`cloudedborn: pagein lot=0x${hex} `) && pageInLag(l));
export const lotTail = (log: string, hex: string, n = 2) => log.split(/\r?\n/).filter(l => l.includes(`0x${hex}`)).slice(-n);
export const REASK_AFTER_MS = 8000, REASKS = 2;
export const recloudInLine = (log: string, hex: string) => log.split(/\r?\n/).find(l => l.includes(`recloud in lot=0x${hex} `));
// an early lot (play paged it in before the sweep asked, maybe before the sweep's start: ip 12-15 lot 0x08F30052956C2AB0): its
// latest page-in line in the whole job's log, after its latest "recloud out" (an older in line before that is a stale one)
export const latestInLine = (log: string, hex: string) => {
  const out = log.lastIndexOf(`recloud out lot=0x${hex} `);
  return log.slice(out < 0 ? 0 : out).split(/\r?\n/).findLast(l => (l.includes(`cloudedborn: pagein lot=0x${hex} `) && !pageInLag(l)) || l.includes(`recloud in lot=0x${hex} `));
};
export const badLines = (log: string, hex: string) => log.split(/\r?\n/).filter(l => l.includes(`0x${hex}`) && BAD_RE.test(l));
// GC-7 "state=differs ... [Stereo.mLastPlayedStation xN]": the stereo's last-station string, which EA's ToggleStereo / PickRandomStation rewrite when
// the lot comes back and the stereo restarts (decompiled Stereo.cs; a random pick, not a time stamp). Only a group of nothing else is dropped.
export const STEREO_STATE = /state=differs fields=\d+ n=\d+ \[Stereo\.mLastPlayedStation x\d+\]/g;
// "recloud in" PASS: census and pose equal, no state=differs left (no state field: the check is off), nothing nulled / dangling / unresolved / incomplete / no problem
export const recloudInOk = (l: string) => /census=equal/.test(l) && /pose=equal/.test(l) && !BAD_RE.test(l) && !/state=differs/.test(l.replace(STEREO_STATE, ''));
// a re-cloud refusal by design (RecloudDecide, or the unit's pins: rabbit hole / urnstone, CloudedRecloud.cs) is a SKIP;
// so are "a Sim refers to the lot" (RecloudDecide rule 11, e.g. a rabbit-hole lot a Sim works at) and the D7 desim keep
// ("desim kept: keep <Sim>; ": a household / unknown-scope / role Sim holds the lot, UnloadDesim ClearArea). Transient
// answers (desim or route cancel in flight, heading Sims, an object in use, a role / situation / service refers to the lot)
// are guard refusals too (refusedTransient): the lot is retried once later in the same sweep, still refused = SKIP with
// the reason counted in the summary. A correct guard refusal never FAILs.
// by design too: an alarm reaching outside the lot keeps it loaded (CloudedCore.cs kBhTimedOut, docs/376 rule 5) and the world's WeatherStone lot is born whole (CloudedCore.cs refuse list, gap K3); both refuse the same way on every retry
export const refusedSkip = (t: string) => /^recloud: (REFUSED |recloud refused lot=0x[0-9A-F]{16}: (pinned: |a Sim refers to the lot$|object [0-9A-F]+: generic alarm reaches outside \(\d+\)$|holds the world's WeatherStone |a household lives here \(desim kept: (keep [^;]+; )+\)$))/.test(t);
// any other "recloud refused lot=...: <reason>" line: a guard refusal that may clear (retry once, then SKIP)
export const refusedTransient = (t: string) => !refusedSkip(t) && /^recloud: recloud refused lot=0x[0-9A-F]{16}: \S/.test(t);
// "a Sim is on the lot" with unloaddesim on: RecloudDecide lifts that rule (UnloadDesimCore.Lifts) unless the household walk reaches the lot
// (RcFactsBody DesimClear = kNo), so the lot refuses with "a Sim refers to the lot" once the Sim has left (hs 0xE56F003D39938230: rerun1 "refers",
// via=Diner, rerun2 "on the lot"). By design then, after the retry; with unloaddesim off or unread it stays a transient refusal.
// RcFactsBody gives the same refusal when the household walk was incomplete or threw, so by design also needs houseWalkHolds
export const simOnLot = (t: string) => /^recloud: recloud refused lot=0x[0-9A-F]{16}: a Sim is on the lot$/.test(t);
// RcRefersLine's answer: the household walk ended and named what reaches the lot ("via=-" = nothing did)
export const houseWalkHolds = (t: string) => /house-walk=complete via=(?!-)/.test(t);
// the reason with ids and counts folded to N, so the same reason counts together
export const refusalReason = (t: string) => t.replace(/^recloud: (recloud )?refused( lot=0x[0-9A-F]{16}:)? ?/i, '').replace(/0x[0-9A-Fa-f]+/g, 'N').replace(/\d+/g, 'N').trim().slice(0, 80) || 'refused';
export const pageInOk = (l: string) => / rc=0 /.test(l) && /census=equal\b/.test(l);
export const fill = (v: any, id: string, hex: string): any => typeof v === 'string' ? v.replaceAll('{lot}', id).replaceAll('{hex}', hex)
  : Array.isArray(v) ? v.map(x => fill(x, id, hex)) : v && typeof v === 'object' ? Object.fromEntries(Object.entries(v).map(([k, x]) => [k, fill(x, id, hex)])) : v;
const text = (r: AgRes) => typeof r.result === 'string' ? r.result : JSON.stringify(r.result ?? r.error ?? '');
const one = (s: string, n = 220) => s.replace(/\s+/g, ' ').slice(0, n);

export const refusedCounts = (rows: LotResult[]) => { const m = new Map<string, number>(); for (const r of rows) if (r.refused) m.set(r.refused, (m.get(r.refused) ?? 0) + 1); return [...m].map(([k, n]) => `${k} x ${n}`).join(', '); };
export function summary(world: string, rows: LotResult[], notReached: number, x: { budgetHit?: boolean; rewound?: number; rwFails?: number; tainted?: number; rewind?: string; stopped?: string } = {}): string {
  const c = (k: string) => rows.filter(r => r.kind === k).length, na = rows.reduce((a, r) => a + r.na, 0);
  const rw = x.rewind === undefined ? '' : ` rewound ${x.rewound ?? 0} rewind-fails ${x.rwFails ?? 0} tainted-possible ${x.tainted ?? 0} rewind ${x.rewind}`;
  return `summary: clouded-sweep ${world}: lots ${rows.length + notReached} PASS ${c('PASS')} FAIL ${c('FAIL')} SKIP ${c('SKIP')} N/A ${na} not-reached ${notReached} budget ${x.budgetHit ?? notReached ? 'hit' : 'ok'}${rw}${refusedCounts(rows) ? ` refused: ${refusedCounts(rows)}` : ''}${x.stopped ? ` stopped: ${x.stopped}` : ''}`;
}
// per-lot table from a job log (verdict.ts): the result lines, in order (flags such as [rewound] follow the kind)
// docs/370 §161 M4: a festival lot (SeasonalLotMarker or festival sub type) is refused by RcOut itself, not by RecloudDecide: SKIP
export const festivalRefused = (ans: string): boolean => /^recloud: recloud refused lot=0x[0-9A-F]{16}: festival\b/.test(ans);
export const sweepRows = (log: string): string[] => [...log.matchAll(/sweep (0x[0-9A-F]{16}): (PASS|FAIL|SKIP)\b(.*)/g)].map(m => `${m[1]} ${m[2]}${m[3].slice(0, 140)}`);
// crash-safe progress file (one JSON record per line): begin, start <hex>, done <hex> <kind>, rwfail, resume (fresh load asked), end
export type SweepState = { begun: boolean; done: Set<string>; open: string | null; rwFails: number; resume: string; ended: boolean };
export function sweepState(text: string): SweepState {
  const s: SweepState = { begun: false, done: new Set(), open: null, rwFails: 0, resume: '', ended: false };
  for (const l of text.split(/\r?\n/)) {
    let r: any; try { r = JSON.parse(l); } catch { continue; }   // a half-written last line (crash) is skipped
    if (r.t === 'begin') s.begun = true;
    else if (r.t === 'start') s.open = r.hex;
    else if (r.t === 'done') { s.done.add(r.hex); if (s.open === r.hex) s.open = null; }
    else if (r.t === 'rwfail') s.rwFails++;
    else if (r.t === 'resume') s.resume = r.why ?? 'fresh load asked';
    else if (r.t === 'end') s.ended = true;
  }
  return s;
}
// a resume job is due when this job's sweep began and did not end (crash in a lot, or a failed rewind asked for a fresh load)
export const resumeDue = (s: SweepState) => s.begun && !s.ended;


// Per-lot stuck-Sim check (backlog row 23): the sweep moves no Sim, so a non-household Sim on the lot that is in the same place on the
// same interaction before and after the page-in / re-cloud cycle, and may be stuck (stuck-rule.ts), is a suspect. sims_activity rows.
// N/A when no Sim off the lot changed (a paused game proves nothing). Household / unknown-scope Sims (active_household !== false) are never judged.
export type SimRow = { id: string; x?: number; z?: number; lot?: string | null; interaction?: string | null; routing?: boolean; in_transit?: boolean; queue?: number; active_household?: boolean };
const simKey = (s: SimRow) => `${s.x},${s.z},${s.interaction ?? ''},${s.routing ? 1 : 0}`;
export function stuckSims(before: SimRow[], after: SimRow[], lotName: string): { na: boolean; stuck: string[] } {
  const aft = new Map(after.map(s => [s.id, s]));
  const clock = before.some(b => b.lot !== lotName && aft.has(b.id) && simKey(b) !== simKey(aft.get(b.id)!));
  if (!clock) return { na: true, stuck: [] };
  const stuck: string[] = [];
  for (const b of before) {
    const a = aft.get(b.id);
    if (b.lot !== lotName || b.active_household !== false || !a || a.lot !== lotName || simKey(a) !== simKey(b)) continue;
    if (mayBeStuck(a.interaction, !!a.routing, !!a.in_transit) || (!a.interaction && (a.queue ?? 0) > 0)) stuck.push(`${a.id} on "${a.interaction ?? 'idle with queue ' + a.queue}"`);
  }
  return { na: false, stuck };
}
export async function cloudedSweep(a: SweepArgs, d: Deps): Promise<{ ok: boolean; result: string; rows: LotResult[]; error?: string }> {
  const world = a.world ?? '?', pageInMs = (a.pageInS ?? 120) * 1000, recloudMs = (a.recloudS ?? 120) * 1000, budgetMs = (a.budgetS ?? 2700) * 1000;
  const poll = (a.pollS ?? 2) * 1000, t0 = d.now(), call = (op: string) => d.ag('reflect_call', { path: CHECK, args: [op] });
  const pg = d.progress, prev = a.resume && pg ? sweepState(pg.read()) : null;
  // a busy sim thread (arrival fly-through, two big sliced page-ins) answers late: "no reply" after the agent's 8 s, then
  // "previous request still pending" until it lands; asked again for up to 60 s (EA fold china-quit-stone 12-10: one late
  // CbIndex reply stopped the sweep at lot 1 as "game not answering" while the game ran on)
  const busy = (r: AgRes | null) => !r?.ok && /no reply|still pending/.test(String(r?.error ?? ''));
  const settled = async (cmd: string, args?: object) => { let r = await d.ag(cmd, args); for (let i = 0; busy(r) && i < 12; i++) { await d.sleep(5000); r = await d.ag(cmd, args); } return r; };
  const aliveSettled = async () => { for (let i = 0; i < 12; i++) { if (await d.alive!()) return true; await d.sleep(5000); } return false; };
  if (!a.resume) pg?.reset();
  pg?.append({ t: 'begin', world, resume: !!a.resume });
  // lots and households (ids as decimal strings: JSON numbers lose 64-bit ids)
  const lots = await d.ag('list_lots');
  if (!lots.ok || !Array.isArray(lots.result)) return { ok: false, result: `clouded-sweep: REFUSED list_lots failed: ${one(text(lots))}`, rows: [] };
  const act = await d.ag('reflect_get', { path: 'Sims3.Gameplay.CAS.Household.ActiveHousehold.Name' });
  const activeHh = act.ok && typeof act.result === 'string' ? act.result : null;   // null = unknown: every household lot counts as household
  const clouded: { id: string; hh?: string; name?: string }[] = [];
  // AW34: play's own page-in of a lot listed as clouded is judged from here (before its CbIndex read), not from after the snapshot
  const nameCount = new Map<string, number>();
  for (const l of lots.result) nameCount.set(String(l.name), (nameCount.get(String(l.name)) ?? 0) + 1);
  for (const l of lots.result) {
    const r = await d.ag('reflect_call', { path: 'Ts3Fixes.Fixes.CbIndex', args: [String(l.id)] });
    if (r.ok && Number(r.result) >= 0) clouded.push({ id: String(l.id), hh: l.household, name: nameCount.get(String(l.name)) === 1 ? l.name : undefined });
  }
  clouded.sort((x, y) => (BigInt(x.id) < BigInt(y.id) ? -1 : 1));
  // resume (the job after a crash or a failed rewind, on a fresh load): lots the earlier job finished and the one it crashed in are not run again
  const seen = (id: string) => !!prev && (prev.done.has(hexOf(id)) || prev.open === hexOf(id));
  // allLots (vacation worlds: the arrival fill pages every lot in, 0 clouded at start in china-rb / france-rb 12-18): every listed lot joins, clouded or paged in
  if (a.allLots) { const want = a.onlyLots?.map(x => BigInt(x)); a = { ...a, onlyLots: lots.result.map((l: { id: unknown }) => String(l.id)).filter((id: string) => !want || want.includes(BigInt(id))) }; }   // allLots + onlyLots = just those listed lots, paged in or not (single-lot decider)
  const only = onlyFilter(clouded, a.onlyLots);
  // precheck.ts (docs/400): the facts a job's `needs` read, before the first page-in (queue.ts stops the child at HOLLOW-PRE)
  d.out(`precheck: cloudableLots=${clouded.length}`);
  if (a.onlyLots) d.out(`precheck: listedLotsClouded=${only.lots.length}`);
  if (a.onlyLots) d.out(`sweep onlyLots: ${a.onlyLots.length} listed, ${only.lots.length} clouded at start${only.missing.length ? `, not clouded: ${only.missing.join(',')}` : ''}`);
  // onlyLots not clouded at start were hollow (tb-static-sample-1208: Play pages the NPC homes in, 0 of 3 listed lots clouded, 0 swept): a listed lot that is
  // in the world and paged in joins the sweep and skips its first page-in (step 1); the re-cloud and the way back in judge it as for any lot
  const pagedIn = new Set<string>();
  if (a.onlyLots) for (const m of only.missing) {
    const l = lots.result.find((x: { id: unknown }) => hexOf(String(x.id)) === hexOf(m));
    if (l) { only.lots.push({ id: String(l.id), hh: l.household, name: nameCount.get(String(l.name)) === 1 ? l.name : undefined }); pagedIn.add(String(l.id)); }
  }
  if (a.forceVenues?.length) {
    const forced = forcedVenueLots(only.lots, venueMap(readFileSync(a.venueCsv ?? VENUE_CSV, 'utf8'), world), a.forceVenues);   // the CSV venueGated joins (Egypt: matrix CSV)
    let n = 0;
    for (const h of forced) { const l = lots.result.find((x: { id: unknown }) => hexOf(String(x.id)) === h.toUpperCase()); if (l && !only.lots.some(x => hexOf(x.id) === hexOf(String(l.id)))) { only.lots.push({ id: String(l.id), hh: l.household, name: nameCount.get(String(l.name)) === 1 ? l.name : undefined }); pagedIn.add(String(l.id)); n++; } }
    d.out(`sweep forceVenues ${a.forceVenues.join(',')}: ${forced.length} not clouded at start, ${n} in the world joined paged in`);
  }
  const todo = only.lots.filter(l => !seen(l.id)).slice(0, a.maxLots ?? only.lots.length);
  const resumed = !prev ? '' : prev.open ? 'resumed after crash' : `resumed after ${prev.resume ? 'a failed rewind' : 'a stop'}`;
  d.out(`sweep ${world}: ${lots.result.length} lots, ${clouded.length} clouded at start${prev ? `, ${clouded.length - todo.length} done before (${resumed})` : ''}${todo.length < clouded.length && !prev ? `, first ${todo.length} swept (maxLots or onlyLots)` : ''}, active household ${activeHh ?? 'unknown'}`);
  const gates = new Map<string, boolean>();
  const gateOn = async (s: LaneStep) => {
    if (!s.gate) return true;
    if (!gates.has(s.name)) { const g = await d.ag(s.gate.cmd, s.gate.args); gates.set(s.name, g.ok && (!s.gate.mustMatch || new RegExp(s.gate.mustMatch).test(text(g)))); }
    return gates.get(s.name)!;
  };
  // wait for a log line (the lot's stage line) since `from`; null on timeout
  const waitLine = async (from: number, find: (log: string) => string | undefined, ms: number) => {
    const end = d.now() + ms;
    for (;;) { const l = find(d.logSince(from)); if (l) return l; if (d.now() > end) return null; await d.sleep(poll); }
  };
  const rows: LotResult[] = [];
  const emit = (r: LotResult) => {
    rows.push(r);
    d.out(`sweep 0x${r.hex}: ${r.kind}${r.flags.length ? ` [${r.flags.join(', ')}]` : ''} ${one(r.detail, 600)}${r.na ? ` (N/A ${r.na})` : ''}`);
    pg?.append({ t: 'done', hex: r.hex, kind: r.kind, flags: r.flags });
  };
  // the lot the earlier job crashed in: FAIL crash, never run again (it may crash again and stop the sweep for good)
  if (prev?.open) emit({ id: String(BigInt('0x' + prev.open)), hex: prev.open, kind: 'FAIL', detail: 'crash: the game ended during this lot (previous job)', na: 0, flags: ['crash'] });
  // rewind isolation (docs/370 §81.2): snapshot after the born-clouded load; a dirty lot (FAIL, script errors) is rewound before the next
  let rw: Rw | null = null, base: any = null, rwFails = 0, rwNote = '', rewound = 0, tainted = 0, clean = 0, stopped = '';
  const snap = async () => {
    const s = d.rewind?.();
    if (!s || typeof s === 'string') { rwNote = `off (${s || 'no rewind support in this run'})`; return; }
    const op = await s.snapshot();
    if (op.code) { await s.quit(); rwNote = `off (snapshot ${op.code === 2 ? 'refused' : 'failed'}: ${one(op.why.join('; '), 160)})`; return; }
    rw = s; base = await d.switches?.(); rwNote = 'on';
    d.out(`sweep rewind: snapshot taken`);
  };
  // '' = rewound and verified (code 0, switches read back equal); else why not (the session is dropped)
  const rewindNow = async (): Promise<string> => {
    const op = await rw!.rewind();
    let why = op.code ? `${op.code === 2 ? 'refused' : 'failed'}: ${one(op.why.join('; '), 200)}` : '';
    if (!why && base && d.switches) { const df = switchDiff(base, await d.switches()); if (df.length) why = `switches differ after the rewind: ${df.slice(0, 4).join(', ')}`; }
    if (!why) return '';
    await rw!.quit(); rw = null;
    return why;
  };
  await snap();
  // the preload ring keeps lots near the household in and refuses their re-cloud while they stay near: off for the sweep (own repros test it)
  const ring = (op: string) => d.ag('reflect_call', { path: 'Ts3Fixes.Fixes.CloudedPreloadCheck', args: [op] });
  await ring('off');
  const scriptErrs = () => d.scriptErrors?.() ?? 0;
  let i = 0;
  const desimOn = async () => { const u = await d.ag('reflect_call', { path: 'Ts3Fixes.Fixes.UdOn', args: [] }); return u.ok && /^true$/i.test(text(u)); };
  // hhAway (sweep-hhaway.ts): the household stands > hhAwayM from the lots it is asked to leave alone (RecloudDecide refuses a lot within 250 m of a household Sim)
  const work = [...todo], retried = new Set<string>();
  const groupOf = new Map<string, number>(); let hhSpots: { spot: { id: string; x: number; z: number }; ids: string[] }[] = [], hhAt = -1;
  const hhM = a.hhAwayM ?? HH_MIN_M, cent = new Map<string, { x: number; z: number }>();
  const hhMove = async (g: number): Promise<string> => {
    const sp = hhSpots[g].spot, hw = await d.ag('household_where');
    const mem = hw.ok ? membersOf(hw.result) : [];
    if (!mem.length) return 'no household member in the world (household_where)';
    const r = await d.ag('setup_sims', { sims: mem.map(m => m.id), x: sp.x, z: sp.z, autonomy: false });
    if (!r.ok) return `setup_sims refused: ${one(text(r), 120)}`;
    const lotsG = hhSpots[g].ids.map(id => cent.get(id)!);
    for (let i = 0; i < 12; i++) {
      const h2 = await d.ag('household_where'), ms = h2.ok ? membersOf(h2.result) : [];
      if (ms.length && ms.every(m => m.pos) && farEnough(ms.map(m => m.pos!), lotsG, hhM)) { d.out(`sweep hhAway: household moved to lot ${sp.id} (group ${g + 1}/${hhSpots.length}, ${lotsG.length} lots), ${ms.length} member(s) > ${hhM} m from each`); const nm = (await d.ag('lot_info', { lot: String(sp.id) })).result?.lot?.name, cam = nm ? await d.ag('camera', { lot: String(nm) }) : { ok: false, result: 'lot_info gave no lot name (camera takes a name, not an id)' } as AgRes; d.out(`sweep hhAway: camera to lot ${sp.id}: ${cam.ok ? 'ok' : 'refused: ' + one(text(cam), 80)}`); return ''; }   // RecloudDecide row 9 also refuses lots within 250 m of the camera target
      await d.sleep(5000);
    }
    return `household not > ${hhM} m from the group's lots 60 s after setup_sims`;
  };
  if (a.hhAway && todo.length) {
    const cands: { id: string; x: number; z: number }[] = [];
    for (const l of lots.result) { const c = centreOf((await d.ag('lot_info', { lot: String(l.id) })).result); if (!c) continue; cands.push({ id: String(l.id), ...c }); if (todo.some(t => t.id === String(l.id))) cent.set(String(l.id), c); }
    const pl = planGroups(todo.filter(t => cent.has(t.id)).map(t => ({ id: t.id, ...cent.get(t.id)! })), cands, hhM);
    hhSpots = pl.spots;
    hhSpots.forEach((s, g) => s.ids.forEach(id => groupOf.set(id, g)));
    d.out(`sweep hhAway: ${todo.length} lots, ${hhSpots.length} group(s) ${hhSpots.map(s => s.ids.length).join('+')}, no spot for ${pl.left.length + todo.filter(t => !cent.has(t.id)).length} (m=${hhM})`);
    if (!hhSpots.length) return { ok: false, result: 'clouded-sweep: hhAway: no spot in the world is far enough from any target lot', error: 'hollow: hhAway found no spot more than ' + hhM + ' m from the target lots', rows: [] };
    work.sort((x, y) => (groupOf.get(x.id) ?? 99) - (groupOf.get(y.id) ?? 99));
  }   // a transient refusal re-queues its lot once at the end
  for (let k = 0; k < work.length; k++) {
    const lot = work[k], isRetry = retried.has(lot.id);
    if (!isRetry) i++;
    if (d.now() - t0 > budgetMs) break;
    if (a.hhAway && groupOf.has(lot.id) && groupOf.get(lot.id) !== hhAt) {
      const why = await hhMove(groupOf.get(lot.id)!);
      if (why) { d.out(`sweep hhAway: FAILED: ${why}`); return { ok: false, result: `clouded-sweep: hhAway failed: ${why}`, error: `hollow: hhAway household move failed: ${why}`, rows }; }
      hhAt = groupOf.get(lot.id)!;
    }
    const hex = hexOf(lot.id), from = d.logEnd(), fails: string[] = [], se0 = scriptErrs();
    let na = 0;
    d.out(isRetry ? `sweep lot 0x${hex} retry (re-cloud refused earlier)` : `sweep lot ${i}/${todo.length} 0x${hex} start`);
    pg?.append({ t: 'start', hex });
    const lane = async (at: string) => {
      for (const s of (a.laneSteps ?? []).filter(x => (x.at ?? 'in') === at)) {
        if (!await gateOn(s)) { na++; continue; }
        const r = await d.ag(s.cmd, fill(s.args, lot.id, hex)), t = text(r);
        if (r.ok && /^N\/A/.test(t)) na++;
        else if (!r.ok || (s.mustMatch && !new RegExp(s.mustMatch).test(t))) fails.push(`${s.name}: ${one(t, 120)}`);
      }
    };
    const mk = (kind: LotResult['kind'], detail: string): LotResult => {
      const bad = kind === 'SKIP' ? [] : badLines(d.logSince(from), hex).filter(l => !detail.includes(l.slice(0, 40)));
      const se = scriptErrs() - se0;   // a script error during the lot is dirt and a FAIL, a SKIP included
      if (se > 0) fails.push(`script errors +${se}`);
      if (kind !== 'FAIL' && (se > 0 || (kind === 'PASS' && (bad.length || fails.length)))) kind = 'FAIL';
      return { id: lot.id, hex, kind, detail: [detail, ...fails, ...bad.slice(0, 3).map(l => `log: ${one(l, 160)}`)].join('; '), na, flags: [] };
    };
    // right after a sliced drop the page-in waits out the flush settle window (RecloudCore.kFlushSettleUs): deferred, it starts on its own
    const startedOrDeferred = (t: string) => /started 1| deferred [1-9]/.test(t);
    let refNote = '', reAsks = 0;
    // AW34: where the lot's page-in stands when a wait ran out (read only op), and the last lines that name it
    const stallNote = async () => {
      const st = await call(`recloud-instate:${hex}`), tail = lotTail(d.logSince(from), hex).map(l => one(l, 160));
      return `; state: ${st.ok && /^recloud: instate /.test(text(st)) ? one(text(st).replace(/^recloud: instate lot=0x[0-9A-F]{16} /, ''), 420) : 'n/a'}; last: ${tail.length ? tail.join(' | ') : 'no line names the lot'}`;
    };
    // wait for the first page-in's line (final, re-cloud in, or a counted retry refusal); a lag line is asked again (AW34)
    const waitPageIn = async (from0: number, earlyLot = false): Promise<string | null> => {
      const end = d.now() + pageInMs;
      let lagAt = 0;
      for (;;) {
        const log = d.logSince(from0), f = earlyLot ? latestInLine(log, hex) : (pageInFinalLine(log, hex) ?? recloudInLine(log, hex) ?? pageInRetryRefused(log, hex));
        if (f) return f;
        if (reAsks < REASKS && pageInLagLine(log, hex)) {
          if (!lagAt) lagAt = d.now();
          else if (d.now() - lagAt >= REASK_AFTER_MS) {
            reAsks++; lagAt = 0;
            const r = await call(`recloud-in:${hex}`);
            d.out(`sweep 0x${hex}: page-in refused once (rc=-7 census=none), asked again ${reAsks}/${REASKS}: ${one(text(r), 160)}`);
          }
        }
        if (d.now() > end) return null;
        await d.sleep(poll);
      }
    };
    const runLot = async (): Promise<LotResult | 'retry'> => {
      if (lot.hh && (activeHh === null || lot.hh === activeHh)) return mk('SKIP', `household lot (${lot.hh}${activeHh === null ? ', active household unknown' : ''}): held, never re-clouded`);
      const simsOf = async (): Promise<SimRow[] | null> => { if (!a.simCheck || !lot.name) return null; const r = await d.ag('sims_activity'); return r.ok && Array.isArray(r.result) ? r.result : null; };
      const simsBefore = await simsOf();
      let early = false;
      if (!isRetry) await lane('clouded');
      // 1 page in (born census against the world file); a listed lot already paged in at start skips it; a retry is still paged in (only the re-cloud is asked again)
      if (!isRetry && !pagedIn.has(lot.id)) {
      const pi = await call(`recloud-in:${hex}`);
      if (!pi.ok || !/started 1/.test(text(pi))) {
        const hh = d.logSince(from).includes(`household-born lot=0x${hex}`);
        const still = await settled('reflect_call', { path: 'Ts3Fixes.Fixes.CbIndex', args: [lot.id] });
        if (hh) return mk('SKIP', 'household-born: held, never re-clouded');
        // play paged it in first (a visit, an object, a household Sim near): its own line since the sweep's start is judged, and the
        // re-cloud and the way back in run as for any lot (tester run 2026-12-13: IP skipped 15 of 18 lots here, AP 3 of 4)
        if (!(still.ok && Number(still.result) < 0)) return mk('FAIL', `page-in refused: ${one(text(pi))}`);
        early = true;
      }
      // a lot re-clouded before the sweep (the repro's own recloud step) answers with the "recloud in" line, never "pagein" (CbFinish -> RcFinish)
      const l1 = isRetry ? 'retry' : await waitPageIn(early ? 0 : from, early);
      if (!l1) return mk('FAIL', `page-in stalled: no pagein line in ${pageInMs / 1000} s${capNote(d.logSince(0))}${reAsks ? ` (asked again ${reAsks}x after rc=-7)` : ''}${await stallNote()}`);
      if (!pageInOk(l1) && !(recloudInLine(l1, hex) && recloudInOk(l1))) return mk('FAIL', `page-in ${one(l1.slice(Math.max(0, l1.search(/pagein|recloud in/))), 300)}`);
      }
      if (!isRetry) await lane('in');
      // 2 re-cloud (fromB: any "recloud in" line of this lot after here is its way back in, the sweep's ask or play's)
      const fromB = d.logEnd(), askEnd = d.now() + recloudMs;
      let b = await call(`recloud:${hex}`);
      // one job at a time: the game's own (a houseboat unit, the second mark's feed) ends first
      while (b.ok && /^recloud: REFUSED busy with /.test(text(b)) && d.now() < askEnd) { await d.sleep(poll); b = await call(`recloud:${hex}`); }
      if (!b.ok || !/recloud: begun/.test(text(b))) return mk('FAIL', `re-cloud not begun: ${one(text(b))}`);
      let ans = '';
      const tEnd = d.now() + recloudMs;
      for (;;) { const p = await call('recloud-poll'); ans = text(p); if (p.ok && !/^recloud: running/.test(ans)) break; if (d.now() > tEnd) { ans = ''; break; } await d.sleep(poll); }
      if (!ans) return mk('FAIL', `re-cloud stalled: still running after ${recloudMs / 1000} s`);
      if (/^recloud: REFUSED/.test(ans)) return mk('SKIP', `re-cloud refused (RecloudDecide): ${one(ans.slice(17))}`);
      if (festivalRefused(ans)) return mk('SKIP', `re-cloud refused (festival lot, docs/370 §161 M4): ${one(ans.slice(9))}`);
      if (refusedSkip(ans)) {
        // a refusal comes before any drop: a "recloud out" line of this lot after the ask means the lot left despite it
        if (d.logSince(fromB).includes(`recloud out lot=0x${hex}`)) return mk('FAIL', `re-cloud refused but the lot was dropped: ${one(ans.slice(9))}`);
        return mk('SKIP', `re-cloud refused (by design): ${one(ans.slice(9))}`);
      }
      if (refusedTransient(ans)) {
        refNote = refusalReason(ans);
        if (!isRetry) return 'retry';
        let refers = '';
        if (simOnLot(ans)) {
          // first call after the poll: RcRefersLine reads the last facts of any lot
          const w = await d.ag('reflect_call', { path: 'Ts3Fixes.Fixes.RcRefersLine', args: [lot.id] });
          refers = ` | ${w.ok ? '' : 'RcRefersLine failed: '}${one(text(w), 500)}`;
          if (w.ok && houseWalkHolds(text(w)) && await desimOn()) return mk('SKIP', `re-cloud refused (by design, household walk reaches the lot): ${one(ans.slice(9))}${refers}`);
        }
        const r = mk('SKIP', `re-cloud refused twice (retried once): ${one(ans.slice(9))}${refers}`); r.refused = refNote; return r;
      }
      if (!/^recloud: recloud out lot=/.test(ans)) return mk('FAIL', `re-cloud: ${one(ans, 300)}`);
      await lane('out');
      // 3 back in: census at re-cloud against now
      const pi2 = await call(`recloud-in:${hex}`);
      if (!pi2.ok || !startedOrDeferred(text(pi2))) {
        // started 0 with the lot no longer clouded: play paged it back in first (12-08 EA RV gym, a venue visit); its own
        // "recloud in" line is judged below. Still clouded = a real refusal.
        const still = pi2.ok ? await settled('reflect_call', { path: 'Ts3Fixes.Fixes.CbIndex', args: [lot.id] }) : null;
        if (!still?.ok || Number(still.result) >= 0) return mk('FAIL', `re-cloud page-in refused: ${one(text(pi2))}`);
      }
      const l2 = await waitLine(fromB, log => recloudInLine(log, hex), pageInMs);
      if (!l2) return mk('FAIL', `re-cloud page-in stalled: no "recloud in" line in ${pageInMs / 1000} s${await stallNote()}`);
      if (!recloudInOk(l2)) return mk('FAIL', one(l2.slice(l2.indexOf('recloud in')), 400));
      await lane('back');
      if (simsBefore) {   // stuck-Sim check: read again after a short settle, judge the Sims that did not move across the cycle
        if (a.simSettleS) await d.sleep(a.simSettleS * 1000);
        const simsAfter = await simsOf();
        if (simsAfter) { const sc = stuckSims(simsBefore, simsAfter, lot.name!); if (sc.na) na++; else if (sc.stuck.length) fails.push(`stuck Sims on the lot, same place and interaction across the cycle: ${sc.stuck.slice(0, 4).join(', ')}`); }
      }
      return mk('PASS', one(l2.slice(l2.indexOf('census=')), 400) + (early ? ' (first page-in by play)' : ''));
    };
    const r0 = await runLot();
    if (r0 === 'retry') { retried.add(lot.id); work.push(lot); d.out(`sweep 0x${hex}: re-cloud refused, retry later: ${one(refNote, 100)}`); continue; }
    const r = r0;
    // a FAIL with the game gone is a crash: the lot stays open in the progress file, the resume job records it (FAIL crash)
    if (r.kind === 'FAIL' && d.alive && !await aliveSettled()) { stopped = `game not answering in lot 0x${hex} (crash?)`; d.out(`sweep 0x${hex}: ${stopped}: left open for the resume job`); break; }
    if (resumed) r.flags.push(resumed);
    if (!rw && rwFails >= 2) { r.flags.push('tainted-possible'); tainted++; }
    const dirty = r.kind === 'FAIL', every = !dirty && !!a.rewindEvery && ++clean >= a.rewindEvery;
    if (rw && (dirty || every)) {
      const why = await rewindNow();
      if (!why) { r.flags.push(dirty ? 'rewound' : 'rewound (rewindEvery)'); rewound++; clean = 0; emit(r); continue; }
      rwFails++; pg?.append({ t: 'rwfail', hex, why });
      r.flags.push(`rewind ${why.slice(0, 120)}`);
      emit(r);
      if (rwFails >= 2) { rwNote = 'off (2 rewind failures in this sweep)'; d.out(`sweep rewind: 2 failures: the sweep goes on without rewind, later lots tainted-possible`); continue; }
      // first failure: a fresh load of the same world, then the next lot; no in-session reload = the queue's resume job does it
      const e = d.reload && (!d.alive || await d.alive()) ? await d.reload() : 'no in-session reload';
      if (!e) { d.out(`sweep rewind: fresh load of ${world} after the failed rewind`); await snap(); continue; }
      stopped = `fresh load needed after lot 0x${hex} (${one(e, 120)})`;
      pg?.append({ t: 'resume', after: hex, why: stopped });
      d.out(`sweep: ${stopped}: the resume job goes on at the next lot`);
      break;
    }
    emit(r);
  }
  await ring('on');
  if (rw) await (rw as Rw).quit();
  const notReached = todo.length - rows.filter(r => !r.flags.includes('crash')).length;
  const s = summary(world, rows, Math.max(0, notReached), { budgetHit: !stopped && notReached > 0, rewound, rwFails, tainted, rewind: rwNote || 'off', stopped });
  if (!stopped) pg?.append({ t: 'end' });
  d.out(s);
  if (a.minEqual !== undefined) {   // sweep-hhaway.ts needCheck: too few census=equal for what the world offers = HOLLOW (error "hollow: "), never FAIL or PASS
    const n = needCheck(rows.filter(r => !r.flags.includes('crash')), todo.length, a.minEqual);
    d.out(n.line);
    if (n.hollow && !stopped) return { ok: false, result: `clouded-sweep: ${s.slice(9)}`, error: n.hollow, rows };
  }
  return { ok: true, result: `clouded-sweep: ${s.slice(9)}`, rows };
}

// ---- self-test: fake agent + fake log, no game
async function selfTest() {
  assert.equal(hexOf('255'), '00000000000000FF');
  assert.equal(hexOf('12566732157936628144'), 'AE660050F54A71B0');   // 64-bit exact (a Number would round it)
  assert.equal(hexOf('0xAE660050F54A71B0'), 'AE660050F54A71B0');
  const of = onlyFilter([{ id: '255' }, { id: '12566732157936628144' }, { id: '7' }], ['0x00000000000000FF', '0xAE660050F54A71B0', '0x0000000000000100']);
  assert.deepEqual([of.lots.map(l => l.id), of.missing], [['255', '12566732157936628144'], ['0x0000000000000100']]);
  assert.equal(onlyFilter([{ id: '1' }]).lots.length, 1);
  { const vm = new Map([['00000000000000A1', 'kGraveyard'], ['00000000000000A2', 'kGraveyard'], ['00000000000000B1', 'kBeach']]);   // forceVenues: only not-clouded lots of the named types
    assert.deepEqual(forcedVenueLots([{ id: '161' }], vm, ['kGraveyard']), ['00000000000000A2']);
    assert.deepEqual(forcedVenueLots([], vm, ['kBeach']), ['00000000000000B1']);
    assert.deepEqual(forcedVenueLots([], vm), []); }
  assert.match('sweep onlyLots: 3 listed, 2 clouded at start, not clouded: 0x0000000000000100', /^sweep onlyLots: \d+ listed, [1-9]\d* clouded at start/);
  // regexes on real line shapes (CloudedBorn.cs CbFinish, CloudedRecloud.cs RcFinish)
  const pin = '12:00:01 cloudedborn: pagein lot=0x00000000000000FF why=recloud-in rc=0 ms=12.5 passes=2 objects=40 vanilla=40 random=0 worth=100 vanilla-worth=100 census=equal';
  assert.ok(pageInOk(pin) && pageInLine(pin, '00000000000000FF') === pin);
  assert.ok(!pageInOk(pin.replace('census=equal', 'census=differs')) && !pageInOk(pin.replace('rc=0', 'rc=-7')));
  // EA fold china-quit-stone 12-10: a lagging first try (real line) is not the verdict; the retry's line is
  { // ip 12-15: play's recloud in line before the sweep's start is the early lot's answer; a stale in line before a later out is not
    const h = '08F30052956C2AB0', inL = 'ts3fixes: recloud in lot=0x' + h + ' census=equal objects=196/196 pose=equal';
    assert.equal(latestInLine('a\n' + inL + '\nb', h), inL);
    assert.equal(latestInLine(inL + '\nts3fixes: recloud out lot=0x' + h + ' objects=196', h), undefined);
    assert.equal(latestInLine('ts3fixes: cloudedborn: pagein lot=0x' + h + ' why=recloud-in rc=-7 ms=0.4 objects=-1 census=none', h), undefined);
    assert.equal(latestInLine('ts3fixes: recloud in lot=0x' + h + ' census=differs\n' + inL, h), inL);
  }
  const lag = 'ts3fixes: cloudedborn: pagein lot=0xADE50029638144F0 why=recloud-in rc=-7 ms=0.4 objects=-1 vanilla=949 worth=0 vanilla-worth=393488 census=none';
  const retry = 'ts3fixes: cloudedborn: pagein lot=0xADE50029638144F0 why=must-load: near a household Sim rc=0 ms=0.5 passes=61 objects=949 vanilla=949 random=0 worth=393488 vanilla-worth=393488 census=equal';
  assert.ok(pageInLag(lag) && !pageInLag(retry) && !pageInLag(pin));
  assert.equal(pageInFinalLine(lag, 'ADE50029638144F0'), undefined);
  assert.equal(pageInFinalLine(lag + '\n' + retry, 'ADE50029638144F0'), retry);
  const rin = 'recloud in lot=0x00000000000000FF census=equal objects=40/40 same=1 kept=2/2 tokens=3 byref=0 ms=9.0 passes=1 pose=equal';
  assert.ok(recloudInOk(rin));
  for (const bad of [rin.replace('census=equal', 'census=differs'), rin.replace('pose=equal', 'pose=differs'), rin + ' nulled=1 repaired=0 [x]', rin + ' Dangling=2', rin + ' walk-incomplete', rin + ' unresolved=1 first x', rin + ' problem: page-in rc -3'])
    assert.ok(!recloudInOk(bad), bad);
  assert.ok(recloudInOk(rin + ' differs 0 unresolved=0'));
  // state field (CloudedRecloudState.cs RsStateIn): equal and a lone stereo station pass, any other loss fails; without the field rin passes above
  for (const ok of [' state=equal fields=545', ' state=differs fields=892 n=3 [Stereo.mLastPlayedStation x3]']) assert.ok(recloudInOk(rin + ok), ok);
  for (const bad of [' state=differs fields=892 n=5 [FirePit.mPlaced x5]', ' state=differs fields=892 n=4 [Stereo.mLastPlayedStation x3, FirePit.mPlaced x1]'])
    assert.ok(!recloudInOk(rin + bad), bad);
  assert.deepEqual(badLines('clouded-ids: lot=0x00000000000000FF differs 0\ncloudedborn: differs lot=0x00000000000000FF rc=0', '00000000000000FF').length, 1);
  assert.deepEqual(fill({ a: ['x{hex}', 'y{lot}'], n: 3 }, '255', '00000000000000FF'), { a: ['x00000000000000FF', 'y255'], n: 3 });
  assert.ok(festivalRefused('recloud: recloud refused lot=0x7D6F001A00D62480: festival (markers=1 sub=kEP8_Festival)'));
  assert.ok(!festivalRefused('recloud: recloud refused lot=0x7D6F001A00D62480: object 00000000000000FF: script init pending'));
  assert.ok(!festivalRefused('recloud: recloud out lot=0xF59000345CBEAA20 festival'));
  assert.deepEqual(sweepRows('09:00:00 sweep 0x00000000000000FF: PASS census=equal\n09:00:01 sweep lot 2/2 0x0000000000000100 start\n09:00:02 sweep 0x0000000000000100: FAIL page-in stalled'),
    ['0x00000000000000FF PASS census=equal', '0x0000000000000100 FAIL page-in stalled']);
  // the summary line must be kept by queue.ts verdicts() (^summary:) and a lot FAIL line must be a fail line (isFail shape)
  assert.match(summary('Sunset Valley', [], 0), /^summary: clouded-sweep Sunset Valley: lots 0 PASS 0 FAIL 0 SKIP 0 N\/A 0 not-reached 0 budget ok$/);
  assert.match('sweep 0x00000000000000FF: FAIL x', /^[\w.\- ]+: (FAIL|UNKNOWN)\b/);

  // re-cloud refusals: real lines (EA AS 12-08 Cure-All Collective; RV 12-08 gym retry; RecloudDecide)
  assert.ok(refusedSkip('recloud: recloud refused lot=0xAE66005049690BD0: pinned: rabbit hole'));
  assert.ok(refusedSkip('recloud: recloud refused lot=0xAE66005049690BD0: pinned: urnstone'));
  assert.ok(refusedSkip('recloud: recloud refused lot=0xAE66005601EA8F90: object 340E005929CB4540: generic alarm reaches outside (1)'));
  assert.ok(refusedSkip("recloud: recloud refused lot=0xAE66005049690BF0: holds the world's WeatherStone (not kept: born whole; re-cloud: gap K3)"));
  assert.ok(!refusedSkip('recloud: recloud refused lot=0xAE66005049690870: a tied Sim routes to the lot: sim=X route=reach (retry)'));
  assert.ok(refusedSkip('recloud: REFUSED not in live mode'));
  assert.ok(!refusedSkip('recloud: recloud refused lot=0x6C1100255466A130: route cancel in flight 2 (retry)'));
  assert.ok(!refusedSkip('recloud: recloud refused lot=0x788000332DD8E510: a household lives here (desim kept: desim in flight 1)'));
  assert.ok(!refusedSkip('recloud: recloud refused lot=0xAE66005049690BD0: object 0x1 in use'));
  // transient guard refusals: retried once, then SKIP (never FAIL); other answers are not refusals
  for (const t of ['recloud: recloud refused lot=0x6C1100255466A130: route cancel in flight 2 (retry)', 'recloud: recloud refused lot=0xAE66005049690BD0: object 0x1 in use', 'recloud: recloud refused lot=0xAE66005049690BD0: an object on the lot is in use', 'recloud: recloud refused lot=0xAE66005049690BD0: a role, situation or service refers to the lot'])
    assert.ok(refusedTransient(t), t);
  assert.ok(!refusedTransient('recloud: recloud refused lot=0xAE66005049690BD0: pinned: urnstone') && !refusedTransient('recloud: recloud out lot=0xAE66005049690BD0 objects=9') && !refusedTransient('recloud: begun x'));
  assert.equal(refusalReason('recloud: recloud refused lot=0xAE66005049690BD0: object 0x1 in use'), 'object N in use');
  assert.equal(refusedCounts([]), '');
  assert.ok(simOnLot('recloud: recloud refused lot=0xE56F003C72E302C0: a Sim is on the lot'));   // real line, hs hhaway-rerun2
  assert.ok(!simOnLot('recloud: recloud refused lot=0xE56F003D39938230: frozen: 1 user Sims in flight (retry)') && !simOnLot('recloud: recloud refused lot=0xE56F003D39938230: a Sim refers to the lot'));
  // EA 12-08 store sweeps, real lines: DV grocer (rule 11), MH Bizarre Beach role Sim (D7 keep); mixed keep + heading still FAILs
  assert.ok(refusedSkip('recloud: recloud refused lot=0x28590052D72AE010: a Sim refers to the lot'));
  assert.ok(refusedSkip('recloud: recloud refused lot=0xAE66005601EA90A0: a household lives here (desim kept: keep Tatiana Salas; )'));
  assert.ok(refusedSkip('recloud: recloud refused lot=0xAE66005601EA90A0: a household lives here (desim kept: keep A B; keep C D; )'));
  assert.ok(!refusedSkip('recloud: recloud refused lot=0xAE66005601EA90A0: a household lives here (desim kept: keep A B; heading 1)'));
  assert.ok(!refusedSkip('recloud: recloud refused lot=0xAE66005601EA90A0: a household lives here (desim kept: far in flight 1)'));
  // the re-cloud page-in answer: started now, or deferred past the flush settle window (bp-treededupe-b r1f), never neither
  assert.match('recloud: in asked 1 started 0 pending 1 deferred 1', /started 1| deferred [1-9]/);
  assert.doesNotMatch('recloud: in asked 1 started 0 pending 1 deferred 0', /started 1| deferred [1-9]/);
  // fake world: lot 1 passes, 2 fails census at re-cloud page-in, 3 household, 4 RecloudDecide refuses, 5 stalls page-in,
  // 6 paged in by play before its turn (judged like any lot), 7 not clouded (not swept); lane step gated off (N/A) and one gated on
  const lotsW = [1, 2, 3, 4, 5, 6, 7].map(n => ({ id: String(n), household: n === 3 ? 'Goth' : undefined }));
  let log = '', clock = 0;
  const clouded = new Set(['1', '2', '3', '4', '5', '6']), out: string[] = [], hx = (n: number) => hexOf(String(n));
  let pending: string | null = null;
  const ag = async (cmd: string, args?: any): Promise<AgRes> => {
    if (cmd === 'list_lots') return { ok: true, result: lotsW };
    if (cmd === 'reflect_get') return { ok: true, result: 'Goth' };
    if (cmd === 'lane_off') return { ok: true, result: 'off' };
    if (cmd === 'lane_on') return { ok: true, result: 'on' };
    if (cmd === 'lane_check') return { ok: true, result: args.lot === '2' ? 'N/A: no alarms' : 'alarms ok ' + args.lot };
    if (args?.path === 'Ts3Fixes.Fixes.CbIndex') return { ok: true, result: clouded.has(args.args[0]) ? 0 : -1 };
    const op: string = args.args[0];
    if (op.startsWith('recloud-instate:')) return { ok: true, result: `recloud: instate lot=0x${op.slice(16)} clouded=${clouded.has(String(Number(BigInt('0x' + op.slice(16))))) ? 1 : 0} sliced=1 queued=0 flight=0 queue=0 loading=0 check=none backoff-s=0 fails=0 settle=none` };
    if (op.startsWith('recloud-in:')) {
      const id = String(Number(BigInt('0x' + op.slice(11))));
      if (id === '6' && clouded.delete('6')) { log += `cloudedborn: pagein lot=0x${hx(6)} why=clouded-create rc=0 ms=5.0 passes=1 objects=9 vanilla=9 random=0 worth=1 vanilla-worth=1 census=equal\n`; return { ok: true, result: 'recloud: in asked 1 started 0 pending 0' }; }
      if (id === '5') return { ok: true, result: 'recloud: in asked 1 started 1 pending 0' };   // never logs: stall
      const h = hx(Number(id));
      if (clouded.has(id)) { clouded.delete(id); log += `cloudedborn: pagein lot=0x${h} why=recloud-in rc=0 ms=5.0 passes=1 objects=9 vanilla=9 random=0 worth=1 vanilla-worth=1 census=equal\n`; }
      else log += `recloud in lot=0x${h} census=${id === '2' ? 'differs' : 'equal'} objects=9/9 same=1 kept=0/0 tokens=0 byref=0 ms=3.0 passes=1 pose=equal\n`;
      return { ok: true, result: 'recloud: in asked 1 started 1 pending 0' };
    }
    if (op.startsWith('recloud:')) { pending = op.slice(8); return { ok: true, result: 'recloud: begun ' + op }; }
    if (op === 'recloud-poll') {
      const id = Number(BigInt('0x' + pending));
      return { ok: true, result: id === 4 ? `recloud: recloud refused lot=0x${pending}: pinned: rabbit hole` : `recloud: recloud out lot=0x${pending} objects=9 census=0x1 same=1 kept=0 (detached 0, layout 0) destroyed=9 gone=0 left=0 tokens 0` };
    }
    return { ok: false, error: 'unknown ' + cmd };
  };
  const deps: Deps = { ag, out: l => out.push(l), logEnd: () => log.length, logSince: f => log.slice(f), sleep: async ms => { clock += ms; }, now: () => clock };
  const lane: LaneStep[] = [{ name: 'off', gate: { cmd: 'lane_off', mustMatch: '^on$' }, cmd: 'lane_check', args: { lot: '{lot}' } },
    { name: 'catchup', at: 'back', gate: { cmd: 'lane_on', mustMatch: '^on$' }, cmd: 'lane_check', args: { lot: '{lot}' }, mustMatch: 'alarms ok' }];
  const r = await cloudedSweep({ world: 'Fake', pageInS: 10, laneSteps: lane }, deps);
  const k = Object.fromEntries(r.rows.map(x => [x.id, x.kind]));
  assert.deepEqual(k, { 1: 'PASS', 2: 'FAIL', 3: 'SKIP', 4: 'SKIP', 5: 'FAIL', 6: 'PASS' }, JSON.stringify(r.rows));
  assert.match(r.rows.find(x => x.id === '5')!.detail, /page-in stalled: no pagein line in 10 s; state: clouded=1 sliced=1 queued=0 flight=0 .*; last: no line names the lot/);   // AW34: the stall names where it stands
  assert.match(r.rows.find(x => x.id === '6')!.detail, /first page-in by play/);
  assert.match(r.rows.find(x => x.id === '4')!.detail, /rabbit hole/);
  assert.equal(r.rows.find(x => x.id === '1')!.na, 1);              // gate off = N/A, never FAIL
  assert.match(r.result, /lots 6 PASS 2 FAIL 2 SKIP 2 N\/A \d+ not-reached 0 budget ok/);
  assert.ok(out.indexOf(`sweep lot 1/6 0x${hx(1)} start`) < out.findIndex(l => l.startsWith(`sweep 0x${hx(1)}: PASS`)));   // start line before the result
  // a lot re-clouded before the sweep: its first page-in logs "recloud in" (real line, EA smoke 2026-12-08); census=differs there still FAILs
  const rcIn = `recloud in lot=0x${hx(1)} census=equal objects=58/58 same=0 kept=0/0 tokens=28498 byref=0 ms=218.6 passes=3 pose=equal state=equal fields=545`;
  for (const [line, want] of [[rcIn, 'PASS'], [rcIn.replace('census=equal', 'census=differs'), 'FAIL']]) {
    const keep = [...clouded];
    clouded.clear(); clouded.add('1');
    const agRc = async (cmd: string, args?: any): Promise<AgRes> => {
      if (args?.args?.[0] !== `recloud-in:${hx(1)}` || !clouded.delete('1')) return ag(cmd, args);
      log += `ts3fixes: ${line}\n`;
      return { ok: true, result: 'recloud: in asked 1 started 1 pending 1' };
    };
    const rr = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...deps, ag: agRc, out: () => {} });
    assert.deepEqual(rr.rows.map(x => x.kind), [want], JSON.stringify(rr.rows));
    clouded.clear(); for (const x of keep) clouded.add(x);
  }
  // play's own first page-in is judged: census=differs there FAILs; a job of the game's own (real answer, tester run IP 12-13) is waited for
  for (const [census, busyFor, want] of [['differs', 0, 'FAIL'], ['equal', 2, 'PASS'], ['equal', 999, 'FAIL']] as const) {
    const keep = [...clouded];
    clouded.clear(); clouded.add('6');
    let asks = 0;
    const agP = async (cmd: string, args?: any): Promise<AgRes> => {
      const o = args?.args?.[0];
      if (o === `recloud:${hx(6)}` && asks++ < busyFor) return { ok: true, result: 'recloud: REFUSED busy with recloud-unit:0x08F300536B484D00' };
      const at = log.length, res = await ag(cmd, args);
      if (o === `recloud-in:${hx(6)}` && log.slice(at).includes('why=clouded-create')) log = log.slice(0, at) + log.slice(at).replace('census=equal', `census=${census}`);
      return res;
    };
    const rr = await cloudedSweep({ world: 'Fake', pageInS: 10, recloudS: 20 }, { ...deps, ag: agP, out: () => {} });
    assert.deepEqual(rr.rows.map(x => x.kind), [want], JSON.stringify(rr.rows));
    clouded.clear(); for (const x of keep) clouded.add(x);
  }
  // the re-cloud page-in asked after play already paged the lot back in (EA RV 12-08 gym, real answer): its own "recloud in"
  // line is judged (PASS); the same answer with the lot still clouded is a refusal (FAIL)
  for (const [stillClouded, want] of [[false, 'PASS'], [true, 'FAIL']] as const) {
    const keep = [...clouded];
    clouded.clear(); clouded.add('1');
    let asks = 0;
    const agPlay = async (cmd: string, args?: any): Promise<AgRes> => {
      if (args?.args?.[0] !== `recloud-in:${hx(1)}` || ++asks === 1) return ag(cmd, args);
      if (stillClouded) clouded.add('1');
      else log += `ts3fixes: recloud in lot=0x${hx(1)} census=equal objects=176/176 same=0 kept=0/0 tokens=0 byref=0 ms=242.8 passes=61 pose=equal state=equal fields=1854
`;
      return { ok: true, result: 'recloud: in asked 1 started 0 pending 1 deferred 0' };
    };
    const rr = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...deps, ag: agPlay, out: () => {} });
    assert.deepEqual(rr.rows.map(x => x.kind), [want], JSON.stringify(rr.rows));
    clouded.clear(); for (const x of keep) clouded.add(x);
  }
  // AW34 (IP Nautical Museum stall): a first refusal read as a lag (rc=-7 census=none, the f == 1 line of CbPageIn) is asked again after the
  // backoff: the retry pages it in (PASS), is refused (pagein-retry-refused: FAIL naming it, no stall), or stays silent (stall after 2 asks)
  for (const [second, want, re, asksWant] of [['ok', 'PASS', /census=equal/, 2], ['retry', 'FAIL', /^page-in pagein-retry-refused lot=0x0000000000000001 why=recloud-in rc=-7 tries=2/, 2],
    ['none', 'FAIL', /^page-in stalled: no pagein line in 30 s \(asked again 2x after rc=-7\); state: clouded=1 .*; last: .*census=none/, 3]] as const) {
    const keep = [...clouded];
    clouded.clear(); clouded.add('1');
    let asks = 0;
    const agLag = async (cmd: string, args?: any): Promise<AgRes> => {
      if (args?.args?.[0] !== `recloud-in:${hx(1)}` || !clouded.has('1')) return ag(cmd, args);
      asks++;
      if (asks === 1) log += `ts3fixes: cloudedborn: pagein lot=0x${hx(1)} why=recloud-in rc=-7 ms=0.4 objects=-1 vanilla=12 worth=0 vanilla-worth=900 census=none\n`;
      else if (second === 'ok') { clouded.delete('1'); log += `ts3fixes: cloudedborn: pagein lot=0x${hx(1)} why=recloud-in rc=0 ms=5.0 passes=1 objects=12 vanilla=12 random=0 worth=900 vanilla-worth=900 census=equal\n`; }
      else if (second === 'retry') log += `ts3fixes: cloudedborn: pagein-retry-refused lot=0x${hx(1)} why=recloud-in rc=-7 tries=2 next-s=9\n`;
      return { ok: true, result: 'recloud: in asked 1 started 1 pending 0 deferred 0' };
    };
    const o: string[] = [];
    const rr = await cloudedSweep({ world: 'Fake', pageInS: 30 }, { ...deps, ag: agLag, out: l => o.push(l) });
    assert.deepEqual(rr.rows.map(x => x.kind), [want], JSON.stringify(rr.rows));
    assert.match(rr.rows[0].detail, re, rr.rows[0].detail);
    assert.equal(asks, asksWant, second);
    assert.ok(o.some(l => l === `sweep 0x${hx(1)}: page-in refused once (rc=-7 census=none), asked again 1/2: recloud: in asked 1 started 1 pending 0 deferred 0`), o.join(' | '));
    clouded.clear(); for (const x of keep) clouded.add(x);
  }
  // AW34: a lot the sliced queue leaves out (save guard) is named in the answer: page-in refused, not a stall
  { const keep = [...clouded];
    clouded.clear(); clouded.add('1');
    const agNq = async (cmd: string, args?: any): Promise<AgRes> => args?.args?.[0] === `recloud-in:${hx(1)}`
      ? { ok: true, result: `recloud: in asked 1 started 0 pending 0 deferred 0 in lot=0x${hx(1)} not queued: save-guard-hold` } : ag(cmd, args);
    const rr = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...deps, ag: agNq, out: () => {} });
    assert.deepEqual(rr.rows.map(x => x.kind), ['FAIL']); assert.match(rr.rows[0].detail, /^page-in refused: .* not queued: save-guard-hold/);
    clouded.clear(); for (const x of keep) clouded.add(x); }
  // AW34: play paged a listed lot in between the listing and the snapshot: its line counts (from before the CbIndex reads)
  { const keep = [...clouded];
    clouded.clear(); clouded.add('6');
    let firstIn = true;
    const agEarly = async (cmd: string, args?: any): Promise<AgRes> => {
      if (args?.args?.[0] === `recloud-in:${hx(6)}` && firstIn) { firstIn = false; return { ok: true, result: 'recloud: in asked 1 started 0 pending 0 deferred 0' }; }   // not clouded: CbIndex < 0, not asked
      if (cmd === 'reflect_call' && args?.path === 'Ts3Fixes.Fixes.CloudedPreloadCheck' && clouded.delete('6'))
        log += `ts3fixes: cloudedborn: pagein lot=0x${hx(6)} why=must-load: visitor rc=0 ms=5.0 passes=1 objects=9 vanilla=9 random=0 worth=1 vanilla-worth=1 census=equal\n`;
      return ag(cmd, args);
    };
    const rr = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...deps, ag: agEarly, out: () => {} });
    assert.deepEqual(rr.rows.map(x => x.kind), ['PASS'], JSON.stringify(rr.rows)); assert.match(rr.rows[0].detail, /first page-in by play/);
    clouded.clear(); for (const x of keep) clouded.add(x); }
  // busy sim (EA fold china-quit-stone 12-10): play paged lot 1 in first, the CbIndex check answers "no reply" then
  // "still pending" before it lands, and alive() is false once: still a PASS, the sweep goes on
  { const keep = [...clouded];
    clouded.clear(); clouded.add('1');
    let asks = 0, late = 0, down = 1;
    const agBusy = async (cmd: string, args?: any): Promise<AgRes> => {
      if (args?.args?.[0] === `recloud-in:${hx(1)}` && ++asks === 2) {
        log += `ts3fixes: recloud in lot=0x${hx(1)} census=equal objects=73/73 same=0 kept=0/0 tokens=0 byref=0 ms=154.2 passes=61 pose=equal state=equal fields=420\n`;
        return { ok: true, result: 'recloud: in asked 1 started 0 pending 1 deferred 0' };
      }
      if (asks === 2 && args?.path === 'Ts3Fixes.Fixes.CbIndex' && late++ < 2) return { ok: false, error: late === 1 ? "no reply to 'reflect_call' (game paused, loading or blocked?)" : 'RPCException: Error: previous request still pending' };
      return ag(cmd, args);
    };
    const rr = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...deps, ag: agBusy, out: () => {}, alive: async () => down-- <= 0 });
    assert.deepEqual(rr.rows.map(x => x.kind), ['PASS'], JSON.stringify(rr.rows)); assert.equal(late, 3);
    clouded.clear(); for (const x of keep) clouded.add(x); }
  // a Sim on the lot twice: by design (not counted as refused) only when unloaddesim reads on and the household walk is complete with a via name; else it stays a transient refusal
  const via = 'house-walk=complete via=Diner:0x00000000000000FF';
  for (const [ud, walk, design] of [[true, via, true], [false, via, false], [null, via, false], [true, 'house-walk=incomplete via=Diner:0x00000000000000FF', false],
    [true, 'house-walk=complete via=-', false], [true, null, false]] as const) {
    const keep = [...clouded];
    clouded.clear(); clouded.add('1');
    const calls: string[] = [];
    const agUd = async (cmd: string, args?: any): Promise<AgRes> => args?.path === 'Ts3Fixes.Fixes.UdOn' ? (ud === null ? { ok: false, error: 'no reply' } : { ok: true, result: ud ? 'True' : 'False' })
      : args?.path === 'Ts3Fixes.Fixes.RcRefersLine' ? (assert.equal(calls.at(-1), 'recloud-poll'), assert.deepEqual(args.args, ['1']), walk === null ? { ok: false, error: 'no reply' } : { ok: true, result: `recloud refers lot=0x${hx(1)} npc=False ${walk}` })
      : args?.args?.[0] === 'recloud-poll' ? { ok: true, result: `recloud: recloud refused lot=0x${pending}: a Sim is on the lot` } : ag(cmd, args);
    const rr = await cloudedSweep({ world: 'Fake', pageInS: 10, onlyLots: [hx(1)] }, { ...deps, ag: async (cmd, args) => { const r = await agUd(cmd, args); calls.push(args?.args?.[0] ?? args?.path ?? cmd); return r; }, out: () => {} });
    assert.deepEqual(rr.rows.map(x => [x.kind, x.refused]), [['SKIP', design ? undefined : 'a Sim is on the lot']], JSON.stringify(rr.rows));
    assert.ok(rr.rows[0].detail.includes(walk ?? 'RcRefersLine failed: "no reply"'), rr.rows[0].detail);
    clouded.clear(); for (const x of keep) clouded.add(x);
  }
  // transient refusal of lot 1: persists = SKIP with the reason counted in the summary; clears on the retry = PASS; a lot after it runs between
  for (const [persist, want] of [[true, 'SKIP'], [false, 'PASS']] as const) {
    const keep = [...clouded];
    clouded.clear(); clouded.add('1'); clouded.add('2');
    let polls = 0;
    const agRf = async (cmd: string, args?: any): Promise<AgRes> => {
      if (args?.args?.[0] === 'recloud-poll' && pending === hx(1) && (persist || ++polls === 1)) return { ok: true, result: `recloud: recloud refused lot=0x${pending}: an object on the lot is in use` };
      return ag(cmd, args);
    };
    const o: string[] = [];
    const rr = await cloudedSweep({ world: 'Fake', pageInS: 10, onlyLots: [hx(1), hx(2)] }, { ...deps, ag: agRf, out: l => o.push(l) });
    assert.deepEqual(rr.rows.map(x => [x.id, x.kind]), [['2', 'FAIL'], ['1', want]], JSON.stringify(rr.rows));   // lot 2 (census differs) FAILs in place; lot 1 comes last
    assert.ok(o.some(l => /retry later: an object on the lot is in use/.test(l)));
    if (persist) { assert.match(rr.result, /SKIP 1 N\/A \d+ not-reached 0 budget ok.* refused: an object on the lot is in use x 1$/); assert.match(rr.rows[1].detail, /refused twice/); }
    else assert.doesNotMatch(rr.result, /refused:/);
    clouded.clear(); for (const x of keep) clouded.add(x);
  }
  assert.match(capNote('ts3fixes: cloudedborn lines capped at 400'), /LinesPerPrefix/);
  assert.equal(capNote('ts3fixes: cloudedhooks lines capped at 400'), '');
  // precheck.ts (docs/400): the sweep states the facts a job's `needs` read, before its first page-in
  { const o: string[] = [], n = clouded.size; await cloudedSweep({ world: 'Fake', budgetS: -1, onlyLots: ['999'] }, { ...deps, out: l => o.push(l) });
    assert.ok(o.includes(`precheck: cloudableLots=${n}`) && o.includes('precheck: listedLotsClouded=0'), o.join(' | ')); }
  // budget: zero budget reaches no lot and says so
  const r2 = await cloudedSweep({ world: 'Fake', budgetS: -1 }, { ...deps, out: () => {} });
  assert.match(r2.result, /not-reached [1-9]\d* budget hit/);
  assert.match(r.result, /budget ok rewound 0 rewind-fails 0 tainted-possible 0 rewind off \(no rewind support in this run\)$/, 'no rewind deps: as before, the note in the summary');

  // ---- rewind isolation (docs/370 §81.2): the same fake world, reset per case; lot 1 raises a script error, 2 and 5 FAIL
  let se = 0, ptext = '', alive = true, snapSet = new Set<string>();
  const reset = () => { clouded.clear(); for (const n of ['1', '2', '3', '4', '5', '6']) clouded.add(n); log = ''; se = 0; alive = true; };
  const ag2 = async (cmd: string, args?: any): Promise<AgRes> => {
    if (args?.args?.[0] === `recloud-in:${hx(1)}` && clouded.has('1')) se++;   // lot 1: a script error at its page-in
    return ag(cmd, args);
  };
  const prog = { read: () => ptext, append: (x: object) => { ptext += JSON.stringify(x) + '\n'; }, reset: () => { ptext = ''; } };
  const mkRw = (rewindCode: () => number, ops: string[]): Rw => ({
    snapshot: async () => { ops.push('snapshot'); snapSet = new Set(clouded); return { code: 0, why: [] }; },
    rewind: async () => { ops.push('rewind'); const c = rewindCode(); if (!c) { clouded.clear(); for (const x of snapSet) clouded.add(x); } return { code: c, why: c ? ['test refusal'] : [] }; },
    quit: async () => { ops.push('quit'); } });
  const sw = { patches: { a: true }, native: { b: 1 } };
  const base2: Deps = { ...deps, ag: ag2, out: () => {}, scriptErrors: () => se, progress: prog, switches: async () => sw, alive: async () => alive };
  const flagsOf = (rr: { rows: LotResult[] }, id: string) => rr.rows.find(x => x.id === id)!.flags.join(',');
  // A: rewind on: lots 1 (script error), 2, 5 are dirty and rewound; 3 / 4 / 6 untouched; 6 still clouded (the rewinds put it back)
  reset(); let ops: string[] = [];
  const ra = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...base2, rewind: () => mkRw(() => 0, ops) });
  assert.deepEqual(Object.fromEntries(ra.rows.map(x => [x.id, x.kind])), { 1: 'FAIL', 2: 'FAIL', 3: 'SKIP', 4: 'SKIP', 5: 'FAIL', 6: 'PASS' });
  assert.match(ra.rows[0].detail, /script errors \+1/);
  assert.equal(flagsOf(ra, '1'), 'rewound'); assert.equal(flagsOf(ra, '2'), 'rewound'); assert.equal(flagsOf(ra, '3'), '');
  assert.deepEqual(ops, ['snapshot', 'rewind', 'rewind', 'rewind', 'quit']);
  assert.match(ra.result, /rewound 3 rewind-fails 0 tainted-possible 0 rewind on$/);
  assert.ok(sweepState(ptext).ended && !resumeDue(sweepState(ptext)));
  // A2: rewindEvery 1: every clean lot rewinds too
  reset(); ops = [];
  await cloudedSweep({ world: 'Fake', pageInS: 10, rewindEvery: 1 }, { ...base2, rewind: () => mkRw(() => 0, ops) });
  assert.equal(ops.filter(o => o === 'rewind').length, 6);
  // A3: switches read back different after the rewind = a failed rewind
  reset(); ops = []; let swN = 0;
  const ra3 = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...base2, switches: async () => (swN++ ? { patches: { a: false }, native: { b: 1 } } : sw), rewind: () => mkRw(() => 0, ops), reload: async () => '' });
  assert.match(flagsOf(ra3, '1'), /rewind switches differ after the rewind: a true -> false/);
  // B: every rewind fails: first -> in-session reload + new snapshot; second -> rewind off, later lots tainted-possible
  reset(); ops = []; let reloads = 0;
  const rb = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...base2, rewind: () => mkRw(() => 3, ops), reload: async () => { reloads++; return ''; } });
  assert.equal(reloads, 1); assert.deepEqual(ops, ['snapshot', 'rewind', 'quit', 'snapshot', 'rewind', 'quit']);
  assert.match(flagsOf(rb, '2'), /^rewind failed: test refusal/);
  assert.equal(flagsOf(rb, '3'), 'tainted-possible'); assert.equal(flagsOf(rb, '6'), 'tainted-possible');
  assert.match(rb.result, /rewind-fails 2 tainted-possible 4 rewind off \(2 rewind failures in this sweep\)$/);
  // C: a failed rewind without an in-session reload stops the sweep; the resume job goes on at the next lot
  reset(); ops = [];
  const rc = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...base2, rewind: () => mkRw(() => 2, ops) });
  assert.equal(rc.rows.length, 1); assert.match(rc.result, /not-reached 5 budget ok .*stopped: fresh load needed after lot 0x0000000000000001/);
  assert.ok(resumeDue(sweepState(ptext)) && sweepState(ptext).resume);
  reset();
  const rc2 = await cloudedSweep({ world: 'Fake', pageInS: 10, resume: true }, { ...base2, rewind: () => mkRw(() => 0, []) });
  assert.deepEqual(rc2.rows.map(x => x.id), ['2', '3', '4', '5', '6']);
  assert.match(flagsOf(rc2, '3'), /^resumed after a failed rewind$/); assert.match(flagsOf(rc2, '2'), /resumed after a failed rewind,rewound/);
  assert.ok(sweepState(ptext).ended);
  // D: crash in lot 5 (game gone): the lot stays open; the resume job records it FAIL [crash] and runs only lot 6
  reset();
  const ag3 = async (cmd: string, args?: any) => { if (args?.args?.[0] === `recloud-in:${hx(5)}`) alive = false; return ag2(cmd, args); };
  const rd = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...base2, ag: ag3 });
  assert.deepEqual(rd.rows.map(x => x.id), ['1', '2', '3', '4']); assert.match(rd.result, /stopped: game not answering in lot 0x0000000000000005/);
  assert.equal(sweepState(ptext).open, hx(5)); assert.ok(resumeDue(sweepState(ptext)));
  reset();
  const rd2 = await cloudedSweep({ world: 'Fake', pageInS: 10, resume: true }, base2);
  assert.deepEqual(rd2.rows.map(x => [x.id, x.kind, x.flags.join(',')]), [['5', 'FAIL', 'crash'], ['6', 'PASS', 'resumed after crash']]);
  assert.match(rd2.result, /lots 2 PASS 1 FAIL 1 SKIP 0 N\/A \d+ not-reached 0 budget ok rewound 0 rewind-fails 0 tainted-possible 0 rewind off \(no rewind support in this run\)$/);
  // E: no rewind session (Bin state not player-rewind): the reason is in the summary, nothing rewound
  reset();
  const re = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...base2, rewind: () => 'Bin state is not apex-rewind' });
  assert.match(re.result, /rewound 0 .* rewind off \(Bin state is not apex-rewind\)$/);
  assert.deepEqual(re.rows.map(x => x.kind), ['FAIL', 'FAIL', 'SKIP', 'SKIP', 'FAIL', 'PASS']);
  // progress parser: a half-written last line (crash mid-write) is skipped
  const st = sweepState('{"t":"begin"}\n{"t":"start","hex":"A"}\n{"t":"done","hex":"A","kind":"PASS"}\n{"t":"rwfail"}\n{"t":"start","hex":"B"}\n{"t":"do');
  assert.deepEqual([st.begun, [...st.done], st.open, st.rwFails, st.ended], [true, ['A'], 'B', 1, false]);
  assert.ok(!resumeDue(sweepState('')), 'no progress: no resume');
  // verdict table keeps the flags
  assert.deepEqual(sweepRows('sweep 0x00000000000000FF: FAIL [rewound] census=differs'), ['0x00000000000000FF FAIL [rewound] census=differs']);
  // stuck-Sim check (row 23)
  const sm = (id: string, lot: string, x: number, i: string | null, x2: Partial<SimRow> = {}): SimRow => ({ id, lot, x, z: 0, interaction: i, routing: false, active_household: false, ...x2 });
  const bef = [sm('a', 'L', 1, 'Go Home'), sm('h', 'L', 1, 'Go Home', { active_household: true }), sm('u', 'L', 1, 'Go Home', { active_household: undefined }), sm('s', 'L', 1, 'Sleep'), sm('m', 'L', 1, 'Chat'), sm('o', 'Other', 1, 'Chat')];
  const aft = [sm('a', 'L', 1, 'Go Home'), sm('h', 'L', 1, 'Go Home', { active_household: true }), sm('u', 'L', 1, 'Go Home', { active_household: undefined }), sm('s', 'L', 1, 'Sleep'), sm('m', 'L', 2, 'Chat'), sm('o', 'Other', 5, 'Chat')];
  assert.deepEqual(stuckSims(bef, aft, 'L'), { na: false, stuck: ['a on "Go Home"'] });   // household, unknown scope, sleeper, mover: not judged
  assert.equal(stuckSims(bef, bef, 'L').na, true);   // nothing moved anywhere: paused, N/A
  assert.deepEqual(stuckSims([sm('q', 'L', 1, null, { queue: 2 }), sm('o', 'Other', 1, 'Chat')], [sm('q', 'L', 1, null, { queue: 2 }), sm('o', 'Other', 2, 'Chat')], 'L').stuck, ['q on "idle with queue 2"']);
  // sweep: lot 1 has a stuck Sim, the rest of the world moves
  reset(); let tick = 0;
  const agS = async (cmd: string, args?: any): Promise<AgRes> => cmd === 'sims_activity'
    ? { ok: true, result: [sm('a', 'Lot1', 1, 'Go Home'), sm('o', 'Other', ++tick, 'Chat')] } : ag(cmd, args);
  const lots1 = lotsW.map(l => ({ ...l, name: 'Lot' + l.id }));
  const agL = async (cmd: string, args?: any): Promise<AgRes> => cmd === 'list_lots' ? { ok: true, result: lots1 } : agS(cmd, args);
  const rS = await cloudedSweep({ world: 'Fake', pageInS: 10, simCheck: true }, { ...deps, ag: agL, out: () => {} });
  assert.equal(rS.rows.find(x => x.id === '1')!.kind, 'FAIL'); assert.match(rS.rows.find(x => x.id === '1')!.detail, /stuck Sims on the lot/);
  assert.equal(rS.rows.find(x => x.id === '3')!.kind, 'SKIP');
  reset();
  const rS2 = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...deps, ag: agL, out: () => {} });
  assert.equal(rS2.rows.find(x => x.id === '1')!.kind, 'PASS');   // off by default
  // hhAway (sweep-hhaway.ts): lot_info centres 1000 m apart, the household at 0; it is moved (setup_sims) and read back before a lot runs; minEqual too high = hollow
  reset();
  const hh = { x: 0, z: 0 }, moves: any[] = [], cams: any[] = [], outH: string[] = [];
  const agH = async (cmd: string, args?: any): Promise<AgRes> => {
    if (cmd === 'lot_info') return { ok: true, result: { lot: { id: args.lot, name: 'Lot' + args.lot, centre: { z: 0, y: 0, x: Number(args.lot) * 1000 } } } };   // key order does not matter
    if (cmd === 'household_where') return { ok: true, result: { members: [{ in_world: true, position: { x: hh.x, y: 0, z: hh.z }, id: '77' }], household: 'H' } };
    if (cmd === 'camera') { cams.push(args); return { ok: true, result: {} }; }
    if (cmd === 'setup_sims') { moves.push(args); hh.x = args.x; hh.z = args.z; return { ok: true, result: { sims: ['moved'] } }; }
    return agL(cmd, args);
  };
  const rH = await cloudedSweep({ world: 'Fake', pageInS: 10, hhAway: true, minEqual: 99, maxLots: 1 }, { ...deps, ag: agH, out: l => outH.push(l) });
  assert.ok(moves.length >= 1 && moves.every(m => m.autonomy === false && m.sims[0] === '77'), JSON.stringify(moves));
  assert.ok(outH.some(l => /^sweep hhAway: household moved to lot \d+ \(group 1\/\d+, \d+ lots\), 1 member\(s\) > 334 m from each$/.test(l)), outH.join(' | '));
  assert.ok(cams.length === moves.length && cams.every(c => /^Lot\d+$/.test(c.lot)), JSON.stringify(cams));   // camera follows every household move
  assert.ok(outH.some(l => NEED_RE.test(l)), outH.join(' | '));
  assert.ok(!rH.ok && /^hollow: \d+ lot\(s\) re-cloud census=equal, 99 required/.test(rH.error!), String(rH.error));
  reset();
  const rH2 = await cloudedSweep({ world: 'Fake', pageInS: 10, hhAway: true, minEqual: 1 }, { ...deps, ag: agH, out: () => {} }); assert.ok(rH2.ok, String(rH2.error) + rH2.result);   // floor met: PASS
  console.log('clouded-sweep selftest: PASS');
}

if (process.argv.includes('--self-test') && import.meta.main) await selfTest();   // also imported by repro.ts / verdict.ts
// mutants for gate-check --run-mutants (check: its --self-test)
// mutant: ["early lot keeps a stale in line","log.slice(out < 0 ? 0 : out).split","log.split"]
// mutant: ["early lot reads the first in line",".findLast(l => (l.includes(`cloudedborn",".find(l => (l.includes(`cloudedborn"]
// mutant: ["early lot reads a lag line","hex} `) && !pageInLag(l)) || l.includes(`recloud in","hex} `)) || l.includes(`recloud in"]
// mutant: ["lot id rounded","BigInt(id).toString(16)","Number(id).toString(16)"]
// mutant: ["late page-in read as a result","l.includes(`cloudedborn: pagein lot=0x${hex} `) && !pageInLag(l)","l.includes(`cloudedborn: pagein lot=0x${hex} `)"]
// mutant: ["pose differs passes","/census=equal/.test(l) && /pose=equal/.test(l) && !BAD_RE.test(l)","/census=equal/.test(l)"]
// mutant: ["state differs passes"," && !/state=differs/.test(l.replace(STEREO_STATE, ''))",""]
// mutant: ["stereo station fails","l.replace(STEREO_STATE, '')","l"]
// mutant: ["page-in error code passes","/ rc=0 /.test(l) && /census=equal\\b/.test(l)","/census=equal\\b/.test(l)"]
// mutant: ["page-in census passes","/ rc=0 /.test(l) && /census=equal\\b/.test(l)","/ rc=0 /.test(l)"]
// mutant: ["permanent refusal retried","!refusedSkip(t) && /^recloud: recloud refused","/^recloud: recloud refused"]
// mutant: ["incomplete household walk by design","w.ok && houseWalkHolds(text(w)) && await desimOn()","await desimOn()"]
// mutant: ["ended sweep resumes","s.begun && !s.ended","s.begun"]
// mutant: ["retry refusal ignored","?? recloudInLine(log, hex) ?? pageInRetryRefused(log, hex)","?? recloudInLine(log, hex)"]
// mutant: ["lag never asked again","if (reAsks < REASKS && pageInLagLine(log, hex)) {","if (false) {"]
// mutant: ["lag asked without end","if (reAsks < REASKS && pageInLagLine(log, hex)) {","if (pageInLagLine(log, hex)) {"]
