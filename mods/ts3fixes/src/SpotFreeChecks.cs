using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of SpotFree.cs (docs/12615). Real: a verified arrival spot of a lot (SafeSpot), the move every off-screen trip ends with.
    // SIMULATED: the two trips (both townspeople are sent to the same spot in one step and put back afterwards). Nothing is saved.
    public static partial class Fixes
    {
        static string SpfCounts()
        {
            int[] c = PatchCounters();
            return "would " + kSpfWould + "=" + (c[kSpfWould] > 0 ? 1 : 0) + ", done " + (kSpfWould + 1) + "=" + (c[kSpfWould + 1] > 0 ? 1 : 0) + ", errors " + (kSpfWould + 2) + "=" + c[kSpfWould + 2];
        }

        public static object SpotFreeCheck(string what)
        {
            bool on = ShortcutOn("spotfree");
            string line = "spotfree " + what + " (switch " + (on ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += SpfCounts();
                else
                {
                    c[kSpfWould] = c[kSpfWould + 1] = 0;
                    List<Sim> who = new List<Sim>();
                    foreach (Sim s in LotManager.Actors)
                        if (who.Count < 2 && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && s.IsNPC && s.SimDescription.YoungAdultOrAbove && s.Posture == s.Standing && s.Parent == null) who.Add(s);
                    Vector3 pos = Vector3.Invalid, fwd = Vector3.Invalid;
                    bool spot = false;
                    if (who.Count == 2)
                        foreach (Lot l in LotManager.AllLots)
                            if (l.IsCommunityLot && !l.IsWorldLot && SafeSpot(who[0], l, l.EntryPoint(), out pos, out fwd, "spotfree check", false))
                            {
                                List<Vector3> near = new List<Vector3>();
                                SpfNearSims(null, pos, near);
                                if (near.Count == 0) { spot = true; break; }
                            }
                    if (!spot) line += "no two townspeople or no arrival spot; verdict: SETUP";
                    else
                    {
                        Sim a = who[0], b = who[1];
                        Vector3 a0 = a.Position, b0 = b.Position, af = a.ForwardVector, bf = b.ForwardVector;
                        bool am = a.SimRoutingComponent.IsDynamicFootprintEnabled(), bm = b.SimRoutingComponent.IsDynamicFootprintEnabled();
                        a.SimRoutingComponent.EnableDynamicFootprint();
                        b.SimRoutingComponent.EnableDynamicFootprint();
                        PlaceSim(a, pos, fwd, "visit check");
                        PlaceSim(b, pos, fwd, "visit check");
                        Vector3 pa = a.Position, pb = b.Position;
                        bool first = (pa - pos).Length() < 0.1f, inside = SpfTouch(pa.x - pb.x, pa.y - pb.y, pa.z - pb.z);
                        bool good = LotManager.GetLotAtPoint(pb) == LotManager.GetLotAtPoint(pos) && b.CreateRoute().IsPointRoutable(pb);
                        bool seen = a.SimRoutingComponent.IsDynamicFootprintEnabled() && b.SimRoutingComponent.IsDynamicFootprintEnabled();
                        PlaceSim(a, a0, af);
                        PlaceSim(b, b0, bf);
                        if (am) a.SimRoutingComponent.EnableDynamicFootprint();
                        if (bm) b.SimRoutingComponent.EnableDynamicFootprint();
                        line += "first Sim on the spot " + first + ", second inside the first " + inside + ", others see them when they plan " + seen + ", second can walk on from there " + good
                            + "; verdict: " + (!first || !good || inside == seen ? "WRONG" : inside ? "BROKEN" : "FIXED");
                    }
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
