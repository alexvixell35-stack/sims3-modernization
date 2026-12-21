// Offline self-check of djboohome (mods/ts3fixes/src/DjBooHomeCore.cs, docs/2582): a booing Sim with no home lot goes to EA's virtual
// home instead of a GoToLot to a null lot; a player's Sim may cancel the go-home.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/djboohome/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'djboohome-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'DjBooHomeTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'DjBooHomeCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
