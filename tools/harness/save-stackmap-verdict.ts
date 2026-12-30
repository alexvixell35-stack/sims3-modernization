// Verdict of the savestackmap removal test (queues save-stackmap-1214-ea|steam, docs/handoff/save-stack-map-1214.md): the queue gates judge one
// job, this script compares the loads with each other.
//   node tools/harness/save-stackmap-verdict.ts [--household=<name>,<name>] <van make> <van load> <off make> <off removed> <off kept> <on make> <on removed> <on kept> <off ts3native> <on ts3native>
//   node tools/harness/save-stackmap-verdict.ts --dump <off make> <off ts3native>    our frames on the stacks, right after that job
//   node tools/harness/save-stackmap-verdict.ts --walkhand <on make ts3native> <on kept ts3native>    did a handed walk style survive the save (docs/1016 section 15.4); exit 0 found, 1 lost, 2 nobody walked home
//   node tools/harness/save-stackmap-verdict.ts --gate <ts3native> [--arm pick|fallback]    R12 venue gate (repro venue-gate-save): no gate frame on the saved stacks
//   node tools/harness/save-stackmap-verdict.ts --self-check
// The arguments are the queue's job logs (probe-out/queue/<queue>-<date>-<job>.log) and, of the two make jobs of our mod, the *-ts3native.log. van = never our mod, off = our mod with savestackmap off,
// on = switch on; removed = loaded without our mod, kept = loaded with it. Everything is read at pause right before the save and after the load.
// A household Sim busy at the save must be in the same interaction after the load unless the unmodded game's same Sim is not either
// (review F7) [guess: that sims_activity at pause after a load shows the restored interaction; first game run confirms].
// A Sim of the save must have a description after the load (list_sims scope world), a household Sim must be in the world too. Another
// Sim without an object is listed, not failed: the game does that itself. EA's Car.OnRemoveSimFromVehicle puts a taxi driver back in the
// pool of drivers and destroys his object when the passenger leaves the car, and takes him from the pool for the next taxi
// (queue save-stackmap-who-1215-ea, 2026-12-15: gone right after the load, at the wheel of another taxi about 10 s later; in the
// unmodded game the same driver goes when his passenger gets out).
// The switch-on save's lines per stack (`savestackmap stack:`, SaveStackHooks.cs SmStackLine): every household Sim (the active
// household in the on make job's sims_activity, or --household; the repro's Bo and Gale SaveSm) needs a mapped stack. A household
// stack written as today (not reviewed, holds a change, wrong position, ...) = FAIL naming the Sim, the result and the hook (by=); a
// household Sim with no stack line, or only "no hook frame", and a save without any such line (a build before them) = NOT PROVEN;
// fewer than 8 mapped stacks in the summary line (the queue's rule) = NOT PROVEN.
// Exit: 0 PASS, 1 FAIL, 2 NOT PROVEN (an answer is missing or cut, too few busy Sims, no frame of ours on a household stack or on another
// one, or the switch-off save restarts no household Sim or no other Sim).
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { CHOSEN } from './walk-target.ts';
// mutant: ["household restart not judged","if (l.resetHh > van.loads[0].resetHh)","if (false)"]
// mutant: ["restart with the mod not judged","if (kept.resetOther > van.loads[0].resetOther)","if (false)"]
// mutant: ["the switch changes nothing","if (removed.resetOther >= offRemoved.resetOther)","if (false)"]
// mutant: ["lost Sims not judged","if (gone.length)","if (false)"]
// mutant: ["household Sim the reference loses too is excused","!refLost.has(n) || hh.has(n)","!refLost.has(n)"]
// mutant: ["household Sim out of the world not judged","if (hhAway.length)","if (false)"]
// mutant: ["Sim without an object not listed","if (away.length)","if (false)"]
// mutant: ["cut description list accepted","if (d.length >= 500)","if (false)"]
// mutant: ["missing objects not judged","if (drop > refDrop)","if (false)"]
// mutant: ["no household Sim to save passes","if (offRemoved.resetHh <= van.loads[0].resetHh)","if (false)"]
// mutant: ["no other Sim to save passes","if (offRemoved.resetOther <= van.loads[0].resetOther)","if (false)"]
// mutant: ["household stack without our frame passes","if (!d.hh)","if (false)"]
// mutant: ["other stacks without our frame pass","if (!d.other)","if (false)"]
// mutant: ["household stacks counted as others","hh.has(s.task) ? 'hh' : 'other'","'other'"]
// mutant: ["the game's frames counted as ours","/^Ts3Fixes\\./.test(n)","true"]
// mutant: ["cut dump accepted","if (stacks.length >= DUMP_MAX)","if (false)"]
// mutant: ["dump without a household Sim's stack accepted","if (!stacks.some(s => hh.has(s.task)))","if (false)"]
// mutant: ["quiet town passes","if (a.make.busy < BUSY)","if (false)"]
// mutant: ["unarmed reset count accepted","if (!c.resets_armed)","if (false)"]
// mutant: ["cut Sim list accepted","if (sims.length >= 400)","if (false)"]
// mutant: ["household interaction not judged","if (stop.length)","if (false)"]
// mutant: ["household interaction the reference drops too is not excused","filter(n => !refStop.has(n))","filter(n => true)"]
// mutant: ["a make job without the route-tested walk passes","if (w.length !== 1) throw","if (false) throw"]
// mutant: ["stack lines not read","if (m) r.lines.push","if (false) r.lines.push"]
// mutant: ["cut stack lines not counted","if (more) r.more += Number(more[1]);",""]
// mutant: ["summary not read","if (sum) r.mapped = Number(sum[1]);",""]
// mutant: ["a save without stack lines passes","if (!st.lines.length) {","if (false) {"]
// mutant: ["count rule dropped","else if (st.mapped < MIN_MAPPED)","else if (false)"]
// mutant: ["no summary passes","if (st.mapped === null) hollow","if (false) hollow"]
// mutant: ["household Sim without a line passes","if (!own.length) { hollow","if (false) { hollow"]
// mutant: ["another Sim's line counts","st.lines.filter(l => l.sim === n)","st.lines.filter(l => true)"]
// mutant: ["household stack not mapped passes","if (not.length) bad","if (false) bad"]
// mutant: ["no hook frame counts as mapped","else if (!own.some(l => l.result === 'mapped'))","else if (false)"]
// mutant: ["no hook frame fails","l.result !== 'mapped' && l.result !== 'no hook frame'","l.result !== 'mapped'"]
// mutant: ["stack rule not in the verdict","bad.push(...sv.bad); hollow.push(...sv.hollow);",""]
// mutant: ["--household ignored","hhOpt ? hhOpt.split(',').map(x => x.trim()).filter(Boolean) : on.make.household","on.make.household"]

