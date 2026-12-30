using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §136 clouded teleport gate (Rodney 2026-12-07). Our teleports and placements (unseen fallback, trip shortcuts,
    // boat / houseboat shortcuts, snaps, unseen traffic legs) never land a Sim on a lot that is not Loaded:
    //   Clouded   : far-Sim takes the Sim (unloaddesimfar, default off), else REFUSED: the caller's vanilla path runs (EA's
    //               route); the arrival then pages the lot in through the existing hooks (H1/H2/H3/H8).
    //   Loading   : HELD at the Sim's spot until Loaded, then placed (no race with object creation); ceiling 60 s = refused.
    //   Unloading : HELD until the page-out ends (Clouded: the clouded rule; cancelled: re-evaluated); ceiling 60 s = refused.
    //   Loaded    : unchanged.
    // Far arm at trip start (unloaddesimfar): an unseen non-household NPC whose interaction targets a Clouded lot (after an
    // Unloading hold) is taken by far-Sim at H1 (EA fade, no Route.Plan, no PlaceSim); the far record keeps its spot until a
    // plausible travel time has passed, then the lot's entry point (the visit). A route planned to a point on a Clouded lot
    // (DoRoute, catch-all) is taken the same way before the walk. A seen Sim is never faded: it walks vanilla.
    // Household / selected / unknown-scope Sims: never taken (UdPlayer + far-Sim's own scope rule); a refusal or hold only makes a
    // placement more vanilla (our shortcuts exempt them anyway). Counters [6066-6073] (docs/registry.md).
    public static partial class Fixes
    {
        const int kTgRefused = 6066, kTgCarRefused = 6067, kTgFarTake = 6068, kTgFarDeclined = 6069, kTgBackstop = 6070,
            kTgHeld = 6071, kTgCeiling = 6072, kTgArrive = 6073;
        static int sTgLines;
        static ulong sRcClearLot;   // the lot whose re-cloud op is clearing routes (CloudedRecloud.cs RcRouteClear): Unloading
        static void TgLog(string s) { if (sTgLines++ < 200) { ShortcutLog(s); CbDiag(s); } }
        static string TgHex(Lot l) { return "0x" + (l != null ? l.LotId : 0UL).ToString("X16"); }

        // the one state helper (also the re-cloud route side's view, docs/376 §11.9)
        static int TgState(Lot lot)
        {
            if (lot == null || lot.IsWorldLot || !ShortcutOn("cloudedborn")) return TpGateCore.kLoaded;
            ulong id = lot.LotId;
            return TpGateCore.State(RcSlicing(id) || FpoFrozen(id) || (sRcJob != null && sRcClearLot == id), SpiLoading(id), CbIndex(id) >= 0 || RcIsOut(id));
        }

        // R1 (docs/389 S1b): nothing clouded / loading / unloading / out = every lot Loaded, no lot lookup. sTgCost* = R2 counts.
        static int sTgIdleN, sTgSlowN, sTgCostLines; static long sTgCostAt;
        static bool TgIdle()
        {
            bool on = ShortcutOn("cloudedborn");
            bool quiet = sRcSlice == null && sRcJob == null && sSpiLoading.Count == 0 && sSpiFlight == 0 && sRcLots.Count == 0;
            bool idle = TpGateCore.Idle(on, on && quiet ? CbCount() : 1, sRcSlice != null, sRcJob != null, sSpiLoading.Count, sSpiFlight != 0, sRcLots.Count);   // icall only when the rest is quiet
            if (idle) ++sTgIdleN; else sTgSlowN++;
            if (((sTgIdleN + sTgSlowN) & 255) == 0) TgCost();   // both paths: with any lot clouded the gate is never idle (principle-sv-1208 had no line)
            return idle;
        }
        static void TgCost()
        {
            if (sTgCostLines >= 200) return;
            long now = CbNowUs();
            if (sTgCostAt != 0 && now - sTgCostAt < 60000000L) return;
            sTgCostAt = now; sTgCostLines++;
            CloudedIc.Log("clouded: cost tpgate lot=0x0 n=" + sTgIdleN + " cmp=0 icalls=" + sTgSlowN + " us=0 (n = early-outs, icalls = full gate calls)");
        }

        // Loading: until Loaded; Unloading: until it ends. Only inside a Sim's script task (it sleeps); kGiveUp at the ceiling,
        // on cancel or when the Sim is gone. Time counts unpaused frames only (as SpiWaitLoaded).
        static int TgHold(Sim sim, Lot lot, string what)
        {
            int st = TgState(lot);
            if (FpoArriveCancel(lot, sim)) st = TgState(lot);   // S3: a household / selected / unknown-scope Sim never waits for a freeze: F ends, the lot stays live
            if (!TpGateCore.Holds(st) || !Simulator.CheckYieldingContext(false)) return st;
            int polls = 0;
            int from = st;
            double waited = 0; long last = CbNowUs();
            PatchCounters()[kTgHeld]++;
            while (TpGateCore.Holds(st))
            {
                if (sim.HasBeenDestroyed || sim.HasExitReason(ExitReason.Canceled) || sim.HasExitReason(ExitReason.CanceledByScript)) { st = TpGateCore.kGiveUp; break; }
                if (TpGateCore.Ceiling(waited))
                {
                    PatchCounters()[kTgCeiling]++;
                    TgLog("clouded-tpgate: ceiling sim=" + sim.FullName + " lot=" + TgHex(lot) + " state=" + TpGateCore.Name(st) + " ms=" + (int)waited + " what=" + what + " (EA route)");
                    return TpGateCore.kGiveUp;
                }
                SaveSleep(0);
                long now = CbNowUs();
                if (Sims3.Gameplay.Gameflow.CurrentGameSpeed != Sims3.SimIFace.Gameflow.GameSpeed.Pause) waited += Math.Min(100.0, (now - last) / 1000.0);
                last = now;
                if ((++polls & 3) == 0) st = TgState(lot);   // docs/389 S1b: the state is asked every 4th frame
            }
            TgLog("clouded-tpgate: held sim=" + sim.FullName + " lot=" + TgHex(lot) + " from=" + TpGateCore.Name(from) + " to=" + TpGateCore.Name(st) + " ms=" + (int)waited + " what=" + what);
            return st;
        }

        // The gate for one placement of ours. true = do not place (refused: the caller runs its vanilla path; or far-Sim took
        // the Sim). After a hold the Sim and the spot are judged unseen again (as the callers do right before the move).
        // tag + who are joined only on the slow path (docs/389 S1b: no string built while nothing is clouded)
        static bool TgRefuse(Sim sim, Vector3 pos, string tag, string who)
        {
            if (sim == null || TgIdle()) return false;
            return TgRefuseFull(sim, pos, tag + " " + who);
        }
        static bool TgRefuse(Sim sim, Vector3 pos, string tag, int who)   // TripStage's int kind (S1b passed it to the string overload: CS1503)
        {
            if (sim == null || TgIdle()) return false;
            return TgRefuseFull(sim, pos, tag + " " + who);
        }
        static bool TgRefuse(Sim sim, Vector3 pos, string what)
        {
            if (sim == null || TgIdle()) return false;
            return TgRefuseFull(sim, pos, what);
        }
        static bool TgRefuseFull(Sim sim, Vector3 pos, string what)
        {
            try
            {
                Lot lot = LotManager.GetLotAtPoint(pos);
                int st = TgState(lot);
                if (st == TpGateCore.kLoaded) return false;
                int was = st;
                st = TgHold(sim, lot, what);
                if (st == TpGateCore.kLoaded && was != st) st = TpGateCore.AfterHold(was, st, TownieUnseen(sim, null) && UfGoalUnseen(pos));   // turned seen while held
                int act = TpGateCore.Placement(st, UhOn());
                if (act == TpGateCore.kPlace) return false;
                if (act == TpGateCore.kFarFirst && TgFarTake(sim, lot, pos, "teleport " + what)) return true;
                PatchCounters()[kTgRefused]++;
                TgLog("clouded-tpgate: refused sim=" + sim.FullName + " lot=" + TgHex(lot) + " state=" + TpGateCore.Name(st) + " what=" + what + " count=" + PatchCounters()[kTgRefused] + " (EA route)");
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { return true; }   // unknown = no placement: the caller's vanilla path
        }

        // unseen traffic legs (driverless cars, UnseenTraffic.cs UtLeg): a spot on a lot that is not Loaded = EA's drive
        static bool TgCarRefuse(Vector3 spot)
        {
            if (TgIdle()) return false;
            Lot lot = LotManager.GetLotAtPoint(spot);
            int st = TgState(lot);
            if (st == TpGateCore.kLoaded) return false;
            PatchCounters()[kTgCarRefused]++;
            if (PatchCounters()[kTgCarRefused] <= 20) TgLog("clouded-tpgate: refused car leg lot=" + TgHex(lot) + " state=" + TpGateCore.Name(st) + " (EA drive)");
            return true;
        }

        // PlaceSim's backstop: a placement that reached the move onto a lot not Loaded (a site the gate missed). Must be 0.
        static void TgBackstop(Sim sim, Vector3 pos, string what)
        {
            if (TgIdle()) return;
            try
            {
                Lot lot = LotManager.GetLotAtPoint(pos);
                int st = TgState(lot);
                if (st == TpGateCore.kLoaded || sim == null || lot == sim.LotCurrent) return;
                PatchCounters()[kTgBackstop]++;
                TgLog("clouded-tpgate: backstop sim=" + sim.FullName + " lot=" + TgHex(lot) + " state=" + TpGateCore.Name(st) + " what=" + what + " (must be 0)");
            }
            catch (Exception) { }
        }

        // ---- far arm (unloaddesimfar) ----
        sealed class TgVisit { public ulong Id; public Lot Lot; public Vector3 Dest; public float Due; }
        static readonly List<TgVisit> sTgVisits = new List<TgVisit>();
        static void TgVisitsReset() { sTgVisits.Clear(); }   // world quit (FrbReset, from UdReset): the Lots go with the world
        static void TgBuilt(SimDescription d) { if (d != null && sTgVisits.Count > 0) sTgVisits.RemoveAll(v => v.Id == d.SimDescriptionId); }   // the trip ended with the hold

        // far-Sim takes the Sim (FX-1 v2 TakeForUnload, reason 5 = trip to a clouded lot). The lot is not unloading: the take
        // holds no lot (t.Lot 0) and has no walk-off lot (t.L null: past the take window the Sim simply stays, reset).
        static bool TgFarTake(Sim sim, Lot lot, Vector3 dest, string where)
        {
            if (!UhOn() || !TpGateCore.FarScope(true, UdPlayer(sim), false)) return false;
            if (!TgHoldStays(sim))
            {   // the T4 frame (FarSimT4.cs Ft4Frame, MustWake KNear) rebuilds a hold within R_far at once: the trip would be lost
                PatchCounters()[kTgFarDeclined]++;
                TgLog("clouded-tpgate: far-declined sim=" + sim.FullName + " lot=" + TgHex(lot) + " why=not far where=" + where);
                return false;
            }
            int refuse;
            FarTake t;
            try { t = FarSurface.TakeForUnload(sim, lot.LotId, 5, out refuse); }
            catch (Exception) { t = FarTake.Refused; refuse = UnloadDesimCore.kRefExcl; }
            if (t != FarTake.Taken && t != FarTake.Pending)
            {
                PatchCounters()[kTgFarDeclined]++;
                TgLog("clouded-tpgate: far-declined sim=" + sim.FullName + " lot=" + TgHex(lot) + " why=" + (t == FarTake.NotAvailable ? "not available" : UnloadDesimCore.RefName(refuse))
                    + (refuse == UnloadDesimCore.kRefExcl ? "/" + TgExclName(sim) : "") + " where=" + where);
                return false;
            }
            foreach (UhTake x in sUhTakes) if (x.S == sim) { x.Lot = 0; x.L = null; }
            float min = TpGateCore.TravelMin((dest - sim.Position).Length());
            ulong id = sim.SimDescription.SimDescriptionId;
            sTgVisits.RemoveAll(v => v.Id == id);
            TgVisit vis = new TgVisit(); vis.Id = id; vis.Lot = lot; vis.Dest = dest; vis.Due = SimClock.ElapsedTime(TimeUnit.Minutes) + min;
            sTgVisits.Add(vis);
            PatchCounters()[kTgFarTake]++;
            TgLog("clouded-tpgate: far-take sim=" + sim.FullName + " lot=" + TgHex(lot) + " travel=" + (int)min + "min where=" + where + " count=" + PatchCounters()[kTgFarTake]);
            return true;
        }

        // a far hold survives only past R_far of every viewer with T4 live (Ft4Frame: off or near = rebuilt on the next frame)
        static bool TgHoldStays(Sim s)
        {
            try { return Ft4On() && sFs != null && FsDistCm(s.Position) > UhWakeCm(); }   // docs/410 S3: the clouding radius with unloaddesimfarwake
            catch (Exception) { return false; }
        }

        // H1 (CloudedVenues.cs VnInst.RunHook): false = the interaction is not run (far-Sim took the actor). Seen Sims, household
        // Sims, Loaded and Loading lots: true (vanilla / the sliced page-in rules).
        static bool TgTripStart(InteractionInstance ii, Lot lot)
        {
            if (lot == null || !UhOn()) return true;
            Sim a = ii.InstanceActor as Sim;
            if (a == null || !TpGateCore.FarScope(true, UdPlayer(a), a.LotCurrent == lot)) return true;
            int st = TgState(lot);
            if (!TpGateCore.FarState(st)) return true;
            if (!TownieUnseen(a, null)) return true;   // seen at start: never faded, walks vanilla
            st = TgHold(a, lot, "trip " + ii.GetType().Name);
            if (!TpGateCore.TripTake(true, !UdPlayer(a), TownieUnseen(a, null), a.LotCurrent == lot, st)) return true;
            return !TgFarTake(a, lot, lot.EntryPoint(), "trip " + ii.GetType().Name);
        }

        // H2 (VnQueue.InsertHook): the far arm will take this actor at H1, so the queue insert does not page the lot in
        static bool TgFarCandidate(Sim a, Lot lot)
        {
            if (lot == null || a == null || !UhOn() || !TpGateCore.FarScope(true, UdPlayer(a), a.LotCurrent == lot)) return false;
            return TpGateCore.FarState(TgState(lot)) && TownieUnseen(a, null);
        }

        // born scan (UnloadDesim.cs ClearArea): the trip that H2 left queued must not page the lot in before H1 takes the NPC
        // (bp-fargate-open-tpgate 1212: pagein-for why=heading, then npc-refused via=run). H1 pages in itself when the take fails.
        static bool TgTripQueued(Sim s, Lot lot)
        {
            try
            {
                if (!TgFarCandidate(s, lot)) return false;
                InteractionInstance run = s.InteractionQueue.GetCurrentInteraction();   // null until the head interaction reaches H1
                Sims3.Gameplay.Abstracts.GameObject t = run == null ? null : run.Target as Sims3.Gameplay.Abstracts.GameObject;
                return TpGateCore.QueuedTake(TgFarRule(s) == UnloadDesimCore.kTakeOk, t != null && (t == lot || t.LotCurrent == lot));
            }
            catch (Exception) { return false; }
        }

        // DoRoute catch-all (BlockedUse.cs BuRouteHook, after a successful plan, before the walk): a route to a point on a Clouded
        // lot whose interaction did not target the lot. true = taken, the walk does not run.
        static bool TgRouteStart(Sim s, Route r)
        {
            if (s == null || r == null || !UhOn() || !TpGateCore.FarScope(true, UdPlayer(s), false)) return false;
            try
            {
                Lot lot = LotManager.GetLotAtPoint(r.GetDestPoint());
                if (lot == null || lot == s.LotCurrent || TgState(lot) != TpGateCore.kClouded || !TownieUnseen(s, null)) return false;
                return TgFarTake(s, lot, r.GetDestPoint(), "route");
            }
            catch (ResetException) { throw; }
            catch (Exception) { return false; }
        }

        // ---- harness (queue clouded-tpgate-1207): reflect_call Ts3Fixes.Fixes.TeleportGateCheck(op) ----
        // status: counters. teleport: an unseen NPC's teleport toward a Clouded venue goes through the gate (refused or far-taken),
        //   a refused NPC then gets EA's VisitCommunityLot (it walks; H2/H1/H3/H8 page the lot in). trip: the NPC only gets EA's
        //   VisitCommunityLot (far arm takes it at H1). loading: a Clouded lot starts its sliced page-in, the teleport is held until
        //   Loaded, then placed. unloading: a re-cloud starts, the teleport toward the lot mid page-out is held until Clouded.
        //   lot: the last lot's state and whether far-Sim holds the last Sim. result: the last task's answer.
        static string sTgLast = "tpgate: none";
        static Lot sTgLot; static Sim sTgSim;
        public static string TeleportGateCheck(string op)
        {
            int[] c = PatchCounters();
            if (op == "status") return "tpgate: refused=" + c[kTgRefused] + " car=" + c[kTgCarRefused] + " far-take=" + c[kTgFarTake] + " far-declined=" + c[kTgFarDeclined]
                + " backstop=" + c[kTgBackstop] + " held=" + c[kTgHeld] + " ceiling=" + c[kTgCeiling] + " arrive=" + c[kTgArrive] + " far=" + UhOn();
            if (op == "result") return sTgLast;
            if (op == "lot")
            {
                bool held = false;
                try { held = TgFarHeld(sTgSim); } catch (Exception) { }
                return "tpgate: lot=" + TgHex(sTgLot) + " state=" + TpGateCore.Name(TgState(sTgLot)) + " sim=" + (sTgSim != null ? sTgSim.FullName : "none")
                    + " alive=" + (sTgSim != null && !sTgSim.HasBeenDestroyed) + " farheld=" + held;
            }
            if (op == "unloading")
            {
                // re-clouds a loaded, never-born NPC home (RcPickNpc), so it needs no Clouded lot (bp-tpgate-refuse 1207: every born
                // lot was paged in by then); the teleporting NPC must not live on or stand on that home (the re-cloud would take it)
                if (!CbLive()) return "tpgate: REFUSED clouded not live";
                ulong home = RcPickNpc();
                sTgSim = TgPickNpc(home);
                if (sTgSim == null) return TgNoNpc(home);
                string r = RcHarness("recloud-npc");
                if (r == null || r.IndexOf("REFUSED") >= 0) return "tpgate: REFUSED recloud " + r;
                sRcNpcPick = home;   // the op re-clouds the home the teleporting NPC was picked to avoid, on every retry
                sTgLast = "tpgate: unloading pending";
                Simulator.AddObject(new LoopTask(TgUnloadingTask));
                return "tpgate: unloading begun sim=" + sTgSim.FullName;
            }
            if (op == "pick")
            {
                // precondition poll (bp-tpgate-refuse 1208: no NPC was standing unseen 3 s after Play): an eligible NPC now, nothing changed
                Sim p = TgPickNpc(0);
                return p != null ? "tpgate: pick sim=" + p.FullName : TgNoNpc(0);
            }
            if (CbCount() <= 0) return "tpgate: REFUSED no clouded lots";
            sTgSim = TgPickNpc(0);
            if (sTgSim == null) return TgNoNpc(0);
            sTgLot = TgPickClouded();
            if (sTgLot == null) return "tpgate: REFUSED no clouded venue";
            if (op == "trip")
            {
                bool q = sTgSim.InteractionQueue.Add(VisitCommunityLot.Singleton.CreateInstance(sTgLot, sTgSim, new InteractionPriority(InteractionPriorityLevel.High), true, true));
                return "tpgate: trip sim=" + sTgSim.FullName + " lot=" + TgHex(sTgLot) + " queued=" + q + " farpick=" + TgHoldStays(sTgSim);
            }
            if (op == "loading") SpiWantLot(sTgLot.LotId, CloudedSlicedCore.kPrioCamera, CbNowUs(), 0, false, "tpgate harness");
            else if (op != "teleport") return "tpgate: REFUSED unknown op " + op;
            sTgLast = "tpgate: " + op + " pending";
            string arm = op;
            Simulator.AddObject(new LoopTask(delegate { TgTeleportTask(arm); }));
            return "tpgate: " + op + " begun sim=" + sTgSim.FullName + " lot=" + TgHex(sTgLot);
        }

        // passes: (far arm only) far-takeable on a loaded lot, far-takeable anywhere, then any unseen NPC on a loaded lot, anywhere.
        // A far-excluded pick made bp-tpgate-far 1207 hollow (far-declined why=excl). avoid: a lot the NPC must neither live nor stand on.
        static Sim TgPickNpc(ulong avoid)
        {
            for (int pass = UhOn() ? 0 : 2; pass < 4; pass++)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || UdPlayer(s) || !s.SimDescription.TeenOrAbove || !TownieUnseen(s, null)) continue;
                    SimDescription d = s.SimDescription;
                    if (avoid != 0 && ((s.LotCurrent != null && s.LotCurrent.LotId == avoid) || (d.LotHome != null && d.LotHome.LotId == avoid))) continue;
                    if ((pass & 1) == 0 && (s.LotCurrent == null || s.LotCurrent.IsWorldLot || CbIndex(s.LotCurrent.LotId) >= 0)) continue;
                    if (pass < 2 && (TgFarRule(s) != UnloadDesimCore.kTakeOk || !TgHoldStays(s))) continue;   // bp-tpgate-far 1208k: a near pick was rebuilt at once
                    return s;
                }
            return null;
        }

        // why TgPickNpc found nobody: every live Sim counted under its first failing rule (busy = not standing on foot: seated,
        // asleep, in a rabbit hole or a car; seen = standing but near the camera / a viewer)
        static string TgNoNpc(ulong avoid)
        {
            int all = 0, player = 0, young = 0, busy = 0, seen = 0, avoided = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed) continue;
                all++;
                if (UdPlayer(s)) player++;
                else if (!s.SimDescription.TeenOrAbove) young++;
                else if (!TownieUnseen(s, null)) { if (s.Posture != s.Standing) busy++; else seen++; }
                else avoided++;
            }
            return "tpgate: REFUSED no unseen npc sims=" + all + " player=" + player + " young=" + young + " busy=" + busy + " seen=" + seen + " avoided=" + avoided + (avoid != 0 ? " avoid=0x" + avoid.ToString("X16") : "");
        }

        // FX-1 take held (FarTake.cs UhTick far-held): the description kept in sFt4Desc, no live Sim. FarSurface.FarIsSimHeld is
        // farhold's park registry (keyed by ObjectId), never set by a take: bp-tpgate-far 1208 read farheld=False after far-held.
        static bool TgFarHeld(Sim s)
        {
            SimDescription d;
            return s != null && s.SimDescription != null && sFt4Desc.TryGetValue(s.SimDescription.SimDescriptionId, out d) && d != null && d.CreatedSim == null;
        }

        // FxTakeForUnload's rule without its side effects (scope, far exclusions, age / career, seen, near)
        static int TgFarRule(Sim s)
        {
            SimDescription d = s.SimDescription;
            bool other = d != null && !IsPlayerSim(s) && FxDescScope(d) == FarScope.Other;
            return UnloadDesimCore.TakeRule(other, false, other ? FsExcl(s) : 0, Ft4AgeOk(d), d != null && Ft4CareerOk(d), !TownieUnseen(s, null), !UhHoldStays(s));
        }

        static string TgExclName(Sim s)
        {
            int x = FsExcl(s);
            return x >= 0 && x < FarSimModel.kExclName.Length ? FarSimModel.kExclName[x] : "excl " + x;
        }

        static Lot TgPickClouded()
        {
            Lot any = null;
            for (int i = 0; i < CloudedIc.Count(); i++)
            {
                Lot l = LotManager.GetLot(CloudedIc.Id(i));
                if (l == null || TgState(l) != TpGateCore.kClouded) continue;
                GreyedOutTooltipCallback why = null;   // a closed venue refuses the trip (bp-fargate-open-tpgate 1208z: The Grind, 08:11, queued=False)
                if (l.IsCommunityLot && VisitCommunityLot.SharedVisitVenueTests(sTgSim, l, ref why)) return l;
                if (any == null) any = l;
            }
            return any;
        }

        // waits (yielding task) for the lot to start loading, then teleports through the gate; placed only when the gate allows
        static void TgTeleportTask(string arm)
        {
            Sim s = sTgSim; Lot lot = sTgLot;
            Vector3 p = lot.EntryPoint();
            if (arm == "loading")
            {
                long t0 = CbNowUs();
                while (TgState(lot) != TpGateCore.kLoading && CbNowUs() - t0 < 10000000) SaveSleep(0);
                if (TgState(lot) != TpGateCore.kLoading) { sTgLast = "tpgate: loading never seen state=" + TpGateCore.Name(TgState(lot)); return; }
            }
            int before = TgState(lot);
            bool refused = TgRefuse(s, p, arm == "loading" ? "harness loading" : "harness teleport");
            if (!refused) PlaceSim(s, p, s.ForwardVector, "tpgate harness " + arm);
            bool walk = false;
            if (refused && !s.HasBeenDestroyed && !TgFarHeld(s) && PatchCounters()[kTgFarTake] == 0)
                walk = s.InteractionQueue.Add(VisitCommunityLot.Singleton.CreateInstance(lot, s, new InteractionPriority(InteractionPriorityLevel.High), true, true));
            sTgLast = "tpgate: " + arm + " sim=" + s.FullName + " lot=" + TgHex(lot) + " before=" + TpGateCore.Name(before) + " result=" + (refused ? "refused" : "placed")
                + " after=" + TpGateCore.Name(TgState(lot)) + " walk=" + walk;
            TgLog(sTgLast);
        }

        // waits for a re-cloud drop to be in flight, then teleports toward that lot through the gate (held until Clouded)
        static void TgUnloadingTask()
        {
            long t0 = CbNowUs();
            while (sRcSlice == null && sRcJob != null && CbNowUs() - t0 < 30000000) SaveSleep(0);
            RcSlice sl = sRcSlice;
            if (sl == null) { sTgLast = "tpgate: unloading never seen (" + (sRcJobAnswer ?? "no answer") + ")"; TgLog(sTgLast); return; }
            sTgLot = sl.Lot ?? LotManager.GetLot(sl.Id);
            Sim s = sTgSim;
            int before = TgState(sTgLot);
            bool refused = TgRefuse(s, sTgLot.EntryPoint(), "harness unloading");
            if (!refused) PlaceSim(s, sTgLot.EntryPoint(), s.ForwardVector, "tpgate harness unloading");
            sTgLast = "tpgate: unloading sim=" + s.FullName + " lot=" + TgHex(sTgLot) + " before=" + TpGateCore.Name(before) + " result=" + (refused ? "refused" : "placed")
                + " after=" + TpGateCore.Name(TgState(sTgLot));
            TgLog(sTgLast);
        }

        // once a frame (UnloadDesim.cs UdTick): a held far record reaches the clouded lot after its travel time
        static void TgTick()
        {
            if (sTgVisits.Count == 0) return;
            float now = SimClock.ElapsedTime(TimeUnit.Minutes);
            for (int i = sTgVisits.Count - 1; i >= 0; i--)
            {
                TgVisit v = sTgVisits[i];
                if (now < v.Due) continue;
                sTgVisits.RemoveAt(i);
                SimDescription d;
                if (!sFt4Desc.TryGetValue(v.Id, out d) || d == null || d.CreatedSim != null) continue;   // not held, or rebuilt meanwhile
                sFt4Pos[v.Id] = v.Dest;
                PatchCounters()[kTgArrive]++;
                TgLog("clouded-tpgate: far-arrive sim=" + d.FullName + " lot=" + TgHex(v.Lot) + " state=" + TpGateCore.Name(TgState(v.Lot)));
            }
        }
    }
}
