// Offline self-check of the cgwfix1215 rule (mods/ts3fixes/src/CarpoolGoing1215Core.cs).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/cgwfix1215/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cgwfix1215-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CgwFix1215Test.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CarpoolGoing1215Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
