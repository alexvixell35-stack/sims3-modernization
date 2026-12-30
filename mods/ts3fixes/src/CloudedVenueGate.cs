using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // R12, docs/370 sec. 237 (PROPOSED number): the clouding venue gate without a frame of ours under Run (docs/1016). [not compiled]
    //   insert  VnQueue.InsertHook (H2): VgInsert refuses an NPC before EA's insert (frozen or Loading lot). It replaces
    //           FpoGate(.., false) and SpiQueueHook's refusal; the household ETA want stays (SpiQueueWant)
    //   test    VnTestGate on InteractionQueue.RunTest (new): VgGate refuses or far-takes an NPC's head interaction before EA's
    //           RunTest body, so EA's failed-test path runs (OnValidInteractionFailed > DeQueue(false) > the failure callback). The
    //           pass branch is `return TestOrig(ii)` as its last statement: nothing of ours runs after EA's body, so a frame of
    //           ours left there by a Test override that sleeps is mapped by savestackmap (sSmAllowed)
    //   run     VnRun on PushRunningInteraction / VnImmediate on get_StandardEntryCalled (no path to a yield, swap-stack-audit):
    //           never refuse; VgRun pages in and flushes what reached Run anyway (posture transitions, immediate and nested runs,
    //           a household Sim, an NPC let through by the loop cap)
    //   fallback VnRunGate on RunInteractionWithoutCleanup (CloudedVenues.cs, the base's run gate with its waits): installed only
    //           with kCloudedVenueRunGate (default false), and then in place of VnTestGate and VgRun, so that arm is the base
    // Household / selected / unknown-scope Sims, NPCs in a household plan (HhLinkedNpc), a household target and a player's click are
    // never refused (VenueGateCore.HouseholdScope; IsPlayerSim, never HouseholdExempt: a refusal is a cut, HouseholdToo never lifts it).
    // No wait here: TgHold and SpiWaitLoaded sleep. An Unloading lot is not a far landing: it is flushed at Run (page-in), no hold.
    // Counters [9292-9298]: PROPOSED (in the clouding far-search block fixes-9256, where docs/registry.md lists 9292-9299 free); not
    // reserved here, the laptops reserve with registry.ts.
    // EA facts this file depends on (docs/51 sec. 995, PROPOSED number), all [inferred] until the Lenovo answers:
    //   F1 RunTest: private bool InteractionQueue.RunTest(InteractionInstance), one caller (ProcessOneInteraction), not inlined (ApplyVenueGateTuned)
    //   F2 RunTest's own body has no yield; only virtual Test overrides can sleep (TestHook's pass path; swap-stack-audit row)
    //   F3 RunTest false: OnValidInteractionFailed > DeQueue(false) > failure callback, Run never starts (TestHook's refusal)
    //   F4 ProcessOneInteraction calls RunTest after the posture transitions, for autonomous, pushed and clicked heads alike (VgGate at test)
    //   F5 GetPriority().Level >= UserDirected marks a player's click (VgDecide UserDirected)
    //   F6 PushRunningInteraction: one caller, on the Sim's task, before Run, no yield (VgRun via VnRun.RunningHook)
    //   F7 get_StandardEntryCalled is read once at the start of an immediate interaction's run (VgRun via VnImmediate.EnteredHook)
    //   F8 TgFarTake from inside RunTest (EA cancel + SetObjectToReset, deferred) is as safe as from the base's run gate; a
    //      ResetException there passes up through ProcessOneInteraction (VgGate kFarTake; TestHook and VgInsert rethrow it)
    //   F9 harness only: VisitCommunityLot.Singleton.CreateInstance(lot, sim, priority, autonomous, cancellable) (VgHarness)
    public static partial class Fixes
    {
        const int kVgBase = 9292;   // PROPOSED, not reserved: +0 refused at insert, +1 refused at test, +2 far-taken at test,
                                    // +3 let through by the loop cap, +4 household scope let through on a gated lot,
                                    // +5 gate errors (must be 0), +6 run stage flushed a frozen lot
        const int kVgRefIns = 0, kVgRefTest = 1, kVgTake = 2, kVgLoop = 3, kVgHh = 4, kVgErr = 5, kVgRunFrozen = 6;
        static readonly VenueGateCore.Facts sVgF = new VenueGateCore.Facts();
        static readonly VenueGateCore.RefuseMemo sVgMemo = new VenueGateCore.RefuseMemo();
        static int sVgLines;

        // Fixes.ApplyTuned, right after ApplyVnInst: the package tuning is read
        static void ApplyVenueGateTuned()
        {
            if (!Instantiator.kCloudedVenues) return;   // same switch as every venue hook (ApplyVnInst)
            if (Instantiator.kCloudedVenueRunGate)   // fallback, default false: the base's run gate, frames under Run again (docs/1016)
            {
                TunedLog("kCloudedVenueRunGate", Patch(typeof(InteractionInstance), "RunInteractionWithoutCleanup", Type.EmptyTypes, typeof(VnRunGate), "RunHook", "RunOrig"), "InteractionInstance.RunInteractionWithoutCleanup");
                return;
            }
            // [inferred] F1: private bool InteractionQueue.RunTest(InteractionInstance), called by ProcessOneInteraction after the
            // posture transitions and before RunInteractionWithoutCleanup (docs/04a sec. 4, docs/684). Another signature: Patch finds
            // no method and TunedLog says MISSING; inlined at its call site: Patch refuses (SwapMovesLayout) and says why
            TunedLog("kCloudedVenues", Patch(typeof(InteractionQueue), "RunTest", new Type[] { typeof(InteractionInstance) }, typeof(VnTestGate), "TestHook", "TestOrig"), "InteractionQueue.RunTest");
        }

        // fills sVgF for one stage; field reads and the existing predicates only, nothing that sleeps
        static int VgDecide(InteractionInstance ii, Lot vl, int stage, out int why)
        {
            VenueGateCore.Facts f = sVgF;
            f.Clear();
            why = VenueGateCore.kWhyNone;
            if (vl == null || ii == null) return VenueGateCore.kPass;
            f.On = VnOn(); f.Stage = stage;
            int forced = VgForced(ii, vl, stage);
            if (!f.On || (forced == 0 && !FpoFrozen(vl.LotId) && !SpiLoading(vl.LotId) && CbCount() <= 0)) return VenueGateCore.kPass;   // cheap out
            Sim a = ii.InstanceActor as Sim;
            f.Player = IsPlayerSim(a);
            f.Frozen = forced == 1 || FpoOn() && FpoFrozen(vl.LotId);
            f.Loading = forced == 2 || SpiOn() && SpiLoading(vl.LotId);
            f.FarLanding = forced == 3 || !f.Player && UhOn() && TpGateCore.FarScope(true, f.Player, a.LotCurrent == vl) && TgState(vl) == TpGateCore.kClouded && TownieUnseen(a, null);
            if (!f.Frozen && !f.Loading && !f.FarLanding) return VenueGateCore.kPass;
            Sim ts = ii.Target as Sim;
            f.TargetPlayer = ts != null && IsPlayerSim(ts);
            f.UserDirected = ii.GetPriority().Level >= InteractionPriorityLevel.UserDirected;   // [inferred] F5: the read Batch589Logic.cs makes
            f.Linked = !f.Player && HhLinkedNpc(a, ii);
            f.RefusedBefore = f.Player ? 0 : sVgMemo.Count(a.SimDescription.SimDescriptionId, vl.LotId, VgNowMin());
            return VenueGateCore.Decide(f, out why);
        }
        static int VgNowMin() { return (int)SimClock.ElapsedTime(TimeUnit.Minutes); }

        // true = refused (or taken): the caller returns false before EA's body
        static bool VgGate(InteractionInstance ii, Lot vl, int stage)
        {
            int why;
            int act = VgDecide(ii, vl, stage, out why);
            if (act == VenueGateCore.kPass && why == VenueGateCore.kWhyNone) return false;   // the common path: nothing gated
            Sim a = ii.InstanceActor as Sim;
            int[] c = PatchCounters();
            if (why == VenueGateCore.kWhyHousehold)
            {
                c[kVgBase + kVgHh]++;
                if (sVgF.Linked && sVgF.Frozen) c[kFpoGap + 1]++;   // FpoGate's linked counter kept (docs/399 sec. 10.2 O1-b)
                return false;
            }
            if (act == VenueGateCore.kPass || act == VenueGateCore.kPageIn)
            {
                if (why == VenueGateCore.kWhyLoop) c[kVgBase + kVgLoop]++;
                if (act == VenueGateCore.kPageIn && sVgLines++ < 64) DiagLine(VenueGateCore.Line(stage, act, why, RcSimName(a), a.ObjectId.Value, vl.LotId, ii.GetType().Name));
                if (stage == VenueGateCore.kStageTest) sVgMemo.Done(a.SimDescription.SimDescriptionId, vl.LotId);
                return false;   // the run stage (VgRun) pages in and flushes
            }
            if (act == VenueGateCore.kFarTake)
            {
                // TgFarTake: EA cancel + SetObjectToReset + fade, returns at once (ledger I-710-2); no hold, no sleep.
                // Declined (seen, near a viewer, not available): the run stage pages the lot in, as TgTripStart's caller did
                if (!TgFarTake(a, vl, vl.EntryPoint(), "test " + ii.GetType().Name)) return false;
                c[kVgBase + kVgTake]++;
            }
            else
            {
                sVgMemo.Add(a.SimDescription.SimDescriptionId, vl.LotId, VgNowMin());
                c[kVgBase + (stage == VenueGateCore.kStageTest ? kVgRefTest : kVgRefIns)]++;
                if (why == VenueGateCore.kWhyFrozen) c[kFpo + (stage == VenueGateCore.kStageTest ? 7 : 6)]++;   // FpoGate's counters kept
                if (why == VenueGateCore.kWhyLoading) c[6024]++;   // the sliced page-in's refusal counter kept
            }
            VgForceHit(ii, vl);
            if (sVgLines++ < 64) DiagLine(VenueGateCore.Line(stage, act, why, RcSimName(a), a.ObjectId.Value, vl.LotId, ii.GetType().Name));
            return true;
        }

        // H2: VnQueue.InsertHook, before the flush (refused = never inserted, nothing to flush)
        static bool VgInsert(InteractionInstance entry, Lot vl)
        {
            try { return VgGate(entry, vl, VenueGateCore.kStageInsert); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kVgBase + kVgErr]++; return false; }
        }

        // run stage, from VnRun.RunningHook / VnImmediate.EnteredHook (no path to a yield): what reached Run pages in, as the lever
        // does; with the fallback on, VnRunGate does this itself after its own refusals, so nothing here
        static void VgRun(InteractionInstance ii)
        {
            if (Instantiator.kCloudedVenueRunGate) return;
            Lot vl = VnLotOf(ii.Target);
            if (vl == null) return;
            Sim a = ii.InstanceActor as Sim;
            VnCost(1);
            if (FpoFrozen(vl.LotId)) PatchCounters()[kVgBase + kVgRunFrozen]++;
            FpoDirtyRun(vl, a);
            RcSliceFlushLot(vl, "run");   // ends a freeze (FpoFCancel) or a re-cloud slice of that lot: the vanilla path
            VnDestOf(vl, "run ", ii, a);
        }

        public class VnTestGate
        {
            public bool TestHook(InteractionInstance ii)
            {
                try { if (ii != null && VgGate(ii, VnLotOf(ii.Target), VenueGateCore.kStageTest)) return false; } catch (ResetException) { throw; } catch (Exception) { PatchCounters()[kVgBase + kVgErr]++; }
                return TestOrig(ii);   // last statement; nothing after EA's body
            }
            public bool TestOrig(InteractionInstance ii) { return false; } // receives InteractionQueue.RunTest(ii)
        }

        public static void VgReset() { sVgMemo.Clear(); sVgLines = 0; sVgForceSim = 0; sVgForceLot = 0; sVgForceKind = 0; sVgForceHits = 0; }   // CbWorldQuit

        // >>> harness "cloudedborn venuegate frozen|loading|far" (R12 repro venue-gate-save): an NPC (never household, selected or
        // unknown scope: UdPlayer, nor in a household plan) gets EA's VisitCommunityLot to a community lot it is not on. The insert
        // is not forced (the interaction is queued); from then on the test stage reads that one (Sim, lot) pair as frozen, Loading
        // or a far landing, so VnTestGate refuses (or far-takes) it when the Sim's queue reaches it. The force ends with its first
        // refusal or after 60 sim minutes. "venuegate-poll" reads the result. Test only: nothing but this op arms it.
        static ulong sVgForceSim, sVgForceLot;
        static int sVgForceKind, sVgForceHits;
        static float sVgForceUntil;
        static int VgForced(InteractionInstance ii, Lot vl, int stage)
        {
            if (sVgForceKind == 0 || stage != VenueGateCore.kStageTest || vl.LotId != sVgForceLot) return 0;
            Sim a = ii.InstanceActor as Sim;
            if (a == null || a.ObjectId.Value != sVgForceSim) return 0;
            if (SimClock.ElapsedTime(TimeUnit.Minutes) > sVgForceUntil) { sVgForceKind = 0; return 0; }
            return sVgForceKind;
        }
        static void VgForceHit(InteractionInstance ii, Lot vl)
        {
            if (sVgForceKind == 0 || vl.LotId != sVgForceLot) return;
            Sim a = ii.InstanceActor as Sim;
            if (a == null || a.ObjectId.Value != sVgForceSim) return;
            sVgForceHits++;
            sVgForceKind = 0;   // one refusal; a re-pick of the same visit is vanilla again
        }
        static string VgHarness(string op)
        {
            if (op == "venuegate-poll")
            {
                string p = "cloudedborn: venuegate-poll refused=" + sVgForceHits + " armed=" + (sVgForceKind != 0) + " simid=0x" + sVgForceSim.ToString("X16") + " lot=0x" + sVgForceLot.ToString("X16");
                if (sVgLines < 200) DiagLine(p);
                return p;
            }
            // visit (kind 4): the same NPC visit with no force, for the fallback arm (negative control: VnRunGate under Run of it)
            int kind = op == "venuegate frozen" ? 1 : op == "venuegate loading" ? 2 : op == "venuegate far" ? 3 : op == "venuegate visit" ? 4 : 0;
            if (kind == 0) return "cloudedborn: venuegate bad op";
            if (!VnOn()) return "cloudedborn: venuegate off (needs kCloudedVenues and cloudedborn on)";
            if (kind != 4 && Instantiator.kCloudedVenueRunGate) return "cloudedborn: venuegate off (needs kCloudedVenues and cloudedborn on, kCloudedVenueRunGate off)";
            Sim who = null;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && !UdPlayer(s) && s.SimDescription.TeenOrAbove && !HhLinkedNpc(s, null)) { who = s; break; }
            if (who == null) return "cloudedborn: venuegate no sim";
            Lot lot = null;
            foreach (Lot l in LotManager.AllLots)
                if (l != null && !l.IsWorldLot && l.IsCommunityLot && l != who.LotCurrent) { lot = l; break; }
            if (lot == null) return "cloudedborn: venuegate no community lot";
            who.InteractionQueue.CancelAllInteractions();
            InteractionInstance ii = VisitCommunityLot.Singleton.CreateInstance(lot, who, new InteractionPriority(InteractionPriorityLevel.High), true, true);
            bool queued = who.InteractionQueue.Add(ii);
            sVgForceSim = who.ObjectId.Value; sVgForceLot = lot.LotId; sVgForceKind = queued && kind != 4 ? kind : 0; sVgForceHits = 0;
            sVgForceUntil = SimClock.ElapsedTime(TimeUnit.Minutes) + 60f;
            string r = kind == 4 ? "cloudedborn: venuegate visit simid=0x" + sVgForceSim.ToString("X16") + " lot=0x" + lot.LotId.ToString("X16") + " queued=" + queued + " fallback=" + Instantiator.kCloudedVenueRunGate
                : "cloudedborn: venuegate armed why=" + op.Substring(10) + " simid=0x" + sVgForceSim.ToString("X16") + " lot=0x" + lot.LotId.ToString("X16") + " queued=" + queued;
            DiagLine(r);
            return r;
        }
        // <<< harness
    }
}
