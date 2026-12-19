// Offline self-check of houseboatsailor (docs/2193): the game-independent rule (mods/ts3fixes/src/HouseboatSailorCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/houseboatsailor/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'HouseboatSailorTest.cs');
const core = 'HouseboatSailorCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'houseboatsailor-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('HouseboatSailor.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kHouseboatSailor = false;')) fail('kHouseboatSailor must exist, default off');
if (!inst.includes('[Tunable] public static bool kHouseboatSailorHh = false;')) fail('kHouseboatSailorHh must exist, default off');
if (!fixes.includes('case "houseboatsailor": return Instantiator.kHouseboatSailor;')) fail('houseboatsailor not wired');
if (!fixes.includes('case "houseboatsailorhh": return Instantiator.kHouseboatSailorHh;')) fail('houseboatsailorhh not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyHouseboatSailor();')) fail('ApplyHouseboatSailor must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyHouseboatSailor()'), glue.indexOf('static void HbsAfter('));
const gate = apply.indexOf('if (!Instantiator.kHouseboatSailor && !Instantiator.kHouseboatSailorHh) return;'), patch = apply.indexOf('Patch(');
if (gate < 0 || patch < gate) fail('swaps only when a switch is True at load');
const hook = glue.slice(glue.indexOf('public void MutHook()'), glue.indexOf('public void MutOrig()'));
const orig = hook.indexOf('MutOrig();'), after = hook.indexOf('HbsAfter(');
if (orig < 0 || after < orig) fail('MutHook: EA body must run first, always');
if (!hook.includes('catch (Exception)')) fail('MutHook: an error must keep EA\'s result');
const rule = glue.slice(glue.indexOf('static void HbsAfter('), glue.indexOf('public class HbsHook'));
for (const s of ['ShortcutOn("houseboatsailor")', 'ShortcutOn("houseboatsailorhh")', 'HouseboatSailorCore.Want(', 'p.ForcedTrait != TraitNames.Unknown', '!mom.IsHuman', 'IsHouseboatLot()', 'RandomUtil.RandomChance01(q)', 'SetForcedBabyTrait(TraitNames.Sailor)'])
  if (!rule.includes(s)) fail('HbsAfter must contain ' + s);
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kHouseboatSailor value="False" />') || !bf.includes('<kHouseboatSailorHh value="False" />')) fail('build-fixes.ts: both must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['EA result', 'float q = (chance - ea) / (1f - ea);', 'float q = 0f;'],
  ['no EA share', 'float q = (chance - ea) / (1f - ea);', 'float q = chance;'],
  ['EA scale wrong', 'float ea = chance / 100f;', 'float ea = chance;'],
  ['percent tuning rolled again', 'chance <= 1f)) return 0f;', 'chance <= 100f)) return 0f;'],
  ['scope swapped', 'return player ? hhOn : on;', 'return player ? on : hhOn;'],
  ['NaN let through', 'if (!(chance > 0f && chance <= 1f)) return 0f;', 'if (chance <= 0f || chance > 1f) return 0f;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const t = text.replace(/\r\n/g, '\n');
  if (!t.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'HouseboatSailorCore.mut.cs');
  writeFileSync(m, t.replace(from, to), 'utf8');
  const mexe = join(out, 'houseboatsailor-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
