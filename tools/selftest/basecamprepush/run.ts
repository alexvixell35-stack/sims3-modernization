// Offline self-check of basecamprepush (mods/ts3fixes/src/BaseCampRepushCore.cs, docs/2583): at night a role Sim already on its way to the
// base camp keeps its trip instead of EA's cancel and re-push every role tick.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/basecamprepush/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'basecamprepush-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BaseCampRepushTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BaseCampRepushCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
