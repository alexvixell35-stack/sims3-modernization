// Per-world clouded sweep (docs/370 §77): one born-clouded world load, then every clouded lot in turn, in one session.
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
// Rewind isolation (docs/370 §77.2, Rodney 12-05: an error on one lot must not taint later lots): with a rewind session (Bin state
//   player-rewind or apex-rewind, ts3native [Rewind] Park/Offline on) a snapshot is taken after the born-clouded load; a dirty lot (FAIL,
//   script errors rose) is rewound to it and verified (code 0, switches read back equal) before the next lot; rewindEvery N also
//   rewinds after N clean lots (default off). A failed rewind: fresh load of the world (args.reload steps in-session, else the queue's
//   resume job) and the next lot; a second failure in the job: no more rewinds, later lots [tainted-possible]. No session: as before.
// Crash-safe progress (deps.progress, one JSON line per event): a resume job (args.resume, queue.ts <id>-resumeN) skips the lots done
//   and records the lot the game ended in as FAIL [crash]; its lots carry [resumed after crash] / [resumed after a failed rewind].
import assert from 'node:assert/strict';
import { switchDiff } from './queue-rewind.ts';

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
export type SweepArgs = { world?: string; pageInS?: number; recloudS?: number; budgetS?: number; pollS?: number; maxLots?: number; laneSteps?: LaneStep[]; rewindEvery?: number; resume?: boolean; reload?: any[] };
export type LotResult = { id: string; hex: string; kind: 'PASS' | 'FAIL' | 'SKIP'; detail: string; na: number; flags: string[] };

const CHECK = 'Ts3Fixes.Fixes.CloudedBornCheck';
export const hexOf = (id: string) => BigInt(id).toString(16).toUpperCase().padStart(16, '0');
// failure words on a log line that names the lot ("differs 0" / "unresolved 0" are fine)
export const BAD_RE = /census=differs|cloudedborn: differs lot=|\bFAIL\b|Dangling=|\bnulled=[1-9]|problem: |unresolved=[1-9]|walk-incomplete|\bthrew\b|pose=differs/;
export const pageInLine = (log: string, hex: string) => log.split(/\r?\n/).find(l => l.includes(`cloudedborn: pagein lot=0x${hex} `));
export const recloudInLine = (log: string, hex: string) => log.split(/\r?\n/).find(l => l.includes(`recloud in lot=0x${hex} `));
export const badLines = (log: string, hex: string) => log.split(/\r?\n/).filter(l => l.includes(`0x${hex}`) && BAD_RE.test(l));
// "recloud in" PASS: census and pose equal, nothing nulled / dangling / unresolved / incomplete / no problem
export const recloudInOk = (l: string) => /census=equal/.test(l) && /pose=equal/.test(l) && !BAD_RE.test(l);
export const pageInOk = (l: string) => / rc=0 /.test(l) && /census=equal\b/.test(l);
export const fill = (v: any, id: string, hex: string): any => typeof v === 'string' ? v.replaceAll('{lot}', id).replaceAll('{hex}', hex)
  : Array.isArray(v) ? v.map(x => fill(x, id, hex)) : v && typeof v === 'object' ? Object.fromEntries(Object.entries(v).map(([k, x]) => [k, fill(x, id, hex)])) : v;
const text = (r: AgRes) => typeof r.result === 'string' ? r.result : JSON.stringify(r.result ?? r.error ?? '');
const one = (s: string, n = 220) => s.replace(/\s+/g, ' ').slice(0, n);

export function summary(world: string, rows: LotResult[], notReached: number, x: { budgetHit?: boolean; rewound?: number; rwFails?: number; tainted?: number; rewind?: string; stopped?: string } = {}): string {
  const c = (k: string) => rows.filter(r => r.kind === k).length, na = rows.reduce((a, r) => a + r.na, 0);
  const rw = x.rewind === undefined ? '' : ` rewound ${x.rewound ?? 0} rewind-fails ${x.rwFails ?? 0} tainted-possible ${x.tainted ?? 0} rewind ${x.rewind}`;
  return `summary: clouded-sweep ${world}: lots ${rows.length + notReached} PASS ${c('PASS')} FAIL ${c('FAIL')} SKIP ${c('SKIP')} N/A ${na} not-reached ${notReached} budget ${x.budgetHit ?? notReached ? 'hit' : 'ok'}${rw}${x.stopped ? ` stopped: ${x.stopped}` : ''}`;
}
// per-lot table from a job log (verdict.ts): the result lines, in order (flags such as [rewound] follow the kind)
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

