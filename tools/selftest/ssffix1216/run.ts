// Offline self-check of the ssffix1216 rules (mods/ts3fixes/src/SaveStaleFlag1216Core.cs): EA's own formulas as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/ssffix1216/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'ssffix1216-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'Test.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SaveStaleFlag1216Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
