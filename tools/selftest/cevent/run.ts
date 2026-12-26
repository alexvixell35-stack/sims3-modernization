// Offline self-check of the game-independent rules of ceventstale and schooloppkeep
// (mods/ts3fixes/src/CareerEventCore.cs, docs/969, docs/972). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/cevent/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cevent-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CEventTest.cs'), src('CareerEventCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
