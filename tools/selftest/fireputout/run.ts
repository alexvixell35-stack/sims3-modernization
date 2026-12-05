// Offline self-check of fireputout's rules (mods/ts3fixes/src/FirePutOutCore.cs, docs/985). Windows (.NET Framework csc).
//   node tools/selftest/fireputout/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'fireputout-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FirePutOutTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FirePutOutCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
