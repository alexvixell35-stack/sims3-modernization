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

        // The one object the route may ignore: never a Sim, a crib, an object out of the world, the target of the route or of
        // the Sim's running interaction (the player's target never changes), or a portal object other than a floor piece.
        // floorPiece = its portal component is EA's PlatformPortalComponent (Platforms and the step pieces built from them):
        // a step up onto a floor, no lock, no level change, so a clip through its edge is a clip at a portal (allowed at once).
        // Doors, gates, stairs, ladders, elevators and every other portal class stay never ignored.
        public static bool Ignorable(bool isSim, bool portal, bool floorPiece, bool crib, bool inWorld, bool isTarget)
        {
            return !isSim && (!portal || floorPiece) && !crib && inWorld && !isTarget;
        }

        // The grace before the step: none for a floor piece (a portal: clipping at once), else the shared 2-3 s.
        public static int GraceMs(bool floorPiece, int graceMs)
        {
            return floorPiece ? 0 : graceMs;
        }

        // A candidate spot's height is EA's floor query on the Sim's level (World.SnapToFloor: the floor, plus EA's 0.1875 m on
        // a Platform). It is walkable from where he stands when it is within one Platform step of his height.
        public const float kFloorStepM = 0.25f;

        // The target rule's one exception (docs/2245): a bed or tent (EA's Bed, tents included) that is the target of a running
        // sleep interaction (EA's ISleeping). The Sim lies down inside its footprint, and a Sim left standing there (a tent below
        // ground) has no start EA's planner can leave from; the step only walks him out of it, then EA plans to it again.
        public static bool KeepTarget(bool isTarget, bool sleeping, bool bed)
        {
            return isTarget && !(sleeping && bed);
        }

        public static bool Walkable(float spotY, float simY)
        {
            float d = spotY - simY;
            return d <= kFloorStepM && d >= -kFloorStepM;
        }

        // A spot is free of the object when it is outside its footprints, or, for a floor piece, on its top (EA's IsOnPlatform
        // at that spot: the Platform's top is its walking surface).
        public static bool Free(bool inside, bool floorPiece, bool onTop)
        {
            return !inside || (floorPiece && onTop);
        }

        // The Sim stands below the walking surface EA gives his own spot (on a Platform, its top): he is "inside" the floor piece
        // only by height. Logged and counted; the step out then goes on top or beside it, whichever is nearer.
        public const float kSunkM = 0.1f;

        public static bool Sunk(bool floorPiece, float floorY, float simY)
        {
            return floorPiece && floorY - simY > kSunkM;
        }

        // Before the grace: the level refresh (levelpin's native, docs/699) when it cleared a route pin (code 1 or 2) re-plans
        // the route at once; any other code (0 not pinned, < 0 no native) goes on to the step out.
        public static bool RefreshReplans(int code)
        {
            return code >= 1;
        }

        // The step out: a short route with only that object ignored, to the nearest spot just outside its footprints. Its end
        // must be within kStepMaxM of the Sim, outside the object's footprints, on no Sim and in no crib. Then the step is
        // walked and the route is planned again with nothing ignored (EA's own plan from the free spot).
        public const float kStepMaxM = 1.5f;
        public const int kStepPlans = 8;  // at most this many candidate spots are planned to, nearest first
        public static readonly float[] kStepRadii = { 0.35f, 0.6f, 0.85f, 1.1f, 1.3f, 1.5f };
        public const int kStepDirs = 8;

        // endInside: the end is not Free (see Free) of the object.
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
