// Offline self-check of the trait fixes (mods/ts3fixes/src/TraitScanCore.cs, docs/2027): the household gate and the
// pure rule of each fix, with EA's own behaviour as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/traitscan/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'traitscan-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'TraitScanTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'TraitScanCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
