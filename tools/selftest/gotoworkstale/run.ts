// Offline self-check of gotoworkstale (docs/574 §9): the GwOwners text and the WorkPush call of CareerLogic.cs, with
// the WorkPush text of CloudedRhHouseholdCore.cs (docs/handoff/household-wish-load-1213.md), over every input (job and school, each
// slot, lot in and out), then the mutants. Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/gotoworkstale/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest', 'gotoworkstale');
mkdirSync(out, { recursive: true });
const read = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8').replace(/\r\n/g, '\n');
const src = read('CareerLogic.cs'), core = read('CloudedRhHouseholdCore.cs');

function take(re: RegExp, text = src): string {
  const m = text.match(re);
  if (!m) throw new Error(`not found: ${re}`);
  return m[1];
}
// the hook itself: anything but kPush returns before EA's push
take(/(int p = GwPush\(c\);[^}]*?if \(p != CloudedRhHouseholdCore\.kPush\) return;)/);
const code = `public static class CloudedRhHouseholdCore
{
${take(/\n( +public const int kPush = 0[^\n]*\n +public static int WorkPush\([\s\S]*?\n {8}\}\n)/, core)}
}
public static class Rule
{
        static bool sOn;
        static bool ShortcutOn(string name) { return sOn; }
        static bool RhHhWaitQueued(Career c) { return false; }
${take(/\n( +static bool GwOwners\([\s\S]*?\n {8}\}\n)/)}
        public static bool Skip(bool on, bool targets, bool parked, Career c)
        {
            sOn = on;
            return ${take(/return (CloudedRhHouseholdCore\.WorkPush\([\s\S]*?\));\n {8}\}\n/)} != CloudedRhHouseholdCore.kPush;
        }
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
  ['owner ignored', 'ownersCareer && hasLevel', 'hasLevel'],
  ['owner not asked by the hook', 'targets, GwOwners(c),', 'targets, true,'],
  ['no location pushed', '(bound || targetsOn && parked)', 'true'],
  ['lot out: no push', '(bound || targetsOn && parked)', 'bound'],
  ['no level pushed', 'ownersCareer && hasLevel', 'ownersCareer'],
];
let left = 0;
MUTANTS.forEach(([what, from, to], i) => {
  if (code.split(from).length !== 2) throw new Error(`mutant "${what}": text not found once`);
  if (passes(`m${i}`, code.replace(from, () => to), true)) { left++; console.log(`SURVIVED ${what}`); }
});
console.log(`mutants: ${MUTANTS.length - left} of ${MUTANTS.length} killed`);
if (left) process.exit(1);
