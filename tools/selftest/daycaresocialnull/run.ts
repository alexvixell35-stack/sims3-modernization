// Offline self-check of daycaresocialnull (mods/ts3fixes/src/DaycareSocialNullCore.cs, docs/2492): a daycare child with no Sim never makes
// EA's social-worker check throw; with every child present, EA's body runs.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/daycaresocialnull/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'daycaresocialnull-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'DaycareSocialNullTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'DaycareSocialNullCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
