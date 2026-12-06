// Offline self-check of the must-load rules of clouded progressive world load (mods/ts3fixes/src/CloudedCore.cs, docs/370).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedcensus/run.ts
import { execFileSync, CSC } from '../csc-shim.ts';
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cloudedcensus-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CloudedCensusTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'UnloadDesimCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypesCore.cs')], { stdio: 'inherit' });
execFileSync(exe, [], { stdio: 'inherit' });

// Source-shape check of the page-in replay (docs/370 §27): the game DLLs are not loadable here, so the replay's EA steps are
// pinned by text. A dropped step (door/light LoadWorldBuilderData, the key-remap clear, a pin step) must fail here.
import { readFileSync } from 'node:fs';
const src = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedReplay.cs'), 'utf8');
const steps = ['"Bed", ref fail', '"Counter", ref fail', '"ParkingSpace", ref fail', '"MooringPost", ref fail', '"SlidingBookcase", ref fail', '"world builder data", ref fail',
  '"tomb", ref fail', '"TV", ref fail', 'CbOwnablesReplay(lot, ref fail);', 'CbSpecialReplay(lot, ref fail);',
  '"Vehicle", ref fail', 'OnStartupFogSnow', 'CreateHoverEffectHelper', '"BikeRack", ref fail', 'mReservedBikes', '"Crib", ref fail', 'ParentStuffedAnimal',
  'o.DestroyIfEmpty()', 'CbReadKeyed(lot)',
  'WorldBuilderData.Get("AdventureComponent"', 'h.LoadWorldBuilderData()', 'WorldBuilderData.ClearKeyRemap()', 'd.Method.Invoke', 'o.Destroy()'];
