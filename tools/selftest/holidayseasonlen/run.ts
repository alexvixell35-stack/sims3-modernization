// Offline self-check of holidayseasonlen (mods/ts3fixes/src/HolidaySeasonLenCore.cs, docs/2586): a season length change neither schedules a second
// holiday after this season's ran nor cuts off the holiday in progress.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/holidayseasonlen/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'holidayseasonlen-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'HolidaySeasonLenTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'HolidaySeasonLenCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
