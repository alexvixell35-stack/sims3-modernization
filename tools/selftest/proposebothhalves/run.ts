// Offline self-check of proposebothhalves (docs/2000): the game-independent rules (mods/ts3fixes/src/ProposeBothHalvesCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/proposebothhalves/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'ProposeBothHalvesTest.cs');
const core = 'ProposeBothHalvesCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'proposebothhalves-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('ProposeBothHalves.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kProposeBothHalves = false;')) fail('kProposeBothHalves must exist, default off');
if (!fixes.includes('case "proposebothhalves": return Instantiator.kProposeBothHalves;')) fail('switch not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyProposeBothHalves();')) fail('ApplyProposeBothHalves must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyProposeBothHalves()'), glue.indexOf('public class PbhHook'));
const gate = apply.indexOf('if (!Instantiator.kProposeBothHalves) return;'), patch = apply.indexOf('Patch(typeof(SocialInteractionA), "RequestStateForActors"');
if (gate < 0 || patch < gate) fail('the hook must install only when kProposeBothHalves is True at load');
const hook = glue.slice(glue.indexOf('public void RequestStateForActorsHook('), glue.indexOf('sealed class PbhCase'));
const b = hook.indexOf('PbhBefore(this, stateName)'), o = hook.indexOf('RequestStateForActorsOrig(stateName, actorIsRidden, targetIsRidden);'), a = hook.indexOf('PbhAfter(w)');
if (b < 0 || o < b || a < o) fail('hook order: PbhBefore, EA original, PbhAfter');
const before = glue.slice(glue.indexOf('static PbhCase PbhBefore('), glue.indexOf('static void PbhAfter('));
if (!before.includes('ProposeBothHalvesCore.IsCase(def.ActionKey, stateName)')) fail('the propose path only');
const after = glue.slice(glue.indexOf('static void PbhAfter('), glue.indexOf('static void PbhLine('));
if (!after.includes('ProposeBothHalvesCore.Decide(ShortcutOn("proposebothhalves"), log.IdleAt(sPbhHy, w.Hs) >= 0, log.IdleAt(sPbhHx, w.Hs) >= 0)')) fail('runtime switch and the partner/proposer idle signal must gate the wait');
if (!after.includes('ProposeBothHalvesCore.Step(idle, !gone && !actor.HasNoExitReason(), gone, waited)')) fail('the wait must end on exit, gone, proposer idle or cap');
if (!before.includes('w.Ear = PbhAttach(smc);')) fail('the listener must attach before EA\'s request');
if (!hook.includes('finally { if (w != null) PbhDetach(w.Ear); }')) fail('the listener must always detach');
const attach = glue.slice(glue.indexOf('static PbhEar PbhAttach('), glue.indexOf('static void PbhDetach('));
if (!attach.includes('smc.EventFired += e.Fired;') || !attach.includes('smc.AddEventHandler(0u, PbhIdleLog.kBecameIdle, sPbhHx, e.Keep, false);')) fail('listener: EventFired plus the proposer idle filter');
if (!attach.includes('catch (Exception) { PatchCounters()[kPbhErrors]++; }')) fail('the event handler must never throw into EA\'s event loop');
if (!after.includes('Simulator.Sleep(0);')) fail('the wait must yield every tick');
if ((glue.match(/catch \(ResetException\) \{ throw; \}/g) ?? []).length < 4) fail('a reset must pass through');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kProposeBothHalves value="False" />')) fail('build-fixes.ts: kProposeBothHalves must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = rd(core);
const mutants: [string, string, string][] = [
  ['init counted', ' && stateName != "init";', ';'],
  ['any social', 'return actionKey == kProposeKey && ', 'return '],
  ['off waits', 'return on ? kWait : kWould;', 'return kWait;'],
  ['no signal waits', 'if (!partnerIdle) return kNoSignal;', ''],
  ['done waits', 'if (proposerIdle) return kDone;', ''],
  ['no cap', 'if (waitedTicks >= kCapTicks) return kCap;', ''],
  ['cap off by one', 'waitedTicks >= kCapTicks', 'waitedTicks > kCapTicks'],
  ['exit ignored', 'if (gone || exiting) return kExit;', 'if (gone) return kExit;'],
  ['gone ignored', 'if (gone || exiting) return kExit;', 'if (exiting) return kExit;'],
  ['ended ignored', 'if (proposerIdle) return kEnded;', ''],
  ['cap huge', 'kCapTicks = 375;', 'kCapTicks = 100000;'],
  ['cut without signal', 'if (!partnerIdle || !disposeSeen) return kCutUnknown;', 'if (!disposeSeen) return kCutUnknown;'],
  ['cut without dispose', 'if (!partnerIdle || !disposeSeen) return kCutUnknown;', 'if (!partnerIdle) return kCutUnknown;'],
  ['no pairing', 'if (mPending)', 'if (false)'],
  ['any subtype idle', 'if (subtype == kBecameIdle) {', 'if (true) {'],
  ['state ignored', '&& mState[i] == state) return mTick[i];', ') return mTick[i];'],
  ['no wildcard', '(mActor[i] == actor || mActor[i] == kAnyActor)', '(mActor[i] == actor)'],
  ['unbounded', 'if (mCount < kMax) {', 'if (mCount < kMax + 1000) {'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'ProposeBothHalvesCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'proposebothhalves-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
