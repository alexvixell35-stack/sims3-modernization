namespace Ts3Fixes
{
    // Rules of rslotfull, rslotclaim and rslotnear (docs/981), checked offline by tools/selftest/rslot. No game types.
    public static class RouteSlotCore
    {
        // EA's part weights in SimRoutingComponent.PlanToUnusedPart [verified, decompiled], in EA's test order: a part in use,
        // a part another Sim is walking to, the preferred part, any other free part. The planner takes the highest-weighted
        // goal it can reach (docs/99 §4.1, docs/98 §8.4); distance only breaks ties.
        public const float kInUse = 0f, kClaimed = 250f, kPreferred = 1000f, kFree = 500f;

        public static float Weight(bool inUse, bool claimed, bool preferred)
        {
            if (inUse) return kInUse;
            if (claimed) return kClaimed;  // EA tests the claim before the preference: a claimed preferred part weighs 250
            return preferred ? kPreferred : kFree;
        }

        // rslotfull: every part of the list holds a Sim and none holds the walker itself. EA computes "some part has a
        // weight above 0" in PlanToUnusedPart and never reads it, so it plans and walks anyway.
        public static bool Full(int parts, int inUse, bool walkerInPart)
        {
            return parts > 0 && inUse >= parts && !walkerInPart;
        }

        // a walking Sim claims a part when its plan ends on one of the part's slots: the same slot name and the plan's end
        // within 0.5 m of that slot of this object (EA's own after-walk test in RouteToUnusedPart compares the place too).
        public const float kClaimTol2 = 0.25f;

        public static bool Claims(bool sameSlot, float dist2)
        {
            return sameSlot && dist2 >= 0f && dist2 <= kClaimTol2;  // NaN: no claim
        }

        // rslotclaim acts when its claim answer for a part differs from EA's (the walker's own walk, a Sim filed under
        // another piece of a seating group, a Sim walking to a same-named slot of another piece).
        public static bool Differs(bool eaClaimed, bool claimed) { return eaClaimed != claimed; }

        // rslotclaim's change of the planner's choice: true when the part's weight moves.
        public static bool MovesWeight(bool inUse, bool eaClaimed, bool claimed, bool preferred)
        {
            return Weight(inUse, eaClaimed, preferred) != Weight(inUse, claimed, preferred);
        }

        // rslotlist: a slot list without a preferred slot leaves out the slots other Sims walk to while one is left
        public static bool ListFilter(int slots, int claimed, bool preferredSet)
        {
            return !preferredSet && claimed > 0 && claimed < slots;
        }

        // rslothide: one plan to every free part pays only with two or more (one part is EA's single plan)
        public static bool HideOnePlan(int freeParts) { return freeParts >= 2; }

        // rslotnear: a bed's preferred side that EA took only because it is the nearest by air from where the Sim stands
        // (GetPartClosestToHit with no click point) is dropped for the Sim's own picks, so the planner takes the nearest side
        // it can walk to. A click on a side (directed, or a preference that is not the nearest by air) stays.
        public static bool NearDrop(bool bed, bool directed, bool preferredIsAirNearest, int freeParts)
        {
            return bed && !directed && preferredIsAirNearest && freeParts >= 2;
        }
    }
}
