// Offline self-check of the buffgridtick fold / rebuild rule (mods/ts3fixes/src/BuffGridTickCore.cs, docs/1040): the shipped
// core runs against a fake scheduler and panel, in three rules (0 ours, 1 PR 1178, 2 v0.3.5).
// Windows (.NET Framework csc), or Linux with TS3_CSC (csc-shim).
//   node tools/selftest/buffgridtick/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'buffgridtick-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'BuffGridTickTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'BuffGridTickCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// The delegate test above cannot see which object calls the game's original (2026-12-19: `new BuffGridTickHook().ChangedOrig` read a missing this.mHudModel).
// The original must be called on the real hooked instance: ChangedHook keeps `this`, RebuildNow uses it.
// mutant: ["dummy hook object calls the original", "BuffGridTickHook self = sSelf; sOrigCalled = true; if (self != null && (sBgtInstance == null || ReferenceEquals(sBgtInstance.GetValue(null), self))) self.ChangedOrig((SimInfo)i);", "new BuffGridTickHook().ChangedOrig((SimInfo)i);"]
const src = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'BuffGridTick.cs'), 'utf8');
if (/new\s+BuffGridTickHook\s*\(\s*\)\s*\.\s*ChangedOrig/.test(src) || !/sSelf\s*=\s*this\s*;/.test(src) || !/self\.ChangedOrig\(/.test(src)) { console.error('buffgridtick: the original is not called on the real hooked instance'); process.exit(1); }
