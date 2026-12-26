// Offline self-check of discskillthrow (docs/2746): the game-independent rule (mods/ts3fixes/src/DiscSkillThrowCore.cs), the wiring by
// source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/discskillthrow/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'DiscSkillThrowTest.cs');
const core = 'DiscSkillThrowCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'discskillthrow-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8').replace(/\r\n/g, '\n');
const inst = rd('Instantiator.cs'), glue = rd('DiscSkillThrow.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kDiscSkillThrow = true;')) fail('kDiscSkillThrow must exist, default true');
if (!fixes.includes('case "discskillthrow": return Instantiator.kDiscSkillThrow;')) fail('discskillthrow not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyDiscSkillThrow();')) fail('ApplyDiscSkillThrow must run from ApplyTuned');
if (!glue.includes('if (!Instantiator.kDiscSkillThrow) return;')) fail('the hook installs only when the switch is on at load');
if (!glue.includes('ShortcutOn("discskillthrow")')) fail('the runtime switch must gate the change');
if (!/catch \(ResetException\) \{ throw; \}/.test(glue)) fail('a reset must pass through the hook');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kDiscSkillThrow value="True" />')) fail('build-fixes.ts: kDiscSkillThrow must ship True');
const wiring: [string, string][] = [
  ["only IsSkilledThrow may leave EA's path", "if (paramName == \"IsSkilledThrow\") paramValue = DstRoll((object)this as InteractionInstance, paramValue);"],
  ["EA's body must always run", "ParamOrig(paramName, paramValue);\n            }"],
  ["only a flying disc interaction", "ii.Target as FlyingDisc"],
  ["a throw the division does not change stays EA's", "if (!DiscSkillThrowCore.Differs(level, max)) return ea;"],
  ["switch off must count would and keep EA's roll", "if (!ShortcutOn(\"discskillthrow\")) { c[kDskWould]++; return ea; }"],
  ["the roll must be EA's RandomChance01", "return RandomUtil.RandomChance01(DiscSkillThrowCore.Chance(level, max));"],
];
for (const [what, text] of wiring) if (!glue.includes(text)) fail(what);
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ["int division again", "float c = (float)Level(level) / maxLevel;", "float c = Level(level) / maxLevel;"],
  ["no floor", "public static int Level(int skillLevel) { return skillLevel < 1 ? 1 : skillLevel; }", "public static int Level(int skillLevel) { return skillLevel; }"],
  ["no clamp", "return c > 1f ? 1f : c;", "return c;"],
  ["EA as float", "return Level(level) / maxLevel;", "return (float)Level(level) / maxLevel;"],
  ["never differs", "return EaChance(level, maxLevel) != Chance(level, maxLevel);", "return false;"],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const t = text.replace(/\r\n/g, '\n');
  if (!t.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'discskillthrowCore.mut.cs');
  writeFileSync(m, t.replace(from, to), 'utf8');
  const mexe = join(out, 'discskillthrow-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
