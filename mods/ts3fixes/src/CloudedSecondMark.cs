using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §187 second mark pass (kCloudedSecondMark, default on). The first mark runs at world start with the active household
    // unknown, so §167 keeps every home-capable lot loaded (born-deferred-unknown-hh). Once the household is known in the same load
    // (Play done, travel arrival placed, live mode), the deferred lots that are not household homes / property, hold no household
    // Sims or household-owned objects, are no travel-home kind and read as they did at the first mark get their rows, read now,
    // with the first mark's rules; the rows go into the still-open native mark (op 1) and the skip list is written again (op 2).
    // Unknown scope counts as household. Plain rows only: houseboat units, keep lots, reader proxies and future worlds stay loaded.
    public static partial class Fixes
    {
        static bool Cb2On() { return Instantiator.kCloudedSecondMark && ShortcutOn("cloudedborn") && CbLive(); }

        // first-mark reads of the deferred lots (count, census, worth), the mark's epoch and world, the EP venue targets
        static readonly Dictionary<ulong, uint[]> sCb2Defer = new Dictionary<ulong, uint[]>();
        static bool sCb2Pending;
        static int sCb2Epoch = -1;
        static long sCb2DueAt;
        static List<ulong> sCb2EpKeep;

        // §187 feed: candidates waiting for the §75 re-cloud, and the one whose op runs now (0 = none)
        static readonly List<ulong> sCb2Feed = new List<ulong>();
        static ulong sCb2FeedLot;

        static void Cb2Reset() { sCb2Defer.Clear(); sCb2Pending = false; sCb2Epoch = -1; sCb2DueAt = 0; sCb2EpKeep = null; sCb2Feed.Clear(); sCb2FeedLot = 0; sCb2YieldAt = 0; }
        static long sCb2YieldAt;   // first step back for a due ep-venue lot, 0 = none

        // pass 1, a lot the household rule deferred: travel-home kinds never come back (§167), the rest is read as the mark reads
        static void Cb2Defer(Lot lot, Dictionary<ulong, bool> markSp)
        {
            if (!Cb2On() || CbTravelHome(lot)) return;
            CbLotState st = CbStateMk(lot, lot.LotId, markSp, "second-base");
            sCb2Defer[lot.LotId] = Cb2Read(st, 1);
        }

        // a lot read: count, census, worth and the pass that read it (the row gate refuses a read of another pass)
        static uint[] Cb2Read(CbLotState st, int pass) { return new uint[] { (uint)st.Count, st.Census, st.Worth, (uint)pass }; }

        // end of pass 1: pending only for a mark made with the household unknown (a known one defers travel homes only)
        static void Cb2Arm(bool hhKnownAtMark, List<ulong> epKeep)
        {
            sCb2Pending = Cb2On() && !hhKnownAtMark && sCb2Defer.Count > 0 && !GameUtils.IsFutureWorld();
            sCb2Epoch = sCbEpoch; sCb2EpKeep = epKeep; sCb2DueAt = 0;
            if (Cb2On()) CbDiag("cloudedborn: born-second-pass armed world " + GameUtils.GetCurrentWorld() + " deferred=" + sCb2Defer.Count + " pending=" + sCb2Pending);
        }

        // CbStep: due once the household is known and at home in live mode; runs after 2 s of being due (arrival placement settles)
        static void Cb2Step()
        {
            Cb2FeedStep();
            if (!sCb2Pending) return;
            bool due;
            try
            {
                Household hh = Household.ActiveHousehold;
                bool live = GameStates.IsLiveState && !GameStates.IsCasState && !GameStates.IsBuildBuyLikeState && !GameStates.IsEditTownState
                    && !GameStates.IsPlayFlowState && !GameStates.IsTravelling;
                due = CloudedCore.SecondPassDue(Cb2On(), sCb2Pending, sCb2Epoch == sCbEpoch && sCbMarkedWorld == GameUtils.GetCurrentWorld().ToString(),
                    hh != null, hh != null && hh.LotHome != null, live, sSaveBarrier);
            }
            catch (Exception) { due = false; }
            if (sCb2Epoch != sCbEpoch) { sCb2Pending = false; return; }   // the world quit: the native mark belongs to another load
            long now = CbNowUs();
            if (!due) { sCb2DueAt = 0; return; }
            if (sCb2DueAt == 0) { sCb2DueAt = now + 2000000; return; }
            if (now < sCb2DueAt) return;
            sCb2Pending = false;   // once per load, whatever the outcome
            try { CbSecondMark(); }
            catch (Exception x) { CbDiag("cloudedborn: born-second-pass threw " + x.GetType().Name + ": " + x.Message + " (deferred lots stay loaded)"); }
        }

        // the pass: per deferred lot the first mark's rules (facts, Decide, venue type), then the §187 gates, then the row as pass 1
        static void CbSecondMark()
        {
            const int pass = 2;
            long passT0 = CbNowUs();   // docs/1056 step 1 (PG-T10): ms= appended to the summary line
            Household hh = Household.ActiveHousehold;
            string world = GameUtils.GetCurrentWorld().ToString();
            int n = 0, skHh = 0, skHeld = 0, skChanged = 0, skOther = 0;
            if (hh == null) { CbDiag(CloudedCore.SecondPassLine(world, 0, sCb2Defer.Count, 0, 0, 0, sCb2Defer.Count) + CostLinesCore.MsTail(CbNowUs() - passT0)); return; }   // unknown counts as household
            Lot active = LotManager.ActiveLot;
            Vector3 cam = CameraController.GetTarget();
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            bool refsKnown, scriptKnown;
            Dictionary<ulong, bool> refs = CldSimRefs(sims, out refsKnown), scriptRefs = CldScriptRefs(out scriptKnown);
            bool vacantOn = CbVacantOn();
            bool wbKnown = sCbWbData >= 0 && !Sims3.SimIFace.Environment.HasEditInGameModeSwitch;
            bool spawnerQuiet = CwtSpawnerQuiet(false);
            uint wbFlag = wbKnown && sCbWbData == 1 ? CloudedCore.kFlagWbData : 0u;
            CloudedCore.UrnLift = BuOn(); BuMarkStart();
            CloudedCore.OwnablesLift = CbOwnablesOn();
            CloudedCore.SpecialLift = CbSpecialLift();
            CloudedCore.FutureReplaysLift = CbFutureReplaysOn();
            CloudedCore.GenericLift = GnOn(); GnSnapReset();   // statics read at this moment
            CloudedCore.SmallReplaysLift = ShortcutOn("cloudedborn") && Instantiator.kCloudedSmallReplays;
            CloudedCore.TimePortalLift = TpOn();
            if (CloudedCore.OwnablesLift) CldVehPicksFill(sims);
            Dictionary<ulong, bool> markSp = CbSpawned();
            foreach (KeyValuePair<ulong, uint[]> d in new List<KeyValuePair<ulong, uint[]>>(sCb2Defer))
            {
                Lot lot = LotManager.GetLot(d.Key);
                if (lot == null) { skOther++; continue; }
                try
                {
                    CloudedCore.LotFacts f = new CloudedCore.LotFacts();
                    sCldAllPins = true;
                    sCldLiftWb = wbKnown ? 1 : 0; sCldLiftSpawner = spawnerQuiet ? 1 : 0; CldHooksReset(wbKnown, spawnerQuiet);
                    try { CldFacts(f, lot, null, active, cam, sims, refs, refsKnown, false); } finally { sCldAllPins = false; sCldLiftWb = sCldLiftSpawner = -1; }
                    CloudedCore.MarkFacts(f);
                    CldScriptFact(f, lot, scriptRefs, scriptKnown);
                    if (UdOn()) f.DesimClear = CloudedCore.kYes;
                    int venueType = 0;
                    if (VnOn() && f.UntaggedVenue == CloudedCore.kYes) { venueType = CbCountedVenueType(lot); if (venueType > 0) f.UntaggedVenue = CloudedCore.kNo; else venueType = 0; }
                    int r = CloudedCore.Decide(f, vacantOn, VnOn());
                    if (r == CloudedCore.kCloudable && HbUnitAtMark(lot.LotId) > 0) r = CloudedCore.kHouseboat;   // units mark whole, in pass 1 only
                    // docs/370 §217.5 (a): a lot pinned only by keep kinds 1, 2, 4 is read with the household known now; it clouds by a live
                    // keep re-cloud (this session, no row). Same lift as the mark's keep branch (CbKeepCloud, KeepDesim).
                    string keepKinds = null;
                    if (r == CloudedCore.kPinned && RkOn() && HbUnitAtMark(lot.LotId) == 0)
                    {
                        List<ObjectGuid> cl = CbKeepCloud(lot, wbKnown, spawnerQuiet, f.Pins);
                        if (cl != null && CloudedCore.RecloudKeepKinds(sCbKeepKinds))
                        {
                            f.PinnedObject = null; if (!CloudedCore.KeepDesim(sCbKeepKinds)) f.DesimClear = CloudedCore.kUnknown;
                            r = CloudedCore.Decide(f, vacantOn, VnOn());
                            if (r == CloudedCore.kCloudable) keepKinds = sCbKeepKinds;
                        }
                    }
                    r = Cb2HomeGate(lot, r, hh);
                    if (r == CloudedCore.kHome || r == CloudedCore.kHomeUnknownHh) { skHh++; continue; }
                    if (r == CloudedCore.kHouseholdHeld) { skHeld++; continue; }
                    if (r != CloudedCore.kCloudable || CloudedCore.EpMarkKeep(sCb2EpKeep, lot.LotId)) { skOther++; continue; }
                    bool vacant = CloudedCore.VacantRow(f, vacantOn);
                    int count = CloudedIc.LotCount(Lo(lot.LotId), Hi(lot.LotId));
                    if (count <= 0 || CloudedCore.WorldContentOnly(count, CbEnsureObjects(lot).Count, CbPonds(lot).Count)) { skOther++; continue; }
                    bool loaded = CloudedIc.PagedState(Lo(lot.LotId), Hi(lot.LotId)) == -1;   // no born / re-cloud row in this load
                    CbLotState now = CbStateMk(lot, lot.LotId, markSp, "second-base");   // compared as pass 1 read it (before the spawn gate)
                    bool same = CloudedCore.SameRead(d.Value[0], d.Value[1], d.Value[2], (uint)now.Count, now.Census, now.Worth);
                    uint[] row = Cb2Read(now, pass);
                    int g = CloudedCore.SecondRowGate((int)row[3], pass, loaded, same);
                    if (g == CloudedCore.kChangedSinceMark) { skChanged++; CbDiag("cloudedborn: born-second-pass changed lot=0x" + lot.LotId.ToString("X16") + " mark " + d.Value[0] + "/" + d.Value[1].ToString("X8") + "/" + d.Value[2] + " now " + now.Count + "/" + now.Census.ToString("X8") + "/" + now.Worth); continue; }
                    if (g != CloudedCore.kCloudable) { skOther++; continue; }
                    // §187: no pass-2 row reaches the native list; the next world-file load (household unknown) would born it (§167)
                    if (CloudedCore.RowHonouredAtLoad(pass, false)) { skOther++; continue; }
                    if (keepKinds != null && CloudedCore.SecondKeepAction(CloudedCore.RecloudKeepGate(RkOn(), RkNativeOn(), true, RkHouseholdLot(lot, hh), RkExemptSimOn(lot), keepKinds), pass) != CloudedCore.kKeepFeed)
                    { skOther++; CbDiag("cloudedborn: born-second-pass keep refused lot=0x" + lot.LotId.ToString("X16") + " kind=" + keepKinds + " (stays loaded)"); continue; }
                    n++;
                    bool feed = RecloudOn();   // §187 feed: the §75 re-cloud pages it out in this load (its own switch, default on)
                    if (feed) sCb2Feed.Add(lot.LotId);
                    if (feed && keepKinds != null) sRcKeepWant[lot.LotId] = keepKinds;   // §217.5 (a): RcOutIter reads the keep set again at the op
                    CbDiag("cloudedborn: born-second-pass candidate lot=0x" + lot.LotId.ToString("X16") + " objects=" + now.Count + " vacant=" + vacant + (keepKinds != null ? " keep=" + keepKinds : "") + " (not written" + (feed ? ", fed to re-cloud)" : ")"));
                }
                catch (Exception x) { skOther++; ShortcutLog("cloudedborn: second mark lot 0x" + lot.LotId.ToString("X16") + " threw " + x.GetType().Name + " (stays loaded)"); }
            }
            CbDiag(CloudedCore.SecondPassLine(world, n, skHh, skHeld, skChanged, skOther, sCb2Defer.Count) + " written=0 fed=" + sCb2Feed.Count + CostLinesCore.MsTail(CbNowUs() - passT0));
        }

        // harness "secondpass": the repro waits for done=True (pass ran, feed list empty, no feed op running)
        static string Cb2Status()
        {
            return "secondpass pending=" + sCb2Pending + " feed=" + sCb2Feed.Count + " running=0x" + sCb2FeedLot.ToString("X16")
                + " done=" + (!sCb2Pending && sCb2Feed.Count == 0 && sCb2FeedLot == 0);
        }

        // rerun7: the feed's running op (RcOutIter slices its walk for it, CloudedCore.RecloudSlicedWalk)
        static bool Cb2Feeding(ulong id) { return id != 0 && id == sCb2FeedLot; }

        // §187 feed step: one candidate per §75 re-cloud op (the harness op path, so RcOut / RecloudDecide / slicing / retries are
        // the re-cloud's own); the next starts when the op answered. A harness op that runs first is waited for, never replaced.
        static string sCb2Why;   // race test diag: the last feed-wait line (one line per change)
        static void Cb2WaitDiag(string s) { if (s == sCb2Why) return; sCb2Why = s; DiagLine("cloudedborn: born-second-pass " + s); }
        static void Cb2FeedStep()
        {
            if (sCb2Feed.Count == 0 && sCb2FeedLot == 0) return;
            if (sCb2Epoch != sCbEpoch) { sCb2Feed.Clear(); sCb2FeedLot = 0; return; }   // the world quit: candidates belong to another load
            if (sCb2FeedLot != 0)
            {
                string op = "recloud:0x" + sCb2FeedLot.ToString("X16");
                if (sRcJob == op) return;
                CbDiag("cloudedborn: born-second-pass recloud lot=0x" + sCb2FeedLot.ToString("X16") + " answer " + (RcAnswerOf(op) ?? "recloud: out"));
                sRcKeepWant.Remove(sCb2FeedLot);
                sCb2FeedLot = 0;
                if (sCb2Feed.Count == 0) { CbDiag("cloudedborn: born-second-pass feed done"); return; }
            }
            bool due, hasHh = false;
            try
            {
                Household hh = Household.ActiveHousehold; hasHh = hh != null;
                due = CloudedCore.SecondFeedDue(RecloudOn(), sCb2Feed.Count > 0, sRcJob != null, hh != null, GameStates.IsLiveState, sSaveBarrier || SaveInProgress());
            }
            catch (Exception) { due = false; }
            if (!due)
            {
                if (sEvrRaceTest) Cb2WaitDiag("feed waits: recloudOn=" + RecloudOn() + " cands=" + sCb2Feed.Count + " jobBusy=" + (sRcJob != null) + " hh=" + hasHh + " live=" + GameStates.IsLiveState + " saving=" + (sSaveBarrier || SaveInProgress()));
                return;
            }
            sCb2Why = null;
            long now = CbNowUs();
            if (CloudedReentryCore.SecondYields(sEvrQueue.Count > 0, sEvrDue, sCb2YieldAt, now))
            {
                if (sCb2YieldAt == 0) { sCb2YieldAt = now; if (sEvrRaceTest) DiagLine("cloudedborn: born-second-pass feed yields to ep-venue lot (due in " + ((sEvrDue - now) / 1000) + " ms)"); }
                return;
            }
            sCb2YieldAt = 0;
            ulong id = sCb2Feed[0];
            sCb2Feed.RemoveAt(0);
            sCb2FeedLot = id;   // set before the op: its first drive (inside RcHarness) reaches the sliced-walk choice (Cb2Feeding)
            string r = RcHarness("recloud:0x" + id.ToString("X16"));
            if (!(r != null && r.StartsWith("recloud: begun")))
            {
                sCb2FeedLot = 0;
                sRcKeepWant.Remove(id);
                CbDiag("cloudedborn: born-second-pass recloud lot=0x" + id.ToString("X16") + " answer " + r);
                if (sCb2Feed.Count == 0) CbDiag("cloudedborn: born-second-pass feed done");
            }
        }

        // §187 home gate shell: the facts of CbHomeGate, read with the household known now; unknown on error (stays loaded)
        static int Cb2HomeGate(Lot lot, int r, Household hh)
        {
            if (r != CloudedCore.kCloudable) return r;
            try
            {
                bool hhLot = lot.Household == hh || hh.LotHome == lot || HhDeedHolds(hh, lot.LotId);
                return CloudedCore.SecondHomeGate(r, true, CbTravelHome(lot), hhLot, CldHeld(lot, hh));
            }
            catch (Exception) { return CloudedCore.kUnknownFact; }
        }
    }
}
