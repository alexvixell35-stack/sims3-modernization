// Offline self-check of botltwdone (mods/ts3fixes/src/BotLtwDoneCore.cs, docs/2146): when a Plumbot's first lifetime
// wish is completed through EA's regular-wish branch.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/botltwdone/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'botltwdone-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BotLtwDoneTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BotLtwDoneCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
