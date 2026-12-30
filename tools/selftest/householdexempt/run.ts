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
import { testPasses, once, killed as isKilled } from '../mutant.ts';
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

// compile HhTest with the cores (one replaced by mutated text) and run it; true = every case passed, false = the test's own FAIL;
// a compile error, start failure, crash or hang throws and is never a kill (tools/selftest/mutant.ts)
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
  return testPasses(exe, swap ? tag : '', 60000);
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
  ['CloudedRecSkip.cs', 'catch (Exception) { return true; }   // unknown scope counts as household'],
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
  ['CloudedHomesAtLoad.cs', 'int born = HlPageAll("arrival home pick", c, left);'],
  ['CloudedHomesAtLoad.cs', 'int born = HlPageAll("arrival university pick", c, left);'],
  ['CloudedHomesAtLoad.cs', 'CloudedHomesCore.PageBefore(true, cands, HlBorn, delegate (ulong id) { return HlPage(id, why); }, kHlTries, delegate { }, left);'],
  ['CloudedHomesAtLoad.cs', 'foreach (Sim s in hh.AllActors) { n++; if (HouseholdExempt(s)) ex++; if (IsPlayerSim(s)) pl++; }'],
  ['CloudedHomesAtLoad.cs', 'return CloudedHomesCore.Required(n, ex, pl);'],
  ['CloudedHomesAtLoad.cs', 'if (!HlOn() || !GameStates.IsTravelling) return;'],
  ['CloudedBorn.cs', 'if (g == CloudedCore.kCloudable) g = CloudedCore.HeldGate(g, CldHeld(lot, hh));'],
  // docs/2016: household things hold the lot, at the held check and as the last test per object of a take-out
  ['CloudedBorn.cs', 'if (HmRecorded(all[i].ObjectId.Value) || ((CoOn() || all[i].GetOwnerLot() != null) && OhHousehold(all[i], lot, hh, ref spawned, out who) != CloudedCore.kOwnNone)) owned = true;'],
  ['CloudedBorn.cs', 'return CloudedCore.Held(sim, suitcase, car || owned);'],
  ['CloudedRecloud.cs', 'pre = OhRefusal(lot, vector, null, ohSeen);'],
  ['CloudedRecloud.cs', 'if (why == null) why = OhRefusal(lot, rkDrop, kept, ohSeen);'],
  ['CloudedOwnedHold.cs', 'bool taken = HmRecorded(g.ObjectId.Value);'],
  ['ModGuard.cs', 'if (ok && !fromDispose) HmTaken(from, obj);'],
  ['CloudedBorn.cs', 'if (r == 0 && !travel) try { PlayedSyncKey(); PlayedSeal(); HmSave(); } catch (Exception) { }'],
  ['CloudedBorn.cs', 'return lot.IsResidentialLot && t != WorldType.Base && t != WorldType.Downtown;'],
  ['CloudedBorn.cs', 'if (r == CloudedCore.kCloudable) { r = CloudedCore.HeldGate(r, CldHeld(lot, hh)); if (r != CloudedCore.kCloudable) CbHeldBorn(id, r); }'],
  ['CloudedCensus.cs', 'if (r == CloudedCore.kCloudable) r = CloudedCore.HeldGate(r, CldHeld(lot, hh));'],
  // docs/370 sec. 187: second mark pass, its home / held gate, the row read in the pass, the pass-1 deferral hook
  ['CloudedBorn.cs', 'if (r == CloudedCore.kHomeUnknownHh && hbUnit == 0) Cb2Defer(lot, markSp);'],
  ['CloudedSaveBarrier.cs', 'write = delegate { if (CbLive()) RsSaveCheck(); if (CbLive()) SgWriteJudge(travel, kind, notSettled); if ((warn != null || kept) && kind != CloudedSaveGuardCore.kHold) { copied = SbCopyOld(travel); if (blocked = copied == -1 && !travel && CbLive() && sSgName.Length > 0 && !CloudedSaveGuardCore.TargetGone) { SgNotWritten(); return 11; } } return SgKeepWrite(travel, kind, delegate { return SgManifestWrite(travel, kind, delegate { return FcL1SaveWrite(ea); }); }); };'],
  ['CloudedSaveGuard.cs', 'while (CloudedCore.SaveRetry(left, travel || sSgMove || Instantiator.kCloudedSavePageInFirst, unchecked(System.Environment.TickCount - sSgT0)))'],
  ['CloudedSaveGuard.cs', 'bool hh = CarryExempt(LotManager.GetLot(e.Id));'],
  ['CloudedSaveGuard.cs', 'bool r = !e.Older && !SaveRun.Cur.sSgWrite && CloudedSaveGuardCore.Refuses(bad, ignored, hh, before, '],
  ['CloudedSaveLoad.cs', 'bool refuse = SgOutRefuse(ids, ignored, why);'],
  ['CloudedSecondMark.cs', 'if (!Cb2On() || CbTravelHome(lot)) return;'],
  ['CloudedSecondMark.cs', 'r = Cb2HomeGate(lot, r, hh);'],
  ['CloudedSecondMark.cs', 'return CloudedCore.SecondHomeGate(r, true, CbTravelHome(lot), hhLot, CldHeld(lot, hh));'],
  ['CloudedSecondMark.cs', 'bool hhLot = lot.Household == hh || hh.LotHome == lot || HhDeedHolds(hh, lot.LotId);'],
  ['CloudedSecondMark.cs', 'uint[] row = Cb2Read(now, pass);'],
  ['CloudedSecondMark.cs', 'int g = CloudedCore.SecondRowGate((int)row[3], pass, loaded, same);'],
  ['CloudedSecondMark.cs', 'if (CloudedCore.RowHonouredAtLoad(pass, false)) { skOther++; continue; }'],
  ['CloudedSecondMark.cs', 'due = CloudedCore.SecondFeedDue(RecloudOn(), sCb2Feed.Count > 0, sRcJob != null, hh != null, GameStates.IsLiveState, sSaveBarrier || SaveInProgress());'],
  ['CloudedSecondMark.cs', 'string r = RcHarness("recloud:0x" + id.ToString("X16"));'],
  // rerun7: the feed op is marked before its first drive and RcOutIter asks the core which ops slice their walk
  ['CloudedSecondMark.cs', 'sCb2FeedLot = id;   // set before the op'],
  ['CloudedRecloud.cs', 'if (CloudedCore.RecloudSlicedWalk(stepped, RtOurs(id), Cb2Feeding(id), ScSlices(id)))'],
  ['CloudedSecondMark.cs', 'if (hh == null) { CbDiag(CloudedCore.SecondPassLine(world, 0, sCb2Defer.Count, 0, 0, 0, sCb2Defer.Count) + CostLinesCore.MsTail(CbNowUs() - passT0)); return; }'],
];
const srcN: Record<string, string> = {};
for (const [f, s] of SHAPES) if (!(srcN[f] ??= rd(f).replace(/\r\n/g, '\n')).includes(s)) fail(`wiring shape: ${f}: ${s.split('\n')[0]}`);

