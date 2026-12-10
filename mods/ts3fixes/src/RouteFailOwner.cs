using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // routefailowner / routefailownerhh (kRouteFailOwner / kRouteFailOwnerHousehold, default off; docs/660 §6 lead).
    // [verified, ilspycmd SimRoutingComponent.DoRouteFailureBehavior / GetRouteFailPath / PlayRouteFailureIfAppropriate /
    // ShouldPlayRouteFail] A no-path plan's mBlockerObjectId is the footprint record's key; a record whose class mask is not
    // all ones is keyed by the complement of its owner's id (docs/660, GhostFootprint.cs BlockerOwner). EA's route-fail
    // behaviour reads the raw key three times: GetRouteFailPath plans the Sim to 1-3 m of the blocker object only when
    // GameObject.GetObject(key) is not null, DoRouteFailureBehavior turns the Sim to face the object's PositionOnFloor, and
    // PlayRouteFailureIfAppropriate shows the blocker's thumbnail in the balloon (and skips the show for an NPC blocked by a
    // Sim). With a complemented key all three see "no object": the Sim walks to the blocker location instead (or not at all
    // when none was given), the balloon has no thumbnail, and an NPC blocked by a Sim plays the route-fail show EA meant to
    // skip. Switch on: at the start of DoRouteFailureBehavior, and in GetRouteFailPath (the second pass plans again and gets
    // a fresh key), a key that names no object while its complement does is rewritten to the owner's id, the way EA itself
    // rewrites the blocker to the locked door it picked. A key that names an object, or neither form (a ghost entry,
    // ghostfootprint), is untouched. Household and selected Sims only with routefailownerhh (EA's route-fail for them).
    // Works with: ghostfootprint (reads the key at plan time, before this), routefail / gohere lines (BlockerOwner resolves
    // the rewritten key directly), failreplan (an unseen townie's GetRouteFailPath still returns null first).
    // Siblings (same switches): ReplanRouteInterruptAction.PerformAction and ObstacleEncounteredRouteInterruptAction.PerformAction
    // (forced initial replan) hand the raw key of a failed Replan() straight to PlayRouteFailureIfAppropriate [verified,
    // decompiled]: no thumbnail, and the NPC-blocked-by-a-Sim skip misses. Switch on at load: a failed Sim Replan's result
    // (RouteBackoff.cs ReplanHook tail, after ghostfootprint / routefaillog read the raw key) and the route's stored
    // PlanResult carry the owner's id. Every other mBlockerObjectId reader in EA's gameplay code is one of these four
    // (sweep: grep mBlockerObjectId over the decompiled code, 2026-12-10; ChairDining / ChairBarStool only write it).
    // Counters [9010] keys rewritten in DoRouteFailureBehavior, [9011] keys rewritten in GetRouteFailPath, [9012]
    // household / selected skipped (hh off), [9013] errors, [9014] keys rewritten in a failed Replan; 9015-9019 spare.
    public static partial class Fixes
    {
        const int kRfo = 9010;

        static void ApplyRouteFailOwner()
        {
            if (!Instantiator.kRouteFailOwner) return;
            bool ok = Patch(typeof(SimRoutingComponent), "DoRouteFailureBehavior", new Type[] { typeof(Route) }, typeof(RfoHook), "FailHook", "FailOrig");
            sRfoReplan = true;  // the Replan tail (RouteBackoff.cs ReplanHook) reads it; nothing runs there when off at load
            TunedLog("kRouteFailOwner", ok, "routefailowner hook (SimRoutingComponent.DoRouteFailureBehavior; GetRouteFailPath rides RouteFixes.cs, Replan rides RouteBackoff.cs)");
        }

        static bool sRfoReplan;

        // res's blocker key rewritten to its owner's id when only the complement names an object; false: left as it was
        static bool RfoKey(Sim sim, ref RoutePlanResult res)
        {
            ulong key = res.mBlockerObjectId;
            if (key == 0) return false;
            bool comp;
            GameObject o = BlockerOwner(key, out comp);
            ulong id = RouteFailOwnerCore.Rewrite(key, o != null, comp, o != null ? o.ObjectId.Value : 0);
            if (id == key) return false;
            if (sim != null && HouseholdExempt(sim) && !ShortcutOn("routefailownerhh")) { PatchCounters()[kRfo + 2]++; return false; }
            res.mBlockerObjectId = id;
            return true;
        }

        // from RouteBackoff.cs ReplanHook: a Sim's failed Replan answers with the owner's id, in its result and its stored PlanResult
        static RoutePlanResult RfoReplan(ScriptCore.Route route, RoutePlanResult r)
        {
            if (!sRfoReplan || r.mType == RoutePlanResultType.Succeeded || r.mBlockerObjectId == 0 || !ShortcutOn("routefailowner")) return r;
            try
            {
                Sim sim = LfsFollower(route);
                ulong raw = r.mBlockerObjectId;
                if (sim == null || !RfoKey(sim, ref r)) return r;
                RoutePlanResult st = route.PlanResult;
                if (st.mBlockerObjectId == raw) { st.mBlockerObjectId = r.mBlockerObjectId; route.PlanResult = st; }
                PatchCounters()[kRfo + 4]++;
            }
            catch (Exception) { PatchCounters()[kRfo + 3]++; }
            return r;
        }

        // r's blocker key rewritten to its owner's id when only the complement names an object; slot = counter to bump
        static void RfoDecode(Sim sim, Route r, int slot)
        {
            if (r == null || !ShortcutOn("routefailowner")) return;
            int[] c = PatchCounters();
            try
            {
                RoutePlanResult res = r.PlanResult;
                if (!RfoKey(sim, ref res)) return;
                r.PlanResult = res;
                c[slot]++;
            }
            catch (Exception) { c[kRfo + 3]++; }
        }

        public class RfoHook : SimRoutingComponent
        {
            public void FailHook(Route r)
            {
                RfoDecode(OwnerSim, r, kRfo);
                FailOrig(r);
            }
            public void FailOrig(Route r) { }  // receives SimRoutingComponent.DoRouteFailureBehavior
        }
    }
}
