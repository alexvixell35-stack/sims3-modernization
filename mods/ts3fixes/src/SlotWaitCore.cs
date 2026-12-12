namespace Ts3Fixes
{
    // slotwait's rules (SlotWait.cs, docs/2008), no game types so the self-test (tools/selftest/slotwait) runs them offline.
    public static class SlotWaitCore
    {
        public const int kKeep = 0, kUse = 1, kWould = 2, kExempt = 3;
        public const float kDestRadius = 0.6f;  // the game's own "at the destination" radius (DestinationObstructedRouteInterruptAction)

        // A blocked obstacle-wait cycle. endToGoal: metres from the route's planned end (its last good plan's end point, kept
        // when the wait began) to the approximate destination the other checks scan (for a slot route: the object's centre).
        // hasEnd: that end point was read. occupants: Sims other than the waiter within kDestRadius of the planned end.
        // kUse = those Sims count as standing at the destination (pushed with the game's rules, no pass into them).
        public static int Decide(bool hasEnd, float endToGoal, int occupants, bool fixOn, bool inScope)
        {
            if (!hasEnd || endToGoal <= kDestRadius || occupants <= 0) return kKeep;  // the 0.6 m scan of the goal already sees them
            if (!fixOn) return kWould;
            return inScope ? kUse : kExempt;
        }

        // standwaitdead's clip check (StandWaitDead.cs, not on main yet; docs/2008 §3): also look for a Sim (and a crib) at the route's end, besides the approximate goal. Only
        // with slotwait on for this waiter; off = the check exactly as before (the approximate goal alone).
        public static bool CheckEnd(bool fixOn, bool inScope)
        {
            return fixOn && inScope;
        }

        // The point a "Sim on the route's end" check looks at: the current plan's end when the plan holds one, else the end
        // kept when the wait began (switch on and in scope), else the approximate destination (the game's answer when off).
        // 0 = current plan's end, 1 = kept end, 2 = approximate destination.
        public static int EndSource(bool planOk, bool planEndRead, bool keptEnd, bool fixOn, bool inScope)
        {
            if (planOk && planEndRead) return 0;
            if (keptEnd && fixOn && inScope) return 1;
            return 2;
        }
    }
}
