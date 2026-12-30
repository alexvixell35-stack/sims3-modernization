using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using FM = Ts3Fixes.FarSimModel;
using Queries = Sims3.Gameplay.Queries;   // Sims3.SimIFace has a Queries too (CS0104 without the alias)

namespace Ts3Fixes
{
    // Far-Sim liveness F3 and F6 (docs/handoff/farsim-liveness-design-1218.md), two switches, both default on; rules without
    // game types: FarWalkCore.cs (selftest tools/selftest/farwalk). [not compiled] NOT RUN.
    //   - farwalk (F3 street walkers): once a real second, a close settled view (FvrView) with fewer than 2 Sims on the street
    //     on screen gets one far Sim, at most 3 of ours at once and one per 20 real s: a community lot whose entry is in walk
    //     reach, a footpath spot 40-120 m from the view centre on the far side of the view that UfPosUnseen reports unseen and
    //     from which the straight walk to the lot crosses the view, one idle far Sim by the floor's pick rule (a Sim the model
    //     has at a venue, then a far record with a placeholder, then a removed one; young adult or adult) made visible there
    //     (EcMake, the festival crowd's maker), then EA's VisitCommunityLot (FsvPush). Walk under ~150 m so EA walks and does
    //     not call a car [inferred]. No go-live rule exception: the Sim is made unseen and walks into view, as the floor's.
    //     Its lease (count only) ends on arrival, when it is gone, or after 3 real min; the Sim is then an ordinary NPC.
    //   - farviewcars (F6 frame): a settled view with a road and no car on screen for 30 real s triggers once. A city world
    //     (fact 3: Late Night installed and the world type Downtown, the traffic manager's own check, PR #3 Reads 3 and 4):
    //     no steer. EA has no call to send a driverless taxi along a given road (its private driver task picks random
    //     commercial lots), so F6 leaves EA's taxis as they are and only counts and logs "no-steer". Other worlds: a far Sim
    //     with a placeholder that the model has in transit to a community lot, on a straight line home -> lot that crosses
    //     the view, is made at its home spot (unseen, LgT4) and sent with EA's visit push; EA decides whether it drives.
    //     No car is ever made by us.
    // Both share the floor's build budget (one build per 3 sim frames, docs/325) and FS-11's go-live unit, and never run while
    // DrHeld (pause, save, travel, CAS, build). Household, selected and unknown scope: never picked (EcMay / LgT4 use
    // IsPlayerDesc), re-checked with IsPlayerSim after the make, before any push (K player must be 0). HouseholdToo is not read.
    // Nothing goes into a save: the lease table and the view state live in memory, dropped when the far model is replaced
    // and when both switches are off. Counters 119153-119176 (kFwkSlots, docs/registry.md `fixes-119153`, PR #3 question 1): FarWalkCore.K slot i.
    public static partial class Fixes
    {
        const int kFwkSlots = 119153, kFwkLogCap = 100;
        static readonly FarWalkCore sFwk = new FarWalkCore();
        static readonly FarWalkCore.ViewTracker sFvr = new FarWalkCore.ViewTracker();
        static readonly Dictionary<ulong, FwkLease> sFwkLeases = new Dictionary<ulong, FwkLease>();
        static readonly long[] sFwkArm = new long[FarWalkCore.kK];
        static object sFwkModel;
        static long sFwkCheckUs = -1, sFwkLastUs = -1;
        static int sFwkLines, sFvcLines, sFvcRoadLines, sFwkCursor;
        static bool sFvrSettled, sFvrClose;
        static Vector3 sFvrCentre;

        sealed class FwkLease { public Lot L; public long StartUs; }

        static bool FwkOn() { return ShortcutOn("farwalk") && sFs != null && FsoLive(); }
        static bool FvcOn() { return ShortcutOn("farviewcars") && sFs != null && FsoLive(); }

        static void FwkReset() { sFwk.Clear(); sFvr.Reset(); sFwkLeases.Clear(); sFwkLastUs = -1; sFwkCheckUs = -1; sFvrSettled = false; sFwkCursor = 0; sFsbCursor = 0; }

