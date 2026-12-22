// Offline self-check of firewalkskill (docs/2118): the game-independent rule (mods/ts3fixes/src/FirewalkSkillCore.cs), the wiring by
// source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/firewalkskill/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'FirewalkSkillTest.cs');
const core = 'FirewalkSkillCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'firewalkskill-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('FirewalkSkill.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kFirewalkSkill = true;')) fail('kFirewalkSkill must exist, default true');
if (!fixes.includes('case "firewalkskill": return Instantiator.kFirewalkSkill;')) fail('firewalkskill not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyFirewalkSkill();')) fail('ApplyFirewalkSkill must run from ApplyTuned');
if (!glue.includes('if (!Instantiator.kFirewalkSkill) return;')) fail('the hook installs only when the switch is on at load');
if (!glue.includes('ShortcutOn("firewalkskill")')) fail('the runtime switch must gate the change');
if (!/catch \(ResetException\) \{ throw; \}/.test(glue)) fail('a reset must pass through the hook');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kFirewalkSkill value="True" />')) fail('build-fixes.ts: kFirewalkSkill must ship True');
const wiring: [string, string][] = [
  ["the hook must call EA's method first", "float[] ea = WeightsOrig();"],
  ["equal rows must stay EA's", "if (fx == null || FirewalkSkillCore.Same(ea, fx)) return ea;"],
  ["switch off must count would and keep EA's row", "if (!ShortcutOn(\"firewalkskill\")) { c[kFwsWould]++; return ea; }"],
  ["an error must leave EA's row", "catch (Exception) { c[kFwsErrors]++; }"],
];
for (const [what, text] of wiring) if (!glue.includes(text)) fail(what);
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8');
const mutants: [string, string, string][] = [
  ["EA's slots again", "r[i] = Lerp(0f, maxLevel, atMin[i], atMax[i], level);", "r[i] = Lerp(atMin[i], atMax[i], 0f, maxLevel, level);"],
  ["rows swapped", "r[i] = Lerp(0f, maxLevel, atMin[i], atMax[i], level);", "r[i] = Lerp(0f, maxLevel, atMax[i], atMin[i], level);"],
  ["below range", "if (input < minRange) return minValue;", "if (input < minRange) return maxValue;"],
  ["no interpolation", "return minValue + (input - minRange) / (maxRange - minRange) * (maxValue - minValue);", "return minValue;"],
  ["short row accepted", "if (atMin == null || atMax == null || atMin.Length < 4 || atMax.Length < 4) return null;\n            float[] r = new float[4];\n            for (int i = 0; i < 4; i++) r[i] = Lerp(0f,", "float[] r = new float[4];\n            if (atMin == null || atMax == null || atMin.Length < 4 || atMax.Length < 4) return r;\n            for (int i = 0; i < 4; i++) r[i] = Lerp(0f,"],
  ["Same always", "if (a[i] != b[i]) return false;", "if (a[i] != b[i]) continue;"],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  const t = text.replace(/\r\n/g, '\n');
  if (!t.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'firewalkskillCore.mut.cs');
  writeFileSync(m, t.replace(from, to), 'utf8');
  const mexe = join(out, 'firewalkskill-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
