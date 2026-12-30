using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spotfree (docs/12615), ON by default (repair of our own off-screen trips). No tuning change.
    // An unseen townsperson's trip ends with PlaceSim on a spot that was checked earlier: SafeSpot hands out a lot's verified spots in turn, the
    // off-screen hand-off uses the first good point before the goal. Nothing asked whether somebody stands there, and a placed Sim has its
    // dynamic footprint off, so no later search saw it either: two Sims ended inside each other.
    // Fix: when a Sim is within kSpfNear m of the spot, the nearest free routable point 0.9 / 1.5 / 2.1 m around it in the same room and on
    // the same lot is used. None: the spot stays as it was. Only arrivals (SpfKind); slots, route goals and undo moves need their exact point.
    // The second half: EA moves a Sim with its footprint off and gives it back afterwards (Pre/PostUpdateDynamicFootprint); PlaceSim did not, so
    // other Sims planned straight through the one who had arrived until its next walk ended. A footprint that was on is on again at the new place.
    // Counters: [120972] would, [120973] done, [120974] errors, [120975] taken and no free point. Checks: SpotFreeChecks.cs.
    public static partial class Fixes
    {
        const int kSpfWould = 120972;
        const float kSpfNear = 0.6f;
        static readonly string[] sSpfKinds = { "home ", "homeshell ", "visit ", "visitwalkfinish ", "petlonghome ", "staged ", "building ", "rhoutside ",
            "unseenfbghost hand-off", "unseenfbarrive hand-off" };

        internal static bool SpfKind(string what)
        {
            if (what == null) return false;
            for (int i = 0; i < sSpfKinds.Length; i++) if (what.StartsWith(sSpfKinds[i], StringComparison.Ordinal)) return true;
            return false;
        }

        // two points on one floor closer than kSpfNear
        internal static bool SpfTouch(float dx, float dy, float dz) { return Math.Abs(dy) < 1f && dx * dx + dz * dz < kSpfNear * kSpfNear; }

        // the i-th point around the spot: 8 directions on three rings
        internal static void SpfRing(int i, out float dx, out float dz)
        {
            double a = (i % 8) * Math.PI / 4;
            float r = 0.9f + 0.6f * (i / 8);
            dx = r * (float)Math.Cos(a);
            dz = r * (float)Math.Sin(a);
        }

        static void SpfNearSims(Sim me, Vector3 pos, List<Vector3> found)
        {
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s == me || s.HasBeenDestroyed || !s.InWorld || s.Parent != null) continue;
                Vector3 p = s.Position;
                if (Math.Abs(p.x - pos.x) < 3f && Math.Abs(p.z - pos.z) < 3f) found.Add(p);
            }
        }

        static bool SpfTaken(List<Vector3> sims, Vector3 p)
        {
            foreach (Vector3 o in sims) if (SpfTouch(o.x - p.x, o.y - p.y, o.z - p.z)) return true;
            return false;
        }

        static Vector3 SpfSpot(Sim sim, Vector3 pos, string what)
        {
            try
            {
                if (sim == null || !SpfKind(what)) return pos;
                List<Vector3> sims = new List<Vector3>();
                SpfNearSims(sim, pos, sims);
                if (!SpfTaken(sims, pos)) return pos;
                int[] c = PatchCounters();
                if (!ShortcutOn("spotfree")) { c[kSpfWould]++; return pos; }
                Lot lot = LotManager.GetLotAtPoint(pos);
                short room = World.GetRoomId(pos);
                bool ground = Math.Abs(pos.y - World.GetTerrainHeight(pos.x, pos.z)) < 0.5f;
                Route r = sim.CreateRoute();
                for (int i = 0; i < 24; i++)
                {
                    float dx, dz;
                    SpfRing(i, out dx, out dz);
                    Vector3 q = new Vector3(pos.x + dx, pos.y, pos.z + dz);
                    if (room == 0 && ground) q.y = World.GetTerrainHeight(q.x, q.z);
                    if (Math.Abs(q.y - pos.y) > 1f || SpfTaken(sims, q) || LotManager.GetLotAtPoint(q) != lot || World.GetRoomId(q) != room || !r.IsPointRoutable(q)) continue;
                    c[kSpfWould + 1]++;
                    return q;
                }
                c[kSpfWould + 3]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSpfWould + 2]++; }
            return pos;
        }

        // was the footprint on before the move (a walking Sim's is off, and stays off)
        static bool SpfMarked(Sim sim, string what)
        {
            return SpfKind(what) && ShortcutOn("spotfree") && sim.SimRoutingComponent != null && sim.SimRoutingComponent.IsDynamicFootprintEnabled();
        }

        static void SpfMark(Sim sim)
        {
            try { sim.SimRoutingComponent.EnableDynamicFootprint(); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSpfWould + 2]++; }
        }

        static void ApplySpotFree() { AppliedLog().Add("spotfree: off-screen arrivals look for a free spot (docs/12615)"); }
    }
}
