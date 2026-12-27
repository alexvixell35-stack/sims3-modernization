// Offline self-check of the ssnfix1215 rules (mods/ts3fixes/src/SeasonsFix1215Core.cs): EA's own formulas as mutants.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/ssnfix1215/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'ssnfix1215-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SsnFix1215Test.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SeasonsFix1215Core.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
