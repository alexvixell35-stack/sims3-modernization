// Offline self-check of the game-independent rules of farschoolbus (F9 option A, ambient school bus)
// (mods/ts3fixes/src/FarSchoolBusCore.cs, docs/handoff/farsim-liveness-design-1218.md). Windows (.NET Framework csc), or TS3_CSC on Linux.
//   node tools/selftest/farschoolbus/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import assert from 'node:assert/strict';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'farschoolbus-test.exe');
const src = (name: string) => join(ROOT, 'mods', 'ts3fixes', 'src', name);
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'FarSchoolBusTest.cs'), src('FarSchoolBusCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// game side, pinned by text: on by default, called from the view frame, never while held, no hook on EA's carpool path,
// the save flush runs from FpSaveFlush (not the save hook body), scope checked on the driver, the bus placed only unseen
const sb = readFileSync(src('FarSchoolBus.cs'), 'utf8').replace(/\s+/g, ' ');
const fw = readFileSync(src('FarWalk.cs'), 'utf8').replace(/\s+/g, ' ');
const ins = readFileSync(src('Instantiator.cs'), 'utf8'), fx = readFileSync(src('Fixes.cs'), 'utf8');
const fp = readFileSync(src('FarSimPark.cs'), 'utf8'), ds = readFileSync(src('DisposeSpread.cs'), 'utf8');
const bf = readFileSync(join(ROOT, 'tools', 'setup', 'build-fixes.ts'), 'utf8');
assert.ok(/public static bool kFarSchoolBus = true;/.test(ins), 'farschoolbus is ON in code');
assert.ok(bf.includes('<kFarSchoolBus value="True" />'), 'TUNING_XML holds the switch');
assert.ok(fx.includes('case "farschoolbus": return Instantiator.kFarSchoolBus;'), 'switch map');
assert.ok(fw.includes('bus = FsbOn();') && fw.includes('FsbGuard(bus);') && fw.includes('if (bus) FsbTick(us);'), 'FwkFrame calls the bus');
assert.ok(fw.indexOf('if (DrHeld() || CameraController.IsMapViewModeEnabled()) return;') < fw.indexOf('if (bus) FsbTick(us);'), 'no bus while held (pause, save, travel) or in map view');
assert.ok(/static void FpSaveFlush\(\) \{ try \{ ScnSaveFlush\(\); \} catch \(Exception\) \{ \}[^\n]*try \{ FsbSaveFlush\(\); \} catch \(Exception\) \{ \}[^\n]*Ft4Flush\(true\);/.test(fp), 'the bus flush runs in FpSaveFlush before EA writes');
assert.ok(!ds.includes('FsbSaveFlush'), 'the save hook body stays as it is');
assert.ok(!/Patch\(/.test(sb), 'no hook: the household carpool path stays EA\'s');
assert.ok(!/\.(PickUpCarpool|TakeHomeCarpool)\s*=[^=]/.test(sb) && !/CarpoolManager\.(Schedule|Add|Remove)/.test(sb), 'carpool data is read, never written');
assert.ok(sb.includes('if (IsPlayerSim(drv)) { sFsb.K[SB.Player]++;'), 'the driver is checked for household scope before use');
assert.ok(sb.includes('if (drv != null && !drv.HasBeenDestroyed && !IsPlayerSim(drv))'), 'a household-scope Sim is never destroyed');
assert.ok(sb.includes('if (!UfPosUnseen(spot, kFsbBusRadiusM)) { sFsb.K[SB.NoSpot]++;') && sb.indexOf('if (!UfPosUnseen(spot, kFsbBusRadiusM))') < sb.indexOf('car.PlaceAt(spot, fwd, drv);'), 'placed only at an unseen spot, re-checked right before');
assert.equal(sb.split('.PlaceAt(').length - 1, 1, 'one placement site');
assert.ok(sb.includes('static bool FsbOn() { return ShortcutOn("farschoolbus") && sFs != null && FsoLive(); }'), 'switch needs the live far driver');
assert.ok(!/HouseholdToo/.test(sb), 'HouseholdToo is not read');
assert.ok(sb.includes('CbOut(x.L)'), 'a school whose lot is out is never a target (never paged in)');
// riders (handoff farsim-live-duet-1223): comments stripped first, the mutant markers hold the same texts
const bus = readFileSync(src('FarSchoolBus.cs'), 'utf8').replace(/^\s*\/\/.*$/gm, '').replace(/\s+/g, ' ');
const part = (head: string) => { const i = bus.indexOf(head); assert.ok(i > 0, head); return bus.slice(i, bus.indexOf(' static ', i + head.length)); };
const drop = part('static bool FsbDropObjects(FsbRun r)'), empty = part('static bool FsbEmpty(FsbRun r)'), end = part('static bool FsbDrop(FsbRun r, string why)');
const asks = drop.indexOf('try { if (!FsbEmpty(r)) return false; } catch (ResetException) { throw; } catch (Exception) { sFsb.K[SB.Errors]++; return false; }');
assert.ok(asks > 0 && asks < drop.indexOf('FsbDriverGone(drv);') && asks < drop.indexOf('car.Destroy();'), 'riders leave first; one left or unreadable = nothing destroyed');
assert.ok(empty.includes('foreach (Sim s in car.Passengers) if (s != null && !r.Riders.Contains(s)) r.Riders.Add(s);') && empty.includes('if (d != null && SB.DriverIsRider(d == r.Driver, IsPlayerSim(d)) && !r.Riders.Contains(d)) r.Riders.Add(d);'), 'riders: every passenger, a foreign or household-scope driver');
assert.ok(empty.includes('return SB.EmptyPass(r.Riders, s => SB.Aboard(new FsbRider(r, car, s)), s => FsbGetOut(r, car, s), s => FsbPlace(r, car, s), ref r.Fails);'), 'the tested rule empties the bus');
const out_ = part('static void FsbGetOut('), place = part('static bool FsbPlace('), spot = part('static bool FsbSpot(Sim s, Vector3 near, bool');
const rider = bus.slice(bus.indexOf('sealed class FsbRider'), bus.indexOf(' static bool FsbLotSpot('));
assert.ok(out_.includes('SB.LetOut(new FsbRider(r, car, s));') && place.includes('return SB.Place(new FsbRider(r, car, s));'), 'the tested rules run the exit and the placement');
assert.ok(rider.includes('public void GetOut() { car.GetOut(s, true); }'), "EA's own exit");
assert.ok(/OnWorldLoadFinishedEventHandler \+= delegate \{ try \{ FsbWorldLoaded\(\); \}/.test(readFileSync(src('FarSimShadow.cs'), 'utf8').replace(/\s+/g, ' ')), 'held-bus task starts at every load, before and without the farsim switches');
const tick = part('static void FsbHeldTick(long us)');
assert.ok(!/ShortcutOn|FsoLive|sFs\b/.test(tick) && tick.indexOf('if (held) return;') < tick.indexOf('FsbAdopt(us);') && tick.includes('FsbHoldsHousehold(sFsbRun)) FsbRide(sFsbRun, us);'), 'adopt and ride with no switch read, nothing while held');
assert.ok(bus.includes('sFsbRun = null; sFsbAdopt = true; sFsbBeatUs = 0;'), 'a world load forgets the record and looks again');
assert.ok(bus.includes('if (on || sFsbRun == null || DrHeld()) return;'), 'switch-off drop honours the pause check');
assert.ok(bus.includes('if (SB.ResetDue(car.HasBeenDestroyed, tries) && SB.Aboard(new FsbRider(r, car, s))) s.SetObjectToReset();') && bus.includes('if (SB.TellDue(tries) && !r.Told)'), 'a stranded Sim has an end: exit, reset, notice');
assert.equal(bus.split('.GetOut(s').length - 1, 2, 'two EA exit calls: a rider, and a held household Sim at the ride end');
assert.ok(bus.includes('if (!car.HasBeenDestroyed) car.GetOut(s, false);') && bus.includes('SB.HeldStep(aboard, r.Resume, r.Ended || late)') && bus.includes('if (FsbHoldsHousehold(r)) FsbKeepBus(a);'), 'held bus: the tested step, EA exit, release taken back');
assert.ok(rider.includes('public bool PooledDriver { get { return !CarGone && car.Driver == s && FsbPooled(s); } }') && rider.includes('car.ReleaseSimRef(s);'), 'pool driver named, seat reference released');
assert.ok(spot.includes('!CbOut(l)') && !rider.includes('IsPlayerSim'), 'never a clouded lot; a household Sim never gets here (FsbHeld)');
assert.ok(bus.includes('r.Fails = SB.kGetOutTries;') && bus.indexOf('r.Fails = SB.kGetOutTries;') < bus.indexOf('if (!FsbDrop(r, "save"))'), 'the save flush places at once');
assert.ok(bus.includes('if (r.Kept && !SB.RetryDue(r.Fails, r.TryUs, us)) return; if (a == SB.AGone)'), 'a kept bus backs off, also a destroyed one');
assert.ok(empty.includes('if (car == null) return true;') && !empty.includes('car.HasBeenDestroyed) return true'), 'a destroyed bus still places its riders');
assert.ok(!empty.includes('.Destroy()') && !rider.includes('.Destroy()'), 'letting riders out destroys nothing');
assert.ok(/if \(!FsbDropObjects\(r\)\) \{ sFsbRun = r; r\.Ended = true; .*return false; \} if \(sFsbRun == r\) sFsbRun = null;/.test(end), 'a kept bus keeps its record and is tried again');
assert.ok(bus.includes('if (!FsbHoldsHousehold(r)) { FsbDriverGone(r.Driver); return; }') && bus.includes('drv.InteractionQueue.OnReset(); // FsbDrive out of the file'), 'a kept bus is never saved with FsbDrive; a held one keeps its driver');
assert.ok(bus.includes('InWorld && FsbEmpty(r) && !r.Car.HasBeenDestroyed) r.Car.DriveOffscreenAndRelease('), 'EA drives an empty bus off');
const adopt = part('static void FsbAdopt(long us)');
assert.ok(adopt.includes('SB.Orphan(FsbEaBus(v), v.CreatedFromCarpoolManager, false, d == null, d != null && FsbPooled(d), hh, riders.Count)') && adopt.startsWith('static void FsbAdopt(long us) { if (!sFsbAdopt || sFsbRun != null) return;'), 'load pick-up: the tested rule, never while a bus is live');
assert.ok(adopt.includes('s.Posture.Container is CarBusSchool') && adopt.includes('r.Riders.AddRange(riders);'), 'load pick-up: a rider seated by posture only, also on a gone bus');
assert.ok(sb.includes('static bool FsbEaBus(CarpoolWithDriver v) { return v.GetType() == typeof(CarBusSchool) || v.GetType() == typeof(HoverCarBusSchool); }'), 'load pick-up: EA\'s bus classes only, no mod subclass');
assert.ok(!/Destroy\(|FsbEmpty|FsbPlace|GetOut/.test(adopt), 'no second emptying path');
assert.ok(sb.includes('sFsbModel = sFs; sFsbAdopt = true;') && bus.indexOf('FsbAdopt(us);') < bus.indexOf('bool eaCarpool = FsbEaCarpools();'), 'picked up after a load, before the carpool count');
assert.ok(end.indexOf('SB.OldWorld(FsbHere(r.Car), FsbHere(r.Driver), r.Riders, s => FsbHere(s))') > 0 && end.indexOf('SB.OldWorld(') < end.indexOf('FsbDropObjects(r)'), 'an old world record is forgotten before anything of it is touched');
const held = part('static bool FsbHeld('), known = part('static bool FsbHouseholdSim(');
assert.ok(held.includes('SB.Held(r.Riders, s => SB.Aboard(new FsbRider(r, car, s)), s => FsbHouseholdSim(s));') && held.includes('car.Passengers'), 'household Sims hold the bus, seats read again');
assert.ok(!known.includes('IsPlayerSim') && known.includes('Sim.ActiveActor') && known.includes('AllSimDescriptions') && known.includes('return false; }'), 'positively known only: unknown scope does not hold');
assert.ok(empty.indexOf('if (FsbHeld(r, car)) return false;') > 0 && empty.indexOf('if (FsbHeld(r, car)) return false;') < empty.indexOf('SB.EmptyPass('), 'nobody is moved while one is aboard');
assert.ok(drop.indexOf('if (car != null && FsbHeld(r, car)) return false;') > 0 && drop.indexOf('if (car != null && FsbHeld(r, car)) return false;') < drop.indexOf('car.Destroy();'), 'boarded between the check and the drop: still kept');
assert.equal(bus.split('FsbDropObjects(').length - 1, 2, 'one caller: FsbDrop');
assert.ok(drop.includes('catch (Exception) { sFsb.K[SB.Errors]++; return false; } // unreadable: not destroyed FsbDriverGone(drv);'), 'an unreadable bus is not destroyed');
console.log('farschoolbus: source pins ok');
