// Offline self-check of ltrtraitmult (docs/2184): the game-independent rule (mods/ts3fixes/src/LtrTraitMultCore.cs),
// the wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/ltrtraitmult/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'LtrTraitMultTest.cs');
const core = 'LtrTraitMultCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'ltrtraitmult-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('LtrTraitMult.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kLtrTraitMult = true;')) fail('kLtrTraitMult must exist, default on');
if (!inst.includes('[Tunable] public static bool kLtrTraitMultHh = true;')) fail('kLtrTraitMultHh must exist, default on');
if (!fixes.includes('case "ltrtraitmult": return Instantiator.kLtrTraitMult;')) fail('ltrtraitmult not wired');
if (!fixes.includes('case "ltrtraitmulthh": return Instantiator.kLtrTraitMultHh;')) fail('ltrtraitmulthh not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyLtrTraitMult();')) fail('ApplyLtrTraitMult must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyLtrTraitMult()'), glue.indexOf('static bool LtmCoworker'));
const gate = apply.indexOf('if (!Instantiator.kLtrTraitMult && !Instantiator.kLtrTraitMultHh) return;'), patch = apply.indexOf('Patch(');
if (gate < 0 || patch < gate) fail('swaps only when a switch is True at load');
if (!apply.includes('new Type[] { typeof(float) }')) fail('must pick the instance UpdateLiking(float) overload');
const body = glue.slice(glue.indexOf('public void LikeHook('), glue.indexOf('public void LikeOrig('));
if (!body.includes('catch (Exception)') || !body.includes('f = 1f;')) fail('LikeHook: an error must fall back to EA');
if (!body.includes('LikeOrig(change);')) fail('LikeHook: EA body must always run');
const fac = glue.slice(glue.indexOf('static float LtmFactor('), glue.indexOf('public class LtmHook'));
if (!fac.includes('ShortcutOn("ltrtraitmult")') || !fac.includes('ShortcutOn("ltrtraitmulthh")') || !fac.includes('LtrTraitMultCore.Want(')) fail('both runtime switches must gate the rule');
if (!fac.includes('if (bHero && !aHero && LtmHeroDone(a, b)) bHero = false;')) fail('the Office Hero as Sim B must be left to officeheroboth where that is on');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kLtrTraitMult value="True" />') || !bf.includes('<kLtrTraitMultHh value="True" />')) fail('build-fixes.ts: both must ship True');
// Nurturing and Super Nanny belong to ltrgainloss (docs/2026), which hooks the same method: corrected here too, a loss is divided twice
if (/kNurturing|SuperNanny\w*(Mult|Lik)|15630868647917566385|13069727838963642403/.test(glue)) fail('Nurturing / Super Nanny belong to ltrgainloss');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ['EA result', 'return fix / ea;', 'return 1f;'],
  ['inverted', 'return fix / ea;', 'return ea / fix;'],
  ['bot on losses', 'if (gain) fix *= botMult;', 'fix *= botMult;'],
  ['hero A only', 'if (aHero) ea *= heroMult;\n                fix *= heroMult;', 'if (aHero) ea *= heroMult;\n                if (aHero) fix *= heroMult;'],
  ['scope swapped', 'return player ? hhOn : on;', 'return player ? on : hhOn;'],
  ['needed misses hero B', 'if (bHero && !aHero) return true;', 'if (bHero && aHero) return true;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const t = text.replace(/\r\n/g, '\n');
  if (!t.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'LtrTraitMultCore.mut.cs');
  writeFileSync(m, t.replace(from, to), 'utf8');
  const mexe = join(out, 'ltrtraitmult-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
