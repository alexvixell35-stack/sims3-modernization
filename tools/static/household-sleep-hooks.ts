// Which hooks of ours can sleep on a HOUSEHOLD Sim's stack (docs/1016 §17). Static only, no game files: reads the swap table
// (docs/data/swap-stack-audit.csv: every Patch of mods/ts3fixes/src with "can yield" from the managed call graph, kept by
// tools/swap-stack-audit.ts), sSmAllowed (SaveStackHooks.cs), the install path of each Patch call and the v0.3.5 tuning.
//   node tools/static/household-sleep-hooks.ts [--release=<ref>] [--write] [--self-check]
//     default: prints the counts and the open hook classes; --write: also docs/data/household-sleep-hooks.csv (sorted open first)
//     --release: the ref whose tuning counts (default origin/release/v035-final-3: TUNING_XML in tools/setup/build-fixes.ts,
//     else the [Tunable] default in Instantiator.cs; a tuning that is in neither reads its HEAD value)
// Per hook class: listed (sSmAllowed) > in review (G) > not needed (cannot yield; not installed with the release tuning;
// the target never runs on a Sim's task [inferred from its role]) > open. Install: the Patch call's enclosing method and its
// callers up to Apply (C# defaults, docs/124 §17.8) or ApplyTuned (package tuning); `if (cond) return;` before the call and
// `if (cond) { .. }` around it are the gates; only conditions made of switch reads are evaluated, anything else counts as true.
// Hooks swapped outside the table (CompatResolve kCrHooks, CopyStub) are listed by hand below.
import { execFileSync } from 'node:child_process';
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..');
const SRC = 'mods/ts3fixes/src';
const AUDIT = join(ROOT, 'docs', 'data', 'swap-stack-audit.csv');
const OUT = join(ROOT, 'docs', 'data', 'household-sleep-hooks.csv');
// reviewed by the other helper of request 7715970837 (worktree G)
export const IN_REVIEW = ['CpExitHook', 'RheEnterHook', 'CbTruckHook', 'SlrPartsHook', 'DanceFloorDiagHook', 'EpkApproachHook', 'BuRouteHook'];

// mutant: ["gate ignored", "if (v === false) return false;  // gate", "if (false) return false;  // gate"]
// mutant: ["else not negated", "{ out.push(neg(cond)); continue; }  // else", "{ out.push(cond); continue; }  // else"]
// mutant: ["early return not negated", "out.push(neg(cond));  // early", "out.push(cond);  // early"]
// mutant: ["or as and", "if (vs.some(v => v === true)) return true;", "if (vs.every(v => v === true)) return true;"]
// mutant: ["listed not first", "if (listed.has(c) || isListed) return 'listed';", ""]
// mutant: ["not yielding counted", "if (!yields) return 'not needed';", ""]
// mutant: ["tail as after", "if ((tail === ';' || tail === '') && (isReturn ||", "if (false && (isReturn ||"]
// mutant: ["helper not seen", "if (!calls.length) return 'helper';", "if (!calls.length) return 'after';"]
// mutant: ["spurious hop ignored", "if (i > 0 && SPURIOUS.test(hops[i])) return 'weak';", ""]
// mutant: ["direct path weak", "if (n <= 1) return 'strong';", ""]
// mutant: ["hand role ignored", "if (role || HAND[c] ||", "if (role ||"]

// Comments blanked; strings blanked too unless keepStrings (same length, line breaks kept).
export function mask(s: string, keepStrings: boolean): string {
  let out = '', i = 0;
  while (i < s.length) {
    const c = s[i], d = s[i + 1];
    if (c === '/' && d === '/') { let j = s.indexOf('\n', i); if (j < 0) j = s.length; out += ' '.repeat(j - i); i = j; continue; }
    if (c === '/' && d === '*') { let j = s.indexOf('*/', i + 2); j = j < 0 ? s.length : j + 2; out += s.slice(i, j).replace(/[^\n]/g, ' '); i = j; continue; }
    if (c === '"' || c === "'" || (c === '@' && d === '"')) {
      let j = i + (c === '@' ? 2 : 1); const q = c === '@' ? '"' : c;
      while (j < s.length) { if (c !== '@' && s[j] === '\\') { j += 2; continue; } if (s[j] === q) { if (c === '@' && s[j + 1] === '"') { j += 2; continue; } j++; break; } if (s[j] === '\n' && c !== '@') break; j++; }
      out += keepStrings ? s.slice(i, j) : q + ' '.repeat(Math.max(0, j - i - 2)) + (j - i >= 2 ? q : ''); i = j; continue;
    }
    out += c; i++;
  }
  return out;
}

function closeAt(code: string, open: number, o = '{', c = '}'): number { let d = 0; for (let i = open; i < code.length; i++) { if (code[i] === o) d++; else if (code[i] === c && --d === 0) return i; } return -1; }

