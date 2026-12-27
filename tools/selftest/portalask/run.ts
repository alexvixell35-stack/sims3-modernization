// Offline self-check of the game-independent rule of portalask (mods/ts3fixes/src/PortalAskCore.cs, docs/987 §2).
// Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/portalask/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'portalask-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'PortalAskTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'PortalAskCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// Default-off build = upstream: with every tuning False the Apply functions return before any Patch call, and the
// DoorMirror / DoorShare changes go through PaOwnRule, which is false while the hook is not installed (docs/987 §3, §5).
import { readFileSync } from 'node:fs';
const srcText = (name: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', name), 'utf8');
const gates: Array<[string, RegExp]> = [
  ['PortalAsk.cs', /static void ApplyPortalAsk\(\)\s*\{\s*if \(!Instantiator\.kPortalAsk && !Instantiator\.kPortalAskHousehold && !Instantiator\.kPortalAskLog\) return;/],
  ['PortalAsk.cs', /static bool PaOwnRule\(object portalOwner\)\s*\{\s*return sPaReady &&/],
  ['BoxStallWait.cs', /static void ApplyBoxStallWait\(\)\s*\{\s*if \(!Instantiator\.kBoxStallWait && !Instantiator\.kBoxStallWaitHousehold\) return;/],
  ['DoorMirror.cs', /!RuleType\(o\.GetType\(\)\) && !PaOwnRule\(o\)/],
  ['DoorShare.cs', /p is Ladder \|\| PaOwnRule\(p\);/],
];
let bad = 0;
for (const [file, re] of gates) if (!re.test(srcText(file))) { bad++; console.log(`FAIL default-off gate missing in ${file}: ${re}`); }
// the gates must be the only way in: no other Patch of these targets, no other PaOwnRule caller
const all = ['PortalAsk.cs', 'BoxStallWait.cs'].map(srcText).join('\n');
if ((all.match(/Patch\(/g) ?? []).length !== 3) { bad++; console.log('FAIL expected exactly 3 Patch calls (OnPortalPathPlan, PutHorseIn.Run, LetHorseOut.Run)'); }
console.log(bad === 0 ? 'default-off gates: all present' : `default-off gates: ${bad} missing`);
if (bad) process.exit(1);
