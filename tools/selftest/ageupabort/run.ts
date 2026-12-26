// Offline self-check of the decision of ageupabort (mods/ts3fixes/src/AgeUpAbortCore.cs, issue #166 build 32): which exceptions
// from AgingState.PreInstantiateSim it counts and catches.
// Windows (.NET Framework csc).
//   node tools/selftest/ageupabort/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'ageupabort-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'AgeUpAbortTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'AgeUpAbortCore.cs'), join(ROOT, 'mods', 'ts3agent', 'src', 'plugin', 'AgeUpCheckCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PlayerScopeCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
// the hooks use the decisions the test covers
const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8');
if (!/ClearDeferred\(d\);\s+if \(cleared\) sAuDeferred\.SetValue\(st, false\)/.test(src('AgeUpAbort.cs'))) throw new Error('AgeUpAbort.cs: deferred flag not cleared on a catch');
// the cancel sits after the catch and needs EA's normal return: a throw or a caught abort never reaches it
if (!/PreOrig\(ref outfitKey\);\s+returned = true;\s+\}\s+catch/.test(src('AgeUpAbort.cs'))) throw new Error('AgeUpAbort.cs: returned not set right after EA returns');
if (!/\}\s+\/\/ outside EA's try[^\n]+\n\s+if \(returned && wasDeferred && AgeUpAbortCore\.CancelLeftover\([^\n]+AuCancelLeftover\(st, before\);/.test(src('AgeUpAbort.cs'))) throw new Error('AgeUpAbort.cs: leftover aging alarm not cancelled after the catch');
if (!/d != null && AgeUpAbortCore\.DropPartial\(failed, d\.CreatedSim != null\)\)\s+\{\s+outfits\.Clear\(\)/.test(src('EaFixes.cs'))) throw new Error('EaFixes.cs: partial outfits not dropped');
