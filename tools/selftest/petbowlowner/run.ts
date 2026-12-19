// Offline self-check of petbowlowner (docs/2119): the game-independent rule (mods/ts3fixes/src/PetBowlOwnerCore.cs), the
// wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/petbowlowner/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'PetBowlOwnerTest.cs');
const core = 'PetBowlOwnerCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'petbowlowner-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('PetBowlOwner.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kPetBowlOwner = false;')) fail('kPetBowlOwner must exist, default off');
if (!inst.includes('[Tunable] public static bool kPetBowlOwnerHh = false;')) fail('kPetBowlOwnerHh must exist, default off');
if (!fixes.includes('case "petbowlowner": return Instantiator.kPetBowlOwner;')) fail('switch not wired');
if (!fixes.includes('case "petbowlownerhh": return Instantiator.kPetBowlOwnerHh;')) fail('hh switch not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyPetBowlOwner();')) fail('ApplyPetBowlOwner must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyPetBowlOwner()'), glue.indexOf('public class PboHook'));
const gate = apply.indexOf('if (!Instantiator.kPetBowlOwner && !Instantiator.kPetBowlOwnerHh) return;'), p1 = apply.indexOf('Patch(');
if (gate < 0 || p1 < gate) fail('the hook must install only when a switch is True at load');
if (!apply.includes('Patch(typeof(PetBowl), "SetOwner", new Type[] { typeof(Sim) }, typeof(PboHook), "SetOwnerHook", "SetOwnerOrig");')) fail('SetOwner swap');
const hook = glue.slice(glue.indexOf('public void SetOwnerHook('), glue.indexOf('public void SetOwnerOrig('));
const r = hook.indexOf('if (PboRefuse((PetBowl)(object)this, newOwner)) return;'), o = hook.indexOf('SetOwnerOrig(newOwner);');
if (r < 0 || o < r) fail('the refusal is decided before EA\'s SetOwner, which is skipped only on a refusal');
const body = glue.slice(glue.indexOf('static bool PboRefuse('));
if (!body.includes('PboCore.Decide(ShortcutOn("petbowlowner"), ShortcutOn("petbowlownerhh"), household, true, resident, old != null)')) fail('runtime switches decide');
if (!body.includes('newOwner.IsPet && !newOwner.IsWildAnimal && newOwner != old')) fail('EA\'s own gate is mirrored, so EA\'s no-op calls stay untouched');
if (!body.includes('hh.LotHome == lot')) fail('resident = household lives on the bowl\'s lot (BedSingle.ClaimOwnership\'s rule)');
const rel = body.indexOf('bowl.RelinquishOwnership(old);'), relCase = body.indexOf('d == PboCore.Release');
if (rel < 0 || rel < relCase) fail('the old owner is released through EA\'s RelinquishOwnership on Release only');
if (!body.includes('catch (Exception) { PatchCounters()[10353]++; }')) fail('errors counted, EA runs');

// hand mutants of the rule: each must fail the checks
const coreSrc = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string][] = [
  ['if (!eaTakes) return Ea;', ''],
  ['if (resident && !hasOwner) return Ea;', ''],
  ['bool act = on && (!household || onHh);', 'bool act = on || onHh;'],
  ['bool act = on && (!household || onHh);', 'bool act = on;'],
  ['return resident ? Release : Refuse;', 'return Refuse;'],
];
let killed = 0;
mutants.forEach(([from, to], i) => {
  if (!coreSrc.includes(from)) fail('mutant ' + i + ' anchor missing');
  const f = join(out, `petbowlowner-mut${i}.cs`), e = join(out, `petbowlowner-mut${i}.exe`);
  writeFileSync(f, coreSrc.replace(from, to));
  build(f, e);
  try { execFileSync(e, [], { stdio: 'pipe' }); } catch { killed++; }
});
if (killed !== mutants.length) fail(`mutants killed ${killed}/${mutants.length}`);
console.log(`petbowlowner: wiring ok, mutants killed ${killed}/${mutants.length}`);
