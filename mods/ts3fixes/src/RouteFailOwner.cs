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
    // Siblings left as leads: ReplanRouteInterruptAction.PerformAction and ObstacleEncounteredRouteInterruptAction
    // (forced initial replan) pass the raw key of a Replan() result to PlayRouteFailureIfAppropriate.
    // Counters [9010] keys rewritten in DoRouteFailureBehavior, [9011] keys rewritten in GetRouteFailPath, [9012]
    // household / selected skipped (hh off), [9013] errors; 9014-9019 spare.
    public static partial class Fixes
    {
        const int kRfo = 9010;

        static void ApplyRouteFailOwner()
        {
            if (!Instantiator.kRouteFailOwner) return;
            bool ok = Patch(typeof(SimRoutingComponent), "DoRouteFailureBehavior", new Type[] { typeof(Route) }, typeof(RfoHook), "FailHook", "FailOrig");
            TunedLog("kRouteFailOwner", ok, "routefailowner hook (SimRoutingComponent.DoRouteFailureBehavior; GetRouteFailPath rides RouteFixes.cs)");
        }

        // r's blocker key rewritten to its owner's id when only the complement names an object; slot = counter to bump
        static void RfoDecode(Sim sim, Route r, int slot)
        {
            if (r == null || !ShortcutOn("routefailowner")) return;
            int[] c = PatchCounters();
            try
            {
                RoutePlanResult res = r.PlanResult;
                ulong key = res.mBlockerObjectId;
                if (key == 0) return;
                bool comp;
                GameObject o = BlockerOwner(key, out comp);
                ulong id = RouteFailOwnerCore.Rewrite(key, o != null, comp, o != null ? o.ObjectId.Value : 0);
                if (id == key) return;
                if (sim != null && HouseholdExempt(sim) && !ShortcutOn("routefailownerhh")) { c[kRfo + 2]++; return; }
                res.mBlockerObjectId = id;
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
