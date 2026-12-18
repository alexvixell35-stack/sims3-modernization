// Offline self-check of passportoccult (mods/ts3fixes/src/PassportOccultCore.cs, docs/2096): when the occult re-add
// at a Passport return is skipped.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/passportoccult/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'passportoccult-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'PassportOccultTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PassportOccultCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
