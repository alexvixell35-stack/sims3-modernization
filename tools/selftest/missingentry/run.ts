// Offline self-check of the game-independent rules of fvstandpick, missingkeyremove, emptylistguard and emptypickend
// (mods/ts3fixes/src/MissingEntryCore.cs, docs/929). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/missingentry/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'missingentry-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'MissingEntryTest.cs'), src('MissingEntryCore.cs'), src('EmptyPick2Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