const BUSY = 20; // "many busy Sims"
const DUMP_MAX = 300; // kSdStacks in SaveStackDump.cs: the dump stops there
type SimRow = { id: string; name: string; interaction: string | null; active_household: boolean };
export type Walk = { candidate: number; routeM: number; speed: string };
export type Snap = { names: string[]; descs: string[]; household: string[]; busy: number; objects: number; resetHh: number; resetOther: number; acts: Record<string, string | null>; walk?: Walk };
export type Arm = { name: string; make: Snap; loads: Snap[] };
export type Dump = { hh: number; other: number; stacks: number; unknown: number; top: string[] }; // hh, other: stacks with a frame of ours

function answer(log: string, cmd: string): any {
  const l = log.split(/\r?\n/).map(x => new RegExp(`\\bstep ${cmd} \\{[^}]*\\}: (.*)$`).exec(x)?.[1]).filter(x => x !== undefined);
  if (l.length !== 1) throw new Error(`need 1 ${cmd} answer, found ${l.length}`);
  return JSON.parse(l[0]!); // a cut or failed answer throws: no verdict
}
// The household walk of a make job (walk-target.ts): exactly one chosen candidate, else the walk at the save is not the route-tested one
// (findings c7707532475: an untested far lot never started). The speed is the one repro.ts until.moves measured, for the note.
export function walkOf(log: string): Walk {
  const lines = log.split(/\r?\n/), w = lines.map(x => CHOSEN.exec(x)).filter(x => x !== null);
  if (w.length !== 1) throw new Error(`need 1 walk_target chosen line, found ${w.length}`);
  const v = lines.map(x => /moved on \d+ polls in a row: [\d.]+ m in [\d.]+ s \(([\d.]+) m\/s\)/.exec(x)?.[1]).filter(x => x !== undefined);
  return { candidate: Number(w[0]?.[1]), routeM: Number(w[0]?.[2]), speed: v.length === 1 ? `${v[0]} m/s` : 'not measured' };
}
export function snap(log: string, load: boolean): Snap {
  const c = answer(log, 'save_census'), sims = answer(log, 'sims_activity') as SimRow[], o = answer(log, 'object_types');
  if (load) if (!c.resets_armed) throw new Error('the restart counter was not armed before the load');
  if (sims.length >= 400) throw new Error('the Sim list is cut at 400');
  const d: { name: string }[] = load ? answer(log, 'list_sims') : [];
  if (d.length >= 500) throw new Error('the description list is cut at 500');
  return { names: sims.map(s => s.name), descs: d.map(s => s.name), household: sims.filter(s => s.active_household).map(s => s.name), busy: sims.filter(s => s.interaction).length, objects: o.total, resetHh: c.reset_household, resetOther: c.reset_other, acts: Object.fromEntries(sims.map(s => [s.name, s.interaction ?? null])), ...(load ? {} : { walk: walkOf(log) }) };
}
export const arm = (name: string, make: string, ...loads: string[]): Arm => ({ name, make: snap(make, false), loads: loads.map(l => snap(l, true)) });
// The dump of one save (ts3native.log): frame lines, then "stack N task=<hex id of the Sim>". The job log tells who is household.
export function dump(jobLog: string, native: string): Dump {
  const hh = new Set((answer(jobLog, 'sims_activity') as SimRow[]).filter(s => s.active_household).map(s => BigInt(s.id).toString(16)));
  const stacks: { task: string; names: string[] }[] = [], count = new Map<string, { hh: number; other: number }>(), r: Dump = { hh: 0, other: 0, stacks: 0, unknown: 0, top: [] };
  let names: string[] = [];
  for (const l of native.split(/\r?\n/)) {
    const f = /savestackdump: #\d+ (\w+),.*? (?:instance|static) (.*?) ip=/.exec(l), e = /savestackdump: stack \d+ task=(\w+) /.exec(l);
    if (f) { names.push(f[2]!); if (f[1] === 'unknown') r.unknown++; }
    if (e) { stacks.push({ task: e[1]!, names }); names = []; }
  }
  if (!stacks.length) throw new Error('no stack dump in the ts3native log');
  if (stacks.length >= DUMP_MAX) throw new Error(`the dump is cut at ${DUMP_MAX} stacks`);
  if (!stacks.some(s => hh.has(s.task))) throw new Error('no household stack in the dump');
  for (const s of stacks) {
    const who = hh.has(s.task) ? 'hh' : 'other', ours = s.names.filter(n => /^Ts3Fixes\./.test(n));
    if (ours.length) r[who]++;
    for (const n of ours) { const c = count.get(n) ?? { hh: 0, other: 0 }; c[who]++; count.set(n, c); }
  }
  r.stacks = stacks.length;
  r.top = [...count].sort((a, b) => b[1].hh + b[1].other - a[1].hh - a[1].other).slice(0, 10).map(([n, c]) => `  ${n}: household ${c.hh}, others ${c.other}`);
  return r;
}
const dumpLines = (name: string, d: Dump) => [`${name}: stacks with a frame of ours: household ${d.hh}, others ${d.other}, of ${d.stacks} (${d.unknown} frames without a name)`, ...d.top];
function dumpHollow(name: string, d: Dump): string[] {
  const no: string[] = [];
  if (!d.hh) no.push(`${name}: no frame of ours on a household stack`);
  if (!d.other) no.push(`${name}: no frame of ours on another Sim's stack`);
  return no;
}
// The switch-on save's lines per stack, and its summary line's mapped count (null = no summary line).
export type StackLine = { n: number; sim: string; scope: string; method: string; hooks: string; result: string; by: string };
export type Stacks = { lines: StackLine[]; more: number; mapped: number | null };
const STACK = /savestackmap stack: n=(\d+) sim=(.*?) scope=(household|other|unknown) method=(\S+) hooks=(\S+) result=(.*?) by=(\S+)\s*$/;
export const MIN_MAPPED = 8; // the queue's rule (save-stackmap-1214-ea.json note)
export function stacks(native: string): Stacks {
  const r: Stacks = { lines: [], more: 0, mapped: null };
  for (const l of native.split(/\r?\n/)) {
    const m = STACK.exec(l), more = /savestackmap stack: more=(\d+)/.exec(l), sum = /savestackmap: written=\d+, mapped=(\d+),/.exec(l);
    if (m) r.lines.push({ n: Number(m[1]), sim: m[2]!, scope: m[3]!, method: m[4]!, hooks: m[5]!, result: m[6]!, by: m[7]! });
    if (more) r.more += Number(more[1]);
    if (sum) r.mapped = Number(sum[1]);
  }
  return r;
}
export function stackVerdict(st: Stacks, household: string[]): { bad: string[]; hollow: string[]; lines: string[] } {
  const bad: string[] = [], hollow: string[] = [], lines: string[] = [];
  if (st.mapped === null) hollow.push('on: no savestackmap summary line in the switch-on save');
  else if (st.mapped < MIN_MAPPED) hollow.push(`on: ${st.mapped} stacks mapped, the rule wants ${MIN_MAPPED}`);
  if (!st.lines.length) { hollow.push('on: no per-stack lines (savestackmap stack:) in the switch-on save: nothing says whether the household stacks were mapped'); return { bad, hollow, lines }; }
  lines.push(`on: ${st.lines.length} stack lines, ${st.more} more not printed, ${st.lines.filter(l => l.result === 'mapped').length} mapped`);
  for (const n of household) {
    const own = st.lines.filter(l => l.sim === n);
    if (!own.length) { hollow.push(`on: no stack line for household Sim ${n}`); continue; }
    for (const l of own) lines.push(`on: household Sim ${n}: stack ${l.n} (${l.scope}) ${l.method}, hooks ${l.hooks}: ${l.result}, by ${l.by}`);
    const not = own.filter(l => l.result !== 'mapped' && l.result !== 'no hook frame');
    if (not.length) bad.push(...not.map(l => `household Sim ${n} not mapped: result=${l.result} by=${l.by} (${l.method}, stack ${l.n})`));
    else if (!own.some(l => l.result === 'mapped')) hollow.push(`on: household Sim ${n} has no hook frame on its stack: nothing to map`);
  }
  return { bad, hollow, lines };
}
const missing = (a: Arm, after: string[]) => { const s = new Set(after); return a.make.names.filter(n => !s.has(n)); };
// household Sims busy at the save that are there after the load but no longer in the same interaction (handoff step 2: they go on with it)
const stopped = (a: Arm, l: Snap) => a.make.household.filter(n => a.make.acts[n] && n in l.acts && l.acts[n] !== a.make.acts[n]);