type Meth = { name: string; at: number; open: number; end: number };
// method (and local function) bodies of a file: name, '{', '}'
export function methods(code: string): Meth[] {
  const out: Meth[] = [];
  const re = /\b(\w+)\s*(?:<[\w\s,<>\[\]]*>)?\s*\(/g;
  for (let m = re.exec(code); m; m = re.exec(code)) {
    if (/^(if|for|foreach|while|switch|catch|using|lock|fixed|return|new|base|this|typeof|sizeof|nameof|default|checked|unchecked|get|set|when)$/.test(m[1])) continue;
    const p = closeAt(code, m.index + m[0].length - 1, '(', ')');
    if (p < 0) continue;
    let k = p + 1; while (/\s/.test(code[k] ?? '')) k++;
    if (code.startsWith(':', k)) { const b = code.indexOf('{', k); const semi = code.indexOf(';', k); if (b < 0 || (semi >= 0 && semi < b)) continue; k = b; }  // constructor initializer
    if (code[k] !== '{') continue;
    let st = m.index - 1; while (st >= 0 && /\s/.test(code[st])) st--;
    if (st < 0 || !/[\w>\]]/.test(code[st])) continue;  // a declaration has a type or modifier before its name
    const prevWord = /(\w+)\s*$/.exec(code.slice(Math.max(0, st - 40), st + 1));
    if (prevWord && /^(return|new|else|throw|await|in|is|as)$/.test(prevWord[1])) continue;
    const end = closeAt(code, k);
    if (end > 0) out.push({ name: m[1], at: m.index, open: k, end });
  }
  return out;
}
export function enclosing(ms: Meth[], pos: number): Meth | null {
  let best: Meth | null = null;
  for (const m of ms) if (m.open < pos && pos < m.end && (!best || m.end - m.open < best.end - best.open)) best = m;
  return best;
}

