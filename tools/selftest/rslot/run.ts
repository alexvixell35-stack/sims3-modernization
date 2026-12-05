// Offline self-check of the game-independent rules of rslotfull, rslotclaim and rslotnear
// (mods/ts3fixes/src/RouteSlotCore.cs, docs/981). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/rslot/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'rslot-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'RouteSlotTest.cs'), src('RouteSlotCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
