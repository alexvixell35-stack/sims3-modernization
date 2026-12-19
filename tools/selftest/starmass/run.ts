// Offline self-check of the telescope star mass rule (mods/ts3fixes/src/StarMassCore.cs): EA's own formula as the mutant.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/starmass/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'starmass-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'StarMassTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'StarMassCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
