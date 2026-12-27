// Offline self-check of the game-independent rules of ReachAssist (reachuse2 / reachuse2hh and every caller of ReachAssist.TryResolve)
// (mods/ts3fixes/src/ReachAssistCore.cs, docs/626). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/reachassist/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'reachassist-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ReachAssistTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ReachAssistCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ReachUseCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'HhSharedCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BlockedUseCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
