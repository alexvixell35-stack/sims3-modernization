// docs/12392 package VH: the vehicle rule (core run, game side as source pins). Windows (.NET Framework csc).
//   node tools/selftest/othersims-vehicle/run.ts [--mutate]   (--mutate: each mutation must FAIL)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..'), out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const core = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedOtherSimsVehicleCore.cs'), 'utf8').replace(/\r\n/g, '\n');
const rules = (text: string, tag: string): boolean => {
  const c = join(out, `othersims-vehicle-core${tag}.cs`), exe = join(out, `othersims-vehicle-test${tag}.exe`), stdio = tag ? 'ignore' : 'inherit';
  writeFileSync(c, text);
  // outside the try: a mutant that does not compile is an error of this test, not a kill
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'VehicleTest.cs'), c], { stdio });
  try { execFileSync(exe, [], { stdio, timeout: 60000 }); return true; } catch { return false; } // selftest-pure-ok: a hang limit only
};
let bad = 0;
const check = (name: string, ok: boolean) => { if (!ok) { bad++; console.log('FAIL ' + name); } };
check('rules', rules(core, ''));
if (process.argv.includes('--mutate')) {
  // every test of the rule, taken out one at a time
  const conds = core.split('\n').filter(l => /^ +(if \((!mayTouch|kind|seen|pool|inside|rec\.|!routing|!allOut|step)\b|never-matches)/.test(l) && !/^ +if \(rec\.FirstSeen/.test(l));
  check('15 conditions: ' + conds.length, conds.length === 15);
  // a block's condition is turned off, not removed, so the mutant compiles
  for (const l of conds) check('SURVIVED without: ' + l.trim(), !rules(core.replace(l, /\)$/.test(l) ? l.replace('if (', 'if (now < 0 && ') : ''), '-m'));
  const swaps: [string, string][] = [
    ['if (s.Scope != kOtherSim)', 'if (s.Scope == kHouseholdSim)'], ['if (s.Seen) seen', 'if (false) seen'], ['s.Role != kNotInCar', 's.Role >= 0'],
    ['now - rec.KilledAt < killLimit', 'now - rec.KilledAt <= killLimit'], ['now - rec.FirstSeen < grace', 'now - rec.FirstSeen <= grace'], ['now - rec.FailedAt < retryMin', 'now - rec.FailedAt <= retryMin'],
    ['rec.FailedAt >= 0', 'rec.FailedAt > 0'], ['kind != kPolice && now', 'now'], ['rec.KilledAt = now', 'rec.KilledAt = -1'], ['rec.FailedAt = now', 'rec.FailedAt = -1'], ['rec.Logged = why;', ''],
    ['kind == kPolice && !policeRule', '!policeRule'], ['|| kind == kBike', ''], ['|| kind == kMotorcycle', ''], ['|| kind == kHoverTrain', ''], ['!oneByOneSafe ||', ''],
    ['kind <= kOther || kind > kBoat', 'kind == kOther'],
    ['sims[i].Role == kPassenger || sims[i].Role == kTeen', 'sims[i].Role == kPassenger'], ['sims[i].Role == kDriver || sims[i].Role == kOfficer', 'sims[i].Role == kDriver || sims[i].Role == kOfficer || sims[i].Role == kPoolDriver'],
    ['parentNull && routingParentNull && postureGone && simValid', 'routingParentNull && postureGone && simValid'], ['parentNull && routingParentNull && postureGone && simValid', 'parentNull && postureGone && simValid'],
    ['parentNull && routingParentNull && postureGone && simValid', 'parentNull && routingParentNull && simValid'], ['parentNull && routingParentNull && postureGone && simValid', 'parentNull && routingParentNull && postureGone'],
    ['kind == kOwnCar) return kPark', 'kind == kCar) return kPark'], ['kind == kPolice ? kExit', 'kind == kCar ? kExit']];
  for (const [a, b] of swaps) { check('swap text present: ' + a, core.includes(a)); check('SURVIVED: ' + a + ' => ' + b, !rules(core.replace(a, b), '-m')); }
  // passengers first: the two loops of Order, the other way round
  const loops = core.split('\n').filter(l => /^ +for \(int i = 0/.test(l));
  check('2 order loops', loops.length === 2);
  check('SURVIVED: driver first', !rules(core.replace(loops[0] + '\n' + loops[1], loops[1] + '\n' + loops[0]), '-m'));
  console.log(`othersims-vehicle mutations: ${conds.length + swaps.length + 1} tried`);
}
// the wiring, as source pins; with --mutate each pinned line taken out or changed must fail them
const src = (f: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', f), 'utf8').replace(/\r\n/g, '\n');
const wire = src('CloudedOtherSimsVehicle.cs'), pass = src('CloudedOtherSims.cs'), mover = src('CloudedOtherSimsMover.cs');
const has = (s: string, t: string) => s.includes(t), count = (s: string, t: string) => s.split(t).length - 1;
const pins: [string, (w: string) => boolean][] = [
  ['both household tests', w => has(w, 'return CqHousehold(s, out why) || IsPlayerSim(s);')],
  ['scope from them', w => has(w, 'o.Scope = ours ? OtherSimsVehicleCore.kHouseholdSim : OtherSimsVehicleCore.kOtherSim;') && has(w, 'OsVhAdd(w, s, role, OsVhOurs(s), !TownieUnseen(s, null));')],
  ['unknown owner is the household', w => has(w, 'if (owner == null || owner == Household.ActiveHousehold) OsVhAdd(w, null, OtherSimsVehicleCore.kNotInCar, true, false);')],
  ['not read holds', w => has(w, 'if (w == null) { why = "vehicle not read";') && has(w, 'catch (Exception) { return null; }')],
  ['officer before the pool driver test', w => has(w, ': s == officer ? OtherSimsVehicleCore.kOfficer') && w.indexOf(': s == officer ?') < w.indexOf('IsNpcDriver(s)')],
  ['getting in holds', w => has(w, 'if (w.Boarding && step != OtherSimsVehicleCore.kWait)')],
  ['push asks again', w => /static void OsVhPush[\s\S]{0,400}?OsVhLook\(v, null, null\);[\s\S]{0,200}?OsVhPlan\(/.test(w)],
  ['switch and hold list', w => has(w, 'if (!Instantiator.kCloudedOtherSims || OtherSimsCore.HeldBack(OtherSimsCore.kVehicle, Instantiator.kCloudedOtherSimsHold)) return;')],
  ['only KillRoute(false), scope before each', w => count(w, '.KillRoute(') === 2 && count(w, 'OsVhStillOthers(w)) v.RoutingComponent.KillRoute(false)') === 1 && count(w, 'OsVhStillOthers(w)) s.RoutingComponent.KillRoute(false)') === 1],
  ['kill noted before the calls', w => w.indexOf('OtherSimsVehicleCore.Killed(rec') > 0 && w.indexOf('OtherSimsVehicleCore.Killed(rec') < w.indexOf('.KillRoute(')],
  ['one GetOut, scope first', w => count(w, '.GetOut(') === 1 && /!OsVhStillOthers\(w\)\) \{ all = false; break; \}\s+v\.GetOut\(s\);/.test(w)],
  ['one Park, own car, after the get-outs, scope first', w => count(w, '.Park(') === 1 && has(w, 'if (step == OtherSimsVehicleCore.kPark)') && has(w, 'CarOwnable car = v as CarOwnable;') && has(w, 'OsVhStillOthers(w)) car.Park(null, w.Driver);')],
  ['police: household before the empty car', w => has(w, 'if (OsVhOurs(s)) { why') && has(w, 'if (OsVhOurs(officer)) { why') && w.indexOf('OsVhOurs(officer)') < w.indexOf('OsVhLook(car, officer, others)')],
  ['no wait of ours', w => !/Simulator\.Sleep|Simulator\.Yield|AddObject\(/.test(w)],
];
for (const [name, ok] of pins) check('pin: ' + name, ok(wire));
check('pin: push loop, one per vehicle', has(pass, 'else if (!pushed.Contains(v)) { pushed.Add(v); OsVhPush(v, lot); }'));
check('pin: records cleared', has(pass, 'sOsVhCars.Clear(); sOsVhDrivers.Clear(); sOsVhAsked.Clear();'));
check('pin: ride hold asks', has(mover, 'if (v != null) { a = OsVhAsk(v, s); return true; }'));
if (process.argv.includes('--mutate')) {
  const wired: [string, string][] = [
    [' || IsPlayerSim(s);', ';'], ['ours ? OtherSimsVehicleCore.kHouseholdSim', 'ours ? OtherSimsVehicleCore.kOtherSim'], ['owner == null || ', ''], ['catch (Exception) { return null; }', 'catch (Exception) { return new OsVhView(); }'],
    ['s == officer ? OtherSimsVehicleCore.kOfficer', 's == officer ? OtherSimsVehicleCore.kPoolDriver'], ['w.Boarding && step', 'false && step'], ['|| OtherSimsCore.HeldBack(OtherSimsCore.kVehicle, Instantiator.kCloudedOtherSimsHold)', ''],
    ['v.RoutingComponent.KillRoute(false)', 'v.RoutingComponent.KillRoute(true)'], ['OsVhStillOthers(w)) s.RoutingComponent', 'true) s.RoutingComponent'], ['OtherSimsVehicleCore.Killed(rec, OsVhNow());', ''],
    [' || !OsVhStillOthers(w)) { all', ') { all'], ['&& OsVhStillOthers(w)) car.Park', ') car.Park'], ['if (step == OtherSimsVehicleCore.kPark)', 'if (true)'], ['if (OsVhOurs(officer))', 'if (false)']];
  for (const [a, b] of wired) { check('swap text present: ' + a, wire.includes(a)); const m = wire.replace(a, b); check('SURVIVED: ' + a + ' => ' + b, pins.some(([, ok]) => !ok(m))); }
  console.log(`othersims-vehicle wiring mutations: ${wired.length} tried`);
}
console.log(bad ? `othersims-vehicle: ${bad} FAIL` : 'othersims-vehicle ok');
process.exit(bad ? 1 : 0);
