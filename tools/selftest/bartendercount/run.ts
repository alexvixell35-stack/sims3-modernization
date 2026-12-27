// Offline self-check of bartendercount (mods/ts3fixes/src/BartenderCountCore.cs, docs/2581): an extra bartender is never assigned on EA's stale
// extra-bartender counts once the first bartender of the hire is gone.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/bartendercount/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'bartendercount-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BartenderCountTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BartenderCountCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
