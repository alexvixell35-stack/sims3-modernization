// Offline self-check of buffanimstale (mods/ts3fixes/src/BuffAnimStaleCore.cs, docs/2113): when a queued buff
// application animation drops its callbacks (buff removed before it ran, listed buffs only) and the household gate.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/buffanimstale/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'buffanimstale-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BuffAnimStaleTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BuffAnimStaleCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
