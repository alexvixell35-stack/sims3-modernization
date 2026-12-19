// Offline self-check of blogrelisten (mods/ts3fixes/src/BlogRelistenCore.cs, docs/2116): when a saved blog
// listener object is dropped so EA registers it again.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/blogrelisten/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'blogrelisten-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BlogRelistenTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BlogRelistenCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