// st: the switch-on save's stack lines (undefined = not judged: callers that predate them); hhOpt: --household, else the on make's household
export function judge(van: Arm, off: Arm, on: Arm, offDump: Dump, onDump: Dump, st?: Stacks, hhOpt?: string): { code: 0 | 1 | 2; lines: string[] } {
  const bad: string[] = [], hollow: string[] = [], lines: string[] = [], [offRemoved] = off.loads, [removed, kept] = on.loads;
  if (st) { const sv = stackVerdict(st, hhOpt ? hhOpt.split(',').map(x => x.trim()).filter(Boolean) : on.make.household); bad.push(...sv.bad); hollow.push(...sv.hollow); lines.push(...sv.lines); }
  for (const a of [van, off, on]) {
    if (a.make.busy < BUSY) hollow.push(`${a.name}: only ${a.make.busy} busy Sims at the save`);
    if (!a.make.household.length) hollow.push(`${a.name}: no household Sim in the world at the save`);
    if (a.make.walk) lines.push(`${a.name}: the household walk went to candidate ${a.make.walk.candidate}, route ${a.make.walk.routeM} m, speed ${a.make.walk.speed}`);
    a.loads.forEach((l, i) => lines.push(`${a.name} ${i ? 'with' : 'without'} the mod: Sims that start over: household ${l.resetHh}, others ${l.resetOther}; Sims ${a.make.names.length} -> ${l.names.length}, objects ${a.make.objects} -> ${l.objects}`));
  }
  for (const [n, d] of [['off', offDump], ['on', onDump]] as const) { hollow.push(...dumpHollow(n, d)); lines.push(...dumpLines(n, d)); }
  const refStop = new Set(stopped(van, van.loads[0])), refLost = new Set(missing(van, van.loads[0].descs)), refDrop = Math.max(0, van.make.objects - van.loads[0].objects), hh = new Set(on.make.household);
  for (const [l, how] of [[removed, 'without the mod'], [kept, 'with the mod']] as const) {
    if (l.resetHh > van.loads[0].resetHh) bad.push(`${how}: ${l.resetHh} household Sims start over, ${van.loads[0].resetHh} in the unmodded game`);
    const gone = missing(on, l.descs).filter(n => !refLost.has(n) || hh.has(n)), out = missing(on, l.names), hhAway = out.filter(n => hh.has(n)), away = out.filter(n => !hh.has(n) && l.descs.includes(n)), drop = on.make.objects - l.objects;
    if (gone.length) bad.push(`${how}: Sims lost, no description after the load: ${gone.join(', ')}`);
    if (hhAway.length) bad.push(`${how}: household Sims not in the world after the load: ${hhAway.join(', ')}`);
    if (away.length) lines.push(`${how}: not in the world after the load, description there (not judged): ${away.join(', ')}`);
    if (drop > refDrop) bad.push(`${how}: ${drop} objects missing after the load, ${refDrop} in the unmodded game`);
    const stop = stopped(on, l).filter(n => !refStop.has(n));
    if (stop.length) bad.push(`${how}: household Sims do not go on with their interaction: ${stop.map(n => `${n} (${on.make.acts[n]} -> ${l.acts[n] ?? 'none'})`).join(', ')}`);
  }
  if (kept.resetOther > van.loads[0].resetOther) bad.push(`with the mod: ${kept.resetOther} other Sims start over, ${van.loads[0].resetOther} in the unmodded game`);
  if (offRemoved.resetHh <= van.loads[0].resetHh) hollow.push('the save with the switch off restarts no more household Sims than the unmodded game: nothing to compare');
  if (offRemoved.resetOther <= van.loads[0].resetOther) hollow.push('the save with the switch off restarts no more other Sims than the unmodded game: nothing to compare');
  else if (removed.resetOther >= offRemoved.resetOther) bad.push(`without the mod: ${removed.resetOther} other Sims start over, ${offRemoved.resetOther} with the switch off: no gain`);
  lines.push(bad.length ? `verdict: FAIL: ${bad.join('; ')}` : hollow.length ? `verdict: NOT PROVEN: ${hollow.join('; ')}` : 'verdict: PASS');
  return { code: bad.length ? 1 : hollow.length ? 2 : 0, lines };
}

