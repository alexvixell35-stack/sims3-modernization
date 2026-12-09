// Offline self-check of npcloopexit (mods/ts3fixes/src/NpcLoopExitCore.cs, docs/719): EA's 3 h NPC loop exit,
// the npcstallend diagnostic and the posturecastguard scope.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/npcloopexit/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'npcloopexit-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'NpcLoopExitTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'NpcLoopExitCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
