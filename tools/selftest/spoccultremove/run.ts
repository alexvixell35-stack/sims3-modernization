// Offline self-check of spoccultremove (mods/ts3fixes/src/SpOccultRemoveCore.cs, docs/2107): the story "Decrease <occult>
// Population" prediction and the IsValid re-test.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/spoccultremove/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'spoccultremove-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SpOccultRemoveTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SpOccultRemoveCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
