using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.ObjectComponents;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // platformfpskip (docs/2971, tuning kPlatformFpSkip, on): a Sim steps on or off a platform (a floor one step high) without the footprint of
    // the lane being switched on and off around it. Each switch puts the footprint into the routing map of the lot again: up to ~100 ms on the
    // script thread, twice per crossing. EA needs it only to make others walk around the climbing Sim. The lane stays locked
    // (PortalComponent.LockRoutingLane), and Platform.GetUp / GetDown push the Sims off both ends first. Stairs switch no footprint either.
    // Another Sim may walk through the climbing one for ~2 seconds, as on stairs.
    public static partial class Fixes
    {
        static void ApplyPlatformFpSkip()
        {
            Patch(typeof(PlatformPortalComponent), "OnPortalStart", new Type[] { typeof(Sim) }, typeof(PlatformFpSkipHook), "StartHook", "StartOrig");
        }

        public class PlatformFpSkipHook
        {
            public bool StartHook(Sim s)
            {
                PlatformPortalComponent pc = (PlatformPortalComponent)(object)this;
                Platform p = pc.OwnerPlatformPortalObject;
                if (s == null || p == null || !ShortcutOn("platformfpskip")) return StartOrig(s);
                // EA's OnPortalStart without EnableFootprint / DisableFootprint
                if (s.SimDescription.ToddlerOrBelow)
                {
                    s.PlayRouteFailure();
                    return false;
                }
                if (s.IsDeer) return false;
                PortalComponent.LaneInfo lane;
                if (!pc.GetLaneInfo(s, out lane)) return true;
                CASAgeGenderFlags ags = s.SimDescription.AgeGenderSpecies;
                Vector3 v = p.GetPositionOfSlot(lane.mLaneSlots[1], ags, true) - p.GetPositionOfSlot(lane.mLaneSlots[0], ags, false);
                if (v.IsSimilarTo(Vector3.Zero))
                {
                    s.PlayRouteFailure();
                    return false;
                }
                return v.y > 0f ? p.GetUp(s, lane.mLaneSlots[0], lane.mLaneSlots[1]) : p.GetDown(s, lane.mLaneSlots[0], lane.mLaneSlots[1]);
            }
            public bool StartOrig(Sim s) { return false; }  // receives PlatformPortalComponent.OnPortalStart
        }
    }
}
