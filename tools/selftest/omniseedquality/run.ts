// Offline self-check of the omni seed reward quality rule (mods/ts3fixes/src/OmniSeedQualityCore.cs): EA's pick as the mutant.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/omniseedquality/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'omniseedquality-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'OmniSeedQualityTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'OmniSeedQualityCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
