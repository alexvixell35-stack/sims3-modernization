// Offline self-check of vhomefadewalk's rule and the spawn-probe labels (mods/ts3fixes/src/VhomeFadeWalkCore.cs, docs/783):
// only a seen townie off the lot after EA's go-home route failed walks off first; outcome texts of a resident's spot.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/vhomefadewalk/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'vhomefadewalk-test.exe');
const src = join(ROOT, 'mods', 'ts3fixes', 'src');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'VhomeFadeWalkTest.cs'), join(src, 'VhomeFadeWalkCore.cs')], { windowsHide: true, stdio: 'inherit' });
execFileSync(exe, [], { windowsHide: true, stdio: 'inherit' });
