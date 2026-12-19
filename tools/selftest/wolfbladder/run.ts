// Offline self-check of the werewolf Bladder / Fun decay rule (mods/ts3fixes/src/WolfBladderCore.cs): EA's dropped multiplier as the mutant.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/wolfbladder/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'wolfbladder-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'WolfBladderTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'WolfBladderCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
