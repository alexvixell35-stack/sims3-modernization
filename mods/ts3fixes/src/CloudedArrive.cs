using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/391 §5 a1 (MP-1 cloudedarrive): Sim.InternalOnSetLotCurrent (H8, CloudedVenues.cs VnSim.SetLotHook) is the arrival
    // guard for every clouded lot state, whatever kCloudedVenues says. Any path that puts a Sim on a lot without EA's route (mod
    // placement: NRaas Instantiation / reset, GoHere's teleport, Routine Machine, EA's own Terrain.Teleport callers) ends here.
    // No switch of its own: it acts only on a lot that is not Loaded, so with cloudedborn off it is a no-op (as the teleport gate).
    // Live state only: a travel / save load places Sims before the live scan runs, and those lots are the load path's (§92).
    // Household / selected / unknown scope (IsPlayerSim): the lot pages in at once, sync. NPC: far-Sim's unload take on the next
    // tick when it is unseen and unloaddesimfar is on (a decline pages in), else page in. Never the de-sim stub (clear area) here.
    // I-721-2 (ledger §721): the page-in is sync. Event 0x11 is fired at the tail of 0xC8AC70 after the object's lot fields are
    // written; 0x78F2B0 calls the script host's invoke slot (+0x134) and returns its value (no queue). The only work after it,
    // 0xC89AB0 on the same object, looks lots up again by id; page-ins create objects, never lots. A far take resets the Sim,
    // so it waits one tick (it would act on the object whose dispatch is still on the stack).
    // Counters [6078-6083]: arrivals on a non-Loaded lot, household page-ins, NPC page-ins, far takes, far declines, deferred page-ins.
    public static partial class Fixes
    {
        const int kCaArrive = 6078, kCaHh = 6079, kCaNpc = 6080, kCaFar = 6081, kCaFarDeclined = 6082, kCaDeferred = 6083;
        const int kCaFarReason = 6;   // FarSurface.TakeForUnload reason: mod placement (1-4 UnloadDesimCore.ReasonCode)
        sealed class CaWait { public Sim S; public Lot L; public int Ticks; public bool Far; }
        static readonly List<CaWait> sCaWaits = new List<CaWait>();
        static int sCaLines;
        static bool sCaIn;   // re-entry: a page-in places objects, never Sims; belt and braces

        static void CaLog(string s) { if (sCaLines++ < 200) { ShortcutLog(s); CbDiag(s); } }

        // the teleport gate's TgState (same terms): a drop in progress, a sliced load (SpiLoading: frozen or in flight), then out
        static int CaState(Lot lot)
        {
            if (lot == null || lot.IsWorldLot || !ShortcutOn("cloudedborn")) return CloudedArriveCore.kLoaded;
            ulong id = lot.LotId;
            return CloudedArriveCore.State(RcSlicing(id) || FpoFrozen(id) || (sRcJob != null && sRcClearLot == id), SpiLoading(id), CbIndex(id) >= 0 || RcIsOut(id));
        }

        static bool CaOut(Lot lot) { return CaState(lot) != CloudedArriveCore.kLoaded; }

        static void CaArrive(Sim sim, Lot lot, string why)
        {
            if (sCaIn || sim == null || lot == null || CbCount() <= 0) return;
            if (!GameStates.IsLiveState || GameStates.IsTravelling) return;
            int st = CaState(lot);
            if (st == CloudedArriveCore.kLoaded) return;
            if (RtOurs(lot.LotId) && !IsPlayerSim(sim) && FpoArriveCancel(lot, sim)) return;   // docs/416 sec. 1: NPC only: the lot stays live, no far take; a household-scope Sim keeps the flush and retry below
            sCaIn = true;
            try
            {
                PatchCounters()[kCaArrive]++;
                if (FpoInF(lot.LotId)) PatchCounters()[kFpo + 25]++;   // S3: a lot in F is Unloading for the arrival (a household Sim ends F through the flush below)
                bool hh = IsPlayerSim(sim);   // unknown scope counts as household
                int act = CloudedArriveCore.Decide(st, hh, !hh && TownieUnseen(sim, null), UhOn());
                long t0 = CbNowUs();
                if (act == CloudedArriveCore.kFarNext) CaQueue(sim, lot, true);
                else
                {
                    PatchCounters()[hh ? kCaHh : kCaNpc]++;
                    if (st == CloudedArriveCore.kUnloading) RcSliceFlushLot(lot, "arrive");   // the drop ends first (as H1/H2)
                    CbFirst(lot, "arrive " + why);   // kActivate: CbFirst activates a Loading lot whole (SpiActivate "sync"; an in-flight one ends in CbPageIn's SpiBeforeSync)
                    if (CaOut(lot)) CaQueue(sim, lot, false);   // a flushed drop settles first: next tick
                }
                CaLog(CloudedArriveCore.Line(st, why, CaName(sim), lot.LotId, hh, act, (CbNowUs() - t0) / 1000.0));
            }
            catch (Exception x) { CaLog("clouded-arrive: threw " + x.GetType().Name + " lot=0x" + lot.LotId.ToString("X16")); }
            finally { sCaIn = false; }
        }

        static string CaName(Sim s) { try { return s.FullName; } catch (Exception) { return "?"; } }

        static void CaQueue(Sim s, Lot l, bool far)
        {
            foreach (CaWait w in sCaWaits) if (w.S == s && w.L == l) return;
            CaWait n = new CaWait(); n.S = s; n.L = l; n.Far = far;
            sCaWaits.Add(n);
        }

        // CbStep, every tick: far takes, then page-ins a flushed drop held back
        static void CaStep()
        {
            for (int i = sCaWaits.Count - 1; i >= 0; i--)
            {
                CaWait w = sCaWaits[i];
                try
                {
                    if (w.Far)
                    {
                        w.Far = false;
                        if (w.S == null || w.S.HasBeenDestroyed || w.S.LotCurrent != w.L || !CaOut(w.L)) { sCaWaits.RemoveAt(i); continue; }
                        int refuse;
                        FarTake t = FarSurface.TakeForUnload(w.S, w.L.LotId, kCaFarReason, out refuse);
                        if (t == FarTake.Taken || t == FarTake.Pending) { PatchCounters()[kCaFar]++; sCaWaits.RemoveAt(i); continue; }
                        PatchCounters()[kCaFarDeclined]++;
                        CaLog("clouded-arrive: far-declined sim=" + CaName(w.S) + " lot=0x" + w.L.LotId.ToString("X16") + " refuse=" + refuse + " action=pagein");
                    }
                    if (!CloudedArriveCore.Retry(w.Ticks++, CaOut(w.L))) { sCaWaits.RemoveAt(i); continue; }
                    if (w.Ticks == 1) PatchCounters()[kCaDeferred]++;
                    if (!CbBackedOff(w.L.LotId)) CbFirst(w.L, "arrive deferred");   // a failed page-in keeps its backoff
                }
                catch (Exception) { sCaWaits.RemoveAt(i); }
            }
        }

        static void CaReset() { sCaWaits.Clear(); sCaIn = false; sCaHhSim = null; sCaHhLot = null; }

        // harness "cloudedborn arrive hh|npc" (docs/391 §6 MP-1): a Sim is stood on a clouded lot with SetPosition (no route, as a mod
        // does); "arrive-poll" reads the result a frame later. hh = the selected Sim; npc = a non-household teen-or-older Sim.
        static bool sCaArm;   // set only around the harness SetPosition: its line reads why=harness
        static Sim sCaTestSim;
        static Lot sCaTestLot;
        static string CaHarness(string op)
        {
            if (op == "arrive-poll")
            {
                if (sCaTestSim == null || sCaTestLot == null) return "cloudedborn: arrive-poll none";
                bool alive = !sCaTestSim.HasBeenDestroyed;
                return "cloudedborn: arrive-poll lot=0x" + sCaTestLot.LotId.ToString("X16") + " state=" + CloudedArriveCore.StateName(CaState(sCaTestLot))
                    + " sim-on-lot=" + (alive && sCaTestSim.LotCurrent == sCaTestLot) + " sim-alive=" + alive + " arrivals=" + PatchCounters()[kCaArrive]
                    + " hh=" + PatchCounters()[kCaHh] + " npc=" + PatchCounters()[kCaNpc] + " far=" + PatchCounters()[kCaFar]
                    + " declined=" + PatchCounters()[kCaFarDeclined] + " deferred=" + PatchCounters()[kCaDeferred];
            }
            bool hh = op == "arrive hh";
            if (CbCount() <= 0) return "cloudedborn: arrive no born lots";
            Sim who = null;
            if (hh) who = PlumbBob.SelectedActor;
            else
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && !UdPlayer(s) && s.SimDescription.TeenOrAbove && s.Parent == null) { who = s; break; }
            if (who == null) return "cloudedborn: arrive no sim";
            Lot lot = CaPickLot(who);
            if (lot == null) return "cloudedborn: arrive no clouded lot";
            Vector3 p = lot.GetRandomPosition(true, true, TerrainType.LotTerrain | TerrainType.LotFloor);
            if (p == Vector3.Invalid) return "cloudedborn: arrive no position";
            sCaTestSim = who; sCaTestLot = lot;
            if (who.InteractionQueue != null) who.InteractionQueue.CancelAllInteractions();
            int st = CaState(lot);
            sCaArm = true;
            try { who.SetPosition(p); } finally { sCaArm = false; }
            return "cloudedborn: arrive who=" + (hh ? "household" : "npc") + " lot=0x" + lot.LotId.ToString("X16") + " state-before=" + CloudedArriveCore.StateName(st)
                + " state-after=" + CloudedArriveCore.StateName(CaState(lot)) + " on-lot=" + (who.LotCurrent == lot);
        }

        // an NPC home first (docs/391: the mod placement case), else any clouded lot; never the Sim's own lot
        static Lot CaPickLot(Sim who)
        {
            Lot any = null;
            for (int i = 0; i < CloudedIc.Count(); i++)
            {
                Lot l = LotManager.GetLot(CloudedIc.Id(i));
                if (l == null || l.IsWorldLot || l == who.LotCurrent || !CaOut(l)) continue;
                if (l.IsResidentialLot && l.Household != null) return l;
                if (any == null) any = l;
            }
            return any;
        }

        // harness "cloudedborn hhdest" (docs/391 §6 MP-2): with the venue lever off, the selected Sim gets EA's VisitLot to a clouded
        // NPC home; the queue insert (H2) pages it in before EA's test runs. A re-clouded lot reads Loaded only after RcFinish (the
        // check after script init, a frame later), so state-after is read by "hhdest-poll", which also runs EA's test again on the
        // whole lot: the vanilla answer. PASS = the answer at the insert equals it (bp-clouded-arrive cost1208: queued=False, cause
        // not in the log, so both answers are printed with EA's result code and tooltip).
        static Sim sCaHhSim;
        static Lot sCaHhLot;
        static string sCaHhTest;
        static string CaHhDestCheck()
        {
            if (CbCount() <= 0) return "cloudedborn: hhdest no born lots";
            Sim who = PlumbBob.SelectedActor;
            if (who == null) return "cloudedborn: hhdest no sim";
            Lot lot = CaPickLot(who);
            if (lot == null) return "cloudedborn: hhdest no clouded lot";
            int st = CaState(lot);
            InteractionInstance ii = VisitLot.Singleton.CreateInstance(lot, who, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            bool queued = who.InteractionQueue.Add(ii);
            sCaHhSim = who; sCaHhLot = lot; sCaHhTest = queued ? "Pass" : CaVisitTest(ii);
            bool door; try { door = lot.FindFrontDoor() != null; } catch (Exception) { door = false; }
            return "cloudedborn: hhdest lever=" + VnOn() + " lot=0x" + lot.LotId.ToString("X16") + " residential=" + lot.IsResidentialLot + " state-before=" + CloudedArriveCore.StateName(st)
                + " queued=" + queued + " state-after=" + CloudedArriveCore.StateName(CaState(lot)) + " door=" + door + " hhdest=" + PatchCounters()[kVnHhDest]
                + " test=" + sCaHhTest + CaVisitFacts(who, lot);
        }

        // "hhdest-poll": once the lot reads Loaded, EA's VisitLot test on the whole lot (a fresh instance, not queued) against the insert's
        static string CaHhDestPoll()
        {
            if (sCaHhSim == null || sCaHhLot == null) return "cloudedborn: hhdest-poll none";
            int st = CaState(sCaHhLot);
            string now = "-";
            if (st == CloudedArriveCore.kLoaded && !sCaHhSim.HasBeenDestroyed)
                now = CaVisitTest(VisitLot.Singleton.CreateInstance(sCaHhLot, sCaHhSim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));
            return "cloudedborn: hhdest-poll lot=0x" + sCaHhLot.LotId.ToString("X16") + " state=" + CloudedArriveCore.StateName(st) + " test-insert=" + sCaHhTest
                + " test-now=" + now + " match=" + (now == sCaHhTest) + CaVisitFacts(sCaHhSim, sCaHhLot);
        }

        // EA's own test result code and, on a fail, its greyed-out tooltip (the reason CommonVisitTest gives); no spaces in the words
        static string CaVisitTest(InteractionInstance ii)
        {
            try
            {
                InteractionInstanceParameters p = ii.GetInteractionParameters();
                GreyedOutTooltipCallback tip = null;
                InteractionTestResult r = ii.InteractionDefinition.Test(ref p, ref tip);
                if (r == InteractionTestResult.Pass) return "Pass";
                string t = "-";
                try { if (tip != null) t = (tip() ?? "-").Replace(' ', '_'); } catch (Exception) { t = "tip-threw"; }
                return r + "/" + t;
            }
            catch (Exception x) { return "threw-" + x.GetType().Name; }
        }

        // the facts CommonVisitTest reads (Lot.cs): celebrity lot, callbox, household, Sims on the lot, greeted
        static string CaVisitFacts(Sim who, Lot lot)
        {
            try
            {
                return " celeb=" + lot.IsCelebrityLot + " callbox=" + (lot.FindCallbox() != null) + " household=" + (lot.Household != null)
                    + " sims=" + lot.GetSimsCount() + " greeted=" + who.IsGreetedOnLot(lot);
            }
            catch (Exception x) { return " facts-threw=" + x.GetType().Name; }
        }
    }
}
