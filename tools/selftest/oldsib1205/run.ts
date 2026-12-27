// Offline self-check of the game-independent rules of gnomegrabwalk, snoopleak and oldsibhh
// (mods/ts3fixes/src/OldSib1205Core.cs, docs/986). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/sib1205/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'oldsib1205-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'OldSib1205Test.cs'), src('OldSib1205Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
