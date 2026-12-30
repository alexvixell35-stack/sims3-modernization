using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using YC = Ts3Fixes.FarSceneYardCore;

namespace Ts3Fixes
{
    // farsceneyard (F12 home-lot scenes of the far-Sim liveness design, 2026-12-18; default on, needs farscene, farview and the
    // live far driver). Rules: FarSceneYardCore.cs (selftest tools/selftest/farsceneyard). [not compiled] NOT RUN.
    // A yard scene is an F2 scene (FarScene.cs) on an NPC home that is loaded in: built and moved here, then it joins farscene's
    // list (sScnL) and F2's own path does the rest: the fade test, the 1 s fade, the give-up through FS-16's take steps, the save
    // flush and the cap of 4 scene Sims with one new scene per 5 real s. Steps here, once a real second after the farview sample:
    //   1. homes in view: residential lots (never the world lot, never one that is out: nothing is asked of it and nothing pages
    //      it in) within 80 m of the view centre that pass the frustum test (UfLotShape + VwInView, as farview's lots). A home
    //      counts when its household is not the active one, it is loaded and quiet (YrdLotReady: the desim return's own tests,
    //      read only: no page-out running or queued, not in the sliced page-in pipeline, not under a page-in check) and no
    //      household-scope Sim is on it; yard hours 8-20 h [guess] and fewer than 2 NPC Sims on screen on it.
    //   2. residents only: first a return-list entry of clouddesimreturn whose home this is (oldest first; DrReturnable, not
    //      away, tries left), then an FS-16 record whose home this is (a clouding take without a placeholder, as
    //      unloaddesimfarwake / farrebuildunseen would bring back unseen, or a record whose placeholder LgT4 accepts), idle in
    //      the far model. Both paths only read those lists; a Sim made here ends the claim the way any other maker does (DsBuilt),
    //      and FS-16 sees its record built (P4). No stranger is cast onto a home; parked T3 Sims are not cast (FS-7 owns them).
    //   3. built at a hidden footpath spot near the home (EcSpot, UfPosUnseen) with EcMake, opacity 0 in the same step, F2's
    //      budget (docs/325 gap, FS-11's go-live unit), then moved invisible to an outdoor spot (object outside, point in no room)
    //      2-6 m from an outdoor object of the home, 3 m clear of household Sims, go-live rule 2 reason scene.
    //   4. while hidden on the home: EA's low-detail hide flag (WasHiddenForLowAutonomy) is cleared each frame, so EA's restore at
    //      a route start or high-detail tick never shows it before the fade test (PR #3 Read 2: EA hides indoor NPCs on a
    //      residential lot other than the active home and restores opacity only where it set the flag).
    //   5. the home clouds again (not ready, or an unload take holds the Sim): a hidden yard Sim leaves farscene's list and is
    //      left to the existing take untouched (unloaddesimfar's far take, else the stub's walk-off and fade). It comes back to
    //      the scene if the home stays in; after 30 s it is shown when off screen, at 120 s anyway (never left invisible). A
    //      shown yard Sim is an ordinary NPC: only watched for 5 real min to count the re-cloud and its take.
    //   6. F12 bullet 2: with this switch on, an F2 scene on a community lot first offers the visitors the unload took from that
    //      lot (clouding takes whose kept spot lies on it), so the Sims who were there come back (YrdVisitors, from ScnPick).
    // Household, selected, unknown scope: never cast, hidden, moved or taken (IsPlayerDesc at the pick, IsPlayerSim at the build,
    // the move and each frame; F2's own take refuses them). A handed Sim that turns household scope is shown at once (player,
    // must be 0). HouseholdToo is not read. Nothing of ours is in a save: handed Sims are shown in the save flush (ScnSaveFlush
    // calls YrdFlushHanded first), the rest is F2's flush. No clouding, travel or save code is changed.
    // Lines "farsceneyard: cast|shown|ended|recloud|handed|retaken|back|..." (capped) and "farsceneyard: sum" with each farview
    // tick. Counter slots 9941-9961 (kYrdSlots, docs/registry.md `fixes-9941`, PR #3 question 1): FarSceneYardCore.K slot i.
    public static partial class Fixes
    {
        sealed class YrdRec { public ScnRec R; public int State; public long Us; public bool Shown, ReCloud; }
        static readonly FarSceneYardCore sYrd = new FarSceneYardCore();
        static readonly List<YrdRec> sYrdL = new List<YrdRec>();
        static readonly List<Lot> sYrdLots = new List<Lot>();     // homes in view at the last sample
        static readonly List<int> sYrdOn = new List<int>();       // NPC Sims on screen on each
        static readonly List<bool> sYrdHh = new List<bool>();     // a household-scope Sim on each
        static readonly EcEvent sYrdAt = new EcEvent();           // EcSpot's probe state for the home asked last
        static object sYrdWorld;
        static int sYrdProbe, sYrdLines;
        const int kYrdSlots = 9941, kYrdLogCap = 300;
        const float kYrdAimHhM = 260f;   // harness aim: a home this far from household Sims (re-cloud refuses near ones) [guess]

