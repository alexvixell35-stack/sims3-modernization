// Offline self-check of the game-independent rule of standwaitmutual
// (mods/ts3fixes/src/StandWaitMutualCore.cs, docs/12239). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/standwaitmutual/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'standwaitmutual-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'StandWaitMutualTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'StandWaitMutualCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
