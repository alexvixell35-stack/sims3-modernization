// Offline self-check of the docs/882 rules (mods/ts3fixes/src/ClipAnimCore.cs with ReachAssistCore, ReachUseCore,
// BlockedUseCore, HhSharedCore) with a mutation review: each hand mutant of the decision code must make the check fail.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/clipanim/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest', 'clipanim');
mkdirSync(out, { recursive: true });
const cores = ['ClipAnimCore.cs', 'ReachAssistCore.cs', 'ReachUseCore.cs', 'BlockedUseCore.cs', 'HhSharedCore.cs'];

function build(mutate?: { from: string; to: string; file?: string }): number {
  const files = [join(import.meta.dirname, 'ClipAnimTest.cs')];
  for (const c of cores) {
    let text = readFileSync(join(SRC, c), 'utf8');
    if (mutate && c === (mutate.file ?? 'ClipAnimCore.cs')) {
      if (!text.includes(mutate.from)) throw new Error(`mutant source not found: ${mutate.from}`);
      text = text.replace(mutate.from, mutate.to);
    }
    const p = join(out, (mutate ? 'm-' : '') + c);
    writeFileSync(p, text);
    files.push(p);
  }
  const exe = join(out, `clipanim${mutate ? '-mutant' : ''}.exe`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, ...files], { stdio: 'pipe' });
  try { execFileSync(exe, [], { stdio: mutate ? 'pipe' : 'inherit' }); return 0; } catch { return 1; }
}

