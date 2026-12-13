// Household / selected-Sim / unknown-scope exemptions of the clouding, far-Sim, unload-desim and trip shells (docs/392 gaps 1
// and 2, docs/393). Three parts, any failure exits 1:
//  1. behaviour: HhTest.cs over the cores the shells call (PlayerScopeCore = PlayerSims.cs, CloudedRhLiveCore.Scope,
//     CloudedHouseholdCore.NpcCarDrop, CloudedRhHouseholdCore.WaitStarts, CloudedHouseboatsCore.HullHousehold,
//     UnloadDesimCore.KeepScope, CloudedCore.Decide / AllReasons);
//  2. core mutations: every exemption decision dropped or inverted in a copy of its core must turn HhTest red;
//  3. inventory: sweep.ts lists every scope site in the shells; each must be in sites.json (file, exact code line, class, the
//     test that covers it) and every pinned line must still be in its file, so a dropped or inverted exemption, or a new
//     unreviewed site, fails here. Wiring shapes pin the core calls that span lines.
// Windows (.NET Framework csc).
//   node tools/selftest/householdexempt/run.ts            all three
//   node tools/selftest/householdexempt/run.ts --quick    1 + 3
//   node tools/selftest/householdexempt/run.ts --list     print the inventory (file:line class test: text)
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { sweep, norm, SRC } from './sweep.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const rd = (f: string) => readFileSync(join(SRC, f), 'latin1');
const CORES = ['PlayerScopeCore.cs', 'CloudedRhLiveCore.cs', 'CloudedHouseholdCore.cs', 'CloudedRhHouseholdCore.cs', 'CloudedHouseboatsCore.cs',
  'UnloadDesimCore.cs', 'CloudedCore.cs', 'CloudedHomesCore.cs'];

type Site = { file: string; text: string; cls: string; test: string };
const SITES: Site[] = JSON.parse(readFileSync(join(import.meta.dirname, 'sites.json'), 'utf8'));
const CLS = ['exempt', 'lot', 'read', 'switch', 'harness', 'vanilla'];

if (process.argv.includes('--list')) {
  const want = new Map<string, Site>(SITES.map((s) => [s.file + '|' + s.text, s]));
  for (const s of sweep()) { const w = want.get(s.file + '|' + s.text); console.log(`${s.file}:${s.line} ${w ? w.cls + ' [' + w.test + ']' : 'UNLISTED'}: ${s.text}`); }
  process.exit(0);
}

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };

