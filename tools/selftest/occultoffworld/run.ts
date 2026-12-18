// Offline self-check of occultoffworld (mods/ts3fixes/src/OccultOffWorldCore.cs, docs/2094): when the off-world vampire and werewolf
// removal cleanup runs, and which favorite food is restored.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/occultoffworld/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'occultoffworld-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'OccultOffWorldTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'OccultOffWorldCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
