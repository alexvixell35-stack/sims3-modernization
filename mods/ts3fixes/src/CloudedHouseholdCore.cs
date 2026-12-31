namespace Ts3Fixes
{
    // docs/376 §11.2-§11.3 and §11.6 (Rodney 2026-12-05 additions), switch kCloudedHouseholdPlan (default off, needs cloudedborn).
    // Pure rules, no game types, so tools/selftest/cloudedhousehold runs them offline. CloudedHousehold.cs applies them live.
    //   GC-10 forget (a far household reference cancelled under memory pressure) removed 12-10: household Sims stay untouched.
    //   Route-through (§11.6 point 2): a household-scope Sim's route through a clouded lot pages that lot in; NPCs keep route-around.
    //   Camera fly-over (§11.6 point 3): the camera eye or its target near a clouded lot pages it in.
    //   GC-12: an NPC's preferred car does not pin its lot (EA picks another car or none); a car reserved right now still pins.
    public static class CloudedHouseholdCore
    {
        // the 12-04 route-around (Atlas P1 crossing gate) applies to a Sim only when it is not household scope or this switch is off
        public static bool RouteAroundApplies(bool householdScope, bool planOn) { return !(planOn && householdScope); }

        // GC-12: does a vehicle pin its lot? ownerPlayer: some owner description is household scope (or unknown);
        // reservedNow: a live Sim has it reserved (a use in progress).
        public static bool CarPins(bool planOn, bool ownerPlayer, bool reservedNow) { return !planOn || ownerPlayer || reservedNow; }

        // HpNpcCars: an NPC's EA-spawned car goes only when the Sim is a known NPC (not household, selected or unknown scope; not
        // carried / carrying), its home is clouded, it is unseen, not on the active lot and not near the selected Sim
        public static bool NpcCarDrop(bool player, bool homeClouded, bool odd, bool unseen, bool onActiveLot, bool nearSelected)
        {
            return !player && homeClouded && !odd && unseen && !onActiveLot && !nearSelected;
        }

        public static bool CameraNear(float eyeDist, float targetDist, float farM) { return eyeDist < farM || targetDist < farM; }

        // route read for one household-scope Sim (HpScanBegin, hhplan-1209): kReadSim / kReadVehicle = read that route's segments,
        // kBlind = hold every lot near the Sim. A Sim seated in a vehicle (own car, taxi, carpool, boat) is carried by the vehicle's
        // route (NPC and service cars) or by the Sim's own (own car, taxi: IL 1.69); any other vehicle (vehDriven) that is not
        // routing (carpool, service car, food truck, boat, bike), and a vehicle with no readable route on either side, are blind, never skipped. A Sim on foot routes itself.
        public const int kReadSim = 1, kReadVehicle = 2, kBlind = 4;
        public static int RoutePlan(bool simRouting, int simSegs, bool inVehicle, bool vehRouting, int vehSegs, bool vehDriven = true)
        {
            int r = 0;
            if (simRouting) r |= simSegs > 0 ? kReadSim : kBlind;
            // own car and taxi: the Sim's own route carries the whole drive and the car's component never routes (IL 1.69, docs/51)
            if (inVehicle) { if (vehRouting && vehSegs > 0) r |= kReadVehicle; else if (vehDriven || vehRouting || (r & kReadSim) == 0) r |= kBlind; }
            return r;
        }

        // distance from (px,pz) to the box [x0,x1] x [z0,z1] (0 inside)
        public static float BoxDist(float px, float pz, float x0, float z0, float x1, float z1)
        {
            float dx = System.Math.Max(System.Math.Max(x0 - px, 0f), px - x1), dz = System.Math.Max(System.Math.Max(z0 - pz, 0f), pz - z1);
            return (float)System.Math.Sqrt(dx * dx + dz * dz);
        }

        // harness hhroute (hhplan-1209): goal k (0..8) of a straight walk from (sx,sz) through the box: past the far side by
        // 15 / 35 / 60 m, straight on or turned 15 degrees either way about the box centre. false past the last goal. The caller
        // keeps only goals whose straight segment crosses the box, on land, off other lots.
        public const int kRouteGoals = 9;
        public static bool RouteGoal(int k, float sx, float sz, float x0, float z0, float x1, float z1, out float gx, out float gz)
        {
            gx = gz = 0f;
            if (k < 0 || k >= kRouteGoals) return false;
            float cx = (x0 + x1) / 2f, cz = (z0 + z1) / 2f, dx = cx - sx, dz = cz - sz, len = (float)System.Math.Sqrt(dx * dx + dz * dz);
            if (len < 1f) return false;
            dx /= len; dz /= len;
            float half = (float)System.Math.Sqrt((x1 - x0) * (x1 - x0) + (z1 - z0) * (z1 - z0)) / 2f;
            float ext = half + (k / 3 == 0 ? 15f : k / 3 == 1 ? 35f : 60f);
            double ang = (k % 3 == 0 ? 0 : k % 3 == 1 ? 15 : -15) * System.Math.PI / 180;
            float rx = (float)(dx * System.Math.Cos(ang) - dz * System.Math.Sin(ang)), rz = (float)(dx * System.Math.Sin(ang) + dz * System.Math.Cos(ang));
            gx = cx + rx * ext; gz = cz + rz * ext;
            return true;
        }

        // harness hhcam (hhplan-1209): eye nearM from the box on the way to (sx,sz), target gapM further on, so only the eye rule
        // can page the lot in (the target rule is CldFacts' kCameraNear). false when (sx,sz) is the box centre.
        public static bool CamPlace(float sx, float sz, float x0, float z0, float x1, float z1, float nearM, float gapM,
            out float ex, out float ez, out float tx, out float tz)
        {
            ex = ez = tx = tz = 0f;
            float cx = (x0 + x1) / 2f, cz = (z0 + z1) / 2f, dx = sx - cx, dz = sz - cz, len = (float)System.Math.Sqrt(dx * dx + dz * dz);
            if (len < 1f) return false;   // no direction to place along
            dx /= len; dz /= len;
            float lo = 0f, hi = nearM + (x1 - x0) + (z1 - z0) + 1f;   // BoxDist along the ray grows with t: bisect to nearM
            for (int i = 0; i < 40; i++) { float t = (lo + hi) / 2f; if (BoxDist(cx + dx * t, cz + dz * t, x0, z0, x1, z1) < nearM) lo = t; else hi = t; }
            ex = cx + dx * lo; ez = cz + dz * lo;
            tx = ex + dx * gapM; tz = ez + dz * gapM;
            return true;
        }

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
