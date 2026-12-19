// Offline self-check of the deep fryer fritter rule (mods/ts3fixes/src/FryerFritterCore.cs, docs/2169).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/fryerfritter/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'fryerfritter-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FryerFritterTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FryerFritterCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