        // ---- view stand-in. SWAP FOR F1 (farview, other lane): this reads the camera the way the far ring does (FrFrame) and
        // keeps only "settled", "close" and the centre. One sample per check.
        static void FvrSample(long us)
        {
            Vector3 t = CameraController.GetTarget(), p = CameraController.GetPosition();
            bool was = sFvrSettled;
            sFvrSettled = sFvr.Sample(t.x, t.z, us);
            sFvrClose = FarWalkCore.Close(p.y, t.y);
            sFvrCentre = t;
            if (was && !sFvrSettled) sFwk.ViewMoved();
        }

        // From LgFrame (Liveness.cs), every far frame; the work is once a real second.
        static void FwkFrame(long now)
        {
            bool walk = FwkOn(), cars = FvcOn(), bus = FsbOn();   // bus: farschoolbus (FarSchoolBus.cs, F9) shares this view frame
            FsbGuard(bus);
            if (sFwkModel != sFs) sRoadHoldUs = sRoadLenUs = sRoadWinUs = sRoadSpentUs = 0;   // a new world (also when only eventcrowd or vhome ask)
            if (sFwkModel != sFs || (!walk && !cars && !bus)) { if (sFwkCheckUs >= 0 || sFwkLeases.Count > 0) FwkReset(); sFwkModel = sFs; if (!walk && !cars && !bus) return; }
            long us = CbNowUs();
            if (sFwkCheckUs >= 0 && us - sFwkCheckUs < FarWalkCore.kCheckUs && us >= sFwkCheckUs) return;
            sFwkCheckUs = us;
            try
            {
                FwkPrune(us);
                if (DrHeld() || CameraController.IsMapViewModeEnabled()) return;   // no make while paused, saving, travelling or in map view
                FvrSample(us);
                if (walk) FwkTick(now, us);
                if (cars) FvcTick(now, us);
                if (bus) FsbTick(us);
            }
            catch (ResetException) { throw; }
            catch (Exception) { sFwk.K[FarWalkCore.Errors]++; }
            finally
            {
                sFwk.K[FarWalkCore.Live] = sFwkLeases.Count;
                KMirror(sFwk.K, kFwkSlots, FarWalkCore.kK);
            }
        }

        static void FwkPrune(long us)
        {
            if (sFwkLeases.Count == 0) return;
            foreach (ulong id in new List<ulong>(sFwkLeases.Keys))
            {
                FwkLease l = sFwkLeases[id];
                SimDescription d = SimDescription.Find(id);
                Sim s = d != null ? d.CreatedSim : null;
                bool gone = s == null || s.HasBeenDestroyed;
                int why = FarWalkCore.Lease(gone, !gone && s.LotCurrent == l.L, l.StartUs, us);
                if (why == FarWalkCore.LKeep) continue;
                sFwkLeases.Remove(id);
                sFwk.K[why == FarWalkCore.LGone ? FarWalkCore.Gone : why == FarWalkCore.LArrived ? FarWalkCore.Arrived : FarWalkCore.Timeout]++;
                FwkLog("farwalk: end sim=0x" + id.ToString("X16") + " why=" + (why == FarWalkCore.LGone ? "gone" : why == FarWalkCore.LArrived ? "arrived" : "timeout")
                    + " secs=" + ((us - l.StartUs) / 1000000));
            }
        }

