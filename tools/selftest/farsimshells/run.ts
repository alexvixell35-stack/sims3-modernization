// Behaviour tests of the shells that had no selftest (test audit docs/393 part B, gap 9): FarSimShadow, FarSimCorrect, BoatTrip,
// FieldTripAdult, UnseenVisitTrip, CloudedTimePortal, CloudedHolderCheck, CloudedSpawnerSweep. Their pure decisions live in a
// *Core.cs each (no behaviour change); ShellsTest.cs tests them per area (one define per area), then every core mutation listed
// below is compiled from a copy of its core and must FAIL. Source-shape checks pin the wiring of each shell to its core (the
// household / selected / unknown-scope inputs first), each with a source mutation it must catch.
// Windows (.NET Framework csc).
//   node tools/selftest/farsimshells/run.ts            tests + every mutation (prints killed/total)
//   node tools/selftest/farsimshells/run.ts --quick    tests + shape only
//   node tools/selftest/farsimshells/run.ts --area VISIT   one area's tests + its mutations (shape checks always run)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'utf8');

const AREAS: Record<string, string[]> = {
  SHADOW: ['FarSimShadowCore.cs', 'FarSimModel.cs'],
  CORRECT: ['FarSimCorrectCore.cs', 'FarSimModel.cs'],
  BOAT: ['BoatTripCore.cs'],
  FTA: ['FieldTripAdultCore.cs'],
  VISIT: ['UnseenVisitTripCore.cs', 'LotGameplayCore.cs'],
  PORTAL: ['CloudedTimePortalCore.cs'],
  HOLDER: ['CloudedHolderCheckCore.cs'],
  SWEEP: ['CloudedSpawnerSweepCore.cs'],
  TIMED: ['CatchupTimedCore.cs'],
};