// compile HhTest with the cores (one replaced by mutated text) and run it; true = every case passed
function run(tag: string, swap?: [string, string]): boolean {
  const files = CORES.map((f) => {
    if (!swap || swap[0] !== f) return join(SRC, f);
    const p = join(out, `householdexempt-${tag}-${f}`);
    writeFileSync(p, swap[1], 'latin1');
    return p;
  });
  const exe = join(out, `householdexempt${tag ? '-' + tag : ''}.exe`);
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`, join(import.meta.dirname, 'HhTest.cs'), ...files],
    { stdio: swap ? 'ignore' : 'inherit' });
  try { execFileSync(exe, [], { stdio: swap ? 'ignore' : 'inherit' }); return true; } catch { return false; }
}
if (!run('')) fail('behaviour cases');

// ---- 3. inventory ----
const key = (f: string, t: string) => f + '|' + t;
const listed = new Map<string, number>(), found = new Map<string, number>();
for (const s of SITES) {
  if (!CLS.includes(s.cls)) fail(`sites.json: ${s.file}: unknown class ${s.cls}`);
  if (!s.test) fail(`sites.json: ${s.file}: no test named for: ${s.text}`);
  listed.set(key(s.file, s.text), (listed.get(key(s.file, s.text)) ?? 0) + 1);
}
for (const s of sweep()) found.set(key(s.file, s.text), (found.get(key(s.file, s.text)) ?? 0) + 1);
for (const [k, n] of found) if ((listed.get(k) ?? 0) !== n) fail(`unlisted or changed scope site (review it, then list it in sites.json): ${k.replace('|', ': ')}`);
// absentOk: a site of another lane's branch, listed identically on every branch so the folds do not conflict; checked wherever its code exists
const absentOk = new Set(SITES.filter((s) => (s as { absentOk?: boolean }).absentOk).map((s) => key(s.file, s.text)));
for (const [k, n] of listed) if ((found.get(k) ?? 0) !== n && !(absentOk.has(k) && !found.has(k))) fail(`pinned scope site gone or changed (an exemption dropped or inverted?): ${k.replace('|', ': ')}`);

// wiring that spans lines or carries no scope word: the exact core calls of the shells
const SHAPES: [string, string][] = [
  // the household's lot never pages in, except the rest of a half loaded one; then nothing on it is destroyed
  ['CloudedBorn.cs', 'hhLot = !CloudedCore.BornHouseholdPageIn(lot.Household != null, hhKnown, lot.Household == ah, lot == LotManager.ActiveLot);'],
  ['CloudedBorn.cs', 'if (hhLot && !half) { if (!sCbHhBorn.ContainsKey(id)) {'],
  ['CloudedBorn.cs', 'if (half) e.RemoveAll(g => hhLot || SgOnPage(id, g.ObjectId.Value));'],
  ['PlayerSims.cs', 'if (s == null || s.HasBeenDestroyed) return true;'],
  ['PlayerSims.cs', 'return PlayerScopeCore.PlayerSim(false, d == null, s == PlumbBob.SelectedActor, d != null && IsPlayerDesc(d), d != null && s.IsSelectable);'],
  ['PlayerSims.cs', 'if (d == null) return true;'],
  ['PlayerSims.cs', 'return PlayerScopeCore.PlayerDesc(false, h == null, act == null, h == act, c != null && (c == PlumbBob.SelectedActor || c.IsSelectable));'],
  ['PlayerSims.cs', 'catch (Exception) { return true; }'],
  ['PlayerSims.cs', 'return IsPlayerSim(s) && !HouseholdLift(s);'],
  ['CloudedRabbitHoleLive.cs', 'return CloudedRhLiveCore.Scope(IsPlayerDesc(d), d != null && d.CreatedSim != null);'],
  ['CloudedRabbitHoleLive.cs', 'catch (Exception) { return CloudedRhLiveCore.kHousehold; }'],
  ['CloudedHousehold.cs', 'if (!CloudedHouseholdCore.NpcCarDrop(player, !player && HpClouded(s.LotHome.LotId), !player && UdOdd(s, carriers), !player && TownieUnseen(s, null),\n                        s.LotCurrent == LotManager.ActiveLot, sel != null && CldNear(sel.Position, s.LotCurrent ?? s.LotHome))) continue;'],
  ['CloudedHousehold.cs', 'if (CloudedHouseholdCore.SegHitsBox(g.Ax, g.Az, g.Bx, g.Bz, x0, z0, x1, z1, 1f)) { why = "route " + g.Who; break; }'],
  ['CloudedHousehold.cs', 'if (why != null) r = CloudedCore.kSimRefers;'],
  ['CloudedRabbitHoleHousehold.cs', 'if (CloudedRhHouseholdCore.WaitStarts(RhHhParkedOcc(c), CloudedRhHouseholdCore.InWindow(c.IsWorkDay, SimClock.HoursPassedOfDay, c.StartTime, c.CurLevel.DayLength),\n                        SimClock.HoursPassedOfDay, CloudedRhHouseholdCore.LeaveHour(c.StartTime, c.AverageTimeToReachWork), sRhHhWaitFrom.ContainsKey(d)))'],
  ['CloudedHouseboats.cs', 'if (hh == null) return true;   // unknown scope counts as household'],
  ['CloudedHouseboats.cs', 'return CloudedHouseboatsCore.HullHousehold(hh == null, owner == null, owner != null && (owner == hh || owner.IsActive));'],
  ['CloudedHouseboats.cs', 'bool hullHh = hull != null && HbHullHousehold(hull);'],
  ['CloudedHouseboats.cs', 'if (claim == null || HbHullHousehold(h)) claim = h;'],
  ['CloudedRecloudUnit.cs', 'bool hullHh = CloudedHouseboatsCore.HullHousehold(hh == null, owner == null, owner != null && (owner == hh || owner.IsActive));'],
  ['UnloadDesim.cs', 'bool p = UdPlayer(s); player = UnloadDesimCore.KeepScope(p, onLot, heading, !p && (onLot || heading) && UdOdd(s, carriers)); }'],
  ['UnloadDesim.cs', 'catch (Exception) { onLot = true; resident = heading = false; player = true; }'],
  ['UnloadDesim.cs', 'return UnloadDesimCore.Classify(player, true, onLot, resident, heading, seen, clouded);'],   // hbdock pick: ClearArea and UdKeepers share UdAction
  ['FarSimT4.cs', 'int k = T4.MustWake(d != null && d.IsValidDescription, IsPlayerDesc(d), Ft4AgeOk(d),'],
  // docs/370 sec. 167: the mark's household gate, its home-capable facts and the live / census / re-cloud hard checks
  ['CloudedBorn.cs', 'r = CbHomeGate(lot, r, markHh, ref hhDeferred, ref hhHeld);'],
  ['CloudedBorn.cs', 'bool homeCapable = travelHome || lot.IsResidentialLot || lot.IsHouseboatLot();'],
  ['CloudedBorn.cs', 'int inhabited = lot.Household != null ? CloudedCore.kYes : CloudedCore.kNo;'],
  ['CloudedBorn.cs', 'g = CloudedHomesCore.MarkGate(r, Instantiator.kCloudedHomesAtLoad, hh != null, homeCapable, travelHome, hhLot, inhabited);'],
  // docs/370 sec. 216 homes at load: every placement path pages in before EA's body, the switch gates each hook
  ['CloudedBorn.cs', 'if (!bOnLoad && HlOn()) HlPageSync((Lot)(object)this, "move-in", household);'],
  ['CloudedBorn.cs', 'else if (!bOnLoad) CbFirst((Lot)(object)this, "move-in");'],
  ['CloudedBorn.cs', 'MoveInOrig(household, bOnLoad);'],
  ['CloudedBorn.cs', 'ApplyCloudedHomesAtLoad();'],
  ['CloudedBorn.cs', 'HlArrivalWorldStart(); }'],
  ['CloudedHomesAtLoad.cs', 'static bool HlOn() { return Instantiator.kCloudedHomesAtLoad && ShortcutOn("cloudedborn") && CbLive(); }'],
  ['CloudedHomesAtLoad.cs', 'Patch(typeof(TravelUtil), "ProcessDeedsAndMoveInHousehold", typeof(CbHomesHooks), "DeedsHook", "DeedsOrig");'],
  ['CloudedHomesAtLoad.cs', 'Patch(typeof(TravelUtil), "MoveIntoUniversityHousehold", typeof(CbHomesHooks), "UniHook", "UniOrig");'],
  ['CloudedHomesAtLoad.cs', 'HlBefore("arrival home pick", c, HlRequired(household), delegate { DeedsOrig(household); });'],
  ['CloudedHomesAtLoad.cs', 'HlBefore("arrival university pick", c, HlRequired(household), delegate { UniOrig(household); });'],
  ['CloudedHomesAtLoad.cs', 'CloudedHomesCore.PageBefore(true, cands, HlBorn, delegate (ulong id) { return HlPage(id, why); }, kHlTries, orig, left);'],
  ['CloudedHomesAtLoad.cs', 'foreach (Sim s in hh.AllActors) { n++; if (HouseholdExempt(s)) ex++; if (IsPlayerSim(s)) pl++; }'],
  ['CloudedHomesAtLoad.cs', 'return CloudedHomesCore.Required(n, ex, pl);'],
  ['CloudedHomesAtLoad.cs', 'if (!HlOn() || !GameStates.IsTravelling) return;'],
  ['CloudedBorn.cs', 'if (g == CloudedCore.kCloudable) g = CloudedCore.HeldGate(g, CldHeld(lot, hh));'],
  ['CloudedBorn.cs', 'return lot.IsResidentialLot && t != WorldType.Base && t != WorldType.Downtown;'],
  ['CloudedBorn.cs', 'if (r == CloudedCore.kCloudable) { r = CloudedCore.HeldGate(r, CldHeld(lot, hh)); if (r != CloudedCore.kCloudable) CbHeldBorn(id, r); }'],
  ['CloudedCensus.cs', 'if (r == CloudedCore.kCloudable) r = CloudedCore.HeldGate(r, CldHeld(lot, hh));'],
  // docs/370 sec. 187: second mark pass, its home / held gate, the row read in the pass, the pass-1 deferral hook
  ['CloudedBorn.cs', 'if (r == CloudedCore.kHomeUnknownHh && hbUnit == 0) Cb2Defer(lot, markSp);'],
  ['CloudedSaveBarrier.cs', 'write = delegate { if (CbLive() && (CslSaveRefuse(travel, kind, notSettled) | SgRefuse(travel, kind))) return 11; return ea(); };'],
  ['CloudedSaveGuard.cs', 'while (CloudedCore.SaveRetry(left, travel || sSgMove, unchecked(System.Environment.TickCount - sSgT0)))'],
  ['CloudedSaveGuard.cs', 'bool hh = CarryExempt(LotManager.GetLot(e.Id));'],
  ['CloudedSaveGuard.cs', 'bool r = CloudedSaveGuardCore.Refuses(bad, ignored, hh, before, '],
  ['CloudedSaveLoad.cs', 'bool refuse = CloudedCore.SaveRefuse(left, ignored);'],
  ['CloudedSecondMark.cs', 'if (!Cb2On() || CbTravelHome(lot)) return;'],
  ['CloudedSecondMark.cs', 'r = Cb2HomeGate(lot, r, hh);'],
  ['CloudedSecondMark.cs', 'return CloudedCore.SecondHomeGate(r, true, CbTravelHome(lot), hhLot, CldHeld(lot, hh));'],
  ['CloudedSecondMark.cs', 'bool hhLot = lot.Household == hh || hh.LotHome == lot;'],
  ['CloudedSecondMark.cs', 'uint[] row = Cb2Read(now, pass);'],
  ['CloudedSecondMark.cs', 'int g = CloudedCore.SecondRowGate((int)row[3], pass, loaded, same);'],
  ['CloudedSecondMark.cs', 'if (CloudedCore.RowHonouredAtLoad(pass, false)) { skOther++; continue; }'],
  ['CloudedSecondMark.cs', 'due = CloudedCore.SecondFeedDue(RecloudOn(), sCb2Feed.Count > 0, sRcJob != null, hh != null, GameStates.IsLiveState, sSaveBarrier || SaveInProgress());'],
  ['CloudedSecondMark.cs', 'string r = RcHarness("recloud:0x" + id.ToString("X16"));'],
  ['CloudedSecondMark.cs', 'if (hh == null) { CbDiag(CloudedCore.SecondPassLine(world, 0, sCb2Defer.Count, 0, 0, 0, sCb2Defer.Count)); return; }'],
];
const srcN: Record<string, string> = {};
for (const [f, s] of SHAPES) if (!(srcN[f] ??= rd(f).replace(/\r\n/g, '\n')).includes(s)) fail(`wiring shape: ${f}: ${s.split('\n')[0]}`);

if (process.argv.includes('--quick')) {
  if (bad) process.exit(1);
  console.log(`householdexempt ok (inventory ${SITES.length}, shape ${SHAPES.length})`);
  process.exit(0);
}

// ---- 2. core mutations: [core file, name, exact text, replacement] ----
const MUTS: [string, string, string, string][] = [
  ['CloudedCore.cs', 'save barrier: travel exemption dropped', 'return !travel && leftDeferred != 0;', 'return leftDeferred != 0;'],
  ['CloudedCore.cs', 'save barrier: unknown count saved', 'return !travel && leftDeferred != 0;', 'return !travel && leftDeferred > 0;'],
  ['CloudedCore.cs', 'save barrier: never refuses', 'return !travel && leftDeferred != 0;', 'return false;'],
  ['CloudedCore.cs', 'save retry: travel save not retried', 'return leftDeferred > 0 && waitedMs < (travel ? kSaveRetryTravelMs : kSaveRetryMs);', 'return !travel && leftDeferred > 0 && waitedMs < kSaveRetryMs;'],
  ['CloudedCore.cs', 'save retry: never retries', 'return leftDeferred > 0 && waitedMs < (travel ? kSaveRetryTravelMs : kSaveRetryMs);', 'return false;'],
  ['CloudedCore.cs', 'save retry: no ceiling', 'return leftDeferred > 0 && waitedMs < (travel ? kSaveRetryTravelMs : kSaveRetryMs);', 'return !travel && leftDeferred > 0;'],
  ['CloudedCore.cs', 'save retry: retries with none left / unknown', 'return leftDeferred > 0 && waitedMs < (travel ? kSaveRetryTravelMs : kSaveRetryMs);', 'return leftDeferred != 0 && waitedMs < (travel ? kSaveRetryTravelMs : kSaveRetryMs);'],
  ['CloudedCore.cs', 'save retry: ceiling off by one', 'return leftDeferred > 0 && waitedMs < (travel ? kSaveRetryTravelMs : kSaveRetryMs);', 'return leftDeferred > 0 && waitedMs <= (travel ? kSaveRetryTravelMs : kSaveRetryMs);'],
  ['PlayerScopeCore.cs', 'sim: gone dropped', 'return goneOrNull || descNull', 'return descNull'],
  ['PlayerScopeCore.cs', 'sim: no description dropped', 'goneOrNull || descNull || selected', 'goneOrNull || selected'],
  ['PlayerScopeCore.cs', 'sim: selected dropped', '|| selected || playerDesc', '|| playerDesc'],
  ['PlayerScopeCore.cs', 'sim: household desc dropped', '|| playerDesc || selectable', '|| selectable'],
  ['PlayerScopeCore.cs', 'sim: selectable dropped', 'playerDesc || selectable;', 'playerDesc;'],
  ['PlayerScopeCore.cs', 'sim: inverted', 'return goneOrNull || descNull || selected || playerDesc || selectable;', 'return !(goneOrNull || descNull || selected || playerDesc || selectable);'],
  ['PlayerScopeCore.cs', 'desc: null dropped', 'return descNull || householdNull', 'return householdNull'],
  ['PlayerScopeCore.cs', 'desc: no household dropped', 'descNull || householdNull || activeNull', 'descNull || activeNull'],
  ['PlayerScopeCore.cs', 'desc: unknown scope (no active household) dropped', '|| activeNull || sameHousehold', '|| sameHousehold'],
  ['PlayerScopeCore.cs', 'desc: active household dropped', '|| sameHousehold || simSelectedOrSelectable', '|| simSelectedOrSelectable'],
  ['PlayerScopeCore.cs', 'desc: selected Sim dropped', 'sameHousehold || simSelectedOrSelectable;', 'sameHousehold;'],
  ['CloudedRhLiveCore.cs', 'rh scope: player dropped', 'return player ? kHousehold : created', 'return created'],
  ['CloudedRhLiveCore.cs', 'rh scope: inverted', 'return player ? kHousehold', 'return !player ? kHousehold'],
  ['CloudedHouseholdCore.cs', 'npc car: household dropped', 'return !player && homeClouded', 'return homeClouded'],
  ['CloudedHouseholdCore.cs', 'npc car: household inverted', 'return !player && homeClouded', 'return player && homeClouded'],
  ['CloudedHouseholdCore.cs', 'npc car: seen dropped', '&& !odd && unseen &&', '&& !odd &&'],
  ['CloudedHouseholdCore.cs', 'npc car: near selected dropped', '&& !onActiveLot && !nearSelected;', '&& !onActiveLot;'],
  ['CloudedHouseholdCore.cs', 'npc car: active lot dropped', 'unseen && !onActiveLot', 'unseen'],
  ['CloudedHouseholdCore.cs', 'npc car: odd dropped', 'homeClouded && !odd', 'homeClouded'],
  ['CloudedHouseholdCore.cs', 'route-around: household exemption dropped', 'return !(planOn && householdScope);', 'return !planOn;'],
  ['CloudedHouseholdCore.cs', 'car pins: player owner dropped', 'return !planOn || ownerPlayer || reservedNow;', 'return !planOn || reservedNow;'],
  ['CloudedRhHouseholdCore.cs', 'rhhh wait: parked dropped', 'return parked && inWindow', 'return inWindow'],
  ['CloudedRhHouseholdCore.cs', 'rhhh wait: window dropped', 'parked && inWindow && nowHour', 'parked && nowHour'],
  ['CloudedRhHouseholdCore.cs', 'rhhh wait: leave hour boundary', 'nowHour >= leaveHour', 'nowHour > leaveHour'],
  ['CloudedRhHouseholdCore.cs', 'rhhh wait: once dropped', '&& !waiting;', ';'],
  ['CloudedHouseboatsCore.cs', 'hull: unknown scope dropped', 'return activeNull || (!ownerNull && ownerIsActive);', 'return !ownerNull && ownerIsActive;'],
  ['CloudedHouseboatsCore.cs', 'hull: owner dropped', 'return activeNull || (!ownerNull && ownerIsActive);', 'return activeNull;'],
  ['CloudedHouseboatsCore.cs', 'houseboat: sails exemption dropped', 'if (householdSails) return kHouseholdSails;', ''],
  ['CloudedHouseboatsCore.cs', 'houseboat: hull exemption dropped', 'if (hull && hullHousehold) return kHouseholdBoat;', ''],
  ['UnloadDesimCore.cs', 'desim keep: player dropped', 'return player || ((onLot || heading) && odd);', 'return (onLot || heading) && odd;'],
  ['UnloadDesimCore.cs', 'desim keep: odd dropped', 'return player || ((onLot || heading) && odd);', 'return player;'],
  ['UnloadDesimCore.cs', 'desim keep: odd elsewhere', 'return player || ((onLot || heading) && odd);', 'return player || odd;'],
  ['UnloadDesimCore.cs', 'desim: player / unknown keep dropped', 'if (player || !scopeKnown) return kKeep;', ''],
  ['UnloadDesimCore.cs', 'desim: unknown scope dropped', 'if (player || !scopeKnown) return kKeep;', 'if (player) return kKeep;'],
  ['CloudedCore.cs', 'lot: AllReasons household unknown / none dropped (CloudedCore.cs:422)', 'if (f.HouseholdKnown != kYes) { r.Add(f.HouseholdKnown == kNo ? kNoHousehold : kUnknownFact); return r; }', ''],
  ['CloudedCore.cs', 'lot: AllReasons household none / unknown swapped', 'r.Add(f.HouseholdKnown == kNo ? kNoHousehold : kUnknownFact)', 'r.Add(f.HouseholdKnown == kNo ? kUnknownFact : kNoHousehold)'],
  // docs/370 §167 household rule at the mark and the hard held check
  ['CloudedCore.cs', 'mark: unknown-household deferral dropped', 'if (travelHome || (!householdKnown && homeCapable)) return kHomeUnknownHh;', 'if (travelHome) return kHomeUnknownHh;'],
  ['CloudedCore.cs', 'mark: base-camp / travel-home exemption dropped', 'if (travelHome || (!householdKnown && homeCapable)) return kHomeUnknownHh;', 'if (!householdKnown && homeCapable) return kHomeUnknownHh;'],
  ['CloudedCore.cs', 'mark: known household home dropped', 'if (householdKnown && householdLot) return kHome;', ''],
  ['CloudedCore.cs', 'held: household Sim dropped', 'return householdSim || suitcase || householdCar ? kYes : kNo;', 'return suitcase || householdCar ? kYes : kNo;'],
  ['CloudedCore.cs', 'held: owned-object check dropped (suitcase)', 'return householdSim || suitcase || householdCar ? kYes : kNo;', 'return householdSim || householdCar ? kYes : kNo;'],
  ['CloudedCore.cs', 'held: owned-object check dropped (car)', 'return householdSim || suitcase || householdCar ? kYes : kNo;', 'return householdSim || suitcase ? kYes : kNo;'],
  ['CloudedCore.cs', 'held gate: held lets through', 'held == kYes ? kHouseholdHeld : kUnknownFact', 'held == kYes ? kCloudable : kUnknownFact'],
  ['CloudedCore.cs', 'held gate: unknown lets through', 'held == kYes ? kHouseholdHeld : kUnknownFact', 'held == kYes ? kHouseholdHeld : kCloudable'],
  ['CloudedCore.cs', 'save: any travel-data save counted as transition', 'return saveArg && (changingWorlds || moving);', 'return saveArg;'],
  // docs/370 sec. 187 second mark pass
  ['CloudedCore.cs', 'second: pass marks a household home', 'if (householdLot) return kHome;', ''],
  ['CloudedCore.cs', 'second: pass marks a lot holding owned objects', 'if (held != kNo) return held == kUnknown ? kUnknownFact : kHouseholdHeld;', 'if (held == kUnknown) return kUnknownFact;'],
  ['CloudedCore.cs', 'second: held unknown lets through', 'if (held != kNo) return held == kUnknown ? kUnknownFact : kHouseholdHeld;', 'if (held == kYes) return kHouseholdHeld;'],
  ['CloudedCore.cs', 'second: unknown household lets through', 'if (!householdKnown || travelHome) return kHomeUnknownHh;', 'if (travelHome) return kHomeUnknownHh;'],
  ['CloudedCore.cs', 'second: travel home marked', 'if (!householdKnown || travelHome) return kHomeUnknownHh;', 'if (!householdKnown) return kHomeUnknownHh;'],
  ['CloudedCore.cs', 'second: row snapshot taken at the first mark', 'if (rowPass != pass || !loaded) return kUnknownFact;', 'if (!loaded) return kUnknownFact;'],
  ['CloudedCore.cs', 'second: pass-2 row honoured before the household is known', 'return rowPass == 1 || householdKnownAtLoad;', 'return true;'],
  ['CloudedCore.cs', 'second: changed lot marked', 'return unchanged ? kCloudable : kChangedSinceMark;', 'return kCloudable;'],
  ['CloudedCore.cs', 'second: due with household unknown', 'return on && pending && sameEpoch && householdKnown && homeSet && live && !saving;', 'return on && pending && sameEpoch && homeSet && live && !saving;'],
  ['CloudedCore.cs', 'second feed: household unknown', 'return recloudOn && candidates && !jobBusy && householdKnown && live && !saving;', 'return recloudOn && candidates && !jobBusy && live && !saving;'],
  ['CloudedCore.cs', 'second feed: over a running re-cloud op', 'return recloudOn && candidates && !jobBusy && householdKnown && live && !saving;', 'return recloudOn && candidates && householdKnown && live && !saving;'],
  ['CloudedCore.cs', 'second feed: re-cloud off', 'return recloudOn && candidates && !jobBusy && householdKnown && live && !saving;', 'return candidates && !jobBusy && householdKnown && live && !saving;'],
  ['CloudedCore.cs', 'second: due on another world epoch', 'return on && pending && sameEpoch && householdKnown && homeSet && live && !saving;', 'return on && pending && householdKnown && homeSet && live && !saving;'],
  // docs/370 sec. 216 homes at load
  ['CloudedHomesCore.cs', 'homes: switch ignored (gate on while off)', 'if (!on) return CloudedCore.MarkHomeGate(r, householdKnown, homeCapable, travelHome, householdLot);', ''],
  ['CloudedHomesCore.cs', 'homes: inhabited home born', 'return inhabited == CloudedCore.kNo ? CloudedCore.kCloudable : CloudedCore.kHomeUnknownHh;', 'return CloudedCore.kCloudable;'],
  ['CloudedHomesCore.cs', 'homes: unknown inhabitant born', 'return inhabited == CloudedCore.kNo ? CloudedCore.kCloudable', 'return inhabited != CloudedCore.kYes ? CloudedCore.kCloudable'],
  ['CloudedHomesCore.cs', 'homes: known household home born', 'if (householdKnown && householdLot) return CloudedCore.kHome;', ''],
  ['CloudedHomesCore.cs', 'homes: drop the page-in', 'for (int t = 0; t < tries && born(id); t++) pageIn(id);', ''],
  ['CloudedHomesCore.cs', 'homes: page in after the orig', '            if (on && candidates != null)', '            orig(); if (on && candidates != null)'],
  ['CloudedHomesCore.cs', 'homes: switch ignored (page-in while off)', 'if (on && candidates != null)', 'if (candidates != null)'],
  ['CloudedHomesCore.cs', 'homes: one try only', 'for (int t = 0; t < tries && born(id); t++) pageIn(id);', 'if (born(id)) pageIn(id);'],
  ['CloudedHomesCore.cs', 'homes: unfinished lot not reported', 'if (born(id) && left != null) left.Add(id);', ''],
  ['CloudedHomesCore.cs', 'homes: unknown scope not household', 'return actors == 0 || exempt > 0 || playerScope > 0;', 'return exempt > 0 || playerScope > 0;'],
  ['CloudedHomesCore.cs', 'homes: HouseholdToo lifts the page-in', 'return actors == 0 || exempt > 0 || playerScope > 0;', 'return actors == 0 || exempt > 0;'],
  ['CloudedHomesCore.cs', 'homes: SU empty house not a candidate', 'return dorm || apartment || (residential && !hasHousehold);', 'return dorm || apartment;'],
  ['CloudedHomesCore.cs', 'homes: base camp not a candidate', 'return baseCamp || playerOwnable || owned;', 'return playerOwnable || owned;'],
  ['CloudedHomesCore.cs', 'homes: owned vacation home not a candidate', 'return baseCamp || playerOwnable || owned;', 'return baseCamp || playerOwnable;'],
  ['CloudedHomesCore.cs', 'homes: current home not a candidate', 'if (home) return true;', ''],
];
let killed = 0;
MUTS.forEach(([f, name, a, b], i) => {
  const s = rd(f);
  if (s.split(a).length !== 2) { fail(`mutation anchor not unique / missing: ${name}`); return; }
  if (run('m' + i, [f, s.replace(a, b)])) fail(`mutation survived: ${name}`); else killed++;
});
// Decide and RecloudDecide carry the same household line (CloudedCore.cs): drop each occurrence on its own
const DEC = 'if (f.HouseholdKnown != kYes) return f.HouseholdKnown == kNo ? kNoHousehold : kUnknownFact;';
let total = MUTS.length;
{
  const parts = rd('CloudedCore.cs').split(DEC);
  if (parts.length !== 3) fail(`Decide / RecloudDecide household line: want 2, found ${parts.length - 1}`);
  else for (let i = 1; i < parts.length; i++, total++) {
    if (run('mdec' + i, ['CloudedCore.cs', parts.slice(0, i).join(DEC) + parts.slice(i).join(DEC)])) fail(`mutation survived: lot: household line ${i} of Decide / RecloudDecide dropped`);
    else killed++;
  }
}
// VacantRow: each household fact of the occupied-row rule dropped
for (const [a, b] of [['f.DesimClear == kYes && f.HouseholdKnown == kYes && ', 'f.DesimClear == kYes && '], ['f.HouseholdHome == kNo', 'true'],
  ['&& f.HouseholdProperty == kNo && f.ActiveLot == kNo;', '&& f.ActiveLot == kNo;'], ['&& f.HouseholdProperty == kNo && f.ActiveLot == kNo;', '&& f.HouseholdProperty == kNo;']]) {
  total++;
  const s = rd('CloudedCore.cs');
  if (s.split(a).length !== 2) { fail(`VacantRow anchor: ${a}`); continue; }
  if (run('mvr', ['CloudedCore.cs', s.replace(a, b)])) fail(`mutation survived: vacant row: ${a} -> ${b}`); else killed++;
}
console.log(`householdexempt mutations: ${killed}/${total} killed`);
if (bad) process.exit(1);
console.log(`householdexempt ok (inventory ${SITES.length}, shape ${SHAPES.length}, mutations ${killed})`);