// WalkHand.cs writes one line at a save that handed requests over and one at a load that finds them on the interactions.
// mutant: ["walkhand: a lost hold passes","if (f >= h)","if (true)"]
// mutant: ["walkhand: nobody walking passes","if (!h)","if (false)"]
// mutant: ["walkhand: vhome not counted","Number(m[1]) + Number(m[2])","Number(m[1])"]
export function walkhand(save: string, load: string): { code: 0 | 1 | 2; line: string } {
  const last = (log: string, re: RegExp) => { const m = [...log.matchAll(re)].at(-1); return m ? Number(m[1]) + Number(m[2]) : 0; };
  const h = last(save, /walkhand: save: handed gohome=(\d+) vhome=(\d+)/g), f = last(load, /walkhand: load: handed found gohome=(\d+) vhome=(\d+)/g);
  if (!h) return { code: 2, line: 'walkhand: NOT COVERED: no Sim outside the household walked home at the save' };
  if (f >= h) return { code: 0, line: `walkhand: handed ${h}, found after the load ${f}: the request is saved with the interaction` };
  return { code: 1, line: `walkhand: handed ${h}, found after the load ${f}: a request was lost, or its walk had ended or was reset before the world load finished` };
}

// --gate: the R12 venue gate (CloudedVenueGate.cs, docs/370 section 237 PROPOSED). The repro venue-gate-save forces one refusal and
// saves at once with savestackdump on; this reads that job's ts3native log.
// pick (default, kCloudedVenueRunGate off): FAIL = a frame of VnRunGate, VnInst, VnRun or VnImmediate on any saved stack (none of them may
//   be on a stack: the fallback is off and the other two cannot yield), or a frame of any venue gate class on the refused Sim's stack.
//   VnTestGate and VnQueue frames on another Sim's stack are listed, not judged: their pass path runs EA's body, which can sleep in a
//   Test override, and savestackmap maps them (sSmAllowed). NOT PROVEN = no refusal before the first dumped stack, no dump, a cut dump,
//   or the refused Sim's stack is not in the dump.
// fallback (kCloudedVenueRunGate on, the negative control): PASS = some stack holds a VnRunGate frame (the dump sees the frame that the
//   pick removes); none = NOT PROVEN (no venue interaction was running at the save).
// mutant: ["gate: a fallback frame passes","if (FORBID.test(n)) bad.push","if (false) bad.push"]
// mutant: ["gate: a gate frame on the refused stack passes","for (const n of s.gate) bad.push","for (const n of []) bad.push"]
// mutant: ["gate: no refusal passes","if (!refused.length) hollow.push","if (false) hollow.push"]
// mutant: ["gate: refused Sim without a stack passes","if (!mine.length) hollow.push","if (false) hollow.push"]
// mutant: ["gate: a refusal after the save counts","(firstStack < 0 || l < firstStack)","true"]
// mutant: ["gate: a pass line counts as a refusal","(refuse|far-take) stage=","(refuse|far-take|pass|pagein) stage="]
// mutant: ["gate: cut dump accepted","if (st.length >= DUMP_MAX) hollow.push","if (false) hollow.push"]
// mutant: ["gate: fallback without its frame passes","if (!st.some(s => s.gate.some(n => /VnRunGate/.test(n)))) hollow.push","if (false) hollow.push"]
// mutant: ["gate: the game's frames counted as ours","ours = names.filter(n => /^Ts3Fixes\\./.test(n))","ours = names"]
export const GATE = /^Ts3Fixes\.\S*\b(VnTestGate|VnRunGate|VnInst|VnQueue|VnRun|VnImmediate)\b/;
const FORBID = /^Ts3Fixes\.\S*\b(VnRunGate|VnInst|VnRun|VnImmediate)\b/;
export const REFUSE = /venue-gate: (refuse|far-take) stage=(insert|test) why=(frozen|loading|far) sim=(.+) simid=0x([0-9A-F]{16}) lot=0x[0-9A-F]{16} ia=\S+/;
export type GateStack = { task: string; ours: string[]; gate: string[] };
export function gateVerdict(native: string, armName: 'pick' | 'fallback'): { code: 0 | 1 | 2; lines: string[] } {
  const st: GateStack[] = [], refused: { sim: string; id: string }[] = [];
  let names: string[] = [], firstStack = -1;
  native.split(/\r?\n/).forEach((x, l) => {
    const f = /savestackdump: #\d+ (\w+),.*? (?:instance|static) (.*?) ip=/.exec(x), e = /savestackdump: stack \d+ task=(\w+) /.exec(x), r = REFUSE.exec(x);
    if (f) { names.push(f[2]!); if (firstStack < 0) firstStack = l; }
    if (e) { const ours = names.filter(n => /^Ts3Fixes\./.test(n)); st.push({ task: e[1]!.toLowerCase(), ours, gate: ours.filter(n => GATE.test(n)) }); names = []; }
    if (r && (firstStack < 0 || l < firstStack)) refused.push({ sim: r[4]!, id: BigInt('0x' + r[5]!).toString(16) });
  });
  const bad: string[] = [], hollow: string[] = [], info: string[] = [];
  if (!st.length) hollow.push('no stack dump in the log (savestackdump off, or no save)');
  if (st.length >= DUMP_MAX) hollow.push(`the dump is cut at ${DUMP_MAX} stacks`);
  if (armName === 'fallback') {
    if (!st.some(s => s.gate.some(n => /VnRunGate/.test(n)))) hollow.push('fallback: no VnRunGate frame on any stack (no venue interaction was running at the save)');
  } else {
    if (!refused.length) hollow.push('no venue-gate refusal before the save');
    const ids = new Set(refused.map(r => r.id));
    for (const s of st) {
      if (ids.has(s.task)) { for (const n of s.gate) bad.push(`task ${s.task} (refused Sim): venue gate frame on the saved stack: ${n}`); continue; }
      for (const n of s.gate) { if (FORBID.test(n)) bad.push(`task ${s.task}: ${n} on a saved stack (fallback off, or a hook that cannot yield)`); else info.push(`task ${s.task}: ${n} (pass path, mapped by savestackmap; listed)`); }
    }
    for (const r of refused) {
      const mine = st.filter(s => s.task === r.id);
      if (!mine.length) hollow.push(`refused Sim ${r.sim} (${r.id}): no stack in the dump`);
      else info.push(`refused Sim ${r.sim}: frames of ours on its stack: ${mine[0]!.ours.length ? mine[0]!.ours.join(', ') : 'none'}`);
    }
  }
  const code = bad.length ? 1 : hollow.length ? 2 : 0;
  return { code, lines: [`venue-gate verdict (${armName}): ${['PASS', 'FAIL', 'NOT PROVEN'][code]}; stacks ${st.length}, refusals ${refused.length}`, ...bad.map(x => 'FAIL ' + x), ...hollow.map(x => 'NOT PROVEN ' + x), ...info] };
}

