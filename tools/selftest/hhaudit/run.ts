// Offline self-check of the sites whose household exemption was dropped (docs/289, mods/ts3fixes/src/HhAuditCore.cs):
// woohootywait, serviceshowalarm, exitcbsweep. Household-scope Sims take the fixed path; the guards that stay still hold.
// Windows (.NET Framework csc).
//   node tools/selftest/hhaudit/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
// QsrSaving needs the game DLLs, so its reads are checked in the source: dropping one fails here.
const qsr = /static string QsrSaving\(\)[\s\S]*?static object QsrField/.exec(readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'HiddenRoomSpawn.cs'), 'utf8'))?.[0] ?? '';
for (const read of ['SaveGameInProgress,', 'UIManager.TaskCount,', 'Passport.mForcedSaveFilename,', 'live.mForcedSaveFilename,', 'GetField("mUploadSim", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null) != null)'])
  if (!qsr.includes(read)) throw new Error(`hhaudit: FAIL QsrSaving no longer reads ${read}`);
const exe = join(out, 'hhaudit-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'HhAuditTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'HhAuditCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
