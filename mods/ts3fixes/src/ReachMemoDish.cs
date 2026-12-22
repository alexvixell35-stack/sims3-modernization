using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // reachmemodish / reachmemodishhh (tunings kReachMemoDish, kReachMemoDishHh; default off; docs/721 §6). A site of the
    // shared reach memo (ReachMemo.cs, rules in ReachMemoCore.cs).
    // [verified, decompiled] ServingContainer_CleanUp.Run ends each dish trip with GetBestObjectToWashDishes: two
    // GlobalFunctions.GetClosestObject passes (the Sim's room, then the whole lot) over every Sink, Dishwasher and
    // FutureFoodSynthesizer on the lot, each with the validity test CheckInUseAndRoutable, which runs before any distance
    // filter and plans a sync route to every sink (Sink.CanRouteToSink: PlanToSlot; SinkCounter.CanRouteToSink: the counter's
    // surface slot plan) and every dishwasher (Dishwasher.CanRouteToDishwasher: PlanToSlot). Nothing remembers a failure:
    // with no reachable spot in the Sim's room, a sink or dishwasher in that room is planned twice and every other one once
    // per trip; with none reachable at all the Sim plays the route failure, puts the dishes down still dirty, and the next
    // clean-up (autonomy, the player, the next meal's dishes) plans them all again. sinkfree (SinkFree.cs, on by default)
    // adds one more CanRouteToSink per kitchen sink in its own pick.
    // Fix: each of the three probes keeps its own failed answer per (sink or dishwasher, Sim, Sim's level and start room group: RmGroup) for
    // kReachMemoMinutes (30) when the result was no destination, no path or a locked portal (ReachMemoCore.kMaskDish); a hit
    // returns false, EA's own answer for a spot it cannot route to, without planning. The answer is dropped when the lot's
    // portal-cache version changes (build / buy exit, a door placed or moved, a door lock or room restriction changed), when
    // the sink or dishwasher moves or is gone (a new one is a new id), when the Sim is in another room group or level (another key),
    // and after kReachMemoMinutes. Only failures are kept; a reachable spot is planned as before, and the trip itself
    // (Sink.WashDishes / UseDishwasher routes) is untouched.
    // The plan's result type: the probe registers its Sim in sRmdProbe; RouteBackoffHook.PlanHook (the funnel of every
    // PlanTo* helper) reports the final result of that Sim's plans to RmdNote (a plan may yield, so probes are per Sim).
    // reachmemodish: NPCs; reachmemodishhh: household and selected Sims, only with reachmemodish on (ReachMemoCore.DecideGated).
    // Installed only when reachmemodish is on at load.
    // Counters: [8240] probes skipped NPC, [8241] household, [8242] would skip (switch off), [8243] answers remembered,
    // [8244] errors, [8245] EA probes planned, [8246] EA ms, [8247] failed probes not kept (type outside kMaskDish, or not
    // exactly one plan); stale entries dropped count in [8237] with the other sites.
    public static partial class Fixes
    {
        const int kRmd = 8240;

        sealed class RmdProbe { public int Plans; public RoutePlanResultType Type; }
        static readonly Dictionary<Sim, RmdProbe> sRmdProbe = new Dictionary<Sim, RmdProbe>();

        static void ApplyReachMemoDish()
        {
            if (!Instantiator.kReachMemoDish) return;
            Type[] sim = new Type[] { typeof(Sim) };
            string miss = ((NotPatchable(typeof(Sink), "CanRouteToSink", sim) ?? "") + " " + (NotPatchable(typeof(SinkCounter), "CanRouteToSink", sim) ?? "")
                + " " + (NotPatchable(typeof(Dishwasher), "CanRouteToDishwasher", sim) ?? "")).Trim();
            if (miss.Length > 0) { AppliedLog().Add("reachmemodish: not patchable: " + miss); return; }
            TunedLog("kReachMemoDish", Patch(typeof(Sink), "CanRouteToSink", sim, typeof(RmdHook), "SinkHook", "SinkOrig")
                & Patch(typeof(SinkCounter), "CanRouteToSink", sim, typeof(RmdHook), "CounterHook", "CounterOrig")
                & Patch(typeof(Dishwasher), "CanRouteToDishwasher", sim, typeof(RmdHook), "DwHook", "DwOrig"),
                "Sink.CanRouteToSink, SinkCounter.CanRouteToSink, Dishwasher.CanRouteToDishwasher");
        }

        // From RouteBackoffHook.PlanHook: the final result of a plan routed by sim. Cheap when no probe runs.
        internal static void RmdNote(Sim sim, RoutePlanResult r)
        {
            if (sRmdProbe.Count == 0 || sim == null) return;
            RmdProbe p;
            if (sRmdProbe.TryGetValue(sim, out p)) { p.Plans++; p.Type = r.mType; }
        }

        // 0: plan as EA (miss, or an error); 1: answer false without planning. key and stamp are set for the store.
        static int RmdBefore(GameObject target, Sim actor, char site, out string key, out long stamp)
        {
            key = null; stamp = 0;
            try
            {
                Lot lot = target != null ? target.LotCurrent : null;
                if (actor == null || lot == null || sRmdProbe.ContainsKey(actor)) return 0;  // a nested probe of the same Sim: plan as EA
                stamp = RmStamp(lot, 0);
                key = site + "/" + RmId(target) + "/" + RmId(actor) + "/" + RmGroup(actor) + "/" + actor.Level;
                RoutePlanResultType t;
                bool hit = RmLookup(key, target, stamp, stamp, Instantiator.kReachMemoMinutes, out t);
                bool player = false;  // docs/1024: a memo applies to every Sim
                int v = ReachMemoCore.DecideGated(hit, player, ShortcutOn("reachmemodish"), ShortcutOn("reachmemodishhh"));
                if (v == ReachMemoCore.kSkip) { PatchCounters()[player ? kRmd + 1 : kRmd]++; return 1; }
                if (v == ReachMemoCore.kWould) PatchCounters()[kRmd + 2]++;
                sRmdProbe[actor] = new RmdProbe();
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRmd + 4]++; key = null; }
            return 0;
        }

        static void RmdAfter(GameObject target, Sim actor, string key, long stamp, bool ok, int t0)
        {
            RmdProbe p = null;
            try
            {
                if (key == null || actor == null || !sRmdProbe.TryGetValue(actor, out p)) return;
                sRmdProbe.Remove(actor);
                int[] pc = PatchCounters();
                pc[kRmd + 5]++;
                pc[kRmd + 6] += unchecked(System.Environment.TickCount - t0);
                if (ok) return;
                if (ReachMemoCore.OnePlan(p.Plans) && ReachMemoCore.Remember((int)p.Type, ReachMemoCore.kMaskDish))
                {
                    RmPut(key, target, stamp, stamp, p.Type);
                    pc[kRmd + 3]++;
                }
                else pc[kRmd + 7]++;
            }
            catch (Exception) { PatchCounters()[kRmd + 4]++; }
        }

        // a probe ended by a reset or an exception: its Sim's registration must not outlive it
        static void RmdDrop(Sim actor, string key)
        {
            if (key != null && actor != null) sRmdProbe.Remove(actor);
        }

        public class RmdHook
        {
            public bool SinkHook(Sim actor)
            {
                GameObject o = (GameObject)(object)this;
                string key; long stamp;
                if (RmdBefore(o, actor, 's', out key, out stamp) == 1) return false;
                int t0 = System.Environment.TickCount;
                bool ok = false, done = false;
                try { ok = SinkOrig(actor); done = true; }
                finally { if (done) RmdAfter(o, actor, key, stamp, ok, t0); else RmdDrop(actor, key); }
                return ok;
            }
            public bool SinkOrig(Sim actor) { return false; }  // receives Sink.CanRouteToSink(Sim)'s original

            public bool CounterHook(Sim actor)
            {
                GameObject o = (GameObject)(object)this;
                string key; long stamp;
                if (RmdBefore(o, actor, 'c', out key, out stamp) == 1) return false;
                int t0 = System.Environment.TickCount;
                bool ok = false, done = false;
                try { ok = CounterOrig(actor); done = true; }
                finally { if (done) RmdAfter(o, actor, key, stamp, ok, t0); else RmdDrop(actor, key); }
                return ok;
            }
            public bool CounterOrig(Sim actor) { return false; }  // receives SinkCounter.CanRouteToSink(Sim)'s original

            public bool DwHook(Sim actor)
            {
                GameObject o = (GameObject)(object)this;
                string key; long stamp;
                if (RmdBefore(o, actor, 'd', out key, out stamp) == 1) return false;
                int t0 = System.Environment.TickCount;
                bool ok = false, done = false;
                try { ok = DwOrig(actor); done = true; }
                finally { if (done) RmdAfter(o, actor, key, stamp, ok, t0); else RmdDrop(actor, key); }
                return ok;
            }
            public bool DwOrig(Sim actor) { return false; }  // receives Dishwasher.CanRouteToDishwasher(Sim)'s original
        }

        // ---- ReachMemoDishCheck (test only, docs/721 §6): dish clean-up runs of the selected Sim on its home lot ----
        //   clear   empty the memo, take a counter snapshot (state reports counts since it)
        //   gatex   the case or a throw (the repro's hard setup gate): the home lot has at least one sink, no dishwasher, the Sim
        //           stands outdoors, and an EA-equal probe plan (Route.PlanToSlot to the sink's adult routing slot, as
        //           Sink.CanRouteToSink) fails for every sink; else NO CASE throws
        //   push    EA's ServingContainer_CleanUp (not autonomous) on the first dish of the home lot nobody holds: one pass of
        //           GetBestObjectToWashDishes when the trip ends
        //   state   switches, sinks, dishes, counters since clear
        static int[] sRmdSnap;

        static string RmdSince()
        {
            int[] c = PatchCounters();
            if (sRmdSnap == null) sRmdSnap = new int[9];
            int[] d = new int[9];
            for (int i = 0; i < 8; i++) d[i] = c[kRmd + i] - sRmdSnap[i];
            d[8] = c[kRm + 7] - sRmdSnap[8];
            return "EA probes " + d[5] + " (" + d[6] + " ms), skipped npc " + d[0] + " hh " + d[1] + ", would " + d[2] + ", remembered " + d[3]
                + ", not kept " + d[7] + ", stale " + d[8] + ", errors " + d[4];
        }

        public static object ReachMemoDishCheck(string what)
        {
            try
            {
                if (what == "clear")
                {
                    RmClear();
                    int[] c = PatchCounters();
                    sRmdSnap = new int[9];
                    for (int i = 0; i < 8; i++) sRmdSnap[i] = c[kRmd + i];
                    sRmdSnap[8] = c[kRm + 7];
                    return "reachmemodish clear: done";
                }
                Sim sim = PlumbBob.SelectedActor;
                Lot lot = sim != null ? sim.LotHome : null;
                if (sim == null || lot == null || lot.IsWorldLot) return RmdGateOut(what, "reachmemodish " + what + ": NO CASE (no selected Sim with a home lot)");
                Sink[] sinks = lot.GetObjects<Sink>();
                List<ServingContainer> dishes = new List<ServingContainer>();
                foreach (ServingContainer sc in lot.GetObjects<ServingContainer>())
                    if (sc != null && !sc.HasBeenDestroyed && sc.InWorld && !(sc.Parent is Sim)) dishes.Add(sc);
                string facts = "sinks " + sinks.Length + ", dishwashers " + lot.GetObjects<Dishwasher>().Length + ", dishes " + dishes.Count;
                if (what == "gate" || what == "gatex")
                {
                    if (sinks.Length == 0) return RmdGateOut(what, "reachmemodish gate: NO CASE (no sink on the home lot; " + facts + ")");
                    if (lot.GetObjects<Dishwasher>().Length > 0) return RmdGateOut(what, "reachmemodish gate: NO CASE (a dishwasher is on the lot; " + facts + ")");
                    if (sim.LotCurrent == lot && !LotManager.RoomIdIsOutside(sim.RoomId)) return RmdGateOut(what, "reachmemodish gate: NO CASE (the Sim stands inside, room " + sim.RoomId + ")");
                    string types = "";
                    foreach (Sink k in sinks)
                    {
                        RoutePlanResult pr = sim.CreateRoute().PlanToSlot(k, Slot.RoutingSlot_0);
                        types += " " + pr.mType;
                        if (pr.Succeeded()) return RmdGateOut(what, "reachmemodish gate: NO CASE (sink " + RmId(k) + " is reachable; " + facts + ")");
                    }
                    return "reachmemodish gate: CASE every sink unreachable (" + facts + "; probe" + types + ")";
                }
                if (what == "push")
                {
                    if (dishes.Count == 0) return "reachmemodish push: no dish";
                    InteractionInstance ia = ServingContainer.ServingContainer_CleanUp.Singleton.CreateInstance(dishes[0], sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    sim.InteractionQueue.Add(ia);
                    return "reachmemodish push: CleanUp on " + RmId(dishes[0]) + " (" + facts + ")";
                }
                return "reachmemodish state: switch " + (ShortcutOn("reachmemodish") ? "on" : "off") + " hh " + (ShortcutOn("reachmemodishhh") ? "on" : "off")
                    + ", " + facts + "; " + RmdSince();
            }
            catch (RmGateException) { throw; }
            catch (Exception e) { return "reachmemodish " + what + ": error " + e.GetType().Name + " " + e.Message; }
        }

        static string RmdGateOut(string what, string line)
        {
            if (what == "gatex") throw new RmGateException(line);
            return line;
        }
    }
}
