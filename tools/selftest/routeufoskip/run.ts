// Offline self-check of routeufoskip (mods/ts3fixes/src/RouteUfoSkipCore.cs, docs/894): only the SetRouteOptions call shape is
// skipped, only with no CarUFO, household exempt; the CarUFO presence memo (count, startup, expiry, clock back).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/routeufoskip/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'routeufoskip-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'RouteUfoSkipTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'RouteUfoSkipCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
