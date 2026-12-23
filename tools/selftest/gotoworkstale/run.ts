// Offline self-check of gotoworkstale (docs/574 §9): the GwSkip / GwOwners / hook-condition text of CareerLogic.cs over every
// input (job and school, each slot), then the mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/gotoworkstale/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest', 'gotoworkstale');
mkdirSync(out, { recursive: true });
const src = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CareerLogic.cs'), 'utf8').replace(/\r\n/g, '\n');

function take(re: RegExp): string {
  const m = src.match(re);
  if (!m) throw new Error(`CareerLogic.cs: not found: ${re}`);
  return m[1];
}
const code = `public static class Rule
{
${take(/\n( +internal static bool GwSkip\([\s\S]*?\n {8}\}\n)/)}
${take(/\n( +static bool GwOwners\([\s\S]*?\n {8}\}\n)/)}
        public static bool Skip(bool on, Career c) { return on && ${take(/ShortcutOn\("gotoworkstale"\) && (GwSkip\(.*\))\)\n/)}; }
}
`;

function passes(name: string, text: string, quiet: boolean): boolean {
  const cs = join(out, `${name}.cs`), exe = join(out, `${name}.exe`);
  writeFileSync(cs, text);
  // a mutant that does not compile must throw, not count as killed
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'GoToWorkStaleTest.cs'), cs],
    { stdio: 'inherit' });
  try { execFileSync(exe, [], { stdio: quiet ? 'ignore' : 'inherit' }); return true; } catch { return false; }
}

if (!passes('real', code, false)) process.exit(1);

const MUTANTS: [string, string, string][] = [
  ['v0.3.4 rule: school against the job slot', 'c is School ? cm.School : cm.Occupation', 'cm.Occupation'],
  ['job against the school slot', 'c is School ? cm.School : cm.Occupation', 'cm.School'],
  ['career held outside the manager is stale', 'slot == null || slot == c', 'slot == c'],
  ['replaced career pushed', 'slot == null || slot == c', 'true'],
  ['no owner pushed', 'if (d == null) return false;', 'if (d == null) return true;'],
  ['owner ignored', '!stillOwnersJob || ', ''],
  ['no location pushed', ' || !hasLocation', ''],
  ['no level pushed', ' || !hasLevel', ''],
];
let left = 0;
MUTANTS.forEach(([what, from, to], i) => {
  if (code.split(from).length !== 2) throw new Error(`mutant "${what}": text not found once`);
  if (passes(`m${i}`, code.replace(from, () => to), true)) { left++; console.log(`SURVIVED ${what}`); }
});
console.log(`mutants: ${MUTANTS.length - left} of ${MUTANTS.length} killed`);
if (left) process.exit(1);
