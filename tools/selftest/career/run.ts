// Offline self-check of the game-independent rules of carpoolmisshh and sureshotkeep
// (mods/ts3fixes/src/CarpoolMissCore.cs, docs/962, docs/963). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/career/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'career-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CareerTest.cs'), src('CarpoolMissCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