function selfCheck() {
  const log = (o: any = {}) => {
    const sims = Array.from({ length: o.sims ?? 30 }, (_, i) => ({ id: String(1000 + i), name: `S${i}`, interaction: `S${i}` in (o.acts ?? {}) ? o.acts[`S${i}`] : i < (o.busy ?? 25) ? 'Read' : null, active_household: i < 2 })).filter(s => !(o.gone ?? []).includes(s.name));
    const c = { resets_armed: o.armed ?? true, reset_household: o.hh ?? 0, reset_other: o.other ?? 0 };
    const walk = o.walk === false ? '' : '11:59:50 walk_target: candidate 2/5 at 12.50,-3.25: straight 18.2 m, plan Succeeded, route 19.7 m -> chosen\n11:59:52   moved on 2 polls in a row: 2.10 m in 1.1 s (1.91 m/s)\n';
    return `${walk}12:00:00 step save_census {}: ${JSON.stringify(c)}\n12:00:01 step sims_activity {}: ${JSON.stringify(sims)}\n12:00:01 step list_sims {"scope":"world"}: ${JSON.stringify(Array.from({ length: o.descs ?? 30 }, (_, i) => ({ name: `S${i}` })).filter(s => !(o.lost ?? []).includes(s.name)))}\n12:00:02 step object_types {}: ${JSON.stringify({ total: o.objects ?? 500 })}\n`;
  };
  const van = arm('van', log({ armed: false }), log()), off = arm('off', log(), log({ hh: 1, other: 9 }), log());
  const on = (removed: any = {}, kept: any = {}, make: any = {}) => arm('on', log(make), log(removed), log(kept));
  const frame = (n: string, fit = 'fits') => `ts3fixes: savestackdump: #1 ${fit}, ret=8 args=8 depth=0 area=0 params=0 instance ${n} ip=77 vts=0 sum=34b5ca9 this=Sim stack=[] fields=[]\n`;
  const stack = (id: number, ...n: string[]) => n.map(x => frame(x)).join('') + `ts3fixes: savestackdump: stack 1 task=${id.toString(16)} frames=${n.length}, session: fits=3 off=0 unknown=0\n`;
  const EA = 'Sims3.Gameplay.Actors.Sim::Simulate()', OURS = 'Ts3Fixes.Fixes+BuRouteHook::RouteHook(Route)', IDLE = 'Ts3Fixes.Fixes+LoopIdleHook::IdleHook()';
  const d = dump(log(), stack(1000, EA, OURS) + stack(1001, EA) + stack(1005, EA, OURS) + stack(1006, EA, OURS, IDLE) + stack(7, EA));
  assert.deepEqual(d, { hh: 1, other: 2, stacks: 5, unknown: 0, top: [`  ${OURS}: household 1, others 2`, `  ${IDLE}: household 0, others 1`] });
  const noHh = dump(log(), stack(1000, EA) + stack(1005, OURS)), noOther = dump(log(), stack(1000, OURS) + stack(1005, EA));
  assert.equal(dump(log(), frame('?', 'unknown') + stack(1000, EA)).unknown, 1);
  assert.equal(dump(log(), Array.from({ length: 12 }, (_, i) => stack(1000, `Ts3Fixes.H${i}::A()`)).join('')).top.length, 10, 'top 10');
  assert.throws(() => dump(log(), ''), /no stack dump/); assert.throws(() => dump(log(), stack(1005, OURS)), /no household stack/);
  assert.throws(() => dump(log(), stack(1000, OURS).repeat(300)), /cut at 300/); assert.equal(dump(log(), stack(1000, OURS).repeat(299)).hh, 299);
  const code = (x: Arm, v = van, f = off, fd = d, nd = d) => judge(v, f, x, fd, nd).code;
  for (const h of [noHh, noOther]) { assert.equal(code(on(), van, off, h), 2); assert.equal(code(on(), van, off, d, h), 2); assert.equal(code(on({ hh: 1 }), van, off, h), 1, 'a fault counts in a hollow run too'); }
  assert.equal(code(on()), 0); assert.equal(code(on({ other: 8 })), 0, 'fewer restarts than with the switch off');
  assert.equal(code(on({ other: 9 })), 1, 'as many restarts as with the switch off'); assert.equal(code(on({ hh: 1 })), 1); assert.equal(code(on({}, { hh: 1 })), 1);
  assert.equal(code(on({}, { other: 1 })), 1, 'a restart with the mod');
  assert.equal(code(on({ hh: 1 }), arm('van', log(), log({ hh: 1 })), arm('off', log(), log({ hh: 2, other: 9 }), log())), 0, 'the unmodded game restarts that one too');
  const L = (...n: string[]) => ({ gone: n, lost: n }), says = (x: Arm, s: string) => judge(van, off, x, d, d).lines.some(l => l.includes(s));
  assert.equal(code(on(L('S20'))), 1, 'a Sim without a description is lost'); assert.equal(code(on({}, L('S20'))), 1);
  assert.equal(code(on({ gone: ['S20'] })), 0, 'another Sim without an object, description there'); assert.equal(code(on({}, { gone: ['S20'] })), 0);
  assert.ok(says(on({ gone: ['S20'] }), 'without the mod: not in the world after the load, description there (not judged): S20')); assert.ok(!says(on(L('S20')), 'not judged'), 'a lost Sim is not listed as away');
  assert.equal(code(on({ gone: ['S1'] })), 1, 'a household Sim must be in the world'); assert.equal(code(on({}, { gone: ['S1'] })), 1); assert.ok(!says(on({ gone: ['S1'] }), 'not judged'));
  const leaver = arm('van', log(), log(L('S20', 'S1')));
  assert.equal(code(on(L('S20')), leaver), 0, 'the unmodded game loses the same Sim'); assert.equal(code(on({ lost: ['S1'] }), leaver), 1, 'a household Sim is never excused');
  assert.equal(code(on(L('S20')), arm('van', log(), log({ gone: ['S20'] }))), 1, 'only a lost Sim of the reference excuses, not one out of the world');
  assert.equal(snap(log({ descs: 499 }), true).descs.length, 499); assert.throws(() => snap(log({ descs: 500 }), true), /cut at 500/);
  assert.throws(() => snap(log().replace(/.*list_sims.*\n/, ''), true), /need 1 list_sims answer, found 0/, 'a load without the list: no verdict'); assert.deepEqual(snap(log().replace(/.*list_sims.*\n/, ''), false).descs, [], 'a make job has none');
  assert.equal(code(on({ objects: 499 })), 1); assert.equal(code(on({ objects: 499 }), arm('van', log(), log({ objects: 498 }))), 0); assert.equal(code(on({ objects: 501 })), 0);
  assert.equal(code(on({ objects: 499 }), arm('van', log(), log({ objects: 510 }))), 1, 'more objects in the reference excuse nothing');
  assert.equal(code(on(), van, arm('off', log(), log(), log())), 2, 'the switch-off save restarts nobody'); assert.equal(code(on({}, {}, { busy: 19 })), 2); assert.equal(code(on({}, {}, { busy: 20 })), 0);
  assert.equal(code(on({ hh: 1 }), van, arm('off', log(), log(), log())), 1, 'a fault counts in a hollow run too');
  assert.equal(code(on(), van, arm('off', log(), log({ hh: 1 }), log())), 2, 'only household Sims restarted with the switch off'); assert.equal(code(on(), van, arm('off', log(), log({ other: 9 }), log())), 2, 'only others restarted with the switch off');
  assert.equal(code(on(), arm('van', log(), log({ hh: 1 }))), 2, 'the unmodded game restarts as many household Sims');
  assert.equal(code(on({ acts: { S0: 'Sleep' } })), 1, 'without the mod a household Sim is in another interaction'); assert.equal(code(on({}, { acts: { S1: null } })), 1, 'with the mod a household Sim stops');
  assert.equal(code(on({ acts: { S5: null } })), 0, 'an NPC that stops: not judged here'); assert.equal(code(on({ acts: { S0: 'Read' } }, {}, { acts: { S0: null } })), 0, 'idle at the save: nothing to go on with');
  assert.equal(code(on({ acts: { S0: 'Sleep' } }), arm('van', log(), log({ acts: { S0: 'Sleep' } }))), 0, 'the unmodded game does the same');
  assert.deepEqual(snap(log(), false).walk, { candidate: 2, routeM: 19.7, speed: '1.91 m/s' }); assert.equal(snap(log({ walk: false }), true).walk, undefined, 'a load has no walk');
  assert.throws(() => snap(log({ walk: false }), false), /need 1 walk_target chosen line, found 0/); assert.throws(() => snap(log() + log(), false), /found 2/);
  assert.throws(() => snap(log().replace('-> chosen', '-> too short (under 12 m)'), false), /found 0/, 'only a chosen candidate counts');
  assert.equal(snap(log().replace(/.*moved on.*\n/, ''), false).walk!.speed, 'not measured');
  assert.ok(judge(van, off, on(), d, d).lines.includes('on: the household walk went to candidate 2, route 19.7 m, speed 1.91 m/s'));
  assert.throws(() => arm('x', log(), log({ armed: false })), /not armed/); assert.throws(() => snap(log({ sims: 400 }), false), /cut at 400/);
  assert.throws(() => snap(log().replace(/step object_types.*/, ''), false), /found 0/); assert.throws(() => snap(log() + log(), false), /found 2/);
  assert.throws(() => snap(log().replace('"reset_other":0}', ''), false), 'a cut answer is no verdict');
  // the lines per stack of the switch-on save (item 1 of 7712321155)
  const line = (n: number, sim: string, result = 'mapped', by = 'BuRouteHook', scope = 'household') => `20:01:02 ts3fixes: savestackmap stack: n=${n} sim=${sim} scope=${scope} method=Sim.DoRoute hooks=BuRouteHook,UfFinishActionHook result=${result} by=${by}\n`;
  const sum = (mapped = 9) => `20:01:03 ts3fixes: savestackmap: written=124, mapped=${mapped}, no hook frame=86, left as today=29, hook not reviewed=29, refused=0\n`;
  const good = line(1, 'S0') + line(2, 'Pat Town', 'hook not reviewed', 'GoHomeHook', 'other') + line(3, 'S1') + 'ts3fixes: savestackmap stack: more=3\n' + sum();
  assert.deepEqual(stacks(good), { lines: [{ n: 1, sim: 'S0', scope: 'household', method: 'Sim.DoRoute', hooks: 'BuRouteHook,UfFinishActionHook', result: 'mapped', by: 'BuRouteHook' },
    { n: 2, sim: 'Pat Town', scope: 'other', method: 'Sim.DoRoute', hooks: 'BuRouteHook,UfFinishActionHook', result: 'hook not reviewed', by: 'GoHomeHook' },
    { n: 3, sim: 'S1', scope: 'household', method: 'Sim.DoRoute', hooks: 'BuRouteHook,UfFinishActionHook', result: 'mapped', by: 'BuRouteHook' }], more: 3, mapped: 9 });
  const sc = (native: string, hh?: string) => judge(van, off, on(), d, d, stacks(native), hh);
  assert.equal(sc(good).code, 0, 'both household stacks mapped');
  assert.ok(sc(good).lines.includes('on: household Sim S1: stack 3 (household) Sim.DoRoute, hooks BuRouteHook,UfFinishActionHook: mapped, by BuRouteHook'));
  const notRev = sc(line(1, 'S0') + line(3, 'S1', 'hook not reviewed', 'GoHomeHook') + sum());
  assert.equal(notRev.code, 1); assert.ok(notRev.lines.at(-1)!.includes('household Sim S1 not mapped: result=hook not reviewed by=GoHomeHook (Sim.DoRoute, stack 3)'), notRev.lines.at(-1));
  assert.equal(sc(line(1, 'S0', 'hook holds a change') + line(3, 'S1') + sum()).code, 1, 'held household stack');
  assert.equal(sc(line(1, 'S0', 'wrong position', 'ReactOverlayHook') + line(3, 'S1') + sum()).code, 1, 'a household stack of the wrong size');
  assert.equal(sc(line(1, 'S0') + line(3, 'S1') + line(4, 'S0', 'error', 'none') + sum()).code, 1, 'a second stack of the Sim not mapped');
  assert.equal(sc(line(1, 'S0') + sum()).code, 2, 'a household Sim without a line'); assert.ok(sc(line(1, 'S0') + sum()).lines.at(-1)!.includes('no stack line for household Sim S1')); assert.equal(sc(line(1, 'S0') + line(3, 'S1', 'no hook frame', 'none') + sum()).code, 2, 'only no hook frame');
  assert.equal(sc(line(1, 'S0') + line(3, 'S1') + line(4, 'S1', 'no hook frame', 'none') + sum()).code, 0, 'a plain second stack of the Sim');
  assert.equal(sc(line(1, 'S0') + line(3, 'S5') + sum()).code, 2, 'another Sim\'s mapped line counts for nobody');
  assert.equal(sc(sum()).code, 2, 'old build: a summary without stack lines is no PASS'); assert.equal(sc('').code, 2, 'nothing at all');
  assert.ok(sc(sum()).lines.at(-1)!.includes('no per-stack lines'));
  assert.equal(sc(line(1, 'S0') + line(3, 'S1')).code, 2, 'no summary line'); assert.ok(sc(line(1, 'S0') + line(3, 'S1')).lines.at(-1)!.includes('no savestackmap summary line')); assert.equal(sc(good.replace('mapped=9', 'mapped=7')).code, 2, 'under the count rule');
  assert.equal(sc(good.replace('mapped=9', 'mapped=8')).code, 0, 'at the count rule');
  assert.equal(sc(line(1, 'S0') + sum(), 'S0').code, 0, '--household names the Sims'); assert.equal(sc(good, 'S0, S7').code, 2, '--household Sim without a line');
  assert.equal(judge(van, off, on({ hh: 1 }), d, d, stacks(sum())).code, 1, 'a fault counts without stack lines too');
  const hs = (g: number, v: number) => `12:00 ts3fixes: walkhand: save: handed gohome=${g} vhome=${v}\n`, hl = (g: number, v: number) => `12:09 ts3fixes: walkhand: load: handed found gohome=${g} vhome=${v}\n`;
  assert.deepEqual([walkhand(hs(1, 1), hl(1, 1)), walkhand(hs(1, 1), hl(1, 0)), walkhand(hs(0, 1), ''), walkhand('', hl(1, 0)), walkhand('', ''), walkhand(hs(3, 0) + hs(1, 0), hl(1, 0))].map(x => x.code), [0, 1, 1, 2, 2, 0], 'walkhand lines');
  // --gate (R12 venue gate)
  const gfr = (i: number, n: string) => `ts3fixes: savestackdump: #${i} fits, ret=8 args=8 depth=1 area=0 params=0 instance ${n} ip=12 vts=0 sum=1 this=Sim stack=[] fields=[]`;
  const gst = (i: number, t: string) => `ts3fixes: savestackdump: stack ${i} task=${t} frames=2, session: fits=4 off=0 unknown=0`;
  const gref = 'ts3fixes: venue-gate: refuse stage=test why=frozen sim=Bo Npc simid=0x0908001F824947A0 lot=0x6C11001C113080A0 ia=VisitCommunityLot';
  const SIMDO = 'Sims3.Gameplay.Actors.Sim::DoInteraction()', LOOP = 'Ts3Fixes.Fixes+LoopIdleHook::IdleHook()';
  const clean = [gref, gfr(0, SIMDO), gfr(1, LOOP), gst(0, '908001f824947a0'), gfr(0, SIMDO), gst(1, '1f')].join('\n');
  const gv = (t: string, a: 'pick' | 'fallback' = 'pick') => gateVerdict(t, a);
  assert.equal(gv(clean).code, 0, 'gate: clean save passes'); assert.ok(gv(clean).lines.some(l => l.includes('frames of ours on its stack: ' + LOOP)), 'gate: other frames of ours listed');
  for (const n of ['VnTestGate::TestHook(InteractionInstance)', 'VnQueue::InsertHook(InteractionInstance,Boolean)', 'VnRun::RunningHook(InteractionInstance)'])
    assert.equal(gv(clean.replace(LOOP, 'Ts3Fixes.Fixes+' + n)).code, 1, 'gate: a gate frame on the refused stack fails: ' + n);
  const other = (n: string) => clean.replace(gst(1, '1f'), gfr(1, 'Ts3Fixes.Fixes+' + n) + '\n' + gst(1, '1f'));
  assert.equal(gv(other('VnTestGate::TestHook(InteractionInstance)')).code, 0, 'gate: a pass-path frame on another stack is listed');
  assert.ok(gv(other('VnQueue::InsertHook(InteractionInstance,Boolean)')).lines.some(l => /task 1f: .*VnQueue.*listed/.test(l)));
  for (const n of ['VnRunGate::RunHook()', 'VnInst::RunHook()', 'VnImmediate::EnteredHook()']) assert.equal(gv(other(n)).code, 1, 'gate: forbidden frame on another stack: ' + n);
  assert.equal(gv(other('VnRunner::X()')).code, 0, 'gate: VnRunner is not a gate class'); assert.equal(gv(clean.replace(LOOP, 'Sims3.Gameplay.VnQueue::X()')).code, 0, 'gate: EA frame named alike');
  assert.equal(gv(clean.replace(gref, 'nothing')).code, 2, 'gate: no refusal'); assert.equal(gv(clean.replace('refuse stage', 'pass stage')).code, 2, 'gate: a pass line is no refusal');
  assert.equal(gv(clean.replace('refuse stage', 'far-take stage').replace('why=frozen', 'why=far')).code, 0, 'gate: far-take counts');
  assert.equal(gv([gfr(0, SIMDO), gst(0, '908001f824947a0'), gref].join('\n')).code, 2, 'gate: a refusal after the save does not count');
  assert.equal(gv(clean.replace('task=908001f824947a0', 'task=2a')).code, 2, 'gate: refused Sim without a stack'); assert.equal(gv(gref).code, 2, 'gate: no dump');
  assert.equal(gv([gref, ...Array.from({ length: 300 }, (_, i) => gfr(0, SIMDO) + '\n' + gst(i, i === 0 ? '908001f824947a0' : (i + 16).toString(16)))].join('\n')).code, 2, 'gate: cut dump');
  assert.equal(gv(clean, 'fallback').code, 2, 'gate fallback: no VnRunGate frame'); assert.equal(gv(other('VnRunGate::RunHook()'), 'fallback').code, 0, 'gate fallback: sees its frame');
  assert.equal(gv(other('VnRunGate::RunHook()').replace(gref, ''), 'fallback').code, 0, 'gate fallback: needs no refusal');
  console.log('save-stackmap-verdict self-check ok');
}

