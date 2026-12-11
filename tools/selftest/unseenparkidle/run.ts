// Offline self-check of unseenparkidle (docs/897): the game-independent rules (mods/ts3fixes/src/UnseenParkIdleCore.cs),
// the wiring by source text, the shipped tuning XML, and hand mutants of all three.
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/unseenparkidle/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'UnseenParkIdleTest.cs');
const exe = join(out, 'unseenparkidle-test.exe');
const core = 'UnseenParkIdleCore.cs';
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, join(SRC, core)], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here); null = fine
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
type Src = { inst: string; glue: string; hook: string; fixes: string; ufc: string; coreText: string };
const wiring = (s: Src): string | null => {
  if (!s.inst.includes('[Tunable] public static bool kUnseenParkIdle = false;')) return 'kUnseenParkIdle must exist, default off';
  if (!s.inst.includes('[Tunable] public static float kUnseenParkIdleMinMinutes = 30f;') || !s.inst.includes('[Tunable] public static float kUnseenParkIdleMaxMinutes = 60f;')) return 'park length must default to 30-60';
  if (!s.fixes.includes('case "unseenparkidle": return Instantiator.kUnseenParkIdle;')) return 'switch default not wired';
  const tuned = s.fixes.slice(s.fixes.indexOf('internal static void ApplyTuned('));
  if (!tuned.includes('ApplyUnseenParkIdle();')) return 'ApplyUnseenParkIdle must be called from ApplyTuned (tuning-gated)';
  if (s.fixes.slice(0, s.fixes.indexOf('internal static void ApplyTuned(')).includes('ApplyUnseenParkIdle();')) return 'ApplyUnseenParkIdle must not be called before ApplyTuned';
  if (!s.glue.includes('if (sUpiArmed || !Instantiator.kUnseenParkIdle) return;')) return 'default off must arm nothing';
  if (/Patch\(/.test(s.glue)) return 'unseenparkidle must not swap a method of its own';
  if (!s.hook.includes('if (sUpiArmed) { int g = UpiGate(a); if (g > 0) return; if (g == 0) { AddOrig(a); return; } }')) return 'the gate must sit behind the armed flag in AddHook and let 0 through';
  const add = s.hook.slice(s.hook.indexOf('public static void AddHook(Autonomy a)'));
  if (add.indexOf('if (sUpiArmed)') > add.indexOf('a.IsRunningLocalAutonomy')) return 'the gate must be asked before the older unseenpark logic';
  const gate = s.glue.slice(s.glue.indexOf('static int UpiGate('), s.glue.indexOf('static bool UpiExempt('));
  if (!gate.includes('if (!ShortcutOn("unseenparkidle")) { if (sUpi.Count != 0) sUpi.Clear(); return -1; }')) return 'switch off must end every park and hand back';
  const order = ['if (p.HighLod && r == null) return 0;', 'p.Player = IsPlayerSim(s);', 'p.Why = p.Player ? UnseenFallbackCore.kHousehold : SafeUfWhy(s);', 'UnseenParkIdleCore.Step(r, p)', 'UnseenParkIdleCore.Admit(plain, plain && UpiNeedsOk(s), len)', 'if (UnseenParkIdleCore.Holds(v)) { r.LastTick = p.Tick; return 1; }', 'sUpi.Remove(id);'];
  let at = -1;
  for (const o of order) { const i = gate.indexOf(o); if (i < 0 || i < at) return 'UpiGate order: ' + o; at = i; }
  if (!gate.includes('catch (ResetException) { throw; }')) return 'a reset must pass through';
  if (!/catch \(Exception\) \{ c\[[^\]]+kCErrors\]\+\+; return 0; \}/.test(gate)) return 'an error must let the request through';
  if (/Simulator\.Sleep|\.Update\(|InteractionQueue|SetPosition|AddElement|RemoveElement|SetValue/.test(s.glue.replace(/\/\/.*$/gm, ''))) return 'the gate must only read: no yield, no update, no queue or state write';
  const exempt = s.glue.slice(s.glue.indexOf('static bool UpiExempt('), s.glue.indexOf('static bool UpiPlain('));
  for (const e of ['s.Service != null', 'd.HasActiveRole', 'd.AssignedRole != null', 'sc == null', 'sc.Situations.Count > 0', 's.Conversation != null']) if (!exempt.includes(e)) return 'exemption missing: ' + e;
  const plain = s.glue.slice(s.glue.indexOf('static bool UpiPlain('), s.glue.indexOf('static bool UpiNeedsOk('));
  for (const e of ['h == null', 'h.IsSpecialHousehold', 'h == Household.ActiveHousehold', '!d.IsHuman', 'd.ToddlerOrBelow', 'd.IsDead', 'd.IsGhost', 'd.IsPregnant', 'd.IsEP11Bot', 'TownieUnseen(s, null)']) if (!plain.includes(e)) return 'admission test missing: ' + e;
  const needs = s.glue.slice(s.glue.indexOf('static bool UpiNeedsOk('), s.glue.indexOf('public static object UnseenParkIdleCheck'));
  if (!needs.includes('if (m == null || bm == null) return false;') || !needs.includes('UnseenParkIdleCore.MotivesOk(sUpiValues, UnseenParkIdleCore.kMotiveFloor)') || !needs.includes('b.EffectValue < 0) return false;')) return 'needs tests missing (motive floor, negative moodlet)';
  for (const k of ['CommodityKind.Hunger', 'CommodityKind.Energy', 'CommodityKind.Bladder', 'CommodityKind.Hygiene', 'CommodityKind.VampireThirst']) if (!s.glue.includes(k)) return 'failure motive missing: ' + k;
  // the why codes the core repeats must be the classifier's
  if (!s.ufc.includes('public const int kSeen = 0, kNotLive = 1, kGone = 2, kHousehold = 3, kActiveLot = 4,')) return 'UnseenFallbackCore why codes changed: update UnseenParkIdleCore';
  if (!s.coreText.includes('public const int kWhyUnseen = 0, kWhyHousehold = 3, kWhyActiveLot = 4;')) return 'core why codes must match UnseenFallbackCore';
  return null;
};
const src: Src = { inst: rd('Instantiator.cs'), glue: rd('UnseenParkIdle.cs'), hook: rd('UnseenThrottle.cs'), fixes: rd('Fixes.cs'), ufc: rd('UnseenFallbackCore.cs'), coreText: rd(core) };
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
if (wiring(src)) fail(wiring(src)!);

const wireMutants: [string, keyof Src, string, string][] = [
  ['default on', 'inst', 'kUnseenParkIdle = false;', 'kUnseenParkIdle = true;'],
  ['armed without the tuning', 'glue', 'if (sUpiArmed || !Instantiator.kUnseenParkIdle) return;', 'if (sUpiArmed) return;'],
  ['gate not behind the armed flag', 'hook', 'if (sUpiArmed) { int g = UpiGate(a);', '{ int g = UpiGate(a);'],
  ['through is dropped', 'hook', 'if (g == 0) { AddOrig(a); return; } }', 'if (g == 0) { return; } }'],
  ['household test dropped', 'glue', 'p.Player = IsPlayerSim(s);', 'p.Player = false;'],
  ['classifier error unseen', 'glue', ': SafeUfWhy(s);', ': 0;'],
  ['switch off keeps parks', 'glue', 'if (!ShortcutOn("unseenparkidle")) { if (sUpi.Count != 0) sUpi.Clear(); return -1; }', 'if (!ShortcutOn("unseenparkidle")) return -1;'],
  ['error holds', 'glue', 'kCErrors]++; return 0; }', 'kCErrors]++; return 1; }'],
  ['reset swallowed', 'glue', 'catch (ResetException) { throw; }', ''],
  ['situation Sims parked', 'glue', ' || sc.Situations.Count > 0', ''],
  ['service Sims parked', 'glue', 's.Service != null || ', ''],
  ['role Sims parked', 'glue', 'd.HasActiveRole || ', ''],
  ['pregnant Sims parked', 'glue', ' || d.IsPregnant', ''],
  ['special households parked', 'glue', ' || h.IsSpecialHousehold', ''],
  ['toddlers parked', 'glue', ' || d.ToddlerOrBelow', ''],
  ['posture not asked', 'glue', ' && TownieUnseen(s, null)', ''],
  ['negative moodlet parked', 'glue', 'b.EffectValue < 0) return false;', 'b.EffectValue < 0) return true;'],
  ['needs skipped', 'glue', 'plain && UpiNeedsOk(s)', 'plain'],
  ['a yield in the gate', 'glue', 'p.Tick = SimClock.CurrentTicks;', 'p.Tick = SimClock.CurrentTicks; Simulator.Sleep(0u);'],
  ['early apply', 'fixes', 'internal static void ApplyTuned(', 'static void UpiEarly() { ApplyUnseenParkIdle(); }\n        internal static void ApplyTuned('],
];
for (const [name, key, from, to] of wireMutants) {
  if (src[key].split(from).length !== 2) fail('wiring mutant anchor missing or not unique: ' + name);
  if (!wiring({ ...src, [key]: src[key].replace(from, to) })) fail('wiring mutant survived: ' + name);
}
console.log(`wiring mutations killed ${wireMutants.length}/${wireMutants.length}`);

// the shipped tuning XML (tools/setup/build-fixes.ts)
const xmlProblem = (t: string): string | null =>
  !t.includes('<kUnseenParkIdle value="False" />') ? 'kUnseenParkIdle must ship False'
  : !t.includes('<kUnseenParkIdleMinMinutes value="30" />') ? 'kUnseenParkIdleMinMinutes must ship 30'
  : !t.includes('<kUnseenParkIdleMaxMinutes value="60" />') ? 'kUnseenParkIdleMaxMinutes must ship 60' : null;
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (xmlProblem(bf)) fail('build-fixes.ts: ' + xmlProblem(bf));
const xmlMutants: [string, string][] = [
  ['<kUnseenParkIdle value="False" />', '<kUnseenParkIdle value="True" />'],
  ['<kUnseenParkIdleMinMinutes value="30" />', '<kUnseenParkIdleMinMinutes value="300" />'],
  ['<kUnseenParkIdleMaxMinutes value="60" />', '<kUnseenParkIdleMaxMinutes value="600" />'],
  ['    <kUnseenParkIdle value="False" />\n', ''],
];
for (const [from, to] of xmlMutants) if (!bf.includes(from) || !xmlProblem(bf.replace(from, to))) fail('tuning XML mutant survived: ' + from + ' -> ' + to);
console.log(`tuning XML mutations killed ${xmlMutants.length}/${xmlMutants.length}`);

// hand mutants of the core: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['household parked', 'if (PlayerScope(p.Player, p.Why)) return has ? kWakeLeak : kThroughPlayer;', ''],
  ['unknown scope parked', 'return player || (why != kWhyUnseen && why <= kWhyHousehold);', 'return player;'],
  ['why household only', 'return player || (why != kWhyUnseen && why <= kWhyHousehold);', 'return player || why == kWhyHousehold;'],
  ['stale park goes on', 'if (has && Stale(r, p.Tick)) return kWakeBusy;', ''],
  ['stale never', 'return tick < r.LastTick || tick - r.LastTick > kPollGapTicks;', 'return tick < r.LastTick;'],
  ['backward tick holds', 'return tick < r.LastTick || tick - r.LastTick > kPollGapTicks;', 'return tick - r.LastTick > kPollGapTicks;'],
  ['gap off by one', 'tick - r.LastTick > kPollGapTicks;', 'tick - r.LastTick >= kPollGapTicks;'],
  ['high LOD held', 'if (p.HighLod) return has ? kWakeLod : kThroughSeen;', ''],
  ['seen Sim held', 'if (p.Why != kWhyUnseen) return !has ? kThroughSeen : p.Why == kWhyActiveLot ? kWakeLot : kWakeSeen;', ''],
  ['held (why 7) counts as unseen', 'if (p.Why != kWhyUnseen) return !has', 'if (p.Why != kWhyUnseen && p.Why != 7) return !has'],
  ['lot wake counted as seen', 'p.Why == kWhyActiveLot ? kWakeLot : kWakeSeen;', 'p.Why == kWhyActiveLot ? kWakeSeen : kWakeSeen;'],
  ['exempt held', 'if (p.Exempt) return has ? kWakeExempt : kThroughExempt;', ''],
  ['exempt admitted', 'if (p.Exempt) return has ? kWakeExempt : kThroughExempt;', 'if (p.Exempt && has) return kWakeExempt;'],
  ['park never ends', 'if (p.NowMin >= r.UntilMin || p.NowMin < r.StartMin) return kWakeTimed;', 'if (p.NowMin < r.StartMin) return kWakeTimed;'],
  ['end off by one', 'if (p.NowMin >= r.UntilMin ||', 'if (p.NowMin > r.UntilMin ||'],
  ['backward clock holds', '|| p.NowMin < r.StartMin) return kWakeTimed;', ') return kWakeTimed;'],
  ['not plain parked', 'if (!plain) return kThroughExempt;', ''],
  ['low needs parked', 'if (!needsOk) return kThroughNeeds;', ''],
  ['zero length parks', 'return lenMin >= kLenFloorMin ? kStart : kThroughExempt;', 'return kStart;'],
  ['wake keeps the request', 'return verdict == kHold || verdict == kStart;', 'return verdict >= kStart;'],
  ['start lets through', 'return verdict == kHold || verdict == kStart;', 'return verdict == kHold;'],
  ['hold not counted', 'case kHold: return kCHoldPolls;', 'case kHold: return -1;'],
  ['busy counted as timed', 'case kWakeBusy: return kCWakeBusy;', 'case kWakeBusy: return kCWakeTimed;'],
  ['leak counted as seen', 'case kWakeLeak: return kCHouseholdLeak;', 'case kWakeLeak: return kCWakeSeen;'],
  ['needs counted as exempt', 'case kThroughNeeds: return kCNotNeeds;', 'case kThroughNeeds: return kCNotExempt;'],
  ['cap lifted', 'public const float kLenCapMin = 60f;', 'public const float kLenCapMin = 240f;'],
  ['max not capped', 'hi = Math.Min(maxMin, kLenCapMin);', 'hi = maxMin;'],
  ['min not capped', 'float lo = Math.Min(minMin, kLenCapMin),', 'float lo = minMin,'],
  ['length not spread', 'return lo + (hi - lo) * (Hash(simId, startMin) % 1024) / 1023f;', 'return lo;'],
  ['length always max', 'return lo + (hi - lo) * (Hash(simId, startMin) % 1024) / 1023f;', 'return hi;'],
  ['inverted range extends', 'if (hi <= lo) return lo;', ''],
  ['sub-minute park', '|| lo < kLenFloorMin) return 0f;', ') return 0f;'],
  ['NaN length', 'if (float.IsNaN(lo) || float.IsNaN(hi) || lo < kLenFloorMin) return 0f;', 'if (lo < kLenFloorMin) return 0f;'],
  ['motive floor ignored', 'if (float.IsNaN(values[i]) || values[i] < floor) return false;', 'if (float.IsNaN(values[i])) return false;'],
  ['floor off by one', '|| values[i] < floor) return false;', '|| values[i] <= floor) return false;'],
  ['NaN motive parked', 'if (float.IsNaN(values[i]) || values[i] < floor) return false;', 'if (values[i] < floor) return false;'],
  ['floor lowered', 'public const float kMotiveFloor = -50f;', 'public const float kMotiveFloor = -95f;'],
  ['busy minutes counted', 'if (verdict == kWakeBusy) return 0;', ''],
  ['late ask counted', 'float m = Math.Min(nowMin, r.UntilMin) - r.StartMin;', 'float m = nowMin - r.StartMin;'],
  ['poll gap widened', 'public const long kPollGapTicks = 40;', 'public const long kPollGapTicks = 4000;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (text.split(from).length !== 2) fail('mutant anchor missing or not unique: ' + name);
  const mf = join(out, 'UnseenParkIdle.mutant.cs'), me = join(out, 'unseenparkidle-mutant.exe');
  writeFileSync(mf, text.replace(from, to));
  try { execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf], { stdio: 'ignore' }); } catch { fail('mutant does not compile: ' + name); }
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);
