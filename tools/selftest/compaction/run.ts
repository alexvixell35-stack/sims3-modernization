// Offline self-check of the Compaction rules (mods/ts3fixes/src/CompactionCore.cs, docs/204): scope, the offer's time
// estimate, nearest-object match, the native bit answers and the texts. Windows (.NET Framework csc).
//   node tools/selftest/compaction/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import assert from 'node:assert/strict';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'compaction-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CompactionTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CompactionCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });
// docs/204 §12: after a travel save an in-world reload opens CurrentGame.sims3 (the trip's world); only the main menu
// clears that (ResetSaveLocation), so Compaction must reload through it and nowhere else.
const cs = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'Compaction.cs'), 'utf8').replace(/\/\/.*$/gm, '');
assert.doesNotMatch(cs, /TransitionToGameStateReloadWorld/, 'Compaction: no in-world reload');
assert.match(cs, /if \(!sCpMenuHook\)\s*\{[^}]*CpFail\([^)]*\);\s*return;/, 'Compaction: no menu hook, no reload');
// a trip or town move the player asked for stops the offer and the reload behind the loading screen (CpTripAsked, both places)
assert.match(cs, /static bool CpTripAsked\(\) \{ return TravelUtil\.PlayerMadeTravelRequest \|\| GameStates\.WorldMoveRequested; \}/, 'Compaction: an asked trip or town move is seen');
assert.match(cs, /if \(CpTripAsked\(\)\) return "a trip asked for";/, 'Compaction: no offer over an asked trip');
assert.match(cs, /if \(CpTripAsked\(\)\) throw new InvalidOperationException\(/, 'Compaction: no reload over a trip asked behind the loading screen');
console.log('compaction: reload goes through the main menu');