let at = 0, bad = 0;
for (const s of steps) {
  const i = src.indexOf(s, at);
  if (i < 0) { console.log(`FAIL replay step missing or out of order: ${s}`); bad++; } else at = i;
}
// §41.11: the data-keyed readers, EA's order, each per object on the lot
const rkFn = src.indexOf('static int CbReadKeyed(Lot lot)');
let at2 = rkFn;
for (const s of ['GetAllAttributes("DonatableComponent")', 'g.LotCurrent == lot && g.Donatable', 'GetAllAttributes("TreasureComponent")', 'g.LotCurrent == lot && g.TreasureComponent', 'GetAllRoots("TombObjectComponent")', 'g.LotCurrent != lot', 'TombObjectData.ComponentIsMissing(g)']) {
  const i = rkFn < 0 ? -1 : src.indexOf(s, at2);
  if (i < 0) { console.log(`FAIL data-keyed reader step missing or out of order: ${s}`); bad++; } else at2 = i;
}
// docs/370 §96: object-diff cost shape. Recs are built only at the save snap and inside CbObjDiff (a differing lot under the cap) and the page-in
// differs branch; never at the reload snap; the lot cap and its more-lots line exist.
const bornCs = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedBorn.cs'), 'utf8');
const recCalls = bornCs.split('\n').filter((l) => /CbRecs\(/.test(l) && !/static List<CloudedCore.ObjRec> CbRecs/.test(l));
if (recCalls.length !== 2 || !recCalls.some((l) => /ss\.Recs = CbRecs/.test(l)) || !recCalls.some((l) => /b\.Recs = CbRecs/.test(l))) { console.log(`FAIL CbRecs callers (want save snap + CbObjDiff only): ${recCalls.length}`); bad++; }
if (/CbLoadSnapTake[\s\S]{0,1200}CbRecs\(/.test(bornCs.slice(bornCs.indexOf('static void CbLoadSnapTake'), bornCs.indexOf('static string CbRtIds')))) { console.log('FAIL reload snap builds Recs'); bad++; }
if (!/const int kCbOdLots = 20;/.test(bornCs) || !/objdiff more-lots=/.test(bornCs)) { console.log('FAIL objdiff lot cap or more-lots line missing'); bad++; }
if (bad) process.exit(1);
console.log(`replay source shape ok (${steps.length} steps in order)`);

// docs/370 §28: OnWorldLoadFinished runs before InWorldState's PostWorldInitializers, so the mark must run after EA's
// WorldBuilderData.StartupComplete body (HasData read before it), never from the world-loaded handler (rerun2: lift never applied).
const born = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedBorn.cs'), 'utf8');
const body = (name: string) => { const i = born.indexOf(name); return i < 0 ? '' : born.slice(i, born.indexOf('\n        }', i)); };
const loaded = body('static void CbWorldLoaded('), hook = body('public static void WbCompleteHook(');
const hasData = hook.indexOf('WorldBuilderData.HasData'), orig = hook.indexOf('WbCompleteOrig();'), mark = hook.indexOf('CbMark();');
if (!loaded || /CbMark\(\)/.test(loaded) || !/sCbMarkPending = /.test(loaded)) { console.log('FAIL the mark runs from CbWorldLoaded (before StartupComplete)'); process.exit(1); }
if (!(hasData >= 0 && hasData < orig && orig < mark)) { console.log('FAIL WbCompleteHook order: HasData, EA body, then the mark'); process.exit(1); }
console.log('mark timing ok (after StartupComplete)');
// docs/370 §49: the create detector's own-op scope covers the page-in, the replay checks and the harness spawn; its page-in runs in the must-load section
const pageIn = body('static bool CbPageIn('), step = body('static void CbStep(');
const ownIn = pageIn.indexOf('sCdOwn++;'), callIn = pageIn.indexOf('CloudedNative.PageIn('), ownOut = pageIn.indexOf('finally { sCdOwn--;');
if (!(ownIn >= 0 && ownIn < callIn && callIn < ownOut) || !step.includes('sCdOwn++; try { CbRunChecks(); } finally { sCdOwn--;')
  || !born.includes('sCdOwn++; try { return CbForceSpawn(); } finally { sCdOwn--;') || !step.includes('CdStep();') || !step.includes('if (CdPageOne()) return;')) {
  console.log('FAIL create detector: own-op scope or step wiring missing in CloudedBorn.cs'); process.exit(1);
}
console.log('create detector wiring ok');

// docs/370 §30: CbRunChecks waits (CheckAfterReplay) after the replay until the lot's destroyed world-builder data objects left
// it, before CbFinish (rerun3: `diff extra WorldBuilderDataObject` on every check at passes=6).
const checks = body('static void CbRunChecks(');
const replay = checks.indexOf('CbWorldStartReplay('), wait = checks.indexOf('CloudedCore.CheckAfterReplay('), finish = checks.indexOf('CbFinish(');
if (!(replay >= 0 && replay < wait && wait < finish) || !/WorldBuilderDataObject>\(\)\.Length/.test(checks)) { console.log('FAIL CbRunChecks: replay, wait for data objects, then finish'); process.exit(1); }
console.log('check waits for data objects after the replay ok');

// docs/370 §31: the layer's copies of pre-existing architecture objects (Stairs, Pool) are dropped before the replay, the check
// waits until they left the lot, and the architecture objects are never spawns (not kept, never moved by CbSettleKept).
const clear = body('static int CbClearEnsure(');
const drop = checks.indexOf('CbDropArchTwins('), replay2 = checks.indexOf('CbWorldStartReplay(');
if (!(drop >= 0 && drop < replay2) || !checks.includes('CbStillOnLot(lot, k.Dropped)')) { console.log('FAIL CbRunChecks: drop architecture twins before the replay, wait until they left'); process.exit(1); }
if (!clear.includes('if (CbArchObj(g)) { arch.Add') || !clear.includes('sCbKept[id] = keep;')) { console.log('FAIL CbClearEnsure: architecture objects must not be kept spawns'); process.exit(1); }
console.log('architecture twins dropped before the replay ok');

// docs/370 §33: the check and the round trip count the page-in's native-only objects as the lot holds them now (HiddenNow),
// never the page-in snapshot alone (rerun19: hidden 2 then 1 read objects 15/16 with the census equal).
const state = body('static CbLotState CbState(');
if (!state.includes('s.Count = CloudedCore.CountNow(native, s.Rand, kept, keptOff, hidden, visible);') || !state.includes('visible++;') || !state.includes('g.LotCurrent != lot') || !state.includes('if (g is Sim) { sims++; continue; }') || !state.includes('CloudedCore.NativeLessSims(CloudedNative.LotCount(Lo(id), Hi(id)), sims)')) { console.log('FAIL CbState: count via CountNow with kept spawns seen and off-query (§41.5)'); process.exit(1); }
console.log('hidden objects counted as they are now ok');

// docs/370 §43.4: an untagged non-residential lot gets its venue type from an object count at Lot.PostWorldLoad, so the mark
// pins it (UntaggedVenue), and a page-in from an older list recounts it once the objects are in.
const census = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCensus.cs'), 'utf8');
if (!census.includes('f.UntaggedVenue = CldB(lot.LotType != LotType.Residential && lot.CommercialLotSubType == CommercialLotSubType.kCommercialUndefined);')) { console.log('FAIL CloudedCensus: UntaggedVenue must use the EA condition'); process.exit(1); }
const fin = body('static void CbFinish(');
if (!(fin.indexOf('CbVenueReplay(lot, id); }') > fin.indexOf('lot.EnsureLotObjects();') && fin.indexOf('lot.EnsureLotObjects();') > 0)) { console.log('FAIL CbFinish: replay the venue step (G5) inside the post-load try'); process.exit(1); }
const day = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedDayReplay.cs'), 'utf8');
const ven = day.slice(day.indexOf('static void CbVenueReplay('), day.indexOf('static string CbCleanupReplay('));
if (!ven.includes('lot.CalculateMetaAutonomyTypeAndConsiderAddingToPublicMetaObjects();') || !ven.includes('if (untagged && lot.IsCommunityLot)') || !ven.includes('Lot.GetCommercialLotSubTypeFromMetaAutonomyType(')) { console.log('FAIL CbVenueReplay: EA venue step (type, pet bowls, untagged sub type)'); process.exit(1); }
if (!/kCommercialUndefined\) \{ CbVenueRecount\(lot, k\.Flags\);/.test(fin)) { console.log('FAIL CbFinish: recount the venue type of an untagged lot after the page-in'); process.exit(1); }
// docs/370 §47 B3: the page-in recount runs EA's count with the stored-type hook bypassed; the mark stores only an equal type
const vt = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedVenueType.cs'), 'utf8');
if (!/sCbVenueBypass = true;\s*try \{ lot\.CalculateMetaAutonomyTypeAndConsiderAddingToPublicMetaObjects\(\); \} finally \{ sCbVenueBypass = false; \}/.test(vt)) { console.log('FAIL CbVenueRecount: EA count with the hook bypassed'); process.exit(1); }
if (!/return ours == ea && ours > 0/.test(vt)) { console.log('FAIL CbCountedVenueType: store only when our count equals EA\'s'); process.exit(1); }
console.log('untagged venue pinned and recounted ok');

// docs/370 §43.6 G6/G7: the day replay runs after the census line, only for a page-in that passed (rc 0), and the cleanup
// never runs for an unknown scope or the active household's lot
const pinLine = fin.indexOf('CbDiag("cloudedborn: pagein lot=0x"'), dayCall = fin.indexOf('if (rc == 0 && lot != null) { CbDayReplay(lot, id); if (!CxCatchUp(lot, id)) CbCatchUpFailed(id, ok, refill); }');
if (pinLine < 0 || dayCall < pinLine) { console.log('FAIL CbFinish: day replay must follow the census check'); process.exit(1); }
const cl = day.slice(day.indexOf('static string CbCleanupReplay('), day.indexOf('static FieldInfo sCbWindInst'));
const iUnk = cl.indexOf('if (active == null || Household.ActiveHousehold == null) return "unknown-scope'), iHh = cl.indexOf('lot.Household == Household.ActiveHousehold) return "household'), iLoop = cl.indexOf('foreach (GameObject item in lot.FindAllObjectsToClean())');
if (iUnk < 0 || iHh < 0 || iLoop < 0 || iUnk > iLoop || iHh > iLoop) { console.log('FAIL CbCleanupReplay: unknown-scope / household exits before the object loop'); process.exit(1); }
if (!cl.includes('if (runs <= 0) return "none";') || !cl.includes('CloudedCore.DailyRunsBetween(t0, SimClock.CurrentTicks, tph, 3.0)') || !cl.includes('if (item == null || item.InUse) continue;')) { console.log('FAIL CbCleanupReplay: only after a missed 3:00 run, in-use objects skipped'); process.exit(1); }
if (!/sCbBornT0 = SimClock\.CurrentTicks;/.test(born) || !/sCbEpoch\+\+; sCbBornT0 = -1;/.test(born)) { console.log('FAIL born clock: set at the mark, reset at world load'); process.exit(1); }
if (!day.includes('typeof(Bartending.BartendingVenueHelper).GetMethod("TurnOnAllLightsOnLot"') || !day.includes('SimClock.IsTimeBetweenTimes(data.HourOpen, data.HourClose)')) { console.log('FAIL CbBarReplay: EA open test and EA light switch'); process.exit(1); }
console.log('day replay (cleanup, flags, bar) after the check, household / unknown skip ok');

// docs/370 §43 lever 1: every destination hook pages the lot in before EA's body (VnDest / CbPageAll before *Orig), the mark,
// the vacant flag, the blocker list and the live scan all pass the venue switch to Decide.
const vn = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedVenues.cs'), 'utf8');
for (const [hook, orig] of [['RunHook', 'RunOrig'], ['InsertHook', 'InsertOrig'], ['CreateHook', 'CreateOrig'], ['RouteHook', 'RouteOrig'], ['SetLotHook', 'SetLotOrig'], ['ForSaleHook', 'ForSaleOrig'], ['ShowHook', 'ShowOrig']]) {
  const at = vn.indexOf(' ' + hook + '('), page = vn.indexOf(hook === 'ForSaleHook' ? 'CbPageAll(' : 'VnDest(', at), call = vn.indexOf(orig + '(', at);
  if (at < 0 || !(page > at && page < call)) { console.log('FAIL CloudedVenues ' + hook + ': page-in before ' + orig); process.exit(1); }
}
const bornSrc = born;
if (!bornSrc.includes('CloudedCore.Decide(f, vacantOn, VnOn())') || !bornSrc.includes('CloudedCore.VacantRow(f, vacantOn)') || !bornSrc.includes('CloudedCore.AllReasons(f, vacantOn, VnOn())') || !bornSrc.includes('CloudedCore.Decide(f, vac, VnOn())')) { console.log('FAIL CloudedBorn: mark, vacant flag, blockers and live scan pass VnOn()'); process.exit(1); }
if (!/static bool VnOn\(\) \{ return Instantiator\.kCloudedVenues && ShortcutOn\("cloudedborn"\); \}/.test(vn) || !vn.includes('if (lot == null || !VnOn() ||')) { console.log('FAIL CloudedVenues: hooks gated by kCloudedVenues'); process.exit(1); }
console.log('venue destination hooks page in first ok');

// docs/370 §35: the round trip names each differing lot's classes against the mark (rerun6 ip: 113/105 with no class named),
// so the mark's classes must outlive the page-in check (cleared only at the next mark).
const trip = body('static string CbRoundTrip(');
// §82.1: every page-in check is recorded for the no-reload round trip, cleared at the mark, failed by a catch-up failure
if (!born.includes("sCbPageIn[id] = k.Rc == 0 || k.Rc == -21 ? ok : false;") || !born.includes('CbSnapClear(); sCbPageIn.Clear();') || !trip.includes('sCbPageIn.ContainsKey(lot.LotId)') || !trip.includes('sCbReloaded ? sCbReloadIn[lot.LotId] : sCbPageIn[lot.LotId]') || !readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCatchUp.cs'), 'utf8').includes('if (sCbPageIn.ContainsKey(id)) sCbPageIn[id] = false;')) { console.log('FAIL CbRoundTrip §82.1: page-in verdict wiring'); process.exit(1); }
if (!trip.includes('"cloudedborn: roundtrip-diff lot=0x"') || !trip.includes('CloudedCore.ClassDiff(mark, st.Classes)') || /sCbMarkClasses\.Remove\(/.test(born)) { console.log('FAIL CbRoundTrip: differing lots must log roundtrip-diff with the mark classes kept for the session'); process.exit(1); }
// §87: the save compare drops, on each side, the ids the other side holds as Sim content (c1205c11 TrashPile floor -> hand)
if (!trip.includes('CloudedCore.CensusWithout(a.Rt, a.RtIds, b.SimIds, out ma), cb = CloudedCore.CensusWithout(b.Rt, b.RtIds, a.SimIds, out mb)') || !trip.includes('CloudedCore.RoundTripSame(a.Count + a.Outside, a.Held, ca, a.Inv, b.Count + b.Outside, b.Held, cb, b.Inv)') || !born.includes('s.SimIds.Add(g.ObjectId.Value)') || !born.includes('s.RtIds.Add(g.ObjectId.Value)')) { console.log('FAIL CbRoundTrip §87: the save compare must leave out objects Sim-held at the other end, by id'); process.exit(1); }
// §89: a lot whose page-in check is still queued is pending, never judged by its row (c13 rerun2: roundtrip before arch-twins);
// the harness wait (CloudedBornLeft) covers the queued checks too
if (!born.includes('static bool CbNotDone(ulong id) { return CbIndex(id) >= 0 || sCbChecks.Exists(c => c.Id == id); }') || !trip.includes('if (CbNotDone(lot.LotId)) { pending++; continue; }')
  || !born.includes('return n < 0 ? n : n + (sCbFreezeChecks ? 0 : sCbChecks.Count);')) { console.log('FAIL CbRoundTrip: a lot with a queued page-in check must count pending (CbNotDone) and CloudedBornLeft must wait for it'); process.exit(1); }
console.log('round trip names differing classes ok');

// docs/370 §37: every clouded diag line goes out whole (split pieces, never cut at 470), the level diff rides on the differs and
// roundtrip-diff lines, and the round trip ends with the summary line.
const diagBody = born.slice(born.indexOf('static void CbDiag('), born.indexOf('static void CbDiag(') + 200);
if (!diagBody.includes('DiagPieces(s, CloudedCore.kDiagMax)')) { console.log('FAIL CbDiag must split with DiagPieces'); process.exit(1); }
for (const t of ['CbDiag("cloudedborn: roundtrip-diff lot=', 'CbDiag("cloudedborn: differs lot=', 'CbDiag("cloudedborn: pagein lot=0x" + id.ToString("X16") + " why=" + k.Why', 'CbDiag("cloudedborn: kept lot=', 'CbDiag("cloudedborn: arch-twins lot=', 'CbDiag(l);', 'CbDiag(CloudedCore.Summary(', '" leveldiff "'])
  if (!born.includes(t)) { console.log('FAIL CloudedBorn lost a whole-line diag: ' + t); process.exit(1); }
if (/DiagLine\("cloudedborn: (roundtrip-diff|differs|kept|arch-twins|foreign) /.test(born)) { console.log('FAIL a long clouded diag line bypasses CbDiag (470 cap)'); process.exit(1); }
console.log('clouded diag lines whole + summary ok');
// docs/370 §38 G1: a layer twin's world-builder data (keyed by its world-file id) moves to the kept twin before the drop; a
// conflict or unreadable data keeps the layer copy (differs). Without it a kept Stairs loses its world-file mIsHidden.
const dropFn = body('static List<ObjectGuid> CbDropArchTwins(');
const rk = dropFn.indexOf('CbRekeyWbd(lot, g.ObjectId, arch[pair[i]].ObjectId)'), add = dropFn.indexOf('dropped.Add(g.ObjectId)');
if (!(rk >= 0 && rk < add) || !dropFn.includes('if (rk < 0) { wbdKept++; continue; }')) { console.log('FAIL CbDropArchTwins: re-key world-builder data before the drop, keep the copy on conflict'); process.exit(1); }
console.log('architecture twin world-builder data re-keyed before the drop ok');

// docs/370 §38 G9/G10: the twin drop does not skip a lot a household moved into after its page-in (the drop restores vanilla);
// a household found on a still-born lot is never cleared and is logged (household-born).
if (/lot\.Household != null\) return dropped;/.test(dropFn)) { console.log('FAIL CbDropArchTwins skips household move-in lots (duplicate Stairs stay)'); process.exit(1); }
// clouded-integ-1205b: NPC homes (born under unloaddesim) page in once the active household is known; unknown state refuses unlogged
if (!clear.includes('"cloudedborn: household-born lot=0x"') || !/if \(!CloudedCore\.BornHouseholdPageIn\(lot\.Household != null, hhKnown, lot\.Household == ah, lot == LotManager\.ActiveLot\)\) \{[^\n]*return -7; \}/.test(clear)
    || !clear.includes('if (lot.Household != null && !hhKnown) return -7;')) { console.log('FAIL CbClearEnsure: household lot must stay untouched and be logged'); process.exit(1); }
console.log('household move-in twin drop and household-born log ok');

// docs/370 §41: the mark decides pins by hooks (CldHookPin), the page-in kinds (REC / ENG / ENSURE) come from the classifier.
const cen = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCensus.cs'), 'utf8');
if (!cen.includes('string pin = sCldLiftWb >= 0 ? CldHookPin(g, aptUnit, out key) : CldPinOf(g, out key);') || !cen.includes('"cloudedhooks: disagree type="')) { console.log('FAIL mark not wired to the hook classifier'); process.exit(1); }
if (!born.includes('CbArchObj(GameObject g) { return CloudedCore.Has(CldHooksOf(g.GetType()), CloudedCore.kRuleRec)') || !born.includes('CloudedCore.kRuleEng)) l.Add(g);') || !born.includes('CloudedCore.kRuleEnsure)) l.Add(g);')) { console.log('FAIL page-in kinds not by hook'); process.exit(1); }
console.log('hook classifier wired (mark + page-in) ok');

const shs = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'ScriptHotSpots.cs'), 'utf8'); const gh = shs.slice(shs.indexOf('public static void GrowHook()'));
if (gh.indexOf('CbWildflowerPick(') < 0 || gh.indexOf('CbWildflowerPick(') > gh.indexOf('GrowOrig();') || !day.includes('CbIndex(lots[0]) < 0 || !Wildflower.CanSpawnWildflowers()) return;')) { console.log('FAIL wildflower spring pick: page the born lot in before EA places the flower'); process.exit(1); }
console.log('wildflower spring pick pages in first ok');

// mutations: each must turn the selftest red (proves the tests see the rule)
const core = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCore.cs'), 'utf8');
// docs/370 §54: the catch-up skips the household lot and an unknown scope before it fires anything, fires object alarms only,
// removes a one-shot before its callback (as AlarmManager.Simulate), never replays a yielding alarm, and is switch-gated.
const cu = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCatchUp.cs'), 'utf8');
const cuRun = cu.slice(cu.indexOf('static string CxRun('), cu.indexOf('static string CxCheck('));
const iU = cuRun.indexOf('if (Household.ActiveHousehold == null) return'), iH = cuRun.indexOf('lot.Household == Household.ActiveHousehold) return'), iR = cuRun.indexOf('CloudedCore.CatchUpRun(');
if (iU < 0 || iH < 0 || iR < 0 || iU > iR || iH > iR) { console.log('FAIL CxRun: unknown-scope / household exits before the replay'); process.exit(1); }
if (!cuRun.includes('if (owner == null || owner is Sim) continue;') || !cuRun.includes('((byte)sCxData.GetValue(t) & 0x40) == 0')) { console.log('FAIL CxRun: object alarms only, no yielding alarm'); process.exit(1); }
const iRm = cuRun.indexOf('if (a.PeriodH <= 0) mgr.RemoveAlarm((AlarmHandle)a.Key);'), iCb = cuRun.indexOf('try { cb(); }');
if (iRm < 0 || iCb < 0 || iRm > iCb) { console.log('FAIL CxRun: a one-shot is removed before its callback'); process.exit(1); }
if (!/static bool CxOn\(\) \{ return Instantiator\.kCloudedCatchUp && ShortcutOn\("cloudedcatchup"\) && ShortcutOn\("cloudedborn"\); \}/.test(cu) || !cu.includes('return lot == null || !CxOn() || !CxCatchUp(')) { console.log('FAIL CloudedCatchUp: gated by kCloudedCatchUp + cloudedborn'); process.exit(1); }
// docs/376 GC-9: the alarm park is gated by its own switch under catch-up, and the catch-up snapshot marks lot-local alarms once
const ap = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedAlarmPark.cs'), 'utf8');
if (!/internal static bool ApOn\(\) \{ return Instantiator\.kCloudedAlarmPark && CxOn\(\); \}/.test(ap) || !cu.includes('bool once = name == null && ApOnce(cb, owner, lot);') || !cu.includes('a.Once = once;')) { console.log('FAIL CloudedAlarmPark: gate or catch-up wiring'); process.exit(1); }
const gn = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedGeneric.cs'), 'utf8');
{ const iC = gn.indexOf('int ci = GnClassInit(f.DeclaringType);'), iV = gn.indexOf('try { v = f.GetValue(null); }');
  if (iC < 0 || iV < 0 || iC > iV || !gn.includes('if (ci == 0) continue;') || !gn.includes('if (sGnStaticFail != null) return sGnStaticFail;')) { console.log('FAIL CloudedGeneric: static read must check class init first (never run a mod static constructor)'); process.exit(1); } }
if (!gn.includes('if (ApTargetLocal(cb.Target, g, lot) && (!f.ParkOn || ApReach(cb) == null)) f.AlarmsLocal++;')) { console.log('FAIL CloudedGeneric: alarm facts not on the GC-9 verdict'); process.exit(1); }
if (!ap.includes('if (g == null || g is Sim) return false;')) { console.log('FAIL CloudedAlarmPark: a Sim target must never park'); process.exit(1); }
for (const k of ['"Plant.EvaluatePlantGrowth"', '"HarvestPlant.DeleteHarvestablesEnd"', '"PreparedFood.ForceSpoil"']) if (!cu.includes(k)) { console.log('FAIL CloudedCatchUp allow list lacks ' + k); process.exit(1); }
console.log('catch-up gated, household / unknown skip, one-shot order ok');

const mutants: [string, string, string][] = [
  ['apt slots ignore the NPC door / elevator gate', 'return residential && publicRoom && (npcDoor || elevator);', 'return residential && publicRoom;'],
  ['apt slots need both NPC door and elevator', 'return residential && publicRoom && (npcDoor || elevator);', 'return residential && publicRoom && npcDoor && elevator;'],
  ['apt slots on community lots', 'return residential && publicRoom && (npcDoor || elevator);', 'return publicRoom && (npcDoor || elevator);'],
  ['oow cleanup destroys every out-of-world object', 'return deletableOow && !interactionsDisabled && !inInventory ? kOowDestroy : kOowKeep;', 'return kOowDestroy;'],
  ['oow cleanup keeps loose toys', 'return deletableOow && !interactionsDisabled && !inInventory ? kOowDestroy : kOowKeep;', 'return kOowKeep;'],
  ['oow cleanup touches Sims', 'if (sim) return kOowKeep;', 'if (false) return kOowKeep;'],
  ['oow cleanup destroys inventory items', 'if (inventoryParent) return heldUmbrella ? kOowKeep : kOowStow;', 'if (inventoryParent) return kOowDestroy;'],
  ['oow cleanup destroys parented', 'if (parented) return kOowParented;', 'if (parented) return kOowDestroy;'],
  ['ruled spirit drops marked content', 'if (Count(now, c) > Count(mark, c))', 'if (Count(now, c) > 0)'],
  ['ruled away car adds a twin', 'if (Count(mark, c) <= Count(now, c)) continue;', 'if (Count(mark, c) < 0) continue;'],
  ['rt base ignores the reload', 'if (!reloaded) return pagedIn ? kRtPageIn : kRtRow;', 'if (false) return pagedIn ? kRtPageIn : kRtRow;'],
  ['rt base no-reload page-in falls to the row', 'if (!reloaded) return pagedIn ? kRtPageIn : kRtRow;', 'if (!reloaded) return kRtRow;'],
  ['rt base no-reload never-paged lot skips the row', 'if (!reloaded) return pagedIn ? kRtPageIn : kRtRow;', 'if (!reloaded) return kRtPageIn;'],
  ['rt base reload takes a pre-save page-in', 'return reloadIn ? kRtPageIn : kRtRow;', 'return reloadIn || pagedIn ? kRtPageIn : kRtRow;'],
  ['rt base born lot skips its page-in', 'return reloadIn ? kRtPageIn : kRtRow;', 'return kRtRow;'],
  ['rt same ignores held objects in the count', 'if (countA - heldA != countB - heldB ||', 'if (countA != countB ||'],
  ['rt same skips the inventory contents', 'for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;', ''],
  ['rt same skips the census', '|| censusA != censusB ||', '||'],
  ['CC override no longer pins', 'if (!l.Known && (l.Statics > 0 || l.Instance > 0 || l.Cctor))', 'if (false)'],
  ['unknown H3 default not PIN', 'H3(kRulePin, "BotShopRegister"', 'H3(kRuleWhole, "BotShopRegister"'],
  ['RP always lifted', 'h.Pins = !(lifts && PinLifted(h.Key, wbKnown, spawnerQuiet));', 'h.Pins = false;'],
  ['Platform not REC', '{ "Stairs", "Pool", "Platform" }', '{ "Stairs", "Pool" }'],
  ['drop keeps unrecorded copies', 'Array.IndexOf(recordIds, layerIds[i]) < 0', 'Array.IndexOf(recordIds, layerIds[i]) >= 0'],
  ['§48 replay keys not lifted', 'case "StereoCommunity": case "BuffetTable": case "PoolBar": case "BarProfessional": case "VelvetRopes": case "TreasureChestEP10": return true;', ''],
  ['untagged venue not refused', 'f.PurchasableVenue, f.UntaggedVenue, f.TombOrShell', 'f.PurchasableVenue, kNo, f.TombOrShell'],
  ['resort lifted', 'venuesLater && f.Resort == kNo) continue;   // venue', 'venuesLater && f.Resort != kUnknown) continue;   // venue'],
  ['daily run at t1 not counted', 'return (int)(Math.Floor(h1 / 24.0) - Math.Floor(h0 / 24.0));', 'return (int)(Math.Ceiling(h1 / 24.0) - Math.Ceiling(h0 / 24.0));'],
  ['daily run hour ignored', 'double h0 = (double)t0 / tph - hourOfDay, h1 = (double)t1 / tph - hourOfDay;', 'double h0 = (double)t0 / tph, h1 = (double)t1 / tph;'],
  ['B2 apartment unit lifted without the stub', 'if (rule[i] == kTombOrShell && f.DesimClear == kYes && f.ApartmentUnit == kYes) continue;', 'if (rule[i] == kTombOrShell && f.ApartmentUnit == kYes) continue;'],
  ['create: own op reported', 'if (!alive || own) return kCdDrop;', 'if (!alive) return kCdDrop;'],
  ['create: Sim walk-on read as native create', 'return simsOn > 0 ? 0 : 2;', 'return 2;'],
  ['create: plumbing frame named as creator', 'if (!plumbing) return Tok(', 'if (true) return Tok('],
  ['create: unplaced object never dropped', 'return age >= maxAge ? kCdDrop : kCdWait;', 'return kCdWait;'],
  ['kept spawn off-query counted', 'native - rand - keptSeen - keptOff -', 'native - rand - keptSeen -'],
  ['§47 stray gnome not pinned', 'Add(m, kRulePin, "H6", "stray gnome")', 'Add(m, kRuleWF, "H6", "stray gnome")'],
  ['§47 jump replay not lifted', 'case "HorseJump": return true;   // §60', 'case "HorseJump": return false;   // §47'],
  ['§47 buffet/jump not RP', 'H3(kRuleRp, "BuffetTable", "HorseJump");', 'H3(kRuleWF, "BuffetTable", "HorseJump");'],
  ['§47 B3 gym count off by one', 'if (c[kCGym] >= t[kTGym]) return kMtGym;', 'if (c[kCGym] > t[kTGym]) return kMtGym;'],
  ['§47 B3 park with rabbit hole', 'c[kCPark] >= t[kTPark] && c[kCRabbitHole] == 0', 'c[kCPark] >= t[kTPark]'],
  ['§47 B4 present type still paged', 'Array.IndexOf(worldTypes, rowType[i]) >= 0;', 'Array.IndexOf(worldTypes, rowType[i]) < -1;'],
  ['§47 B4 always-missing ignored', 'bool present = Array.IndexOf(alwaysMissing, rowType[i]) < 0 &&', 'bool present ='],
  ['§47 B4 zero lot id paged', 'if (rowLot[i] == 0 || r.Contains', 'if (r.Contains'],
  ['ownables lifted without the switch', 'case "Crib": return OwnablesLift;', 'case "Crib": return true;'],
  ['§63 small replays lifted without the switch', 'return SmallReplaysLift;', 'return true;'],
  ['§77 time portal lifted without the switch', 'return TimePortalLift;', 'return true;'],
  ['§77 time portal init replayed before EA ran', 'return initTravel >= 0;', 'return true;'],
  ['§63 shell record read on a lever 3c row', 'return ext != ~0u && (ext & kExtRowCwt) == 0 && (ext & kExtPenthouse) != 0;', 'return ext != ~0u && (ext & kExtPenthouse) != 0;'],
  ['§63 future replays lifted without the switch', 'case "HoloGraphicPlantObject": return FutureReplaysLift;', 'case "HoloGraphicPlantObject": return true;'],
  ['§63 horse jump re-cloud row linked', 'newGame || (switchOn && (rowFlags & kFlagPaged) == 0)', 'newGame || switchOn'],
  ['§63 horse jump switch ignored', 'newGame || (switchOn && (rowFlags & kFlagPaged) == 0)', 'newGame || (rowFlags & kFlagPaged) == 0'],
  ['proxy: unserved pin born', 'if (p == null || !Served(p)) return false;', 'if (p == null) return false;'],
  ['proxy: owned-elsewhere vehicle served', 'pinKey == "resident vehicle" ||', 'pinKey.EndsWith("vehicle") ||'],
  ['proxy: lead ignored', 'return MinutesUntil(nowHour, startHour, endHour) <= leadMinutes;', 'return MinutesUntil(nowHour, startHour, endHour) <= 0;'],
  ['proxy: midnight window', 'h >= start || h < end', 'h >= start && h < end'],
  ['resident vehicle released', 'if (resident) return "resident vehicle";', 'if (false) return "resident vehicle";'],
  ['ownables pin again', 'H3(kRuleRp, "Vehicle", "BikeRack", "Crib");', 'H3(kRulePin, "Vehicle", "BikeRack", "Crib");'],
  ['keep: other pins ignored', 'if (pins[i] && !keep[i]) return null;', 'if (false) return null;'],
  ['keep: children not kept', 'if (keep[p] && !keep[i]) { keep[i] = true; grew = true; }', ''],
  ['keep: off-lot link allowed', 'if (p < -1 || p >= n) { if (keep[i]) return null; continue; }', 'if (p < -1 || p >= n) continue;'],
  ['keep: whole lot accepted', 'return kept < n ? keep : null;', 'return keep;'],
  ['role giver pins residential', 'if (community && HasIface(ifaces, "IRoleGiver"))', 'if (HasIface(ifaces, "IRoleGiver"))'],
  ['H7 role-giver class pins residential', '&& (community || !RoleGiverClass(l.Name))', ''],
  ['proxy: wrap cover ignored', 'if (a > b) maxWrapE', 'if (false) maxWrapE'],
  ['proxy: window end not widened', 'Math.Ceiling(end * 4) + 1', 'Math.Ceiling(end * 4)'],
  ['keep: urnstone kind', 'pinKey == "rabbit hole" || pinKey == "role giver"', 'pinKey != null'],
  ['S3 save never waits', 'return !travel && pending > 0 && frames < kSaveDrainFrames;', 'return false;'],
  ['S3 travel save waits', 'return !travel && pending > 0', 'return pending > 0'],
  ['S3 replay forced twice', 'return lotInWorld && !replayed;', 'return lotInWorld;'],
  ['catch-up day alarm phase from its set time', 'if (periodH > 0 && periodH % 24.0 == 0)', 'if (false)'],
  ['class init flag ignored', "if ((rd(vt + 0x18) & 2) == 0) return 0;", ''],
  ['class init no-vtable read as ran', 'return any ? 1 : 0;', 'return 1;'],
  ['GC-9 park ignored', '!f.ParkOn, f.ParkOn ? "park"', 'true, f.ParkOn ? "park"'],
  ['GC-9 once fires every period', 'if (due.Once) while (due.Next <= dtH) due.Next += due.PeriodH;', ''],
  ['GC-9 once chain replayed', 'if (a.Once) continue;', ''],
  ['GC-9 static store local', 'if (op == "stsfld")', 'if (op == "never")'],
  ['GC-9 walk cap ignored', 'if (depth + 1 > maxDepth || seen.Count >= maxMethods)', 'if (false)'],
  ['catch-up added alarm counts from now', 'a.Off = tau; a.Next = CatchUpFirst(a.LeftH, a.PeriodH, tau, dtH);', 'a.Off = dtH; a.Next = CatchUpFirst(a.LeftH, a.PeriodH, dtH, dtH);'],
  ['catch-up cap ignored', 'if (fires >= cap) { capped = true; break; }', ''],
  ['§59 tombs lifted without the bit', 'return (SpecialLift & kSpTombs) != 0;', 'return true;'],
  ['§59 festival marker lifted with tombs', 'case "SeasonalLotMarker": return (SpecialLift & kSpFestivals) != 0;', 'case "SeasonalLotMarker": return (SpecialLift & kSpTombs) != 0;'],
  ['§59 apartment rule 16 lifted by tombs', 'return (SpecialLift & kSpTombs) != 0 && f.ApartmentUnit == kNo;', 'return (SpecialLift & kSpTombs) != 0 && f.ApartmentUnit != kYes;'],
  ['§59 special pins not lifted', '|| SpecialLifted(h.Key)));', '));'],
  ['§59 named warp ignored', 'if (namedWarp) return "named warp";', ''],
  ['§59 adventure key ignored', 'if (adventureKey && (SpecialLift & kSpTombKeys) == 0) return "adventure key";', ''],
  ['§59.7 treasure lift ignored', 'return treasure && (SpecialLift & kSpTreasure) == 0 ? "tomb treasure roll" : null;', 'return treasure ? "tomb treasure roll" : null;'],
  ['§59.4 tomb keys never served', 'if (adventureKey && (SpecialLift & kSpTombKeys) == 0) return "adventure key";', 'if (adventureKey) return "adventure key";'],
  ['§59.4 adv-key row never due', 'return rowExt != ~0u && (rowExt & kExtAdvKeys) != 0;', 'return false;'],
  ['§59.4 adv-key due on no row', 'return rowExt != ~0u && (rowExt & kExtAdvKeys) != 0;', 'return (rowExt & kExtAdvKeys) != 0;'],
  ['§59.5 non-ASCII key stored', "foreach (char c in k) if (c < ' ' || c > '~') return false;", ''],
  ['§59.5 key length unchecked', 'if (string.IsNullOrEmpty(k) || k.Length >= kAdvKeyLen) return false;', 'if (string.IsNullOrEmpty(k)) return false;'],
  ['§59 treasure roll ignored', 'return treasure && (SpecialLift & kSpTreasure) == 0 ? "tomb treasure roll" : null;', 'return null;'],
  ['§59 festival not paged', 'if (festival) return true;', ''],
  ['§59 dive switch ignored', 'if (dive && (lift & kSpDive) == 0) return true;', ''],
  ['§59 lifeguard ignored', 'return beach && ((lift & kSpBeach) == 0 || lifeguards);', 'return beach && (lift & kSpBeach) == 0;'],
  ['catch-up alarms not moved', 'shifts[a.Key] = want - a.LeftH;', 'shifts[a.Key] = 0;'],
  ['§84 Sim inventory counted as lot-held', 'if (carriedBySim || (inInventory && ownerIsSim)) return kHeldSim;', 'if (carriedBySim) return kHeldSim;'],
  ['§84 carried object counted as lot content', 'if (carriedBySim || (inInventory && ownerIsSim)) return kHeldSim;', 'if (inInventory && ownerIsSim) return kHeldSim;'],
  ['§85 global-manager item counted as in the vector', 'return manager != 0 && manager != global; }', 'return manager != global; }'],
  ['§85 every held item counted as in the vector', 'return manager != 0 && manager != global; }', 'return true; }'],
  ['§58 settle without cap','&& tries >= 0 && tries < kSettleMaxTries;', '&& tries >= 0;'],
];
let killed = 0;
// docs/370 §58 (from e34add8a0): a first-try -7 that is only a lag settles uncounted before the counted failure; the forced
// retry stays the ceiling with its own line (the no-cap mutation is in the list above)
{
  const clear2 = body('static int CbClearEnsure(');
  const settle = pageIn.indexOf('CloudedCore.SettleWait('), counted = pageIn.indexOf('sCbFails[id] = ++f;');
  if (!(settle >= 0 && settle < counted) || !pageIn.includes('rc = CbClearEnsure(id, out lag);') || !pageIn.includes('"cloudedborn: pagein-forced-retry lot=0x"')
    || !clear2.includes('if (tries == 0) lag = CloudedCore.kLagView;') || !clear2.includes('{ lag = CloudedCore.kLagDestroy; return -7; }')) {
    console.log('FAIL CbPageIn / CbClearEnsure: a lag must settle before the counted failure, the forced retry logs its own line'); process.exit(1);
  }
  console.log('first-try lag settles uncounted ok');
}
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) { console.log('FAIL mutant anchor missing: ' + name); process.exit(1); }
  const mf = join(out, 'CloudedCore.mutant.cs'), me = join(out, 'cloudedcensus-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, join(import.meta.dirname, 'CloudedCensusTest.cs'), mf, join(ROOT, 'mods', 'ts3fixes', 'src', 'UnloadDesimCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypesCore.cs')], { stdio: 'ignore' });
  try { execFileSync(me, [], { stdio: 'ignore' }); console.log('FAIL mutant survived: ' + name); } catch { killed++; }
}
if (killed !== mutants.length) process.exit(1);
console.log(`mutations killed ${killed}/${mutants.length}`);
// docs/370 §66 R4: mutation - RecloudDecide without the Occupied fact (an NPC home whose residents are not instantiated
// re-clouds) must FAIL the test above.
{
  const core = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCore.cs'), 'utf8');
  const from = 'kHouseboat, kOccupied, kSimsOn, kHouseholdNear, kSelectedNear', to = 'kHouseboat, kSimsOn, kHouseholdNear, kSelectedNear';
  const fromV = 'f.Houseboat, f.Occupied, f.SimsOn, f.HouseholdNear, f.SelectedNear', toV = 'f.Houseboat, f.SimsOn, f.HouseholdNear, f.SelectedNear';
  if (!core.includes(from) || !core.includes(fromV)) { console.log('FAIL R4 mutation not applied (RecloudDecide text moved)'); process.exit(1); }
  const msrc = join(out, 'cloudedcensus-mut-r4.cs'), mexe = join(out, 'cloudedcensus-mut-r4.exe');
  writeFileSync(msrc, core.replace(from, to).replace(fromV, toV));
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${mexe}`, join(import.meta.dirname, 'CloudedCensusTest.cs'), msrc, join(ROOT, 'mods', 'ts3fixes', 'src', 'UnloadDesimCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypesCore.cs')], { stdio: 'pipe' });
  let failed = false;
  try { execFileSync(mexe, [], { stdio: 'pipe' }); } catch { failed = true; }
  if (!failed) { console.log('FAIL R4 mutation (NPC home re-clouds) PASSED - the test does not guard it'); process.exit(1); }
  console.log('R4 mutation (no Occupied fact in RecloudDecide): FAIL as expected');
}

// docs/370 §42 D10: R4 lifts only through DesimClear, which only RcFacts sets, only with unloaddesim on and the household walk
// complete and clear; RecloudOut then calls ClearArea and holds the page-out while a Sim instance is still on the lot.
{
  const core = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCore.cs'), 'utf8');
  const from = 'if (f.DesimClear == kYes && UnloadDesimCore.Lifts(rule[i])) continue;   // docs/370 §42 (D10)', to = 'if (UnloadDesimCore.Lifts(rule[i])) continue;   // docs/370 §42 (D10)';
  if (!core.includes(from)) { console.log('FAIL D10 mutation anchor missing (RecloudDecide DesimClear gate)'); process.exit(1); }
  const msrc = join(out, 'cloudedcensus-mut-d10.cs'), mexe = join(out, 'cloudedcensus-mut-d10.exe');
  writeFileSync(msrc, core.replace(from, to));
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${mexe}`, join(import.meta.dirname, 'CloudedCensusTest.cs'), msrc, join(ROOT, 'mods', 'ts3fixes', 'src', 'UnloadDesimCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypesCore.cs')], { stdio: 'pipe' });
  let failed = false;
  try { execFileSync(mexe, [], { stdio: 'pipe' }); } catch { failed = true; }
  if (!failed) { console.log('FAIL D10 mutation (R4 lifted without DesimClear) PASSED - the test does not guard it'); process.exit(1); }
  const rcs = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedRecloud.cs'), 'utf8');
  const need: [string, string][] = [
    ['UdOn gate', 'ud = UdOn();'],
    ['DesimClear only with the switch and a clear household walk', 'if (ud) f.DesimClear = house ? CloudedCore.kNo : CloudedCore.kYes;'],
    ['household walk runs with the switch', 'if (f.SimRefers == CloudedCore.kNo || ud)'],
    ['household Sims still refuse open interactions', '!(ud && !UdPlayer(s) && ('],
    ['ClearArea before the page-out', 'ClearArea(lot, "recloud", false, out refs)'],
    ['page-out waits for the Sim instances to leave', 'why = "desim in flight (retry)"'],
  ];
  for (const [n, t] of need) if (!rcs.includes(t)) { console.log('FAIL D10 re-cloud wiring: ' + n); process.exit(1); }
  console.log('D10 mutation (R4 lifted without DesimClear): FAIL as expected; re-cloud desim wiring ok');
}

