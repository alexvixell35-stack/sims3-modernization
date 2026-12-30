using System;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // viewsmall (docs/12616), ON by default (EA intent). No tuning change.
    // [verified, decompiled] ViewObjects.CreateRouteToObject and PhotographableUtil.GetRouteForTakePhoto plan a ring round the object with
    // ForcePhysicsBasedRaycast: a place counts only when a ray from eye height hits the object. [verified, game run] For stones, gems, metals,
    // wildflowers and small animals that ray never succeeds, so every such plan ends without a goal and the Sim gives up.
    // Fix: a plan that ended without a goal or a path is made once more without the ray, in the object's own room when it lies on a lot (so
    // nobody looks through a wall). EA does the same in InventingSkill's detonate route. A plan that succeeded is not touched.
    // Counters: [120976] would, [120977] done, [120978] errors, [120979] no way there either. Checks: ViewSmallChecks.cs.
    public static partial class Fixes
    {
        const int kVwsWould = 120976;

        internal static bool VwsBlind(RoutePlanResultType t)
        {
            return t == RoutePlanResultType.FailedBecauseNoDestinationSpecified || t == RoutePlanResultType.FailedBecauseNoPathToDestination;
        }

        static void VwsAgain(Route r, IGameObject o)
        {
            if (r == null || o == null || !VwsBlind(r.PlanResult.mType)) return;
            Lot lot = o.LotCurrent;
            if (lot == null) return;
            PatchCounters()[kVwsWould]++;
            if (!ShortcutOn("viewsmall")) return;
            r.SetOption(Route.RouteOption.ForcePhysicsBasedRaycast, false);
            if (!lot.IsWorldLot) r.SetValidRooms(lot.LotId, new int[1] { o.RoomId });
            PatchCounters()[r.Plan().Succeeded() ? kVwsWould + 1 : kVwsWould + 3]++;
        }

        public static class VwsViewHook
        {
            public static Route ViewHook(Sim actor, IGameObject objectToView, float fMinDistanceFromObjectToView, float fMaxDistanceFromObjectToView)
            {
                Route r = ViewOrig(actor, objectToView, fMinDistanceFromObjectToView, fMaxDistanceFromObjectToView);
                VwsAgain(r, objectToView);
                return r;
            }
            public static Route ViewOrig(Sim actor, IGameObject objectToView, float fMinDistanceFromObjectToView, float fMaxDistanceFromObjectToView) { return null; } // receives ViewObjects.CreateRouteToObject
        }

        public static class VwsPhotoHook
        {
            public static Route PhotoHook(Sim actor, GameObject target, float minRadius, float maxRadius, float coneAngle)
            {
                Route r = PhotoOrig(actor, target, minRadius, maxRadius, coneAngle);
                VwsAgain(r, target);
                return r;
            }
            public static Route PhotoOrig(Sim actor, GameObject target, float minRadius, float maxRadius, float coneAngle) { return null; } // receives PhotographableUtil.GetRouteForTakePhoto
        }

        static void ApplyViewSmall()
        {
            Patch(typeof(ViewObjects), "CreateRouteToObject", new Type[] { typeof(Sim), typeof(IGameObject), typeof(float), typeof(float) }, typeof(VwsViewHook), "ViewHook", "ViewOrig");
            Patch(typeof(PhotographableUtil), "GetRouteForTakePhoto", new Type[] { typeof(Sim), typeof(GameObject), typeof(float), typeof(float), typeof(float) }, typeof(VwsPhotoHook), "PhotoHook", "PhotoOrig");
            AppliedLog().Add("viewsmall: a look at something the sight ray never hits is planned again without it (docs/12616)");
        }
    }
}
