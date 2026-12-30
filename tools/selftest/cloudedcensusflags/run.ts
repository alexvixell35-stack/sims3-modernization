// Behaviour tests of the census / diff rules with a mutation kill rate (test audit docs/393 gap 4): the census lot facts, pins and
// totals (CloudedCensusCore), the generic-class household / busy / alarm facts (CloudedGenericCore), alarm park (CloudedAlarmParkCore),
// special lots and adventure-key records (CloudedSpecialCore), tomb replay (CloudedTombCore) and the identity shell rules
// (CloudedIdentityCore). Each area compiles FlagsTest.cs with its define and its cores; every core mutation must FAIL. Source-shape
// checks pin the shells' calls into the cores, each with a source mutation it must catch.
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedcensusflags/run.ts            tests + every mutation (prints killed/total)
//   node tools/selftest/cloudedcensusflags/run.ts --quick    tests + shape only
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { testPasses, once, killed as isKilled } from '../mutant.ts';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const SRC = join(ROOT, 'mods', 'ts3fixes', 'src');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const lf = (t: string) => t.split('\r\n').join('\n');   // shape anchors match LF and CRLF checkouts alike
const rd = (f: string) => lf(readFileSync(join(SRC, f), 'utf8'));

const LOT = ['CloudedCore.cs', 'UnloadDesimCore.cs'];
const AREAS: Record<string, string[]> = {
  CENSUS: ['CloudedCensusCore.cs', ...LOT],
  GENERIC: ['CloudedGenericCore.cs', ...LOT],
  ALARM: ['CloudedAlarmParkCore.cs'],
  SPECIAL: ['CloudedSpecialCore.cs', ...LOT],
  TOMB: ['CloudedTombCore.cs'],
  IDENT: ['CloudedIdentityCore.cs', 'RecloudCore.cs'],
};