// docs/2016, household things: where the calls stand, not only that they exist. get = the source of a shell ('' when it is not there)
const bare = (s: string) => s.replace(/\/\/[^\n]*/g, '');
function ownedWiring(get: (f: string) => string): string[] {
  const no: string[] = [];
  const need = (ok: boolean, what: string) => { if (!ok) no.push(what); };
  // the texts come in this order, each after the one before
  const order = (s: string, what: string, ...t: string[]) => { let at = -1; need(t.every((x) => (at = s.indexOf(x, at + 1)) >= 0), what); };
  const body = (s: string, head: string) => { const a = s.indexOf(head), e = s.indexOf('\n        }\n', a); return a < 0 || e < 0 ? '' : s.slice(a, e); };
  const rc = bare(get('CloudedRecloud.cs')), made = bare(get('CloudedHouseholdMade.cs')), oh = bare(get('CloudedOwnedHold.cs'));
  const chain = bare(get('CloudedChain.cs')), lead = bare(get('ChainLead.cs'));
  order(rc, 'take-out: the things are asked before the freeze resets anything', 'pre = OhRefusal(lot, vector, null, ohSeen);', 'if (pre != null)', 'FpoGlobalHold(vector); yield return true;');
  const w = rc.indexOf('if (why == null) why = OhRefusal(lot, rkDrop, kept, ohSeen);'), wr = rc.indexOf('RcStage("write");', w), y = rc.indexOf('yield return', w);
  need(w > 0 && wr > w && (y < 0 || y > wr), 'take-out: asked again in the step that writes, no yield before the write');
  need(/if \(why != null\)\s*\{[^}]*\{ ans\[0\] = "recloud: " \+ rl; yield break; \}/.test(rc.slice(w, wr)), 'take-out: a refusal at the write ends the op with its answer');
  // the chain's record of a refused lot goes back (ChLotBack) unless the answer says that Sims still leave (ChainLead.PassWaits)
  const texts = body(oh, 'static string OhRefusal(');
  need(texts.includes('string no = "object "') && texts.includes('if (!CoOn()) return no;') && texts.includes('return "owner check threw "'), 'refusal: the two texts');
  need(!/desim in flight|far in flight|still leaves/.test(texts), 'refusal: no text says that Sims still leave');
  if (chain) {
    const cw = rc.indexOf('why = ChMayWrite(lot);');
    need(cw > w && cw < wr, 'chain: the things are asked before ChMayWrite');
    need(/finally \{[^}]*ChOutStopped\(id, ans\[0\]\); \}/.test(chain), 'chain: every end of a take-out tells ChOutStopped');
    order(body(chain, 'static void ChOutStopped('), 'chain: a refused lot gives its reservation back', 'if (ChainLead.PassWaits(r.State, answer)) return;', 'ChLotBack(id, answer');
    const waits = [...body(lead, 'public static bool PassWaits(').matchAll(/answer\.Contains\("([^"]+)"\)/g)].map((m) => m[1]);
    need(waits.length > 0 && waits.every((x) => !texts.includes(x)), 'chain: no refusal text keeps the record waiting');
  }
  // the record: (b) what leaves a household inventory, (a) and (c) what a visit left, also inside things
  order(bare(get('ModGuard.cs')), 'taken: after EA took it out, not a dispose', 'bool ok = RemOrig(', 'if (ok && !fromDispose) HmTaken(from, obj);');
  need(body(made, 'static void HmTaken(').includes('s != null ? UdPlayer(s) && s.Household == ah : HmOurShared(ah, owner)'), 'taken: household Sims and shared household inventories');
  need(body(made, 'static List<GameObject> HmThings(').includes('HmContents(r[i], r);'), 'visit: things inside things are read');
  order(texts, 'take-out: things inside things are asked', 'GameObject g = ask[i];', 'HmContents(g, ask);', 'if (OhHousehold(g, lot, ah, ref spawned, out who) != CloudedCore.kOwnNone)', 'return CoResolve(');
  // the reason of a household thing (census): OhHousehold's order, each reason named where it is decided; both callers hold on any reason
  order(body(oh, 'static int OhHousehold('), 'reasons: the facts, the owner answer, then only the household holds',
    'bool taken = HmRecorded(g.ObjectId.Value);', 'bool ours = o != null && o != lot && ah != null && (h == ah || HhDeedHolds(ah, o.LotId));', 'who = CloudedLeftoversCore.Who(',
    'bool holds = who == CloudedLeftoversCore.kWhoHousehold;', 'if (!CoOn()) holds = grave || taken || (onOwn ? unknown : CloudedCore.OwnedHold(', 'if (!holds) return CloudedCore.kOwnNone;', 'return grave ? CloudedCore.kOwnGrave');
  need(bare(get('CloudedBorn.cs')).includes('OhHousehold(all[i], lot, hh, ref spawned, out who) != CloudedCore.kOwnNone)) owned = true;'), 'held: any reason holds the born lot');
  // census: a test op that reads only, every lot of other households and the community, by the take-out's test, no object ids
  need(body(oh, 'public static string CloudedOwnedHoldCheck(').includes('if (op == "census") return OhCensus();'), 'census: the op is wired');
  need(texts.includes('if (CloudedCore.OhStale(seen.Gen, sHmGen, seen.Household, hh))') && texts.includes('ulong hh = ah == null ? 0 : ah.HouseholdId;'), 'refusal: answers asked again after a household switch');
  const census = body(oh, 'static string OhCensus(');
  order(census, 'census: out lots apart, visited lots settled as the take-out does, every thing and its contents asked, a lot per reason it has',
    'if (!HmForeign(lot)) continue;', 'if (lot.IsCommunityLot) community++;', 'if (HpClouded(lot.LotId)) { lotsOut++; continue; }',
    'if (sHmBase.ContainsKey(lot.LotId)) HmSettle(lot);', 'foreach (GameObject g in HmThings(lot))', 'int r = OhHousehold(g, lot, ah, ref spawned, out who);',
    'if (r != CloudedCore.kOwnNone) { has[r] = true; any = true; }', 'if (!any) { whole++; continue; }', 'held++;', 'if (lot.IsCommunityLot) heldCommunity++;',
    'for (int r = 0; r < has.Length; r++) if (has[r]) per[r]++;', 'CloudedCore.OwnCensusLines(', 'foreach (string l in lines) DiagLine(l);');
  need(census.includes('Household ah = Household.ActiveHousehold;') && census.split('HmSettle(').length === 2, 'census: the take-out\'s household, no other settle');
  need(census !== '' && !/ObjectId|X16|HmRecord\(|SetOwnerLot|RcHarness|CloudedBornCheck/.test(census), 'census: reads only, prints no object id');
  order(body(made, 'static void HmLotChanged('), 'visit: settled before its first look is dropped', 'if (!UdPlayer(s)) return;', 'if (HmForeign(to) && !HmPlayerOn(to, s)) HmArrive(to);', 'HmSettle(from);', 'if (!HmPlayerOn(from, s)) sHmBase.Remove(from.LotId);', 'sHmWhole = false;');
  // the first look only with the household known, at the load mark or the world start
  order(body(made, 'static void HmFirstLook('), 'first look: only with the household known, once', 'if (!sHmLoaded || sHmLooked || Household.ActiveHousehold == null) return;', 'sHmLooked = true;', 'HmArrive(s.LotCurrent);');
  need(made.includes('if (!sCbWorldStarted) HmFirstLook();'), 'first look: never after the world start');
  order(bare(get('CloudedBorn.cs')), 'first look: asked again at the world start', 'WbCompleteOrig();', 'sCbWorldStarted = true;', 'HmFirstLook();', 'CbLoadSnapTake();');
  // our handler is never saved: EA's field is read before every attach, anything but "not marked" means no handler and no whole record
  const load = body(made, 'static void HmLoad(');
  need(/FieldInfo f = typeof\(Sim\)\.GetField\("sOnLotChangedDelegates",[^;]*\);\s*return f != null && f\.GetCustomAttributes\(typeof\(PersistableStaticAttribute\), true\)\.Length == 0;\s*\}\s*catch \(Exception\) \{ return false; \}/.test(made), 'handler: a field that is marked, missing or unreadable = may be saved');
  order(load, 'handler: attached only when it is never saved', 'bool follow = HmHandlerStaysOut();', 'if (follow) Sim.OnLotChangedEvent += HmLotChanged;');
  need(made.split('OnLotChangedEvent +=').length === 2, 'handler: attached in one place');
  need(load.includes('sHmWhole = follow;') && load.includes('sHmWhole = DiagLine("played: ownsame") && DiagSend(6, 0) && follow;') && load.split('sHmWhole =').length === 3, 'record: whole only with the handler and the mark of the loaded save');
  // the save: after EA's own, under the name it saved to, with every visit that still lasts
  // OptionsModel.SaveGame returns before a queued save has written anything: only the write itself knows its file
  order(body(bare(get('CloudedBorn.cs')), 'public static uint SaveGameHook('), 'save: the list is written right after a write that worked, to its own sidecar', 'uint r = SaveGameOrig(info, bIsTravelling);', 'if (r == 0 && !travel) try { PlayedSyncKey(); PlayedSeal(); HmSave(); } catch (Exception) { }', 'return r;');
  need(bare(get('CloudedBorn.cs')).split('HmSave(').length === 2, 'save: written once, not before the write');
  need(!bare(get('DisposeSpread.cs')).includes('HmSave('), 'save: never at the end of the options save, which may only be queued');
  order(body(made, 'static void HmSave('), 'save: running visits settled, then the list, then its end', 'if (sHmBase.ContainsKey(lot.LotId) || HmPlayerOn(lot, null)) HmSettle(lot);', '"played: ownput "', 'DiagLine("played: ownend");');
  return no;
}
const shell = (f: string) => { try { return rd(f).replace(/\r\n/g, '\n'); } catch { return ''; } };
for (const x of ownedWiring(shell)) fail(`owned wiring: ${x}`);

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
  ['CloudedCore.cs', 'mark: known household home dropped', 'if (householdLot) return householdKnown ? kHome : kHomeUnknownHh;', ''],
  ['CloudedCore.cs', 'mark: deed lot born while household unknown', 'if (householdLot) return householdKnown ? kHome : kHomeUnknownHh;', 'if (householdKnown && householdLot) return kHome;'],
  ['CloudedCore.cs', 'held: household Sim dropped', 'return householdSim || suitcase || householdCar ? kYes : kNo;', 'return suitcase || householdCar ? kYes : kNo;'],
  ['CloudedCore.cs', 'held: owned-object check dropped (suitcase)', 'return householdSim || suitcase || householdCar ? kYes : kNo;', 'return householdSim || householdCar ? kYes : kNo;'],
  ['CloudedCore.cs', 'held: owned-object check dropped (car)', 'return householdSim || suitcase || householdCar ? kYes : kNo;', 'return householdSim || suitcase ? kYes : kNo;'],
  ['CloudedCore.cs', 'held gate: held lets through', 'held == kYes ? kHouseholdHeld : kUnknownFact', 'held == kYes ? kCloudable : kUnknownFact'],
  ['CloudedCore.cs', 'held gate: unknown lets through', 'held == kYes ? kHouseholdHeld : kUnknownFact', 'held == kYes ? kHouseholdHeld : kCloudable'],
  // docs/2016 census: a mutant per reason of a household thing, and the census lines
  ['CloudedCore.cs', 'owner answers kept over a household switch', 'return seenGen != gen || seenHousehold != household;', 'return seenGen != gen;'],
  ['CloudedCore.cs', 'own reason: grave named recorded', 'case kOwnGrave: return "grave";', 'case kOwnGrave: return "recorded";'],
  ['CloudedCore.cs', 'own reason: recorded named grave', 'case kOwnRecorded: return "recorded";', 'case kOwnRecorded: return "grave";'],
  ['CloudedCore.cs', 'census: the last reason line dropped', 'for (int i = kOwnGrave; i < kOwnReasons; i++)', 'for (int i = kOwnGrave; i < kOwnReasons - 1; i++)'],
  ['CloudedCore.cs', 'census: held community not printed', 'held + " community=" + heldCommunity', 'held'],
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
  ['CloudedCore.cs', 'recloud walk: one-call op sliced', 'return stepped;', 'return true;'],
  ['CloudedCore.cs', 'recloud walk: a stepped harness / pick op walks unsliced', 'return stepped;', 'return stepped && (trigger || feed || saveComplete);'],
  ['CloudedCore.cs', 'second: due on another world epoch', 'return on && pending && sameEpoch && householdKnown && homeSet && live && !saving;', 'return on && pending && householdKnown && homeSet && live && !saving;'],
  // docs/370 sec. 216 homes at load
  ['CloudedHomesCore.cs', 'homes: switch ignored (gate on while off)', 'if (!on) return CloudedCore.MarkHomeGate(r, householdKnown, homeCapable, travelHome, householdLot);', ''],
  ['CloudedHomesCore.cs', 'homes: inhabited home born', 'return inhabited == CloudedCore.kNo ? CloudedCore.kCloudable : CloudedCore.kHomeUnknownHh;', 'return CloudedCore.kCloudable;'],
  ['CloudedHomesCore.cs', 'homes: unknown inhabitant born', 'return inhabited == CloudedCore.kNo ? CloudedCore.kCloudable', 'return inhabited != CloudedCore.kYes ? CloudedCore.kCloudable'],
  ['CloudedHomesCore.cs', 'homes: travel home (base camp) born', 'if (travelHome) return CloudedCore.kHomeUnknownHh;', ''],
  ['CloudedHomesCore.cs', 'homes: known household home born', 'if (householdLot) return householdKnown ? CloudedCore.kHome : CloudedCore.kHomeUnknownHh;', ''],
  ['CloudedHomesCore.cs', 'homes: deed lot born while household unknown', 'if (householdLot) return householdKnown ? CloudedCore.kHome : CloudedCore.kHomeUnknownHh;', 'if (householdKnown && householdLot) return CloudedCore.kHome;'],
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
  // a "// mutant:" line repeats real code (records.ts); it is neither an anchor nor a mutation target
  const s = rd(f).replace(/^[ \t]*\/\/ mutant:.*$/gm, '');
  if (isKilled(name, () => run('m' + i, [f, once(s, a, b)]))) killed++; else bad++;
});
// Decide and RecloudDecide carry the same household line (CloudedCore.cs): drop each occurrence on its own
const DEC = 'if (f.HouseholdKnown != kYes) return f.HouseholdKnown == kNo ? kNoHousehold : kUnknownFact;';
let total = MUTS.length;
{
  const parts = rd('CloudedCore.cs').split(DEC);
  if (parts.length !== 3) fail(`Decide / RecloudDecide household line: want 2, found ${parts.length - 1}`);
  else for (let i = 1; i < parts.length; i++, total++) {
    if (isKilled(`lot: household line ${i} of Decide / RecloudDecide dropped`, () => run('mdec' + i, ['CloudedCore.cs', parts.slice(0, i).join(DEC) + parts.slice(i).join(DEC)]))) killed++;
    else bad++;
  }
}
// VacantRow: each household fact of the occupied-row rule dropped
for (const [a, b] of [['f.DesimClear == kYes && f.HouseholdKnown == kYes && ', 'f.DesimClear == kYes && '], ['f.HouseholdHome == kNo', 'true'],
  ['&& f.HouseholdProperty == kNo && f.ActiveLot == kNo;', '&& f.ActiveLot == kNo;'], ['&& f.HouseholdProperty == kNo && f.ActiveLot == kNo;', '&& f.HouseholdProperty == kNo;']]) {
  total++;
  const s = rd('CloudedCore.cs');
  if (isKilled(`vacant row: ${a} -> ${b}`, () => run('mvr', ['CloudedCore.cs', once(s, a, b)]))) killed++; else bad++;
}
// docs/2016 wiring: [file, name, exact text, replacement]; each must turn ownedWiring red
const OWN: [string, string, string, string][] = [
  ['CloudedRecloud.cs', 'things not asked before the freeze', 'pre = OhRefusal(lot, vector, null, ohSeen);', 'pre = null;'],
  ['CloudedRecloud.cs', 'things not asked at the write', 'if (why == null) why = OhRefusal(lot, rkDrop, kept, ohSeen);', ''],
  ['CloudedRecloud.cs', 'a yield between the last answer and the write', 'if (why == null) why = OhRefusal(lot, rkDrop, kept, ohSeen);', 'if (why == null) why = OhRefusal(lot, rkDrop, kept, ohSeen); yield return true;'],
  ['CloudedOwnedHold.cs', 'a refusal text keeps the chain record', ': the household\'s ("', ': the household\'s, still leaves ("'],
  ['CloudedOwnedHold.cs', 'a throw text keeps the chain record', 'return "owner check threw "', 'return "owner check threw, desim in flight "'],
  ['CloudedOwnedHold.cs', 'things in a container not asked', 'HmContents(g, ask);', ''],
  ['CloudedOwnedHold.cs', 'owner answers kept over a household switch', 'CloudedCore.OhStale(seen.Gen, sHmGen, seen.Household, hh)', 'seen.Gen != sHmGen'],
  ['CloudedOwnedHold.cs', 'reason: grave named recorded', 'return grave ? CloudedCore.kOwnGrave', 'return grave ? CloudedCore.kOwnRecorded'],
  ['CloudedOwnedHold.cs', 'cloudedleftovers off: unknown pages out', 'if (!CoOn()) holds = grave', 'if (CoOn()) holds = grave'],
  ['CloudedOwnedHold.cs', 'reason: a recorded thing lets go', 'bool taken = HmRecorded(g.ObjectId.Value);', 'bool taken = false;'],
  ['CloudedOwnedHold.cs', 'take-out: a held reason lets go', 'if (OhHousehold(g, lot, ah, ref spawned, out who) != CloudedCore.kOwnNone)', 'if (OhHousehold(g, lot, ah, ref spawned, out who) == CloudedCore.kOwnNone)'],
  ['CloudedBorn.cs', 'held: a held reason lets the born lot go', 'OhHousehold(all[i], lot, hh, ref spawned, out who) != CloudedCore.kOwnNone)) owned = true;', 'OhHousehold(all[i], lot, hh, ref spawned, out who) == CloudedCore.kOwnNone)) owned = true;'],
  ['CloudedOwnedHold.cs', 'census: the op not wired', 'if (op == "census") return OhCensus();', ''],
  ['CloudedOwnedHold.cs', 'census: out lots counted as in', 'if (HpClouded(lot.LotId)) { lotsOut++; continue; }', 'if (HpClouded(lot.LotId)) lotsOut++;'],
  ['CloudedOwnedHold.cs', 'census: every lot settled', '                    if (sHmBase.ContainsKey(lot.LotId)) HmSettle(lot);', '                    HmSettle(lot);'],
  ['CloudedOwnedHold.cs', 'census: things inside things not asked', 'foreach (GameObject g in HmThings(lot))', 'foreach (GameObject g in lot.GetObjects<GameObject>())'],
  ['CloudedOwnedHold.cs', 'census: a lot counted held with nothing on it', 'if (r != CloudedCore.kOwnNone) { has[r] = true; any = true; }', '{ has[r] = true; any = true; }'],
  ['CloudedOwnedHold.cs', 'census: a lot not counted per reason', 'for (int r = 0; r < has.Length; r++) if (has[r]) per[r]++;', ''],
  ['CloudedOwnedHold.cs', 'census: an object id printed', 'foreach (string l in lines) DiagLine(l);', 'foreach (string l in lines) DiagLine(l + ObjectIdOf(lines));'],
  ['ModGuard.cs', 'things taken out not recorded', 'if (ok && !fromDispose) HmTaken(from, obj);', ''],
  ['ModGuard.cs', 'a dispose recorded', 'if (ok && !fromDispose) HmTaken(from, obj);', 'if (ok) HmTaken(from, obj);'],
  ['CloudedHouseholdMade.cs', 'the shared household inventory not recorded', ': HmOurShared(ah, owner)) HmRecord', ': false) HmRecord'],
  ['CloudedHouseholdMade.cs', 'things in a container not read', 'HmContents(r[i], r);', ';'],
  ['CloudedHouseholdMade.cs', 'a visit not settled', '                HmSettle(from);\n', ''],
  ['CloudedHouseholdMade.cs', 'a late first look at the second arrival', 'if (HmForeign(to) && !HmPlayerOn(to, s)) HmArrive(to);', 'HmArrive(to);'],
  ['CloudedHouseholdMade.cs', 'first look with the household unknown', 'sHmLooked || Household.ActiveHousehold == null) return;', 'sHmLooked) return;'],
  ['CloudedHouseholdMade.cs', 'first look at any time', 'if (!sCbWorldStarted) HmFirstLook();', 'HmFirstLook();'],
  ['CloudedBorn.cs', 'first look not asked again', 'try { HmFirstLook(); } catch (Exception) { }', ''],
  ['CloudedHouseholdMade.cs', 'handler attached unread', 'if (follow) Sim.OnLotChangedEvent += HmLotChanged;', 'Sim.OnLotChangedEvent += HmLotChanged;'],
  ['CloudedHouseholdMade.cs', 'handler: field missing attaches', 'return f != null && f.GetCustomAttributes(typeof(PersistableStaticAttribute), true).Length == 0;', 'return f == null || f.GetCustomAttributes(typeof(PersistableStaticAttribute), true).Length == 0;'],
  ['CloudedHouseholdMade.cs', 'handler: marked field attaches', 'f.GetCustomAttributes(typeof(PersistableStaticAttribute), true).Length == 0', 'f.GetCustomAttributes(typeof(PersistableStaticAttribute), true).Length >= 0'],
  ['CloudedHouseholdMade.cs', 'record whole without the handler', 'DiagSend(6, 0) && follow;', 'DiagSend(6, 0);'],
  ['CloudedHouseholdMade.cs', 'new game whole without the handler', 'sHmWhole = follow;', 'sHmWhole = true;'],
  ['CloudedHouseholdMade.cs', 'record whole without the mark', 'DiagLine("played: ownsame") && ', ''],
  ['CloudedHouseholdMade.cs', 'a visit without a first look not settled at the save', 'if (sHmBase.ContainsKey(lot.LotId) || HmPlayerOn(lot, null)) HmSettle(lot);', 'if (sHmBase.ContainsKey(lot.LotId)) HmSettle(lot);'],
  ['CloudedBorn.cs', 'the list written after a failed save', 'if (r == 0 && !travel) try { PlayedSyncKey(); PlayedSeal(); HmSave();', 'if (!travel) try { PlayedSyncKey(); PlayedSeal(); HmSave();'],
  ['CloudedBorn.cs', 'the list written before the save', 'try { travel = CloudedCore.TransitionSave(bIsTravelling, GameStates.IsTravelling, GameStates.MovingWorldName != null); } catch (Exception) { }', 'HmSave(); try { travel = CloudedCore.TransitionSave(bIsTravelling, GameStates.IsTravelling, GameStates.MovingWorldName != null); } catch (Exception) { }'],
  ['DisposeSpread.cs', 'the list written when the save is only queued', 'try { if (saved) StoneSidecarSave(); }', 'try { if (saved) HmSave(); if (saved) StoneSidecarSave(); }'],
];
if (shell('CloudedChain.cs')) OWN.push(
  ['CloudedRecloud.cs', 'chain: the things asked after ChMayWrite', 'if (why == null) why = OhRefusal(lot, rkDrop, kept, ohSeen);', 'if (why == null) why = ChMayWrite(lot); if (why == null) why = OhRefusal(lot, rkDrop, kept, ohSeen);'],
  ['CloudedChain.cs', 'chain: a stopped take-out not told', 'ChOutStopped(id, ans[0]); }', '}']);
total += OWN.length;
for (const [f, name, a, b] of OWN) {
  const s = shell(f);
  if (s.split(a).length !== 2) { fail(`owned wiring anchor not unique / missing: ${name}`); continue; }
  if (ownedWiring((x) => (x === f ? s.replace(a, () => b) : shell(x))).length) killed++; else fail(`owned wiring mutation survived: ${name}`);
}
console.log(`householdexempt mutations: ${killed}/${total} killed`);
if (bad) process.exit(1);
console.log(`householdexempt ok (inventory ${SITES.length}, shape ${SHAPES.length}, mutations ${killed})`);