        static bool YrdOn() { return ShortcutOn("farsceneyard") && ScnOn(); }

        // every far frame, from VwFrame after ScnFrame (sampled: farview took its sample in this frame)
        static void YrdFrame(bool sampled)
        {
            if (sYrdWorld != sFs) { sYrdWorld = sFs; sYrdL.Clear(); sYrdLots.Clear(); sYrd.Clear(); sYrdLines = 0; sYrdAimLot = null; sYrdAimed[0] = sYrdAimed[1] = null; }   // a new world: its Sims went with it
            bool on = YrdOn();
            if (!on) { if (sYrdL.Count > 0) { YrdFlushHanded("off"); sYrdL.Clear(); } return; }   // scene recs stay F2's
            long us = CbNowUs();
            try
            {
                YrdWatch(us);
                if (sampled) YrdTry(us);
            }
            catch (ResetException) { throw; }
            catch (Exception) { sYrd.K[YC.Errors]++; }
            if (kYrdSlots >= 0) KMirror(sYrd.K, kYrdSlots, YC.kK);
            if (sampled && sVw.K[FarViewCore.Samples] % kVwTickS == 0) YrdLog(YrdLine("sum"));
        }

        static int YrdCount(int state) { int n = 0; foreach (YrdRec y in sYrdL) if (y.State == state) n++; return n; }
        static string YrdLine(string why) { return sYrd.Line(why, YrdCount(YC.SScene), YrdCount(YC.SHanded)); }

        // loaded and quiet: the desim return's tests (DrOne), read only; out = never asked further
        static bool YrdLotReady(Lot l)
        {
            if (l == null) return false;
            bool isOut = CbOut(l);
            if (isOut) return YC.LotReady(true, false, false, false, false);
            ulong id = l.LotId;
            return YC.LotReady(false, DrHomeBusy(id), CbLive(), SpiPipeline(id), sCbChecks.Exists(k => k.Id == id));
        }

        static bool YrdHomeOk(Lot l, Household act, bool hhOn)
        {
            Household h = l.Household;
            return YC.HomeOk(l.IsResidentialLot, h != null, act != null && (l == act.LotHome || h == act), YrdLotReady(l), hhOn);
        }

