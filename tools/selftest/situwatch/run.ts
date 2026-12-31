// Offline self-check of situwatch (mods/ts3fixes/src/SituWatchCore.cs, docs/964): a stuck situation state gets EA's next
// step only after two idle ticks in a row while it is still current, its key Sims are there and nothing it pushed is pending.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/situwatch/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'situwatch-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SituWatchTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SituWatchCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
