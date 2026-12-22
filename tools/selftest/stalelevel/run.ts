// Offline self-check of stalelevellog's rules (mods/ts3fixes/src/StaleLevelCore.cs): which copy of a Sim's location is stale,
// how often a Sim gets a line, which build edit counts as near. Windows (.NET Framework csc) or TS3_CSC.
//   node tools/selftest/stalelevel/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'stalelevel-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'StaleLevelTest.cs'), join(SRC, 'StaleLevelCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