        static void YrdWatch(long us)
        {
            for (int i = sYrdL.Count - 1; i >= 0; i--)
            {
                YrdRec y = sYrdL[i];
                try
                {
                ScnRec r = y.R;
                Sim s = r.S;
                bool gone = s == null || s.HasBeenDestroyed || r.D.CreatedSim != s, ready = YrdLotReady(r.L);
                if (y.State == YC.SScene)
                {
                    if (!sScnL.Contains(r))   // F2 let it go: after its fade (an ordinary NPC now), or given up, lost, household scope
                    {
                        if (r.Phase == FarSceneCore.PFading && !gone) { YrdShown(y); y.State = YC.SAfter; y.Us = us; continue; }
                        sYrdL.RemoveAt(i); sYrd.K[YC.Ended]++; YrdLog("ended", r); continue;
                    }
                    if (r.Phase == FarSceneCore.PFading) { YrdShown(y); if (!ready) YrdReCloud(y, "seen"); continue; }
                    if (gone) continue;   // F2 counts it lost on its next step
                    if (s.WasHiddenForLowAutonomy) { s.WasHiddenForLowAutonomy = false; sYrd.K[YC.LodCleared]++; }
                    if (!YC.HandOff(true, ready, UhTaken(s))) continue;
                    sScnL.Remove(r);   // the existing take has it now; F2 neither fades nor takes it
                    y.State = YC.SHanded; y.Us = us;
                    YrdReCloud(y, "hidden");
                    sYrd.K[YC.Handed]++;
                    continue;
                }
                if (y.State == YC.SHanded)
                {
                    if (!gone && IsPlayerSim(s)) { sYrdL.RemoveAt(i); s.SetOpacity(1f, 0f); sYrd.K[YC.Player]++; YrdLog("player", r); continue; }
                    bool seen = !gone && World.IsObjectOnScreen(s.ObjectId);
                    int h = YC.HandStep(gone, ready && sScnL.Count < FarSceneCore.kMaxLive, !gone && UhTaken(s), us - y.Us, seen);   // back only into a free scene slot
                    if (h == YC.HGone) { sYrdL.RemoveAt(i); sYrd.K[YC.ReTaken]++; YrdLog("retaken", r); }
                    else if (h == YC.HBack) { r.Us = us; sScnL.Add(r); y.State = YC.SScene; sYrd.K[YC.Back]++; YrdLog("back", r); }   // a fresh 10 s for the fade test
                    else if (h == YC.HShow)
                    {
                        s.SetOpacity(1f, 0f);
                        sYrd.K[YC.HandShown]++;
                        if (seen) sYrd.K[YC.HandSeen]++;   // must be 0
                        y.State = YC.SAfter; y.Us = us;
                        YrdLog("handshown seen=" + (seen ? 1 : 0), r);
                    }
                    continue;
                }
                // SAfter: an ordinary NPC, watched (read only) for the re-cloud count
                if (gone) { sYrdL.RemoveAt(i); if (y.ReCloud) { sYrd.K[YC.ReTaken]++; YrdLog("retaken", r); } continue; }
                if (!ready) YrdReCloud(y, "seen");
                else if (us - y.Us >= YC.kAfterUs) sYrdL.RemoveAt(i);
                }
                catch (ResetException) { throw; }
                // one record's throw ends only that record; a handed Sim is hidden by us only: shown
                catch (Exception) { sYrd.K[YC.Errors]++; sYrdL.Remove(y); if (y.State == YC.SHanded) ScnShow(y.R.S); }
            }
        }

        static void YrdShown(YrdRec y) { if (y.Shown) return; y.Shown = true; sYrd.K[YC.Shown]++; YrdLog("shown", y.R); }
        static void YrdReCloud(YrdRec y, string how) { if (y.ReCloud) return; y.ReCloud = true; sYrd.K[YC.ReCloud]++; YrdLog("recloud " + how, y.R); }

        static void YrdTry(long us)
        {
            if (!YC.MayCast(sScn.MayCast(us, sScnL.Count), YrdCount(YC.SScene))) return;
            Household act = Household.ActiveHousehold;
            YrdSample();
            if (!sVw.Settled || !sVw.Close) return;
            bool held = DrHeld(), hourOk = YC.HourOk(SimClock.HoursPassedOfDay), any = false;
            Lot lot = null;
            for (int i = 0; i < sYrdLots.Count && lot == null; i++)
            {
                bool home = YrdHomeOk(sYrdLots[i], act, sYrdHh[i]);
                any |= home;
                if (YC.Trigger(sVw.Settled, sVw.Close, held, home, hourOk, sYrdOn[i])) lot = sYrdLots[i];
            }
            if (!any) sYrd.K[YC.NoHome]++;
            if (lot == null) return;
            sYrd.K[YC.Triggers]++;
            if (!sLg.BudgetOk(sLgFrame)) { sYrd.K[YC.Budget]++; return; }
            SimDescription d = YrdPick(lot);
            if (d == null) { sYrd.K[YC.NoCand]++; return; }
            if (sYrdAt.L != lot) { sYrdAt.L = lot; sYrdAt.Probe = 0; }
            Vector3 spot;
            if (!EcSpot(sYrdAt, out spot) || !UfPosUnseen(spot, kUfSimRadiusM)) { sYrd.K[YC.NoSpot]++; return; }
            if (FrOn() && !sFr.TakeGoLive()) { sYrd.K[YC.Budget]++; return; }   // FS-11's go-live unit, last: none spent on a refusal
            sLg.Spent(sLgFrame);
            sScn.Cast(us);   // farscene's 5 s gap counts from a build, made or not
            Sim s = EcMake(d, true, spot);
            if (s == null || s.HasBeenDestroyed || d.CreatedSim != s) { sYrd.K[YC.Errors]++; return; }
            if (IsPlayerSim(s)) { sYrd.K[YC.Player]++; return; }   // must be 0: scope was asked at the pick; never hidden
            // mutant: ["a throw in the yard cast leaves it hidden", "finally { if (!kept) ScnShow(s); }", "finally { }"]
            bool kept = false;
            ScnRec r;
            try
            {
                s.SetOpacity(0f, 0f);   // the same step as the build
                sYrd.K[YC.Built]++;
                r = new ScnRec(); r.S = s; r.D = d; r.L = lot; r.Spot = spot; r.Us = us;
                if (!YrdMove(s, lot, act)) { sYrd.K[YC.NoPlace]++; ScnGiveUp(r, "yard-no-place"); kept = true; return; }
                sScnL.Add(r);
                kept = true;
            }
            finally { if (!kept) ScnShow(s); }
            YrdRec y = new YrdRec(); y.R = r; y.Us = us;
            sYrdL.Add(y);
            YrdLog("cast", r);
        }

