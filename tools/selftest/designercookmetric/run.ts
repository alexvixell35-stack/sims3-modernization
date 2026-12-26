// Offline self-check of the Natural Cook renovation metric rule (mods/ts3fixes/src/DesignerCookMetricCore.cs): EA's points as the mutant.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/designercookmetric/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'designercookmetric-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'DesignerCookMetricTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'DesignerCookMetricCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
