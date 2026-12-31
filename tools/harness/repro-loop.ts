// Repro loops with a fixed-count stop rule (docs/168 §6): a repros.json entry may carry
//   loop: { steps: [...], arms: ["off","on","on","off"], until: {perArm: N} | {events: N}, maxMinutes? }
// beside (or instead of) its explicit steps. profile-world.ts runs the plain steps first, then the loop body once per arm, the
// arms list over and over (one pass of the list = one ABBA cycle), and ends the profile window early once the rule holds.
// - In loop step args the string "$on" becomes true on an "on" firing and false on an "off" one (e.g. a patches switch).
//   Only there: a plain step has no arm, so "$on" elsewhere is refused (ignoredKeys); write true or false, one set of steps per arm.
// - Every loop step's note becomes "<note or cmd> <arm> #<firing>" (e.g. "arm off #1", "fire off #1"), the form the
//   hand-written ABBA repros use; the hitch reports label repro windows by that arm (worst-hitches.ts runContext).
// - Events: a step with count: {counter: name} adds the rise of that ts3fixes counter (agent `patches`, read just before the
//   step and after its waitS); count: {result: field} adds that numeric field of the step's answer (a list field: its length). A body with no counted
//   step counts 1 event per firing.
// - The rule is checked only at the end of a whole arms cycle (arms stay balanced) and only against the fixed N written in
//   the repro before the run: never against a p-value or interval (no optional stopping; docs/168 §6).
// - maxMinutes (default: the profile's --minutes) caps the loop; reaching it ends the window too, with "rule not met".
// - until.minFirings (docs/168 §7): the rule also needs >= that many firings of every arm in loop.arms, so a counted rule
//   (instances per firing) cannot end an A/B at 2-4 firings per arm. A queue job overrides until / maxMinutes for its run with
//   run.profile.loopRule {until?, maxMinutes?} (profile-world --loop-rule): A/B queues long, correctness queues on the repro's own.
// Setup steps (docs/168 §7): a step with setup: true (default isSetup(): arm switches patches / native_set, strand_*,
//   spawn_sims, set_speed, unless the note starts with "fire") prepares a firing; its cost is not the fix's. profile-world logs
//   it as "repro <id> step <cmd> [note] (setup): ..." and runStep logs the end of its wait; hitch-ab.ts --scenario and
//   freeze-report.ts --repro-causes move the step start .. wait end out of the arm into "<arm> setup" rows. Mark every loop
//   step explicitly in repros.json when the default is wrong (build_mode on, crowd placement and returns: true; a churn step
//   that is the workload: false).
// Adaptive waits (docs/170 §3), per step, plain or loop: instead of a fixed waitS a step may carry
//   waitUntil: <cond> | [<cond>, ...] (all must hold) | {on: ..., off: ...} (picked by the arm in the step note, "fire off #3")
//   <cond> = {counter: name | [names], rises?: n, of?: name, slack?: n}  ts3fixes counters (agent `patches`, summed when a list)
//            rose >= n (default 1) since just before the step; with `of`: also rose >= rise(of) - slack and rise(of) > 0
//            (a sliced pass done: run caught up with queued)
//          | {quiet: ms, iterMs?: 100}  no sim iteration >= iterMs for ms: back-to-back agent `ping`s (the mailbox answers once per
//            sim tick, so a ping's round trip spans the iteration in progress); counted from the step's return, so set minS
//            past any alarm delay (1 sim-minute ~ 1 s at normal [inferred])
//          | {taskDone: name}  the stutter profiler's task records (io.taskDone; not wired in profile-world yet)
//          | {simMinutes: n}  agent `time` minutes_total rose >= n since just before the step (a wall-clock waitS at a fast
//            speed overshoots: 45 s at triple ran 475 sim-minutes, not ~35, on 2026-10-25)
//   minS (floor, default 0), maxS (cap, required). The step ends at the first poll with every cond met and minS passed
//   ("signal"), or at maxS ("cap": the effect may run into the next firing; hitch-ab.ts --scenario lists capped firings).
//   A {simMinutes} cond still open at maxS is a FAIL, and repro.ts fails on every cap (armWait).
//   between: "normal" | "fast": the step's wait (fixed or adaptive) runs at ultra, then this speed is set back; only for steps
//   whose effect does not depend on wall time (setup between firings), never a firing.
//   Log line per adaptive step: "firing #n done after X s (signal|cap) [note]" (no arm note: "step <cmd> done after ...").
//   until: {cmd, args?, all: [{path, equals | atLeast | atMost | matches}], everyS?: 5, maxS?: 300} (repro.ts semantics, also in
//   profile-world since 2026-10-25): after the step's wait, poll cmd until every path of its result holds; not met in maxS =
//   the step throws (fail fast). Before that fix profile-world ignored it: mem-suspects-verify's async loops (catalog_loop,
//   buy_sell_loop) and load_save reloads ran on into the next step (bp-memsus-reload: 'time' sent into a loading game).
//   runStep() is the step-level API: profile-world's plain steps can call it in place of `step(s); sleep(waitS)`.
//   node tools/harness/repro-loop.ts     self-check (fixtures, fake agent and clock; no game; plus every waitUntil in repros.json)
import { appendFileSync, closeSync, mkdirSync, mkdtempSync, openSync, readdirSync, readSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import assert from 'node:assert/strict';

export type Arm = 'on' | 'off';
export type Until = ({ perArm: number } | { events: number }) & { minFirings?: number };
export type WaitCond = { counter: string | string[]; rises?: number; of?: string; slack?: number } | { quiet: number; iterMs?: number } | { taskDone: string } | { simMinutes: number };
type Conds = WaitCond | WaitCond[];
export type WaitUntil = Conds | { on: Conds; off: Conds };
export type LoopStep = {
  cmd: string; args?: unknown; waitS?: number; note?: string; optional?: boolean; count?: { counter: string } | { result: string }; tally?: string;
  waitUntil?: WaitUntil; minS?: number; maxS?: number; sameMaxS?: number; between?: 'normal' | 'fast'; setup?: boolean; until?: Until1;
};
// hollow: "<text>": a timed-out poll means the condition under test never happened ("hollow repro: <text>; ..."), not a fix result
export type UntilCond = { path: string; equals?: unknown; notEquals?: unknown; delta?: boolean; atLeast?: number; atMost?: number; matches?: string };
// one until condition on the value at its path; matches: a regex on the value (a string as is, else its JSON), e.g. a harness op
// polled until its answer line has the wanted shape (recloud-sv-move: the move op until it placed an object, rc1e)
export function condMet(c: UntilCond, v: any): boolean {
  return c.equals !== undefined ? v === c.equals : c.notEquals !== undefined ? v !== undefined && v !== null && v !== c.notEquals : c.atLeast !== undefined ? v >= c.atLeast : c.atMost !== undefined ? v <= c.atMost
    : c.matches !== undefined ? v !== undefined && new RegExp(c.matches).test(typeof v === 'string' ? v : JSON.stringify(v)) : !!v;
}
// every condition of an until on one answer. delta: atLeast counts from the wait's first answer (base, one per wait; sim minutes since
// this step, world-liveness). Both runners (repro.ts, untilMet) call this: untilMet ignored delta until 2026-12-12, so a save already
// past the absolute value met the wait on its first poll.
// mutant: ["until delta ignored", "c.delta ? { ...c", "false ? { ...c"]
// mutant: ["until delta base moves with every answer", "(base[c.path] ??= ", "(base[c.path] = "]
export function untilAll(all: UntilCond[], base: Record<string, number>, val: (path: string) => any): boolean {
  return all.map(c => condMet(c.delta ? { ...c, atLeast: c.atLeast! + (base[c.path] ??= val(c.path)) } : c, val(c.path))).every(Boolean);
}
// Refusal classes for an until poll that gets an ERROR answer (fail-fast on refusals, 2026-12-09: su-clouded-census-1208l-sp-ea polled
// "the intro tutorial is running" for the whole maxS). One table, first match wins; texts are the agent's (mods/ts3agent/src McpException,
// Dispatcher) and the host's "no reply" line. permanent: waiting cannot clear it, fail at once; transient: keep polling; unknown: keep
// polling and log "until refused-unknown: <text>" once. Every entry carries a real refusal line as its regexCase (self-check below).
export type RefusalClass = 'permanent' | 'transient' | 'unknown';
export const REFUSALS: { cls: RefusalClass; re: RegExp; why: string; line: string }[] = [
  { cls: 'permanent', re: /intro tutorial is running/, why: 'tutorial running', line: 'the intro tutorial is running' },
  { cls: 'permanent', re: /^unknown command '|^no method /, why: 'unknown op', line: "unknown command 'travel_vacatoin'" },
  { cls: 'permanent', re: /world must be |unknown world file |world not fresh/, why: 'wrong world', line: 'world must be france, china or egypt' },
  { cls: 'permanent', re: /\bini \[[^\]]+\][^"]*=\s*1|needs? (the )?(switch|feature)|is (switched )?off\b|is disabled|not enabled/, why: 'feature/switch off', line: 'no footprint ghost ops: ini [Discourage] GhostTest=1, [UserDiag] on' },
  { cls: 'permanent', re: /household accepts roommates|household, selected or of unknown scope|refused for (the )?household/, why: 'household rule', line: "the active household accepts roommates: EA's roommate story actions would touch it" },
  { cls: 'transient', re: /game paused, loading or blocked|^busy|\bloading\b|still being timed|already (running|requested|in progress)|page-?in|not ready|channel locked/, why: 'loading/busy', line: "no reply to 'crowd_go' (game paused, loading or blocked?)" },
  { cls: 'transient', re: /not in live mode|is not open \(state|no active household\b(?! with a home lot)/, why: 'state not reached yet', line: 'not in live mode (state CASState)' },
];
export function classifyRefusal(text: string): { cls: RefusalClass; why: string } {
  const r = REFUSALS.find(e => e.re.test(text));
  return r ? { cls: r.cls, why: r.why } : { cls: 'unknown', why: 'unlisted' };
}
export type Until1 = { cmd: string; args?: unknown; all: UntilCond[]; everyS?: number; maxS?: number; failOn?: string; hollow?: string; modalMaxS?: number; sameMaxS?: number; timeoutS?: number; progress?: Progress };
// fail-fast on a stuck dialog (c13 sv-smoke 12-05: World.OnWorldLoadFailed's dialog stayed up 15 min under a 900 s load_world until):
// a poll answer with modal true and one modal_title (agent picker_state) for more than maxS fails the wait with that title. The loading
// screen ("Loading...") is no dialog. A changed title restarts the clock. Returns the FAIL text or ''. load_world steps use it by
// default (MODAL_MAX_S), any other until with "modalMaxS".
export const MODAL_MAX_S = 60;
export function modalStuck(seen: { title?: string; since?: number }, res: any, now: number, maxS = MODAL_MAX_S): string {
  const t: string | undefined = res?.modal ? res.modal_title : undefined;
  if (!t || /^[^:]*: ?loading\b/i.test(t)) { seen.title = undefined; return ''; }
  if (t !== seen.title) { seen.title = t; seen.since = now; return ''; }
  return now - seen.since! > maxS * 1000 ? `dialog up ${Math.round((now - seen.since!) / 1000)} s: ${t}` : '';
}
// a load_save that drops back to the menu (desimsave-1211: the agent answered "not in a world" for 900 s): while EA loads, the agent
// does not answer, so an unbroken run of such answers fails the wait. No answer or an in-world answer restarts the clock.
export function menuDrop(seen: { since?: number }, res: any, now: number, maxS = MODAL_MAX_S): string {
  if (!res?.ok || res.result?.in_world !== false) { seen.since = undefined; return ''; }
  seen.since ??= now;
  return now - seen.since > maxS * 1000 ? `no load: the agent answers from outside a world for ${Math.round((now - seen.since) / 1000)} s${res.result.modal_title ? ` (${res.result.modal_title})` : ''}` : '';
}
// "progress": {cmd, args?, path?, maxS} on an until: a second signal for a wait whose own answer says nothing while work goes on. The wait
// fails once neither its own answer (the values at all[].path) nor the signal moved for maxS. No answer (a load, a save, a sliced page-in
// that blocks the sim thread) restarts the clock: stallGuard judges a silent game. cmd is an agent command or a host signal:
// native_log {match} = matching ts3native.log lines written since the wait began, saves_mark = file count, bytes and newest mtime in Saves.
export type Progress = { cmd: string; args?: any; path?: string; maxS: number };
// mutant: ["a silent game counts as stuck", "if (!own?.ok || !sig?.ok) { seen.since = undefined; return ''; }", "if (!own?.ok || !sig?.ok) return '';"]
// mutant: ["the signal is ignored", "[own.value, sig.value]", "[own.value]"]
// mutant: ["the wait's own answer is ignored", "[own.value, sig.value]", "[sig.value]"]
export function progressStuck(seen: { v?: string; since?: number }, own: { ok?: boolean; value?: unknown } | null, sig: { ok?: boolean; value?: unknown } | null, now: number, p: Progress): string {
  if (!own?.ok || !sig?.ok) { seen.since = undefined; return ''; }
  const why = sameStuck(seen, [own.value, sig.value], now, p.maxS);
  return why && `no progress (${p.cmd}${p.args ? ' ' + JSON.stringify(p.args) : ''}${p.path ? ' ' + p.path : ''}): ${why.replace('sameMaxS', 'progress.maxS')}`;
}
// a progress entry the runner cannot use would be a guard that never fires: refuse it when the step starts
export function progressBad(p: any, maxS = 300): string {
  return !p || typeof p !== 'object' || typeof p.cmd !== 'string' || !p.cmd || !(Number(p.maxS) > 0) ? `until.progress needs {cmd, maxS > 0}: ${JSON.stringify(p)}`
    : p.maxS >= maxS ? `until.progress.maxS ${p.maxS} is not under until.maxS ${maxS}` : p.cmd === 'native_log' && typeof p.args?.match !== 'string' ? 'native_log needs args.match' : '';
}
// native_log: matching lines in the appended text; an unfinished last line waits for its end (pure)
export function countLines(st: { n: number; rest: string }, text: string, re: RegExp): number {
  const l = (st.rest + text).split(/\r?\n/); st.rest = l.pop()!;
  return st.n += l.filter(x => re.test(x)).length;
}
// the poll of an until's progress signal (repro-loop.ts Progress): host signals are read here, the rest is an agent command
// mutant: ["native_log counts from the file start", "let at = size();", "let at = 0;"]
// mutant: ["saves_mark never moves", "value: [n, bytes, at]", "value: 0"]
export const progressSignal = (p: Progress, io: { ag: (c: string, a?: object) => Promise<any>; log: string; saves: string }): (() => Promise<{ ok: boolean; value?: unknown }>) => {
  if (p.cmd === 'native_log') {
    const f = io.log, re = new RegExp(p.args?.match), st = { n: 0, rest: '' }, size = () => { try { return statSync(f).size; } catch { return 0; } };
    let at = size();
    return async () => {
      const end = size(); if (end < at) at = 0; // a new log
      if (end > at) { const b = Buffer.alloc(end - at), fd = openSync(f, 'r'); try { at += readSync(fd, b, 0, b.length, at); } finally { closeSync(fd); } countLines(st, b.toString('latin1'), re); }
      return { ok: true, value: st.n };
    };
  }
  if (p.cmd === 'saves_mark') {
    return async () => {
      const stat = (f: string) => { try { return statSync(f); } catch { return null; } }; // renamed meanwhile
      const ls = (d: string) => { try { return readdirSync(d).map(e => join(d, e)); } catch { return []; } };
      // a save writes into one folder: only the two newest are read, a library of old saves costs nothing
      const dirs = ls(io.saves).map(d => ({ d, t: stat(d)?.mtimeMs ?? 0 })).sort((x, y) => y.t - x.t).slice(0, 2);
      const st = dirs.flatMap(x => ls(x.d)).map(stat).filter(x => !!x);
      const n = st.length, bytes = st.reduce((x, y) => x + y!.size, 0), at = Math.max(0, ...st.map(x => x!.mtimeMs));
      return { ok: true, value: [n, bytes, at] };
    };
  }
  return async () => { const x = await io.ag(p.cmd, p.args ?? {}); return { ok: !!x?.ok, value: p.path ? p.path.split('.').reduce((o: any, k) => o?.[k], x?.result) : x?.result }; };
};
export const HOLLOW = /^hollow repro: /;
// a lot-trip step whose lot name matches no lot of the loaded world: the condition under test never happened (2026-12-19
// v036-npcstall-venue-steam: 'no lot named' FAILed as a product result). Agent texts: FindLotByName (ReproHandlers), FindLot (ControlHandlers).
export const LOT_MISSING = /^(no lot (named|matching) '|no community lot whose visit test passes for )/;  // 2026-12-19: VisitableLot (ReproHandlers) miss = no target = hollow
export const stepFailText = (cmd: string, error: unknown): string => {
  const e = String(error).split('\n')[0].slice(0, 300);
  return LOT_MISSING.test(e) ? `hollow repro: step ${cmd}: ${e} (this world has no such lot)` : `repro step ${cmd} failed: ${e}`;
};
// "soft": true on a repro step (docs/370 §37): its failure is recorded and the repro goes on, so one run reaches save, reload and the
// round trip and reports every difference. softGate returns true (recorded) for a soft step, false for a hard one (the caller stops).
// "soft": "ok" = a best-effort step (docs/370 sec. 200): its failure is logged "SOFT IGNORED" and does not count; hard steps still stop the run
export const softGate = (fails: string[], s: { soft?: boolean | string; cmd?: string }, i: number, msg: string): boolean => {
  if (!s.soft) return false;
  if (s.soft === 'ok') return true;
  fails.push(`step ${i} ${s.cmd}: ${msg.replace(/^(\S+ )?FAIL: /, '')}`.slice(0, 700));
  return true;
};
// a run with soft failures never ends PASS; a verdict that is already FAIL / UNKNOWN keeps its own text first
export const softVerdict = (verdict: string, fails: string[]): string =>
  !fails.length ? verdict : verdict.startsWith('PASS') ? `FAIL: ${fails.length} soft step failure(s): ${fails.map(x => x.slice(0, 160)).join(' | ')}` : `${verdict} (+${fails.length} soft step failure(s))`;
// "sameMaxS" on an until (as on master, docs/370): fails the wait once the polled value at all[0].path has stayed the same for that long.
// A changed value restarts the clock. Returns the FAIL text or ''.
// mutant: ["a change does not restart the clock", "if (t !== seen.v || seen.since === undefined)", "if (seen.since === undefined)"]
// mutant: ["an unchanged answer never fails", "now - seen.since > maxS * 1000 ?", "false ?"]
// mutant: ["untilMet ignores sameMaxS", "if (same) throw", "if (false) throw"]
// mutant: ["untilMet runs on through silence", "if (!(last as any)?.ok) seen.since = undefined;", ""]
// mutant: ["untilMet's sameMaxS stop drops the hollow text", "if (same) throw new Error(`${hollowTag(u)}", "if (same) throw new Error(`"]
// mutant: ["untilMet's maxS stop drops the hollow text", "if (io.now() - t0 > (u.maxS ?? 300) * 1000) throw new Error(`${hollowTag(u)}", "if (io.now() - t0 > (u.maxS ?? 300) * 1000) throw new Error(`"]
export function sameStuck(seen: { v?: string; since?: number }, v: unknown, now: number, maxS: number): string {
  const t = JSON.stringify(v) ?? 'undefined';
  if (t !== seen.v || seen.since === undefined) { seen.v = t; seen.since = now; return ''; }
  return now - seen.since > maxS * 1000 ? `answer ${t.slice(0, 120)} unchanged for ${Math.round((now - seen.since) / 1000)} s (sameMaxS ${maxS})` : '';
}
// an until's "hollow" text leads both stops that say its condition never came (repro.ts and untilMet): the maxS stop and the sameMaxS
// stop (the polled value stood still, so the event under test never moved toward happening; with sameMaxS < maxS it fires first and
// used to drop the text, so a hollow wait read as a plain FAIL). failOn (a wrong answer seen) and the stall guard (a silent game) keep theirs.
// mutant: ["hollow text never written", "u.hollow ? `hollow repro: ${u.hollow}; ` : ''", "''"]
export const hollowTag = (u: { hollow?: string }): string => u.hollow ? `hollow repro: ${u.hollow}; ` : '';
// one `until` (see top): resolves with the last answer once met, null when the window ended first; throws when not met in maxS
export async function untilMet(u: Until1, io: Pick<StepIO, 'ag' | 'sleep' | 'now' | 'halted'>): Promise<any> {
  if (u.progress) throw new Error(`${u.cmd} until: progress is read by repro.ts only; use sameMaxS here`); // never a guard that does not fire
  const seen: { v?: string; since?: number } = {};
  const t0 = io.now(), get = (o: any, path: string) => path ? path.split('.').reduce((x, k) => x?.[k], o) : o;  // path "": the whole answer (a bare reflect_call value)
  const base: Record<string, number> = {}, ok = (res: any) => res?.ok && untilAll(u.all, base, p => get(res.result, p));
  for (;;) {
    const last = await io.ag(u.cmd, u.args ?? {}, u.timeoutS ? u.timeoutS * 1000 : undefined).catch((e: Error) => ({ ok: false, error: e.message }));
    if (ok(last)) return last;
    if (io.halted()) return null;
    if (!(last as any)?.ok) seen.since = undefined;
    const same = u.sameMaxS && (last as any)?.ok ? sameStuck(seen, get((last as any).result, u.all[0]?.path ?? ''), io.now(), u.sameMaxS) : '';
    if (same) throw new Error(`${hollowTag(u)}${u.cmd} until ${JSON.stringify(u.all)}: ${same}`);
    if (u.failOn && get((last as any)?.result, u.failOn)) throw new Error(`${u.cmd} ${u.failOn}: ${JSON.stringify((last as any).result).slice(0, 400)}`);
    if (io.now() - t0 > (u.maxS ?? 300) * 1000) throw new Error(`${hollowTag(u)}${u.cmd} until ${JSON.stringify(u.all)} not met in ${u.maxS ?? 300} s: ${JSON.stringify((u.show && last?.result ? Object.fromEntries(Object.entries(last.result).filter(([k]) => k.startsWith(u.show))) : null) ?? last?.result ?? last?.error).slice(0, u.show ? 1200 : 200)}`); // show: key prefix, as repro.ts
    await io.sleep((u.everyS ?? 5) * 1000);
  }
}
// a step's or until's "show": "<prefix>": only the answer's keys with that prefix are logged
export const showKeys = (v: any, prefix?: string) => prefix && v && typeof v === 'object' && !Array.isArray(v)
  ? Object.fromEntries(Object.entries(v).filter(([k]) => k.startsWith(prefix))) : v;
export const isSetup = (s: { cmd: string; note?: string; setup?: boolean }) =>
  s.setup ?? (/^(patches|native_set|strand_\w+|spawn_sims|set_speed)$/.test(s.cmd) && !/^fire\b/.test(s.note ?? ''));
export type Loop = { steps: LoopStep[]; arms: Arm[]; until: Until; maxMinutes?: number };
export type LoopResult = { why: 'rule' | 'cap' | 'window'; events: Record<Arm, number>; total: number; firings: number; cycles: number; ms: number; capped?: number };
export const QUIET_ITER_MS = 100, POLL_MS = 1000, PING_GAP_MS = 50;

const isArmed = (w: WaitUntil): w is { on: Conds; off: Conds } => !Array.isArray(w) && 'on' in w && 'off' in w;
const condsOf = (w: WaitUntil | undefined, arm?: string): WaitCond[] => {
  if (!w) return [];
  if (isArmed(w)) { if (arm !== 'on' && arm !== 'off') throw new Error('waitUntil {on, off} needs an arm in the step note ("fire off #3")'); return [w[arm]].flat(); }
  return [w].flat();
};
export function checkStep(s: any, inLoop = false): LoopStep {
  const w = s?.waitUntil;
  if (w === undefined) return s;
  const where = `step ${s.cmd}${s.note ? ` [${s.note}]` : ''}`;
  if (!(Number(s.maxS) > 0)) throw new Error(`${where}: waitUntil needs maxS > 0 (the cap)`);
  if (s.minS !== undefined && !(Number(s.minS) >= 0 && s.minS <= s.maxS)) throw new Error(`${where}: minS must be 0..maxS`);
  if (s.sameMaxS !== undefined && !(Number(s.sameMaxS) > 0 && s.sameMaxS < s.maxS && JSON.stringify(w).includes('"simMinutes"'))) throw new Error(`${where}: sameMaxS needs a {simMinutes} cond and 0 < sameMaxS < maxS`);
  if (s.between !== undefined && s.between !== 'normal' && s.between !== 'fast') throw new Error(`${where}: between must be "normal" or "fast"`);
  const all = isArmed(w) ? [w.on, w.off].flatMap(c => [c].flat()) : [w].flat();
  if (!all.length) throw new Error(`${where}: waitUntil is empty`);
  for (const c of all as any[]) {
    const ok = c && typeof c === 'object' && (
      'counter' in c ? [c.counter].flat().every((n: any) => typeof n === 'string' && n) && (c.rises === undefined || Number.isInteger(c.rises) && c.rises >= 0)
        && (c.of === undefined || typeof c.of === 'string') && (c.slack === undefined || Number.isInteger(c.slack) && c.slack >= 0)
      : 'quiet' in c ? Number(c.quiet) > 0 && (c.iterMs === undefined || Number(c.iterMs) > 0)
      : 'taskDone' in c ? typeof c.taskDone === 'string' && !!c.taskDone
      : 'simMinutes' in c ? Number(c.simMinutes) > 0 : false);
    if (!ok) throw new Error(`${where}: bad waitUntil cond ${JSON.stringify(c)} ({counter, rises?, of?, slack?} | {quiet, iterMs?} | {taskDone} | {simMinutes})`);
  }
  if (isArmed(w) && !inLoop && !/\b(on|off) #\d+/.test(s.note ?? '')) throw new Error(`${where}: waitUntil {on, off} needs an arm in the note`);
  return s;
}

export type StepIO = {
  ag: (cmd: string, args?: unknown, timeoutMs?: number) => Promise<any>;
  step: (s: LoopStep) => Promise<any>;
  sleep: (ms: number) => Promise<unknown>;
  now: () => number;
  halted: () => boolean;
  fill?: (s: LoopStep) => LoopStep;                               // a step's {{name}} filled in just before it runs (profile-world keep, 2026-12-19)
  log?: (line: string) => void;                                   // default: console.log with an HH:MM:SS UTC stamp
  taskDone?: (name: string, sinceMs: number) => Promise<boolean>; // stutter profiler task records ({taskDone} conds)
};
export type StepDone = { r: any; secs: number; why: 'fixed' | 'signal' | 'cap' | 'window'; rises: Record<string, number> };

// Step keys each runner handles: "repro" = repro.ts, "prof" = profile-world.ts plain steps, "loop" = its loop steps, "reload" = the
// clouded_sweep args.reload steps in repro.ts. ignoredKeys lists what a repro writes and that runner would pass over: repro.ts and
// profile-world.ts refuse to start on it, queue.ts refuses the plan (--dry-run too). Found by a waitUntil that repro.ts ignored
// (save-removal-timers-day 2026-12-14: 400 Sim minutes never passed). A new key goes here only together with the code that reads it.
// note and setup only describe a step; snapshot is read by queue-rewind.ts; waitS beside waitUntil is replaced by it (see top); a
// failed cleanup never fails the run, so its optional is only a note.
export type Runner = 'repro' | 'prof' | 'loop' | 'reload';
const WAIT_KEYS = 'waitUntil minS maxS sameMaxS between', BASE_KEYS = 'cmd args note setup waitS timeoutS mustMatch hollow until';
const PROF_KEYS = `${BASE_KEYS} ${WAIT_KEYS} optional max show pausesClock tally expectLog`;
const STEP_KEYS: Record<Runner, string> = { repro: `${BASE_KEYS} ${WAIT_KEYS} optional max show keysFromPrev expectError probe soft snapshot keep preNeed expectRefused tiers retryS cameraFarFrom listedDialogs`,
  prof: `${PROF_KEYS} keep`, loop: `${PROF_KEYS} count`, reload: `${BASE_KEYS} soft` };
const UNTIL_KEYS: Record<Runner, string> = { repro: 'cmd args all everyS maxS timeoutS hollow failOn show sameMaxS retryOn moves modalMaxS progress naOn', prof: 'cmd args all everyS maxS timeoutS hollow failOn show sameMaxS',
  loop: 'cmd args all everyS maxS timeoutS hollow failOn show sameMaxS', reload: 'cmd args all everyS maxS timeoutS hollow' };
const CLEANUP_KEYS: Partial<Record<Runner, string>> = { repro: 'cmd args max waitS optional note', prof: 'cmd args max waitS optional note' };
const COMPARE = ['equals', 'notEquals', 'atLeast', 'atMost', 'matches'];
// mutant: ["unknown step keys pass", "!known.includes(k)", "false"]
// mutant: ["a second comparison passes", "cmp.length > 1", "false"]
// mutant: ["a wait key without waitUntil passes", "if (s.waitUntil === undefined) for", "if (false) for"]
// mutant: ["a one-Sim household passes", "n < 2 || ", ""]
// mutant: ["a nine-Sim household passes", " || n > 8", ""]
// mutant: ["an unfilled $on passes", "if (left) out.push", "if (false) out.push"]
// mutant: ["keys after expectError pass", "s.expectError !== undefined && ", "false && "]
const unfilledOn = (o: unknown) => /(?<!\\)"\$on(:[^"]*)?"/.exec(JSON.stringify(o))?.[0];
export function ignoredKeys(e: any, runner: 'repro' | 'prof'): string[] {
  const out: string[] = [];
  const keys = (o: any, allowed: string, where: string) => { const known = allowed.split(' '); for (const k of Object.keys(o ?? {})) if (!known.includes(k)) out.push(`${where}: ${k}`); };
  const step = (s: any, run: Runner, where: string) => {
    if (s.probe !== undefined) { keys(s, 'probe max waitS soft note', where); return; }
    keys(s, STEP_KEYS[run], where);
    // sent as text the agent reads it as false: both arms ran with the switch off (ip-boat-roam-cap 2026-12-22)
    const left = unfilledOn(run === 'loop' ? { ...s, args: subst(s.args, 'on') } : s);
    if (left) out.push(`${where}: ${left} is filled in only in loop step args; write the arm's value`);
    if (s.waitUntil === undefined) for (const k of ['minS', 'maxS', 'sameMaxS']) if (s[k] !== undefined) out.push(`${where}: ${k} without waitUntil`);
    if (s.hollow !== undefined && s.mustMatch === undefined && s.cmd !== 'value_check') out.push(`${where}: hollow without mustMatch`);
    if (s.expectError !== undefined && (s.until || s.mustMatch || s.waitUntil || s.waitS)) out.push(`${where}: until / mustMatch / waitUntil / waitS after expectError`);
    if (s.cmd === 'make_household' && s.expectError === undefined) { // the agent's own limit (HouseholdHandlers.cs MakeHousehold)
      const n = Array.isArray(s.args?.sims) ? s.args.sims.length : 0;
      if (n < 2 || n > 8) out.push(`${where}: ${n} Sims, the agent takes 2 to 8 humans`);
    }
    if (s.until) {
      keys(s.until, UNTIL_KEYS[run], `${where} until`);
      if (s.until.moves !== undefined) keys(s.until.moves, 'times minM x z', `${where} until.moves`); // walk-target.ts movesSeen
      for (const c of s.until.all ?? []) {
        keys(c, `path delta ${COMPARE.join(' ')}`, `${where} until.all`);
        const cmp = COMPARE.filter(k => c[k] !== undefined);
        if (cmp.length > 1) out.push(`${where} until.all ${c.path}: only one of ${cmp.join(', ')} is tested`);
      }
    }
    if (Array.isArray(s.args?.reload)) s.args.reload.forEach((x: any, i: number) => step(x, 'reload', `${where} reload ${i} ${x.cmd}`));
    try { checkStep(s, run === 'loop'); } catch (err: any) { out.push(err.message); }
  };
  (e.steps ?? []).forEach((s: any, i: number) => step(s, runner, `step ${i} ${s.cmd ?? 'probe'}`));
  if (runner === 'prof') (e.loop?.steps ?? []).forEach((s: any, i: number) => step(s, 'loop', `loop step ${i} ${s.cmd}`));
  else if (e.loop) out.push('loop: only profile-world.ts runs it');
  (e.cleanup ?? []).forEach((c: any, i: number) => {
    keys(c, CLEANUP_KEYS[runner]!, `cleanup ${i} ${c.cmd}`);
    const left = unfilledOn(c);
    if (left) out.push(`cleanup ${i} ${c.cmd}: ${left} is filled in only in loop step args; write the value`);
  });
  return out;
}

// The wait of one step, shared by runStep and repro.ts. Call it before the step (it reads the counters and the Sim clock), then
// wait() after it: fixed waitS, or waitUntil (see top). A cap is a FAIL (throws) when a {simMinutes} cond is still open, or on
// capFails (repro.ts: always); the other conds keep "cap" as a logged end, the firing design (hitch-ab.ts lists those).
// "sameMaxS" on a {simMinutes} step: the Sim clock stood still that long = FAIL, not only at maxS.
// mutant: ["a capped simMinutes wait passes", "c => 'simMinutes' in c && !met.has(c)", "c => false"]
// mutant: ["capFails ignored", "if (capFails || ", "if ("]
// mutant: ["a standing Sim clock runs to the cap", "if (same) throw new Error(`${where()}", "if (false) throw new Error(`${where()}"]
// mutant: ["no Sim clock before the step goes on", "if (conds.some(c => 'simMinutes' in c) && !Number.isFinite(min0))", "if (false)"]
export async function armWait(s: LoopStep, io: StepIO, read: string[] = [], capFails = false) {
  const conds = condsOf(s.waitUntil, /\b(on|off) #\d+/.exec(s.note ?? '')?.[1]);
  const names = [...new Set([...read, ...conds.flatMap(c => 'counter' in c ? [...[c.counter].flat(), ...(c.of ? [c.of] : [])] : [])])];
  const patches = async (): Promise<Record<string, number>> => {
    const res = (await io.ag('patches'))?.result ?? {};
    return Object.fromEntries(names.map(n => {
      if (typeof res[n] !== 'number') throw new Error(`ts3fixes counter ${n} missing from the patches answer`);
      return [n, res[n]];
    }));
  };
  const simMin = async () => Number((await io.ag('time'))?.result?.minutes_total);
  const before = names.length ? await patches() : {}, min0 = conds.some(c => 'simMinutes' in c) ? await simMin() : NaN;
  const where = () => `step ${s.cmd} waitUntil ${JSON.stringify(s.waitUntil)}`;
  if (conds.some(c => 'simMinutes' in c) && !Number.isFinite(min0)) throw new Error(`${where()}: no Sim clock (time minutes_total) before the step`);
  const wait = async (spentMs = 0): Promise<{ t0: number; why: StepDone['why'] }> => {
    const t0 = io.now() - spentMs; // the disk check of a save (save-written.ts, r.saveCheckMs) is part of the step's wait
    if (s.between) await io.ag('set_speed', { speed: 'ultra' });
    let why: StepDone['why'] = 'fixed';
    if (!conds.length) { if (s.waitS) await io.sleep(Math.max(0, s.waitS * 1000 - spentMs)); }
    else {
      const quiet = conds.filter((c): c is { quiet: number; iterMs?: number } => 'quiet' in c);
      const iterMs = Math.min(...quiet.map(c => c.iterMs ?? QUIET_ITER_MS)), quietMs = Math.max(0, ...quiet.map(c => c.quiet));
      const met = new Set<WaitCond>(); // counters and tasks only rise: once met, met
      let slowAt = t0, polled = -Infinity, minNow = min0;
      const seen: { v?: string; since?: number } = {};
      for (;;) {
        if (io.halted()) { why = 'window'; break; }
        if (io.now() - t0 >= s.maxS! * 1000) {
          if (capFails || conds.some(c => 'simMinutes' in c && !met.has(c)))
            throw new Error(`${where()} not met in ${s.maxS} s${Number.isFinite(min0) ? `: ${(minNow - min0).toFixed(1)} Sim minutes passed` : ''}`);
          why = 'cap'; break;
        }
        if (quiet.length) { const a = io.now(), p = await io.ag('ping'); if (!p?.ok || io.now() - a >= iterMs) slowAt = io.now(); }
        if (io.now() - polled >= POLL_MS) {
          polled = io.now();
          const cur = names.length ? await patches() : {}, rise = (n: string) => cur[n] - before[n];
          for (const c of conds) {
            if (met.has(c)) continue;
            if ('counter' in c) {
              const up = [c.counter].flat().reduce((a, n) => a + rise(n), 0);
              if (up >= (c.rises ?? 1) && (!c.of || rise(c.of) > 0 && up >= rise(c.of) - (c.slack ?? 0))) met.add(c);
            } else if ('taskDone' in c) {
              if (!io.taskDone) throw new Error(`waitUntil {taskDone: ${c.taskDone}} needs the profiler's task records (io.taskDone), not wired here`);
              if (await io.taskDone(c.taskDone, t0)) met.add(c);
            } else if ('simMinutes' in c) {
              const m = await simMin();
              if (!Number.isFinite(m)) { seen.since = undefined; continue; } // a silent game is stallGuard's
              minNow = m;
              if (m - min0 >= c.simMinutes) { met.add(c); continue; }
              const same = s.sameMaxS ? sameStuck(seen, m, io.now(), s.sameMaxS) : '';
              if (same) throw new Error(`${where()}: Sim clock ${same}`);
            }
          }
        }
        const el = io.now() - t0;
        if (conds.every(c => 'quiet' in c || met.has(c)) && (!quiet.length || io.now() - slowAt >= quietMs) && el >= (s.minS ?? 0) * 1000) { why = 'signal'; break; }
        await io.sleep(quiet.length ? PING_GAP_MS : POLL_MS);
      }
    }
    return { t0, why };
  };
  return { conds, names, before, patches, wait };
}

// One step: counters read before it (`read` + the conds' own), the step, then its wait (armWait)
export async function runStep(s: LoopStep, io: StepIO, read: string[] = []): Promise<StepDone> {
  const { conds, names, before, patches, wait } = await armWait(s, io, read);
  const r = await io.step(s);
  const { t0, why } = await wait(Number(r?.saveCheckMs ?? 0));
  if (s.until && why !== 'window') {
    const met = await untilMet(s.until, io).catch((e: Error) => { throw new Error(HOLLOW.test(e.message) ? `${e.message} (step ${s.cmd})` : `step ${s.cmd}: ${e.message}`); });
    (io.log ?? (l => console.log(`${new Date().toISOString().slice(11, 19)} ${l}`)))(met ? `  until met after ${((io.now() - t0) / 1000).toFixed(0)} s: ${JSON.stringify(met.result).slice(0, 160)}` : `  until NOT met: the window ended after ${((io.now() - t0) / 1000).toFixed(0)} s`);
  }
  if (s.between) await io.ag('set_speed', { speed: s.between });
  const after = names.length ? await patches() : {};
  const secs = (io.now() - t0) / 1000;
  if (conds.length || isSetup(s)) { // setup steps: the wait end bounds their window (worst-hitches.ts runContext)
    const n = /#(\d+)/.exec(s.note ?? '')?.[1];
    (io.log ?? (l => console.log(`${new Date().toISOString().slice(11, 19)} ${l}`)))(
      `${n ? `firing #${n}` : `step ${s.cmd}`} done after ${secs.toFixed(1)} s (${why === 'window' ? 'window end' : why})${s.note ? ` [${s.note}]` : ''}`);
  }
  return { r, secs, why, rises: Object.fromEntries(names.map(n => [n, after[n] - before[n]])) };
}

// A repro's plain steps in order (profile-world). After the window end (io.halted) every until / waitUntil is skipped, so the
// steps stop at the first step that needs one, or right after one whose wait the end may have cut: a later step would act on an
// unsettled game (2026-11-10 bp-dfguard-release-1111: the window ended in cycle 7, cycle 8's place until was skipped and its fire
// hit Sims mid-teleport). A fixed waitS ends at the window end too (2026-11-18 etl14c af19-tb-31371-h: error-trap-window's
// 1380 s wait in a 15-min window kept the child 8 min past the end with upkeep off; the mode guard then voided the job); the
// fixed-wait steps after it still run as before (end-of-window reads, cleanups), only without their waits.
// Returns the number of steps run.
export async function runSteps(steps: LoopStep[], io: StepIO): Promise<number> {
  let n = 0, cut = false, ended = false;
  const wio: StepIO = { ...io, sleep: async ms => {
    for (let left = ms; left > 0; left -= POLL_MS) { if (io.halted()) { cut = true; return; } await io.sleep(Math.min(POLL_MS, left)); }
  } };
  for (const s0 of steps) {
    const s = io.fill ? io.fill(s0) : s0;
    const waits = !!(s.until || s.waitUntil);
    if (waits && io.halted()) break;
    await runStep(s, wio);
    n++;
    if (waits && io.halted()) break;
    if (cut && !ended) { ended = true; (io.log ?? (l => console.log(`${new Date().toISOString().slice(11, 19)} ${l}`)))(`step ${s.cmd}: wait cut at the window end`); }
  }
  if (n < steps.length) (io.log ?? (l => console.log(`${new Date().toISOString().slice(11, 19)} ${l}`)))(
    `repro steps stop at the window end: ${n} of ${steps.length} run (an until / waitUntil after the end is skipped, the next step would act unsettled)`);
  return n;
}

const posInt = (n: unknown) => Number.isInteger(n) && (n as number) > 0;
export function checkLoop(l: any): Loop {
  if (!l || typeof l !== 'object') throw new Error('loop must be an object');
  if (!Array.isArray(l.steps) || !l.steps.length || l.steps.some((s: any) => typeof s?.cmd !== 'string')) throw new Error('loop.steps must be a non-empty list of {cmd, ...}');
  if (!Array.isArray(l.arms) || !l.arms.length || l.arms.some((a: any) => a !== 'on' && a !== 'off')) throw new Error('loop.arms must be a non-empty list of "on" / "off"');
  const u = l.until ?? {}, keys = Object.keys(u).filter(k => k !== 'minFirings');
  if (keys.length !== 1 || !['perArm', 'events'].includes(keys[0]) || !posInt(u[keys[0]])) throw new Error('loop.until must be {perArm: N} or {events: N} with N a positive integer (fixed before the run), plus optional minFirings');
  if (u.minFirings !== undefined && !posInt(u.minFirings)) throw new Error('loop.until.minFirings must be a positive integer');
  if (l.steps.some((s: any) => s.setup !== undefined && typeof s.setup !== 'boolean')) throw new Error('loop step setup must be true or false');
  if (l.steps.every((s: any) => isSetup(s))) throw new Error('loop.steps: every step is setup; mark the firing step setup: false');
  if ('perArm' in u && !(l.arms.includes('on') && l.arms.includes('off'))) throw new Error('loop.until.perArm needs both arms in loop.arms');
  if (l.maxMinutes !== undefined && !(Number(l.maxMinutes) > 0)) throw new Error('loop.maxMinutes must be > 0');
  for (const s of l.steps) {
    const c = s.count;
    if (c !== undefined && !(c && Object.keys(c).length === 1 && (typeof c.counter === 'string' || typeof c.result === 'string'))) throw new Error(`loop step ${s.cmd}: count must be {counter: name} or {result: field}`);
    checkStep(s, true);
  }
  return l as Loop;
}

// "$on" -> arm === 'on', anywhere in the args (nested objects and lists too); "$on:<onValue>:<offValue>" -> that integer per arm
// (a ladder rung whose base already has the switch at 1 and the arm raises it to 2, e.g. holdkeyed "$on:2:1")
const ON_VALUES = /^\$on:(-?\d+):(-?\d+)$/;
export const subst = (v: unknown, arm: Arm): unknown =>
  v === '$on' ? arm === 'on' : typeof v === 'string' && ON_VALUES.test(v) ? Number(ON_VALUES.exec(v)![arm === 'on' ? 1 : 2])
  : Array.isArray(v) ? v.map(x => subst(x, arm)) : v && typeof v === 'object' ? Object.fromEntries(Object.entries(v).map(([k, x]) => [k, subst(x, arm)])) : v;

// fired: firings so far of each arm the loop uses (minFirings)
export const ruleMet = (u: Until, ev: Record<Arm, number>, fired: Partial<Record<Arm, number>> = {}) =>
  ('perArm' in u ? ev.on >= u.perArm && ev.off >= u.perArm : ev.on + ev.off >= u.events) && Object.values(fired).every(n => n! >= (u.minFirings ?? 0));
export const ruleText = (u: Until) => `${'perArm' in u ? `${u.perArm} events per arm` : `${u.events} events`}${u.minFirings ? `, >= ${u.minFirings} firings per arm` : ''}`;
// a queue job's run.profile.loopRule over the repro's own until / maxMinutes (validated as one loop)
export const withRule = (l: any, rule?: { until?: Until; maxMinutes?: number }) =>
  checkLoop(rule ? { ...l, ...(rule.until && { until: rule.until }), ...(rule.maxMinutes !== undefined && { maxMinutes: rule.maxMinutes }) } : l);
// queue.ts reads this line into the result row (STOP_LINE)
export const stopLine = (r: LoopResult, u: Until) => {
  const head = r.why === 'rule' ? `stopped at ${r.total} events after ${(r.ms / 60000).toFixed(1)} min`
    : `loop ${r.why === 'cap' ? 'cap' : 'window end'} reached: ${r.total} events after ${(r.ms / 60000).toFixed(1)} min, rule not met`;
  return `${head} (off ${r.events.off}, on ${r.events.on}; ${r.firings} firings, ${r.cycles} cycles; rule ${ruleText(u)}${r.capped ? `; ${r.capped} steps capped` : ''})`;
};
export const STOP_LINE = /((?:stopped at \d+ events|loop (?:cap|window end) reached: \d+ events) after [\d.]+ min[^\r\n]*)/;

// ag: agent call (patches reads, pings); step: profile-world's step runner (logs, fail-fast on a failed non-optional step);
// halted: window over (cap, clock guard, another stop)
// set_speed while the game speed is locked (a dialog is open or the game is saving; ip-p6int-stalelot-ab 2026-10-25 failed on it):
// log the open dialog, retry every 5 s; fail-fast rule: progress checked every 30 s (still locked = a miss), 2 misses = the step
// fails with the dialog named. r0 = the first answer; any other answer goes back unchanged.
// main_menu refused with "close the open dialog first" gets the same retry (ip-clouded-integ 2026-12-05: EA's "Check Out Your
// Smart Phone!" tutorial on the player profile was open at main_menu; the step's until then polled 600 s without a new request).
const LOCKED = /game speed is locked/;
export const MENU_LOCKED = /close the open dialog first/;
export async function untilUnlocked(call: () => Promise<any>, r0: any,
  io: { sleep: (ms: number) => Promise<unknown>; now: () => number; log: (l: string) => void; dialog: () => Promise<string> },
  re = LOCKED, what = 'set_speed: game speed') {
  if (r0?.ok || !re.test(String(r0?.error))) return r0;
  const t0 = io.now();
  let r = r0, misses = 0, next = t0 + 30000;
  io.log(`${what} locked, open dialog ${await io.dialog()}; retrying every 5 s (fail after 2 x 30 s)`);
  for (;;) {
    await io.sleep(5000);
    r = await call();
    if (r?.ok || !re.test(String(r?.error))) { io.log(`${what} unlocked after ${((io.now() - t0) / 1000).toFixed(0)} s`); return r; }
    if (io.now() < next) continue;
    const d = await io.dialog();
    if (++misses >= 2) return { ...r, error: `${r.error}; still locked after ${((io.now() - t0) / 1000).toFixed(0)} s (2 checks), open dialog ${d}` };
    io.log(`${what} still locked after ${((io.now() - t0) / 1000).toFixed(0)} s (check ${misses} of 2), open dialog ${d}`);
    next += 30000;
  }
}

// load_world / load_save from the menu while EA still leaves the world (sv-clouded-integ 2026-12-05: main_menu's until saw
// in_world false during LeaveInWorldState; the load request ran before MainMenu.Init, MainMenu then overrode it and the game sat
// at the menu for 900 s). Polls EA's GameStates.IsWorldShuttingDown + HasPendingState every 2 s until both are false; fails
// after maxS. An answer that is not a bool (older agent, reflect error) is logged once and the load goes on as before.
// a load the agent never sent: the menu-settle poll still waited for its reply (r1f 2026-12-08 bp-clouded-rhhh-steps: "previous
// request still pending", the until then sat 900 s at the menu with the game alive); repro.ts re-sends it once the agent answers
// any command refused with "previous request still pending" was never posted to the mailbox, so it is safe to send again
// (followfold-chain2 2026-12-26 pet-recreate-dog-off: autopilot refused behind a stalled sim thread)
export const loadNotSent = (cmd: string, r: any): boolean => !r?.ok && /previous request still pending/.test(String(r?.error ?? ''));
export const settledVal =(r: any): boolean | null => !r?.ok ? null : r.result === false || r.result === 'False' ? false : r.result === true || r.result === 'True' ? true : null;
export async function untilMenuSettled(ag: (cmd: string, args?: any) => Promise<any>,
  io: { sleep: (ms: number) => Promise<unknown>; now: () => number; log: (l: string) => void }, maxS = 300): Promise<string | null> {
  const t0 = io.now();
  for (let n = 0; ; n++) {
    const a = await ag('reflect_call', { path: 'Sims3.Gameplay.GameStates.get_IsWorldShuttingDown' });
    const b = await ag('reflect_call', { path: 'Sims3.Gameplay.GameStates.HasPendingState' });
    const va = settledVal(a), vb = settledVal(b);
    if (va === null || vb === null) { io.log(`menu settle: cannot read the game state (${JSON.stringify(va === null ? a : b).slice(0, 160)}); loading as before`); return null; }
    if (!va && !vb) { if (n) io.log(`menu settle: menu ready after ${((io.now() - t0) / 1000).toFixed(0)} s`); return null; }
    if (io.now() - t0 >= maxS * 1000) return `FAIL: world still shutting down (${va}) or a state change pending (${vb}) after ${maxS} s; not loading`;
    if (!n) io.log(`menu settle: world shutting down ${va}, state change pending ${vb}; waiting before the load`);
    await io.sleep(2000);
  }
}

// load_save with "reload": true goes through the main menu (docs/204 §12: after a travel save EA's in-world reload opens the
// holiday world; the menu path clears that flag). "inWorld": true keeps the in-world reload, for a step that tests it.
// Returns the args to send, or why the menu was not reached.
export async function menuReload(ag: (cmd: string, args?: any) => Promise<any>, cmd: string, args: any,
  io: { sleep: (ms: number) => Promise<unknown>; now: () => number; log: (l: string) => void }, maxS = 600): Promise<{ args: any; why: string | null }> {
  if (cmd !== 'load_save' || !args?.reload) return { args, why: null };
  const { inWorld, ...sent } = args;
  if (inWorld) { io.log('load_save reload: route in world'); return { args: sent, why: null }; }
  delete sent.reload;
  const inGame = async () => (await ag('game_state'))?.result?.in_world !== false; // no answer counts as in the world
  if (await inGame()) {
    io.log('load_save reload: route main menu, leaving to the main menu first');
    const dialog = async () => JSON.stringify((await ag('pending_dialogs').catch(() => null))?.result ?? null).slice(0, 300);
    const r = await untilUnlocked(() => ag('main_menu'), await ag('main_menu'), { ...io, dialog }, MENU_LOCKED, 'main_menu: dialog');
    if (!r?.ok && !/still pending|no reply/.test(String(r?.error))) return { args: sent, why: `main_menu before the load: ${r?.error}` };
    for (const t0 = io.now(); await inGame(); await io.sleep(2000))
      if (io.now() - t0 >= maxS * 1000) return { args: sent, why: `still in the world ${maxS} s after main_menu; not loading` };
  } else io.log('load_save reload: route main menu, not in a world');
  return { args: sent, why: await untilMenuSettled(ag, io) };
}

// onArm: called at each firing's start, before its first step (profile-world.ts: arm slice + ts3native snapshot for wait-ab.ts
// and hitch-ab.ts, docs/189 §16)
export type LoopIO = StepIO & { onArm?: (arm: Arm, firing: number) => Promise<void> };

export async function runLoop(loop: Loop, capMs: number, io: LoopIO): Promise<LoopResult> {
  const t0 = io.now(), ev: Record<Arm, number> = { on: 0, off: 0 }, fired: Partial<Record<Arm, number>> = Object.fromEntries(loop.arms.map(a => [a, 0]));
  let firings = 0, cycles = 0, capped = 0;
  const done = (why: LoopResult['why']): LoopResult => ({ why, events: { ...ev }, total: ev.on + ev.off, firings, cycles, ms: io.now() - t0, ...(capped && { capped }) });
  const counted = loop.steps.some(s => s.count);
  for (;;) {
    for (const arm of loop.arms) {
      if (io.halted()) return done('window');
      firings++; fired[arm]!++;
      await io.onArm?.(arm, firings);
      let n = 0;
      for (const s of loop.steps) {
        if (io.halted()) return done('window'); // a firing cut short still counts what it saw
        const counter = s.count && 'counter' in s.count ? s.count.counter : null;
        const d = await runStep({ ...s, args: subst(s.args, arm), note: `${s.note ?? s.cmd} ${arm} #${firings}` }, io, counter ? [counter] : [])
          .catch(e => { throw new Error(`loop ${e.message}`); });
        if (d.why === 'cap') capped++;
        if (counter) n += Math.max(0, d.rises[counter]);
        // a list field counts its entries (crowd_do / crowd_go "sent": one per Sim; 10-30 sv-ufbd2-pre-loop saw 0 events)
        else if (s.count && 'result' in s.count) { const v = d.r?.result?.[s.count.result]; n += typeof v === 'number' ? v : Array.isArray(v) ? v.length : 0; }
      }
      ev[arm] += counted ? n : 1;
    }
    cycles++;
    if (ruleMet(loop.until, ev, fired)) return done('rule');
    if (io.now() - t0 >= capMs) return done('cap');
  }
}

if (import.meta.url === `file:///${process.argv[1]?.replace(/\\/g, '/').replace(/^\//, '')}`) {
  // fake agent: the clock moves only through sleep; patches answers a counter the fire step raises by `per`
  const sim = (per: (arm: boolean) => number, haltAt = Infinity) => {
    let t = 0, ctr = 0, on = false;
    const log: string[] = [];
    const io: LoopIO = {
      now: () => t, sleep: async ms => { t += ms; }, halted: () => t >= haltAt, log: () => {},
      ag: async cmd => ({ ok: true, result: cmd === 'patches' ? { owspread_alarms: ctr } : {} }),
      step: async s => {
        log.push(`${s.cmd} ${s.note} ${JSON.stringify(s.args)}`);
        if (s.cmd === 'patches') on = (s.args as any).overwatchspread;
        if (s.cmd === 'fire') ctr += per(on);
        return { ok: true, result: { n: per(on), sent: Array(per(on)).fill('x') } };
      },
    };
    return { io, log };
  };
  const steps = (count?: LoopStep['count']): LoopStep[] => [{ cmd: 'patches', args: { overwatchspread: '$on' }, waitS: 1, note: 'arm' }, { cmd: 'fire', args: ['all', 1], waitS: 45, note: 'fire', ...(count && { count }) }];
  const L = (until: Until, count?: LoopStep['count'], maxMinutes?: number) => checkLoop({ steps: steps(count), arms: ['off', 'on', 'on', 'off'], until, maxMinutes });

  // untilUnlocked: unlocks on the 3rd retry (15 s); stays locked -> fails at the 2nd 30 s check with the dialog; other errors pass
  { let t = 0, n = 0; const lines: string[] = [];
    const lio = { sleep: async (ms: number) => { t += ms; }, now: () => t, log: (l: string) => lines.push(l), dialog: async () => '{"open":true,"dialog":"Save"}' };
    const lockedR = { ok: false, error: 'game speed is locked (a dialog is open or the game is saving)' };
    let r = await untilUnlocked(async () => ++n >= 3 ? { ok: true } : lockedR, lockedR, lio);
    assert.deepEqual([r.ok, t, lines.length], [true, 15000, 2]);
    t = 0; lines.length = 0;
    r = await untilUnlocked(async () => lockedR, lockedR, lio);
    assert.deepEqual([r.ok, t], [false, 60000]); assert.match(r.error, /still locked after 60 s \(2 checks\), open dialog \{"open":true,"dialog":"Save"\}/);
    assert.equal(lines.length, 2); // first notice + check 1
    const other = { ok: false, error: 'no such speed' };
    assert.equal(await untilUnlocked(async () => ({ ok: true }), other, lio), other);
    // main_menu refused while a dialog is open: retried with MENU_LOCKED until accepted
    t = 0; n = 0; lines.length = 0;
    const menuR = { ok: false, error: 'close the open dialog first' };
    r = await untilUnlocked(async () => ++n >= 2 ? { ok: true, result: { leaving: 'LiveModeState' } } : menuR, menuR, lio, MENU_LOCKED, 'main_menu: dialog');
    assert.deepEqual([r.ok, t], [true, 10000]); assert.match(lines[0], /^main_menu: dialog locked/);
    assert.equal(await untilUnlocked(async () => menuR, lockedR, lio, MENU_LOCKED), lockedR); }
  // untilMenuSettled: shutting down twice then ready; never ready -> FAIL at maxS; old agent (error) -> go on
  { let t = 0, k = 0; const lines: string[] = [];
    const mio = { sleep: async (ms: number) => { t += ms; }, now: () => t, log: (l: string) => lines.push(l) };
    const bool = (v: unknown) => ({ ok: true, result: v });
    assert.equal(await untilMenuSettled(async (_c, a) => bool(a.path.endsWith('IsWorldShuttingDown') ? ++k <= 2 : false), mio), null);
    assert.deepEqual([t, lines.length], [4000, 2]); assert.match(lines[1], /menu ready after 4 s/);
    t = 0; assert.match(String(await untilMenuSettled(async () => bool('True'), mio, 10)), /^FAIL: world still shutting down \(true\).*after 10 s/);
    t = 0; lines.length = 0;
    assert.equal(await untilMenuSettled(async () => ({ ok: false, error: "no method 'HasPendingState'" }), mio), null);
    assert.deepEqual([t, lines.length], [0, 1]); assert.match(lines[0], /cannot read the game state/);
    assert.equal(settledVal({ ok: true, result: { x: 1 } }), null);
    // real answer of r1f 2026-12-08 bp-clouded-rhhh-steps; "no reply" may have started the load, so it is not re-sent
    assert.equal(loadNotSent('load_world', { ok: false, error: 'RPCException: Error: previous request still pending' }), true);
    assert.equal(loadNotSent('load_world', { ok: false, error: "no reply to 'load_world' (game paused, loading or blocked?)" }), false);
    assert.equal(loadNotSent('load_world', { ok: true, result: { loading: 'Bridgeport.world' } }), false);
    assert.equal(loadNotSent('autopilot', { ok: false, error: 'RPCException: Error: previous request still pending' }), true);
    assert.equal(loadNotSent('autopilot', { ok: false, error: "no reply to 'autopilot' (game paused, loading or blocked?)" }), false); }
  // onArm: once per firing, before its steps, with the arm and firing number
  { const s0 = sim(() => 1), seen: string[] = [];
    await runLoop(L({ perArm: 2 }), 30 * 60000, { ...s0.io, onArm: async (a, n) => { seen.push(`${a}${n}:${s0.log.length}`); } });
    assert.deepEqual(seen.map(x => x.split(':')[0]), ['off1', 'on2', 'on3', 'off4']);
    assert.equal(seen[1].split(':')[1], String(s0.log.length / 4)); } // firing 2 starts after firing 1's steps
  // firings counted: perArm 6 -> 3 ABBA cycles (12 firings), the old 12-firing repro; notes and $on as written by hand there
  let s = sim(() => 1), r = await runLoop(L({ perArm: 6 }), 30 * 60000, s.io);
  assert.deepEqual([r.why, r.events, r.firings, r.cycles], ['rule', { on: 6, off: 6 }, 12, 3]);
  assert.deepEqual(s.log.slice(0, 4), ['patches arm off #1 {"overwatchspread":false}', 'fire fire off #1 ["all",1]', 'patches arm on #2 {"overwatchspread":true}', 'fire fire on #2 ["all",1]']);
  assert.equal(s.log[9], 'fire fire off #5 ["all",1]'); // cycle 2 starts with off again (ABBA repeating)
  assert.equal(stopLine(r, { perArm: 6 }), 'stopped at 12 events after 9.2 min (off 6, on 6; 12 firings, 3 cycles; rule 6 events per arm)');
  assert.ok(STOP_LINE.test(`12:00:00 ${stopLine(r, { perArm: 6 })}`));
  // rule checked only at a cycle end: 5 events total is met after firing 5, but the cycle finishes (8 firings)
  r = await runLoop(L({ events: 5 }), 30 * 60000, sim(() => 1).io);
  assert.deepEqual([r.why, r.total, r.firings], ['rule', 8, 8]);
  // counter: on firings raise it by 3, off by 1 -> perArm 6 needs off to reach 6: 3 cycles (off 6, on 18)
  r = await runLoop(L({ perArm: 6 }, { counter: 'owspread_alarms' }), 30 * 60000, sim(on => on ? 3 : 1).io);
  assert.deepEqual([r.why, r.events, r.cycles], ['rule', { on: 18, off: 6 }, 3]);
  // result field
  r = await runLoop(L({ events: 8 }, { result: 'n' }), 30 * 60000, sim(() => 2).io);
  assert.deepEqual([r.why, r.total, r.cycles], ['rule', 8, 1]);
  r = await runLoop(L({ events: 8 }, { result: 'sent' }), 30 * 60000, sim(() => 2).io);
  assert.deepEqual([r.why, r.total, r.cycles], ['rule', 8, 1], 'list result field counts its entries');
  // zero events: the cap ends it (checked at cycle ends: 4 firings x 46 s = 3.07 min per cycle, cap 5 min -> 2 cycles)
  r = await runLoop(L({ perArm: 6 }, { counter: 'owspread_alarms' }, 5), 5 * 60000, sim(() => 0).io);
  assert.deepEqual([r.why, r.total, r.cycles], ['cap', 0, 2]);
  assert.ok(stopLine(r, { perArm: 6 }).startsWith('loop cap reached: 0 events after 6.1 min, rule not met'));
  // the window ends first (another stop or the profile cap): ends mid-cycle, events so far kept
  r = await runLoop(L({ perArm: 6 }), 60 * 60000, sim(() => 1, 100_000).io);
  assert.deepEqual([r.why, r.firings, r.events], ['window', 3, { off: 1, on: 2 }]);
  // a counter missing from the answer fails the run (wrong name or old ts3fixes), not a silent 0
  await assert.rejects(runLoop(L({ perArm: 1 }, { counter: 'nope' }), 60000, sim(() => 1).io), /counter nope missing/);
  // validation
  assert.throws(() => checkLoop({ steps: steps(), arms: ['off', 'on'], until: { perArm: 0 } }), /positive integer/);
  assert.throws(() => checkLoop({ steps: steps(), arms: ['off', 'on'], until: { perArm: 2, events: 3 } }), /until/);
  assert.throws(() => checkLoop({ steps: steps(), arms: ['on'], until: { perArm: 2 } }), /both arms/);
  assert.throws(() => checkLoop({ steps: steps(), arms: ['off', 'maybe'], until: { events: 2 } }), /arms/);
  assert.throws(() => checkLoop({ steps: [], arms: ['off', 'on'], until: { events: 2 } }), /steps/);
  assert.throws(() => checkLoop({ steps: [{ cmd: 'x', count: { counter: 1 } }], arms: ['off', 'on'], until: { events: 2 } }), /count/);
  assert.throws(() => checkLoop({ steps: steps(), arms: ['off', 'on'], until: { events: 2 }, maxMinutes: 0 }), /maxMinutes/);
  assert.deepEqual(subst({ a: '$on', b: ['$on', 'x'], c: 1 }, 'off'), { a: false, b: [false, 'x'], c: 1 });
  assert.deepEqual(subst({ h: '$on:2:1', s: '$on:1:0' }, 'on'), { h: 2, s: 1 });
  assert.deepEqual(subst({ h: '$on:2:1', s: '$on:1:0' }, 'off'), { h: 1, s: 0 });
  // minFirings (docs/168 §7): on firings count 30 instances, off 10 -> perArm 20 alone stops after one cycle (2 firings per
  // arm); minFirings 10 holds it to 5 cycles = 10 firings per arm
  r = await runLoop(L({ perArm: 20 }, { counter: 'owspread_alarms' }), 60 * 60000, sim(on => on ? 30 : 10).io);
  assert.deepEqual([r.why, r.cycles, r.firings], ['rule', 1, 4]);
  r = await runLoop(L({ perArm: 20, minFirings: 10 }, { counter: 'owspread_alarms' }), 60 * 60000, sim(on => on ? 30 : 10).io);
  assert.deepEqual([r.why, r.cycles, r.firings, r.events], ['rule', 5, 20, { on: 300, off: 100 }]);
  assert.match(stopLine(r, { perArm: 20, minFirings: 10 }), /rule 20 events per arm, >= 10 firings per arm\)$/);
  // single-arm loop: minFirings counts that arm only
  r = await runLoop(checkLoop({ steps: steps(), arms: ['on'], until: { events: 1, minFirings: 3 } }), 60 * 60000, sim(() => 1).io);
  assert.deepEqual([r.why, r.firings], ['rule', 3]);
  assert.throws(() => checkLoop({ steps: steps(), arms: ['off', 'on'], until: { perArm: 2, minFirings: 0 } }), /minFirings/);
  // loopRule override (queue run.profile.loopRule) keeps the body, replaces until / maxMinutes, validated
  const wr = withRule(L({ perArm: 2 }), { until: { perArm: 2, minFirings: 10 }, maxMinutes: 18 });
  assert.deepEqual([wr.until, wr.maxMinutes, wr.steps.length], [{ perArm: 2, minFirings: 10 }, 18, 2]);
  assert.equal(withRule(L({ perArm: 2 })).until.perArm, 2);
  assert.throws(() => withRule(L({ perArm: 2 }), { until: { perArm: 0 } as any }), /positive integer/);
  // setup: default by command, explicit wins; a body of only setup steps measures nothing
  assert.deepEqual([isSetup({ cmd: 'patches', note: 'arm' }), isSetup({ cmd: 'strand_many' }), isSetup({ cmd: 'native_set', note: 'fire: x' }), isSetup({ cmd: 'reflect_call' }),
    isSetup({ cmd: 'build_mode', setup: true }), isSetup({ cmd: 'spawn_sims', setup: false })], [true, true, false, false, true, false]);
  assert.throws(() => checkLoop({ steps: [{ cmd: 'patches' }], arms: ['off', 'on'], until: { perArm: 1 } }), /every step is setup/);
  assert.throws(() => checkLoop({ steps: [{ cmd: 'fire', setup: 'yes' }], arms: ['off', 'on'], until: { perArm: 1 } }), /setup must be/);

  // ---- adaptive waits: a fake game whose counters are functions of the time since the step returned and whose slow
  // iterations hold a ping until they end (the mailbox answers once per sim tick)
  const game = (ctr: Record<string, (s: number) => number>, slow: [number, number][] = []) => {
    let t = 0, t0 = 0;
    const lines: string[] = [], calls: string[] = [];
    const io: StepIO = {
      now: () => t, sleep: async ms => { t += ms; }, halted: () => false, log: l => lines.push(l),
      ag: async (cmd, args) => {
        calls.push(cmd === 'set_speed' ? `set_speed ${(args as any).speed}` : cmd);
        if (cmd === 'ping') { const s = slow.find(([a, b]) => t - t0 >= a * 1000 && t - t0 < b * 1000); t = s ? t0 + s[1] * 1000 : t + 20; return { ok: true }; }
        return { ok: true, result: cmd === 'patches' ? Object.fromEntries(Object.entries(ctr).map(([k, f]) => [k, f((t - t0) / 1000)]))
          : cmd === 'time' && ctr.minutes_total ? { minutes_total: ctr.minutes_total((t - t0) / 1000) } : {} };
      },
      step: async () => { t0 = t; return { ok: true, result: {} }; },
    };
    return { io, lines, calls };
  };
  const fire = (x: Partial<LoopStep>): LoopStep => checkStep({ cmd: 'reflect_call', note: 'fire off #3', waitS: 23, ...x });
  // counter: the pass ends 7 s after the call; polled once a second -> done at 7 s, logged as a signal
  let g = game({ easpread_lots_passes: s => s >= 7 ? 1 : 0 }), d = await runStep(fire({ waitUntil: { counter: 'easpread_lots_passes' }, minS: 3, maxS: 23 }), g.io);
  assert.deepEqual([d.why, d.secs, d.rises], ['signal', 7, { easpread_lots_passes: 1 }]);
  assert.deepEqual(g.lines, ['firing #3 done after 7.0 s (signal) [fire off #3]']);
  // simMinutes: 10 sim-minutes per wall second from 1000 -> 35 minutes reached at 4 s
  g = game({ minutes_total: s => 1000 + 10 * Math.max(0, s) }); d = await runStep(fire({ waitUntil: { simMinutes: 35 }, maxS: 45 }), g.io);
  assert.deepEqual([d.why, d.secs], ['signal', 4]);
  assert.throws(() => fire({ waitUntil: { simMinutes: 0 } as any, maxS: 5 }), /bad waitUntil cond/);
  // minS floor: done at 1 s, ends at 4 s
  g = game({ c: s => s >= 1 ? 1 : 0 }); d = await runStep(fire({ waitUntil: { counter: 'c' }, minS: 4, maxS: 23 }), g.io);
  assert.deepEqual([d.why, d.secs], ['signal', 4]);
  // cap: never rises -> 23 s, flagged in the line
  g = game({ c: () => 0 }); d = await runStep(fire({ waitUntil: { counter: 'c' }, maxS: 23 }), g.io);
  assert.deepEqual([d.why, d.secs, g.lines[0]], ['cap', 23, 'firing #3 done after 23.0 s (cap) [fire off #3]']);
  // of + slack (sliced pass catching up): 8 queued at 1 s, one run per second from 2 s -> run 8 at 9 s; slack 1 -> 8 s
  const q = { queued: (s: number) => s >= 1 ? 8 : 0, run: (s: number) => Math.max(0, Math.min(8, Math.floor(s) - 1)) };
  g = game(q); d = await runStep(fire({ waitUntil: { counter: 'run', of: 'queued' }, maxS: 30 }), g.io);
  assert.deepEqual([d.why, d.secs], ['signal', 9]);
  g = game(q); d = await runStep(fire({ waitUntil: { counter: 'run', of: 'queued', slack: 1 }, maxS: 30 }), g.io);
  assert.equal(d.secs, 8);
  // nothing queued yet (rise(of) = 0) is not "caught up"
  g = game({ queued: () => 0, run: () => 0 }); d = await runStep(fire({ waitUntil: { counter: 'run', of: 'queued' }, maxS: 5 }), g.io);
  assert.equal(d.why, 'cap');
  // counter list summed: passes + theirs (either path ends the ErrorTrap check)
  g = game({ etspread_passes: () => 0, etspread_theirs: s => s >= 2 ? 1 : 0 });
  d = await runStep(fire({ waitUntil: { counter: ['etspread_passes', 'etspread_theirs'] }, maxS: 23 }), g.io);
  assert.deepEqual([d.why, d.secs], ['signal', 2]);
  // quiet: slow iterations 1.0-1.4 s and 2.0-2.5 s after the call -> 3 s quiet from 2.5 s; minS 4 does not bind
  g = game({}, [[1, 1.4], [2, 2.5]]); d = await runStep(fire({ waitUntil: { quiet: 3000 }, minS: 4, maxS: 23 }), g.io);
  assert.equal(d.why, 'signal'); assert.ok(d.secs >= 5.5 && d.secs < 5.6, `quiet ${d.secs}`);
  assert.ok(!g.calls.includes('patches'), 'quiet alone reads no counters');
  // a short iteration (80 ms) under iterMs is quiet; minS then binds
  g = game({}, [[1, 1.08]]); d = await runStep(fire({ waitUntil: { quiet: 2000 }, minS: 4, maxS: 23 }), g.io);
  assert.ok(d.secs >= 4 && d.secs < 4.1, `iterMs ${d.secs}`);
  // all conds: counter at 2 s, but a slow iteration at 1.5-3 s holds it to 5 s
  g = game({ c: s => s >= 2 ? 1 : 0 }, [[1.5, 3]]); d = await runStep(fire({ waitUntil: [{ counter: 'c' }, { quiet: 2000 }], maxS: 23 }), g.io);
  assert.ok(d.secs >= 5 && d.secs < 5.1, `all ${d.secs}`);
  // on/off picked by the note's arm
  const armed = { on: { counter: 'ours' }, off: { quiet: 1000 } };
  g = game({ ours: s => s >= 6 ? 1 : 0 }); d = await runStep(fire({ note: 'fire on #2', waitUntil: armed, maxS: 23 }), g.io);
  assert.deepEqual([d.secs, g.lines[0]], [6, 'firing #2 done after 6.0 s (signal) [fire on #2]']);
  g = game({ ours: () => 0 }); d = await runStep(fire({ waitUntil: armed, maxS: 23 }), g.io);
  assert.ok(d.secs >= 1 && d.secs < 1.1 && !g.calls.includes('patches'));
  await assert.rejects(runStep({ cmd: 'x', note: 'fire', waitUntil: armed, maxS: 5 }, game({}).io), /needs an arm/);
  // between: the wait runs at ultra, then the given speed; fixed waits keep waitS
  // until: polled after the fixed wait until the result path holds; not met in maxS = throw (fail fast)
  {
    let polls = 0, tu = 0;
    const io: StepIO = { now: () => tu, sleep: async ms => { tu += ms; }, halted: () => false, log: () => {}, step: async () => ({ ok: true, result: { done: false } }),
      ag: async cmd => cmd === 'loop' ? (++polls < 3 ? { ok: false, error: 'no reply' } : { ok: true, result: { done: polls >= 4 } }) : { ok: true, result: {} } };
    await runStep({ cmd: 'loop', waitS: 5, until: { cmd: 'loop', all: [{ path: 'done', equals: true }], everyS: 3, maxS: 60 } }, io);
    assert.deepEqual([polls, tu], [4, 5000 + 3 * 3000]);
    await assert.rejects(runStep({ cmd: 'loop', until: { cmd: 'never', all: [{ path: 'done', equals: true }], everyS: 3, maxS: 9 } }, io), /step loop: never until .* not met in 9 s/);
    // "hollow": the timeout names the condition under test that never happened (profile-world prints "FAIL: hollow repro: ...")
    await assert.rejects(runStep({ cmd: 'loop', until: { cmd: 'never', all: [{ path: 'done', equals: true }], everyS: 3, maxS: 9, hollow: 'no line formed' } }, io),
      /^Error: hollow repro: no line formed; never until .* not met in 9 s: .*\(step loop\)$/);
    // path "": the whole answer, for a bare reflect_call value (clouded-p2-rerun10: path "result" on a bare 0 never held)
    const bare: StepIO = { ...io, ag: async () => ({ ok: true, result: 0 }) };
    await runStep({ cmd: 'loop', until: { cmd: 'left', all: [{ path: '', equals: 0 }], everyS: 3, maxS: 9 } }, bare);
    await assert.rejects(runStep({ cmd: 'loop', until: { cmd: 'left', all: [{ path: 'result', equals: 0 }], everyS: 3, maxS: 9 } }, bare), /not met in 9 s: 0/);
    // matches: a regex on the answer (real recloud-move answers: rc1d placed, rc1e none placed); a later call that places ends the poll
    const mv = 'recloud: move lot=0x[0-9A-F]{16} class [^ ]+ from .* turned';
    assert.equal(condMet({ path: '', matches: mv }, 'recloud: move lot=0x0908001F397A8970 class SoilAutoPlantLime from 488.60,933.14 to 489.78,931.45 turned'), true);
    assert.equal(condMet({ path: '', matches: mv }, 'recloud: move none placed (born baselines 6)'), false);
    assert.equal(condMet({ path: 'x', matches: mv }, undefined), false);
    assert.equal(condMet({ path: '', matches: '"left":0' }, { left: 0 }), true);
    // modalStuck: c13 sv-smoke picker_state answers (modal true 15 min after World.OnWorldLoadFailed); the loading screen of the first load is no dialog
    {
      const st = (modal: boolean, modal_title?: string) => ({ controller: false, model_ready: true, modal, ...(modal_title ? { modal_title } : {}) });
      const fail = 'ModalDialog: World load failed | OK', seen: { title?: string; since?: number } = {};
      assert.equal(modalStuck(seen, st(true, fail), 0), '', 'first sight starts the clock');
      assert.equal(modalStuck(seen, st(true, fail), 59_000), '', 'mutation: under 60 s is no FAIL');
      assert.match(modalStuck(seen, st(true, fail), 61_000), /^dialog up 61 s: ModalDialog: World load failed/, 'a dialog up 61 s fails with its title');
      const ld: { title?: string; since?: number } = {};
      for (const t of [0, 100_000, 300_000]) assert.equal(modalStuck(ld, st(true, 'LoadingScreen: Loading... '), t), '', 'mutation: the loading screen never fails');
      const ch: { title?: string; since?: number } = {};
      modalStuck(ch, st(true, 'A: one'), 0); assert.equal(modalStuck(ch, st(true, 'A: two'), 61_000), '', 'mutation: a new title restarts the clock');
      modalStuck(ch, st(false), 62_000); assert.equal(modalStuck(ch, st(true, 'A: two'), 70_000), '', 'mutation: a closed dialog resets');
      assert.equal(modalStuck({ title: 'x', since: 0 }, st(true), 999_000), '', 'old agent (no modal_title): never fails');
    }
    {
      const at = { ok: true, result: { in_world: false, modal: true, modal_title: 'M: x' } }, s1: { since?: number } = {};
      assert.equal(menuDrop(s1, at, 0), '');
      assert.equal(menuDrop(s1, at, 59_000), '', 'under 60 s is no FAIL');
      assert.match(menuDrop(s1, at, 61_000), /^no load: .* 61 s \(M: x\)$/);
      for (const r of [{ ok: false }, null, { ok: true, result: { in_world: true } }, { ok: true, result: {} }]) { const s2: { since?: number } = {}; menuDrop(s2, at, 0); assert.equal(menuDrop(s2, r, 30_000), ''); assert.equal(menuDrop(s2, at, 61_000), '', 'the clock restarts'); }
    }
    // sameStuck: the 1208w EA France wait (CloudedBornLeft 1 from 13:49:38 to 14:09:51)
    {
      const sd: { v?: string; since?: number } = {};
      assert.equal(sameStuck(sd, 1, 0, 660), '', 'first sight starts the clock');
      assert.equal(sameStuck(sd, 1, 600_000, 660), '', 'mutation: under sameMaxS is no FAIL');
      assert.match(sameStuck(sd, 1, 661_000, 660), /^answer 1 unchanged for 661 s/, 'left 1 for 661 s fails');
      const mv2: { v?: string; since?: number } = {};
      sameStuck(mv2, 3, 0, 660); assert.equal(sameStuck(mv2, 2, 500_000, 660), '', 'mutation: progress restarts the clock');
      assert.equal(sameStuck(mv2, 2, 1_100_000, 660), '', 'mutation: 600 s after the last change is no FAIL');
    }
    // progressSignal: the host signals on real files, the agent one through its path
    {
      const d = mkdtempSync(join(tmpdir(), 'progress-')), log = join(d, 'n.log'), saves = join(d, 'Saves'), sv = join(saves, 'A.sims3');
      try {
        mkdirSync(sv, { recursive: true }); writeFileSync(log, 'ts3fixes: recloud begun recloud\n');
        const io2 = { ag: async () => ({ ok: true, result: { a: { b: 7 } } }), log, saves }, v = async (f: () => Promise<{ value?: unknown }>) => (await f()).value;
        const nl = progressSignal({ cmd: 'native_log', args: { match: '^ts3fixes: recloud ' }, maxS: 75 }, io2);
        assert.equal(await v(nl), 0, 'lines from before the wait do not count');
        appendFileSync(log, 'ts3fixes: recloud stage=walk ms=1.0\nother\n'); assert.equal(await v(nl), 1); assert.equal(await v(nl), 1);
        writeFileSync(log, 'ts3fixes: recloud begun recloud\n'); assert.equal(await v(nl), 2, 'a new, shorter log is read from its start');
        const sm = progressSignal({ cmd: 'saves_mark', maxS: 120 }, io2), v0 = JSON.stringify(await v(sm));
        assert.equal(JSON.stringify(await v(sm)), v0); writeFileSync(join(sv, 'w.nhd'), 'x'); assert.notEqual(JSON.stringify(await v(sm)), v0, 'a written save file moves it');
        assert.equal(await v(progressSignal({ cmd: 'x', path: 'a.b', maxS: 9 }, io2)), 7);
      } finally { rmSync(d, { recursive: true, force: true }); }
    }
    // untilMet (profile runs): sameMaxS fails a stopped value early, a moving one runs on
    {
      let clk = 0, v = 0; const uio = (move: number) => ({ ag: async () => ({ ok: true, result: { minutes_total: v += move } }), sleep: async (ms: number) => { clk += ms; }, now: () => clk, halted: () => false });
      const u: Until1 = { cmd: 'time', all: [{ path: 'minutes_total', atLeast: 100 }], everyS: 20, maxS: 3300, sameMaxS: 180 };
      await assert.rejects(untilMet(u, uio(0)), /unchanged for 200 s \(sameMaxS 180\)/); assert.ok(clk < 300_000, 'early, not at maxS');
      clk = 0; assert.ok(await untilMet(u, uio(5))); assert.ok(clk > 180_000, 'a moving value outlives sameMaxS');
      // delta: counts from the first answer, not from 0 (world-liveness-bp: 2 sim days; the save starts at ~20350)
      const d: Until1 = { cmd: 'time', all: [{ path: 'minutes_total', atLeast: 2880, delta: true }], everyS: 20, maxS: 3300 };
      clk = 0; v = 20350; const r = await untilMet(d, uio(20)); assert.equal(r.result.minutes_total, 20370 + 2880); assert.equal(clk, 144 * 20_000);
      assert.ok(await untilMet({ ...d, all: [{ path: 'minutes_total', atLeast: 2880 }] }, uio(20)), 'without delta the value is absolute'); assert.equal(clk, 144 * 20_000, 'met on the first poll');
      const lines: string[] = []; clk = 0; let polls = 0; await runStep({ cmd: 'time', until: d }, { ...uio(20), step: async () => {}, halted: () => ++polls > 3, log: (l: string) => lines.push(l) } as any);
      assert.ok(lines.some(l => /until NOT met: the window ended/.test(l)) && !lines.some(l => /until met/.test(l)), lines.join('|'));
      await assert.rejects(untilMet({ ...u, progress: { cmd: 'time', maxS: 9 } }, uio(5)), /repro\.ts only/);
    }
    // progressStuck: a re-cloud job answers "recloud: running ..." while it works; its log lines are the signal
    {
      const p: Progress = { cmd: 'native_log', args: { match: '^ts3fixes: recloud ' }, maxS: 75 }, run = { ok: true, value: ['recloud: running recloud'] }, sg = (n: number) => ({ ok: true, value: n });
      let sp: { v?: string; since?: number } = {};
      assert.equal(progressStuck(sp, run, sg(1), 0, p), '');
      assert.equal(progressStuck(sp, run, sg(1), 75_000, p), '', 'at the limit is no FAIL');
      assert.match(progressStuck(sp, run, sg(1), 76_000, p), /^no progress \(native_log .*\): answer .* unchanged for 76 s \(progress\.maxS 75\)$/);
      sp = {}; progressStuck(sp, run, sg(1), 0, p); progressStuck(sp, run, sg(2), 70_000, p);
      assert.equal(progressStuck(sp, run, sg(2), 140_000, p), '', 'a slow wait whose signal moves goes on');
      sp = {}; progressStuck(sp, { ok: true, value: 3 }, sg(1), 0, p); progressStuck(sp, { ok: true, value: 2 }, sg(1), 70_000, p);
      assert.equal(progressStuck(sp, { ok: true, value: 2 }, sg(1), 140_000, p), '', 'its own answer moving is progress');
      for (const [o, g2] of [[{ ok: false }, sg(1)], [run, { ok: false }], [null, sg(1)]] as any[]) {
        sp = {}; progressStuck(sp, run, sg(1), 0, p); progressStuck(sp, o, g2, 60_000, p);
        assert.equal(progressStuck(sp, run, sg(1), 100_000, p), '', 'a silent game restarts the clock');
      }
      assert.equal(progressBad(p, 120), ''); assert.match(progressBad('sims'), /needs/); assert.match(progressBad({ cmd: 'time' }), /needs/);
      assert.match(progressBad(p, 75), /not under/); assert.match(progressBad({ cmd: 'native_log', maxS: 9 }), /args\.match/);
      const st = { n: 0, rest: '' }, re = new RegExp(p.args.match); // lines copied from ts3native.log
      assert.equal(countLines(st, 'ts3fixes: recloud begun recloud:0x6C11001BA64BDAF0\r\nts3fixes: recl', re), 1);
      assert.equal(countLines(st, 'oud begun recloud:0x6C11001BA64BDAF0\nts3fixes: pagein-cost lot=0x7D6F001A00D62480 objects=1\n', re), 2, 'split line once, other lines not');
      assert.equal(countLines({ n: 0, rest: '' }, 'ab\ncd', /cd/), 0, 'an unfinished line waits');
    }
    // notEquals (npcloopexit-venue arrival: the lot is not the one the Sim started on); a missing or null value (in transit) is not "another lot"
    assert.equal(condMet({ path: 'lot', notEquals: 'Home' }, 'Hogan\'s'), true);
    assert.equal(condMet({ path: 'lot', notEquals: 'Home' }, 'Home'), false);
    assert.equal(condMet({ path: 'lot', notEquals: 'Home' }, null), false);
    assert.equal(condMet({ path: 'lot', notEquals: 'Home' }, undefined), false);
    { // fill: runSteps hands every step through io.fill just before it runs (a kept {{name}} reaches until and args)
      const seen: unknown[] = [];
      await runSteps([{ cmd: 'a', args: { x: '{{k}}' } }], { ...io, fill: s => ({ ...s, args: { x: 'filled' } }), step: async s => { seen.push(s.args); return { ok: true }; } });
      assert.deepEqual(seen, [{ x: 'filled' }]);
    }
    const answers = ['recloud: move none placed (born baselines 6) skips 0908001F397A8970 pending routes',
      'recloud: move lot=0x0908001F397A8970 class SoilAutoPlantLime from 488.60,933.14 to 489.78,931.45 turned'];
    const seq: StepIO = { ...io, ag: async () => ({ ok: true, result: answers.shift() }) };
    await runStep({ cmd: 'loop', until: { cmd: 'mv', all: [{ path: '', matches: mv }], everyS: 3, maxS: 9 } }, seq);
    assert.equal(answers.length, 0);
  }
  g = game({}); d = await runStep({ cmd: 'strand_many', waitS: 3, between: 'normal' }, g.io);
  assert.deepEqual([d.why, d.secs, g.calls], ['fixed', 3, ['set_speed ultra', 'set_speed normal']]);
  // saveCheckMs (save-written.ts): the save check's time is part of waitS, never added to it
  for (const [spent, left] of [[7000, 23000], [40000, 0]]) {
    const slept: number[] = []; let clk = 0;
    const x = await runStep({ cmd: 'save_game', waitS: 30 }, { ag: async () => ({}), step: async () => { clk += spent; return { ok: true, saveCheckMs: spent }; }, sleep: async (ms: number) => { slept.push(ms); clk += ms; }, now: () => clk, halted: () => false } as any);
    assert.deepEqual(slept, [left]); assert.equal(x.secs, Math.max(30, spent / 1000));
  }
  // runSteps: after the window end, stop at a step with an until (or right after one the end cut); fixed-wait steps run on
  {
    const ran: string[] = [], logs: string[] = [];
    let halt = false;
    const io: StepIO = { now: () => 0, sleep: async () => {}, halted: () => halt, log: l => logs.push(l),
      step: async s => { ran.push(s.cmd); if (s.cmd === 'fire1') halt = true; return { ok: true, result: { met: true } }; }, ag: async () => ({ ok: true, result: { met: true } }) };
    const u = { cmd: 'state', all: [{ path: 'met', equals: true }] };
    assert.equal(await runSteps([{ cmd: 'a' }, { cmd: 'b', waitS: 1 }], io), 2);
    ran.length = 0;
    assert.equal(await runSteps([{ cmd: 'place1', until: u }, { cmd: 'fire1', until: u }, { cmd: 'cancel1', until: u }, { cmd: 'place2', until: u }, { cmd: 'fire2' }], io), 2);
    assert.deepEqual(ran, ['place1', 'fire1']);
    assert.match(logs.at(-1)!, /stop at the window end: 2 of 5 run/);
    ran.length = 0;  // halted already: fixed-wait steps still run, the first until step stops them
    assert.equal(await runSteps([{ cmd: 'x', waitS: 1 }, { cmd: 'place2', until: u }, { cmd: 'fire2' }], io), 1);
    assert.deepEqual(ran, ['x']);
    // a fixed wait past the window end is cut there; the fixed-wait steps after it run without waiting, an until step stops them
    ran.length = 0; logs.length = 0; halt = false;
    let naps = 0;
    const cio: StepIO = { ...io, sleep: async () => { if (++naps >= 3) halt = true; } };
    assert.equal(await runSteps([{ cmd: 'trap', waitS: 1380 }, { cmd: 'read' }, { cmd: 'b', waitS: 5 }, { cmd: 'c' }, { cmd: 'place', until: u }, { cmd: 'd' }], cio), 4);
    assert.deepEqual([ran, naps], [['trap', 'read', 'b', 'c'], 3]);
    assert.deepEqual(logs, ['step trap: wait cut at the window end', 'repro steps stop at the window end: 4 of 6 run (an until / waitUntil after the end is skipped, the next step would act unsettled)']);
  }
  // taskDone: needs the profiler's records
  await assert.rejects(runStep(fire({ waitUntil: { taskDone: 'Ts3Fixes.EaSpreadNow' }, maxS: 5 }), game({}).io), /io.taskDone/);
  g = game({}); g.io.taskDone = async (_n, since) => g.io.now() - since >= 3000;
  d = await runStep(fire({ waitUntil: { taskDone: 'Ts3Fixes.EaSpreadNow' }, maxS: 23 }), g.io);
  assert.deepEqual([d.why, d.secs], ['signal', 3]);
  // a loop with adaptive firings: capped steps in the stop line
  g = game({ c: () => 0 });
  r = await runLoop(checkLoop({ steps: [{ cmd: 'fire', waitUntil: { counter: 'c' }, maxS: 2 }], arms: ['off', 'on'], until: { events: 2 } }), 60000, g.io);
  assert.deepEqual([r.why, r.capped, g.lines], ['rule', 2, ['firing #1 done after 2.0 s (cap) [fire off #1]', 'firing #2 done after 2.0 s (cap) [fire on #2]']]);
  assert.ok(stopLine(r, { events: 2 }).endsWith('rule 2 events; 2 steps capped)'));
  // validation
  { // armWait: a short simMinutes wait fails, others cap; repro.ts (capFails) fails on every cap
    const slow = game({ minutes_total: s => 1000 + Math.max(0, s) });
    await assert.rejects(runStep({ cmd: 'x', waitUntil: { simMinutes: 400 }, maxS: 30 }, slow.io), /step x waitUntil .*simMinutes.* not met in 30 s: (29|30)\.\d Sim minutes passed/);
    const still = game({ minutes_total: s => 1000 + Math.min(5, Math.max(0, s)) });
    await assert.rejects(runStep({ cmd: 'x', waitUntil: { simMinutes: 400 }, maxS: 180, sameMaxS: 20 }, still.io), /Sim clock answer 1005 unchanged for 2\d s \(sameMaxS 20\)/);
    const none = game({});
    await assert.rejects(runStep({ cmd: 'x', waitUntil: { simMinutes: 4 }, maxS: 18 }, { ...none.io, ag: async () => ({ ok: false, error: 'silent' }) }), /no Sim clock/);
    const quietCap = game({ c: () => 0 });
    await assert.rejects((await armWait({ cmd: 'x', waitUntil: { counter: 'c' }, maxS: 9 }, quietCap.io, [], true)).wait(), /not met in 9 s$/);
    assert.equal((await (await armWait({ cmd: 'x', waitUntil: { counter: 'c' }, maxS: 9 }, quietCap.io)).wait()).why, 'cap');
  }
  { // ignoredKeys: what a runner passes over
    const ig = (s: any, run: 'repro' | 'prof' = 'repro') => ignoredKeys({ steps: [s] }, run);
    assert.deepEqual(ig({ cmd: 'a', args: {}, waitS: 1, timeoutS: 9, until: { cmd: 'b', all: [{ path: 'x', equals: 1 }], sameMaxS: 5 } }), []);
    assert.deepEqual(ig({ cmd: 'a', waitUntl: 1 }), ['step 0 a: waitUntl']);
    assert.deepEqual(ig({ cmd: 'a', pausesClock: true }), ['step 0 a: pausesClock']); assert.deepEqual(ig({ cmd: 'a', pausesClock: true }, 'prof'), []);
    assert.deepEqual(ig({ cmd: 'a', soft: true }, 'prof'), ['step 0 a: soft']);
    assert.deepEqual(ig({ cmd: 'a', maxS: 5 }), ['step 0 a: maxS without waitUntil']);
    const hh = (n: number) => ig({ cmd: 'make_household', args: { sims: Array(n).fill({}) } }).length;
    assert.deepEqual([1, 2, 8, 9].map(hh), [1, 0, 0, 1], 'make_household takes 2 to 8 Sims'); assert.equal(ig({ cmd: 'make_household' }).length, 1);
    assert.deepEqual(ig({ cmd: 'a', hollow: 't' }), ['step 0 a: hollow without mustMatch']);
    assert.deepEqual(ig({ cmd: 'a', until: { cmd: 'b', all: [{ path: 'x', atLeast: 1, atMost: 3 }] } }), ['step 0 a until.all x: only one of atLeast, atMost is tested']);
    assert.deepEqual(ig({ cmd: 'a', until: { cmd: 'b', all: [], every: 3 } }), ['step 0 a until: every']);
    assert.deepEqual(ig({ cmd: 'a', keep: { l: 'lot' }, until: { cmd: 'b', all: [], moves: { times: 2, minM: 0.05 } } }), []); // walk-target.ts
    assert.deepEqual(ig({ cmd: 'a', until: { cmd: 'b', all: [], moves: { time: 2 } } }), ['step 0 a until.moves: time']);
    assert.deepEqual(ig({ cmd: 'a', keep: { l: 'lot' } }, 'prof'), []);
    assert.deepEqual(ig({ cmd: 'a', expectError: 'no', waitS: 3 }), ['step 0 a: until / mustMatch / waitUntil / waitS after expectError']);
    assert.deepEqual(ig({ cmd: 'clouded_sweep', args: { reload: [{ cmd: 'load_world', optional: true }, { cmd: 'reflect_call', soft: true }] } }), ['step 0 clouded_sweep reload 0 load_world: optional']);
    assert.match(ig({ cmd: 'a', waitUntil: { simMinutes: 4 } })[0], /maxS/);
    const lp = { loop: { steps: [{ cmd: 'f', count: {} }] }, cleanup: [{ cmd: 'c', until: {} }] };
    assert.deepEqual(ignoredKeys(lp, 'prof'), ['cleanup 0 c: until']); assert.equal(ignoredKeys(lp, 'repro')[0], 'loop: only profile-world.ts runs it');
    // "$on" outside loop step args reaches the game as text; other "$" texts (regexes, prose) are meant
    for (const run of ['repro', 'prof'] as const) {
      assert.match(ig({ cmd: 'patches', args: { a: '$on' } }, run)[0], /^step 0 patches: "\$on" is filled in only in loop step args/);
      assert.equal(ig({ cmd: 'x', args: { n: [{ h: '$on:2:1' }] } }, run).length, 1);
      assert.equal(ig({ cmd: 'x', until: { cmd: 'patches', args: { a: '$on' }, all: [] } }, run).length, 1);
      assert.deepEqual(ig({ cmd: 'x', args: { a: true, re: 'problems=0( |$)', t: 'say "$on"' }, mustMatch: '^on$' }, run), []);
      assert.equal(ignoredKeys({ steps: [], cleanup: [{ cmd: 'patches', args: { a: '$on' } }] }, run).length, 1);
    }
    const lo = (s: any) => ignoredKeys({ loop: { steps: [s] } }, 'prof');
    assert.deepEqual(lo({ cmd: 'patches', args: { a: '$on', b: '$on:2:1' } }), []);
    assert.equal(lo({ cmd: 'x', args: { a: '$on:2' } }).length, 1); assert.equal(lo({ cmd: 'x', until: { cmd: 'y', args: { a: '$on' }, all: [] } }).length, 1);
    assert.deepEqual(showKeys({ ab: 1, c: 2 }, 'a'), { ab: 1 });
    const { readFileSync: rd } = await import('node:fs');
    for (const f of ['repro.ts', 'profile-world.ts', 'queue.ts']) assert.match(rd(new URL('./' + f, import.meta.url), 'utf8'), /ignoredKeys\((e|r|reproEntry), /, `${f} checks the step keys`);
    const rs = rd(new URL('./repro.ts', import.meta.url), 'utf8').replace(/^\s*\/\/ mutant:.*$/gm, '');
    for (const t of ['if (ignored.length) {', 'const waited = await armed.wait(spentMs)', '}, [], true)']) assert.ok(rs.includes(t), `repro.ts: ${t}`);
  }
  assert.throws(() => checkStep({ cmd: 'x', waitUntil: { simMinutes: 9 }, maxS: 5, sameMaxS: 5 }), /sameMaxS/);
  assert.throws(() => checkStep({ cmd: 'x', waitUntil: { quiet: 9 }, maxS: 5, sameMaxS: 3 }), /sameMaxS/);
  assert.throws(() => checkStep({ cmd: 'x', waitUntil: { quiet: 1000 } }), /maxS/);
  assert.throws(() => checkStep({ cmd: 'x', waitUntil: { quiet: 1000 }, maxS: 5, minS: 6 }), /minS/);
  assert.throws(() => checkStep({ cmd: 'x', waitUntil: { counters: 'a' }, maxS: 5 }), /bad waitUntil/);
  assert.throws(() => checkStep({ cmd: 'x', waitUntil: [], maxS: 5 }), /empty/);
  assert.throws(() => checkStep({ cmd: 'x', note: 'fire', waitUntil: armed, maxS: 5 }), /arm in the note/);
  assert.throws(() => checkStep({ cmd: 'x', waitS: 1, waitUntil: { quiet: 1 }, maxS: 5, between: 'ultra' }), /between/);
  // every waitUntil in repros.json is well formed (plain steps and loop bodies)
  const { readFileSync } = await import('node:fs');
  const repros = JSON.parse(readFileSync(new URL('./repros.json', import.meta.url), 'utf8')) as any[];
  // docs/202 D repros (fix names unseenfbpre / unseenroute): crowd_do must not offer Sit or Read, whose plans are not D followers
  // (Sit plans in PlanToUnusedPart): a lot that only offers them made 2026-10-31 ip-ur-walk-across-loop act 2 times, not >= 10
  for (const e of repros) {
    if (!/unseenfbpre|unseenroute/.test(String(e.fix))) continue;
    const doSteps = [...(e.steps ?? []), ...(e.loop?.steps ?? [])].filter((s: any) => s.cmd === 'crowd_do');
    for (const s of doSteps) assert.ok(!/(^|\|)(Sit|Read)(\||$)/.test(String(s.args?.interaction)), `${e.id}: crowd_do offers Sit / Read (not a D follower)`);
  }
  // set_speed takes the agent's speeds only ("fastest" failed every rh-* repro at the step, clouded-integ-1205c sv-rhaway-sp)
  const badSpeed = (e: any) => [...(e.steps ?? []), ...(e.loop?.steps ?? [])].filter((s: any) => s.cmd === 'set_speed' && !['pause', 'normal', 'fast', 'ultra', 'skip'].includes(s.args?.speed)).length;
  assert.equal(badSpeed({ steps: [{ cmd: 'set_speed', args: { speed: 'fastest' } }] }), 1);
  assert.equal(badSpeed({ loop: { steps: [{ cmd: 'set_speed', args: { speed: 'ultra' } }] } }), 0);
  for (const e of repros) assert.equal(badSpeed(e), 0, `${e.id}: set_speed speed must be pause, normal, fast, ultra or skip`);
  // a save_result that expects the refusal needs expectRefused on its save_game, else repro.ts fails the job there (pet-recreate-rerun3-1223)
  const unmarkedRefusal = (e: any) => (e.steps ?? []).filter((s: any, i: number) => s.cmd === 'save_game' && !s.expectRefused
    && e.steps[i + 1]?.cmd === 'save_result' && /refused the save/.test(String(e.steps[i + 1].mustMatch))).length;
  const refused = { cmd: 'save_result', mustMatch: '"error":"[^"]*refused the save' };
  assert.equal(unmarkedRefusal({ steps: [{ cmd: 'save_game' }, refused] }), 1);
  assert.equal(unmarkedRefusal({ steps: [{ cmd: 'save_game', expectRefused: true }, refused, { cmd: 'save_game' }, { cmd: 'save_result', mustMatch: '"state":"ok"' }] }), 0);
  for (const e of repros) assert.equal(unmarkedRefusal(e), 0, `${e.id}: save_game before a refused save_result needs "expectRefused": true`);
  for (const e of repros) assert.deepEqual(ignoredKeys(e, 'prof').filter(x => x.includes('$on')), [], `${e.id}: "$on" outside loop step args`);
  let adaptive = 0;
  for (const e of repros) {
    for (const s of e.steps ?? []) if (s.waitUntil) { checkStep(s); adaptive++; }
    if (e.loop) {
      checkLoop(e.loop); adaptive += e.loop.steps.filter((s: any) => s.waitUntil).length;
      const unmarked = e.loop.steps.filter((s: any) => typeof s.setup !== 'boolean').map((s: any) => s.cmd);
      assert.equal(unmarked.length, 0, `${e.id}: loop steps without setup: true/false: ${unmarked.join(', ')}`);
    }
  }
  // A/B loop queues (docs/168 §7): freeze-measure.json's measurement settings, and a loopRule with minFirings on every loop job
  const MEASURE: Record<string, number> = { 'Harness.ForegroundRender': 1, 'HitchAttr.Enabled': 1, 'HitchAttr.Holders': 1, 'RouteJobPhases.Enabled': 1, 'RouteJobPhases.SyncPlans': 1 };
  let abJobs = 0;
  for (const q of ['route-hitch-loops', 'script-hitch-loops', 'overwatch-loop2']) {
    for (const j of JSON.parse(readFileSync(new URL(`./queues/${q}.json`, import.meta.url), 'utf8')).jobs) {
      const p = j.run?.profile ?? {}, at = `${q} ${j.id}`;
      for (const [k, v] of Object.entries(MEASURE)) assert.equal(j.ini?.[k], v, `${at}: ini ${k} must be ${v}`);
      assert.ok(p.noSamplers === true && !p.noFrames && !p.noProf && j.asi === 'game-copy/ts3native.asi.0332', `${at}: noSamplers, frames + profiler on, asi 0332`);
      const e = repros.find(x => x.id === p.repro);
      if (e?.loop) {
        const l = withRule(e.loop, p.loopRule);
        assert.ok(l.until.minFirings! >= 10, `${at}: loopRule.until.minFirings >= 10 for an A/B verdict`);
        assert.ok((l.maxMinutes ?? p.minutes) <= p.minutes && (j.timeoutMin ?? 60) >= p.minutes + 10, `${at}: loop cap within minutes, timeoutMin >= minutes + 10`);
      }
      abJobs++;
    }
  }
  { // soft steps (docs/370 §37)
    const f: string[] = [];
    assert.equal(softGate(f, { cmd: 'a' }, 3, 'FAIL: x'), false); assert.deepEqual(f, [], 'a hard step is not recorded');
    assert.equal(softGate(f, { cmd: 'reflect_call', soft: true }, 13, '12:00:00 FAIL: hollow repro: no spawn'), true);
    assert.equal(softGate(f, { cmd: 'reflect_call', soft: true }, 20, 'FAIL: roundtrip differs 2'), true);
    assert.equal(softGate(f, { cmd: 'camera', soft: 'ok' }, 10, 'FAIL: step failed'), true); assert.equal(f.length, 2, 'soft ok is not recorded');
    assert.deepEqual(f, ['step 13 reflect_call: hollow repro: no spawn', 'step 20 reflect_call: roundtrip differs 2']);
    assert.match(softVerdict('PASS', f), /^FAIL: 2 soft step failure\(s\): step 13 .*step 20 /);
    assert.equal(softVerdict('PASS', []), 'PASS');
    assert.match(softVerdict('FAIL: 1 stuck', f), /^FAIL: 1 stuck \(\+2 soft/);
    const src = readFileSync(new URL('./repro.ts', import.meta.url), 'utf8').replace(/^\s*\/\/ mutant:.*$/gm, ''); // repro.ts must route every step failure through the gate
    for (const t of ["bad(s, stepNo, 'FAIL: ' + (s.preNeed ? `HOLLOW-PRE ${s.preNeed}: ` : '') + mm)", "bad(s, stepNo, 'FAIL: step failed')", 'softVerdict(verdict, softFails)', "if (vf) await bad(s, stepNo, 'FAIL: ' + vf);", 'if (!last?.ok) seenSame.since = undefined;', 'const same = u.sameMaxS && last?.ok ? sameStuck(', 'if (same && await bad(s, stepNo,'])
      assert.ok(src.includes(t), `repro.ts lost soft-step wiring: ${t}`);
    assert.ok(!/await fail\('FAIL: (step failed|' + mm)/.test(src), 'a hard fail() beside the soft gate');
  }
  { // sameMaxS: an unchanged answer fails early, a change or a silent game restarts the clock
    const sd: { v?: string; since?: number } = {};
    assert.equal(sameStuck(sd, 1, 0, 60), ''); assert.equal(sameStuck(sd, 1, 60_000, 60), '', 'at the limit is no FAIL');
    assert.match(sameStuck(sd, 1, 61_000, 60), /^answer 1 unchanged for 61 s \(sameMaxS 60\)/);
    assert.equal(sameStuck(sd, 2, 62_000, 60), ''); assert.equal(sameStuck(sd, 2, 110_000, 60), '', 'a change restarts the clock');
    const poll = (answers: (number | null)[]) => { let t = 0, i = 0;
      return untilMet({ cmd: 'x', all: [{ path: 'hour', atLeast: 7 }], everyS: 30, maxS: 600, sameMaxS: 60 }, { now: () => t, halted: () => false, sleep: async (ms: number) => { t += ms; },
        ag: async () => { const a = answers[Math.min(i++, answers.length - 1)]; return a === null ? { ok: false, error: 'silent' } : { ok: true, result: { hour: a } }; } } as any); };
    await assert.rejects(poll([3]), /answer 3 unchanged for 90 s/);
    assert.equal((await poll([3, 3, 3, 4, 4, 4, 5, 5, 5, 7])).result.hour, 7);
    assert.equal((await poll([3, 3, null, 3, 3, null, 3, 7])).result.hour, 7, 'silence restarts the clock');
  }
  { // refusal classes: every table line classifies to its own entry, real lines of each class, unlisted text is unknown
    for (const e of REFUSALS) assert.equal(classifyRefusal(e.line).cls, e.cls, `table line ${e.line}`);
    const want: [string, RefusalClass][] = [
      ['the intro tutorial is running', 'permanent'], ["unknown command 'foo'", 'permanent'], ['world must be france, china or egypt', 'permanent'],
      ["the active household accepts roommates: EA's roommate story actions would touch it", 'permanent'],
      ["no reply to 'spawn_sims' (game paused, loading or blocked?)", 'transient'], ['busy (queue 3)', 'transient'],
      ['a world switch is already running', 'transient'], ['not in live mode (state CASState)', 'transient'], ['no active household', 'transient'],
      ['the game refused to add moodlet Excited (wrong age/occult, or blocked by another moodlet)', 'unknown'], ['', 'unknown']];
    for (const [t, c] of want) assert.equal(classifyRefusal(t).cls, c, `refusal ${t}`);
  }
  { // a hollow until stays hollow on every stop that says its condition never came: sameMaxS (fires first when sameMaxS < maxS) and maxS
    assert.equal(hollowTag({ hollow: 'no Sim left the lot' }), 'hollow repro: no Sim left the lot; '); assert.equal(hollowTag({}), '');
    const run = (answers: number[], x: Partial<Until1>) => { let t = 0, i = 0;
      return untilMet({ cmd: 'x', all: [{ path: 'hour', atLeast: 7 }], everyS: 30, maxS: 600, ...x }, { now: () => t, halted: () => false, sleep: async (ms: number) => { t += ms; },
        ag: async () => ({ ok: true, result: { hour: answers[Math.min(i++, answers.length - 1)] } }) } as any).then(() => 'met', (e: Error) => e.message); };
    const hs = await run([3], { sameMaxS: 60, hollow: 'no Sim left the lot' });
    assert.match(hs, /^hollow repro: no Sim left the lot; x until .*answer 3 unchanged for 90 s \(sameMaxS 60\)$/, 'hollow step on sameMaxS: HOLLOW with its text');
    assert.ok(HOLLOW.test(hs));
    const ns = await run([3], { sameMaxS: 60 });
    assert.match(ns, /^x until .*answer 3 unchanged for 90 s/, 'non-hollow step on sameMaxS: a plain FAIL');
    assert.ok(!HOLLOW.test(ns));
    const hm = await run([3, 4, 5, 6], { hollow: 'no Sim left the lot', maxS: 60 });
    assert.match(hm, /^hollow repro: no Sim left the lot; x until .* not met in 60 s/, 'maxS stop keeps the hollow text');
    assert.ok(!HOLLOW.test(await run([3, 4, 5, 6], { maxS: 60 })), 'non-hollow maxS stop: a plain FAIL');
    assert.equal(await run([3, 4, 7], { sameMaxS: 60, hollow: 'h' }), 'met', 'a met wait never reads hollow');
    let tt = 0; // runStep keeps the hollow text first (queue / verdict read "hollow repro: "), naming the step after it
    await assert.rejects(runStep({ cmd: 'go', until: { cmd: 'x', all: [{ path: 'hour', atLeast: 7 }], everyS: 30, maxS: 600, sameMaxS: 60, hollow: 'h' } } as any,
      { now: () => tt, halted: () => false, sleep: async (ms: number) => { tt += ms; }, step: async () => null, ag: async () => ({ ok: true, result: { hour: 3 } }) } as any), /^Error: hollow repro: h; x until .* \(step go\)$/);
    const src = readFileSync(new URL('./repro.ts', import.meta.url), 'utf8').replace(/^\s*\/\/ mutant:.*$/gm, ''); // repro.ts's own until loop: both stops carry hollowTag
    assert.ok(src.includes('if (same && await bad(s, stepNo, `${stamp()} FAIL: ${hollowTag(u)}${s.cmd} until ${JSON.stringify(u.all)}: ${same}`))'), 'repro.ts sameMaxS stop carries hollowTag');
    assert.ok(src.includes('* 1000 && await bad(s, stepNo, `${stamp()} FAIL: ${hollowTag(u)}${s.cmd} until ${JSON.stringify(u.all)} not met in'), 'repro.ts maxS stop carries hollowTag');
    assert.ok(src.includes('return `${hollowTag(u)}${s.cmd} until not met in'), 'repro.ts reload until carries hollowTag');
  }
  assert.equal(stepFailText('sim_visit_lot', "no lot named 'Deep-Fried Diner'"), "hollow repro: step sim_visit_lot: no lot named 'Deep-Fried Diner' (this world has no such lot)");
assert.ok(HOLLOW.test(stepFailText('crowd_visit_lot', "no lot matching 'x' (see list_lots)")));
assert.equal(stepFailText('sim_visit_lot', 'no lot named x'), 'repro step sim_visit_lot failed: no lot named x'); // no quote: not the agent's text
assert.ok(HOLLOW.test(stepFailText('sim_visit_lot', 'no community lot whose visit test passes for Tiara Angelista')));
assert.ok(!HOLLOW.test(stepFailText('sim_visit_lot', 'no community lot for Tiara')));
assert.equal(stepFailText('place_sim', 'no Sim named Bob'), 'repro step place_sim failed: no Sim named Bob');
console.log(`repro-loop selftest: PASS (${adaptive} adaptive steps in repros.json valid; ${abJobs} A/B queue jobs carry the measurement settings)`);
}
