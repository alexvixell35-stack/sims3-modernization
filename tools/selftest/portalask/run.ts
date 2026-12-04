// Offline self-check of the game-independent rule of portalask (mods/ts3fixes/src/PortalAskCore.cs, docs/987 §2).
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/portalask/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'portalask-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'PortalAskTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PortalAskCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
