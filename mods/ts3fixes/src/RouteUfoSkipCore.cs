namespace Ts3Fixes
{
    // Pure decisions of routeufoskip (RouteUfoSkip.cs, docs/894); offline check tools/selftest/routeufoskip.
    public static class RouteUfoSkipCore
    {
        public const int kEa = 0, kSkip = 1, kHhExempt = 2;

        // EA's SetRouteOptions asks Sim.GetOwnedAndUsableVehicle(LotHome, false, false, false, true) only to test the answer
        // for CarUFO. Skip that search when the call is exactly that one and no CarUFO can exist; else EA's call.
        public static int Decide(bool inSetRouteOptions, bool lotIsHome, bool addPending, bool allowBikes, bool ignoreCanDrive,
            bool allowUfo, bool ufoMayExist, bool householdExempt)
        {
            if (!inSetRouteOptions || !lotIsHome || addPending || allowBikes || ignoreCanDrive || !allowUfo) return kEa;
            if (ufoMayExist) return kEa;
            return householdExempt ? kHhExempt : kSkip;
        }

        // "Is there any CarUFO?" One world count is trusted for `life` ticks; a CarUFO startup (gen bump) at once makes the
        // answer "may exist" until the next count. Unknown (no count yet, clock went back, expired) means: count again.
        public sealed class Presence
        {
            int mCount = -1, mGen;
            long mAt;
            public bool NeedCount(long now, long life) { return mCount < 0 || now < mAt || now - mAt >= life; }
            public void Counted(int count, long now, int gen) { mCount = count < 0 ? 0 : count; mAt = now; mGen = gen; }
            public bool MayExist(int gen) { return mCount != 0 || gen != mGen; }
            public void Forget() { mCount = -1; }
        }
    }
}
