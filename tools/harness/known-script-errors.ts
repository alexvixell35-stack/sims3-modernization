// Known EA script errors (known-script-errors.json): matches a ScriptError_*.xml / ErrorTrap report by exception type +
// the top stack frames in order (+ optional `message` regex on the exception message). Only all-EA stacks can match: one
// frame from ts3fixes, ts3agent, NRaas or any other mod and the error is never known, except a ts3fixes hook pair (unhook):
// a Ts3Fixes.Fixes+*Hook*:<method> frame whose callee is EA's original body renamed <x>Orig (ts3fixes Patch) is dropped and
// that body counts as EA's <method>; a frame of the same hook class right above a folded one (a hook body calling its own
// helper, e.g. BuRouteHook:DoRoute -> AlwRoute -> RouteOrig) folds too; a hook frame without such a callee (a throw in our
// own code) still never matches. Callers report matches as 'known EA error <id> (ignored)' and count them.
// Triage for the queue job summary (triage, triageLines): mod report dumps (known-script-errors.json "dumps": a mod's own
// status / log text written as a ScriptError file, matched by its first line, never counted as a script error) and
// "Attempting to yield in a non-yielding context!" errors grouped by their top 3 frames, each group marked for a Ts3Fixes
// frame on the stack and paired with a "yieldrefuse:" line of the job's ts3native.log ([YieldRefuseDiag], docs/537 §40).
// Its output holds type and method names, counts and that log line only: never the xml's other text (Sim and user names).
//   node tools/harness/known-script-errors.ts <ScriptError.xml>... [--log <ts3native.log>]   per file: the known id, 'dump <id>' or 'unknown'; then the triage lines
//   node tools/harness/known-script-errors.ts --self-check
//   node tools/harness/known-script-errors.ts --buckets [--runs ~/dev/ts3-runs] [--user-dir <The Sims 3 user folder>] [--md out.md]
//        [--json out.json] [--sweep out.json [--sweep-max 20]]   bucket every script error in the runs (docs/901 §4.3, below)
import { existsSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { homedir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

export type KnownError = { id: string; exception: string; frames: string[]; message?: string; why: string; first_seen: string; evidence: string[] };
const LIST = join(dirname(fileURLToPath(import.meta.url)), 'known-script-errors.json');
export const loadKnown = (path = LIST): KnownError[] => JSON.parse(readFileSync(path, 'utf8')).errors;
// our own catch-site errors with a known state ("ours" in the same file): switch + exception (+ site, + message regex)
export type OursError = { id: string; switch: string; site?: string; exception: string; message?: string; state: string; fixed_by: string; why: string };
export const loadOurs = (path = LIST): OursError[] => JSON.parse(readFileSync(path, 'utf8')).ours ?? [];

// EA game script namespaces (Sims3GameplaySystems/Objects, SimIFace, UI, ScriptCore, mscorlib)
const EA = /^(Sims3\.Gameplay|Sims3\.SimIFace|Sims3\.UI|ScriptCore|System)\./;

// '#0: 0x0003b callvirt   in Sims3.Gameplay.Situations.Sims3.Gameplay.Situations.WeddingCeremony:CleanUp () ()'
export function parseScriptError(xml: string): { exception: string; message: string; frames: string[] } {
  const ex = xml.match(/^\s*([\w.]+(?:Exception|Error))\s*:[ \t]*(.*)$/m);
  const frames = [...xml.matchAll(/^#\d+:\s*0x[0-9a-f]+\s+(?:\S+\s+)?in\s+([^\s(]+)/gim)].map(m => m[1]);
  return { exception: ex?.[1] ?? '', message: (ex?.[2] ?? '').trim(), frames };
}

// NRaas ErrorTrap/Overwatch correction + dereferencing report: info lines only, no exception and no stack frame (not a script exception)
const DEREF: KnownError = { id: 'errortrap-deref-report', exception: '', frames: [], why: 'ErrorTrap correction/dereferencing report, no exception and no stack', first_seen: '2026-11-15', evidence: ['probe-out/script-errors-1115'] };

// a ts3fixes hook class frame, e.g. 'Ts3Fixes.Fixes+VclSubHook0:Run'
const HOOK = /^Ts3Fixes\.Fixes\+(\w*Hook\w*):(\w+)$/;
export function unhook(frames: string[]): string[] {
  const out: string[] = [];
  let folded = '';  // hook class of the frame just folded into out's last frame
  for (const f of frames) {
    const h = f.match(HOOK), prev = out[out.length - 1];
    if (h && prev && EA.test(prev) && (/Orig$/.test(prev) || h[1] === folded)) { out[out.length - 1] = prev.replace(/:\w+$/, ':' + h[2]); folded = h[1]; }
    else { out.push(f); folded = ''; }
  }
  return out;
}

export function matchKnown(xml: string, known: KnownError[] = loadKnown()): KnownError | undefined {
  const { exception, message, frames } = parseScriptError(xml);
  if (!exception && !frames.length && /^-- Dereferencing --\s*$/m.test(xml) && /^Potential Object Found:/m.test(xml)) return DEREF;
  const is = (f: string, want: string) => f === want || f.endsWith('.' + want);
  const fs = unhook(frames);
  return known.find(k => {
    return fs.length > 0 && fs.every(f => EA.test(f)) && k.exception === exception && (!k.message || new RegExp(k.message).test(message))
      && k.frames.length <= fs.length && k.frames.every((w, i) => is(fs[i], w));
  });
}

// ---- Buckets over every script error in the runs (docs/901 §4.3) -------------------------------------------------------
// Sources under <runs>: phase-*/scripterrors/ScriptError_*.xml and test prefixes' user folders (<dir>/drive_c/users/*/Documents/
// Electronic Arts/The Sims 3), ts3fixes exception lines and stall-watch script stacks inside exception handling in
// phase-*/ts3native(-full).log and userlogs/*.log (a userlog with the same session stamp, its first line, as a phase log is that
// run; the rest are player logs), and --user-dir <The Sims 3 user folder> (player ScriptError files). One ErrorTrap file can hold
// several errors: each exception line starts one. Signature = exception type + the first three EA gameplay frames
// (Sims3.Gameplay* / Sims3.Store*, after unhook) that are not wrappers (alarm, task, interaction-queue dispatch: WRAP); mods,
// ScriptCore, SimIFace, UI and mscorlib frames are skipped. A bucket is OURS when the innermost frame outside System / ScriptCore /
// SimIFace / UI is a Ts3Fixes frame (a hook pass-through folds first), and every ts3fixes "<switch>: error" line is ours.
// Runs per bucket count each run once, per mode: fixes-on (earlyfix.txt turns on >= 5 switches), default, player.
export type Mode = 'on' | 'off' | 'user';
export type ScriptErr = { exception: string; message: string; frames: string[] };
export type Bucket = { sig: string; kind: 'xml' | 'line' | 'stall'; exception: string; frames: string[]; ours: string; hits: number;
  runs: Record<Mode, Set<string>>; message: string; example: string; types: string[]; worlds: Map<string, number>; known?: string };

// every exception in one ErrorTrap file, each with its own frames
export function parseScriptErrors(xml: string): ScriptErr[] {
  const out: ScriptErr[] = [];
  for (const l of xml.split(/\r?\n/)) {
    const ex = l.match(/^\s*([\w.]+(?:Exception|Error))\s*:[ \t]*(.*)$/), fr = l.match(/^#\d+:\s*0x[0-9a-f]+\s+(?:\S+\s+)?in\s+([^\s(]+)/i);
    if (ex) out.push({ exception: ex[1], message: ex[2].trim(), frames: [] });
    else if (fr && out.length) out[out.length - 1].frames.push(fr[1]);
  }
  return out;
}

export const fullName = (f: string) => f.replace(/^([\w.]+?)\.\1\./, '$1.');           // 'A.B.A.B.Type:M' -> 'A.B.Type:M'
export const shortName = (f: string) => fullName(f).replace(/^.*\.(?=[^.]+:[^:]*$)/, ''); // -> 'Type+Nested:M'
const GAMEPLAY = /^Sims3\.(Gameplay|Store)\./;
const PLATFORM = /^(System|ScriptCore|Sims3\.SimIFace|Sims3\.UI|Mono|mscorlib)\./;
export const WRAP = /(^|\.)(AlarmManager|Alarm\w*|\w*FunctionTask|TaskContext|Simulator|SimUpdate|ScriptProxy)[+:]|:(Simulate|DoInteraction|ProcessOneInteraction|RunInteraction|RunInteractionWithoutCleanup|PerformAlarm|TimerCallback)$/;

export function signature(e: ScriptErr): { sig: string; frames: string[]; ours: string; types: string[] } {
  const fs = unhook(e.frames).map(fullName);
  const top = fs.find(f => !PLATFORM.test(f)) ?? '';
  const ours = /^Ts3Fixes\./.test(top) ? shortName(top) : '';
  const frames = fs.filter(f => GAMEPLAY.test(f) && !WRAP.test(f)).slice(0, 3).map(shortName);
  // repro target: the outer class of the first interaction-like nested frame (Bed+Bed_BeReadToSleep:Run -> Bed), else the first
  // gameplay object class
  const ia = fs.find(f => GAMEPLAY.test(f) && /\+\w+:(Run|Test|Setup|OnStartup|RunFromInventory|Perform)\w*$/.test(f));
  const obj = fs.find(f => /^Sims3\.(Gameplay|Store)\.Objects\./.test(f) && !WRAP.test(f));
  const types = ia ? [ia.replace(/\+.*$/, '')] : obj ? [obj.replace(/[+:].*$/, '')] : [];
  const ex = e.exception.replace(/^System\./, '');
  return { sig: `${ours ? 'ours ' + ours + ' ' : ''}${ex} @ ${frames.join(' < ') || '(no EA frame)'}`, frames, ours, types };
}

// a ts3fixes catch-site line: 'ts3fixes: sharelanes: error at ladder line: NullReferenceException: ... [#0: 0x5f callvirt in X:Y (...]'
export const RE_OURS = /^ts3fixes: ([\w-]+): error(?: at ([^:]+))?: (\w+(?:Exception|Error)): (.*?)(?: \[(.*))?$/;
// a reset seen by a ts3fixes report: 'ts3fixes: vehgetinleak: ... get-in (threw ResetException): ...'
export const RE_THREW = /^ts3fixes: ([\w-]+): .*\(threw (\w+Exception)\)/;
// a stall-watch sample inside exception handling
// (ExceptionTrap.Notify / .Exception = the report path; ExceptionTrap.ProcessObjectGuid is object creation, not an error)
export const RE_STALLEX = /^stall watch: sim thread \d+ script stack \(innermost first\): (.*(?:ExceptionTrap\.(?:Notify|Exception)\b|\w+Exception\.\.ctor).*)$/;
const norm = (s: string) => s.replace(/0x[0-9A-Fa-f]+/g, 'H').replace(/(?<![A-Za-z])-?\d+(\.\d+)?\b/g, 'N').replace(/\s+/g, ' ').trim();

// Stability ranks with smoothness (user, 2026-12-04): an error that ends an interaction or resets a Sim (every thrown script
// error, a reset seen by a report) weighs double; a stall sample inside the report path only costs time.
export const impact = (b: { kind: string }) => b.kind === 'stall' ? 'cost' : 'breaks';

export class Buckets {
  map = new Map<string, Bucket>();
  runs: Record<Mode, Set<string>> = { on: new Set(), off: new Set(), user: new Set() };
  corrections: Record<Mode, Set<string>> = { on: new Set(), off: new Set(), user: new Set() };
  add(kind: Bucket['kind'], e: ScriptErr, run: string, mode: Mode, world: string, oursSig?: { sig: string; ours: string }, known?: string) {
    const s = oursSig ? { ...oursSig, frames: e.frames.map(shortName).slice(0, 3), types: [] as string[] } : signature(e);
    let b = this.map.get(s.sig);
    if (!b) this.map.set(s.sig, b = { sig: s.sig, kind, exception: e.exception, frames: s.frames, ours: s.ours, hits: 0, runs: { on: new Set(), off: new Set(), user: new Set() },
      message: norm(e.message).slice(0, 140), example: run, types: s.types, worlds: new Map(), known });
    b.hits++; b.runs[mode].add(run);
    if (world) b.worlds.set(world, (b.worlds.get(world) ?? 0) + 1);
  }
  xml(text: string, run: string, mode: Mode, world: string, known = loadKnown()) {
    this.runs[mode].add(run);
    const errs = parseScriptErrors(text);
    if (!errs.length) { if (/^(Destroyed Object Found|SimDescription Removed|Potential Object Found)/m.test(text)) this.corrections[mode].add(run); return; }
    for (const e of errs) {
      const one = `${e.exception}: ${e.message}\n${e.frames.map((f, i) => `#${i}: 0x0 x in ${f} ()`).join('\n')}`;
      this.add('xml', e, run, mode, world, undefined, matchKnown(one, known)?.id);
    }
  }
  log(text: string, run: string, mode: Mode, world: string, ours = loadOurs()) {
    this.runs[mode].add(run);
    for (const m of text.matchAll(/^(?:ts3fixes: .*(?:Exception|Error)\b.*|stall watch: sim thread \d+ script stack .*)$/gm)) {
      const l = m[0].replace(/\r$/, '');
      let r: RegExpMatchArray | null;
      if ((r = l.match(RE_OURS))) {
        if (r[3] === 'McpException') continue;  // a ts3agent tool error reported through a ts3fixes line, not game script
        const frames = [...(r[5] ?? '').matchAll(/in\s+([^\s(\]]+)/g)].map(x => x[1]);
        const where = frames.length ? ' [' + shortName(frames[0]) + ']' : '';
        const ex = r[3].replace(/^System\./, '');
        const k = ours.find(o => o.switch === r![1] && o.exception === ex && (o.site ?? '') === (r![2] ?? '') && (!o.message || new RegExp(o.message).test(r![4])));
        this.add('line', { exception: r[3], message: r[4], frames }, run, mode, world, { sig: `ours ${r[1]}${r[2] ? ' at ' + r[2] : ''} ${ex}${where}: ${norm(r[4]).slice(0, 60)}`, ours: r[1] }, k && `${k.id} (${k.state})`);
      } else if ((r = l.match(RE_THREW))) {
        this.add('line', { exception: r[2], message: 'seen by ' + r[1], frames: [] }, run, mode, world, { sig: `${r[2]} seen by ts3fixes ${r[1]}`, ours: '' });
      } else if ((r = l.match(RE_STALLEX))) {
        const fs = r[1].split(' < ').map(f => f.replace(/\.(\w+|\.ctor)$/, ':$1'));
        const head = fs.find(f => /ExceptionTrap:(Notify|Exception)$|Exception:\.ctor$/.test(f)) ?? fs[0];
        this.add('stall', { exception: 'stall in ' + head, message: '', frames: fs }, run, mode, world);
      }
    }
  }
  sorted(): Bucket[] {
    const sc = (b: Bucket) => (b.runs.on.size + b.runs.off.size + 3 * b.runs.user.size) * (impact(b) === 'breaks' ? 2 : 1);
    return [...this.map.values()].sort((a, b) => sc(b) - sc(a) || b.hits - a.hits || a.sig.localeCompare(b.sig));
  }
}

export function scanRuns(dir: string, userDir?: string): Buckets {
  const bk = new Buckets(), known = loadKnown(), ours = loadOurs(), stamps = new Map<string, { run: string; mode: Mode; world: string }>();
  for (const d of readdirSync(dir).filter(x => x.startsWith('phase-')).sort()) {
    const p = join(dir, d);
    const log = ['ts3native-full.log', 'ts3native.log'].map(f => join(p, f)).find(existsSync);
    const ef = existsSync(join(p, 'earlyfix.txt')) ? readFileSync(join(p, 'earlyfix.txt'), 'utf8') : '';
    const mode: Mode = (ef.match(/:true/g) ?? []).length >= 5 ? 'on' : 'off';
    const at = existsSync(join(p, 'autotest.txt')) ? readFileSync(join(p, 'autotest.txt'), 'utf8') : '';
    const world = at.match(/world (.+?)\.world/)?.[1] ?? '';
    if (log) { const t = readFileSync(log, 'latin1'); stamps.set(t.slice(0, t.indexOf('\n')).trim(), { run: d, mode, world }); bk.log(t, d, mode, world, ours); }
    const se = join(p, 'scripterrors');
    if (existsSync(se)) for (const f of readdirSync(se).filter(x => /^ScriptError_.*\.xml$/.test(x))) bk.xml(readFileSync(join(se, f), 'latin1'), d, mode, world, known);
  }
  const u = join(dir, 'userlogs');
  if (existsSync(u)) for (const f of readdirSync(u).filter(x => x.endsWith('.log')).sort()) {
    const t = readFileSync(join(u, f), 'latin1'), same = stamps.get(t.slice(0, t.indexOf('\n')).trim());
    if (same) { bk.log(t, same.run, same.mode, same.world, ours); continue; }  // the same session as a phase log: that run
    bk.log(t, 'userlogs/' + f, 'user', '', ours);
  }
  // test prefixes' user folders (not the player's): one run per prefix, default mode
  for (const d of readdirSync(dir).filter(x => existsSync(join(dir, x, 'drive_c', 'users')))) {
    for (const user of readdirSync(join(dir, d, 'drive_c', 'users'))) {
      const ud = join(dir, d, 'drive_c', 'users', user, 'Documents', 'Electronic Arts', 'The Sims 3');
      if (existsSync(ud)) for (const f of readdirSync(ud).filter(x => /^ScriptError_.*\.xml$/.test(x))) bk.xml(readFileSync(join(ud, f), 'latin1'), d, 'off', '', known);
    }
  }
  if (userDir && existsSync(userDir)) for (const f of readdirSync(userDir).filter(x => /^ScriptError_.*\.xml$/.test(x))) bk.xml(readFileSync(join(userDir, f), 'latin1'), 'player:' + f, 'user', '', known);
  return bk;
}

const runsCell = (r: Record<Mode, Set<string>>) => `${r.on.size} / ${r.off.size} / ${r.user.size}`;
const topWorld = (b: Bucket) => [...b.worlds.entries()].sort((x, y) => y[1] - x[1])[0]?.[0] ?? '';

export function renderBuckets(bk: Buckets): string {
  const all = bk.sorted(), ours = all.filter(b => b.ours), ea = all.filter(b => !b.ours);
  const row = (b: Bucket, i: number) => `| ${i + 1} | \`${b.sig.replace(/\|/g, '/')}\` | ${b.hits} | ${runsCell(b.runs)} | ${b.known ?? ''} | ${b.types.map(t => t.replace(/^.*\./, '')).join(', ') || (b.kind === 'line' ? 'switch scene' : '-')} | ${topWorld(b)} | ${impact(b)} | ${b.example} |`;
  const head = '| # | bucket (exception @ first three EA frames) | hits | runs on / default / player | known id | sweep type | world | impact | example run |\n|---|---|---|---|---|---|---|---|---|';
  return [`Runs scanned: ${bk.runs.on.size} fixes-on, ${bk.runs.off.size} default, ${bk.runs.user.size} player. Buckets: ${all.length} (${ours.length} ours, ${ea.length} EA or other).`,
    `ErrorTrap correction reports with no exception (destroyed objects, removed SimDescriptions; not script errors): ${runsCell(bk.corrections)} runs.`, '',
    `### Ours (a ts3fixes frame on top, or a ts3fixes catch-site line): fix the switch's own code`, '', head, ...ours.map(row), '',
    `### EA and other`, '', head, ...ea.map(row)].join('\n');
}

// one interaction_sweep repro (repros.json shape) over the sweep types of up to `max` buckets, 10 minutes
export function sweepRepro(bs: Bucket[], id: string, max = 20) {
  const pick = bs.filter(b => b.types.length).slice(0, max), types = [...new Set(pick.flatMap(b => b.types))];
  return { id, save: 'Baseline-SV', area: 'script-errors', switches: [] as string[],
    note: `UNVERIFIED draft (known-script-errors.ts --sweep): interaction_sweep over the top-frame classes of ${pick.length} script-error buckets (${pick.map(b => b.sig).join('; ')}). A bucket is reproduced when its signature appears in this run's ScriptError files (known-script-errors.ts --buckets on the run).`,
    steps: [
      { cmd: 'interaction_sweep', args: { start: true, pack: id, types, worldDefs: false, maxMinutes: 10, secsPerRun: 4, objects: 2 }, waitS: 5 },
      { cmd: 'interaction_sweep', args: { result: true }, waitS: 1, note: 'rows so far; then wait for the end',
        until: { cmd: 'interaction_sweep', args: { result: true, peek: true }, all: [{ path: 'finished', equals: true }], everyS: 30, maxS: 720 } },
    ] };
}

export type Dump = { id: string; head: string; why: string; first_seen: string; evidence: string[] };
export const loadDumps = (path = LIST): Dump[] => JSON.parse(readFileSync(path, 'utf8')).dumps ?? [];
// a mod report dump: the first text line (xml tags aside) matches a dump head, and the file has no exception line and no stack frame
export function matchDump(xml: string, dumps: Dump[] = loadDumps()): Dump | undefined {
  if (/^\s*#\d+:\s*0x[0-9a-f]+/im.test(xml) || parseScriptError(xml).exception) return undefined;
  const first = xml.split(/\r?\n/).map(l => l.replace(/^(\s*<[^>]*>)+/, '').trim()).find(Boolean) ?? '';
  return dumps.find(d => new RegExp(d.head).test(first));
}

export const YIELD_MSG = 'Attempting to yield in a non-yielding context!';
export type YieldGroup = { top: string[]; n: number; hook: boolean; refuse: string };
// 'Sims3.Gameplay.Services.Sims3.Gameplay.Services.Services:Simulate' -> 'Services:Simulate' (identifier characters only)
const shortFrame = (f: string) => f.replace(/[^\w.+:<>\[\],`]/g, '').replace(/^.*\.(?=[^.:]*:)/, '');
const methodTail = (s: string) => s.split(/[^\w]+/).filter(Boolean).slice(-2).join(':');
export function triage(xmls: string[], nativeLog = '', dumps: Dump[] = loadDumps()): { dumps: Record<string, number>; yields: YieldGroup[] } {
  const d: Record<string, number> = {}, groups = new Map<string, YieldGroup>();
  for (const x of xmls) {
    const dump = matchDump(x, dumps);
    if (dump) { d[dump.id] = (d[dump.id] ?? 0) + 1; continue; }
    const p = parseScriptError(x);
    if (!p.message.includes(YIELD_MSG)) continue;
    const top = p.frames.slice(0, 3).map(shortFrame), key = top.join(' < '), g = groups.get(key) ?? { top, n: 0, hook: false, refuse: '' };
    g.n++; g.hook ||= p.frames.some(f => /^Ts3Fixes\./.test(f)); groups.set(key, g);
  }
  // yieldrefuse.cpp: "yieldrefuse: EA yield refused #n (thread t): cause ...; depth ...; in <method> ip 0x..; records: ..." (method names
  // and numbers only). Per group the first unused line whose throwing method is the group's top frame, else the first unused line.
  const lines = nativeLog.split(/\r?\n/).filter(l => /^yieldrefuse: EA yield refused #\d+ /.test(l))
    .map(l => ({ text: l.replace(/^yieldrefuse: EA yield refused /, '').replace(/; records:.*$/, '').slice(0, 240), at: methodTail(/\bin (\S+) ip /.exec(l)?.[1] ?? ''), used: false }));
  for (const g of groups.values()) {
    const want = methodTail(g.top[0] ?? ''), same = lines.find(x => !x.used && want && x.at === want), l = same ?? lines.find(x => !x.used);
    if (l) { l.used = true; g.refuse = `${l.text} (${same ? 'same method' : 'next unused line'})`; }
  }
  return { dumps: d, yields: [...groups.values()] };
}
export function triageLines(t: ReturnType<typeof triage>): string[] {
  const out: string[] = [], dn = Object.values(t.dumps).reduce((a, b) => a + b, 0);
  if (dn) out.push(`${dn} mod report dump(s) written as ScriptError files: not exceptions, not counted (${Object.entries(t.dumps).map(([k, n]) => `${k} ${n}`).join(', ')})`);
  for (const g of t.yields) out.push(`yield in a non-yielding context x${g.n} at ${g.top.join(' < ') || '(no stack)'}; Ts3Fixes frame on the stack: ${g.hook ? 'yes' : 'no'}; yieldrefuse ${g.refuse || 'line: none in ts3native.log'}`);
  return out;
}

// only when run directly: save-matrix.ts imports this module
const argv = process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url) ? process.argv.slice(2) : [];
if (argv[0] === '--self-check') {
  const assert = (await import('node:assert')).strict;
  const known = loadKnown();
  assert.ok(known.every(k => k.id && k.exception && k.frames.length && k.why && k.first_seen && k.evidence.length), 'every entry has id, exception, frames, why, first_seen, evidence');
  assert.equal(new Set(known.map(k => k.id)).size, known.length, 'unique ids');
  const fr = (n: string, op = 'callvirt') => `#X: 0x0003b ${op}   in ${n} () ()`;
  const wed = [
    'Sims3.Gameplay.Situations.Sims3.Gameplay.Situations.WeddingCeremony:CleanUp',
    'Sims3.Gameplay.Autonomy.Sims3.Gameplay.Autonomy.Situation:Exit',
    'Sims3.Gameplay.Situations.Sims3.Gameplay.Situations.WeddingCeremony+RouteToWeddingArch:OnRouteFailed',
    'Sims3.Gameplay.ActorSystems.Sims3.Gameplay.ActorSystems.InteractionQueue:DeQueue',
    'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.Sim:Simulate',
    'ScriptCore.ScriptCore.ScriptProxy:Simulate',
  ];
  const xml = (ex: string, frames: string[]) => `<NRaas.ErrorTrap>\n<Content>\n Lot Name: Sparkling Sands\n\n${ex}: A null value was found where an object instance was required.\n${frames.map((f, i) => fr(f, i === 1 ? '' : 'callvirt').replace('X', String(i))).join('\n')}\n\nLoaded Assemblies:\n Ts3Fixes\n NRaasErrorTrap: Version 100\n</Content>\n</NRaas.ErrorTrap>`;
  const nre = 'System.NullReferenceException';
  assert.deepEqual(parseScriptError(xml(nre, wed)).frames, wed);
  assert.equal(matchKnown(xml(nre, wed), known)?.id, 'ea-wedding-cleanup-nre', 'EA-only wedding stack is known');
  assert.equal(matchKnown(xml(nre, [...wed.slice(0, 4), 'Ts3Fixes.Ts3Fixes.Hooks:Run', ...wed.slice(4)]), known), undefined, 'a ts3fixes frame never matches');
  assert.equal(matchKnown(xml(nre, [...wed, 'NRaas.NRaas.ErrorTrap:Wrap']), known), undefined, 'an NRaas frame never matches');
  assert.equal(matchKnown(xml('System.InvalidCastException', wed), known), undefined, 'other exception type is not known');
  assert.equal(matchKnown(xml(nre, [wed[1], wed[0], ...wed.slice(2)]), known), undefined, 'frame order matters');
  // real 2026-11-16 13:44 stack (weddingarchkeep on): EA's body renamed OnRouteFailedOrig under the pass-through hook frame
  const hookWed = [wed[0], wed[1], wed[2] + 'Orig', 'Ts3Fixes.Fixes+WeddingArchKeepHook:OnRouteFailed', ...wed.slice(3)];
  assert.equal(matchKnown(xml(nre, hookWed), known)?.id, 'ea-wedding-cleanup-nre', 'stack through the WeddingArchKeepHook pass-through is known');
  assert.equal(matchKnown(xml(nre, hookWed.map(f => f.replace('WeddingArchKeepHook', 'WeddingArchKeep'))), known), undefined, 'a non-hook Ts3Fixes frame above an Orig body never matches');
  assert.equal(matchKnown(xml(nre, hookWed.map(f => f.replace('Ts3Fixes.Fixes+', 'Ts3Agent.Fixes+'))), known), undefined, 'a hook-named frame outside Ts3Fixes never matches');
  // weddingcleanup on and EA's body still throws: CleanUpOrig under the WeddingCleanupHook pass-through frame (no catch in the hook)
  const cleanWed = [wed[0] + 'Orig', 'Ts3Fixes.Fixes+WeddingCleanupHook:CleanUp', ...hookWed.slice(1)];
  assert.equal(matchKnown(xml(nre, cleanWed), known)?.id, 'ea-wedding-cleanup-nre', 'stack through both wedding pass-through hooks is known');
  assert.equal(matchKnown(xml(nre, [wed[0] + 'Orig', 'Ts3Fixes.Fixes+WeddingCleanupHook:WcuThrowLog', ...hookWed.slice(1)]), known), undefined, 'a throw from inside our hook body never matches');
  assert.equal(matchKnown(xml(nre, hookWed.filter(f => !f.includes('Ts3Fixes'))).replace('System.NullReferenceException', 'System.InvalidCastException'), known), undefined, 'hook stack, other exception is not known');
  assert.equal(matchKnown('<Content>Destroyed Object Found: Glass</Content>', known), undefined, 'no stack, not known');
  // household book carry error: real frames (probe-out 2026-10-11 all EA; 2026-11-12 through BookHandQueueHook)
  const ae = 'System.ApplicationException';
  const book = "Lala Angelista: Interaction Sims3.Gameplay.Objects.Bookshelf_ReadSomething left an object in the Sim's hand with no carry state machine: Sims3.Gameplay.Objects.BookGeneral";
  const plate = "Lala Angelista: Interaction Sims3.Gameplay.Objects.Plumbing.Sink+WashDishes left an object in the Sim's hand with no carry state machine: Sims3.Gameplay.Objects.CookingObjects.Plate";
  const iq = 'Sims3.Gameplay.ActorSystems.Sims3.Gameplay.ActorSystems.InteractionQueue:';
  const tail = [iq + 'ProcessOneInteraction', 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.Sim:DoInteraction', 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.Sim:Simulate', 'ScriptCore.ScriptCore.ScriptProxy:Simulate'];
  const eaBook = [iq + 'OnError', iq + 'PutDownCarriedObjects', ...tail];
  const hookBook = [iq + 'OnError', iq + 'PdcoOrig', 'Ts3Fixes.Fixes+BookHandQueueHook:PutDownCarriedObjects', ...tail];
  const bx = (msg: string, frames: string[]) => xml(ae, frames).replace(`${ae}: A null value was found where an object instance was required.`, `${ae}: ${msg}`);
  assert.equal(parseScriptError(bx(book, eaBook)).message, book, 'message parsed');
  assert.equal(matchKnown(bx(book, eaBook), known)?.id, 'ea-book-carry-no-statemachine', 'all-EA book carry stack is known');
  assert.equal(matchKnown(bx(book, hookBook), known)?.id, 'ea-book-carry-no-statemachine', 'stack through the BookHandQueueHook pass-through is known');
  assert.equal(matchKnown(bx(plate, eaBook), known), undefined, 'same stack, Plate (not BookGeneral) is not known');
  assert.equal(matchKnown(bx(book, [...hookBook, 'NRaas.NRaas.ErrorTrap:Wrap']), known), undefined, 'a mod frame never matches, hook pair or not');
  assert.equal(matchKnown(xml(nre, [...wed.slice(0, 4), 'Ts3Fixes.Fixes+BookHandQueueHook:PutDownCarriedObjects', ...wed.slice(4)]), known), undefined, 'a hook frame whose callee is not an Orig body never matches');
  // follower vehicle NRE: real frames (probe-out 2026-10-16 all EA via the LynMods visit; 2026-11-16 through VclSubHook0; 2026-11-11 through GoHomeHook)
  const A = 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.', lyn = 'Sims3.Gameplay.Objects.LynMods.StudentUnionLibrary.Sims3.Gameplay.Objects.LynMods.StudentUnionLibrary.VisitCommunityLotLabLecture:';
  const veh = [A + 'Sim:GetOwnedAndUsableVehicle', A + 'Sim:GetOwnedAndUsableVehicle', A + 'SimRoutingComponent:CanBePreferredLeader', A + 'SimRoutingComponent:GetProperLeader', A + 'SimRoutingComponent:CreateGoHereWithInteractionInstance', A + 'SimRoutingComponent:DoRouteWithFollowers', A + 'Sim:DoRouteWithFollowers'];
  const run = ['Sims3.Gameplay.Interactions.Sims3.Gameplay.Interactions.InteractionInstance:RunInteractionWithoutCleanup', ...tail];
  assert.equal(matchKnown(xml(nre, [...veh, lyn + 'Run', ...run]), known)?.id, 'ea-follower-vehicle-nre', 'all-EA follower vehicle NRE is known');
  assert.equal(matchKnown(xml(nre, [...veh, lyn + 'RunOrig', 'Ts3Fixes.Fixes+VclSubHook0:Run', ...run]), known)?.id, 'ea-follower-vehicle-nre', 'through the VclSubHook0 pass-through is known');
  assert.equal(matchKnown(xml(nre, [...veh, 'Sims3.Gameplay.Core.Sims3.Gameplay.Core.GoHome:RunOrig', 'Ts3Fixes.Fixes+GoHomeHook:Run', ...run]), known)?.id, 'ea-follower-vehicle-nre', 'through the GoHomeHook pass-through is known');
  // boat GetOutOntoLand SacsErrorException (from b1ad06dab; real frames: EA-only probe-out 2026-10-17..11-10; through BoatGetOutDiagHook 2026-11-15)
  const sacs = 'Sims3.SimIFace.SacsErrorException';
  const smc = 'Sims3.SimIFace.Sims3.SimIFace.StateMachineClient:RequestState', boat = 'Sims3.Gameplay.Objects.Vehicles.Sims3.Gameplay.Objects.Vehicles.Boat:';
  const eaBoat = [smc, smc, boat + 'GetOutOntoLand', boat + 'GetOut', boat + 'GetOut', boat + 'GetOut', ...tail];
  const hookBoat = [smc, smc, boat + 'GetOutOntoLand', boat + 'GetOutOrig', 'Ts3Fixes.Fixes+BoatGetOutDiagHook:GetOut', boat + 'GetOut', boat + 'GetOut', ...tail];
  const sx = (frames: string[]) => xml(nre, frames).replace(`${nre}: A null value was found where an object instance was required.`, `${sacs}: `);
  assert.equal(matchKnown(sx(eaBoat), known)?.id, 'ea-boat-getout-onto-land-sacs', 'all-EA boat SACS stack is known');
  assert.equal(matchKnown(sx(hookBoat), known)?.id, 'ea-boat-getout-onto-land-sacs', 'boat SACS stack through BoatGetOutDiagHook is known');
  assert.equal(matchKnown(xml(nre, hookBoat), known), undefined, 'boat stack with an NRE (the guard case) is not known');
  assert.equal(matchKnown(sx([smc, smc, boat + 'GetOutIntoWater', ...tail]), known), undefined, 'other boat frame is not known');
  // the same boat SACS on a route through BuRouteHook (real 2026-12-01 frames): DoRoute calls its helper AlwRoute, which calls RouteOrig
  const src = 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.SimRoutingComponent:';
  const buRoute = [src + 'RouteOrig', 'Ts3Fixes.Fixes+BuRouteHook:AlwRoute', 'Ts3Fixes.Fixes+BuRouteHook:DoRoute', 'Sims3.Gameplay.Abstracts.Sims3.Gameplay.Abstracts.GameObject:DoRoute', ...tail];
  assert.equal(matchKnown(sx([...hookBoat.slice(0, 7), src + 'DoSingleRoute', ...buRoute]), known)?.id, 'ea-boat-getout-onto-land-sacs', 'a hook body and its helper of one class (BuRouteHook DoRoute over AlwRoute) fold');
  assert.equal(matchKnown(sx([...hookBoat.slice(0, 7), src + 'DoSingleRoute', ...buRoute.map(f => f.replace('BuRouteHook:DoRoute', 'BuRouteHelper:DoRoute'))]), known), undefined, 'a non-hook ts3fixes frame above a folded helper never matches');
  assert.equal(matchKnown(sx([...hookBoat.slice(0, 7), src + 'DoSingleRoute', ...buRoute.map(f => f.replace('BuRouteHook:DoRoute', 'SflRouteHook:DoRoute'))]), known), undefined, 'a hook frame of another class above a folded helper never matches');
  // A2-ol 2026-12-18 (real frames of ScriptError 12-18-2026__18-07-35__F857632B.xml): List.get_Item out of range in EA's RoutingComponent.DoRoute under BuRouteHook:DoRoute and FvRouteHook:DoRouteWithFollowers
  const aoor = 'System.ArgumentOutOfRangeException', G = 'Sims3.Gameplay.', gen = (ns: string, m: string) => G + ns + '.' + G + ns + '.' + m, srcA = 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.SimRoutingComponent:';
  const rto = gen('Core', 'Lot:RouteToDoor');
  const aoorTop = ['System.Collections.Generic.System.Collections.Generic.List`1:get_Item', gen('ObjectComponents', 'RoutingComponent:DoRoute'), srcA + 'DoSingleRoute'];
  const aoorLow = [rto, rto, rto, gen('Core', 'Lot:RouteToFrontDoor'), gen('Core', 'GoInsideAtStart:Run'), gen('Interactions', 'InteractionInstance:RunInteractionWithoutCleanup'), gen('ActorSystems', 'InteractionQueue:ProcessOneInteraction'), gen('Actors', 'Sim:DoInteraction'), gen('Actors', 'Sim:Simulate'), 'ScriptCore.ScriptCore.ScriptProxy:Simulate'];
  const aoorHook = [srcA + 'RouteOrig', 'Ts3Fixes.Fixes+BuRouteHook:DoRoute', srcA + 'DrwOrig', 'Ts3Fixes.Fixes+FvRouteHook:DoRouteWithFollowers', gen('Actors', 'Sim:DoRouteWithFollowers')];
  const oorX = (frames: string[]) => xml(nre, frames).replace(`${nre}: A null value was found where an object instance was required.`, `${aoor}: Argument is out of range.`);
  assert.equal(matchKnown(oorX([...aoorTop, ...aoorHook, ...aoorLow]), known)?.id, 'ea-routing-doroute-list-oor', 'real A2-ol stack (BuRouteHook + FvRouteHook pass-through) is known');
  assert.equal(matchKnown(oorX([...aoorTop, ...aoorHook.map(f => f.replace('BuRouteHook', 'BuRouteHelper')), ...aoorLow]), known), undefined, 'a non-hook Ts3Fixes frame never matches');
  assert.equal(matchKnown(oorX([...aoorTop, ...aoorHook, gen('Actors', 'Sim:Other'), ...aoorLow.slice(1)]), known), undefined, 'a DoRoute out-of-range from another caller is not known');
  assert.equal(matchKnown(xml(nre, [...aoorTop, ...aoorHook, ...aoorLow]), known), undefined, 'a NullReferenceException on that stack is not known');
  assert.equal(matchKnown(sx([...hookBoat.slice(0, 7), src + 'DoSingleRoute', ...buRoute.slice(1)]), known), undefined, 'a hook helper with no Orig callee never matches');
  // boat GetOutIntoWater SacsErrorException (real frames: EA-only probe-out 2026-10-19..11-09; through BoatGetOutDiagHook 2026-11-17)
  const water = [smc, smc, boat + 'DoSpecificBoatStateMachineBehaviorOnGetOutIntoWater', boat + 'GetOutIntoWater'];
  assert.equal(matchKnown(sx([...water, boat + 'GetOut', boat + 'GetOut', 'Sims3.Gameplay.Objects.Vehicles.Boat+GetOutOfBoat:Run', ...tail]), known)?.id, 'ea-boat-getout-into-water-sacs', 'all-EA boat water SACS stack is known');
  assert.equal(matchKnown(sx([...water, boat + 'GetOutOrig', 'Ts3Fixes.Fixes+BoatGetOutDiagHook:GetOut', boat + 'GetOut', 'Sims3.Gameplay.Objects.Vehicles.Boat+GetOutOfBoat:Run', ...tail]), known)?.id, 'ea-boat-getout-into-water-sacs', 'boat water SACS through BoatGetOutDiagHook is known');
  assert.equal(matchKnown(xml(nre, [...water, boat + 'GetOut', ...tail]), known), undefined, 'boat water stack with an NRE is not known');
  assert.equal(matchKnown(xml(nre, [veh[0], ...veh.slice(2), lyn + 'Run', ...run]), known), undefined, 'GetOwnedAndUsableVehicle not from CanBePreferredLeader is not known');
  // ErrorTrap deref report (real 2026-11-15 shape): known; with a stack it is judged by the stack
  const deref = '<NRaas.ErrorTrap>\n<Content>\n\n-- Correction Logs --\n\nDestroyed Object Found: Sims3.Gameplay.Objects.CookingObjects.PlateServing\n\n\n-- Dereferencing --\n\nPotential Object Found: Sims3.Gameplay.Core.SocialJigOnePerson (ID=0x1, W=False, I=False)\n  Reference Continue: Sims3.Gameplay.Roles.RolePaparazzi+FollowCelebrity mJig\n    UNHANDLED Reference: Sims3.SimIFace.World+FindGoodLocationParams PlacementCheckFunc\n\nLoaded Assemblies:\n System\n</Content>\n</NRaas.ErrorTrap>';
  assert.equal(matchKnown(deref, known)?.id, 'errortrap-deref-report', 'deref report is known');
  const hdr = '<Content>\n-- Dereferencing --\nPotential Object Found: X';
  assert.equal(matchKnown(xml(nre, [...wed, 'NRaas.NRaas.ErrorTrap:Wrap']).replace('<Content>', hdr), known), undefined, 'real mod exception is not rescued by deref text');
  assert.equal(matchKnown(xml('System.InvalidCastException', wed).replace('<Content>', hdr), known), undefined, 'real unknown exception is not rescued by deref text');
  assert.equal(matchKnown('<Content>\n-- Dereferencing --\nno object</Content>', known), undefined, 'header without Potential Object is not known');
  // world-quit teardown race of an in-session reload (real 2026-11-30 frames and messages)
  const msg = (x: string, m: string) => x.replace('A null value was found where an object instance was required.', m);
  const sim = 'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.Sim:';
  const simTail = [sim + 'DoInteraction', sim + 'Simulate', 'ScriptCore.ScriptCore.ScriptProxy:Simulate'];
  const nse = 'System.NotSupportedException', yieldMsg = 'Attempting to yield in a non-yielding context!';
  const exitSlot = ['Sims3.Gameplay.Abstracts.Sims3.Gameplay.Abstracts.GameObject:FindAvailableExitSlot',
    'Sims3.Gameplay.Objects.Seating.Sims3.Gameplay.Objects.Seating.ChairBarStool:StateMachineStandAndExit',
    'Sims3.Gameplay.InteractionsShared.Sims3.Gameplay.InteractionsShared.Stand:Run',
    'Sims3.Gameplay.Interactions.Sims3.Gameplay.Interactions.InteractionInstance:RunInteractionWithoutCleanup',
    'Sims3.Gameplay.ActorSystems.Sims3.Gameplay.ActorSystems.InteractionQueue:ProcessOneInteraction', ...simTail];
  assert.equal(matchKnown(msg(xml(nse, exitSlot), yieldMsg), known)?.id, 'ea-worldquit-exitslot-yield', 'all-EA bar stool exit-slot yield at world quit is known');
  assert.equal(matchKnown(msg(xml(nse, exitSlot), 'Specified method is not supported.'), known), undefined, 'another NotSupportedException message is not known');
  const loopMsg = 'Attempt to call LoopIdle from another thread: 0x0000000000000000 != 0x48ee0034e9d68570 (no sync target)';
  const idle = [sim + 'IdleOrig', 'Ts3Fixes.Fixes+LoopIdleBridgeHook:IdleOrig', 'Ts3Fixes.Fixes+NpIdleHook:IdleOrig',
    'Ts3Fixes.Fixes+QwIdleHook:IdleOrig', 'Ts3Fixes.Fixes+RwIdleHook:LoopIdle', ...simTail];
  assert.equal(matchKnown(msg(xml(ae, idle), loopMsg), known)?.id, 'ea-worldquit-loopidle-no-task', 'the four stacked idle hooks fold into EA LoopIdle');
  assert.equal(matchKnown(msg(xml(ae, [sim + 'LoopIdle', ...simTail]), loopMsg), known)?.id, 'ea-worldquit-loopidle-no-task', 'all-EA LoopIdle stack is known');
  assert.equal(matchKnown(msg(xml(ae, idle), loopMsg.replace('0x0000000000000000', '0x48ee0034e9d68571')), known), undefined, 'a real cross-thread call (a task id, not 0) is not known');
  assert.equal(matchKnown(msg(xml(ae, idle.map(f => f.replace('NpIdleHook:', 'NpIdle:'))), loopMsg), known), undefined, 'a non-hook ts3fixes frame in the idle chain never matches');
  // ---- buckets (docs/901 §4.3), real lines and frames from ts3-runs ----
  const ioor = 'System.IndexOutOfRangeException', mot = 'Sims3.Gameplay.Autonomy.Sims3.Gameplay.Autonomy.';
  const motive = [mot + 'Motive:UpdateMotiveWithDecay', mot + 'Motive:Update', mot + 'Motives:UpdateMotives', mot + 'Autonomy:Update',
    'Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.SimUpdate:Simulate', 'ScriptCore.ScriptCore.ScriptProxy:Simulate'];
  const two = xml(ioor, motive).replace(/(\n\nLoaded Assemblies)/, `\n${ioor}: Array index is out of range.\n${motive.map((f, i) => fr(f).replace('X', String(i))).join('\n')}$1`);
  assert.equal(parseScriptErrors(two).length, 2, 'two exceptions in one ErrorTrap file are two errors');
  assert.deepEqual(parseScriptErrors(two)[1].frames, motive, 'each error keeps its own frames');
  assert.equal(signature(parseScriptErrors(two)[0]).sig, 'IndexOutOfRangeException @ Motive:UpdateMotiveWithDecay < Motive:Update < Motives:UpdateMotives', 'signature = type + first three EA frames');
  const bedRun = ['Sims3.SimIFace.Sims3.SimIFace.StateMachineClient:RequestState', 'Sims3.SimIFace.Sims3.SimIFace.StateMachineClient:RequestState',
    'Sims3.Gameplay.Interactions.Sims3.Gameplay.Interactions.InteractionInstance:Animate', 'Sims3.Gameplay.Objects.Beds.Bed+Bed_BeReadToSleep:Run',
    'Sims3.Gameplay.Interactions.Sims3.Gameplay.Interactions.InteractionInstance:RunInteractionWithoutCleanup', iq + 'ProcessOneInteraction', ...simTail];
  const bs = signature({ exception: 'Sims3.SimIFace.SacsTimeoutException', message: '', frames: bedRun });
  assert.equal(bs.sig, 'Sims3.SimIFace.SacsTimeoutException @ InteractionInstance:Animate < Bed+Bed_BeReadToSleep:Run', 'SimIFace and dispatch wrappers skipped');
  assert.deepEqual(bs.types, ['Sims3.Gameplay.Objects.Beds.Bed'], 'sweep type = the interaction frame\'s outer class');
  assert.equal(signature({ exception: nre, message: '', frames: [...wed.slice(0, 2), 'NRaas.NRaas.ErrorTrap:Wrap', ...wed.slice(2)] }).sig, signature({ exception: nre, message: '', frames: wed }).sig, 'an ErrorTrap wrapper frame does not change the bucket');
  assert.equal(signature({ exception: nre, message: '', frames: hookWed }).ours, '', 'a hook pass-through over EA code is not ours');
  assert.equal(signature({ exception: nre, message: '', frames: ['System.Collections.Generic.System.Collections.Generic.List`1:get_Item', 'Ts3Fixes.Fixes+WeddingCleanupHook:WcuThrowLog', ...hookWed.slice(1)] }).ours, 'Fixes+WeddingCleanupHook:WcuThrowLog', 'a throw in our own hook body (mscorlib frames above it) is ours');
  const lines = [
    'ts3fixes: sharelanes: error at ladder line: NullReferenceException: A null value was found where an object instance was required. [#0: 0x0005f callvirt   in Ts3Fixes.Fixes+LdsQueueHook:WaitForTurn (Sims3.Gameplay.Interactions.InteractionInstance,Sims3.Gameplay.Interfaces.IGameObject,Sims3.G]',
    'ts3fixes: lineswitch: error: InvalidOperationException: Collection was modified;enumeration operation may not execute.',
    'ts3fixes: lineswitch: error: InvalidOperationException: Collection was modified;enumeration operation may not execute.',
    "ts3fixes: vehgetinleak: ChildTaxiBicycle 1494070229661237776 left by Emily Hamada's get-in (threw ResetException): kept (household, selected or live Sim with it); seen 1, released 0, to inventory 0, kept 1",
    'stall watch: sim thread 964 script stack (innermost first): ScriptCore.ExceptionTrap.Notify',
    'stall watch: sim thread 964 script stack (innermost first): ScriptCore.ExceptionTrap.ProcessObjectGuid',
    'ts3fixes: savecleanup: stove-wall: layout report {"objects":[],"error":"McpException: objects: v at tile 3,4: the tool placed nothing"}',
    'ts3fixes: settings on: kBuffGridInPlace, kErrorTrapSpread, kAutLive',
  ];
  const bk = new Buckets();
  bk.log(lines.join('\n'), 'r1', 'on', 'Sims University', loadOurs());
  bk.log(lines[1], 'r2', 'off', '', loadOurs());
  bk.xml(two, 'r2', 'off', '', known);
  const got = (re: RegExp) => bk.sorted().find(b => re.test(b.sig));
  assert.equal(bk.map.size, 5, 'ladder, lineswitch, reset seen, stall Notify, Motive; not ProcessObjectGuid, not McpException, not settings');
  assert.equal(got(/^ours sharelanes at ladder line NullReferenceException \[Fixes\+LdsQueueHook:WaitForTurn\]/)?.ours, 'sharelanes', 'ours line with its frame');
  const lsw = got(/^ours lineswitch /)!;
  assert.deepEqual([lsw.hits, lsw.runs.on.size, lsw.runs.off.size], [3, 1, 1], 'hits per line, each run once per bucket and mode');
  assert.equal(lsw.known, 'ours-lineswitch-shared-buffer (fixed)', 'ours state from the json');
  assert.equal(got(/^ResetException seen by ts3fixes vehgetinleak$/)?.ours, '', 'a reset seen by a report is not ours');
  assert.ok(got(/^stall in ScriptCore\.ExceptionTrap:Notify/), 'stall sample in the report path');
  assert.equal(got(/^IndexOutOfRangeException @ Motive/)?.hits, 2, 'both errors of the file');
  assert.equal(got(/^IndexOutOfRangeException @ Motive/)?.known, 'ea-academic-multiplier-ioor', 'known EA entry');
  assert.deepEqual(sweepRepro(bk.sorted().filter(b => !b.ours), 'x').steps[0].args.types, [], 'no sweep type: no sweep row');
  assert.equal(impact(got(/^stall in/)!), 'cost', 'a stall sample only costs time');
  assert.ok(bk.sorted().indexOf(got(/^stall in/)!) > bk.sorted().indexOf(got(/^ResetException seen/)!), 'a reset ranks above a stall of the same run count');
  const md = renderBuckets(bk);
  assert.ok(md.includes('### Ours') && md.indexOf('ours sharelanes') < md.indexOf('### EA'), 'ours listed apart, first');
  // mod report dumps: the first lines the mods' report writers produce (their format strings), with and without an xml wrapper
  const dumps = loadDumps();
  assert.ok(dumps.length >= 1 && dumps.every(x => x.id && x.head && x.why && x.first_seen && x.evidence.length) && new Set(dumps.map(x => x.id)).size === dumps.length, 'every dump has id, head, why, first_seen, evidence');
  const status = '===== WishVariety status =====\nWishVariety 3.04: ledger connected, log on\nhousehold: Some Player Sim, wishes 3\n===== end of status =====\n';
  const wishLog = '<?xml version="1.0" encoding="utf-8"?>\n<ScriptError>\n<Content>===== WishVariety wish log (periodic) ===== engine 3.04\n-- last 2 events --\n12:01 Some Player Sim wish shown\n===== end of wish log =====\n</Content></ScriptError>';
  assert.equal(matchDump(status, dumps)?.id, 'wishvariety-dump'); assert.equal(matchDump(wishLog, dumps)?.id, 'wishvariety-dump', 'behind xml tags');
  // LagScope's reports are LagScope_<kind>_*.xml files (its OpenReport: the game's export-file call), not ScriptError files: not listed
  assert.equal(matchDump('===== LagScope 2.64 quit report =====\nframes 100\n', dumps), undefined);
  assert.equal(matchDump('===== OtherMod status =====\n', dumps), undefined, 'a mod that is not listed still counts');
  assert.equal(matchDump('note\n' + status, dumps), undefined, 'the head must be the first text line');
  assert.equal(matchDump(status + fr('Sims3.Gameplay.Actors.Sims3.Gameplay.Actors.Sim:Simulate').replace('X', '0') + '\n', dumps), undefined, 'a stack frame: a real error, never a dump');
  assert.equal(matchDump(status + 'System.NullReferenceException: x\n', dumps), undefined, 'an exception line: never a dump');
  assert.equal(matchDump(xml(nre, wed), dumps), undefined); assert.equal(matchKnown(status, known), undefined, 'a dump is not a known EA error either');
  assert.equal(matchDump(status, []), undefined, 'mutation: without the allowlist the same file is not excused');
  // yield triage: the 2026-11-29 shape (Services.Simulate sim_sleep from ScriptProxy.Simulate, docs/537 §40) and the bar stool stack above
  const svc = ['Sims3.Gameplay.Services.Sims3.Gameplay.Services.Services:Simulate', 'ScriptCore.ScriptCore.ScriptProxy:Simulate'];
  const yx = (frames: string[]) => msg(xml(nse, frames), yieldMsg);
  const refuse = (n: number, m: string) => `yieldrefuse: EA yield refused #${n} (thread 4242): cause state+0x148 clear (not a yieldable state); depth (state+0x140) 1, state+0x148 0; in ${m} ip 0x37; records: [0] fin=0 ${m} [1] fin=0 ScriptCore.ScriptProxy:Simulate`;
  const log = ['ts3native 0.36.309-m1203 x', refuse(1, 'Sims3.Gameplay.Abstracts.GameObject:FindAvailableExitSlot'), 'gcsize: gc=1', refuse(2, 'Sims3.Gameplay.Services.Services:Simulate')].join('\r\n');
  const hooked = [exitSlot[0], exitSlot[1] + 'Orig', 'Ts3Fixes.Fixes+BarStoolHook:StateMachineStandAndExit', ...exitSlot.slice(2)];
  const tri = triage([yx(svc), status, yx(svc), yx(hooked), xml(nre, wed), wishLog], log, dumps);
  assert.deepEqual(tri.dumps, { 'wishvariety-dump': 2 });
  assert.deepEqual(tri.yields.map(g => [g.top.join(' < '), g.n, g.hook]), [['Services:Simulate < ScriptProxy:Simulate', 2, false], ['GameObject:FindAvailableExitSlot < ChairBarStool:StateMachineStandAndExitOrig < Fixes+BarStoolHook:StateMachineStandAndExit', 1, true]]);
  assert.match(tri.yields[0].refuse, /^#2 \(thread 4242\): cause state\+0x148 clear .* in Sims3\.Gameplay\.Services\.Services:Simulate ip 0x37 \(same method\)$/, 'paired by the throwing method, records cut');
  assert.match(tri.yields[1].refuse, /^#1 .*FindAvailableExitSlot ip 0x37 \(same method\)$/);
  const tlines = triageLines(tri);
  assert.equal(tlines.length, 3); assert.match(tlines[0], /^2 mod report dump\(s\) .* not counted \(wishvariety-dump 2\)$/);
  assert.match(tlines[1], /^yield in a non-yielding context x2 at Services:Simulate < ScriptProxy:Simulate; Ts3Fixes frame on the stack: no; yieldrefuse #2 /); assert.match(tlines[2], /x1 at GameObject:FindAvailableExitSlot .* Ts3Fixes frame on the stack: yes; /);
  assert.ok(!tlines.join('\n').includes('Some Player Sim') && !tlines.join('\n').includes('Sparkling Sands'), 'no name or lot from the xml reaches the summary');
  const noLog = triage([yx(svc), yx(hooked)], refuse(7, 'Other.Type:Method'), dumps);
  assert.match(noLog.yields[0].refuse, /^#7 .* \(next unused line\)$/); assert.equal(noLog.yields[1].refuse, '', 'one log line pairs once');
  assert.match(triageLines(noLog)[1], /yieldrefuse line: none in ts3native\.log$/);
  assert.deepEqual(triage([xml(nre, wed)], log, dumps), { dumps: {}, yields: [] }, 'another exception is not grouped');
  console.log('known-script-errors self-check: PASS');
} else if (argv[0] === '--buckets') {
  const opt = (k: string) => { const i = argv.indexOf(k); return i > 0 ? argv[i + 1] : undefined; };
  const bk = scanRuns(opt('--runs') ?? join(homedir(), 'dev', 'ts3-runs'), opt('--user-dir'));
  const md = renderBuckets(bk);
  if (opt('--md')) writeFileSync(opt('--md')!, md + '\n'); else console.log(md);
  if (opt('--json')) writeFileSync(opt('--json')!, JSON.stringify(bk.sorted().map(b => ({ ...b, runs: { on: [...b.runs.on], off: [...b.runs.off], user: [...b.runs.user] }, worlds: Object.fromEntries(b.worlds) })), null, 1) + '\n');
  if (opt('--sweep')) writeFileSync(opt('--sweep')!, JSON.stringify(sweepRepro(bk.sorted().filter(b => !b.ours && !b.known), 'scripterr-sweep', Number(opt('--sweep-max') ?? 20)), null, 1) + '\n');
} else if (argv.length) {
  const known = loadKnown(), li = argv.indexOf('--log'), logFile = li >= 0 ? argv[li + 1] : undefined, files = argv.filter((a, i) => a !== '--log' && (li < 0 || i !== li + 1));
  const xmls = files.map(f => readFileSync(f, 'utf8'));
  files.forEach((f, i) => { const dump = matchDump(xmls[i]); console.log(`${f}: ${dump ? 'dump ' + dump.id : matchKnown(xmls[i], known)?.id ?? 'unknown'}`); });
  for (const l of triageLines(triage(xmls, logFile ? readFileSync(logFile, 'utf8') : ''))) console.log(l);
}
