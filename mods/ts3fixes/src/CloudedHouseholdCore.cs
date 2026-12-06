namespace Ts3Fixes
{
    // docs/376 §11.2-§11.3 and §11.6 (Rodney 2026-12-05 additions), switch kCloudedHouseholdPlan (default off, needs cloudedborn).
    // Pure rules, no game types, so tools/selftest/cloudedhousehold runs them offline. CloudedHousehold.cs applies them live.
    //   GC-10: a household-scope reference to a lot is held when the lot is near or planned; far + unplanned is forgotten only under
    //   memory pressure (§11.6 point 4); unknown scope = near (hold). An already clouded lot that is near or planned pages in.
    //   Route-through (§11.6 point 2): a household-scope Sim's route through a clouded lot pages that lot in; NPCs keep route-around.
    //   Camera fly-over (§11.6 point 3): the camera eye or its target near a clouded lot pages it in.
    //   GC-12: an NPC's preferred car does not pin its lot (EA picks another car or none); a car reserved right now still pins.
    public static class CloudedHouseholdCore
    {
        public const int kHold = 0, kForget = 1, kPageIn = 2;
        static readonly string[] sNames = { "hold", "forget", "pagein" };
        public static string Name(int v) { return v >= 0 && v < sNames.Length ? sNames[v] : "verdict " + v; }

        // scopeKnown false = unknown scope = near. planned: queued interaction, promised wish, accepted opportunity, route or travel,
        // job or school, event at the lot, going home. activeHome: the active household's home lot (never clouds). memTight: the
        // memory gate; not tight = household lots stay as they are. clouded: the lot is already out.
        public static int Verdict(bool scopeKnown, bool near, bool planned, bool activeHome, bool memTight, bool clouded)
        {
            if (!scopeKnown || near || planned || activeHome) return clouded ? kPageIn : kHold;
            if (!memTight) return kHold;   // far + unplanned + memory fine: nothing changes (an out lot stays out, a loaded one stays)
            return clouded ? kHold : kForget;
        }

        // the 12-04 route-around (Atlas P1 crossing gate) applies to a Sim only when it is not household scope or this switch is off
        public static bool RouteAroundApplies(bool householdScope, bool planOn) { return !(planOn && householdScope); }

        // GC-12: does a vehicle pin its lot? ownerPlayer: some owner description is household scope (or unknown);
        // reservedNow: a live Sim has it reserved (a use in progress).
        public static bool CarPins(bool planOn, bool ownerPlayer, bool reservedNow) { return !planOn || ownerPlayer || reservedNow; }

        public static bool CameraNear(float eyeDist, float targetDist, float farM) { return eyeDist < farM || targetDist < farM; }

        // segment (ax,az)-(bx,bz) against the box [x0,x1] x [z0,z1] grown by pad; Liang-Barsky clip. A lot's box is the bounding
        // box of its four corners: a rotated lot gets a bigger box, so more page-ins, never fewer (household safe).
        public static bool SegHitsBox(float ax, float az, float bx, float bz, float x0, float z0, float x1, float z1, float pad)
        {
            x0 -= pad; z0 -= pad; x1 += pad; z1 += pad;
            float dx = bx - ax, dz = bz - az, t0 = 0f, t1 = 1f;
            float[] p = { -dx, dx, -dz, dz };
            float[] q = { ax - x0, x1 - ax, az - z0, z1 - az };
            for (int i = 0; i < 4; i++)
            {
                if (p[i] == 0f) { if (q[i] < 0f) return false; continue; }
                float t = q[i] / p[i];
                if (p[i] < 0f) { if (t > t1) return false; if (t > t0) t0 = t; }
                else { if (t < t0) return false; if (t < t1) t1 = t; }
            }
            return true;
        }
    }
}