        // Street Sims on screen: live humans on screen that are on no lot or on a world lot (the street).
        static int FwkOnScreen()
        {
            int n = 0;
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman) continue;
                Lot l = s.LotCurrent;
                if ((l == null || l.IsWorldLot) && World.IsObjectOnScreen(s.ObjectId)) n++;
            }
            return n;
        }

        static void FwkTick(long now, long us)
        {
            if (!sFvrSettled || !sFvrClose) return;
            sFwk.K[FarWalkCore.Checks]++;
            int onScreen = FwkOnScreen();
            if (onScreen >= FarWalkCore.kWalkersEnough) { sFwk.K[FarWalkCore.Enough]++; return; }
            if (!FarWalkCore.WantWalker(true, true, onScreen, sFwkLeases.Count, us, sFwkLastUs)) { sFwk.K[FarWalkCore.Capped]++; return; }
            if (!sLg.BudgetOk(sLgFrame)) return;   // the floor's build budget (docs/325); asked again next second
            if (FarRoadHeld()) return;
            Lot lot;
            Vector3 spot;
            if (!FwkWhere(out lot, out spot)) return;
            FwkBring(lot, spot, us);
        }

        // A community lot in walk reach and an unseen footpath spot on the far side of the view; at most kProbesPerCheck road asks.
        static bool FwkWhere(out Lot best, out Vector3 spot)
        {
            Vector3 c = sFvrCentre;
            best = null;
            spot = Vector3.Invalid;
            List<KeyValuePair<float, Lot>> lots = new List<KeyValuePair<float, Lot>>();
            foreach (object o in LotManager.AllLots)
            {
                Lot l = o as Lot;
                if (!FwkLotOk(l)) continue;
                Vector3 e = l.EntryPoint();
                if (FarWalkCore.LotInReach(c.x, c.z, e.x, e.z)) lots.Add(new KeyValuePair<float, Lot>(FarWalkCore.Dist(c.x, c.z, e.x, e.z), l));
            }
            if (lots.Count == 0) { sFwk.K[FarWalkCore.NoLot]++; return false; }
            lots.Sort(delegate(KeyValuePair<float, Lot> a, KeyValuePair<float, Lot> b) { return a.Key.CompareTo(b.Key); });
            // nearest lot first, kProbes points each; sFwkCursor walks all of them across checks and never stays on one (it may be unreachable)
            for (int asks = 0; asks < FarWalkCore.kProbesPerCheck; asks++)
            {
                if (FarRoadHeld()) return false;   // no search now: not a missing spot
                int k = sFwkCursor++;   // moved on before the ask: a throw does not leave it on this point
                int n = k % (lots.Count * FarWalkCore.kProbes);
                Lot lot = lots[n / FarWalkCore.kProbes].Value;
                Vector3 e = lot.EntryPoint();
                float px, pz;
                FarWalkCore.Probe(n % FarWalkCore.kProbes, c.x, c.z, e.x, e.z, out px, out pz);
                Vector3[] pos;
                bool found = false;
                if (FarRoadAsk(new Vector3(px, c.y, pz), FindPlaceOnRoadOption.FootpathOrSidewalk, 30f, out pos))
                    foreach (Vector3 x in pos)
                        if (FarWalkCore.SpotOk(x.x, x.z, c.x, c.z, e.x, e.z) && UfPosUnseen(x, kUfSimRadiusM)) { best = lot; spot = x; found = true; break; }
                if (found) { FarRoadTook(); return true; }
            }
            if (!FarRoadHeld()) sFwk.K[FarWalkCore.NoSpot]++;
            return false;
        }

        // A loaded community lot nobody owns (the floor's venue test, LgVenue): never a world lot, never one that is out.
        static bool FwkLotOk(Lot l)
        {
            return l != null && l.IsCommunityLot && !l.IsWorldLot && l.Household == null && !CbOut(l)
                && MetaAutonomyManager.GetTuning(l.GetMetaAutonomyVenueType()) != null;
        }

        // One far Sim made at the spot and sent to the lot; true when a Sim was made.
        static bool FwkBring(Lot lot, Vector3 spot, long us)
        {
            List<FarWalkCore.Cand> c = new List<FarWalkCore.Cand>();
            FwkCands(c, EcCands(spot, EventCrowdCore.SFar));
            FwkCands(c, EcCands(spot, EventCrowdCore.SRemoved));
            int tries = 0;
            foreach (FarWalkCore.Cand x in FarWalkCore.Order(c))
            {
                if (tries++ >= FarWalkCore.kTriesPerCheck) break;
                SimDescription d = SimDescription.Find(x.Id);
                if (d == null || IsPlayerDesc(d) || d.CreatedSim != null) continue;
                if (FrOn() && !sFr.TakeGoLive()) return false;   // FS-11's go-live unit, last: none spent on a refusal
                sLg.Spent(sLgFrame);
                sFwkLastUs = us;
                Sim s = EcMake(d, true, spot);
                if (s == null || s.HasBeenDestroyed) { sFwk.K[FarWalkCore.Errors]++; return true; }
                sFwk.K[FarWalkCore.Made]++;
                bool seen = World.IsObjectOnScreen(s.ObjectId);
                if (seen) sFwk.K[FarWalkCore.MadeOnScreen]++;   // must be 0: the spot was unseen when picked
                if (IsPlayerSim(s)) { sFwk.K[FarWalkCore.Player]++; return true; }   // must be 0: household scope since the pick
                bool ok = FsvPush(s, lot);
                sFwk.K[ok ? FarWalkCore.Push : FarWalkCore.PushNo]++;
                if (ok) { FwkLease l = new FwkLease(); l.L = lot; l.StartUs = us; sFwkLeases[x.Id] = l; }
                if (ok) FlsLease(s, d, lot, true);   // farscenelease (F4, FarLease.cs): back to far once the camera leaves
                Vector3 e = lot.EntryPoint();
                FwkLog("farwalk: made sim=0x" + x.Id.ToString("X16") + " kind=" + (x.Kind == FarWalkCore.CVenue ? "venue" : x.Kind == FarWalkCore.CFar ? "far" : "removed")
                    + " lot=0x" + lot.LotId.ToString("X16") + " spot-m=" + (int)FarWalkCore.Dist(spot.x, spot.z, sFvrCentre.x, sFvrCentre.z)
                    + " walk-m=" + (int)FarWalkCore.Dist(spot.x, spot.z, e.x, e.z) + " push=" + (ok ? 1 : 0) + " onscreen=" + (seen ? 1 : 0) + " ours=" + sFwkLeases.Count);
                return true;
            }
            sFwk.K[FarWalkCore.NoCand]++;
            return false;
        }

        // The crowd's list (EcMay: scope, human teen+, no role or service, idle, not away, home would not page in) narrowed to
        // F2's rule: young adult or adult, not pending for the floor, not one of ours.
        static void FwkCands(List<FarWalkCore.Cand> c, List<EventCrowdCore.Cand> from)
        {
            if (from == null) return;
            foreach (EventCrowdCore.Cand a in from)
            {
                SimDescription d = SimDescription.Find(a.Id);
                if (d == null) continue;
                FM.Rec r = sFs.Find(a.Id);
                if (!FarWalkCore.PickOk(IsPlayerDesc(d), d.IsHuman, d.YoungAdultOrAbove && !d.Elder, d.AssignedRole != null || d.CreatedByService != null,
                    true, sLg.IsPending(a.Id) || sFwkLeases.ContainsKey(a.Id))) continue;   // idle: EcMay asked the far row or EA's shifts
                int kind = a.Src == EventCrowdCore.SRemoved ? FarWalkCore.CRemoved : r != null && r.State == FM.FarVenue ? FarWalkCore.CVenue : FarWalkCore.CFar;
                c.Add(new FarWalkCore.Cand(a.Id, kind, a.DistCm));
            }
        }

        // ---- F6 frame
        static void FvcTick(long now, long us)
        {
            if (!sFvrSettled) { sFwk.ViewMoved(); return; }
            sFwk.K[FarWalkCore.CChecks]++;
            if (sFwk.RoadDue(true, us)) sFwk.Road(FvcRoad(sFvrCentre), us);
            int cars = 0;
            foreach (Vehicle v in Queries.GetObjects<Vehicle>())
            {
                if (v == null || v.HasBeenDestroyed || !v.InWorld) continue;
                bool taxi = v is CarNpcWithNoDriver;
                if (!(taxi || v.Driver != null) || !World.IsObjectOnScreen(v.ObjectId)) continue;   // a car on the road: EA's taxi or a driven car
                cars++;
                if (FvcOurs(v)) sFvcOursSeen++;
            }
            if (cars > 0) sFwk.K[FarWalkCore.CCarsSeen]++;
            if (!sFwk.CarTick(true, cars, us)) return;
            sFwk.K[FarWalkCore.CTrigger]++;
            bool city = FvcCity();
            string act = city ? FvcNoSteer() : FvcTransit(sFvrCentre);
            FvcLog("farviewcars: trigger world=" + (city ? "city" : "other") + " action=" + act + " at=" + (int)sFvrCentre.x + "," + (int)sFvrCentre.z);
        }

        // The view holds a road (FsbRoadInView: farview's probes, no road search).
        static bool FvcRoad(Vector3 c)
        {
            long t = CbNowUs();
            int hits = FsbRoadHits(c);
            bool road = hits > 0;
            if (sFvcRoadLines++ < kFwkLogCap) DiagLine("farviewcars: road=" + (road ? 1 : 0) + " hits=" + hits + "/" + FarViewCore.kRoadProbes + " us=" + (CbNowUs() - t));   // own cap: the trigger lines keep theirs
            if (!road) return false;
            sFwk.K[FarWalkCore.CRoad]++;
            return true;
        }

        // Our own road asks. EA's FindPlaceOnRoadOffScreen plans a route per candidate on the sim thread without limit (12 s in one
        // call), so this asks FindPlacesOnRoad (no planner) and keeps points within m of p that are unseen. They are NOT checked for a
        // route. Its cost is unmeasured: every ask is timed, and after a slow one none is made for FarWalkCore.kRoadHoldUs, counted from
        // the END of that call. Held, empty or nothing kept = "no spot" (the caller's existing fallback).
        const uint kRoadPoints = 64; const float kRoadStepM = 4f;   // [inferred] spacing that spans the 200 m ask
        static int sFarRoadLines;
        static long sRoadHoldUs, sRoadLenUs, sRoadWinUs, sRoadSpentUs;   // spent: search time of the last second, so several under-slow asks hold too
        static bool FarRoadHeld() { return FarWalkCore.RoadHeld(sRoadHoldUs, CbNowUs()); }
        // the caller of the last FarRoadAsk took one of its spots
        static void FarRoadTook() { sRoadLenUs = FarWalkCore.RoadTook(sRoadSpentUs, sRoadLenUs); }
        static bool FarRoadAsk(Vector3 p, FindPlaceOnRoadOption option, float m, out Vector3[] pos)
        {
            pos = null;
            long start = CbNowUs();
            if (FarWalkCore.RoadHeld(sRoadHoldUs, start)) return false;
            try
            {
                Vector3[] all; Quaternion[] rot;
                if (!World.FindPlacesOnRoad(null, null, p, option, kRoadPoints, kRoadStepM, out all, out rot) || all == null) return false;
                List<Vector3> keep = new List<Vector3>();
                foreach (Vector3 x in all)
                    if (FarWalkCore.RoadKeep(x.x, x.z, p.x, p.z, m) && UfPosUnseen(x, kUfSimRadiusM)) keep.Add(x);
                pos = keep.ToArray();
                return pos.Length > 0;
            }
            finally
            {
                long end = CbNowUs();
                if (start - sRoadWinUs >= 1000000 || start < sRoadWinUs) { sRoadWinUs = start; sRoadSpentUs = 0; }
                sRoadSpentUs += end - start;
                sRoadHoldUs = FarWalkCore.RoadHold(end - sRoadSpentUs, end, ref sRoadLenUs, sRoadHoldUs);
                if (sFarRoadLines++ < kFwkLogCap) DiagLine("farroad: ask m=" + (int)m + " kept=" + (pos == null ? 0 : pos.Length) + " us=" + (end - start));
                if (sRoadSpentUs >= FarWalkCore.kRoadSlowUs) DiagLine("farroad: road searches took " + (sRoadSpentUs / 1000) + " ms, none for " + (sRoadLenUs / 1000000) + " s");
            }
        }

        // City worlds (fact 3, PR #3 Reads 3 and 4): the design wants an unseen taxi's next destination chosen so its route crosses
        // the view, but EA has no such call: TrafficManager and CarNpcWithNoDriver expose no spawn or route request besides
        // DriveAroundFor, and the private driver task picks a random commercial lot on its own. Making or placing a car ourselves
        // is outside the design. So F6 does not steer in a city: it counts and logs no-steer, and EA's own traffic stays vanilla.
        static string FvcNoSteer()
        {
            sFwk.K[FarWalkCore.CNoSteer]++;
            return "no-steer";
        }

        // the traffic manager's own city check (PR #3 Read 3, round 3): Late Night installed and the current world type Downtown
        static bool FvcCity()
        {
            return FarWalkCore.CityWorld(GameUtils.IsInstalled(ProductVersion.EP3), GameUtils.GetCurrentWorldType() == WorldType.Downtown);
        }

        // Other worlds: one far Sim the model has in transit to a community lot whose straight line crosses the view, made at its
        // home spot (LgT4: NPC, placeholder off screen and past R_far) and sent to that lot with EA's visit push.
        static string FvcTransit(Vector3 c)
        {
            if (!sLg.BudgetOk(sLgFrame)) return "budget";
            for (int i = 0; i < sFs.Count; i++)
            {
                FM.Rec r = sFs.At(i);
                if (r.State != FM.FarTransit || r.Place == 0 || sLg.IsPending(r.Id) || sFwkLeases.ContainsKey(r.Id) || sEc.Has(r.Id)) continue;
                int dist;
                SimDescription d = LgT4(r.Id, out dist);
                Sim.Placeholder p;
                Lot to = d != null ? LotManager.GetLot(r.Place) : null;
                if (!FwkLotOk(to) || !sFt4Ph.TryGetValue(r.Id, out p) || p == null) continue;
                Vector3 h = p.Position, e = to.EntryPoint();
                if (!FarWalkCore.TransitCrosses(h.x, h.z, e.x, e.z, c.x, c.z)) continue;
                if (FrOn() && !sFr.TakeGoLive()) return "budget";
                sLg.Spent(sLgFrame);
                Ft4Wake(d, -1);   // EA's Rematerialize at its home spot (or FS-16's fallback at its last spot)
                Sim s = d.CreatedSim;
                if (s == null || s.HasBeenDestroyed) { sFwk.K[FarWalkCore.Errors]++; return "wake-failed"; }
                sFwk.K[FarWalkCore.CTransit]++;
                if (IsPlayerSim(s)) { sFwk.K[FarWalkCore.Player]++; return "player"; }   // must be 0
                bool ok = FsvPush(s, to);
                if (ok) { sFwk.K[FarWalkCore.CTransitPush]++; sFvcSent[r.Id] = true; }
                return "transit sim=0x" + r.Id.ToString("X16") + " lot=0x" + to.LotId.ToString("X16") + " push=" + (ok ? 1 : 0);
            }
            sFwk.K[FarWalkCore.CNoTransit]++;
            return "none";
        }

        static void FwkLog(string s) { if (sFwkLines++ < kFwkLogCap) DiagLine(s); }
        static void FvcLog(string s) { if (sFvcLines++ < kFwkLogCap) DiagLine(s); }

        // harness read-back (reflect_call Ts3Fixes.Fixes.FarWalkStatus)
        public static string FarWalkStatus()
        {
            return sFwk.Line("farwalk: status on=" + (FwkOn() ? 1 : 0) + " settled=" + (sFvrSettled ? 1 : 0) + " close=" + (sFvrClose ? 1 : 0), 0, FarWalkCore.CChecks)
                + " | " + sFwk.Line("farviewcars: status on=" + (FvcOn() ? 1 : 0) + " city=" + (FvcOn() && FvcCity() ? 1 : 0), FarWalkCore.CChecks, FarWalkCore.kK);
        }

        // harness check (reflect_call Ts3Fixes.Fixes.FarWalkCheck "<mode>"): "arm" keeps the counters; "street expect fixed" (F3):
        // a walker made and pushed since arm; "road expect fixed" (F6): a car seen on screen in a settled road view since arm;
        // "expect broken": both switches off, nothing made; "wait": the counts since arm, never throws (a step's until polls it).
        // Every mode: player, made-onscreen and errors stay 0 since arm.
        // A WRONG answer throws, so the repro step fails.
        // Harness only (FarWalkCheck "road expect ours"): the Sims FvcTransit sent and the car samples with one aboard. Memory only,
        // never saved; kept over FwkReset so a later step of the same game process can still read it.
        static readonly Dictionary<ulong, bool> sFvcSent = new Dictionary<ulong, bool>();
        static long sFvcOursSeen, sFvcOursArm;
        static bool FvcOurs(Vehicle v)
        {
            if (sFvcSent.Count == 0) return false;
            if (FvcSent(v.Driver)) return true;
            foreach (Sim s in v.ActorsUsingMe) if (FvcSent(s)) return true;   // a passenger, e.g. in EA's taxi
            return false;
        }
        static bool FvcSent(Sim s) { return s != null && s.SimDescription != null && sFvcSent.ContainsKey(s.SimDescription.SimDescriptionId); }

        static long FwkSince(int i) { return sFwk.K[i] - sFwkArm[i]; }
        public static string FarWalkCheck(string what)
        {
            string r;
            long[] k = sFwk.K;
            bool clean = FwkSince(FarWalkCore.Player) == 0 && FwkSince(FarWalkCore.MadeOnScreen) == 0 && FwkSince(FarWalkCore.Errors) == 0;
            if (what == "arm") { Array.Copy(k, sFwkArm, k.Length); sFvcOursArm = sFvcOursSeen; r = "armed: " + FarWalkStatus(); }
            else if (what == "wait") r = "armed: wait made " + FwkSince(FarWalkCore.Made) + " push " + FwkSince(FarWalkCore.Push) + " cars-seen " + FwkSince(FarWalkCore.CCarsSeen) + " trigger " + FwkSince(FarWalkCore.CTrigger);
            else if (what == "street expect fixed") r = (FwkSince(FarWalkCore.Made) > 0 && FwkSince(FarWalkCore.Push) > 0 && clean ? "as expected: " : "WRONG: ") + "made " + FwkSince(FarWalkCore.Made) + " push " + FwkSince(FarWalkCore.Push);
            else if (what == "road expect fixed") r = (FwkSince(FarWalkCore.CCarsSeen) > 0 && clean ? "as expected: " : "WRONG: ") + "cars-seen " + FwkSince(FarWalkCore.CCarsSeen) + " trigger " + FwkSince(FarWalkCore.CTrigger);
            else if (what == "road expect ours")   // no car seen = the scene gave none (EA decides whether a sent Sim drives): HOLLOW, not a fault
                r = (!clean ? "WRONG: " : sFvcOursSeen > sFvcOursArm ? "as expected: " : "HOLLOW: no car of ours in view, ") + "our-cars " + (sFvcOursSeen - sFvcOursArm) + " sent " + sFvcSent.Count;
            else if (what == "expect broken") r = (!FwkOn() && !FvcOn() && FwkSince(FarWalkCore.Made) == 0 && FwkSince(FarWalkCore.CTransit) == 0 ? "as expected: " : "WRONG: ") + "switches off";
            else r = "WRONG: unknown mode";
            r += " player " + FwkSince(FarWalkCore.Player) + " made-onscreen " + FwkSince(FarWalkCore.MadeOnScreen) + " errors " + FwkSince(FarWalkCore.Errors) + " (" + what + ")";
            DiagLine("farwalk check: " + r);
            if (!r.StartsWith("as expected") && !r.StartsWith("armed")) throw new InvalidOperationException("farwalk check: " + r);
            return r;
        }
    }
}