// compile one area (one core optionally replaced by mutated text) and run it; true = all cases passed, false = the test's own FAIL;
// a compile error, start failure, crash or hang throws and is never a kill (tools/selftest/mutant.ts)
function run(area: string, tag: string, swap?: [string, string]): boolean {
  const files = AREAS[area].map((f) => {
    if (!swap || swap[0] !== f) return join(SRC, f);
    const p = join(out, `farsimshells-${tag}-${f}`);
    writeFileSync(p, swap[1], 'utf8');
    return p;
  });
  const exe = join(out, `farsimshells-${area}${tag ? '-' + tag : ''}.exe`);
  const quiet = !!swap;
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/define:${area}`, `/out:${exe}`,
    join(import.meta.dirname, 'ShellsTest.cs'), ...files], { stdio: quiet ? 'ignore' : 'inherit' });
  return testPasses(exe, quiet ? tag : '', 60000);
}

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
for (const a of Object.keys(AREAS)) if ((!process.argv.includes('--area') || process.argv.includes(a)) && !run(a, '')) fail(`area ${a}`);

// ---- source shape: each shell asks its core, with the household / selected / unknown-scope facts it had ----
type Shape = [string, string, string, [string, string]];   // name, file, text that must be present, source mutation it must catch
const SHAPES: Shape[] = [
  ['shadow: FsExcl asks the core', 'FarSimShadow.cs', 'int x = FarSimShadowCore.Excl(delegate(int f)', ['int x = FarSimShadowCore.Excl(delegate(int f)', 'int x = FM.XNone; FarSimShadowCore.Excl(delegate(int f)']],
  ['shadow: household fact', 'FarSimShadow.cs', 'case FarSimShadowCore.FInActive: return d.Household == act;', ['return d.Household == act;', 'return false;']],
  ['shadow: selected fact', 'FarSimShadow.cs', 'case FarSimShadowCore.FSelected: return s == PlumbBob.SelectedActor || s.IsSelectable;', ['return s == PlumbBob.SelectedActor || s.IsSelectable;', 'return s.IsSelectable;']],
  ['shadow: unknown scope from IsPlayerSim', 'FarSimShadow.cs', 'case FarSimShadowCore.FPlayer: return IsPlayerSim(s);', ['case FarSimShadowCore.FPlayer: return IsPlayerSim(s);', 'case FarSimShadowCore.FPlayer: return false;']],
  ['shadow: an error is unknown scope', 'FarSimShadow.cs', 'catch (Exception e) { sFsExclWhy = FsErrText(e); return FM.XUnknownScope; }', ['sFsExclWhy = FsErrText(e); return FM.XUnknownScope; }', 'sFsExclWhy = FsErrText(e); return FM.XNone; }']],
  ['shadow: a Sim not in the pass is unknown scope', 'FarSimShadow.cs', 'if (!sFsSims.TryGetValue(id, out s)) { sFsExclWhy = "notInPass"; return FM.XUnknownScope; }', ['sFsExclWhy = "notInPass"; return FM.XUnknownScope; }', 'sFsExclWhy = "notInPass"; return FM.XNone; }']],
  ['stand-down: the line sink is set before the start clamps', 'FarSimShadow.cs', 'sFs.M.OnStandDown = FsStoodLine;   // before FsoClamp and FsnStart', ['sFs.M.OnStandDown = FsStoodLine;', '']],
  ['stand-down: the Sim facts are read at the count', 'FarSimShadow.cs', 'sFs.M.OnHit = FsHitNote;', ['sFs.M.OnHit = FsHitNote;', '']],
  ['stand-down: head line reaches ts3native.log', 'FarSimShadow.cs', 'DiagLine(head); ShortcutLog(head);', ['DiagLine(head); ShortcutLog(head);', 'ShortcutLog(head);']],
  ['stand-down: one line per counted Sim, no line cap', 'FarSimShadow.cs', 'for (int i = 0; i < m.Hits.Count; i++) DiagLine(FarSimShadowCore.DownSim(m.Hits[i]));', ['for (int i = 0; i < m.Hits.Count; i++) DiagLine(FarSimShadowCore.DownSim(m.Hits[i]));', 'for (int i = 0; i < m.Hits.Count; i++) if (sFt4Lines++ < kFt4LogCap) DiagLine(FarSimShadowCore.DownSim(m.Hits[i]));']],
  ['stand-down: the clamp names itself', 'FarSimOwn.cs', 'sFs.StandDown(SimClock.CurrentTicks, "clamp");', ['sFs.StandDown(SimClock.CurrentTicks, "clamp");', 'sFs.StoodDown = true;']],
  ['stand-down: the NRaas rule writes the line', 'FarSimNraas.cs', 'FsStoodLine("nraas", Sims3.Gameplay.Utilities.SimClock.CurrentTicks);', ['FsStoodLine("nraas", Sims3.Gameplay.Utilities.SimClock.CurrentTicks);', '']],
  ['stand-down: a second claim names its Sim', 'FarSimOwn.cs', 'FsHit(FM.COwnerConflict, sFso.TwoOwnersId, FM.XNone, "secondClaim", "twoOwners");', ['FsHit(FM.COwnerConflict, sFso.TwoOwnersId,', 'FsHit(FM.COwnerConflict, 0,']],
  ['stand-down: a drift write names its Sim', 'FarSimLive.cs', 'sFs.N[FM.CDriftHousehold]++; FsHit(FM.CDriftHousehold, IsPlayerDesc(d) ? id : other,', ['sFs.N[FM.CDriftHousehold]++; FsHit(FM.CDriftHousehold, IsPlayerDesc(d) ? id : other,', 'sFs.N[FM.CDriftHousehold]++; FsHit(FM.CDriftHousehold, 0,']],
  ['hour line: stood from the machine', 'FarSimShadow.cs', 'DiagLine(FarSimShadowCore.HourLine(far, sFt4.Count, sFs.N[FM.CGoFar], sFt4.Demotes, sUhN[UhHeld], sFs.StoodDown));', ['sUhN[UhHeld], sFs.StoodDown));', 'sUhN[UhHeld], false));']],
  ['t4 demote: the record goes with the Sim', 'FarSimT4.cs', 's.Destroy(); sFsSims.Remove(id); FsOffHhLot(id); sFs.Gone(id);', ['s.Destroy(); sFsSims.Remove(id); FsOffHhLot(id); sFs.Gone(id);', 's.Destroy();']],
  ['t4 demote: refused for household, selected and unknown scope', 'FarSimT4.cs', 'f.Player = IsPlayerSim(s) || FM.ScopeExcl(excl);', ['f.Player = IsPlayerSim(s) || FM.ScopeExcl(excl);', 'f.Player = false;']],
  ['hour line: asked through the core', 'FarSimShadow.cs', 'if (FarSimShadowCore.HourDue(hour, taken, sFsFarSaid)) DiagLine(', ['if (FarSimShadowCore.HourDue(hour, taken, sFsFarSaid)) DiagLine(', 'if (hour) DiagLine(']],
  ['shadow: drift skips a player pair', 'FarSimShadow.cs', 'if (FarSimShadowCore.DriftSkip(IsPlayerSim(s), known, known && IsPlayerSim(os))) { sFsDriftSkipped++; continue; }', ['DriftSkip(IsPlayerSim(s), known,', 'DriftSkip(false, known,']],
  ['shadow: visit mark scope', 'FarSimShadow.cs', 'FarSimShadowCore.HomeArrival(FM.ScopeExcl(excl), pass,', ['HomeArrival(FM.ScopeExcl(excl), pass,', 'HomeArrival(false, pass,']],
  ['shadow: safe gate before the getters', 'FarSimShadow.cs', 'bool safe = FarSimShadowCore.SafeGate(FsoLive(), before, trigger, lc != null) && FsSafe(s) && !World.IsObjectOnScreen(s.ObjectId);', ['&& !World.IsObjectOnScreen(s.ObjectId);', ';']],
  ['shadow: scope poll promotes', 'FarSimShadow.cs', 'if (!FarSimShadowCore.Promote(r.State, x)) continue;', ['if (!FarSimShadowCore.Promote(r.State, x)) continue;', '']],
  ['correct: forced go-far never takes a player Sim', 'FarSimCorrect.cs', 'IsPlayerSim(s), s.SimInRabbitHolePosture, Fp.Parked(s.SimDescription.SimDescriptionId))) l.Add(s);', ['IsPlayerSim(s), s.SimInRabbitHolePosture', 'false, s.SimInRabbitHolePosture']],
  ['correct: household line', 'FarSimCorrect.cs', 'FarSimCorrectCore.HouseholdRefused(FscForce(s, now) != null, Fp.Parked(s.SimDescription.SimDescriptionId), sFso.Owned(s.SimDescription.SimDescriptionId))', ['HouseholdRefused(FscForce(s, now) != null,', 'HouseholdRefused(true,']],
  ['correct: whole counters', 'FarSimCorrect.cs', 'return FarSimCorrectCore.Whole(sFso.HalfBuilt, k[kFpC + 7], k[kFhs + 7], k[kFsl + 7], k[kFsl + 8], hh);', ['k[kFsl + 8], hh);', 'k[kFsl + 8], 0);']],
  ['boat: townie from IsPlayerSim', 'BoatTrip.cs', 'static bool BtTownie(Sim s) { return BoatTripCore.Townie(IsPlayerSim(s), s.Household != null); }', ['Townie(IsPlayerSim(s),', 'Townie(false,']],
  ['boat: placement scope', 'BoatTrip.cs', 'scope = BoatTripCore.Scope(BtTownie(sim), BoatTownie(boat));', ['Scope(BtTownie(sim), BoatTownie(boat))', 'Scope(BtTownie(sim), true)']],
  ['boat: driver scope', 'BoatTrip.cs', 'if (s != null) return BoatTripCore.Scope(BtTownie(s), BoatTownie(boat));', ['if (s != null) return BoatTripCore.Scope(BtTownie(s), BoatTownie(boat));', 'if (s != null) return true;']],
  ['boat: task Sim scope', 'BoatTrip.cs', 'if (s == null || !BoatTripCore.Scope(BtTownie(s), BoatTownie(boat))) { s = null; return false; }', ['if (s == null || !BoatTripCore.Scope(BtTownie(s), BoatTownie(boat)))', 'if (s == null)']],
  ['boat: sim follower scope', 'BoatTrip.cs', 'BoatTripCore.SimFollower(BtTownie(s), s.Posture is SittingInBoat,', ['SimFollower(BtTownie(s),', 'SimFollower(true,']],
  ['boat: step 1 household boat', 'BoatTrip.cs', 'if (BoatTripCore.Step1(other != null, other != null && BoatTownie(other)))', ['other != null && BoatTownie(other)))', 'other != null))']],
  ['boat: step 2 unseen', 'BoatTrip.cs', 'if (BoatTripCore.Step2(realLot, realLot ? UfWhy(sim) : -1))', ['realLot ? UfWhy(sim) : -1', '0']],
  ['boat: step 4 unseen', 'BoatTrip.cs', 'if (BoatTripCore.Step4(seated, drives, sunk, seated && drives && !sunk ? UfWhy(sim) : -1))', ['seated && drives && !sunk ? UfWhy(sim) : -1))', '0))']],
  ['boat: sweep household boat dropped', 'BoatTrip.cs', 'if (BoatTripCore.SweepDrop(gone, loose, loose && BoatTownie(b)))', ['loose && BoatTownie(b)))', 'loose))']],
  ['boat: sweep park townie', 'BoatTrip.cs', 'BoatTripCore.SweepPark(true, true, BtTownie(s), s.Inventory != null,', ['SweepPark(true, true, BtTownie(s),', 'SweepPark(true, true, true,']],
  ['fta: adult test is EA\'s plus unfit', 'FieldTripAdult.cs', 'if (!FieldTripAdultCore.Unfit(true, sim.IsHuman, sim.IsPerformingAService)) return true;', ['Unfit(true, sim.IsHuman', 'Unfit(false, sim.IsHuman']],
  ['fta: carpool reads the selected Sim', 'FieldTripAdult.cs', 'int k = FieldTripAdultCore.Carpool(true, sel != null, sel != null && sel.LotHome != null, any);', ['Carpool(true, sel != null,', 'Carpool(true, true,']],
  ['fta: adult needs IsNPC', 'FieldTripAdult.cs', 'FieldTripAdultCore.AdultOk(true, s.IsNPC,', ['AdultOk(true, s.IsNPC,', 'AdultOk(true, true,']],
  ['visit: walk tracked for NPCs only', 'UnseenVisitTrip.cs', 'if (!UnseenVisitTripCore.Track(walk, walk && IsPlayerSim(actor))) return null;', ['Track(walk, walk && IsPlayerSim(actor))', 'Track(walk, false)']],
  ['visit: car chance for unseen townies only', 'UnseenVisitTrip.cs', 'int cs = UnseenVisitTripCore.Car(car, far, far && TownieUnseen(actor, null));', ['far && TownieUnseen(actor, null)', 'far']],
  ['visit: seen fact', 'UnseenVisitTrip.cs', 'case UnseenVisitTripCore.FSeen: return !TownieUnseen(s, null);', ['case UnseenVisitTripCore.FSeen: return !TownieUnseen(s, null);', 'case UnseenVisitTripCore.FSeen: return false;']],
  ['visit: interrupt re-checks seen', 'UnseenVisitTrip.cs', '|| !VwfLotOk(sim, t.Lot) || !TownieUnseen(sim, null) || !FarFromViewers(t.Lot.Position)) return null;', ['|| !TownieUnseen(sim, null) ||', '||']],
  ['portal: arrival waits for the household home', 'CloudedTimePortal.cs', 'while (CloudedTimePortalCore.ArriveMore(CbIndex(home.LotId) >= 0, f, sCbFails.ContainsKey(home.LotId)))', ['sCbFails.ContainsKey(home.LotId)))', 'false))']],
  ['portal: re-cloud rows not replayed', 'CloudedTimePortal.cs', 'if (!CloudedTimePortalCore.Replay(CloudedCore.TimePortalLift, (flags & CloudedCore.kFlagPaged) != 0)) return;', ['(flags & CloudedCore.kFlagPaged) != 0)) return;', 'false)) return;']],
  ['holder: never the active household lot', 'CloudedHolderCheck.cs', 'lot != null && lot == Household.ActiveHouseholdLot)) continue;', ['lot != null && lot == Household.ActiveHouseholdLot)) continue;', 'false)) continue;']],
  ['sweep: party page-in only for a born home', 'CloudedSpawnerSweep.cs', 'home != null && CbIndex(home.LotId) >= 0)) return;', ['home != null && CbIndex(home.LotId) >= 0)) return;', 'home != null)) return;']],
  ['sweep: wildflower spring survives the drain end', 'CloudedSpawnerSweep.cs', 'WfSameSpring(ReferenceEquals(cur, spring), sWfLots != null && cur == null, started && isSpring && SeasonsManager.StartTime.Ticks == start);', ['sWfLots != null && cur == null, started', 'false, started']],
  ['timed: gift pile pages its host home in', 'CatchupTimed.cs', 'TlPage(p.Host != null ? p.Host.LotHome : null, "gift party home", 6162, SwOn(Instantiator.kCloudedNpcParty))', ['6162, SwOn(Instantiator.kCloudedNpcParty))', '6162, false)']],
  ['timed: every party type at its happening', 'CatchupTimed.cs', 'TlPage(p.Host != null ? p.Host.LotHome : null, "npc party happening", 6018, SwOn(Instantiator.kCloudedNpcParty))', ['6018, SwOn(Instantiator.kCloudedNpcParty))', '6018, false)']],
  ['timed: host hook covers every party type', 'CloudedSpawnerSweep.cs', 'NpcParty p = Parent; if (p != null) SwPartyPage(p.Host, "party host home");', ['if (p != null) SwPartyPage', 'if (p is NpcBonfireParty || p is NpcJuiceKeggerParty) SwPartyPage']],
  ['timed: protest lot pages in', 'CatchupTimed.cs', 'TlPage(Target, "protest lot", 6163, TlOn(Instantiator.kCloudedProtestPage))', ['6163, TlOn(Instantiator.kCloudedProtestPage))', '6163, false)']],
  ['timed: a household lot never pages', 'CatchupTimed.cs', 'if (TlHousehold(lot)) return;   // belt and braces', ['if (TlHousehold(lot)) return;', '']],
  ['timed: lights re-applied through the core', 'CatchupTimed.cs', 'bool re = CatchupTimedCore.LightsReapply(on, rec, eng, TlHousehold(lot));', ['LightsReapply(on, rec, eng, TlHousehold(lot))', 'LightsReapply(on, rec, eng, false)']],
  ['sweep: meteor draws loaded lots','CloudedSpawnerSweep.cs', 'delegate(Lot l) { return CloudedSpawnerSweepCore.MeteorLot(CbIndex(l.LotId) >= 0); }', ['MeteorLot(CbIndex(l.LotId) >= 0)', 'MeteorLot(false)']],
];
const src: Record<string, string> = {};
let shapeKilled = 0;
for (const [name, file, must, [a, b]] of SHAPES) {
  const s = src[file] ??= rd(file);
  const ok = (t: string) => t.includes(must);
  if (!ok(s)) { fail(`shape: ${name}`); continue; }
  if (s.split(a).length !== 2) { fail(`shape mutation anchor not unique or missing: ${name}`); continue; }
  if (ok(s.replace(a, b))) fail(`shape check does not catch its mutation: ${name}`); else shapeKilled++;
}

if (process.argv.includes('--quick') || process.env.TS3_MUTATE_QUICK) {   // TS3_MUTATE_QUICK: mutate-clouding.ts runs (a source mutant needs only the tests and shapes)
  if (bad) process.exit(1);
  console.log(`farsimshells ok (shape ${SHAPES.length})`);
  process.exit(0);
}

// ---- core mutations: [area, core file, name, exact text, replacement]; each must turn a case red ----
const MUTS: [string, string, string, string, string][] = [
  ['SHADOW', 'FarSimShadowCore.cs', 'excl: household = selected', 'FM.XUnknownScope, FM.XUnknownScope, FM.XHousehold, FM.XSelected', 'FM.XUnknownScope, FM.XUnknownScope, FM.XSelected, FM.XSelected'],
  ['SHADOW', 'FarSimShadowCore.cs', 'excl: selected lifted', 'FM.XHousehold, FM.XSelected, FM.XUnknownScope, FM.XPet', 'FM.XHousehold, FM.XNone, FM.XUnknownScope, FM.XPet'],
  ['SHADOW', 'FarSimShadowCore.cs', 'excl: unknown scope (IsPlayerSim) lifted', 'FM.XSelected, FM.XUnknownScope, FM.XPet', 'FM.XSelected, FM.XNone, FM.XPet'],
  ['SHADOW', 'FarSimShadowCore.cs', 'excl: gone lifted', '{ FM.XUnknownScope, FM.XUnknownScope, FM.XHousehold', '{ FM.XNone, FM.XUnknownScope, FM.XHousehold'],
  ['SHADOW', 'FarSimShadowCore.cs', 'excl: no autonomy = situation', 'FM.XService, FM.XUnknownScope, FM.XSituation', 'FM.XService, FM.XSituation, FM.XSituation'],
  ['SHADOW', 'FarSimShadowCore.cs', 'excl: last fact skipped', 'for (int f = 0; f < kFacts; f++) if (p(f)) return kExcl[f];', 'for (int f = 0; f < kFacts - 1; f++) if (p(f)) return kExcl[f];'],
  ['SHADOW', 'FarSimShadowCore.cs', 'excl: first fact skipped', 'for (int f = 0; f < kFacts; f++) if (p(f)) return kExcl[f];', 'for (int f = 1; f < kFacts; f++) if (p(f)) return kExcl[f];'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down head: caught reads the audit counter', '" hhCaught=" + n[FM.CHhCaughtInFar]', '" hhCaught=" + n[FM.CHouseholdInFar]'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down head: drift reads the owner counter', '" drift=" + n[FM.CDriftHousehold]', '" drift=" + n[FM.COwnerConflict]'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down head: owner reads the drift counter', '" ownerConflict=" + n[FM.COwnerConflict]', '" ownerConflict=" + n[FM.CDriftHousehold]'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down head: reason lost', '"farsim: stood down reason=" + reason', '"farsim: stood down reason=" + "audit"'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down head: cut count lost', '" more=" + cut;', '" more=" + 0;'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down sim: caught named as audit', 'h.Counter == FM.CHhCaughtInFar ? 1', 'h.Counter == FM.CHhCaughtInFar ? 0'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down sim: drift named as owner', 'h.Counter == FM.CDriftHousehold ? 2', 'h.Counter == FM.CDriftHousehold ? 3'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down sim: no record shown as Live', '? FM.kStateName[h.State] : "noRecord")', '? FM.kStateName[h.State] : "Live")'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down sim: scope answer lost', '? FM.kExclName[h.Excl] : "excl" + h.Excl)', '? FM.kExclName[0] : "excl" + h.Excl)'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down sim: via lost', '" via=" + h.Via + " tick="', '" via=" + " tick="'],
  ['SHADOW', 'FarSimShadowCore.cs', 'down sim: note lost', '(h.Note ?? "name=?")', '"name=?"'],
  ['SHADOW', 'FarSimShadowCore.cs', 'fact names: household and selected swapped', '"activeHousehold", "selected", "playerSim"', '"selected", "activeHousehold", "playerSim"'],
  ['SHADOW', 'FarSimShadowCore.cs', 'fact names: no autonomy named situation', '"service", "noAutonomy", "situation"', '"service", "situation", "situation"'],
  ['SHADOW', 'FarSimShadowCore.cs', 'hour due: only hourly', 'return hour || (taken > 0 && !said); }', 'return hour; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'hour due: every pass', 'return hour || (taken > 0 && !said); }', 'return hour || taken > 0; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'hour due: without a far Sim', 'return hour || (taken > 0 && !said); }', 'return hour || !said; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'hour line: stood always 0', '" stood=" + (stood ? 1 : 0)', '" stood=" + 0'],
  ['SHADOW', 'FarSimShadowCore.cs', 'hour line: held shows far', '" held=" + held', '" held=" + far'],
  ['SHADOW', 'FarSimShadowCore.cs', 'hour line: far shows go-fars', '"farsim: hour far=" + far', '"farsim: hour far=" + goFar'],
  ['SHADOW', 'FarSimShadowCore.cs', 'drift: self player ignored', 'return selfPlayer || !otherKnown || otherPlayer; }', 'return !otherKnown || otherPlayer; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'drift: other player ignored', 'return selfPlayer || !otherKnown || otherPlayer; }', 'return selfPlayer || !otherKnown; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'drift: unknown other computed', 'return selfPlayer || !otherKnown || otherPlayer; }', 'return selfPlayer || otherPlayer; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'drift day0 boundary', 'return day1 - day0 >= maxDays ?', 'return day1 - day0 > maxDays ?'],
  ['SHADOW', 'FarSimShadowCore.cs', 'drift day0 off by one', 'day1 - maxDays + 1 : day0;', 'day1 - maxDays : day0;'],
  ['SHADOW', 'FarSimShadowCore.cs', 'far: pending joins', 'return state >= FM.FarHome && state <= FM.VisitProposed; }', 'return state >= FM.GoFarPending && state <= FM.VisitProposed; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'far: pending live joins', 'return state >= FM.FarHome && state <= FM.VisitProposed; }', 'return state >= FM.FarHome && state <= FM.PendingLive; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'promote: live too', 'return state != FM.Live && state != FM.Excluded && FM.ScopeExcl(excl); }', 'return state != FM.Excluded && FM.ScopeExcl(excl); }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'promote: excluded too', 'return state != FM.Live && state != FM.Excluded && FM.ScopeExcl(excl); }', 'return state != FM.Live && FM.ScopeExcl(excl); }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'promote: any exclusion', 'return state != FM.Live && state != FM.Excluded && FM.ScopeExcl(excl); }', 'return state != FM.Live && state != FM.Excluded && excl != FM.XNone; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'parked: household lot parks', 'return inRabbitHole || (lotReal && !hhLot); }', 'return inRabbitHole || lotReal; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'parked: rabbit hole lost', 'return inRabbitHole || (lotReal && !hhLot); }', 'return lotReal && !hhLot; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'safe gate: live driver', 'return !ownLive && before == FM.GoFarPending && !trigger && hasLot; }', 'return before == FM.GoFarPending && !trigger && hasLot; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'safe gate: trigger', 'return !ownLive && before == FM.GoFarPending && !trigger && hasLot; }', 'return !ownLive && before == FM.GoFarPending && hasLot; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'safe gate: any state', 'return !ownLive && before == FM.GoFarPending && !trigger && hasLot; }', 'return !ownLive && !trigger && hasLot; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'safe gate: no lot', 'return !ownLive && before == FM.GoFarPending && !trigger && hasLot; }', 'return !ownLive && before == FM.GoFarPending && !trigger; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'safe point: routing', '&& !carried && !routing && !inRabbitHole;', '&& !carried && !inRabbitHole;'],
  ['SHADOW', 'FarSimShadowCore.cs', 'safe point: carried', '&& !carried && !routing && !inRabbitHole;', '&& !routing && !inRabbitHole;'],
  ['SHADOW', 'FarSimShadowCore.cs', 'safe point: rabbit hole', '&& !carried && !routing && !inRabbitHole;', '&& !carried && !routing;'],
  ['SHADOW', 'FarSimShadowCore.cs', 'safe point: running', 'return queueEmpty && !running && standing', 'return queueEmpty && standing'],
  ['SHADOW', 'FarSimShadowCore.cs', 'safe point: standing', 'return queueEmpty && !running && standing', 'return queueEmpty && !running'],
  ['SHADOW', 'FarSimShadowCore.cs', 'safe point: queue', 'return queueEmpty && !running && standing', 'return !running && standing'],
  ['SHADOW', 'FarSimShadowCore.cs', 'trigger: camera lot triggers', 'return (lotReal && !camLot && hhLot) || hhHome; }', 'return (lotReal && hhLot) || hhHome; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'trigger: home lost', 'return (lotReal && !camLot && hhLot) || hhHome; }', 'return lotReal && !camLot && hhLot; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'trigger: world lot', 'return (lotReal && !camLot && hhLot) || hhHome; }', 'return (!camLot && hhLot) || hhHome; }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'visit: scope counted', 'if (scope) return marked ? -1 : 0;', 'if (false) return marked ? -1 : 0;'],
  ['SHADOW', 'FarSimShadowCore.cs', 'visit: scope keeps the mark', 'if (scope) return marked ? -1 : 0;', 'if (scope) return 0;'],
  ['SHADOW', 'FarSimShadowCore.cs', 'visit: poll counts', 'if (!pass) return 0;', ''],
  ['SHADOW', 'FarSimShadowCore.cs', 'visit: double count', 'if (onHome) return marked ? 0 : 1;', 'if (onHome) return 1;'],
  ['SHADOW', 'FarSimShadowCore.cs', 'visit: mark kept on leave', 'return marked ? -1 : 0;\r\n        }', 'return 0;\r\n        }'],
  ['SHADOW', 'FarSimShadowCore.cs', 'wake: default hour', '(hasOcc ? wakeHours : 6f)', '(hasOcc ? wakeHours : 7f)'],
  ['SHADOW', 'FarSimShadowCore.cs', 'wake: upper bound', 'return m < 0 || m > 1439 ? 360 : m;', 'return m < 0 || m >= 1439 ? 360 : m;'],
  ['SHADOW', 'FarSimShadowCore.cs', 'wake: lower bound', 'return m < 0 || m > 1439 ? 360 : m;', 'return m > 1439 ? 360 : m;'],
  ['SHADOW', 'FarSimShadowCore.cs', 'dist: no clamp', 'return cm > 2000000000.0 ? 2000000000 : (int)cm;', 'return (int)cm;'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'candidate: player taken', 'return alive && human && inWorld && !player && !inRabbitHole && !parked;', 'return alive && human && inWorld && !inRabbitHole && !parked;'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'candidate: gone taken', 'return alive && human && inWorld && !player && !inRabbitHole && !parked;', 'return human && inWorld && !player && !inRabbitHole && !parked;'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'candidate: pet taken', 'return alive && human && inWorld && !player && !inRabbitHole && !parked;', 'return alive && inWorld && !player && !inRabbitHole && !parked;'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'candidate: off world', 'return alive && human && inWorld && !player && !inRabbitHole && !parked;', 'return alive && human && !player && !inRabbitHole && !parked;'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'candidate: rabbit hole', 'return alive && human && inWorld && !player && !inRabbitHole && !parked;', 'return alive && human && inWorld && !player && !parked;'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'candidate: parked', 'return alive && human && inWorld && !player && !inRabbitHole && !parked;', 'return alive && human && inWorld && !player && !inRabbitHole;'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'key: T1 cut', 'return cut > 0 && !no.StartsWith("T1") && !no.StartsWith("no live")', 'return cut > 0 && !no.StartsWith("no live")'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'key: no record cut', 'return cut > 0 && !no.StartsWith("T1") && !no.StartsWith("no live")', 'return cut > 0 && !no.StartsWith("T1")'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'key: paren at 0 cut', 'return cut > 0 && !no.StartsWith("T1")', 'return cut >= 0 && !no.StartsWith("T1")'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'whole: half built', 'return halfBuilt == 0 && c5177 == 0', 'return c5177 == 0'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'whole: 5177', 'return halfBuilt == 0 && c5177 == 0', 'return halfBuilt == 0'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'whole: 5207', '&& c5207 == 0 &&', '&&'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'whole: 5218', '&& c5218 == 0 &&', '&&'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'whole: 5219', '&& c5219 == 0 &&', '&&'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'whole: household counters', '&& household == 0;', ';'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'household: one taken passes', 'return all > 0 && refused == all && whole; }', 'return all > 0 && refused > 0 && whole; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'household: none seen passes', 'return all > 0 && refused == all && whole; }', 'return refused == all && whole; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'household: counters ignored', 'return all > 0 && refused == all && whole; }', 'return all > 0 && refused == all; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'household: parked counts as refused', 'return forceRefused && !parked && !owned; }', 'return forceRefused && !owned; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'household: owned counts as refused', 'return forceRefused && !parked && !owned; }', 'return forceRefused && !parked; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'household: taken counts as refused', 'return forceRefused && !parked && !owned; }', 'return !parked && !owned; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'reload: parked', 'return parked == 0 && owned == 0', 'return owned == 0'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'reload: owned', 'return parked == 0 && owned == 0', 'return parked == 0'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'reload: far', '&& !far && halfBuilt == 0; }', '&& halfBuilt == 0; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'reload: half built', '&& !far && halfBuilt == 0; }', '&& !far; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'far record: live', 'return state >= FarSimModel.GoFarPending && state <= FarSimModel.PendingLive; }', 'return state >= FarSimModel.Live && state <= FarSimModel.PendingLive; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'far record: excluded', 'return state >= FarSimModel.GoFarPending && state <= FarSimModel.PendingLive; }', 'return state >= FarSimModel.GoFarPending && state <= FarSimModel.Excluded; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'timer: unfired', 'return fire >= 0 && !parkedAtFire', 'return !parkedAtFire'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'timer: fired at 0', 'return fire >= 0 && !parkedAtFire', 'return fire > 0 && !parkedAtFire'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'timer: parked at fire', 'return fire >= 0 && !parkedAtFire', 'return fire >= 0'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'timer: late boundary', 'fire - due <= lateTicks', 'fire - due < lateTicks'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'timer: counter', '&& count > baseCount;\r\n', ';\r\n'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'story: wake', 'return wakes > baseCount && ownerConflict == 0', 'return wakes >= baseCount && ownerConflict == 0'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'story: owner conflict', 'return wakes > baseCount && ownerConflict == 0 && errors == 0; }', 'return wakes > baseCount && errors == 0; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'story: errors', 'return wakes > baseCount && ownerConflict == 0 && errors == 0; }', 'return wakes > baseCount && ownerConflict == 0; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'travel: flush', 'return count > baseCount && parkedAfterFlush == 0; }', 'return parkedAfterFlush == 0; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'travel: parked after', 'return count > baseCount && parkedAfterFlush == 0; }', 'return count > baseCount; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'save: flush', 'return flushes > 0 && parkedAtSave == 0 && whole; }', 'return parkedAtSave == 0 && whole; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'save: parked', 'return flushes > 0 && parkedAtSave == 0 && whole; }', 'return flushes > 0 && whole; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'save: counters', 'return flushes > 0 && parkedAtSave == 0 && whole; }', 'return flushes > 0 && parkedAtSave == 0; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'verdict: left ignored', 'return ok && left && whole; }', 'return ok && whole; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'verdict: whole ignored', 'return ok && left && whole; }', 'return ok && left; }'],
  ['CORRECT', 'FarSimCorrectCore.cs', 'verdict: ok ignored', 'return ok && left && whole; }', 'return left && whole; }'],
  ['BOAT', 'BoatTripCore.cs', 'townie: player lifted', 'return !player && hasHousehold; }', 'return hasHousehold; }'],
  ['BOAT', 'BoatTripCore.cs', 'townie: no household taken', 'return !player && hasHousehold; }', 'return !player; }'],
  ['BOAT', 'BoatTripCore.cs', 'scope: boat ignored', 'return simTownie && boatTownie; }', 'return simTownie; }'],
  ['BOAT', 'BoatTripCore.cs', 'scope: sim ignored', 'return simTownie && boatTownie; }', 'return boatTownie; }'],
  ['BOAT', 'BoatTripCore.cs', 'follower: household', 'return townie && !seatedInBoat && planningAsBoat; }', 'return !seatedInBoat && planningAsBoat; }'],
  ['BOAT', 'BoatTripCore.cs', 'follower: seated', 'return townie && !seatedInBoat && planningAsBoat; }', 'return townie && planningAsBoat; }'],
  ['BOAT', 'BoatTripCore.cs', 'follower: not boat planning', 'return townie && !seatedInBoat && planningAsBoat; }', 'return townie && !seatedInBoat; }'],
  ['BOAT', 'BoatTripCore.cs', 'plan: retry handled', 'return (kind & 1) != 0 || succeeded', 'return succeeded'],
  ['BOAT', 'BoatTripCore.cs', 'plan: success handled', '|| succeeded || distanceTotal > 0f; }', '|| distanceTotal > 0f; }'],
  ['BOAT', 'BoatTripCore.cs', 'plan: partial handled', '|| succeeded || distanceTotal > 0f; }', '|| succeeded; }'],
  ['BOAT', 'BoatTripCore.cs', 'plan: zero distance passes', '|| distanceTotal > 0f; }', '|| distanceTotal >= 0f; }'],
  ['BOAT', 'BoatTripCore.cs', 'spot: lot water', 'return lotWater || boatNear; }', 'return boatNear; }'],
  ['BOAT', 'BoatTripCore.cs', 'spot: boat near', 'return lotWater || boatNear; }', 'return lotWater; }'],
  ['BOAT', 'BoatTripCore.cs', 'step1: household boat ignored', 'return blockerBoat && blockerTownie; }', 'return blockerBoat; }'],
  ['BOAT', 'BoatTripCore.cs', 'step2: seen jumps', 'return realLot && ufWhy == 0; }', 'return realLot; }'],
  ['BOAT', 'BoatTripCore.cs', 'step2: open water', 'return realLot && ufWhy == 0; }', 'return ufWhy == 0; }'],
  ['BOAT', 'BoatTripCore.cs', 'step4: seen ashore', 'return seated && isDriver && !boatGone && ufWhy == 0; }', 'return seated && isDriver && !boatGone; }'],
  ['BOAT', 'BoatTripCore.cs', 'step4: not seated', 'return seated && isDriver && !boatGone && ufWhy == 0; }', 'return isDriver && !boatGone && ufWhy == 0; }'],
  ['BOAT', 'BoatTripCore.cs', 'step4: not driver', 'return seated && isDriver && !boatGone && ufWhy == 0; }', 'return seated && !boatGone && ufWhy == 0; }'],
  ['BOAT', 'BoatTripCore.cs', 'step4: boat gone', 'return seated && isDriver && !boatGone && ufWhy == 0; }', 'return seated && isDriver && ufWhy == 0; }'],
  ['BOAT', 'BoatTripCore.cs', 'sweep: household boat kept', 'return gone || !loose || !boatTownie; }', 'return gone || !loose; }'],
  ['BOAT', 'BoatTripCore.cs', 'sweep: moored kept', 'return gone || !loose || !boatTownie; }', 'return gone || !boatTownie; }'],
  ['BOAT', 'BoatTripCore.cs', 'sweep: gone kept', 'return gone || !loose || !boatTownie; }', 'return !loose || !boatTownie; }'],
  ['BOAT', 'BoatTripCore.cs', 'busy: other', 'return other || driver ||', 'return driver ||'],
  ['BOAT', 'BoatTripCore.cs', 'busy: driver', 'return other || driver ||', 'return other ||'],
  ['BOAT', 'BoatTripCore.cs', 'busy: getting in', '|| gettingIn || driverInWater ||', '|| driverInWater ||'],
  ['BOAT', 'BoatTripCore.cs', 'busy: driver in water', '|| gettingIn || driverInWater ||', '|| gettingIn ||'],
  ['BOAT', 'BoatTripCore.cs', 'busy: passengers', '|| passengersInWater || routing;', '|| routing;'],
  ['BOAT', 'BoatTripCore.cs', 'busy: routing', '|| passengersInWater || routing;', '|| passengersInWater;'],
  ['BOAT', 'BoatTripCore.cs', 'park: household Sim', 'return ownable && simAlive && simTownie && inventory', 'return ownable && simAlive && inventory'],
  ['BOAT', 'BoatTripCore.cs', 'park: Sim gone', 'return ownable && simAlive && simTownie && inventory', 'return ownable && simTownie && inventory'],
  ['BOAT', 'BoatTripCore.cs', 'park: not ownable', 'return ownable && simAlive && simTownie && inventory', 'return simAlive && simTownie && inventory'],
  ['BOAT', 'BoatTripCore.cs', 'park: no inventory', 'simTownie && inventory && (generated || homeBoat);', 'simTownie && (generated || homeBoat);'],
  ['BOAT', 'BoatTripCore.cs', 'park: any boat', 'simTownie && inventory && (generated || homeBoat);', 'simTownie && inventory;'],
  ['BOAT', 'BoatTripCore.cs', 'park: home boat only', 'simTownie && inventory && (generated || homeBoat);', 'simTownie && inventory && homeBoat;'],
  ['BOAT', 'BoatTripCore.cs', 'park: generated only', 'simTownie && inventory && (generated || homeBoat);', 'simTownie && inventory && generated;'],
  ['FTA', 'FieldTripAdultCore.cs', 'unfit: switch ignored', 'return on && (!isHuman || performingService);', 'return !isHuman || performingService;'],
  ['FTA', 'FieldTripAdultCore.cs', 'unfit: pet fit', 'return on && (!isHuman || performingService);', 'return on && performingService;'],
  ['FTA', 'FieldTripAdultCore.cs', 'unfit: service fit', 'return on && (!isHuman || performingService);', 'return on && !isHuman;'],
  ['FTA', 'FieldTripAdultCore.cs', 'adult: household (non-NPC) picked', 'return isNpc && !teenOrBelow && !atWork', 'return !teenOrBelow && !atWork'],
  ['FTA', 'FieldTripAdultCore.cs', 'adult: teen', 'return isNpc && !teenOrBelow && !atWork', 'return isNpc && !atWork'],
  ['FTA', 'FieldTripAdultCore.cs', 'adult: at work', 'return isNpc && !teenOrBelow && !atWork && !failedBefore', 'return isNpc && !teenOrBelow && !failedBefore'],
  ['FTA', 'FieldTripAdultCore.cs', 'adult: failed', '&& !atWork && !failedBefore && !Unfit', '&& !atWork && !Unfit'],
  ['FTA', 'FieldTripAdultCore.cs', 'adult: unfit ignored', '&& !failedBefore && !Unfit(on, isHuman, performingService);', '&& !failedBefore;'],
  ['FTA', 'FieldTripAdultCore.cs', 'educator: household (non-NPC) picked', 'return isNpc && !teenOrBelow && !failedBefore && atWork && isEducator;', 'return !teenOrBelow && !failedBefore && atWork && isEducator;'],
  ['FTA', 'FieldTripAdultCore.cs', 'educator: teen', 'return isNpc && !teenOrBelow && !failedBefore && atWork && isEducator;', 'return isNpc && !failedBefore && atWork && isEducator;'],
  ['FTA', 'FieldTripAdultCore.cs', 'educator: failed', 'return isNpc && !teenOrBelow && !failedBefore && atWork && isEducator;', 'return isNpc && !teenOrBelow && atWork && isEducator;'],
  ['FTA', 'FieldTripAdultCore.cs', 'educator: off work', 'return isNpc && !teenOrBelow && !failedBefore && atWork && isEducator;', 'return isNpc && !teenOrBelow && !failedBefore && isEducator;'],
  ['FTA', 'FieldTripAdultCore.cs', 'educator: any job', 'return isNpc && !teenOrBelow && !failedBefore && atWork && isEducator;', 'return isNpc && !teenOrBelow && !failedBefore && atWork;'],
  ['FTA', 'FieldTripAdultCore.cs', 'no chaperone: off', 'return on && educators == 0 && adults == 0;', 'return educators == 0 && adults == 0;'],
  ['FTA', 'FieldTripAdultCore.cs', 'no chaperone: educator', 'return on && educators == 0 && adults == 0;', 'return on && adults == 0;'],
  ['FTA', 'FieldTripAdultCore.cs', 'no chaperone: adult', 'return on && educators == 0 && adults == 0;', 'return on && educators == 0;'],
  ['FTA', 'FieldTripAdultCore.cs', 'carpool: selected Sim skipped', 'if (!on || (hasSelected && selectedHasHome)) return 0;', 'if (!on) return 0;'],
  ['FTA', 'FieldTripAdultCore.cs', 'carpool: off acts', 'if (!on || (hasSelected && selectedHasHome)) return 0;', 'if (hasSelected && selectedHasHome) return 0;'],
  ['FTA', 'FieldTripAdultCore.cs', 'carpool: homeless selected = EA', 'if (!on || (hasSelected && selectedHasHome)) return 0;', 'if (!on || hasSelected) return 0;'],
  ['FTA', 'FieldTripAdultCore.cs', 'carpool: never waits', 'return !hasSelected && selectableParticipantWithHome ? 1 : 2;', 'return 2;'],
  ['FTA', 'FieldTripAdultCore.cs', 'carpool: homeless selected waits', 'return !hasSelected && selectableParticipantWithHome ? 1 : 2;', 'return selectableParticipantWithHome ? 1 : 2;'],
  ['FTA', 'FieldTripAdultCore.cs', 'verdict: control ignored', 'return control ? "UNEXPECTED" : !on', 'return !on'],
  ['FTA', 'FieldTripAdultCore.cs', 'verdict: off partly fixed is broken', '(hang || unfit || carpool ? "UNEXPECTED" : "BROKEN")', '(hang && unfit && carpool ? "UNEXPECTED" : "BROKEN")'],
  ['FTA', 'FieldTripAdultCore.cs', 'verdict: on partly fixed is fixed', '(hang && unfit && carpool ? "FIXED" : "UNEXPECTED")', '(hang || unfit || carpool ? "FIXED" : "UNEXPECTED")'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'considered: world lot', 'return hasActor && hasTarget && !worldLot && !onTarget; }', 'return hasActor && hasTarget && !onTarget; }'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'considered: there already', 'return hasActor && hasTarget && !worldLot && !onTarget; }', 'return hasActor && hasTarget && !worldLot; }'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'considered: no actor', 'return hasActor && hasTarget && !worldLot && !onTarget; }', 'return hasTarget && !worldLot && !onTarget; }'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'considered: no target', 'return hasActor && hasTarget && !worldLot && !onTarget; }', 'return hasActor && !worldLot && !onTarget; }'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'car: seen / household reads 100', 'return townieUnseen ? 1 : 0;', 'return 1;'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'car: short visits', 'if (!carOn || !farEnough) return -1;', 'if (!carOn) return -1;'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'car: off', 'if (!carOn || !farEnough) return -1;', 'if (!farEnough) return -1;'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'track: player tracked', 'return walkOn && !player; }', 'return walkOn; }'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'track: off', 'return walkOn && !player; }', 'return !player; }'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'due: finished', 'return !finished && now >= start', 'return now >= start'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'due: clock back', 'return !finished && now >= start && now - start >= dueTicks; }', 'return !finished && now - start >= dueTicks; }'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'due: boundary', '&& now - start >= dueTicks; }', '&& now - start > dueTicks; }'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'blocker: last skipped', 'for (int f = 0; f < kFacts; f++) if (p(f)) return f;', 'for (int f = 0; f < kFacts - 1; f++) if (p(f)) return f;'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'blocker: order (seen before lot)', 'FNotRouting = 0, FAsked = 1, FLot = 2, FSeen = 3, FNear = 4', 'FNotRouting = 0, FAsked = 1, FLot = 3, FSeen = 2, FNear = 4'],
  ['VISIT', 'UnseenVisitTripCore.cs', 'code: seen = near', '-1, LotGameplayCore.kVwfSeen, LotGameplayCore.kVwfNearViewers', '-1, LotGameplayCore.kVwfNearViewers, LotGameplayCore.kVwfNearViewers'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'replay: re-cloud row', 'return lift && !pagedRow; }', 'return lift; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'replay: lift off', 'return lift && !pagedRow; }', 'return !pagedRow; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'unbreak: init not run', 'return initTravel == 1; }', 'return initTravel != 0; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'restart: always', 'return worldChanges > 0; }', 'return worldChanges >= 0; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'arrive: off waits', 'return on && hasHome && bornRows > 0 && homeRow >= 0; }', 'return hasHome && bornRows > 0 && homeRow >= 0; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'arrive: loaded home waits', 'return on && hasHome && bornRows > 0 && homeRow >= 0; }', 'return on && hasHome && bornRows > 0; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'arrive: nothing born waits', 'return on && hasHome && bornRows > 0 && homeRow >= 0; }', 'return on && hasHome && homeRow >= 0; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'arrive: no home waits', 'return on && hasHome && bornRows > 0 && homeRow >= 0; }', 'return on && bornRows > 0 && homeRow >= 0; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'arrive: no ceiling (strands)', 'return stillOut && frames < kArriveFrames && !failed; }', 'return stillOut && !failed; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'arrive: ceiling off by one', 'return stillOut && frames < kArriveFrames && !failed; }', 'return stillOut && frames <= kArriveFrames && !failed; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'arrive: failed waits', 'return stillOut && frames < kArriveFrames && !failed; }', 'return stillOut && frames < kArriveFrames; }'],
  ['PORTAL', 'CloudedTimePortalCore.cs', 'arrive: ceiling short', 'kArriveFrames = 600;', 'kArriveFrames = 60;'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'row: active household lot paged', 'return hasLot && (!communityOnly || community) && !activeHouseholdLot;', 'return hasLot && (!communityOnly || community);'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'row: community filter', 'return hasLot && (!communityOnly || community) && !activeHouseholdLot;', 'return hasLot && !activeHouseholdLot;'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'row: no lot', 'return hasLot && (!communityOnly || community) && !activeHouseholdLot;', 'return (!communityOnly || community) && !activeHouseholdLot;'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'use: other target', 'return running && hasTarget && onTarget; }', 'return running && hasTarget; }'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'use: idle', 'return running && hasTarget && onTarget; }', 'return hasTarget && onTarget; }'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'use: no target', 'return running && hasTarget && onTarget; }', 'return running && onTarget; }'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'jumps: boundary', 'return jumps < 2 || linked > 0; }', 'return jumps <= 2 || linked > 0; }'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'jumps: unlinked ok', 'return jumps < 2 || linked > 0; }', 'return jumps < 2 || linked >= 0; }'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'capacity: full is over', 'return items > max; }', 'return items >= max; }'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'stone: missing ok', 'return (live || !shouldSpawn) && !onOutLot; }', 'return !onOutLot; }'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'stone: out lot ok', 'return (live || !shouldSpawn) && !onOutLot; }', 'return live || !shouldSpawn; }'],
  ['HOLDER', 'CloudedHolderCheckCore.cs', 'stone: should spawn ignored', 'return (live || !shouldSpawn) && !onOutLot; }', 'return live && !onOutLot; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'ce keep: off drops', 'return on && row != ~0u ? row & ~spawnerBit : row; }', 'return row != ~0u ? row & ~spawnerBit : row; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'ce keep: no row masked', 'return on && row != ~0u ? row & ~spawnerBit : row; }', 'return on ? row & ~spawnerBit : row; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'ce: off', 'return on && pass >= 1 && bornAtPass && !done; }', 'return pass >= 1 && bornAtPass && !done; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'ce: before a pass', 'return on && pass >= 1 && bornAtPass && !done; }', 'return on && pass >= 0 && bornAtPass && !done; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'ce: not born', 'return on && pass >= 1 && bornAtPass && !done; }', 'return on && pass >= 1 && !done; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'ce: twice', 'return on && pass >= 1 && bornAtPass && !done; }', 'return on && pass >= 1 && bornAtPass; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'meteor: nothing born', 'return on && bornRows > 0; }', 'return on; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'meteor: off', 'return on && bornRows > 0; }', 'return bornRows > 0; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'meteor: born lot drawn', 'public static bool MeteorLot(bool born) { return !born; }', 'public static bool MeteorLot(bool born) { return true; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf: off', 'return on && listCount > 0 && headBorn && canSpawn; }', 'return listCount > 0 && headBorn && canSpawn; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf: empty', 'return on && listCount > 0 && headBorn && canSpawn; }', 'return on && headBorn && canSpawn; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf: loaded head', 'return on && listCount > 0 && headBorn && canSpawn; }', 'return on && listCount > 0 && canSpawn; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf: cannot spawn', 'return on && listCount > 0 && headBorn && canSpawn; }', 'return on && listCount > 0 && headBorn; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf place: season', 'return spring && sameList && canSpawn; }', 'return sameList && canSpawn; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf place: list', 'return spring && sameList && canSpawn; }', 'return spring && canSpawn; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf place: spawn', 'return spring && sameList && canSpawn; }', 'return spring && sameList; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf spring: list only', 'return sameList || (listGone && sameStart); }', 'return sameList; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf spring: start ignored', 'return sameList || (listGone && sameStart); }', 'return sameList || listGone; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf spring: list gone ignored', 'return sameList || (listGone && sameStart); }', 'return sameList || sameStart; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'wf spring: list ignored', 'return sameList || (listGone && sameStart); }', 'return listGone && sameStart; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'stock: any parent', 'return onPedestal && on; }', 'return on; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'stock: off', 'return onPedestal && on; }', 'return onPedestal; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'party: loaded home paged', 'return hasHome && on && homeBorn; }', 'return hasHome && on; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'party: off', 'return hasHome && on && homeBorn; }', 'return hasHome && homeBorn; }'],
  ['SWEEP', 'CloudedSpawnerSweepCore.cs', 'party: no home', 'return hasHome && on && homeBorn; }', 'return on && homeBorn; }'],
  ['TIMED', 'CatchupTimedCore.cs', 'page: no lot', 'return hasLot && on && born; }', 'return on && born; }'],
  ['TIMED', 'CatchupTimedCore.cs', 'page: off', 'return hasLot && on && born; }', 'return hasLot && born; }'],
  ['TIMED', 'CatchupTimedCore.cs', 'page: loaded lot', 'return hasLot && on && born; }', 'return hasLot && on; }'],
  ['TIMED', 'CatchupTimedCore.cs', 'lights: not recorded', 'return on && recordedLit && !engineLit && !householdOrUnknown; }', 'return on && !engineLit && !householdOrUnknown; }'],
  ['TIMED', 'CatchupTimedCore.cs', 'lights: engine kept them', 'return on && recordedLit && !engineLit && !householdOrUnknown; }', 'return on && recordedLit && !householdOrUnknown; }'],
  ['TIMED', 'CatchupTimedCore.cs', 'lights: off', 'return on && recordedLit && !engineLit && !householdOrUnknown; }', 'return recordedLit && !engineLit && !householdOrUnknown; }'],
  ['TIMED', 'CatchupTimedCore.cs', 'lights: household', 'return on && recordedLit && !engineLit && !householdOrUnknown; }', 'return on && recordedLit && !engineLit; }'],
  ['TIMED', 'CatchupTimedCore.cs', 'lights: disable kept', 'public static bool LightsKeep(bool enable) { return enable; }', 'public static bool LightsKeep(bool enable) { return true; }'],
];
const only = process.argv.includes('--area') ? process.argv[process.argv.indexOf('--area') + 1] : null;
let killed = 0;
MUTS.forEach(([area, file, name, a0, b0], i) => {
  if (only && area !== only) return;
  const text = readFileSync(join(SRC, file), 'utf8').replace(/^[ \t]*\/\/ mutant:.*\r?\n/gm, '');   // the marker lines of run-mutants.ts repeat the anchors
  const eol = (t: string) => text.includes('\r\n') ? t : t.replace(/\r\n/g, '\n');   // anchors are written CRLF (Windows checkout); LF trees too
  const a = eol(a0), b = eol(b0);
  if (isKilled(`${area} ${name}`, () => run(area, `m${i}`, [file, once(text, a, b)]))) { killed++; console.log(`killed mutation: ${area} ${name}`); } else bad++;
});
console.log(`farsimshells mutations: killed ${killed}/${only ? MUTS.filter((m) => m[0] === only).length : MUTS.length} core, ${shapeKilled}/${SHAPES.length} shape`);
if (bad) process.exit(1);
console.log('farsimshells ok');
