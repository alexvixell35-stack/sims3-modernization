// Offline self-check of regrolenull (docs/2280): the game-independent rule (mods/ts3fixes/src/RegRoleNullCore.cs), the
// wiring by source text, and hand mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/regrolenull/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const test = join(import.meta.dirname, 'RegRoleNullTest.cs');
const core = 'RegRoleNullCore.cs';
const build = (src: string, exe: string) => {
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, test, src], { stdio: 'inherit' });
};
const exe = join(out, 'regrolenull-test.exe');
build(join(SRC, core), exe);
execFileSync(exe, [], { stdio: 'inherit' });

// wiring by source text (the game DLLs are not loadable here)
const fail = (m: string) => { console.log('FAIL ' + m); process.exit(1); };
const rd = (n: string) => readFileSync(join(SRC, n), 'utf8');
const inst = rd('Instantiator.cs'), glue = rd('RegRoleNull.cs'), fixes = rd('Fixes.cs');
if (!inst.includes('[Tunable] public static bool kRegRoleNull = false;')) fail('kRegRoleNull must exist, default off');
if (!fixes.includes('case "regrolenull": return Instantiator.kRegRoleNull;')) fail('regrolenull not wired');
const tuned = fixes.slice(fixes.indexOf('internal static void ApplyTuned('));
if (!tuned.includes('ApplyRegRoleNull();')) fail('ApplyRegRoleNull must be called from ApplyTuned (tuning-gated)');
const apply = glue.slice(glue.indexOf('static void ApplyRegRoleNull()'), glue.indexOf('public class RegRoleNullHook'));
const g = apply.indexOf('if (Instantiator.kRegRoleNull)'), p = apply.indexOf('Patch(typeof(ShoppingRegister.BuyWithRegister), "TryGetRegister"');
if (g < 0 || p < g) fail('swap only when the switch is True at load');
const hook = glue.slice(glue.indexOf('public bool TryHook('), glue.indexOf('public bool TryOrig('));
for (const s of ['ShortcutOn("regrolenull")', 'RegRoleNullCore.Skip(', 'AssignedRole == null', 'return false;', 'catch (Exception)', 'return TryOrig(tender);'])
  if (!hook.includes(s)) fail('TryHook must contain ' + s);
if (hook.lastIndexOf('return TryOrig(tender);') < hook.indexOf('catch (Exception)')) fail('TryHook must end with EA\'s body');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
if (!bf.includes('<kRegRoleNull value="False" />')) fail('build-fixes.ts: must ship False');
console.log('wiring checks OK');

// hand mutants: each must turn the selftest red
const text = readFileSync(join(SRC, core), 'utf8').replace(/\r\n/g, '\n');
const mutants: [string, string, string][] = [
  ['switch ignored', 'return on && (tenderNull || roleNull);', 'return tenderNull || roleNull;'],
  ['always skip', 'return on && (tenderNull || roleNull);', 'return on;'],
  ['null tender kept', 'return on && (tenderNull || roleNull);', 'return on && roleNull;'],
  ['no role kept', 'return on && (tenderNull || roleNull);', 'return on && tenderNull;'],
  ['never skip', 'return on && (tenderNull || roleNull);', 'return false;'],
];
let killed = 0;
for (const [name, from, to] of mutants) {
  if (!text.includes(from)) fail('mutant text not found: ' + name);
  const m = join(out, 'RegRoleNullCore.mut.cs');
  writeFileSync(m, text.replace(from, to), 'utf8');
  const mexe = join(out, 'regrolenull-mut.exe');
  let red = false;
  try { build(m, mexe); execFileSync(mexe, [], { stdio: 'pipe' }); } catch { red = true; }
  if (red) killed++; else console.log('mutant survived: ' + name);
}
console.log(`mutations killed ${killed}/${mutants.length}`);
if (killed !== mutants.length) process.exit(1);
