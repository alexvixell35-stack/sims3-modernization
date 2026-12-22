using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // hottubseats (tuning kHotTubSeats, ON by default; docs/2157). Improvement: EA's hot tub logic works as written but plays badly.
    //
    // [verified, decompiled HotTubBase.GetIn] An arriving Sim's RouteToHottub plans to EVERY seat's routing slot with weights
    // 5 (the seat pickSeat chose) / 3 (free) / 1 (in use), so an occupied seat can win the plan. Run then does
    // `if (seat.InUse && !MoveSimToDifferentSeat(seat)) return false`; MoveSimToDifferentSeat pushes ChangeSeat on the seated Sim
    // at UserDirected priority (AddNext), household Sims and player orders included, whenever a free seat exists, and waits for
    // the seat. GetIn.Definition.Test refuses only when SeatingGroup.Count == UseCount; UseCount counts Sims already seated
    // (StandardEntry), not Sims walking there, so several Sims are sent to a tub with one free seat and the late ones change
    // into swimwear, walk, and fail or evict someone (harness logs: 19 autonomous GetIn "move" delays, max 6.0 s).
    // Rule (all three on the autonomous / NPC side only; a player order to GetIn runs EA's code unchanged):
    //  (a) an autonomous arrival first plans to the free seats no other arrival has claimed (EA's own pickSeat choice weighted
    //      as EA weights it); only when that plan fails, or no such seat exists, EA's RouteToHottub runs with its full list;
    //  (b) the autonomous GetIn test also counts the Sims already running GetIn for this tub (not yet seated) against the seats;
    //  (c) an NPC's autonomous GetIn never pushes ChangeSeat onto a household or selected Sim whose current interaction is a
    //      player order: the NPC drops out (Run's own failure path), as EA does when no seat is free.
    // Hooks: GetIn.RouteToHottub and GetIn.MoveSimToDifferentSeat (whole-method swaps, wrapped: EA's method runs as it is when the
    // rule does not apply), installed only when the switch is on at load; (b) rides the existing GetIn.Definition.Test swap
    // (XwgHotTubHook, SimbotWater.cs) and never swaps it again. Arrivals live in a per-Sim table set by the RouteToHottub hook;
    // an entry counts only while that Sim's current interaction is still that GetIn and it is not yet in the tub's use list,
    // so a reset or a cancelled walk drops out on the next read. No tuning value, teleport or save data is touched.
    //
    // Counters: [28680] (a) would (switch off): an autonomous arrival planned with EA's list while a free unclaimed seat existed
    // next to taken or claimed ones, [28681] (a) planned to the free seats, [28682] (a) free-seat plan failed, EA's list used,
    // [28683] (b) would refuse (switch off), [28684] (b) refused, [28685] (c) would keep (switch off: ChangeSeat pushed onto a
    // household Sim's player order), [28686] (c) ChangeSeat not pushed, the NPC dropped out, [28687] errors.
    // Check: HotTubSeatsChecks.cs.
    public static partial class Fixes
    {
        const int kHtsPlanWould = 28680, kHtsPlanFree = 28681, kHtsPlanEa = 28682, kHtsTestWould = 28683, kHtsTestRefused = 28684,
            kHtsSeatWould = 28685, kHtsSeatKept = 28686, kHtsErrors = 28687;

        static readonly MethodInfo sHtsPick = typeof(HotTubBase.GetIn).GetMethod("pickSeat", kInstAll, null, Type.EmptyTypes, null);
        static readonly FieldInfo sHtsWorked = typeof(HotTubBase).GetField("mIsBeingWorkedOn", kInstAll);

        // one Sim on its way into a tub: its running GetIn and the routing slot it planned (Slot.None until known)
        class HtsArrival { public Sim Sim; public InteractionInstance Gi; public HotTubBase Tub; public Slot Slot; }
        static readonly Dictionary<ulong, HtsArrival> sHtsArrivals = new Dictionary<ulong, HtsArrival>();

        static void ApplyHotTubSeats()
        {
            if (!ShortcutOn("hottubseats")) return;
            if (sHtsPick == null || sHtsWorked == null) { AppliedLog().Add("hottubseats: not found: HotTubBase.GetIn.pickSeat / mIsBeingWorkedOn, not patched"); return; }
            Patch(typeof(HotTubBase.GetIn), "RouteToHottub", new Type[] { typeof(Slot).MakeByRefType() }, typeof(HtsGetInHook), "RouteHook", "RouteOrig");
            Patch(typeof(HotTubBase.GetIn), "MoveSimToDifferentSeat", new Type[] { typeof(HotTubSeat) }, typeof(HtsGetInHook), "MoveHook", "MoveOrig");
        }

        // ---- pure rules (also used by the check) ----
        // (a) 0 = EA's list (rule not needed: player order, no free unclaimed seat, or every seat is free and unclaimed),
        //     1 = would (switch off), 2 = plan to the free unclaimed seats first
        internal static int HtsPlanCase(bool on, bool autonomous, int freeUnclaimed, int seats)
        {
            if (!autonomous || freeUnclaimed <= 0 || freeUnclaimed >= seats) return 0;
            return on ? 2 : 1;
        }

        // (b) refuse EA's autonomous true when seated Sims plus Sims on their way fill every seat
        internal static bool HtsTestRefuse(bool eaTrue, bool autonomous, int useCount, int arriving, int seats)
        {
            return eaTrue && autonomous && arriving > 0 && useCount + arriving >= seats;
        }

        // (c) the case: an NPC's autonomous GetIn would push ChangeSeat (a free seat exists) onto a household Sim's player order
        internal static bool HtsKeepSeat(bool actorNpc, bool getInAutonomous, bool anyFree, bool seatedHousehold, bool seatedPlayerOrder)
        {
            return actorNpc && getInAutonomous && anyFree && seatedHousehold && seatedPlayerOrder;
        }

        // ---- arrivals table ----
        static bool HtsLive(HtsArrival x)
        {
            Sim s = x.Sim;
            if (s == null || s.HasBeenDestroyed || x.Tub == null || x.Tub.HasBeenDestroyed) return false;
            return s.CurrentInteraction == x.Gi && !x.Tub.IsActorUsingMe(s);
        }

        static void HtsPrune()
        {
            if (sHtsArrivals.Count == 0) return;
            List<ulong> dead = null;
            foreach (KeyValuePair<ulong, HtsArrival> kv in sHtsArrivals)
                if (!HtsLive(kv.Value)) { if (dead == null) dead = new List<ulong>(); dead.Add(kv.Key); }
            if (dead != null) foreach (ulong k in dead) sHtsArrivals.Remove(k);
        }

        static HtsArrival HtsRegister(HotTubBase.GetIn gi)
        {
            HtsPrune();
            HtsArrival me = new HtsArrival();
            me.Sim = gi.Actor; me.Gi = gi; me.Tub = gi.Target; me.Slot = Slot.None;
            sHtsArrivals[gi.Actor.ObjectId.Value] = me;
            return me;
        }

        // live arrivals for this tub other than `except` (claimed = their planned slots, may be null)
        static int HtsArriving(HotTubBase tub, Sim except, List<Slot> claimed)
        {
            HtsPrune();
            int n = 0;
            foreach (HtsArrival x in sHtsArrivals.Values)
            {
                if (x.Tub != tub || x.Sim == except) continue;
                n++;
                if (claimed != null && x.Slot != Slot.None) claimed.Add(x.Slot);
            }
            return n;
        }

        static bool HtsAnyFree(HotTubBase tub)
        {
            foreach (PartData p in tub.PartComponent.PartDataList.Values) if (p != null && !p.InUse) return true;
            return false;
        }

        static bool HtsPlayerOrder(Sim s)
        {
            InteractionInstance cur = s.CurrentInteraction;
            return cur != null && !cur.Autonomous;
        }

        // (b): rides XwgHotTubHook.TestHook (SimbotWater.cs), the one swap of HotTubBase.GetIn.Definition.Test
        internal static bool HtsTest(bool r, Sim a, HotTubBase target, bool isAutonomous)
        {
            if (!r || !isAutonomous || a == null || target == null || sHtsArrivals.Count == 0) return r;
            int[] c = PatchCounters();
            try
            {
                if (!HtsTestRefuse(true, true, target.UseCount, HtsArriving(target, a, null), target.SeatingGroup.Count)) return r;
                if (!ShortcutOn("hottubseats")) { c[kHtsTestWould]++; return r; }
                c[kHtsTestRefused]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kHtsErrors]++; }
            return r;
        }

        public class HtsGetInHook
        {
            // (a), and the arrivals table for (b)
            public bool RouteHook(out Slot routingSlot)
            {
                HotTubBase.GetIn gi = (object)this as HotTubBase.GetIn;
                int[] c = PatchCounters();
                HtsArrival me = null;
                Route route = null;
                try
                {
                    if (gi != null && gi.Actor != null && gi.Target != null)
                    {
                        me = HtsRegister(gi);
                        List<Slot> claimed = new List<Slot>();
                        HtsArriving(gi.Target, gi.Actor, claimed);
                        List<PartData> parts = new List<PartData>(gi.Target.PartComponent.PartDataList.Values);
                        List<PartData> free = new List<PartData>();
                        foreach (PartData p in parts)
                            if (p != null && !p.InUse && p.RoutingSlot != null && p.RoutingSlot.Length > 0 && !claimed.Contains(p.RoutingSlot[0])) free.Add(p);
                        int act = HtsPlanCase(ShortcutOn("hottubseats"), gi.Autonomous, free.Count, parts.Count);
                        if (act == 1) c[kHtsPlanWould]++;
                        else if (act == 2)
                        {
                            PartData picked = sHtsPick.Invoke(gi, null) as PartData;  // EA's romance / gender seat choice
                            Slot[] slots = new Slot[free.Count];
                            float[] weights = new float[free.Count];
                            for (int i = 0; i < free.Count; i++) { slots[i] = free[i].RoutingSlot[0]; weights[i] = free[i] == picked ? 5f : 3f; }  // EA's weights
                            route = gi.Actor.CreateRoute();
                            if (!route.PlanToSlot(gi.Target, slots, weights).Succeeded()) { route = null; c[kHtsPlanEa]++; }
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHtsErrors]++; route = null; }
                if (route != null)
                {
                    c[kHtsPlanFree]++;
                    me.Slot = (Slot)route.PlanResult.mDestSlotNameHash;  // claimed before the walk
                    bool ok = gi.Actor.DoRoute(route);
                    routingSlot = (Slot)route.PlanResult.mDestSlotNameHash;
                    if ((bool)sHtsWorked.GetValue(gi.Target)) return false;  // EA's repair check after the walk
                    return ok;
                }
                bool r = RouteOrig(out routingSlot);
                if (me != null) me.Slot = routingSlot;
                return r;
            }
            public bool RouteOrig(out Slot routingSlot) { routingSlot = Slot.None; return false; } // receives HotTubBase.GetIn.RouteToHottub's original body

            // (c)
            public bool MoveHook(HotTubSeat seat)
            {
                HotTubBase.GetIn gi = (object)this as HotTubBase.GetIn;
                int[] c = PatchCounters();
                bool keep = false;
                try
                {
                    Sim held = seat != null ? seat.ContainedSim : null;
                    keep = gi != null && held != null && gi.Actor != null && gi.Target != null
                        && HtsKeepSeat(IsNpcSim(gi.Actor), gi.Autonomous, HtsAnyFree(gi.Target), IsPlayerSim(held), HtsPlayerOrder(held));
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kHtsErrors]++; keep = false; }
                if (keep)
                {
                    if (ShortcutOn("hottubseats")) { c[kHtsSeatKept]++; return false; }  // Run's own failure path: the NPC drops out
                    c[kHtsSeatWould]++;
                }
                return MoveOrig(seat);
            }
            public bool MoveOrig(HotTubSeat seat) { return false; } // receives HotTubBase.GetIn.MoveSimToDifferentSeat's original body
        }
    }
}
