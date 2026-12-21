// Offline self-check of sitterwrap (mods/ts3fixes/src/SitterWrapCore.cs, docs/2491): the hired sitter's leave timer
// after midnight is EA's minimum, not the next night's end time.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/sitterwrap/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'sitterwrap-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SitterWrapTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SitterWrapCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
