// Offline self-check of the reaction and behaviour fixes (mods/ts3fixes/src/ReactionsCore.cs, docs/2029): the household
// gate and the pure rule of six of the seven fixes (mournguard is one reference compare), with EA's own tests as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/reactions/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'reactions-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ReactionsTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ReactionsCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
