using System;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // facilitybroken (docs/12626), ON by default (our own bug). No tuning change, no game method hooked.
    // facilityplan compares every toilet, shower, bath and sink of the lot and lowers the score of those that free later than the best one.
    // The comparison counted a broken object as the best one (nobody uses it), although no Sim can use it either: the working ones lost 90% of
    // their score. The planner's other two searches already skip broken objects.
    public static partial class Fixes
    {
        const int kFbrWould = 121070;  // broken objects counted (off) / left out (on) / errors

        static void ApplyFacilityBroken()
        {
            AppliedLog().Add("facilitybroken: a broken toilet, shower, bath or sink is not the best one any more (docs/12626)");
        }

        static bool FbrSkip(GameObject o)
        {
            try
            {
                if (o.Repairable == null || !o.Repairable.Broken) return false;
                bool on = ShortcutOn("facilitybroken");
                PatchCounters()[on ? kFbrWould + 1 : kFbrWould]++;
                return on;
            }
            catch (Exception) { PatchCounters()[kFbrWould + 2]++; return false; }
        }
    }
}