// compile one area (one core optionally replaced by mutated text) and run it; true = all cases passed, false = the test's own
// FAIL (exit 1 + FAIL line); a compile error, start failure, crash or hang throws and is never a kill (tools/selftest/mutant.ts)
function run(area: string, tag: string, swap?: [string, string]): boolean {
  const files = AREAS[area].map((f) => {
    if (!swap || swap[0] !== f) return join(SRC, f);
    const p = join(out, `cloudedcensusflags-${tag}-${f}`);
    writeFileSync(p, swap[1], 'utf8');
    return p;
  });
  const exe = join(out, `cloudedcensusflags-${area}${tag ? '-' + tag : ''}.exe`);
  const quiet = !!swap;
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/define:${area}`, `/out:${exe}`,
    join(import.meta.dirname, 'FlagsTest.cs'), ...files], { stdio: quiet ? 'ignore' : 'inherit' });
  return testPasses(exe, quiet ? tag : '', 60000);
}

let bad = 0;
const fail = (m: string) => { console.log('FAIL ' + m); bad++; };
for (const a of Object.keys(AREAS)) { let ok = false; try { ok = run(a, ''); } catch (e: any) { console.log(String(e?.message ?? e).split('\n')[0]); } if (!ok) fail(`area ${a}`); }

// ---- source shape: the shells call the cores with the right game facts ----
type Shape = [string, string, string, [string, string]];   // name, file, exact text that must be present, source mutation it must catch
const SHAPES: Shape[] = [
  ['census: active lot = active or pending', 'CloudedCensus.cs', 'f.ActiveLot = CloudedCensusCore.ActiveLot(lot == active, lot == LotManager.ActiveLotPending);', ['lot == LotManager.ActiveLotPending);', 'false);']],
  ['census: special kinds lifted in the class walk at the mark only', 'CloudedCensus.cs', 'if (CldLifted(t.Name) || (sCldLiftWb >= 0 && CloudedCore.SpecialLifted(t.Name)))\r\n                    {', ['|| (sCldLiftWb >= 0 && CloudedCore.SpecialLifted(t.Name))', '|| CloudedCore.SpecialLifted(t.Name)']],
  ['census: household facts only with a household', 'CloudedCensus.cs', 'f.HouseholdKnown = CldB(hh != null);', ['CldB(hh != null)', 'CldB(true)']],
  ['census: household home', 'CloudedCensus.cs', 'f.HouseholdHome = CldB(lot.Household == hh || hh.LotHome == lot);', ['lot.Household == hh || hh.LotHome == lot', 'lot.Household == hh']],
  ['census: household near any actor', 'CloudedCensus.cs', 'foreach (Sim s in hh.AllActors) if (s != null && CldNear(s.Position, lot)) near = true;', ['CldNear(s.Position, lot)) near = true;', 'false) near = true;']],
  ['census: Sim refs unknown when the walk threw', 'CloudedCensus.cs', 'f.SimRefers = CloudedCensusCore.SimRefers(refsKnown, refs.ContainsKey(lot.LotId));', ['SimRefers(refsKnown,', 'SimRefers(true,']],
  ['census: walk threw = refs unknown', 'CloudedCensus.cs', 'catch (Exception) { known = false; }\r\n            }\r\n            return refs;', ['catch (Exception) { known = false; }\r\n            }\r\n            return refs;', 'catch (Exception) { }\r\n            }\r\n            return refs;']],
  ['census: purchasable venue', 'CloudedCensus.cs', 'f.PurchasableVenue = CloudedCensusCore.Purchasable(lot.IsCommunityLot, RealEstateData.IsPurchasableType(lot.CommercialLotSubType));', ['Purchasable(lot.IsCommunityLot,', 'Purchasable(true,']],
  ['census: untagged venue', 'CloudedCensus.cs', 'f.UntaggedVenue = CloudedCensusCore.Untagged(lot.LotType == LotType.Residential, lot.CommercialLotSubType == CommercialLotSubType.kCommercialUndefined);', ['Untagged(lot.LotType == LotType.Residential,', 'Untagged(lot.LotType != LotType.Residential,']],
  ['census: tomb or shell', 'CloudedCensus.cs', 'f.TombOrShell = CloudedCensusCore.TombOrShell(lot.GetObjects<Sims3.Gameplay.Objects.TombRoomMarker>().Length != 0, aptSlots);', ['TombRoomMarker>().Length != 0, aptSlots)', 'TombRoomMarker>().Length != 0, false)']],
  ['census: apartment unit from the same slots', 'CloudedCensus.cs', 'f.ApartmentUnit = CldB(aptSlots);', ['CldB(aptSlots)', 'CldB(false)']],
  ['census: pin walk stops after the first pin', 'CloudedCensus.cs', 'if (!CloudedCensusCore.ScanOn(f, sCldAllPins)) continue;', ['ScanOn(f, sCldAllPins)', 'ScanOn(f, true)']],
  ['census: pins noted', 'CloudedCensus.cs', 'CloudedCensusCore.NotePin(f, pin, key, sCldAllPins);', ['NotePin(f, pin, key, sCldAllPins)', 'NotePin(f, pin, key, false)']],
  ['census: script fact only with a known household', 'CloudedCensus.cs', 'if (f.HouseholdKnown == CloudedCore.kYes) CldScriptFact(f, lot, scriptRefs, scriptKnown);', ['if (f.HouseholdKnown == CloudedCore.kYes) CldScriptFact', 'if (f.HouseholdKnown != CloudedCore.kNo) CldScriptFact']],
  ['census: a throw pins', 'CloudedCensus.cs', 'catch (Exception x) { c[1979]++; f.PinnedObject = "check threw " + x.GetType().Name; }', ['f.PinnedObject = "check threw " + x.GetType().Name; }', '}']],
  ['census: totals with vacant-later', 'CloudedCensus.cs', 't.Add(r, r == CloudedCore.kResidential && CloudedCore.Decide(f, true) == CloudedCore.kCloudable, f.Objects, c);', ['t.Add(r, r == CloudedCore.kResidential &&', 't.Add(r, r != CloudedCore.kResidential &&']],
  ['census: null lot skipped', 'CloudedCensus.cs', 'if (lot == null) continue;\r\n                lots++; c[1974]++;', ['if (lot == null) continue;\r\n                lots++; c[1974]++;', 'lots++; c[1974]++;']],
  ['generic: users / references / routing refs through HouseholdExempt', 'CloudedGeneric.cs', 'GnSims(g.ActorsUsingMe, f); GnSims(g.ReferenceList, f); GnSims(g.RoutingReferenceList, f);', ['GnSims(g.RoutingReferenceList, f);', '']],
  ['generic: exempt = HouseholdExempt', 'CloudedGeneric.cs', 'static readonly CloudedGenericCore.Is<Sim> sGnExempt = HouseholdExempt;', ['sGnExempt = HouseholdExempt;', 'sGnExempt = delegate(Sim s) { return false; };']],
  ['generic: parent Sim exempt = HouseholdExempt', 'CloudedGeneric.cs', 'sGnObjExempt = delegate(IGameObject q) { return HouseholdExempt((Sim)q); };', ['{ return HouseholdExempt((Sim)q); }', '{ return false; }']],
  ['generic: parent is Sim', 'CloudedGeneric.cs', 'sGnIsSim = delegate(IGameObject q) { return q is Sim; };', ['{ return q is Sim; }', '{ return false; }']],
  ['generic: parent chain from g.Parent', 'CloudedGeneric.cs', 'CloudedGenericCore.Parents(g.Parent, sGnUp, sGnIsSim, sGnObjExempt, f);', ['Parents(g.Parent,', 'Parents(null,']],
  ['generic: inventory owner', 'CloudedGeneric.cs', 'CloudedGenericCore.Holder(inv, sGnExempt, f);', ['CloudedGenericCore.Holder(inv, sGnExempt, f);', '']],
  ['generic: in use = busy', 'CloudedGeneric.cs', 'if (g.InUse) f.Busy = true;', ['if (g.InUse) f.Busy = true;', '']],
  ['generic: alarms classified', 'CloudedGeneric.cs', 'CloudedGenericCore.CountAlarm(f, CloudedGenericCore.Alarm(CxAllowed(cb) != null, ApTargetLocal(cb.Target, g, lot), f.ParkOn, delegate { return ApReach(cb) == null; }));', ['CxAllowed(cb) != null, ApTargetLocal', 'CxAllowed(cb) == null, ApTargetLocal']],
  ['generic: snapshot failure = unreadable', 'CloudedGeneric.cs', 'if (sGnSnapFail != null) { f.Unreadable = true; f.Why = sGnSnapFail; return f; }', ['{ f.Unreadable = true; f.Why = sGnSnapFail; return f; }', '{ return f; }']],
  ['generic: a throw = unreadable', 'CloudedGeneric.cs', 'catch (Exception x) { f = new CloudedCore.BehaviourFacts(); f.Unreadable = true; f.Why = "threw " + x.GetType().Name; }', ['f.Unreadable = true; f.Why = "threw "', 'f.Why = "threw "']],
  ['generic: scannable assemblies', 'CloudedGeneric.cs', 'ok = CloudedGenericCore.ScannableName(n);', ['ok = CloudedGenericCore.ScannableName(n);', 'ok = true;']],
  ['generic: log gate', 'CloudedGeneric.cs', 'if (CloudedGenericCore.LogLine(first, b.Pins, sGnPinLines, kGnPinLinesMax))', ['LogLine(first, b.Pins,', 'LogLine(first, true,']],
  ['alarm: target local', 'CloudedAlarmPark.cs', 'return CloudedAlarmParkCore.TargetLocal(g != null, g is Sim, g != null && g == owner, lot != null, delegate { return g.LotCurrent == lot; });', ['TargetLocal(g != null, g is Sim,', 'TargetLocal(g != null, false,']],
  ['alarm: component owner', 'CloudedAlarmPark.cs', 'GameObject g = c != null ? c.Owner : target as GameObject;', ['c != null ? c.Owner : target as GameObject', 'target as GameObject']],
  ['alarm: pre checks', 'CloudedAlarmPark.cs', 'string pre = CloudedAlarmParkCore.Pre(cb != null && cb.Method != null, cb != null && cb.Target != null);', ['cb != null && cb.Target != null);', 'true);']],
  ['alarm: read verdict then walk', 'CloudedAlarmPark.cs', 'try { v = CloudedAlarmParkCore.ReadVerdict(read); if (v == CloudedAlarmParkCore.kWalk) v = CloudedCore.ReachWalk(m, ApRefs, 4, 64); }', ['if (v == CloudedAlarmParkCore.kWalk) v = CloudedCore.ReachWalk', 'if (v != CloudedAlarmParkCore.kWalk) v = CloudedCore.ReachWalk']],
  ['alarm: walk throw = out', 'CloudedAlarmPark.cs', 'catch (Exception x) { v = "walk threw " + x.GetType().Name; }', ['{ v = "walk threw " + x.GetType().Name; }', '{ v = null; }']],
  ['alarm: op kinds', 'CloudedAlarmPark.cs', 'string kind = CloudedAlarmParkCore.OpKind(op);', ['CloudedAlarmParkCore.OpKind(op)', '"call"']],
  ['alarm: once', 'CloudedAlarmPark.cs', 'return CloudedAlarmParkCore.Once(ApOn(), cb != null, cb != null && ApTargetLocal(cb.Target, owner, lot), delegate { return ApReach(cb) == null; });', ['Once(ApOn(),', 'Once(true,']],
  ['alarm: switch needs catch-up', 'CloudedAlarmPark.cs', 'internal static bool ApOn() { return Instantiator.kCloudedAlarmPark && CxOn(); }', ['Instantiator.kCloudedAlarmPark && CxOn()', 'Instantiator.kCloudedAlarmPark']],
  ['special: lift from the switches', 'CloudedSpecial.cs', 'return CloudedSpecialCore.Lift(ShortcutOn("cloudedborn"), Instantiator.kCloudedTombs, Instantiator.kCloudedFestivals, Instantiator.kCloudedDiveSites,\r\n                Instantiator.kCloudedBeaches, Instantiator.kCloudedTombKeys, Instantiator.kCloudedTombTreasure);', ['Lift(ShortcutOn("cloudedborn"),', 'Lift(true,']],
  ['special: warp', 'CloudedSpecial.cs', 'bool warp = CloudedSpecialCore.Warp(sSpCaveLinks, g is UnderwaterCave || g is IUnderwaterCaveDestination, sSpWellLinks, g is DiveWell);', ['|| g is IUnderwaterCaveDestination, sSpWellLinks, g is DiveWell);', ', sSpWellLinks, g is DiveWell);']],
  ['special: tomb lot', 'CloudedSpecial.cs', 'bool tombLot = CloudedSpecialCore.TombLot(f.TombOrShell, f.ApartmentUnit);', ['bool tombLot = CloudedSpecialCore.TombLot(f.TombOrShell, f.ApartmentUnit);', 'bool tombLot = CloudedSpecialCore.TombLot(f.TombOrShell, CloudedCore.kNo);']],
  ['special: keyed / treasure only on a tomb lot', 'CloudedSpecial.cs', 'bool keyed = tombLot && sSpKeyed.ContainsKey(g.ObjectId);', ['bool keyed = tombLot && ', 'bool keyed = ']],
  ['special: keys fit', 'CloudedSpecial.cs', 'if (!CloudedSpecialCore.KeysFit(sSpKeyTotal, keys)) return "adventure key";', ['if (!CloudedSpecialCore.KeysFit(sSpKeyTotal, keys)) return "adventure key";', '']],
  ['special: cave links', 'CloudedSpecial.cs', 'CloudedSpecialCore.LinkNamed(sSpCaveLink == null, sSpCaveLink == null ? null : sSpCaveLink.GetValue(c) as string)', ['LinkNamed(sSpCaveLink == null,', 'LinkNamed(false,']],
  ['special: live rule', 'CloudedSpecial.cs', 'int due = CloudedSpecialCore.Must(CloudedCore.AdvKeysDue(CloudedIc.Expect(Lo(id), Hi(id), 5)), FlDue(lot),\r\n                lot.IsDivingLot, lot.CommercialLotSubType == CommercialLotSubType.kBeach, CbSpecialLift(), CbAnyLifeguard);', ['lot.IsDivingLot, lot.CommercialLotSubType == CommercialLotSubType.kBeach,', 'false, lot.CommercialLotSubType == CommercialLotSubType.kBeach,']],
  ['special: stay = cloudable, due = pinned', 'CloudedSpecial.cs', 'if (due == CloudedSpecialCore.kStay) return CloudedCore.kCloudable;', ['if (due == CloudedSpecialCore.kStay)', 'if (due != CloudedSpecialCore.kStay)']],
  ['special: lifeguard of any household', 'CloudedSpecial.cs', 'if (h != null) foreach (SimDescription d in h.AllSimDescriptions) if (d != null && d.Occupation is Lifeguard) return true;', ['d.Occupation is Lifeguard) return true;', 'false) return true;']],
  ['special: records compare by ObjectGuid ==', 'CloudedSpecial.cs', 'sSpEq = delegate(ObjectGuid a, ObjectGuid b) { return a == b; };', ['{ return a == b; }', '{ return true; }']],
  ['special: probe = object, then its key sources', 'CloudedSpecial.cs', 'return g == null ? -1 : CbObjHasKey(g, k) ? 1 : 0;', ['CbObjHasKey(g, k) ? 1 : 0', '1']],
  ['special: seed / ready / live on EA\'s table', 'CloudedSpecial.cs', 'int k = CloudedSpecialCore.Seed(sSpRecs, AdventureComponent.AdventureKeys, sSpEq);', ['Seed(sSpRecs,', 'Seed(new List<CloudedSpecialCore.Rec<ObjectGuid>>(),']],
  ['special: live then reseed', 'CloudedSpecial.cs', 'int[] c = CloudedSpecialCore.Live(sSpRecs, lot, AdventureComponent.AdventureKeys, sSpEq, sSpProbe);\r\n            CbAdvKeysSeed("replay");', ['\r\n            CbAdvKeysSeed("replay");', '']],
  ['special: re-cloud drops the records\' live flag', 'CloudedSpecial.cs', 'if (r.Lot == lot.LotId) r.Live = false;', ['r.Live = false;', 'r.Live = true;']],
  ['tomb: born lot gate', 'CloudedTomb.cs', 'try { return !sCbTombReplay && lot != null && CbLive() && CloudedIc.Expect(Lo(lot.LotId), Hi(lot.LotId), 0) != 0; }', ['return !sCbTombReplay && lot != null', 'return lot != null']],
  ['tomb: gate error = not born (EA runs)', 'CloudedTomb.cs', 'catch (Exception) { return false; }\r\n        }\r\n\r\n        // I-660-53', ['catch (Exception) { return false; }\r\n        }\r\n\r\n        // I-660-53', 'catch (Exception) { return true; }\r\n        }\r\n\r\n        // I-660-53']],
  ['tomb: world-builder load', 'CloudedTomb.cs', 'if (!CloudedTombCore.WbRuns(marks.Length, lot.TombRoomManager != null)) return;', ['lot.TombRoomManager != null)) return;', 'false)) return;']],
  ['tomb: keystone reset', 'CloudedTomb.cs', 'CloudedTombCore.KeyReset(sCbKeyTravel, k.KeystoneInfo.Shape == KeystoneMaker.Shape.Named, !string.IsNullOrEmpty(k.AdventureKey))', ['k.KeystoneInfo.Shape == KeystoneMaker.Shape.Named,', 'true,']],
  ['tomb: keystone used list', 'CloudedTomb.cs', 'k.OnAdventureReset(sCbKeyUsed.Contains(k.KeystoneInfo.Name));', ['sCbKeyUsed.Contains(k.KeystoneInfo.Name)', 'false']],
  ['tomb: treasure dedupe only in a new game', 'CloudedTomb.cs', 'if (GameStates.IsNewGame)', ['if (GameStates.IsNewGame)', 'if (true)']],
  ['tomb: duplicate', 'CloudedTomb.cs', 'if (t != null && CloudedTombCore.Duplicate(t.Position == p.Position, ReferenceEquals(mine, t))) t.Destroy();', ['ReferenceEquals(mine, t)', 'false']],
  ['tomb: hooks defer on a born lot', 'CloudedTomb.cs', 'if (CbBornLot(lot)) { sCbTombDeferred++; return false; }', ['if (CbBornLot(lot)) { sCbTombDeferred++; return false; }', '']],
  ['ident: pair needs mark + classes', 'CloudedIdentity.cs', 'sCiMark.TryGetValue(id, out want); sCbMarkClasses.TryGetValue(id, out markCls);\r\n            if (!CloudedIdentityCore.PairReady(want, markCls, ids, classes)) return false;', ['PairReady(want, markCls, ids, classes)', 'PairReady(want, markCls, ids, ids.ConvertAll(x => ""))']],
  ['ident: reference compare first', 'CloudedIdentity.cs', 'string d = CloudedIdentityCore.IdDiff(want, ids, 4);', ['IdDiff(want, ids, 4)', 'IdDiff(want, want, 4)']],
  ['ident: destroy log gate', 'CloudedIdentity.cs', 'int act = CloudedIdentityCore.DestroyLog(watch, by.Contains("Plant.Dispose"), sCiMarkLogged, 64);', ['DestroyLog(watch,', 'DestroyLog(false,']],
  ['ident: alive-gone where', 'CloudedIdentity.cs', 'if (g == null || g.HasBeenDestroyed) return null;', ['if (g == null || g.HasBeenDestroyed) return null;', 'if (g == null) return null;']],
  ['ident: walk object on lot', 'CloudedIdentity.cs', 'if (g != null) on = CloudedIdentityCore.ObjOn(g is Sim, g is Lot, player, !(g is Sim) && g.HasBeenDestroyed, delegate { return g.LotCurrent == lot; });', ['ObjOn(g is Sim, g is Lot, player,', 'ObjOn(g is Sim, g is Lot, false,']],
  ['ident: walk career location', 'CloudedIdentity.cs', 'else if (cl != null) on = cl.Owner != null && cl.Owner.LotCurrent == lot;', ['cl.Owner.LotCurrent == lot;', 'false;']],
  ['ident: walk throw = holder', 'CloudedIdentity.cs', 'catch (Exception) { on = true; key += " (threw)"; }', ['{ on = true; key += " (threw)"; }', '{ }']],
  ['ident: household or unknown holder refuses', 'CloudedIdentity.cs', 'int step = CloudedIdentityCore.Step(on, player);\r\n            if (step == CloudedIdentityCore.kStepRefuse) { refuse = "household or unknown Sim holds " + key; return; }', ['Step(on, player)', 'Step(on, false)']],
  ['ident: NPC holder = hit', 'CloudedIdentity.cs', 'if (step == CloudedIdentityCore.kStepHit) { if (!hits.Contains(key)) hits.Add(key); return; }', ['{ if (!hits.Contains(key)) hits.Add(key); return; }', '{ return; }']],
];
const src: Record<string, string> = {};
let shapeKilled = 0;
for (const [name, file, need0, [a0, b0]] of SHAPES) {
  const need = lf(need0), a = lf(a0), b = lf(b0);
  const s = src[file] ??= lf(rd(file));
  const ok = (t: string) => t.includes(need);
  if (!ok(s)) { fail(`shape: ${name}`); continue; }
  if (!s.includes(a)) { fail(`shape mutation anchor missing: ${name}`); continue; }
  if (ok(s.replace(a, b))) fail(`shape check does not catch its mutation: ${name}`); else shapeKilled++;
}

if (process.argv.includes('--quick')) {
  if (bad) process.exit(1);
  console.log(`cloudedcensusflags ok (shape ${SHAPES.length})`);
  process.exit(0);
}

// ---- core mutations: [area, core file, name, exact text, replacement] ----
const MUTS: [string, string, string, string, string][] = [
  ['CENSUS', 'CloudedCensusCore.cs', 'active: pending dropped', 'return B(isActive || isPending); }', 'return B(isActive); }'],
  ['CENSUS', 'CloudedCensusCore.cs', 'active: and', 'return B(isActive || isPending); }', 'return B(isActive && isPending); }'],
  ['CENSUS', 'CloudedCensusCore.cs', 'refs: unknown read as no', 'return refsKnown ? B(refers) : CloudedCore.kUnknown;', 'return refsKnown ? B(refers) : CloudedCore.kNo;'],
  ['CENSUS', 'CloudedCensusCore.cs', 'refs: known ignored', 'return refsKnown ? B(refers) : CloudedCore.kUnknown;', 'return B(refers);'],
  ['CENSUS', 'CloudedCensusCore.cs', 'purchasable: community dropped', 'return B(community && purchasableType);', 'return B(purchasableType);'],
  ['CENSUS', 'CloudedCensusCore.cs', 'purchasable: or', 'return B(community && purchasableType);', 'return B(community || purchasableType);'],
  ['CENSUS', 'CloudedCensusCore.cs', 'untagged: residential counted', 'return B(!residentialType && commercialUndefined);', 'return B(commercialUndefined);'],
  ['CENSUS', 'CloudedCensusCore.cs', 'untagged: undefined dropped', 'return B(!residentialType && commercialUndefined);', 'return B(!residentialType);'],
  ['CENSUS', 'CloudedCensusCore.cs', 'tomb: shell dropped', 'return B(tombMarker || aptSlots);', 'return B(tombMarker);'],
  ['CENSUS', 'CloudedCensusCore.cs', 'tomb: marker dropped', 'return B(tombMarker || aptSlots);', 'return B(aptSlots);'],
  ['CENSUS', 'CloudedCensusCore.cs', 'B inverted', 'return b ? CloudedCore.kYes : CloudedCore.kNo;', 'return b ? CloudedCore.kNo : CloudedCore.kYes;'],
  ['CENSUS', 'CloudedCensusCore.cs', 'scan: always on', 'return f.PinnedObject == null || allPins; }', 'return true; }'],
  ['CENSUS', 'CloudedCensusCore.cs', 'scan: all pins ignored', 'return f.PinnedObject == null || allPins; }', 'return f.PinnedObject == null; }'],
  ['CENSUS', 'CloudedCensusCore.cs', 'pin: null pin noted', 'if (pin == null) return;', ''],
  ['CENSUS', 'CloudedCensusCore.cs', 'pin: last wins', 'if (f.PinnedObject == null) f.PinnedObject = pin;', 'f.PinnedObject = pin;'],
  ['CENSUS', 'CloudedCensusCore.cs', 'pin: list without all-pins', 'if (!allPins) return;', ''],
  ['CENSUS', 'CloudedCensusCore.cs', 'pin: duplicates', 'if (f.Pins.IndexOf(key) < 0) f.Pins.Add(key);', 'f.Pins.Add(key);'],
  ['CENSUS', 'CloudedCensusCore.cs', 'tally: vacant objects', 'if (vacantLater) { Vacant++; VacantObjects += objects; }', 'if (vacantLater) { Vacant++; }'],
  ['CENSUS', 'CloudedCensusCore.cs', 'tally: unknown counter', 'if (r == CloudedCore.kUnknownFact && c != null) c[1978]++;', ''],
  ['CENSUS', 'CloudedCensusCore.cs', 'tally: negative objects summed', 'if (objects > 0) { Objects += objects;', 'if (objects != 0) { Objects += objects;'],
  ['CENSUS', 'CloudedCensusCore.cs', 'tally: cloudable objects', 'Cloudable++; CloudObjects += objects;', 'Cloudable++;'],
  ['CENSUS', 'CloudedCensusCore.cs', 'tally: cloudable counter', '{ c[1975]++; c[1977] += objects; }', '{ c[1977] += objects; }'],
  ['CENSUS', 'CloudedCensusCore.cs', 'tally: by reason', 'ByReason[r]++;', ''],
  ['CENSUS', 'CloudedCensusCore.cs', 'mix: zero reasons listed', 'if (ByReason[i] > 0) mix', 'if (ByReason[i] >= 0) mix'],
  ['GENERIC', 'CloudedGenericCore.cs', 'sims: household lost', 'foreach (T s in l) { f.Busy = true; if (exempt(s)) { f.Household = true; return; } }', 'foreach (T s in l) { f.Busy = true; }'],
  ['GENERIC', 'CloudedGenericCore.cs', 'sims: first only', 'foreach (T s in l) { f.Busy = true; if (exempt(s)) { f.Household = true; return; } }', 'foreach (T s in l) { f.Busy = true; if (exempt(s)) { f.Household = true; } return; }'],
  ['GENERIC', 'CloudedGenericCore.cs', 'sims: busy lost', 'foreach (T s in l) { f.Busy = true; if', 'foreach (T s in l) { if'],
  ['GENERIC', 'CloudedGenericCore.cs', 'holder: household lost', '            f.Busy = true;\r\n            if (exempt(s)) f.Household = true;\r\n        }', '            f.Busy = true;\r\n        }'],
  ['GENERIC', 'CloudedGenericCore.cs', 'holder: busy lost', '            if (s == null) return;\r\n            f.Busy = true;\r\n', '            if (s == null) return;\r\n'],
  ['GENERIC', 'CloudedGenericCore.cs', 'parents: household lost', 'if (isSim(q)) { f.Busy = true; if (exempt(q)) f.Household = true; break; }', 'if (isSim(q)) { f.Busy = true; break; }'],
  ['GENERIC', 'CloudedGenericCore.cs', 'parents: walks past a Sim', 'if (isSim(q)) { f.Busy = true; if (exempt(q)) f.Household = true; break; }', 'if (isSim(q)) { f.Busy = true; if (exempt(q)) f.Household = true; }'],
  ['GENERIC', 'CloudedGenericCore.cs', 'parents: cap off by one', 'if (++hops > kParentHops)', 'if (++hops >= kParentHops)'],
  ['GENERIC', 'CloudedGenericCore.cs', 'parents: cap not unreadable', '{ f.Unreadable = true; f.Why = "parent chain"; break; }', '{ break; }'],
  ['GENERIC', 'CloudedGenericCore.cs', 'alarm: known ignored', 'if (known) return kAlarmKnown;', ''],
  ['GENERIC', 'CloudedGenericCore.cs', 'alarm: walk with park off', 'return targetLocal && (!parkOn || reachLocal()) ? kAlarmLocal : kAlarmOut;', 'return targetLocal && reachLocal() ? kAlarmLocal : kAlarmOut;'],
  ['GENERIC', 'CloudedGenericCore.cs', 'alarm: park ignores the walk', 'return targetLocal && (!parkOn || reachLocal()) ? kAlarmLocal : kAlarmOut;', 'return targetLocal ? kAlarmLocal : kAlarmOut;'],
  ['GENERIC', 'CloudedGenericCore.cs', 'alarm: target ignored', 'return targetLocal && (!parkOn || reachLocal()) ? kAlarmLocal : kAlarmOut;', 'return (!parkOn || reachLocal()) ? kAlarmLocal : kAlarmOut;'],
  ['GENERIC', 'CloudedGenericCore.cs', 'count: local as out', 'else if (kind == kAlarmLocal) f.AlarmsLocal++;', 'else if (kind == kAlarmLocal) f.AlarmsOut++;'],
  ['GENERIC', 'CloudedGenericCore.cs', 'count: known as local', 'if (kind == kAlarmKnown) f.AlarmsKnown++;', 'if (kind == kAlarmKnown) f.AlarmsLocal++;'],
  ['GENERIC', 'CloudedGenericCore.cs', 'scan: System kept', '&& !n.StartsWith("System") &&', '&&'],
  ['GENERIC', 'CloudedGenericCore.cs', 'scan: Mono prefix too wide', '!n.StartsWith("Mono.")', '!n.StartsWith("Mono")'],
  ['GENERIC', 'CloudedGenericCore.cs', 'scan: mscorlib kept', 'return n != "mscorlib" &&', 'return'],
  ['GENERIC', 'CloudedGenericCore.cs', 'log: cap off by one', '(pins && pinLines < max)', '(pins && pinLines <= max)'],
  ['GENERIC', 'CloudedGenericCore.cs', 'log: non-pins logged', '(pins && pinLines < max)', '(pinLines < max)'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'target: Sim local', 'if (!isObject || isSim) return false;', 'if (!isObject) return false;'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'target: no object', 'if (!isObject || isSim) return false;', 'if (isSim) return false;'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'target: no lot same lot', 'return isOwner || (lotKnown && sameLot());', 'return isOwner || sameLot();'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'target: owner dropped', 'return isOwner || (lotKnown && sameLot());', 'return lotKnown && sameLot();'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'target: lot ignored', 'return isOwner || (lotKnown && sameLot());', 'return isOwner || lotKnown;'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'pre: no callback goes on', 'if (!hasCallback) return "no callback";', ''],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'pre: static goes on', 'if (!hasTarget) return "static callback";', ''],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'read: out as local', 'return read > 0 ? null : read < 0 ? "read reaches outside" : kWalk;', 'return read > 0 ? null : read < 0 ? null : kWalk;'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'read: unread local', 'return read > 0 ? null : read < 0 ? "read reaches outside" : kWalk;', 'return read >= 0 ? null : "read reaches outside";'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'op: newobj dropped', 'op == 0x28 || op == 0x6F || op == 0x73 ?', 'op == 0x28 || op == 0x6F ?'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'op: ldvirtftn dropped', 'op == 0xFE06 || op == 0xFE07 ?', 'op == 0xFE06 ?'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'op: ldsflda dropped', 'op == 0x80 || op == 0x7F ?', 'op == 0x80 ?'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'once: switch ignored', 'return on && hasCallback && targetLocal && reachLocal();', 'return hasCallback && targetLocal && reachLocal();'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'once: walk ignored', 'return on && hasCallback && targetLocal && reachLocal();', 'return on && hasCallback && targetLocal;'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'once: walk first', 'return on && hasCallback && targetLocal && reachLocal();', 'return reachLocal() && on && hasCallback && targetLocal;'],
  ['ALARM', 'CloudedAlarmParkCore.cs', 'once: target ignored', 'return on && hasCallback && targetLocal && reachLocal();', 'return on && hasCallback && reachLocal();'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'lift: born ignored', 'if (!born) return 0;', ''],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'lift: keys without tombs', '(tombs && keys ? CloudedCore.kSpTombKeys : 0)', '(keys ? CloudedCore.kSpTombKeys : 0)'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'lift: treasure without tombs', '(tombs && treasure ? CloudedCore.kSpTreasure : 0)', '(treasure ? CloudedCore.kSpTreasure : 0)'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'lift: festivals dropped', '(festivals ? CloudedCore.kSpFestivals : 0)', '0'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'lift: dive dropped', '(dive ? CloudedCore.kSpDive : 0)', '0'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'lift: beach dropped', '(beach ? CloudedCore.kSpBeach : 0)', '0'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'link: missing field no', 'return fieldMissing || !string.IsNullOrEmpty(value);', 'return !string.IsNullOrEmpty(value);'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'link: empty counts', 'return fieldMissing || !string.IsNullOrEmpty(value);', 'return fieldMissing || value != null;'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'warp: cave without links', '(caveLinks && isCave)', '(isCave)'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'warp: well without links', '(wellLinks && isWell)', '(isWell)'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'warp: and', '(caveLinks && isCave) || (wellLinks && isWell)', '(caveLinks && isCave) && (wellLinks && isWell)'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'tomb lot: unit unknown', 'apartmentUnit == CloudedCore.kNo; }', 'apartmentUnit != CloudedCore.kYes; }'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'tomb lot: tomb unknown', 'return tombOrShell == CloudedCore.kYes &&', 'return tombOrShell != CloudedCore.kNo &&'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'keys: cap off by one', 'total + keys.Count <= CloudedCore.kAdvKeysMax', 'total + keys.Count < CloudedCore.kAdvKeysMax'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'keys: cap ignored', 'bool fits = total + keys.Count <= CloudedCore.kAdvKeysMax;', 'bool fits = true;'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'keys: last key only', 'foreach (string k in keys) fits &= CloudedCore.AdvKeyStorable(k);', 'foreach (string k in keys) fits = CloudedCore.AdvKeyStorable(k);'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'must: adv keys ignored', 'if (advKeysDue) return kDueAdvKey;', ''],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'must: lifeguard on any lot', 'beach && lifeguard()', 'lifeguard()'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'must: kinds swapped', 'return festival ? kDueFestival : dive ? kDueDive : kDueBeach;', 'return dive ? kDueDive : festival ? kDueFestival : kDueBeach;'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'must: due ignored', 'if (!CloudedCore.SpecialDue(lift, festival, dive, beach, beach && lifeguard())) return kStay;', ''],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'seed: live re-seeded', 'if (r.Live || (table.TryGetValue(r.Key, out v) && eq(v, r.Obj))) continue;\r\n                table[r.Key] = r.Obj;', 'if (table.TryGetValue(r.Key, out v) && eq(v, r.Obj)) continue;\r\n                table[r.Key] = r.Obj;'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'seed: counts every record', 'if (r.Live || (table.TryGetValue(r.Key, out v) && eq(v, r.Obj))) continue;\r\n                table[r.Key] = r.Obj;', 'if (r.Live) continue;\r\n                table[r.Key] = r.Obj;'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'ready: other lot', 'if (r.Lot != lot || r.Live) continue;\r\n                V v;\r\n                bool live', 'if (r.Live) continue;\r\n                V v;\r\n                bool live'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'ready: live records checked', 'if (r.Lot != lot || r.Live) continue;\r\n                V v;\r\n                bool live', 'if (r.Lot != lot) continue;\r\n                V v;\r\n                bool live'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'ready: dangling kept', 'if (!live && table.TryGetValue(r.Key, out v) && eq(v, r.Obj)) table.Remove(r.Key);', ''],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'ready: foreign entry dropped', 'if (!live && table.TryGetValue(r.Key, out v) && eq(v, r.Obj)) table.Remove(r.Key);', 'if (!live) table.Remove(r.Key);'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'ready: entry ignored', 'ready &= live && table.TryGetValue(r.Key, out v) && eq(v, r.Obj);', 'ready &= live;'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'live: not turned live', 'n++; r.Live = true;', 'n++;'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'live: missing kept', 'if (p < 0) { miss++; if (has && eq(v, r.Obj)) table.Remove(r.Key); continue; }', 'if (p < 0) { miss++; continue; }'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'live: missing fixed', 'if (p < 0) { miss++; if (has && eq(v, r.Obj)) table.Remove(r.Key); continue; }', 'if (p < 0) { miss++; if (has && eq(v, r.Obj)) table.Remove(r.Key); }'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'live: foreign entry kept', 'if (!has || !eq(v, r.Obj)) { table[r.Key] = r.Obj; fixedN++; }', 'if (!has) { table[r.Key] = r.Obj; fixedN++; }'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'live: srcmiss off', 'if (p == 0) srcMiss++;', 'if (p < 0) srcMiss++;'],
  ['SPECIAL', 'CloudedSpecialCore.cs', 'live: other lot', 'if (r.Lot != lot || r.Live) continue;\r\n                n++;', 'if (r.Live) continue;\r\n                n++;'],
  ['TOMB', 'CloudedTombCore.cs', 'wb: manager ignored', 'return markers != 0 || hasManager; }', 'return markers != 0; }'],
  ['TOMB', 'CloudedTombCore.cs', 'wb: markers ignored', 'return markers != 0 || hasManager; }', 'return hasManager; }'],
  ['TOMB', 'CloudedTombCore.cs', 'key: travel ignored', 'return travel && named && hasKey; }', 'return named && hasKey; }'],
  ['TOMB', 'CloudedTombCore.cs', 'key: named ignored', 'return travel && named && hasKey; }', 'return travel && hasKey; }'],
  ['TOMB', 'CloudedTombCore.cs', 'key: key ignored', 'return travel && named && hasKey; }', 'return travel && named; }'],
  ['TOMB', 'CloudedTombCore.cs', 'dup: own destroyed', 'return samePosition && !isOwn; }', 'return samePosition; }'],
  ['TOMB', 'CloudedTombCore.cs', 'dup: position ignored', 'return samePosition && !isOwn; }', 'return !isOwn; }'],
  ['IDENT', 'CloudedIdentityCore.cs', 'pair: class count unchecked', 'markCls.Count == mark.Count && classes != null && classes.Count == ids.Count;', 'classes != null && classes.Count == ids.Count;'],
  ['IDENT', 'CloudedIdentityCore.cs', 'pair: page-in classes unchecked', '&& classes != null && classes.Count == ids.Count;', '&& classes != null;'],
  ['IDENT', 'CloudedIdentityCore.cs', 'pair: no mark check', 'return mark != null && markCls != null &&', 'return markCls != null &&'],
  ['IDENT', 'CloudedIdentityCore.cs', 'destroy: watch capped', 'if (watch) return kDestroyLine;', ''],
  ['IDENT', 'CloudedIdentityCore.cs', 'destroy: plants logged', 'if (plantDispose) return kDestroyPlant;', ''],
  ['IDENT', 'CloudedIdentityCore.cs', 'destroy: cap off by one', 'return logged >= max ? kDestroyNone : kDestroyLine;', 'return logged > max ? kDestroyNone : kDestroyLine;'],
  ['IDENT', 'CloudedIdentityCore.cs', 'alive: cap 4', 'if (n >= 4 || ids.Contains(v)) continue;', 'if (n >= 5 || ids.Contains(v)) continue;'],
  ['IDENT', 'CloudedIdentityCore.cs', 'alive: present listed', 'if (n >= 4 || ids.Contains(v)) continue;', 'if (n >= 4) continue;'],
  ['IDENT', 'CloudedIdentityCore.cs', 'alive: dead listed', 'string w = where(v);\r\n                if (w == null) continue;', 'string w = where(v) ?? "none";'],
  ['IDENT', 'CloudedIdentityCore.cs', 'objon: Sim on', 'return !isSim && !(isLot && !player) && !destroyed && onLot();', 'return !(isLot && !player) && !destroyed && onLot();'],
  ['IDENT', 'CloudedIdentityCore.cs', 'objon: NPC lot on', 'return !isSim && !(isLot && !player) && !destroyed && onLot();', 'return !isSim && !destroyed && onLot();'],
  ['IDENT', 'CloudedIdentityCore.cs', 'objon: household lot off', 'return !isSim && !(isLot && !player) && !destroyed && onLot();', 'return !isSim && !isLot && !destroyed && onLot();'],
  ['IDENT', 'CloudedIdentityCore.cs', 'objon: destroyed on', 'return !isSim && !(isLot && !player) && !destroyed && onLot();', 'return !isSim && !(isLot && !player) && onLot();'],
  ['IDENT', 'CloudedIdentityCore.cs', 'objon: lot read first', 'return !isSim && !(isLot && !player) && !destroyed && onLot();', 'return onLot() && !isSim && !(isLot && !player) && !destroyed;'],
  ['IDENT', 'CloudedIdentityCore.cs', 'step: player hit', 'return !on ? kStepWalk : player ? kStepRefuse : kStepHit; }', 'return !on ? kStepWalk : kStepHit; }'],
  ['IDENT', 'CloudedIdentityCore.cs', 'step: NPC refused', 'return !on ? kStepWalk : player ? kStepRefuse : kStepHit; }', 'return !on ? kStepWalk : kStepRefuse; }'],
  ['IDENT', 'CloudedIdentityCore.cs', 'step: refuse when off', 'return !on ? kStepWalk : player ? kStepRefuse : kStepHit; }', 'return player ? kStepRefuse : !on ? kStepWalk : kStepHit; }'],
];
let killed = 0;
MUTS.forEach(([area, file, name, a0, b0], i) => {
  const text = readFileSync(join(SRC, file), 'utf8');
  const eol = (t: string) => text.includes('\r\n') ? t : t.replace(/\r\n/g, '\n');   // anchors are written CRLF; LF trees too
  const a = eol(a0), b = eol(b0);
  if (isKilled(`${area} ${name}`, () => run(area, `m${i}`, [file, once(text, a, b)]))) { killed++; console.log(`killed mutation: ${area} ${name}`); } else bad++;
});
console.log(`cloudedcensusflags mutations: killed ${killed}/${MUTS.length} core, ${shapeKilled}/${SHAPES.length} shape`);
if (bad) process.exit(1);
console.log('cloudedcensusflags ok');
