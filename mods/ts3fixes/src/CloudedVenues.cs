using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/370 §43 lever 1: tagged purchasable venues (not resorts) may be born; they page in before EA reads their objects.
    // Switch kCloudedVenues (default off) on top of cloudedborn. The mark lifts rule 14 through CloudedCore.Decide(f, vacant,
    // venues); rabbit holes, role givers, untagged lots (§43.4), resorts keep their pins and rules.
    // Destination page-in, synchronous, before the original body (a born lot not listed = no-op):
    //   H1 every run, queued or not (covers VisitCommunityLot / GoToLot), on two small methods that InteractionInstance
    //      .RunInteractionWithoutCleanup calls before Run and that cannot yield, so no frame of ours is on a saved stack
    //      (docs/1016): InteractionQueue.PushRunningInteraction (its one caller; not called for immediate interactions) and
    //      InteractionInstance.get_StandardEntryCalled (its first call; used for immediate interactions only). Not on
    //      StartInteraction: LeaveConversation in it can yield. Installed only with kCloudedVenues on (ApplyVnInst, from ApplyTuned)
    //      R12 (CloudedVenueGate.cs): H1 also ends a freeze or re-cloud slice of the lot (VgRun) and never refuses; an NPC is
    //      refused at H2 or at InteractionQueue.RunTest (VnTestGate), before Run. This answers the open design question of the
    //      clouding-1216-main merge (its run gate VnRunGate on the yielding RunInteractionWithoutCleanup, a frame a saved stack
    //      can hold): VnRunGate stays as the fallback, installed only with kCloudedVenueRunGate (default false; ApplyVenueGateTuned)
    //   H2 InteractionQueue.InsertInteraction (the one private insert every Add / AddNext / PushAsContinuation /
    //      ForceSituationSpecificInteraction (H7) ends in: early page-in while the Sim is still on its way)
    //   H5 Service.CreateSituation, H6 ServiceSituation.DoRouteToLot (service Sims, may teleport onto the lot)
    //   H8 Sim.InternalOnSetLotCurrent: backstop; a hit = a path the others missed (logged "venue-missed")
    //   H9 RealEstateModel.GetPropertiesForSale (prices read the contents), H10 Gig.PrepareVenueForShow (show floor objects)
    // Household / selected / unknown Sims: nothing here changes a Sim; a page-in only brings the vanilla objects back.
    public static partial class Fixes
    {
        // the other hooks are always swapped (as ApplyCloudedBorn); the static tunable first keeps H1/H2 at one field read when off
        static bool VnOn() { return Instantiator.kCloudedVenues && ShortcutOn("cloudedborn"); }
        static int sVnMissed;

        // the lot an interaction target stands for: the lot itself, or the lot an object sits on
        static Lot VnLotOf(IGameObject t)
        {
            Lot l = t as Lot;
            if (l != null) return l;
            GameObject g = t as GameObject;
            return g != null ? g.LotCurrent : null;
        }

        // page a born lot in before EA reads it; one CbIndex lookup, early out with no born lots
        static void VnDest(Lot lot, string why) { VnDest(lot, why, null); }

        // >>> docs/391 MP-2 cloudedhhdest: H1/H2 pass the actor; a household / selected / unknown-scope actor's destination pages in
        // with the venue lever off too (GoHere's vampire teleport and caregiver drop read the front door). NPCs keep the lever.
        const int kVnHhDest = 6084;   // household destination page-ins without the lever
        static void VnDest(Lot lot, string why, Sim actor)
        {
            if (!VnDestPass(lot, actor, why, null, null)) return;
            CbFirst(lot, "venue " + why);
        }
        // shared checks of VnDest / VnDestOf; the hhdest reason (why, or pre + class name) is built only on that rare line
        static bool VnDestPass(Lot lot, Sim actor, string why, string pre, object inst)
        {
            if (lot == null || CbCount() <= 0) return false;
            bool on = VnOn(), hasActor = actor != null, cb = on || ShortcutOn("cloudedborn");
            bool born = (on || hasActor && cb) && CbIndex(lot.LotId) >= 0;   // lookups only past the lever gate (docs/389 S1a cost)
            // docs/384 P3 (SpiOwnsDest): queued with its ETA; the run waits for it (household) or is refused (NPC). IsPlayerSim: unknown scope counts as household
            int act = CloudedVenuesCore.Dest(on, hasActor, cb, born, born && CbBackedOff(lot.LotId), born && SpiOwnsDest(lot), !on && born && hasActor && IsPlayerSim(actor));
            if (act == CloudedVenuesCore.kSkip) return false;
            if (act == CloudedVenuesCore.kHhPageIn)
            {
                PatchCounters()[kVnHhDest]++;
                // one format string: the queue dry-run reads it whole (a + chain with runtime words cannot be checked)
                CaLog(string.Format("clouded-arrive: hhdest why={0} sim={1} lot=0x{2:X16} scope=household action=pagein", why ?? pre + inst.GetType().Name, CaName(actor), lot.LotId));
            }
            return true;
        }
        // <<< docs/391 MP-2

        // same checks as VnDest; the "<pre><class name>" reason is built only past them (docs/389 S1a: 0 allocs on the common path)
        static void VnDestOf(Lot lot, string pre, object inst) { VnDestOf(lot, pre, inst, null); }
        static void VnDestOf(Lot lot, string pre, object inst, Sim actor)
        {
            if (!VnDestPass(lot, actor, null, pre, inst)) return;
            CbFirst(lot, "venue " + pre + inst.GetType().Name);
        }

        // docs/389 R2: one summary line per 60 s (hook calls, LotCurrent reads), at most 200 per session
        static int sVnCostN, sVnCostReads, sVnCostNext, sVnCostLines;
        static void VnCost(int reads)
        {
            sVnCostN++; sVnCostReads += reads;
            int now = System.Environment.TickCount;
            if (sVnCostNext == 0) { sVnCostNext = now + 60000; return; }
            if (now - sVnCostNext < 0) return;
            sVnCostNext = now + 60000;
            if (sVnCostLines++ < 200) CbDiag("clouded: cost venue-hooks lot=0x0 n=" + sVnCostN + " cmp=0 icalls=0 reads=" + sVnCostReads + " us=0");
            sVnCostN = 0; sVnCostReads = 0;
        }

        static PropertyInfo sVnGigLot;

        // harness "cloudedborn venuenpc|venuehh": a non-household NPC (or the selected Sim, the player's own click) gets EA's
        // VisitCommunityLot to a born community lot; the queue insert (H2) must page it in before Add returns
        static string VnVisitCheck(bool household)
        {
            if (!VnOn() || CbCount() <= 0) return "cloudedborn: venuevisit off";
            Lot lot = null;
            for (int i = 0; i < CloudedIc.Count() && lot == null; i++)
            {
                Lot l = LotManager.GetLot(CloudedIc.Id(i));
                if (l != null && l.IsCommunityLot && CbIndex(l.LotId) >= 0) lot = l;
            }
            if (lot == null) return "cloudedborn: venuevisit no born venue";
            Sim who = null;
            if (household) who = Sims3.Gameplay.Core.PlumbBob.SelectedActor;
            else
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                    if (s != null && !s.HasBeenDestroyed && !UdPlayer(s) && s.SimDescription.TeenOrAbove && s.LotCurrent != lot) { who = s; break; }
            if (who == null) return "cloudedborn: venuevisit no sim";
            InteractionInstance ii = VisitCommunityLot.Singleton.CreateInstance(lot, who, new InteractionPriority(household ? InteractionPriorityLevel.UserDirected : InteractionPriorityLevel.High), !household, true);
            bool queued = who.InteractionQueue.Add(ii);
            return "cloudedborn: venuevisit who=" + (household ? "household" : "npc") + " lot=0x" + lot.LotId.ToString("X16") + " queued=" + queued + " listed-after=" + (CbIndex(lot.LotId) >= 0);
        }

        // harness "cloudedborn venuetele" (docs/370 sec. 43.1 H8): an unseen non-household NPC (never household / selected /
        // unknown scope: UdPlayer) is stood on a born community venue with SetPosition, bypassing H1/H2/H5/H6; H8
        // (Sim.InternalOnSetLotCurrent) must log venue-missed and page the lot in. "venuetele-poll" reads the result (the lot
        // change may land a frame later).
        static bool sVnTeleArm; // set only around the harness SetPosition: its H8 log reads venue-missed-tele, so the natural-flow forbid on venue-missed stays
        static Sim sVnTeleSim;
        static int sVnPollLines;
        static Lot sVnTeleLot;
        static string VnTeleCheck(bool poll)
        {
            if (poll)
            {
                if (sVnTeleSim == null || sVnTeleLot == null) return "cloudedborn: venuetele-poll none";
                bool alive = !sVnTeleSim.HasBeenDestroyed;
                string r = "cloudedborn: venuetele-poll lot=0x" + sVnTeleLot.LotId.ToString("X16") + " listed-after=" + (CbIndex(sVnTeleLot.LotId) >= 0)
                    + " sim-on-lot=" + (alive && sVnTeleSim.LotCurrent == sVnTeleLot) + " sim-alive=" + alive + " missed=" + sVnMissed;
                if (sVnPollLines++ < 20) CbDiag(r);   // the queue's log require reads it (the step answer is not in ts3native.log)
                return r;
            }
            if (!VnOn() || CbCount() <= 0) return "cloudedborn: venuetele off";
            Lot lot = null;
            for (int i = 0; i < CloudedIc.Count() && lot == null; i++)
            {
                Lot l = LotManager.GetLot(CloudedIc.Id(i));
                if (l != null && l.IsCommunityLot && CbIndex(l.LotId) >= 0) lot = l;
            }
            if (lot == null) return "cloudedborn: venuetele no born venue";
            Sim who = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && !UdPlayer(s) && s.SimDescription.TeenOrAbove && s.LotCurrent != lot) { who = s; break; }
            if (who == null) return "cloudedborn: venuetele no sim";
            Vector3 p = lot.GetRandomPosition(true, true, TerrainType.LotTerrain | TerrainType.LotFloor);
            if (p == Vector3.Invalid) return "cloudedborn: venuetele no position";
            sVnTeleSim = who; sVnTeleLot = lot;
            who.InteractionQueue.CancelAllInteractions();
            sVnTeleArm = true;
            try { who.SetPosition(p); } finally { sVnTeleArm = false; }
            return "cloudedborn: venuetele who=npc lot=0x" + lot.LotId.ToString("X16") + " listed-after=" + (CbIndex(lot.LotId) >= 0);
        }

        static void ApplyCloudedVenues()
        {
            // docs/1016: saves by v0.3.4 and older hold a stub frame with this method's checksum; savedstacks resumes it here
            MethodBase ran = typeof(InteractionInstance).GetMethod("RunInteractionWithoutCleanup", Type.EmptyTypes);
            if (ran != null) sStubs.Add(ran); else AppliedLog().Add("savedstacks: InteractionInstance.RunInteractionWithoutCleanup not found, old frames reset");
            VnOldFrame(typeof(InteractionQueue), "InsertInteraction");
            VnOldFrame(typeof(Service), "CreateSituation");
            VnOldFrame(typeof(ServiceSituation), "DoRouteToLot");
            VnOldFrame(typeof(Sim), "InternalOnSetLotCurrent");
            VnOldFrame(typeof(Sims3.Gameplay.UI.RealEstateModel), "GetPropertiesForSale");
            VnOldFrame(typeof(Gig), "PrepareVenueForShow");
        }

        // Releases up to v0.3.4 always had H2-H9 in, and these game methods can sleep: a save can hold our hook's frame and EA's
        // below it. Not installed, the hook's frame is found by its checksum (SsRemap reads our whole assembly); EA's needs this.
        // The class names, method names and bodies of these hooks stay, or those frames are lost.
        // shortcut: a frame that slept inside the hook's own page-in (kCloudedVenues on at the save, off now) goes on in the empty
        // stub, so that one game call is skipped; give the stubs a forwarding body if a build ever ships the switch on
        static void VnOldFrame(Type owner, string method)
        {
            int n = 0;
            foreach (MethodInfo m in owner.GetMethods(kSsAll)) if (m.Name == method) { sStubs.Add(m); n++; }
            if (n != 1) AppliedLog().Add("savedstacks: " + owner.Name + "." + method + ": " + n + " methods, want 1");
        }

        static bool sCaGuardOk;   // the arrival guard went in (RtHomesOn)
        // H8 goes in with venues or NPC homes: its cloudedarrive guard (CloudedArrive.cs) covers every clouded lot
        static void ApplyArrivalGuard()
        {
            if (!Instantiator.kCloudedVenues && !ShortcutOn("cloudedrecloudhomes")) return;
            sCaGuardOk = Patch(typeof(Sim), "InternalOnSetLotCurrent", new Type[] { typeof(Lot) }, typeof(VnSim), "SetLotHook", "SetLotOrig");
        }

        // All venue hooks; from ApplyTuned, so the package tuning is read: switch off = not installed, so no save names them
        static void ApplyVnInst()
        {
            if (!Instantiator.kCloudedVenues) return;
            TunedLog("kCloudedVenues", Patch(typeof(InteractionQueue), "PushRunningInteraction", new Type[] { typeof(InteractionInstance) }, typeof(VnRun), "RunningHook", "RunningOrig"), "InteractionQueue.PushRunningInteraction");
            TunedLog("kCloudedVenues", Patch(typeof(InteractionInstance), "get_StandardEntryCalled", Type.EmptyTypes, typeof(VnImmediate), "EnteredHook", "EnteredOrig"), "InteractionInstance.get_StandardEntryCalled");
            // R12 (docs/370 sec. 237, PROPOSED): the refusal of a run moved to the test stage (VnTestGate, CloudedVenueGate.cs); the run
            // gate VnRunGate on RunInteractionWithoutCleanup is the fallback, only with kCloudedVenueRunGate (ApplyVenueGateTuned)
            sVnGigLot = typeof(Gig).GetProperty("Lot", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            TunedLog("kCloudedVenues", Patch(typeof(InteractionQueue), "InsertInteraction", new Type[] { typeof(InteractionInstance), typeof(int) }, typeof(VnQueue), "InsertHook", "InsertOrig"), "InteractionQueue.InsertInteraction");
            TunedLog("kCloudedVenues", Patch(typeof(Service), "CreateSituation", new Type[] { typeof(Lot), typeof(Sim), typeof(int), typeof(ObjectGuid) }, typeof(VnService), "CreateHook", "CreateOrig"), "Service.CreateSituation");
            TunedLog("kCloudedVenues", Patch(typeof(ServiceSituation), "DoRouteToLot", null, typeof(VnServiceSit), "RouteHook", "RouteOrig"), "ServiceSituation.DoRouteToLot");
            TunedLog("kCloudedVenues", Patch(typeof(Sims3.Gameplay.UI.RealEstateModel), "GetPropertiesForSale", null, typeof(VnRealEstate), "ForSaleHook", "ForSaleOrig"), "RealEstateModel.GetPropertiesForSale");
            TunedLog("kCloudedVenues", Patch(typeof(Gig), "PrepareVenueForShow", null, typeof(VnGig), "ShowHook", "ShowOrig"), "Gig.PrepareVenueForShow");
        }

        public class VnRun
        {
            public void RunningHook(InteractionInstance ii)
            {
                try { if (ii != null) VgRun(ii); } catch (Exception) { }   // R12: page-in and flush, never a refusal (CloudedVenueGate.cs)
                RunningOrig(ii);
            }
            public void RunningOrig(InteractionInstance ii) { } // receives InteractionQueue.PushRunningInteraction(ii)
        }

        // shortcut: the getter is also read by Cleanup, so an immediate interaction dropped before it ran pages its lot in too
        // (harmless, the lot is only born again later); upgrade if "venue run" lines show up for interactions that never ran
        public class VnImmediate
        {
            public bool EnteredHook()
            {
                bool entered = EnteredOrig();
                try { InteractionInstance ii = (InteractionInstance)(object)this; if (!entered && ii is IImmediateInteraction && !OnWorker()) VgRun(ii); } catch (Exception) { }
                return entered;
            }
            public bool EnteredOrig() { return false; } // receives InteractionInstance.get_StandardEntryCalled()
        }

        // docs/370 §131 H3 (kCloudedVenueRouteHook, default off; RUN FIRST gate: build kept off until the lever1 run counts an H8
        // venue-missed hit): every plan to a lot ends in Lot.PlanToLot(Route) or Lot.PlanToLotEx(Route) [verified, 21 caller files,
        // RoutingComponent.RouteToLot and the static Lot.PlanToLot(ulong, Route) included], so a born venue pages in before the plan
        // reads its entry points. LotManager.GetFarthestLot(Lot, Sim, bool) plans to every lot only to test reachability: inside it
        // nothing pages in (a born lot keeps its Lot object and entry points) [inferred: the plan result equals vanilla]. Household /
        // selected / unknown Sims: a page-in only brings the vanilla objects back; nothing changes a Sim. Counters [6032] page-ins
        // asked by a plan, [6033] plans inside the reachability scan (no page-in).
        static bool tVnScan;   // plain static: [ThreadStatic] crashes EA's Mono (docs/191); planning runs on the sim thread
        // Fixes.ApplyTuned, default off: no hook at all. Until 2026-12-08 this sat in ApplyCloudedVenues (Apply), where the
        // tuning read its C# default false, so it never went in (tools/apply-tuning-gate.ts).
        static void ApplyCloudedVenueRouteTuned()
        {
            if (!Instantiator.kCloudedVenueRouteHook) return;
            bool ok = Patch(typeof(Lot), "PlanToLot", new Type[] { typeof(Route) }, typeof(VnLotRoute), "PlanHook", "PlanOrig");
            ok &= Patch(typeof(Lot), "PlanToLotEx", new Type[] { typeof(Route) }, typeof(VnLotRoute), "PlanExHook", "PlanExOrig");
            ok &= Patch(typeof(LotManager), "GetFarthestLot", new Type[] { typeof(Lot), typeof(Sim), typeof(bool) }, typeof(VnScan), "FarHook", "FarOrig");
            TunedLog("kCloudedVenueRouteHook", ok, "Lot.PlanToLot / PlanToLotEx / LotManager.GetFarthestLot");
        }
        static void VnRoute(Lot lot)
        {
            if (lot == null || !VnOn() || CbCount() <= 0 || CbIndex(lot.LotId) < 0) return;
            if (tVnScan) { PatchCounters()[6033]++; return; }
            PatchCounters()[6032]++;
            VnDest(lot, "route");
        }
        public class VnLotRoute
        {
            public RoutePlanResult PlanHook(Route route) { try { VnRoute((Lot)(object)this); } catch (Exception) { } return PlanOrig(route); }
            public RoutePlanResult PlanOrig(Route route) { return default(RoutePlanResult); } // receives Lot.PlanToLot(Route)
            public RoutePlanResult PlanExHook(Route route) { try { VnRoute((Lot)(object)this); } catch (Exception) { } return PlanExOrig(route); }
            public RoutePlanResult PlanExOrig(Route route) { return default(RoutePlanResult); } // receives Lot.PlanToLotEx(Route)
        }
        public static class VnScan
        {
            public static Lot FarHook(Lot inputLot, Sim actor, bool bSimCanRoute)
            {
                bool was = tVnScan; tVnScan = true;
                try { return FarOrig(inputLot, actor, bSimCanRoute); } finally { tVnScan = was; }
            }
            public static Lot FarOrig(Lot inputLot, Sim actor, bool bSimCanRoute) { return null; } // receives LotManager.GetFarthestLot
            // FarHook's body under the game's name: a save keeps a sleeping hook as (hook class, game method), and SsRemap refuses
            // this sum. Never installed; keep equal to FarHook (tools/selftest/oldframes).
            public static Lot GetFarthestLot(Lot inputLot, Sim actor, bool bSimCanRoute)
            {
                bool was = tVnScan; tVnScan = true;
                try { return FarOrig(inputLot, actor, bSimCanRoute); } finally { tVnScan = was; }
            }
        }

        // docs/1016: landing place for saves by v0.3.4 and older, never installed. Their hook frame is named VnInst +
        // RunInteractionWithoutCleanup and checked by IL opcodes: class name, method name and body must never change.
        // RunHook and RunOrig: the old source names, kept for saves that name them; RunHook only forwards, because savedstacks
        // refuses a checksum two methods share.
        public class VnInst
        {
            public bool RunInteractionWithoutCleanup()
            {
                try { InteractionInstance ii = (InteractionInstance)(object)this; VnDest(VnLotOf(ii.Target), "run " + ii.GetType().Name); } catch (Exception) { }
                return RunOrig();
            }
            public bool RunHook() { return RunInteractionWithoutCleanup(); }
            public bool RunOrig() { return ((InteractionInstance)(object)this).RunInteractionWithoutCleanup(); }
        }

        // the clouding line's run gate (frozen page-out, trips, sliced page-in, far arm): it can refuse a run, so it stays on
        // RunInteractionWithoutCleanup (a yielding frame, docs/1016) and is not the v0.3.4 landing place above; merge clouding-1216-main.
        // R12: fallback only, installed by ApplyVenueGateTuned with kCloudedVenueRunGate (default false); body unchanged
        public class VnRunGate
        {
            public bool RunHook()
            {
                try { InteractionInstance ii = (InteractionInstance)(object)this; Lot vl = VnLotOf(ii.Target); VnCost(1); if (FpoGate(vl, ii.InstanceActor as Sim, ii, true)) return false; FpoDirtyRun(vl, ii.InstanceActor as Sim); RcSliceFlushLot(vl, "run"); if (!TgTripStart(ii, vl)) return false; if (!SpiRunHook(ii, vl)) return false; VnDestOf(vl, "run ", ii, ii.InstanceActor); } catch (Exception) { }
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives InteractionInstance.RunInteractionWithoutCleanup()
        }

        public class VnQueue
        {
            public bool InsertHook(InteractionInstance entry, int index)
            {
                try { if (entry != null) { Lot vl = VnLotOf(entry.Target); VnCost(1); if (VgInsert(entry, vl)) return false; RcSliceFlushLot(vl, "queue"); SpiQueueWant(entry, vl); if (!TgFarCandidate(entry.InstanceActor as Sim, vl)) VnDestOf(vl, "queue ", entry, entry.InstanceActor); } } catch (Exception) { }   // docs/370 §136: the far arm takes it at H1
                return InsertOrig(entry, index);
            }
            public bool InsertOrig(InteractionInstance entry, int index) { return false; } // receives InteractionQueue.InsertInteraction
        }

        public class VnService
        {
            public ServiceSituation CreateHook(Lot assignedLot, Sim createdSim, int cost, ObjectGuid requestingSim)
            {
                try { VnDestOf(assignedLot, "service ", this); } catch (Exception) { }
                return CreateOrig(assignedLot, createdSim, cost, requestingSim);
            }
            public ServiceSituation CreateOrig(Lot assignedLot, Sim createdSim, int cost, ObjectGuid requestingSim) { return null; } // receives Service.CreateSituation
        }

        public class VnServiceSit
        {
            public void RouteHook(Callback a, Callback b, Callback c, float routeTime)
            {
                try { VnDest(((Situation)(object)this).Lot, "service route"); } catch (Exception) { }
                RouteOrig(a, b, c, routeTime);
            }
            public void RouteOrig(Callback a, Callback b, Callback c, float routeTime) { } // receives ServiceSituation.DoRouteToLot
        }

        public class VnSim
        {
            public void SetLotHook(Lot lot)
            {
                // docs/370 §203: this runs inside EA's native lot-membership event (World event 0x11, fired from the object transform
                // update mid-animation / mid-SetPosition); a native page-in or slice flush there re-enters EA's lot load under live native
                // frames (EA 1.69 crash fix2l 12-10). Natural arrivals are handled at the next CbStep; harness arms keep the old order.
                bool defer = CloudedVenuesCore.ArrivalDefers(Instantiator.kCloudedArrivalDefer, sVnTeleArm || sCaArm);
                try
                {
                    if (lot != null && VnOn() && CbCount() > 0 && CbIndex(lot.LotId) >= 0)
                    {
                        // "-load": a Sim placed while the world loads (before EA's world start, docs/370 §146: residents on their born
                        // homes, a load path no H1-H6 hook can see); the natural-flow forbid stays on play-time misses only
                        if (sVnMissed++ < 50) CbDiag("cloudedborn: venue-missed" + (sVnTeleArm ? "-tele" : !sCbWorldStarted ? "-load" : "") + " lot=0x" + lot.LotId.ToString("X16") + " sim=" + ((Sim)(object)this).FullName + (defer ? " deferred" : ""));
                        if (!defer) VnDest(lot, "arrival");
                    }
                }
                catch (Exception) { }
                try { FpoDirtyArrive((Sim)(object)this, lot); } catch (Exception) { }   // docs/399 S5
                if (defer) VnArrivalQueue((Sim)(object)this, lot);
                else try { CaArrive((Sim)(object)this, lot, sVnTeleArm || sCaArm ? "harness" : "arrival"); } catch (Exception) { }   // docs/391 MP-1 cloudedarrive: every clouded state, lever or not
                SetLotOrig(lot);
            }

            // Released v0.3.6 body, kept for saved frames (docs/1021). Do not change.
            public void SetLotHook_v036(Lot lot)
            {
                try
                {
                    if (lot != null && VnOn() && CbCount() > 0 && CbIndex(lot.LotId) >= 0)
                    {
                        if (sVnMissed++ < 50) CbDiag("cloudedborn: venue-missed lot=0x" + lot.LotId.ToString("X16") + " sim=" + ((Sim)(object)this).FullName);
                        VnDest(lot, "arrival");
                    }
                }
                catch (Exception) { }
                SetLotOrig(lot);
            }
            public void SetLotOrig(Lot lot) { } // receives Sim.InternalOnSetLotCurrent(Lot)
        }

        // >>> docs/370 §203 cloudedarrivaldefer: H8 arrivals (venue backstop + cloudedarrive) queued in the native event, run at CbStep
        const int kVnArrDeferred = 6172, kVnArrRun = 6173;
        const int kVnArrMax = 256;   // a burst past it (mass placement) keeps the oldest; the CbScan must-load and H1 / H2 still page those lots in
        static readonly List<KeyValuePair<Sim, Lot>> sVnArrivals = new List<KeyValuePair<Sim, Lot>>();
        static void VnArrivalQueue(Sim s, Lot lot)
        {
            if (lot == null || CbCount() <= 0 || sVnArrivals.Count >= kVnArrMax) return;   // no clouded lot: nothing to page in, nothing queued
            sVnArrivals.Add(new KeyValuePair<Sim, Lot>(s, lot));
            PatchCounters()[kVnArrDeferred]++;
        }
        // CbStep, every tick before CaStep: the same work the hook did in place, in queue order, on our task's stack
        static void VnArrivalStep()
        {
            if (sVnArrivals.Count == 0) return;
            KeyValuePair<Sim, Lot>[] q = sVnArrivals.ToArray();
            sVnArrivals.Clear();
            foreach (KeyValuePair<Sim, Lot> a in q)
            {
                Sim s = a.Key; Lot lot = a.Value;
                PatchCounters()[kVnArrRun]++;
                try { if (VnOn() && CbCount() > 0 && CbIndex(lot.LotId) >= 0) VnDest(lot, "arrival"); } catch (Exception) { }
                // the arrival still holds only while the Sim stands on that lot (it may have walked on or gone since the event)
                try { if (CloudedVenuesCore.ArrivalHolds(s != null && !s.HasBeenDestroyed, s != null && s.LotCurrent == lot)) CaArrive(s, lot, "arrival"); } catch (Exception) { }
            }
        }
        // <<< docs/370 §203

        // >>> docs/405 §3 kCloudedNativeEventDefer: one gate for every hook that can run heavy lot work inside EA's native lot / object
        // event (LotManager.OnWorldEvent: 0x11 lot update, pending destruction, lot added / removed). The audit's crash-class callers
        // (GoHomeHook, LeaveHook, WorklotHook, LocHook; rare: CleanupHook) all end in CbPageIn, which asks here first. Depth is a plain
        // static (no [ThreadStatic], docs/191); the swap lowers it in finally. Household / selected / unknown-scope Sims: the page-in
        // is not refused, it lands at the next CbStep (one frame); the readers get their existing not-in-yet answer for that call.
        const int kNevDeferred = 6176, kNevRun = 6177, kNevExtended = 6206;
        static readonly CloudedVenuesCore.NativeEvDepth sCbNativeEv = new CloudedVenuesCore.NativeEvDepth();
        static readonly Dictionary<ulong, bool> sNevPaged = new Dictionary<ulong, bool>();      // lots whose page-in waits in sCbAfterFlush because of the gate
        static readonly List<KeyValuePair<ulong, string>> sNevFlush = new List<KeyValuePair<ulong, string>>();   // RcSliceFlushLot asks, by lot
        const int kNevMax = 256;
        static int sNevLines;
        static bool NevDefers() { return CloudedVenuesCore.NativeEventDefers(Instantiator.kCloudedNativeEventDefer, sVnTeleArm || sCaArm, sCbNativeEv.Depth); }
        // docs/405 §6 / §7: the depth is raised at the shared dispatchers native code calls, so every subscriber is covered (PlumbBob,
        // PaperBoy and mods on 0x13 too). Native reaches the World statics by name (World_RegisterCallbackMethodImpl stores type +
        // method strings; host slot +0x138 0xD7D2F0 resolves them to the MonoMethod via 0xD7C660 and calls mono_runtime_invoke
        // 0xEA1090) and the route / SACS handlers through managed delegates on the same MonoMethod: Patch rewrites that MonoMethod
        // in place before its first call, so both paths run the hook [verified disassembly, docs/405 §7]. A target already compiled
        // at tuning time is refused by Patch and logged; then the narrower fallback binds (LotManager.OnWorldEvent, OnSynchronousEvent).
        static void ApplyCloudedNativeEventTuned()
        {
            if (!Instantiator.kCloudedNativeEventDefer) return;
            Type[] lu = { typeof(ulong), typeof(ulong), typeof(int), typeof(int) }, pd = { typeof(ulong), typeof(ulong) }, la = { typeof(ulong), typeof(bool) }, one = { typeof(ulong) };
            List<string> bound = new List<string>();
            bool w11 = NevBind(typeof(World), "OnObjectLotUpdate", lu, typeof(NevWorld), "LotUpdHook", "LotUpdOrig", "world11", bound);
            bool w13 = NevBind(typeof(World), "OnObjectPendingDestruction", pd, typeof(NevWorld), "PendDestHook", "PendDestOrig", "world13", bound);
            NevBind(typeof(World), "OnLotAdded", la, typeof(NevWorld), "LotAddHook", "LotAddOrig", "lotadd", bound);
            NevBind(typeof(World), "OnLotRemoved", one, typeof(NevWorld), "LotRemHook", "LotRemOrig", "lotrem", bound);
            NevBind(typeof(World), "OnObjectVideoStopped", one, typeof(NevWorld), "VideoHook", "VideoOrig", "video", bound);
            // fallback: the §5 swap when a World static did not bind (same depth, nesting counts)
            if (!w11 || !w13) NevBind(typeof(LotManager), "OnWorldEvent", new Type[] { typeof(object), typeof(EventArgs) }, typeof(NevWorld), "EventHook", "EventOrig", "lmworld", bound);
            NevBind(typeof(LotManager), "OnRoutingEventHandler", new Type[] { typeof(object), typeof(World.OnRoutingEventArgs) }, typeof(NevWorld), "RouteHook", "RouteOrig", "route", bound);
            NevBind(typeof(LotManager), "OnRoutingEvent_ObstaclesEncountered_Handler", new Type[] { typeof(object), typeof(World.OnRoutingEvent_ObstaclesEncountered_Args) }, typeof(NevWorld), "ObstHook", "ObstOrig", "obst", bound);
            if (!NevBind(typeof(ScriptCore.EventQueue), "OnNativeEvent", new Type[] { typeof(uint), typeof(uint), typeof(uint), typeof(string) }, typeof(NevSacs), "EqHook", "EqOrig", "sacs", bound))
                NevBind(typeof(StateMachineClient), "OnSynchronousEvent", new Type[] { typeof(IEvent) }, typeof(NevSacs), "SyncHook", "SyncOrig", "sacs-smc", bound);
            DiagLine("cloudedborn: native-gate bound=" + string.Join(",", bound.ToArray()));
        }
        static bool NevBind(Type t, string m, Type[] a, Type hook, string h, string o, string src, List<string> bound)
        {
            bool ok = Patch(t, m, a, hook, h, o);
            TunedLog("kCloudedNativeEventDefer", ok, t.Name + "." + m);
            if (ok) bound.Add(src);
            return ok;
        }
        // hot paths (0x11 per moved object, route events per walking Sim): name the source, raise the depth, call; nothing else
        public static class NevWorld
        {
            public static void LotUpdHook(ulong o, ulong l, int lv, int r) { string p = sCbNativeEv.Enter("world11"); try { LotUpdOrig(o, l, lv, r); } finally { sCbNativeEv.Leave(p); } }
            public static void LotUpdOrig(ulong o, ulong l, int lv, int r) { }  // receives World.OnObjectLotUpdate
            public static void PendDestHook(ulong o, ulong l) { string p = sCbNativeEv.Enter("world13"); try { PendDestOrig(o, l); } finally { sCbNativeEv.Leave(p); } }
            public static void PendDestOrig(ulong o, ulong l) { }  // receives World.OnObjectPendingDestruction
            public static void LotAddHook(ulong l, bool e) { string p = sCbNativeEv.Enter("lotadd"); try { LotAddOrig(l, e); } finally { sCbNativeEv.Leave(p); } }
            public static void LotAddOrig(ulong l, bool e) { }  // receives World.OnLotAdded
            public static void LotRemHook(ulong l) { string p = sCbNativeEv.Enter("lotrem"); try { LotRemOrig(l); } finally { sCbNativeEv.Leave(p); } }
            public static void LotRemOrig(ulong l) { }  // receives World.OnLotRemoved
            public static void VideoHook(ulong o) { string p = sCbNativeEv.Enter("video"); try { VideoOrig(o); } finally { sCbNativeEv.Leave(p); } }
            public static void VideoOrig(ulong o) { }  // receives World.OnObjectVideoStopped
            public static bool RouteHook(object s, World.OnRoutingEventArgs a) { string p = sCbNativeEv.Enter("route"); try { return RouteOrig(s, a); } finally { sCbNativeEv.Leave(p); } }
            public static bool RouteOrig(object s, World.OnRoutingEventArgs a) { return false; }  // receives LotManager.OnRoutingEventHandler
            public static bool ObstHook(object s, World.OnRoutingEvent_ObstaclesEncountered_Args a) { string p = sCbNativeEv.Enter("obst"); try { return ObstOrig(s, a); } finally { sCbNativeEv.Leave(p); } }
            public static bool ObstOrig(object s, World.OnRoutingEvent_ObstaclesEncountered_Args a) { return false; }  // receives LotManager.OnRoutingEvent_ObstaclesEncountered_Handler
            public static void EventHook(object sender, EventArgs args)
            {
                string p = sCbNativeEv.Enter("lmworld");
                try { EventOrig(sender, args); }
                finally { sCbNativeEv.Leave(p); }
            }
            public static void EventOrig(object sender, EventArgs args) { } // receives LotManager.OnWorldEvent (fallback only)
        }
        // SACS: instance targets need instance stubs (docs/04 F8); `this` is the EventQueue / StateMachineClient at run time
        public class NevSacs
        {
            public void EqHook(uint t, uint st, uint id, string m) { string p = sCbNativeEv.Enter("sacs"); try { EqOrig(t, st, id, m); } finally { sCbNativeEv.Leave(p); } }
            public void EqOrig(uint t, uint st, uint id, string m) { }  // receives ScriptCore.EventQueue.OnNativeEvent
            public void SyncHook(IEvent e) { string p = sCbNativeEv.Enter("sacs"); try { SyncOrig(e); } finally { sCbNativeEv.Leave(p); } }
            public void SyncOrig(IEvent e) { }  // receives StateMachineClient.OnSynchronousEvent (fallback only)
        }
        static int sDgLines;
        // proof line: an ask inside one of our gated destroys waited (only kCloudedDestroyGate raises that source)
        static void DgLine(ulong id)
        {
            if (sDgLines >= 5) return;
            DiagLine("cloudedborn: destroy-gate kCloudedDestroyGate deferred n=" + ++sDgLines + " lot=0x" + id.ToString("X16"));
        }
        // CbPageIn: true = the page-in waits in sCbAfterFlush (drained by CbStep); the caller answers "not in yet"
        static bool NevDeferPageIn(ulong id, string why)
        {
            PatchCounters()[kNevDeferred]++;
            if (CloudedReentryCore.OurDestroy(sCbNativeEv.Src)) { PatchCounters()[kDgDeferred]++; DgLine(id); }   // docs/405 §9
            if (CloudedVenuesCore.ExtendedSrc(sCbNativeEv.Src)) PatchCounters()[kNevExtended]++;
            if (sNevPaged.Count < kNevMax) sNevPaged[id] = true;
            if (sCbAfterFlush.Defer(id, why + " native-event") && sNevLines++ < 50) DiagLine("cloudedborn: native-defer kind=pagein lot=0x" + id.ToString("X16") + " depth=" + sCbNativeEv.Depth + " src=" + sCbNativeEv.Src);
            return true;
        }
        // RcSliceFlushLot: the flush of a half-dropped lot waits for CbStep
        static void NevDeferFlush(ulong id, string why)
        {
            PatchCounters()[kNevDeferred]++;
            if (CloudedReentryCore.OurDestroy(sCbNativeEv.Src)) { PatchCounters()[kDgDeferred]++; DgLine(id); }   // docs/405 §9
            if (CloudedVenuesCore.ExtendedSrc(sCbNativeEv.Src)) PatchCounters()[kNevExtended]++;
            foreach (KeyValuePair<ulong, string> q in sNevFlush) if (q.Key == id) return;
            if (sNevFlush.Count >= kNevMax) { DiagLine("cloudedborn: ERROR native-defer flush list full, not queued lot=0x" + id.ToString("X16") + " why=" + why + " (the drop goes on in slices)"); return; }
            sNevFlush.Add(new KeyValuePair<ulong, string>(id, why));
            if (sNevLines++ < 50) DiagLine("cloudedborn: native-defer kind=flush lot=0x" + id.ToString("X16") + " depth=" + sCbNativeEv.Depth + " src=" + sCbNativeEv.Src);
        }
        // CbStep, before CbAfterFlushStep, outside any native event: the flushes the gate held back
        static void NevStep()
        {
            if (sNevFlush.Count == 0 || sCbNativeEv.Depth > 0) return;
            KeyValuePair<ulong, string>[] q = sNevFlush.ToArray();
            sNevFlush.Clear();
            foreach (KeyValuePair<ulong, string> f in q)
            {
                PatchCounters()[kNevRun]++;
                try { RcSliceFlushLot(LotManager.GetLot(f.Key), f.Value + " (native-defer)"); } catch (Exception) { }
            }
        }
        // harness (docs/405 §7 repro, CloudedBornCheck "nevforce:<world13|video>"): fires one swapped World dispatcher by reflection with
        // object id 0 (every EA subscriber looks the id up and finds nothing) and a one-shot subscriber that asks CbPageIn of a clouded
        // non-household lot. With the swap bound the ask is deferred (native-defer src=<which>) and lands at the next CbStep.
        static string NevForce(string which)
        {
            string field = which == "world13" ? "sOnObjectPendingDestructionEventHandler" : which == "video" ? "sOnObjectVideoStoppedEventHandler" : null;
            if (field == null) return "cloudedborn: nevforce " + which + " unknown (world13|video)";
            ulong lot = 0;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot && l.Household == null && CbIndex(l.LotId) >= 0) { lot = l.LotId; break; }
            if (lot == 0) return "cloudedborn: nevforce " + which + " no clouded lot";
            const BindingFlags st = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            FieldInfo f = typeof(World).GetField(field, st);
            string seen = "not-called";
            EventHandler h = delegate (object s, EventArgs e) { bool inNow = CbPageIn(lot, "nevforce " + which); seen = "depth=" + sCbNativeEv.Depth + " src=" + sCbNativeEv.Src + " in-now=" + inNow; };
            int before = PatchCounters()[kNevDeferred];
            f.SetValue(null, Delegate.Combine((Delegate)f.GetValue(null), h));
            try
            {
                if (which == "world13") typeof(World).GetMethod("OnObjectPendingDestruction", st).Invoke(null, new object[] { 0UL, 0UL });
                else typeof(World).GetMethod("OnObjectVideoStopped", st).Invoke(null, new object[] { 0UL });
            }
            finally { f.SetValue(null, Delegate.Remove((Delegate)f.GetValue(null), h)); }
            string r = "cloudedborn: nevforce " + which + " lot=0x" + lot.ToString("X16") + " " + seen + " deferred=" + (PatchCounters()[kNevDeferred] - before) + " depth-after=" + sCbNativeEv.Depth
                + " hh-lot-clouded=" + (Sims3.Gameplay.CAS.Household.ActiveHousehold != null && Sims3.Gameplay.CAS.Household.ActiveHousehold.LotHome != null && CbIndex(Sims3.Gameplay.CAS.Household.ActiveHousehold.LotHome.LotId) >= 0);   // household-untouched check: the forced lot is never the household's
            DiagLine(r);
            return r;
        }
        // <<< docs/405 §3

        public class VnRealEstate
        {
            public System.Collections.Generic.List<Sims3.UI.IForSalePropertyData> ForSaleHook()
            {
                try { if (VnOn()) CbPageAll("venue for sale", false, null); } catch (Exception) { }
                return ForSaleOrig();
            }
            public System.Collections.Generic.List<Sims3.UI.IForSalePropertyData> ForSaleOrig() { return null; } // receives RealEstateModel.GetPropertiesForSale
        }

        public class VnGig
        {
            public void ShowHook()
            {
                try { if (sVnGigLot != null) VnDest(sVnGigLot.GetValue(this, null) as Lot, "gig show"); } catch (Exception) { }
                ShowOrig();
            }
            public void ShowOrig() { } // receives Gig.PrepareVenueForShow
        }
    }
}
