// Offline self-check of fvgardenerlevel (mods/ts3fixes/src/FvGardenerLevelCore.cs, docs/2187): the gardener bonus array
// the fixed sale reads, and EA's clamp.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/fvgardenerlevel/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'fvgardenerlevel-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FvGardenerLevelTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FvGardenerLevelCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
