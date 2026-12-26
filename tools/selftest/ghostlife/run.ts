// Offline self-check of ghostlife (mods/ts3fixes/src/GhostLifeCore.cs, docs/5801): when the NPC-ghost cap is lifted for a
// resurrection, when a ghost toddler's age-up is guarded, and when the Resurrect event is held back.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/ghostlife/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'ghostlife-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'GhostLifeTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'GhostLifeCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
