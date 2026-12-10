// Offline self-check of tendskip (mods/ts3fixes/src/TendSkipCore.cs, docs/895): scope with the hh gate,
// failures per Sim and run (bounded), skip of remembered objects only, forget on another run or a reached route, bounded
// table; tile keys and hour scope (rakeskip); tendclip's scope, ignorable objects, walk end and steps; choreclip's kinds,
// scope and end bounds; the 18 rule (an occupied lane end may be clipped, a door or privacy lock never).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/tendskip/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'tendskip-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'TendSkipTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'TendSkipCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'HhSharedCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'ReachUseCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
