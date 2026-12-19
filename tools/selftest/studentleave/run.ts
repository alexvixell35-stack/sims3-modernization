// Offline self-check of studentleave (mods/ts3fixes/src/StudentLeaveCore.cs, docs/2143): which students get an empty
// Coworkers list before EA's RemoveStudent, and the two switches.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/studentleave/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'studentleave-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'StudentLeaveTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'StudentLeaveCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
