// Offline self-check of trickoreggs (mods/ts3fixes/src/TrickOrEggsCore.cs, docs/2585): a trick-or-treat vandal whose age the egg throw's
// tuning refuses skips EA's egg roll and gets EA's other vandalism branch.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/trickoreggs/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'trickoreggs-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'TrickOrEggsTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'TrickOrEggsCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