export async function cloudedSweep(a: SweepArgs, d: Deps): Promise<{ ok: boolean; result: string; rows: LotResult[] }> {
  const world = a.world ?? '?', pageInMs = (a.pageInS ?? 120) * 1000, recloudMs = (a.recloudS ?? 120) * 1000, budgetMs = (a.budgetS ?? 2700) * 1000;
  const poll = (a.pollS ?? 2) * 1000, t0 = d.now(), call = (op: string) => d.ag('reflect_call', { path: CHECK, args: [op] });
  const pg = d.progress, prev = a.resume && pg ? sweepState(pg.read()) : null;
  if (!a.resume) pg?.reset();
  pg?.append({ t: 'begin', world, resume: !!a.resume });
  // lots and households (ids as decimal strings: JSON numbers lose 64-bit ids)
  const lots = await d.ag('list_lots');
  if (!lots.ok || !Array.isArray(lots.result)) return { ok: false, result: `clouded-sweep: REFUSED list_lots failed: ${one(text(lots))}`, rows: [] };
  const act = await d.ag('reflect_get', { path: 'Sims3.Gameplay.CAS.Household.ActiveHousehold.Name' });
  const activeHh = act.ok && typeof act.result === 'string' ? act.result : null;   // null = unknown: every household lot counts as household
  const clouded: { id: string; hh?: string }[] = [];
  for (const l of lots.result) {
    const r = await d.ag('reflect_call', { path: 'Ts3Fixes.Fixes.CbIndex', args: [String(l.id)] });
    if (r.ok && Number(r.result) >= 0) clouded.push({ id: String(l.id), hh: l.household });
  }
  clouded.sort((x, y) => (BigInt(x.id) < BigInt(y.id) ? -1 : 1));
  // resume (the job after a crash or a failed rewind, on a fresh load): lots the earlier job finished and the one it crashed in are not run again
  const seen = (id: string) => !!prev && (prev.done.has(hexOf(id)) || prev.open === hexOf(id));
  const todo = clouded.filter(l => !seen(l.id)).slice(0, a.maxLots ?? clouded.length);
  const resumed = !prev ? '' : prev.open ? 'resumed after crash' : `resumed after ${prev.resume ? 'a failed rewind' : 'a stop'}`;
  d.out(`sweep ${world}: ${lots.result.length} lots, ${clouded.length} clouded at start${prev ? `, ${clouded.length - todo.length} done before (${resumed})` : ''}${todo.length < clouded.length && !prev ? `, first ${todo.length} swept (maxLots)` : ''}, active household ${activeHh ?? 'unknown'}`);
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
  // rewind isolation (docs/370 §77.2): snapshot after the born-clouded load; a dirty lot (FAIL, script errors) is rewound before the next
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
  const scriptErrs = () => d.scriptErrors?.() ?? 0;
  let i = 0;
  for (const lot of todo) {
    i++;
    if (d.now() - t0 > budgetMs) break;
    const hex = hexOf(lot.id), from = d.logEnd(), fails: string[] = [], se0 = scriptErrs();
    let na = 0;
    d.out(`sweep lot ${i}/${todo.length} 0x${hex} start`);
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
    const runLot = async (): Promise<LotResult> => {
      if (lot.hh && (activeHh === null || lot.hh === activeHh)) return mk('SKIP', `household lot (${lot.hh}${activeHh === null ? ', active household unknown' : ''}): held, never re-clouded`);
      await lane('clouded');
      // 1 page in (born census against the world file)
      const pi = await call(`recloud-in:${hex}`);
      if (!pi.ok || !/started 1/.test(text(pi))) {
        const hh = d.logSince(from).includes(`household-born lot=0x${hex}`);
        const still = await d.ag('reflect_call', { path: 'Ts3Fixes.Fixes.CbIndex', args: [lot.id] });
        if (hh) return mk('SKIP', 'household-born: held, never re-clouded');
        if (still.ok && Number(still.result) < 0) return mk('SKIP', 'paged in before its turn (fill, move-in or a reader)');
        return mk('FAIL', `page-in refused: ${one(text(pi))}`);
      }
      const l1 = await waitLine(from, log => pageInLine(log, hex), pageInMs);
      if (!l1) return mk('FAIL', `page-in stalled: no pagein line in ${pageInMs / 1000} s`);
      if (!pageInOk(l1)) return mk('FAIL', `page-in ${one(l1.slice(l1.indexOf('pagein')), 300)}`);
      await lane('in');
      // 2 re-cloud
      const b = await call(`recloud:${hex}`);
      if (!b.ok || !/recloud: begun/.test(text(b))) return mk('FAIL', `re-cloud not begun: ${one(text(b))}`);
      let ans = '';
      const tEnd = d.now() + recloudMs;
      for (;;) { const p = await call('recloud-poll'); ans = text(p); if (p.ok && !/^recloud: running/.test(ans)) break; if (d.now() > tEnd) { ans = ''; break; } await d.sleep(poll); }
      if (!ans) return mk('FAIL', `re-cloud stalled: still running after ${recloudMs / 1000} s`);
      if (/^recloud: REFUSED/.test(ans)) return mk('SKIP', `re-cloud refused (RecloudDecide): ${one(ans.slice(17))}`);
      if (!/^recloud: recloud out lot=/.test(ans)) return mk('FAIL', `re-cloud: ${one(ans, 300)}`);
      await lane('out');
      // 3 back in: census at re-cloud against now
      const from2 = d.logEnd(), pi2 = await call(`recloud-in:${hex}`);
      if (!pi2.ok || !/started 1/.test(text(pi2))) return mk('FAIL', `re-cloud page-in refused: ${one(text(pi2))}`);
      const l2 = await waitLine(from2, log => recloudInLine(log, hex), pageInMs);
      if (!l2) return mk('FAIL', `re-cloud page-in stalled: no "recloud in" line in ${pageInMs / 1000} s`);
      if (!recloudInOk(l2)) return mk('FAIL', one(l2.slice(l2.indexOf('recloud in')), 400));
      await lane('back');
      return mk('PASS', one(l2.slice(l2.indexOf('census=')), 160));
    };
    const r = await runLot();
    // a FAIL with the game gone is a crash: the lot stays open in the progress file, the resume job records it (FAIL crash)
    if (r.kind === 'FAIL' && d.alive && !await d.alive()) { stopped = `game not answering in lot 0x${hex} (crash?)`; d.out(`sweep 0x${hex}: ${stopped}: left open for the resume job`); break; }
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
  if (rw) await (rw as Rw).quit();
  const notReached = todo.length - rows.filter(r => !r.flags.includes('crash')).length;
  const s = summary(world, rows, Math.max(0, notReached), { budgetHit: !stopped && notReached > 0, rewound, rwFails, tainted, rewind: rwNote || 'off', stopped });
  if (!stopped) pg?.append({ t: 'end' });
  d.out(s);
  return { ok: true, result: `clouded-sweep: ${s.slice(9)}`, rows };
}

// ---- self-test: fake agent + fake log, no game
async function selfTest() {
  assert.equal(hexOf('255'), '00000000000000FF');
  assert.equal(hexOf('12566732157936628144'), 'AE660050F54A71B0');   // 64-bit exact (a Number would round it)
  // regexes on real line shapes (CloudedBorn.cs CbFinish, CloudedRecloud.cs RcFinish)
  const pin = '12:00:01 cloudedborn: pagein lot=0x00000000000000FF why=recloud-in rc=0 ms=12.5 passes=2 objects=40 vanilla=40 random=0 worth=100 vanilla-worth=100 census=equal';
  assert.ok(pageInOk(pin) && pageInLine(pin, '00000000000000FF') === pin);
  assert.ok(!pageInOk(pin.replace('census=equal', 'census=differs')) && !pageInOk(pin.replace('rc=0', 'rc=-7')));
  const rin = 'recloud in lot=0x00000000000000FF census=equal objects=40/40 same=1 kept=2/2 tokens=3 byref=0 ms=9.0 passes=1 pose=equal';
  assert.ok(recloudInOk(rin));
  for (const bad of [rin.replace('census=equal', 'census=differs'), rin.replace('pose=equal', 'pose=differs'), rin + ' nulled=1 repaired=0 [x]', rin + ' Dangling=2', rin + ' walk-incomplete', rin + ' unresolved=1 first x', rin + ' problem: page-in rc -3'])
    assert.ok(!recloudInOk(bad), bad);
  assert.ok(recloudInOk(rin + ' differs 0 unresolved=0'));
  assert.deepEqual(badLines('clouded-ids: lot=0x00000000000000FF differs 0\ncloudedborn: differs lot=0x00000000000000FF rc=0', '00000000000000FF').length, 1);
  assert.deepEqual(fill({ a: ['x{hex}', 'y{lot}'], n: 3 }, '255', '00000000000000FF'), { a: ['x00000000000000FF', 'y255'], n: 3 });
  assert.deepEqual(sweepRows('09:00:00 sweep 0x00000000000000FF: PASS census=equal\n09:00:01 sweep lot 2/2 0x0000000000000100 start\n09:00:02 sweep 0x0000000000000100: FAIL page-in stalled'),
    ['0x00000000000000FF PASS census=equal', '0x0000000000000100 FAIL page-in stalled']);
  // the summary line must be kept by queue.ts verdicts() (^summary:) and a lot FAIL line must be a fail line (isFail shape)
  assert.match(summary('Sunset Valley', [], 0), /^summary: clouded-sweep Sunset Valley: lots 0 PASS 0 FAIL 0 SKIP 0 N\/A 0 not-reached 0 budget ok$/);
  assert.match('sweep 0x00000000000000FF: FAIL x', /^[\w.\- ]+: (FAIL|UNKNOWN)\b/);

  // fake world: lot 1 passes, 2 fails census at re-cloud page-in, 3 household, 4 RecloudDecide refuses, 5 stalls page-in,
  // 6 paged in before its turn, 7 not clouded (not swept); lane step gated off (N/A) and one gated on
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
    if (op.startsWith('recloud-in:')) {
      const id = String(Number(BigInt('0x' + op.slice(11))));
      if (id === '6') { clouded.delete('6'); return { ok: true, result: 'recloud: in asked 1 started 0 pending 0' }; }
      if (id === '5') return { ok: true, result: 'recloud: in asked 1 started 1 pending 0' };   // never logs: stall
      const h = hx(Number(id));
      if (clouded.has(id)) { clouded.delete(id); log += `cloudedborn: pagein lot=0x${h} why=recloud-in rc=0 ms=5.0 passes=1 objects=9 vanilla=9 random=0 worth=1 vanilla-worth=1 census=equal\n`; }
      else log += `recloud in lot=0x${h} census=${id === '2' ? 'differs' : 'equal'} objects=9/9 same=1 kept=0/0 tokens=0 byref=0 ms=3.0 passes=1 pose=equal\n`;
      return { ok: true, result: 'recloud: in asked 1 started 1 pending 0' };
    }
    if (op.startsWith('recloud:')) { pending = op.slice(8); return { ok: true, result: 'recloud: begun ' + op }; }
    if (op === 'recloud-poll') {
      const id = Number(BigInt('0x' + pending));
      return { ok: true, result: id === 4 ? 'recloud: REFUSED pinned: rabbit hole' : `recloud: recloud out lot=0x${pending} objects=9 census=0x1 same=1 kept=0 (detached 0, layout 0) destroyed=9 gone=0 left=0 tokens 0` };
    }
    return { ok: false, error: 'unknown ' + cmd };
  };
  const deps: Deps = { ag, out: l => out.push(l), logEnd: () => log.length, logSince: f => log.slice(f), sleep: async ms => { clock += ms; }, now: () => clock };
  const lane: LaneStep[] = [{ name: 'off', gate: { cmd: 'lane_off', mustMatch: '^on$' }, cmd: 'lane_check', args: { lot: '{lot}' } },
    { name: 'catchup', at: 'back', gate: { cmd: 'lane_on', mustMatch: '^on$' }, cmd: 'lane_check', args: { lot: '{lot}' }, mustMatch: 'alarms ok' }];
  const r = await cloudedSweep({ world: 'Fake', pageInS: 10, laneSteps: lane }, deps);
  const k = Object.fromEntries(r.rows.map(x => [x.id, x.kind]));
  assert.deepEqual(k, { 1: 'PASS', 2: 'FAIL', 3: 'SKIP', 4: 'SKIP', 5: 'FAIL', 6: 'SKIP' }, JSON.stringify(r.rows));
  assert.match(r.rows.find(x => x.id === '5')!.detail, /page-in stalled/);
  assert.match(r.rows.find(x => x.id === '6')!.detail, /before its turn/);
  assert.match(r.rows.find(x => x.id === '4')!.detail, /rabbit hole/);
  assert.equal(r.rows.find(x => x.id === '1')!.na, 1);              // gate off = N/A, never FAIL
  assert.match(r.result, /lots 6 PASS 1 FAIL 2 SKIP 3 N\/A \d+ not-reached 0 budget ok/);
  assert.ok(out.indexOf(`sweep lot 1/6 0x${hx(1)} start`) < out.findIndex(l => l.startsWith(`sweep 0x${hx(1)}: PASS`)));   // start line before the result
  // budget: zero budget reaches no lot and says so
  const r2 = await cloudedSweep({ world: 'Fake', budgetS: -1 }, { ...deps, out: () => {} });
  assert.match(r2.result, /not-reached [1-9]\d* budget hit/);
  assert.match(r.result, /budget ok rewound 0 rewind-fails 0 tainted-possible 0 rewind off \(no rewind support in this run\)$/, 'no rewind deps: as before, the note in the summary');

  // ---- rewind isolation (docs/370 §77.2): the same fake world, reset per case; lot 1 raises a script error, 2 and 5 FAIL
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
  assert.deepEqual(Object.fromEntries(ra.rows.map(x => [x.id, x.kind])), { 1: 'FAIL', 2: 'FAIL', 3: 'SKIP', 4: 'SKIP', 5: 'FAIL', 6: 'SKIP' });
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
  assert.deepEqual(rd2.rows.map(x => [x.id, x.kind, x.flags.join(',')]), [['5', 'FAIL', 'crash'], ['6', 'SKIP', 'resumed after crash']]);
  assert.match(rd2.result, /lots 2 PASS 0 FAIL 1 SKIP 1 N\/A \d+ not-reached 0 budget ok rewound 0 rewind-fails 0 tainted-possible 0 rewind off \(no rewind support in this run\)$/);
  // E: no rewind session (Bin state not player-rewind): the reason is in the summary, nothing rewound
  reset();
  const re = await cloudedSweep({ world: 'Fake', pageInS: 10 }, { ...base2, rewind: () => 'Bin state is not apex-rewind' });
  assert.match(re.result, /rewound 0 .* rewind off \(Bin state is not apex-rewind\)$/);
  assert.deepEqual(re.rows.map(x => x.kind), ['FAIL', 'FAIL', 'SKIP', 'SKIP', 'FAIL', 'SKIP']);
  // progress parser: a half-written last line (crash mid-write) is skipped
  const st = sweepState('{"t":"begin"}\n{"t":"start","hex":"A"}\n{"t":"done","hex":"A","kind":"PASS"}\n{"t":"rwfail"}\n{"t":"start","hex":"B"}\n{"t":"do');
  assert.deepEqual([st.begun, [...st.done], st.open, st.rwFails, st.ended], [true, ['A'], 'B', 1, false]);
  assert.ok(!resumeDue(sweepState('')), 'no progress: no resume');
  // verdict table keeps the flags
  assert.deepEqual(sweepRows('sweep 0x00000000000000FF: FAIL [rewound] census=differs'), ['0x00000000000000FF FAIL [rewound] census=differs']);
  console.log('clouded-sweep selftest: PASS');
}

if (process.argv.includes('--self-test') && import.meta.main) await selfTest();   // also imported by repro.ts / verdict.ts
