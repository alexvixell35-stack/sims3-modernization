// Offline self-check of butlercookpath (mods/ts3fixes/src/ButlerCookPathCore.cs, docs/2493): a butler cooks by its own
// rules (hunger threshold, cooldown, adults); a leaving butler and the babysitter keep EA's static path.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/butlercookpath/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'butlercookpath-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ButlerCookPathTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ButlerCookPathCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
