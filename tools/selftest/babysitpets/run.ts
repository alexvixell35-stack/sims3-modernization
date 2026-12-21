// Offline self-check of babysitpets (mods/ts3fixes/src/BabysitPetsCore.cs, docs/2490): pets are neither parents nor
// children in the babysitter's checks; a household with no pet keeps EA's answers.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/babysitpets/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'babysitpets-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BabysitPetsTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BabysitPetsCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
