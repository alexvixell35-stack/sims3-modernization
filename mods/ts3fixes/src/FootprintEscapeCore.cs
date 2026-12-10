namespace Ts3Fixes
{
    // Game-independent rules of footprintescape / footprintescapehh (FootprintEscape.cs, docs/660 §7). Checked offline by
    // tools/selftest/footprintescape.
    public static class FootprintEscapeCore
    {
        public const int kNone = 0, kWould = 1, kExempt = 2, kGo = 3;

        // Scope: footprintescape = Sims the player does not control; footprintescapehh adds household and selected Sims and
        // works only with footprintescape on. Base off: every case counts as "would".
        public static int Scope(bool kind, bool player, bool on, bool hhOn)
        {
            if (!kind) return kNone;
            if (!on) return kWould;
            if (player) return hhOn ? kGo : kExempt;
            return kGo;
        }

        // The case: a no-path plan whose blocker is a live object's footprint that holds the Sim's own spot.
        public static bool Kind(bool noPath, bool objectBlocker, bool ownerLive, bool inside)
        {
            return noPath && objectBlocker && ownerLive && inside;
        }

        // The one object the route may ignore: never a Sim, a portal (doors, stairs, ladders), a crib, an object out of the
        // world, or the target of the route or of the Sim's running interaction (the player's target never changes).
        public static bool Ignorable(bool isSim, bool portal, bool crib, bool inWorld, bool isTarget)
        {
            return !isSim && !portal && !crib && inWorld && !isTarget;
        }

        // The step out: a short route with only that object ignored, to the nearest spot just outside its footprints. Its end
        // must be within kStepMaxM of the Sim, outside the object's footprints, on no Sim and in no crib. Then the step is
        // walked and the route is planned again with nothing ignored (EA's own plan from the free spot).
        public const float kStepMaxM = 1.5f;
        public const int kStepPlans = 8;  // at most this many candidate spots are planned to, nearest first
        public static readonly float[] kStepRadii = { 0.35f, 0.6f, 0.85f, 1.1f, 1.3f, 1.5f };
        public const int kStepDirs = 8;

        public static bool Step(bool planned, float endDist, bool endInside, bool endOnSim, bool endInCrib)
        {
            return planned && endDist <= kStepMaxM + 0.05f && !endInside && !endOnSim && !endInCrib;
        }

        // candidate i (0 .. kStepRadii.Length * kStepDirs - 1), nearest ring first: offset (dx, dz) from the Sim
        public static void StepOffset(int i, out float dx, out float dz)
        {
            float r = kStepRadii[i / kStepDirs];
            double a = (i % kStepDirs) * (2.0 * System.Math.PI / kStepDirs) + ((i / kStepDirs) % 2) * (System.Math.PI / kStepDirs);
            dx = (float)(r * System.Math.Cos(a));
            dz = (float)(r * System.Math.Sin(a));
        }

        // One try per Sim and object in kCoolMs of real time (no grace on every replan of the same stuck spot).
        public const int kCoolMs = 30000;

        public static bool Cooling(bool tried, int now, int last)
        {
            return tried && unchecked(now - last) >= 0 && unchecked(now - last) < kCoolMs;
        }
    }
}
