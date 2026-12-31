// Offline self-check of the social availability fixes (mods/ts3fixes/src/SocialAvailCore.cs, docs/2032): the household
// gate, EA's grouping of the availability table and the pure rule of each fix, with EA's own rules as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/socialavail/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'socialavail-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SocialAvailTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SocialAvailCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
