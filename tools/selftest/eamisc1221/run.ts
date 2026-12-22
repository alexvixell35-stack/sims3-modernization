// Offline self-check of the misc leftover-lead fixes (docs/2368): the game-independent rules
// (mods/ts3fixes/src/EaMisc1221Core.cs), the wiring by source text, and hand mutants. Windows (.NET Framework csc),
// or TS3_CSC on Linux.
//   node tools/selftest/eamisc1221/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'EaMisc1221Test.cs');
const core = 'EaMisc1221Core.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'eamisc1221-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('EaMisc1221.cs'), fixes = rd('Fixes.cs');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
const apply = glue.slice(glue.indexOf('static void ApplyEaMisc1221()'), glue.indexOf('public class EmWardrobeHook'));
for (const [sw, field] of [['wardrobewoohooshow', 'kWardrobeWooHooShow'], ['killroommatebot', 'kKillRoommateBot'], ['stipendfuturehh', 'kStipendFutureHh']]) {
  if (!inst.includes(`[Tunable] public static bool ${field} = true;`)) fail(`${field} must exist, default on`);
  if (!fixes.includes(`case "${sw}": return Instantiator.${field};`)) fail(`${sw} not wired`);
  if (!bf.includes(`<${field} value="True" />`)) fail(`build-fixes.ts: ${field} must ship True`);
  if (!glue.includes(`ShortcutOn("${sw}")`)) fail(`${sw}: hook must read its switch`);
  const gate = apply.indexOf(`if (Instantiator.${field}`);
  if (gate < 0 || apply.indexOf('Patch(', gate) < gate) fail(`${sw}: swap only when the switch is True at load`);
}
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyEaMisc1221();')) fail('ApplyEaMisc1221 must be called from ApplyTuned (tuning-gated)');
const ward = glue.slice(glue.indexOf('public bool RunHook()'), glue.indexOf('public bool RunOrig()'));
if (ward.indexOf('bool result = RunOrig();') < 0 || !ward.includes('return result;')) fail('wardrobe: EA runs first and its result is kept');
const st = glue.slice(glue.indexOf('public void StipendHook()'), glue.indexOf('public void StipendOrig()'));
if (st.lastIndexOf('StipendOrig();') < st.lastIndexOf('return;')) fail('stipend: EA runs unless skipped');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8').replace(/\r\n/g, '\n');
const mutants: [string, string, string][] = [
  ['wardrobe full path', 'if (result || !inWardrobe) return 0;', 'if (!inWardrobe) return 0;'],
  ['wardrobe early return', 'if (result || !inWardrobe) return 0;', 'if (result) return 0;'],
  ['wardrobe off acts', 'return on ? 1 : 2;\n        }\n\n        // killroommatebot', 'return 1;\n        }\n\n        // killroommatebot'],
  ['roommate any Sim', 'if (!drawn || allowed) return 0;', 'if (!drawn) return 0;'],
  ['roommate off', 'if (!drawn || allowed) return 0;\n            return on ? 1 : 2;', 'if (!drawn || allowed) return 0;\n            return 1;'],
  ['stipend home world', 'if (!futureWorld || availableInFuture) return 0;', 'if (availableInFuture) return 0;'],
  ['stipend available', 'if (!futureWorld || availableInFuture) return 0;', 'if (!futureWorld) return 0;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'EaMisc1221Core.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'eamisc1221-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
