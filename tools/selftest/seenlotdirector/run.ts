// Offline self-check of seenlotdirector (docs/898): the game-independent rules (mods/ts3fixes/src/SeenLotDirectorCore.cs),
// the wiring by source text, the shipped tuning XML, and hand mutants of all three.
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/seenlotdirector/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'SeenLotDirectorTest.cs');
const exe = join(out, 'seenlotdirector-test.exe');
const core = 'SeenLotDirectorCore.cs';
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, join(SRC, core)], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here); null = fine
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
type Src = { inst: string; glue: string; hook: string; fixes: string; ufc: string; coreText: string };
const between = (s: string, a: string, b: string) => s.slice(s.indexOf(a), s.indexOf(b));
const wiring = (s: Src): string | null => {
  for (const t of ['kSeenLotDirector = false;', 'kSeenLotDirectorMeasure = false;', 'float kSeenLotDirectorLotGapMinutes = 10f;', 'float kSeenLotDirectorGapMinutes = 2f;'])
    if (!s.inst.includes('[Tunable] public static ' + (t.startsWith('float') ? '' : 'bool ') + t)) return 'tunable missing or not at its default: ' + t;
  if (!s.fixes.includes('case "seenlotdirector": return Instantiator.kSeenLotDirector;') || !s.fixes.includes('case "seenlotdirectormeasure": return Instantiator.kSeenLotDirectorMeasure;')) return 'switch defaults not wired';
  const at = s.fixes.indexOf('internal static void ApplyTuned(');
  if (!s.fixes.slice(at).includes('ApplySeenLotDirector();')) return 'ApplySeenLotDirector must be called from ApplyTuned (tuning-gated)';
  if (s.fixes.slice(0, at).includes('ApplySeenLotDirector();')) return 'ApplySeenLotDirector must not be called before ApplyTuned';
  if (!s.glue.includes('if (sSldArmed || !(Instantiator.kSeenLotDirector || Instantiator.kSeenLotDirectorMeasure)) return;')) return 'default off must arm nothing';
  const code = s.glue.replace(/\/\/.*$/gm, '');
  if (/Patch\(/.test(code)) return 'seenlotdirector must not swap a method of its own';
  const apply = between(s.glue, 'static void ApplySeenLotDirector()', 'static void SldClear()');
  if (apply.indexOf('EventTracker.AddListener') < apply.indexOf('if (sSldArmed ||')) return 'the listener must be added only after the armed test';
  if (!s.hook.includes('if (sSldArmed && SldGate(a)) return;')) return 'the gate must sit behind the armed flag in AddHook';
  const add = s.hook.slice(s.hook.indexOf('public static void AddHook(Autonomy a)'));
  if (add.indexOf('if (sSldArmed && SldGate(a)) return;') > add.indexOf('if (sUpiArmed)')) return 'the director must be asked before unseenparkidle (parked Sims are its pool)';
  const gate = between(s.glue, 'static bool SldGate(', 'static bool SldNoMeta(');
  if (!gate.includes('if (!act && !ShortcutOn("seenlotdirectormeasure")) { if (sSldOpen != 0 || sSldLots.Count != 0) SldClear(); return false; }')) return 'both switches off must clear and hand back';
  const order = ['bool act = ShortcutOn("seenlotdirector");', 'if (sSldOpen == 0 || a.IsRunningLocalAutonomy) return false;', 'SeenLotDirectorCore.GlobalOk(now, sSldLastDirectMin, Instantiator.kSeenLotDirectorGapMinutes)',
    'if (!SeenLotDirectorCore.RetestDue(r, tick)) return false;', 'p.Player = IsPlayerSim(s);', 'p.Why = p.Player ? UnseenFallbackCore.kHousehold : SafeUfWhy(s);',
    'if (SeenLotDirectorCore.Never(p.Player, p.Why, p.HighLod)) { SldStamp(id, r, tick); return false; }', 'p.Exempt = UpiExempt(a, s, d) || SldNoMeta(a, s);', 'p.Plain = !p.Exempt && UpiPlain(s, d) && SldFits(s, d);', 'p.NeedsOk = p.Plain && UpiNeedsOk(s);',
    'SeenLotDirectorCore.SimStep(r, p)', 'if (!SeenLotDirectorCore.Wants(lot.HowMuchItWantsSimToCome(s, hour))) continue;', 'InteractionInstance ii = SldVisit(lot, s);', 'if (ii == null) continue;',
    'if (act) { pushed = s.InteractionQueue != null && s.InteractionQueue.Add(ii); if (!pushed) continue; }', 'SeenLotDirectorCore.LotTaken(lr, now);', 'SeenLotDirectorCore.End(wanted, tested, act, pushed)', 'if (SeenLotDirectorCore.Stamps(v)) r = SldStamp(id, r, tick);',
    'if (took == null) return false;', 'if (v != SeenLotDirectorCore.kEndDirected) return false;', 'return true;'];
  let pos = -1;
  for (const o of order) { const i = gate.indexOf(o); if (i < 0 || i < pos) return 'SldGate order: ' + o; pos = i; }
  if (!gate.includes('!sSldLots.TryGetValue(lot.LotId, out lr) || !lr.Open) continue;')) return 'only an open lot may take a Sim';
  if (!gate.includes('p.ParkPool = sUpiArmed && ShortcutOn("unseenparkidle");') || !gate.includes('if (p.ParkPool) sUpi.TryGetValue(id, out park);') || !gate.includes('p.Parked = SeenLotDirectorCore.Parked(park != null, park != null && UnseenParkIdleCore.Stale(park, tick), now,')
    || gate.indexOf('sUpi.Remove(id);') < gate.indexOf('if (v != SeenLotDirectorCore.kEndDirected) return false;')) return 'the parked pool must be read from unseenparkidle';
  if (!gate.includes('catch (ResetException) { throw; }')) return 'a reset must pass through';
  if (!/catch \(Exception\) \{ c\[[^\]]+kCErrors\]\+\+; return false; \}/.test(gate)) return 'an error must hand the request back';
  if ((code.match(/InteractionQueue\.Add\(/g) || []).length !== 1) return 'exactly one queue write: the asking Sim\'s own';
  if (/Simulator\.Sleep|SetPosition|AddNext|PushAsContinuation|CancelAllInteractions|\.Motives\.Set|AddElement|RemoveElement|Instantiate/.test(code)) return 'no yield, no placement, no other queue or state write';
  const nometa = between(s.glue, 'static bool SldNoMeta(', 'static bool SldFits(');
  for (const e of ['!a.AllowedToRunMetaAutonomy', 'a.AutonomyDisabled', 's.IsSimInSituationWhichRulesOutMetaAutonomy', '!AutonomyRestrictions.IsMetaAutonomyEnabled(s)']) if (!nometa.includes(e)) return 'EA meta gate missing: ' + e;
  const fits = between(s.glue, 'static bool SldFits(', 'static InteractionInstance SldVisit(');
  for (const e of ['if (!d.TeenOrAbove) return false;', 'if (d.Teen && Sim.TeenCurfewIsInEffect) return false;', 'cm.Occupation.ShouldBeAtWork()', 'cm.School.ShouldBeAtWork()', 'return false;\n            Household h', 'if (m.SimDescription.ToddlerOrBelow) small = true;', 'return !small || other;']) if (!fits.includes(e)) return 'fit test missing: ' + e;
  const visit = between(s.glue, 'static InteractionInstance SldVisit(', 'static MetaAutonomyTuning SldTuning(');
  for (const e of ['lot.MetaAds', 'x.InteractionDefinition is VisitCommunityLot.Definition && x.Tradeoff != null', 'new InteractionPriority(InteractionPriorityLevel.Autonomous)', 'new InteractionInstanceParameters(iop, s, pr, true, true)',
    'if (!InteractionDefinitionUtilities.IsPass(iop.InteractionDefinition.Test(ref ip, ref cb))) return null;', 'CreateInstance(lot, s, pr, true, true)']) if (!visit.includes(e)) return 'visit must be EA\'s own tested autonomous ad: ' + e;
  const tuning = between(s.glue, 'static MetaAutonomyTuning SldTuning(', 'static int SldCurrent(');
  for (const e of ['lot == null', 'lot.HasBeenDestroyed', 'lot.IsWorldLot', 'lot.IsResidentialLot', '!lot.IsCommunityLot', 'lot == Household.ActiveHouseholdLot', 'vt == MetaAutonomyVenueType.None ? null : MetaAutonomyManager.GetTuning(vt)']) if (!tuning.includes(e)) return 'lot filter missing: ' + e;
  const cur = between(s.glue, 'static int SldCurrent(', 'static void SldScan(');
  for (const e of ['lot.ReferenceList', 'x.LotCurrent == lot) continue;', 'followers += v.NumFollowers;', 'SeenLotDirectorCore.Current(lot.GetSimsCount(), coming, followers)']) if (!cur.includes(e)) return 'EA count missing: ' + e;
  const scan = between(s.glue, 'static void SldScan(', 'static ListenerAction OnSldArrive(');
  if (!scan.includes('if (!GameStates.IsLiveState || GameStates.IsTravelling || GameStates.IsWorldShuttingDown || CameraController.IsMapViewModeEnabled()) return;')) return 'no scan outside live mode or in map view';
  for (const e of ['foreach (IMetaObject m in Autonomy.PublicMetaObjects)', 'MetaAutonomyTuning t = SldTuning(lot);', 'bool seen = UfLotSeen(lot);', 'Autonomy.GetDesiredNumSimsForMetaObject(lot, t, hour, true)', 'current = SldCurrent(lot);',
    'SeenLotDirectorCore.LotStep(r, seen, tick, now, desired, current, Instantiator.kSeenLotDirectorLotGapMinutes)', 'if (sSldOpen >= SeenLotDirectorCore.kMaxOpen && lot != cam) { r.Open = false; continue; }', 'SeenLotDirectorCore.LotFailed(fr, now);']) if (!scan.includes(e)) return 'scan step missing: ' + e;
  if (scan.indexOf('sSldOpen = 0;') < 0 || scan.indexOf('sSldOpen = 0;') > scan.indexOf('if (!GameStates.IsLiveState')) return 'open lots must be dropped before the live test';
  const arr = between(s.glue, 'static ListenerAction OnSldArrive(', 'public static object SeenLotDirectorCheck');
  for (const e of ['SldTuning(lot) == null) return ListenerAction.Keep;', 'if (!player && seen) c[k0 + SeenLotDirectorCore.kCVenueArrivals]++;', 'if (player) c[k0 + SeenLotDirectorCore.kCLeak]++;', 'kDirArrived) continue;']) if (!arr.includes(e)) return 'arrival listener: ' + e;
  // the why codes the core repeats must be the classifier's
  if (!s.ufc.includes('public const int kSeen = 0, kNotLive = 1, kGone = 2, kHousehold = 3, kActiveLot = 4,')) return 'UnseenFallbackCore why codes changed: update SeenLotDirectorCore';
  if (!s.coreText.includes('public const int kWhyUnseen = 0, kWhyHousehold = 3;')) return 'core why codes must match UnseenFallbackCore';
  return null;
};
const src: Src = { inst: rd('Instantiator.cs'), glue: rd('SeenLotDirector.cs'), hook: rd('UnseenThrottle.cs'), fixes: rd('Fixes.cs'), ufc: rd('UnseenFallbackCore.cs'), coreText: rd(core) };
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
if (wiring(src)) fail(wiring(src)!);

const wireMutants: [string, keyof Src, string, string][] = [
  ['default on', 'inst', 'kSeenLotDirector = false;', 'kSeenLotDirector = true;'],
  ['measure default on', 'inst', 'kSeenLotDirectorMeasure = false;', 'kSeenLotDirectorMeasure = true;'],
  ['lot gap default changed', 'inst', 'kSeenLotDirectorLotGapMinutes = 10f;', 'kSeenLotDirectorLotGapMinutes = 1f;'],
  ['armed without the tuning', 'glue', 'if (sSldArmed || !(Instantiator.kSeenLotDirector || Instantiator.kSeenLotDirectorMeasure)) return;', 'if (sSldArmed) return;'],
  ['gate not behind the armed flag', 'hook', 'if (sSldArmed && SldGate(a)) return;', 'if (SldGate(a)) return;'],
  ['director after the park gate', 'hook', '                if (sSldArmed && SldGate(a)) return;\n', ''],
  ['household test dropped', 'glue', 'p.Player = IsPlayerSim(s);', 'p.Player = false;'],
  ['classifier error unseen', 'glue', ': SafeUfWhy(s);', ': 0;'],
  ['never test dropped', 'glue', 'if (SeenLotDirectorCore.Never(p.Player, p.Why, p.HighLod)) { SldStamp(id, r, tick); return false; }', ''],
  ['waiting Sims stamped', 'glue', 'if (SeenLotDirectorCore.Stamps(v)) r = SldStamp(id, r, tick);', 'r = SldStamp(id, r, tick);'],
  ['switches off keep state', 'glue', '{ if (sSldOpen != 0 || sSldLots.Count != 0) SldClear(); return false; }', 'return false;'],
  ['error directs', 'glue', 'kCErrors]++; return false; }\n        }\n\n        static SeenLotDirectorCore.SimRec SldStamp', 'kCErrors]++; return true; }\n        }\n\n        static SeenLotDirectorCore.SimRec SldStamp'],
  ['reset swallowed', 'glue', 'catch (ResetException) { throw; }', ''],
  ['EA score not asked', 'glue', 'if (!SeenLotDirectorCore.Wants(lot.HowMuchItWantsSimToCome(s, hour))) continue;', ''],
  ['EA test not asked', 'glue', 'if (!InteractionDefinitionUtilities.IsPass(iop.InteractionDefinition.Test(ref ip, ref cb))) return null;', ''],
  ['closed lot takes', 'glue', ' || !lr.Open) continue;', ') continue;'],
  ['measure queues', 'glue', 'if (act) { pushed =', '{ pushed ='],
  ['measure drops the search', 'glue', 'if (v != SeenLotDirectorCore.kEndDirected) return false;', ''],
  ['lot not closed after a visit', 'glue', 'SeenLotDirectorCore.LotTaken(lr, now);', ''],
  ['user-directed priority', 'glue', 'InteractionPriorityLevel.Autonomous', 'InteractionPriorityLevel.UserDirected'],
  ['not autonomous', 'glue', 'CreateInstance(lot, s, pr, true, true)', 'CreateInstance(lot, s, pr, false, true)'],
  ['any ad', 'glue', 'x.InteractionDefinition is VisitCommunityLot.Definition && ', ''],
  ['homes directed', 'glue', ' || lot.IsResidentialLot', ''],
  ['active lot directed', 'glue', ' || lot == Household.ActiveHouseholdLot', ''],
  ['world lot directed', 'glue', ' || lot.IsWorldLot', ''],
  ['map view opens lots', 'glue', ' || CameraController.IsMapViewModeEnabled()', ''],
  ['build mode opens lots', 'glue', 'if (!GameStates.IsLiveState || ', 'if ('],
  ['situation Sims directed', 'glue', 'p.Exempt = UpiExempt(a, s, d) || SldNoMeta(a, s);', 'p.Exempt = SldNoMeta(a, s);'],
  ['EA meta gates dropped', 'glue', 'p.Exempt = UpiExempt(a, s, d) || SldNoMeta(a, s);', 'p.Exempt = UpiExempt(a, s, d);'],
  ['children directed', 'glue', 'if (!d.TeenOrAbove) return false;', ''],
  ['curfew teens directed', 'glue', 'if (d.Teen && Sim.TeenCurfewIsInEffect) return false;', ''],
  ['workers directed', 'glue', '(cm.Occupation != null && cm.Occupation.ShouldBeAtWork()) || ', ''],
  ['pupils directed', 'glue', ' || (cm.School != null && cm.School.ShouldBeAtWork())', ''],
  ['lone carer directed', 'glue', 'return !small || other;', 'return true;'],
  ['plain test dropped', 'glue', 'p.Plain = !p.Exempt && UpiPlain(s, d) && SldFits(s, d);', 'p.Plain = !p.Exempt && SldFits(s, d);'],
  ['needs skipped', 'glue', 'p.NeedsOk = p.Plain && UpiNeedsOk(s);', 'p.NeedsOk = p.Plain;'],
  ['parked pool ignored', 'glue', 'if (p.ParkPool) sUpi.TryGetValue(id, out park);', ''],
  ['stale park record counts as parked (r3 M3)', 'glue', 'park != null && UnseenParkIdleCore.Stale(park, tick), now,', 'false, now,'],
  ['park record kept after a directed push (r3 M3)', 'glue', '                    sUpi.Remove(id);\n                }\n                if (sSldDirected.Count', '                }\n                if (sSldDirected.Count'],
  ['unseen lots scanned as seen', 'glue', 'bool seen = UfLotSeen(lot);', 'bool seen = true;'],
  ['target without the population scale', 'glue', 'Autonomy.GetDesiredNumSimsForMetaObject(lot, t, hour, true);  //', 't.DesiredNumSims(lot, hour, true);  //'],
  ['coming Sims not counted', 'glue', 'SeenLotDirectorCore.Current(lot.GetSimsCount(), coming, followers)', 'SeenLotDirectorCore.Current(lot.GetSimsCount(), 0, 0)'],
  ['open cap dropped', 'glue', 'if (sSldOpen >= SeenLotDirectorCore.kMaxOpen && lot != cam) { r.Open = false; continue; }', ''],
  ['a yield in the gate', 'glue', 'p.Tick = tick;', 'p.Tick = tick; Simulator.Sleep(0u);'],
  ['a second queue write', 'glue', 'sSldLastDirectMin = now;\n', 'sSldLastDirectMin = now; s.InteractionQueue.Add(null);\n'],
  ['a swap of its own', 'glue', 'sSldArmed = true;', 'sSldArmed = true; Patch(typeof(Lot), "X", typeof(Fixes), "Y", "Z");'],
  ['household arrivals counted', 'glue', 'if (!player && seen) c[', 'if (seen) c['],
  ['early apply', 'fixes', 'internal static void ApplyTuned(', 'static void SldEarly() { ApplySeenLotDirector(); }\n        internal static void ApplyTuned('],
];
for (const [name, key, from, to] of wireMutants) {
  if (src[key].split(from).length !== 2) fail('wiring mutant anchor missing or not unique: ' + name);
  if (!wiring({ ...src, [key]: src[key].replace(from, to) })) fail('wiring mutant survived: ' + name);
}
console.log(`wiring mutations killed ${wireMutants.length}/${wireMutants.length}`);

// the shipped tuning XML (tools/setup/build-fixes.ts)
const xmlProblem = (t: string): string | null =>
  !t.includes('<kSeenLotDirector value="False" />') ? 'kSeenLotDirector must ship False'
  : !t.includes('<kSeenLotDirectorMeasure value="False" />') ? 'kSeenLotDirectorMeasure must ship False'
  : !t.includes('<kSeenLotDirectorLotGapMinutes value="10" />') ? 'kSeenLotDirectorLotGapMinutes must ship 10'
  : !t.includes('<kSeenLotDirectorGapMinutes value="2" />') ? 'kSeenLotDirectorGapMinutes must ship 2' : null;
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (xmlProblem(bf)) fail('build-fixes.ts: ' + xmlProblem(bf));
const xmlMutants: [string, string][] = [
  ['<kSeenLotDirector value="False" />', '<kSeenLotDirector value="True" />'],
  ['<kSeenLotDirectorMeasure value="False" />', '<kSeenLotDirectorMeasure value="True" />'],
  ['<kSeenLotDirectorLotGapMinutes value="10" />', '<kSeenLotDirectorLotGapMinutes value="0" />'],
  ['<kSeenLotDirectorGapMinutes value="2" />', '<kSeenLotDirectorGapMinutes value="0" />'],
  ['    <kSeenLotDirector value="False" />\n', ''],
];
for (const [from, to] of xmlMutants) if (!bf.includes(from) || !xmlProblem(bf.replace(from, to))) fail('tuning XML mutant survived: ' + from + ' -> ' + to);
console.log(`tuning XML mutations killed ${xmlMutants.length}/${xmlMutants.length}`);

// hand mutants of the core: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['household directed', 'return PlayerScope(player, why) || highLod || why != kWhyUnseen;', 'return highLod || why != kWhyUnseen;'],
  ['unknown scope directed', 'return player || (why != kWhyUnseen && why <= kWhyHousehold);', 'return player;'],
  ['why household only', 'return player || (why != kWhyUnseen && why <= kWhyHousehold);', 'return player || why == kWhyHousehold;'],
  ['seen Sims directed', 'return PlayerScope(player, why) || highLod || why != kWhyUnseen;', 'return PlayerScope(player, why) || highLod;'],
  ['high LOD directed', 'return PlayerScope(player, why) || highLod || why != kWhyUnseen;', 'return PlayerScope(player, why) || why != kWhyUnseen;'],
  ['never skipped in SimStep', 'if (Never(p.Player, p.Why, p.HighLod)) return kSimNever;', ''],
  ['exempt directed', 'if (p.Exempt) return kSimExempt;', ''],
  ['not plain directed', 'if (!p.Plain) return kSimPlain;', ''],
  ['low needs directed', 'if (!p.NeedsOk) return kSimNeeds;', ''],
  ['Sim gap dropped', 'if (r != null && p.NowMin >= r.LastDirectMin && p.NowMin - r.LastDirectMin < kSimGapMin) return kSimGap;', ''],
  ['Sim gap off by one', 'p.NowMin - r.LastDirectMin < kSimGapMin) return kSimGap;', 'p.NowMin - r.LastDirectMin <= kSimGapMin) return kSimGap;'],
  ['Sim gap shortened', 'public const float kSimGapMin = 180f;', 'public const float kSimGapMin = 18f;'],
  ['backward clock refuses the Sim', 'if (r != null && p.NowMin >= r.LastDirectMin && ', 'if (r != null && '],
  ['parked not preferred', 'if (p.ParkPool && !p.Parked && p.Tick >= p.OpenTick && p.Tick - p.OpenTick < kPreferTicks) return kSimPrefer;', ''],
  ['parked Sims wait too', 'if (p.ParkPool && !p.Parked && ', 'if (p.ParkPool && '],
  ['wait without parking', 'if (p.ParkPool && !p.Parked && ', 'if (!p.Parked && '],
  ['prefer window off by one', 'p.Tick - p.OpenTick < kPreferTicks) return kSimPrefer;', 'p.Tick - p.OpenTick <= kPreferTicks) return kSimPrefer;'],
  ['prefer window forever on a backward tick', 'if (p.ParkPool && !p.Parked && p.Tick >= p.OpenTick && ', 'if (p.ParkPool && !p.Parked && '],
  ['a wait is stamped', 'return verdict != kSimPrefer; }', 'return true; }'],
  ['nothing is stamped', 'return verdict != kSimPrefer; }', 'return false; }'],
  ['retest every ask', 'return r == null || tick < r.LastTestTick || tick - r.LastTestTick >= kRetestTicks;', 'return true;'],
  ['retest never after a backward tick', 'return r == null || tick < r.LastTestTick || tick', 'return r == null || tick'],
  ['retest off by one', 'tick - r.LastTestTick >= kRetestTicks;', 'tick - r.LastTestTick > kRetestTicks;'],
  ['at target opens', 'return current >= 0 && current < desired;', 'return current >= 0 && current <= desired;'],
  ['negative count opens', 'return current >= 0 && current < desired;', 'return current < desired;'],
  ['NaN target opens', 'return current >= 0 && current < desired;', 'return current >= 0 && !(current >= desired);'],
  ['target test dropped', 'if (!Under(desired, current)) return kLotAtTarget;', ''],
  ['followers not counted', 'Math.Max(0, comingRefs) + Math.Max(0, followers);', 'Math.Max(0, comingRefs);'],
  ['coming not counted', 'return Math.Max(0, onLot) + Math.Max(0, comingRefs) + ', 'return Math.Max(0, onLot) + '],
  ['unseen lot opens', 'if (!seen) { r.Streak = 0; return kLotUnseen; }', ''],
  ['unseen keeps the streak', 'if (!seen) { r.Streak = 0; return kLotUnseen; }', 'if (!seen) { return kLotUnseen; }'],
  ['no dwell', 'if (r.Streak < kDwellScans) return kLotDwell;', ''],
  ['dwell of one scan', 'public const int kDwellScans = 2;', 'public const int kDwellScans = 1;'],
  ['missed scan keeps the streak', 'tick - r.LastSeenScanTick <= 2 * kScanTicks;', 'tick - r.LastSeenScanTick <= 200 * kScanTicks;'],
  ['late scan breaks the streak', 'tick - r.LastSeenScanTick <= 2 * kScanTicks;', 'tick - r.LastSeenScanTick < 2 * kScanTicks;'],
  ['backward tick keeps the streak', 'r.LastSeenScanTick >= 0 && tick >= r.LastSeenScanTick && ', 'r.LastSeenScanTick >= 0 && '],
  ['hold ignored', 'if (nowMin < r.HoldUntilMin && r.HoldUntilMin - nowMin <= kFailHoldMin) return kLotHeld;', ''],
  ['hold end off by one', 'if (nowMin < r.HoldUntilMin && ', 'if (nowMin <= r.HoldUntilMin && '],
  ['far hold kept', ' && r.HoldUntilMin - nowMin <= kFailHoldMin) return kLotHeld;', ') return kLotHeld;'],
  ['hold shortened', 'public const float kFailHoldMin = 60f;', 'public const float kFailHoldMin = 6f;'],
  ['failed lot stays open', 'public static void LotFailed(LotRec r, float nowMin) { r.Open = false; r.HoldUntilMin', 'public static void LotFailed(LotRec r, float nowMin) { r.HoldUntilMin'],
  ['lot gap ignored', 'if (nowMin >= r.LastDirectMin && nowMin - r.LastDirectMin < LotGap(lotGapMin)) return kLotGap;', ''],
  ['lot gap off by one', 'nowMin - r.LastDirectMin < LotGap(lotGapMin)) return kLotGap;', 'nowMin - r.LastDirectMin <= LotGap(lotGapMin)) return kLotGap;'],
  ['backward clock holds the lot', 'if (nowMin >= r.LastDirectMin && nowMin - r.LastDirectMin < LotGap', 'if (nowMin - r.LastDirectMin < LotGap'],
  ['lot gap floor dropped', 'return float.IsNaN(tunedMin) || tunedMin < kLotGapFloorMin ? kLotGapFloorMin : tunedMin; }\n        public static float GlobalGap', 'return float.IsNaN(tunedMin) ? kLotGapFloorMin : tunedMin; }\n        public static float GlobalGap'],
  ['lot gap floor lowered', 'kLotGapFloorMin = 2f,', 'kLotGapFloorMin = 0f,'],
  ['global gap floor dropped', 'tunedMin < kGlobalGapFloorMin ? kGlobalGapFloorMin : tunedMin;', 'tunedMin < 0f ? kGlobalGapFloorMin : tunedMin;'],
  ['global gap ignored', 'return nowMin < lastDirectMin || nowMin - lastDirectMin >= GlobalGap(globalGapMin);', 'return true;'],
  ['global gap off by one', 'nowMin - lastDirectMin >= GlobalGap(globalGapMin);', 'nowMin - lastDirectMin > GlobalGap(globalGapMin);'],
  ['backward clock blocks all', 'return nowMin < lastDirectMin || nowMin', 'return nowMin'],
  ['taken lot stays open', 'public static void LotTaken(LotRec r, float nowMin) { r.Open = false; r.LastDirectMin = nowMin; }', 'public static void LotTaken(LotRec r, float nowMin) { r.LastDirectMin = nowMin; }'],
  ['taken lot not stamped', 'public static void LotTaken(LotRec r, float nowMin) { r.Open = false; r.LastDirectMin = nowMin; }', 'public static void LotTaken(LotRec r, float nowMin) { r.Open = false; }'],
  ['open not set', 'r.Open = true;\n            r.OpenTick = tick;', 'r.OpenTick = tick;'],
  ['open tick not set', 'r.Open = true;\n            r.OpenTick = tick;', 'r.Open = true;'],
  ['stale open kept', 'r.Open = false;\n            if (!seen)', 'if (!seen)'],
  ['directed without EA want', 'if (!wanted) return kEndNoWant;', ''],
  ['directed without EA test', 'if (!tested) return kEndTest;', ''],
  ['switch off directs', 'if (!act) return kEndWould;', ''],
  ['refused push counted as directed', 'return pushed ? kEndDirected : kEndPush;', 'return kEndDirected;'],
  ['zero score wants', 'return !float.IsNaN(score) && score > 0f;', 'return !float.IsNaN(score) && score >= 0f;'],
  ['NaN score wants', 'return !float.IsNaN(score) && score > 0f;', 'return !(score <= 0f);'],
  ['would counted as directed', 'case kEndWould: return kCWould;', 'case kEndWould: return kCDirected;'],
  ['test refusal counted as no want', 'case kEndTest: return kCRefTest;', 'case kEndTest: return kCRefNoWant;'],
  ['needs counted as plain', 'case kSimNeeds: return kCRefNeeds;', 'case kSimNeeds: return kCRefPlain;'],
  ['lot gap counted as held', 'case kLotGap: return kCLotGap;', 'case kLotGap: return kCLotHeld;'],
  ['dwell not counted', 'case kLotDwell: return kCLotDwell;', 'case kLotDwell: return -1;'],
  ['any lot is the arrival', 'if (arrivedLot != 0 && arrivedLot == d.LotId && !late) return kDirArrived;', 'if (arrivedLot != 0 && !late) return kDirArrived;'],
  ['late arrival counted', 'if (arrivedLot != 0 && arrivedLot == d.LotId && !late) return kDirArrived;', 'if (arrivedLot != 0 && arrivedLot == d.LotId) return kDirArrived;'],
  ['never fails', 'return late ? kDirFailed : kDirWait;', 'return kDirWait;'],
  ['window off by one', 'nowMin - d.Min > kArriveMaxMin;', 'nowMin - d.Min >= kArriveMaxMin;'],
  ['backward clock waits forever', 'bool late = nowMin < d.Min || nowMin', 'bool late = nowMin'],
  ['window widened', 'public const float kArriveMaxMin = 120f;', 'public const float kArriveMaxMin = 1200f;'],
  ['open cap widened', 'public const int kMaxOpen = 8; ', 'public const int kMaxOpen = 80; '],
  ['scan every tick', 'public const long kScanTicks = 40; ', 'public const long kScanTicks = 1; '],
  ['whole not rounded', ': (int)(desired + 0.5f);', ': (int)desired;'],
  ['counter block moved', 'public const int kSlot = 9200, kSlots = 30;', 'public const int kSlot = 6988, kSlots = 30;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (text.split(from).length !== 2) fail('mutant anchor missing or not unique: ' + name);
  const mf = join(out, 'SeenLotDirector.mutant.cs'), me = join(out, 'seenlotdirector-mutant.exe');
  writeFileSync(mf, text.replace(from, to));
  try { execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, test, mf], { stdio: 'ignore' }); } catch { fail('mutant does not compile: ' + name); }
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);
