// Offline self-check of the autonomy and motive fixes (mods/ts3fixes/src/AutonomyFixCore.cs, docs/2034): the household
// gate and the pure rule of each of the four fixes, with EA's own behaviour as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/autonomyfix/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'autonomyfix-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'AutonomyFixTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'AutonomyFixCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
