// Offline self-check of the travel save hold (CloudedTravelHoldCore.cs run on model holds, CloudedTravelHold.cs and its call sites by text).
// The mutants are the `// mutant:` lines of both files (gate-check.ts --run-mutants). Windows (.NET Framework csc).
//   node tools/selftest/travelhold/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'travelhold-test.exe');
execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'TravelHoldTest.cs'), join(SRC, 'CloudedTravelHoldCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit', timeout: 20000 });

const rd = (f: string) => readFileSync(join(SRC, f), 'utf8').replace(/\r\n/g, '\n').replace(/^\/\/ mutant:.*\n/gm, '');
const th = rd('CloudedTravelHold.cs'), sb = rd('CloudedSaveBarrier.cs'), core = rd('CloudedSaveGuardCore.cs');
const shape: [string, boolean][] = [
  ['a stuck trip is EA\'s own cancel, before its boarding check', /if \(!ThWaitTry\("travel"\)\) return false;\n\s*SaveFreeze\("travel"\);[^]*?go = BoardOrig\(/.test(th)],
  ['a trip EA cancels thaws re-clouding', /finally \{ if \(!go\) SaveThaw\(\); \}/.test(th)],
  ['a refused town move stops and is no longer requested', /if \(!cancel \|\| saved\) \{ MoveOrig\(sim, info, saved\); return; \}\n\s*GameStates\.WorldMoveRequested = false;/.test(th)],
  ['a trip home goes only after a good hold', /go = ThHomeHold\(\); \}\n[^\n]*\n\s*if \(!go\) return;\n\s*SaveFreeze\("travel home"\);\n\s*ThHooks\.HomeOrig\(\);/.test(th) && /if \(ok\) return true;\n\s*SaveThaw\(\);/.test(th)],
  ['the last round of the trip home loads beside, and only that round', /sThLast = !CloudedTravelHoldCore\.HomeAgain\(round\);\n[^\n]*finally \{ sThLast = false; \}/.test(th) && /\(travel \|\| sSgMove \|\| sThLast\)\) left = SgLastTry/.test(rd('CloudedSaveGuard.cs'))],
  ['edit town is held before its state is set and stays open when stuck', /"EditWorld", new Type\[\]/.test(th) && /if \(!ThWaitTry\("edit other town"\)\) \{ ThEditStays\(\); return; \}/.test(th) && /h\.SetValue\(null, true\)/.test(th) && /m\.Invoke\(puck, new object\[\] \{ false \}\)/.test(th)],
  ['the dry run never commits', /const uint kThDry = 0xFFFFFFFE;/.test(th) && /delegate \{ return kThDry; \}/.test(th)],
  ['one hold is one save for "asked before", nothing carried', /sCarryRedo = true;[^]*?finally \{ sCarryRedo = false; SaveGate\.Leave\(token\); \}/.test(th)],
  ['the switch is read at the call', /static bool ThOn\(\) \{ return sThIn && Instantiator\.kCloudedTravelHold && /.test(th)],
  ['all hooks or none', (th.match(/ok = ok && Patch\(/g) ?? []).length === 4 && /sThIn = ok;/.test(th)],
  ['the town move save is refusable only while the move hook is in', /bool move = kind == CloudedSaveGuardCore\.kMove && ThOn\(\);\n\s*CloudedSaveGuardCore\.MoveCancels = move;/.test(sb) && /return Ignored\(travel, kind\) && \(travel \|\| !MoveCancels\);/.test(core)],
  ['a refused town move save stops the move', /sThMoveCancel = true; return 11;/.test(sb) && /sThMoveCancel = move && r != 0;/.test(sb) && /if \(move && !ThTry\(kind\)\)/.test(sb) && /sThMoveCancel = move;[^\n]*\n\s*try/.test(sb)],
  ['only the dry write counts as a good attempt, a throw as one without progress', /delegate \{ return kThDry; \}, out carried\) == kThDry; \}[^\n]*\n\s*catch \(Exception x\) \{ ThLog\([^\n]*return false; \}/.test(th)],
  ['a hold that throws is stuck', (th.match(/catch \(Exception x\) \{ ThLog\("STUCK "[^\n]*return false; \}/g) ?? []).length === 2 && /sThOk = ThTry\("travel"\);/.test(th)],
  ['a caller that cannot wait gets one attempt', /bool ok = !SbBusy\(\) && ThAttempt\(\);[^]{0,120}return ok;/.test(th)],
  ['a refused trip home can be asked for again', /static void ThHomeOff\(\) \{ TravelUtil\.PlayerMadeTravelRequest = false; \}/.test(th) && /finally \{ if \(!go\) ThHomeOff\(\); \}/.test(th)],
  ['the player is told when it waits and when it is given up', /if \(round == 1 \|\| wait < 0\) ThNotice\(\);/.test(th)],
  ['a throw never lets the trip home go with a lot out', /catch \(Exception x\) \{ ThHomeOff\(\); ThLog\("STUCK travel home threw "[^\n]*return; \}[^\n]*\n\s*HomeOrig\(\);/.test(th)],
  ['reset at world quit', /static void SbReset\(\) \{[^\n]*ThReset\(\);/.test(sb)],
  ['a lot without its saved scripts runs the hold (SgOutRefuse never refuses the hold for it) and is counted as left', /static bool ThWork\(\)\s*\{\s*return [^\n]*\|\| sSgNoScript\.Count > 0 \|\|/.test(th) && /static int ThLeft\(\) \{ try \{ return [^\n]*\+ sSgNoScript\.Count \+/.test(th)],
  ['no wall clock limit in the hold', !/kSaveRetry|>= ?\d{4,}/.test(th)],
];
const bad = shape.filter(s => !s[1]);
for (const [n] of bad) console.log(`FAIL shape: ${n}`);
if (bad.length) process.exit(1);
console.log(`travelhold source shape ok (${shape.length} checks)`);
