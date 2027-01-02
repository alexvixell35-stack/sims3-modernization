// Offline self-check of the dating fixes (mods/ts3fixes/src/DatingFixCore.cs, docs/2050): the household gate and the pure
// rule of each fix, with EA's own behaviour as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/datingfix/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'datingfix-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'DatingFixTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'DatingFixCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
