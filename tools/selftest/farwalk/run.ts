// Offline self-check of the game-independent rules of farwalk (F3) and farviewcars (F6)
// (mods/ts3fixes/src/FarWalkCore.cs, docs/handoff/farsim-liveness-design-1218.md). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/farwalk/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farwalk-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarWalkTest.cs'), src('FarWalkCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// game side, pinned by text: switches on by default, the frame is called, scope re-checked before every push, the stub does nothing
const fw = readFileSync(src('FarWalk.cs'), 'utf8').replace(/\s+/g, ' ');
const ins = readFileSync(src('Instantiator.cs'), 'utf8'), fx = readFileSync(src('Fixes.cs'), 'utf8');
const lv = readFileSync(src('Liveness.cs'), 'utf8').replace(/\s+/g, ' ');
assert.ok(/public static bool kFarWalk = true;/.test(ins) && /public static bool kFarViewCars = true;/.test(ins), 'both switches default ON');
assert.ok(fx.includes('case "farwalk": return Instantiator.kFarWalk;') && fx.includes('case "farviewcars": return Instantiator.kFarViewCars;'), 'switch map');
assert.ok(lv.includes('sLgFrame++; FwkFrame(now);'), 'LgFrame calls the frame before the G switches return');
assert.ok(fw.includes('if (DrHeld() || CameraController.IsMapViewModeEnabled()) return;'), 'no make while held (pause, save, travel) or in map view');
const at = [...fw.matchAll(/bool ok = FsvPush\(s, (lot|to)\);/g)].map(m => m.index!);
assert.equal(fw.split('FsvPush(').length - 1, 2, 'two push sites');
for (const i of at) assert.ok(fw.slice(Math.max(0, i - 200), i).includes('if (IsPlayerSim(s)) { sFwk.K[FarWalkCore.Player]++; return'), 'IsPlayerSim right before each push');
assert.equal(at.length, 2, 'both pushes found');
assert.ok(fw.includes('if (v == null || v.HasBeenDestroyed || !v.InWorld) continue;'), 'vehicle census skips cars out of the world');
assert.ok(/static string FvcNoSteer\(\) \{ sFwk\.K\[FarWalkCore\.CNoSteer\]\+\+; return "no-steer"; \}/.test(fw), 'no steer in a city: EA has no call to route a taxi (fact 3), it only counts');
assert.ok(fw.includes('return FarWalkCore.CityWorld(GameUtils.IsInstalled(ProductVersion.EP3), GameUtils.GetCurrentWorldType() == WorldType.Downtown);'), 'city check = the traffic manager\'s own (fact 3)');
assert.ok(fw.includes('string act = city ? FvcNoSteer() : FvcTransit(sFvrCentre);'), 'city: no steer; other worlds: transit');
assert.ok(!/\bnew (Car|Vehicle|LightweightTaxi)|CreateObject\(/.test(fw), 'no car is ever made');
assert.ok(fw.includes('UfPosUnseen(x, kUfSimRadiusM)') && fw.includes('EcMake(d, true, spot)'), 'walkers are made only at an unseen spot');
// EA's road search plans routes on the sim thread (12 s in one call, 2026-12-28): the road view asks none, every other
// mod-timer ask goes through FarRoadAsk, which holds after a slow call
const code = (f: string) => readFileSync(src(f), 'utf8').replace(/^\s*\/\/.*$/gm, '').replace(/\/\/[^\n"]*$/gm, '').replace(/\s+/g, ' ');
const method = (f: string, head: string) => { const s = code(f), i = s.indexOf(head); assert.ok(i >= 0, head); return s.slice(i, s.indexOf(' static ', i + head.length)); };
for (const [f, head] of [['FarWalk.cs', 'static bool FvcRoad('], ['FarSchoolBus.cs', 'static int FsbRoadHits(']])
  assert.ok(!/FindPlaceOnRoad|FarRoadAsk/.test(method(f, head)), head + ' asks no road search');
assert.ok(method('FarWalk.cs', 'static bool FvcRoad(').includes('int hits = FsbRoadHits(c);'), 'FvcRoad = the shared road view');
const direct = (f: string) => code(f).split('FindPlaceOnRoadOffScreen(').length - 1;
assert.equal(direct('FarWalk.cs'), 0, 'FarWalk: no planning road search');
assert.ok(method('FarWalk.cs', 'static bool FarRoadAsk(').includes('FindPlacesOnRoad(') && method('FarWalk.cs', 'static bool FarRoadAsk(').includes('if (FarWalkCore.RoadKeep(x.x, x.z, p.x, p.z, m) && UfPosUnseen(x, kUfSimRadiusM)) keep.Add(x);') && method('FarWalk.cs', 'static bool FarRoadAsk(').includes('finally { long end = CbNowUs(); if (start - sRoadWinUs >= 1000000 || start < sRoadWinUs) { sRoadWinUs = start; sRoadSpentUs = 0; } sRoadSpentUs += end - start; sRoadHoldUs = FarWalkCore.RoadHold(end - sRoadSpentUs, end, ref sRoadLenUs, sRoadHoldUs);'), 'hold set from the end of the call, also after a throw');
assert.equal(direct('FarSchoolBus.cs'), 0, 'FarSchoolBus: every ask, the test-only FsbAim too, goes through FarRoadAsk');
// only a spot the caller takes resets the hold length
for (const [f, take] of [['FarWalk.cs', 'if (found) { FarRoadTook(); return true; }'], ['FarSchoolBus.cs', ''], ['EventCrowd.cs', 'spot = x; FarRoadTook(); return true;'], ['VhomeFadeWalk.cs', 'spot = p; FarRoadTook(); return true;']])
  if (f === 'FarSchoolBus.cs') assert.equal(code(f).split('FarRoadTook();').length - 1, 2, f + ': the bus start and the aim take a spot');
  else assert.ok(code(f).includes(take), f + ': a taken spot is reported');
assert.ok(!/sFwkCursor = [^0]|sFsbCursor = [^0]/.test(code('FarWalk.cs') + code('FarSchoolBus.cs')) && !code('EventCrowd.cs').includes('spot = x; FarRoadTook(); e.Probe'), 'a cursor never steps back to a point: it may be unreachable');
assert.ok(code('FarWalk.cs').includes('int k = sFwkCursor++;'), 'FwkWhere moves on before the ask');
assert.ok(code('EventCrowd.cs').includes('if (FarRoadHeld()) break;') && code('EventCrowd.cs').includes('e.Probe = (n + 1) % kEcProbes;'), 'EcSpot: held skips no point, moves on before the ask');
assert.ok(code('FarWalk.cs').includes('sRoadHoldUs = sRoadLenUs = sRoadWinUs = sRoadSpentUs = 0;'), 'a new world resets the hold length');
assert.equal(direct('EventCrowd.cs'), 0, 'EcSpot asks through FarRoadAsk');
assert.ok(method('FarView.cs', 'static bool VwRoadAt(').includes('== TerrainType.WorldRoad && VwInView('), 'a road probe is a road tile in view');
assert.equal(direct('VhomeFadeWalk.cs'), 0, 'VfwRoadSpot asks through FarRoadAsk');
assert.ok(code('FarWalk.cs').includes('if (FarRoadHeld()) return; Lot lot;') && code('FarSchoolBus.cs').includes('if (FarRoadHeld()) return; sFsb.Tried(us);'), 'a held search uses up no try and counts no missing spot');
console.log('farwalk: source pins ok');
