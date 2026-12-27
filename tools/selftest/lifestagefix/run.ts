// Offline self-check of the life-stage fixes (mods/ts3fixes/src/LifeStageFixCore.cs, docs/2037): the household gate
// and the pure rule of each fix, with EA's own code as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/lifestagefix/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'lifestagefix-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'LifeStageFixTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'LifeStageFixCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