// docs/370 §43: a first-try -7 that is only a lag waits uncounted (SettleWait); the forced retry stays the ceiling with its own
// line. Mutation: SettleWait without the cap (a real foreign lot would never reach the counted path) must FAIL the test above.
{
  const core = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCore.cs'), 'utf8');
  const from = '&& tries >= 0 && tries < kSettleMaxTries;', to = '&& tries >= 0;';
  if (!core.includes(from)) { console.log('FAIL settle mutation anchor missing (SettleWait cap)'); process.exit(1); }
  const msrc = join(out, 'cloudedcensus-mut-settle.cs'), mexe = join(out, 'cloudedcensus-mut-settle.exe');
  writeFileSync(msrc, core.replace(from, to));
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${mexe}`, join(import.meta.dirname, 'CloudedCensusTest.cs'), msrc, join(ROOT, 'mods', 'ts3fixes', 'src', 'UnloadDesimCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypesCore.cs')], { stdio: 'pipe' });
  let failed = false;
  try { execFileSync(mexe, [], { stdio: 'pipe' }); } catch { failed = true; }
  if (!failed) { console.log('FAIL settle mutation (no cap) PASSED - the test does not guard it'); process.exit(1); }
  const page = body('static bool CbPageIn('), clear2 = body('static int CbClearEnsure(');
  const settle = page.indexOf('CloudedCore.SettleWait('), counted = page.indexOf('sCbFails[id] = ++f;');
  if (!(settle >= 0 && settle < counted) || !page.includes('rc = CbClearEnsure(id, out lag);') || !page.includes('"cloudedborn: pagein-forced-retry lot=0x"')
    || !clear2.includes('if (tries == 0) lag = CloudedCore.kLagView;') || !clear2.includes('{ lag = CloudedCore.kLagDestroy; return -7; }')) {
    console.log('FAIL CbPageIn / CbClearEnsure: a lag must settle before the counted failure, the forced retry logs its own line'); process.exit(1);
  }
  console.log('settle mutation (no cap): FAIL as expected; first-try lag settles uncounted ok');
}

// c1205c8 0x6C11001AFEEEF710: the "tomb" step threw TargetException (MethodInfo.Invoke on the swapped TombRoomManager methods),
// and the one try around the whole replay skipped every later step. Pinned: the tomb calls go through bound delegates, each
// step runs in CbReplayStep (logs `replay step <name> FAIL`, counts, never rethrows), and a failed step fails the census.
{
  const rd = (n: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', n), 'utf8');
  const srcs = { replay: rd('CloudedReplay.cs'), tomb: rd('CloudedTomb.cs'), special: rd('CloudedSpecial.cs'), born: rd('CloudedBorn.cs'), rc: rd('CloudedRecloud.cs') };
  type S = typeof srcs;
  const fn = (t: string, sig: string) => { const i = t.indexOf(sig); return i < 0 ? '' : t.slice(i, t.indexOf('\n        }', i)); };
  const isoCheck = (s: S): string[] => {
    const bad: string[] = [];
    const tombAfter = fn(s.tomb, 'static void CbTombAfter(');
    for (const m of ['DeleteExtraneousDesiredOpacityEntries', 'FogAppropriateRooms'])
      if (!tombAfter.includes(`((CbVoidFn)Bind(typeof(CbVoidFn), mgr, typeof(TombRoomManager).GetMethod("${m}", kCbAny)))();`)) bad.push(`tomb: ${m} not called through a bound delegate`);
    if (/\.Invoke\(mgr/.test(tombAfter)) bad.push('tomb: MethodInfo.Invoke on a swapped TombRoomManager method');
    const step = fn(s.replay, 'static void CbReplayStep(');
    if (!step.includes('try { f(); }') || !step.includes('fail++;') || !step.includes('"cloudedborn: replay step " + step + " FAIL "') || /throw/.test(step)) bad.push('CbReplayStep: must log FAIL, count and not rethrow');
    const ws = fn(s.replay, 'static int CbWorldStartReplay(');
    if (!ws || /\btry\b|catch \(|step = "/.test(ws) || !ws.includes('return fail;')) bad.push('CbWorldStartReplay: one shared try (steps not isolated)');
    const own = fn(s.replay, 'static void CbOwnablesReplay('), sp = fn(s.special, 'static void CbSpecialReplay(');
    if (/step = "|\btry\b/.test(own) || (own.match(/CbReplayStep\(id, /g) || []).length !== 3) bad.push('CbOwnablesReplay: Vehicle / BikeRack / Crib not isolated');
    if (/step = "|\btry\b/.test(sp) || (sp.match(/CbReplayStep\(id, /g) || []).length !== 4) bad.push('CbSpecialReplay: sub-steps not isolated');
    if ((s.born.match(/k\.ReplayFail = CbWorldStartReplay\(lot, k\.Flags\);/g) || []).length !== 2) bad.push('callers: replay failures not kept on the check');
    if (!s.born.includes('bool ok = k.ReplayFail == 0 && (refill ||')) bad.push('CbFinish: a failed replay step must fail the census');
    if (!s.rc.includes('bool equal = k.ReplayFail == 0 && RecloudCore.SameLines(')) bad.push('RcFinish: a failed replay step must fail the re-cloud census');
    return bad;
  };
  const base = isoCheck(srcs);
  if (base.length) { for (const b of base) console.log('FAIL ' + b); process.exit(1); }
  const mut: [string, keyof S, string, string][] = [
    ['tomb back to Invoke', 'tomb', '((CbVoidFn)Bind(typeof(CbVoidFn), mgr, typeof(TombRoomManager).GetMethod("FogAppropriateRooms", kCbAny)))();', 'typeof(TombRoomManager).GetMethod("FogAppropriateRooms", kCbAny).Invoke(mgr, null);'],
    ['step rethrows', 'replay', 'fail++;', 'fail++; throw;'],
    ['step does not count', 'replay', '                fail++;\r\n', ''],
    ['one try around the replay', 'replay', '            int fail = 0;\r\n            CbReplayStep(', '            int fail = 0;\r\n            try { } catch (Exception) { }\r\n            CbReplayStep('],
    ['special sub-steps share one step', 'special', '            CbReplayStep(id, "adventure keys", ref fail, delegate { CbAdvKeysReplay(lot); });\r\n', ''],
    ['census ignores a failed step', 'born', 'bool ok = k.ReplayFail == 0 && (refill ||', 'bool ok = (refill ||'],
    ['re-cloud census ignores a failed step', 'rc', 'bool equal = k.ReplayFail == 0 && RecloudCore.SameLines(', 'bool equal = RecloudCore.SameLines('],
  ];
  let k2 = 0;
  for (const [name, file, from, to] of mut) {
    const t = srcs[file].replace(/\r?\n/g, '\r\n');
    if (!t.includes(from)) { console.log(`FAIL replay-isolation mutation anchor missing: ${name}`); process.exit(1); }
    const m = { ...srcs, [file]: t.replace(from, to) } as S;
    if (isoCheck(m).length === 0) { console.log(`FAIL replay-isolation mutation survived: ${name}`); process.exit(1); }
    k2++;
  }
  console.log(`replay steps isolated, tomb via bound delegates ok; mutations killed ${k2}/${mut.length}`);
}

// c8 smoke: `clouded-catchup: lot=.. threw TargetException` (3 lots): CxRun read Timer.YieldRequired with PropertyInfo.GetValue,
// and get_YieldRequired is swapped (GameSpeed78 AzTimerHook). Pinned: EA's getter body read from mData (no Invoke, no hook side
// effect), a catch-up throw logs FAIL with its message and fails the lot's check, and EP-B sub-step throws reach the step runner.
{
  const rd = (n: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', n), 'utf8');
  const srcs = { cx: rd('CloudedCatchUp.cs'), born: rd('CloudedBorn.cs'), replay: rd('CloudedReplay.cs') };
  type S = typeof srcs;
  const fn = (t: string, sig: string) => { const i = t.indexOf(sig); return i < 0 ? '' : t.slice(i, t.indexOf('\n        }', i)); };
  const cxCheck = (s: S): string[] => {
    const bad: string[] = [];
    if (/YieldRequired"\)/.test(s.cx)) bad.push('catch-up: reflects the swapped get_YieldRequired');
    if (!s.cx.includes('((byte)sCxData.GetValue(t) & 0x40) == 0') || !s.cx.includes('sCxData = tt.GetField("mData", kInstAll);')) bad.push('catch-up: yield flag not read from mData');
    if (!s.cx.includes('catch (Exception x) { r = "FAIL " + x.GetType().Name + ": " + x.Message; }')) bad.push('catch-up: throw not logged as FAIL with its message');
    if (!s.cx.includes('.StartsWith("FAIL ")')) bad.push('catch-up: failure not returned to CbFinish');
    const f = fn(s.cx, 'static void CbCatchUpFailed(');
    if (!f.includes('PatchCounters()[6010]++') || !f.includes('sCbReloadIn[id] = false') || !f.includes('sRcBorn.Remove(id)') || !f.includes('"cloudedborn: differs lot=0x"')) bad.push('CbCatchUpFailed: check not failed');
    if (!s.born.includes('if (!CxCatchUp(lot, id)) CbCatchUpFailed(id, ok, refill);')) bad.push('CbFinish: catch-up failure ignored');
    const epb = fn(s.replay, 'static void CbReplayEpB(');
    if (!epb.includes('catch (Exception x) { throw new InvalidOperationException(step + ": "') || /DiagLine\("cloudedborn: replay lot=/.test(epb)) bad.push('EP-B: sub-step throw swallowed in the old line form');
    return bad;
  };
  const base = cxCheck(srcs);
  if (base.length) { for (const b of base) console.log('FAIL ' + b); process.exit(1); }
  const mut: [string, keyof S, string, string][] = [
    ['yield back to the swapped getter', 'cx', '((byte)sCxData.GetValue(t) & 0x40) == 0', '!(bool)tt.GetProperty("YieldRequired").GetValue(t, null)'],
    ['catch-up throw silent', 'cx', 'r = "FAIL " + x.GetType().Name + ": " + x.Message;', 'r = "threw " + x.GetType().Name;'],
    ['catch-up result dropped', 'born', 'if (!CxCatchUp(lot, id)) CbCatchUpFailed(id, ok, refill);', 'CxCatchUp(lot, id);'],
    ['catch-up fail keeps the D3 baseline', 'cx', 'sRcBorn.Remove(id);', ''],
    ['EP-B swallows', 'replay', 'catch (Exception x) { throw new InvalidOperationException(step + ": " + x.GetType().Name + ": " + x.Message, x); }', 'catch (Exception x) { DiagLine("cloudedborn: replay lot=0x" + step + x.Message); }'],
  ];
  let k3 = 0;
  for (const [name, file, from, to] of mut) {
    if (!srcs[file].includes(from)) { console.log(`FAIL catch-up mutation anchor missing: ${name}`); process.exit(1); }
    if (cxCheck({ ...srcs, [file]: srcs[file].replace(from, to) } as S).length === 0) { console.log(`FAIL catch-up mutation survived: ${name}`); process.exit(1); }
    k3++;
  }
  console.log(`catch-up yield via mData, failures logged + check failed ok; mutations killed ${k3}/${mut.length}`);
}

// bp-publicroom c1205c10 (Bridgeport, 21 play-flow page-ins): EA's ReplaceWithCorrectInstanceIfNecessary made a new data object
// whose LotCurrent comes a pass later, so the replay's readers and destroy missed it and it settled on the lot (11 lots wbd-pending
// rc=-21). Pinned: data objects new since the replace are this lot's (readers + destroy). The mark derives ApartmentUnit with EA's
// UpdateVirtualResidentialSlots formula (the flag is set after the new-game mark), and the apartment step re-derives the flag first.
{
  const rd = (n: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', n), 'utf8').replace(/\r?\n/g, '\r\n');
  const srcs = { replay: rd('CloudedReplay.cs'), census: rd('CloudedCensus.cs') };
  type S = typeof srcs;
  const fn = (t: string, sig: string) => { const i = t.indexOf(sig); return i < 0 ? '' : t.slice(i, t.indexOf('\r\n        }', i)); };
  const wbCheck = (s: S): string[] => {
    const bad: string[] = [];
    const wb = fn(s.replay, 'static void CbWorldBuilderReplay(');
    const iPre = wb.indexOf('pre[o.ObjectId] = true;'), iRep = wb.indexOf('o.ReplaceWithCorrectInstanceIfNecessary();'), iNew = wb.indexOf('if (o != null && !o.HasBeenDestroyed && !pre.ContainsKey(o.ObjectId)) { left.Add(o); mine.Add(o); replaced++; }');
    if (iPre < 0 || iRep < 0 || iNew < 0 || iPre > iRep || iNew < iRep) bad.push('wb replay: replacement data object not taken as this lot\'s (snapshot before the replace, new ones after)');
    if (iNew > wb.indexOf('if (left.Count == 1 && left[0].LotCurrent != lot)')) bad.push('wb replay: replacement not handed to the readers\' lot cache');
    if (!wb.includes('(o.LotCurrent == lot || mine.Contains(o))) o.Destroy();')) bad.push('wb replay: destroy misses mine');
    const iUp = s.replay.indexOf('lot.UpdateVirtualResidentialSlots();\r\n                if (lot.HasVirtualResidentialSlots)');
    if (iUp < 0 || iUp < s.replay.indexOf('step = "apartment";')) bad.push('apartment step: slots flag not re-derived before the check');
    if (!s.census.includes('aptSlots = CloudedCore.AptSlots(true, true, npcDoor, lot.GetObjects<Sims3.Gameplay.Interfaces.IElevatorObject>().Length != 0);')
      || !s.census.includes('if (d != null && d.IsNPCDoor) { npcDoor = true; break; }') || !s.census.includes('f.ApartmentUnit = CldB(aptSlots);')
      || !s.census.includes('!aptSlots && lot.IsResidentialLot && lot.GetObjects<Sims3.Gameplay.Objects.PublicRoomMarker>().Length != 0')) bad.push('census: ApartmentUnit not by EA\'s slots formula');
    return bad;
  };
  const base = wbCheck(srcs);
  if (base.length) { for (const b of base) console.log('FAIL ' + b); process.exit(1); }
  const mut: [string, keyof S, string, string][] = [
    ['replacement ignored', 'replay', '{ left.Add(o); mine.Add(o); replaced++; }', '{ replaced++; }'],
    ['snapshot after the replace', 'replay', 'pre[o.ObjectId] = true;', 'pre[o.ObjectId] = false;'],
    ['destroy by LotCurrent only', 'replay', '(o.LotCurrent == lot || mine.Contains(o))) o.Destroy();', '(o.LotCurrent == lot)) o.Destroy();'],
    ['apartment flag not re-derived', 'replay', 'lot.UpdateVirtualResidentialSlots();\r\n                if (lot.HasVirtualResidentialSlots)', 'if (lot.HasVirtualResidentialSlots)'],
    ['census back to the flag', 'census', 'f.ApartmentUnit = CldB(aptSlots);', 'f.ApartmentUnit = CldB(lot.HasVirtualResidentialSlots || lot.IsApartmentLot);'],
    ['census ignores NPC doors', 'census', 'if (d != null && d.IsNPCDoor) { npcDoor = true; break; }', 'if (d != null) { break; }'],
  ];
  let k4 = 0;
  for (const [name, file, from, to] of mut) {
    if (!srcs[file].includes(from)) { console.log(`FAIL wb-replace mutation anchor missing: ${name}`); process.exit(1); }
    if (wbCheck({ ...srcs, [file]: srcs[file].replace(from, to) } as S).length === 0) { console.log(`FAIL wb-replace mutation survived: ${name}`); process.exit(1); }
    k4++;
  }
  console.log(`wb replacement taken by the replay, apartment slots by EA's formula ok; mutations killed ${k4}/${mut.length}`);
}
