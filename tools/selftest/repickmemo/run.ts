// Offline self-check of repickmemo / rolerepush (mods/ts3fixes/src/RepickMemoCore.cs, docs/994): K fails in the window,
// target-change, player-order, build/buy and success drops, failure classification, bounded table.
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/repickmemo/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'repickmemo-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'RepickMemoTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'RepickMemoCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'FireReplanMemoCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