let bad = build() === 0 ? 0 : 1;
const mutants: { from: string; to: string; what: string; file?: string }[] = [
  { from: 'if (ia == null || ia.Length == 0 || targetIsSim) return kNone;', to: 'if (ia == null || ia.Length == 0) return kNone;', what: 'Act: a Sim as target' },
  { from: 'if (HasAny(target, kNeverTargets) || HasAny(ia, kNeverActs)) return kNone;', to: 'if (HasAny(ia, kNeverActs)) return kNone;', what: 'Act: a crib as target' },
  { from: 'if (HasAny(target, kNeverTargets) || HasAny(ia, kNeverActs)) return kNone;', to: 'if (HasAny(target, kNeverTargets)) return kNone;', what: 'Act: an act on a small child' },
  { from: '{ "|Crib|", "|HighChair"', to: '{ "|HighChair"', what: 'Act: Crib off the never list' },
  { from: '"|Crib|", "|HighChair", ', to: '"|Crib|", ', what: 'Act: high chair off the never list' },
  { from: '{ "Crib", "Toddler", "Baby", "Child" }', to: '{ "Crib", "Baby", "Child" }', what: 'Act: toddler acts' },
  { from: '{ "Crib", "Toddler", "Baby", "Child" }', to: '{ "Crib", "Toddler", "Child" }', what: 'Act: baby acts' },
  { from: '"+UseToilet|", "+Vomit|"', to: '"+UseToilet", "+Vomit|"', what: 'Act: a longer name taken for a listed one' },
  { from: '"+UseToilet|", "+Vomit|", ', to: '"+UseToilet|", ', what: 'Act: Vomit off the list' },
  { from: '"+TakeBath|", "+TakeShower|", ', to: '"+TakeBath|", ', what: 'Act: shower off the list' },
  { from: '"+TakeShower|", "+BrushTeeth|", ', to: '"+TakeShower|", ', what: 'Act: brush teeth off the list' },
  { from: '"+BrushTeeth|", "|Bookshelf_ReadSomething|",', to: '"+BrushTeeth|",', what: 'Act: bookshelf off the list' },
  { from: '"+CheckSelfOutInMirror|", "+AdmireSelf|" };', to: '"+CheckSelfOutInMirror|" };', what: 'Act: vanity off the list' },
  { from: '"+BrushTeeth|", "|Bookshelf_ReadSomething|",', to: '"+BrushTeeth|", "+WashHands|", "|Bookshelf_ReadSomething|",', what: 'Act: an unranked act added' },
  { from: 'if (HasAny(ia, kSlotActs)) return kSlot;', to: 'if (HasAny(ia, kSlotActs)) return kPoint;', what: 'Act: slot acts as point acts' },
  { from: 'return HasAny(ia, kPointActs) ? kPoint : kNone;', to: 'return HasAny(ia, kPointActs) ? kSlot : kNone;', what: 'Act: point acts as slot acts' },
  { from: 'return HasAny(ia, kPointActs) ? kPoint : kNone;', to: 'return kPoint;', what: 'Act: everything is a point act' },
  { from: 'if (!atOwnTarget) return false;', to: '', what: 'Mine: a route to another object' },
  { from: 'return slotRoute ? act == kSlot : act == kPoint;', to: 'return act == kSlot || act == kPoint;', what: 'Mine: any route form' },
  { from: 'return slotRoute ? act == kSlot : act == kPoint;', to: 'return slotRoute ? act != kPoint : act == kPoint;', what: 'Mine: no act on a slot route' },
  { from: 'return slotRoute ? act == kSlot : act == kPoint;', to: 'return slotRoute ? act == kSlot : act != kSlot;', what: 'Mine: no act on a point route' },
  { from: 'p.Switch = "clipanim"; p.HhSwitch = "clipanim" + "hh";', to: 'p.Switch = "clipanim"; p.HhSwitch = null;', what: 'Policy: no household switch' },
  { from: 'p.Switch = "clipanim"; p.HhSwitch = "clipanim" + "hh";', to: 'p.Switch = "reachuse2"; p.HhSwitch = "clipanim" + "hh";', what: 'Policy: another base switch' },
  { from: 'p.Grace = true; p.ClipWalk = true; p.Strict = true;', to: 'p.Grace = false; p.ClipWalk = true; p.Strict = true;', what: 'Policy: no grace' },
  { from: 'p.Grace = true; p.ClipWalk = true; p.Strict = true;', to: 'p.Grace = true; p.ClipWalk = true; p.Strict = false;', what: 'Policy: not strict' },
  { from: 'p.Grace = true; p.ClipWalk = true; p.Strict = true;', to: 'p.Grace = true; p.ClipWalk = false; p.Strict = true;', what: 'Policy: no clip walk' },
  { from: 'kSnapMax = 1.5f', to: 'kSnapMax = 4f', what: 'Policy: a long snap' },
  { from: 'kReach = 2.5f', to: 'kReach = 6f', what: 'Policy: a far near spot' },
  { from: 'kMinDist = 0.7f', to: 'kMinDist = 0f', what: 'Policy: a near spot on the object' },
  { from: 'p.Task = kTaskAnim;', to: 'p.Task = 2;', what: 'Policy: counted as a food task' },
  { from: 'return eaClear && !crib && !simThere; }', to: 'return !crib && !simThere; }', what: 'EndOk: inside furniture' },
  { from: 'return eaClear && !crib && !simThere; }', to: 'return eaClear && !simThere; }', what: 'EndOk: into a crib' },
  { from: 'return eaClear && !crib && !simThere; }', to: 'return eaClear && !crib; }', what: 'EndOk: on a Sim' },
  { from: 'return endOk && sameRoom && planFailed; }', to: 'return sameRoom && planFailed; }', what: 'SnapOk: a place that is not free' },
  { from: 'return endOk && sameRoom && planFailed; }', to: 'return endOk && planFailed; }', what: 'SnapOk: into another room' },
  { from: 'return endOk && sameRoom && planFailed; }', to: 'return endOk && sameRoom; }', what: 'SnapOk: instead of a walk' },
  { from: 'public static bool NearOk(bool playerOrder) { return !playerOrder; }', to: 'public static bool NearOk(bool playerOrder) { return true; }', what: 'NearOk: an order done from a near spot' },
  { from: 'public static bool NearOk(bool playerOrder) { return !playerOrder; }', to: 'public static bool NearOk(bool playerOrder) { return false; }', what: 'NearOk: never a near spot' },
  { from: 'if (distToEnd[i] <= kSlotMatch && (best < 0', to: 'if ((best < 0', what: 'EndSlot: any distance' },
  { from: 'if (distToEnd[i] <= kSlotMatch && (best < 0', to: 'if (distToEnd[i] < kSlotMatch && (best < 0', what: 'EndSlot: match edge' },
  { from: '(best < 0 || distToEnd[i] < distToEnd[best])) best = i;', to: '(best < 0)) best = i;', what: 'EndSlot: the first, not the nearest' },
  { from: 'for (int i = 0; i < n; i++)\n                if (distToEnd', to: 'for (int i = 0; i < distToEnd.Length; i++)\n                if (distToEnd', what: 'EndSlot: slots past n' },
  // the ReachAssist rules this policy rides (ReachAssistCore.cs gained the Strict flag in docs/882)
  { file: 'ReachAssistCore.cs', from: 'if (graceOk) return kGrace;', to: '', what: 'Step: no walk after the grace' },
  { file: 'ReachAssistCore.cs', from: 'if (p.ClipWalk && clipOk && clipLen <= kClipMax && !simAtClipEnd) return kClip;', to: 'if (p.ClipWalk && clipOk && clipLen <= kClipMax) return kClip;', what: 'Step: a clip walk that ends on a Sim' },
  { file: 'ReachAssistCore.cs', from: 'if (nearOk && p.Reach > 0f) return kNear;', to: '', what: 'Step: no near spot' },
  { file: 'ReachAssistCore.cs', from: 'return snapOk && SnapLimit(p.SnapMax) > 0f ? kSnap : kKeep;', to: 'return kSnap;', what: 'Step: a snap whatever the tests say' },
  { file: 'ReachAssistCore.cs', from: 'if (blockerIsSim) return false;\n            return resultType == 10 || resultType == 14 || resultType == 15 || resultType == 16;', to: 'return resultType == 10 || resultType == 14 || resultType == 15 || resultType == 16;', what: 'PlanKind: a Sim as blocker' },
  { file: 'ReachAssistCore.cs', from: 'return resultType == 10 || resultType == 14 || resultType == 15 || resultType == 16;\n        }\n\n        // The step', to: 'return resultType == 10 || resultType == 14 || resultType == 15 || resultType == 16 || resultType == 18;\n        }\n\n        // The step', what: 'PlanKind: a locked portal taken' },
  { file: 'ReachAssistCore.cs', from: 'return HhSharedCore.Scope(true, human, player, on, on && hhOn); }', to: 'return HhSharedCore.Scope(true, human, player, on, hhOn); }', what: 'Scope: the household switch alone acts' },
];
let killed = 0;
for (const m of mutants) {
  const survived = build(m) === 0;
  if (survived) { bad++; console.log(`SURVIVED: ${m.what}`); } else killed++;
}
console.log(`clipanim mutations killed ${killed}/${mutants.length}`);
process.exit(bad === 0 ? 0 : 1);
