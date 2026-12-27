// Offline self-check of the free vacation fix decisions (mods/ts3fixes/src/EaVacationCore.cs, issue #97): which stored
// adults come back, stale opportunity id refresh, tick-0 expiry, load repair of stuck trips.
// The load check runs the real VacationWorldLoad, cut out of EaVacation.cs; its mutants are marker lines there:
//   node tools/harness/run-mutants.ts mods/ts3fixes/src/EaVacation.cs --check "node tools/selftest/vacation/run.ts"
// Windows (.NET Framework csc).
//   node tools/selftest/vacation/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const load = /\n( +)public static void VacationWorldLoad\(\)\n[^]*?\n\1\}\n/.exec(readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'EaVacation.cs'), 'utf8').replace(/\r\n/g, '\n'));
if (!load) throw new Error('VacationWorldLoad not found in EaVacation.cs');
const back = /\n( +)static bool VacReturning\([^]*?\n\1\}\n/.exec(readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'EaVacation.cs'), 'utf8').replace(/\r\n/g, '\n'));
if (!back) throw new Error('VacReturning not found in EaVacation.cs');
const cut = join(out, 'VacationWorldLoad.cut.cs');
writeFileSync(cut, `using System.Reflection;\nstatic partial class Fixes\n{${load[0]}${back[0]}}\n`);
const exe = join(out, 'vacation-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'VacationTest.cs'), join(import.meta.dirname, 'WorldLoadTest.cs'), cut, join(ROOT, 'mods', 'ts3fixes', 'src', 'EaVacationCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
