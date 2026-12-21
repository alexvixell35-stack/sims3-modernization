// Offline self-check of resortworkermotive (mods/ts3fixes/src/ResortWorkerMotiveCore.cs, docs/2584): a resort worker's WorkMotive is None after
// its shift (EA's Working.CleanUp sets the shift motive again).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/resortworkermotive/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'resortworkermotive-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ResortWorkerMotiveTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ResortWorkerMotiveCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
