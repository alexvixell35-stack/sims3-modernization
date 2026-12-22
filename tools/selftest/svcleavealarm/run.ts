// Offline self-check of svcleavealarm (mods/ts3fixes/src/SvcLeaveAlarmCore.cs, docs/12100): which states skip a service
// work alarm, when the babysitter alarm is removed, and the switch.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/svcleavealarm/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'svcleavealarm-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SvcLeaveAlarmTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SvcLeaveAlarmCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
