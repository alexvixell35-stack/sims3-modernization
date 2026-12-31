// Offline self-check of the game-independent rules of alarmteardown2 and alarmteardown2hh
// (mods/ts3fixes/src/AlarmSib1205Core.cs, docs/907). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/alarmsib1205/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'alarmsib1205-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'AlarmSib1205Test.cs'), src('AlarmSib1205Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