        // homes in view (farview's lot rule for residential lots), with the NPC Sims on screen and household Sims on each
        static void YrdSample()
        {
            sYrdLots.Clear(); sYrdOn.Clear(); sYrdHh.Clear();
            if (!sVw.Settled || !sVw.Close) return;
            Vector3 t = CameraController.GetTarget();
            long ticks = SimClock.CurrentTicks;
            foreach (object o in LotManager.AllLots)
            {
                Lot l = o as Lot;
                if (l == null || !l.IsResidentialLot || l.IsWorldLot || CbOut(l)) continue;   // out: never asked, never paged in
                Vector3 c;
                float rad;
                UfLotShape(l, ticks, out c, out rad);
                if (!FarViewCore.Near(VwCm(c.x - t.x), VwCm(c.z - t.z)) || !VwInView(c, rad)) continue;
                sYrdLots.Add(l); sYrdOn.Add(0); sYrdHh.Add(false);
            }
            if (sYrdLots.Count == 0) return;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed) continue;
                int i = sYrdLots.IndexOf(s.LotCurrent);
                if (i < 0) continue;
                if (IsPlayerSim(s)) sYrdHh[i] = true;
                else if (VwShownNpc(s)) sYrdOn[i]++;
            }
        }

        // residents of this home only: the return list first (oldest first), then FS-16 records; null = nobody now
        static SimDescription YrdPick(Lot lot)
        {
            foreach (KeyValuePair<SimDescription, Lot> e in sUdRsLater)
            {
                SimDescription d = e.Key;
                if (d == null || DsHome(d) != lot) continue;
                ulong id = d.SimDescriptionId;
                if (YrdResident(d, lot, sLg.IsPending(id) || sEc.Has(id) || DrGaveUp(id) || !DrReturnable(d) || UdAway(d, lot))) return d;
            }
            foreach (ulong id in sFt4.Ids())
            {
                SimDescription d;
                int dist;
                if (!sFt4Desc.TryGetValue(id, out d) || d == null || DsHome(d) != lot) continue;
                bool taken = !d.IsValidDescription || sLg.IsPending(id) || sEc.Has(id) || !LgIdle(id) || (!sUhNoPh.ContainsKey(id) && LgT4(id, out dist) == null);
                if (YrdResident(d, lot, taken)) return d;
            }
            return null;
        }

        static bool YrdResident(SimDescription d, Lot lot, bool taken)
        {
            return YC.Resident(DsHome(d) == lot, d.CreatedSim != null, IsPlayerDesc(d), Ft4AgeOk(d), FsgOdd(d) || FsgRole(d), taken);
        }

        // design F2 step 4 on a home: EA's placement beside an outdoor object of the home, at an outdoor point; false = no spot
        static bool YrdMove(Sim s, Lot lot, Household act)
        {
            GameObject[] all = lot.GetObjects<GameObject>();
            if (all == null || IsPlayerSim(s)) return false;
            List<GameObject> outs = new List<GameObject>();
            foreach (GameObject o in all) if (o != null && !o.HasBeenDestroyed && !(o is Sim) && o.IsOutside) outs.Add(o);
            if (outs.Count == 0) return false;
            bool activeHome = act != null && lot == act.LotHome;
            for (int n = 0; n < FarSceneCore.kPlaceTries; n++)
            {
                int k = sYrdProbe++ & 0x7FFFFFFF;
                GameObject o = outs[k % outs.Count];
                double a = k % 8 * Math.PI / 4;
                World.FindGoodLocationParams fgl = new World.FindGoodLocationParams(new Vector3(o.Position.x + (float)Math.Cos(a) * 3f, o.Position.y, o.Position.z + (float)Math.Sin(a) * 3f));
                fgl.BooleanConstraints = FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.PreferEmptyTiles;
                Vector3 pos, fwd;
                if (!GlobalFunctions.FindGoodLocation(s, fgl, out pos, out fwd)) continue;
                if (!YC.SpotOk(LotManager.GetLotAtPoint(pos) == lot, YrdOutdoor(lot, pos), activeHome, ScnCm(pos, o.Position), ScnHhCm(pos))) continue;
                bool inView = VwInView(pos, kUfSimRadiusM);
                if (!FarSceneCore.Rule2(inView, true)) continue;
                if (inView) sScn.K[FarSceneCore.InViewHidden]++;
                try { if (s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions(); } catch (Exception) { }
                s.SetPosition(pos);
                s.SetForward(fwd);
                sYrd.K[YC.Moved]++;
                return true;
            }
            return false;
        }

        // a point in no room of the home (yard, porch); unreadable = indoor
        static bool YrdOutdoor(Lot lot, Vector3 p)
        {
            try
            {
                LotLocation loc = LotLocation.Invalid;
                World.GetLotLocation(p, ref loc);
                return LotManager.RoomIdIsOutside(World.GetRoomId(lot.LotId, loc, eRoomDefinition.LightBlocking));
            }
            catch (ResetException) { throw; }
            catch (Exception) { return false; }
        }

        // F12 bullet 2, from ScnPick (FarScene.cs): the visitors the unload took from this community lot come first
        static void YrdVisitors(Lot lot, List<LivenessCore.Cand> c)
        {
            if (!YrdOn()) return;
            foreach (ulong id in sUhNoPh.Keys)
            {
                SimDescription d;
                Vector3 at;
                if (!sFt4Desc.TryGetValue(id, out d) || d == null || !sFt4Pos.TryGetValue(id, out at)) continue;
                if (!YC.VisitorBack(true, LotManager.GetLotAtPoint(at) == lot, LgIdle(id), d.CreatedSim != null || sLg.IsPending(id) || sEc.Has(id))) continue;
                c.Add(new LivenessCore.Cand(id, LivenessCore.CVenue, 0));
                sYrd.K[YC.Visitors]++;
            }
        }

        // ScnSaveFlush (save, farscene off) and switch off: a hidden yard Sim left to a clouding take is not in farscene's list. An
        // unload take still holding it fades and destroys it (EA); any other is shown, so no Sim of ours is invisible in a file.
        // mutant: ["a yard reset stops the flush", "catch (ResetException e) { reset = e; ScnShow(s); }", "catch (ResetException) { throw; }"]
        // mutant: ["a yard reset lost", "if (reset != null) throw reset;", ""]
        static void YrdFlushHanded(string why)
        {
            ResetException reset = null;   // thrown after every record is done
            for (int i = sYrdL.Count - 1; i >= 0; i--)
            {
                YrdRec y = sYrdL[i];
                if (y.State != YC.SHanded) continue;
                Sim s = y.R.S;
                try
                {
                    if (s != null && !s.HasBeenDestroyed && y.R.D.CreatedSim == s && !UhTaken(s)) { s.SetOpacity(1f, 0f); sYrd.K[YC.Flushed]++; }
                }
                catch (ResetException e) { reset = e; ScnShow(s); }
                catch (Exception) { sYrd.K[YC.Errors]++; }
                y.State = YC.SAfter; y.Us = CbNowUs();
                YrdLog("flush why=" + why, y.R);
            }
            if (reset != null) throw reset;
        }

        // harness (reflect_call Ts3Fixes.Fixes.FarSceneYardCheck "<what>", tour farsim-live-yard-*): "expect broken" = farsceneyard
        // off, nothing cast; "arm" = base counts; "aim 0" / "aim 1" = camera on the nearest / second-nearest NPC home with a resident
        // to cast, seen from its street side and far from household Sims (test-only camera move), "aim back 0" = on the first
        // again; "state" = the counts (no throw,
        // for polls); "recloud" = re-cloud the home of the newest yard Sim still on it (CloudedBornCheck "recloud:<lot>");
        // "expect fixed" = since arm a yard scene was shown and the hard fails stayed 0 (sceneShownEarly, household scope,
        // handseen, farsimLateOnScreen of FS-11 [5303]); "again" / "expect again" = the second visit: shown since arm, or an NPC
        // Sim still on screen on the home aimed last (the same Sim found again); "expect recloud" = also a re-cloud under a yard
        // Sim and its take.
        // A WRONG answer throws, so the repro step fails.
        static long[] sYrdArm, sYrdArmScn;
        static int sYrdArmLate;
        public static string FarSceneYardCheck(string what)
        {
            string r;
            long[] k = sYrd.K;
            int late = PatchCounters()[kFsr + 3];
            if (what == "expect broken") r = !YrdOn() && k[YC.Built] == 0 ? "as expected: farsceneyard off, nothing cast" : "WRONG: farsceneyard on=" + YrdOn() + " built=" + k[YC.Built];
            else if (what == "arm") { sYrdArm = (long[])k.Clone(); sYrdArmScn = (long[])sScn.K.Clone(); sYrdArmLate = late; r = "armed: " + YrdLine("now") + " on=" + (YrdOn() ? 1 : 0); }
            else if (what == "state") r = YrdLine("now") + " on=" + (YrdOn() ? 1 : 0);
            else if (what == "aim 0" || what == "aim 1") r = YrdAim(what == "aim 1" ? 1 : 0);
            else if (what == "aim back 0") r = sYrdAimed[0] != null && !CbOut(sYrdAimed[0]) ? YrdCam(sYrdAimed[0], -1, 1) : "farsceneyard: aim REFUSED no first home, or it is out";
            else if (what == "recloud") r = YrdRecloudOp();
            else if (what == "again") { long sh = sYrdArm == null ? 0 : k[YC.Shown] - sYrdArm[YC.Shown]; int on = YrdOnLot(sYrdAimLot); r = "farsceneyard: again shown " + sh + " onlot " + on + " ok=" + (sh > 0 || on > 0 ? 1 : 0); }
            else if (sYrdArm == null || (what != "expect fixed" && what != "expect again" && what != "expect recloud")) r = "WRONG: unknown check or not armed";
            else
            {
                long shown = k[YC.Shown] - sYrdArm[YC.Shown], rc = k[YC.ReCloud] - sYrdArm[YC.ReCloud], back = k[YC.ReTaken] - sYrdArm[YC.ReTaken];
                long early = sScn.K[FarSceneCore.ShownEarly] - sYrdArmScn[FarSceneCore.ShownEarly], seen = k[YC.HandSeen] - sYrdArm[YC.HandSeen];
                long player = k[YC.Player] - sYrdArm[YC.Player] + sScn.K[FarSceneCore.Player] - sYrdArmScn[FarSceneCore.Player];
                bool any = shown > 0 || (what == "expect again" && YrdOnLot(sYrdAimLot) > 0);
                bool ok = any && early == 0 && player == 0 && seen == 0 && late == sYrdArmLate && (what != "expect recloud" || (rc > 0 && back > 0));
                r = (ok ? "as expected: " : "WRONG: ") + "shown " + shown + " recloud " + rc + " retaken " + back + " sceneShownEarly " + early + " player " + player
                    + " handseen " + seen + " farsimLateOnScreen +" + (late - sYrdArmLate) + " (" + what + ")";
            }
            DiagLine("farsceneyard check: " + r);
            if (r.StartsWith("WRONG")) throw new InvalidOperationException("farsceneyard check: " + r);
            return r;
        }

        // test-only: the n-th nearest NPC home (to the active home) that YrdHomeOk accepts without the view, has a resident to cast
        // and lies kYrdAimHhM from household Sims; the camera 12 m out from its entry, 25 m up, aimed at its centre
        static string YrdAim(int n)
        {
            Household act = Household.ActiveHousehold;
            Lot from = act != null ? act.LotHome : null;
            if (from == null) return "farsceneyard: aim REFUSED no active home";
            Vector3 f = from.GetCenterPosition();
            List<Lot> l = new List<Lot>();
            List<float> dl = new List<float>();
            foreach (object o in LotManager.AllLots)
            {
                Lot h = o as Lot;
                if (h == null || !h.IsResidentialLot || h.IsWorldLot || CbOut(h) || !YrdHomeOk(h, act, false) || YrdPick(h) == null) continue;
                Vector3 c = h.GetCenterPosition();
                bool near = false;
                foreach (Sim s in LotManager.Actors) if (s != null && !s.HasBeenDestroyed && IsPlayerSim(s) && (s.Position - c).Length() < kYrdAimHhM) { near = true; break; }
                if (near) continue;
                float dd = (c - f).Length();
                int at = 0;
                while (at < dl.Count && dl[at] <= dd) at++;
                l.Insert(at, h); dl.Insert(at, dd);
            }
            if (n >= l.Count) return "farsceneyard: aim REFUSED " + l.Count + " home(s) with a resident to cast";
            sYrdAimed[n] = l[n];
            return YrdCam(l[n], (int)dl[n], l.Count);
        }

        // test-only: the camera 12 m out from the home's entry, 25 m up, aimed at its centre
        static string YrdCam(Lot pick, int dist, int homes)
        {
            sYrdAimLot = pick;
            Vector3 ctr = pick.GetCenterPosition(), e = pick.EntryPoint();
            float dx = e.x - ctr.x, dz = e.z - ctr.z, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 1f) { dx = 0f; dz = -1f; len = 1f; }
            float ex = e.x + dx / len * 12f, ez = e.z + dz / len * 12f, ty = World.GetTerrainHeight(ctr.x, ctr.z);
            CameraController.SetPositionAndTarget(new Vector3(ex, Math.Max(World.GetTerrainHeight(ex, ez), ty) + 25f, ez), new Vector3(ctr.x, ty, ctr.z));
            return "farsceneyard: aim lot=0x" + pick.LotId.ToString("X16") + " dist=" + dist + " homes=" + homes;
        }

        static Lot sYrdAimLot;
        static readonly Lot[] sYrdAimed = new Lot[2];   // the homes "aim 0" / "aim 1" picked, for "aim back 0"
        static int YrdOnLot(Lot l) { int n = 0; if (l != null) foreach (Sim s in LotManager.Actors) if (s != null && s.LotCurrent == l && VwShownNpc(s)) n++; return n; }

        // test-only: re-cloud the home of the newest yard Sim that still stands on it (the existing re-cloud op, not ours: Rodney
        // 2026-12-18, PR #3 question 5, "Use existing")
        static string YrdRecloudOp()
        {
            for (int i = sYrdL.Count - 1; i >= 0; i--)
            {
                ScnRec r = sYrdL[i].R;
                if (r.S == null || r.S.HasBeenDestroyed || r.D.CreatedSim != r.S || r.S.LotCurrent != r.L || IsPlayerSim(r.S)) continue;
                return "farsceneyard: recloud lot=0x" + r.L.LotId.ToString("X16") + " sim=0x" + r.D.SimDescriptionId.ToString("X16") + " state=" + sYrdL[i].State
                    + " | " + CloudedBornCheck("recloud:" + r.L.LotId.ToString("X16"));
            }
            return "farsceneyard: recloud REFUSED no yard Sim on its home";
        }

        static void YrdLog(string what, ScnRec r)
        {
            YrdLog("farsceneyard: " + what + " sim=0x" + r.D.SimDescriptionId.ToString("X16") + " lot=0x" + (r.L != null ? r.L.LotId : 0UL).ToString("X16"));
        }
        static void YrdLog(string l) { if (sYrdLines++ < kYrdLogCap) DiagLine(l); }
    }
}
