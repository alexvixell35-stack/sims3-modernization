// Offline self-check of the far child / beeper census rules (mods/ts3fixes/src/FarCbCensusCore.cs, docs/1041 §16). Windows (.NET Framework csc) or TS3_CSC.
//   node tools/selftest/farcbcensus/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farcbcensus-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarCbCensusTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FarCbCensusCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
