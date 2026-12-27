using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // routefailblocker (docs/2096): a Sim whose way is blocked reacts at once instead of walking off first. [verified, decompiled]
    // A failed plan names the footprint in the way. For a footprint that blocks only some walkers (the edge of a platform, a boat)
    // the native side files it under the owner's id with all bits turned, and gives its place counted from the lot's corner
    // (docs/107 §3.1). SimRoutingComponent.DoRouteFailureBehavior takes both as they are: no object has that id, and the place is
    // in the corner of the map, so "another lot" is in the way. EA then walks the Sim to the lot's entry
    // (Lot.PlanToLot) and only there shows the route failure; an order given meanwhile leaves no reaction at all.
    // Fix: turn the id back, and take the owner's own place, before EA reads them.
    // Counter: [63012] ids turned back.
    public static partial class Fixes
    {
        static void ApplyRouteFailBlocker()
        {
            Patch(typeof(SimRoutingComponent), "DoRouteFailureBehavior", new Type[] { typeof(Route) }, typeof(RfbHook), "FailHook", "FailOrig");
        }

        static void RfbDecode(Route r)
        {
            RoutePlanResult p = r.PlanResult;
            if (p.mBlockerObjectId == 0 || GameObject.GetObject(new ObjectGuid(p.mBlockerObjectId)) != null) return;
            GameObject owner = GameObject.GetObject(new ObjectGuid(~p.mBlockerObjectId)) as GameObject;
            if (owner == null) return;
            p.mBlockerObjectId = ~p.mBlockerObjectId;
            p.mBlockerLocation = owner.Position;
            r.PlanResult = p;
            PatchCounters()[63012]++;
        }

        public class RfbHook
        {
            public void FailHook(Route r)
            {
                if (ShortcutOn("routefailblocker")) RfbDecode(r);
                FailOrig(r);
            }
            public void FailOrig(Route r) { }  // receives SimRoutingComponent.DoRouteFailureBehavior's original body
        }
    }
}
