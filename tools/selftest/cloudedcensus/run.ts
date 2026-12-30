// Offline self-check of the must-load rules of clouded progressive world load (mods/ts3fixes/src/CloudedCore.cs, docs/370).
// Windows (.NET Framework csc).
//   node tools/selftest/cloudedcensus/run.ts [--quick]   (--quick: tests and first wiring checks, without the mutations)
import { execFileSync, CSC } from '../csc-shim.ts';
import { killed as kill, testPasses } from '../mutant.ts';
import { mkdirSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';

const ROOT = resolve(import.meta.dirname, '..', '..', '..');
const out = join(ROOT, 'build', 'selftest');
mkdirSync(out, { recursive: true });
const exe = join(out, 'cloudedcensus-test.exe');
execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${exe}`,
  join(import.meta.dirname, 'CloudedCensusTest.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'UnloadDesimCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypesCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedSlicedCore.cs')], { windowsHide: true, stdio: 'inherit' });
execFileSync(exe, [], { windowsHide: true, stdio: 'inherit' });

// Source-shape check of the page-in replay (docs/370 §27): the game DLLs are not loadable here, so the replay's EA steps are
// pinned by text. A dropped step (door/light LoadWorldBuilderData, the key-remap clear, a pin step) must fail here.
import { readFileSync } from 'node:fs';
const src = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedReplay.cs'), 'utf8');
const steps = ['"Bed", ref fail', '"Counter", ref fail', '"ParkingSpace", ref fail', '"MooringPost", ref fail', '"SlidingBookcase", ref fail', '"world builder data", ref fail',
  '"tomb", ref fail', '"TV", ref fail', 'CbOwnablesReplay(lot, ref fail);', 'CbSpecialReplay(lot, flags, ref fail);',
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
const ownIn = pageIn.indexOf('sCdOwn++;'), callIn = pageIn.indexOf('CloudedIc.PageIn('), ownOut = pageIn.indexOf('finally { sCdOwn--;');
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
// docs/370 §146: a pre-start check is held (before its pass count) until EA's StartupComplete body ran; the flag is set after
// WbCompleteOrig and cleared at world load and quit
{
  const hold = checks.indexOf('CloudedCore.PreStartHold(k.PreStart, sCbWorldStarted, sCbWbHooked, k.Held, CbNowUs() - k.HeldT0)'), passInc = checks.indexOf('k.Passes++;');
  const t0 = checks.indexOf('k.HeldT0 = CbNowUs();');  // the hold clock starts at the first hold, before the hold test reads it
  const hooked = /sCbWbHooked \|= Patch\(typeof\(Sims3\.Gameplay\.WorldBuilderUtil\.WorldBuilderData\), "StartupComplete", null,/.test(born);
  const wbc = body('public static void WbCompleteHook(');
  const orig = wbc.indexOf('WbCompleteOrig();'), set = wbc.indexOf('sCbWorldStarted = true;');
  const resets = (born.match(/sCbWorldStarted = false;/g) || []).length;
  if (!(t0 >= 0 && t0 < hold && hold < passInc) || !hooked || !(orig >= 0 && orig < set) || resets < 2) { console.log('FAIL pre-start hold: clock at the first hold, held before the pass count, hook result kept, set after EA world start, reset at load and quit'); process.exit(1); }
  console.log('pre-start check waits for EA world start ok');
}

// docs/370 §31: the layer's copies of pre-existing architecture objects (Stairs, Pool) are dropped before the replay, the check
// waits until they left the lot, and the architecture objects are never spawns (not kept, never moved by CbSettleKept).
const clear = body('static int CbClearEnsure(');
const drop = checks.indexOf('CbDropArchTwins('), replay2 = checks.indexOf('CbWorldStartReplay(');
if (!(drop >= 0 && drop < replay2) || !checks.includes('CbStillOnLot(lot, k.Dropped)')) { console.log('FAIL CbRunChecks: drop architecture twins before the replay, wait until they left'); process.exit(1); }
if (!clear.includes('if (CbArchObj(g)) { arch.Add') || !(clear.includes('CbKeptNote(id, spKept, hidIds, rowFlags, live)') && body('static void CbKeptNote(').includes('sCbKept[id] = keep;'))) { console.log('FAIL CbClearEnsure: architecture objects must not be kept spawns'); process.exit(1); }
console.log('architecture twins dropped before the replay ok');

// docs/370 §33: the check and the round trip count the page-in's native-only objects as the lot holds them now (docs/1000 N rows by id),
// never the page-in snapshot alone (rerun19: hidden 2 then 1 read objects 15/16 with the census equal).
const state = body('static CbLotState CbState(');
if (!state.includes('s.Raw = CloudedCore.CountNow(native - s.Fx - spiritOut, s.Rand, kept, keptOff, nLeft);') || !state.includes('if (CloudedCore.NRowLeft(isN, false, false)) nLeft++;   // docs/1000') || !state.includes('{ spiritOut++; randValue += u.Value; } else if (CloudedCore.NRowLeft(isN, false, false)) nLeft++;') || !state.includes('s.Count = CloudedEpCensusCore.LotCount(s.Raw, s.SimHeldVec);') || !state.includes('if (CloudedCore.NativeOnlyOut(kt)) { s.Fx++; continue; }') || !state.includes('s.NoScript.Add(key);') || !state.includes('visible++;') || !state.includes('g.LotCurrent != lot') || !state.includes('if (g is Sim) { sims++; continue; }') || !state.includes('CloudedCore.NativeLessSims(vn, vecSims)') || !state.includes('if (GameObject.GetObject<Sim>(o) != null) vecSims++;')) { console.log('FAIL CbState: count via CountNow with kept spawns seen and off-query (§41.5)'); process.exit(1); }
console.log('hidden objects counted as they are now ok');
// docs/370 §188 / §193 -> docs/1000 §4 (§219.1): the reload snap and the page-in compare carry the save's ledger (N rows by id), never a count;
// each piece is checked on the source, and a mutant with the carry dropped must fail the same check.
{
  const wt = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypes.cs'), 'utf8');
  const carryOk = (b: string, w: string) => b.includes('public CloudedCore.IdLedger N;') && b.includes('static CbLotState CbState(Lot lot, ulong id, List<ObjectGuid> carried, CloudedCore.IdLedger carriedN)')
    && b.includes('CloudedCore.IdLedger nl = CbLedgerOf(id, carriedN); s.N = nl;') && b.includes('CbState(lot, e.Key, e.Value.Kept, e.Value.N);')
    && b.includes('CbStateMk(lot, id, null, "pagein", CbCarryLedger(id));') && b.includes('if (ss.N != null) sCbSaveLedger[lot.LotId] = ss.N;')
    && b.includes('if (sCbLedger.TryGetValue(lot.LotId, out lb)) sCbSaveLedger[lot.LotId] = lb;') && b.includes('sCbSaveLedger.Clear(); sCbSaveSnap.Clear();')
    && b.includes('foreach (ulong h in hidIds.Keys) l.Set(h, CloudedCore.kRoleN);') && w.includes('CbState(lot, id, null, carriedN);');
  if (!carryOk(born, wt)) { console.log('FAIL §188/§193: the reload must carry the save ledger N rows'); process.exit(1); }
  const muts: [string, string, boolean][] = [
    ['CbState(lot, e.Key, e.Value.Kept, e.Value.N);', 'CbState(lot, e.Key, e.Value.Kept, null);', true],
    ['CbStateMk(lot, id, null, "pagein", CbCarryLedger(id));', 'CbStateMk(lot, id, null, "pagein", null);', true],
    ['foreach (ulong h in hidIds.Keys) l.Set(h, CloudedCore.kRoleN);', '', true],
    ['CbState(lot, id, null, carriedN);', 'CbState(lot, id, null, null);', false],
  ];
  for (const [f, t, inBorn] of muts) if (carryOk(inBorn ? born.replace(f, t) : born, inBorn ? wt : wt.replace(f, t))) { console.log('FAIL ledger carry mutant survived: ' + f); process.exit(1); }
  console.log('§188/§193 ledger carry wired, ' + muts.length + ' mutants killed');
}
// householdtargets: ids in household wishes / opportunities hold their lot, the save-load list asks it, a parked household job is still pushed.
{
  const rd = (n: string) => readFileSync(join(import.meta.dirname, '../../../mods/ts3fixes/src', n), 'utf8').replace(/\r\n/g, '\n');
  const src = [rd('CloudedRecloud.cs'), rd('CloudedSaveLoad.cs'), rd('CareerLogic.cs'), rd('CloudedCore.cs')];
  const need: [number, string][] = [
    [0, 'if (!lotObjects) HwIdLot(e.Key, lots);'], [0, 'n != null ? n.mObjectId : t.ObjectId'], [0, 'lots[g.LotCurrent] = true;\n        }'],
    [1, 'hwLots = RcHouseLots(hh, out hwKnown)'], [1, 'if (CloudedCore.HouseholdTargetKeep(hwOn, hwKnown, hwKnown && hwLots.ContainsKey(lot))) { hwKept++; continue; }'],
    [2, 'targets, GwOwners(c),'], [2, 'c is School ? cm.School : cm.Occupation'], [2, 'parked && RhHhWaitQueued(c)'], [3, 'return on && (!known || reached);']];
  const ok = (x: string[]) => need.every(([i, t]) => x[i].includes(t));
  if (!ok(src)) { console.log('FAIL householdtargets wiring'); process.exit(1); }
  for (const [i, t] of need) if (ok(src.map((x, k) => k === i ? x.replace(t, '') : x))) { console.log('FAIL householdtargets mutant survived: ' + t); process.exit(1); }
  console.log('householdtargets wired, ' + need.length + ' mutants killed');
}
// part two B proof lines (939f2efe21): far ends folded, routes not crossing, deferred end scan are counted and logged.
{
  const rd = (n: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', n), 'utf8').replace(/\r\n/g, '\n');
  const src = [rd('CloudedRecloud.cs'), rd('CloudedRecloudTrigger.cs')];
  const need: [number, string][] = [[0, 'if (end != sWsRawEnd) sPfFar++;'], [0, 'RcProofLine(s, defer);'], [0, 'end-scan-deferred=1'], [0, '" kCloudedRecloudFarRoute=" + sPfFar'], [0, '" kCloudedRecloudRouteCross=" + sPfCross'],
    [1, 'RtPfCross(x, r == null && !far && !crosses);']];
  const ok = (x: string[]) => need.every(([i, t]) => x[i].includes(t));
  if (!ok(src)) { console.log('FAIL part two B proof line missing'); process.exit(1); }
  for (const [i, t] of need) if (ok(src.map((x, k) => k === i ? x.replace(t, '') : x))) { console.log('FAIL part two B proof mutant survived: ' + t); process.exit(1); }
  console.log('part two B proof lines wired, ' + need.length + ' mutants killed');
}
// retired count rules stay gone (docs/1000 §4 "Goes away")
{   // on-proof lines (docs/handoff/proof-lines-1231.md): each stays in its gated branch
  const rd = (n: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', n), 'utf8').replace(/\r\n/g, '\n');
  if (!/if \(CloudedIc\.Mark\(1, [^\n]*\n[\s\S]{0,2500}?CbRulesLine\(lot, f, vacant && vacantOn, cloudIds != null, rowExt\);/.test(rd('CloudedBorn.cs'))
    || !rd('CloudedSpecial.cs').includes('if (line != null) CbDiag(line);')
    || !rd('CloudedReplay.cs').includes('if (links > 0) DiagLine("cloudedborn: horsejump linked')
    || rd('CloudedVenues.cs').split('OurDestroy(sCbNativeEv.Src)) { PatchCounters()[kDgDeferred]++; DgLine(id); }').length !== 3) { console.log('FAIL rules / horsejump / destroy-gate proof line missing or ungated'); process.exit(1); }
}
for (const gone of ['HiddenNow(', 'CarriedHidden(', 'HiddenLeft(', 'sCbSaveHidden', 'sCbHiddenIds', 'SpawnTwins(', 'ReplayTwins(']) if ((born + readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCore.cs'), 'utf8')).includes(gone)) { console.log('FAIL retired rule back: ' + gone); process.exit(1); }
// docs/1000 §4 (§219.2): every kept spawn goes through the one spot rule (no class count, no replay-only path); a pair is a ledger alias.
{
  const wiredOk = (b: string) => b.includes('int twins = lot != null ? CbSpotTwins(id, objs, lotIds) : 0;') && b.includes('int twins = CbSpotPair(kept, lotIds, pair);') && b.includes('return CloudedCore.SpotTwins(sI, sK, sL, sP, lI, lK, lL, lP, pair);')
    && b.includes('led.Alias[pair[i]] = kept[i].ObjectId.Value;') && !b.includes('SpawnTwins(') && !b.includes('ReplayTwins(');
  if (!wiredOk(born)) { console.log('FAIL §219.2: kept spawns must reach the one spot rule'); process.exit(1); }
  if (wiredOk(born.replace('CbSpotTwins(id, objs, lotIds)', '0')) || wiredOk(born.replace('led.Alias[pair[i]] = kept[i].ObjectId.Value;', ''))) { console.log('FAIL §219.2 wiring mutant survived'); process.exit(1); }
  console.log('§219.2 spot twin rule wired, 2 mutants killed');
}
// docs/370 §220.4: the mark records each piece's set, the page-in pairs after the spot twin rule and before the count is read
{
  const msOk = (b: string) => {
    const fin = b.slice(b.indexOf('static bool CbFinish('));
    const s = fin.indexOf('int twins = CbSettleKept('), p = fin.indexOf('CbPageInMovieSetPaired(id, st);'), c = fin.indexOf('int count = st.Count;');
    return b.includes('CbStationsMark(lot); CbMovieSetMark(lot.LotId, st.Ids, st.Classes);') && s >= 0 && s < p && p < c
      && b.includes('int[] pair = CloudedCore.MovieSetPair(mI, mP, mG, now, kI, kC, kP, kS);') && b.includes('if (added > 0) st.Census = CloudedCore.ClassCensus(st.Classes);')
      && b.includes('if (!kS[j] && CbMovieSetReslot(id, g, p)) kS[j] = true;')   // §220.5b
      && /g\.UnParent\(\);\s*bool ok = g\.ParentToSlot\(set, CloudedCore\.kMovieSetSlot\)/.test(b);
  };
  if (!msOk(born)) { console.log('FAIL §220.4: MovieSet pairing not wired'); process.exit(1); }
  const msMut = [born.replace(' CbMovieSetMark(lot.LotId, st.Ids, st.Classes);', ''), born.replace('            int paired = CbPageInMovieSetPaired(id, st);', ''), born.replace('if (added > 0) st.Census = CloudedCore.ClassCensus(st.Classes);', ''),
    born.replace('if (!kS[j] && CbMovieSetReslot(id, g, p)) kS[j] = true;', ''), born.replace('g.UnParent();\n            bool ok', 'bool ok').replace('g.UnParent();\r\n            bool ok', 'bool ok')];
  if (msMut.some(msOk)) { console.log('FAIL §220.4 wiring mutant survived'); process.exit(1); }
  console.log('§220.4 MovieSet pairing wired, ' + msMut.length + ' mutants killed');
}
// docs/408 season settings live: the season log keeps each transition's previous season (EA skips disabled seasons) and the
// plant catch-up passes it to SeasonAt; mutants with either piece dropped must fail the same check.
{
  const sm = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedSeasonMutations.cs'), 'utf8');
  const cu = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCatchUp.cs'), 'utf8');
  const prevOk = (m: string, c: string) => m.includes('SmAdd(sSmSeasonP, (int)s.PreviousSeason);') && m.includes('sSmSeasonS.Clear(); sSmSeasonP.Clear();')
    && c.includes('CloudedCore.SeasonAt(sSmSeasonT, sSmSeasonS, sSmSeasonP, sSmLogStart, tick,');
  if (!prevOk(sm, cu)) { console.log('FAIL docs/408: season log must record PreviousSeason and the catch-up must pass it'); process.exit(1); }
  if (prevOk(sm.replace(' SmAdd(sSmSeasonP, (int)s.PreviousSeason);', ''), cu) || prevOk(sm.replace(' sSmSeasonP.Clear();', ''), cu) || prevOk(sm, cu.replace('sSmSeasonS, sSmSeasonP, sSmLogStart', 'sSmSeasonS, null, sSmLogStart'))) { console.log('FAIL docs/408 wiring mutant survived'); process.exit(1); }
  console.log('docs/408 season previous-season log wired, 3 mutants killed');
}

// docs/370 §43.4: an untagged non-residential lot gets its venue type from an object count at Lot.PostWorldLoad, so the mark
// pins it (UntaggedVenue), and a page-in from an older list recounts it once the objects are in.
const census = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCensus.cs'), 'utf8');
if (!census.includes('f.UntaggedVenue = CloudedCensusCore.Untagged(lot.LotType == LotType.Residential, lot.CommercialLotSubType == CommercialLotSubType.kCommercialUndefined);')) { console.log('FAIL CloudedCensus: UntaggedVenue must use the EA condition'); process.exit(1); }
const fin = body('static bool CbFinish(') + body('static void CbJudge(');
if (!(fin.indexOf('CbVenueReplay(lot, id); }') > fin.indexOf('CbEnsure(lot, id, "check");') && fin.indexOf('CbEnsure(lot, id, "check");') > 0)) { console.log('FAIL CbFinish: replay the venue step (G5) inside the post-load try'); process.exit(1); }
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
const pinLine = fin.indexOf('CbDiag("cloudedborn: pagein lot=0x"'), dayCall = fin.indexOf('if (rc == 0 && lot != null) { CbDayReplay(lot, id); CxFail cf = delegate { CbCatchUpFailed(id, ok, refill); }; CxThen after = delegate { CtsReplay(lot, id); SwPageIn(lot); }; CxCatchUp(lot, id, cf, after); }');
if (pinLine < 0 || dayCall < pinLine) { console.log('FAIL CbFinish: day replay must follow the census check'); process.exit(1); }
const cl = day.slice(day.indexOf('static string CbCleanupReplay('), day.indexOf('static FieldInfo sCbWindInst'));
const iUnk = cl.indexOf('if (active == null || Household.ActiveHousehold == null) return "unknown-scope'), iHh = cl.indexOf('lot.Household == Household.ActiveHousehold) return "household'), iLoop = cl.indexOf('foreach (GameObject item in lot.FindAllObjectsToClean())');
if (iUnk < 0 || iHh < 0 || iLoop < 0 || iUnk > iLoop || iHh > iLoop) { console.log('FAIL CbCleanupReplay: unknown-scope / household exits before the object loop'); process.exit(1); }
if (!cl.includes('if (runs <= 0) return "none";') || !cl.includes('CloudedCore.DailyRunsBetween(t0, SimClock.CurrentTicks, tph, 3.0)') || !cl.includes('if (item == null || item.InUse) continue;')) { console.log('FAIL CbCleanupReplay: only after a missed 3:00 run, in-use objects skipped'); process.exit(1); }
if (!/sCbBornT0 = SimClock\.CurrentTicks;/.test(born) || !/sCbEpoch\+\+; (RecSkipEnsureCore\.Clear\(\); )?sCbBornT0 = -1;/.test(born)) { console.log('FAIL born clock: set at the mark, reset at world load'); process.exit(1); }
if (!day.includes('typeof(Bartending.BartendingVenueHelper).GetMethod("TurnOnAllLightsOnLot"') || !day.includes('SimClock.IsTimeBetweenTimes(data.HourOpen, data.HourClose)')) { console.log('FAIL CbBarReplay: EA open test and EA light switch'); process.exit(1); }
console.log('day replay (cleanup, flags, bar) after the check, household / unknown skip ok');

// docs/370 §43 lever 1: every destination hook pages the lot in before EA's body (VnDest / CbPageAll before *Orig), the mark,
// the vacant flag, the blocker list and the live scan all pass the venue switch to Decide.
const vn = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedVenues.cs'), 'utf8');
for (const [hook, orig] of [['RunHook', 'RunOrig'], ['InsertHook', 'InsertOrig'], ['CreateHook', 'CreateOrig'], ['RouteHook', 'RouteOrig'], ['SetLotHook', 'SetLotOrig'], ['ForSaleHook', 'ForSaleOrig'], ['ShowHook', 'ShowOrig']]) {
  // RunHook: the installed one is VnRunGate's (VnInst.RunHook only forwards, kept for old saves; VnRun.RunningHook is no longer patched)
  const at = vn.indexOf(' ' + hook + '(', hook === 'RunHook' ? vn.indexOf('class VnRunGate') : 0), page = vn.indexOf(hook === 'ForSaleHook' ? 'CbPageAll(' : 'VnDest', at), call = vn.indexOf(orig + '(', at);
  if (at < 0 || !(page > at && page < call)) { console.log('FAIL CloudedVenues ' + hook + ': page-in before ' + orig); process.exit(1); }
}
const bornSrc = born;
if (!bornSrc.includes('CloudedCore.Decide(f, vacantOn, VnOn())') || !bornSrc.includes('CloudedCore.VacantRow(f, vacantOn)') || !bornSrc.includes('CloudedCore.AllReasons(f, vacantOn, VnOn())') || !bornSrc.includes('CloudedCore.Decide(f, vac, VnOn())')) { console.log('FAIL CloudedBorn: mark, vacant flag, blockers and live scan pass VnOn()'); process.exit(1); }
if (!/static bool VnOn\(\) \{ return Instantiator\.kCloudedVenues && ShortcutOn\("cloudedborn"\); \}/.test(vn) || !vn.includes('if (lot == null || !VnOn() ||')) { console.log('FAIL CloudedVenues: hooks gated by kCloudedVenues'); process.exit(1); }
// docs/370 §131 H3: route plans page in (VnRoute -> VnDest) before EA's plan, never inside GetFarthestLot's reachability scan, and
// only with kCloudedVenueRouteHook (default off: no hook at all)
for (const [hook, orig] of [['PlanHook', 'PlanOrig'], ['PlanExHook', 'PlanExOrig']]) {
  const at = vn.indexOf(' ' + hook + '('), page = vn.indexOf('VnRoute(', at), call = vn.indexOf(orig + '(', at);
  if (at < 0 || !(page > at && page < call)) { console.log('FAIL CloudedVenues H3 ' + hook + ': page-in before ' + orig); process.exit(1); }
}
if (!/static void ApplyCloudedVenueRouteTuned\(\)\s*\{\s*if \(!Instantiator\.kCloudedVenueRouteHook\) return;/.test(vn) || !/\n\s*ApplyCloudedVenueRouteTuned\(\);/.test(readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'Fixes.cs'), 'utf8')) || !vn.includes('if (tVnScan) { PatchCounters()[6033]++; return; }') || !/finally \{ tVnScan = was; \}/.test(vn)) { console.log('FAIL CloudedVenues H3: switch gate / scan guard'); process.exit(1); }
console.log('venue destination hooks page in first ok');

// docs/370 §35: the round trip names each differing lot's classes against the mark (rerun6 ip: 113/105 with no class named),
// so the mark's classes must outlive the page-in check (cleared only at the next mark).
const trip = body('static string CbRoundTrip(');
// §82.1: every page-in check is recorded for the no-reload round trip, cleared at the mark, failed by a catch-up failure
if (!born.includes("sCbPageIn[id] = k.Rc == 0 || k.Rc == -21 ? ok : false;") || !born.includes('CbSnapClear(); sCbPageIn.Clear();') || !trip.includes('sCbPageIn.ContainsKey(lot.LotId)') || !trip.includes('sCbReloaded ? sCbReloadIn[lot.LotId] : sCbPageIn[lot.LotId]') || !readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCatchUp.cs'), 'utf8').includes('if (sCbPageIn.ContainsKey(id)) sCbPageIn[id] = false;')) { console.log('FAIL CbRoundTrip §82.1: page-in verdict wiring'); process.exit(1); }
if (!trip.includes('"cloudedborn: roundtrip-diff lot=0x"') || !trip.includes('CloudedCore.ClassDiff(mark, st.Classes)') || /sCbMarkClasses\.Remove\(/.test(born)) { console.log('FAIL CbRoundTrip: differing lots must log roundtrip-diff with the mark classes kept for the session'); process.exit(1); }
// §87: the save compare drops, on each side, the ids the other side holds as Sim content (c1205c11 TrashPile floor -> hand)
if (!trip.includes('CloudedCore.CensusWithout(a.Rt, a.RtIds, b.SimIds, out ma), cb = CloudedCore.CensusWithout(b.Rt, b.RtIds, a.SimIds, out mb)') || !trip.includes('CloudedCore.RoundTripSame(a.Count - merged.Count + a.Outside - strays.Count, a.Held, ca, a.Inv, b.Count + b.Outside, b.Held, cb, b.Inv)') || !trip.includes('CbTreeMerged(lot.LotId, a, b, twins)') || !born.includes('s.SimIds.Add(g.ObjectId.Value)') || !born.includes('s.RtIds.Add(g.ObjectId.Value)')) { console.log('FAIL CbRoundTrip §87: the save compare must leave out objects Sim-held at the other end, by id'); process.exit(1); }
// cost1208 1208j: a reload with no born row has no world list (no manifest): lots live at the save are still compared via the save
if (!trip.includes('if (count == uint.MaxValue && !(sCbReloaded && sCbLoadSnap.ContainsKey(lot.LotId))) continue;')) { console.log('FAIL CbRoundTrip: a lot with both save snapshots must be listed without a world-list row'); process.exit(1); }
// §89: a lot whose page-in check is still queued is pending, never judged by its row (c13 rerun2: roundtrip before arch-twins);
// the harness wait (CloudedBornLeft) covers the queued checks too
if (!born.includes('static bool CbNotDone(ulong id) { return CbIndex(id) >= 0 || sCbChecks.Exists(c => c.Id == id); }') || !trip.includes('if (CbNotDone(lot.LotId)) { pending++; continue; }')
  || !born.includes('return n < 0 ? n : n + (sCbFreezeChecks ? 0 : sCbChecks.Count);')) { console.log('FAIL CbRoundTrip: a lot with a queued page-in check must count pending (CbNotDone) and CloudedBornLeft must wait for it'); process.exit(1); }
console.log('round trip names differing classes ok');
// rerun-open-1209 (BP 1208 TreeFirSmall 68/69, TreePalmDate): the page-in check applies EA's save-time SpeedTree merge (docs/370 §120)
// the same way the round trip does: a merged tree whose twin is alive counts as its twin, against the mark's ids (sCbMarkIds, set at
// both marks, cleared with the mark classes)
{
  const fin = born.slice(born.indexOf('static bool CbFinish('), born.indexOf('static bool CbFinish(') + 6000);
  const pim = born.slice(born.indexOf('static int CbPageInTreeMerged('), born.indexOf('static int CbPageInTreeMerged(') + 1200);
  const hbs = fs2('CloudedHouseboats.cs');
  if (!/CwtPassAdjust\([^\n]*\n\s*CbPageInTreeMerged\(id, st\);/.test(fin)) { console.log('FAIL CbFinish: CbPageInTreeMerged must run right after CwtPassAdjust'); process.exit(1); }
  if (!pim.includes('if (j < 0) continue;') || !pim.includes('st.Ids.Add(merged[t]); st.Count++') || !pim.includes('if (n > 0) st.Census = CloudedCore.ClassCensus(st.Classes);') || !pim.includes('" at=pagein"')) { console.log('FAIL CbPageInTreeMerged: twin alive only, count + census recomputed, logged at=pagein'); process.exit(1); }
  if (!born.includes('sCbMarkIds[lot.LotId] = st.Ids;') || !hbs.includes('sCbMarkIds[id] = r.St.Ids;') || !/sCbMarkClasses\.Clear\(\);[^\n]*sCbMarkIds\.Clear\(\);|sCbMarkIds\.Clear\(\);[^\n]*sCbMarkClasses\.Clear\(\);/.test(born)) { console.log('FAIL sCbMarkIds: set at both marks, cleared with sCbMarkClasses'); process.exit(1); }
  // mutant: without the id the twin is re-added by CbLeftDuringWait (bp-treededupe 0x2859003729918A90: left-out, left-during-wait, differs 70/69)
  const pimMut = pim.replace('st.Ids.Add(merged[t]); ', '');
  if (pimMut === pim || pimMut.includes('st.Ids.Add(merged[t])')) { console.log('FAIL CbPageInTreeMerged mutant (id add dropped) not detectable'); process.exit(1); }
  console.log('page-in tree merge ok');
}
function fs2(n: string) { return readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', n), 'utf8'); }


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
if (!clear.includes('"cloudedborn: household-born lot=0x"') || !/hhLot = !CloudedCore\.BornHouseholdPageIn\(lot\.Household != null, hhKnown, lot\.Household == ah, lot == LotManager\.ActiveLot\);\r?\n\s*if \(hhLot && !half\) \{[^\n]*return -7; \}/.test(clear)
    || !clear.includes('if (half) e.RemoveAll(g => hhLot || ')   // a half loaded lot gets the rest of its page, nothing on the household's lot is destroyed
    || !clear.includes('if (lot.Household != null && !hhKnown) { lag = CloudedCore.kLagHousehold; return -7; }')) { console.log('FAIL CbClearEnsure: household lot must stay untouched and be logged'); process.exit(1); }
console.log('household move-in twin drop and household-born log ok');

// docs/370 §41: the mark decides pins by hooks (CldHookPin), the page-in kinds (REC / ENG / ENSURE) come from the classifier.
const cen = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCensus.cs'), 'utf8');
if (!cen.includes('string pin = sCldLiftWb >= 0 ? CldHookPin(g, aptUnit, out key) : CldPinOf(g, out key);') || !cen.includes('"cloudedhooks: disagree type="')) { console.log('FAIL mark not wired to the hook classifier'); process.exit(1); }
if (!born.includes('CbArchObj(GameObject g) { return CloudedCore.Has(CldHooksOf(g.GetType()), CloudedCore.kRuleRec)') || !born.includes('CloudedCore.kRuleEng)) l.Add(g);') || !born.includes('CloudedCore.kRuleEnsure)) l.Add(g);')) { console.log('FAIL page-in kinds not by hook'); process.exit(1); }
console.log('hook classifier wired (mark + page-in) ok');

const shs = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'ScriptHotSpots.cs'), 'utf8'); const gh = shs.slice(shs.indexOf('public static void GrowHook()'));
if (gh.indexOf('CbWildflowerPick(') < 0 || gh.indexOf('CbWildflowerPick(') > gh.indexOf('GrowOrig();') || !day.includes('CbIndex(lots[0]) < 0 || !Wildflower.CanSpawnWildflowers()) return;')) { console.log('FAIL wildflower spring pick: page the born lot in before EA places the flower'); process.exit(1); }
console.log('wildflower spring pick pages in first ok');

if (process.argv.includes('--quick')) process.exit(0); // a mutant run of one core (run-mutants.ts --check) needs the tests only
// mutations: each must turn the selftest red (proves the tests see the rule)
const core = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCore.cs'), 'utf8').replace(/\r?\n/g, '\r\n');
// docs/370 §54: the catch-up skips the household lot and an unknown scope before it fires anything, fires object alarms only,
// removes a one-shot before its callback (as AlarmManager.Simulate), never replays a yielding alarm, and is switch-gated.
const cu = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedCatchUp.cs'), 'utf8');
const cuRun = cu.slice(cu.indexOf('static string CxRun('), cu.indexOf('static string CxCheck('));
const iU = cuRun.indexOf('if (Household.ActiveHousehold == null) { CeExempt(lot); return'), iH = cuRun.indexOf('lot.Household == Household.ActiveHousehold) { CeExempt(lot); return'), iR = cuRun.indexOf('CloudedCore.CatchUpBegin(');
if (iU < 0 || iH < 0 || iR < 0 || iU > iR || iH > iR) { console.log('FAIL CxRun: unknown-scope / household exits before the replay'); process.exit(1); }
if (!cuRun.includes('if (owner == null || owner is Sim) { cache.Put(e.Key, t, null); continue; }') || !cuRun.includes('((byte)sCxData.GetValue(t) & 0x40) == 0')) { console.log('FAIL CxRun: object alarms only, no yielding alarm'); process.exit(1); }
const iRm = cuRun.indexOf('if (a.PeriodH <= 0) mgr.RemoveAlarm((AlarmHandle)a.Key);'), iCb = cuRun.indexOf('try { cb(); }');
if (iRm < 0 || iCb < 0 || iRm > iCb) { console.log('FAIL CxRun: a one-shot is removed before its callback'); process.exit(1); }
if (!/static bool CxOn\(\) \{ return Instantiator\.kCloudedCatchUp && ShortcutOn\("cloudedcatchup"\) && ShortcutOn\("cloudedborn"\); \}/.test(cu) || !cu.includes('CxAfter(lot == null || !CxOn() ? "off" : CxCatchUp(')) { console.log('FAIL CloudedCatchUp: gated by kCloudedCatchUp + cloudedborn'); process.exit(1); }
// docs/376 GC-9: the alarm park is gated by its own switch under catch-up, and the catch-up snapshot marks lot-local alarms once
const ap = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedAlarmPark.cs'), 'utf8');
if (!/internal static bool ApOn\(\) \{ return Instantiator\.kCloudedAlarmPark && CxOn\(\); \}/.test(ap) || !cu.includes('bool once = endSteps > 0 || (name == null && ApOnce(cb, owner, lot) && !GcOnceSkip(job, owner));') || !cu.includes('a.Once = once;')) { console.log('FAIL CloudedAlarmPark: gate or catch-up wiring'); process.exit(1); }
const gn = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedGeneric.cs'), 'utf8');
{ const iC = gn.indexOf('int ci = GnClassInit(f.DeclaringType);'), iV = gn.indexOf('try { v = f.GetValue(null); }');
  if (iC < 0 || iV < 0 || iC > iV || !gn.includes('if (ci == 0) continue;') || !gn.includes('if (sGnStaticFail != null) return sGnStaticFail;')) { console.log('FAIL CloudedGeneric: static read must check class init first (never run a mod static constructor)'); process.exit(1); } }
if (!gn.includes('CloudedGenericCore.CountAlarm(f, CloudedGenericCore.Alarm(CxAllowed(cb) != null, ApTargetLocal(cb.Target, g, lot), f.ParkOn, delegate { return ApReach(cb) == null; }));')) { console.log('FAIL CloudedGeneric: alarm facts not on the GC-9 verdict'); process.exit(1); }
if (!ap.includes('return CloudedAlarmParkCore.TargetLocal(g != null, g is Sim,')) { console.log('FAIL CloudedAlarmPark: a Sim target must never park'); process.exit(1); }
for (const k of ['"Plant.EvaluatePlantGrowth"', '"HarvestPlant.DeleteHarvestablesEnd"', '"PreparedFood.ForceSpoil"']) if (!cu.includes(k)) { console.log('FAIL CloudedCatchUp allow list lacks ' + k); process.exit(1); }
console.log('catch-up gated, household / unknown skip, one-shot order ok');

const mutants: [string, string, string][] = [
  // docs/2016 household things hold the lot
  ['owned hold: unknown owner may go', 'if (!ownerKnown) return true;', 'if (!ownerKnown) return false;'],
  ['owned hold: own lot holds itself', 'if (onOwnerLot) return false;', ''],
  ['owned hold: unknown active household lets go', 'if (ownerHasHousehold) return !activeKnown || ownerActive;', 'if (ownerHasHousehold) return ownerActive;'],
  ['owned hold: other families hold too', 'if (ownerHasHousehold) return !activeKnown || ownerActive;', 'if (ownerHasHousehold) return true;'],
  ['owned hold: an empty home lets go', 'return ownerIsHome || ownerBought;', 'return ownerBought;'],
  ['owned hold: a bought lot lets go', 'return ownerIsHome || ownerBought;', 'return ownerIsHome;'],
  ['grave hold: any grave', 'original != 0 && (!activeKnown || original == active)', 'original != 0'],
  ['grave hold: no-household grave', 'original != 0 && (!activeKnown || original == active)', '(!activeKnown || original == active)'],
  ['made here: a find counts', 'if (spawned) return false;', ''],
  ['made here: the first look is not read', 'return seen ? !wasThere : carriable;', 'return carriable;'],
  ['made here: the lot\'s own things count', 'return seen ? !wasThere : carriable;', 'return seen || carriable;'],
  ['made here: without a first look everything counts', 'return seen ? !wasThere : carriable;', 'return !seen || !wasThere;'],
  ['made here: without a first look nothing counts', 'return seen ? !wasThere : carriable;', 'return seen && !wasThere;'],
  ['unknown origin: the record is not asked', 'return !recordWhole && carriable', 'return carriable'],
  ['unknown origin: a missing record lets go', 'return !recordWhole && carriable', 'return recordWhole && carriable'],
  ['unknown origin: fixed things hold too', '!recordWhole && carriable && !onShelf', '!recordWhole && !onShelf'],
  ['unknown origin: shelf books hold too', 'carriable && !onShelf && !spawned', 'carriable && !spawned'],
  ['unknown origin: finds hold too', 'carriable && !onShelf && !spawned', 'carriable && !onShelf'],
  // docs/370 §224 keep row beside a hold KeepPlan never saw
  ['keep pins: any lot key counts as checked', 'if (checkedKeys == null || !checkedKeys.Contains(k)) return false;', ';'],
  ['keep pins: one checked key covers the lot', 'if (checkedKeys == null || !checkedKeys.Contains(k)) return false;', 'if (checkedKeys != null && checkedKeys.Contains(k)) return true;'],
  // docs/370 §220.4 MovieSetPiece pairing
  ['movieset: any set pairs', 'kPar[j] != mPar[i] || !kSlotted[j]', '!kSlotted[j]'],
  ['movieset: any class pairs', 'kCls[j] != kMovieSetPiece || ', ''],
  ['movieset: off-slot pairs', 'kPar[j] != mPar[i] || !kSlotted[j]', 'kPar[j] != mPar[i]'],
  ['movieset: missing always pairs', 'used[j] = true; r[i] = j; break;', 'used[j] = true; r[i] = j; break;\n                }\n                if (r[i] < 0) r[i] = 0;\n                {'],
  ['movieset: alive mark pairs', 'if (mPar[i] == 0 || !mGone[i] || now.ContainsKey(mIds[i])) continue;', 'if (mPar[i] == 0 || now.ContainsKey(mIds[i])) continue;'],
  ['movieset: one spawn pairs twice', 'used[j] = true; r[i] = j; break;', 'r[i] = j; break;'],
  ['movieset: reslot over an occupant', 'own == kMovieSetSlot && has == 0', 'own == kMovieSetSlot'],
  ['movieset: reslot from any slot', 'own == kMovieSetSlot && has == 0', 'has == 0'],
  ['movieset: reslot any class', 'return cls == kMovieSetPiece && own', 'return own'],
  // docs/370 §54.6 catch-up items
  ['catch-up item matches the item name', 'for (int i = 1; i < row.Length; i++) if (row[i] == key) return row[0];', 'for (int i = 0; i < row.Length; i++) if (row[i] == key) return row[0];'],
  ['catch-up item skips its first callback', 'for (int i = 1; i < row.Length; i++) if (row[i] == key) return row[0];', 'for (int i = 2; i < row.Length; i++) if (row[i] == key) return row[0];'],
  ['catch-up item returns the key', 'for (int i = 1; i < row.Length; i++) if (row[i] == key) return row[0];', 'for (int i = 1; i < row.Length; i++) if (row[i] == key) return key;'],
  // docs/370 §54.8 season jump
  ['season jump: winter day grows', 'if (thenWinter) return kSjSkip;', 'if (false) return kSjSkip;'],
  ['season jump: sheltered plant skipped in winter', 'if (sheltered || !seasonKnown) return kSjCall;', 'if (!seasonKnown) return kSjCall;'],
  ['season jump: unknown season trusted', 'if (sheltered || !seasonKnown) return kSjCall;', 'if (sheltered) return kSjCall;'],
  ['season jump: grow without frost today', 'return nowDormant && canGrow ? kSjGrow : kSjCall;', 'return canGrow ? kSjGrow : kSjCall;'],
  ['season jump: no grow step fallback', 'return nowDormant && canGrow ? kSjGrow : kSjCall;', 'return nowDormant ? kSjGrow : kSjCall;'],
  ['season jump: before the first transition', 'if (tick < times[0]) s = prevs != null && prevs.Count > 0 ? prevs[0] : SeasonBefore(seasons[0]);', 'if (tick < times[0]) s = cur;'],
  // docs/408 season settings live
  ['season settings: logged previous season ignored', 's = prevs != null && prevs.Count > 0 ? prevs[0] : SeasonBefore(seasons[0]);', 's = SeasonBefore(seasons[0]);'],
  ['season settings: natural-order fallback lost', 's = prevs != null && prevs.Count > 0 ? prevs[0] : SeasonBefore(seasons[0]);', 's = prevs != null && prevs.Count > 0 ? prevs[0] : cur;'],
  ['season settings: bad record not mapped', 'return IsSeason(s) ? s : cur;', 'return s;'],
  ['season settings: season id set too wide', '|| s == kSeasonWinter || s == kSeasonSpring; }', '|| s == kSeasonWinter || s == kSeasonSpring || s == 3; }'],
  ['season jump: log start ignored', 'if (times == null || seasons == null || tick < logStart) return cur;', 'if (times == null || seasons == null) return cur;'],
  ['season jump: first transition not last', 'for (int i = 0; i < n; i++) if (times[i] <= tick) k = i;', 'for (int i = 0; i < n; i++) if (times[i] <= tick) { k = i; break; }'],
  // docs/370 §54.7 plausible catch-up
  ['catch-up window ignored', 'a.Off = a.WindowH > 0 && a.WindowH < dtH ? dtH - a.WindowH : 0;', 'a.Off = 0;'],
  ['catch-up window applied to short dt', 'a.Off = a.WindowH > 0 && a.WindowH < dtH ? dtH - a.WindowH : 0;', 'a.Off = a.WindowH > 0 ? dtH - a.WindowH : 0;'],
  ['stale once-fire span ignored', 'if (spanH <= 0 || periodH <= 0 || next > dtH) return false;', 'return false;'],
  ['stale once-fire age from the first fire', 'double last = next + Math.Floor((dtH - next) / periodH) * periodH;', 'double last = next;'],
  ['stale once-fire span edge exclusive', 'return dtH - last > spanH;', 'return dtH - last >= spanH;'],
  ['stale once-fire never skips', 'if (due.Once && OnceStale(due.Next, due.PeriodH, dtH, due.SpanH))', 'if (false)'],
  ['stale once-fire skip advances one period only', '                    while (due.Next <= dtH) due.Next += due.PeriodH;', '                    ;'],
  ['stale once-fire ghost span', 'case "Urnstone.AlarmCallbackSpawnGhost": return 5;', 'case "Urnstone.AlarmCallbackSpawnGhost": return 0;'],
  ['catch-up negative cap ignored', 'if (c >= due.NegCap) { known.Remove(due.Key); damped[due.Key] = true; continue; }', 'if (false) { }'],
  ['catch-up negative cap per lot not per object', 'if (!neg.TryGetValue(due.Owner, out m)) neg[due.Owner] = m', 'if (!neg.TryGetValue("lot", out m)) neg["lot"] = m'],
  ['fish net activate on a tie or absent', 'if (a > d) r |= kFnActivate;', 'if (a >= d) r |= kFnActivate;'],
  ['fish net deplete before the activate', 'if (p > 0 && p > a) r |= kFnDeplete;', 'if (p > 0) r |= kFnDeplete;'],
  ['fish net last fire before dt 0', 'return x > 0 ? x : -1;', 'return x;'],
  ['end item loses its cap', '{ "fishtankdirt", 4, "FishTank.OnIncreaseDirtiness" }', '{ "fishtankdirt", 99, "FishTank.OnIncreaseDirtiness" }'],
  ['end fires lose the damping', 'Math.Floor(((dtH - nextH) / periodH + 1) * kEndDamp)', 'Math.Floor(((dtH - nextH) / periodH + 1))'],
  ['end fires ignore the step clamp', 'return n > steps ? steps : (int)n;', 'return (int)n;'],
  ['end fires fire a not-due alarm', 'if (steps <= 0 || nextH > dtH) return 0;', 'if (steps <= 0) return 0;'],
  ['end item replays every fire (no once-clamp loop)', 'for (int s2 = (due.Producer ? ProducerCount(dtH - due.Next + due.PeriodH, due.PeriodH, due.Steps) : EndFires(due.Next, due.PeriodH, dtH, due.Steps)) - 1; s2 > 0 && fires < cap; s2--)', 'for (int s2 = 1000; s2 > 0 && fires < cap; s2--)'],
  // docs/403 §1b producer (coop eggs)
  ['producer loses its storage cap', '{ "coopeggs", 5, "ChickenCoopClassic.AddEggs" }', '{ "coopeggs", 99, "ChickenCoopClassic.AddEggs" }'],
  ['producer ignores the cap clamp', 'return n > cap ? cap : (int)n;', 'return (int)n;'],
  ['producer counts a part interval', 'double n = Math.Floor(elapsedH / intervalH);', 'double n = Math.Ceiling(elapsedH / intervalH);'],
  ['producer fires on a bad interval', 'if (cap <= 0 || intervalH <= 0 || elapsedH < intervalH) return 0;', 'if (cap <= 0 || elapsedH < intervalH) return 0;'],
  ['producer damped like an end item', 'due.Producer ? ProducerCount(dtH - due.Next + due.PeriodH, due.PeriodH, due.Steps) : ', ''],
  ['producer elapsed misses the first fire', 'ProducerCount(dtH - due.Next + due.PeriodH,', 'ProducerCount(dtH - due.Next,'],
  ['producer rows never producers', 'for (int i = 2; i < row.Length; i++) if ((string)row[i] == key) return true;', 'for (int i = 2; i < row.Length; i++) if ((string)row[i] == key) return false;'],
  ['producer row not a catch-up item', 'foreach (object[] row in kProducerItems) for (int i = 2; i < row.Length; i++) if ((string)row[i] == key) return (string)row[0];', ''],
  ['producer row has no steps', 'foreach (object[] row in kProducerItems) for (int i = 2; i < row.Length; i++) if ((string)row[i] == key) return (int)row[1];', ''],
  ['catch-up item drops fishing deplete', '"FishingSpot.DeactivateSpawner", "FishingSpotData.DepleteSpot" }', '"FishingSpot.DeactivateSpawner" }'],
  // docs/370 §146 pre-start hold (rerun-round-1209): ends at world start, time ceiling with the hook, pass ceiling without
  ['pre-start hold back on the pass cap', 'return hookIn ? heldUs < kPreStartHoldMaxUs : held < kWbdMaxPasses;', 'return held < kWbdMaxPasses;'],
  ['pre-start hold without a ceiling', 'return hookIn ? heldUs < kPreStartHoldMaxUs : held < kWbdMaxPasses;', 'return true;'],
  ['pre-start hold ignores world start', 'if (!preStart || worldStarted) return false;', 'if (!preStart) return false;'],
  ['pre-start hold on every page-in', 'if (!preStart || worldStarted) return false;', 'if (worldStarted) return false;'],
  ['pre-start hold ceiling inclusive', 'heldUs < kPreStartHoldMaxUs', 'heldUs <= kPreStartHoldMaxUs'],
  ['pre-start hold hook missing holds forever', ': held < kWbdMaxPasses;', ': true;'],
  ['household lag uncapped', 'if (lag == kLagHousehold) return tries < kSettleHouseholdMaxTries;', 'if (lag == kLagHousehold) return true;'],
  ['household lag counted', 'if (lag == kLagHousehold) return tries < kSettleHouseholdMaxTries;', ''],
  ['settle odd tries wait', 'if (tries < 0) return false;', ''],
  ['spot twin: any key at the spot', 'lKey[j] != sKey[i] || ', ''],
  ['spot twin: level not compared', 'lLv[j] != sLv[i] || ', ''],
  ['spot twin: S rows count as lot objects', 'if (s.ContainsKey(lIds[j]) || used', 'if (used'],
  ['spot twin: a lot object pairs twice', 'used.ContainsKey(lIds[j]) || ', ''],
  ['spot twin: spot not compared', ' || !SameSpot(sPos[i], lPos[j])) continue;', ') continue;'],
  ['spot twin: spot tolerance 5 m', 'Math.Abs(a[0] - b[0]) <= 0.05f', 'Math.Abs(a[0] - b[0]) <= 5f'],
  ['N rows left not subtracted (docs/1000, §188)', '- Math.Max(0, nLeft);', '- 0;'],
  ['N row listed again still subtracted', 'return isN && !listed && !ruledOut;', 'return isN && !ruledOut;'],
  ['N row ruled out still subtracted', 'return isN && !listed && !ruledOut;', 'return isN && !listed;'],
  ['carried ledger overrides this world', 'if (!Role.ContainsKey(e.Key)) Role[e.Key] = e.Value;', 'Role[e.Key] = e.Value;'],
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
  ['catch-up added alarm counts from now', 'a.Off = tau; a.Next = CatchUpFirst(CatchUpLeftAt(a.LeftH, a.PeriodH, eH), a.PeriodH, tau, dtH);', 'a.Off = dtH; a.Next = CatchUpFirst(CatchUpLeftAt(a.LeftH, a.PeriodH, eH), a.PeriodH, dtH, dtH);'],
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
  ['§58 settle without cap','&& tries < kSettleMaxTries;', ';'],
  // killed only by RandomEquivalence (seeded reference test). Left out as unable to change an answer: IdentityDiff's `b[j].Id != 0`
  // and `a[i].Id != 0` id-pairing guards each alone (the other guard still keeps id 0 out of the id match).
  ['leveldiff tokens not sorted', 'r.Sort(delegate(KeyValuePair<string, int> x, KeyValuePair<string, int> y) { return string.CompareOrdinal(x.Key, y.Key); });', ''],
  ['rt same skips the first inventory line', 'for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;', 'for (int i = 1; i < a.Count; i++) if (a[i] != b[i]) return false;'],
  ['rt same takes a null inventory', 'censusA != censusB || invA == null || invB == null ||', 'censusA != censusB || invA == null ||'],
  ['identity remade match ignores the place', 'a[i].SameKey(b[j]) && a[i].SamePlace(b[j]) && (pass', 'a[i].SameKey(b[j]) && (pass'],
  ['identity any source change is native-only', 'if ((x.Src == 1) != (y.Src == 1))', 'if (x.Src != y.Src)'],
  ['identity level change not moved', 'if (x.SamePlace(y) && x.SamePos(y) && x.Lv == y.Lv) return;', 'if (x.SamePlace(y) && x.SamePos(y)) return;'],
  ['identity place change not moved', 'if (x.SamePlace(y) && x.SamePos(y) && x.Lv == y.Lv) return;', 'if (x.SamePos(y) && x.Lv == y.Lv) return;'],
  ['identity slot not in the place', 'ParKI == o.ParKI && Slot == o.Slot && InvK', 'ParKI == o.ParKI && InvK'],
  ['identity lot not in the place', 'InvKI == o.InvKI && LotCur == o.LotCur; }', 'InvKI == o.InvKI; }'],
  // docs/370 §54.10 catch-up cost: resumable run + timer-list cache
  ['cost: slice ends before its first fire (no progress)', 'if (slice > 0 && more != null && !more()) { s.Fires = fires; return false; }', 'if (more != null && !more()) { s.Fires = fires; return false; }'],
  ['cost: slice never counts its fires', 'fire(due);\r\n                slice++;', 'fire(due);'],
  ['cost: fires lost between slices', 'if (slice > 0 && more != null && !more()) { s.Fires = fires; return false; }', 'if (slice > 0 && more != null && !more()) { return false; }'],
  ['cost: budget ignored', 'if (slice > 0 && more != null && !more()) { s.Fires = fires; return false; }', ''],
  ['cost: added alarm read from the real clock', 'return Math.Max(0, leftH - eH);', 'return leftH;'],
  ['cost: whole-day alarm loses its anchored phase', 'if (eH <= 0 || (periodH > 0 && periodH % 24.0 == 0)) return leftH;', 'if (eH <= 0) return leftH;'],
  ['cost: park ignores the real clock', 'if (a.LeftH - eH < kParkWithinH) r.Add(a.Key);', 'if (a.LeftH < kParkWithinH) r.Add(a.Key);'],
  ['cost: drain edge exclusive', 'return eH >= kDrainAfterH;', 'return eH > kDrainAfterH;'],
  ['cache: identity not compared', 'if (map.TryGetValue(key, out e) && ReferenceEquals(e.Id, ident))', 'if (map.TryGetValue(key, out e))'],
  ['cache: off still caches', 'if (!On) return;\r\n                Entry e;', 'Entry e;'],
  ['cache: gone timers never evicted', 'foreach (KeyValuePair<object, Entry> kv in map) if (kv.Value.Pass != pass) drop.Add(kv.Key);', ''],
  ['cache: a hit is evicted', 'e.Pass = pass; Hits++;', 'Hits++;'],
  ['cache: leak never seen', 'public int Leak { get { return Math.Max(0, map.Count - Live); } }', 'public int Leak { get { return 0; } }'],
];
let killed = 0;
// docs/370 §58 (from e34add8a0): a first-try -7 that is only a lag settles uncounted before the counted failure; the forced
// retry stays the ceiling with its own line (the no-cap mutation is in the list above)
{
  const clear2 = body('static int CbClearEnsure(');
  const settle = pageIn.indexOf('CloudedCore.SettleWait('), counted = pageIn.indexOf('sCbFails[id] = ++f;');
  if (!(settle >= 0 && settle < counted) || !pageIn.includes('rc = CbClearEnsure(id, out lag, why == "savecomplete");') || !pageIn.includes('"cloudedborn: pagein-forced-retry lot=0x"')
    || !clear2.includes('if (tries == 0) lag = CloudedCore.kLagView;') || !clear2.includes('sp.Count, tries > 0 || last))') || !clear2.includes('{ lag = CloudedCore.kLagDestroy; return -7; }') || !clear2.includes('if (lot.Household != null && !hhKnown) { lag = CloudedCore.kLagHousehold; return -7; }')) {
    console.log('FAIL CbPageIn / CbClearEnsure: a lag must settle before the counted failure, the forced retry logs its own line'); process.exit(1);
  }
  console.log('first-try lag settles uncounted ok');
}
for (const [name, from, to] of mutants) {
  if (!core.includes(from)) { console.log('FAIL mutant anchor missing: ' + name); process.exit(1); }
  const mf = join(out, 'CloudedCore.mutant.cs'), me = join(out, 'cloudedcensus-mutant.exe');
  writeFileSync(mf, core.replace(from, to));
  if (kill(name, () => {
    execFileSync(CSC, ['/nologo', '/platform:x86', '/langversion:5', `/out:${me}`, join(import.meta.dirname, 'CloudedCensusTest.cs'), mf, join(ROOT, 'mods', 'ts3fixes', 'src', 'UnloadDesimCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypesCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedSlicedCore.cs')], { windowsHide: true, stdio: 'ignore' });
    return testPasses(me, name, 120_000);
  })) killed++;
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
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${mexe}`, join(import.meta.dirname, 'CloudedCensusTest.cs'), msrc, join(ROOT, 'mods', 'ts3fixes', 'src', 'UnloadDesimCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypesCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedSlicedCore.cs')], { windowsHide: true, stdio: 'pipe' });
  if (!kill('R4 mutation', () => testPasses(mexe, 'R4', 120_000))) process.exit(1);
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
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${mexe}`, join(import.meta.dirname, 'CloudedCensusTest.cs'), msrc, join(ROOT, 'mods', 'ts3fixes', 'src', 'UnloadDesimCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypesCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedSlicedCore.cs')], { windowsHide: true, stdio: 'pipe' });
  if (!kill('D10 mutation', () => testPasses(mexe, 'D10', 120_000))) process.exit(1);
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
  const from = '&& tries < kSettleMaxTries;', to = ';';
  if (!core.includes(from)) { console.log('FAIL settle mutation anchor missing (SettleWait cap)'); process.exit(1); }
  const msrc = join(out, 'cloudedcensus-mut-settle.cs'), mexe = join(out, 'cloudedcensus-mut-settle.exe');
  writeFileSync(msrc, core.replace(from, to));
  execFileSync(CSC, ['/nologo', '/optimize+', '/platform:x86', '/langversion:5', `/out:${mexe}`, join(import.meta.dirname, 'CloudedCensusTest.cs'), msrc, join(ROOT, 'mods', 'ts3fixes', 'src', 'UnloadDesimCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboatsCore.cs'), join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypesCore.cs'),
  join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedSlicedCore.cs')], { windowsHide: true, stdio: 'pipe' });
  if (!kill('settle mutation', () => testPasses(mexe, 'settle', 120_000))) process.exit(1);
  const page = body('static bool CbPageIn('), clear2 = body('static int CbClearEnsure(');
  const settle = page.indexOf('CloudedCore.SettleWait('), counted = page.indexOf('sCbFails[id] = ++f;');
  if (!(settle >= 0 && settle < counted) || !page.includes('rc = CbClearEnsure(id, out lag, why == "savecomplete");') || !page.includes('"cloudedborn: pagein-forced-retry lot=0x"')
    || !clear2.includes('if (tries == 0) lag = CloudedCore.kLagView;') || !clear2.includes('sp.Count, tries > 0 || last))') || !clear2.includes('{ lag = CloudedCore.kLagDestroy; return -7; }') || !clear2.includes('if (lot.Household != null && !hhKnown) { lag = CloudedCore.kLagHousehold; return -7; }')) {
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
    if (/step = "|\btry\b/.test(sp) || (sp.match(/CbReplayStep\(id, /g) || []).length !== 5) bad.push('CbSpecialReplay: sub-steps not isolated (5 with festival lights)');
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
    if (!fn(s.cx, 'internal static string CxCatchUp(Lot lot, ulong id, long t0, string path, CxFail late, CxThen then)').includes('catch (Exception x) { r = "FAIL " + x.GetType().Name + ": " + x.Message; CxUnpark(j); }')) bad.push('catch-up: throw not logged as FAIL with its message');
    if (!fn(s.cx, 'static void CxDone(').includes('if (r.StartsWith("FAIL ") && j.Late != null) { try { j.Late(); } catch (Exception) { } }')) bad.push('catch-up: a later-slice failure does not fail the check (§54.10)');
    if (!s.cx.includes('.StartsWith("FAIL ")')) bad.push('catch-up: failure not returned to CbFinish');
    const f = fn(s.cx, 'static void CbCatchUpFailed(');
    if (!f.includes('PatchCounters()[6010]++') || !f.includes('sCbReloadIn[id] = false') || !f.includes('sRcBorn.Remove(id)') || !f.includes('"cloudedborn: differs lot=0x"')) bad.push('CbCatchUpFailed: check not failed');
    if (!s.born.includes('CxFail cf = delegate { CbCatchUpFailed(id, ok, refill); };') || !s.born.includes('CxCatchUp(lot, id, cf, after);') || !fn(s.cx, 'static void CxAfter(').includes('if (r.StartsWith("FAIL ") && late != null) late();')) bad.push('CbFinish: catch-up failure ignored');
    const epb = fn(s.replay, 'static void CbReplayEpB(');
    if (!epb.includes('catch (Exception x) { throw new InvalidOperationException(step + ": "') || /DiagLine\("cloudedborn: replay lot=/.test(epb)) bad.push('EP-B: sub-step throw swallowed in the old line form');
    return bad;
  };
  const base = cxCheck(srcs);
  if (base.length) { for (const b of base) console.log('FAIL ' + b); process.exit(1); }
  const mut: [string, keyof S, string, string][] = [
    ['yield back to the swapped getter', 'cx', '((byte)sCxData.GetValue(t) & 0x40) == 0', '!(bool)tt.GetProperty("YieldRequired").GetValue(t, null)'],
    ['catch-up throw silent', 'cx', 'r = "FAIL " + x.GetType().Name + ": " + x.Message;', 'r = "threw " + x.GetType().Name;'],
    ['catch-up result dropped', 'born', 'CxCatchUp(lot, id, cf, after);', 'CxCatchUp(lot, id, null, after);'],
    ['sync failure not reported', 'cx', 'if (r.StartsWith("FAIL ") && late != null) late();', ''],
    ['later-slice failure dropped', 'cx', 'if (r.StartsWith("FAIL ") && j.Late != null) { try { j.Late(); } catch (Exception) { } }', ''],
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

// docs/370 §54.3 (spawngate-repro-sv-1207: the spawner catch-up line never fired on a re-cloud page-in): RcFinish runs the born
// catch-up (same CxRun, same gates) from the page-out clock kept in memory (RcLot.OutT), after the census and identity diff, logs
// path=recloud, and a throw fails the page-in's check.
{
  const rd = (n: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', n), 'utf8');
  const srcs = { cx: rd('CloudedCatchUp.cs'), rc: rd('CloudedRecloud.cs') };
  type S = typeof srcs;
  const rcCheck = (s: S): string[] => {
    const bad: string[] = [];
    if (!s.cx.includes('static void CxRecloud(Lot lot, ulong id, long outT, CxFail late, CxThen then) { CxAfter(lot == null || !CxOn() || outT <= 0 ? "off" : CxCatchUp(lot, id, outT, "recloud", late, then), lot, id, late, then); }')) bad.push('CxRecloud: not gated by CxOn or not from the page-out clock');
    if (!s.cx.includes('(path != null ? " path=" + path : "")')) bad.push('catch-up line: no path= tag');
    if (!s.rc.includes('rl2.OutT = FrozenPageOutCore.OutClock(FpoFrozen(id), sFpoTicks, Sims3.Gameplay.Utilities.SimClock.CurrentTicks);')) bad.push('RcOut: page-out clock not kept');
    const i0 = s.rc.indexOf('static void RcFinish('), fin = s.rc.slice(i0, s.rc.indexOf('\n        }', i0));
    const iL = fin.indexOf('DiagLine(l);'), iF = fin.indexOf('idl = FpRcIn('), iC = fin.indexOf('CxRecloud(lot, k.Id, r.OutT, rf, ra);');
    if (iC < 0 || iL < 0 || iF < 0 || iC < iL || iC < iF) bad.push('RcFinish: catch-up missing or before the census / identity diff');
    if (!fin.includes('bool live = CloudedIdentityCore.LotIn(k.Rc) && lot != null;') || !fin.includes('if (live) CxRecloud(')) bad.push('RcFinish: catch-up not on every lot that is in');
    if (!fin.includes('if (inOk) { c[kRcInOk]--; c[kRcInDiffer]++; }') || !fin.includes('"recloud: FAIL catch-up lot=0x"')) bad.push('RcFinish: catch-up failure not counted / logged');
    return bad;
  };
  const base = rcCheck(srcs);
  if (base.length) { for (const b of base) console.log('FAIL ' + b); process.exit(1); }
  const mut: [string, keyof S, string, string][] = [
    ['re-cloud catch-up ungated', 'cx', 'lot == null || !CxOn() || outT <= 0 ? "off"', 'lot == null || outT <= 0 ? "off"'],
    ['re-cloud from the born clock', 'cx', 'CxCatchUp(lot, id, outT, "recloud", late, then)', 'CxCatchUp(lot, id, CbBornSince(1), "recloud", late, then)'],
    ['page-out clock dropped', 'rc', 'rl2.OutT = FrozenPageOutCore.OutClock(FpoFrozen(id), sFpoTicks, Sims3.Gameplay.Utilities.SimClock.CurrentTicks);', ''],
    ['re-cloud catch-up never called', 'rc', 'if (live) CxRecloud(lot, k.Id, r.OutT, rf, ra);', 'if (false) { }'],
    ['re-cloud catch-up failure silent', 'rc', 'DiagLine("recloud: FAIL catch-up lot=0x"', 'DiagLine("recloud: catch-up lot=0x"'],
    ['path tag dropped', 'cx', '(path != null ? " path=" + path : "")', '""'],
  ];
  let k4 = 0;
  for (const [name, file, from, to] of mut) {
    if (!srcs[file].includes(from)) { console.log(`FAIL re-cloud catch-up mutation anchor missing: ${name}`); process.exit(1); }
    if (rcCheck({ ...srcs, [file]: srcs[file].replace(from, to) } as S).length === 0) { console.log(`FAIL re-cloud catch-up mutation survived: ${name}`); process.exit(1); }
    k4++;
  }
  console.log(`re-cloud catch-up from the page-out clock, after the census, path=recloud ok; mutations killed ${k4}/${mut.length}`);
}

// docs/370 §54.10 catch-up cost: the run over frames and the timer-list cache are wired where a parked alarm can never be saved or
// paged out, household / unknown scope cancels, the kill switch reaches native q 17, and the cache hit still checks liveness.
{
  const rd = (n: string) => readFileSync(join(ROOT, n), 'utf8').replace(/\r?\n/g, '\r\n');   // anchors are CRLF; LF checkouts too
  const srcs = { cx: rd('mods/ts3fixes/src/CloudedCatchUp.cs'), born: rd('mods/ts3fixes/src/CloudedBorn.cs'), sb: rd('mods/ts3fixes/src/CloudedSaveBarrier.cs'), fpo: rd('mods/ts3fixes/src/CloudedFrozenPageOut.cs'),
    inst: rd('mods/ts3fixes/src/Instantiator.cs'), xml: rd('tools/setup/build-fixes.ts'), nat: rd('native/ts3native/ts3native.cpp') };
  type S = typeof srcs;
  const fn = (t: string, sig: string) => { const i = t.indexOf(sig); return i < 0 ? '' : t.slice(i, t.indexOf('\n        }', i)); };
  const costCheck = (s: S): string[] => {
    const bad: string[] = [];
    const slice = fn(s.cx, 'static string CxSlice(');
    const iU = slice.indexOf('CxUnpark(j);'), iS = slice.indexOf('CloudedCore.CatchUpStep('), iP = slice.indexOf('if (!done) { CxPark(j, eH); return null; }');
    if (iU < 0 || iS < 0 || iP < 0 || iU > iS || iP < iS) bad.push('CxSlice: unpark before the step, park only an unfinished run');
    if (!slice.includes('bool sync = !j.Cost || CxSyncNow() || CloudedCore.CatchUpMustDrain(eH);') || !slice.includes('if (!sync) more = delegate { return CbNowUs() < end; };')) bad.push('CxSlice: budget only when the cost switch is on and nothing forces a finish');
    if (!fn(s.cx, 'static bool CxSyncNow()').includes('!sCbSaveHooked || sSaveBarrier || SaveInProgress() || GameStates.IsTravelling || !GameStates.IsLiveState')) bad.push('CxSyncNow: a save, travel or non-live state must finish the run now');
    const pump = fn(s.cx, 'static void CxPump()');
    if (!pump.includes('Household.ActiveHousehold == null ? "unknown-scope"') || !pump.includes('j.Lot.Household == Household.ActiveHousehold ? "household"') || !pump.includes('"lot-gone"')) bad.push('CxPump: household / unknown scope / lot gone must cancel');
    const iCan = pump.indexOf('if (cancel != null)'), iSl = pump.indexOf('CxSlice(j, false)');
    if (iCan < 0 || iSl < 0 || iCan > iSl || !pump.slice(iCan, iSl).includes('CxUnpark(j);')) bad.push('CxPump: a cancel unparks before any further slice');
    if (!fn(s.cx, 'static void CxFinishNow(').includes('CxUnpark(j);')) bad.push('CxFinishNow: drain unparks first');
    if (!fn(s.cx, 'static bool CxCostOn()').includes('HcWould(sYieldProbe, 17)') || !s.nat.includes('case 17: return g_clCatchUpKill == 1;') || !s.nat.includes('GetPrivateProfileIntW(L"Clouded", L"CatchUpCost", 1, ini) == 0 ? 1 : 0')) bad.push('kill switch: ts3native.ini [Clouded] CatchUpCost=0 through q 17');
    if (!s.cx.includes('job.Cache = new CloudedCore.CatchUpCache(job.Cost);')) bad.push('cache: off with the cost switch');
    const iHit = s.cx.indexOf('if (cache.TryGet(e.Key, t, out hit))'), hit = iHit < 0 ? '' : s.cx.slice(iHit, s.cx.indexOf('continue;\r\n                    }', iHit));
    if (!hit.includes('if ((bool)sCxCleared.GetValue(t, null)) continue;') || !hit.includes('if (co == null || co.Proxy == null) continue;') || !hit.includes('c.LeftH = Math.Max(0, (double)(((DateAndTime)sCxTicks.GetValue(t)).Ticks - now) / tph);')) bad.push('cache hit: cleared / destroyed owner skipped, time left re-read from the anchored clock');
    if (!s.cx.includes('foreach (object k in evicted) { cbs.Remove(k); owners.Remove(k); }')) bad.push('cache: evicted handles leave the callback map');
    if (!s.cx.includes('if (owner == null || owner is Sim) { cache.Put(e.Key, t, null); continue; }')) bad.push('cache: a Sim alarm stays out of the replay');
    const step = fn(s.born, 'static void CbStep(');
    if (!step.includes('CxPump();')) bad.push('CbStep: no pump');
    if (!fn(s.born, 'static void CbWorldQuit(').includes('CxJobsReset();')) bad.push('world quit: open runs not dropped');
    // docs/412 §3.2.2d: the barrier's settle pass drains the open runs (game and travel saves alike), and the settle runs before the write
    const iD = s.sb.indexOf('CxDrainAll(travel ? "travel" : "save");'), iPs = s.sb.indexOf('return SbPass(travel, paged);'), iRun = s.sb.indexOf('SaveBarrierCore.Run(travel'), mW = iRun < 0 ? null : /write,|DvRecheck\([^?;]*\) \? write\(\)|if \(!DvRecheck\([\s\S]{0,700}?return write\(\);/.exec(s.sb.slice(iRun).replace(/^[ \t]*\/\/[^\n]*\n/gm, '')), iW = mW ? iRun + mW.index : -1;   // direct-sim-save wraps the write in DvRecheck
    if (iD < 0 || iPs < 0 || iW < 0 || iPs > iW || iD < s.sb.indexOf('static bool SbPass(') || !/if \(sCxJobs\.Count > 0\) \{ work \+= sCxJobs\.Count; CxDrainAll\(/.test(s.sb)) bad.push('save / travel: open runs drained before the write');
    if (!fn(s.fpo, 'static string RcOut(ulong id, bool sliced)').includes('CxDrain(id, "recloud");')) bad.push('RcOut: open run drained before the page-out');
    if (!s.inst.includes('[Tunable] public static bool kCloudedCatchUpCost = true;') || !s.xml.includes('<kCloudedCatchUpCost value="True" />') || !s.inst.includes('[Tunable] public static int kCloudedCatchUpFrameUs = 2000;') || !s.xml.includes('<kCloudedCatchUpFrameUs value="2000" />')) bad.push('switch: kCloudedCatchUpCost ON, 2000 us a frame, in source and tuning XML');
    if (!fn(s.cx, 'static string CxCostTail(').includes('" cache-leak=" + c.Leak') || !fn(s.cx, 'static string CxCostTail(').includes('if (c.Leak > 0) k[6484]++;')) bad.push('log: cache size and leak in the catch-up line');
    return bad;
  };
  const base = costCheck(srcs);
  if (base.length) { for (const b of base) console.log('FAIL ' + b); process.exit(1); }
  const mut: [string, keyof S, string, string][] = [
    ['park before the step', 'cx', 'if (!done) { CxPark(j, eH); return null; }', 'if (!done) { return null; }'],
    ['no unpark on cancel', 'cx', 'sCxJobs.RemoveAt(0);\r\n                CxUnpark(j);', 'sCxJobs.RemoveAt(0);'],
    ['household cancel dropped', 'cx', 'j.Lot.Household == Household.ActiveHousehold ? "household"', 'false ? "household"'],
    ['save drain dropped', 'sb', 'CxDrainAll(travel ? "travel" : "save");', ''],
    ['settle pass never run', 'sb', 'return SbPass(travel, paged);', 'return false;'],
    ['page-out drain dropped', 'fpo', 'CxDrain(id, "recloud");', ''],
    ['no pump', 'born', 'CxPump();', ''],
    ['kill switch ignored', 'cx', 'HcWould(sYieldProbe, 17)', 'false'],
    ['budget while saving', 'cx', '!sCbSaveHooked || sSaveBarrier || SaveInProgress() || GameStates.IsTravelling || !GameStates.IsLiveState', '!sCbSaveHooked || GameStates.IsTravelling || !GameStates.IsLiveState'],
    ['cache hit ignores a destroyed owner', 'cx', 'if (co == null || co.Proxy == null) continue;', 'if (co == null) continue;'],
    ['cache always on', 'cx', 'job.Cache = new CloudedCore.CatchUpCache(job.Cost);', 'job.Cache = new CloudedCore.CatchUpCache(true);'],
    ['switch default off', 'inst', '[Tunable] public static bool kCloudedCatchUpCost = true;', '[Tunable] public static bool kCloudedCatchUpCost = false;'],
  ];
  let k5 = 0;
  for (const [name, file, from, to] of mut) {
    if (!srcs[file].includes(from)) { console.log(`FAIL catch-up cost mutation anchor missing: ${name}`); process.exit(1); }
    if (costCheck({ ...srcs, [file]: srcs[file].replace(from, to) } as S).length === 0) { console.log(`FAIL catch-up cost mutation survived: ${name}`); process.exit(1); }
    k5++;
  }
  console.log(`catch-up cost wired: slices park / unpark, drains at save / travel / page-out, scope cancels, kill switch q 17, cache liveness; mutations killed ${k5}/${mut.length}`);
}

// docs/370 §54.10 ordering: with the run spread over frames, the page-in steps that add objects or alarms (time statues, spawner
// catch-ups, the re-cloud day replay) wait for the run's end: a pending run owns them, they run once after the failure verdict
// (later slice, drain at save / travel / page-out, household / unknown-scope cancel), never for a lot gone, never twice.
{
  const rd = (n: string) => readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', n), 'utf8').replace(/\r?\n/g, '\r\n');   // anchors are CRLF; LF checkouts too
  const srcs = { cx: rd('CloudedCatchUp.cs'), born: rd('CloudedBorn.cs'), rc: rd('CloudedRecloud.cs') };
  type S = typeof srcs;
  const fn = (t: string, sig: string) => { const i = t.indexOf(sig); return i < 0 ? '' : t.slice(i, t.indexOf('\n        }', i)); };
  const cnt = (t: string, n: string) => t.split(n).length - 1;
  const ordCheck = (s: S): string[] => {
    const bad: string[] = [];
    if (!s.born.includes('CxThen after = delegate { CtsReplay(lot, id); SwPageIn(lot); }; CxCatchUp(lot, id, cf, after);') || cnt(s.born, 'CtsReplay(lot, id)') !== 1 || cnt(s.born, 'SwPageIn(lot)') !== 1) bad.push('CbFinish: time statues / spawner catch-ups must wait for the catch-up run');
    if (!s.rc.includes('long raT = r.OutT; ulong raId = k.Id;') || !s.rc.includes('CxThen ra = delegate { CbSeasonRecloud(lot, raId, raT); };') || !s.rc.includes('CxRecloud(lot, k.Id, r.OutT, rf, ra);') || cnt(s.rc, 'CbSeasonRecloud(') !== 1) bad.push('RcFinish: the day replay must wait for the catch-up run, with the page-out clock read now');
    if (!s.cx.includes('if (r == null) { j.Then = then; sCxJobs.Add(j);')) bad.push('pending run: the waiting steps not kept on the job');
    const af = fn(s.cx, 'static void CxAfter(');
    const iP = af.indexOf('if (r == "pending") return;'), iL = af.indexOf('if (r.StartsWith("FAIL ") && late != null) late();'), iT = af.indexOf('CxThenRun(then, lot, id);');
    if (iP < 0 || iL < 0 || iT < 0 || iP > iL || iL > iT) bad.push('CxAfter: pending returns first; failure verdict before the waiting steps');
    if (!s.cx.includes('static void CxThenRun(CxJob j) { CxThen t = j.Then; j.Then = null; CxThenRun(t, j.Lot, j.Id); }')) bad.push('CxThenRun: take-once (no double apply on a later drain)');
    if (!fn(s.cx, 'static void CxThenRun(CxThen then, Lot lot, ulong id)').includes('if (then == null || lot == null || lot.HasBeenDestroyed) return;')) bad.push('CxThenRun: never for a lot gone');
    const dn = fn(s.cx, 'static void CxDone(');
    const iDl = dn.indexOf('j.Late();'), iDt = dn.indexOf('CxThenRun(j);');
    if (iDl < 0 || iDt < 0 || iDt < iDl) bad.push('CxDone: the waiting steps run at the run end, after the failure verdict');
    if (!fn(s.cx, 'static void CxPump()').includes('if (cancel != "lot-gone") CxThenRun(j);')) bad.push('CxPump: a scope cancel still runs the waiting steps; a lot gone does not');
    if (!fn(s.cx, 'static void CxFinishNow(').includes('CxDone(j, r, why);')) bad.push('CxFinishNow: a drain (save / travel / page-out) ends through CxDone');
    return bad;
  };
  const base = ordCheck(srcs);
  if (base.length) { for (const b of base) console.log('FAIL ' + b); process.exit(1); }
  const mut: [string, keyof S, string, string][] = [
    ['time statues before the run end', 'born', 'CxThen after = delegate { CtsReplay(lot, id); SwPageIn(lot); };', 'CtsReplay(lot, id); CxThen after = delegate { SwPageIn(lot); };'],
    ['spawner catch-ups before the run end', 'born', 'CxThen after = delegate { CtsReplay(lot, id); SwPageIn(lot); };', 'SwPageIn(lot); CxThen after = delegate { CtsReplay(lot, id); };'],
    ['re-cloud day replay before the run end', 'rc', 'CxThen ra = delegate { CbSeasonRecloud(lot, raId, raT); };', 'CbSeasonRecloud(lot, raId, raT); CxThen ra = null;'],
    ['re-cloud day replay reads a later clock', 'rc', 'CbSeasonRecloud(lot, raId, raT)', 'CbSeasonRecloud(lot, k.Id, r.OutT)'],
    ['waiting steps run while pending', 'cx', 'if (r == "pending") return;', ''],
    ['waiting steps not kept on the job', 'cx', 'j.Then = then; ', ''],
    ['run end skips the waiting steps', 'cx', 'CxThenRun(j);   // §54.10 ordering', '//'],
    ['scope cancel drops the waiting steps', 'cx', 'if (cancel != "lot-gone") CxThenRun(j);', ''],
    ['lot gone runs the waiting steps', 'cx', 'if (cancel != "lot-gone") CxThenRun(j);', 'CxThenRun(j);'],
    ['double apply (not take-once)', 'cx', 'CxThen t = j.Then; j.Then = null;', 'CxThen t = j.Then;'],
    ['destroyed lot runs the waiting steps', 'cx', 'if (then == null || lot == null || lot.HasBeenDestroyed) return;', 'if (then == null) return;'],
    ['waiting steps before the failure verdict', 'cx', 'if (r.StartsWith("FAIL ") && late != null) late();\r\n            CxThenRun(then, lot, id);', 'CxThenRun(then, lot, id);\r\n            if (r.StartsWith("FAIL ") && late != null) late();'],
  ];
  let k6 = 0;
  for (const [name, file, from, to] of mut) {
    if (!srcs[file].includes(from)) { console.log(`FAIL catch-up ordering mutation anchor missing: ${name}`); process.exit(1); }
    if (ordCheck({ ...srcs, [file]: srcs[file].replace(from, to) } as S).length === 0) { console.log(`FAIL catch-up ordering mutation survived: ${name}`); process.exit(1); }
    k6++;
  }
  console.log(`catch-up ordering: time statues / spawners / re-cloud day replay wait for the run end, once, scope cancel runs them, lot gone not; mutations killed ${k6}/${mut.length}`);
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

// docs/370 §104: R2 at the mark and at every check against it (page-in, round trip by mark, identity, the data-object wait);
// R3: the mark stores the native-only keys and the page-in compare list carries them; the save / reload snaps stay plain CbState.
{
  const born = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedBorn.cs'), 'utf8');
  const ident = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedIdentity.cs'), 'utf8');
  const hb = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedHouseboats.cs'), 'utf8');
  const cwt = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedWorldTypes.cs'), 'utf8');
  const need: [string, string][] = [
    [born, 'CbStateMk(lot, lot.LotId, markSp, "mark")'], [born, 'CbStateMk(lot, id, null, "pagein", CbCarryLedger(id))'], [born, 'CbStateMk(lot, lot.LotId, rtSp ?? (rtSp = CbSpawned()), "roundtrip")'],
    [born, 'CbStateMk(lot, k.Id, null, null).Count'], [ident, 'CbStateMk(lot, lot.LotId, sp ?? (sp = CbSpawned()), null)'],
    [born, 'sCbMarkNoScript[lot.LotId] = st.NoScript;'], [hb, 'sCbMarkNoScript[id] = r.St.NoScript;'], [born, 'if (sCbMarkNoScript.TryGetValue(id, out mns)) CloudedCore.AddNoScript(ma, mns);'],
    // §104.10 (bp-treedrop 1209): the hidden ids at a born page-in leave out effects and vector Sims (taken out as Fx / NativeLessSims)
    [born, 'hidIds = CloudedCore.HiddenIds(hv, hn, seen, ruled);'], [born, 'foreach (ulong h in hidIds.Keys) l.Set(h, CloudedCore.kRoleN);'],
    [born, 'if (CloudedCore.NativeOnlyOut(kt) || (Simulator.GetProxy(o) != null && GameObject.GetObject<Sim>(o) != null)) ruled[hv[i]] = true;'],
    [born, 'CloudedCore.AddNoScript(l, s.NoScript);'], [cwt, 'foreach (ObjectSpawner s in Queries.GetObjects<ObjectSpawner>())'], [cwt, 'spawned.ContainsKey(g.ObjectId.Value)) continue;'],
    // §232: count and worth only for a spawn in the lot's own list; an outside one leaves Outside; a foreign-owned object's worth as its count
    [born, 's.Outside++; s.OutIds.Add(g.ObjectId.Value);'], [cwt, 'if (vec) inList[i] = v;'], [cwt, 'CloudedCore.SpawnOutParts(st.Ids, spawned, inList, st.OutIds, st.StrayIds, out cut, out value, out outside);\n            int n = CloudedCore.SpawnOut('],
    [cwt, 'st.Spawn += n; st.Count -= cut; st.Outside -= outside;'], [cwt, 'st.Worth = (uint)((int)st.Worth - value);'],
    [born, 's.Foreign++;\n                            if (CloudedCore.HeldInVector(World.GetManagerIdForObject(g.ObjectId), World.GlobalObjectManagerId.Value)) { kept++; keptValue += g.Value; }'],
  ];
  for (const [s, n] of need) if (!s.replace(/\r\n/g, '\n').includes(n)) { console.log(`FAIL §104: missing ${n}`); process.exit(1); }
  // never loosened: no class-level skip beyond the effect type, no CbStateMk at the save / reload snaps
  if (!born.includes('CbLotState ss = CbState(lot, lot.LotId); ss.Recs') || !born.includes('CbLotState b = CbState(lot, e.Key, e.Value.Kept, e.Value.N);') || cwt.includes('CwtCeSpawned')) { console.log('FAIL §104: save/reload snaps must stay plain CbState; CE-only walk replaced'); process.exit(1); }
  console.log('§104 R1/R2/R3 wiring ok');
}
// docs/clouded-mutations-seasons: kCloudedSeasonReplay default on and wired (re-cloud day replay M16, festival lights M3)
{
  const rd = (f: string) => readFileSync(join(ROOT, f), 'utf8');
  const need: [string, string][] = [
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedSeasonReplay = true;'],
    ['tools/setup/build-fixes.ts', '<kCloudedSeasonReplay value="True" />'],
    ['mods/ts3fixes/src/CloudedRecloud.cs', 'CxThen ra = delegate { CbSeasonRecloud(lot, raId, raT); };'],
    ['mods/ts3fixes/src/CloudedSpecial.cs', 'CbFestivalLights(lot);'],
    ['mods/ts3fixes/src/CloudedSeasonReplay.cs', 'Instantiator.kCloudedSeasonReplay && ShortcutOn("cloudedborn")'],
    ['mods/ts3fixes/src/CloudedSeasonReplay.cs', 'Household.ActiveHousehold == null || lot.Household != null && lot.Household == Household.ActiveHousehold'],
    ['mods/ts3fixes/src/CloudedDayReplay.cs', 'long t0 = since >= 0 ? since : CbBornSince(tph);'],
    // docs/370 §161: M18 + M4 always on with cloudedborn, the rest behind kCloudedSeasonReplay
    ['mods/ts3fixes/src/CloudedSeasonMutations.cs', 'Patch(sSmEditTown, "ChangeLotTypeHelper", typeof(CbLotTypeHook), "HelperHook", "HelperOrig");'],
    ['mods/ts3fixes/src/CloudedSeasonMutations.cs', 'if (lot == null || CbCount() <= 0 || CbIndex(lot.LotId) < 0) return false;'],
    ['mods/ts3fixes/src/CloudedSeasonMutations.cs', 'if (!CbSeasonOn()) return null;'],
    ['mods/ts3fixes/src/CloudedSeasonMutations.cs', 'if (Household.ActiveHousehold == null) return "unknown-scope";'],
    ['mods/ts3fixes/src/CloudedSeasonMutations.cs', 'if (CbSeasonOn() && h.EggHuntLot != null && CbIndex(h.EggHuntLot.LotId) >= 0)'],
    ['mods/ts3fixes/src/CloudedBorn.cs', 'ApplyCloudedSeasonMutations();'],
    ['mods/ts3fixes/src/CloudedBorn.cs', 'SpTravelHook(); SmWorldLoaded();'],
    ['mods/ts3fixes/src/CloudedRecloud.cs', 'string fest = RcFestivalRefusal(lot);'],
    ['mods/ts3fixes/src/CloudedRecloud.cs', 'if (!k || kind != "festival" && RcFestivalRefusal(lot) != null) continue;'],
    // docs/370 §164: the refusal goes through FlRefusal (off = the M4 string), the live rule through FlDue, the page-in through FlMarkerReplay
    ['mods/ts3fixes/src/CloudedSeasonMutations.cs', 'static string RcFestivalRefusal(Lot lot) { return FlRefusal(lot); }'],
    ['mods/ts3fixes/src/CloudedSeasonMutations.cs', 'if (FlMarkerReplay(lot, ms)) return;'],
    ['mods/ts3fixes/src/CloudedSpecial.cs', 'CloudedSpecialCore.Must(CloudedCore.AdvKeysDue(CloudedIc.Expect(Lo(id), Hi(id), 5)), FlDue(lot),'],
    ['mods/ts3fixes/src/CloudedRecloud.cs', 'FlCapture(lot, id);'],
    ['mods/ts3fixes/src/CloudedFestivalLots.cs', 'static bool FlOn() { return Instantiator.kCloudedFestivalLots && CbSeasonOn() && AcOn(); }'],
    ['mods/ts3fixes/src/Instantiator.cs', 'public static bool kCloudedFestivalLots = true;'],
    ['mods/ts3fixes/src/CloudedSpecial.cs', 'delegate { SmMarkerReplay(lot); }'],
  ];
  for (const [f, n] of need) if (!rd(f).includes(n)) { console.log(`FAIL season replay: ${f} missing ${n}`); process.exit(1); }
  console.log('season replay wiring ok');
}

// docs/370 §54.6 catch-up items: each switch ON in source and TUNING_XML, gated in CxAllowed after the §54 lists, CxRun's exits unchanged
{
  const rd = (n: string) => readFileSync(join(ROOT, n), 'utf8').replace(/\r?\n/g, '\r\n');   // anchors are CRLF; LF checkouts too
  const cu = rd('mods/ts3fixes/src/CloudedCatchUp.cs');
  const need: [string, string][] = [
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedCatchUpFishingSpots = true;'],
    ['tools/setup/build-fixes.ts', '<kCloudedCatchUpFishingSpots value="True" />'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'if (CxItemOn(CloudedCore.CatchUpItem(k))) return k;'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'case "fishingspot": return Instantiator.kCloudedCatchUpFishingSpots;'],
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedCatchUpFishTankDirt = true;'],
    ['tools/setup/build-fixes.ts', '<kCloudedCatchUpFishTankDirt value="True" />'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'a.Once = once; a.Steps = endSteps;'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'if (Household.ActiveHousehold == null) { CeExempt(lot); return "mechanisms=none " + head + " unknown-scope"; }'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'if (lot.Household != null && lot.Household == Household.ActiveHousehold) { CeExempt(lot); return "mechanisms=none " + head + " household"; }'],
    // docs/403 §1b coop eggs: switch ON in source and tuning, producer flag in the snapshot, log tail, harness ops
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedCatchUpCoopEggs = true;'],
    ['tools/setup/build-fixes.ts', '<kCloudedCatchUpCoopEggs value="True" />'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'case "coopeggs": return Instantiator.kCloudedCatchUpCoopEggs;'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'a.Producer = endSteps > 0 && CloudedCore.IsProducer(name);'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', '+ CeTail(j.Coops.Count, j.Fired)'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'if (op == "catchupcoop") return CePlace();'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'if (pc >= a.Steps) return;'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'a.Once = once; a.Steps = endSteps; a.Owner = owner;'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', '+ " fires=" + fires + CeState(lot);'],
    ['mods/ts3fixes/src/CloudedCatchUpCoop.cs', 'const int kCeBatches = 6498, kCeCoops = 6499, kCeExempt = 6500;'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'if (owner == null || owner is Sim) { cache.Put(e.Key, t, null); continue; }'],
    // docs/403 §4.8 G1-G3: one default-off switch per family, wired through CxItemOn, calls counted per family
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedGenericProducers = false;'],
    ['tools/setup/build-fixes.ts', '<kCloudedGenericProducers value="False" />'],
    ['mods/ts3fixes/src/GenericCatchUp.cs', "case 'R': return Instantiator.kCloudedGenericProducers;"],
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedGenericDecay = false;'],
    ['tools/setup/build-fixes.ts', '<kCloudedGenericDecay value="False" />'],
    ['mods/ts3fixes/src/GenericCatchUp.cs', "case 'D': return Instantiator.kCloudedGenericDecay;"],
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedGenericProcesses = false;'],
    ['tools/setup/build-fixes.ts', '<kCloudedGenericProcesses value="False" />'],
    ['mods/ts3fixes/src/GenericCatchUp.cs', "case 'T': return Instantiator.kCloudedGenericProcesses;"],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'default: return GcFamilyOn(CloudedCore.GenericFamily(item));'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'GcCount(a.Name);'],
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedCatchUpPlausible = true;'],
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedCatchUpFireDamp = true;'],
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedCatchUpStaleOnce = true;'],
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedProtestPage = true;'],
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedHolidayLights = true;'],
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedStoneCleanup = true;'],
    ['tools/setup/build-fixes.ts', '<kCloudedCatchUpStaleOnce value="True" />'],
    ['tools/setup/build-fixes.ts', '<kCloudedProtestPage value="True" />'],
    ['tools/setup/build-fixes.ts', '<kCloudedHolidayLights value="True" />'],
    ['tools/setup/build-fixes.ts', '<kCloudedStoneCleanup value="True" />'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'if (once && Instantiator.kCloudedCatchUpStaleOnce) a.SpanH = CloudedCore.OnceSpanH(ApKey(cb));'],
    ['mods/ts3fixes/src/Fixes.cs', 'case "cloudedstonecleanup": return Instantiator.kCloudedStoneCleanup;'],
    ['mods/ts3fixes/src/CloudedBorn.cs', 'ApplyCatchupTimed();'],
    ['mods/ts3fixes/src/CloudedRecloud.cs', 'try { TlLightsOut(lot); } catch (Exception) { }'],
    ['mods/ts3fixes/src/CloudedSpawnerSweep.cs', 'try { TlLightsIn(lot); }'],
    ['tools/setup/build-fixes.ts', '<kCloudedCatchUpPlausible value="True" />'],
    ['tools/setup/build-fixes.ts', '<kCloudedCatchUpFireDamp value="True" />'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'if (a.Allowed && !once && Instantiator.kCloudedCatchUpPlausible)'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'try { f.ExtinguishFire(); n++; } catch (Exception) { }'],
    ['mods/ts3fixes/src/Instantiator.cs', '[Tunable] public static bool kCloudedCatchUpSeasonJump = true;'],
    ['tools/setup/build-fixes.ts', '<kCloudedCatchUpSeasonJump value="True" />'],
    ['mods/ts3fixes/src/CloudedCatchUp.cs', 'int act = CxSjAction(po as Plant, a.Next, dt, tph, now);'],
    ['mods/ts3fixes/src/CloudedSeasonMutations.cs', '!Instantiator.kCloudedCatchUpSeasonJump) return;'],
  ];
  for (const [f, n] of need) if (!rd(f).includes(n)) { console.log(`FAIL catch-up items: ${f} missing ${n}`); process.exit(1); }
  // a switch whose case is missing would silently stay on the once-fire: every item row needs its case
  const core = rd('mods/ts3fixes/src/CloudedCore.cs');
  const items = [...core.matchAll(/new (?:string|object)\[\] \{ "([a-z]+)", (?:[0-9]+, )?"[A-Z]/g)].map(m => m[1]);
  // docs/403 §4.8: a generic family row is switched by its family (GenericFamily case + GcFamilyOn case for that family)
  const gfam = core.slice(core.indexOf('public static char GenericFamily('), core.indexOf('default:', core.indexOf('public static char GenericFamily(')));
  const gcu = rd('mods/ts3fixes/src/GenericCatchUp.cs');
  const famOf = (it: string) => { const m = gfam.match(new RegExp(`case "${it}":[^\n]*return '([RDT])'`)); return m ? m[1] : null; };
  for (const it of items) if (!cu.includes(`case "${it}": return Instantiator.kCloudedCatchUp`) && !(famOf(it) && gcu.includes(`case '${famOf(it)}': return Instantiator.kCloudedGeneric`))) { console.log(`FAIL catch-up item ${it} has no switch case`); process.exit(1); }
  if (items.length < 1) { console.log('FAIL catch-up items: table not found'); process.exit(1); }
  // §54.7: the fire damp runs after the household / unknown-scope exits and before the replay (no fire alarm once-fires)
  const iHh = cu.indexOf('" household";'), iDamp = cu.indexOf('? CxFireDamp(lot) : 0;'), iRun = cu.indexOf('CloudedCore.CatchUpBegin(job.St, snap);');
  if (!(iHh > 0 && iDamp > iHh && iRun > iDamp)) { console.log('FAIL catch-up: CxFireDamp not between the exits and CatchUpBegin'); process.exit(1); }
  // §54.8: the season step reads after the exits; the per-day decision sits before the callback; the end update after CatchUpRun
  const iSj = cu.indexOf('int act = CxSjAction('), iCb = cu.indexOf('try { cb(); }'), iEnd = cu.indexOf('sp.UpdateVisuals()');
  if (!(iHh > 0 && iSj > iHh && iCb > iSj && iEnd > iRun)) { console.log('FAIL catch-up: season jump not wired between the exits, the callback and the end update'); process.exit(1); }
  // fishing-spot alarms leave the replay and get their net state once (no per-day VFX churn)
  if (!/f\.Set\(name, a\.LeftH, \(AlarmTimerCallback\)cb\);\s*a\.Allowed = false;/.test(cu)) { console.log('FAIL catch-up: fishing alarms still replayed'); process.exit(1); }
  console.log(`catch-up items wiring ok (${items.length})`);
}
// docs/370 §208: a re-clouded lot (sRcLots out, sRcSaved paged in at this save) is never staged on the save-load defer list; the
// check sits after DeferListable and before the stage call. Mutants: the check dropped, or only one of the two sets read.
{
  const csl = readFileSync(join(ROOT, 'mods', 'ts3fixes', 'src', 'CloudedSaveLoad.cs'), 'utf8');
  const guard = 'if (sRcLots.ContainsKey(lot.LotId) || sRcSaved.ContainsKey(lot.LotId)) { reclouded++; continue; }';
  const ok = (s: string) => { const iL = s.indexOf('if (!npc && !CloudedCore.DeferListable(d, community, owned, vac))'), iG = s.indexOf(guard), iS = s.indexOf('CloudedIc.DeferStage(vac || npc ? 4 : 1,'); return iL > 0 && iG > iL && iS > iG && s.includes('"re-clouded " + reclouded'); };
  if (!ok(csl)) { console.log('FAIL §208 CslStage: re-clouded lots not kept off the defer list'); process.exit(1); }
  const muts = [csl.replace(guard, ''), csl.replace(guard, guard.replace('sRcLots.ContainsKey(lot.LotId) || ', '')), csl.replace(guard, guard.replace(' || sRcSaved.ContainsKey(lot.LotId)', ''))];
  if (muts.some(ok)) { console.log('FAIL §208 mutant survived'); process.exit(1); }
  console.log('§208 re-clouded lots off the defer list, 3 mutants killed');
}
// docs/415 §2 (kCloudedResorts): the resort's DoUpdate is skipped only while the lot is out and a known active household does not own it, it
// runs once at page-in; a resort stays loaded for any check-in, an owning household or no known active household. Each piece is checked on the
// source; every mutant (a guard dropped) must fail the same check.
{
  const dir = join(ROOT, 'mods', 'ts3fixes', 'src');
  const rz = readFileSync(join(dir, 'CloudedResort.cs'), 'utf8'), dr = readFileSync(join(dir, 'CloudedDayReplay.cs'), 'utf8'), cb = readFileSync(join(dir, 'CloudedBorn.cs'), 'utf8'), cc = readFileSync(join(dir, 'CloudedCensus.cs'), 'utf8');
  const skipLine = 'return RzOn() && lot != null && hh != null && hh.RealEstateManager != null && hh.RealEstateManager.FindVenueProperty(lot) == null && CbOut(lot);';
  const factGuard = 'if (hh == null || hh.RealEstateManager == null || hh.RealEstateManager.FindVenueProperty(lot) != null) { if (!sRvQuiet) sRzMarkKept++; return CloudedCore.kYes; }';
  const ok = (s: string) => s.includes(skipLine) && s.includes(factGuard) && s.includes('bool born = checkins == 0;') && s.includes('if (c == null) { if (!sRvQuiet) sRzMarkKept++; return CloudedCore.kYes; }')
    && s.includes('try { lot = sRzOwner.GetValue(rm) as Lot; skip = RzSkip(lot); }') && s.includes('catch (Exception) { skip = false; }') && s.includes('if (!skip) { DoUpdateOrig(); return; }')
    && s.includes('if (lot.CommercialLotSubType != CommercialLotSubType.kEP10_Resort) return CloudedCore.kNo;') && s.includes('if (!RzOn()) return CloudedCore.kYes;')
    && s.indexOf('sRzMissed.Remove(id);') > 0 && s.indexOf('sRzMissed.Remove(id);') < s.indexOf('Bind(typeof(RzVoidFn), rm, sRzDoUpdate)');
  if (!ok(rz) || !dr.includes('RzCatchUp(lot, id);') || !cb.includes('RzReset();') || !cc.includes('f.Resort = RzResortFact(lot);')) { console.log('FAIL docs/415 resort wiring'); process.exit(1); }
  const muts = [
    rz.replace(' && hh != null', ''), rz.replace(' && hh.RealEstateManager.FindVenueProperty(lot) == null', ''), rz.replace(' && CbOut(lot);', ';'), rz.replace('return RzOn() && ', 'return '),
    rz.replace('hh == null || ', ''), rz.replace(' || hh.RealEstateManager.FindVenueProperty(lot) != null', ''), rz.replace('bool born = checkins == 0;', 'bool born = true;'),
    rz.replace('if (c == null) { if (!sRvQuiet) sRzMarkKept++; return CloudedCore.kYes; }', ''), rz.replace('catch (Exception) { skip = false; }', 'catch (Exception) { skip = true; }'),
    rz.replace('if (!RzOn()) return CloudedCore.kYes;', ''), rz.replace('sRzMissed.Remove(id);', ''),
  ];
  const surv = muts.findIndex(ok);
  if (surv >= 0) { console.log('FAIL docs/415 resort mutant ' + surv + ' survived'); process.exit(1); }
  if (ok(rz.replace('sRzMissed.Remove(id);', '').replace('((RzVoidFn)Bind(typeof(RzVoidFn), rm, sRzDoUpdate))();', 'sRzMissed.Remove(id); ((RzVoidFn)Bind(typeof(RzVoidFn), rm, sRzDoUpdate))();')) !== true) { console.log('FAIL docs/415 order check too strict'); process.exit(1); }
  console.log('docs/415 resort skip + catch-up + stay-loaded wired, ' + muts.length + ' mutants killed');
}
