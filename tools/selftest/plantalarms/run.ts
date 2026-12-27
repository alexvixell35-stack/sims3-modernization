// Offline self-check of the plant alarm repair (mods/ts3fixes/src/PlantAlarms.cs) with small fakes of the game's plants, lots
// and alarms. The mutants are marker lines in PlantAlarms.cs:
//   node tools/harness/run-mutants.ts mods/ts3fixes/src/PlantAlarms.cs --check "node tools/selftest/plantalarms/run.ts"
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/plantalarms/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'plantalarms-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'PlantAlarmsTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PlantAlarms.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
