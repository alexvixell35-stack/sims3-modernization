// Offline self-check of modsubclass (mods/ts3fixes/src/ModSubclassCore.cs, docs/948 §2): a by-name check of a private EA
// interaction also matches a mod's subclass of it, never a non-EA base of the same name.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/modsubclass/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'modsubclass-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'ModSubclassTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ModSubclassCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
