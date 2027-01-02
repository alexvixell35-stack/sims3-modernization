namespace Ts3Fixes
{
    // Game-independent rules of DoorSeat.cs (doorseat / doorseathh, docs/686 §39), checked offline by tools/selftest/doorseat.
    //
    // A dining chair (or bar stool) next to a door or arch: before the Sim sits, the game tests whether the chair may pull
    // out (CanScootBack, a chair at a table) or whether its feet area is free (CanEnableFeetFootprint, a chair on its own)
    // with World.TestObjectPlacement, the build-mode placement test. That test also refuses the door's keep-clear area,
    // which only keeps furniture from being placed in a doorway; a Sim may sit there. The rules here say which refused
    // tests are retried with the door allowed, and for whom.
    public static class DoorSeatCore
    {
        public const int kNone = 0, kWould = 1, kExempt = 2, kGo = 3;

        // A refused seat test is a case when the game refused it for a Sim about to sit (the build-mode and load-time calls
        // pass no Sim and keep the game's answer) and a door or arch stands within reach of the chair.
        public static bool Kind(bool eaResult, bool hasSim, int doorsNear)
        {
            return !eaResult && hasSim && doorsNear > 0;
        }

        // Scope: doorseat covers Sims the player does not control, doorseathh household and selected Sims; each stands alone.
        // With both off every case counts as "would". Humans only (a pet never sits on a dining chair).
        // seatsnaphh (Rodney 2026-11-28): a household, selected or unknown-scope Sim is teleported onto a seat only when nobody can see it at
        // BOTH points, where it stands and the seat slot (the camsafe household test: off screen, away from the camera). Either seen: no teleport,
        // the game's own walk. NPCs are not asked here (their snap is faded when seen, as built).
        public static bool HhSnapOk(bool on, bool sourceSeen, bool destSeen) { return on && !sourceSeen && !destSeen; }

        public static int Decide(bool kind, bool human, bool player, bool on, bool hhOn)
        {
            if (!kind) return kNone;
            if (!human) return kExempt;
            if (!on && !hhOn) return kWould;
            if (player) return hhOn ? kGo : kExempt;
            return on ? kGo : kWould;
        }

        // Where a point lies against a door: f along the door's forward vector (through the opening), s along its side
        // (along the wall), both in metres from the door's centre. (dx, dz) = point - door, (fx, fz) = the door's forward.
        public static void DoorLocal(float dx, float dz, float fx, float fz, out float f, out float s)
        {
            float n = (float)System.Math.Sqrt(fx * fx + fz * fz);
            if (n < 1e-4f) { f = 0f; s = 0f; return; }
            fx /= n; fz /= n;
            f = dx * fx + dz * fz;
            s = dx * -fz + dz * fx;
        }

        // The door's keep-clear area as the probe reports it: in front of or behind the opening (|f| <= depth) and no
        // farther along the wall than half the door's width plus margin. A report label, not a rule of the fix.
        public static bool InClearArea(float f, float s, float halfWidth, float depth)
        {
            return System.Math.Abs(f) <= depth && System.Math.Abs(s) <= halfWidth;
        }

        // The doors the retry may allow: within reach of the chair (flat distance) and on its level.
        public static bool DoorNear(float flat, float dy, float reach)
        {
            return flat <= reach && System.Math.Abs(dy) <= 1f;
        }

        // Flat distance from a point (dx, dz from the opening's centre) to the opening: a segment of half width `half` on the
        // wall line, whose normal is (nx, nz). doorseatopen (docs/737).
        public static float OpeningDist(float dx, float dz, float nx, float nz, float half)
        {
            float l = (float)System.Math.Sqrt(nx * nx + nz * nz);
            if (l < 1e-4f) return float.MaxValue;
            nx /= l; nz /= l;
            float across = dx * nx + dz * nz, along = System.Math.Abs(dx * -nz + dz * nx) - half;
            if (along < 0f) along = 0f;
            return (float)System.Math.Sqrt(across * across + along * along);
        }

        // Retry outcome: the first door that alone makes the test pass is the one allowed. None = the game's answer stays
        // (a wall, another object or a Sim refuses the chair too).
        public static int FirstPass(bool[] passWithDoor, int n)
        {
            for (int i = 0; i < n && i < passWithDoor.Length; i++) if (passWithDoor[i]) return i;
            return -1;
        }
    }
}
// mutant: ["placement test without a Sim retried","return !eaResult && hasSim && doorsNear > 0;","return !eaResult && doorsNear > 0;"]
// mutant: ["household without the hh switch","if (player) return hhOn ? kGo : kExempt;","if (player) return kGo;"]
// mutant: ["pet seated","if (!human) return kExempt;",""]
// mutant: ["seen household Sim snapped","return on && !sourceSeen && !destSeen;","return on && !sourceSeen;"]
// mutant: ["door on another level","return flat <= reach && System.Math.Abs(dy) <= 1f;","return flat <= reach;"]