if (import.meta.main) {
  const hhArg = process.argv.slice(2).find(x => x.startsWith('--household=')), a = process.argv.slice(2).filter(x => x !== hhArg);
  if (a.includes('--self-check')) selfCheck();
  else if (a[0] === '--gate') {
    const ai = a.indexOf('--arm'), armArg = ai >= 0 ? a[ai + 1] : 'pick', file = a.find((x, i) => i > 0 && !x.startsWith('--') && (ai < 0 || i !== ai + 1));
    if (!file || (armArg !== 'pick' && armArg !== 'fallback') || a.length !== (ai >= 0 ? 4 : 2)) { console.error('usage: save-stackmap-verdict.ts --gate <ts3native> [--arm pick|fallback]'); process.exit(2); }
    const r = gateVerdict(readFileSync(file, 'latin1'), armArg); console.log(r.lines.join('\n')); process.exit(r.code);
  }
  else if (a[0] === '--walkhand' && a.length === 3) { const r = walkhand(readFileSync(a[1]!, 'utf8'), readFileSync(a[2]!, 'utf8')); console.log(r.line); process.exit(r.code); }
  else if (a[0] === '--dump' ? a.length !== 3 : a.length !== 10) { console.error('usage: save-stackmap-verdict.ts [--household=<name>,<name>] <van make> <van load> <off make> <off removed> <off kept> <on make> <on removed> <on kept> <off ts3native> <on ts3native> | --dump <off make> <off ts3native> | --walkhand <on make ts3native> <on kept ts3native> | --gate <ts3native> [--arm pick|fallback] | --self-check'); process.exit(2); }
  else {
    try {
      const t = a.filter(x => x !== '--dump').map(x => readFileSync(x, 'utf8'));
      if (a[0] === '--dump') { const d = dump(t[0], t[1]), no = dumpHollow('off', d); console.log([...dumpLines('off', d), ...no.map(x => `NOT PROVEN: ${x}`)].join('\n')); process.exit(no.length ? 2 : 0); }
      const r = judge(arm('van', t[0], t[1]), arm('off', t[2], t[3], t[4]), arm('on', t[5], t[6], t[7]), dump(t[2], t[8]), dump(t[5], t[9]), stacks(t[9]!), hhArg?.slice('--household='.length));
      console.log(r.lines.join('\n')); process.exit(r.code);
    } catch (e: any) { console.error(`verdict: NOT PROVEN: ${e.message}`); process.exit(2); }
  }
}
