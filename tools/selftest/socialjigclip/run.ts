// Offline self-check of the socialjigclip rules (mods/ts3fixes/src/SocialJigClipCore.cs, docs/761): the case, scope,
// the jig area, the walk end and the step.
// Windows (.NET Framework csc); Linux with TS3_CSC set (csc-shim).
//   node tools/selftest/socialjigclip/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'socialjigclip-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'SocialJigClipTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'SocialJigClipCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'HhSharedCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
