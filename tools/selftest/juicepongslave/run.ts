// Offline self-check of juicepongslave (mods/ts3fixes/src/JuicePongSlaveCore.cs, docs/2144): when the master's Cleanup
// takes a stranded partner off the table's use list, and the switch.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/juicepongslave/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'juicepongslave-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'JuicePongSlaveTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'JuicePongSlaveCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