const neg = (c: string) => '!(' + c + ')';
// conditions that decide whether code at pos runs: early `if (c) return` before it (negated), `if (c)` around it, `else` of one
export function gates(code: string, m: Meth, pos: number, text = code): string[] {
  const out: string[] = [];
  const re = /\bif\s*\(/g; re.lastIndex = m.open;
  for (let x = re.exec(code); x && x.index < pos; x = re.exec(code)) {
    const po = x.index + x[0].length - 1, pc = closeAt(code, po, '(', ')');
    if (pc < 0 || pc > pos) continue;
    const cond = text.slice(po + 1, pc).trim();
    let k = pc + 1; while (/\s/.test(code[k])) k++;
    let stEnd: number;
    if (code[k] === '{') stEnd = closeAt(code, k); else { stEnd = k; let d = 0; while (stEnd < code.length) { const ch = code[stEnd]; if (ch === '(' || ch === '{') d++; else if (ch === ')' || ch === '}') d--; else if (ch === ';' && d === 0) break; stEnd++; } }
    if (k <= pos && pos <= stEnd) { out.push(cond); continue; }
    let e = stEnd + 1; while (/\s/.test(code[e] ?? '')) e++;
    if (code.startsWith('else', e) && !/\w/.test(code[e + 4])) {
      let f = e + 4; while (/\s/.test(code[f])) f++;
      const fe = code[f] === '{' ? closeAt(code, f) : code.indexOf(';', f);
      if (f <= pos && pos <= fe && !code.startsWith('if', f)) { out.push(neg(cond)); continue; }  // else
    }
    // an early return at the method's own level: `if (c) return;` or `if (c) { ... return; }` that ends before pos
    const body = code.slice(k, stEnd + 1);
    const depthOk = code.slice(m.open + 1, x.index).split('{').length - code.slice(m.open + 1, x.index).split('}').length === 0;
    const inner = body.replace(/^\{/, '').replace(/\}$/, '');
    if (depthOk && !/[{}]/.test(inner) && /(?:^|;)\s*return\b[^;]*;\s*$/.test(inner) && stEnd < pos) out.push(neg(cond));  // early
  }
  return out;
}

export type Env = { switchOf: Map<string, string>; value: (tuning: string) => boolean | null };
// three-valued: true, false, null (unknown). A condition is one of: switch reads, !, &&, ||, parentheses; else null
export function evalCond(c: string, env: Env): boolean | null {
  c = c.trim();
  const top = (s: string, op: string) => { const parts: string[] = []; let d = 0, last = 0; for (let i = 0; i < s.length; i++) { const ch = s[i]; if (ch === '(') d++; else if (ch === ')') d--; else if (d === 0 && s.startsWith(op, i)) { parts.push(s.slice(last, i)); last = i + op.length; i += op.length - 1; } } parts.push(s.slice(last)); return parts; };
  const ors = top(c, '||');
  if (ors.length > 1) { const vs = ors.map(p => evalCond(p, env)); if (vs.some(v => v === true)) return true; return vs.every(v => v === false) ? false : null; }
  const ands = top(c, '&&');
  if (ands.length > 1) { const vs = ands.map(p => evalCond(p, env)); if (vs.some(v => v === false)) return false; return vs.every(v => v === true) ? true : null; }
  if (c.startsWith('!')) { const v = evalCond(c.slice(1), env); return v === null ? null : !v; }
  if (c.startsWith('(') && closeAt(c, 0, '(', ')') === c.length - 1) return evalCond(c.slice(1, -1), env);
  let m = /^Instantiator\s*\.\s*(k\w+)$/.exec(c);
  if (m) return env.value(m[1]);
  m = /^(?:ShortcutOn|ShortcutOnSlow|On|TunedOn|SwitchOn)\s*\(\s*"(\w+)"\s*\)$/.exec(c);
  if (m) { const t = env.switchOf.get(m[1]); return t ? env.value(t) : null; }
  return null;
}
function mentionsSwitch(c: string): boolean { return /Instantiator\s*\.\s*k\w+|(?:ShortcutOn|ShortcutOnSlow|TunedOn|SwitchOn)\s*\(\s*"/.test(c); }

// a gate list: false = the code never runs with this tuning, true/null = runs (unknown counts as runs)
export function runs(conds: string[], env: Env): boolean {
  for (const c of conds) { if (!mentionsSwitch(c)) continue; const v = evalCond(c, env); if (v === false) return false;  // gate
  }
  return true;
}

type Src = { file: string; code: string; text: string; ms: Meth[] };
type Install = { installed: boolean; roots: string[]; gates: string[] };
// call sites by name (not a declaration): name -> [src, pos]
const sCalls = new WeakMap<Src[], Map<string, [Src, number][]>>();
function callIndex(srcs: Src[]): Map<string, [Src, number][]> {
  let ix = sCalls.get(srcs);
  if (ix) return ix;
  ix = new Map();
  for (const t of srcs) {
    const decl = new Set(t.ms.map(d => d.at));
    for (const x of t.code.matchAll(/(?:(?<![\w.])|(?<=\bFixes\s*\.\s*))(\w+)\s*\(/g)) {
      if (decl.has(x.index!)) continue;  // its own declaration
      if (!ix.has(x[1])) ix.set(x[1], []);
      ix.get(x[1])!.push([t, x.index!]);
    }
  }
  sCalls.set(srcs, ix);
  return ix;
}
// is the code at (src, pos) reached from Apply / ApplyTuned with the tuning? roots: the entry methods found
export function installOf(srcs: Src[], s: Src, pos: number, env: Env): Install {
  const m = enclosing(s.ms, pos);
  if (!m) return { installed: true, roots: ['?'], gates: [] };
  const gs = gates(s.code, m, pos, s.text).filter(mentionsSwitch);
  const up = methodInstall(srcs, s, m, env);
  return { installed: runs(gs, env) && up.installed, roots: up.roots, gates: [...new Set([...gs, ...up.gates])] };
}
const sMemo = new WeakMap<Env, Map<string, Install>>();
// is the method reached? Apply and ApplyTuned are the roots; a method in progress (a cycle) adds nothing
function methodInstall(srcs: Src[], s: Src, m: Meth, env: Env): Install {
  if (m.name === 'Apply' || m.name === 'ApplyTuned') return { installed: true, roots: [m.name], gates: [] };
  if (m.name === 'Instantiator' && s.file === 'Instantiator.cs') return { installed: true, roots: ['Instantiator (startup and world-load handlers)'], gates: [] };
  let memo = sMemo.get(env); if (!memo) { memo = new Map(); sMemo.set(env, memo); }
  const key = s.file + ':' + m.open;
  const had = memo.get(key);
  if (had) return had;
  const res: Install = { installed: false, roots: [], gates: [] };
  memo.set(key, res);  // in progress: a cycle back here adds nothing
  for (const [t, at] of callIndex(srcs).get(m.name) ?? []) {
    const e = enclosing(t.ms, at);
    if (!e || (t === s && e.open === m.open)) continue;
    const up = installOf(srcs, t, at, env);
    for (const r of up.roots) if (!res.roots.includes(r)) res.roots.push(r);
    for (const g of up.gates) if (!res.gates.includes(g)) res.gates.push(g);
    if (up.installed) res.installed = true;
  }
  if (!res.roots.length) res.roots.push('no caller:' + m.name);
  return res;
}

// the hook method's shape around the stub call
export function shape(cls: string, hookM: string, stub: string, srcs: Src[], first?: string): string {
  const order = first ? [...srcs.filter(x => x.file === first), ...srcs.filter(x => x.file !== first && x.code.includes(cls))] : srcs;
  for (const s of order) {
    const cm = new RegExp(`\\bclass\\s+${cls}\\b[^{;]*\\{`, 'g').exec(s.code);
    if (!cm) continue;
    const co = cm.index + cm[0].length - 1, ce = closeAt(s.code, co);
    const m = s.ms.find(x => x.name === hookM && x.open > co && x.end < ce);
    if (!m) continue;
    const body = s.code.slice(m.open + 1, m.end);
    const calls = [...body.matchAll(new RegExp(`(?<![\\w])${stub}\\s*\\(`, 'g'))];
    if (!calls.length) return 'helper';  // the hook method does not call the stub itself
    const last = calls[calls.length - 1].index!;
    const p = closeAt(body, body.indexOf('(', last), '(', ')');
    const tail = body.slice(p + 1).replace(/\s+/g, '');
    const before = body.slice(0, last).replace(/\s+/g, ' ').trimEnd();
    const isReturn = /return\s*(\([^()]*\)\s*)?$/.test(before) || /=\s*$/.test(before) && /^;return\w+;$/.test(tail);
    if (/\bfinally\b/.test(body)) return 'after';
    if ((tail === ';' || tail === '') && (isReturn || /void/.test(s.code.slice(Math.max(0, m.open - 200), m.open)))) return 'tail';
    if (/^;return\w+;$/.test(tail) && /\b(\w+)\s*=\s*$/.test(before)) return 'tail';
    return 'after';
  }
  return '?';
}

type Row = { hook: string; target: string; method: string; file: string; stub: string; yields: string; proof: string; purpose: string };
export function parseCsv(t: string): Row[] {
  const lines = t.split(/\r?\n/).filter(Boolean), head = lines[0].split(',');
  const cells = (l: string) => { const o: string[] = []; let cur = '', q = false; for (let i = 0; i < l.length; i++) { const c = l[i]; if (q) { if (c === '"' && l[i + 1] === '"') { cur += '"'; i++; } else if (c === '"') q = false; else cur += c; } else if (c === '"') q = true; else if (c === ',') { o.push(cur); cur = ''; } else cur += c; } o.push(cur); return o; };
  return lines.slice(1).map(l => { const c = cells(l); const r: Record<string, string> = {}; head.forEach((h, i) => r[h] = c[i] ?? ''); return r as unknown as Row; });
}

// targets that never run on a Sim's task [inferred from the role]: UI and CAS, persistence and the save, world and lot
// setup, spawners, story progression, alarms of world objects. A class here can still be called from a Sim's interaction;
// each rule names why that is not expected.
export const NOT_SIM_TASK: [RegExp, string][] = [
  [/^(CAS\w*|Hud\w*|MapView\w*|ItemGrid|MotivesPanel\w*|MotiveBar|SimDisplay|BuyController|BuildController|EditTownController|Responder|LiveDragHelperModel|UIManager|ModalDialog|\w*Dialog|\w*Panel|\w*Controller|\w*Model|TooltipManager|SimpleMessageDialog|PieMenu|InWorldState|GameStates|LoadSaveManager|PlayFlowInWorldFlow|Gameflow)\b/, 'UI, CAS or game state: the UI task, not a Sim'],
  [/^(Persist\w*|PersistedClass\w*|TaskStateCollection|TaskControl|ScriptCore\.Persist|ReferenceHashtable)\b/, 'persistence or the save writer'],
  [/^(ObjectSpawner|SpawnerBase|FishingSpotData|CollectionHelperSingleton|\w*Spawner\w*)\b/, 'spawners: world setup and their alarms'],
  [/^(Demographics\w*|StoryProgression\w*|\w*Demographic|AddRoommate|HouseholdTooBigDemographic|HouseholdTooSmallDemographic|LotDensity)\b/, 'story progression: its own task'],
];

// How strong is "can yield"? The call graph follows every override of a virtual call, so a path through an unrelated
// class's override (a buoy's state machine, a skill meter's Dispose, a posture's idle) reaches a yield the method never runs
// in play. strong: the path reaches a waiting EA method (animation, route, sync, loop, sleep) before any such hop, or the
// row was written by hand; weak: only through such a hop, or more than 4 hops [inferred: probably never sleeps].
const SLEEPER = /::(LoopIdle|AnimateSim|AnimateJoinSims|AnimateInteractionWithSim|AnimateExitRabbitHole|AnimateAndStartRiding|AnimateGetBook|DoRoute\w*|DoSingleRoute|PerformRoute|PerformAction|DoPortal|RouteTo\w*|RouteNear\w*|RouteOutside|RouteCloseToSim|PlaySoloAnimation|PlayReaction|PlayRouteFailure|RouteFailure|WaitFor\w*|StartSync|DoLoop|DoTimedLoop|FadeOut|FadeIn|AcquireLane|PushSimsStatic|WaitForCarpool|YieldIfPossible|Wait|SwitchToOutfitWithSpin|DriveAwayInNpcCar|SaveGameSynchronous|EnterRabbitHole|GoToStance|MopTile|SleepLoop|OneShotRouteToLot|OnPortalStart|SetupTwoPersonSocial|SharedNearDistanceBehavior|Run)\b/;
const SPURIOUS = /^(ScubaBuoy|SkillMeter|BoxStall|Harvester\+Harvest|Backpack\+|Kraken|BBallHoop|BBallArcade|SlidingBookcase|PetHygienator|GhostHunter|Localization|SeasonsManager|GameObject::get_|ProgressMeter|StageLightObject|DancerServiceSituation|PromSituation|CarOwnable::PlaceAt|Boat::|PortableMp3Player|OccultPlantSim|ScavengerOpportunity|CareerSelectionModel|KillServoBot|Camera::|EditTownModel|CauseEffectSpawner|WeatherStone::Animate)/;
export function evidence(proof: string, yields: string): 'strong' | 'weak' {
  if (yields === '?' ) return 'weak';
  if (!/ > /.test(proof) || /hand|by hand|written by hand|hand-checked|not recomputed/.test(proof)) return 'strong';
  const hops = proof.split(' > ').map(h => h.trim());
  let n = hops.length - 1;
  for (const h of hops) { const m = /^\.\. (\d+) \.\.$/.exec(h); if (m) n += Number(m[1]) - 1; }
  if (n <= 1) return 'strong';  // the method itself calls the yield
  for (let i = 0; i < hops.length - 1; i++) {
    if (i > 0 && SPURIOUS.test(hops[i])) return 'weak';
    if (SLEEPER.test('::' + hops[i].split('::').pop()) && (i > 0 || /::(LoopIdle|DoRoute\w*|PerformAction|PerformRoute|DoPortal|RouteTo\w*|WaitFor\w*|StartSync|AnimateExitRabbitHole|OneShotRouteToLot|RouteCloseToSim|RouteOutside|OnPortalStart)$/.test(hops[i]))) return n <= 4 || i <= 2 ? 'strong' : 'weak';
  }
  return 'weak';
}

// Read by hand from each hook's target and purpose (2026-12-14): never on a household Sim's stack [inferred from the role].
// Only clear cases; a target a household Sim can run stays open.
export const HAND: Record<string, string> = {
  CompactSaveTaskHook: 'OptionsModel.SaveGameTask is the save task itself, not a Sim',
  MtkVisHook: 'the map tag visibility task (UI), not a Sim',
  SlkHook: 'selection-change handlers of the HUD, camera and trackers: the UI task',
  BNcHook: 'an NPC car with no driver: the car\'s own task',
  TrafficReleaseHook: 'an NPC car driving off and released: the car\'s own task',
  IceCreamHook: 'the ice cream truck\'s own route task (G reviews the food truck\'s CbTruckHook)',
  HrCreateHook: 'Service.CreateSim: the service creating its NPC',
  NpcPopServicesHook: 'Services.Simulate: the services manager\'s task',
  NpcPopSendHook: 'SendSimHome: role Sims (bartenders, staff) whose role ends; household Sims hold no role [inferred]',
  BCsHook: 'the carpool driver\'s run (an NPC); riders wait in their own interactions',
  SwAbuseWaitHook: 'a social worker situation state (NPC), started from the situation, not a household interaction',
  SwAdoptWaitHook: 'a social worker situation state (NPC)',
  SwPetAdoptWaitHook: 'a social worker situation state (NPC)',
  SwPutUpWaitHook: 'a social worker situation state (NPC)',
  UsfRunHook: 'the unicorn spawn function (world), not a Sim',
  WlsHerdHook: 'the wild horse herd callback (NPC horses)',
  BouncerHook: 'the bouncer NPC\'s door watch (BouncerRunHook on its Run is listed)',
  BEp4FdInfoHook: 'future descendant households built at world load (no Sim task)',
  DestroyMyselfHook: 'Sim.DestroyMyself: pushed on NPCs that leave the world',
  AgeUpAbortHook: 'AgingState.PreInstantiateSim: Sims that are not in the world; the active household is [inferred]',
  IpAgeHook: 'AgingState.PreInstantiateSim, as AgeUpAbortHook',
  ElHooks: 'build/buy exit and lot placement of objects: build mode and lot setup [inferred]',
};

export type Out = { cls: string; verdict: string; why: string; targets: string[]; file: string; install: string; shape: string; evidence: string };

export function classify(rows: Row[], srcs: Src[], listed: Set<string>, env: Env): Out[] {
  const by = new Map<string, Row[]>();
  for (const r of rows) {
    const c = r.hook.startsWith('kVclSubHooks[]') ? 'VclSubHook0-5' : r.hook.split('.')[0];
    if (!by.has(c)) by.set(c, []);
    by.get(c)!.push(r);
  }
  const out: Out[] = [];
  for (const [c, rs] of by) {
    const yr = rs.filter(r => r.yields !== 'no');
    const yields = yr.length > 0;
    const ev = yr.some(r => evidence(r.proof, r.yields) === 'strong') ? 'strong' : yields ? 'weak' : '';
    const isListed = c === 'VclSubHook0-5' ? listed.has('VclSubHook0') : listed.has(c);
    const tg = (yields ? yr : rs).map(r => `${r.target}.${r.method}${r.yields === '?' ? ' (yield ?)' : ''}`);
    // install: any yielding row's Patch call reached with the release tuning
    let inst: Install | null = null; let shp = '?';
    for (const r of yr) {
      const hm = r.hook.split('.')[1];
      const s = srcs.find(x => x.file === r.file);
      if (!s) continue;
      const hookCls = c === 'VclSubHook0-5' ? 'kVclSubHooks' : c;
      const re = new RegExp(`Patch\\s*\\(`, 'g');
      for (let x = re.exec(s.text); x; x = re.exec(s.text)) {
        const pe = closeAt(s.code, x.index + x[0].length - 1, '(', ')');
        const call = s.text.slice(x.index, pe + 1);
        if (!call.includes(hookCls) || !call.includes(`"${hm}"`)) continue;
        const i = installOf(srcs, s, x.index, env);
        if (!inst) inst = i; else { inst.installed ||= i.installed; inst.roots = [...new Set([...inst.roots, ...i.roots])]; inst.gates = [...new Set([...inst.gates, ...i.gates])]; }
      }
      if (!inst) {  // a wrapper of Patch (Hook(failed, ...), AutShadow's helper): the typeof(Hook) with the hook method's name near it
        const re2 = new RegExp(`typeof\\(${hookCls}\\)[^;]{0,200}?"${hm}"`, 'g');
        for (const t of [s, ...srcs.filter(x => x !== s)]) { const x = re2.exec(t.text); if (x) { inst = installOf(srcs, t, x.index, env); inst.roots = inst.roots.map(r => r + ' (wrapper)'); break; } }
      }
      if (shp === '?') shp = shape(c === 'VclSubHook0-5' ? 'VclSubHook0' : c, hm, r.stub, srcs, r.file);
    }
    const instText = !inst ? 'Patch call not found' : `${inst.installed ? 'installed' : 'NOT installed'} via ${inst.roots.join('+')}${inst.gates.length ? ' if ' + inst.gates.map(g => g.replace(/\s+/g, ' ')).join(' & ') : ''}`;
    const role = NOT_SIM_TASK.find(([re]) => yr.every(r => re.test(r.target)));
    const verdict = ((): string => {
      if (IN_REVIEW.includes(c)) return 'in review (G)';
      if (listed.has(c) || isListed) return 'listed';
      if (!yields) return 'not needed';
      if (!inst || inst.roots.every(r => r === '?' || r.startsWith('no caller'))) return 'not classified';
      if (inst && !inst.installed) return 'not needed';
      if (role || HAND[c] || yr.every(r => r.target.startsWith('mod:Overwatch') || r.target.startsWith('mod:ErrorTrap'))) return 'not needed';
      return 'open';
    })();
    const why = verdict === 'listed' ? 'in sSmAllowed' : verdict === 'in review (G)' ? 'reviewed in worktree G'
      : !yields ? 'cannot yield (swap table)'
      : inst && !inst.installed ? 'not installed with the v0.3.5 tuning: ' + instText
      : role ? 'never on a Sim task [inferred]: ' + role[1]
      : HAND[c] ? 'never on a household stack [inferred]: ' + HAND[c]
      : verdict === 'not needed' ? 'never on a Sim task [inferred]: another mod\'s own alarm or timer task (NRaas Overwatch / ErrorTrap), installed only with that mod'
      : verdict === 'not classified' ? 'install path not found by the scan: ' + instText
      : shp === 'tail' ? 'nothing of ours after the body (`return Orig()` last): review to list'
      : shp === 'helper' ? 'a helper of ours calls the body'
      : shp === 'after' ? 'code of ours after the body (or a finally)' : 'shape not read';
    out.push({ cls: c, verdict, why: (verdict === 'open' && ev === 'weak' ? 'weak yield path [inferred: probably never sleeps]; ' : '') + why, targets: [...new Set(tg)], file: rs[0].file, install: instText, shape: shp, evidence: ev });
  }
  const order = ['open', 'not classified', 'in review (G)', 'listed', 'not needed'];
  return out.sort((a, b) => order.indexOf(a.verdict) - order.indexOf(b.verdict) || (a.evidence === 'strong' ? 0 : 1) - (b.evidence === 'strong' ? 0 : 1) || a.file.localeCompare(b.file) || a.cls.localeCompare(b.cls));
}

function git(args: string[]): string { return execFileSync('git', args, { windowsHide: true, cwd: ROOT, encoding: 'utf8', maxBuffer: 256 * 1024 * 1024 }); }

export function tuningEnv(fixesCs: string, relXml: string, relInst: string, headXml: string, headInst: string): Env {
  const switchOf = new Map<string, string>();
  for (const m of mask(fixesCs, true).matchAll(/case\s+"(\w+)"\s*:\s*return\s+Instantiator\s*\.\s*(k\w+)\s*;/g)) switchOf.set(m[1], m[2]);
  const xml = (t: string) => { const o = new Map<string, boolean>(); for (const m of t.matchAll(/<(k\w+)\s+value="(True|False)"\s*\/>/g)) o.set(m[1], m[2] === 'True'); return o; };
  const def = (t: string) => { const o = new Map<string, boolean>(); for (const m of t.matchAll(/\[Tunable\][^;\n]*?\bbool\s+(k\w+)\s*=\s*(true|false)\s*;/g)) o.set(m[1], m[2] === 'true'); return o; };
  const rx = xml(relXml), rd = def(relInst), hx = xml(headXml), hd = def(headInst);
  return { switchOf, value: (k: string) => rx.get(k) ?? rd.get(k) ?? hx.get(k) ?? hd.get(k) ?? null };
}

function selfCheck(): void {
  let n = 0;
  const ok = (c: boolean, what: string) => { n++; if (!c) throw new Error('self-check: ' + what); };
  const env: Env = { switchOf: new Map([['aa', 'kA'], ['bb', 'kB']]), value: k => k === 'kA' ? true : k === 'kB' ? false : null };
  ok(evalCond('Instantiator.kA', env) === true, 'tuning on');
  ok(evalCond('!ShortcutOn("bb")', env) === true, 'switch off negated');
  ok(evalCond('!Instantiator.kA && !Instantiator.kB', env) === false, 'and');
  ok(evalCond('Instantiator.kB || x == null', env) === null, 'unknown or');
  ok(evalCond('Instantiator.kB && x == null', env) === false, 'false and');
  ok(evalCond('(Instantiator.kB || Instantiator.kA)', env) === true, 'parens or');
  const src = `class F { static void Apply() { ApplyX(); ApplyY(); }
    static void ApplyTuned(string w) { ApplyZ(); }
    static void ApplyX() { if (!Instantiator.kB) return; Patch(typeof(T), "M", typeof(XHook), "H", "O"); }
    static void ApplyY() { if (Instantiator.kA) { Patch(typeof(T), "N", typeof(YHook), "H", "O"); } else { Patch(typeof(T), "P", typeof(WHook), "H", "O"); } }
    static void ApplyZ() { if (t == null) return; Patch(typeof(T), "Q", typeof(ZHook), "H", "O"); }
    static void Lonely() { Patch(typeof(T), "R", typeof(LHook), "H", "O"); }
    public class XHook { public int H() { return O(); } public int O() { return 0; } }
    public class YHook { public int H() { int r = O(); Log(); return r; } public int O() { return 0; } }
    public class ZHook { public int H() { return Help(); } int Help() { return O(); } public int O() { return 0; } }
    public class WHook { public void H() { try { O(); } finally { Log(); } } public void O() { } }
  }`;
  const code = mask(src, false), text = mask(src, true);
  const s: Src = { file: 'F.cs', code, text, ms: methods(code) };
  const at = (h: string) => text.indexOf(`typeof(${h})`);
  ok(!installOf([s], s, at('XHook'), env).installed, 'early return gate: not installed');
  ok(installOf([s], s, at('YHook'), env).installed, 'enclosing if: installed');
  ok(!installOf([s], s, at('WHook'), env).installed, 'else branch: not installed');
  ok(installOf([s], s, at('ZHook'), env).roots.join() === 'ApplyTuned', 'tuned root, non-switch gate ignored');
  ok(installOf([s], s, at('LHook'), env).roots[0].startsWith('no caller'), 'no caller');
  ok(shape('XHook', 'H', 'O', [s]) === 'tail', 'tail: ' + shape('XHook', 'H', 'O', [s]));
  ok(shape('YHook', 'H', 'O', [s]) === 'after', 'after: ' + shape('YHook', 'H', 'O', [s]));
  ok(shape('ZHook', 'H', 'O', [s]) === 'helper', 'helper');
  ok(shape('WHook', 'H', 'O', [s]) === 'after', 'finally');
  const rows = parseCsv('hook,target,method,file,stub,yields,proof,purpose,action\nXHook.H,T,M,F.cs,O,yes,p,x,k\nYHook.H,T,N,F.cs,O,yes,p,x,k\nZHook.H,CASPanel,Q,F.cs,O,yes,p,x,k\nLHook.H,T,R,F.cs,O,yes,p,x,k\nAHook.H,T,S,F.cs,O,no,p,x,k\nYHook.H2,T,N2,F.cs,O,no,"a, b",x,k\n');
  ok(rows.length === 6 && rows[5].proof === 'a, b', 'csv quotes');
  const v = new Map(classify(rows, [s], new Set(['LHook']), env).map(o => [o.cls, o.verdict]));
  ok(v.get('XHook') === 'not needed', 'not installed: ' + v.get('XHook'));
  ok(v.get('YHook') === 'open', 'open: ' + v.get('YHook'));
  ok(v.get('ZHook') === 'not needed', 'UI role: ' + v.get('ZHook'));
  ok(v.get('LHook') === 'listed', 'listed: ' + v.get('LHook'));
  ok(v.get('AHook') === 'not needed', 'cannot yield');
  const tv = tuningEnv('case "aa": return Instantiator.kA;', '<kA value="False" />', '[Tunable] public static bool kA = true;', '', '[Tunable] public static bool kC = true;');
  ok(tv.value('kA') === false && tv.value('kC') === true && tv.switchOf.get('aa') === 'kA', 'tuning: release xml, then defaults');
  ok(evidence('X::Run > Simulator::Sleep', 'yes') === 'strong', 'direct path strong');
  ok(evidence('X::Run > InteractionInstance::AnimateSim > StateMachineClient::RequestState', 'yes') === 'strong', 'animation path strong');
  ok(evidence('X::Init > ScubaBuoy::AddToWorld > ScubaBuoy::StartUpStateMachine > StateMachineClient::RequestState', 'yes') === 'weak', 'unrelated override weak');
  ok(evidence('X::Test > A::B > .. 9 .. > StateMachineClient::RequestState', 'yes') === 'weak', 'long chain weak');
  ok(evidence('X::Cleanup > Harvester+Harvest::Cleanup > Y::AnimateSim > StateMachineClient::RequestState', 'yes') === 'weak', 'a waiting method behind an unrelated override is weak');
  ok(evidence('X::Run > .. > Simulator::Sleep, written by hand', 'yes') === 'strong', 'hand row strong');
  HAND.YHook = 'fixture';
  const hv = classify(parseCsv('hook,target,method,file,stub,yields,proof,purpose,action\nYHook.H,T,N,F.cs,O,yes,p,x,k\n'), [s], new Set(), env);
  delete HAND.YHook;
  ok(hv[0].verdict === 'not needed' && hv[0].why.includes('fixture'), 'hand role read: ' + hv[0].verdict);
  console.log(`household-sleep-hooks self-check: ${n} cases PASS`);
}

const args = process.argv.slice(2);
selfCheck();
if (!args.includes('--self-check')) {
  const rel = (args.find(a => a.startsWith('--release=')) ?? '--release=origin/release/v035-final-3').slice(10);
  const files = readdirSync(join(ROOT, SRC)).filter(f => f.endsWith('.cs')).sort();
  const srcs: Src[] = files.map(f => { const raw = readFileSync(join(ROOT, SRC, f), 'utf8'); const code = mask(raw, false); return { file: f, code, text: mask(raw, true), ms: methods(code) }; });
  const show = (p: string) => { try { return git(['show', `${rel}:${p}`]); } catch { console.log(`household-sleep-hooks: FAIL, ${rel}:${p} not found`); process.exit(1); } };
  const env = tuningEnv(readFileSync(join(ROOT, SRC, 'Fixes.cs'), 'utf8'), show('tools/setup/build-fixes.ts'), show(`${SRC}/Instantiator.cs`),
    readFileSync(join(ROOT, 'tools/setup/build-fixes.ts'), 'utf8'), readFileSync(join(ROOT, SRC, 'Instantiator.cs'), 'utf8'));
  const sm = mask(readFileSync(join(ROOT, SRC, 'SaveStackHooks.cs'), 'utf8'), true);
  const al = /static readonly Type\[\] sSmAllowed =\s*\{([\s\S]*?)\};/.exec(sm);
  if (!al) { console.log('household-sleep-hooks: FAIL, sSmAllowed not found'); process.exit(1); }
  const listed = new Set([...al[1].matchAll(/typeof\((\w+)\)/g)].map(m => m[1]));
  const res = classify(parseCsv(readFileSync(AUDIT, 'utf8')), srcs, listed, env);
  const count = (v: string) => res.filter(r => r.verdict === v).length;
  const strong = res.filter(r => r.verdict === 'open' && r.evidence === 'strong').length;
  console.log(`household-sleep-hooks: ${res.length} hook classes: listed ${count('listed')}, in review (G) ${count('in review (G)')}, not needed ${count('not needed')}, open ${count('open')} (strong yield path ${strong}, weak ${count('open') - strong}), not classified ${count('not classified')}`);
  const notInAudit = [...listed].filter(c => !res.some(r => r.cls === c || (r.cls === 'VclSubHook0-5' && c.startsWith('VclSubHook'))));
  if (notInAudit.length) console.log(`household-sleep-hooks: listed but no swap row: ${notInAudit.join(', ')}`);
  if (args.includes('--write')) {
    const q = (s: string) => /[",\n]/.test(s) ? '"' + s.replace(/"/g, '""') + '"' : s;
    const lines = ['hook,verdict,yield,why,shape,install,targets,file', ...res.map(r => [r.cls, r.verdict, r.evidence, r.why, r.shape, r.install, r.targets.join('; '), r.file].map(q).join(','))];
    writeFileSync(OUT, lines.join('\n') + '\n');
    console.log(`household-sleep-hooks: wrote docs/data/household-sleep-hooks.csv`);
  }
  if (args.includes('--verbose')) for (const r of res) if (r.verdict === 'open' || r.verdict === 'not classified') console.log(`${r.verdict}\t${r.evidence}\t${r.cls}\t${r.shape}\t${r.targets.join('; ')}\t${r.install}`);
}
