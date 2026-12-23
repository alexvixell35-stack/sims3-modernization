namespace Ts3Fixes
{
    // Game-independent rule of StandWaitMutual.cs (docs/12239), checked offline by tools/selftest/standwaitmutual.
    public static class StandWaitMutualCore
    {
        public const int kNone = 0, kGo = 1, kWould = 2, kKept = 3;

        public struct Case
        {
            public bool PlanOk;       // the wait's route has a plan (a failed one is standwaitfix's)
            public bool Toddler;      // a toddler walks: the game's wait stays
            public bool Others;       // something that is not a Sim or pet is in the way
            public bool AtEnd;        // a Sim stands at the route's end
            public bool Partner;      // the walker's own interaction partner is in the way
            public int OnWay;         // Sims and pets on the way
            public int Held;          // of them: on a walk of their own, and standing in it
            public bool NearPortal;   // the walker or one of them is near a portal
            public float ElapsedMin, GraceMin;
        }

        // Is the wait past the point where the walk goes on: at once near a portal, elsewhere after the shared grace.
        public static bool Due(bool nearPortal, float elapsedMin, float graceMin) { return nearPortal || elapsedMin >= graceMin; }

        public static int Decide(bool on, Case k)
        {
            if (!k.PlanOk || k.OnWay <= 0 || k.Held <= 0) return kNone;
            if (!Due(k.NearPortal, k.ElapsedMin, k.GraceMin)) return kNone;
            if (k.Toddler || k.Others || k.AtEnd || k.Partner) return kKept;
            return on ? kGo : kWould;
        }

        // Moved less than this since the last cycle (about 1.6 sim-minutes) = it stands. 0.1 m is our own number.
        public const float kStoodM = 0.1f;
        public static bool Stood(float dx, float dy, float dz) { return dx * dx + dy * dy + dz * dz < kStoodM * kStoodM; }
    }
}
