using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // motivemobilerefill harness check (docs/2525). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // MotiveMobileRefillCheck run: one refill step adds EA's delta, stops at EA's cap and at the motive's maximum, and does
        //   nothing at or above the cap (EA's test); the EA tunables resolve and their lengths match.
        //   live: Motive Mobiles in the world, and how many have riders now.
        //   result  counters 14090 would, 13320 fixed (kept), 13322 errors, 13321 steps; also written to ts3native.log
        public static object MotiveMobileRefillCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "motivemobilerefill: would 14090=" + c[kMmrWould] + ", kept 13320=" + c[13320] + ", steps 13321=" + c[13321] + ", errors 13322=" + c[13322];
            if (what == "result")
            {
                string line = "motivemobilerefill result (switch " + (ShortcutOn("motivemobilerefill") ? "on" : "off") + "): would " + kMmrWould + "=" + c[kMmrWould]
                    + ", fixed " + kMmrKept + "=" + c[kMmrKept] + ", errors " + kMmrErrors + "=" + c[kMmrErrors] + ", steps " + kMmrStep + "=" + c[kMmrStep];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "motivemobilerefill <run|result>";
            bool on = ShortcutOn("motivemobilerefill");
            bool rows = MmrStep(-50f, 5f, 60f, 100f) == -45f && MmrStep(58f, 5f, 60f, 100f) == 60f && float.IsNaN(MmrStep(60f, 5f, 60f, 100f))
                && float.IsNaN(MmrStep(100f, 5f, 30f, 100f)) && MmrStep(98f, 5f, 100f, 100f) == 100f && MmrStep(10f, 5f, 200f, 12f) == 12f;
            CommodityKind[] kinds = sMmrKinds != null ? MmrKinds() : null;
            float[] d = sMmrDeltas != null ? sMmrDeltas.GetValue(null) as float[] : null, m = sMmrMax != null ? sMmrMax.GetValue(null) as float[] : null;
            bool tun = kinds != null && d != null && m != null && kinds.Length == d.Length && kinds.Length == m.Length;
            int vans = 0, riding = 0;
            foreach (CarMotiveMobile v in Sims3.Gameplay.Queries.GetObjects<CarMotiveMobile>())
            {
                if (v == null || v.HasBeenDestroyed) continue;
                vans++;
                if (v.InUse) riding++;
            }
            string verdict = !rows || !tun ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "motivemobilerefill check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", tunables=" + tun + (kinds != null ? " (" + kinds.Length + " motives)" : "")
                + "; live: " + vans + " Motive Mobiles, " + riding + " in use; verdict: " + verdict + "; " + counters;
        }
    }
}
