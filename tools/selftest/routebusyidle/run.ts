// Offline self-check of routebusyidle (mods/ts3fixes/src/RouteBusyIdleCore.cs, docs/657 §6): idlebusydefer / carpoolbusydefer decisions.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/routebusyidle/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'routebusyidle-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'RouteBusyIdleTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'RouteBusyIdleCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
